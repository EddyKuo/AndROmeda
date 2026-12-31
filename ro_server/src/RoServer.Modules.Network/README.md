# RoServer.Modules.Network

網路層：login、char、map 三個連接埠，把 TCP 位元組流切成封包，在三個服務之間交接身分，並把 map 封包依路由表交給遊戲規則。遊戲狀態的變更都排進玩家所在地圖的佇列，本專案不直接改。

## 內容

- `Login/`、`Char/` — 登入伺服器、選角伺服器。

### 連線與身分交接

| 檔案 | 實作的功能 |
| --- | --- |
| `ServerNetwork.cs` | 實作 `IServerNetwork`，建立 login、char、map 三個服務並一起開連接埠 |
| `PacketConnection.cs` | `PacketListener` 和單條連線：照長度表切封包、送出佇列、1 MiB 上限（倉庫清單用 `SendBulk` 整份送，可以超過）與寫入逾時 |
| `SlowHandler.cs` | 一個封包的處理一直沒有結束時，在 log 記下是哪一種封包。以前這種連線只會安靜地停住 |
| `ConnectionClient.cs` | `Core` 的 `IClient` 的 socket 實作：送封包與斷線 |
| `AuthRegistry.cs` | login → char → map 的一次性票證，30 秒有效 |
| `LoginRequests.cs` | map 端要求封鎖、停權帳號的處理 |
| `RunningTasks.cs` | 記住背景中的工作（角色離開、背景存檔、封鎖要求），關機時等它們結束 |
| `RoServer.Modules.Network.csproj` | 專案檔：引用 `RoServer.Bootstrap`、`RoServer.Core`、`RoServer.GameApi`、`RoServer.Protocol` |

### map server

| 檔案 | 實作的功能 |
| --- | --- |
| `MapServer.cs` | 進場 `OnEnter`、地圖就緒、走路、說話、密語、離場存檔 `LeaveAsync` |
| `MapPacketRouter.cs` | 路由表。每條路由寫明能否在進地圖前執行（`RouteGate`）、在地圖佇列（`OnMapActor`）還是連線上（`OnConnection`）執行，以及執行前的檢查（`JobGuard`） |
| `MapServer.Routes.cs` | 不屬於下表各系統的封包：移動、攻擊、坐下、表情、技能、道具使用與裝備、丟撿道具、素質與技能加點、快捷列、NPC 對話、商店、以物易物、倉庫、交易、傳點選單、製作清單、公會、副本、任務，以及重新選角 |
| `MapServer.Autotrade.cs` | 開機時恢復離線擺攤的角色 |
| `MapServer.GmPackets.cs` | client 的 GM 封包（`/item`、`/monster`、`/kill` 這類） |
| `MapServer.MacroPackets.cs` | 反外掛圖形驗證：GM 出題、上傳圖片、玩家回答 |
| `MapServer.Inject.cs` | MCP 的 `inject_packet`，把一個封包當成 client 送來的處理 |

### 各系統的封包（各自用 `Register` 加進路由表）

| 檔案 | 實作的功能 |
| --- | --- |
| `SocialPackets.cs` | 隊伍、好友、聊天室 |
| `MarketPackets.cs` | 手推車、擺攤、收購商店、商店搜尋、RODEX 信件、精煉視窗 |
| `PetPackets.cs` | 寵物的捕捉、孵蛋、指令、改名與進化，以及 client 設定的勾選項 |
| `CompanionPackets.cs` | 生命體與傭兵的移動、攻擊、改名與指令 |
| `ItemUiPackets.cs` | 道具視窗封包的共同登記點 |
| `ItemUiPackets.Enchant.cs` | 附魔與裝備品階 |
| `ItemUiPackets.Reform.cs` | 裝備改造 |
| `ItemUiPackets.Laphine.cs` | 拉芬合成與升級 |
| `ItemUiPackets.Roulette.cs` | 輪盤 |
| `ItemUiPackets.Stylist.cs` | 造型師 |
| `ItemUiPackets.Merge.cs` | 合併道具 |
| `ItemUiPackets.InventoryExpansion.cs` | 背包擴充 |
| `M5Packets.cs` | 商城、銀行、成就獎勵與稱號、氏族頻道、收養 |
| `FamePackets.cs` | 名聲排行榜，以及用角色編號查名字 |
| `BattlegroundPackets.cs` | 戰場報名與進場確認 |

## 從哪裡開始看

`PacketConnection.cs` → `Login/LoginServer.cs` → `Char/CharServer.cs` → `MapServer.cs` → `MapPacketRouter.cs` → `MapServer.Routes.cs`。

## 怎麼修改

新增一個 client 送來的 map 封包（細節見 225 §1）：

1. 在 `protocol/packets.yaml` 定義封包，執行 `python tools/datagen/gen_packets.py` 重新產生 `RoServer.Protocol/Generated/Packets.g.cs`。
2. 登記路由：屬於某個系統就加在該系統檔的 `Register`，其他加在 `MapServer.Routes.cs`。會動到地圖的用 `OnMapActor` 並選好 `JobGuard`；只跟連線有關的用 `OnConnection`。同一個封包登記兩次會在啟動時丟例外。
3. 處理內容寫在 `RoServer.Core`，送出封包用 `player.Send(...)` 或 `map.SendArea(...)`。
4. 更新 `ro_server/tests/RoServer.Integration.Tests/MapPacketRouterTests.cs`，它固定了整張路由表。

login、char 封包在 `Login/`、`Char/` 的 `switch (id)` 加 `case`。

```bash
python3 tools/datagen/gen_packets.py --check
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~MapPacketRouterTests|FullyQualifiedName~M1Tests|FullyQualifiedName~AuthRegistryTests|FullyQualifiedName~PacketConnection"
```

整合測試需要 Docker。

## 相關文件

- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§4 網路層
- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：C. 網路協定 API、如何查詢某封包的處理位置
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§1 新增一個封包處理
- [226 ro_server 自己的封包](../../../docs/2-dev/22-server/226-custom-packets.md)
