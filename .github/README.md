# .github

GitHub 使用的設定。目前只有 `workflows/`。

## 內容

- `workflows/`：兩個 GitHub Actions workflow，都只能手動觸發，見 [workflows/README.md](workflows/README.md)。

## 怎麼修改

新增 workflow 時，觸發條件維持 `workflow_dispatch`（手動）。本專案的建置和測試在本機用 `cmake` 和 `ctest` 跑，不依賴 GitHub 的建置結果。
