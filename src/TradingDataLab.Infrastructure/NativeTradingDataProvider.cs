using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using TradingDataLab.Domain;

namespace TradingDataLab.Infrastructure;

public sealed class NativeTradingDataProvider : ITradingDataProvider, IDisposable
{
    private readonly NativeSessionHandle _session;
    public NativeTradingDataProvider(TradingProviderOptions options)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("The training native SDK chapter requires Windows.");
        var code = NativeMethods.Login(options.ApiKey, out _session!);
        if (code != NativeError.Success) throw new NativeProviderException(code, "Native SDK login failed.");
    }
    public Task<DateTimeOffset> GetServerTimeAsync(CancellationToken token) => Task.FromResult(DateTimeOffset.UtcNow);
    public Task<PageResult<TradingAccount>> GetAccountsAsync(ProviderQuery query, CancellationToken token)
    {
        if (query.Cursor is not null) return Task.FromResult(Empty<TradingAccount>());
        var code = NativeMethods.GetAccountSnapshot(_session, "1001", out var snapshot);
        if (code != NativeError.Success) throw new NativeProviderException(code, "Could not read account snapshot.");
        var updated = DateTimeOffset.FromUnixTimeMilliseconds(snapshot.UpdatedUnixMilliseconds);
        IReadOnlyList<TradingAccount> items = (!query.UpdatedFrom.HasValue || updated >= query.UpdatedFrom) && (!query.UpdatedTo.HasValue || updated <= query.UpdatedTo)
            ? [new("native-sdk", snapshot.AccountId, snapshot.Group, snapshot.Currency, (decimal)snapshot.Balance, (decimal)snapshot.Equity, (decimal)snapshot.Margin, updated)] : [];
        return Task.FromResult(new PageResult<TradingAccount>(items, null, DateTimeOffset.UtcNow));
    }
    public Task<PageResult<TradingSymbol>> GetSymbolsAsync(ProviderQuery q, CancellationToken t) => Task.FromResult(Empty<TradingSymbol>());
    public Task<PageResult<TradingOrder>> GetOrdersAsync(ProviderQuery q, CancellationToken t) => Task.FromResult(Empty<TradingOrder>());
    public Task<PageResult<TradingDeal>> GetDealsAsync(ProviderQuery q, CancellationToken t) => Task.FromResult(Empty<TradingDeal>());
    public Task<PageResult<TradingPosition>> GetPositionsAsync(ProviderQuery q, CancellationToken t) => Task.FromResult(Empty<TradingPosition>());
    public void Dispose() => _session.Dispose();
    private static PageResult<T> Empty<T>() => new([], null, DateTimeOffset.UtcNow);
}

public enum NativeError { Success = 0, InvalidApiKey = 1, InvalidSession = 2, AccountNotFound = 3, InvalidArgument = 4 }
public sealed class NativeProviderException(NativeError error, string message) : Exception($"{message} Native error: {error} ({(int)error}).") { public NativeError Error { get; } = error; }

internal sealed class NativeSessionHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    private NativeSessionHandle() : base(true) { }
    protected override bool ReleaseHandle() => NativeMethods.Logout(handle) == NativeError.Success;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
internal struct NativeAccountSnapshot
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string AccountId;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Group;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)] public string Currency;
    public double Balance;
    public double Equity;
    public double Margin;
    public long UpdatedUnixMilliseconds;
}

internal static class NativeMethods
{
    private const string Library = "TradingDataNative";
    [DllImport(Library, EntryPoint = "tdl_login", CallingConvention = CallingConvention.Cdecl)] internal static extern NativeError Login([MarshalAs(UnmanagedType.LPUTF8Str)] string apiKey, out NativeSessionHandle session);
    [DllImport(Library, EntryPoint = "tdl_logout", CallingConvention = CallingConvention.Cdecl)] internal static extern NativeError Logout(nint session);
    [DllImport(Library, EntryPoint = "tdl_get_account_snapshot", CallingConvention = CallingConvention.Cdecl)] internal static extern NativeError GetAccountSnapshot(NativeSessionHandle session, [MarshalAs(UnmanagedType.LPUTF8Str)] string accountId, out NativeAccountSnapshot snapshot);
}
