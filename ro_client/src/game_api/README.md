# ro_client/src/game_api

外掛看到的遊戲：把 client 已經知道的事整理成快照、事件和查詢，再把外掛要求的操作變成和玩家點擊相同的動作。[plugins/](../plugins/README.md) 的宿主只透過 `game_port.hpp` 使用這裡。沒有外掛時，封包處理函式只多檢查一次空指標，不會記錄任何東西。

## 內容

### 介面

| 檔案 | 實作的功能 |
| --- | --- |
| `game_port.hpp` | 宿主和遊戲之間的介面，測試用假的遊戲實作 |
| `host_api.hpp` | 主迴圈和外掛視窗需要宿主提供的功能 |
| `client_game_port.*` | client 的 `GamePort`：讀取交給 `SnapshotReader`，操作交給 `ActionRunner`，登入畫面另外處理 |

### 讀取

| 檔案 | 實作的功能 |
| --- | --- |
| `snapshot_reader.*`、`snapshot_sections.cpp`、`snapshot_queries.cpp`、`snapshot_internal.hpp` | 快照的各個區段、名稱與路徑查詢，並從每格的狀態整理出事件 |
| `event_feed.hpp`、`feed_writer.*` | 封包處理函式寫下發生了什麼事 |
| `change_tracker.*` | 比較前後兩個時間點得到的事件，以及對話與商店的步驟編號 |
| `attack_evidence.*` | 從命中和詠唱推斷誰在打誰，會過期 |
| `drop_owners.hpp` | 地上的東西是誰打出來的 |
| `unit_keys.hpp`、`scene_serials.hpp` | 單位與地上物品的固定名稱、連線和地圖的流水號 |
| `item_records.*`、`item_fingerprint.*`、`game_facts.*` | 物品紀錄、物品的識別值、數字換成文字 |
| `login_view.*` | 登入、伺服器和選角畫面的狀態，不含帳號、密碼和 PIN |
| `agent_catalog.*` | 讀 `agent_catalog.tsv`：名稱對編號，以及 client 其他表沒有的種族、體型、重量與價格 |
| `grid_query.*`、`query_params.*` | 尋路、視線與商店試算，以及查詢參數的檢查 |

### 操作

| 檔案 | 實作的功能 |
| --- | --- |
| `action_runner.*` | 送出前先檢查，送出後依伺服器的回應決定結果 |
| `action_plans.cpp` | 每一種操作要檢查什麼、怎麼送、等什麼 |
| `action_args.*` | 操作的參數；多一個、少一個或型別不對都會拒絕 |
| `action_hands.hpp` | 操作需要遊戲提供的功能，由 `../app/client_hands.cpp` 實作 |
| `item_rules.*` | 不管有沒有權限，外掛都不能用掉或賣掉的物品 |

## 從哪裡開始看

讀取看 `snapshot_reader.hpp`，操作看 `action_runner.hpp`。兩者在 `../app/client_game_api.cpp` 接到 `ClientApp`。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 這裡全部在主執行緒執行。讀取的部分不送封包，也不改遊戲狀態。
- 伺服器沒有說的事不要當成確定：推斷的結果要有期限，或在註解標 `inference`。
- 加了操作或改了欄位，同時更新協定文件和外掛那一側的測試。
- 名稱表用 `tools/datagen/build_agent_catalog.py` 產生，見 [tools/datagen](../../../tools/datagen/README.md)。

```powershell
ctest --test-dir build -C Release -R "^ro_(game_api|snapshot_reader|action_runner|client_game_api|login_steps)"
```

## 相關文件

- [261 Client Game API](../../../docs/2-dev/26-agent/261-client-game-api.md)
- [266 外掛 IPC 協定](../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md)
