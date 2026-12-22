# docs/5-research/55-upstream

九個參考專案的研究筆記，一個專案一個資料夾，編號 551～559。資料夾有編號，裡面的檔案不編號；每個資料夾的 `README.md` 是索引和總覽，多數資料夾另有 `client-facing-notes.md`，整理和本專案 client 有關的重點。

| 編號 | 資料夾 | 內容 |
| --- | --- | --- |
| 551 | [roBrowserLegacy](551-roBrowserLegacy/README.md) | 瀏覽器版 client |
| 552 | [WARP](552-WARP/README.md) | 官方 client 修改工具 |
| 553 | [open-midgard](553-open-midgard/README.md) | C++ client |
| 554 | [rustnarok-client](554-rustnarok-client/README.md) | Rust client |
| 555 | [korangar](555-korangar/README.md) | Rust client |
| 556 | [rAthena](556-rathena/README.md) | 伺服器 |
| 557 | [Hercules](557-hercules/README.md) | 伺服器 |
| 558 | [OpenKore](558-openkore/README.md) | 自動化 client |
| 559 | [Ragnarok Research Lab](559-ragnarokresearchlab/README.md) | 檔案格式與官方行為 |

## 從哪裡開始看

先開對應專案資料夾的 `README.md`。原始碼在 repo 根目錄的 `upstream/`（Git submodule），固定的 commit 見 [501](../501-repos.md)。

## 怎麼修改

- 筆記寫的是參考專案在固定 commit 的樣子。submodule 更新後，重新核對筆記裡引用的檔案和行號。
- 新增一個專案時，開一個 `55N-名稱/` 資料夾並附 `README.md`，同時加進 [5 研究](../README.md) 的 55 表格和這份清單。資料夾內的檔名不加編號。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [501 參考專案的版本](../501-repos.md)
- [upstream/README.md](../../../upstream/README.md)
