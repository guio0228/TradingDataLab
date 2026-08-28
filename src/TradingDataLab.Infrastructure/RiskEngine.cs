using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class LowMarginLevelRule : IRiskRule
{
    public string RuleType => "LowMarginLevel";
    public IReadOnlyList<RiskFinding> Evaluate(RiskEvaluationContext context, string settingsJson)
    {
        var threshold = RiskSettings.ReadThreshold(settingsJson, 200m);
        return context.Accounts.Where(x => x.Margin > 0 && x.Equity / x.Margin * 100m < threshold)
            .Select(x => new RiskFinding(x.ExternalId, "Critical", $"Margin level {x.Equity / x.Margin * 100m:F2}% is below {threshold:F2}%.", new { x.Equity, x.Margin, threshold }, $"{x.ExternalId}:{x.UpdatedAt:O}")).ToList();
    }
}

public sealed class SymbolExposureRule : IRiskRule
{
    public string RuleType => "SymbolExposure";
    public IReadOnlyList<RiskFinding> Evaluate(RiskEvaluationContext context, string settingsJson)
    {
        var threshold = RiskSettings.ReadThreshold(settingsJson, 5m);
        return context.Positions.Where(x => Math.Abs(x.NetVolume) > threshold)
            .Select(x => new RiskFinding(x.AccountId, "Warning", $"{x.Symbol} net exposure {x.NetVolume} exceeds {threshold} lots.", new { x.Symbol, x.NetVolume, threshold }, $"{x.ExternalId}:{x.UpdatedAt:O}")).ToList();
    }
}

public sealed class AbnormalTradeVolumeRule : IRiskRule
{
    public string RuleType => "AbnormalTradeVolume";
    public IReadOnlyList<RiskFinding> Evaluate(RiskEvaluationContext context, string settingsJson)
    {
        var threshold = RiskSettings.ReadThreshold(settingsJson, 15m);
        return context.RecentDeals.GroupBy(x => x.AccountId).Select(x => new { AccountId = x.Key, Volume = x.Sum(d => d.Volume) }).Where(x => x.Volume > threshold)
            .Select(x => new RiskFinding(x.AccountId, "Warning", $"Five-minute trade volume {x.Volume} exceeds {threshold} lots.", new { x.Volume, threshold }, $"{x.AccountId}:{context.EvaluatedAt.UtcDateTime:yyyyMMddHHmm}")).ToList();
    }
}
internal sealed record ThresholdSettings(decimal Threshold);
internal static class RiskSettings
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    public static decimal ReadThreshold(string json, decimal fallback)
    {
        var value = JsonSerializer.Deserialize<ThresholdSettings>(json, Options)?.Threshold ?? fallback;
        return value > 0 ? value : fallback;
    }
}

public sealed class RiskEngine(TradingDbContext db, IEnumerable<IRiskRule> rules, ILogger<RiskEngine> logger)
{
    public async Task<int> EvaluateAsync(CancellationToken token)
    {
        await EnsureDefaultConfigsAsync(token);
        var accounts = await db.Accounts.AsNoTracking().Select(x => new TradingAccount(x.Source, x.ExternalId, x.Group, x.Currency, x.Balance, x.Equity, x.Margin, x.ProviderTimestamp)).ToListAsync(token);
        var positions = await db.Positions.AsNoTracking().Select(x => new TradingPosition(x.Source, x.ExternalId, x.AccountId, x.Symbol, x.NetVolume, x.AveragePrice, x.UnrealizedProfit, x.ProviderTimestamp)).ToListAsync(token);
        var since = DateTimeOffset.UtcNow.AddMinutes(-5);
        var deals = await db.Deals.AsNoTracking().Where(x => x.ExecutedAt >= since).Select(x => new TradingDeal(x.Source, x.ExternalId, x.AccountId, x.OrderId, x.Symbol, x.Side, x.Volume, x.Price, x.Profit, x.ExecutedAt, x.ProviderTimestamp)).ToListAsync(token);
        var context = new RiskEvaluationContext(DateTimeOffset.UtcNow, accounts, positions, deals);
        var configs = await db.RiskRuleConfigs.AsNoTracking().Where(x => x.Enabled).OrderByDescending(x => x.Version).ToListAsync(token);
        var alertCount = 0;
        foreach (var config in configs.GroupBy(x => x.RuleType).Select(x => x.First()))
        {
            var rule = rules.SingleOrDefault(x => x.RuleType == config.RuleType);
            if (rule is null) { logger.LogWarning("No implementation for risk rule {RuleType}", config.RuleType); continue; }
            try
            {
                foreach (var finding in rule.Evaluate(context, config.SettingsJson))
                {
                    var key = $"{rule.RuleType}:v{config.Version}:{finding.EventKey}";
                    if (await db.RiskAlerts.AnyAsync(x => x.DeduplicationKey == key, token)) continue;
                    db.RiskAlerts.Add(new() { RuleType = rule.RuleType, RuleVersion = config.Version, AccountId = finding.AccountId, Severity = finding.Severity, Reason = finding.Reason, InputJson = JsonSerializer.Serialize(finding.Input), DeduplicationKey = key });
                    alertCount++;
                    TradingTelemetry.RiskAlerts.Add(1, new("rule.type", rule.RuleType), new("severity", finding.Severity));
                }
                await db.SaveChangesAsync(token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { TradingTelemetry.RiskRuleErrors.Add(1, new KeyValuePair<string, object?>("rule.type", rule.RuleType)); logger.LogError(ex, "Risk rule {RuleType} failed; other rules continue", rule.RuleType); }
        }
        return alertCount;
    }

    private async Task EnsureDefaultConfigsAsync(CancellationToken token)
    {
        if (await db.RiskRuleConfigs.AnyAsync(token)) return;
        db.RiskRuleConfigs.AddRange(
            new() { RuleType = "LowMarginLevel", Version = 1, SettingsJson = "{\"threshold\":200}" },
            new() { RuleType = "SymbolExposure", Version = 1, SettingsJson = "{\"threshold\":5}" },
            new() { RuleType = "AbnormalTradeVolume", Version = 1, SettingsJson = "{\"threshold\":15}" });
        await db.SaveChangesAsync(token);
    }
}
