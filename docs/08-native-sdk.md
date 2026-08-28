# 08 — Windows DLL 與 P/Invoke

此章以 C ABI 隔離 C++ compiler ABI 差異。DLL 回傳明確 error code；C# 以 `SafeHandle` 確保 session 即使發生例外也會 logout。

## 建置 DLL（x64 Developer PowerShell）

```powershell
cmake -S .\native -B .\native\build -A x64
cmake --build .\native\build --config Release
Copy-Item .\native\build\Release\TradingDataNative.dll .\src\TradingDataLab.Sync.Worker\bin\Debug\net10.0\
$env:TradingProvider__Kind='Native'
& 'C:\Program Files\dotnet\dotnet.exe' run --project .\src\TradingDataLab.Sync.Worker
```

ABI 固定使用 UTF-8 輸入、固定長度 snapshot 欄位、`double` 跨邊界後轉 `decimal`，session 所有權由呼叫端釋放。

## 常見故障

- `DllNotFoundException`：DLL 不在輸出資料夾或 PATH。
- `BadImageFormatException`：C# process 與 DLL 的 x86/x64 不一致。
- `EntryPointNotFoundException`：export 名稱或 calling convention 不一致。
- native error code：由 `NativeProviderException` 保留，不應只轉成模糊訊息。
- resource leak：直接使用 `IntPtr` 容易漏掉 logout；此範例以 `SafeHandle` 防止。

