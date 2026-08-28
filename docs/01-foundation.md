# 01 — C# 後端基礎

本章先認識 solution、project reference、依賴注入、介面、`async/await` 與 `CancellationToken`。

## 啟動

若 PowerShell 找不到 `dotnet`，本機可直接使用：

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' build TradingDataLab.slnx
```

`ITradingDataProvider` 是隔離外部 SDK 的邊界。Domain 不知道 HTTP、DLL 或 PostgreSQL，未來替換供應商時不必重寫風控規則。

## 練習

1. 為 `TradingAccount` 新增 `Leverage` 欄位。
2. 在 worker 中觀察取消程式時 `stoppingToken` 如何停止迴圈。
3. 說明為什麼金額使用 `decimal`，而非 `double`。

