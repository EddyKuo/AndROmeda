# 223 ro_server API 設計

這份說明 `ro_server` 對內、對外的介面：腳本和 C# 內容用的 Game API、封包層、server MCP 和 GM 指令。路徑都從 repo 根目錄算起。系統怎麼組起來見 [222 系統架構](222-architecture.md)，要加新東西見 [225 擴充操作手冊](225-how-to-extend.md)。

---

## 總覽：API 分層與呼叫鏈

`ro_server` 的「API」依使用對象與邊界分為六層，各自承擔不同職責：

| 層級 | 所在專案／目錄 | 使用對象 | 核心職責 |
| --- | --- | --- | --- |
| **A. Game API 契約層** | `ro_server/src/RoServer.GameApi/` | rAthena 腳本、C# Content、GM 指令、Server MCP | 定義不可變資料契約、操作介面、權限表與事件型別（零下游專案相依） |
| **B. Core 實作與 Client 抽象** | `ro_server/src/RoServer.Core/Api/`、`IClient.cs` | `Bootstrap`、各模組、單元測試 | 實作 `IGameApi`、地圖 Actor 排程、對話工作階段、事件匯流排與網路抽象 |
| **C. 網路協定層** | `ro_server/src/RoServer.Protocol/`、`RoServer.Modules.Network/` | RO 客戶端（`PACKETVER 20260219`） | TCP 拆包、雙向封包編解碼、封包分派至各伺服器與子系統 |
| **D. Server MCP API** | `ro_server/src/RoServer.Modules.Mcp/` | AI Agent、自動化測試與壓測工具 | 本機 HTTP MCP 端點，提供觀測、控制、封包追蹤與測試資料庫操作 |
| **E. GM 指令層** | `ro_server/src/RoServer.Modules.Gm/` | 遊戲內 GM／玩家聊天輸入、MCP `gm_command` | 解析 `@`／`#` 指令並轉呼叫 `IGameApi` |
| **F. 內部事件與回呼** | `Core/Api/EventBus.cs`、`Core/World/GameWorld.cs` 等 | 腳本事件、Content 模組、MCP 事件流、持久化 | 解耦世界狀態變化與外部訂閱者／持久化動作 |

### 呼叫鏈總圖（腳本 → GameApi → Core → Client 封包）

```mermaid
flowchart LR
    subgraph Callers["呼叫端（僅依賴 RoServer.GameApi）"]
        Script["rAthena 腳本 VM<br/>(RoServer.Scripting)"]
        Content["C# Content 模組<br/>(RoServer.Content)"]
        GM["GM 指令解析器<br/>(Modules.Gm/GmCommands)"]
        MCP["Server MCP 工具<br/>(Modules.Mcp/McpTools)"]
    end

    subgraph Contract["契約與權限 (RoServer.GameApi)"]
        IGameApi["IGameApi + CallContext<br/>(Operations.cs / ApiCore.cs)"]
        Perm["Permissions.Allowed()<br/>(Permissions.cs)"]
    end

    subgraph Core["遊戲核心 (RoServer.Core)"]
        Impl["GameApiFacade + *ApiService<br/>(Core/Api/GameApiFacade.cs、*ApiService.cs)"]
        Actor["MapInstance.Actor 佇列<br/>(OnMap 派發)"]
        Domain["領域邏輯<br/>(Units / Battle / Items / Social)"]
        Bus["EventBus<br/>(Core/Api/EventBus.cs)"]
        IClient["IClient 介面<br/>(Core/IClient.cs)"]
    end

    subgraph Network["網路與協定 (Modules.Network + Protocol)"]
        ConnClient["ConnectionClient<br/>(Modules.Network/ConnectionClient.cs)"]
        PacketConn["PacketConnection<br/>(outbox Channel / TCP 拆包)"]
        Codec["Packets.g.cs / PacketIo<br/>(RoServer.Protocol)"]
        MapSrv["MapServer.OnPacket<br/>(Modules.Network/MapServer.cs)"]
    end

    Client["RO Client<br/>(PACKETVER 20260219)"]

    Script --> IGameApi
    Content --> IGameApi
    GM --> IGameApi
    MCP --> IGameApi

    IGameApi --> Impl
    Impl --> Perm
    Impl --> Actor
    Actor --> Domain
    Domain --> Bus
    Bus -. "訂閱通知 (IGameEvents)" .-> Script
    Bus -. "訂閱通知" .-> Content
    Bus -. "wait_event" .-> MCP
    Domain --> IClient
    IClient --> ConnClient
    ConnClient --> PacketConn
    PacketConn --> Codec
    Codec -- "S2C 封包" --> Client

    Client -- "C2S 封包" --> Codec
    Codec --> PacketConn
    PacketConn --> MapSrv
    MapSrv -- "對話回覆 / 行動" --> Actor
    MapSrv -- "@ / # 聊天" --> GM
```

### 核心介面與元件依賴（UML 類別圖）

以下類別圖呈現 `IGameApi`、`IClient`、`EventBus`、`McpToolSet`、`GmCommands` 及相關實作類別之間的依賴與實作關係（依據 `RoServer.GameApi/Operations.cs`、`ApiCore.cs`、`Core/Api/GameApiFacade.cs`、`Core/Api/ApiServiceBase.cs`、`EventBus.cs`、`Core/IClient.cs`、`Modules.Mcp/McpToolSet.cs`、`Modules.Gm/GmCommands.cs`）：

```mermaid
classDiagram
    class IGameApi {
        <<interface>>
        +IDialogApi Dialog
        +IPlayerApi Player
        +IMovementApi Movement
        +IInventoryApi Inventory
        +ISkillApi Skill
        +IAdminApi Admin
        +IGameEvents Events
        +IVariablesApi Variables
    }

    class IGameEvents {
        <<interface>>
        +Subscribe~T~(Action~T~ handler) IDisposable
    }

    class Permissions {
        <<static>>
        +Allowed(Caller caller, string op) bool
    }

    class GameApiFacade {
        +EventBus Bus
        +DialogSessions Dialogs
        +IInventoryApi Inventory
        +IMovementApi Movement
    }

    class InventoryApiService {
        <<internal>>
        +Give(CallContext ctx, ItemAmount item) ApiResult
    }

    class ApiServiceBase {
        <<abstract>>
        #GameWorld _world
        #Denied(CallContext ctx, string op) bool
        #OnMap(Player p, Func job) Task
    }

    class EventBus {
        -long _seq
        +Publish~T~(T e) T
        +Subscribe~T~(Action~T~ handler) IDisposable
        +event SubscriberFailed
    }

    class IClient {
        <<interface>>
        +Send(IPacket packet) void
        +Disconnect() void
    }

    class ConnectionClient {
        -PacketConnection conn
        +Send(IPacket packet) void
        +Disconnect() void
    }

    class AutotradeClient {
        +Send(IPacket packet) void
        +Disconnect() void
    }

    class PacketConnection {
        -Channel~byte[]~ _outbox
        +Send(IPacket packet) void
        +SendRaw(byte[] bytes) void
        +Close() void
    }

    class McpToolSet {
        -McpTools tools
        -IHttpContextAccessor http
        +GiveItem(...) string
        +GmCommand(...) Task~string~
        +WaitEvent(...) Task~string~
    }

    class McpTools {
        -IGameApi api
        -GmCommands gm
        -McpEventLog events
        +GiveItem(...) ToolResult
        +GmCommandAsync(...) Task~ToolResult~
    }

    class GmCommands {
        -IGameApi api
        +RunAsync(Caller caller, int callerCharId, string text) Task~Result~
    }

    class NpcRuntime {
        -IGameApi _api
        +Click(int npcId, int charId) bool
    }

    class PluginHost {
        -IGameApi _api
        +Click(int npcId, int charId) bool
    }

    IGameApi --> IGameEvents : Events
    GameApiFacade ..|> IGameApi
    GameApiFacade *-- EventBus : Bus
    GameApiFacade *-- InventoryApiService : Inventory
    InventoryApiService --|> ApiServiceBase
    ApiServiceBase ..> Permissions : Denied()
    ApiServiceBase ..> IClient : 透過 Player.Send / Disconnect
    EventBus ..|> IGameEvents

    ConnectionClient ..|> IClient
    AutotradeClient ..|> IClient
    ConnectionClient --> PacketConnection : conn

    McpToolSet --> McpTools : tools
    McpTools --> IGameApi : api
    McpTools --> GmCommands : gm
    GmCommands --> IGameApi : api
    NpcRuntime --> IGameApi : _api
    PluginHost --> IGameApi : _api
```

### 發放道具完整時序（UML 循序圖）

以下以「腳本（`getitem`）／C# Content／GM（`@item`）／MCP（`give_item`）呼叫 `IGameApi.Inventory.Give` 發放道具」為例，呈現從呼叫端經過 `GameApiFacade.Inventory`（`InventoryApiService`）、`MapInstance.Actor`、`InventoryOps`、`IClient`、`PacketConnection`（底層 `IPacket.Encode()` / `PacketWriter`）直到 RO Client 收到封包的完整時序（依據 `InventoryApiService.cs` 起的 `Give`、`InventoryOps.cs`、`EnterSequence.cs`、`ConnectionClient.cs`、`PacketConnection.cs`）：

```mermaid
sequenceDiagram
    participant Caller as 呼叫端<br/>(Getitem / Content / GmCommands / McpTools)
    participant API as InventoryApiService<br/>(IGameApi.Inventory)
    participant MapAct as MapInstance.Actor
    participant Inv as InventoryOps
    participant Client as IClient<br/>(ConnectionClient)
    participant Conn as PacketConnection<br/>+ PacketWriter
    participant RO as RO Client

    Caller->>API: Inventory.Give(CallContext, ItemAmount)
    API->>API: Permissions.Allowed(ctx.Caller, "Inventory.Give")
    alt 權限不足
        API-->>Caller: ApiResult(ResultCode.NotPermitted)
    else 權限通過
        API->>API: _world.OnlineByChar(ctx.Subject) 與 Data.Items.Get()
        API->>MapAct: OnMap(player, job)
        Note over MapAct: 若已在該地圖執行緒則 inline 執行；<br/>否則透過 MapInstance.Actor.Ask 排入佇列
        MapAct->>Inv: InventoryOps.Add(p, data, item, n)
        Inv->>Inv: 檢查負重 / 空位並更新 p.Inventory
        Inv->>Client: p.Send(ZcItemPickupAck)
        Client->>Conn: conn.Send(IPacket)
        Conn->>Conn: ZcItemPickupAck.Encode() (PacketWriter)
        Conn->>Conn: Trace("s2c", bytes) & _outbox.TryWrite(bytes)
        Conn-->>RO: TCP WriteLoop 送出 ZC_ITEM_PICKUP_ACK
        Inv->>Client: EnterSequence.Par(p, Sp.Weight, weight)<br/>→ p.Send(ZcParChange)
        Client->>Conn: conn.Send(ZcParChange)
        Conn->>Conn: ZcParChange.Encode() → _outbox
        Conn-->>RO: TCP WriteLoop 送出 ZC_PAR_CHANGE
        Inv-->>MapAct: AddItemResult.Success
        MapAct-->>API: ResultCode.Ok
        API-->>Caller: ApiResult(ResultCode.Ok)
    end
```

---

## A. RoServer.GameApi（腳本與 Content 遊戲 API）

### 1. 設計原則與依賴方向

各 `.csproj` 的 `ProjectReference` 關係如下：
- `ro_server/src/RoServer.GameApi/RoServer.GameApi.csproj`：**零專案參考**，純介面、不可變 `record`、列舉與權限規則。
- `ro_server/src/RoServer.Scripting/RoServer.Scripting.csproj` 與 `ro_server/src/RoServer.Content/RoServer.Content.csproj`：**只參考 `RoServer.GameApi`**，看不到 `RoServer.Core` 的內部物件或 `RoServer.Protocol` 封包。
- `ro_server/src/RoServer.Core/RoServer.Core.csproj`：參考 `RoServer.GameApi` 與 `RoServer.Protocol`，在 `Core/Api/` 提供具體實作。
- `ro_server/src/RoServer.Bootstrap/` 把這些接在一起，`RoServer.Host` 只負責命令列和選用哪些模組。完整的引用規則見 [222 §2.2](222-architecture.md#22-相依方向與禁止規則)。

此設計的核心原則（見 `ro_server/src/RoServer.GameApi/ApiCore.cs`、`Values.cs`、`Transport.cs`）：
1. **不可變值物件（P1）**：API 不交出可變動的 Core 領域物件（如 `Player`、`MapInstance`），僅回傳不可變 `record` 快照（如 `PlayerInfo`、`MonsterInfo`）。
2. **可序列化邊界（P2）**：所有請求參數、回傳值與 `CallContext` 皆為純值（plain value），並以 `IApiTransport`（`ro_server/src/RoServer.GameApi/Transport.cs`）驗證；除預設的 `InMemoryTransport` 外，另提供 `JsonRoundTripTransport` 證明每次呼叫都能完整經過 JSON 往返序列化（推論：為未來將腳本拆分為獨立服務預留邊界）。
3. **統一入口與權限集中（P8）**：腳本、C# Content、GM 指令與 MCP 工具全部走同一組 `IGameApi` 介面與 `Permissions` 查表，避免各通道繞過規則或出現不一致的副作用。
4. **語意化版本控管（P7）**：`ApiVersion`（`ro_server/src/RoServer.GameApi/ApiCore.cs`）目前是 **`0.60`**（`Major = 0, Minor = 60`）；新增操作或欄位遞增 `Minor`，語意變更或移除遞增 `Major`。0.45 新增 `MapFlagIds`、`PermissionIds` 常數（`Constants.cs`）與 `IGameApi.Social`、`IGameApi.Economy` 兩組合併介面，舊的 `Party`、`Friend`、`CashShop`、`Bank` 屬性保留一版、標成 `[Obsolete]`，1.0 移除（見 §2 之後的〈0.45 介面合併〉）。0.46 加入 L2 外掛契約 `Plugins.cs`（見下表）。0.47 加入 `Admin.Mute`／`Admin.Unmute`／`Admin.MuteArea`（`@mute`、`@unmute`、`@mutearea`）、`Unit.SpecialPopup`（`specialpopup`）和 `Player.IdleSeconds`（`checkidle`）。0.48：`Player.SetBaseLevel`／`SetJobLevel`、`Guild.ChangeLevel` 多一個選填的 `notice`，讓 `@blvl`、`@jlvl`、`@guildlvup` 的回覆照 rAthena 在指令中途送出；`Player.IdleSeconds` 多一個帶 `IdleClock` 的版本，給 `checkidlehom`／`checkidlemer` 用。0.49加入 GM 指令用的精煉／造型視窗、自動撿取設定、偽裝、`Inventory.ItemLink` 和 `World.ReloadBarterDbAsync`，見〈0.49 新增的操作〉。0.50：`Skill.ToggleClassMount`、`ToggleCashMount` 多一個選填的 `notice`，見〈0.50 變更的操作〉。0.51加入 `Unit.SetDisguise`、`Admin.CommandList`，`Admin.Hide` 多兩個選填的訊息，腳本呼叫時 `notice` 送給在線的對象，見〈0.51 新增與變更的操作〉。0.52加入 `Admin.MacroChecker`、`Admin.StartMacroDetector`，見〈0.52 新增的操作〉。0.53加入 `Admin.Trade`（`@trade`），見〈0.53 新增的操作〉。0.54加入 `Unit.ChangeBase`（腳本 `changebase`）和 `Admin.Refresh`／`Admin.RefreshAll`（`@refresh`、`@refreshall`），見〈0.54 新增的操作〉。0.55加入 `CallerKind.Plugin`、外掛的權限宣告和 `IPluginContext.Store`，見〈0.55 新增的型別與操作〉。0.56加入 `Admin.Jail`、`Admin.JailTime`（`@jail`、`@unjail`／`@discharge`、`@jailfor`、`@jailtime`），見〈0.56 新增的操作〉。0.57加入 `Unit.HatEffect`、`Unit.HasHatEffect`（腳本 `hateffect`、`has_hateffect`），見〈0.57 新增的操作〉。0.59加入 `Unit.RecalculateStatus`（腳本 `recalculatestat`）。0.60加入道具腳本 `mercenary_heal`、`addhomintimacy`、`guildgetexp`、`geteleminfo`、`cooking` 用的五個操作，見〈0.60 新增的操作〉。

### 2. 檔案分群（共 32 個 `.cs` 檔）

位置：`ro_server/src/RoServer.GameApi/`

| 分群 | 檔案 | 定義介面／主要型別 | 提供哪類方法或能力 |
| --- | --- | --- | --- |
| **核心契約與傳輸** | `ApiCore.cs` | `ApiVersion`、`CallerKind`、`McpLevel`、`Caller`、`CallContext`、`ResultCode`、`ApiResult`、`ApiResult<T>` | 呼叫者身分、上下文、統一回傳封裝與錯誤碼 |
| | `Values.cs` | `MapPosition`、`PlayerInfo`、`PlayerDetail`、`InventoryEntry`、`TextBytes`、`MonsterInfo`、`MonsterSpawn`、`MonsterClone`、`MapInfo`、`ServerInfo`、`StatusModifier`、`NpcInfo`、`BroadcastMessage`、`ItemInfo`、`NpcView` | 共用不可變值物件與列舉 |
| | `MonsterTemplate.cs` | `MonsterTemplate` | `mob_db` 怪物模板查詢結果（`getmonsterinfo`） |
| | `Permissions.cs` | `Permissions` | 全域操作權限表（`"Group.Operation"` / `"Group.*"`） |
| | `Transport.cs` | `IApiTransport`、`InMemoryTransport`、`JsonRoundTripTransport` | 請求／回應傳輸抽象與 JSON 往返驗證 |
| | `Constants.cs` | `MapFlagIds`、`PermissionIds` | 0.45 起：腳本相容層要用的 rAthena 編號（`map.hpp` 的 `MF_*` 範圍、`MF_NOCOMMAND`、`MF_SKILL_DAMAGE` 與其型別上限，`pc_groups.hpp` 的 `PC_PERM_MAX`），`Scripting` 不再自己宣告 |
| **主聚合與基礎操作** | `Operations.cs` | `IGameApi`、`IDialogApi`、`IPlayerApi`、`IMovementApi`、`IInventoryApi`、`IAdminApi`、`IMonsterApi`、`IWorldApi`、`IStatusApi`、`ISkillApi`（partial）、`INpcApi`、`IBroadcastApi` | `IGameApi` 總入口與對話、玩家、移動、背包、管理、怪物、世界、狀態加成、NPC、廣播；0.42 起 `IPlayerApi.ToggleNoAsk`（`@noask`，玩家指令，任何等級的 GM 呼叫者和 MCP Control 以上可用）；0.43 起 `IWorldApi.MapReportAsync`（`@mapinfo` 用的人數、NPC、聊天室、露天商店數，逐技能的 `skill_damage`、`nosave` 存點，以及玩家、NPC、聊天室清單，回傳 `MapReport`；權限是 GM 呼叫者和 MCP Control 以上，腳本和 MCP Observe 不行，因為裡面有玩家位置和聊天室密碼）；0.44 起 `IPlayerApi.CharOfAccount`（`map_id2sd(account id)`：帳號在線角色的 char id，不在線回 `NotFound`；查線上索引，取代 `NpcRuntime.CharOfAccount` 逐一掃 `Online` 再 `Get`，供 `attachrid`、`isloggedin`、`bindatcmd` 使用；權限與 `Player.Online` 相同，全開放） |
| **事件與 C# Content** | `Events.cs` | `IGameEvents`、`GameEvent` 及 13 個事件 `record` | 遊戲事件訂閱契約 |
| | `Content.cs` | `IContentModule`、`IContentRegistry`、`ContentNpcSpec`、`ContentClick`、`DialogEndedException` | C# Content 模組註冊 NPC、事件、計時器與對話中斷處理 |
| | `Plugins.cs` | `IRoPlugin`、`IPluginContext`、`PluginMetadata`、`CommandSpec`、`PluginCommand`、`CommandResult`、`ItemUseCall`、`SkillCast`、`SkillHook`、`MapUnitEvent`、`MapUnitKind` | 0.46 起：L2 外掛。`IPluginContext` 繼承 `IContentRegistry`，另外宣告 `@`／`#` 指令、道具使用 Hook、技能 Hook、進出地圖通知與背景工作，並讀 `plugins/<id>/config.json`。和 `IContentRegistry` 一樣只是宣告，不是 API 呼叫；Hook 收到的 `CallContext` 是 `CallerKind.Content`，指令收到的是 GM 呼叫者（和內建 GM 指令相同）。`Permissions` 沒有新增規則 |
| **腳本變數** | `Variables.cs` | `IVariablesApi` | 跨作用域腳本變數（數值、文字、陣列）讀寫 |
| **單位與腳本擴充** | `Units.cs`、`Units.Misc.cs`、`Units.Gm.cs` | `IUnitApi`（partial；腳本相容群組，見〈0.45 介面合併〉）、`UnitKind`、`UnitData`、`FloorItemSpec`、`Mount`、`UiWindowOpen`、`AutolootSettings`、`AutolootChange`、`DisguiseResult` 等 | 經驗、動作封鎖（`PCBLOCK_*`）、進度條、單位資料／移動／對話／擊殺、BGM、地板道具、地圖格屬性、NPC 技能；0.49 起加上 GM 指令用的精煉／造型視窗、自動撿取與偽裝 |
| **職業、技能與狀態** | `Skills.cs`、`Skills.Gm.cs` | `ISkillApi`（partial）、`SkillEntry`、`StatusEntry`、`ClassMount` | 轉職、學習／重置技能、暫時技能、啟動／結束狀態異常（`SC_*`）、GM 技能／坐騎／冷卻操作 |
| **社交與組織** | `Social.cs` | `ISocialApi`（0.45，繼承 `IPartyApi`、`IFriendApi`） | 組隊查詢／建立／異動與好友清單 |
| | `Guilds.cs` | `IGuildApi`、`GuildInfo`、`GuildMemberSummary` | 公會查詢、成員、公會技能、公會權限、公會倉庫與同盟關係；0.41 起有 `Create`／`Break`（`guild_create`／`guild_break`，供 `@guild`／`@breakguild` 使用）；0.42 起有 `ChangeGm`（`@changegm` 參數之後的檢查和 `guild_gm_change`，失敗時 `Value` 是 map_msg 編號，送 `ZC_MSG` 的拒絕是 0）；0.43 起 `Break` 也允許任何等級的 GM 呼叫者（`@breakguild` 在 `groups.yml` 是 1 號群組、等級 0 的指令），腳本、Content 和 MCP Control 以上照舊，MCP Observe 仍然不行 |
| | `Castles.cs` | `ICastleApi` | 城池資料、WoE（`AgitStart`/`AgitEnd`）、旗幟徽章與守護者 |
| **經濟與市集** | `Market.cs` | `IMarketApi`、`CartInfo`、`VendingInfo`、`BuyingStoreInfo`、`MailSummary`、`EquipSlotInfo` | 推車、露天商店、收購商店、`@autotrade`、RODEX 郵件與精煉 |
| **道具 UI 視窗** | `ItemUi.cs`、`ItemUi.Enchant.cs`、`ItemUi.Laphine.cs`、`ItemUi.RandomOption.cs`、`ItemUi.Reform.cs`、`ItemUi.Roulette.cs` | `IItemUiApi`（繼承 `IEnchantApi`、`IItemReformApi`、`ILaphineApi`、`IRouletteApi`、`IRandomOptionApi`） | 附魔、階級附魔、道具改造、Laphine 合成、轉盤與隨機屬性 |
| **任務、倉庫與副本** | `QuestsStorage.cs` | `IQuestApi`、`IStorageApi` | 任務日誌查詢／增刪／進度與個人倉庫 |
| | `Instances.cs` | `IInstanceApi`、`InstanceMode`、`InstanceEnterResult` | 記憶迷宮（副本）建立、進入、地圖查詢與銷毀 |
| **隨從與寵物** | `Companions.cs` | `IHomunculusApi`、`IMercenaryApi` | 人工生命體與傭兵操作 |
| | `Pets.cs` | `IPetApi`、`PetCatchMode`、`PetCommand` | 寵物捕捉、孵化、親密度、指令與狀態 |
| **PvP／戰場／等候室** | `PvpBattle.cs` | `IDuelApi`、`IBattlegroundApi`、`IWaitingRoomApi` | 決鬥（`@duel` 系列）、戰場佇列與隊伍、NPC 等候室 |
| **M5 系統** | `M5Systems.cs` | `IAchievementApi`、`IEconomyApi`（0.45，繼承 `ICashShopApi`、`IBankApi`）、`IClanApi`、`IFamilyApi` | 成就、商城、銀行、氏族（Clan）與家庭（結婚／領養） |

#### 0.45 介面合併

| 新群組 | 合併的介面 | 舊屬性（`[Obsolete]`，1.0 移除） | 權限名稱 |
| --- | --- | --- | --- |
| `IGameApi.Social`（`ISocialApi`） | `IPartyApi`、`IFriendApi` | `Party`、`Friend` | 不變，仍是 `Party.*`、`Friend.List` |
| `IGameApi.Economy`（`IEconomyApi`） | `ICashShopApi`、`IBankApi` | `CashShop`、`Bank` | 不變，仍是 `CashShop.*`、`Bank.*` |

- 舊屬性是 `IGameApi` 的預設成員，回傳同一個物件，所以讀舊屬性的程式照樣編得過，只多一個過時警告；本 repo 開 `TreatWarningsAsErrors`，`Scripting`、`Modules.Gm` 與測試已全部改用新屬性。
- 權限名稱照「宣告方法的介面」命名，所以 `Social.Get` 檢查的是 `Party.Get`。`PermissionSyncTests` 與 `ApiContractSweepTests` 共用的 `ApiOperations` 也照這個規則推出權限名稱。
- 沒有合併的兩項：
  - `IStorageApi` 不併進 `IInventoryApi`：`Storage.Open`、`Storage.Items` 併進去會變成 `Inventory.Open`、`Inventory.Items`，讀起來像角色自己的背包。
  - `IUnitApi`（113 個操作）不拆：它的 XML 說明標成腳本相容群組，也就是為了單一 rAthena 腳本指令而存在的操作。屬於某個系統的新操作放到該系統的群組；既有操作要搬時，照上面的方式升版並留一版別名。

### 3. 命名慣例、回傳值與錯誤處理

- **命名慣例**：
  - 介面名稱採 `I<Group>Api`（如 `IPlayerApi`、`IMarketApi`），聚合於 `IGameApi` 同名唯讀屬性（如 `api.Player`、`api.Market`）。
  - 每個方法第一個參數固定為 `CallContext ctx`（包含 `Caller`、`Subject` 角色 ID、`Session` 對話工作階段 ID、`ApiVersion`）。
  - 同步操作直接回傳 `ApiResult` 或 `ApiResult<T>`；**僅當呼叫需要等待玩家輸入、等待時間或跨地圖非同步讀取時才回傳 `ValueTask<ApiResult>` / `ValueTask<ApiResult<T>>`**（見 `ro_server/src/RoServer.GameApi/Operations.cs`）。跨地圖不阻塞的版本以 `Async` 後綴區分，例如 `IMonsterApi.CountByEventAsync`、`IWorldApi.UsersInAreaAsync`、`INpcApi.GetAsync`、`IUnitApi.GetDataAsync`。
- **回傳值與錯誤處理（`ro_server/src/RoServer.GameApi/ApiCore.cs`）**：
  - 遊戲層級失敗**不拋例外**，一律回傳 `ApiResult(ResultCode)` 或 `ApiResult<T>(ResultCode, T?)`；具備 `Ok` 布林屬性與 `ResultCode` 隱式轉型。
  - `ResultCode` 共 **12 種**：`Ok`、`NotEnoughItems`、`NotEnoughZeny`、`Overweight`、`InventoryFull`、`NoSubject`、`SessionClosed`、`Cancelled`、`NotFound`、`InvalidArgument`、`NotPermitted`、`Unavailable`。
  - 例外情況：`DialogEndedException`（`ro_server/src/RoServer.GameApi/Content.cs`）僅供 C# Content 輔助層在對話收到 `Cancelled` 或 `SessionClosed` 時中斷 handler 流程，由 `ContentHost` 靜默收尾。

### 4. 權限機制（`Permissions.cs`）

位置：`ro_server/src/RoServer.GameApi/Permissions.cs`

- **呼叫者身分（`CallerKind`）**：`System`、`NpcScript`、`Content`、`Gm`、`Mcp`、`Plugin`（`ApiCore.cs`）。`Plugin` 呼叫者還要在外掛宣告的範圍內，見〈0.55 新增的型別與操作〉。
- **規則格式與查詢順序（`Permissions.Allowed`）**：
  1. 若 `caller.Kind == CallerKind.System`，直接放行（`true`）。
  2. 先以精確名稱 `"Group.Operation"` 查詢 `Rules` 字典。
  3. 若無精確項目，再回退查詢群組萬用規則 `"Group.*"`。
  4. **預設拒絕**：未列於 `Rules` 的操作僅允許 `System`。
- **常見權限分級**：
  - **全開放讀取（`_ => true`）**：例如 `Player.Get`、`Player.CharOfAccount`（0.44）、`Inventory.Count`、`World.GetMap`、`Variables.Get`、`Skill.GetSkills` 等。
  - **`ScriptGmOrControl`**：允許 `NpcScript`、`Content`、`GmLevel >= 10` 的 GM，以及 `McpLevel >= Control` 的 MCP（涵蓋絕大多數遊戲狀態寫入操作）。
  - **高敏感／管理操作**：`Admin.Kick`、`Admin.Hide` 限 `System`、`GmLevel >= 10` 或 `McpLevel.Admin`；`Quest.SetProgress` 為測試專用工具，僅限 `System` 或 `McpLevel.Admin`，不對腳本與 GM 開放。
  - **特殊放行**：`Market.Autotrade` 允許任何 `CallerKind.Gm`與 `McpLevel >= Control`；0.43 起 `Guild.Break` 是 `ScriptGmOrControl` 再加上任何等級的 `CallerKind.Gm`，`World.MapReport` 只給 `CallerKind.Gm` 和 `McpLevel >= Control`；`Dialog.*` 僅允許 `System`、`NpcScript`、`Content`。

### 5. 變數與值（`Variables.cs`、`Values.cs`）

- **腳本變數（`IVariablesApi`，`ro_server/src/RoServer.GameApi/Variables.cs`）**：
  - 與 rAthena 腳本層共用同一套儲存體，依變數名稱前綴決定作用域（與 `Core/Api/VariablesApiService.cs` 的 `VariableKind` 對應）：
    - `name`：角色永久變數（存於 `char_var`）
    - `@name`：角色暫時變數
    - `$name`：伺服器永久變數（存於 `server_var`）
    - `$@name`：伺服器暫時變數
    - `#name`：帳號永久變數（存於 `account_var`）
    - `##name`：全服帳號永久變數
    - 腳本層私有作用域（`.name`、`.@name`、`'name`）禁止從 GameApi 存取，回傳 `InvalidArgument`。
  - 結尾為 `$` 者為文字變數（須用 `GetText`/`SetText`），其餘為 64 位元整數（`Get`/`Set`/`GetArray`/`SetArray`）；名稱不分大小寫。
  - 限制（`VariablesApiService.cs`）：名稱最長 **32 bytes**、文字值最長 **254 bytes**、單次陣列讀寫上限 **4096** 元素；寫入 `0` 或空值視同刪除。
- **值物件與位元組文字（`Values.cs`）**：
  - `TextBytes(byte[] Bytes)`（`Values.cs`）保留腳本原始位元組而不強制轉 UTF-8，確保 rAthena 多語系／非 UTF-8 對話字串在封包與比對中不失真；提供 `TextBytes.From(latin1)` 轉換輔助。

### 6. 代表性方法簽名與用途（精選 14 個）

| 所屬介面 | 方法簽名 | 用途 | 權限規則（`Permissions.cs`） |
| --- | --- | --- | --- |
| `IDialogApi` | `ApiResult<long> Open(CallContext ctx, int npcId)` | 開啟玩家與 NPC 對話 session，回傳 session ID | `Dialog.*`（System/NpcScript/Content） |
| `IDialogApi` | `ValueTask<ApiResult<int>> Choose(CallContext ctx, TextBytes menu)` | 顯示選項選單並非同步等待玩家回覆（1-based，255 表取消） | `Dialog.*` |
| `IPlayerApi` | `ApiResult<PlayerDetail> GetDetail(CallContext ctx, int charId)` | 讀取在線玩家素質、點數、死亡狀態與背包快照 | `Player.GetDetail`（全開放） |
| `IPlayerApi` | `ApiResult<int> AddZeny(CallContext ctx, int amount)` | 增減 Zeny（負值不足時回傳 `NotEnoughZeny` 且不扣款） | `Player.AddZeny`（`ScriptGmOrControl`） |
| `IMovementApi` | `ValueTask<ApiResult> Warp(CallContext ctx, MapPosition to)` | 傳送玩家至指定地圖座標（`0,0` 為隨機可走格） | `Movement.Warp`（`ScriptGmOrControl`） |
| `IInventoryApi` | `ApiResult Give(CallContext ctx, ItemAmount item)` | 發放道具，超重或滿格時回傳對應 `ResultCode` 且不更動背包 | `Inventory.Give`（`ScriptGmOrControl`） |
| `IMonsterApi` | `ApiResult<IReadOnlyList<int>> Spawn(CallContext ctx, MonsterSpawn spawn)` | 一次性刷怪（`mob_once_spawn`），回傳產生的 unit ID 清單 | `Monster.Spawn`（`ScriptGmOrControl`） |
| `IWorldApi` | `ValueTask<ApiResult<int>> UsersInAreaAsync(CallContext ctx, string map, int x0, int y0, int x1, int y1)` | 在目標地圖 Actor 佇列非同步統計區域內玩家數，不阻塞呼叫者 | `World.UsersInArea`（全開放） |
| `ISkillApi` | `ApiResult<bool> StartStatus(CallContext ctx, int type, int durationMs, int val1, ...)` | 啟動狀態異常（`status_change_start` / `sc_start*`） | `Skill.*`（`ScriptGmOrControl`） |
| `IVariablesApi` | `ApiResult Set(CallContext ctx, string name, long value, int index = 0)` | 設定數值腳本變數（值為 0 則刪除） | `Variables.*`（`ScriptGmOrControl`） |
| `IUnitApi` | `ValueTask<ApiResult<bool>> ProgressBar(CallContext ctx, int color, int seconds)` | 顯示讀條並等待完成（中斷回傳 `false`） | `Unit.*`（`ScriptGmOrControl`） |
| `IMarketApi` | `ApiResult<int> OpenVending(CallContext ctx, string title, IReadOnlyList<VendSlot> items)` | 開啟露天商店（GM／測試路徑，寫入具交易一致性） | `Market.*`（`ScriptGmOrControl`） |
| `IGuildApi` | `ApiResult<int> OpenStorage(CallContext ctx, bool atCommand = false)` | 開啟公會倉庫並回傳 `e_guild_storage_flags` 結果碼 | `Guild.OpenStorage`（`ScriptGmOrControl`） |
| `IAdminApi` | `ApiResult Kick(CallContext ctx, int charId)` | 強制踢除指定在線角色 | `Admin.Kick`（System / GM 10+ / MCP Admin） |
| `IAdminApi` | `ApiResult Mute(CallContext ctx, int charId, int manner)` | `@mute`：扣 manner，負值時套 `SC_NOCHAT`，0 以上解除（0.47） | `Admin.Mute`（同 `Admin.Kick`） |
| `IAdminApi` | `ApiResult Unmute(CallContext ctx, int charId)` | `@unmute`：沒有 `SC_NOCHAT` 時回 `Unavailable`（0.47） | `Admin.Unmute`（同 `Admin.Kick`） |
| `IAdminApi` | `ApiResult<int> MuteArea(CallContext ctx, int minutes)` | `@mutearea`：禁言身邊的非 GM 玩家，回傳人數（0.47） | `Admin.MuteArea`（同 `Admin.Kick`） |
| `IUnitApi` | `ApiResult SpecialPopup(CallContext ctx, int popupId)` | `specialpopup`：送 `ZC_SPECIALPOPUP` 給附著的玩家（0.47） | `Unit.*` |
| `IPlayerApi` | `ApiResult<long> IdleSeconds(CallContext ctx, int charId)` | `checkidle`：上次算數的動作到現在的秒數（0.47） | `Player.IdleSeconds`（全部允許） |
| `IPlayerApi` | `ApiResult<long> IdleSeconds(CallContext ctx, int charId, IdleClock clock)` | `checkidlehom`／`checkidlemer`：生命體或傭兵的閒置秒數；登入後還沒有算數的動作時從 0（1970 年）算起，跟 rAthena 一樣（0.48） | `Player.IdleSeconds`（全部允許） |
| `IPlayerApi` | `ApiResult<int> SetBaseLevel(CallContext ctx, int level, string? notice = null)`、`SetJobLevel(...)` | `notice` 由呼叫的 GM 自己的角色收到，送出的時間點跟 `ACMD_FUNC(baselevelup)`／`(joblevelup)` 印訊息的地方一樣；MCP 不送（0.48）。0.51 起腳本呼叫時送給在線的對象 | `Player.SetBaseLevel`／`SetJobLevel`（`ScriptGmOrControl`） |
| `IGuildApi` | `ApiResult<int> ChangeLevel(CallContext ctx, int levels, string? notice = null)` | `notice` 在公會資料更新前送給呼叫的 GM，對應 `ACMD_FUNC(guildlevelup)` 在 char server 回覆前印出 msg 179（0.48） | `Guild.ChangeLevel`（`ScriptGmOrControl`） |


### 0.49 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IUnitApi` | `ApiResult<UiWindowOpen> OpenRefineUiCommand(CallContext ctx)` | `@refineui`：`feature.refineui` 關閉時回 `Disabled`，視窗已開回 `AlreadyOpen`（0.49） | `Unit.*` |
| `IUnitApi` | `ApiResult<UiWindowOpen> OpenStylistCommand(CallContext ctx)` | `@stylist`：同上，送 `ZC_UI_OPEN` 1（0.49） | `Unit.*` |
| `IUnitApi` | `ApiResult<AutolootSettings> GetAutoloot(CallContext ctx)`、`SetAutolootRate`、`ChangeAutolootItem`、`ChangeAutolootType`、`ResetAutoloot` | `@autoloot`／`@alootid`／`@aloottype` 的設定；比率超出 0..10000、種類超出 0..18 回 `InvalidArgument`，沒有的道具回 `NotFound`（0.49） | `Unit.*` |
| `IUnitApi` | `ApiResult<int> FindDisguise(CallContext ctx, string monsterOrNpc)`、`ApiResult<DisguiseResult> Disguise(CallContext ctx, int classId)`、`ApiResult<bool> Undisguise(CallContext ctx)` | `@disguise`／`@undisguise`：找魔物或 NPC 編號（找不到回 `NotFound`），騎乘中或變身中回對應的 `DisguiseResult`（0.49） | `Unit.*` |
| `IInventoryApi` | `ApiResult<string> ItemLink(CallContext ctx, int itemId)` | `create_item_link`：client 的 `<ITEML>` 物品連結（0.49） | `Inventory.ItemLink`（全部允許） |
| `IWorldApi` | `Task<ApiResult> ReloadBarterDbAsync(CallContext ctx)` | `@reloadbarterdb`：重讀 `npc/barters.yml` 並重建交換商店 NPC；沒建過時回 `Unavailable`（0.49） | `World.ReloadBarterDb`（System／GM 10+／MCP Admin） |
| `ISkillApi` | `ApiResult<ClassMount> ToggleClassMount(...)` 回傳值多了 `ClassMount.Disguised` | 偽裝中 `@mount` 回 msg 212（`atcommand.cpp`） | `Skill.ToggleClassMount` |

### 0.50 變更的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `ISkillApi` | `ApiResult<ClassMount> ToggleClassMount(CallContext ctx, int variant, Func<ClassMount, string?>? notice = null)` | 龍、座狼、魔導機甲在選項改變前用結果問 `notice`，拿到的文字送給對象自己的角色，對應 `clif_displaymessage(sd->fd, ...)` 排在 `pc_setoption`／`pc_setmadogear` 前面（`atcommand.cpp`）；大嘴鳥的訊息在 rAthena 排在後面，不會問。聊天框的 GM 指令才傳，MCP 和腳本照舊拿回覆（0.50） | `Skill.ToggleClassMount` |
| `ISkillApi` | `ApiResult<bool> ToggleCashMount(CallContext ctx, Func<bool, string?>? notice = null)` | `@mount2` 的 msg 1362 和 1363／1364 在狀態開始或結束前送給對象（`atcommand.cpp`）（0.50） | `Skill.ToggleCashMount` |

### 0.51 新增與變更的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IUnitApi` | `ApiResult<bool> SetDisguise(CallContext ctx, int classId, bool skipMounted = false)` | 腳本 `disguise`、`@disguiseall`、`@disguiseguild`：照 `pc_disguise` 直接偽裝，不做 `@disguise` 的騎乘、變身檢查；`skipMounted` 給 `@disguiseguild` 跳過騎乘中的人。不是魔物也不是 NPC 的編號回 `InvalidArgument`，`classId` 0 而且沒偽裝回 false（0.51） | `Unit.*` |
| `IAdminApi` | `ApiResult<IReadOnlyList<string>> CommandList(CallContext ctx, bool charCommands)` | `@commands`／`@charcommands`：對象的群組能用的指令，照 `atcommand_db` 的走訪順序排成聊天框的行，後面接 `bindatcmd` 的指令（0.51） | `Admin.CommandList`（System／GM／MCP） |
| `IAdminApi` | `ApiResult<bool> Hide(CallContext ctx, string? noticeHidden = null, string? noticeShown = null)` | `@hide` 改走 `clif_changeoption`；兩個訊息在封包之前送給呼叫的 GM（`atcommand.cpp`、1151）（0.51） | `Admin.Hide` |
| `IPlayerApi`、`IGuildApi`、`IAdminApi` | `SetBaseLevel`、`SetJobLevel`、`ChangeLevel`、`Hide` 的訊息參數 | 腳本呼叫（`CallerKind.NpcScript`）而且對象在線時，訊息送給對象，對應腳本 `atcommand` 用附掛玩家的 `sd->fd`（`script.cpp`）（0.51） | 不變 |

### 0.52 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IAdminApi` | `ApiResult<MacroCheckerResult> MacroChecker(CallContext ctx, string mapName)` | `@macrochecker` 和 client 的 `/macrochecker`：對地圖上每個符合條件的玩家開始巨集偵測（`atcommand.cpp`）。先送 `ZC_GM_CHECKER` 給呼叫的 GM，再回傳結果（0 到 4，對應 `e_macro_checker_result`）和人數；地圖不存在、有 `nomacrochecker`、還在 `macrochecker_delay` 冷卻中都回成功，結果放在 `Result`（0.52） | `Admin.MacroChecker`（System、GM 群組 10 以上、MCP Admin） |
| `IAdminApi` | `ApiResult StartMacroDetector(CallContext ctx)` | 腳本 `macro_detector`：對 `ctx.Subject` 開始巨集偵測，檢舉人是伺服器（-1）（`script.cpp`）（0.52） | `Admin.StartMacroDetector`（`ScriptGmOrControl`） |

### 0.53 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IAdminApi` | `ApiResult Trade(CallContext ctx, int charId)` | `@trade <名字>`：從對象向在線角色送出交易請求，照 `trade_traderequest` 做，不經 `clif_parse_TradeRequest` 的檢查（`atcommand.cpp`）。對方在同一張或別張地圖都可以；結果用交易封包回給雙方，對方離線回 `NotFound`（0.53） | `Admin.Trade`（System／GM 等級 10 以上／MCP Admin） |

### 0.54 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IAdminApi` | `ApiResult Refresh(CallContext ctx)` | `@refresh`：對 `ctx.Subject` 做 `clif_refresh`（`atcommand.cpp`、`clif.cpp`）。照 rAthena 的順序重送換圖封包、物品欄、能力值、氣球類、生命體／傭兵／元素資訊、視野內所有單位、天氣、方向或死亡、自己的狀態圖示；接著離開聊天室、取消交易、收掉收購攤、清掉寫到一半的信件，送 `ZC_NOTIFY_ACTORINIT` 和副本資訊，重新偽裝，最後重送開著的倉庫。對象不在地圖上回 `NoSubject`（0.54） | `Admin.Refresh`（System／GM 等級 10 以上／MCP Admin） |
| `IAdminApi` | `ApiResult<int> RefreshAll(CallContext ctx)` | `@refreshall`：對每個在線玩家做同樣的事（`atcommand.cpp`），各自在自己的地圖 actor 上跑；從地圖 actor 呼叫時，別張地圖的部分用 Post 送出，不等。`Value` 是處理的人數（0.54） | `Admin.RefreshAll`（同上） |
| `IUnitApi` | `ApiResult ChangeBase(CallContext ctx, int viewClass)` | 腳本 `changebase`：讓對象看起來是另一個職業或魔物，職業本身不變（`script.cpp`）。改的是 `sd->vd.look[LOOK_BASE]`，之後走進視野的人也看到新外觀；轉職、解除偽裝、`@hide` 關閉、飛行外觀結束時改回職業。偽裝中、外觀已經相同、或 `JOB_WEDDING` 但 `wedding_modifydisplay` 關閉／寶寶職業時不做事，一樣回成功（0.54） | `Unit.*`（`ScriptGmOrControl`） |

### 0.55 新增的型別與操作

| 位置 | 成員 | 用途 | 權限 |
| --- | --- | --- | --- |
| `ApiCore.cs` | `CallerKind.Plugin`、`Caller.Plugin(string pluginId, IReadOnlyList<string> grants, int npcId = 0, int accountId = 0, int gmLevel = 0)`、`Caller.PluginId`、`Caller.PluginGrants` | L2 外掛的呼叫者。外掛的 NPC、Hook、計時器、事件、背景工作都用它；外掛指令另外帶打指令的 GM 帳號與等級。外掛自己放進呼叫裡的其他 `Caller` 由 host 換掉（`Scripting/ContentHost/PluginApi.cs`）（0.55） | — |
| `Permissions.cs` | `bool Declares(IReadOnlyList<string>? grants, string operation)`、`string? CheckGrant(string grant)`、`IReadOnlySet<string> Groups` | 宣告的比對與檢查。`Allowed` 對 `Plugin` 呼叫者：宣告涵蓋該操作，而且以 `Content` 身分允許，或指令的 GM（`GmLevel > 0`）以 `Gm` 身分允許。`Dialog` 一律涵蓋（0.55） | — |
| `Plugins.cs` | `PluginMetadata.Permissions`（`init`，預設空） | 外掛用到的 Game API 區域：`"*"`、`"Group"`、`"Group.*"`、`"Group.Operation"`。外掛 `config.json` 的 `"Permissions"` 整個取代它（0.55） | — |
| `Plugins.cs` | `IPluginContext.Store`（`IPluginStore`）：`GetAsync`、`SetAsync`、`DeleteAsync`、`ListAsync`，範圍 `PluginStoreScope { Server, Account, Character }` | 每個外掛自己的鍵值儲存（`plugin_kv` 表）。鍵 1～64 字元，值是 JSON、最多 65,536 bytes，讀回原文；熱重載與卸載後仍在，刪角色時刪該角色的值（0.55） | 只有外掛有；內建 C# 內容取用會丟 `InvalidOperationException` |

行為差異：同一段程式在外掛裡呼叫時，`ctx.Caller.Kind` 是 `Plugin`，不再是 `Content`（Hook）或 `Gm`（指令）。`@kick`、`@mute` 的群組等級比較把 GM 打的外掛指令當 GM 處理（`ApiServiceBase.ByGm`）。外掛怎麼寫見 [225 §4A](225-how-to-extend.md)。


### 0.56 新增的操作

| 介面 | 成員 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IAdminApi` | `ApiResult Jail(CallContext ctx, int charId, int minutes)` | 對在線角色做 `pc_jail`（`pc.cpp`）：正數開始 `SC_JAILED`（已經在監獄就只改分鐘數，回程位置不變，`status.cpp`），送到 `sec_pri` 49,75 或 24,75；`int.MaxValue` 是沒有期限（`@jail`）；0 以下結束 `SC_JAILED`，送回進監獄前的位置（`@unjail`）。巨集偵測的監獄也走同一個 `Status/Jail.cs`。離線回 `NotFound`；GM 的群組等級低於對象回 `NotPermitted`（0.56） | `Admin.Jail`（同 `Admin.Kick`） |
| `IAdminApi` | `ApiResult<int> JailTime(CallContext ctx, int charId)` | 對象的 `SC_JAILED` val1：剩下的分鐘數，`int.MaxValue` 是沒有期限，0 以下表示不是用 `@jailfor` 關的（`@jailtime`，`atcommand.cpp`）。沒被關回 `Unavailable`，離線回 `NotFound`（0.56） | `Admin.JailTime`（所有人可讀） |

### 0.57 新增的操作

| 介面 | 成員 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IUnitApi` | `ApiResult HatEffect(CallContext ctx, int unitId, int effect, bool enable)` | 開關單位的頭飾特效（`BUILDIN_FUNC(hateffect)`，`script.cpp`）：`unitId` 0 是 `ctx.Subject` 的玩家，其他是單位編號（GID）。已經是同樣狀態就不送；有變就把 `ZC_EQUIPMENT_EFFECT`（`0x0a3b`）送給周圍（`clif_hat_effect_single`，`clif.cpp`），登入還沒進地圖時只記下來，出現時一起送。`effect` 不在 1～266 回 `InvalidArgument`，找不到單位回 `NotFound`（0.57） | `Unit.HatEffect`（`Unit.*`：腳本、GM 10 以上、MCP Control） |
| `IUnitApi` | `ApiResult<bool> HasHatEffect(CallContext ctx, int unitId, int effect)` | 單位有沒有開著這個頭飾特效（`BUILDIN_FUNC(has_hateffect)`，`script.cpp`）。參數檢查同上（0.57） | `Unit.HasHatEffect`（所有人可讀） |

### 0.58 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `ISkillApi` | `ApiResult<bool> SetMounting(CallContext ctx)` | 坐騎用韁繩：騎上或下來（`BUILDIN_FUNC(setmounting)`，`script.cpp`）。已經騎著職業坐騎，或在隱匿類狀態時回 `false` | `Skill.*`（腳本／GM／MCP Control） |

### 0.60 新增的操作

| 介面 | 方法 | 用途 | 權限 |
| --- | --- | --- | --- |
| `IMercenaryApi` | `ApiResult Heal(CallContext ctx, int hp, int sp)` | 補 `ctx.Subject` 的傭兵（`BUILDIN_FUNC(mercenary_heal)`，`script.cpp:20774`）。沒有傭兵回 `NotFound` | `Mercenary.*` |
| `IHomunculusApi` | `ApiResult AddIntimacy(CallContext ctx, int delta)` | 增減生命體親密度，單位是 0～100000（`BUILDIN_FUNC(addhomintimacy)`，`script.cpp:16028`） | `Homunculus.*` |
| `IGuildApi` | `ApiResult GiveExp(CallContext ctx, long exp)` | 以 `ctx.Subject` 的名義給公會經驗值（`BUILDIN_FUNC(guildgetexp)`，`script.cpp:11188`）。沒有公會回 `NotFound` | `Guild.GiveExp`（`ScriptGmOrControl`） |
| `IUnitApi` | `ApiResult<ElementalInfo> GetElemental(CallContext ctx, int charId)` | 線上角色的精靈：資料列編號、單位編號、種類（`BUILDIN_FUNC(geteleminfo)`，`script.cpp:24432`） | `Unit.GetElemental`（所有人可讀） |
| `IUnitApi` | `ApiResult OpenCookingList(CallContext ctx, int trigger)` | 打開料理清單（`BUILDIN_FUNC(cooking)`，`script.cpp:11099`） | `Unit.*` |

---

## B. RoServer.Core/Api 與 IClient

### 1. `RoServer.Core/Api/` 結構（共 49 檔）

- **`GameApiFacade` 與 `*ApiService`（`ro_server/src/RoServer.Core/Api/GameApiFacade.cs`、`ApiServiceBase.cs` 及 38 個 `*ApiService*.cs` 檔）**：
  - 每個群組一個 `internal sealed` 服務類別，例如 `InventoryApiService`（`IInventoryApi`、`IStorageApi`）、`SocialApiService`（`ISocialApi`）、`EconomyApiService`（`IEconomyApi`）、`UnitApiService`（`IUnitApi`，再分 `.Actions`、`.Player`、`.Misc`、`.Gm` 四個 partial 檔）、`ItemUiApiService`（`IItemUiApi`，附魔等視窗各一個 partial 檔）。
  - `GameApiFacade`（`public sealed`，實作 `IGameApi`）只負責建立各服務、把群組屬性指過去、掛上 `world.RaiseEvent = e => Bus.Publish(e)`（`GameApiFacade.cs`）並轉接 `AtCommandRunner` 等少數屬性。
  - 共用的 helper 都在 `ApiServiceBase`：每次呼叫固定先以 `Denied(ctx, "Group.Op")` 檢查 `Permissions.Allowed`，再透過 `OnMap(player, job)`（`ApiServiceBase.cs`）將操作排入該玩家所在地圖的 `MapInstance.Actor` 佇列執行（若已在該地圖執行緒上則直接 inline 執行），最後回傳 `Snapshot` 不可變複本。服務之間互相呼叫一律經過群組屬性（例如 `Inventory.Give`）。
- **`DialogSessions` 與 `IDialogOutput`（`ro_server/src/RoServer.Core/Api/DialogSessions.cs`）**：
  - 管理每個角色最多一個活動中的 `DialogSession`（狀態機：`Running`、`WaitNext`、`WaitMenu`、`WaitNumber`、`WaitText`、`WaitClose`、`Sleeping`、`Closed`）。
  - 透過 `IDialogOutput`將 `Say`、`Menu`、`InputNumber`、`CloseButton`、`Clear`、`Cutin` 等抽象動作委派給 `Core/Api/DialogPackets.cs` 轉成封包送出。
- **`IVariableStore`（`ro_server/src/RoServer.Core/Api/IVariableStore.cs`）**：
  - 因為 `Core` 不得參考 `Scripting`，故由 `Core` 定義 `IVariableStore` 介面，由 `ro_server/src/RoServer.Bootstrap/VariableStoreBridge.cs` 在啟動時橋接至 `Scripting/Runtime/ScriptVariables.cs`。
- **其他 Core 對外 Port 介面**（共 23 個 `public interface` 分散於 `RoServer.Core/`）：包含持久化介面（`IGuildStore`、`IMarketStore`、`IEconomyStore`、`ICastleStore`、`ISocialStore`、`IFameStore`、`IFamilyStore`、`IBarterStore`、`IMarketShopStore`、`IGuildStorageStore`、`IPetStorage`）、腳本橋接介面（`INpcScripts`、`IItemScriptRunner`、`IAchievementScripts`、`IInstanceScripts`、`ICharVariables`）與時鐘／亂數抽象（`IGameClock`、`IRandom`、`IBattleRandom`）。

### 2. `IClient` 客戶端抽象

位置：`ro_server/src/RoServer.Core/IClient.cs`

```csharp
public interface IClient
{
    void Send(IPacket packet);
    void Disconnect();
}
```

設計刻意保持極簡，使 `Core` 領域邏輯只管發送強型別 `IPacket` 與請求斷線，不接觸 Socket 或網路佇列細節。目前有兩個正式實作與測試用途：
1. **`ConnectionClient`**（`ro_server/src/RoServer.Modules.Network/ConnectionClient.cs`）：包裝 `PacketConnection`，透過 TCP 連線實際編碼並寫出封包。
2. **`AutotradeClient`**（`ro_server/src/RoServer.Modules.Network/MapServer.Autotrade.cs`）：用於 `@autotrade` 離線掛賣角色；`Send` 為空實作，`Disconnect` 觸發離線角色清理與登出流程。
3. 單元測試用會記錄封包的假物件，檢查送了什麼。

---

## C. 網路協定 API（`RoServer.Protocol` 與 `RoServer.Modules.Network`）

目標協定版本固定為 **`PACKETVER 20260219`**。

### 1. `RoServer.Protocol` 組成

位置：`ro_server/src/RoServer.Protocol/`

| 檔案 | 來源／職責 |
| --- | --- |
| `Generated/Packets.g.cs` | 由 `tools/datagen/gen_packets.py` 讀取 `protocol/packets.yaml` 自動產生（請勿手改）。包含 **718 個** `public sealed class`（封包與子結構，含雙向編碼 `Encode()` 與解碼 `Decode()`），檔案尾端產生 `PacketTable`（含 `All` 清單與 `Decoders` 字典）。 |
| `PacketIo.cs` | 定義 `IPacket`（`Id`、`Encode()`）、`PacketInfo`、`ProtocolException`、`Pos`（3 bytes `WBUFPOS`）、`Pos2`（6 bytes `WBUFPOS2`），以及底層 little-endian 讀寫器 `PacketWriter` 與 `PacketReader`（含 NUL-padded 文字、網路位元組序 IP、變長封包邊界檢查）。 |
| `PacketJson.cs` | 透過 `PacketTable.Decoders` 將任意原始封包位元組解碼為 `snake_case` JSON（非可印 ASCII 位元組轉 `"hex:..."`），供 `tools/RoServer.Proxy` 與 MCP `packet_stream`/`trace_export` 共用同一追蹤格式。 |
| `PacketLengths.cs` | 載入 `protocol/packet_lengths_20260219.txt`（由 `tools/datagen/gen_packet_lengths.py` 從 rAthena 產生，與 `ro_client` 共用）以切分 TCP 串流；`-1` 表示變長封包（offset 2 為 `u16` 總長度）。`PacketLengths.Load` 會再以 `PacketTable.All` 覆寫，確保 `packets.yaml` 定義優先。 |

### 2. 連線處理與封包派發（`RoServer.Modules.Network/`）

- **連線與拆包（`PacketConnection.cs`）**：
  - `PacketListener` 監聽 TCP 埠並為每條連線建立 `PacketConnection`。
  - `RunAsync` 依 `PacketLengths` 將 TCP 位元組流切出完整封包，逐一觸發 `Trace?.Invoke("c2s", packet)` 並 `await onPacket(packet)`。
  - 外送封包透過 `Channel<byte[]>`（`_outbox`，單一讀取者 `WriteLoop`）依序寫入 Socket，順序不會亂，也不用上鎖。
- **三大伺服器派發入口**：
  1. **LoginServer**（`ro_server/src/RoServer.Modules.Network/Login/LoginServer.cs`）：`switch (id)` 處理 `CaLogin`（`0x0064` 等）、忽略 `0x0204`/`0x0200` 保活，其餘直接斷線。
  2. **CharServer**（`ro_server/src/RoServer.Modules.Network/Char/CharServer.cs`）：未認證前僅接受 `ChEnter` 與 `Ping`，認證後以 `switch (id)` 處理角色清單、選角、創角、刪角預約／確認／取消。
  3. **MapServer**（`ro_server/src/RoServer.Modules.Network/MapServer.cs`）：
     - 每條連線持有 `SemaphoreSlim Gate`（`MapServer.cs`），確保真實連線封包與 MCP `inject_packet`（`MapServer.Inject.cs`）一次處理一個。
     - 進入地圖前僅處理 `CzEnter2`；收到 `CzNotifyActorinit` 後設 `LoadEndPending = true` 並將入場工作排入地圖 Actor，避免進圖瞬間緊接而來的封包被 `!p.OnMap` 誤丟（`MapServer.cs`）。
     - 進圖後由 `MapPacketRouter` 查表找到處理方式。每條路由寫明三件事：進地圖前能不能執行（`RouteGate`）、在地圖佇列還是連線上跑（`OnMapActor`／`OnConnection`）、執行前要過哪些檢查（`JobGuard`）。
     - 路由登記在 `MapServer.Routes.cs`，以及各系統檔案的 `Register`：`ItemUiPackets`、`M5Packets`、`SocialPackets`、`PetPackets`、`MarketPackets`、`CompanionPackets`、`BattlegroundPackets`、`FamePackets`。公會封包的內容在 `Core/Social/GuildRequests.cs`。
     - 同一個封包登記兩次會在建立時丟例外。沒有路由的封包走 fallback，記錄下來。路由表由 `MapPacketRouterTests` 固定住。
     - 所有會改動地圖或角色狀態的處理器皆透過 `Post(p, map => ...)` 投遞至該玩家所在地圖的 `MapInstance.Actor`。

### 3. 如何查詢某封包的處理位置

1. **從封包 ID（hex）找名稱**：在 `protocol/packets.yaml` 搜尋該 hex ID（例如 `0x0436`），取得封包名（如 `CZ_ENTER2`）與 `server` 欄位（`login` / `char` / `map`）及方向。
2. **找 C# 產生類別**：將封包名轉 PascalCase（如 `CZ_ENTER2` → `CzEnter2`），或在 `ro_server/src/RoServer.Protocol/Generated/Packets.g.cs` 搜尋該 hex ID。
3. **找處理器**：在 `ro_server/src/RoServer.Modules.Network/` 搜尋 `<ClassName>.PacketId`，會找到那條路由。少數不在 YAML 的封包（如 `0x0204`）用常數比對，直接搜尋 hex ID。
4. **找發送端（S2C）**：在 `ro_server/src/` 搜尋 `new <ClassName>`。

---

## D. Server MCP API（`RoServer.Modules.Mcp/`）

### 1. 端點、認證與三種 Token 等級

位置：`ro_server/src/RoServer.Modules.Mcp/McpServerHost.cs`

- **協定與端點**：採用官方 `ModelContextProtocol` C# SDK 的 Streamable HTTP（`WithHttpTransport(o => o.Stateless = true)`），映射於路徑 **`/mcp`**（例如 `http://127.0.0.1:<port>/mcp`）。
- **綁定介面**：Kestrel 強制只監聽 `IPAddress.Loopback`（`127.0.0.1`），`ServerConfig.McpPort` 設為 `0` 時由作業系統自動分配可用埠（`ServerConfig.cs`）。
- **資訊檔輸出**：啟動時將 `{"url", "tokens", "pid"}` 寫入 `ServerConfig.McpInfoFile`（預設 `../build/ro_server_mcp.json`，`ServerConfig.cs`）。
- **三種 Token 等級（`McpLevel`）**：啟動時以 `RandomNumberGenerator.GetBytes(16)` 為三個等級各產生一組 32 字元小寫 hex token，透過 HTTP 標頭 `Authorization: Bearer <token>` 傳遞；無效 token 回傳 `401 Unauthorized` 與 `"bad_token"`：
  1. **`observe`**：唯讀觀測（伺服器資訊、玩家／地圖／怪物狀態、事件、封包流、日誌、迴圈延遲、`db_diff`）。
  2. **`control`**：包含 `observe`，外加透過 `GameApi` 執行遊戲控制（傳送、發道具、刷怪、清怪、治療、調等、設技能、一般 GM 指令）。
  3. **`admin`**：包含 `control`，外加高權限與破壞性／測試工具（踢人、強制 GC、匯出封包檔至伺服器磁碟、封包注入、DB／變數快照還原、故障注入、調整 NPC 時鐘、直接改任務進度）。
- **回傳格式**：所有工具統一回傳 JSON：`{"code": ResultCode, "value": ..., "message": ...}`（`McpToolSet.cs`、`McpTools.cs`）。

### 2. 完整工具清單（共 39 個，0.55 加入 `plugin_*` 四個，來自 `McpToolSet.cs` 與 `McpTools.cs`）

| # | 工具名稱 | 最低等級 | 分類 | 用途與權限備註 |
| --- | --- | --- | --- | --- |
| 1 | `server_info` | `observe` | 查詢 | 回傳 API 版本、伺服器時鐘、在線人數、載入地圖與 DB 筆數 |
| 2 | `list_sessions` | `observe` | 查詢 | 列出在線玩家清單（等級、HP/SP、Zeny、座標、存點） |
| 3 | `get_player` | `observe` | 查詢 | 查詢單一在線玩家詳情（素質、點數、死亡狀態、負重、背包） |
| 4 | `get_map` | `observe` | 查詢 | 查詢地圖尺寸、是否已載入、玩家與怪物數 |
| 5 | `get_monsters` | `observe` | 查詢 | 列出指定地圖上存活的怪物（unit ID、mob ID、名稱、座標、HP） |
| 6 | `map_loop` | `observe` / `control` | 查詢 | 回報各地圖 Actor 迴圈耗時統計（p50/p95/p99/max/mean ms）；帶 `reset` 需 **`control`** |
| 7 | `gc_heap` | `observe` / `admin` | 查詢 | 回報 GC heap、working set、gen2 次數；`collect = true` 需 **`admin`** |
| 8 | `event_cursor` | `observe` | 事件 | 取得最新 `GameEvent.Seq`，供 `wait_event` 作為 `after_seq` |
| 9 | `wait_event` | `observe` | 事件 | 等待 `after_seq` 之後首筆符合型別／角色條件的 `GameEvent`（最長 60 秒） |
| 10 | `get_actor` | `observe` | 查詢 | 依 game unit ID 查玩家（同 `get_player`）或怪物／NPC 的 `getunitdata` 欄位 |
| 11 | `packet_stream` | `observe` / `control` | 追蹤 | 串流 login/char/map 連線封包（與 Proxy 追蹤格式一致）；錄製已開啟時 `observe` 可讀，開啟錄製（首次呼叫）或 `stop = true` 需 **`control`** |
| 12 | `log_tail` | `observe` | 日誌 | 讀取 `after_seq` 之後的伺服器 stdout/stderr 行，可依串流與關鍵字過濾 |
| 13 | `trace_mark` | `control` | 追蹤 | 在封包追蹤中寫入具名標記（自動開啟追蹤）並回傳其 `seq` |
| 14 | `trace_export` | `observe` / `admin` | 追蹤 | 匯出指定 `seq` 區間的封包 JSONL（最多 2000 行）；指定伺服器磁碟 `path` 寫檔需 **`admin`**，且路徑必須落在 `ServerConfig.McpTraceDir`（預設 `../build/ro_server_traces`）之內，相對路徑以該資料夾為基準，越界回 `invalid_argument` |
| 15 | `inject_packet` | `admin` | 控制 | 將 hex 格式 C2S 封包注入指定玩家的 map 連線處理（Destructive） |
| 16 | `player_skills` | `observe` / `control` | 控制 | 查詢玩家技能樹（`observe`）；若傳入 `skill` 則先修改技能等級（需 **`control`**） |
| 17 | `gm_command` | 依指令 | 控制 | 以同一解析器執行 `@`/`#` 指令，權限由底層 `GameApi` 依 token 等級判定（如 `@who` 需 `observe`、`@warp` 需 `control`、`@kick` 需 `admin`） |
| 18 | `warp` | `control` | 控制 | 傳送玩家至指定地圖與座標（`0,0` 隨機格） |
| 19 | `give_item` | `control` | 控制 | 依 item ID 或 AegisName 發放道具給玩家 |
| 20 | `spawn_monster` | `control` | 控制 | 一次性刷怪（`x`/`y < 0` 刷在指定玩家旁，`0` 隨機格） |
| 21 | `clear_monsters` | `control` | 控制 | 清除地圖上所有怪物（`drops = true` 給掉落與經驗，否則不給） |
| 22 | `heal` | `control` | 控制 | 對玩家執行 `status_heal`（正值補血魔、負值扣血魔） |
| 23 | `set_level` | `control` | 控制 | 設定玩家 Base／Job 等級（比照 `@blvl`/`@jlvl`） |
| 24 | `kick` | `admin` | 控制 | 斷開指定玩家連線（經 `api.Admin.Kick`，`Permissions.cs` 限 `Admin`） |
| 25 | `db_snapshot` | `admin` + `McpDbTools` | 測試 DB | 將整個資料庫複製為具名快照（名稱限 `a-z, 0-9, _`） |
| 26 | `db_restore` | `admin` + `McpDbTools` | 測試 DB | 以具名快照覆寫資料庫；**若有玩家在線會拒絕執行** |
| 27 | `vars_snapshot` | `admin` + `McpDbTools` | 測試 DB | 在記憶體中快照所有 NPC 變數（`.name`）與 `$@` 變數 |
| 28 | `vars_restore` | `admin` + `McpDbTools` | 測試 DB | 還原具名變數快照 |
| 29 | `db_diff` | `observe` + `McpDbTools` | 測試 DB | 逐表比對具名快照與目前資料庫的差異列 |
| 30 | `fault_inject` | `admin` + `McpDbTools` | 測試 DB | `db_fail`：接下來 N 次交易、倉庫、商店、擺攤、郵件的寫入失敗（`-1` 是直到 `fault_clear`）。`db_kill`：第 N 次寫入後、COMMIT 前讓伺服器當掉 |
| 31 | `quest_progress` | `admin` + `McpDbTools` | 測試 DB | 測試專用：直接設定玩家任務狀態（0/1/2）、狩獵計數與逾時狀態 |
| 32 | `fault_clear` | `admin` + `McpDbTools` | 測試 DB | 清除已注入的故障 |
| 33 | `clock` | `admin` + `McpDbTools` | 測試 DB | 調整 NPC 時鐘偏移分鐘數（影響 `OnClock`/`OnHour`/`OnDay` 與 `gettime`；`0` 重設） |
| 34 | `rand_next` | `admin` + `McpDbTools` | 測試 DB | 測試專用：替一名玩家排好接下來 `rand` 要回傳的值（最多 1000 個，空陣列清除）；`restart` 讓每個呼叫點的輪替從頭開始。只在設了 `RO_SCRIPT_RAND` 時可用，值會限制在呼叫的範圍內（`Scripting/Rathena/ScriptRand.cs`） |
| 35 | `item_option` | `admin` + `McpDbTools` | 測試 DB | 測試專用：在玩家某個裝備位置（`EQI_*`）穿著的物品第 0～4 格放一個隨機選項，走 Game API 的 `ItemUi.SetEquipOption`（同 `setrandomoption`）。rAthena 沒有對應的 GM 指令，NPC 覆蓋走查的 `options` 用它 |
| 36 | `plugin_list` | `observe` | 外掛 | 外掛資料夾和已載入的外掛（資料夾 → `id 版本`）；伺服器沒有載入外掛資料夾時回 `unavailable`（0.55） |
| 37 | `plugin_load` | `admin` | 外掛 | 載入或重新載入 `plugins/<folder>`；新版本有錯時保留舊版本，回傳錯誤清單。`folder` 只能是名稱（0.55） |
| 38 | `plugin_reload` | `admin` | 外掛 | 同 `plugin_load`（0.55） |
| 39 | `plugin_unload` | `admin` | 外掛 | 卸載外掛資料夾，沒載入回 `not_found`；`plugin_kv` 的值留著（0.55） |

### 3. 安全限制

1. **僅限本機連線**：固定綁定 `127.0.0.1`，不對外部網路暴露（`McpServerHost.cs`）。
2. **測試工具開關隔離**：第 25–35 項資料庫與測試工具預設關閉，必須於組態顯式開啟 `ServerConfig.McpDbTools`（`McpTools.cs`）。
3. **封包注入白名單驗證**：`inject_packet` 會比對 `packets.yaml`，僅接受合法的 map server C2S 封包、長度吻合且能成功解碼者（`McpToolSet.cs`）。
4. **磁碟寫入與重度操作限制**：`trace_export` 寫入伺服器本機檔案與 `gc_heap` 觸發壓縮 GC 均強制要求 `admin` token；`trace_export` 的路徑限在 `McpTraceDir` 之內。會改動伺服器狀態的 `map_loop(reset)`、`packet_stream` 開關、`trace_mark` 要求 `control`（`Modules.Mcp/McpTools.cs`）。
5. **資料一致性保護**：`db_restore` 在有任何玩家在線時拒絕執行，避免記憶體狀態與資料庫脫節（`McpToolSet.cs`）。

---

## E. GM 指令（`RoServer.Modules.Gm/`）

### 1. 指令註冊與派發流程

- 內建指令在 `GmCommands`（`sealed partial class`），主要的 `switch (command)` 在 `GmCommands.cs`，內容依主題拆成 `GmCommands.*.cs`。參數格式照 rAthena 的 `sscanf`，由 `Scan.cs` 處理。
- `PluginCommandRouter` 排在前面，先看是不是外掛登記的指令。外掛不能用 rAthena 已有的指令名稱。
- **聊天入口**是 `GmChatDispatcher`，順序照 rAthena 的 `is_atcommand`：
  1. 正在跟 NPC 對話、群組沒有 `command_enable` 時，當成一般聊天。
  2. 被禁言而且連指令也禁時，整行吃掉。
  3. 不是 `@` 或 `#` 開頭就是聊天。
  4. 地圖有 `nocommand` 旗標、群組等級不夠，回 msg 143。
  5. `#指令` 先找指定的角色，找不到回 msg 1389。
  6. 腳本把指令封鎖時（`PCBLOCK_COMMANDS`）回 msg 154。
  7. 腳本用 `bindatcmd` 登記的指令先處理。
  8. rAthena 沒有的指令：群組等級 0 當成聊天，其他回 msg 153。
  9. 照 `groups.yml` 檢查群組能不能用。不能用就當成聊天。
  10. 執行，把回覆逐行送回，成功的寫進 GM 指令記錄。
- **`#` 目標角色指令**（`GmCommands.Sweep.cs`）：`#指令 角色名 參數` 會以那個角色當對象執行。
- **MCP 共用同一套**：`gm_command` 呼叫同一個 `RunAsync`，只是呼叫者換成 `Caller.McpTool(level)`，不看 `groups.yml`。

### 2. 誰能用哪些指令

- **聊天**：看 rAthena 的 `conf/groups.yml`（`Core/Data/PlayerGroupDb.cs`）。每個群組的 `Commands` 是 `@`，`CharCommands` 是 `#`，並可繼承其他群組；`all_commands` 是全部。例如群組 0 是一般玩家，只能用少數指令，99 是全部。要改就在 `data/import/conf/` 覆寫，不要改 rAthena 的檔案。
- 通過 `groups.yml` 之後，呼叫 Game API 時的 GM 等級至少算 10，因為 `Permissions.cs` 的寫入操作多半要求 `GmLevel >= 10`。群組編號比 10 大的，用自己的編號。
- **MCP 和腳本**不經過 `groups.yml`，直接由 `Permissions.cs` 決定。
- `@kick`、`@mute`、`@jail` 另外會擋「對等級比自己高的人使用」。

### 3. 完整指令清單

`GmCommands.cs` 的 `switch` 有 138 組 `case`，加上別名共 212 個名稱。rAthena 有、這裡沒有的指令回 msg 153。

| 分類 | 指令（括號內為別名） |
| --- | --- |
| **移動** | `@warp`（`rura`, `mapmove`）、`@jump`、`@jumpto`（`goto`, `warpto`）、`@go`、`@load`（`return`）、`@save`、`@recall`、`@recallall`、`@guildrecall`、`@partyrecall` |
| **查詢** | `@where`、`@who`（`whois`）、`@who2`、`@who3`、`@whomap`、`@whomap2`、`@whomap3`、`@showmobs`、`@mapinfo`、`@commands`、`@charcommands` |
| **管理** | `@kick`、`@hide`、`@mute`、`@unmute`、`@mutearea`（`stfu`）、`@jail`、`@unjail`（`discharge`）、`@jailfor`、`@jailtime`、`@macrochecker`、`@addperm`、`@rmvperm`、`@refresh`、`@refreshall` |
| **倉庫與買賣** | `@storage`、`@gstorage`、`@autotrade`（`at`）、`@cart`、`@trade` |
| **生命與等級** | `@heal`、`@healap`、`@alive`、`@raise`、`@raisemap`、`@kill`（`die`）、`@baselevelup`（`baselevel`, `baselvl`, `baselvup`, `baselvlup`, `blevel`, `blvl`, `lvup`）、`@joblevelup`（`jlevel`, `jlvl`, `joblevel`, `joblvl`, `joblvlup`, `joblvup`） |
| **素質與外觀** | `@stat_all`（`allstat`, `allstats`, `statall`, `statsall`）、`@trait_all`（`alltrait`, `alltraits`, `traitall`, `traitsall`）、`@str`、`@agi`、`@vit`、`@int`、`@dex`、`@luk`、`@pow`、`@sta`、`@wis`、`@spl`、`@con`、`@crt`、`@option`、`@changedress`（`nocosplay`）、`@mount_peco`（`mount`, `mountpeco`）、`@mount2`、`@disguise`、`@undisguise`、`@disguiseall`、`@undisguiseall`、`@disguiseguild`、`@undisguiseguild` |
| **職業與技能** | `@jobchange`（`job`）、`@skillpoint`（`skpoint`）、`@allskill`（`allskills`, `skillall`, `skillsall`）、`@resetskill`（`skreset`）、`@questskill`、`@resetcooltime`、`@useskill`、`@spiritball`、`@soulball`、`@clonestat`（`stclone`） |
| **道具與金錢** | `@item`、`@item2`、`@itembound`、`@itembound2`、`@delitem`、`@itemreset`（`clearinventory`）、`@zeny`、`@enchantgradeui`、`@refineui`、`@stylist`、`@autoloot`、`@autolootitem`（`alootid`）、`@autoloottype`（`aloottype`） |
| **怪物與分身** | `@monster`（`spawn`）、`@monstersmall`、`@monsterbig`、`@clone`、`@slaveclone`、`@evilclone`、`@killmonster`、`@killmonster2` |
| **寵物與生命體** | `@makeegg`、`@hatch`、`@petfriendly`、`@pethungry`、`@makehomun`、`@homlevel`、`@homevolution`、`@homfriendly`、`@homhungry` |
| **PvP、攻城、決鬥** | `@agitstart`、`@agitstart2`、`@agitstart3`、`@agitend`、`@agitend2`、`@agitend3`、`@pvpon`、`@pvpoff`、`@gvgon`（`gpvpon`）、`@gvgoff`（`gpvpoff`）、`@killable`、`@duel`、`@invite`、`@leave`、`@accept`、`@reject` |
| **NPC 與伺服器設定** | `@reloadnpcfile`、`@loadnpc`、`@unloadnpcfile`、`@npcmove`、`@shownpc`、`@hidenpc`、`@set`、`@setbattleflag`、`@mapflag`、`@exprate`、`@droprate`、`@reloadbarterdb` |
| **任務與拳聖** | `@setquest`、`@erasequest`、`@completequest`、`@checkquest`、`@feelreset`、`@hatereset` |
| **隊伍、公會、家庭、名聲** | `@party`、`@guild`、`@breakguild`、`@changegm`、`@guildlevelup`（`guildlvl`, `guildlvlup`, `guildlvup`）、`@noask`、`@marry`、`@divorce`、`@adopt`、`@addfame`（`famepoint`, `famepoints`） |
| **外掛（只有 ro_server 有）** | `@plugins`、`@loadplugin`、`@reloadplugin`、`@unloadplugin` |

用法和參數見 [104 GM 測試手冊](../../1-guide/104-gm-commands.md)。

---

## F. 內部事件與回呼

### 1. Game API 事件匯流排（`IGameEvents` / `EventBus`）

- **介面與實作**：`ro_server/src/RoServer.GameApi/Events.cs` 與 `ro_server/src/RoServer.Core/Api/EventBus.cs`。
- **派發保證**：
  - 由產生事件的地圖佇列同步呼叫 `EventBus.Publish(e)`，依序遞增 `GameEvent.Seq`（`Interlocked.Increment`）。
  - 複製當前訂閱者快照後依序呼叫；單一訂閱者拋出例外不會中斷後續訂閱者，錯誤會轉交給 `EventBus.SubscriberFailed`（`EventBus.cs`）。
- **事件型別（共 13 個 `GameEvent` 子類，`Events.cs`）**：
  - 玩家生命週期與戰鬥：`PlayerLogin`、`PlayerLogout`、`PlayerMapLoaded`、`PlayerDied`、`PlayerKilledPlayer`、`PlayerKilledMonster`、`PlayerBaseLevelUp`、`PlayerJobLevelUp`、`PlayerIdentifiedItem`。
  - 怪物與腳本連動：`MonsterEventDied`、`UnitWalkDone`、`PlayerNpcEvent`、`BattlegroundQueueStarted`。
  - 前 10 個型別（至 `MonsterEventDied`）在 `GameEvent` 上標註了 `[JsonDerivedType]`（`Events.cs`），後 3 個（`UnitWalkDone`、`PlayerNpcEvent`、`BattlegroundQueueStarted`）沒有。後 3 個只在伺服器內部用來觸發 NPC 標籤，MCP 的 `wait_event` 不處理。

### 2. 內部回呼與 C# `event`

| 位置 | 成員 | 用途 |
| --- | --- | --- |
| `RoServer.Core/World/GameWorld.cs`、`MapInstance.cs` | `Action<GameEvent> RaiseEvent` | 由 `GameApiFacade` 建構式掛接至 `Bus.Publish`，讓領域層免直接依賴 `EventBus` |
| `RoServer.Core/World/GameWorld.cs` | `Action<Action>? AfterNpcEvents` | 排程於 NPC 事件處理完成後的延後回呼 |
| `RoServer.Core/World/GameWorld.cs` | `Action<Player, MapInstance, Action>? SaveThen` | 由 `Modules.Network` 掛接，存檔完再接著執行 |
| `RoServer.Core/Api/UnitApiService.Misc.cs`（`GameApiFacade.AtCommandRunner` 轉接） | `Func<Caller, int, string, Task<bool>>? AtCommandRunner` | 讓腳本 `atcommand` 指令呼叫 `GmCommands` |
| `RoServer.Core/Instances/InstanceManager.cs` | `event Action<string, string>? MapFlagsCopied`、`event Action<string>? MapRemoved` | 副本建立複製地圖旗標與副本移除時的同步通知 |
| `RoServer.Modules.Network/PacketConnection.cs` | `Action<string, byte[]>? Trace` | 每筆收發封包回報給 `RoServer.Protocol/PacketTrace.cs` 的環形緩衝區 |

---

## 相關文件

- [系統架構](222-architecture.md)
- [腳本系統設計](224-script-design.md)
- [擴充指南](225-how-to-extend.md)
- [與 rAthena 差異對照](../../4-status/42-coverage/426-rathena-diff.md)
- [內容製作指南](../23-story/233-content-pipeline.md)
