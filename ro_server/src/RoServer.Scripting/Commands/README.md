# RoServer.Scripting/Commands

rAthena 腳本指令的轉接層，306 個檔案。每個類別實作 `IScriptCommand`：從腳本堆疊讀參數，呼叫 Game API，把結果推回堆疊。多數檔案一個指令；用法相近的放在一起，例如 `ScStart.cs` 處理 `sc_start`、`sc_start2`、`sc_start4`，`Setr.cs` 處理 `set`、`setr`。

## 內容

- 一般指令檔：檔名和類別名是指令名稱首字母大寫（`Getitem.cs`、`Bg_create.cs`、`Achievement_condition.cs`），`Names` 列出它處理的 rAthena 指令名稱。
- 共用輔助：`Arrays.cs`、`ItemUiCommand.cs`、`MathCast.cs`、`UnitCommand.cs`。
- 大致分類：流程（`Goto`、`Callfunc`、`Sleep`）、對話（`Mes`、`Next`、`Menu`、`Select`、`Input`）、變數與陣列（`Setr`、`Setarray`、`Getarraysize`）、道具與商店（`Getitem`、`Delitem`、`Countitem`）、角色與戰鬥（`Warp`、`Heal`、`Jobchange`、`Bonus`、`ScStart`、`Monster`）、事件與 NPC 控制（`Donpcevent`、`Initnpctimer`、`Enablenpc`、`Attachrid`）、副本與戰場（`Instance_*`、`Bg_*`、`Agitstart`）、字串與數學（`Atoi`、`Substr`、`Rand`）。

## 從哪裡開始看

`../ScriptCommand.cs` 的 `IScriptCommand` 和 `CommandRegistry.CreateDefault()`，再看一個短的指令，例如 `Atoi.cs`。參數讀法在 `../Rathena/ScriptState.cs`。

## 怎麼修改

1. 確認指令存在於 rAthena 的 `buildin_func[]`；名稱和參數簽章由 `../Rathena/BuildinTable.cs` 在啟動時讀出。
2. 缺少遊戲操作時，先加到 `RoServer.GameApi`。這裡不能引用 `RoServer.Core`。
3. 新增 `public sealed class <指令名>`，放在命名空間 `RoServer.Scripting.Commands`，實作 `IScriptCommand`，要有無參數建構子。`CommandRegistry.CreateDefault()` 會自動找到，不用登記。
4. `Names` 要跟 rAthena 的 `BUILDIN_DEF` 名稱完全相同（區分大小寫）。
5. 參數從索引 2 開始讀（`st.GetNum(2)`、`st.GetStr(2)`、`st.HasData(i)`），回傳值用 `st.PushInt`、`st.PushStr`。`Run` 回傳 `false` 等於 `SCRIPT_CMD_FAILURE`，會中斷腳本；照 rAthena 該指令的行為決定回傳值。
6. 在 `ro_server/tests/RoServer.Scripting.Tests/<功能>CommandTests.cs` 用 `NpcTestApi` 寫測試；需要跟 rAthena 對照時，在 `ro_server/tests/script_conformance/` 加一支測試 NPC。

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~CommandTests|FullyQualifiedName~CommandRegistryTests"
dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict
```

## 相關文件

- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)：§2.4 指令轉接層
- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§2 新增一個腳本指令
