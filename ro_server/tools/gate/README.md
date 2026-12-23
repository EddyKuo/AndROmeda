# ro_server/tools/gate

本地閘門：`gate.ps1` 把建置、測試、腳本檢查、跟 rAthena 的比對、負載、當機和各種掃描排成一個指令，每道閘門印一行 `PASS`、`FAIL` 或 `SKIP` 和原因。便宜的先跑。這個資料夾也放各道閘門呼叫的 Python 腳本，以及需要時手動跑的長時間檢查。

## 內容

- `gate.ps1` — 閘門本體（PowerShell 7）。
- `baseline.json` — 只能變好的基準數字（沒做的指令數、涵蓋率、負載結果），以及審核過的例外清單（`secretAllow`、`f10Allow` 等），每項附原因。
- 閘門用的檢查：
  - `f10_check.py`（`F10`）— `ro_server/rathena` 是指向 `upstream/rathena` 的連結，`ro_server/` 裡沒有 rAthena 的檔案或大段內容。
  - `secret_scan.py`（`SEC`）— 掃 `ro_server` 和 `protocol` 裡寫死的密碼、金鑰、token。
  - `gs4_coverage.py`（`G-S4`）— 腳本指令的測試涵蓋率；會呼叫 `bonus_coverage.py`、`unit_coverage.py`，非 `-Quick` 時再呼叫 `branch_coverage.py`。
  - `bonus_coverage.py`、`unit_coverage.py` — 產生物品加成、地面技能的涵蓋表（`docs/4-status/42-coverage/425-…`、`424-…`），`--check` 只檢查是否過期。
  - `branch_coverage.py` — 用 coverlet 量腳本執行器的分支涵蓋率。
  - `g4_mcp.py`（`G4`）— 自己開一台 ro_server，跑 server MCP 情境和無畫面連線。
  - `g6_load.py`（`G6`）— 自己開一台 ro_server，用 `ro_bot` 做負載與混亂測試，檢查地圖迴圈 p95、p99 和記憶體增加。
  - `crash_test.py`（`G7`）— 交易、倉庫、擺攤、信件進行中讓伺服器當掉七次，重開後道具總數要不變。
- 手動跑的長時間檢查：
  - `npc_coverage.py` — 走訪六個城鎮的 NPC，記錄哪些腳本行和分支有執行到；`npc_seeds.py` 從腳本原始碼找出要先設好的角色狀態，`npc_walks/` 是任務走查。
  - `npc_gaps.py`、`npc_gaps.json` — 把沒走到的分支分類；`npc_gaps.json` 列出審核過、不可能走到的分支。
  - `npc_placement_diff.py`、`npc_crawl_diff.py` — 兩台伺服器的 NPC 位置、NPC 對話比對。
  - `g6_rathena.py` — 用同樣的負載測比對用的 rAthena，當參考。
  - `m41_two_account.py`、`m43_side_by_side.py` — 用兩個真的 `ro_client` 視窗跑交易、隊伍、商店等流程。
- `npc_walks/` — `ro_diff walk` 用的任務走查檔。

### 各道閘門

| 閘門 | 檢查什麼 | `-Quick` |
| --- | --- | --- |
| `G0` | 封包的產生檔（C++、C#、測試向量）跟 `protocol/packets.yaml` 一致 | 跑 |
| `F10` | 沒有把 rAthena 的檔案複製進 `ro_server/` | 跑 |
| `SEC` | 沒有寫死的密碼、金鑰、token | 跑 |
| `G2` | 整個方案能建置，單元測試全過。`G2-VEC`、`G2-ARCH`、`G2-API` 是從同一次結果拆出來看的封包向量、架構規則、公開介面快照 | 跑 |
| `G-S1` | 腳本檢查：全部 NPC 腳本能解析，沒做的指令數不能變多 | 跑 |
| `G-S2` | 編譯出的位元組碼跟 rAthena 的反組譯摘要相同 | 跑 |
| `G-S3` | 同一支測試 NPC 在 rAthena 和 ro_server 的反應相同 | 略過 |
| `G-S4` | 腳本指令、物品加成、地面技能的測試涵蓋率沒有退步 | 跑，但不量分支涵蓋率 |
| `G1` | C++ 端建置、`ctest` 和封包處理清單 | 略過 |
| `G3` | `RoServer.Integration.Tests`，需要 Docker | 略過 |
| `G4` | server MCP 情境和無畫面連線 | 略過 |
| `G5` | 同一劇本在 rAthena 和 ro_server 的封包比對，需要 rAthena 開著 | 略過 |
| `G6` | 50 個機器人的負載與混亂測試 | 略過 |
| `G7` | 伺服器當掉七次，道具總數不變 | 略過 |

## 怎麼執行

在 repo 根目錄：

```powershell
pwsh ro_server/tools/gate/gate.ps1 -List           # 列出閘門
pwsh ro_server/tools/gate/gate.ps1 -Quick          # 提交前：跳過 G1、G3～G7、G-S3
pwsh ro_server/tools/gate/gate.ps1                 # 合併前：全部
pwsh ro_server/tools/gate/gate.ps1 -Only G2,G3     # 只跑某幾道
```

有一道 `FAIL` 結束碼就是 1；`SKIP`（例如 Docker 沒開）不算失敗。記錄在 `build/gate/logs/`，總表在 `build/gate/last-run.json`。`-Skip`、`-NoBuild`、`-Configuration`、`-WorkDir` 等其他參數看 109 §9。除了給其他腳本引用的 `npc_seeds.py`，各 Python 腳本都有 `--help`，一般約定是通過 0、失敗 1、環境不齊略過 3。

## 怎麼修改

- 新增一道閘門：在 `gate.ps1` 加一個回傳 `PASS`／`FAIL`／`SKIP` 加原因的函式，檔頭的閘門清單一起更新。新的檢查要先親眼看它失敗過一次。
- 基準只能變好。數字改善後用 `-UpdateBaseline` 寫回 `baseline.json`，看過差異再跟程式一起提交。
- 放行一個例外（例如開發用資料庫的密碼）要寫在 `baseline.json` 對應的清單，附原因。
- 每道閘門用自己的連接埠和資料庫，平常開著的 ro_server 不用關。新腳本要選不衝突的連接埠，見 [259 §5](../../../docs/2-dev/25-programs/259-server-test-tools-design.md) 的連接埠表。
- 改了參數，一起改 [109 §9](../../../docs/1-guide/109-server-command-line-reference.md)。

## 相關文件

- [259 伺服器測試工具設計 §5](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)：每道閘門檢查什麼、怎麼組起來
- [109 §9](../../../docs/1-guide/109-server-command-line-reference.md)：`gate.ps1` 和每支腳本的參數
