# RoServer.Scripting/Rathena

rAthena 腳本語言的編譯器和直譯器。行為以 rAthena 的 `src/map/script.cpp` 為準，而且編譯出的位元組碼要跟 rAthena 逐段相同，這樣語法層可以直接比對驗證。跟 rAthena 一樣是單趟解析、邊讀邊輸出位元組碼，沒有語法樹。

## 內容

### 讀檔與清單

| 檔案 | 實作的功能 |
| --- | --- |
| `MapCatalog.cs` | 伺服器有哪些地圖，供解析 NPC 位置時檢查 |
| `NpcFileList.cs` | 要載入哪些 NPC 檔：`scripts_main.conf` 的 `npc:`、`delnpc:`、`import:`，以及 `ro_server/data/import/npc/` 裡的 `.conf`、`.txt` |
| `NpcFileParser.cs` | NPC 檔的四欄格式：`script`、`function`、`duplicate`、`warp`、`shop`、`monster`、`mapflag` |

### 編譯

| 檔案 | 實作的功能 |
| --- | --- |
| `ScriptParser.cs` | 編譯器主體：輸出位元組碼、處理標籤與錯誤訊息 |
| `ScriptParser.Expr.cs` | 運算式、變數與函式呼叫 |
| `ScriptParser.Syntax.cs` | `if`、`for`、`while`、`switch`、`function` 等語法 |
| `ScriptCode.cs` | 編譯結果：位元組碼、標籤與行號對照 |
| `COp.cs` | 位元組碼的指令編號 |
| `StringTable.cs` | 腳本中所有名稱的編號表 |
| `StrDb.cs` | 字串字典，走訪順序跟 rAthena 相同，NPC 事件才會照同樣順序執行 |
| `CType.cs` | C 語言的字元判斷與跳脫字元 |

### 環境

| 檔案 | 實作的功能 |
| --- | --- |
| `ScriptEnvironment.cs` | 字串表、內建指令、使用者函式、設定與常數的集合 |
| `BuildinTable.cs` | 啟動時從 rAthena 的 `buildin_func[]` 讀指令名稱和參數簽章 |
| `CppConstantReader.cs` | 讀 C++ 標頭裡的常數，讓腳本能用 `SC_*`、`Job_*` 等名稱 |
| `ScriptConfig.cs` | `conf/script_athena.conf` 的設定 |

### 執行與驗證

| 檔案 | 實作的功能 |
| --- | --- |
| `ScriptVm.cs` | 堆疊式直譯器：執行位元組碼、運算與變數存取 |
| `ScriptState.cs` | 一段執行中腳本的狀態與參數讀取 |
| `RegDb.cs` | 變數與陣列的容器 |
| `ScriptRand.cs` | 測試用：指定 `rand` 的結果 |
| `Disassembler.cs` | 輸出跟 rAthena `DEBUG_DISASM` 同格式的反組譯 |
| `ScriptCoverage.cs` | 設定環境變數 `RO_SCRIPT_COVERAGE` 時記錄執行到的行和分支 |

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
