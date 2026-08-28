# 04 — Full、Incremental 與 Backfill

Admin API 只建立 durable job；Worker 才執行外部查詢。多個 Worker 競爭同一工作時，以條件式 update 保證只有一個成功 claim。

- Full sync 從指定起點完整讀取。
- Incremental sync 從 checkpoint 往前五分鐘讀取，以 overlap 捕捉延遲資料。
- Backfill 使用獨立 cursor，可失敗續跑但不推進正常同步 checkpoint。

每頁的資料與 checkpoint 在同一 transaction 提交。收到停止訊號後，完成中的 database operation 會被 cancellation token 中止，未 commit 的頁面可安全重跑。

## 練習

1. 同一個 full sync 執行兩次，確認筆數不會翻倍。
2. 在第二頁中止 Worker，再啟動並觀察續跑。
3. 解釋 backfill 為何不應更新 incremental checkpoint。

