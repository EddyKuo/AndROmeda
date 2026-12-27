# ro_client/src/plugins

外掛宿主：找出遊戲程式旁 `plugins/` 裡的外掛，啟動它們的程式，經由 `127.0.0.1` 的 socket 用一行一個 JSON 和它們溝通，並檢查權限、控制權和花費上限。外掛是另外的程式，不會載入到 client 裡。沒有安裝外掛或加了 `--no-plugins` 時，`make_plugin_host()` 回傳空指標，client 的行為和沒有這個功能時相同。

## 內容

### 宿主核心（程式庫 `ro_plugin_host`，不需要 client 就能建置和測試）

| 檔案 | 實作的功能 |
| --- | --- |
| `plugin_host.hpp`、`plugin_host.cpp` | 每格的工作、連線世代、控制權、外掛程式的狀態、玩家的操作 |
| `plugin_host_core.hpp` | 核心內部共用的型別 |
| `plugin_host_requests.cpp` | 外掛能送的要求：讀取、查詢、登入步驟、控制權、面板、指令、按鍵 |
| `plugin_host_actions.cpp` | 操作票據與花費，結果不明的付款不會重送 |
| `plugin_actions.*` | 每種操作的參數、需要的權限、哪些可以同時進行 |
| `plugin_ledger.*` | 每次操作和它唯一的結果；重啟外掛後仍查得到 |
| `plugin_stream.*` | 快照、差異更新、分頁、事件編號 |
| `plugin_ui.*` | 檢查並清理外掛要顯示的文字與面板 |
| `plugin_ipc_server.*` | 本機 socket 伺服器：大小、佇列與逾時的限制 |

### 檔案、程式與玩家的設定

| 檔案 | 實作的功能 |
| --- | --- |
| `make_plugin_host.*` | 把以下各部分組成一個宿主，並列出讀不進來的外掛和原因 |
| `attach_host.hpp` | 外掛視窗用的介面：等待另外啟動的程式連線 |
| `plugin_manifest.*` | 讀取並檢查 `plugin.json`；一個外掛壞掉，不影響其他外掛 |
| `plugin_process.*` | 啟動外掛程式（不經過 shell），結束時連它開的程式一起關掉 |
| `plugin_instances.*` | 讓外面的程式找到這個 client 的檔案，連線檔只有目前的使用者能讀 |
| `private_file.*` | 整份寫入或完全不寫；可以限制只有目前的使用者能讀 |
| `plugin_log.*` | 保存外掛印出的文字，遮掉 token 等敏感內容，並限制大小 |
| `plugin_settings.*` | 玩家允許的權限和花費上限；檔案損壞時一律當成沒有允許 |
| `plugin_policy.*` | `--plugin-policy` 檔：啟動 client 的程式依它的設定檔寫出的權限和花費上限。有這個檔時不讀也不寫 `plugin_settings.*` 的檔案，遊戲裡沒有外掛視窗，也不會詢問權限；檔案變了就重新套用 |
| `plugin_permissions.*` | 權限顯示給玩家看的名稱，以及哪些要再問一次 |
| `plugin_consent.*` | 登入畫面詢問權限的內容，由 `../login/plugin_consent_box.*` 畫出來 |
| `plugin_keys.*` | 緊急停止鍵和外掛登記的按鍵 |
| `plugin_overlay.*` | 外掛在地圖上的標記，由 `../render/plugin_overlay_draw.*` 畫出來 |
| `plugin_types.hpp` | 核心和啟動程式之間共用的型別 |

## 從哪裡開始看

`make_plugin_host.cpp` 的 `make_plugin_host()` → `plugin_host.hpp` → `plugin_host.cpp` 的 `pump()`，每格呼叫一次。遊戲那一側看 [game_api/](../game_api/README.md)。

## 怎麼修改

- 核心的新檔加進 `../../CMakeLists.txt` 的 `ro_plugin_host`，其他的加進 `RO_PLUGIN_SHELL`，這樣測試也會編到。
- 全部在主執行緒執行，只有 socket 和讀外掛輸出各有自己的執行緒。
- 連線用的 token、密碼和 PIN 不可以寫進 log、命令列或錯誤訊息。
- 新權限要同時加進 `plugin_manifest.cpp` 的清單和 `plugin_permissions.cpp` 的名稱。

```powershell
ctest --test-dir build -C Release -R "^ro_plugin_"
```

## 相關文件

- [262 外掛平台與生命週期](../../../docs/2-dev/26-agent/262-client-plugin-platform.md)
- [266 外掛 IPC 協定](../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md)
