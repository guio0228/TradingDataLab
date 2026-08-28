using TradingDataLab.Domain;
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
}
