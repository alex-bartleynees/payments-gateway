using System.Diagnostics;
using System.Diagnostics.Metrics;
using FluentAssertions;
using Payments.Infrastructure.Telemetry;
using Xunit;

namespace Gateway.IntegrationTests.Telemetry;

public class PaymentsTelemetryTests
{
    [Fact]
    public void Provider_call_has_stable_name_kind_and_bounded_tags()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == PaymentsTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = PaymentsTelemetry.StartProviderCall("subscription.list");

        activity.Should().NotBeNull();
        activity!.OperationName.Should().Be(PaymentsTelemetry.ProviderCallSpanName);
        activity.Kind.Should().Be(ActivityKind.Internal);
        activity.GetTagItem("payments.provider.name").Should().Be("stripe");
        activity.GetTagItem("payments.operation.name").Should().Be("subscription.list");
    }

    [Fact]
    public void Successful_operation_emits_count_and_duration_with_bounded_dimensions()
    {
        var measurements = new List<(string Instrument, string? Component, string? Operation, string? Outcome)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == PaymentsTelemetry.MeterName)
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, _, tags, _) =>
            measurements.Add(ReadMeasurement(instrument, tags)));
        listener.SetMeasurementEventCallback<double>((instrument, _, tags, _) =>
            measurements.Add(ReadMeasurement(instrument, tags)));
        listener.Start();

        PaymentsTelemetry.OperationSucceeded("outbox", "publish", Stopwatch.GetTimestamp());

        measurements.Should().HaveCount(2);
        measurements.Should().OnlyContain(measurement =>
            measurement.Component == "outbox"
            && measurement.Operation == "publish"
            && measurement.Outcome == "success");
        measurements.Select(measurement => measurement.Instrument).Should().BeEquivalentTo(
            "payments.operation",
            "payments.operation.duration");
    }

    private static (string Instrument, string? Component, string? Operation, string? Outcome) ReadMeasurement(
        Instrument instrument,
        ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        string? component = null;
        string? operation = null;
        string? outcome = null;
        foreach (var tag in tags)
        {
            switch (tag.Key)
            {
                case "payments.component":
                    component = tag.Value as string;
                    break;
                case "payments.operation.name":
                    operation = tag.Value as string;
                    break;
                case "payments.operation.outcome":
                    outcome = tag.Value as string;
                    break;
            }
        }

        return (instrument.Name, component, operation, outcome);
    }
}
