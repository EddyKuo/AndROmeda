# RoServer.Scripting

rAthena 腳本的相容引擎：解析並編譯 NPC 檔、執行位元組碼、把每個腳本指令轉成 Game API 呼叫，以及 NPC 的對話、事件、計時器。C# 內容和 L2 外掛的載入、卸載、熱重載也在這裡。只引用 `RoServer.GameApi`。

## 內容

- `Rathena/` — 解析器、編譯器、反組譯器和直譯器。編譯出來的位元組碼要跟 rAthena 逐段相同。
- `Commands/` — 指令轉接，一個檔案一個指令（或一組用法相近的指令）。
- `Runtime/` — NPC 執行期：點擊和觸發區開始執行、暫停等玩家回應、計時器、事件、變數。
- `ContentHost/` — C# 內容和外掛的宿主。
- `ScriptCommand.cs` — `IScriptCommand`（`Names`、`Run`）和 `CommandRegistry`；`CreateDefault()` 用反射收集 `Commands/` 的所有指令。
- `ScriptHost.cs` — 執行器需要伺服器提供的介面（`IScriptHost`、`IScriptVariableStore`），以及測試和 `--script-check` 用的記憶體實作。
- `ItemScripts.cs`、`ItemScriptStubs.cs` — 物品腳本（`Script`、`EquipScript`、`UnEquipScript`）的執行器，以及物品腳本專用的暫代指令（只記錄、不做事，NPC 腳本和 `--script-check` 仍算未轉接）。
- `AchievementScripts.cs` — 成就的條件和獎勵腳本。
- `ScriptCheck.cs` — `--script-check`：列出 NPC 用到但還沒轉接的指令。`dev` 模式停用用到這些指令的 NPC，`strict` 模式直接判定失敗。
- `ScriptDisassemblyDump.cs` — `--script-disasm`：輸出所有腳本的反組譯，並跟 rAthena 的輸出比對。
- `RoServer.Scripting.csproj` — 專案檔：只引用 `RoServer.GameApi`。

## 從哪裡開始看

1. `Rathena/ScriptParser.cs` 和 `Rathena/ScriptVm.cs`：腳本怎麼變成位元組碼、怎麼執行。
2. `ScriptCommand.cs` 和 `Commands/` 裡的一個簡單指令（例如 `Atoi.cs`）。
3. `Runtime/NpcRuntime.cs`：點擊 NPC 到對話結束的流程。

## 怎麼修改

- 不能引用 `RoServer.Core`；所有遊戲狀態讀寫都經過 `IGameApi`（`RoServer.Architecture.Tests` 的 `ReferenceRules`）。缺少的操作先加到 Game API。
- 指令名稱和參數簽章是啟動時從 rAthena 的 `src/map/script.cpp` 讀的（`Rathena/BuildinTable.cs`），不要另外手寫一份表。
- 轉接的指令越多越好，但閘門 `G-S1` 規定「NPC 用到但未轉接的指令數」和「被停用的 NPC 數」只能減少。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests
dotnet run --project ro_server/src/RoServer.Host -- --script-check --script-mode strict
```

## 相關文件

- [224 Script 設計](../../../docs/2-dev/22-server/224-script-design.md)
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§2 新增一個腳本指令、§4A 外掛
- 427 V2 腳本反組譯比對（未公開）
