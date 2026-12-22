# ro_server/tests/RoServer.Core.Tests/ItemUi

跟道具視窗有關的系統測試，讀真的 rAthena 資料表。

## 內容

- `RandomOptionRouletteTests.cs` — 隨機屬性（`item_randomopt_db.yml`、`item_randomopt_group.yml`）和輪盤。
- `ReformLaphineTests.cs` — 道具改造和拉菲涅合成、升級（`item_reform.yml`、`laphine_synthesis.yml`、`laphine_upgrade.yml`）。

## 怎麼修改

預期值寫在註解裡，註明依據的 rAthena 檔案。對應的 Game API 測試在 `RoServer.GameApi.Tests`（`ReformLaphineApiTests`、`ItemUiRandomOptionRouletteTests`），連線測試在 `RoServer.Integration.Tests`。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.ItemUi"
```
