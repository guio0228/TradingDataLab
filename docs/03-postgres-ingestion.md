# 03 — PostgreSQL 與冪等寫入

每個外部實體以 `(Source, ExternalId)` 建立唯一索引。重跑同一頁會更新原資料，不會新增副本。`ProviderTimestamp`、`ReceivedAt`、`RawPayloadHash` 和 `SyncRunId` 讓每筆資料可追蹤。

Repository 只負責 staging 變更，transaction 與 checkpoint 由同步引擎共同提交，避免「checkpoint 已前進但資料未寫入」。

## 練習

1. 對 orders 依帳戶與時間查詢，使用 `EXPLAIN ANALYZE` 比較有無索引。
2. 刻意移除唯一索引並重跑一頁，觀察 duplicate handling 的差異。
3. 比較 provider timestamp 與 received timestamp 分別代表什麼。

