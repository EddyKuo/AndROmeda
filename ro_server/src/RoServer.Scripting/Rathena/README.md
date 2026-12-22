# RoServer.Scripting/Rathena

rAthena 腳本語言的編譯器和直譯器。行為以 rAthena 的 `src/map/script.cpp` 為準，而且編譯出的位元組碼要跟 rAthena 逐段相同，這樣語法層可以直接比對驗證。跟 rAthena 一樣是單趟解析、邊讀邊輸出位元組碼，沒有語法樹。

## 內容

- 讀檔與清單：`MapCatalog.cs`、`NpcFileList.cs`（`scripts_main.conf` 的 `npc:`、`delnpc:`、`import:`，以及 `ro_server/data/import/npc/` 裡的 `.conf`、`.txt`）、`NpcFileParser.cs`（NPC 檔的四欄格式：`script`、`function`、`duplicate`、`warp`、`shop`、`monster`、`mapflag`）。
- 編譯：`ScriptParser.cs`、`ScriptParser.Expr.cs`、`ScriptParser.Syntax.cs`，產出 `ScriptCode.cs`；`COp.cs`（opcode）、`StringTable.cs`、`StrDb.cs`、`CType.cs`。
- 環境：`ScriptEnvironment.cs`（字串表、內建指令、使用者函式、設定、常數）、`BuildinTable.cs`（啟動時從 rAthena 的 `buildin_func[]` 讀指令名稱和參數簽章）、`CppConstantReader.cs`（讀 C++ 標頭裡的常數）、`ScriptConfig.cs`（`conf/script_athena.conf`）。
- 執行：`ScriptVm.cs`（堆疊式直譯器）、`ScriptState.cs`（執行狀態和參數讀取）、`RegDb.cs`（變數容器）、`ScriptRand.cs`。
- 驗證：`Disassembler.cs`（輸出跟 rAthena `DEBUG_DISASM` 同格式的反組譯）、`ScriptCoverage.cs`（設定環境變數 `RO_SCRIPT_COVERAGE` 時記錄執行到的行和分支）。

## 從哪裡開始看

`NpcFileParser.cs` → `ScriptParser.cs` → `ScriptCode.cs` → `ScriptVm.cs` 的 `Run`、`RunFunc` → `ScriptState.cs`。

## 怎麼修改

- 改解析或編譯後，位元組碼必須仍跟 rAthena 相同：跑 `RathenaDisassemblyTests`（閘門 `G-S2`）。若 rAthena 更新造成反組譯摘要改變，照 221 的步驟更新基準。
- 不要新增手寫的指令表或常數表，這些都從 rAthena 原始碼和 `db/const.yml` 讀。
- 執行狀態不綁執行緒：需要等待玩家或時間的指令讓 `ScriptVm.Run` 回傳 `Sleeping` 或 `Paused`，之後由 `../Runtime/NpcRuntime.cs` 恢復。不要在這裡阻塞等待。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~ParserTests|FullyQualifiedName~DisassemblyTests|FullyQualifiedName~ExecutorTests|FullyQualifiedName~ConstantTests|FullyQualifiedName~ScriptRandTests"
```

## 相關文件

- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)：§2.2 單趟編譯器與位元組碼虛擬機、§5 V2 反組譯比對
- 427 V2 腳本反組譯比對（未公開）
- [221 Server 開發指南](../../../../docs/2-dev/22-server/221-server-development.md)：§7 隔一段時間再回來
