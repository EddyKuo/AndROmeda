# ro_server/tests/RoServer.Scripting.Tests

`RoServer.Scripting` 的測試：rAthena 腳本的解析、編譯、反組譯比對、直譯器、指令轉接、NPC 執行期、物品腳本，以及 C# 內容和外掛的載入。大部分測試用假的 Game API，不開伺服器；需要 NPC 檔的測試透過 `ro_server/rathena` 讀 rAthena 的腳本。

## 內容

- 解析與執行：`ParserTests`、`ExecutorTests`、`DisassemblyTests`、`ConstantTests`、`ScriptClockTests`、`ScriptRandTests`。
- 與 rAthena 比對：
  - `RathenaDisassemblyTests` — 編譯出的位元組碼跟 rAthena 的反組譯摘要（`Fixtures/rathena-disasm-digest.txt`）逐段相同，閘門 `G-S2`。
  - `ScriptCheckTests` — 對整個 Renewal NPC 目錄跑 `--script-check`（V1）。
- 指令轉接：`*CommandTests`，一個主題一檔；`CommandSweepTests` 用各種參數呼叫每個已轉接的指令；`CommandRegistryTests` 檢查指令登記；`UncoveredCommandTests` 補其他測試沒跑到的指令。
- NPC 執行期：`NpcEventTests`、`NpcPlacementTests`、`NpcUnloadTests`。
- 物品腳本：`ItemScriptTests`、`ItemScriptConcurrencyTests`。
- C# 內容和外掛：`ContentRuntimeTests`、`PluginHostTests`、`PluginApiGroupTests`、`PluginPermissionStoreTests`。外掛測試載入 `../RoServer.SamplePlugin` 建出的 DLL。
- 輔助檔：
  - `ScriptTestEnv.cs` — 從 rAthena 讀一次的腳本環境，所有測試共用。
  - `CommandEnv.cs`、`NpcTestApi.cs` — 指令和 NPC 測試用的假 Game API。
  - `TestPaths.cs` — 找 `ro_server`、`ro_server/rathena` 和 `build/` 的位置。
  - `AssemblyInfo.cs` — 測試類別並行執行的規則，以及必須單獨跑的 `SharedEnvWriters` collection。
  - `TestWait.cs` — 等其他執行緒完成，不用固定的 sleep。
- `Fixtures/` — 比對用的 rAthena 輸出摘要和產生它的工具。

## 從哪裡開始看

`ParserTests.cs` 和 `ExecutorTests.cs` 看腳本怎麼編譯和執行；新增指令時看同主題的 `*CommandTests.cs`。

## 怎麼修改

- 新的腳本指令轉接，在同主題的 `*CommandTests.cs` 加測試，再跑 `--script-check` 確認沒做的指令數有減少。
- 測試會改到共用的 `ScriptTestEnv`（不是經過 `ScriptTestEnv.WithParser`）時，類別要掛 `[Collection(SharedEnvWriters.Name)]`。
- rAthena 更新後要重新產生反組譯摘要，步驟見 427（未公開）；設 `RO_DISASM_WRITE_DIGEST=1` 時 `WriteDumpsWhenAsked` 會改寫 `Fixtures/rathena-disasm-digest.txt`。

```powershell
dotnet test ro_server/tests/RoServer.Scripting.Tests
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~FameCommandTests"
```

## 相關文件

- [224 Script 設計](../../../docs/2-dev/22-server/224-script-design.md)
- [225 擴充手冊 §2](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增一個腳本指令
- 427 V2 腳本反組譯比對（未公開）
- [109 §4.3](../../../docs/1-guide/109-server-command-line-reference.md)：測試用的環境變數
