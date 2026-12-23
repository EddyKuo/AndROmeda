# RoServer.Scripting/Runtime

NPC 腳本的執行期：玩家點擊或踩到觸發區時開始執行腳本，遇到對話選單、輸入或 `sleep` 時暫停，等玩家回應或時間到再接著跑；也管 NPC 計時器、事件標籤、玩家事件計時器、腳本變數和 `bindatcmd` 登記的指令。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `NpcRuntime.cs` | 實作 `INpcScriptHost`：已登記的 NPC、執行中的腳本、事件表、玩家事件佇列，以及點擊與觸發區開始執行 |
| `NpcRuntime.Timers.cs` | NPC 計時器（`OnTimer<毫秒>` 標籤） |
| `NpcRuntime.EventTimers.cs` | 玩家的事件計時器（`addtimer`、`deltimer`） |
| `NpcRuntime.AtCommands.cs` | `bindatcmd` 綁定的 `@` 指令，以及 `addrid` 對多位玩家各跑一次 |
| `NpcRuntime.Instances.cs` | 副本 NPC 的登記、副本變數與 `OnInstanceInit` |
| `NpcDialog.cs` | 一段執行中腳本的對話狀態，以及跨地圖佇列的非同步等待 `NpcCommand.Wait<T>` |
| `MenuOptions.cs` | `menu`、`select`、`prompt` 共用的選項切分和選擇回寫 |
| `NpcPlacements.cs` | 把解析出的 NPC 行轉成地圖要放的東西（傳點、商店、腳本 NPC），並標記被 `ScriptCheck` 停用的 NPC |
| `ScriptVariables.cs` | 角色、帳號、伺服器、NPC、暫時變數各自的容器 |
| `ScriptVarSnapshots.cs` | NPC 變數的快照與還原，給 NPC 涵蓋率閘門用 |
| `PlayerParams.cs` | 腳本讀寫的角色參數（`BaseLevel`、`Zeny`、`Class` 等） |

## 從哪裡開始看

`NpcRuntime.cs` 的點擊流程 → `NpcDialog.cs` → `../Rathena/ScriptVm.cs` 回傳 `Sleeping`、`Paused` 後怎麼恢復。

## 怎麼修改

- 腳本狀態不綁執行緒。等待玩家輸入時，腳本狀態留在記憶體，地圖佇列繼續做別的事；恢復時工作排回玩家所在的地圖佇列。不要在指令裡同步等待。
- 沒有玩家的腳本跑在 `npc-events` 佇列（由 `RoServer.Npcs/NpcSetup.cs` 建立）。
- 遊戲狀態一律經過 `IGameApi`。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~NpcEventTests|FullyQualifiedName~NpcCommandTests|FullyQualifiedName~EventCommandTests|FullyQualifiedName~NpcPlacementTests|FullyQualifiedName~ScriptClockTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~DialogWireTests|FullyQualifiedName~NpcScriptWireTests|FullyQualifiedName~ScriptVariableTests"
```

整合測試需要 Docker。

## 相關文件

- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)：§2.3 執行期與 Yield 機制、§3 執行模型
