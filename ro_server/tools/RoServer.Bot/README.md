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

常用選項（完整清單看 109 §5）：

| 選項 | 作用 | 預設 |
| --- | --- | --- |
| `--host`、`--port`、`--char-port`、`--map-port` | 目標伺服器。後兩個留 0 就用伺服器回答的連接埠 | `--port 7900` |
| `--bots`、`--prefix`、`--first`、`--password` | 幾個機器人，帳號是前綴加編號 | 50 個，前綴 `bot`，從 1 開始 |
| `--ramp-ms`、`--duration`、`--action-ms` | 每個登入隔多久、玩幾秒、兩個動作隔多久 | 50、60、1000 |
| `--warp`、`--no-warp`、`--no-gm` | 進場後傳送到哪張地圖；不傳送；完全不用 GM 指令 | `prt_fild08` |
| `--chaos-seconds`、`--disconnect-pct`、`--warpkill-pct`、`--storms`、`--settle-seconds` | 混亂階段：隨機斷線、傳送途中斷線、全部同時斷線再重連，以及重連的等待上限 | `--chaos-seconds 0`，不做 |
| `--hold-seconds` | 有做混亂測試時，在玩完和混亂後各多停幾秒，給外部腳本讀記憶體 | 0 |
| `--bg-queue`、`--bg-setup` | 讓機器人報名這個戰場；報名前先下的 GM 指令 | 無 |
| `--mcp-info`、`--sample-seconds` | 從哪個 MCP 資訊檔讀伺服器的數字、多久讀一次 | `build/ro_server_mcp.json`、5 |
| `--json` | 把報告另存成 JSON | 不存 |

每個機器人都進得去、結束時還在線上，而且混亂後都回得來，結束碼才是 0，其他情況是 1。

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
