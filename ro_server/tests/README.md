# ro_server/tests

ro_server 的測試。七個 xUnit 測試專案、一個測試用外掛，加上兩份測試資料。都在 `RoServer.slnx` 裡。

## 內容

七個測試專案，由低層排到高層：

| 專案 | 驗證哪一層 | 執行需要什麼 |
| --- | --- | --- |
| `RoServer.Architecture.Tests/` | 專案之間的引用規則、`RoServer.GameApi` 和 `RoServer.Content` 的邊界、跨地圖等待、直接讀系統時間 | 只讀建出的 DLL 和原始碼 |
| `RoServer.Protocol.Tests/` | `src/RoServer.Protocol`：封包向量來回、錄下的封包、長度表 | `protocol/` 和 `golden/` 的檔案 |
| `RoServer.Proxy.Tests/` | `tools/RoServer.Proxy` 的位址改寫和記錄格式，以及 `tools/RoServer.Tooling` | `protocol/` 和 `golden/` 的檔案 |
| `RoServer.Core.Tests/` | `src/RoServer.Core` 的遊戲規則：地圖佇列、尋路、資料載入、能力值、戰鬥、技能、狀態、經濟、社交、副本 | 讀 rAthena 資料 |
| `RoServer.GameApi.Tests/` | `src/RoServer.GameApi` 的操作介面、權限、事件、對話和公開介面快照 | 讀 rAthena 資料 |
| `RoServer.Scripting.Tests/` | `src/RoServer.Scripting` 的腳本解析、反組譯比對、指令、外掛和內容載入、`--script-check` | 讀 rAthena 資料，並建置 `RoServer.SamplePlugin` |
| `RoServer.Integration.Tests/` | 整台伺服器：真的 socket 加 PostgreSQL，從登入到存檔的完整流程 | Docker（Testcontainers 開 `postgres:17-alpine`）、讀 rAthena 資料 |

其他資料夾：

- `RoServer.SamplePlugin/` — 測試外掛載入用的範例外掛，不是測試專案。
- `golden/` — 從 rAthena 錄下的封包記錄。
- `script_conformance/` — 在 rAthena 和 ro_server 兩邊跑的小型測試 NPC，由 `tools/RoServer.Diff/conformance.py` 執行，`dotnet test` 不會跑到。

## 從哪裡開始看

挑跟要改的程式同一層的專案：改 `src/RoServer.Core` 看 `RoServer.Core.Tests`，改封包處理或資料庫看 `RoServer.Integration.Tests`，改腳本指令看 `RoServer.Scripting.Tests`。

## 怎麼執行

在 repo 根目錄：

```powershell
dotnet test ro_server/RoServer.slnx -c Debug                       # 全部，專案之間會同時跑
dotnet test ro_server/tests/RoServer.Core.Tests                    # 一個專案
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~PartyTests"   # 一個類別
```

- 不要加 `-m:1`，只會變慢。
- 讀 rAthena 資料的專案需要 `ro_server/rathena` 這個 junction，指到 `upstream/rathena`，沒有就會失敗。
- `RoServer.Integration.Tests` 要先開 Docker。它一次開九台 ro_server，各有自己的 PostgreSQL 容器，記憶體約要 5～6 GB。

## 怎麼修改

- 新測試放在對應的專案。新增測試專案時，名稱要以 `.Tests` 結尾，`ro_server/Directory.Build.props` 才會自動加上 xUnit 和測試相關套件；也要加進 `RoServer.slnx`。
- 需要等其他執行緒時用專案裡的 `TestWait.cs`，不要用固定的 sleep。
- 每個專案各自的規則看它的 README。

## 相關文件

- [222 系統架構 §8](../../docs/2-dev/22-server/222-architecture.md)：各專案的測試數和範圍
- [258 ro_server 設計 §9](../../docs/2-dev/25-programs/258-ro-server-design.md)：怎麼驗證
- [225 擴充手冊](../../docs/2-dev/22-server/225-how-to-extend.md)：每種修改要跑哪些測試
