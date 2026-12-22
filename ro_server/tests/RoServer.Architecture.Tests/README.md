# ro_server/tests/RoServer.Architecture.Tests

把架構上的規則寫成測試：專案之間誰可以引用誰、哪些型別不能從某一層漏出去、地圖之間不能互等、遊戲規則不能直接讀系統時間。多一條不該有的引用或呼叫，這裡就會失敗。

## 內容

- `ReferenceRules.cs` — 專案引用規則，同時檢查 `.csproj` 和建好的組件。
- `ModuleRules.cs` — 模組邊界：`RoServer.Bootstrap` 不用資料庫驅動和 ASP.NET Core、只有 MCP 模組用 ASP.NET Core、GM 和 MCP 互不認識，以及遷移檔的內嵌資源名稱不變。
- `ContentRules.cs` — `RoServer.Content` 只透過 `RoServer.GameApi` 看遊戲，而且每個內容模組都能被載入。
- `CoreLayerRules.cs` — `RoServer.Core` 底下哪些資料夾不能反過來依賴其他子系統。
- `CrossActorWaitRules.cs` — 找出會讓一張地圖等另一張地圖的程式。
- `WallClockRules.cs` — `src/` 裡直接讀系統時間的地方，必須是審核過的那幾個。
- `TypeLeaks.cs`、`TypeLeaksTests.cs` — 找出公開成員裡用到禁止型別的工具，以及它自己的測試。

## 怎麼修改

- 測試失敗時，先改程式讓它符合規則，不要先放寬規則。
- 規則本身要改時（例如新增一個專案），依 227 PRD §4.4（未公開） 先改目錄與引用規則，再改這裡。
- 新增的允許清單項目要寫原因。

```powershell
dotnet test ro_server/tests/RoServer.Architecture.Tests
```

閘門 `G2-ARCH` 就是看這個專案的結果。

## 相關文件

- [222 系統架構 §2.2](../../../docs/2-dev/22-server/222-architecture.md)：相依方向與禁止規則
- [258 ro_server 設計 §5.9](../../../docs/2-dev/25-programs/258-ro-server-design.md)
