using TradingDataLab.Domain;
using TradingDataLab.Infrastructure;
using Xunit;

namespace TradingDataLab.Tests;

public sealed class FoundationTests
{
    [Fact]
    public void Money_uses_decimal_without_binary_rounding()
    {
        var account = new TradingAccount("sim", "1001", "demo", "USD", 0.1m + 0.2m, 0.3m, 0m, DateTimeOffset.UtcNow);
        Assert.Equal(0.3m, account.Balance);
    }

    [Fact]
    public void Low_margin_rule_reports_only_accounts_below_threshold()
    {
        var now = DateTimeOffset.UtcNow;
        var accounts = new[] { new TradingAccount("sim", "safe", "g", "USD", 1000m, 1000m, 100m, now), new TradingAccount("sim", "risky", "g", "USD", 1000m, 100m, 100m, now) };
        var findings = new LowMarginLevelRule().Evaluate(new(now, accounts, [], []), "{\"threshold\":200}");
        Assert.Single(findings);
        Assert.Equal("risky", findings[0].AccountId);
    }

    [Fact]
    public void Exposure_rule_uses_absolute_net_volume()
    {
        var now = DateTimeOffset.UtcNow;
        var positions = new[] { new TradingPosition("sim", "p1", "1001", "EURUSD", -6m, 1m, 0m, now) };
        var findings = new SymbolExposureRule().Evaluate(new(now, [], positions, []), "{\"threshold\":5}");
        Assert.Single(findings);
    }
}
