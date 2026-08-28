# 07 — Log、Metrics、Health Check 與部署

## 一鍵啟動

```powershell
docker compose up --build -d
docker compose ps
```

- Simulator API：<http://localhost:5101>
- Admin API：<http://localhost:5102>
- Worker health：<http://localhost:5103/health/ready>
- Prometheus：<http://localhost:9090>
- Grafana：<http://localhost:3000>（admin/admin）

Serilog 將 JSON log 寫到 stdout；欄位包含 request/correlation 資訊，Docker 以 `docker compose logs` 查詢。OpenTelemetry 將 ASP.NET Core、HTTP client、自訂 sync/risk traces 與 metrics 送往 Collector，Prometheus 再 scrape metrics。

## Windows Service

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' publish .\src\TradingDataLab.Sync.Worker -c Release -r win-x64 --self-contained false -o C:\Services\TradingDataLab
sc.exe create TradingDataLabSync binPath= "C:\Program Files\dotnet\dotnet.exe C:\Services\TradingDataLab\TradingDataLab.Sync.Worker.dll" start= auto
sc.exe start TradingDataLabSync
```

正式環境應改用受管秘密、服務帳號與可寫 log/telemetry 目的地，不把密碼放在 appsettings。

## 故障排查順序

1. 看 readiness 判斷 dependency 是否可用。
2. 以 correlation ID / sync run ID 搜尋 JSON log。
3. 在 Grafana 檢查 retry、failure、duration 與 checkpoint lag。
4. 查 sync run 的 error 與 reconciliation report，再決定 retry 或 repair。

