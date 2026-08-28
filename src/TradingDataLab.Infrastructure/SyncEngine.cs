using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class SyncEngine(TradingDbContext db, TradingRepository repository, ITradingDataProvider provider, RiskEngine riskEngine, ILogger<SyncEngine> logger)
{
    public static readonly string[] EntityKinds = ["accounts", "symbols", "orders", "deals", "positions"];
    private static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    public async Task ExecuteRunAsync(Guid runId, CancellationToken token)
    {
        var started = Stopwatch.GetTimestamp();
        using var activity = TradingTelemetry.ActivitySource.StartActivity("sync.run");
        activity?.SetTag("sync.run.id", runId);
        var run = await db.SyncRuns.SingleAsync(x => x.Id == runId, token);
        run.Status = "Running";
        await db.SaveChangesAsync(token);
        try
        {
            var checkpoint = await GetCheckpointAsync(run.EntityKind, run.Scope, token);
            var from = run.Mode == "Incremental" && checkpoint is not null ? checkpoint.LastUpdatedAt - Overlap : run.FromTime;
            var to = run.ToTime ?? await provider.GetServerTimeAsync(token);
            run.FromTime = from; run.ToTime = to;
            run.RecordsProcessed = await RunEntityAsync(run.EntityKind, from, to, null, run.Id, checkpoint, true, token);
            run.Status = "Completed"; run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(token);
            TradingTelemetry.SyncRecords.Add(run.RecordsProcessed, new("entity.kind", run.EntityKind), new("sync.mode", run.Mode));
            TradingTelemetry.SyncDuration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, new KeyValuePair<string, object?>("entity.kind", run.EntityKind));
            await riskEngine.EvaluateAsync(token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sync run {SyncRunId} failed for {EntityKind}", run.Id, run.EntityKind);
            TradingTelemetry.SyncFailures.Add(1, new("entity.kind", run.EntityKind), new("sync.mode", run.Mode));
            run.Status = "Failed"; run.Error = ex.Message; run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    public async Task ExecuteBackfillAsync(Guid jobId, CancellationToken token)
    {
        var job = await db.BackfillJobs.SingleAsync(x => x.Id == jobId, token);
        job.Status = "Running"; job.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(token);
        try
        {
            var alreadyProcessed = job.RecordsProcessed;
            var processedNow = await RunEntityAsync(job.EntityKind, job.FromTime, job.ToTime, job.Cursor, job.Id, null, false, token,
                async (cursor, count) => { job.Cursor = cursor; job.RecordsProcessed = alreadyProcessed + count; job.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(token); });
            job.RecordsProcessed = alreadyProcessed + processedNow;
            job.Status = "Completed"; job.Cursor = null; job.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Backfill job {JobId} failed", job.Id);
            job.Status = "Failed"; job.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private Task<int> RunEntityAsync(string kind, DateTimeOffset? from, DateTimeOffset? to, string? cursor, Guid runId, SyncCheckpointRow? checkpoint, bool updateCheckpoint, CancellationToken token, Func<string?, int, Task>? progress = null) => kind.ToLowerInvariant() switch
    {
        "accounts" => ReadPages(provider.GetAccountsAsync, from, to, cursor, runId, checkpoint, updateCheckpoint, token, progress),
        "symbols" => ReadPages(provider.GetSymbolsAsync, from, to, cursor, runId, checkpoint, updateCheckpoint, token, progress),
        "orders" => ReadPages(provider.GetOrdersAsync, from, to, cursor, runId, checkpoint, updateCheckpoint, token, progress),
        "deals" => ReadPages(provider.GetDealsAsync, from, to, cursor, runId, checkpoint, updateCheckpoint, token, progress),
        "positions" => ReadPages(provider.GetPositionsAsync, from, to, cursor, runId, checkpoint, updateCheckpoint, token, progress),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, $"Use one of: {string.Join(", ", EntityKinds)}")
    };

    private async Task<int> ReadPages<T>(Func<ProviderQuery, CancellationToken, Task<PageResult<T>>> read, DateTimeOffset? from, DateTimeOffset? to, string? initialCursor, Guid runId, SyncCheckpointRow? checkpoint, bool updateCheckpoint, CancellationToken token, Func<string?, int, Task>? progress) where T : IExternalEntity
    {
        var cursor = initialCursor;
        var count = 0;
        do
        {
            var page = await read(new ProviderQuery(from, to, cursor, 100), token);
            await using var transaction = await db.Database.BeginTransactionAsync(token);
            await repository.UpsertAsync(page.Items, runId, token);
            count += page.Items.Count;
            cursor = page.NextCursor;
            if (updateCheckpoint)
            {
                checkpoint ??= new SyncCheckpointRow { Source = "mt5-simulator", EntityKind = typeof(T).Name.Replace("Trading", "").ToLowerInvariant() + "s", Scope = "all" };
                if (db.Entry(checkpoint).State == EntityState.Detached) db.SyncCheckpoints.Add(checkpoint);
                checkpoint.Cursor = cursor;
                checkpoint.LastUpdatedAt = cursor is null ? (to ?? page.ServerTime) : checkpoint.LastUpdatedAt;
                checkpoint.UpdatedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(token);
            }
            await transaction.CommitAsync(token);
            if (progress is not null) await progress(cursor, count);
        } while (cursor is not null);
        return count;
    }

    private Task<SyncCheckpointRow?> GetCheckpointAsync(string kind, string scope, CancellationToken token) =>
        db.SyncCheckpoints.SingleOrDefaultAsync(x => x.Source == "mt5-simulator" && x.EntityKind == kind && x.Scope == scope, token);
}

public sealed class DurableJobWorker(IServiceScopeFactory scopeFactory, ILogger<DurableJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await MigrateAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { if (!await ProcessOneAsync(stoppingToken)) await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Durable worker loop failed"); await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
        }
    }

    private async Task<bool> ProcessOneAsync(CancellationToken token)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TradingDbContext>();
        var engine = scope.ServiceProvider.GetRequiredService<SyncEngine>();
        var reconciliation = scope.ServiceProvider.GetRequiredService<ReconciliationService>();
        var reconciliationRun = await db.ReconciliationRuns.Where(x => x.Status == "Pending" || x.Status == "RepairPending").OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(token);
        if (reconciliationRun is not null)
        {
            var requestedStatus = reconciliationRun.Status;
            var claimed = await db.ReconciliationRuns.Where(x => x.Id == reconciliationRun.Id && x.Status == requestedStatus).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Claimed"), token);
            if (claimed == 1) { await reconciliation.ExecuteAsync(reconciliationRun.Id, requestedStatus == "RepairPending", token); return true; }
        }
        var run = await db.SyncRuns.Where(x => x.Status == "Pending").OrderBy(x => x.StartedAt).FirstOrDefaultAsync(token);
        if (run is not null)
        {
            var claimed = await db.SyncRuns.Where(x => x.Id == run.Id && x.Status == "Pending").ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Claimed"), token);
            if (claimed == 1) { await engine.ExecuteRunAsync(run.Id, token); return true; }
        }
        var job = await db.BackfillJobs.Where(x => x.Status == "Pending" || x.Status == "Failed").OrderBy(x => x.CreatedAt).FirstOrDefaultAsync(token);
        if (job is not null)
        {
            var claimed = await db.BackfillJobs.Where(x => x.Id == job.Id && (x.Status == "Pending" || x.Status == "Failed")).ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, "Claimed"), token);
            if (claimed == 1) { await engine.ExecuteBackfillAsync(job.Id, token); return true; }
        }
        return false;
    }

    private async Task MigrateAsync(CancellationToken token)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TradingDbContext>().Database.MigrateAsync(token);
    }
}

public static class TradingServicesRegistration
{
    public static IServiceCollection AddTradingProvider(this IServiceCollection services, TradingProviderOptions options)
    {
        services.AddSingleton(options);
        if (options.Kind.Equals("Native", StringComparison.OrdinalIgnoreCase)) services.AddSingleton<ITradingDataProvider, NativeTradingDataProvider>();
        else services.AddHttpClient<ITradingDataProvider, HttpTradingDataProvider>(client => { client.BaseAddress = new Uri(options.BaseUrl); client.Timeout = TimeSpan.FromSeconds(5); });
        services.AddScoped<SyncEngine>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<RiskEngine>();
        services.AddSingleton<IRiskRule, LowMarginLevelRule>();
        services.AddSingleton<IRiskRule, SymbolExposureRule>();
        services.AddSingleton<IRiskRule, AbnormalTradeVolumeRule>();
        return services;
    }
}

public sealed class PostgresHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken token = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var ok = await scope.ServiceProvider.GetRequiredService<TradingDbContext>().Database.CanConnectAsync(token);
            return ok ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("PostgreSQL connection failed.");
        }
        catch (Exception ex) { return HealthCheckResult.Unhealthy("PostgreSQL connection failed.", ex); }
    }
}
