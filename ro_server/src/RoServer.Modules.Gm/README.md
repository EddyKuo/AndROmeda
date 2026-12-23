# RoServer.Modules.Gm

GM 指令。處理聊天裡 `@`、`#` 開頭的一行，參數格式和回覆訊息以 rAthena 為參考，誰能用哪個指令由 rAthena 的 `conf/groups.yml` 決定。server MCP 的 `gm_command` 也走同一套程式。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `GmModule.cs` | 把指令解析器、外掛指令和聊天入口組成 `IGmCommands`，交給 `GameServer` |
| `GmChatDispatcher.cs` | 聊天一行的判斷順序：對話中、禁言、是否 `@`／`#` 開頭、地圖 `nocommand`、`#` 目標角色、`bindatcmd` 登記的指令、`groups.yml` 權限，最後執行並記錄 |
| `PluginCommandRouter.cs` | 外掛登記的 `@`／`#` 指令，排在內建指令前面 |
| `Scan.cs` | rAthena 指令用到的 `sscanf`、`atoi` 行為 |
| `RoServer.Modules.Gm.csproj` | 專案檔：引用 `RoServer.Bootstrap`、`RoServer.Core`、`RoServer.GameApi`、`RoServer.Protocol` |

### 指令在哪個檔

`GmCommands.cs` 是主體：`RunAsync`、`RunCoreAsync` 裡的 `switch (command)` 是指令名稱到處理方法的總表，下一張表的指令也直接寫在這個檔。其餘依主題拆成 partial 檔，括號內是別名。

| 檔案 | 用途 | 指令 |
| --- | --- | --- |
| `GmCommands.Warp.cs` | 傳送到地圖或玩家身邊 | `@warp`（`@rura`、`@mapmove`）、`@jumpto`（`@goto`、`@warpto`） |
| `GmCommands.Recall.cs` | 去城鎮、回記點、把玩家召到身邊 | `@go`、`@load`（`@return`）、`@recall`、`@recallall`、`@guildrecall`、`@partyrecall` |
| `GmCommands.Who.cs` | 查玩家與魔物在哪裡 | `@where`、`@who`（`@whois`、`@who2`、`@who3`）、`@whomap`（`@whomap2`、`@whomap3`）、`@showmobs` |
| `GmCommands.MapInfo.cs` | 顯示地圖資訊與旗標 | `@mapinfo` |
| `GmCommands.MapFlag.cs` | 查詢或切換地圖旗標 | `@mapflag` |
| `GmCommands.NpcMove.cs` | 顯示、隱藏與移動 NPC | `@shownpc`、`@hidenpc`、`@npcmove` |
| `GmCommands.Guild.cs` | 建立與解散公會、換會長、自動拒絕邀請 | `@guild`、`@breakguild`、`@changegm`、`@noask` |
| `GmCommands.Family.cs` | 結婚、離婚、收養 | `@marry`、`@divorce`、`@adopt` |
| `GmCommands.Fame.cs` | 增加名聲點數 | `@addfame`（`@famepoint`、`@famepoints`） |
| `GmCommands.Quest.cs` | 操作任務日誌 | `@setquest`、`@erasequest`、`@completequest`、`@checkquest` |
| `GmCommands.Set.cs` | 查看或設定腳本變數 | `@set` |
| `GmCommands.Autoloot.cs` | 自動撿取 | `@autoloot`、`@autolootitem`（`@alootid`）、`@autoloottype`（`@aloottype`） |
| `GmCommands.Disguise.cs` | 變身成魔物或 NPC | `@disguise`、`@undisguise`、`@disguiseall`、`@undisguiseall`、`@disguiseguild`、`@undisguiseguild` |
| `GmCommands.Clone.cs` | 召喚玩家的分身 | `@clone`、`@slaveclone`、`@evilclone` |
| `GmCommands.Traits.cs` | 一次調整全部特性素質、複製別人的素質 | `@trait_all`（`@alltrait`、`@alltraits`、`@traitall`、`@traitsall`）、`@clonestat`（`@stclone`） |
| `GmCommands.Stage4.cs` | 任務技能、冷卻、外觀選項、騎乘、AP、氣彈與靈魂 | `@questskill`、`@resetcooltime`、`@option`、`@mount`（`@mount_peco`、`@mountpeco`）、`@mount2`、`@healap`、`@spiritball`、`@soulball` |
| `GmCommands.Sweep.cs` | 給指定屬性的道具、用技能、改戰鬥設定、單項素質，以及 解析 `#指令` 指定的角色 | `@item2`、`@itembound2`、`@useskill`、`@setbattleflag`、`@str`、`@agi`、`@vit`、`@int`、`@dex`、`@luk`、`@pow`、`@sta`、`@wis`、`@spl`、`@con`、`@crt`、`@killable`、`@feelreset`、`@hatereset` |
| `GmCommands.Rates.cs` | 即時調整經驗與掉寶倍率，重開後恢復；ro_server 自己的指令 | `@exprate`、`@droprate` |
| `GmCommands.Mute.cs` | 禁言 | `@mute`、`@unmute`、`@mutearea`（`@stfu`） |
| `GmCommands.Jail.cs` | 關進監獄與釋放 | `@jail`、`@unjail`（`@discharge`）、`@jailfor`、`@jailtime` |
| `GmCommands.Permission.cs` | 暫時增減一個角色的權限，登出後失效 | `@addperm`、`@rmvperm` |
| `GmCommands.Plugins.cs` | 載入、重載、卸載外掛；ro_server 自己的指令 | `@plugins`、`@loadplugin`、`@reloadplugin`、`@unloadplugin` |

直接寫在 `GmCommands.cs` 的指令：

| 用途 | 指令 |
| --- | --- |
| 角色能力 | `@heal`、`@alive`、`@raise`、`@raisemap`、`@kill`（`@die`）、`@baselevelup`（`@blvl` 等）、`@joblevelup`（`@jlvl` 等）、`@stat_all`、`@jobchange`（`@job`）、`@changedress`（`@nocosplay`） |
| 技能 | `@skillpoint`、`@allskill`、`@resetskill` |
| 道具與 zeny | `@item`、`@itembound`、`@delitem`、`@itemreset`（`@clearinventory`）、`@zeny` |
| 倉庫、交易與擺攤 | `@storage`、`@gstorage`、`@trade`、`@cart`、`@autotrade`（`@at`）、`@reloadbarterdb` |
| 道具視窗 | `@refineui`、`@enchantgradeui`、`@stylist` |
| 魔物 | `@monster`（`@spawn`）、`@monstersmall`、`@monsterbig`、`@killmonster`、`@killmonster2` |
| 寵物與生命體 | `@makeegg`、`@hatch`、`@petfriendly`、`@pethungry`、`@makehomun`、`@homlevel`、`@homevolution`、`@homfriendly`、`@homhungry` |
| PvP、GvG 與攻城戰 | `@pvpon`、`@pvpoff`、`@gvgon`、`@gvgoff`、`@agitstart`～`@agitstart3`、`@agitend`～`@agitend3`、`@guildlevelup` |
| 決鬥與隊伍 | `@duel`、`@invite`、`@accept`、`@reject`、`@leave`、`@party` |
| NPC 檔 | `@loadnpc`、`@unloadnpcfile`、`@reloadnpcfile` |
| 管理與畫面 | `@jump`、`@kick`、`@save`、`@hide`、`@refresh`、`@refreshall`、`@macrochecker`、`@commands`、`@charcommands` |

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
