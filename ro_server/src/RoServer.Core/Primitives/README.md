# RoServer.Core/Primitives

多個子系統共用的 rAthena 常數和小型型別。放在一起是為了讓各子系統不用各自重複宣告，也不必為了一個常數互相引用。

## 內容

- `BattleFlags.cs` — 戰鬥旗標和攻擊目標判定用的值（rAthena `battle.hpp`）。
- `BlockType.cs` — 單位種類 `bl_type`（`map.hpp`）。
- `ElementType.cs`、`RaceType.cs`、`WeaponType.cs` — 屬性、種族、武器種類。
- `LookType.cs` — 外觀欄位編號 `_look`。
- `UnitOption.cs` — 外觀選項位元 `e_option`。
- `GameConstants.cs` — 其他被多處使用的單一常數。
- `ClientText.cs` — client 傳來和顯示的文字以位元組保存，一個位元組存成一個 Latin-1 字元。
- `WriteQueue.cs` — 背景資料庫寫入的排隊：依序執行、失敗計數，關機時等到排空。

## 怎麼修改

- 本資料夾不能引用其他 Core 資料夾（`RoServer.Architecture.Tests` 的 `CoreLayerRules.PrimitivesDependOnNoOtherCoreFolder`）。
- 數值以 rAthena 標頭為準，註解寫出來源檔案和行號。只有一個子系統用到的常數留在那個子系統。
- 測試：`dotnet test ro_server/tests/RoServer.Architecture.Tests`，以及 `dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~ClientTextTests"`。
