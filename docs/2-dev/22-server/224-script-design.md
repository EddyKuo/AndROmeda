# 224 Script 設計

> 依據 commit：`9ad16e0`｜日期：2026-12-16
> 適用範圍：`ro_server/src/RoServer.Scripting/`、`ro_server/src/RoServer.Content/`、`ro_server/src/RoServer.Host/`（腳本橋接與持久化）、`ro_server/tests/script_conformance/`

本文件說明 `ro_server` 如何同時承載既有的 rAthena 腳本（NPC、物品、成就）與以 C# 撰寫的新內容 NPC，涵蓋解析與虛擬機結構、非阻塞執行模型、變數與持久化、靜態覆蓋與反組譯驗證，以及雙邊一致性測試。

---

## 1. 三種腳本來源

`ro_server` 將腳本與內容明確區分為三條來源路徑，共用底層的 Game API 與變數儲存，但各自的載入與執行生命週期不同：

| 來源 | 檔案位置 | 解析與執行元件 | 觸發與生命週期 |
| --- | --- | --- | --- |
| **(a) rAthena NPC 腳本** | 直接讀取 `upstream/rathena/npc/`（依 `conf/map_athena.conf` 與 `npc/re/scripts_main.conf`）及 `ro_server/data/import/npc/`（`NpcFileList.cs:70-105`、`ScriptCheck.cs:72-84`） | `RoServer.Scripting.Rathena` 解析為 `ScriptCode` 位元組碼，由 `NpcRuntime` + `ScriptVm` 執行（`NpcSetup.cs:61-74`） | 隨開服載入並放置於地圖；支援 `@reloadnpcfile` 單檔重載（`NpcSetup.cs:120-160`） |
| **(b) 物品／成就內嵌腳本** | `db/re/item_db*.yml`（`Script`、`EquipScript`、`UnEquipScript`）與 `db/achievement_db.yml`（`Condition`、`Rewards.Script`） | `ItemScriptRunner`（`ItemScripts.cs:84-175`）與 `AchievementScriptRunner`（`AchievementScripts.cs:43-139`），以 `ParseOptions.IgnoreExternalBrackets` 動態編譯並快取於 `ConcurrentDictionary<string, ScriptCode?>` | 裝備計算、使用物品、穿脫裝備、成就條件檢查與領獎時即時執行；無 NPC 與對話視窗，同步跑到結束 |
| **(c) C# 新內容 NPC** | `ro_server/src/RoServer.Content/Authoring/`（`ContentNpc.cs`、`Talk.cs`）與 `ro_server/src/RoServer.Content/Npcs/`（範例 `PronteraGreeter.cs`） | `ContentRuntime`（`ContentHost/ContentRuntime.cs:25-401`）以 `ContentLoadContext` 載入並透過 `IGameApi` 驅動 | 生產模式載入內建 `RoServer.Content` 組件；開發模式（`ContentHotReload`）以可回收 `AssemblyLoadContext` 監看資料夾 `*.dll` 熱重載（`ContentSetup.cs:39-50`、`ContentRuntime.cs:104-173`） |

### 1.1 三條路徑的匯流點

- **共享字串表與變數儲存**：開服載入 NPC 腳本後，`GameServer` 會呼叫 `ItemScripts.Runner.Share(Npcs.Environment, Npcs.Runtime.Vars)`（`GameServer.cs:96`）與 `achievementScripts.Share(..., ScriptVars.Vars, ItemScripts.Runner.Gate)`（`GameServer.cs:105`），讓 NPC、物品、成就三種腳本共用同一份 `StringTable`、`ScriptVariables` 與互斥鎖 `Gate`，確保角色／帳號變數（例如 `#CASHPOINTS`、成就條件暫存的 `ARG0..n`）完全一致。
- **統一對話與點擊入口**：`ContentSetup.Load` 會把 `world.NpcScripts` 包裝成 `ContentSetup.Scripts`（`ContentSetup.cs:48, 101-117`），點擊 NPC 時若 `content.Owns(npcId)` 為真就導向 `ContentRuntime.Click`，否則導向 rAthena `NpcRuntime.Click`。兩者都開啟相同的 Game API `Dialog` session，對 client 完全透明。
- **唯一名稱互斥**：`ContentRuntime.Check` 會透過 `IContentWorld.LegacyNpc(unique)` 檢查每個 C# NPC 的唯一名（`ContentRuntime.cs:228-229`、`ContentSetup.cs:68-74`），若 rAthena 腳本已定義同名 NPC 則直接拒絕載入並拋出 `ContentLoadException`。

---

## 2. `RoServer.Scripting` 結構

`ro_server/src/RoServer.Scripting/` 依職責劃分為七個區塊：

### 2.1 整體資料流

```mermaid
flowchart LR
    subgraph Sources["腳本來源"]
        NPC["upstream/rathena/npc/*.txt<br/>+ data/import/npc/*"]
        YAML["item_db*.yml /<br/>achievement_db.yml"]
        CS["RoServer.Content<br/>(*.dll / ContentNpc)"]
    end

    subgraph Parse["解析與編譯 (Rathena/)"]
        FL["NpcFileList<br/>+ MapCatalog"]
        FP["NpcFileParser<br/>(Tab 欄位切分)"]
        SP["ScriptParser<br/>(單趟遞迴下降 → 位元組碼)"]
        ENV["ScriptEnvironment<br/>(BuildinTable + CppConstantReader<br/>+ StringTable)"]
        CODE["ScriptCode<br/>(byte[] Code + Labels + Local)"]
    end

    subgraph Check["靜態檢驗與驗證"]
        SC["ScriptCheck<br/>(V1 涵蓋 / dev|strict)"]
        DIS["ScriptDisassemblyDump<br/>+ Disassembler (V2)"]
    end

    subgraph Exec["執行層"]
        REG["CommandRegistry<br/>(Commands/*.cs 轉接器)"]
        VM["ScriptVm + ScriptState<br/>(堆疊式位元組碼直譯器)"]
        RT["NpcRuntime<br/>(對話 / 事件 / 計時器)"]
        IR["ItemScriptRunner /<br/>AchievementScriptRunner"]
        CR["ContentRuntime<br/>(ContentLoadContext 熱重載)"]
    end

    API["IGameApi<br/>(Dialog / Inventory / Movement /<br/>Npc / Player / Variables / World ...)"]

    NPC --> FL --> FP --> SP
    ENV --> SP
    SP --> CODE
    YAML --> SP
    CODE --> SC
    CODE --> DIS
    CODE --> RT
    CODE --> IR
    REG --> VM
    RT --> VM
    IR --> VM
    VM --> REG
    REG --> API
    CS --> CR --> API
```

### 2.2 `Rathena/`：單趟編譯器與位元組碼虛擬機

`ro_server/src/RoServer.Scripting/Rathena/` 共 21 個 `.cs` 檔，直接移植自 `upstream/rathena`（commit `1c33058`，GPL-3.0）。

> **關鍵架構事實：沒有獨立的 Lexer 與 AST。**
> rAthena 原版即採用**單趟手寫遞迴下降（single-pass recursive-descent）**，`ScriptParser`（`ScriptParser.cs`、`ScriptParser.Expr.cs`、`ScriptParser.Syntax.cs`）直接以索引掃描 `SourceText` 的原始 Latin-1/位元組緩衝區（`SkipSpace`、`SkipWord`、`AddWord`），邊解析邊將 `COp` 位元組碼發射到 `byte[] _code`；遇到 `if`/`for`/`while`/`switch` 時，比照 rAthena 以 `ParseGenerated` 動態產生輔助語句（例如 `goto __IF0_FIN;`）再遞迴送回 `ParseLine` 編譯，並透過 `StringTable` 進行標籤回填（backpatch）。因此解析產物直接就是 `ScriptCode`（`ScriptCode.cs:13-41`），沒有中介 AST 節點樹。

主要檔案分工：

| 檔案 | 職責 | 對應 rAthena |
| --- | --- | --- |
| `BuildinTable.cs` | 啟動時直接從 `upstream/rathena/src/map/script.cpp` 的 `buildin_func[]`（及 `src/custom/script_def.inc`）解析內建指令名稱與參數簽章，避免複製上游定義表 | `add_buildin_func` / `buildin_func[]` |
| `CppConstantReader.cs` | 內建輕量 C 前置處理器與 enum 求值器，讀取 `script_constants.hpp` 與相關 header 的常數 | `script_hardcoded_constants` |
| `ScriptEnvironment.cs` | 集中持有 `StringTable`、`Buildins`、`UserFunctions`（`userfunc_db`）、`ScriptConfig`（`conf/script_athena.conf`）與常數表（`db/const.yml` + C++ 常數） | `do_init_script` 全域狀態 |
| `MapCatalog.cs`、`NpcFileList.cs` | 讀取 `map_athena.conf`、`map_index.txt`、mapcache 標頭與 `scripts_main.conf`（含 `npc:`、`delnpc:`、`import:` 與 `data/import/npc/`） | `map_config_read`、`map_reloadnpc_sub` |
| `NpcFileParser.cs` | 切分 NPC 檔的四欄 Tab 格式（`w1\tw2\tw3\tw4`），辨識 `script`、`function`、`duplicate`、`warp`、`shop`、`monster`、`mapflag`，呼叫 `ScriptParser` 編譯腳本區段 | `npc_parsesrcfile`、`npc_parse_*` |
| `ScriptParser.cs` / `.Expr.cs` / `.Syntax.cs` | 單趟解析運算式、變數、語法結構並輸出 `ScriptCode`（附 `LinePositions`/`LineNumbers` 供除錯與覆蓋率） | `parse_script_`、`parse_expr`、`parse_syntax` |
| `COp.cs`、`ScriptCode.cs`、`StringTable.cs`、`CType.cs`、`StrDb.cs` | 位元組碼 opcode（`C_NOP`～`C_SUB_PRE`）、腳本產物（含 `Local` NPC 變數庫與 `Labels`）、字串表與 rAthena 相容的字元／雜湊表 | `enum c_op`、`struct script_code`、`str_data` |
| `ScriptState.cs`、`ScriptVm.cs`、`RegDb.cs`、`ScriptRand.cs` | 堆疊式直譯器、執行狀態、變數容器（每庫自帶 `Lock` 支援多地圖 actor 並行存取） | `script_state`、`run_script_main`、`reg_db` |
| `Disassembler.cs` | 將 `ScriptCode.Code` 反組譯為與 rAthena `DEBUG_DISASM` 相容的文字格式 | `script.cpp:2623-2655` |
| `ScriptCoverage.cs` | V4 覆蓋率追蹤（非 rAthena 原有）：由環境變數 `RO_SCRIPT_COVERAGE` 啟用，記錄執行到的行號與 `jump_zero` 分支，每 30 秒及結束時寫出 JSON | `ro_server` 自研 |

### 2.3 `Runtime/`：執行期管理與 Yield 機制

`ro_server/src/RoServer.Scripting/Runtime/` 包含 11 個 `.cs` 檔：

- **`NpcRuntime.cs`（與 `.Timers.cs`、`.EventTimers.cs`、`.AtCommands.cs`、`.Instances.cs`）**：實作 `INpcScriptHost`，管理已註冊 NPC、進行中腳本（`_byChar` / `_byState`）、事件匯出表（`_events` / `_eventsNoCase` / `_scriptEvents`）、玩家事件佇列（`_eventQueue`，上限 `MaxEventQueue = 2`）、NPC 計時器（`OnTimer<ms>`）、玩家事件計時器（`addtimer`/`deltimer`，上限 `MaxEventTimer = 32`）、`@bindatcmd` 與副本變數生命週期。
- **`NpcDialog.cs`**：定義 `NpcDialog`（對應 `mes_active`、`menu_or_input`、`npc_menu`、`npc_amount`、`npc_str`、`callshop`）、`INpcScriptHost` 與 `NpcCommand` 共用輔助（含跨 actor 非同步等待 `NpcCommand.Wait<T>`）。
- **`MenuOptions.cs`**：`menu`、`select`、`prompt` 共用的選項切分（以 `:` 分隔、上限 2047 bytes 與 254 個選項）、顯示與選擇回寫（`@menu`）。
- **`NpcPlacements.cs`**：將 `NpcDefinition` 轉為地圖放置資料（`Warp`/`Shop`/`Script`），並標記被 `ScriptCheck` 停用的 NPC。
- **`ScriptVariables.cs`、`ScriptVarSnapshots.cs`、`PlayerParams.cs`**：各作用域變數的 `RegDb` 管理、快照與玩家參數（`pc_readparam`/`pc_setparam`）轉接。

#### 堆疊與 Yield（非阻塞暫停）機制

`ScriptState` 是純託管物件，**不綁定任何作業系統執行緒**（`ScriptState.cs:11-12`）。`ScriptStack` 預設配置 64 格 `ScriptData[]`（每次滿了擴增 64 格，`ScriptState.cs:49-55`），並維護：
- `Sp`：目前堆疊頂端；
- `DefSp`：目前函式呼叫框的基準位置（`C_EOL` 會清掉 `[DefSp, Sp)` 上未使用的回傳值，`ScriptVm.cs:104-109`）；
- `Scope`：目前函式作用域的 `.@` 區域變數 `RegDb`。

當指令需要等待外部時間或玩家輸入時，VM 透過 `ScriptRunState` 與 `RunResult`（`Ended` / `Sleeping` / `Paused`）將控制權交還給 `NpcRuntime`，完全不阻塞地圖 actor 執行緒：

| 指令類型 | 第一次執行時行為 | `ScriptVm.Run` 回傳 | 恢復方式 |
| --- | --- | --- | --- |
| **`sleep` / `sleep2`**（`Commands/Sleep.cs`） | 設 `st.State = ScriptRunState.RerunLine`、`st.SleepTick = ticks`（`sleep` 還會先 `st.Rid = 0` 解除玩家綁定） | `RunResult(RunStatus.Sleeping, ticks)`（`ScriptVm.cs:187`） | `NpcRuntime.After` 向 `IScriptScheduler.After` / `AfterNpc` 排程計時器；到期（或被 `awake` 提前喚醒）呼叫 `Vm.Resume(st)`，重新執行該指令將 `State` 改回 `Run`（`NpcRuntime.cs:726-748`） |
| **`menu` / `select` / `prompt`**（`Commands/Menu.cs`、`MenuOptions.cs:65-82`） | 設 `d.MenuOrInput = true`、`st.State = ScriptRunState.RerunLine`，呼叫 `h.Await(st, Api.Dialog.Choose(...), resume)` | `RunResult(RunStatus.Paused)`（`ScriptVm.cs:188`） | 玩家回覆封包完成 `ValueTask`，`NpcRuntime.Await` 將 `resume` 派回玩家地圖佇列，寫入 `d.NpcMenu` 後再次呼叫 `Vm.Run(st)`；因 `State == RerunLine`，`RunFunc` 重新進入該指令讀取結果（`ScriptVm.cs:88-92`、`NpcRuntime.cs:784-809`） |
| **`input`**（`Commands/Input.cs:31-66`） | 設 `d.MenuOrInput = true`、`st.State = ScriptRunState.RerunLine`，呼叫 `h.Await` 等待 `Dialog.InputText` 或 `Dialog.InputNumber` | `RunResult(RunStatus.Paused)` | 同上，回寫 `d.NpcStr` 或 `d.NpcAmount`，重跑 `Input.Run` 寫入目標變數並依上下限推入 `-1`/`0`/`1` |
| **`next` / `close`** | 設 `st.State = ScriptRunState.Stop`（或 `Close`），呼叫 `h.Await` 等待玩家按下按鈕 | `RunResult(RunStatus.Paused)` | 玩家確認後 `resume` 設回 `Run`（或 `End`），繼續執行下一道指令 |
| **跨 actor 同步 API**（`NpcCommand.Wait<T>`，`NpcDialog.cs:73-87`） | 若 `ValueTask<T>` 尚未就緒，設 `st.State = Stop` 與 `st.Waiting = true` 並呼叫 `h.Await` | `RunResult(RunStatus.Paused)`（即使無綁定玩家也會暫停，`ScriptVm.cs:186`） | 回應到達後派回原佇列，清除 `Waiting` 並繼續執行 |

### 2.4 `Commands/`：指令轉接層

實測掃描 `ro_server/src/RoServer.Scripting/Commands/`（commit `9ad16e0`）：
- **檔案總數**：297 個 `.cs` 檔，其中 4 個為共用輔助檔（`Arrays.cs`、`ItemUiCommand.cs`、`MathCast.cs`、`UnitCommand.cs`，不含 `IScriptCommand`），其餘 293 個為指令轉接檔。
- **類別與指令數**：共 **393 個** `IScriptCommand` 實作類別，註冊 **455 個**不重複的 rAthena 指令名稱（36 個檔案內含多個相關類別，例如 `Bindatcmd.cs` 含 4 類、`Gethominfo.cs` 含 5 類；35 個類別同時服務多個相近指令名，例如 `Bonus.cs` 對應 `bonus`～`bonus5`、`Enablenpc.cs` 對應 8 個 NPC 顯隱指令、`Close.cs` 對應 `close`/`close3`）。

代表性指令分組（節錄）：

| 功能領域 | 代表轉接檔與對應指令 |
| --- | --- |
| 流程與呼叫 | `Goto.cs`、`JumpZero.cs`、`End.cs`、`Return.cs`、`Callfunc.cs`、`Callsub.cs`、`Sleep.cs`、`Sleep2.cs`、`Awake.cs`、`Freeloop.cs` |
| 對話與介面 | `Mes.cs`、`Next.cs`、`Close.cs`（`close`/`close3`）、`Close2.cs`、`Menu.cs`、`Select.cs`、`Prompt.cs`、`Input.cs`、`Cutin.cs`、`Progressbar.cs`、`Openstylist.cs` |
| 變數與陣列 | `Set.cs`、`Setd.cs`、`Getd.cs`、`Setarray.cs`、`Copyarray.cs`、`Deletearray.cs`、`Cleararray.cs`、`Getarraysize.cs`、`Inarray.cs`、`Implode.cs`、`Explode.cs` |
| 道具、裝備與商店 | `Getitem.cs`、`Getitem2.cs`、`Delitem.cs`、`Countitem.cs`、`Checkweight.cs`、`Consumeitem.cs`、`Getinventorylist.cs`、`Isequipped.cs`、`Npcshopupdate.cs`（含 `callshop`、`savepoint` 等） |
| 角色、移動與戰鬥 | `Warp.cs`、`Warpparty.cs`、`Heal.cs`、`Percentheal.cs`、`Jobchange.cs`、`Getexp.cs`、`Bonus.cs`、`Autobonus.cs`、`ScStart.cs`、`BonusScript.cs`、`Monster.cs`、`Areamonster.cs` |
| 事件、計時器與 NPC 控制 | `Donpcevent.cs`、`Doevent.cs`、`Initnpctimer.cs`、`Startnpctimer.cs`、`Stopnpctimer.cs`、`Addtimer.cs`（`addtimer`/`deltimer`）、`Enablenpc.cs`、`Attachrid.cs`、`Detachrid.cs`、`Bindatcmd.cs` |
| 社群、戰場與副本 | `Instance_create.cs` 等副本指令、`Bg_create.cs` 等戰場指令、`Agitstart.cs`～`Agitcheck3.cs`、`Waitingroom.cs`、`Achievementadd.cs`～`Achievementupdate.cs`、`Clan_join.cs` |
| 字串與數學 | `Atoi.cs`（`atoi`/`axtoi`/`strtol`）、`Compare.cs`、`Substr.cs`、`Strtolower.cs`、`Strtoupper.cs`、`Charat.cs`、`Minmax.cs`、`Pow.cs`、`Rand.cs` |

#### 註冊方式與參數解析

- **自動註冊**：`CommandRegistry.CreateDefault()`（`ScriptCommand.cs:32-40`）透過反射掃描 `RoServer.Scripting` 組件中命名空間為 `RoServer.Scripting.Commands`、非抽象且實作 `IScriptCommand` 的所有類別，建立實例並將其 `Names` 逐一註冊到 `Dictionary<string, IScriptCommand>`。物品與成就腳本會額外疊加 `ItemScriptStubs.All`（`ItemScripts.cs:133-139`）。
- **參數解析**：`RunFunc`（`ScriptVm.cs:208-259`）在堆疊上尋找 `C_ARG`，設定 `st.Start`（指令名稱 `C_NAME`）與 `st.End`（最後參數之後）。各轉接器使用 `ScriptState` 上對應 rAthena 巨集的輔助方法讀取參數（`ScriptState.cs:124-156`）：索引 `0` 是指令名、`1` 是 `C_ARG`，**實際參數從索引 `2` 開始**（`st.HasData(i)`、`st.GetNum(i)`、`st.GetNum64(i)`、`st.GetStr(i)`、`st.GetData(i)`、`st.GetRef(i)`），回傳值則透過 `st.PushInt`/`st.PushStr`/`st.PushConstStr`/`st.PushNil` 推上堆疊。若 `WarnFuncMismatchArgTypes` 開啟，VM 會在執行前比對 `BuildinTable` 讀入的參數簽章（`v`/`s`/`i`/`r`/`l`/`?`/`*`，`ScriptVm.cs:285-308`）。

### 2.5 其他頂層元件

- **`ScriptHost.cs`**：定義 `VarScope`、`IScriptVariableStore`、`IScriptHost` 以及供測試與 `--script-check` 使用的記憶體實作 `InMemoryScriptHost`。
- **`ContentHost/`**（`ContentRuntime.cs`、`ContentLoadContext.cs`、`IContentWorld.cs`）：C# 內容 NPC 的載入器與生命週期管理（見第 1、7 節）。
- **`ScriptCheck.cs`**：V1 靜態涵蓋與 `dev`/`strict` 啟動檢查器（見第 4 節）。
- **`ScriptDisassemblyDump.cs`**：V2 反組譯輸出、正規化、SHA-256 摘要與 rAthena log 比對器（見第 5 節）。

---

## 3. 執行模型

### 3.1 執行緒與排程約束

依 `NpcRuntime.cs:20-26` 與 `NpcSetup.cs:5-7, 270-304`：
- **有綁定玩家的腳本**：永遠在該玩家目前所屬地圖的 `MapActor` 佇列上執行（`MapScheduler.Post`）。
- **無綁定玩家的腳本**（`OnInit`、`OnTimer`、時鐘事件、`donpcevent`、無人擊殺的魔物事件、`sleep` 解除綁定後的後續）：統一在獨立的 `npc-events` `MapActor`（`WaitsOnMaps = true`）上執行（`NpcSetup.cs:68, 296-303`）。
- **防死鎖規則**：地圖 actor 只會對 `npc-events` 單向 `Post` 而絕不等待它，因此 `npc-events` 可以透過同步 Game API 呼叫向各個地圖 actor 詢問狀態而不致死鎖。

### 3.2 NPC 對話生命週期（開始 → 暫停 → 恢復 → 結束）

1. **開始**：玩家點擊 NPC → `Map` 呼叫 `world.NpcScripts.Click(npcId, charId)` → `NpcRuntime.Click` 呼叫 `Start(npcId, charId, pos: 0)`（`NpcRuntime.cs:388, 661-678`）。先檢查 `IsBusy(charId)`（每個玩家同時只能執行一個腳本），再透過 `Api.Dialog.Open` 開啟對話 session，建立 `Running` 與 `NpcDialog` 登記進 `_byChar[charId]`，配置 `ScriptState` 並呼叫 `Drive` → `Vm.Run(st)`。
2. **暫停**：執行到 `mes`/`next`/`menu`/`select`/`prompt`/`input`/`close` 或 `sleep`/`sleep2` 時，指令透過 `NpcRuntime.Await` 掛載 `ValueTask` 回呼（或設定 `SleepTick`），將 `st.State` 改為 `Stop`/`Close`/`RerunLine`，`Vm.Run` 跳出迴圈並回傳 `Paused` 或 `Sleeping`（`ScriptVm.cs:186-188`）。此時 actor 執行緒立刻釋放去處理其他封包。
3. **恢復**：
   - 對話回應抵達 → `Await` 的 `ContinueWith` 將回呼透過 `_scheduler.Post(charId, ...)` 派回玩家地圖佇列，執行 `resume` 更新 `NpcDialog` 與 `st.State`，再次透過 `Drive` 呼叫 `Vm.Run(st)`（`NpcRuntime.cs:784-809`）。若 `Drive` 發生重入（例如 `ValueTask` 同步完成），新步驟會排入 `r.Deferred` 佇列依序執行（`NpcRuntime.cs:694-716`）。
   - 休眠到期 → `After` 排程的計時器觸發 `Vm.Resume(st)`；若玩家已下線則清除 `st.Rid` 並將 `State` 設為 `End`（`ScriptVm.cs:69-79`）。
4. **結束**：腳本走到 `C_NOP`、`end`、對話被取消、或玩家登出（`Logout`，`NpcRuntime.cs:593-610`）時，`Vm.Run` 清空堆疊並回傳 `RunStatus.Ended` → `NpcRuntime.After` 呼叫 `DetachRid(r, dequeue: true)`（`NpcRuntime.cs:722-725, 755-769`），從 `_byChar` 移除、呼叫 `Api.Dialog.Release`（不額外送封包），最後呼叫 `Dequeue(charId)` 於 100 ms 後觸發玩家事件佇列中的下一個待辦事件（`NpcRuntime.cs:484-500`）。

#### 腳本執行實例狀態轉換（UML 狀態圖）

下圖呈現單一腳本實例在 `ScriptVm`（`ScriptRunState` 與 `RunStatus`，見 `Rathena/ScriptState.cs:16`、`ScriptVm.cs:31-39`）、`NpcRuntime`（`Runtime/NpcRuntime.cs:718-809`）與 `DialogSessions`（`DialogStep`，見 `Core/Api/DialogSessions.cs:24`）之間的實際狀態轉換：

```mermaid
stateDiagram-v2
    [*] --> Alloc : Vm.Alloc() / Start()
    Alloc --> Running : Vm.Run(st) [ScriptRunState.Run]

    state "Running (執行中)" as Running
    state "WaitNext (等待下一步)" as WaitNext
    state "WaitMenu (等待選單)" as WaitMenu
    state "WaitInput (等待輸入)" as WaitInput
    state "WaitClose (等待關閉)" as WaitClose
    state "WaitApi (等待跨 Actor API)" as WaitApi
    state "Sleeping (休眠中)" as Sleeping
    state "Ended (已結束)" as Ended

    Running --> WaitNext : next (Stop + Paused / DialogStep.WaitNext)
    WaitNext --> Running : AnswerNext / Drive → Vm.Run
    WaitNext --> Ended : Cancel / Logout → ScriptRunState.End

    Running --> WaitMenu : menu / select / prompt (RerunLine + Paused / WaitMenu)
    WaitMenu --> Running : AnswerMenu(1..N) / RerunLine 重入
    WaitMenu --> Ended : AnswerMenu(255 取消) 或 Cancel

    Running --> WaitInput : input (RerunLine + Paused / WaitNumber 或 WaitText)
    WaitInput --> Running : AnswerNumber / AnswerText / RerunLine 重入
    WaitInput --> Ended : Cancel / Logout

    Running --> WaitClose : close / close2 / close3 (Close + Paused / WaitClose)
    WaitClose --> Running : close2 AnswerClose → 繼續執行
    WaitClose --> Ended : close / close3 AnswerClose → End

    Running --> WaitApi : NpcCommand.Wait (Stop + Waiting=true + Paused)
    WaitApi --> Running : ValueTask 完成 / 派回原佇列

    Running --> Sleeping : sleep / sleep2 (RerunLine + SleepTick 大於 0 + Sleeping)
    Sleeping --> Running : 計時器到期或 awake / Vm.Resume(st)
    Sleeping --> Ended : sleep2 玩家離線 / Rid=0 → End

    Running --> Ended : C_NOP / end / 錯誤 / 迴圈上限 (End + RunStatus.Ended)
    Ended --> [*] : DetachRid() + Dialog.Release() + Dequeue()
```

#### NPC 對話非阻塞 Yield / Resume 互動（UML 循序圖）

以下以玩家點擊 NPC 觸發 `mes` → `next` → `select` → `close` 為例，呈現 `RO Client`、`MapServer`（與 `MapInstance.Actor`）、`NpcRuntime`（`INpcScriptHost`）、`ScriptVm`（與 `ScriptState`）以及 Game API 的對話群組（`DialogApiService`，含 `DialogSessions` 與 `DialogPackets`）之間的非阻塞 yield／resume 互動（依據 `MapServer.cs:175-219`、`NpcRuntime.cs:661-809`、`Commands/Mes.cs`、`Next.cs`、`Select.cs`、`Close.cs`、`DialogSessions.cs`、`DialogPackets.cs`）：

```mermaid
sequenceDiagram
    participant Client as RO Client
    participant Map as MapServer<br/>(MapInstance.Actor)
    participant Host as NpcRuntime<br/>(INpcScriptHost)
    participant VM as ScriptVm<br/>+ ScriptState
    participant API as DialogApiService<br/>(DialogSessions / DialogPackets)

    Client->>Map: CzContactnpc(NpcId)
    Map->>Host: Post → NpcRuntime.Click(npcId, charId)
    Host->>API: Dialog.Open(ctx, npcId)
    API-->>Host: ApiResult(sessionId) [DialogStep.Running]
    Host->>VM: Drive → Vm.Alloc() & Vm.Run(st)

    Note over VM,API: 1. 執行 mes：同步送出對話文字
    VM->>API: Mes.Run → Dialog.Say(ctx, text)
    API-->>Client: DialogPackets.Say → ZcSayDialog

    Note over VM,API: 2. 執行 next：Yield（非阻塞暫停）
    VM->>API: Next.Run 設 State=Stop → Dialog.Next(ctx)
    API-->>Client: DialogPackets.NextButton → ZcWaitDialog
    API-->>VM: ValueTask (等待 TaskCompletionSource [WaitNext])
    VM->>Host: Await(st, task, resume)
    VM-->>Host: RunResult(RunStatus.Paused)
    Note over Map: MapInstance.Actor 執行緒立即釋放

    Client->>Map: CzReqNextScript(NpcId)
    Map->>API: Post → Dialogs.AnswerNext(charId, npcId)
    API->>Host: ValueTask 完成 → _scheduler.Post(charId)
    Host->>VM: Drive → resume() & Vm.Run(st) [State=Run]

    Note over VM,API: 3. 執行 select：RerunLine Yield
    VM->>API: Select.Run 設 MenuOrInput=true, State=RerunLine<br/>→ Dialog.Choose(ctx, menu)
    API-->>Client: DialogPackets.Menu → ZcMenuList
    API-->>VM: ValueTask (等待 [WaitMenu])
    VM->>Host: Await(st, task, resume)
    VM-->>Host: RunResult(RunStatus.Paused)

    Client->>Map: CzChooseMenu(NpcId, Choice)
    Map->>API: Post → Dialogs.AnswerMenu(charId, npcId, choice)
    API->>Host: ValueTask 完成 → _scheduler.Post(charId)
    Host->>VM: Drive → resume(寫入 d.NpcMenu) & Vm.Run(st)
    Note over VM: State==RerunLine 重入 Select.Run，<br/>推入選項並設 State=Run

    Note over VM,API: 4. 執行 close：等待關閉並結束
    VM->>API: Close.Run 設 State=Close → Dialog.Close(ctx)
    API-->>Client: DialogPackets.CloseButton → ZcCloseDialog
    API-->>VM: ValueTask (等待 [WaitClose])
    VM->>Host: Await(st, task, _ => State=End)
    VM-->>Host: RunResult(RunStatus.Paused)

    Client->>Map: CzCloseDialog(NpcId)
    Map->>API: Post → Dialogs.AnswerClose(charId, npcId)
    API->>API: DialogSessions.Finish [DialogStep.Closed]
    API->>Host: ValueTask 完成 → _scheduler.Post(charId)
    Host->>VM: Drive → State=End & Vm.Run(st)
    VM-->>Host: PopStack → RunResult(RunStatus.Ended)
    Host->>API: After → DetachRid → Dialog.Release(ctx) & Dequeue(charId)
```

### 3.3 計時器與事件標籤

- **事件匯出**：`NpcRuntime.Register` 走訪 `ScriptCode.Labels`（上限 `NameLength = 24`），凡以 `On` 開頭（不分大小寫）的標籤都匯出至 `_events`（鍵為 `<ExName>::<Label>`，長度截斷於 `EventNameLength - 1`，`NpcRuntime.cs:196-206`）；凡符合 `OnTimer<整數ms>` 格式者額外排序寫入 `NpcState.TimerEvents`（`NpcRuntime.cs:215-229`）。
- **開服與時鐘事件**：`NpcRuntime.Start()`（於伺服器變數與商店庫存載入完畢後呼叫，`GameServer.cs:108-113`）先訂閱 Game API 玩家事件，再於 `npc-events` actor 上執行全部 NPC 的 `OnInit`，並於 100 ms 後啟動每秒一次的 `ClockTick`（`NpcRuntime.cs:281-326`），依本機時間觸發 `OnMinuteMM`、`OnClockHHMM`、`On<Day>HHMM`、`OnHourHH`、`OnDayMMDD`。
- **`OnTouch_` / `OnTouch`**：由地圖層偵測進入 NPC 觸發範圍後呼叫 `NpcRuntime.Event(npcId, charId, label)`，經 `EventSub` 確認 NPC 未停用、玩家未超出觸發區域且未隱身（`Cloaked`），若玩家忙碌則排入 `_eventQueue`（最多 2 筆，否則記錄滿佇列警告，`NpcRuntime.cs:394-468`）。
- **玩家／系統事件（`NPCE_*`）**：`SubscribePlayerEvents`（`NpcRuntime.cs:516-568`）透過 `IGameApi.Events` 訂閱並轉發 `OnPCLoginEvent`、`OnPCLogoutEvent`、`OnPCLoadMapEvent`（需地圖設 `MF_LOADEVENT`）、`OnPCBaseLvUpEvent`、`OnPCJobLvUpEvent`、`OnPCDieEvent`、`OnPCKillEvent`、`OnNPCKillEvent`、`OnPCIdentifyEvent`（會先設定 `@identify_idx`），以及魔物死亡事件標籤（`MonsterEventDied`）、單位移動完成（`UnitWalkDone`）與戰場／聊天室事件（`BattlegroundQueueStarted`、`PlayerNpcEvent`）。
- **NPC 計時器（`OnTimer<ms>`）**：由 `NpcRuntime.Timers.cs` 實作 `initnpctimer`/`startnpctimer`/`stopnpctimer`/`setnpctimer`/`getnpctimer`/`attachnpctimer`/`detachnpctimer`。未綁定玩家時計時器跑在 `npc-events` actor（`AfterNpc`），綁定玩家時登記在 `_charTimer[charId]` 並跑在玩家地圖 actor（`After`），玩家登出時觸發 `OnTimerQuit`（`NpcRuntime.Timers.cs:15-160`）。
- **玩家事件計時器（`addtimer` / `deltimer`）**：由 `NpcRuntime.EventTimers.cs` 實作，每位玩家最多 32 個，到期後於玩家地圖佇列執行 `RunEvent(charId, name, 0)`，玩家離線時全數清除。

### 3.4 變數作用域與持久化

rAthena 腳本共有 **9 種前綴**（對應 `ScriptHost.cs:10-28` 的 8 個 `VarScope` 加上執行期堆疊的 `.@`），由 `ScriptVm.StoreOf`（`ScriptVm.cs:351-369`）依名稱前綴分派到對應的 `RegDb`：

| 前綴 | 作用域 | 存活期 | 記憶體位置 | 資料庫表（PostgreSQL） | `IVariablesApi` 可存取 |
| --- | --- | --- | --- | --- | --- |
| `.@name` | 腳本／函式區域變數 | 單次腳本／函式呼叫 | `ScriptStack.Scope`（`ScriptState.cs:53`） | 不存 | 否（回 `InvalidArgument`） |
| `.name` | NPC 變數（`duplicate` 共用） | 伺服器運行期間 | `ScriptCode.Local`（`ScriptCode.cs:26`） | 不存 | 否 |
| `'name` | 副本變數 | 副本存活期間（`DropInstance` 釋放） | `ScriptVariables._instances[instanceId]` | 不存 | 否 |
| `name` | 角色永久變數 | 永久 | `ScriptVariables._chars[charId].Permanent` | `char_var` | 是 |
| `@name` | 角色暫時變數 | 登出即清除（`Forget`） | `ScriptVariables._chars[charId].Temp` | 不存 | 是 |
| `$name` | 伺服器永久變數 | 永久 | `ScriptVariables.Server` | `server_var` | 是 |
| `$@name` | 伺服器暫時變數 | 重啟即清除 | `ScriptVariables.Server`（存檔時略過 `$@`） | 不存 | 是 |
| `#name` | 帳號本服永久變數 | 永久 | `ScriptVariables._accounts[accountId].Local` | `account_var`（`global = false`） | 是 |
| `##name` | 帳號跨服永久變數 | 永久 | `ScriptVariables._accounts[accountId].Global` | `account_var`（`global = true`） | 是 |

#### 橋接與資料庫落地機制

- **多系統共用橋接**：
  - `VariableStoreBridge`（`ro_server/src/RoServer.Host/VariableStoreBridge.cs`）：實作 `IVariableStore`，將 `RoServer.GameApi/Variables.cs`（`IVariablesApi`）的讀寫導向同一份 `ScriptVariables`，讓 C# Content NPC、GM 指令與 MCP 讀寫的變數與 rAthena 腳本完全互通。
  - `CharVariablesBridge`（`ro_server/src/RoServer.Host/CharVariablesBridge.cs`）：實作 `ICharVariables`，供 Core 內建系統（例如轉盤點數 `Items/Roulette.cs`）直接讀寫角色永久變數。
- **資料庫表結構與儲存策略**（`ro_server/db/migrations/0002_script_variables.sql`、`ro_server/src/RoServer.Host/Persistence/ScriptVarStore.cs`）：
  - 三張表 `char_var`、`account_var`、`server_var` 皆包含 `key`（小寫變數名，最長 32 bytes）、`index`（`bigint`，範圍 `0..4294967294` 對應 `uint.MaxValue - 1`）、`num_value`（`bigint`）、`str_value`（`bytea`，保留原始編碼位元組而非強制 UTF-8，長度限制 `char_var`/`account_var` ≤ 254 bytes、`server_var` ≤ 255 bytes）。
  - 每個 `RegDb` 維護遞增的 `Version`（`RegDb.cs:29`）。`ScriptVarStore` 以 `ConditionalWeakTable<RegDb, StrongBox<long>>` 記錄上次寫入版本；角色存檔時（`SaveCharAsync`，與角色存檔共用同一個 DB transaction）與伺服器定期存檔時（`SaveServerAsync`），僅對 `Version` 有變動的 store 執行 `DELETE + INSERT` 整批覆寫，且絕不覆寫未經 `Attach` 載入的角色（`ScriptVarStore.cs:48-94`）。

### 3.5 陣列、字串變數與函式呼叫

- **陣列與字串變數**：
  - 名稱以 `$` 結尾為字串變數，其餘為 64 位元整數（`ScriptVm.cs:344`）。變數名稱不分大小寫，最長 32 字元（>= 33 拒絕寫入，`ScriptVm.cs:450, 469`）。
  - 陣列索引以 64 位元 `uid = (uint)strId | ((ulong)index << 32)` 編碼（`RegDb.cs:43-45`），支援最大索引 `uint.MaxValue - 1`（`Arrays.MaxSize`）。數值 `0` 或空字串 `""` 會從 `RegDb` 移除並同步更新 `Arrays` 已用索引清單（`RegDb.cs:55-117`）。
  - `setarray`（`Commands/Setarray.cs`）從基準元素的 `RefIndex` 起依序寫入多個參數，若為非伺服器變數會先驗證已綁定玩家（`Arrays.NeedsPlayer`）。其餘 `copyarray`、`deletearray`、`cleararray`、`getarraysize`、`inarray` 等皆直接操作 `RegDb`。
- **`function` / `callfunc` / `callsub`**：
  - 全域 `function` 定義在解析時註冊到 `ScriptEnvironment.UserFunctions`（`NpcFileParser`）；NPC 內的 `function` 標籤則由 `ScriptParser` 編譯為 `C_USERFUNC_POS` 並在呼叫點改寫為 `callsub`（`ScriptParser.Expr.cs:33-40`）。
  - `callfunc`（`Commands/Callfunc.cs`）與 `callsub`（`Commands/Callsub.cs`）會將呼叫參數複製到堆疊頂端（若傳入 `.@` 或 `.` 變數參考，會預先綁定呼叫端的 `scope`/`local` `RegDb`，支援傳參考修改），接著推入 `C_RETINFO`（保存呼叫端的 `Script`、`Scope`、`Pos`、`NArgs`、`DefSp`），切換 `st.Script`/`st.Pos`、`stack.DefSp = stack.Sp` 並配置新的 `stack.Scope = new RegDb()`。
  - `return` 將 `st.State` 設為 `RetFunc`，`RunFunc` 結束時從 `C_RETINFO` 還原呼叫端狀態並彈出參數與回傳框架（`ScriptVm.cs:259-281`）。

---

## 4. 指令覆蓋與停用機制

### 4.1 V1 靜態涵蓋（`--script-check`）

`ro_server --script-check [--script-mode dev|strict] [--json FILE]`（`Program.cs:36-54`、`ScriptCheck.cs:66-215`）會照 map-server 的載入順序讀取全部 Renewal NPC 腳本與 `data/import/npc/`，掃描每份 `ScriptCode` 的位元組碼（包含追蹤 `callfunc` 遞迴呼叫到的全域函式）並產出統計報告。

依 `ro_server/tools/gate/baseline.json:3-27`（記錄日期 `2026-12-12`，對應 `upstream/rathena` commit `1c3305835`）：

| 指標 | 基準值 | 說明 |
| --- | ---: | --- |
| `fileCount` / `filesParsed` | **836 / 836** | 全部 Renewal NPC 腳本檔成功解析，0 檔中斷 |
| `scriptErrors` | **0** | 解析錯誤為 0 |
| `doneLoading.npcs` | **24,186** | 含 `warps` 4,149、`shops` 374、`scripts` 19,663（另 `spawnSets` 3,889） |
| `npcsChecked` | **19,663** | 受檢驗的腳本 NPC（含 duplicate） |
| `npcsDisabled` | **0** | 需停用的 NPC 數為 0 |
| `commandsUsed` | **361** | 全部 Renewal NPC 腳本實際用到的不重複內建指令數 |
| `commandsUsedNotAdapted` | **0** | 361 種使用中指令已 **100% 轉接**（`Commands/` 總計註冊 455 種指令名，涵蓋所有 NPC 使用中指令及額外常用指令） |

> **補充（`baseline.json:21-27` `disabledAllow`）**：基準檔留有一筆歷史例外說明 `kaf_izlu2dun`（`npc/kafras/kafras.txt:606`），因其條件呼叫僅存在於 pre-re 的 `F_MercKafra`（在 `!checkre(0)` 分支內，Renewal 不會執行）；目前基準 `npcsDisabled` 已為 0。另 `baseline.json:46-55` 記錄截至 `2026-12-12` 的測試涵蓋率：361 種使用中指令裡有 295 種有單元或一致性測試（依使用次數加權佔 **98.0%**，一致性測試單獨覆蓋 30 種高頻指令佔 **90.8%** 呼叫次數）。

### 4.2 `dev` 與 `strict` 模式及停用 NPC 機制

由 `ServerConfig.ScriptMode`（預設 `"dev"`，`ServerConfig.cs:28`）或 `--script-mode dev|strict` 控制：

- **檢驗條件**（`ScriptCheck.cs:144-167, 190`）：一個腳本 NPC 若有以下任一狀況就會被列入 `Disabled` 清單：
  1. 本身或 duplicate 來源解析失敗；
  2. 位元組碼直接呼叫未轉接指令；
  3. 透過 `callfunc` 呼叫不存在的函式，或間接呼叫到未轉接指令；
  4. 出現無法靜態追蹤的動態名稱 `callfunc`。
- **`strict` 模式**：`Passed` 要求 `parsedFiles == files.Count && disabled.Count == 0`；開服若未通過會直接拋出 `InvalidOperationException` 拒絕啟動（`NpcSetup.cs:64-66`）。
- **`dev` 模式**：只要全部檔案解析無誤即可啟動，被列入 `Disabled` 的 NPC 仍由 `NpcPlacements.Build` 標記 `Enabled = false` 並附帶 `DisabledReasons`（`NpcPlacements.cs:99-100`）；`NpcSetup.Place` 仍會把 NPC 外觀放上地圖（避免缺圖或座標錯位），但**不會註冊進 `NpcRuntime`**，且 `HasOnTouchFirst`/`HasOnTouch` 皆設為 `false`（`NpcSetup.cs:102-107, 255`），使該 NPC 無法被點擊或觸發事件。

### 4.3 未轉接指令清單（NPC vs 物品腳本）

- **NPC 腳本側**：截至 `2026-12-12` 基準，Renewal NPC 樹實際用到的 361 種指令中，**未轉接數為 0**。
- **物品腳本側（`ItemScriptStubs.cs:48-57`）**：`ItemScriptRunner.CreateRegistry()` 會先載入全部預設指令，再為仍未轉接的物品專用指令掛上 `ItemScriptStub`（記錄 log 並回傳 `0` 讓其餘 bonus 繼續生效），且不影響 `--script-check` 對 NPC 的判定。檢查 `ItemScriptStubs.cs:50-57` 與 `Commands/`（實測核對 commit `9ad16e0`）：
  - `ItemScriptStubs.All` 當時列有 13 個項目：其中 `sc_start`/`sc_start2`/`sc_start4`（`ItemScStart`）與 `sc_end`（`ItemScEnd`）已轉接至 `StatusCommand`（`ItemScStart` 會覆寫以帶入假 NPC 預設旗標 `SCSTART_NOTICKDEF`），其餘 11 個為 stub（`bonus_script`、`skilleffect`、`specialeffect`、`specialeffect2`、`hateffect`（2026-12-19 look59 起改用正式轉接器 `Commands/Hateffect.cs`，已從 stub 清單移除）、`showscript`、`setfont`、`getgroupitem`、`getrandgroupitem`、`getequiprefinerycnt`、`checkmount`）——注意其中若預設 `CommandRegistry` 已有同名轉接器（例如 `bonus_script` 在 `Commands/BonusScript.cs`、`getgroupitem` 在 `Commands/Getgroupitem.cs`），`ItemScripts.cs:137` 的 `!r.IsAdapted(stub.Names[0])` 會優先採用正式轉接器，不會被 stub 覆蓋。

---

## 5. V2 反組譯比對

為確保移植的 `ScriptParser` 產出的位元組碼與 rAthena 原版完全等價，`ro_server` 實作了 V2 反組譯逐條比對機制（實作於 `ro_server/src/RoServer.Scripting/ScriptDisassemblyDump.cs` 與 `Rathena/Disassembler.cs`，執行紀錄見 `docs/4-status/42-coverage/427-script-disassembly.md`）：

1. **rAthena 側基準產出**：使用 `ro_server/docker/rathena-disasm.Dockerfile` 與 `compose.disasm.yml` 直接從 `upstream/rathena` 建置開啟 `-DDEBUG_DISASM` 的 `map-server`，並於映像建置時套用 `ro_server/tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-fileline.patch`（不改動 `upstream/` 工作樹），在每段反組譯前印出 `@@DISASM <file>:<line>` 標頭。
2. **正規化與比對**（`ScriptDisassemblyDump.cs:48-112`）：
   - 依 `@@DISASM <file>:<line>` 與第一個 `C_NOP` 切出每個定義的反組譯區塊（只取 `npc/` 底下）。
   - 移除行尾 ANSI 清除碼 `CL_CLL`（`\x1b[K`）。
   - 將 `C_NAME` 後的識別字轉小寫（因為名稱查表不分大小寫，`get_str` 印出的大小寫取決於全服首次出現順序；rAthena 先載入約 3 萬段 YAML 物品腳本才載 NPC，導致 9 處 `.@hp`/`.@HP` 拼法差異）。
   - 對每個區塊取 Latin-1 位元組的 SHA-256 前 16 碼十六進位雜湊，寫入約 210 KB 的摘要檔 `ro_server/tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-digest.txt`（只存雜湊，不複製上游文字）。
3. **驗證結果**（`docs/4-status/42-coverage/427-script-disassembly.md:7-15`，2026-12-11 實測，rAthena `1c33058`）：
   - 雙方皆產出 **9,358** 個 `script`/`function` 定義，單邊獨有 **0**、正規化後反組譯差異 **0**。
   - 單元測試 `RathenaDisassemblyTests.EveryDefinitionMatchesRathena` 在無需 Docker 的情況下，每次測試都會重新編譯全部 NPC 並與 `rathena-disasm-digest.txt` 比對。
   - 亦可透過 CLI `ro_server --script-disasm OUTDIR [--rathena-log FILE] [--digest FILE]` 產生完整比對與 `diff.txt`（`Program.cs:55-68`）。
4. **已知未涵蓋項目**（`docs/4-status/42-coverage/427-script-disassembly.md:75`）：`item_db*.yml` 內嵌腳本的抽樣反組譯比對尚未自動化，因 rapidyaml `getLineNumber` 印出的行號與編輯器 `Script: |` 所在行號存在偏移（推論：行號基準不同），後續需改以內容雜湊或換算規則對齊。

---

## 6. `script_conformance` 雙邊一致性測試

V3 指令一致性測試（閘門 G-S3）透過在同一角色初始狀態下，對 **rAthena** 與 **`ro_server`** 同時執行相同的測試 NPC 腳本並比對封包與資料庫變化，驗證指令執行期語意一致：

- **測試腳本**（`ro_server/tests/script_conformance/`）：共 **16 個** `.txt` 測試 NPC（`arrays`、`charinfo`、`close23`、`delitem`、`flow`、`funcs`、`getitem`、`input`、`mes`、`rand`、`select`、`show`、`sleep`、`variables`、`warp`、`zeny`）與掛載清單 `scripts_conformance.conf`。每個檔案開頭以 `//!` 標註 metadata（`command`、`forms`、`npc`、`choices`，多組選項以 `|` 分隔，見 `conformance.py:22-27, 62-78`）。
- **rAthena 對照環境**（`ro_server/docker/compose.conformance.yml`、`ro_server/docker/conformance/map_conf.txt` 與 `packet_conf.txt`）：啟動獨立的 `ro-conformance` Compose 堆疊（tmpfs MariaDB 搭配 `main.sql` + `logs.sql` + `03-test-account.sql`，port 映射 `16900`/`16121`/`15121`），將 `tests/script_conformance` 唯讀掛載至 `/rathena/npc/custom/conformance`，並由 `map_conf.txt` 透過 `import:` 載入，完全不干擾日常開發的 `server/` 容器。
- **`ro_server` 受測環境與驅動器**（`ro_server/tools/RoServer.Diff/conformance.py`）：
  1. 在暫存工作目錄下建立 `data/import/npc/custom/conformance/` 並複製測試腳本，啟動獨立 `ro_server` 實例（port `7960-7962`，資料庫 `ro_diff`）。
  2. 透過 `RoServer.Diff` 測試客戶端於兩邊將測試角色（`prontera 160,191`）重設為相同初始狀態，逐一點擊每個測試 NPC 並依 `//! choices` 回覆選單／輸入。
  3. **雙層比對**（`conformance.py:7-10, 99-120`）：
     - **封包層**：從 `CZ_CONTACTNPC` 起比對 NPC 階段封包順序（L1），並對 `ZC_SAY_DIALOG`、`ZC_MENU_LIST` 比對實際文字與選單內容（L2）。
     - **資料庫層**：在點擊前後各自撈取 `zeny`、`base_exp`、`job_exp`、`base_level`、`job_level`、背包道具（`inventory`）以及角色／帳號腳本變數（rAthena 讀 `char_reg_*`/`acc_reg_*`，`ro_server` 讀 `char_var`/`account_var` 正規化為統一鍵格式），比對兩側的**前後變化量**是否完全一致。

---

## 7. Content（C#）NPC 與 rAthena 腳本的取捨與設計理由

`ro_server` 刻意不將 836 個既有 rAthena NPC 腳本重寫為 C#，也不讓新開發的遊戲內容繼續寫 rAthena 腳本，兩者並存的工程取捨如下（依據 `docs/2-dev/23-story/232-content-npc-howto.md`、`ContentNpc.cs`、`ContentRuntime.cs`、`NpcRuntime.cs`）：

| 面向 | rAthena 腳本（`RoServer.Scripting`） | C# 內容 NPC（`RoServer.Content`） |
| --- | --- | --- |
| **定位** | 承載既有 Renewal 全量官方任務、轉職、卡普拉、副本、活動等歷史資產（19,663 個腳本 NPC） | 撰寫新 NPC、新任務與新系統（範例 `PronteraGreeter.cs`） |
| **相容性與驗證成本** | 直接吃 `upstream/rathena/npc`，透過 V1/V2/V3 自動驗證與上游 100% 對齊，隨上游更新幾乎零人工遷移成本 | 不需相容 rAthena 語法怪癖，但需遵守 `RoServer.GameApi` 契約與唯一名不衝突檢查 |
| **型別與除錯** | 弱型別動態直譯，許多錯誤要到執行期才暴露；文字沿用 rAthena Latin-1/Big5 原始位元組 | C# 強型別編譯期檢查、`async/await` 寫法直覺（`Talk.Next`/`Choose`/`Close`）、支援 IDE 斷點除錯，對話文字直接以 UTF-8 寫中文（`Talk.cs:28`） |
| **架構邊界** | 指令轉接器與 VM 都在 `RoServer.Scripting`，透過 `IGameApi` 改遊戲狀態 | `RoServer.Content` **僅參考 `RoServer.GameApi`**（無法直接碰觸 Core 內部或 DB），強制所有新內容走公開 API 與事件訂閱（`ContentNpc.cs:3-4`） |
| **開發熱重載** | 支援 GM `@reloadnpcfile` 單檔重載，但仍需手寫指令並注意狀態清理 | 開發模式以可回收 `AssemblyLoadContext`（`ContentLoadContext`）監看 DLL 變動自動防抖熱重載；新組件先通過驗證才關閉舊對話、移除舊 NPC 與計時器並卸載舊 context，驗證失敗則保留原內容不中斷服務（`ContentRuntime.cs:7-11, 114-173`） |
| **狀態共享** | 讀寫 `ScriptVariables`（`char_var`/`account_var`/`server_var`） | 透過 `Talk.GetVar`/`SetVar`（底層 `IGameApi.Variables` → `VariableStoreBridge`）讀寫**同一份**變數儲存，使新舊內容可互通旗標與進度，且狀態不因熱重載或重啟遺失 |

**推論**：此雙軌設計的核心目的是「**存量靠移植直譯器快速吃下、增量靠 C# + Game API 演進**」——既避免重寫近兩萬個官方 NPC 的無底洞，又讓後續自研內容擺脫 rAthena 腳本語言的弱型別與編碼包袱，同時以「唯一名互斥」讓單一 NPC 可以按需求平滑從 rAthena 腳本遷移至 C# Content。

---

## 相關文件

- [系統架構](222-architecture.md)
- [API 設計](223-api-design.md)
- [如何擴充](225-how-to-extend.md)
- [與 rAthena 的差異](../../4-status/42-coverage/426-rathena-diff.md)
- [使用手冊與內容管線](../23-story/233-content-pipeline.md)
