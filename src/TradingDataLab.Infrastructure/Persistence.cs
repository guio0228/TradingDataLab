using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class TradingDbContext(DbContextOptions<TradingDbContext> options) : DbContext(options)
{
    public DbSet<AccountRow> Accounts => Set<AccountRow>();
    public DbSet<SymbolRow> Symbols => Set<SymbolRow>();
    public DbSet<OrderRow> Orders => Set<OrderRow>();
    public DbSet<DealRow> Deals => Set<DealRow>();
    public DbSet<PositionRow> Positions => Set<PositionRow>();
    public DbSet<SyncCheckpointRow> SyncCheckpoints => Set<SyncCheckpointRow>();
    public DbSet<SyncRunRow> SyncRuns => Set<SyncRunRow>();
    public DbSet<BackfillJobRow> BackfillJobs => Set<BackfillJobRow>();
    public DbSet<ReconciliationRunRow> ReconciliationRuns => Set<ReconciliationRunRow>();
    public DbSet<ReconciliationDifferenceRow> ReconciliationDifferences => Set<ReconciliationDifferenceRow>();
    public DbSet<RiskRuleConfigRow> RiskRuleConfigs => Set<RiskRuleConfigRow>();
    public DbSet<RiskAlertRow> RiskAlerts => Set<RiskAlertRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureExternal<AccountRow>(modelBuilder, "accounts");
        ConfigureExternal<SymbolRow>(modelBuilder, "symbols");
        ConfigureExternal<OrderRow>(modelBuilder, "orders");
        ConfigureExternal<DealRow>(modelBuilder, "deals");
        ConfigureExternal<PositionRow>(modelBuilder, "positions");
        modelBuilder.Entity<AccountRow>().HasIndex(x => new { x.Group, x.ProviderTimestamp });
        modelBuilder.Entity<OrderRow>().HasIndex(x => new { x.AccountId, x.ProviderTimestamp });
        modelBuilder.Entity<OrderRow>().HasIndex(x => new { x.Symbol, x.Status });
        modelBuilder.Entity<DealRow>().HasIndex(x => new { x.AccountId, x.ExecutedAt });
        modelBuilder.Entity<PositionRow>().HasIndex(x => new { x.AccountId, x.Symbol });

        modelBuilder.Entity<SyncCheckpointRow>().ToTable("sync_checkpoints").HasIndex(x => new { x.Source, x.EntityKind, x.Scope }).IsUnique();
        modelBuilder.Entity<SyncRunRow>().ToTable("sync_runs").HasIndex(x => x.StartedAt);
        modelBuilder.Entity<BackfillJobRow>().ToTable("backfill_jobs").HasIndex(x => new { x.Status, x.CreatedAt });
        modelBuilder.Entity<ReconciliationRunRow>().ToTable("reconciliation_runs");
        modelBuilder.Entity<ReconciliationDifferenceRow>().ToTable("reconciliation_differences").HasIndex(x => x.RunId);
        modelBuilder.Entity<RiskRuleConfigRow>().ToTable("risk_rule_configs").Property(x => x.SettingsJson).HasColumnType("jsonb");
        modelBuilder.Entity<RiskRuleConfigRow>().HasIndex(x => new { x.RuleType, x.Version }).IsUnique();
        modelBuilder.Entity<RiskAlertRow>().ToTable("risk_alerts").Property(x => x.InputJson).HasColumnType("jsonb");
        modelBuilder.Entity<RiskAlertRow>().HasIndex(x => x.DeduplicationKey).IsUnique();
    }

    private static void ConfigureExternal<T>(ModelBuilder builder, string table) where T : ExternalRow
    {
        var entity = builder.Entity<T>();
        entity.ToTable(table);
        entity.HasKey(x => x.Id);
        entity.HasIndex(x => new { x.Source, x.ExternalId }).IsUnique();
        entity.HasIndex(x => x.ProviderTimestamp);
        entity.Property(x => x.RawPayloadHash).HasMaxLength(64);
    }
}

public abstract class ExternalRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Source { get; set; } = "";
    public string ExternalId { get; set; } = "";
    public DateTimeOffset ProviderTimestamp { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public string RawPayloadHash { get; set; } = "";
    public Guid SyncRunId { get; set; }
}
public sealed class AccountRow : ExternalRow { public string Group { get; set; } = ""; public string Currency { get; set; } = ""; public decimal Balance { get; set; } public decimal Equity { get; set; } public decimal Margin { get; set; } }
public sealed class SymbolRow : ExternalRow { public string Description { get; set; } = ""; public int Digits { get; set; } public decimal ContractSize { get; set; } }
public sealed class OrderRow : ExternalRow { public string AccountId { get; set; } = ""; public string Symbol { get; set; } = ""; public string Side { get; set; } = ""; public decimal Volume { get; set; } public decimal Price { get; set; } public string Status { get; set; } = ""; public DateTimeOffset CreatedAt { get; set; } }
public sealed class DealRow : ExternalRow { public string AccountId { get; set; } = ""; public string OrderId { get; set; } = ""; public string Symbol { get; set; } = ""; public string Side { get; set; } = ""; public decimal Volume { get; set; } public decimal Price { get; set; } public decimal Profit { get; set; } public DateTimeOffset ExecutedAt { get; set; } }
public sealed class PositionRow : ExternalRow { public string AccountId { get; set; } = ""; public string Symbol { get; set; } = ""; public decimal NetVolume { get; set; } public decimal AveragePrice { get; set; } public decimal UnrealizedProfit { get; set; } }

public sealed class SyncCheckpointRow { public Guid Id { get; set; } = Guid.NewGuid(); public string Source { get; set; } = ""; public string EntityKind { get; set; } = ""; public string Scope { get; set; } = "all"; public DateTimeOffset LastUpdatedAt { get; set; } public string? Cursor { get; set; } public DateTimeOffset UpdatedAt { get; set; } }
public sealed class SyncRunRow { public Guid Id { get; set; } = Guid.NewGuid(); public string Mode { get; set; } = ""; public string EntityKind { get; set; } = ""; public string Scope { get; set; } = "all"; public string Status { get; set; } = "Pending"; public DateTimeOffset? FromTime { get; set; } public DateTimeOffset? ToTime { get; set; } public int RecordsProcessed { get; set; } public string? Error { get; set; } public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset? CompletedAt { get; set; } }
public sealed class BackfillJobRow { public Guid Id { get; set; } = Guid.NewGuid(); public string EntityKind { get; set; } = ""; public string Scope { get; set; } = "all"; public DateTimeOffset FromTime { get; set; } public DateTimeOffset ToTime { get; set; } public string Status { get; set; } = "Pending"; public string? Cursor { get; set; } public int RecordsProcessed { get; set; } public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset? UpdatedAt { get; set; } }
public sealed class ReconciliationRunRow { public Guid Id { get; set; } = Guid.NewGuid(); public string EntityKind { get; set; } = ""; public DateTimeOffset FromTime { get; set; } public DateTimeOffset ToTime { get; set; } public string Status { get; set; } = "Pending"; public int DifferenceCount { get; set; } public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; public DateTimeOffset? CompletedAt { get; set; } }
public sealed class ReconciliationDifferenceRow { public Guid Id { get; set; } = Guid.NewGuid(); public Guid RunId { get; set; } public string Kind { get; set; } = ""; public string ExternalId { get; set; } = ""; public string? SourceHash { get; set; } public string? LocalHash { get; set; } public bool Repaired { get; set; } }
public sealed class RiskRuleConfigRow { public Guid Id { get; set; } = Guid.NewGuid(); public string RuleType { get; set; } = ""; public int Version { get; set; } = 1; public bool Enabled { get; set; } = true; public string Scope { get; set; } = "all"; public string SettingsJson { get; set; } = "{}"; }
public sealed class RiskAlertRow { public Guid Id { get; set; } = Guid.NewGuid(); public string RuleType { get; set; } = ""; public int RuleVersion { get; set; } public string AccountId { get; set; } = ""; public string Severity { get; set; } = "Warning"; public string Reason { get; set; } = ""; public string InputJson { get; set; } = "{}"; public string DeduplicationKey { get; set; } = ""; public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow; }

public sealed class TradingRepository(TradingDbContext db)
{
    public async Task<int> UpsertAsync<T>(IReadOnlyList<T> items, Guid runId, CancellationToken token) where T : IExternalEntity
    {
        foreach (var item in items) await UpsertOneAsync(item, runId, token);
        return await db.SaveChangesAsync(token);
    }

    private Task UpsertOneAsync<T>(T item, Guid runId, CancellationToken token) where T : IExternalEntity => item switch
    {
        TradingAccount x => Upsert(db.Accounts, x, () => new AccountRow(), (r, v) => { r.Group = v.Group; r.Currency = v.Currency; r.Balance = v.Balance; r.Equity = v.Equity; r.Margin = v.Margin; }, runId, token),
        TradingSymbol x => Upsert(db.Symbols, x, () => new SymbolRow(), (r, v) => { r.Description = v.Description; r.Digits = v.Digits; r.ContractSize = v.ContractSize; }, runId, token),
        TradingOrder x => Upsert(db.Orders, x, () => new OrderRow(), (r, v) => { r.AccountId = v.AccountId; r.Symbol = v.Symbol; r.Side = v.Side; r.Volume = v.Volume; r.Price = v.Price; r.Status = v.Status; r.CreatedAt = v.CreatedAt; }, runId, token),
        TradingDeal x => Upsert(db.Deals, x, () => new DealRow(), (r, v) => { r.AccountId = v.AccountId; r.OrderId = v.OrderId; r.Symbol = v.Symbol; r.Side = v.Side; r.Volume = v.Volume; r.Price = v.Price; r.Profit = v.Profit; r.ExecutedAt = v.ExecutedAt; }, runId, token),
        TradingPosition x => Upsert(db.Positions, x, () => new PositionRow(), (r, v) => { r.AccountId = v.AccountId; r.Symbol = v.Symbol; r.NetVolume = v.NetVolume; r.AveragePrice = v.AveragePrice; r.UnrealizedProfit = v.UnrealizedProfit; }, runId, token),
        _ => throw new NotSupportedException(typeof(T).Name)
    };

    private static async Task Upsert<TRow, T>(DbSet<TRow> set, T value, Func<TRow> create, Action<TRow, T> copy, Guid runId, CancellationToken token) where TRow : ExternalRow where T : IExternalEntity
    {
        var row = await set.SingleOrDefaultAsync(x => x.Source == value.Source && x.ExternalId == value.ExternalId, token);
        if (row is null) { row = create(); row.Source = value.Source; row.ExternalId = value.ExternalId; set.Add(row); }
        copy(row, value); row.ProviderTimestamp = value.UpdatedAt; row.ReceivedAt = DateTimeOffset.UtcNow; row.RawPayloadHash = PayloadHash.Of(value); row.SyncRunId = runId;
    }
}

public static class PayloadHash
{
    public static string Of<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)))).ToLowerInvariant();
}

public static class PersistenceRegistration
{
    public static IServiceCollection AddTradingPersistence(this IServiceCollection services, string connectionString) => services
        .AddDbContext<TradingDbContext>(options => options.UseNpgsql(connectionString))
        .AddScoped<TradingRepository>();
}

