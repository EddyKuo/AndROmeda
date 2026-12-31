# ro_server/tests/RoServer.Integration.Tests

整條路的測試：真的 `GameServer` 開在隨機的空閒連接埠，用 Testcontainers 開 `postgres:17-alpine` 容器當資料庫，測試 client 走真的 socket 登入、操作、存檔。需要 Docker。

## 內容

實作路徑相對於 `ro_server/src/`。

### 環境

| 檔案 | 作用 |
| --- | --- |
| `ServerFixture.cs` | 一個 collection 一台 ro_server，各有自己的 PostgreSQL 容器和 GameData。定義 `ServerCollection`、`ServerCollection2`～`ServerCollection8` 和 `PluginServerCollection` |
| `TestClient.cs` | 腳本化的測試 client，跟 `ro_client` 說同樣的封包 |
| `DbDiffScope.cs`、`DbDiffScopeTests.cs` | 比對資料庫變化時，只看測試自己用到的帳號和角色；後者是它的測試 |
| `TestWait.cs` | 等其他執行緒完成，不用固定的 sleep |
| `RoServer.Integration.Tests.csproj` | 專案檔，開了 server GC，讓好幾台伺服器同時載入資料時不互相等 |

### 登入、連線與伺服器生命週期

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `M1Tests` | 登入、建立和刪除角色、進地圖、聊天、重複登入 | `RoServer.Modules.Network/Login/LoginServer.cs`、`RoServer.Modules.Network/Char/CharServer.cs`、`RoServer.Modules.Network/MapServer.cs` |
| `AuthRegistryTests` | 登入票據 30 秒沒人領就作廢 | `RoServer.Modules.Network/AuthRegistry.cs` |
| `LoginOrderWireTests`、`BlockOrderWireTests` | 進地圖時封包和周圍單位的送出順序 | `RoServer.Core/World/EnterSequence.cs`、`RoServer.Core/World/MapInstance.Blocks.cs` |
| `EnterRaceTests` | 剛進地圖就送出的封包不會遺失 | `RoServer.Modules.Network/MapServer.cs` |
| `NoSaveLoginTests` | 最後位置在不能存檔的地圖時，從存檔點登入 | `RoServer.Core/World/MapFlags.cs`、`RoServer.Core/World/EnterSequence.cs` |
| `PingTimerTests` | 連線的定時 ping | `RoServer.Modules.Network/MapServer.cs` |
| `NameRequestWireTests` | 查詢單位名稱，太遠的不回答 | `RoServer.Modules.Network/MapServer.Routes.cs` |
| `PacketConnectionBackPressureTests` | 對方不收資料時斷線；收得慢的 client 仍能收完大倉庫的清單 | `RoServer.Modules.Network/PacketConnection.cs` |
| `PacketConnectionBatchTests` | 合併寫出的封包順序和內容不變 | `RoServer.Modules.Network/PacketConnection.cs` |
| `PacketConnectionWriteLimitTests` | 寫入逾時的計時資源重複使用，結束時釋放 | `RoServer.Modules.Network/PacketConnection.cs` |
| `MapPacketRouterTests` | client 送給 map server 的每種封包都剛好有一條路由，路由的前置條件正確 | `RoServer.Modules.Network/MapPacketRouter.cs` |
| `ServerLifecycleTests` | 連接埠被占用時整台停止，並放掉其他連接埠 | `RoServer.Bootstrap/RequiredTasks.cs` |
| `ServerStopTests` | 關閉伺服器時先斷線、等登出存檔做完；外掛停止時排進去的寫入也會寫完 | `RoServer.Bootstrap/GameServer.cs` |
| `ServerStopLeavingTests`（在 `ServerStopTests.cs`） | 離線擺攤的人正在離開時關機，會等他存完，攤位下次不會再開 | `RoServer.Bootstrap/GameServer.cs`、`RoServer.Modules.Network/MapServer.cs` |
| `StoredShopTests` | 開機後離線攤位還沒重開就關機或當機，攤位不會消失；開不了的會刪掉 | `RoServer.Modules.Network/MapServer.Autotrade.cs`、`RoServer.Modules.Persistence/AutotradeStore.cs` |
| `RunningTasksTests` | 等背景工作時，中途才開始的也會等；其中一個失敗不影響其他 | `RoServer.Modules.Network/RunningTasks.cs` |
| `SlowHandlerTests` | 封包處理一直沒結束時，log 會寫出是哪一種封包 | `RoServer.Modules.Network/SlowHandler.cs` |
| `OldPharmacistTests` | 艾爾貝塔的老藥師：兩株藥草加空瓶換一瓶藥水，每個職業都能換 | rAthena 的 `npc/merchants/old_pharmacist.txt` |
| `StatusScriptTests` | `status.yml` 裡寫的腳本真的有作用：食物、攻擊藥水、加速藥水、鎧甲屬性 | `RoServer.Core/Status` |
| `HostLifetimeTests` | 啟動到一半失敗時，已經建立的模組都會收掉 | `RoServer.Bootstrap/HostLifetime.cs` |
| `ServerConfigTests` | 設定檔不存在時報錯，數值限制在範圍內 | `RoServer.Bootstrap/ServerConfig.cs` |
| `CommandLineTests` | 不認得的參數會指出來，說明裡列的參數都認得 | `RoServer.Bootstrap/CommandLine.cs` |

### 存檔

實作都在 `RoServer.Modules.Persistence/`。

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `PersistenceTests` | 自動存檔和重開伺服器後，角色狀態不變；死亡的角色重登後仍是死亡 | `PlayerStore.cs`、`CharStore.cs` |
| `SaveRaceTests` | 同一個角色的兩次存檔重疊時不掉道具；登出後才送到的舊快照不會蓋掉新資料 | `SaveSnapshot.cs`、`PlayerStore.cs` |
| `StorageSaveTests` | 倉庫只寫有變動的列 | `SaveSnapshot.cs` |
| `ScDataRelogTests` | 登出再登入後，身上的狀態還在 | `ScDataStore.cs` |
| `ScriptVariableTests` | 角色、帳號和伺服器變數存進資料庫；真的 Renewal NPC 啟動事件 | `ScriptVarStore.cs` |
| `Wave0PersistenceTests` | 存檔還原後，下次會重寫腳本變數；經濟寫入不會用較舊的快照蓋掉新資料 | `PlayerStore.cs`、`ScriptVarStore.cs` |
| `Wave1PersistenceTests` | 批次讀寫卡片、隨機屬性、技能、快捷列和信件附件 | `PlayerStore.cs`、`MarketStore.cs` |
| `CodeReview5LowWireTests` | 最後一次存檔後立刻卸載角色；載入中再次傳送只換一次地圖；戰場地圖類型和逃兵圖示的送出順序 | `PlayerStore.cs`、`../RoServer.Core/World/EnterSequence.cs` |
| `CodeReview5WireTests` | 載入地圖時斷線，仍會離開戰場並得到逃兵狀態 | `../RoServer.Core/Battle/Battlegrounds.cs` |

### 遊戲功能

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `ApiWiringTests` | 執行中的伺服器送出登入、進地圖、登出事件；自動存檔；GM 指令經過 Game API | `RoServer.Bootstrap/GameServer.cs`、`RoServer.Core/Api/` |
| `CombatTests` | 野外地圖看得到魔物，普攻打得到 | `RoServer.Core/Battle/Combat.cs`、`RoServer.Core/World/Spawner.cs` |
| `SkillWireTests` | 學技能、用火箭術打倒波利、治癒自己 | `RoServer.Core/Skills/UnitSkill.cs` |
| `SkillGmWireTests` | `@skpoint`、`@allskill`、`@skreset`，以及傳送之陣的記憶點 | `RoServer.Modules.Gm/GmCommands.cs`、`RoServer.Core/Skills/WarpMenu.cs` |
| `GunslingerWireTests` | 神槍手技能的動作延遲 | `RoServer.Core/Skills/GunslingerSkills.cs` |
| `CompanionTests` | 生命體跟隨、攻擊、分經驗和重登；傭兵卷軸、解僱與到期；精靈重登後回來 | `RoServer.Core/Units/Homunculus.cs`、`RoServer.Core/Units/Mercenary.cs`、`RoServer.Modules.Persistence/CompanionStore.cs` |
| `MercenarySkillWireTests` | 傭兵的技能清單、依命令施放、重登後冷卻時間還在 | `RoServer.Core/Skills/MercenarySkills.cs` |
| `PetTests` | 捕捉、孵化、餵食、收回蛋，重登後寵物還在 | `RoServer.Core/Units/PetPort.cs`、`RoServer.Modules.Persistence/PetStore.cs` |
| `StandingResurrectionTests` | 死亡時用復活道具原地站起 | `RoServer.Core/Skills/HomunSSkills.cs`、`RoServer.Modules.Network/MapServer.Routes.cs` |
| `BossMarksWireTests` | 小地圖標出整張地圖的 MVP，打倒後移除 | `RoServer.Core/World/MapInstance.BossMarks.cs` |
| `WeightStatusWireTests` | 登入時負重圖示的變化 | `RoServer.Core/Status/WeightStatus.cs` |
| `ItemScriptTests` | 紅色藥水、蒼蠅翅膀、蝴蝶翅膀、開箱、卡片腳本 | `RoServer.Bootstrap/ItemScriptBridge.cs`、`RoServer.Core/Items/ItemUsePort.cs` |
| `ItemUseEffectTests` | 使用道具時周圍的人看到的封包 | `RoServer.Core/Items/ItemUsePort.cs` |
| `EnchantTests` | 附魔視窗和附魔等級視窗 | `RoServer.Modules.Network/ItemUiPackets.Enchant.cs` |
| `ReformLaphineTests` | 道具改造、拉菲涅合成與升級視窗 | `RoServer.Modules.Network/ItemUiPackets.Reform.cs`、`RoServer.Modules.Network/ItemUiPackets.Laphine.cs` |
| `RouletteWireTests` | 輪盤的開啟、轉動和領獎 | `RoServer.Modules.Network/ItemUiPackets.Roulette.cs` |
| `EconomyTests` | 狩獵任務計數、倉庫、兩人交易；寫入資料庫失敗時雙方都不變 | `RoServer.Modules.Persistence/EconomyStore.cs`、`RoServer.Core/Items/EconomyCommit.cs` |
| `MarketWireTests` | 擺攤、收購商店、帶附件的信件；寫入失敗時不掉道具 | `RoServer.Modules.Network/MarketPackets.cs`、`RoServer.Modules.Persistence/MarketStore.cs` |
| `AutotradeTests` | 離線擺攤和收購，重開伺服器後恢復，賣完就關；還沒重開時，存檔和別人的新攤位都不會動到它的資料列 | `RoServer.Modules.Network/MapServer.Autotrade.cs`、`RoServer.Modules.Persistence/AutotradeStore.cs` |
| `BarterWireTests` | 以物易物商店的開啟、交換和庫存 | `RoServer.Core/Economy/NpcBarter.cs`、`RoServer.Modules.Persistence/NpcBarterStore.cs` |
| `CrossMapTradeWireTests` | 不同地圖的兩人交易、`@trade`、一方斷線時取消 | `RoServer.Core/Items/Trade.Remote.cs` |
| `M5Tests` | 成就、商城、銀行、氏族、租賃坐騎 | `RoServer.Modules.Network/M5Packets.cs`、`RoServer.Modules.Persistence/M5Persistence.cs` |
| `SocialTests` | 隊伍、經驗均分、好友、聊天室 | `RoServer.Modules.Network/SocialPackets.cs`、`RoServer.Modules.Persistence/SocialStore.cs` |
| `PartyBoundMapInfoTests` | 離隊時收回隊伍綁定道具、不能組隊的地圖、`@mapinfo` | `RoServer.Core/Social/PartyService.cs`、`RoServer.Modules.Gm/GmCommands.MapInfo.cs` |
| `GuildWireTests` | 建立公會、邀請、公會聊天、公告、離開 | `RoServer.Core/Social/GuildService.cs`、`RoServer.Modules.Persistence/GuildStore.cs` |
| `GuildLockWireTests` | 不能更動公會的地圖；離線成員被驅逐時，綁定道具進公會倉庫 | `RoServer.Core/Social/GuildRequests.cs`、`RoServer.Modules.Persistence/GuildStorageStore.cs` |
| `GuildStorageWireTests` | 公會倉庫、公會升級、城堡資料存檔 | `RoServer.Core/Items/GuildStorage.cs`、`RoServer.Modules.Persistence/CastleStore.cs` |
| `InstanceWireTests` | 建立、進入和銷毀副本 | `RoServer.Core/Instances/InstanceManager.cs` |
| `Rules47aWireTests` | 開著視窗時收到手推車和地面技能的封包、全部卸下 | `RoServer.Modules.Network/MapServer.Routes.cs` |
| `MannerWireTests`、`MannerPointWireTests` | 登入時恢復禁言；右鍵選單的禁言 | `RoServer.Core/Status/Manner.cs`、`RoServer.Modules.Network/MapServer.GmPackets.cs` |
| `MacroDetectorWireTests` | 外掛偵測：上傳驗證圖、檢查玩家、答錯三次封鎖帳號 | `RoServer.Modules.Network/MapServer.MacroPackets.cs`、`RoServer.Core/Units/MacroDetector.cs` |
| `SpecialPopupWireTests` | 進入指定地圖時跳出的提示視窗 | `RoServer.Core/World/MapFlags.cs` |

### NPC 與內容

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `NpcTests` | NPC 的位置、對話、傳點、買賣 | `RoServer.Npcs/NpcSetup.cs`、`RoServer.Scripting/Runtime/NpcPlacements.cs`、`RoServer.Core/Items/NpcShop.cs` |
| `NpcScriptWireTests` | 踩進範圍觸發的 NPC、只對一個玩家顯示的 NPC、文字輸入 | `RoServer.Scripting/Runtime/NpcRuntime.cs` |
| `DialogWireTests` | Game API 的對話變成封包，client 的回答讓腳本繼續 | `RoServer.Core/Api/DialogPackets.cs`、`RoServer.Core/Api/DialogSessions.cs` |
| `WarperNpcTests` | 普隆德拉南門外的免費傳送員，每個目的地都能站 | `../data/import/npc/warper_tw.txt` |
| `TowerTrialTests` | 無限之塔試煉：進場、神像三選一、每種強化都有效果、離開失效、斷線重連、隊伍 | `../data/import/npc/tower_trial_tw.txt` |
| `RingEngravingTests` | 婚戒刻字：條件、費用、刻上的名字、client 問得到、存檔後還在 | `../data/import/npc/ring_engraving_tw.txt` |
| `StringFidelityTests` | NPC 名稱、對話和魔物名稱送到 client 的位元組，跟腳本檔一樣 | `RoServer.Scripting/Rathena/NpcFileParser.cs` |
| `ReloadNpcFileTests` | `@reloadnpcfile`、`@loadnpc`、`@unloadnpcfile` | `RoServer.Npcs/NpcSetup.cs`、`RoServer.Modules.Gm/GmCommands.cs` |
| `KillMonsterEventTests` | `@killmonster` 對每隻魔物各觸發一次死亡事件 | `RoServer.Modules.Gm/GmCommands.cs` |
| `ContentTests` | 用 C# 寫的 NPC：對話、只送一次的禮物、熱重載 | `RoServer.Content/Npcs/PronteraGreeter.cs`、`RoServer.Bootstrap/ContentSetup.cs` |
| `BioloJobQuestTests` | 基因學者轉職成生命締造者的整段任務 | `RoServer.Content/Npcs/BioloJobQuest.cs` |

### GM 指令

實作都在 `RoServer.Modules.Gm/`。

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `GmGroupCommandTests` | 依 `groups.yml` 決定誰能用哪些指令；`@mapflag`、`@jump`、`@warp`、`@jumpto`、權限增減 | `GmChatDispatcher.cs`、`GmCommands.Warp.cs`、`GmCommands.MapFlag.cs`、`GmCommands.Permission.cs` |
| `GmStage2Tests` | 補血、召喚、道具、zeny、等級、死亡與復活 | `GmCommands.cs` |
| `GmStage4Tests` | `@questskill`、`@resetcooltime`、`@option`、`@mount`、`@healap`、氣彈 | `GmCommands.Stage4.cs` |
| `GmSweepCommandTests` | `@item2`、`@useskill`、`@setbattleflag`、單項能力值、倍率調整 | `GmCommands.Sweep.cs`、`GmCommands.Rates.cs` |
| `GmCoverageCommandTests` | `@jobchange`、`@npcmove`、`@shownpc`、`@hidenpc` | `GmCommands.NpcMove.cs`、`GmCommands.cs` |
| `GmLocalBatch26Tests` | `@go`、`@load`、`@recall`、`@who`、`@showmobs`、`@trait_all` | `GmCommands.Recall.cs`、`GmCommands.Who.cs`、`GmCommands.Traits.cs` |
| `GmLiveBatch27Tests` | `@save`；`@pvpon` 的封包順序 | `GmCommands.cs` |
| `GmGm48CommandTests` | `@refineui`、`@stylist`、`@autoloot`、`@alootid`、`@aloottype`、`@disguise`、`@reloadbarterdb` | `GmCommands.cs`、`GmCommands.Autoloot.cs`、`GmCommands.Disguise.cs` |
| `GmGm49CommandTests` | `@disguiseall`、`@disguiseguild`、`@commands` | `GmCommands.Disguise.cs`、`GmCommands.cs` |
| `GmGuildTests` | `@guild`、`@breakguild`、`@changegm`、`@noask` | `GmCommands.Guild.cs` |
| `GmFameCommandTests` | `@addfame` | `GmCommands.Fame.cs` |
| `GmFamilyCommandTests` | `@marry`、`@divorce`、`@adopt` | `GmCommands.Family.cs` |
| `GmQuestCommandTests` | `@setquest`、`@erasequest`、`@completequest`、`@checkquest` | `GmCommands.Quest.cs` |
| `GmSetCommandTests` | `@set` 讀寫腳本變數 | `GmCommands.Set.cs` |
| `GmMountMessageTests`、`GmMidwayMessageTests` | `@mount`、`@blvl`、`@jlvl`、`@guildlvup` 的訊息在封包中的位置 | `GmCommands.cs`、`GmCommands.Stage4.cs` |
| `GmPacketWireTests` | client 用封包送的 GM 指令：右鍵踢人、`/item`、`/monster` | `../RoServer.Modules.Network/MapServer.GmPackets.cs` |
| `GmCommandLogWireTests` | GM 指令記錄寫進資料庫、`@refresh` | `../RoServer.Modules.Persistence/AtCommandLogStore.cs` |
| `GmCommandsConcurrencyTests` | 一個指令在等待時，不影響同時執行的其他指令 | `GmCommands.cs` |
| `Feat46MuteWireTests` | `@mute`、`@unmute`、`@mutearea` | `GmCommands.Mute.cs` |
| `Jail55WireTests` | `@jail`、`@unjail`、`@jailfor`、`@jailtime`，重登後仍在監獄 | `GmCommands.Jail.cs` |

### 外掛、模組、server MCP 與負載機器人

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `PluginPlatformTests` | 外掛登記的聊天指令、道具和技能 Hook、地圖監聽 | `RoServer.Scripting/ContentHost/PluginHost.cs`、`RoServer.Modules.Gm/PluginCommandRouter.cs` |
| `PluginAdminTests` | 用 GM 指令和 MCP 載入、重載、卸下外掛，外掛資料存在資料庫 | `RoServer.Modules.Gm/GmCommands.Plugins.cs`、`RoServer.Modules.Persistence/PluginKvStore.cs` |
| `ModuleLoaderTests` | 找到並載入模組，設定可以關掉 | `RoServer.Bootstrap/ModuleLoader.cs` |
| `McpTests`、`McpTraceTests` | server MCP 的工具：玩家和單位查詢、資料庫比對、封包記錄、日誌、權限等級 | `RoServer.Modules.Mcp/McpTools.cs`、`RoServer.Modules.Mcp/McpServerHost.cs` |
| `BotTests` | 幾個負載機器人登入、傳送到野外、遊玩，再透過 MCP 讀地圖迴圈時間 | `../tools/RoServer.Bot/` |

## 從哪裡開始看

`ServerFixture.cs` 和 `TestClient.cs`，再看 `M1Tests.cs` 這種短的流程測試。

## 怎麼修改

新測試類別要選一個 collection：

1. 一般情況：寫 `[Collection(ServerCollectionN.Name)]`，建構子收 `ServerFixture f`，放進目前最輕的那個 collection。
2. 會改到整個行程共用的東西（外掛技能 Hook、靜態欄位、環境變數）：放 `PluginServerCollection`，建構子收 `PluginServerFixture f`。這個 collection 等其他都跑完才單獨跑，但它的伺服器會跟第一台一起先啟動。
3. 不需要伺服器的類別不用掛 collection。

同一個 collection 的類別共用一台伺服器，測試不能依賴其他類別留下的狀態。

```powershell
dotnet test ro_server/tests/RoServer.Integration.Tests
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~DialogWireTests"
```

一次會開九台 ro_server，各自載一份 GameData，記憶體約要 5～6 GB。閘門 `G3` 跑的就是這個專案。

## 相關文件

- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：每種修改對應的整合測試
- [222 系統架構 §8](../../../docs/2-dev/22-server/222-architecture.md)
