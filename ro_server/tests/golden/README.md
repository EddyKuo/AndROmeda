# ro_server/tests/golden

從 rAthena 錄下的真實封包記錄（golden trace），用來證明封包定義和長度表跟真的伺服器相符。PRD 規定這裡的檔案要小於 1 MB。

## 內容

- `rathena-login-tester.jsonl` — 測試帳號登入、列角色、選角、進普隆德拉。較舊的格式，每行只有 `hex`，沒有解碼欄位。
- `rathena-proxy-skilltest3.jsonl` — 用 `ro_proxy` 錄的一次連線，格式跟 `ro_proxy` 現在寫出的一樣。

每行一個封包：時間、連線編號、`server`（login／char／map）、方向（`c2s`／`s2c`）、封包編號、長度、`hex`。

## 誰在用

- `RoServer.Protocol.Tests` 的 `GoldenTraceTests`：讀這裡全部的 `*.jsonl`，`protocol/packets.yaml` 定義過的封包都要能解碼再編回相同的位元組。
- `RoServer.Proxy.Tests` 的 `ProxyTests`：用 `ro_proxy` 的 `TraceCheck` 讀這兩份記錄，檢查長度和解碼，也用登入那份檢查位址改寫。

## 怎麼修改

- 用 `ro_proxy` 對 rAthena 錄新的記錄，見 [109 §7](../../../docs/1-guide/109-server-command-line-reference.md)。記錄裡有登入封包，只能用測試帳號錄。
- 錄好先用 `ro_proxy check 檔案` 確認每個封包的長度和解碼都對。
- 放進這裡的檔案會被 `GoldenTraceTests` 自動讀到。

## 相關文件

- [259 伺服器測試工具設計](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)：`ro_proxy` 的記錄格式
- [222 系統架構 §8.2](../../../docs/2-dev/22-server/222-architecture.md)
