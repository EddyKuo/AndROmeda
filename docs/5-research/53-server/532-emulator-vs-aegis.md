# 532 模擬器與官方 Aegis 的差距

官方伺服器軟體 Aegis 沒有公開，以下觀察都是間接取得：
- RRL 的 game mechanics 文件，其中大量引用 Kokotewa、irowiki 等社群來源，原站也標註了可信度
- 模擬器原始碼註解裡對 Aegis 行為的說明
- openkore 從 client 端觀察到的官方伺服器行為

## 1. 時間與 tick

| 項目 | 官方 Aegis（推測） | 模擬器 | 依據 |
|---|---|---|---|
| 主迴圈 tick | 約 20 ms，來自無法驗證的第三方說法；irowiki 記載 Fire Wall 每秒 40～50 hit，可作為佐證 | rathena 計時器最小間隔 20 ms，Hercules 50 ms；RRL 引述「*Athena 系改成 100 ms」 | RRL `game-mechanics/02-world-state-updates.md`；`*/src/common/timer.cpp` |
| 怪物 AI | 每個 tick 都更新（推論） | 每 100 ms 跑一次（`MIN_MOBTHINKTIME`）；沒有玩家在附近的怪物每 1000 ms 跑一次 | `upstream/rathena/src/map/mob.cpp:7363` |
| 影響 | — | 高頻判定（例如 Fire Wall 的多段命中）無法完全重現，RRL 也明寫這點 | RRL `effects/fire-wall.md` |

## 2. 移動

| 項目 | 官方 Aegis | 模擬器 | 依據 |
|---|---|---|---|
| 抵達時機 | 瞬間抵達目標格，之後才播移動動畫（Kokotewa，未驗證） | 先播動畫，之後才抵達 | RRL `03-movement-and-pathfinding.md` |
| 速度單位 | 移動一格所需的毫秒數；多數怪物在 150～400 之間，不會動的怪是 1000 或 2000 | `DEFAULT_WALK_SPEED 150`，單位相同 | 同上；`mmo.hpp` |
| 尋路 | RRL 只有佔位頁 | A* 類演算法，直走成本 10、斜走 14，路徑最多 32 格 | `upstream/rathena/src/map/path.cpp` |
| 距離形狀 | Aegis 伺服器端多半是方形範圍（射程 4 等於 9×9），client 端一律是圓形 | rathena 預設和 Aegis 一樣用方形；開啟 `CIRCULAR_AREA` 會全部改成圓形，註解寫「more realistic, but not the official behaviour」 | `upstream/rathena/src/config/core.hpp` 第 33–39 行 |
| 硬直（Hit stun） | 受傷後短暫不能移動，之後沿原本的路徑繼續 | 模擬器有對應的 walkdelay 機制（推論，未逐一比對） | RRL |

## 3. 怪物 AI

- **RRL 的模型**：有限狀態機，11 個狀態，包括 `IDLE_ST`、`RMOVE_ST`、`SEARCH_ST`、`RUSH_ST`、`BERSERK_ST`、`ANGRY_ST`、`FOLLOW_ST`、`FOLLOW_SEARCH_ST`、`MOVEITEM_ST`、`ABNORMAL_ST`、`DEAD_ST`。另外有輸入／輸出事件、AI preset（至少 27 種），以及 skillset 條件（14 種 keyword）。
- **模擬器的模型**：用 mob mode 位元旗標加 `mob_skill_db` 描述怪物行為（Hercules 的 `doc/mob_db_mode_list.md`、rathena 的 `doc/mob_db_mode_list.txt`）。`ANGRY_ST` 在 Hercules 文件裡的定義，和 RRL 引述的說法一致。
- **兩邊對不上的地方**：RRL 推測「怪物死後不會真的消失，重生時保留原本的 AI 狀態」，這是純推測。模擬器是否有同樣行為，需要讀 `mob.cpp` 的 spawn 流程才能確認。

## 4. 協定層面：模擬器依賴的 client 行為

詳見 [client-research/02-protocol.md](../52-client/522-protocol.md)。和伺服器設計直接相關的有：

- char-server 收到 0x65 後，先回 4 bytes 原始 AID。
- map-server 在收到 LoadEndAck 之前，只接受 LoadEndAck。
- 寵物和怪物是靠 `pet_hair_style` 區分的。
- 新版 client 會用 web token 呼叫 HTTP API。
- 2017 年以後的 client 需要 web-server／api-server 提供 userconfig、emblem 等功能，所以這兩個服務都在模擬官方的 Web API。

## 5. 官方伺服器的運營現況（openkore 的觀察）

- 各官方服都裝了反外掛：EAC、nProtect、CheatDefender、Frost Security 或自製系統。
- 有額外的協定保護：
  - OTP
  - 密碼 Rijndael 加密
  - ROla 每個封包尾端加一個 CRC8
  - 收到 0x0A7B 封包時，openkore 會判定對方用 EAC 並直接結束
- 參考：`docs/5-research/55-upstream/558-openkore/client-facing-notes.md`
