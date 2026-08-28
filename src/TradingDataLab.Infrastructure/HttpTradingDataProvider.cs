using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class TradingProviderOptions
{
    public const string SectionName = "TradingProvider";
    public string BaseUrl { get; set; } = "http://localhost:5101";
    public string ApiKey { get; set; } = "demo-api-key";
    public int MaxRetries { get; set; } = 3;
    public string Kind { get; set; } = "Http";
}

public sealed class HttpTradingDataProvider(HttpClient httpClient, TradingProviderOptions options) : ITradingDataProvider
{
    private string? _token;
    private DateTimeOffset _tokenExpiresAt;
    public async Task<DateTimeOffset> GetServerTimeAsync(CancellationToken token) => (await SendAsync<ServerTimeDto>("/server-time", token)).ServerTime;
    public Task<PageResult<TradingAccount>> GetAccountsAsync(ProviderQuery q, CancellationToken t) => ReadPageAsync<AccountDto, TradingAccount>("accounts", q, x => new(x.Source, x.ExternalId, x.Group, x.Currency, x.Balance, x.Equity, x.Margin, x.UpdatedAt), t);
    public Task<PageResult<TradingSymbol>> GetSymbolsAsync(ProviderQuery q, CancellationToken t) => ReadPageAsync<SymbolDto, TradingSymbol>("symbols", q, x => new(x.Source, x.ExternalId, x.Description, x.Digits, x.ContractSize, x.UpdatedAt), t);
    public Task<PageResult<TradingOrder>> GetOrdersAsync(ProviderQuery q, CancellationToken t) => ReadPageAsync<OrderDto, TradingOrder>("orders", q, x => new(x.Source, x.ExternalId, x.AccountId, x.Symbol, x.Side, x.Volume, x.Price, x.Status, x.CreatedAt, x.UpdatedAt), t);
    public Task<PageResult<TradingDeal>> GetDealsAsync(ProviderQuery q, CancellationToken t) => ReadPageAsync<DealDto, TradingDeal>("deals", q, x => new(x.Source, x.ExternalId, x.AccountId, x.OrderId, x.Symbol, x.Side, x.Volume, x.Price, x.Profit, x.ExecutedAt, x.UpdatedAt), t);
    public Task<PageResult<TradingPosition>> GetPositionsAsync(ProviderQuery q, CancellationToken t) => ReadPageAsync<PositionDto, TradingPosition>("positions", q, x => new(x.Source, x.ExternalId, x.AccountId, x.Symbol, x.NetVolume, x.AveragePrice, x.UnrealizedProfit, x.UpdatedAt), t);

    private async Task<PageResult<TDomain>> ReadPageAsync<TDto, TDomain>(string resource, ProviderQuery query, Func<TDto, TDomain> map, CancellationToken token)
    {
        var values = new Dictionary<string, string?> { ["updatedFrom"] = query.UpdatedFrom?.ToString("O"), ["updatedTo"] = query.UpdatedTo?.ToString("O"), ["cursor"] = query.Cursor, ["pageSize"] = query.PageSize.ToString() };
        var queryString = string.Join("&", values.Where(x => x.Value is not null).Select(x => $"{x.Key}={Uri.EscapeDataString(x.Value!)}"));
        var page = await SendAsync<PageDto<TDto>>($"/{resource}?{queryString}", token);
        return new(page.Items.Select(map).ToList(), page.NextCursor, page.ServerTime);
    }

    private async Task<T> SendAsync<T>(string path, CancellationToken token)
    {
        for (var attempt = 0; ; attempt++)
        {
            await EnsureSessionAsync(token);
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            try
            {
                using var response = await httpClient.SendAsync(request, token);
                if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { _token = null; continue; }
                if (IsTransient(response.StatusCode) && attempt < options.MaxRetries) { TradingTelemetry.ProviderRetries.Add(1, new KeyValuePair<string, object?>("reason", ((int)response.StatusCode).ToString())); await DelayAsync(attempt, token); continue; }
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<T>(token) ?? throw new ProviderException("Provider returned an empty body.", false);
            }
            catch (HttpRequestException ex) when (attempt < options.MaxRetries) { TradingTelemetry.ProviderRetries.Add(1, new KeyValuePair<string, object?>("reason", "connection")); await DelayAsync(attempt, token); if (attempt + 1 > options.MaxRetries) throw new ProviderException("Provider connection failed.", true, ex); }
        }
    }

    private async Task EnsureSessionAsync(CancellationToken token)
    {
        if (_token is not null && _tokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(30)) return;
        using var response = await httpClient.PostAsJsonAsync("/sessions", new { apiKey = options.ApiKey }, token);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SessionDto>(token) ?? throw new ProviderException("Login returned no token.", false);
        _token = session.AccessToken; _tokenExpiresAt = session.ExpiresAt;
    }
    private static bool IsTransient(HttpStatusCode s) => s is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests || (int)s >= 500;
    private static Task DelayAsync(int attempt, CancellationToken token) => Task.Delay(TimeSpan.FromMilliseconds(Math.Pow(2, attempt) * 200 + Random.Shared.Next(25, 150)), token);
}

public sealed class ProviderException(string message, bool isTransient, Exception? inner = null) : Exception(message, inner) { public bool IsTransient { get; } = isTransient; }
internal sealed record SessionDto(string AccessToken, DateTimeOffset ExpiresAt);
internal sealed record ServerTimeDto(DateTimeOffset ServerTime);
internal sealed record PageDto<T>(IReadOnlyList<T> Items, string? NextCursor, DateTimeOffset ServerTime);
internal sealed record AccountDto(string Source, string ExternalId, string Group, string Currency, decimal Balance, decimal Equity, decimal Margin, DateTimeOffset UpdatedAt);
internal sealed record SymbolDto(string Source, string ExternalId, string Description, int Digits, decimal ContractSize, DateTimeOffset UpdatedAt);
internal sealed record OrderDto(string Source, string ExternalId, string AccountId, string Symbol, string Side, decimal Volume, decimal Price, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
internal sealed record DealDto(string Source, string ExternalId, string AccountId, string OrderId, string Symbol, string Side, decimal Volume, decimal Price, decimal Profit, DateTimeOffset ExecutedAt, DateTimeOffset UpdatedAt);
internal sealed record PositionDto(string Source, string ExternalId, string AccountId, string Symbol, decimal NetVolume, decimal AveragePrice, decimal UnrealizedProfit, DateTimeOffset UpdatedAt);
