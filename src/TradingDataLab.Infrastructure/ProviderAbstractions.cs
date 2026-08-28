using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed record ProviderQuery(DateTimeOffset? UpdatedFrom, DateTimeOffset? UpdatedTo, string? Cursor, int PageSize = 100);

public interface ITradingDataProvider
{
    Task<DateTimeOffset> GetServerTimeAsync(CancellationToken cancellationToken);
    Task<PageResult<TradingAccount>> GetAccountsAsync(ProviderQuery query, CancellationToken cancellationToken);
    Task<PageResult<TradingSymbol>> GetSymbolsAsync(ProviderQuery query, CancellationToken cancellationToken);
    Task<PageResult<TradingOrder>> GetOrdersAsync(ProviderQuery query, CancellationToken cancellationToken);
    Task<PageResult<TradingDeal>> GetDealsAsync(ProviderQuery query, CancellationToken cancellationToken);
    Task<PageResult<TradingPosition>> GetPositionsAsync(ProviderQuery query, CancellationToken cancellationToken);
}

