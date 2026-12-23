# ro_server/tools/RoServer.Diff

`ro_diff`：沒有畫面的 client，照劇本操作，用來比對 rAthena 和 ro_server 做同一件事時送出的封包，以及自動走訪 NPC 對話。同一個資料夾也放串起整個比對流程的 Python 腳本。

## 內容

C#（組件名稱 `ro_diff`）：

- `Program.cs` — 五個子指令：`play`（固定劇本）、`economy`（兩人經濟動作）、`crawl`（NPC 自動走訪）、`walk`（任務走查）、`list`（列出劇本）。
- `Link.cs` — 一條連線，背景讀封包放進佇列。
- `Player.cs` — 一個角色：登入、進地圖、走路、說話、找附近的單位。
- `Scenarios.cs` — `play` 的劇本，以及可以從命令列組步驟的 `steps`。
- `Economy.cs` — 兩個角色互相交易、存倉庫、擺攤、寄信，給當機測試用。
- `Crawl.cs`、`Crawl.Seed.cs`、`Crawl.State.cs`、`Crawl.Talk.cs`、`Crawl.Warp.cs` — NPC 對話的廣度優先走訪。
- `Walk.cs` — 照 `tools/gate/npc_walks/*.json` 走完一段任務。
- `MapCells.cs` — 讀地圖的可走格，找 NPC 旁邊能站的位置。
- `RoServer.Diff.csproj`、`ro_diff.ico` — 專案檔和程式圖示。

Python：

- `diff_run.py` — 閘門 `G5`：把測試角色設成固定狀態，經過 `ro_proxy` 在兩台伺服器各播一次劇本，依 `protocol/diff_rules.yaml` 正規化後做 L1 比對。
- `conformance.py` — 閘門 `G-S3`：在兩邊點 `tests/script_conformance/` 的測試 NPC，比對話、選單、封包和資料庫的變化。
- `side_by_side.py` — 自己寫的一段 `steps` 在兩邊各跑一次，挑幾種封包並排看。

## 怎麼用

| 子指令 | 輸入 | 做什麼 |
| --- | --- | --- |
| `play <劇本>` | `--host`、`--port`、`--user`、`--password`、`--char`，部分劇本另有 `--npc`、`--choices`、`--say` 等 | 一個角色照劇本玩一次。劇本有 `enter`、`walk`、`chat`、`npc_dialog`、`shop`、`attack_poring`、`npc`、`hold`、`gm`、`steps` |
| `economy` | `--users A,B`、`--steps trade,storage,vend,mail,walk`、`--kill-in`、`--kill-round`、`--mcp-info` | 兩個角色互相交易、存倉庫、擺攤、寄信，也可以在指定的寫入時讓伺服器當掉 |
| `crawl` | `--targets` 列出 NPC | 走訪 NPC 的每個選項 |
| `walk` | `--walks` 指定走查檔；要隊友、旁人或女性角色的任務用 `--party-users`、`--crowd-users`、`--female-user` | 照走查檔走完任務 |
| `list` | 無 | 列出劇本 |

`play` 在標準輸出印一行 JSON 結果。結束碼 0 是成功，1 是失敗，2 是參數錯誤。

Python 腳本：

```powershell
python ro_server/tools/RoServer.Diff/diff_run.py --scenarios enter    # 只比一個劇本
python ro_server/tools/RoServer.Diff/diff_run.py --compare-only <資料夾>   # 對舊記錄重新比對，不開伺服器
python ro_server/tools/RoServer.Diff/conformance.py --only getitem
```

`diff_run.py` 需要 `server/docker-compose.yml` 的 rAthena 開著，沒開時結束碼是 3（略過）；`conformance.py` 會自己開比對用的 rAthena。`diff_run.py` 和 `conformance.py` 共用資料庫 `ro_diff`，不能同時跑。`side_by_side.py` 必填 `--tag`（這次的名稱）和 `--at`（角色的起始地圖、座標和群組），`--names` 是要並排的封包。

## 怎麼修改

- 新劇本加在 `Scenarios.cs`。每個劇本結尾要正常登出，讓伺服器存檔。
- 兩邊可以接受的差異寫進 `protocol/diff_rules.yaml`，每條都要寫原因。不要在程式裡略過。
- 改了比對規則，先用 `--compare-only` 對錄好的記錄重跑確認。
- `walk` 的檔案格式寫在 `Walk.cs` 開頭的註解。

## 相關文件

- [109 §6 ro_diff](../../../docs/1-guide/109-server-command-line-reference.md)：子指令、`steps` 的步驟、環境變數
- [259 伺服器測試工具設計 §4.3](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)：比對的兩個等級和規則種類
- [235 NPC 任務走查測試](../../../docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md)
