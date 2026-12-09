# 上游參考 repo

這裡集中九個 Git submodule。使用主 repo 的 `.gitmodules` 與 gitlink 可還原固定版本。各 repo 的完整 hash、來源 URL、用途和對應文件見 [版本基準](../docs/research/repos.md)。

| 類別 | 本機目錄 |
| --- | --- |
| 模擬器 | `rathena/`、`Hercules/` |
| 自製客戶端 | `roBrowserLegacy/`、`open-midgard/`、`rustnarok-client/`、`korangar/` |
| 無畫面客戶端、修補工具、格式研究 | `openkore/`、`WARP/`、`ragnarokresearchlab.github.io/` |

在主工作區執行 `git submodule update --init --recursive` 取用。原始碼作為唯讀參考，研究筆記在 [docs/research/](../docs/research/README.md)，更早的根目錄路徑見 [搬移紀錄](../docs/history/23-workspace-layout-migration.md)。
