using Serilog;
using Serilog.Formatting.Json;
using TradingDataLab.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(options => options.ServiceName = "TradingDataLab Sync Worker");
builder.Host.UseSerilog((_, configuration) => configuration.MinimumLevel.Information().MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", Serilog.Events.LogEventLevel.Warning).Enrich.FromLogContext().WriteTo.Console(new JsonFormatter()));
var connection = builder.Configuration.GetConnectionString("TradingDatabase") ?? throw new InvalidOperationException("Missing TradingDatabase connection string.");
var providerOptions = builder.Configuration.GetSection(TradingProviderOptions.SectionName).Get<TradingProviderOptions>() ?? new();
builder.Services.AddTradingPersistence(connection).AddTradingProvider(providerOptions).AddTradingObservability("TradingDataLab.Sync.Worker");
builder.Services.AddHostedService<DurableJobWorker>();
builder.Services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgresql", tags: ["ready"]);
var app = builder.Build();
app.UseSerilogRequestLogging();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
app.Run();
