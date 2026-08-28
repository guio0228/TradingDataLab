using TradingDataLab.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("TradingDatabase") ?? throw new InvalidOperationException("Missing TradingDatabase connection string.");
var providerOptions = builder.Configuration.GetSection(TradingProviderOptions.SectionName).Get<TradingProviderOptions>() ?? new();
builder.Services.AddTradingPersistence(connection).AddTradingProvider(providerOptions);
builder.Services.AddHostedService<DurableJobWorker>();
builder.Services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgresql", tags: ["ready"]);
var app = builder.Build();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
app.Run();
