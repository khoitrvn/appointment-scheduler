using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Scheduler.Api.Observability;

/// <summary>
/// OpenTelemetry for all three signals (traces, metrics, logs), exported over OTLP.
/// Exporting is on only when the standard OTEL_EXPORTER_OTLP_ENDPOINT variable is set.
/// Business metrics (booking outcome, lock wait) come in the observability step (design document, section 5).
/// </summary>
internal static class ObservabilityExtensions
{
    public const string ServiceName = "scheduler-api";

    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        var otlpEnabled = !string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]);

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(ServiceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddNpgsql())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddMeter("System.Runtime"));

        if (otlpEnabled)
        {
            otel.UseOtlpExporter();
        }

        return builder;
    }
}
