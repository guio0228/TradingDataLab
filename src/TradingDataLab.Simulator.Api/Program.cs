using System.Collections.Concurrent;
using Serilog;
using Serilog.Formatting.Json;
using TradingDataLab.Domain;
using TradingDataLab.Infrastructure;
using TradingDataLab.Simulator.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((_, configuration) => configuration.Enrich.FromLogContext().WriteTo.Console(new JsonFormatter()));
builder.Services.AddTradingObservability("TradingDataLab.Simulator.Api");
builder.Services.AddSingleton<SimulatorStore>();
builder.Services.AddSingleton<SessionStore>();
var app = builder.Build();
app.UseSerilogRequestLogging();

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/sessions") || context.Request.Path.StartsWithSegments("/openapi") || context.Request.Path == "/")
    {
        await next();
        return;
    }
    var sessions = context.RequestServices.GetRequiredService<SessionStore>();
    var bearer = context.Request.Headers.Authorization.ToString();
    if (!bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) || !sessions.IsValid(bearer[7..]))
    {
        await Results.Json(new ApiError("unauthorized", "Session token is missing or expired."), statusCode: 401).ExecuteAsync(context);
        return;
    }
    var fault = context.Request.Headers["X-Simulate-Fault"].ToString().ToLowerInvariant();
    if (fault == "timeout") await Task.Delay(TimeSpan.FromSeconds(10), context.RequestAborted);
    if (fault == "429") { context.Response.Headers.RetryAfter = "1"; context.Response.StatusCode = 429; return; }
    if (fault == "500") { await Results.Json(new ApiError("temporary_failure", "Injected server error."), statusCode: 500).ExecuteAsync(context); return; }
    if (fault == "disconnect") { context.Abort(); return; }
    await next();
});

app.MapGet("/", () => Results.Ok(new { service = "TradingDataLab.Simulator.Api", status = "ready", docs = "/openapi/v1.json" }));
app.MapPost("/sessions", (LoginRequest request, SessionStore sessions) => request.ApiKey == "demo-api-key"
    ? Results.Ok(sessions.Create()) : Results.Json(new ApiError("invalid_api_key", "Use demo-api-key for this training API."), statusCode: 401));
app.MapGet("/server-time", () => Results.Ok(new { serverTime = DateTimeOffset.UtcNow }));
app.MapGet("/accounts", (HttpRequest request, SimulatorStore store) => Page(request, store.Accounts));
app.MapGet("/symbols", (HttpRequest request, SimulatorStore store) => Page(request, store.Symbols));
app.MapGet("/orders", (HttpRequest request, SimulatorStore store) => Page(request, store.Orders));
app.MapGet("/deals", (HttpRequest request, SimulatorStore store) => Page(request, store.Deals));
app.MapGet("/positions", (HttpRequest request, SimulatorStore store) => Page(request, store.Positions));
app.MapGet("/openapi/v1.json", () => Results.Json(OpenApiDocument.Create()));
app.Run();

static IResult Page<T>(HttpRequest request, IReadOnlyList<T> source) where T : IExternalEntity
{
    var from = ParseDate(request.Query["updatedFrom"].ToString());
    var to = ParseDate(request.Query["updatedTo"].ToString());
    var offset = int.TryParse(request.Query["cursor"], out var parsedOffset) ? Math.Max(parsedOffset, 0) : 0;
    var size = int.TryParse(request.Query["pageSize"], out var parsedSize) ? Math.Clamp(parsedSize, 1, 500) : 100;
    var filtered = source.Where(x => (!from.HasValue || x.UpdatedAt >= from) && (!to.HasValue || x.UpdatedAt <= to))
        .OrderBy(x => x.UpdatedAt).ThenBy(x => x.ExternalId).ToList();
    var items = filtered.Skip(offset).Take(size).ToList();
    if (request.Query["injectDuplicate"] == "true" && items.Count > 0) items.Add(items[0]);
    var next = offset + size < filtered.Count ? (offset + size).ToString() : null;
    return Results.Ok(new PageEnvelope<T>(items, next, DateTimeOffset.UtcNow));
}
static DateTimeOffset? ParseDate(string value) => DateTimeOffset.TryParse(value, out var parsed) ? parsed : null;
public partial class Program;

namespace TradingDataLab.Simulator.Api
{
    public sealed record LoginRequest(string ApiKey);
    public sealed record SessionResponse(string AccessToken, DateTimeOffset ExpiresAt);
    public sealed record ApiError(string Code, string Message);
    public sealed record PageEnvelope<T>(IReadOnlyList<T> Items, string? NextCursor, DateTimeOffset ServerTime);

    public sealed class SessionStore
    {
        private readonly ConcurrentDictionary<string, DateTimeOffset> _tokens = new();
        public SessionResponse Create() { var token = $"session-{Guid.NewGuid():N}"; var expires = DateTimeOffset.UtcNow.AddMinutes(15); _tokens[token] = expires; return new(token, expires); }
        public bool IsValid(string token) => _tokens.TryGetValue(token, out var expires) && expires > DateTimeOffset.UtcNow;
    }

    public sealed class SimulatorStore
    {
        public IReadOnlyList<TradingAccount> Accounts { get; }
        public IReadOnlyList<TradingSymbol> Symbols { get; }
        public IReadOnlyList<TradingOrder> Orders { get; }
        public IReadOnlyList<TradingDeal> Deals { get; }
        public IReadOnlyList<TradingPosition> Positions { get; }
        public SimulatorStore()
        {
            var start = DateTimeOffset.UtcNow.AddHours(-2);
            Accounts = [new("mt5-simulator", "1001", "retail-usd", "USD", 10_000m, 10_420m, 1_200m, start.AddMinutes(90)), new("mt5-simulator", "1002", "vip-usd", "USD", 50_000m, 46_000m, 24_000m, start.AddMinutes(92)), new("mt5-simulator", "1003", "retail-usd", "USD", 8_000m, 8_030m, 800m, start.AddMinutes(94))];
            Symbols = [new("mt5-simulator", "EURUSD", "Euro vs US Dollar", 5, 100_000m, start), new("mt5-simulator", "XAUUSD", "Gold vs US Dollar", 2, 100m, start)];
            Orders = Enumerable.Range(1, 30).Select(i => new TradingOrder("mt5-simulator", $"O{i:0000}", $"100{(i % 3) + 1}", i % 2 == 0 ? "EURUSD" : "XAUUSD", i % 2 == 0 ? "Buy" : "Sell", i % 5 == 0 ? 10m : 0.1m * ((i % 4) + 1), i % 2 == 0 ? 1.08m + i / 10000m : 2300m + i, "Filled", start.AddMinutes(i), start.AddMinutes(i + 1))).ToList();
            Deals = Orders.Select((o, i) => new TradingDeal(o.Source, $"D{i + 1:0000}", o.AccountId, o.ExternalId, o.Symbol, o.Side, o.Volume, o.Price, (i % 7 - 3) * 12.5m, o.CreatedAt.AddSeconds(5), o.UpdatedAt)).ToList();
            Positions = [new("mt5-simulator", "P1001-EURUSD", "1001", "EURUSD", 1.2m, 1.082m, 420m, start.AddMinutes(95)), new("mt5-simulator", "P1002-XAUUSD", "1002", "XAUUSD", 12m, 2320m, -4000m, start.AddMinutes(96)), new("mt5-simulator", "P1003-EURUSD", "1003", "EURUSD", -0.4m, 1.087m, 30m, start.AddMinutes(97))];
        }
    }

    internal static class OpenApiDocument
    {
        public static object Create() => new { openapi = "3.0.1", info = new { title = "MT5-style Training API", version = "v1" }, paths = new Dictionary<string, object> { ["/sessions"] = new { post = new { summary = "Exchange API key for token" } }, ["/accounts"] = Get("Query accounts"), ["/symbols"] = Get("Query symbols"), ["/orders"] = Get("Query orders"), ["/deals"] = Get("Query deals"), ["/positions"] = Get("Query positions") } };
        private static object Get(string summary) => new { get = new { summary, parameters = new[] { "updatedFrom", "updatedTo", "cursor", "pageSize" } } };
    }
}
