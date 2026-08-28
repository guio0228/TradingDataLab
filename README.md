# TradingDataLab

一個以 C# / .NET 10 製作的交易資料同步、分析與風控教學專案。資料完全由固定規則的 MT5 風格模擬器產生，不連接真實券商。

## 你會練到什麼

- Server-side API 登入、cursor pagination、typed `HttpClient`、DTO mapping 與 retry/backoff。
- PostgreSQL、EF Core migration、索引、transaction、upsert 與 idempotency。
- Full sync、incremental overlap、backfill、durable job 與 checkpoint。
- Missing/unexpected/mismatched reconciliation 與安全 repair。
- 可版本化、可測試的風控規則及告警去重。
- JSON log、health check、OpenTelemetry、Prometheus、Grafana 與 Windows Service。
- C++ DLL、C ABI、error code、P/Invoke 與 `SafeHandle`。

## 架構

```text
Simulator.Api ──HTTP/Native adapter──> Sync.Worker ──transaction──> PostgreSQL
                                            │                           │
                                            └── RiskEngine              └── Admin.Api
                                                     │                         │
                                                     └── Risk Alerts           └── full/backfill/reconcile

All services ──OTLP──> OpenTelemetry Collector ──> Prometheus ──> Grafana
```

Domain 只放交易模型和風控介面；Infrastructure 封裝外部 provider、資料庫、同步、reconciliation、風控與 telemetry。API/Worker 是 composition root。

## 最快啟動

```powershell
docker compose up --build -d
docker compose ps
```

建立一次完整同步：

```powershell
$body = @{ entityKind='accounts'; fromTime=(Get-Date).ToUniversalTime().AddDays(-1).ToString('O'); toTime=$null; scope='all' } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri http://localhost:5102/sync/full -ContentType application/json -Body $body
```

依序對 `symbols`、`orders`、`deals`、`positions` 重複操作。用回傳的 ID 查詢 `GET /sync/runs/{id}`，並到 <http://localhost:3001> 觀察 metrics。

## 不使用 Docker 建置

目前電腦的 SDK 位於固定路徑但未加入 PATH：

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' restore TradingDataLab.slnx
& 'C:\Program Files\dotnet\dotnet.exe' test TradingDataLab.slnx
```

## 課程分支

| 分支 | 主題 | 教材 |
|---|---|---|
| `01-foundation` | C#、DI、介面與 cancellation | [01](docs/01-foundation.md) |
| `02-trading-api-client` | API、token、分頁與 retry | [02](docs/02-trading-api-client.md) |
| `03-postgres-ingestion` | PostgreSQL、索引與冪等 | [03](docs/03-postgres-ingestion.md) |
| `04-sync-engine` | full/incremental/backfill | [04](docs/04-sync-engine.md) |
| `05-reconciliation` | reconciliation 與 repair | [05](docs/05-reconciliation.md) |
| `06-risk-engine` | 可擴充風控規則 | [06](docs/06-risk-engine.md) |
| `07-operations` | observability 與部署 | [07](docs/07-operations.md) |
| `08-native-sdk` | C++ DLL 與 P/Invoke | [08](docs/08-native-sdk.md) |

每個分支都是前一章的增量，`main` 是完整解答。建議依序 checkout、閱讀教材、執行測試，再完成章末練習。

## API 索引

- Simulator：`POST /sessions`、`GET /accounts|symbols|orders|deals|positions`、`GET /openapi/v1.json`。
- Admin：`POST /sync/full|incremental|backfills`、`GET /sync/runs/{id}`。
- Reconciliation：`POST /reconciliations`、`GET /reconciliations/{id}`、`POST /reconciliations/{id}/repair`。
- Risk：`GET /risk/alerts`、`POST /risk/evaluate`。
- Health：Admin/Worker 的 `/health/live` 與 `/health/ready`。

## 安全提醒

`demo-api-key`、PostgreSQL 密碼及 Grafana 密碼只供本機教學。正式系統應使用 secrets manager、TLS、RBAC、服務帳號、資料保留政策與告警通知流程。
