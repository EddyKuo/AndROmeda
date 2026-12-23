# ro_server/tests/RoServer.Core.Tests/Pets

寵物（`RoServer.Core/Units/PetPort.cs`）的測試。

## 內容

- `PetTests.cs` — 讀 `pet_db`、捕捉機率公式、捕捉、孵化、用手動時鐘推進的飽食度、餵食、收回蛋、主人離開、進化、換地圖時重送自動餵食設定。

## 怎麼修改

新的寵物規則在 `PetTests.cs` 加測試。連線和存檔相關的在 `RoServer.Integration.Tests/PetTests.cs`，Game API 的在 `RoServer.GameApi.Tests/PetApiTests.cs`。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Pets"
```
