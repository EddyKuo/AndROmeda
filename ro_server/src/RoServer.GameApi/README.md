# RoServer.GameApi

腳本指令、C# 內容、GM 指令、server MCP 和外掛共用的遊戲操作介面。只有介面、不可變的資料型別、事件和權限表，沒有實作（實作在 `RoServer.Core/Api/`），也不引用任何自己的專案。所有呼叫者經過同一組介面和權限檢查，伺服器內部實作改變時這些呼叫者不用跟著改。

## 內容

### 共用

| 檔案 | 實作的功能 |
| --- | --- |
| `ApiCore.cs` | 版本 `ApiVersion`、呼叫者（`Caller`、`CallerKind`、`McpLevel`）、`CallContext`、結果 `ResultCode` 與 `ApiResult` |
| `Permissions.cs` | `"Group.Operation"` 權限表：哪一種呼叫者可以用哪個操作 |
| `Values.cs` | `PlayerInfo`、`MapPosition`、`ItemInfo` 等不可變值 |
| `Constants.cs` | 呼叫時要傳的 rAthena 編號（地圖旗標、權限） |
| `Transport.cs` | 呼叫傳輸，以及參數能否轉成 JSON 再轉回來的驗證 |
| `Events.cs` | `IGameEvents` 和事件：登入、登出、進地圖、死亡、擊殺、升級、鑑定道具、單位走到定點、戰場開始等 |
| `Content.cs` | C# 內容的註冊介面 `IContentModule`、`IContentRegistry` |
| `Plugins.cs` | 外掛介面 `IRoPlugin`、`IPluginContext` 與鍵值儲存 `IPluginStore` |
| `RoServer.GameApi.csproj` | 專案檔，沒有任何引用 |

### 操作

| 檔案 | 實作的功能 |
| --- | --- |
| `Operations.cs` | 總入口 `IGameApi`，以及對話、玩家、移動、背包、管理、魔物、世界、狀態、NPC、公告等群組 |
| `Skills.cs`、`Skills.Gm.cs` | 給技能、轉職、狀態、氣彈；後者是 GM 指令用的任務技能、冷卻、外觀選項、騎乘 |
| `Units.cs` | 腳本單位指令用的操作：經驗、進度條、單位資料、變身、音效、隊伍傳送、NPC 走動、商店更新等 |
| `Units.Misc.cs` | 換外觀、造型師、名聲點數、重置、修理、頭飾特效、限時加成等 |
| `Units.Gm.cs` | GM 指令用的自動撿取、變身與視窗 |
| `MonsterTemplate.cs` | 一種魔物的資料庫內容 |
| `QuestsStorage.cs` | 任務與倉庫 |
| `Instances.cs` | 副本 |
| `Social.cs` | 隊伍與好友 |
| `Guilds.cs` | 公會 |
| `Castles.cs` | 公會城與攻城戰 |
| `PvpBattle.cs` | 決鬥、戰場、NPC 等待室 |
| `M5Systems.cs` | 成就、商城、銀行、氏族、結婚與收養 |
| `Market.cs` | 手推車、擺攤、收購、離線擺攤、商店搜尋、信箱、精煉 |
| `ItemUi.cs` | 道具視窗群組的總介面 `IItemUiApi` |
| `ItemUi.Enchant.cs`、`ItemUi.Reform.cs`、`ItemUi.Laphine.cs`、`ItemUi.Roulette.cs`、`ItemUi.RandomOption.cs` | 附魔與品階、改造、拉芬、輪盤、隨機屬性 |
| `Companions.cs` | 生命體與傭兵 |
| `Pets.cs` | 寵物 |
| `Variables.cs` | 腳本變數的讀寫 |

## 從哪裡開始看

`ApiCore.cs` → `Permissions.cs` → `Operations.cs` 的 `IGameApi`。

## 怎麼修改

1. 在對應群組的介面加方法。參數和回傳值只能是純值或 record，回傳 `ApiResult` 或 `ApiResult<T>`；規則上的失敗用 `ResultCode` 表示，不丟例外。不能露出 `Core` 的型別。
2. 升 `ApiCore.cs` 的 `ApiVersion.Minor`（改變語意或移除操作升 `Major`）。
3. 在 `Permissions.cs` 的 `Rules` 登記 `"Group.Operation"`。沒列出的操作只有 `CallerKind.System` 能用。權限名稱照宣告方法的介面命名。
4. 在 `RoServer.Core/Api/` 對應的服務實作。
5. 更新公開介面快照 `ro_server/tests/RoServer.GameApi.Tests/api-surface.txt` 並跑測試：

```bash
RO_UPDATE_API_SNAPSHOT=1 dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SnapshotTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests
dotnet test ro_server/tests/RoServer.Architecture.Tests
```

`PermissionSyncTests` 會檢查權限表和實作裡用的名稱是否一致；`ContractTests`、`SerializationTests` 檢查型別能否經過 JSON；`RoServer.Architecture.Tests` 的 `TypeLeaks` 檢查有沒有露出內部型別。

## 相關文件

- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：A. RoServer.GameApi
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§3 新增一個 GameApi 方法、§4A 寫一個 L2 外掛
- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.6 中間放一層 Game API
