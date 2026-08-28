# 05 — Data Reconciliation

Reconciliation 讀取同一時間範圍的來源與本地資料，以 external ID 與 canonical payload hash 分成：

- `Missing`：來源有、本地沒有。
- `Unexpected`：本地有、來源沒有。
- `Mismatched`：ID 相同但內容 hash 不同。

Dry-run 保存報告，不修改交易資料。Repair 只重新 upsert missing/mismatched；unexpected 可能是保留政策或來源資料刪除造成，因此不自動刪除。

## 練習

1. 手動更改一筆 order 的 price，執行 reconciliation。
2. 先看 dry-run 報告，再執行 repair。
3. 說明為什麼 reconciliation 不只比較 count。

