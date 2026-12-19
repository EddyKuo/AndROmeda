# Client 研究：跨專案彙整

這個資料夾把六個 repo 裡跟**官方 RO client（Ragexe 系列）**有關的知識放在一起比對。各專案的原始整理在：

| 角度 | 來源筆記 |
|---|---|
| 伺服器怎麼假設 client 的行為 | [servers/rathena/client-facing-notes.md](../55-upstream/556-rathena/client-facing-notes.md)、[servers/hercules/client-facing-notes.md](../55-upstream/557-hercules/client-facing-notes.md) |
| 機器人怎麼模仿或寄生官方 client | [bots/openkore/client-facing-notes.md](../55-upstream/558-openkore/client-facing-notes.md) |
| 從頭重寫一個 client | [clients/roBrowserLegacy/client-facing-notes.md](../55-upstream/551-roBrowserLegacy/client-facing-notes.md) |
| 改官方 exe 能看出的內部行為 | [clients/WARP/client-facing-notes.md](../55-upstream/552-WARP/client-facing-notes.md) |
| 逆向檔案格式、渲染和機制 | [research/ragnarokresearchlab/](../55-upstream/559-ragnarokresearchlab/README.md) |

## 文件

| 檔案 | 內容 |
|---|---|
| [521-client-landscape.md](521-client-landscape.md) | client 有哪幾條線（Main、RE、Zero、Sakray 等）、版本日期，以及各專案支援到哪個範圍 |
| [522-protocol.md](522-protocol.md) | PACKETVER、封包 ID 混淆、shuffle、從登入到進地圖的流程，以及各專案實作的對照 |
| [523-file-formats.md](523-file-formats.md) | 每種檔案格式在各專案的覆蓋程度，以及彼此說法不一致的地方 |
| [524-client-internals.md](524-client-internals.md) | exe 內部行為：clientinfo、langtype、GRF 讀取順序、lua、硬編碼表、需要的官方資源 |
| [525-rendering-and-timing.md](525-rendering-and-timing.md) | 渲染管線、相機、動畫時序，比較 RRL 的逆向結果和 roBrowser 的實作 |
| [526-gaps-and-research-directions.md](526-gaps-and-research-directions.md) | 目前沒人解開的部分、需要實測確認的矛盾，以及可以往下研究的方向 |
| [527-localization.md](527-localization.md) | kRO、iRO、tRO 的翻譯方式，以及私服用的 WARP 翻譯 patch、社群翻譯包和伺服器端多語系 |
| [528-paper-doll.md](528-paper-doll.md) | 紙娃娃系統：角色由哪些 sprite 圖層組成、錨點對齊、繪製順序、調色盤換色，以及做新遊戲時能沿用的部分 |
| [529-client-gap-review.md](529-client-gap-review.md) | 本專案與其他客戶端的實作差距、證據和 13 項接手驗收 |

## 一頁結論

1. **client 版本是一切的主軸。** 官方每支 exe 都綁定一個建置日期（例如 `2021-11-03aRagexeRE`），封包 ID、長度、欄位、混淆 key、UI 和 lua 路徑都跟著日期變。
   - 伺服器（rathena、Hercules）在**編譯期**用 `PACKETVER` 綁定其中一版。
   - roBrowserLegacy 在**執行期**依 PACKETVER 切換。
   - openkore 用**類別繼承鏈**對應不同版本，從 `Sakexe_2004_07_05a` 到 `RagexeRE_2021_11_03`。
2. **四個實作的有效版本上限都落在 2021-11 到 2022-10 附近。**

   | 實作 | 有效版本上限 |
   |---|---|
   | rathena | 預設 RE 20211103；封包定義到 Main 20250402；社群實際用 2025-06 到 2026-01 的 Ragexe（見 [version-matrix §2.1](../../1-guide/106-version-matrix.md)） |
   | Hercules | Main 20221019、RE 20211117、Zero 20221024 |
   | openkore | kRO 線到 RagexeRE_2021_11_03 |
   | roBrowser | 出站封包表到 20211103 |

   換句話說，`2021-11-03 RagexeRE` 是社群目前「四方都對得起來」的最新共同版本。
3. **封包 ID 混淆的對象只有 client 送往 map-server 的 2-byte opcode。** 三把 key 加上 LCG 遞推，演算法在 rathena、Hercules、openkore、roBrowser 四邊一致。
   - 2018-03 以後的 client 在伺服器端表格裡 key 為 0 或不加密。
   - WARP 推論 2018-03-09 之後送往 login／char 的封包也會進入混淆流程。這和伺服器端的說法需要實測確認，詳見 [522-protocol.md](522-protocol.md)。
4. **ACT 動畫的 tick 有爭議。** roBrowser 和社群工具用 25 ms，RRL 實測是 24 ms；rathena 的 `doc/mob_db.txt` 也寫「Act Editor 的 25ms 實際為 24ms」。這是目前最具體、能直接驗證的差異，見 [525-rendering-and-timing.md](525-rendering-and-timing.md)。
5. **RSM、STR、LUB、EZV 在 RRL 完全沒有文件。** 目前唯一可讀的實作在 roBrowserLegacy 的 `src/Loaders/`。官方 client 的 effect 大量硬編碼在 exe 裡，roBrowser 用 640 筆手工資料表重建，這塊是最大的空白。
6. **官方伺服器都有反外掛。** openkore README 自述所有官方服都無法使用（EAC、nProtect、CheatDefender、Frost Security）。研究可以實際連線驗證的環境，實務上只有「rathena／Hercules 私服，搭配 WARP 修補過的 exe 或 roBrowser」。
