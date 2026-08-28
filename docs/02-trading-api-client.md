# 02 — 交易 API 與 SDK adapter

模擬器使用 `demo-api-key` 換取 15 分鐘 session token。所有查詢都有一致的時間範圍、cursor 與 page size。

在 request header 加入 `X-Simulate-Fault`，值可為 `timeout`、`429`、`500` 或 `disconnect`；查詢加上 `injectDuplicate=true` 可觀察重複資料。

HTTP DTO 只存在 Infrastructure，並 mapping 成 Domain model，真正 SDK 改版時風控與資料庫不會直接受影響。

## 練習

1. 把 API key 改錯，觀察 401 為何不應無限重試。
2. 將 page size 改成 5，逐步追蹤 cursor。
3. 注入 500，觀察 exponential backoff 加 jitter。

