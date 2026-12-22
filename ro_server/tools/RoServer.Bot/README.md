# ro_server/tools/RoServer.Bot

`ro_bot`：很多個沒有畫面的 client 同時登入一台伺服器、玩、斷線、重連，最後報告有多少人進得去、伺服器地圖迴圈的 p95，以及機器人量到的封包往返時間。

## 內容

- `Program.cs` — 控制各階段（進場、遊玩、混亂、收拾、報告）並印報告。
- `Bot.cs` — 一個機器人：登入、帳號沒有角色就建一個初心者、遊玩、斷線重連。
- `Connection.cs` — 一條連線。
- `Latency.cs` — 往返時間和各種計數。
- `ServerMetrics.cs` — 透過 server MCP 讀伺服器的地圖迴圈時間、記憶體、連線數。
- `RoServer.Bot.csproj`、`ro_bot.ico` — 專案檔和程式圖示，組件名稱是 `ro_bot`。開了 server GC。

## 怎麼用

帳號要先建好，例如 200 個、群組 99、密碼雜湊迭代 10000 次：

```powershell
$srv = 'build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe'
& $srv --add-accounts bot 200 secret 99 10000
& 'build/ro_server/bin/RoServer.Bot/Release/net10.0/ro_bot.exe' --port 7900 --bots 50
```

用數字門檻判斷有沒有退步的是 `tools/gate/g6_load.py`（閘門 `G6`），它會自己開一台 ro_server、建帳號、跑 `ro_bot`。

## 怎麼修改

- 遊玩時的動作比例、混亂的種類和時間點寫在 `Program.cs`、`Bot.cs`，改了要同步 [259 §4.4](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)。
- 測試是 `tests/RoServer.Integration.Tests/BotTests.cs`，對測試伺服器跑幾個機器人（需要 Docker）：

```powershell
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~BotTests"
```

## 相關文件

- [109 §5 ro_bot](../../../docs/1-guide/109-server-command-line-reference.md)：全部選項、結束碼和報告
- [259 伺服器測試工具設計 §4.4](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
