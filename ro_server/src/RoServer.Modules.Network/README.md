# RoServer.Modules.Network

網路層：login、char、map 三個連接埠，把 TCP 位元組流切成封包，在三個服務之間交接身分，並把 map 封包依路由表交給遊戲規則。遊戲狀態的變更都排進玩家所在地圖的佇列，本專案不直接改。

## 內容

- `Login/`、`Char/` — 登入伺服器、選角伺服器。
- 連線：`ServerNetwork.cs`（實作 `IServerNetwork`，建立三個服務並一起開連接埠）、`PacketConnection.cs`（`PacketListener` 和單條連線：照長度表切封包、送出佇列、1 MiB 上限（倉庫清單用 `SendBulk` 整份送，可以超過）與寫入逾時）、`ConnectionClient.cs`（`Core` 的 `IClient` 的 socket 實作）。
- 身分交接：`AuthRegistry.cs`（login → char → map 的一次性票證，30 秒有效）、`LoginRequests.cs`（map 端要求封鎖、停權帳號的處理）。
- map server：`MapServer.cs`（進場 `OnEnter`、地圖就緒、離場存檔 `LeaveAsync`），以及 `MapServer.Routes.cs`（多數封包的路由）、`.Autotrade.cs`、`.GmPackets.cs`、`.MacroPackets.cs`、`.Inject.cs`（MCP 的 `inject_packet`）。
- 路由：`MapPacketRouter.cs`。每條路由寫明能否在進地圖前執行（`RouteGate`）、在地圖佇列（`OnMapActor`）還是連線上（`OnConnection`）執行，以及執行前的檢查（`JobGuard`）。
- 各系統的封包：`SocialPackets.cs`、`MarketPackets.cs`、`PetPackets.cs`、`CompanionPackets.cs`、`ItemUiPackets*.cs`、`M5Packets.cs`、`FamePackets.cs`、`BattlegroundPackets.cs`，各自用 `Register` 把路由加進路由表。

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
