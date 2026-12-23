# ro_server/tools/RoServer.Proxy

`ro_proxy`：夾在任何 client 和伺服器中間，原樣轉送封包，同時把每個封包解碼成一行 JSON。記錄的是伺服器真正送出的內容（改寫位址以前）。

## 內容

- `Program.cs` — 開三個連接埠（login 和接下來兩個），每條連線兩個方向各一個轉送迴圈；`run`、`check`、`decode` 三個子指令。
- `AddressRewriter.cs` — 改寫 `AC_ACCEPT_LOGIN`（`0x0ac4`）和 `HC_NOTIFY_ZONESVR`（`0x0ac5`）裡下一站的 IP 和連接埠，讓 client 繼續經過 proxy。
- `TraceFormat.cs` — 一個封包變成一行 JSON：時間、連線、服務、方向、編號、名稱、長度、解碼欄位、`hex`。
- `TraceCheck.cs` — 讀回記錄，檢查長度和解碼。
- `RoServer.Proxy.csproj`、`ro_proxy.ico` — 專案檔和程式圖示，組件名稱是 `ro_proxy`。

## 怎麼用

```powershell
$proxy = 'build/ro_server/bin/RoServer.Proxy/Release/net10.0/ro_proxy.exe'
& $proxy --login 7900 --char 7121 --map 7122 --out build/trace.jsonl   # 錄 ro_server；client 連 7000
& $proxy check build/trace.jsonl
```

| 子指令 | 輸入 | 輸出 |
| --- | --- | --- |
| `run`（可省略） | `--listen-login`（預設 7000，連同後面兩個共三個連接埠）、`--target`（預設 `127.0.0.1`）、`--login`、`--char`、`--map` | `--out` 指定的 JSONL，預設 `trace.jsonl` |
| `check <記錄>` | 錄好的 JSONL | 長度或解碼有問題就列出來，結束碼 1 |
| `decode <輸入> <輸出>` | 舊的 JSONL | 用現在的封包定義重新解碼的 JSONL |

不認得的子指令結束碼是 2。

不加連接埠時預設對著 Docker 的 rAthena（6900、6121、5121）。`--out` 的檔案已經存在會被蓋掉。記錄裡有登入封包，只能用測試帳號錄，也不要貼出去。

## 怎麼修改

- `fields` 只有 `protocol/packets.yaml` 定義過的封包才有，`hex` 永遠都有。補了封包定義以後，用 `decode` 重新解舊記錄就好。
- 測試在 `tests/RoServer.Proxy.Tests/ProxyTests.cs`，用 `tests/golden/` 的記錄：

```powershell
dotnet test ro_server/tests/RoServer.Proxy.Tests
```

## 相關文件

- [109 §7 ro_proxy](../../../docs/1-guide/109-server-command-line-reference.md)：全部選項和結束碼
- [259 伺服器測試工具設計 §4.2](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
