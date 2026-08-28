using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TradingDataLab.Infrastructure;

public static class TradingTelemetry
{
    public const string Name = "TradingDataLab";
    public static readonly ActivitySource ActivitySource = new(Name);
    public static readonly Meter Meter = new(Name);
    public static readonly Counter<long> SyncRecords = Meter.CreateCounter<long>("trading.sync.records");
    public static readonly Counter<long> SyncFailures = Meter.CreateCounter<long>("trading.sync.failures");
    public static readonly Counter<long> ProviderRetries = Meter.CreateCounter<long>("trading.provider.retries");
    public static readonly Counter<long> ReconciliationDifferences = Meter.CreateCounter<long>("trading.reconciliation.differences");
    public static readonly Counter<long> RiskAlerts = Meter.CreateCounter<long>("trading.risk.alerts");
    public static readonly Counter<long> RiskRuleErrors = Meter.CreateCounter<long>("trading.risk.rule.errors");
    public static readonly Histogram<double> SyncDuration = Meter.CreateHistogram<double>("trading.sync.duration", "s");
}

public static class ObservabilityRegistration
{
    public static IServiceCollection AddTradingObservability(this IServiceCollection services, string serviceName)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing => tracing.AddSource(TradingTelemetry.Name).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter())
            .WithMetrics(metrics => metrics.AddMeter(TradingTelemetry.Name).AddRuntimeInstrumentation().AddAspNetCoreInstrumentation().AddHttpClientInstrumentation().AddOtlpExporter());
        return services;
    }
}

