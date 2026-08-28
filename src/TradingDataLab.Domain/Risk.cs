namespace TradingDataLab.Domain;

public sealed record RiskEvaluationContext(
    DateTimeOffset EvaluatedAt,
    IReadOnlyList<TradingAccount> Accounts,
    IReadOnlyList<TradingPosition> Positions,
    IReadOnlyList<TradingDeal> RecentDeals);

public sealed record RiskFinding(string AccountId, string Severity, string Reason, object Input, string EventKey);

public interface IRiskRule
{
    string RuleType { get; }
    IReadOnlyList<RiskFinding> Evaluate(RiskEvaluationContext context, string settingsJson);
}

