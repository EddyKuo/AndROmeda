# RoServer.Core/Data

啟動時讀 rAthena 的資料檔：`db/` 的 YAML 和 txt、`conf/` 的設定、`map_cache.dat`、C++ 標頭裡的常數。一張表一個類別，讀完就不再改。檔案直接從 `ro_server/rathena`（指向 rAthena 的目錄連結）讀，自己的修改從 `ro_server/data/import/` 覆蓋。

## 內容

- 共用讀取：`RathenaYaml.cs`（`RathenaPaths` 路徑對應、`Header`／`Body`／`Footer.Imports`、只讀 Renewal 模式、容許重複鍵、非 ASCII 文字保留原始位元組）、`RathenaConstants.cs`（從 rAthena 標頭讀 `JOB_*`、`W_*` 等常數）。
- 物品：`ItemDb`、`ItemComboDb`、`ItemGroupDb`、`RandomOptionDb`、`RefineDb`、`ItemUiDb`（附魔、改造、Laphine、轉盤等視窗用的表）及其各自的表。
- 職業與技能：`JobDb`、`JobNames`、`SkillDb`、`SkillTreeDb`、`SkillDamageDb`、`StatPointDb`、`StatusDb`、`SpellbookDb`、`AbraDb`、`MagicMushroomDb`、`ProduceDb`、`CreateArrowDb`。
- 魔物與夥伴：`MobDb`、`MobSkillDb`、`MobSummonDb`、`MobAvailDb`、`PetDb`、`HomunculusDb`、`MercenaryDb`、`ElementalDb`。
- 地圖與 NPC：`MapCache`、`MapIndexDb`、`NpcFiles`（NPC 檔清單和刷怪行）、`JobNoEnterMap`。
- 公會與戰場：`GuildDb`、`CastleDb`、`BattlegroundDb`。
- 設定與訊息：`BattleConfig`（`conf/battle/*.conf`）、`CharConf`（`char_conf.txt`、`inter_conf.txt`）、`LogConfig`、`MsgTable`（`map_msg.conf`）、`PlayerGroupDb`（`conf/groups.yml`）。
- GM 指令名稱：`AtCommandNames`、`AtCommandList`、`AtCommandSuggestions`、`PluginCommands`。
- 計算用的資料結構：`StatusData`（能力值）、`BonusState`（物品 bonus 欄位）、`AttrFixDb`、`SizeFixDb`、`LevelPenaltyDb`。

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
