# 526 缺口、待驗證事項與可能的研究方向

以下是彙整各專案資料後列出的候選方向，**彼此並列、沒有排優先順序**。

## A. 沒有人解開，或只有單一實作的部分

| 主題 | 現況 | 唯一或主要來源 |
|---|---|---|
| RSM／RSM2 格式 | RRL 沒有文件 | roBrowser `src/Loaders/Model.js` |
| STR／EZV 特效 | RRL 沒有文件；roBrowser 只支援 0x94 | roBrowser `src/Loaders/Str.js` |
| exe 內硬編碼的特效表現 | 640 筆手工資料表，作者自述「清單未完成、缺音效資訊」 | roBrowser `src/DB/Effects/EffectTable.js` |
| GR2 的 Oodle-0 | 目前沒有不依賴 `granny2.dll` 的公開規格 | `granny-ro-js`（外部專案） |
| 尋路 | RRL 只有佔位頁 | 伺服器 `path.cpp`／`path.c` 和 openkore 的 `.fld2` 路徑演算法可以參照 |
| GAT 地形 type 2/4/6、1.3 水面旗標 | 意義未定 | 三方各自處理 |
| 新版 client 的 UI 和封包 | roBrowser 的 `ZC_UI_OPEN` 只做了 7、8、10；char 的 captcha、改名、換欄位沒做；19 處出站封包的 64-bit 欄位寫 0 | `known-issues-and-review.md` |
| 2022 年以後的 client | Hercules 停在 2022-10，roBrowser 和 openkore 停在 2021-11 | — |
| 加密的 WARP patch | 5 個 `.ejs` 看不到實作，例如 `RestoreClientInfo`、`HidePacketsFromPEEK` | — |

## B. 需要實測確認的矛盾

1. ACT interval 是 24 ms 還是 25 ms（見 [05](525-rendering-and-timing.md)）。
2. 2018-03 以後送往 login／char 的封包是否真的混淆（WARP 的推論和伺服器端的說法不同，見 [02](522-protocol.md) §3）。
3. 混淆最早從哪個 client 日期開始：Hercules 和 roBrowser 說 2010-11-23，rathena 和 WARP 說 2011-08-17。
4. `DATA.INI` 的優先順序：數字小的優先，還是後掛上的優先。
5. 相機距離常數怎麼換算（WARP 的 230／400、RRL 的 normalized 值、roBrowser 的 1 到 5 倍率）。
6. RRL 表格的錯誤（GND surface 大小、RSW 漏列的欄位），可以回報給原站。

## C. 可能的研究方向

| 方向 | 做法 | 可以利用的現有資源 |
|---|---|---|
| a. 建一個可重現的本地研究環境 | rathena 用 `PACKETVER 20211103`，關掉 obfuscation；client 端選 roBrowser，或用 WARP 修補過的 2021-11-03 RagexeRE。四方在協定上都能對齊 | `servers/rathena/build-and-run.md`、`clients/roBrowserLegacy/build-run-test.md`、`clients/WARP/usage.md` |
| b. 補 RSM、STR 的格式文件 | 以 roBrowser loader 為底，對照實際檔案，補齊 RRL 的空白 | roBrowser `src/Loaders/` |
| c. 從 exe 抽出特效表 | 用 WARP 的 pattern scan 定位 effect 表，再和 roBrowser 的 `EffectTable.js` 比對 | WARP `Scripts/`、`Extensions/` |
| d. 做 PACKETVER 對照工具 | Hercules 的 `packets_struct.h` 在編譯期保證和長度表一致，可以拿它當標準答案，交叉檢查 roBrowser `PacketStructure.js` 和 openkore `recvpackets` 的欄位 | Hercules `src/map/packets_struct.h`、`src/common/packets/` |
| e. 補 2022 年以後的 client 支援 | 目前的上限是 Hercules 的 20221019；rathena 的封包定義到 20250402，社群用 2025-07-16、2026-01-07 client 時，表情 `0x0be9`、倉庫 0x0C20/0x0C21 等封包還沒處理（見 [version-matrix §2.1](../../1-guide/106-version-matrix.md)）；要補長度表、新封包和 msgstringtable | rathena 新條件、WARP 的 2024–2026 validate 條件 |
| f. 驗證渲染管線 | 依 RRL 的逆向公式，在 roBrowser 裡做 A/B 開關，和官方 client 截圖比對 | RRL `rendering.md`、roBrowser `src/Renderer/` |

## D. 法律與倫理注意

- 官方伺服器都有反外掛，openkore 自述目前都無法使用。修改 client 或連線官方伺服器，可能違反各營運商的服務條款。上面的研究方向都預設在私服或本機環境進行。
- 官方 client 的資源（GRF、exe）有版權，不包含在這些 repo 裡。
