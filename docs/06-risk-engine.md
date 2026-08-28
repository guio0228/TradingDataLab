# 06 — 可維護的風控規則

`IRiskRule` 將「條件」與同步流程分離。規則讀取不可變的 `RiskEvaluationContext`，回傳 finding；`RiskEngine` 負責版本、scope、持久化、去重與錯誤隔離。

內建規則：低保證金比例、單一商品淨曝險、五分鐘異常交易量。設定存為 JSONB 且保留版本；alert 保存 rule version、輸入 JSON、原因與 deduplication key。

## 練習

1. 調高 exposure threshold，再執行 `/risk/evaluate`。
2. 重複評估，確認同一事件不重複告警。
3. 新增「單日虧損」規則，不修改 `RiskEngine`。

