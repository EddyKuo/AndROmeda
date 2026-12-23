# RoServer.Core/Units

地圖上有位置的東西。`Unit` 是共同基底，記錄座標、移動路徑、戰鬥目標、詠唱和身上的狀態；玩家、魔物、NPC、寵物、生命體、傭兵、精靈都是它的子類別。

## 內容

### 基底與玩家

| 檔案 | 實作的功能 |
| --- | --- |
| `Unit.cs` | 地圖上所有有座標的東西共用的基底：位置、方向、走路、攻擊目標 |
| `Player.cs` | 登入中的角色：連線、能力、背包、狀態與各系統的玩家資料 |
| `CharacterRow.cs` | 角色存檔，對應資料庫 `char` 表的一列 |
| `PlayerLook.cs` | 髮型、髮色、衣服顏色、頭飾等外觀的更換與通知 |
| `ViewData.cs` | 角色顯示成別的職業外觀（換裝、`changebase`）時的顯示資料 |
| `HatEffects.cs` | 頭飾特效的開關與廣播 |
| `PlayerEmotion.cs` | 表情符號 |
| `Sitting.cs` | 坐下與站起 |
| `PlayerIdle.cs` | 玩家閒置時間，哪些動作算有在操作 |
| `HotkeyOps.cs` | 快捷列的設定與換列 |
| `PreventLogout.cs` | 戰鬥或施法後一段時間內不能登出 |
| `Disguise.cs` | `@disguise`：把玩家顯示成魔物或 NPC |
| `GmHide.cs` | `@hide`：GM 隱身 |
| `Refresh.cs` | `@refresh`、`@refreshall`：重新送一次畫面上的東西 |
| `MacroDetector.cs` | 反外掛圖形驗證：出題、計時、答錯的處罰與圖片登錄 |

### 魔物

| 檔案 | 實作的功能 |
| --- | --- |
| `Mob.cs` | 魔物的狀態、重生設定與傷害紀錄 |
| `MobAi.cs` | 魔物 AI：索敵、追擊、換目標、閒晃、撿東西 |
| `MobSkills.cs` | 魔物施放技能的條件與時機、召喚手下、變身、撿走道具 |
| `MobSummons.cs` | 被召喚出來的魔物：主人、存在時間與跟隨行為 |
| `MobClones.cs` | `@clone` 系列與腳本 `clone`：長得像玩家、會用玩家技能的分身 |
| `MobWarp.cs` | 魔物換地圖與追著目標過傳點 |
| `MobName.cs` | 魔物頭上的名稱，設定 `show_mob_info` 時加上等級與血量 |
| `MvpTomb.cs` | MVP 死後留下的墓碑，點擊可看死亡時間與擊殺者 |

### NPC 與腳本

| 檔案 | 實作的功能 |
| --- | --- |
| `Npc.cs` | NPC 單位：腳本 NPC、傳點、商店，以及隱藏與觸發範圍 |
| `NpcClick.cs` | 玩家點擊單位時依種類開對話、商店或商城 |
| `NpcScripts.cs` | 地圖要求腳本層執行 NPC 腳本的介面 |
| `ScriptUnits.cs` | 腳本單位指令的規則：經驗、鎖定操作、進度條、說話、讀寫單位資料、推動、NPC 施法、地上放道具 |
| `ScriptUnits.Actions.cs` | 狀態開始與結束、變身、音效、小地圖標記、停用道具、隊伍與公會傳送、NPC 改外觀與走動 |
| `ScriptUnits.Items.cs` | 裝備與卡片查詢、插卡、商店內容變更、記點、卸載與複製 NPC、NPC 施放技能 |
| `ScriptUnits.Misc.cs` | 技能特效、範圍施法、重置等級、名聲點數、傭兵忠誠度、生命體進化、道具精確計數 |
| `ScriptUnits.Player.cs` | 使用道具、手推車與坐騎、給道具與租用、脫裝備、轉換職業外觀、讀書、經驗增減 |

### 寵物、生命體、傭兵與精靈

| 檔案 | 實作的功能 |
| --- | --- |
| `Pet.cs` | 一隻孵出來的寵物與它的存檔欄位 |
| `PetPort.cs` | 寵物規則：捕捉、孵蛋、跟隨、飢餓、親密度、餵食、改名、配件、進化 |
| `PetStorage.cs` | 寵物資料的存取介面 |
| `Companion.cs` | 生命體與傭兵共用的單位欄位 |
| `CompanionAi.cs` | 執行 client 對生命體與傭兵下的移動、跟隨、攻擊命令；離主人太遠時拉回身邊。另有預設關閉的伺服器端 AI（`CompanionServerAi`） |
| `Homunculus.cs` | 生命體的資料 |
| `HomunculusPort.cs` | 生命體規則：召喚、安息、復活、升級、進化、突變、餵食、飢餓與親密度 |
| `HomunSkillTree.cs` | 生命體的技能樹與技能點 |
| `HomunTime.cs` | 主人身上「生命體召喚中」的狀態圖示 |
| `Mercenary.cs` | 傭兵的資料 |
| `MercenaryPort.cs` | 傭兵規則：雇用、期限、忠誠度、擊殺數獎勵、解雇 |
| `Elemental.cs` | 妖術師精靈的資料 |
| `ElementalPort.cs` | 精靈規則：召喚、模式切換、消耗 SP、自動攻擊與回收 |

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
