# 上游參考 repo

這裡集中九個 Git submodule。使用主 repo 的 `.gitmodules` 與 gitlink 可還原固定版本。各 repo 的完整 hash、來源 URL、用途和對應文件見 [版本基準](../docs/5-research/501-repos.md)。

| 類別 | 資料夾 |
| --- | --- |
| 模擬器 | `rathena/`、`Hercules/` |
| 自製客戶端 | `roBrowserLegacy/`、`open-midgard/`、`rustnarok-client/`、`korangar/` |
| 無畫面客戶端、修補工具、格式研究 | `openkore/`、`WARP/`、`ragnarokresearchlab.github.io/` |

在主工作區執行 `git submodule update --init --recursive` 取用。原始碼作為唯讀參考，研究筆記在 [docs/5-research/](../docs/5-research/README.md)。

建置與產生資料時會讀 `rathena/`（測試伺服器、資料表、封包長度）、`roBrowserLegacy/`（特效與動作表、長度表比對）和 `rustnarok-client/`（使用物品的特效表）。只編譯 `ro_core` 和 client 不需要這些 submodule，缺少時長度表比對的測試會略過。
