# ro_server/tests/RoServer.Integration.Tests

整條路的測試：真的 `GameServer` 開在隨機的空閒連接埠，用 Testcontainers 開 `postgres:17-alpine` 容器當資料庫，測試 client 走真的 socket 登入、操作、存檔。需要 Docker。

## 內容

約 100 個 `.cs` 檔：

- 環境：
  - `ServerFixture.cs` — 一個 collection 一台 ro_server，各有自己的 PostgreSQL 容器和 GameData。定義 `ServerCollection`、`ServerCollection2`～`ServerCollection8` 和 `PluginServerCollection`。
  - `TestClient.cs` — 腳本化的測試 client，跟 `ro_client` 說同樣的封包。
  - `DbDiffScope.cs` — 比對資料庫變化時，只看測試自己用到的帳號和角色。
  - `TestWait.cs` — 等其他執行緒完成，不用固定的 sleep。
- 連線與伺服器生命週期：`M1Tests`（登入三段）、`AuthRegistryTests`、`PacketConnection*Tests`、`LoginOrderWireTests`、`ServerLifecycleTests`、`ServerStopTests`、`HostLifetimeTests`、`ServerConfigTests`。
- 存檔：`PersistenceTests`、`SaveRaceTests`、`ScDataRelogTests`、`Wave*PersistenceTests`。
- 遊戲功能走封包：`*WireTests`（技能、公會、市場、對話等）、`CombatTests`、`EconomyTests`、`SocialTests`、`NpcTests`、`WarperNpcTests`。
- GM 指令：`Gm*Tests`。
- 外掛和模組：`PluginPlatformTests`、`PluginAdminTests`、`ModuleLoaderTests`。
- server MCP：`McpTests`、`McpTraceTests`。
- 負載機器人：`BotTests`（`tools/RoServer.Bot` 對測試伺服器）。

## 從哪裡開始看

`ServerFixture.cs` 和 `TestClient.cs`，再看 `M1Tests.cs` 這種短的流程測試。

## 怎麼修改

新測試類別要選一個 collection：

1. 一般情況：寫 `[Collection(ServerCollectionN.Name)]`，建構子收 `ServerFixture f`，放進目前最輕的那個 collection。
2. 會改到整個行程共用的東西（外掛技能 Hook、靜態欄位、環境變數）：放 `PluginServerCollection`，建構子收 `PluginServerFixture f`。這個 collection 等其他都跑完才單獨跑。
3. 不需要伺服器的類別不用掛 collection。

同一個 collection 的類別共用一台伺服器，測試不能依賴其他類別留下的狀態。

```powershell
dotnet test ro_server/tests/RoServer.Integration.Tests
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~DialogWireTests"
```

一次會開九台 ro_server，各自載一份 GameData，記憶體約要 5～6 GB。閘門 `G3` 跑的就是這個專案。

## 相關文件

- 43 測試說明（未公開）：collection 的分法、執行時間和記憶體
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：每種修改對應的整合測試
- [222 系統架構 §8](../../../docs/2-dev/22-server/222-architecture.md)
