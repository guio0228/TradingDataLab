using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using TradingDataLab.Domain;
using TradingDataLab.Infrastructure;
using Xunit;

namespace TradingDataLab.Tests;

public sealed class PostgresIntegrationTests
{
    [Fact]
    public async Task Migration_and_upsert_enforce_idempotency()
    {
        var token = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await postgres.StartAsync(token);
        var options = new DbContextOptionsBuilder<TradingDbContext>().UseNpgsql(postgres.GetConnectionString()).Options;
        await using var db = new TradingDbContext(options);
        await db.Database.MigrateAsync(token);
        var repository = new TradingRepository(db);
        var account = new TradingAccount("test", "1001", "demo", "USD", 100m, 90m, 10m, DateTimeOffset.UtcNow);
        await repository.UpsertAsync(new[] { account }, Guid.NewGuid(), token);
        await repository.UpsertAsync(new[] { account with { Equity = 95m } }, Guid.NewGuid(), token);
        Assert.Equal(1, await db.Accounts.CountAsync(token));
        Assert.Equal(95m, (await db.Accounts.SingleAsync(token)).Equity);
    }
}
