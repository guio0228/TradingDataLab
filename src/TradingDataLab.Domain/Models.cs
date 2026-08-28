namespace TradingDataLab.Domain;

public interface IExternalEntity
{
    string Source { get; }
    string ExternalId { get; }
    DateTimeOffset UpdatedAt { get; }
}

public sealed record TradingAccount(
    string Source,
    string ExternalId,
    string Group,
    string Currency,
    decimal Balance,
    decimal Equity,
    decimal Margin,
    DateTimeOffset UpdatedAt) : IExternalEntity;

public sealed record TradingSymbol(
    string Source,
    string ExternalId,
    string Description,
    int Digits,
    decimal ContractSize,
    DateTimeOffset UpdatedAt) : IExternalEntity;

public sealed record TradingOrder(
    string Source,
    string ExternalId,
    string AccountId,
    string Symbol,
    string Side,
    decimal Volume,
    decimal Price,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt) : IExternalEntity;

public sealed record TradingDeal(
    string Source,
    string ExternalId,
    string AccountId,
    string OrderId,
    string Symbol,
    string Side,
    decimal Volume,
    decimal Price,
    decimal Profit,
    DateTimeOffset ExecutedAt,
    DateTimeOffset UpdatedAt) : IExternalEntity;

public sealed record TradingPosition(
    string Source,
    string ExternalId,
    string AccountId,
    string Symbol,
    decimal NetVolume,
    decimal AveragePrice,
    decimal UnrealizedProfit,
    DateTimeOffset UpdatedAt) : IExternalEntity;

public sealed record PageResult<T>(IReadOnlyList<T> Items, string? NextCursor, DateTimeOffset ServerTime);

