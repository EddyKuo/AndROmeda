# 23 工作區搬移紀錄與舊路徑對照

2026-12-08。整理前以 `9a6976c` 為對照點。把工作區根目錄的九個外部 repo 一起搬到 `upstream/`，文件依用途分到六個區域。整理前的文件及資料表保留，編號保留原值。文件入口可從根目錄 README 或 [docs/README.md](../README.md) 開啟。

## 其他專案搬到哪裡

以下每個舊目錄原在根目錄，搬移後未更新 commit 或上游 URL。

| 舊目錄 | 新目錄 | 固定版本 |
| --- | --- | --- |
| `rathena/` | `upstream/rathena/` | `1c33058` |
| `Hercules/` | `upstream/Hercules/` | `6af6070` |
| `openkore/` | `upstream/openkore/` | `da7c87d` |
| `roBrowserLegacy/` | `upstream/roBrowserLegacy/` | `2f9a9d6` |
| `WARP/` | `upstream/WARP/` | `9b1173e` |
| `ragnarokresearchlab.github.io/` | `upstream/ragnarokresearchlab.github.io/` | `00ae60f` |
| `open-midgard/` | `upstream/open-midgard/` | `b750963` |
| `rustnarok-client/` | `upstream/rustnarok-client/` | `a44ffce` |
| `korangar/` | `upstream/korangar/` | `639eaab` |

使用 Git 搬移及更新 `.gitmodules`，保留子模組原名稱。已有工作區換到這份版本後，可執行 `git submodule sync --recursive` 與 `git submodule update --init --recursive`。如果舊位置仍出現在工作樹，先檢查裡面是否有本機資料。 [Git 設定](../../.gitmodules) · [固定版本與更新紀錄](../research/repos.md)

## 文件舊路徑對照

| 原來的位置 | 現在去哪裡找 |
| --- | --- |
| `docs/00-*.md` | [歷史時間軸](00-ro-community-history-and-journey.md)，`docs/history/` |
| `docs/01-*.md` 至 `docs/09-*.md` | [早期研究與設計](../research/README.md#早期研究與設計)，`docs/research/foundations/` |
| `docs/10-*.md`、`11-*.md`、`16-*.md`、`17-*.md`、`version-matrix.md` | [專案狀態](../project/README.md)，`docs/project/` |
| `docs/12-*.md`、`13-*.md` | [操作手冊](../guides/README.md)，`docs/guides/` |
| 早期 `14`、`15`、`docs/18-*.md` | [歸檔索引](../archive/README.md)，`docs/archive/` |
| `docs/19-*.md` 至 `docs/22-*.md` | [開發與驗證](../development/README.md)，`docs/development/` |
| `docs/issues/` | [現行問題索引](../development/issues/README.md)，`docs/development/issues/` |
| `docs/ro-client-features/` | [現行功能紀錄](../development/ro-client-features/README.md)，`docs/development/ro-client-features/`。已於上一輪歸檔的功能仍在 `docs/archive/ro-client-features/`。 |
| `docs/clients/`、`servers/`、`bots/`、`client-research/`、`server-research/` | [研究索引](../research/README.md)，移到 `docs/research/` 下並保留原目錄名 |
| `docs/repos.md`、`docs/references.md` | [研究版本](../research/repos.md) 與 [社群來源](../research/references.md)，`docs/research/` |
| 根目錄 README 裡的上游摘要與歷史指令 | [24 早期研究摘要](../archive/24-initial-research-overview.md) |

檔名未變時，可用 `rg --files docs` 搜尋檔名。要讀整理前的檔案，可用 `git show 9a6976c:docs/12-tools-usage.md` 之類的方式回查。舊原始碼註解裡仍可能看到原路徑，依上表判讀。

## 這次同步調整與驗證

- [README](../../README.md) 指向分類入口。[CLAUDE.md](../../CLAUDE.md)、[AGENT.md](../../AGENT.md) 和 [AGENTS.md](../../AGENTS.md) 說明路徑和工作準則。專案內的 Claude skills 也更新了常用文件與指令路徑。
- Docker context、初始 SQL bind mount、封包表自動搜尋以及技能掃描與基線工具預設路徑已跟著搬移。封包搜尋仍可讀舊版工作區的根目錄結構。未改遊戲流程。 [Docker](../../server/docker-compose.yml) · [封包表搜尋](../../ro_core/src/net.cpp#L214) · [技能掃描](../../tools/testing/skill_sweep.py)
- 核對了九個子模組的 commit 及狀態。196 份 Markdown 都能從文件索引找到，掃描未發現失效的相對連結或標題錨點。Windows Release 重建協定測試後，既有測試目錄 58 項全數通過。`ro_connect_test` 在連線前成功自動載入新位置的封包表，Python 工具的預設路徑也已核對。Docker Compose 設定解析通過，build context、Dockerfile 與初始化 SQL 的路徑已確認。這次未啟動或重啟 Docker 測試服。
- 程式碼圖索引需要用根工作區重建才會採用新的 `upstream/` 路徑。本次未重建該索引。
