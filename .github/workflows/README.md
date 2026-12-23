# .github/workflows

`.github/` 底下只有這個資料夾。`.github/` 本身刻意不放 README.md：GitHub 會優先把 `.github/README.md` 當成 repo 首頁，蓋掉根目錄的 README。

GitHub Actions 的 workflow。兩個檔案的觸發條件都只有 `workflow_dispatch`，push 和 pull request 不會自動建置，要從 Actions 分頁手動執行。平常的建置和測試在本機用 `cmake` 和 `ctest` 完成。

- `ro-client.yml`：在 Windows 和 Ubuntu 建 `ro_client` 與 `ro_studio`（Qt 6），跑全部 `ctest`，再用 `--list-modules --check` 和 `--list-handlers --check` 確認 client 的模組與封包處理函式清單沒變。checkout 沒有 `upstream/`，所以會略過和 roBrowserLegacy 比對長度的測試。
- `ro-core.yml`：不建 client 和 Studio，在 Ubuntu、macOS、Windows 建 `ro_core` 和命令列工具（含 `ro_lub_dump`），跑 `ctest`。

修改時保留 `on: workflow_dispatch`，不要加 `push` 或 `pull_request`。本機的建置指令見 [251](../../docs/2-dev/25-programs/251-programs-overview-and-build.md)。
