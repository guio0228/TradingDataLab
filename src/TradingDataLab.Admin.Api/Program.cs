using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Formatting.Json;
using TradingDataLab.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((_, configuration) => configuration.MinimumLevel.Information().MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", Serilog.Events.LogEventLevel.Warning).Enrich.FromLogContext().WriteTo.Console(new JsonFormatter()));
var connection = builder.Configuration.GetConnectionString("TradingDatabase") ?? throw new InvalidOperationException("Missing TradingDatabase connection string.");
var providerOptions = builder.Configuration.GetSection(TradingProviderOptions.SectionName).Get<TradingProviderOptions>() ?? new();
builder.Services.AddTradingPersistence(connection).AddTradingProvider(providerOptions).AddTradingObservability("TradingDataLab.Admin.Api");
builder.Services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgresql", tags: ["ready"]);
var app = builder.Build();
app.UseSerilogRequestLogging();
app.Use(async (context, next) => { using (app.Logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = context.TraceIdentifier })) await next(); });

app.MapPost("/sync/full", async (SyncRequest request, TradingDbContext db, CancellationToken token) =>
{
    if (!SyncEngine.EntityKinds.Contains(request.EntityKind)) return Results.BadRequest(new { error = "unsupported_entity", allowed = SyncEngine.EntityKinds });
    var run = new SyncRunRow { Mode = "Full", EntityKind = request.EntityKind, Scope = request.Scope ?? "all", FromTime = request.FromTime, ToTime = request.ToTime };
    db.SyncRuns.Add(run); await db.SaveChangesAsync(token); return Results.Accepted($"/sync/runs/{run.Id}", new { run.Id, run.Status });
});
app.MapPost("/sync/incremental", async (IncrementalRequest request, TradingDbContext db, CancellationToken token) =>
{
    if (!SyncEngine.EntityKinds.Contains(request.EntityKind)) return Results.BadRequest(new { error = "unsupported_entity", allowed = SyncEngine.EntityKinds });
    var run = new SyncRunRow { Mode = "Incremental", EntityKind = request.EntityKind, Scope = request.Scope ?? "all" };
    db.SyncRuns.Add(run); await db.SaveChangesAsync(token); return Results.Accepted($"/sync/runs/{run.Id}", new { run.Id, run.Status });
});
app.MapPost("/sync/backfills", async (BackfillRequest request, TradingDbContext db, CancellationToken token) =>
{
    if (!SyncEngine.EntityKinds.Contains(request.EntityKind) || request.FromTime >= request.ToTime) return Results.BadRequest(new { error = "invalid_backfill" });
    var job = new BackfillJobRow { EntityKind = request.EntityKind, Scope = request.Scope ?? "all", FromTime = request.FromTime, ToTime = request.ToTime };
    db.BackfillJobs.Add(job); await db.SaveChangesAsync(token); return Results.Accepted($"/sync/backfills/{job.Id}", new { job.Id, job.Status });
});
app.MapGet("/sync/runs/{id:guid}", async (Guid id, TradingDbContext db, CancellationToken token) => await db.SyncRuns.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token) is { } run ? Results.Ok(run) : Results.NotFound());
app.MapGet("/sync/backfills/{id:guid}", async (Guid id, TradingDbContext db, CancellationToken token) => await db.BackfillJobs.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token) is { } job ? Results.Ok(job) : Results.NotFound());
app.MapPost("/reconciliations", async (ReconciliationRequest request, TradingDbContext db, CancellationToken token) =>
{
    if (!SyncEngine.EntityKinds.Contains(request.EntityKind) || request.FromTime >= request.ToTime) return Results.BadRequest(new { error = "invalid_reconciliation" });
    var run = new ReconciliationRunRow { EntityKind = request.EntityKind, FromTime = request.FromTime, ToTime = request.ToTime };
    db.ReconciliationRuns.Add(run); await db.SaveChangesAsync(token); return Results.Accepted($"/reconciliations/{run.Id}", new { run.Id, run.Status });
});
app.MapGet("/reconciliations/{id:guid}", async (Guid id, TradingDbContext db, CancellationToken token) =>
{
    var run = await db.ReconciliationRuns.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
    if (run is null) return Results.NotFound();
    var differences = await db.ReconciliationDifferences.AsNoTracking().Where(x => x.RunId == id).ToListAsync(token);
    return Results.Ok(new { run, differences });
});
app.MapPost("/reconciliations/{id:guid}/repair", async (Guid id, TradingDbContext db, CancellationToken token) =>
{
    var changed = await db.ReconciliationRuns.Where(x => x.Id == id && x.Status == "Completed").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "RepairPending"), token);
    return changed == 1 ? Results.Accepted($"/reconciliations/{id}", new { id, status = "RepairPending" }) : Results.Conflict(new { error = "run_must_be_completed" });
});
app.MapGet("/risk/alerts", async (string? accountId, TradingDbContext db, CancellationToken token) =>
{
    var query = db.RiskAlerts.AsNoTracking().OrderByDescending(x => x.CreatedAt).AsQueryable();
    if (!string.IsNullOrWhiteSpace(accountId)) query = query.Where(x => x.AccountId == accountId);
    return Results.Ok(await query.Take(200).ToListAsync(token));
});
app.MapPost("/risk/evaluate", async (RiskEngine engine, CancellationToken token) => Results.Ok(new { alertsCreated = await engine.EvaluateAsync(token) }));
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") });
app.Run();

public sealed record SyncRequest(string EntityKind, DateTimeOffset? FromTime, DateTimeOffset? ToTime, string? Scope);
public sealed record IncrementalRequest(string EntityKind, string? Scope);
public sealed record BackfillRequest(string EntityKind, DateTimeOffset FromTime, DateTimeOffset ToTime, string? Scope);
public sealed record ReconciliationRequest(string EntityKind, DateTimeOffset FromTime, DateTimeOffset ToTime);
public partial class Program;
