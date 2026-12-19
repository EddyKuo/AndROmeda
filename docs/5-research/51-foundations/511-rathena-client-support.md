# 511 rAthena client 版本支援與新封包追蹤

> 研究期間：2023-03 起持續追蹤｜最近同步：2026-12（rathena master @ `e4bde2b`）

結論：rAthena 主線已支援 2025 年 client。原始碼中最新的封包定義為 `PACKETVER_MAIN_NUM >= 20250402`；先前「2024 以後不支援」的說法是錯的。

## 原始碼實測（rathena master @ e4bde2b）

| 指標 | 值 | 位置 |
| --- | --- | --- |
| 預設 PACKETVER | `20211103` | `src/config/packets.hpp:16` |
| 最新封包定義 | `PACKETVER_MAIN_NUM >= 20250402`（barter 商店精煉欄位） | `src/map/packets.hpp:2113`、`src/map/clif.cpp:23394` |
| 次新 | `20250122`（`CZ_MOVE_ITEM_TO_PERSONAL`）、`20240502`（GM checker） | `src/map/clif_packetdb.hpp:2040-2046` |
| Hercules 對照 | 預設 `20190530`，最新 `20221024` | `upstream/Hercules/src/common/mmo.h:67` |

- 20250402 之後的 client（20250716、2026 年版）只要沒改封包格式即可直接用。
- 獨立佐證：[legacia-RO PR #61](https://github.com/mjonrest/legacia-RO/pull/61) 也查到主線無 2025-04-02 之後的封包定義。

## 論壇現況（rathena.org）

- [Client Releases 版](https://rathena.org/board/forum/99-client-releases/)：「2025-06-04_Ragexe & warp2025」957 回覆、32 萬瀏覽；另有 2026-02-19 Ragexe unpacked + WARP、WARPGATE / WARP0716（含德魯伊、2026 QoL）。
- Brynner：只要 packetver 設對就能運作（[討論串](https://rathena.org/board/topic/144862-2025-06-04_ragexe-warp2025/page/20/)）。
- WARP 主線 patch 邏輯停在 2024-08-07；2025 client 靠 [hiphop9/Warp2025](https://github.com/hiphop9/Warp2025) 或 x32dbg 手動 patch。

## ROLab「轉職後外觀仍是初心者」

- 根因：server PACKETVER 與 client exe 日期不一致，加上 bodystyle（LOOK_BODY2）處理。
- 主線 2025-12 已有 `Bodystyle logic in clif_spawn_unit`、`Fixed bodystyle on older clients`。
- ROLab 社群解法：`./configure --enable-packetver=<exe 日期>` 重編，或在 `pc.cpp` 補 `clif_changelook(sd, LOOK_BODY2, sd->status.body);`。

## 新 client 出來時，如何知道有無新封包

1. **盯上游**（成本最低）
   - `git log -- src/map/packets.hpp src/map/clif_packetdb.hpp src/map/clif.cpp`
   - rathena.org Client Releases 版（斷線、視窗壞掉的回報 = 新封包訊號）
   - roBrowserLegacy 的封包長度表、OpenKore 的各國服封包差異
2. **比對 client exe 的封包長度表**（最根本）
   - Ragexe 啟動時會註冊「封包 ID → 長度」表；用 Ghidra / IDA / x32dbg dump 新舊兩版做 diff。
   - 三種變化：新 ID（新功能）、同 ID 長度改變（最危險，會錯位）、ID 移除。
   - 欄位意義需再看 client handler 怎麼讀 buffer。
   - 格式範本：`upstream/roBrowserLegacy/src/Network/Packets/packets20xx_len_main.js`
3. **執行期偵測**
   - 打開 `src/config/packets.hpp:71` 的 `DUMP_UNKNOWN_PACKET`，未知封包寫入 `save/packet.txt`（`clif.cpp:20791` `DumpUnknown()`）。
   - 盲點：只抓 client→server（CZ_*）。server→client（ZC_*）格式變動 server 不會察覺，只能靠長度表 diff 或 client 端症狀。

### 實務流程

1. 看 rathena.org 是否已有 unpacked exe 與 WARP 支援。
2. PACKETVER 改新 client 日期重編，開 `DUMP_UNKNOWN_PACKET` 測各功能。
3. 斷線或畫面異常 → 長度表 diff 定位封包。
4. 依慣例補進 `packets.hpp`，以 `#if PACKETVER_MAIN_NUM >= <新日期>` 包起來。

## 建議研究環境

1. Server：rAthena master，`src/custom/defines_pre.hpp` 設 `#define PACKETVER 20250402`。
2. Client：rathena.org 串中的 2025-03-19 或 2025-07-16 unpacked exe，自行 WARP / Warp2025 patch。
3. 不需要 ROLab 的付費閉源包。
