# 221 Server 開發指南

這份寫給要改 `ro_server` 的人。`ro_server` 是用 C#（.NET 10）寫的 RO 伺服器，login、char、map 在同一個程式裡，資料存 PostgreSQL。怎麼安裝、建帳號、啟動見 [102 ro_server 使用說明](../../1-guide/102-ro-server-quickstart.md)，所有參數和設定見 [109](../../1-guide/109-server-command-line-reference.md)。想知道為什麼這樣設計、從零怎麼做，看 [258](../25-programs/258-ro-server-design.md)。

## 1. 組成

```mermaid
flowchart TB
    Client["ro_client"] <-->|"7900／7121／7122"| Net["Modules.Network<br/>連線、封包處理"]
    Net --> Core["Core<br/>地圖、戰鬥、技能、物品、任務"]
    Core <--> Api["GameApi<br/>對外的操作介面"]
    Script["Scripting<br/>rAthena NPC 腳本"] --> Api
    Content["Content、plugins<br/>自己寫的 C# 內容"] --> Api
    Mcp["Modules.Mcp<br/>測試與管理工具"] --> Api
    Core --> Db["Modules.Persistence<br/>PostgreSQL"]
    Data["rAthena db、npc<br/>＋ data/import"] --> Core
```

| 位置（`ro_server/` 底下） | 內容 |
| --- | --- |
| `src/RoServer.Core` | 遊戲規則：能力值、戰鬥、技能、狀態、物品、公會、任務、副本 |
| `src/RoServer.GameApi` | 腳本和自訂內容能用的操作。只有介面和資料型別 |
| `src/RoServer.Scripting` | 解析並執行 rAthena 的 NPC 腳本，也負責 C# 內容的載入和熱重載 |
| `src/RoServer.Content` | 用 C# 寫的 NPC 和劇情 |
| `src/RoServer.Npcs` | 把腳本裡的 NPC、傳點、商店放進遊戲世界 |
| `src/RoServer.Protocol` | 封包編解碼，由 `protocol/packets.yaml` 產生 |
| `src/RoServer.Modules.Network` | 三個連接埠與封包處理 |
| `src/RoServer.Modules.Persistence` | 資料庫存取 |
| `src/RoServer.Modules.Gm`、`Modules.Mcp` | GM 指令、管理用的 MCP |
| `src/RoServer.Host`、`Bootstrap` | 執行檔入口、設定、組裝 |
| `data/import/` | 自己的物品、魔物、任務、NPC 資料 |
| `db/migrations/` | 資料庫結構，依編號執行 |
| `tests/`、`tools/` | 測試、負載機器人、比對工具、閘門腳本，見 [259](../25-programs/259-server-test-tools-design.md) |

分層規則有測試把關（`RoServer.Architecture.Tests`）：`Content` 只能引用 `GameApi`，`Core` 不能引用網路層。詳細架構見 [系統架構](222-architecture.md)，新增專案時，引用關係要登記在 `tests/RoServer.Architecture.Tests` 的白名單，否則測試不會過。

遊戲資料和 NPC 腳本從 `upstream/rathena` 唯讀讀取（經 `ro_server/rathena` 連結）。**不要改 `upstream/`，也不要把它的檔案複製進 `ro_server/`**。要改一筆資料，就在 `data/import/` 用同一個 Id 覆寫。

## 2. 兩個一定要知道的規則

**改地圖上的東西要排隊。** 每張地圖有一個佇列（`MapActor`），同一張圖的事情依序執行。網路執行緒收到封包後，用 `map.Actor.Post(...)` 排進去才能動玩家或魔物。封包處理寫成 `MapPacketRouter` 的 `OnMapActor` 路由就會自動排隊。直接改會丟例外。

**地圖佇列裡不能等。** 查資料庫、等另一張地圖都不能在裡面做，會卡住整張圖。唯一的例外是交易、倉庫、買賣這類經濟動作：`EconomyCommit` 會當場寫資料庫，寫完才往下走，避免道具變多或變少。

## 3. 建置與測試

```powershell
dotnet build ro_server/RoServer.slnx -c Release
dotnet test ro_server/RoServer.slnx -c Debug                          # 全部
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~技能類別名"
pwsh ro_server/tools/gate/gate.ps1 -Quick                             # 送出前的快速檢查
```

- 編譯警告會當成錯誤。
- 一共約 3,000 個測試方法，帶參數的方法會跑好幾次，所以畫面上的數字更大。
- 整合測試會用 Docker 開暫時的 PostgreSQL，要先啟動 Docker Desktop。它會同時開好幾台 server，每一台都載入完整的遊戲資料，記憶體不夠時先只跑需要的類別。
- 正在執行的 `ro_server.exe` 會鎖住 Release 的檔案，先按 Ctrl+C 關掉再建置。測試用 Debug，不受影響。

| 測試專案 | 測什麼 |
| --- | --- |
| `Core.Tests` | 數值、技能、狀態等規則 |
| `Scripting.Tests` | 腳本語法、指令、熱重載 |
| `GameApi.Tests` | 操作介面、權限 |
| `Protocol.Tests` | 封包位元組 |
| `Integration.Tests` | 真的連線、登入、走路、對話 |
| `Proxy.Tests` | `ro_proxy` 的切封包、位址改寫、記錄格式 |
| `Architecture.Tests` | 專案之間的引用規則 |
| `SamplePlugin` | 給測試載入的範例外掛，本身沒有測試 |

## 4. 常見修改

| 要做的事 | 看哪裡 |
| --- | --- |
| 新 NPC、新劇情 | [231 新增劇情](../23-story/231-adding-story-quests.md) |
| 新封包 | [201 共同開發](../201-client-server-co-development.md) §2、[擴充手冊](225-how-to-extend.md) §1 |
| 補一個 rAthena 腳本指令 | [擴充手冊](225-how-to-extend.md) §2 |
| 加一個 Game API 操作 | 擴充手冊 §3。`ApiVersion.Minor` 要加一，並更新介面快照 |
| 外掛（獨立 DLL） | 擴充手冊 §4A |
| GM 指令 | 擴充手冊 §5 |
| 技能、狀態、物品加成 | 擴充手冊 §6 |
| 資料庫欄位 | 擴充手冊 §7。加新的遷移檔，不改舊的 |
| 新物品、新魔物 | [內容製作指南](../23-story/233-content-pipeline.md) §4、§5 |

遊戲規則的基準是 rAthena Renewal。行為有疑問時查 `upstream/rathena` 的原始碼，在註解寫檔名和行號。刻意不一樣的地方要記在 [差異清單](../../4-status/42-coverage/426-rathena-diff.md)，並寫原因。

## 5. 查問題

| 工具 | 用途 |
| --- | --- |
| `ro_client --trace` | 看 client 收送的封包 |
| `ro_server --mcp` | 打開管理工具：查玩家、下 GM 指令、追封包 |
| `ro_server --script-check` | 檢查所有 NPC 腳本能不能載入，不用資料庫 |
| `ro_proxy` | 夾在中間錄下封包 |
| `ro_diff` | 同樣的操作對 rAthena 和 ro_server 各做一次，比較回應 |
| `ro_bot` | 大量機器人連線，測負載 |

參數見 [109](../../1-guide/109-server-command-line-reference.md)。

## 6. 參考的專案

| 專案 | 查什麼 |
| --- | --- |
| [rAthena](https://github.com/rathena/rathena) | 遊戲規則、封包、遊戲資料、NPC 腳本 |
| [Hercules](https://github.com/HerculesWS/Hercules) | 封包結構、另一種實作方式 |
| [OpenKore](https://github.com/OpenKore/openkore) | 從 client 那一側看封包流程 |

第三方授權與聲明見 [THIRD_PARTY_NOTICES.md](../../../THIRD_PARTY_NOTICES.md)。

## 7. 隔一段時間再回來

1. 看 [技能涵蓋](../../4-status/42-coverage/423-server-skills-coverage.md)。
2. 更新 `upstream/rathena` 前先讀 [上游版本](../../5-research/501-repos.md)。換版本會影響封包長度表、資料和一部分測試的預期值，要當成獨立的工作做。
3. 跑一次 `dotnet test`，全部通過再開始改。

[回操作手冊](../../1-guide/README.md)
