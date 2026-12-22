# RoServer.Core/Api

`RoServer.GameApi` 介面的實作。每個 Game API 群組一個 `*ApiService` 類別，負責檢查權限、找到對象、把操作排進對象所在地圖的佇列，回傳不可變的快照。

## 內容

- `GameApiFacade.cs` — 實作 `IGameApi`，建立各個服務並把群組屬性指過去，把世界的事件接到 `EventBus`。
- `ApiServiceBase.cs` — 服務共用的工具：`Denied(ctx, "Group.Op")` 查權限、`Subject(ctx)` 找目標玩家、`OnMap`／`OnMapSync`／`OnMapAsync` 排進地圖佇列、`WithSubject`。
- `*ApiService.cs` — 各群組的實作，例如 `PlayerApiService`、`InventoryApiService`、`GuildApiService`、`QuestApiService`。比較大的群組拆成 partial 檔：`UnitApiService.*`、`ItemUiApiService.*`、`AdminApiService.*`。
- `DialogSessions.cs`、`DialogPackets.cs`、`DialogApiService.cs` — NPC 對話 session 的狀態機，以及把對話動作轉成封包。
- `EventBus.cs` — `IGameEvents` 的實作。事件在產生它的地圖佇列上發出，依訂閱順序送出，一個訂閱者丟例外不影響其他人。
- `IVariableStore.cs` — 腳本變數的介面，由 `RoServer.Bootstrap/VariableStoreBridge.cs` 接到腳本層。
- `PermissionTrace.cs` — 測試用的記錄器，讓 `PermissionSyncTests` 知道一次呼叫實際檢查了哪些權限名稱。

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
