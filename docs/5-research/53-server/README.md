# Server 研究：跨專案彙整

這裡把兩個伺服器模擬器（rathena、Hercules）放在一起比較，並和其他專案對官方伺服器（Aegis）的觀察做交叉對照：RRL 寫的 game mechanics、openkore 從 client 端看到的伺服器行為，以及 roBrowser 在 client 端做的相容處理。

各專案的原始整理：
- [servers/rathena/](../55-upstream/556-rathena/README.md)
- [servers/hercules/](../55-upstream/557-hercules/README.md)，含 [vs-rathena.md](../55-upstream/557-hercules/vs-rathena.md)
- [research/ragnarokresearchlab/game-mechanics.md](../55-upstream/559-ragnarokresearchlab/game-mechanics.md)
- [bots/openkore/](../55-upstream/558-openkore/README.md)

## 文件

| 檔案 | 內容 |
|---|---|
| [531-architecture-comparison.md](531-architecture-comparison.md) | 兩套模擬器的程序拓撲、伺服器間協定、程式組織、建置方式與規模 |
| [532-emulator-vs-aegis.md](532-emulator-vs-aegis.md) | 模擬器和官方 Aegis 在 tick、移動、AI 等機制上的差距 |
| [533-data-config-scripting.md](533-data-config-scripting.md) | 資料庫格式、Renewal 和 pre-Renewal、設定檔、NPC script、web／api 服務 |
| [534-gaps-and-research-directions.md](534-gaps-and-research-directions.md) | 各自的缺口、文件與程式不一致的地方、可能的研究方向 |
| [535-m1b-packets-20260219.md](535-m1b-packets-20260219.md) | 自研 client 連 rathena（`PACKETVER 20260219` Main）的 M1B 封包表：login → char → map 的封包 ID、長度、欄位 offset、伺服器設定與重連注意事項 |
| [536-fourth-job-change.md](536-fourth-job-change.md) | 四轉怎麼轉：台、韓、日、iRO 的官方條件，直接轉職服務的做法，ro_server 四轉轉職官照哪些規則做 |
| [537-illusion-maps-and-gates.md](537-illusion-maps-and-gates.md) | 幻影圖和 150 級以上練功圖：入口、要不要任務、怪和經驗、哪些圖沒有等級懲罰 |
| [538-warlock-trial-rathena.md](538-warlock-trial-rathena.md) | 咒術士任務的伺服器規則：材料掉給誰、彩虹紅寶石、冰牆的方向和壽命、考場的怪 |
| [539-tower-trial.md](539-tower-trial.md) | 無限之塔試煉：RO3 公開了什麼，ro_server 的三選一強化怎麼做、數值、測了什麼 |
| [53a-refining-and-cards.md](53a-refining-and-cards.md) | 精煉和插卡：安全值、成功率、手續費、失敗會怎樣，精煉師在哪裡，插卡的條件 |
| [53b-refine-card-barter-server.md](53b-refine-card-barter-server.md) | 精煉視窗、插卡、以物易物的伺服器規則：什麼請求會被默默丟掉、結果怎麼回、哪些 NPC 開視窗、哪裡換礦石 |
| [53c-acolyte-line-facts.md](53c-acolyte-line-facts.md) | 服事系的伺服器規則：暗之障壁擋幾下、轉生術的成功率、一轉免費重置的 NPC、`gef_d01_i` 的守門人 |
| [53d-town-quest-facts.md](53d-town-quest-facts.md) | 任務腳本常踩到的規則：隱形 NPC 的 `OnTouch`、對話到一半被帶走、`isbegin_quest` 的三種數字、`TimeLimit: 4h` 是幾點 |
| [53e-names-on-items.md](53e-names-on-items.md) | 玩家自己做得出來的東西、哪些會帶玩家的名字、婚戒刻字 |
| [56-eden-quests/](../56-eden-quests/README.md) | 伊甸園的全部任務，九份：入會和教學、裝備課程、11–99 級看板、100–140 級每日任務、官方差別和玩家建議 |

## 一頁結論

1. **兩邊同出一源，現在已分化成兩套生態。** 兩者都源自 Athena → eAthena，四個程序也一樣：login 6900、char 6121、map 5121，加上一個 HTTP 服務（rathena web 8888、Hercules api 7121）。差異在以下幾處：
   - **資料庫格式**：rathena 用 YAML，Hercules 用 libconfig。
   - **擴充方式**：rathena 在原始碼內的 `src/custom/` 插入；Hercules 有 HPM 動態外掛和 pre/post hook。
   - **建置**：rathena 同時支援 autotools、CMake 和 VS；Hercules 只用 CMake 加 Conan 2。
2. **兩邊都在編譯期綁定一版 client。** rathena 預設 RE 20211103，Hercules 預設 Main 20190530。封包表大量互相借用：rathena 的 `packets_struct.hpp` 源自 Hercules。
3. **活躍度**：rathena 最新 commit 是 2026-12-01，封包定義到 Main 20250402，社群已經在用 2025 到 2026 年的 Ragexe，YAML 資料庫有 55 個 Renewal 檔。Hercules 最新 release 是 v2026.10+2，主力放在轉移到 C++20 和改造建置系統，client 支援停在 2022-10。這些是根據 repo 狀態判斷，沒有比較社群規模。
4. **和官方 Aegis 的已知差距**（RRL 和社群的說法）：
   - 官方 tick 推測是 20 ms；模擬器的怪物 AI 每 100 ms 跑一次（`MIN_MOBTHINKTIME`），計時器最小間隔 rathena 是 20 ms、Hercules 是 50 ms。
   - Aegis 是先瞬間抵達目標格、再播移動動畫，模擬器是先播動畫再抵達。
   - Aegis 伺服器端的範圍判定是方形，client 端是圓形；rathena 預設跟 Aegis 一樣用方形（見 `CIRCULAR_AREA` 的註解）。

   這些差距會影響 Fire Wall 這類高頻判定的重現程度。
