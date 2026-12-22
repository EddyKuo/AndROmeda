# ro_server/tools

證明 ro_server 行為正確用的測試工具：三支命令列程式、它們共用的函式庫、閘門腳本，以及一支把 rAthena 角色搬到 ro_server 的腳本。這些工具只引用 `RoServer.Protocol` 和 `RoServer.Tooling`，不引用伺服器的任何專案。

## 內容

- `RoServer.Proxy/` — `ro_proxy`：夾在 client 和伺服器中間轉送封包，同時錄成 JSONL。
- `RoServer.Diff/` — `ro_diff`：沒有畫面的 client，照劇本操作；也放兩邊比對用的 Python 腳本 `diff_run.py`、`conformance.py`、`side_by_side.py`。
- `RoServer.Bot/` — `ro_bot`：大量機器人同時上線，量反應時間、製造斷線。
- `RoServer.Tooling/` — 三支共用的命令列解析、切封包、MCP 用戶端。
- `gate/` — `gate.ps1` 和各道閘門的 Python 腳本、基準值。
- `copy_rathena_char.py` — 把本機 rAthena 一個帳號的角色、背包、倉庫、技能、任務等複製到 ro_server 的 PostgreSQL。只讀 rAthena。
- `test_copy_rathena_char.py` — `copy_rathena_char.py --replace` 的離線測試。

## 從哪裡開始看

[259 伺服器測試工具設計](../../docs/2-dev/25-programs/259-server-test-tools-design.md) 講每支工具回答什麼問題、怎麼組成閘門。要用的話直接看 [109](../../docs/1-guide/109-server-command-line-reference.md) 的 §5～§9。

## 建置與執行

跟伺服器同一個方案一起建：

```powershell
dotnet build ro_server/RoServer.slnx -c Release
```

執行檔在 `build/ro_server/bin/RoServer.{Bot,Diff,Proxy}/<組態>/net10.0/`。執行時要有 .NET 10 Runtime 和 `protocol/packet_lengths_20260219.txt`；Python 腳本要 Python 3 和 PyYAML。

```powershell
python ro_server/tools/copy_rathena_char.py <rAthena 帳號> <ro_server 帳號>   # ro_server 要先關掉
python ro_server/tools/test_copy_rathena_char.py
```

## 怎麼修改

- 工具的封包定義一律用 `RoServer.Protocol`，不要自己另寫一份。
- 改了 `RoServer.Proxy` 或 `RoServer.Tooling`，在 `tests/RoServer.Proxy.Tests` 加測試；`ro_bot` 的測試是 `tests/RoServer.Integration.Tests/BotTests.cs`。
- 新增或改掉選項時，一起改 [109](../../docs/1-guide/109-server-command-line-reference.md)。

## 相關文件

- [259 伺服器測試工具設計](../../docs/2-dev/25-programs/259-server-test-tools-design.md)
- [109 伺服器與測試工具命令列參考](../../docs/1-guide/109-server-command-line-reference.md)
- [102 ro_server 使用說明 §4](../../docs/1-guide/102-ro-server-quickstart.md)：搬 rAthena 的角色
