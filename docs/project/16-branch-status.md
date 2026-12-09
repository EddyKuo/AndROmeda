# 分支與文件狀態

2026-12-08 核對。工作區在 `feature/cooldown-fan`，整理期間另有這些提交：技能樹連線及登入畫面外框 `a000099`、免費服飾商店 `659e638`、工具說明安裝路徑 `0be4fda`、裝備視窗原版排法 `01a51bf` 與角色動畫 `a58d8f6`、商城清單 `0896e05`（記錄在 [window-chrome.md](../development/ro-client-features/window-chrome.md)、[test-shops.md](../development/ro-client-features/test-shops.md)），都還沒推到遠端。本機 `main` 查得 `395ad8a`，當時登記的 worktree 只有根工作區。現行文件及 repo 路徑見 [23 搬移紀錄](../history/23-workspace-layout-migration.md)。

## 2026-12-07 技能整合快照

下表保留上一輪核對當時的分支狀態。 [18 技能測試與文件盤點](../archive/18-skill-testing-and-docs-master.md) · [19 接手手冊](../development/19-claude-skill-handoff.md)

| 分支 | 狀態 |
| --- | --- |
| `main` | 2026-12-07 已以 `--no-ff` 合併 `feature/ro-client-skills`（整合 `skill-flow`、`skill-fx`、`skill-sweep` 全部 45 檔修改）。**尚未推到遠端**（`origin/main` 仍為 `c356a46`）。 |
| `feature/ro-client-skill-complete` | **目前文件與接手分支**。`main..af21557` 全部是文件提交，九個參考 repo 的 gitlink 與程式碼和本機 `main` 相同。 |
| `feature/ro-client-skill-flow`、`skill-fx`、`skill-sweep`、`skills` | `git branch --merged main` 列出四條分支。`git worktree list --porcelain` 仍列出 外層 worktree 資料夾的四個已登記目錄，均未標為 prunable。 |

## 文件結構狀態

- 現行活躍文件已收斂，48 份已結案的過程紀錄已移入 [docs/archive/](../archive/README.md)。
- 根據 `56e97d1` 的搬移紀錄修復 1,306 個相對連結。歷史交付進度與本輪證據見 [時間軸](../history/00-ro-community-history-and-journey.md) 和 [核對紀錄](../development/21-history-and-code-audit.md)。
- 各系統完成總覽見 [已完成的系統總表](17-client-systems.md)，工具操作見 [工具使用說明](../guides/12-tools-usage.md)，最新驗證登記見 [開發進度](11-ro-core-progress.md)。
