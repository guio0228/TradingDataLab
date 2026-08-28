using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class ReconciliationService(TradingDbContext db, TradingRepository repository, ITradingDataProvider provider, ILogger<ReconciliationService> logger)
{
    public async Task ExecuteAsync(Guid runId, bool repair, CancellationToken token)
    {
        var run = await db.ReconciliationRuns.SingleAsync(x => x.Id == runId, token);
        run.Status = repair ? "Repairing" : "Running";
        await db.SaveChangesAsync(token);
        try
        {
            if (!repair) await db.ReconciliationDifferences.Where(x => x.RunId == runId).ExecuteDeleteAsync(token);
            var differences = run.EntityKind switch
            {
                "accounts" => await CompareAsync(provider.GetAccountsAsync, db.Accounts, run, repair, token),
                "symbols" => await CompareAsync(provider.GetSymbolsAsync, db.Symbols, run, repair, token),
                "orders" => await CompareAsync(provider.GetOrdersAsync, db.Orders, run, repair, token),
                "deals" => await CompareAsync(provider.GetDealsAsync, db.Deals, run, repair, token),
                "positions" => await CompareAsync(provider.GetPositionsAsync, db.Positions, run, repair, token),
                _ => throw new ArgumentOutOfRangeException(nameof(run.EntityKind))
            };
            run.DifferenceCount = differences;
            TradingTelemetry.ReconciliationDifferences.Add(differences, new KeyValuePair<string, object?>("entity.kind", run.EntityKind));
            run.Status = repair ? "Repaired" : "Completed";
            run.CompletedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reconciliation {RunId} failed", runId);
            run.Status = "Failed"; run.CompletedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task<int> CompareAsync<T, TRow>(Func<ProviderQuery, CancellationToken, Task<PageResult<T>>> read, DbSet<TRow> localSet, ReconciliationRunRow run, bool repair, CancellationToken token)
        where T : IExternalEntity where TRow : ExternalRow
    {
        var sourceItems = new Dictionary<string, T>(StringComparer.Ordinal);
        string? cursor = null;
        do
        {
            var page = await read(new(run.FromTime, run.ToTime, cursor, 200), token);
            foreach (var item in page.Items) sourceItems[item.ExternalId] = item;
            cursor = page.NextCursor;
        } while (cursor is not null);

        var localItems = await localSet.AsNoTracking().Where(x => x.ProviderTimestamp >= run.FromTime && x.ProviderTimestamp <= run.ToTime).ToDictionaryAsync(x => x.ExternalId, token);
        var newDifferences = new List<ReconciliationDifferenceRow>();
        foreach (var (id, source) in sourceItems)
        {
            if (!localItems.TryGetValue(id, out var local)) newDifferences.Add(Difference(run.Id, "Missing", id, PayloadHash.Of(source), null));
            else if (local.RawPayloadHash != PayloadHash.Of(source)) newDifferences.Add(Difference(run.Id, "Mismatched", id, PayloadHash.Of(source), local.RawPayloadHash));
        }
        foreach (var (id, local) in localItems.Where(x => !sourceItems.ContainsKey(x.Key))) newDifferences.Add(Difference(run.Id, "Unexpected", id, null, local.RawPayloadHash));

        if (!repair)
        {
            db.ReconciliationDifferences.AddRange(newDifferences);
        }
        else
        {
            var repairIds = await db.ReconciliationDifferences.Where(x => x.RunId == run.Id && (x.Kind == "Missing" || x.Kind == "Mismatched") && !x.Repaired).Select(x => x.ExternalId).ToListAsync(token);
            var repairItems = sourceItems.Where(x => repairIds.Contains(x.Key)).Select(x => x.Value).ToList();
            if (repairItems.Count > 0) await repository.UpsertAsync(repairItems, run.Id, token);
            await db.ReconciliationDifferences.Where(x => x.RunId == run.Id && repairIds.Contains(x.ExternalId)).ExecuteUpdateAsync(s => s.SetProperty(x => x.Repaired, true), token);
        }
        return newDifferences.Count;
    }

    private static ReconciliationDifferenceRow Difference(Guid runId, string kind, string id, string? sourceHash, string? localHash) => new() { RunId = runId, Kind = kind, ExternalId = id, SourceHash = sourceHash, LocalHash = localHash };
}
