using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Payments.Infrastructure.Telemetry;

public static class PaymentsTelemetry
{
    public const string SourceName = "Payments.Gateway";
    public const string MeterName = "Payments.Gateway";
    public const string ProviderCallSpanName = "payments.provider.call";
    public const string InboxProcessSpanName = "payments.inbox.process";
    public const string OutboxProcessSpanName = "payments.outbox.process";

    private const string InstrumentationVersion = "0.1.0";
    private static readonly ActivitySource ActivitySource = new(SourceName, InstrumentationVersion);
    private static readonly Meter Meter = new(MeterName, InstrumentationVersion);
    private static readonly Counter<long> OperationCount = Meter.CreateCounter<long>(
        "payments.operation",
        unit: "{operation}",
        description: "Completed payments operations");
    private static readonly Histogram<double> OperationDuration = Meter.CreateHistogram<double>(
        "payments.operation.duration",
        unit: "s",
        description: "Payments operation duration");

    internal static Activity? StartProviderCall(string operation)
    {
        if (!ActivitySource.HasListeners()) return null;

        var activity = ActivitySource.StartActivity(ProviderCallSpanName, ActivityKind.Internal);
        activity?.SetTag("payments.provider.name", "stripe");
        activity?.SetTag("payments.operation.name", operation);
        return activity;
    }

    internal static Activity? StartInboxProcessing() =>
        ActivitySource.HasListeners()
            ? ActivitySource.StartActivity(InboxProcessSpanName, ActivityKind.Consumer)
            : null;

    internal static Activity? StartOutboxProcessing() =>
        ActivitySource.HasListeners()
            ? ActivitySource.StartActivity(OutboxProcessSpanName, ActivityKind.Internal)
            : null;

    internal static void OperationSucceeded(string component, string operation, long startedAt) =>
        RecordOperation(component, operation, "success", startedAt);

    internal static void OperationCancelled(string component, string operation, long startedAt) =>
        RecordOperation(component, operation, "cancelled", startedAt);

    internal static void OperationFailed(
        string component,
        string operation,
        long startedAt,
        Activity? activity,
        Exception exception)
    {
        activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity?.SetTag("error.type", exception.GetType().FullName);
        RecordOperation(component, operation, "error", startedAt);
    }

    private static void RecordOperation(string component, string operation, string outcome, long startedAt)
    {
        var tags = new TagList
        {
            { "payments.component", component },
            { "payments.operation.name", operation },
            { "payments.operation.outcome", outcome },
        };

        OperationCount.Add(1, tags);
        OperationDuration.Record(Stopwatch.GetElapsedTime(startedAt).TotalSeconds, tags);
    }
}
