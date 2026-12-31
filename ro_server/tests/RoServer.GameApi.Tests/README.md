# ro_server/tests/RoServer.GameApi.Tests

`RoServer.GameApi` 操作介面的測試。腳本、C# 內容、GM 指令和 MCP 都經過這一層，所以這裡檢查它對外的承諾：每種結果代碼、權限、事件、對話流程、執行緒、序列化，以及公開介面有沒有在沒升版的情況下變動。測試的世界用真的 rAthena 地圖，玩家在地圖上但沒有網路連線。

## 內容

實作路徑相對於 `ro_server/src/`。`Api/` 指 `RoServer.Core/Api/`，操作的型別定義在 `RoServer.GameApi/`。

### 介面規則（PRD §9.3 的 A1～A11）

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `ContractTests` | 每個操作可能回傳的結果代碼 | `Api/PlayerApiService.cs`、`Api/MovementApiService.cs`、`Api/AdminApiService.cs`、`Api/DialogApiService.cs` |
| `ThreadingTests` | 任何執行緒呼叫都得到相同結果，改玩家的操作在那個玩家的地圖佇列上執行 | `Api/ApiServiceBase.cs` |
| `SerializationTests` | 每個訊息能轉 JSON 再轉回來 | `RoServer.GameApi/Transport.cs`、`RoServer.GameApi/Values.cs` |
| `DialogTests` | 對話狀態機的每條邊、每種取消原因和逾時 | `Api/DialogSessions.cs` |
| `EventTests` | 事件依序送到每個訂閱者一次，一個訂閱者出錯不影響其他人 | `Api/EventBus.cs` |
| `PermissionTests`、`PermissionSyncTests` | 每種呼叫者對每個操作的權限，以及權限表跟操作清單一致 | `RoServer.GameApi/Permissions.cs` |
| `PluginPermissionTests` | 外掛只能呼叫自己宣告過的操作，權限不會超過 C# 內容 | `RoServer.GameApi/Plugins.cs`、`RoServer.GameApi/Permissions.cs` |
| `SnapshotTests`、`api-surface.txt` | 公開介面的文字快照，介面變了而版本沒升就失敗 | `RoServer.GameApi/` |
| `ApiContractSweepTests`、`ApiOperations.cs` | 用反射走過 `IGameApi` 的每個操作，遊戲上的失敗都用結果回傳，不丟例外 | `Api/GameApiFacade.cs` |
| `ConstantsTests` | Game API 公開的常數跟 Core 用的相同 | `RoServer.GameApi/Constants.cs` |
| `Wave0GuardTests` | 每種事件都能轉成 JSON；踢人時比的是群組等級 | `RoServer.GameApi/Events.cs`、`Api/AdminApiService.cs` |

### 玩家、道具與單位

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `PlayerWriteTests` | 補血、復活、升級、zeny、能力值、重置道具、召喚魔物、地圖資訊，以及對應的事件 | `Api/PlayerApiService.cs`、`Api/MonsterApiService.cs`、`Api/WorldApiService.cs` |
| `InventoryTests` | 給道具、收道具、負重檢查、穿脫裝備；失敗時背包不變 | `Api/InventoryApiService.cs` |
| `EquipRequestTests` | 跟 NPC 對話中、道具未鑑定或損壞、死亡時不能裝備；刺客左手拿短劍；裝箭要有弓 | `RoServer.Core/Items/EquipRequest.cs` |
| `UnitApiTests` | 腳本對單位的操作：鎖住行動、經驗、說話、狀態、變身、音效、找單位 | `Api/UnitApiService.cs` 和 `Api/UnitApiService.*.cs` |
| `RandomMonsterSpawnTests` | 枯樹枝和各種箱子召喚的隨機魔物 | `Api/MonsterApiService.cs` |
| `LookRepairMiscApiTests` | 造型、修理裝備、精確刪除道具、重置等級、聲望、`bonus_script` | `Api/UnitApiService.Misc.cs`、`RoServer.Core/Status/BonusScripts.cs` |
| `MountEquipWallApiTests` | 坐騎、精煉費用、脫光裝備、隱形牆、租賃道具到期 | `Api/UnitApiService.Player.cs`、`RoServer.Core/World/Walls.cs`、`RoServer.Core/Items/Rentals.cs` |
| `HatEffectApiTests` | 頭飾特效的開關 | `Api/UnitApiService.Misc.cs`、`RoServer.Core/Units/HatEffects.cs` |
| `ScriptReadsApiTests` | 腳本讀魔物資料、戰鬥設定、地圖的技能傷害倍率和玩家權限 | `Api/MonsterApiService.cs`、`Api/WorldApiService.cs` |
| `VariablesApiTests` | 變數名稱前綴對應的範圍、數字和文字、陣列、權限 | `Api/VariablesApiService.cs`、`Api/IVariableStore.cs` |
| `RefreshApiTests` | `@refresh` 重送地圖、天氣、變身外觀和開著的倉庫 | `RoServer.Core/Units/Refresh.cs` |
| `StatusDisabledTests` | 地圖禁用的狀態不能開始，進到那張地圖時結束 | `RoServer.Core/Status/StatusDisabled.cs` |
| `BonusScriptFreeTests` | 登出後移除每個 `bonus_script` 並取消計時器 | `RoServer.Core/Status/BonusScripts.cs` |

### NPC、任務與交易

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `NpcDialogStepTests` | `close2` 之後對話繼續、腳本結束時釋放對話、NPC 表情 | `Api/NpcApiService.cs`、`Api/DialogSessions.cs` |
| `NpcMarketShopTests` | 限量商店的庫存、點數商店，死亡時關閉商店視窗 | `RoServer.Core/Economy/NpcShops.cs`、`RoServer.Core/Economy/NpcMarket.cs` |
| `UnloadedMoveNpcBlockTests` | 把 NPC 搬到還沒載入的地圖後，載入時的排列順序 | `RoServer.Core/Units/ScriptUnits.Items.cs`、`RoServer.Core/World/MapInstance.Npcs.cs` |
| `QuestInfoRestrictionTests` | 任務圖示、隊伍共享擊殺數、不可交易或存倉的道具、`@hide` 隱身 | `RoServer.Core/Quests/QuestInfo.cs`、`RoServer.Core/Data/PlayerGroupDb.cs` |
| `QuestStorageTradeTests` | 任務的接取、完成和掉落物、倉庫、同地圖交易，寫入資料庫失敗時還原 | `Api/QuestApiService.cs`、`Api/InventoryApiService.cs`、`RoServer.Core/Items/Trade.cs` |
| `CrossMapTradeTests` | 兩個在不同地圖的玩家交易 | `RoServer.Core/Items/Trade.Remote.cs` |
| `Rules47aTests` | 開著視窗時收到交易邀請或「全部卸下」 | `RoServer.Core/Items/Trade.cs`、`RoServer.Core/Items/EquipRequest.cs` |

### 各遊戲系統

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `CompanionApiTests` | 建立、升級、進化和遣散生命體；僱用和解僱傭兵 | `Api/HomunculusApiService.cs`、`Api/MercenaryApiService.cs` |
| `PetApiTests` | 做寵物蛋、孵化、下指令 | `Api/PetApiService.cs` |
| `GuildApiTests` | 建立和解散公會、公會等級、技能點、換會長 | `Api/GuildApiService.cs` |
| `SocialApiTests` | 隊伍和好友 | `Api/SocialApiService.cs` |
| `InstanceApiTests` | 副本的建立、進入和銷毀 | `Api/InstanceApiService.cs` |
| `PvpBattleApiTests` | 決鬥、戰場和 NPC 等候室 | `Api/DuelApiService.cs`、`Api/BattlegroundApiService.cs`、`Api/WaitingRoomApiService.cs` |
| `M5ApiTests` | 成就、商城、銀行、氏族、結婚與收養 | `Api/AchievementApiService.cs`、`Api/EconomyApiService.cs`、`Api/ClanApiService.cs`、`Api/FamilyApiService.cs` |
| `MarketApiTests` | 手推車、擺攤、收購商店、信件、精煉 | `Api/MarketApiService.cs` |
| `FameApiTests` | 名聲點數和排行 | `Api/PlayerApiService.cs`、`RoServer.Core/Social/FameLists.cs` |
| `EnchantApiTests` | 附魔視窗和附魔等級視窗 | `Api/ItemUiApiService.Enchant.cs` |
| `ReformLaphineApiTests` | 道具改造、拉菲涅合成與升級 | `Api/ItemUiApiService.Reform.cs`、`Api/ItemUiApiService.Laphine.cs` |
| `ItemUiRandomOptionRouletteTests` | 裝備隨機屬性和輪盤 | `Api/ItemUiApiService.RandomOption.cs`、`Api/ItemUiApiService.Roulette.cs` |

### GM 操作與行動限制

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `Gm48ApiTests` | 自動撿取設定、變身、開精煉和造型視窗、道具連結、重載以物易物商店 | `Api/UnitApiService.Gm.cs` |
| `Gm49ApiTests` | 腳本變身、GM 隱身的通知、指令清單 | `Api/UnitApiService.Gm.cs`、`Api/AdminApiService.cs` |
| `Jail55Tests` | 關進監獄、剩餘時間、放回原本的位置 | `Api/AdminApiService.Jail.cs`、`RoServer.Core/Status/Jail.cs` |
| `Feat46MuteTests` | 禁言、解除禁言、範圍禁言 | `Api/AdminApiService.Mute.cs` |
| `Feat46MannerTests` | 禁言時不能開聊天室、擺攤和收購 | `RoServer.Core/Status/Manner.cs` |
| `Feat46IdleTests`、`Perm48CompanionIdleTests` | 玩家、生命體和傭兵的閒置時間，哪些動作算有在操作 | `RoServer.Core/Units/PlayerIdle.cs` |
| `Feat46Tests` | 精煉、造型、背包擴充視窗開著時不能做其他事；背包擴充一次加 10 格 | `RoServer.Core/Items/InventoryExpansion.cs`、`RoServer.Core/Items/Stylist.cs`、`RoServer.Core/Units/NpcClick.cs` |
| `LiveCompare27Tests` | 轉職、全能力和複製能力的封包順序，用名稱找魔物的順序 | `Api/UnitApiService.Player.cs`、`Api/PlayerApiService.cs`、`Api/MonsterApiService.cs` |
| `LocalBatch26Tests` | 調整特性點、複製能力、在小地圖標出魔物、傳送其他玩家、關閉打怪或對戰 | `Api/PlayerApiService.cs`、`Api/MonsterApiService.cs`、`Api/MovementApiService.cs` |
| `LocalBatch31ApiTests` | `@mapinfo` 的地圖報告、`@breakguild` 的權限 | `Api/WorldApiService.cs`、`Api/GuildApiService.cs` |

### 輔助檔

- `Fixture.cs` — 測試用的世界：真的地圖、沒有網路的玩家（`FakeClient`）、各自跑迴圈的地圖佇列。
- `TestWait.cs` — 等其他執行緒完成，不用固定的 sleep。
- `RoServer.GameApi.Tests.csproj` — 專案檔。

## 從哪裡開始看

`Fixture.cs` 看環境怎麼搭，再看 `ContractTests.cs` 和 `PermissionTests.cs`。

## 怎麼修改

- 新增或改變 `RoServer.GameApi` 的公開成員時，`SnapshotTests` 會失敗。新增要把 `ApiVersion` 的 Minor 加一，改動要把 Major 加一，然後更新快照並把 `api-surface.txt` 一起提交：

```powershell
$env:RO_UPDATE_API_SNAPSHOT = '1'
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SnapshotTests"
Remove-Item Env:RO_UPDATE_API_SNAPSHOT
```

- 新操作要在權限表裡有對應的規則，`PermissionSyncTests` 會檢查。
- 不要手改 `api-surface.txt`。

```powershell
dotnet test ro_server/tests/RoServer.GameApi.Tests
```

閘門 `G2-API` 看的是 `SnapshotTests` 的結果。

## 相關文件

- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)
- [225 擴充手冊 §3](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增一個 GameApi 方法
- 227 實作 PRD（未公開）：§9.3 的 A1～A11
