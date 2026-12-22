# RoServer.Core/Units

地圖上有位置的東西。`Unit` 是共同基底，記錄座標、移動路徑、戰鬥目標、詠唱和身上的狀態；玩家、魔物、NPC、寵物、生命體、傭兵、精靈都是它的子類別。

## 內容

- 基底：`Unit.cs`。
- 玩家：`Player.cs`（登入中的角色）、`CharacterRow.cs`（資料庫 `char` 表的一列）、`PlayerLook.cs`、`ViewData.cs`、`PlayerEmotion.cs`、`PlayerIdle.cs`、`Sitting.cs`、`HotkeyOps.cs`、`PreventLogout.cs`、`Refresh.cs`、`GmHide.cs`、`Disguise.cs`、`HatEffects.cs`、`MacroDetector.cs`。
- 魔物：`Mob.cs`、`MobAi.cs`、`MobSkills.cs`、`MobSummons.cs`、`MobClones.cs`、`MobWarp.cs`、`MobName.cs`、`MvpTomb.cs`。
- NPC：`Npc.cs`、`NpcClick.cs`（玩家點擊單位）、`NpcScripts.cs`（地圖向腳本宿主要求執行 NPC 腳本的介面）。
- 夥伴：`Companion.cs`、`CompanionAi.cs`（生命體和傭兵共用）、`Homunculus.cs`、`HomunculusPort.cs`、`HomunSkillTree.cs`、`HomunTime.cs`、`Mercenary.cs`、`MercenaryPort.cs`、`Elemental.cs`、`ElementalPort.cs`、`Pet.cs`、`PetPort.cs`、`PetStorage.cs`。
- 腳本指令的單位規則：`ScriptUnits.cs` 和 `ScriptUnits.*.cs`，腳本的單位類指令經由 Game API 呼叫到這裡。

## 從哪裡開始看

`Unit.cs` → `Player.cs` → `Mob.cs` → `MobAi.cs`。

## 怎麼修改

- 所有讀寫都在單位所在地圖的 `MapActor` 上執行。單位進出地圖的固定步驟在 `../World/UnitMapLifecycle.cs`，不要在別處另寫一套。
- 以 `*Port.cs` 命名的檔案放某類單位的規則，資料類別（`Homunculus.cs`、`Pet.cs` 等）主要放狀態。新規則照這個分法放。
- 需要存檔的新欄位，要一起改 `RoServer.Modules.Persistence` 的 `SaveSnapshot.cs`、對應的 Store 和遷移檔。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~MobSkillTests|FullyQualifiedName~MobSummonTests|FullyQualifiedName~DisguiseTests|FullyQualifiedName~ScriptUnitsTests|FullyQualifiedName~MvpTombTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~UnitApiTests|FullyQualifiedName~PetApiTests|FullyQualifiedName~CompanionApiTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~PetTests|FullyQualifiedName~CompanionTests"
```

整合測試需要 Docker。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§5.3、§5.4 核心領域模型類別圖
