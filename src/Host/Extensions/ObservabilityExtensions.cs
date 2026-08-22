using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Context.Propagation;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Payments.Infrastructure.Telemetry;

namespace Host.Extensions;

public static class ObservabilityExtensions
{
    private const string ServiceName = "payments-gateway";
    private const string ServiceNamespace = "shared-platform";

    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        Sdk.SetDefaultTextMapPropagator(new CompositeTextMapPropagator([
            new TraceContextPropagator(),
            new BaggagePropagator(),
        ]));

        var serviceVersion = builder.Configuration["OTEL_SERVICE_VERSION"]
            ?? typeof(ObservabilityExtensions).Assembly.GetName().Version?.ToString();
        var instanceId = Environment.GetEnvironmentVariable("HOSTNAME") ?? Environment.MachineName;

        void ConfigureResource(ResourceBuilder resource)
        {
            resource.AddService(
                serviceName: ServiceName,
                serviceNamespace: ServiceNamespace,
                serviceVersion: serviceVersion,
                serviceInstanceId: instanceId)
            .AddAttributes([
                new("deployment.environment.name", builder.Environment.EnvironmentName),
            ]);
        }

        builder.Logging.AddOpenTelemetry(logging =>
        {
            var resource = ResourceBuilder.CreateDefault();
            ConfigureResource(resource);
            logging.SetResourceBuilder(resource);
            logging.IncludeScopes = true;
            logging.IncludeFormattedMessage = true;
        });

        var telemetry = builder.Services.AddOpenTelemetry()
            .ConfigureResource(ConfigureResource)
            .WithTracing(tracing => tracing
                .AddSource(PaymentsTelemetry.SourceName)
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context => !context.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddRabbitMQInstrumentation()
                .AddNpgsql())
            .WithMetrics(metrics => metrics
                .AddMeter(PaymentsTelemetry.MeterName)
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddNpgsqlInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            telemetry.UseOtlpExporter();
        }

        return builder;
    }
}
