# ro_server/tests/RoServer.Scripting.Tests

`RoServer.Scripting` 的測試：rAthena 腳本的解析、編譯、反組譯比對、直譯器、指令轉接、NPC 執行期、物品腳本，以及 C# 內容和外掛的載入。大部分測試用假的 Game API，不開伺服器；需要 NPC 檔的測試透過 `ro_server/rathena` 讀 rAthena 的腳本。

## 內容

實作路徑相對於 `ro_server/src/RoServer.Scripting/`。

### 解析與執行

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `ParserTests` | 腳本的語法、運算式和語法錯誤 | `Rathena/ScriptParser.cs` |
| `ExecutorTests` | 直譯器：流程控制、陣列、`callfunc`、`sleep`、停下無限迴圈 | `Rathena/ScriptVm.cs` |
| `DisassemblyTests` | 位元組碼反組譯成文字 | `Rathena/Disassembler.cs` |
| `ConstantTests` | 從 rAthena 的 C++ 原始碼讀出腳本常數 | `Rathena/CppConstantReader.cs` |
| `ScriptClockTests` | 腳本讀到的時間和 `gettimestr` 的格式 | `ScriptHost.cs`、`Commands/Gettimestr.cs` |
| `ScriptRandTests` | 環境變數 `RO_SCRIPT_RAND=cycle` 讓每處 `rand` 依序輪流給出範圍內的值，平常關閉 | `Rathena/ScriptRand.cs` |
| `FormatCommandTests` | `sprintf`、`sscanf` | `Commands/Sprintf.cs`、`Commands/Sscanf.cs` |
| `RathenaDisassemblyTests` | 編譯出的位元組碼跟 rAthena 的反組譯摘要（`Fixtures/rathena-disasm-digest.txt`）逐段相同，閘門 `G-S2` | `ScriptDisassemblyDump.cs` |
| `ScriptCheckTests` | 對整個 Renewal NPC 目錄跑 `--script-check`（V1） | `ScriptCheck.cs` |

### 腳本指令

實作在 `Commands/`，一個指令或一組同類指令一個檔。

| 測試檔 | 驗證的功能 |
| --- | --- |
| `NpcCommandTests` | 對話、選單、輸入、給道具、傳送 |
| `EventCommandTests` | 召喚魔物、計數、公告、地圖旗標、時間和各種範圍的變數 |
| `NpcUnitCommandTests` | NPC 的外觀和移動、商店、技能、職業名稱 |
| `UnitCommandTests` | 經驗、進度條、單位資料、背景音樂、坐騎、`duplicate` |
| `UnitInfoCommandTests` | 查詢生命體、空格、道具資訊和背包清單 |
| `MiscCommandTests` | 造型、變身、外掛偵測、`bindatcmd`、`bonus_script`、製作道具 |
| `StatusEffectCommandTests` | 狀態、特效、重置能力、魔物資訊 |
| `StringUtilCommandTests` | 字串處理 |
| `AddridCommandTests` | `addrid` 把其他玩家接進腳本 |
| `BattlegroundCommandTests`、`GuildBgCommandTests` | 戰場隊伍和報名；`requestguildinfo`、範圍補血、補 AP |
| `CastleCommandTests`、`WoeCommandTests` | 城堡資料、攻城開關和守護者 |
| `GuildCommandTests`、`PartyCommandTests` | 公會和隊伍 |
| `CloneCommandTests` | 召喚玩家的分身 |
| `FameCommandTests` | 名聲點數和排行 |
| `InstanceCommandTests` | 副本 |
| `M5CommandTests` | 成就、氏族、結婚與收養 |
| `MakeruneCommandTests` | 製作盧恩石 |
| `PermissionCommandTests` | 權限的增減和查詢 |
| `PetCommandTests` | 寵物捕捉、孵化和資訊 |
| `QuestCommandTests` | 任務 |
| `RandomOptionRouletteCommandTests` | 隨機屬性和輪盤 |
| `UncoveredCommandTests` | 攻城、手推車、精煉、道具視窗等其他測試沒跑到的指令 |
| `CommandSweepTests` | 用各種參數呼叫每個已轉接的指令 |
| `CommandRegistryTests` | 指令登記（`ScriptCommand.cs`） |

### NPC 執行期、物品腳本、內容和外掛

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `NpcEventTests` | NPC 的事件標籤和計時器 | `Runtime/NpcRuntime.cs`、`Runtime/NpcRuntime.*.cs` |
| `NpcPlacementTests` | NPC 出現在哪張地圖、哪一格 | `Runtime/NpcPlacements.cs` |
| `NpcUnloadTests` | 卸下 NPC | `Runtime/NpcRuntime.cs` |
| `FourthJobNpcTests` | 四轉 NPC 收哪些職業、要什麼條件、缺什麼會一次說完 | `ro_server/data/import/npc/fourth_job_tw.txt` |
| `RuneRoomNpcTests` | 盧恩騎士考場被占住卻沒有人時，會空出來 | `ro_server/data/import/npc/rune_room_tw.txt` |
| `ItemScriptTests`、`ItemScriptConcurrencyTests` | 使用和裝備道具時執行的腳本，多張地圖同時執行也正確 | `ItemScripts.cs` |
| `ContentRuntimeTests`、`ContentRuntimeWave0Tests` | C# 內容的載入和熱重載：點 NPC 時剛好重載、新內容啟動失敗時退回舊版、等舊的計時器做完 | `ContentHost/` |
| `PluginHostTests` | 外掛的載入、卸下、設定、名稱衝突和換版 | `ContentHost/PluginHost.cs` |
| `PluginApiGroupTests` | 外掛宣告要用的 Game API 群組 | `ContentHost/PluginApi.cs` |
| `PluginPermissionStoreTests` | 外掛的權限和它存的資料 | `ContentHost/PluginStore.cs` |

外掛測試載入 `../RoServer.SamplePlugin` 建出的 DLL。

### 輔助檔

- `ScriptTestEnv.cs` — 從 rAthena 讀一次的腳本環境，所有測試共用。
- `CommandEnv.cs`、`NpcTestApi.cs` — 指令和 NPC 測試用的假 Game API。
- `TestPaths.cs` — 找 `ro_server`、`ro_server/rathena` 和 `build/` 的位置。
- `AssemblyInfo.cs` — 測試類別並行執行的規則，以及必須單獨跑的 `SharedEnvWriters` collection。
- `TestWait.cs` — 等其他執行緒完成，不用固定的 sleep。
- `RoServer.Scripting.Tests.csproj` — 專案檔。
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
