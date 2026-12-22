# RoServer.Modules.Gm

GM 指令。處理聊天裡 `@`、`#` 開頭的一行，參數格式和回覆訊息以 rAthena 為參考，誰能用哪個指令由 rAthena 的 `conf/groups.yml` 決定。server MCP 的 `gm_command` 也走同一套程式。

## 內容

- `GmModule.cs` — 把指令解析器、外掛指令和聊天入口組成 `IGmCommands`，交給 `GameServer`。
- `GmChatDispatcher.cs` — 聊天一行的判斷順序：對話中、禁言、是否 `@`／`#` 開頭、地圖 `nocommand`、`#` 目標角色、`bindatcmd` 登記的指令、`groups.yml` 權限，最後執行並記錄。
- `GmCommands.cs` — `public sealed partial class GmCommands`，`RunAsync` 和 `RunCoreAsync` 裡的 `switch (command)` 是指令名稱到處理方法的總表。
- `GmCommands.<主題>.cs` — 依主題拆開的處理方法，例如 `Warp`、`Recall`、`Who`、`Guild`、`Jail`、`Mute`、`MapInfo`、`Quest`、`Set`、`Plugins`。
- `PluginCommandRouter.cs` — 外掛登記的 `@`／`#` 指令，排在內建指令前面。
- `Scan.cs` — rAthena 指令用到的 `sscanf`、`atoi` 行為。

## 從哪裡開始看

`GmChatDispatcher.cs` → `GmCommands.cs` 的 `RunAsync`、`RunCoreAsync` → 任一個 `GmCommands.<主題>.cs`。

## 怎麼修改

1. 缺少的遊戲操作先加到 `RoServer.GameApi`，並在 `Permissions.cs` 允許 `CallerKind.Gm`。指令只透過 Game API 改遊戲狀態。
2. 在 `GmCommands.<主題>.cs`（或 `GmCommands.cs`）寫處理方法；參數用 `Scan.Sscanf` 解析，回覆用 `M(msgId)`、`F(msgId, ...)` 讀 `conf/msg_conf/map_msg.conf`，不要寫死英文句子。
3. 在 `RunCoreAsync` 的 `switch (command)` 加上小寫的指令名稱和別名，對照 rAthena 的 `conf/atcommands.yml`。
4. rAthena 沒有的指令名稱，登記在 `RoServer.Core/Data/AtCommandNames.cs` 的 `RoServerOnly`。
5. 失敗時不要自己再加一行「failed」訊息，`RunAsync` 會統一附上。`#指令` 會換掉對象，處理方法以 `ctx.Subject` 為準。
6. 在 `ro_server/tests/RoServer.Integration.Tests/Gm<主題>CommandTests.cs` 測正常路徑、用法提示和失敗訊息：

```bash
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~Gm"
```

需要 Docker。

## 相關文件

- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§5 新增一個 GM 指令
- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：E. GM 指令
- [104 RO GM 指令與測試功能清單](../../../docs/1-guide/104-gm-commands.md)
