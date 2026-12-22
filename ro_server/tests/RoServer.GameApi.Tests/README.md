# ro_server/tests/RoServer.GameApi.Tests

`RoServer.GameApi` 操作介面的測試。腳本、C# 內容、GM 指令和 MCP 都經過這一層，所以這裡檢查它對外的承諾：每種結果代碼、權限、事件、對話流程、執行緒、序列化，以及公開介面有沒有在沒升版的情況下變動。測試的世界用真的 rAthena 地圖，玩家在地圖上但沒有網路連線。

## 內容

- 介面規則（PRD §9.3 的 A1～A11）：
  - `ContractTests.cs` — 每個操作可能回傳的結果代碼。
  - `ThreadingTests.cs` — 任何執行緒呼叫都得到相同結果，改玩家的操作在那個玩家的地圖佇列上執行。
  - `SerializationTests.cs` — 每個訊息能轉 JSON 再轉回來。
  - `DialogTests.cs` — 對話狀態機的每條邊和每種取消原因。
  - `EventTests.cs` — 事件依序送到每個訂閱者一次，一個訂閱者出錯不影響其他人。
  - `PermissionTests.cs`、`PermissionSyncTests.cs` — 每種呼叫者對每個操作的權限，以及權限表跟操作清單一致。
  - `SnapshotTests.cs` 和 `api-surface.txt` — 公開介面的文字快照。
  - `ApiContractSweepTests.cs`、`ApiOperations.cs` — 用反射走過 `IGameApi` 的每個操作，檢查遊戲上的失敗都用結果回傳、不丟例外。
- 各功能的操作：`InventoryTests`、`GuildApiTests`、`PetApiTests`、`MarketApiTests`、`InstanceApiTests`、`VariablesApiTests` 等，一個功能一檔。
- `Fixture.cs` — 測試用的世界：真的地圖、沒有網路的玩家（`FakeClient`）、各自跑迴圈的地圖佇列。
- `TestWait.cs` — 等其他執行緒完成，不用固定的 sleep。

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
