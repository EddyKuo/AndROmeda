# 523 檔案格式：跨專案覆蓋與矛盾

> 初稿：2022-08（對照 RRL 與開源 loader 整理）｜2026-12-03 以實檔與最新上游重核（含 GRF `0x300` 與 RSM2）。

所有格式都是 little-endian。ACT 的版本號是 minor 在前、major 在後；GND、GAT、RSW、RSM 則是 major 在前（RRL 的說法，roBrowser 的 `src/Loaders/` 也一致）。SPR 兩方說法不同：roBrowser 是 minor 在前，RRL 寫 major 在前，見下方 §2 第 11 項。

## 1. 覆蓋矩陣

| 格式 | 用途 | RRL 文件 | roBrowserLegacy 實作 | 伺服器（rathena／Hercules） | openkore | WARP |
|---|---|---|---|---|---|---|
| GRF | 封存檔 | PAK、2.0 完整，1.2／1.3 只有佔位 | 0x200、0x300；DES 有混合與只加密 header 兩種；簽章可為 "Master of Magic" 或 "Event Horizon" | `grfio` 支援 0x01xx、0x02xx | `tools/rgz.pl`、`patch.pl` | 決定 GRF 掛載順序（見 04） |
| RGZ | 更新包 | 完整 | — | — | `tools/rgz.pl` | — |
| SPR／PAL | sprite 圖 | 1.1、2.0、2.1 完整 | 完整，用 WASM 加速；調色盤在檔尾 1024 bytes | — | — | — |
| ACT | sprite 動畫 | 2.0～2.5 完整 | 完整；delay × **25** | `ClientAttackMotion` 的說明提到 24 ms | — | — |
| GAT | 可走性 | 1.2 完整；1.3 水面旗標待研究 | type 2／4／6 標註 `???` | mapcache 工具讀取 | `gat_to_fld2.pl` 轉成 `.fld2` | — |
| GND | 地面 | 1.7～1.9 | 有 1.8、1.9 水面分支，**沒有 1.7 以前的分支** | Hercules mapcache 讀 | 新地圖的水位讀 GND 1.8 以上 | — |
| RSW | 場景 | 2.1 完整，2.2～2.6 只列差異 | 到 2.7（build ≥ 221 多一段資料） | rathena 只支援 0x104～0x205（讀水位用） | 水位讀 RSW offset 166/167/171 | 地圖天氣寫死在 `CGameMode::Initialize` |
| RSM／RSM2 | 3D 模型 | **佔位，沒有內容** | RSM1 和 RSM2（2.2 以上用絕對矩陣，2.3 有 UV 動畫） | — | — | — |
| STR／EZV | 特效動畫 | **佔位，沒有內容** | 只接受 0x94；STR 是 ezv 的二進位版（ezv 0x95） | — | — | — |
| LUB | 編譯過的 lua | **佔位，沒有內容** | Lua 5.1 bytecode（`\x1bLuaQ`），用 Wasmoon 執行 | rathena 會產生 `navi_*_krpri.lub` | — | 路徑規則見 04 |
| GR2 | Granny3D 模型 | Oodle-0、6 個 segment，內容是推測 | 交給 `granny-ro-js`（自稱已對照 `granny2.dll` 驗證） | — | — | — |
| IMF | sprite 圖層 | 1.01 結構，用途不明 | — | — | — | — |
| EBM | 公會徽章 | zlib 壓縮的 BMP | — | 伺服器收 BMP/GIF 24×24 | — | — |
| `.rrf` | 官方回放 | — | 只支援 version 5，逐 4 bytes XOR | — | — | — |
| `.fld2` | openkore 自訂格式 | — | — | — | 寬、高，加上每格 1 byte 位元旗標 | — |

細節：
- RRL：[research/ragnarokresearchlab/file-formats/](../55-upstream/559-ragnarokresearchlab/file-formats/README.md)
- roBrowser：[clients/roBrowserLegacy/loaders-and-file-formats.md](../55-upstream/551-roBrowserLegacy/loaders-and-file-formats.md)
- openkore：[bots/openkore/field-format.md](../55-upstream/558-openkore/field-format.md)

## 2. 說法不一致或需要驗證的地方

| # | 主題 | 說法 A | 說法 B | 建議驗證方式 |
|---|---|---|---|---|
| 1 | ACT interval | RRL：**24 ms**。錄影實測在 128 個 interval 時，只有 24 ms 和觀察值吻合（`rendering/animation-systems.md`） | roBrowser `src/Loaders/Action.js:60`：`readFloat() * 25`。rathena `doc/mob_db.txt`：「Act Editor 的 25ms 實際為 24ms」 | 把 roBrowser 改成 24，用長動畫和官方 client 並排錄影比對 |
| 2 | GND surface 大小 | RRL 表格寫 56 bytes | 欄位加總和 roBrowser 實作都是 40 bytes | 已由 RRL 整理 agent 交叉比對，判定 RRL 表格有誤 |
| 3 | GND 1.7 header offset | RRL：Scale 後下一欄在 16 | 依欄位計算應為 18 | 同上 |
| 4 | RSW 2.1 欄位 | RRL 表格漏列 ini、gnd、gat 檔名（各 40 bytes）以及 ≥ 1.4 的 src | roBrowser `World.js` 有讀這些欄位 | 同上 |
| 5 | GRF 2.0 file table offset | RRL 沒寫要加 header | roBrowser 用 `file_table_offset + 46` | 同上 |
| 6 | GRF 真實檔案數 | RRL：Scrambled − Seed − 7 | roBrowser：`filecount - skip - 7` | 一致，只是欄位名稱不同 |
| 7 | GAT type 2、4、6 | RRL：其他類型是否影響碰撞待研究 | roBrowser 當作可走但標 `???`；openkore `gat_to_fld2.pl` 有自己的位元對照 | 對照 openkore 的轉換表和伺服器 mapcache 的判定 |
| 8 | GAT 1.3 水面旗標 | RRL 原文寫 `0x08`，實際是高位 byte 的 `0x80`，有歧義 | — | 取 1.3 版的 GAT 實檔確認 |
| 9 | RSW 版本範圍 | rathena `grfio` 只支援 0x104～0x205 | 實際地圖已經到 2.6、2.7 | rathena 只用 RSW 讀水位；2.6 以後水面移到 GND，所以伺服器只讀 RSW 可能拿不到新地圖的水位（推論） |
| 10 | GRF 版本 | 伺服器只支援 0x1xx、0x2xx | roBrowser 支援 0x300（64-bit offset） | 已用實檔確認（2026-12-03）：2026-03 的 kRO `data.grf` 是 0x300，見下方說明 |
| 11 | SPR 版本位元組順序 | RRL：`VersionMajor` 在前（`upstream/ragnarokresearchlab.github.io/docs/file-formats/SPR.md`） | roBrowser `src/Loaders/Sprite.js`：`readUByte() / 10 + readUByte()`，minor 在前 | ro_core 照 minor 在前讀，twRO 40,171 個 SPR 都能解析，見 [SPR-PAL.md](../55-upstream/559-ragnarokresearchlab/file-formats/SPR-PAL.md) |
| 12 | RSM2（≥ 2.2）動畫節點的變換 | BrowEdit3 `browedit/components/Rsm.cpp` 的 `calcMatrix1`（2026-11-28 版）與 Korangar `upstream/korangar/src/world/model/node.rs` 的 `world_matrix`（2026-10-22 版）：節點沿父節點鏈組合；旋轉關鍵影格取代相對於父節點的 basis，位移關鍵影格是相對於父節點的位置 | roBrowser `src/Loaders/Model.js` 的 `loadRsm2`：不看父節點（`absoluteTransform`），關鍵影格疊在每個節點的絕對 3×4 變換之後 | 沒有關鍵影格時兩種算法結果相同（都是 `T(offset) × basis`）。ro_core 自 2026-12-04 起照 BrowEdit3／Korangar 實作（`ro_core/src/rsm_pose.cpp`），要用有動畫的 RSM2 和官方 client 畫面比對 |
| 13 | RSM2 放到地圖上的原點 | BrowEdit3 `RsmRenderer.cpp`：2.2 以上不平移包圍盒中心，只把 Y 翻轉 | roBrowser `Model.js`：2.2 以上也用 `-box.center`、`-box.max[1]` 平移 | ro_core 照 BrowEdit3（`map_scene.cpp` 的 `legacy_pivot` 只用在 2.2 以前） |
| 14 | RSM2 的時間單位 | Korangar `loaders/model/mod.rs`：關鍵影格與長度是影格數，用 `frame × 1000 / frames_per_second` 換成毫秒 | roBrowser 註解寫 `frameNum in RSM2; retained for API compatibility`，沒有換算 | ro_core 提供 `rsm_time_from_ms` 換算 |

**#10 的實測**（2026-12-03）：
- 檔案來源：使用者下載的 kRO client 資料包，不在本 repo 內。
- 讀 header 前 46 bytes 的結果：
  - `data.grf`（4,593,835,359 bytes，檔案時間 2026-03-20）：簽章 `Event Horizon`，版本欄（offset 42）是 `0x300`。
  - 同包的第三方 `2026.grf`（48,094,715 bytes）：簽章 `Event Horizon`，版本欄也是 `0x300`。
- 影響：
  - rathena 的 `grfio` 只收 0x01xx、0x02xx（`upstream/rathena/src/common/grfio.cpp`，見 [servers/rathena/client-facing-notes.md](../55-upstream/556-rathena/client-facing-notes.md) §6），所以 `mapcache` 工具和 map-server 的 `use_grf` 不能直接讀這一版 kRO 的 GRF。
  - 推論的做法（尚未實際操作）：先用其他工具把 `.gat`、`.rsw` 解出來，再用 `conf/grf-files.txt` 的 `data_dir` 指過去。
  - Hercules 的 `grfio` 有沒有支援 0x300，這次沒有查。

## 3. 編碼

- 官方資源路徑大量使用 CP949 韓文，例如 `유저인터페이스`、`워터`、`몸`、`머리통`。
- roBrowser 把 GRF 路徑一律當成 windows-1252 處理，等於原樣保存 CP949 的位元組。它也把路徑轉成小寫建索引，註解寫：「case insensitive in official client」（`upstream/roBrowserLegacy/docs/Encoding.md`）。
- WARP 的 patch 是以韓文字串當錨點，在 exe 裡定位硬編碼表，例如 `산타`、`결혼`、`궁수`、`머리통`。
