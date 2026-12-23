# RoServer.Core/Api

`RoServer.GameApi` 介面的實作。每個 Game API 群組一個 `*ApiService` 類別，負責檢查權限、找到對象、把操作排進對象所在地圖的佇列，回傳不可變的快照。

## 內容

### 共用部分

| 檔案 | 實作的功能 |
| --- | --- |
| `GameApiFacade.cs` | 實作 `IGameApi`：建立下面所有服務，並把世界的事件接到 `EventBus` |
| `ApiServiceBase.cs` | 服務共用的工具：`Denied(ctx, "Group.Op")` 查權限、`Subject(ctx)` 找目標玩家、`OnMap`／`OnMapSync`／`OnMapAsync` 排進地圖佇列、`WithSubject` |
| `EventBus.cs` | `IGameEvents` 的實作。事件在產生它的地圖佇列上發出，依訂閱順序送出，一個訂閱者丟例外不影響其他人 |
| `DialogSessions.cs` | NPC 對話的狀態機：現在在等哪一種回答、逾時與中斷 |
| `DialogPackets.cs` | 把對話動作轉成封包 |
| `IVariableStore.cs` | 腳本變數的介面，由 `RoServer.Bootstrap/VariableStoreBridge.cs` 接到腳本層 |
| `PermissionTrace.cs` | 測試用的記錄器，讓 `PermissionSyncTests` 知道一次呼叫實際檢查了哪些權限名稱 |

### 各群組的服務

| 檔案 | 實作的功能 |
| --- | --- |
| `DialogApiService.cs` | NPC 對話：說話、選單、輸入、關閉、立繪 |
| `PlayerApiService.cs` | 查詢玩家、治療、殺死、復活、等級、zeny、素質、權限、名聲 |
| `MovementApiService.cs` | 傳送、設定記點、整張地圖傳送 |
| `InventoryApiService.cs` | 道具的數量、給予、拿走、負重檢查，以及開啟倉庫 |
| `MonsterApiService.cs` | 找魔物、召喚、分身、殺死、列出、計數 |
| `NpcApiService.cs` | 找 NPC、說話、表情、顯示與隱藏、特效、換外觀 |
| `WorldApiService.cs` | 地圖資訊、地圖旗標、地圖上的玩家、職業能否進入 |
| `BroadcastApiService.cs` | 全伺服器、地圖、範圍公告 |
| `StatusApiService.cs` | 裝備加成、限時加成、補 HP／SP |
| `SkillApiService.cs` | 給技能與技能點、重置技能、轉職、狀態的開始與查詢、氣彈與靈魂數量、坐騎 |
| `QuestApiService.cs` | 任務的增加、完成、刪除、查詢與圖示 |
| `AchievementApiService.cs` | 成就的增加、完成、移除、查詢與更新 |
| `InstanceApiService.cs` | 副本的建立、進入、銷毀與查詢 |
| `PetApiService.cs` | 捕捉、孵蛋、產生寵物、下指令、調整親密度與飢餓 |
| `HomunculusApiService.cs` | 生命體的建立、升級、進化、親密度與飢餓 |
| `MercenaryApiService.cs` | 傭兵的建立與查詢 |
| `SocialApiService.cs` | 隊伍與好友的操作與查詢 |
| `GuildApiService.cs` | 公會的建立、查詢、升級、技能、倉庫、同盟、換會長、解散 |
| `CastleApiService.cs` | 公會城資料、守護者、攻城戰開關、旗幟徽章 |
| `ClanApiService.cs` | 氏族的查詢、加入、離開 |
| `FamilyApiService.cs` | 結婚、離婚、收養與婚禮特效 |
| `EconomyApiService.cs` | 商城點數與購買、銀行存提款 |
| `MarketApiService.cs` | 手推車、擺攤、收購商店、離線擺攤、商店搜尋、信箱、精煉 |
| `BattlegroundApiService.cs` | 戰場的隊伍、報名、計分、傳送與召怪 |
| `DuelApiService.cs` | 決鬥 |
| `WaitingRoomApiService.cs` | NPC 等待室 |
| `VariablesApiService.cs` | 腳本變數的讀寫 |
| `ItemUiApiService.cs` | 道具視窗服務的主體 |
| `ItemUiApiService.Enchant.cs`、`ItemUiApiService.Laphine.cs`、`ItemUiApiService.RandomOption.cs`、`ItemUiApiService.Reform.cs`、`ItemUiApiService.Roulette.cs` | 附魔與品階、拉芬、隨機屬性、改造、輪盤 |
| `AdminApiService.cs` | 踢人、線上名單、指令清單、隱身、重整畫面 |
| `AdminApiService.Jail.cs`、`AdminApiService.Macro.cs`、`AdminApiService.Mute.cs` | 監獄、反外掛驗證、禁言 |
| `UnitApiService.cs` | 單位的經驗、鎖定操作、進度條、說話、讀寫資料、音樂、推動、導航 |
| `UnitApiService.Actions.cs` | 狀態、變身、音效、小地圖標記、隊伍與公會傳送、NPC 走動、商店與記點、施放技能 |
| `UnitApiService.Player.cs` | 使用道具、給道具、坐騎、脫裝備、隱形牆、職業名稱、經驗增減 |
| `UnitApiService.Misc.cs` | 換外觀、造型師、名聲點數、重置等級與素質、修理、鑑定、頭飾特效、限時加成 |
| `UnitApiService.Gm.cs` | `@refineui`、`@stylist`、自動撿取、變身這幾類 GM 指令用的操作 |

## 從哪裡開始看

`ApiServiceBase.cs` → 一個簡單的服務（例如 `MovementApiService.cs`）→ `GameApiFacade.cs`。

## 怎麼修改

新增一個 Game API 操作的步驟（細節見 225 §3）：

1. 在 `RoServer.GameApi` 的介面加方法簽章，升 `ApiVersion.Minor`。
2. 在 `RoServer.GameApi/Permissions.cs` 登記 `"Group.Operation"` 的權限；沒登記的只有系統能呼叫。
3. 在這裡對應的服務實作：先 `Denied(ctx, "Group.Operation")`，再找目標、用 `OnMap*` 排進地圖佇列。權限名稱要跟第 2 步一致。
4. 新群組要在 `GameApiFacade` 建立服務並接上屬性。
5. 更新公開介面快照並跑測試：

```bash
RO_UPDATE_API_SNAPSHOT=1 dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SnapshotTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests
```

規則上的失敗回傳 `ResultCode`，不丟例外。服務之間互相呼叫經過群組屬性（例如 `Inventory.Give`），不直接呼叫另一個服務的內部方法。

## 相關文件

- [223 API 設計](../../../../docs/2-dev/22-server/223-api-design.md)：B. `RoServer.Core/Api` 與 `IClient`
- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§3 新增一個 GameApi 方法
