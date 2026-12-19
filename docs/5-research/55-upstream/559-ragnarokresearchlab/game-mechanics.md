# Game Mechanics（伺服器端機制）

來源：`docs/game-mechanics/`（`01-index.md`、`02-world-state-updates.md`、`03-movement-and-pathfinding.md`、`04-creature-ai.md`、`effects/index.md`、`effects/fire-wall.md`）

範圍：**只涵蓋 classic（pre-Renewal）**，Renewal 變動太頻繁不追。描述的是官方 zone server（Aegis）的行為推測。

---

## 1. World State Updates（`02-world-state-updates.md`）

### Server tick rate：推測 **20 ms**

- 第三方（Ragnarok Travels 網站，無可驗證來源）：官方伺服器每 20 ms 跑一輪；*Athena 系改成 100 ms（某些更慢），CPU 省 5 倍以上，但 Fire Wall 等行為因此無法 100% 重現
- 佐證：
  - Hercules：`MIN_MOBTHINKTIME` 怪物 AI 至少 100 ms；`MIN_ELETHINKTIME` 元素精靈也至少 100 ms
  - irowiki：Fire Wall 每秒約 40～50 hit → 需要 ≥ 50 次/秒更新 → 20 ms 合理

### 效能降級（原站標 caution：推測）

推測官方沒有特別的過載對策，WoE 等高壓情境時直接變慢。

### Timer 粒度

Windows 系統時鐘約 15 ms 一跳（`Sleep` 文件），50 Hz 空迴圈實測會出現 44 ms、31 ms 之類延遲；Linux（1 ms 時鐘）則穩定在 ~20 ms。對遊戲實際影響難以判斷。

### 每輪模擬步驟（最小範例）

1. 處理進出訊息（**佔位**）
2. 更新所有已載入地圖與 instance
   - 排程事件：WoE 狀態轉換、城堡經濟更新、寶箱重生、instance／PVP／BG 的定時事件
   - 即時事件：怪物重生（至少每 frame 一次）
3. NPC script handler：跳過等待輸入者 → 其他推進若干步 → 回收完成／取消者 → 處理產生的事件
4. 更新 game actors：怪物、物品、技能、玩家（戰鬥、掉落、施法／移除）
5. 跨伺服器與資料庫溝通（**佔位**）

---

## 2. 移動與尋路（`03-movement-and-pathfinding.md`）

### 移動速度（原站標 caution：未驗證）

- 單位：**移動到相鄰 tile 所需毫秒**
- 應理解為「移動到下一格**之後**的延遲」：

> Aegis 上你瞬間抵達目標格，然後才播放移動動畫；模擬器是先播動畫、後抵達（Kokotewa）

| 生物 | 速度 (ms) | 感受 |
|---|---|---|
| Red Plant | 2000 | 不動（bug 時極慢） |
| Pupa | 1000 | 不動（bug 時很慢） |
| Zombie | 400 | 慢 |
| Osiris | 100 | 很快 |
| Treasure Box | 0 | 完全不能動 |

統計（原站標需審查）：多數 150～400 ms；不動的生物用 1000 或 2000。不動生物技術上仍可依速度移動，幾乎肯定是 bug。

### 尋路

**佔位，無內容。**

### Hit Stun

受傷後通常短暫不能移動（Endure 等 aura 可免疫），之後沿預先算好的路徑繼續，除非被 knockback 改了位置。

---

## 3. 怪物 AI 與技能組（`04-creature-ai.md`）

### 行為模型

- 類別：移動（隨機走、跟隨 parent、追擊）、戰鬥（受擊／施法反應、選目標含 AOI 判定）、撿物
- 一組狀態轉移 = **AI preset**，指派給生物，可動態替換（boss「狂暴」大概就是換 preset）
- 另有：**skillset**（每種怪的技能使用規則）、**NPC events**（一般 NPC 用同一框架，但只有少量狀態、沒有轉移，永遠 Idle）

### FSM：AI 狀態

| State ID | 意義 | 說明 |
|---|---|---|
| `ABNORMAL_ST` | 異常 | 受控場效果無法正常行動 |
| `ANGRY_ST` | 激怒 | 攻擊／追擊，用替代行為集（被打後切換） |
| `BERSERK_ST` | 攻擊中 | 在範圍內攻擊目標 |
| `DEAD_ST` | 死亡 | 從地圖移除，等重生 |
| `FOLLOW_SEARCH_ST` | 跟隨中掃描 | 跟隨 parent 時在 AOI 找目標 |
| `FOLLOW_ST` | 跟隨 | 跟隨 parent 移動 |
| `IDLE_ST` | 閒置 | 預設 |
| `MOVEITEM_ST` | 撿物 | 走向物品 |
| `RMOVE_ST` | 漫步 | 非戰鬥隨機走 |
| `RUSH_ST` | 追擊 | 追玩家準備攻擊 |
| `SEARCH_ST` | 掃描 | 監看 AOI 找目標 |

來源：Kokotewa RO database。`ANGRY_ST` 說明（Hercules `doc/mob_db_mode_list.md`）：這類怪有額外的 follow/angry 狀態，被打後改用一般狀態；新狀態用來區分「被打前／被打後」的技能組；follow 時會自動切換到最近的角色。

### Input / Output 事件（原站標 caution：推測）

事件是 FSM 的輸入，狀態轉移發出輸出事件。有證據顯示**輸出事件在狀態轉移實際執行前就發出**：

> 怪物其實不會死，只是暫時從地圖移除；回到地圖時 AI 維持原狀態。例如原本對某玩家主動的怪在其附近重生，仍會主動攻擊（Kokotewa blog）

推論流程：死亡移除 → 重生計時到 → 以原 AI 狀態復活（輸出事件觸發）→ 出生在玩家旁 → 玩家接近觸發輸入 → 立即攻擊、切換狀態 → 「idle」輸出永遠沒到。**純屬推測。**

#### Input events

| ID | 說明 | 範圍 |
|---|---|---|
| `ARENASTART_IN` | 某 arena（PVP）事件開始（?） | NPC |
| `ARRIVEDAT_ITEM_IN` | 抵達要撿的物品位置 | MOB |
| `ATTACKED_IN` | 被攻擊（被玩家？） | MOB |
| `CHANGE_NORMALST_IN` | 控場效果全部解除 | MOB |
| `CHARACTER_ATTACKSIGHT_IN` | 玩家進入攻擊範圍（自己走進來？） | MOB |
| `CHARACTER_INATTACKSIGHT_IN` | 怪抵達目標，進入攻擊範圍 | MOB |
| `CHARACTER_INSIGHT_IN` | 玩家進入 AOI | MOB |
| `CLICK_IN` | NPC 被點擊 | NPC |
| `DEADSTATE_TIMEOUT_IN` | 重生計時到 | MOB |
| `DESTINATION_ARRIVED_IN` | 抵達最近一次移動目的地 | MOB |
| `ENEMY_INATTACKSIGHT_IN` | 目標在攻擊範圍內 | MOB |
| `ENEMY_OUTATTACKSIGHT_IN` | 目標在攻擊範圍外（仍在 AOI） | MOB |
| `ENEMY_OUTSIGHT_IN` | 目標離開 AOI | MOB |
| `ENERGY_RECHARGED_IN` | 能量回滿（?） | MOB |
| `FRIEND_ATTACKED_IN` | AOI 內同伴被攻擊 | MOB |
| `G_CHARACTER_ATTACKSIGHT_IN` | 玩家進入 WoE 守衛攻擊範圍（?） | MOB |
| `G_CHARACTER_INSIGHT_IN` | 玩家進入 WoE 守衛 AOI（?） | MOB |
| `ITEM_INSIGHT_IN` | AOI 內發現可撿物品 | MOB |
| `LOWERLEVEL_INSIGHT_IN` | AOI 內發現可攻擊目標（低等玩家？） | MOB |
| `MAGIC_LOCKON_IN` | 偵測到以自己為目標的施法 | MOB |
| `MILLI_ATTACKED_IN` | 被近戰攻擊 | MOB |
| `MOVE_END_POS_IN` | 移動抵達 | MOB |
| `MOVE_RANDOM_END_IN` | 隨機移動延遲計時器將重設 | MOB |
| `MOVE_START_IN` | 即將開始移動 | MOB |
| `MYOWNER_ATTACKED_IN` | parent 被攻擊 | MOB |
| `MYOWNER_OUTSIGHT_IN` | parent 離開 AOI | MOB |
| `NEAREST_CHARACTER_IN` | 最近玩家更新 | MOB |
| `TARGET_ITEM_DISAPPEAR_IN` | 目標物品消失 | MOB |
| `TOUCHED_IN` | 玩家踩上或貼近 NPC | NPC |
| `TOUCHED2_IN` | 玩家或隊友踩上／貼近（?） | NPC |
| `TOUCHEDNPC_IN` | 其他 NPC 踩上／貼近（?） | NPC |
| `WAIT_END_IN` | 隨機移動延遲計時結束 | MOB |

#### Output events

| ID | 說明 | 範圍 |
|---|---|---|
| `CALL_ARENASTART_OUT` | 開始 arena（?） | NPC |
| `CALL_CLICKEVENT_OUT` | 觸發 `OnClick` | NPC |
| `CALL_TOUCHEVENT_OUT` | 觸發 `OnTouch` | NPC |
| `CALL_TOUCHEVENT2_OUT` | 觸發 `OnTouch2` | NPC |
| `CALL_TOUCHNPCEVENT_OUT` | 觸發 `OnTouchNPC` | NPC |
| `CHANGE_ENEMY_OUT` | 嘗試換目標 | MOB |
| `CHANGE_NORMALST_OUT` | 回到 Idle | MOB |
| `EXPEL_OUT` | 追擊攻擊範圍外的目標 | MOB |
| `MOVE_RANDOM_START_OUT` | 開始隨機走 | MOB |
| `MOVE_START_OUT` | 開始走（NPC 用？） | NPC |
| `MOVETO_ITEM_OUT` | 走向物品 | MOB |
| `MOVETO_MYOWNER_OUT` | 走向 parent | MOB |
| `NONE_OUT` | 無動作（dummy?） | MOB |
| `PICKUP_ITEM_OUT` | 撿物 | MOB |
| `REVENGE_ENEMY_OUT` | 攻擊範圍內敵人 | MOB |
| `REVENGE_RANDOM_OUT` | 攻擊範圍內隨機敵人 | MOB |
| `SEARCH_OUT` | 開始掃描 AOI | MOB |
| `STOP_AND_CLICKEVENT_OUT` | 停止移動再觸發 `OnClick`？ | NPC |
| `STOP_MOVE_OUT` | 停止移動、丟棄路徑 | MOB |
| `TRADE_START_OUT` | 開商店視窗？ | NPC |
| `TRY_REVIVAL_OUT` | 嘗試重生（會失敗嗎？） | MOB |
| `WAIT_START_OUT` | 開始隨機走延遲計時 | MOB |

「範圍」是原站為方便閱讀加的，遊戲內沒這區分。

### AI Presets

至少 27 種 archetype（Hercules `doc/mob_db_mode_list.md` 的 Aegis mob types）；每種怪的 preset 可查 Kokotewa DB。原站不列完整清單。

### Skillset（技能使用規則）

必要欄位：Creature ID、Input State ID（如 `IDLE_ST`）、Skill ID、Level、Chance、Cast Time、Delay。
選用：可否被打斷（傷害或 Dispel）、觸發後切換的 AI preset、是否送 emote/聊天、emote/訊息 ID、條件 keyword、條件值。

- Emote 在施法**結束時**觸發；被打斷時是否觸發未知
- Monster Talk：`data/monster_talk_table.xml` 存怪物台詞；似乎已停用，官方是否曾開啟不明

#### 條件 keyword

| Keyword | 運算 | 值 | 意義 | 例 |
|---|---|---|---|---|
| `IF_ALCHEMIST` | — | — | 召喚植物的替代技能組 | Marine Sphere: Self Destruct |
| `IF_COMRADECONDITION` | `===` | Effect ID | 同伴有某狀態 | Chepet: Status Recovery |
| `IF_COMRADEHP` | `<=` | 數值 | 同伴 HP% 低於 | Angeling: Heal |
| `IF_ENEMYCOUNT` | `>=` | 數值 | 攻擊範圍內敵人數 | Alarm: Splash Attack |
| `IF_HIDING` | — | — | 自身隱匿中 | Smokie: Heal |
| `IF_HP` | `<=` | 數值 | 自身 HP 低於 | Sohee: Suicide |
| `IF_MAGICLOCKED` | — | — | 偵測到被施法 | Amon Ra: Summon Monster |
| `IF_MASTERATTACKED` | — | — | parent 剛被打（?） | Summoned Hydra: Revenge |
| `IF_MASTERHP` | `<=` | 數值 | parent HP 低於 | Summoned Geographer: Heal |
| `IF_RANGEATTACKED` | — | — | 剛被遠程打 | Errende Ebecee: Pneuma |
| `IF_RUDEATTACK` | — | — | 被打但無法反擊（無路徑？） | 所有怪: Teleport |
| `IF_SKILLUSE` | `===` | Skill ID | 被某技能打中（須造成傷害？） | Eddga: Fireball（被 Fire Wall 打） |
| `IF_SLAVENUM` | `<=` | 數值 | 存活 minion 數 | Garm: Summon Slave |
| `IF_TRICKCASTING` | — | — | 不明（佔位？） | Marine Sphere: Speed Up |

範例（Angeling，Kokotewa DB 截圖 `04-monster-skillset-example.png`）：攻擊中或閒置時、minion ≤ 3，100% 機率 Summon Slave，詠唱 2 秒不可打斷，每分鐘一次，之後 emote `/heh`。

---

## 4. Effects：Fire Wall（`effects/fire-wall.md`）

`effects/index.md` 目前只有 Fire Wall 一篇。

- **Segments**：水平／垂直施放 = root 格 + 相鄰 3 段；斜向 = root + 相鄰 2 段 + 額外 2 段補洞。每段似為獨立 actor
- **生命週期**：依技能等級固定時間到期，或接觸敵人耗盡。每段有若干 charges（hit 數），用完消失；消耗速度受 server tick 影響（見上 20 ms）
- **擺放邏輯**（依施法者→目標位移向量；圖 `firewall-placement-diagram.png`）：
  - 水平／垂直方向施放 → 水平／垂直牆
  - **對自己施放 → 一律垂直牆，中心在自己身上**
  - 斜向施放 → 與玩家面向垂直的牆
  - 遠距施放時通常「朝外」
- **Knockback**：碰到的敵人受傷並被擊退；**擊退方向 TBD**。Boss 不能被擊退，必須把該段耗盡才能通過
- 參考：Hercules `src/map/skill.c`（L21074–21105）、irowiki
