# ro_server/src

`ro_server` 的 12 個程式專案。login、char、map 三個服務在同一個執行檔 `ro_server` 裡，遊戲規則、腳本引擎、資料庫和管理介面各自是獨立的專案，彼此只能照固定方向引用。

## 內容

- `RoServer.Protocol/` — 封包編解碼和長度表，最底層，不引用其他專案。
- `RoServer.GameApi/` — 腳本、C# 內容、GM 指令、MCP、外掛共用的操作介面。只有介面和資料型別。
- `RoServer.Core/` — 遊戲規則：地圖、單位、戰鬥、技能、狀態、物品、社交、資料讀取，以及 `GameApi` 的實作。
- `RoServer.Scripting/` — rAthena 腳本的解析、編譯、直譯器、指令轉接，C# 內容和外掛的載入。
- `RoServer.Content/` — 用 C# 寫的 NPC 和劇情，只引用 `GameApi`。
- `RoServer.Npcs/` — 啟動時載入 NPC 檔、放置 NPC、副本 NPC 的複製。
- `RoServer.Bootstrap/` — 組裝：設定、`GameServer`、模組載入，以及各模組要實作的介面。不開連接埠、不碰資料庫。
- `RoServer.Modules.Network/` — 三個連接埠、切封包、身分交接、map 封包路由。
- `RoServer.Modules.Persistence/` — PostgreSQL 存取和資料庫遷移。
- `RoServer.Modules.Gm/` — GM 指令和聊天裡 `@`、`#` 的處理。
- `RoServer.Modules.Mcp/` — server MCP（HTTP），唯一用到 ASP.NET Core 的專案。
- `RoServer.Host/` — 執行檔入口，命令列處理和組裝。

## 遊戲功能在哪裡

想改某個功能時，從這張表找檔案。「規則」欄沒寫專案的路徑都在 `RoServer.Core/` 底下，「封包」欄在 `RoServer.Modules.Network/`，「存檔」欄在 `RoServer.Modules.Persistence/`（括號內是資料表）。「測試」欄是 `../tests/` 裡的測試檔名，省略 `.cs`。表上只列已經實作的功能；拍賣場沒有做。

| 功能 | 規則 | 封包 | 存檔 | 主要測試 |
| --- | --- | --- | --- | --- |
| 帳號登入 | （登入處理在封包層）`RoServer.Bootstrap/Login/PasswordHasher.cs` 驗證密碼 | `Login/LoginServer.cs`、`AuthRegistry.cs`、`LoginRequests.cs` | `AccountStore.cs`（`account`） | `M1Tests`、`AuthRegistryTests`、`LoginOrderWireTests` |
| 選角、建角、刪角 | `Data/CharConf.cs`（出生點、起始道具）、`Units/CharacterRow.cs` | `Char/CharServer.cs` | `CharStore.cs`（`char`） | `M1Tests`、`CharConfTests` |
| 進入地圖、移動與視野 | `World/EnterSequence.cs`、`World/MapInstance.cs`、`World/MapInstance.Blocks.cs`、`World/PathSearchPort.cs`、`Units/Unit.cs`、`Units/Sitting.cs` | `MapServer.cs`、`MapServer.Routes.cs` | `PlayerStore.cs`（位置在 `char`） | `EnterSequenceTests`、`PathSearchTests`、`MapInstanceTests`、`EnterRaceTests` |
| 普攻與傷害計算 | `Battle/Combat.cs`、`Battle/WeaponAttack.cs`、`Battle/MagicAttack.cs`、`Battle/MiscAttack.cs` | `MapServer.Routes.cs` | 不需存檔 | `WeaponAttackTests`、`AttrSizeFixTests`、`CombatTests` |
| 能力值、升級與加點 | `Status/StatusCalcPort.cs`、`Status/BonusPort.cs`、`Status/Experience.cs`、`Status/StatPoints.cs`、`Status/ApPort.cs` | `MapServer.Routes.cs` | `CharStore.cs`（`char`） | `StatusGoldenTests`、`ItemBonusTests`、`TraitStatTests`、`ExperienceTests` |
| 技能 | `Skills/UnitSkill.cs`、`Skills/SkillAttack.cs`、`Skills/SkillUnits.cs`、`Skills/SkillTree.cs` 與各職業檔，見 [Skills](RoServer.Core/Skills/README.md) | `MapServer.Routes.cs` | `PlayerStore.cs`（`skill`、`hotkey`）、`SkillStore.cs`（`memo`、`skillcooldown`） | `SkillTests`、各職業的 `RuneKnightSkillTests` 一類測試、`SkillWireTests` |
| 狀態異常 | `Status/StatusChange.cs`、`Status/StatusChangeCalc.cs`、`Status/ScDisplay.cs`、`Status/ScData.cs` | 由規則直接送出 | `ScDataStore.cs`（`sc_data`）、`BonusScriptStore.cs`（`bonus_script`） | `ScDataTests`、`ScDisplayTests`、`ScDataRelogTests` |
| 魔物 AI、刷怪與掉寶 | `Units/MobAi.cs`、`Units/MobSkills.cs`、`World/Spawner.cs`、`Items/MobRewards.cs`、`Items/FloorItems.cs` | `MapServer.Routes.cs`（撿取、丟下） | 不需存檔 | `MobTests`、`MobSkillTests`、`MobRewardTests`、`FloorItemTests` |
| 道具、裝備與倉庫 | `Items/InventoryOps.cs`、`Items/ItemUsePort.cs`、`Items/EquipRequest.cs`、`Items/Storage.cs`、`Items/EconomyCommit.cs` | `MapServer.Routes.cs` | `PlayerStore.cs`、`EconomyStore.cs`（`item`、`item_card`、`item_option`） | `InventoryTests`、`EquipRequestTests`、`ItemScriptTests`、`StorageSaveTests` |
| 精煉、附魔、品階、改造、拉芬、輪盤、造型師 | `Items/Refine.cs`、`Items/ItemEnchant.cs`、`Items/EnchantGrade.cs`、`Items/ItemReform.cs`、`Items/Laphine.cs`、`Items/Roulette.cs`、`Items/Stylist.cs` | `MarketPackets.cs`（精煉）、`ItemUiPackets.*.cs` | 隨道具存進 `item`、`item_option`；輪盤點數是角色變數 | `EnchantTests`、`ReformLaphineTests`、`RandomOptionRouletteTests`、`RouletteWireTests` |
| 玩家交易 | `Items/Trade.cs`、`Items/Trade.Remote.cs` | `MapServer.Routes.cs` | `EconomyStore.cs`（`item`） | `QuestStorageTradeTests`、`CrossMapTradeTests`、`EconomyTests` |
| 手推車、擺攤與收購商店 | `Items/Cart.cs`、`Items/Vending.cs`、`Items/BuyingStore.cs`、`Items/SearchStore.cs`、`Items/Autotrade.cs` | `MarketPackets.cs`、`MapServer.Autotrade.cs` | `MarketStore.cs`（`char_cart`、`item`）、`AutotradeStore.cs`（`vendings`、`buyingstores`） | `MarketTests`、`AutotradeTests`、`MarketWireTests` |
| NPC 商店 | `Items/NpcShop.cs`、`Economy/NpcShops.cs`、`Economy/NpcMarket.cs`、`Economy/NpcBarter.cs` | `MapServer.Routes.cs` | `NpcMarketStore.cs`（`market`）、`NpcBarterStore.cs`（`barter`） | `NpcMarketShopTests`、`BarterTests`、`BarterWireTests` |
| 商城與銀行 | `Economy/CashShop.cs`、`Economy/Bank.cs`、`Economy/AccountPoints.cs` | `M5Packets.cs` | `ScriptVarStore.cs`（`account_var`） | `M5SystemsTests`、`M5ApiTests`、`M5Tests` |
| 郵件（RODEX） | `Items/Mail.cs`、`Items/MarketStore.cs` | `MarketPackets.cs` | `MarketStore.cs`（`mail`、`item`） | `MarketTests`、`MarketWireTests` |
| 隊伍、好友與聊天室 | `Social/PartyService.cs`、`Social/PartyRewards.cs`、`Social/FriendService.cs`、`Social/ChatRooms.cs` | `SocialPackets.cs` | `SocialStore.cs`（`party`、`friends`） | `PartyTests`、`SocialTests`、`SocialApiTests` |
| 公會 | `Social/GuildService.cs`、`Social/GuildService.Members.cs`、`Social/GuildService.Alliance.cs`、`Social/GuildRequests.cs`、`Items/GuildStorage.cs` | `MapServer.Routes.cs`（轉給 `Social/GuildRequests.cs`） | `GuildStore.cs`（`guild` 等）、`GuildStorageStore.cs` | `GuildTests`、`GuildStorageTests`、`GuildWireTests` |
| 公會城與攻城戰 | `Social/GuildService.Castles.cs`、`Social/GuildService.Guardians.cs`、`Battle/WoeBattle.cs` | `MapServer.Routes.cs` | `CastleStore.cs`（`guild_castle`） | `CastleTests`、`WoeTests`、`WoeCommandTests` |
| PvP 與決鬥 | `Battle/Pvp.cs`、`Battle/Duels.cs` | 由規則直接送出；決鬥用 `@duel` | 不需存檔 | `PvpTests`、`PvpBattleApiTests` |
| 戰場 | `Battle/BattlegroundQueue.cs`、`Battle/Battlegrounds.cs` | `BattlegroundPackets.cs` | 不需存檔 | `BattlegroundQueueTests`、`BattlegroundDbTests`、`BattlegroundCommandTests` |
| 任務 | `Quests/QuestPort.cs`、`Quests/QuestInfo.cs` | `MapServer.Routes.cs` | `PlayerStore.cs`（`quest`） | `QuestStorageTradeTests`、`QuestInfoRestrictionTests`、`QuestCommandTests` |
| 成就 | `Achievements/AchievementPort.cs`、`Achievements/AchievementHooks.cs` | `M5Packets.cs` | `M5Persistence.cs`（`achievement`） | `AchievementHookTests`、`M5SystemsTests` |
| 副本 | `Instances/InstanceManager.cs`、`World/GameWorld.Instances.cs`，NPC 複製在 `RoServer.Npcs/InstanceSetup.cs` | `MapServer.Routes.cs` | 不需存檔 | `InstanceTests`、`InstanceApiTests`、`InstanceWireTests` |
| 寵物 | `Units/PetPort.cs` | `PetPackets.cs` | `PetStore.cs`（`pet`） | `PetTests`、`PetApiTests` |
| 生命體、傭兵與精靈 | `Units/HomunculusPort.cs`、`Units/MercenaryPort.cs`、`Units/ElementalPort.cs`、`Units/CompanionAi.cs` | `CompanionPackets.cs` | `CompanionStore.cs`（`homunculus`、`mercenary`、`elemental`） | `CompanionTests`、`HomunSkillTests`、`MercenarySkillTests`、`ElementalSkillTests` |
| 氏族、婚姻與名聲排行 | `Social/ClanService.cs`、`Social/Family.cs`、`Social/Fame.cs`、`Social/FameLists.cs` | `M5Packets.cs`、`FamePackets.cs` | `M5Persistence.cs`（`clan`）、`FameStore.cs`、`CharStore.cs`（`char`） | `ClanInstanceTests`、`FamilyGuildHomunUnitTests`、`FameTests` |
| 反外掛圖形驗證、禁言與監獄 | `Units/MacroDetector.cs`、`Status/Manner.cs`、`Status/Jail.cs` | `MapServer.MacroPackets.cs`、`MapServer.Routes.cs` | `ScDataStore.cs`、`CharStore.cs` | `MacroDetectorTests`、`MannerTests`、`Jail55Tests` |
| NPC 對話與腳本 | 解析與執行在 `RoServer.Scripting/`，放置在 `RoServer.Npcs/NpcSetup.cs`；Core 端是 `Units/NpcClick.cs`、`World/MapInstance.Npcs.cs`、`Api/DialogSessions.cs` | `MapServer.Routes.cs` | `ScriptVarStore.cs`（`char_var`、`account_var`、`server_var`） | `ExecutorTests`、`NpcEventTests`、`NpcScriptWireTests`、`RathenaDisassemblyTests` |
| C# 內容與外掛 | `RoServer.Content/`、`RoServer.Scripting/ContentHost/`；技能與道具 Hook 是 `Skills/SkillHooks.cs`、`Items/ItemUseHooks.cs` | 沿用 NPC 封包 | `PluginKvStore.cs`（`plugin_kv`） | `ContentRuntimeTests`、`PluginHostTests`、`BioloJobQuestTests` |
| GM 指令 | `RoServer.Modules.Gm/`，指令對照見 [該專案的表](RoServer.Modules.Gm/README.md)；權限在 `Data/PlayerGroupDb.cs` | 聊天經 `MapServer.cs`，GM 封包在 `MapServer.GmPackets.cs` | `AtCommandLogStore.cs`（`atcommandlog`） | `GmStage2Tests`、`GmStage4Tests`、`GmCoverageCommandTests` |
| MCP | `RoServer.Modules.Mcp/`，工具清單見 [該專案的表](RoServer.Modules.Mcp/README.md) | 自己的 HTTP 端點；`MapServer.Inject.cs` 供注入封包 | `DbSnapshots.cs`（資料庫快照） | `McpTests`、`McpTraceTests` |
| 自動存檔與資料庫遷移 | `Items/EconomyCommit.cs`（經濟動作當場寫入）、`Primitives/WriteQueue.cs`（背景寫入） | 離線存檔在 `MapServer.cs` 的 `LeaveAsync` | `PlayerStore.cs`、`SaveSnapshot.cs`、`Db.cs`，結構見 [db/migrations](../db/migrations/README.md) | `PersistenceTests`、`SaveRaceTests`、`WriteQueueTests` |

## 從哪裡開始看

1. `RoServer.Host/Program.cs`：命令列參數和啟動順序。
2. `RoServer.Bootstrap/GameServer.cs`：伺服器怎麼把各部分接起來。
3. `RoServer.Core/World/GameWorld.cs`、`MapActor.cs`、`MapInstance.cs`：一張地圖一個佇列的執行緒模型。
4. 再依要改的功能進到對應專案，各資料夾都有自己的 README。

## 怎麼修改

- 引用方向是白名單，由 `RoServer.Architecture.Tests` 檢查 `.csproj` 和建置後的組件。重點：`Protocol`、`GameApi` 不引用任何自己的專案；`Scripting`、`Content` 只能引用 `GameApi`；`Core` 不引用腳本、網路、資料庫；`Modules.*` 之間互不引用；`Bootstrap` 不引用 `Modules.*`。
- 共用建置設定在 `ro_server/Directory.Build.props`（`net10.0`、`Nullable`、警告當錯誤），套件版本集中在 `ro_server/Directory.Packages.props`，個別 `.csproj` 不寫版本號。
- 要新增本資料夾沒有的專案，先看 PRD §4.4 的目錄規定。
- 建置和測試：

```bash
dotnet build ro_server/RoServer.slnx
dotnet test ro_server/tests/RoServer.Architecture.Tests
pwsh ro_server/tools/gate/gate.ps1 -Quick
```

## 相關文件

- [258 ro_server 設計](../../docs/2-dev/25-programs/258-ro-server-design.md)
- [222 系統架構](../../docs/2-dev/22-server/222-architecture.md)：§2 專案清單與引用規則
- [225 擴充手冊](../../docs/2-dev/22-server/225-how-to-extend.md)
- 227 C# server PRD（未公開）：§4.4 目錄結構
- [109 server 命令列參考](../../docs/1-guide/109-server-command-line-reference.md)
