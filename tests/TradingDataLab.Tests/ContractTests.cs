using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace TradingDataLab.Tests;

public sealed class ContractTests
{
    [Fact]
    public async Task Simulator_requires_session_and_returns_cursor_pages()
    {
        await using var factory = new WebApplicationFactory<global::Program>();
        using var client = factory.CreateClient();
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await client.GetAsync("/orders?pageSize=5", token)).StatusCode);
        var login = await client.PostAsJsonAsync("/sessions", new { apiKey = "demo-api-key" }, token);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<SessionContract>(token);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        var page = await client.GetFromJsonAsync<PageContract>("/orders?pageSize=5", token);
        Assert.Equal(5, page!.Items.Count);
        Assert.NotNull(page.NextCursor);
    }
    private sealed record SessionContract(string AccessToken, DateTimeOffset ExpiresAt);
    private sealed record PageContract(IReadOnlyList<object> Items, string? NextCursor, DateTimeOffset ServerTime);
}
