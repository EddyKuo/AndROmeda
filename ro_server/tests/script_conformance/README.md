# ro_server/tests/script_conformance

逐指令一致性測試（V3，閘門 `G-S3`）用的小型 NPC 腳本，一個檔測一組指令。同一個角色狀態下在 rAthena 和 ro_server 各點一次，比對話、選單、封包和資料庫的變化。這些腳本是為這個測試寫的。

## 內容

- `scripts_conformance.conf` — 列出所有測試 NPC。rAthena 透過 `ro_server/docker/conformance/map_conf.txt` 的 `import:` 讀它。
- 17 個測試檔：

| 檔案 | 檢查的指令 |
| --- | --- |
| `mes.txt` | `mes`、`next`、`close` |
| `select.txt` | `select` 和選到的 `@menu` |
| `input.txt` | `input` 輸入數字和文字 |
| `getitem.txt`、`delitem.txt` | `getitem`、`countitem`；`delitem` |
| `zeny.txt` | 讀寫玩家的 zeny |
| `variables.txt` | `set`，以及角色、帳號和暫存變數 |
| `charinfo.txt` | `strcharinfo`、等級、職業和性別 |
| `flow.txt` | `goto`、`if`、`callsub`、`getarg`、`return`、`end`、`close2` |
| `arrays.txt` | `setarray`、`setr`、`getelementofarray` |
| `funcs.txt` | `callfunc`、`getarg`、`return` |
| `show.txt` | `cutin`、`emotion`、`npctalk` |
| `close23.txt` | `close2`、`close3` |
| `sleep.txt` | `sleep`、`sleep2` |
| `warp.txt` | `warp` |
| `rand.txt` | `rand` |
| `recalculatestat.txt` | `recalculatestat`，以及讀變數的 `bonus_script` |

每個檔開頭有四行 `//!` 標頭：

```
//! command: getitem, countitem        這個檔檢查的指令
//! forms: ...                         涵蓋了哪些參數寫法
//! npc: c_getitem                     NPC 的名稱
//! choices: 1 | 2                     每次執行的選單答案，| 分開不同次；空的表示跑一次、沒有選單
```

## 怎麼執行

```powershell
python ro_server/tools/RoServer.Diff/conformance.py                  # 全部
python ro_server/tools/RoServer.Diff/conformance.py --only getitem,zeny
```

腳本會自己開關 `ro_server/docker/compose.conformance.yml` 的 rAthena（加 `--keep-up` 跑完不關）。ro_server 那邊從建置結果的複本啟動，把這些檔複製到暫存根目錄的 `data/import/npc/`，用連接埠 7960～7962 和資料庫 `ro_diff`。`ro_diff` 跟 `diff_run.py` 共用，兩個不能同時跑。結束碼 0 表示兩邊都一樣，1 有差異或執行失敗，3 略過。

## 怎麼修改

- 新增測試：加一個 `.txt`，寫好四行 `//!` 標頭，NPC 放在普隆德拉、不跟其他測試 NPC 重疊的格子；再把檔案加進 `scripts_conformance.conf`。
- `tools/gate/gs4_coverage.py` 從 `//! command:` 判斷哪些指令有 V3 測試，標頭要寫對。
- 用 `--keep-up` 留著的 rAthena 不會讀到新檔案，改完要重開。

## 相關文件

- [259 伺服器測試工具設計 §4.3](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
- [225 擴充手冊 §2](../../../docs/2-dev/22-server/225-how-to-extend.md)：G-S3 的用法
