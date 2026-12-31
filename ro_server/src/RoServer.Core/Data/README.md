# RoServer.Core/Data

啟動時讀 rAthena 的資料檔：`db/` 的 YAML 和 txt、`conf/` 的設定、`map_cache.dat`、C++ 標頭裡的常數。一張表一個類別，讀完就不再改。檔案直接從 `ro_server/rathena`（指向 rAthena 的目錄連結）讀，自己的修改從 `ro_server/data/import/` 覆蓋。

## 內容

### 讀檔工具

| 檔案 | 實作的功能 |
| --- | --- |
| `RathenaYaml.cs` | 讀 rAthena 的 YAML：`RathenaPaths` 找實際路徑（覆蓋檔優先），處理 `Header`／`Body`／`Footer.Imports`，只取 Renewal 模式，容許重複鍵，非 ASCII 文字保留原始位元組 |
| `RathenaConstants.cs` | 從 rAthena 的 C++ 標頭讀 `JOB_*`、`W_*` 這類常數的值 |

### 道具

| 檔案 | 實作的功能 |
| --- | --- |
| `ItemDb.cs` | `item_db.yml`：道具的類型、價格、重量、攻防、可裝備職業、腳本與各種旗標 |
| `ItemComboDb.cs` | `item_combos.yml`：套裝效果，要同時穿哪些裝備才會觸發 |
| `ItemGroupDb.cs` | `item_group_db.yml`：道具群組（禮盒、箱子抽出什麼、機率多少） |
| `RandomOptionDb.cs` | `item_randomopt_db.yml` 與 `item_randomopt_group.yml`：隨機屬性與屬性群組 |
| `RefineDb.cs` | `refine.yml`：精煉的成功率、費用、材料與每級加成 |
| `EnchantGradeDb.cs` | `enchantgrade.yml`：裝備品階提升的機率、材料與精煉加成 |
| `ItemEnchantDb.cs` | `item_enchant.yml`：附魔視窗的隨機、指定、升級附魔和重置費用 |
| `ItemReformDb.cs` | `item_reform.yml`：裝備改造的材料與改造後的道具 |
| `LaphineDb.cs` | `laphine_synthesis.yml` 與 `laphine_upgrade.yml`：拉芬合成與拉芬升級 |
| `RouletteDb.cs` | 輪盤獎品。rAthena 放在 SQL 表，這裡改讀 `roulette_default_data.sql` 的 `INSERT` 內容 |
| `StylistDb.cs` | `stylist.yml`：造型師提供的髮型、髮色、衣服顏色與費用 |
| `BarterDb.cs` | `barters.yml`：以物易物商店賣什麼、要換什麼、庫存多少 |
| `ItemUiDb.cs` | 把附魔、改造、拉芬、輪盤等視窗用的表合成一個欄位一起載入 |

### 職業、技能與狀態

| 檔案 | 實作的功能 |
| --- | --- |
| `JobDb.cs` | `job_stats.yml` 等：各職業的 HP、SP、AP、攻速、負重、經驗值與職業加成 |
| `JobNames.cs` | 職業編號對應的名稱訊息，以及地圖用職業編號換算 |
| `JobNoEnterMap.cs` | `job_noenter_map.txt`：哪些職業不能進哪類地圖 |
| `StatPointDb.cs` | `statpoint.yml`：每級的素質點與特性點 |
| `SkillDb.cs` | `skill_db.yml`：技能的射程、消耗、詠唱、冷卻、地面形狀等 |
| `SkillTreeDb.cs` | `skill_tree.yml`：各職業技能樹與前置條件 |
| `SkillDamageDb.cs` | `skill_damage_db.txt`：依施放者、地圖與目標類型調整單一技能的傷害 |
| `StatusDb.cs` | `status.yml`：狀態異常的圖示、計算旗標、互斥與結束條件 |
| `AbraDb.cs` | `abra_db.yml`：隨機技能會抽到哪些技能 |
| `SpellbookDb.cs` | `spellbook_db.yml`：咒術士能用咒語書封存的技能 |
| `MagicMushroomDb.cs` | `magicmushroom_db.yml`：中了魔菇狀態時會亂放的技能 |
| `ProduceDb.cs` | `produce_db.txt`：配藥、鍛造、料理的配方 |
| `CreateArrowDb.cs` | `create_arrow_db.yml`：製作箭的材料與產量 |

### 魔物與同伴

| 檔案 | 實作的功能 |
| --- | --- |
| `MobDb.cs` | `mob_db.yml`：魔物能力值、模式、掉落與 MVP 獎勵 |
| `MobSkillDb.cs` | `mob_skill_db.txt` 與 `mob_chat_db.yml`：魔物會用的技能、使用條件和台詞 |
| `MobSummonDb.cs` | `mob_summon.yml`：枯樹枝、波利箱子等隨機召喚群組 |
| `MobAvailDb.cs` | `mob_avail.yml`：讓魔物顯示成別的外觀，包含玩家職業造型 |
| `MapDropDb.cs` | `map_drops.yml`：某張地圖額外的掉落，例如幻影地圖和生體研究所 |
| `PetDb.cs` | `pet_db.yml`：寵物的捕捉率、飢餓、親密度、裝備與進化 |
| `HomunculusDb.cs` | `homunculus_db.yml` 與 `exp_homun.yml`：生命體的能力、成長、進化與經驗表 |
| `MercenaryDb.cs` | `mercenary_db.yml`：傭兵的能力與技能 |
| `ElementalDb.cs` | `elemental_db.yml`：妖術師精靈的能力與各模式的技能 |

### 地圖、NPC、公會與戰場

| 檔案 | 實作的功能 |
| --- | --- |
| `MapCache.cs` | `map_cache.dat`：每張地圖的大小和每格能不能走 |
| `MapIndexDb.cs` | `map_index.txt`：地圖的固定編號 |
| `NpcFiles.cs` | 要載入的 NPC 腳本清單，以及腳本裡的刷怪設定 |
| `GuildDb.cs` | `exp_guild.yml` 與 `guild_skill_tree.yml`：公會升級經驗與公會技能樹 |
| `CastleDb.cs` | `castle_db.yml`：公會城的地圖、名稱與類型 |
| `BattlegroundDb.cs` | `battleground_db.yml`：戰場佇列的種類、人數、等級與地圖 |
| `ReputationDb.cs` | `reputation.yml`：名聲種類與上下限；另外讀 `motd.txt` 的登入公告 |
| `CaptchaDb.cs` | `captcha_db.yml`：反外掛圖形驗證的圖片與答案 |

### 設定、訊息與指令名稱

| 檔案 | 實作的功能 |
| --- | --- |
| `BattleConfig.cs` | `conf/battle/*.conf`：戰鬥、經驗值、掉寶等規則開關 |
| `CharConf.cs` | `char_athena.conf` 與 `inter_athena.conf`：新角色的出生點、起始道具、角色上限、隊伍分配等級差 |
| `LogConfig.cs` | `log_athena.conf`：哪些動作要寫紀錄 |
| `MsgTable.cs` | `map_msg.conf`：伺服器送給玩家的系統訊息 |
| `PlayerGroupDb.cs` | `groups.yml`：玩家群組的等級、可用 GM 指令與權限 |
| `AtCommandNames.cs` | 已知的 GM 指令名稱，含 ro_server 自己加的 |
| `AtCommandList.cs` | `@commands` 與 `@charcommands` 列出的清單 |
| `AtCommandSuggestions.cs` | 打錯 GM 指令時提示相近的名稱（預設關閉） |
| `PluginCommands.cs` | 外掛新增的 `@`／`#` 指令名單 |

### 計算用的資料

| 檔案 | 實作的功能 |
| --- | --- |
| `StatusData.cs` | 一個角色或魔物算好的能力值，戰鬥計算直接讀它 |
| `BonusState.cs` | 道具腳本 `bonus` 指令累加的所有欄位 |
| `AttrFixDb.cs` | `attr_fix.yml`：屬性相剋倍率 |
| `SizeFixDb.cs` | `size_fix.yml`：武器對體型的傷害倍率 |
| `LevelPenaltyDb.cs` | `level_penalty.yml`：等級差對經驗值與掉寶率的影響 |

## 從哪裡開始看

`RathenaYaml.cs` 的 `RathenaPaths.Resolve`，再看 `../World/GameWorld.cs` 的 `GameData.Load`：所有表在那裡依固定順序載入，後面的表會查前面的表（例如魔物表查物品表）。

## 怎麼修改

- 新增一張表：寫 `XxxDb.Load(RathenaPaths paths, ...)`，路徑用 rAthena 的寫法（`db/re/...`、`db/import/...`），交給 `RathenaPaths.Resolve`；再在 `GameData` 加屬性、在 `GameData.Load` 依相依順序呼叫。
- 只能引用 `../Primitives/`，不能引用其他 Core 資料夾（`RoServer.Architecture.Tests` 的 `CoreLayerRules`）。需要用到遊戲系統的邏輯放到那個系統的資料夾，例如 `Items/ItemGroupGiving.cs`。
- 不要把 rAthena 的檔案複製進 `ro_server/`（閘門 `F10`）。要改資料，放一個覆蓋檔到 `ro_server/data/import/`。
- `ro_server` 自己加、rAthena 沒有的 GM 指令名稱，登記在 `AtCommandNames.RoServerOnly`，`groups.yml` 才能授權。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~DataTests|FullyQualifiedName~MobDbTests|FullyQualifiedName~JobDbTests|FullyQualifiedName~CharConfTests|FullyQualifiedName~MsgTableTests|FullyQualifiedName~StringFidelityTests"
```

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§6.1 rAthena 檔案直接讀取與覆蓋規則
- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§9 新增覆蓋資料
- [258 ro_server 設計](../../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.4 直接讀 rAthena 的檔案
