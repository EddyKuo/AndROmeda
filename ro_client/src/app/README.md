# ro_client/src/app

程式進入點與主迴圈：`main.cpp`、`ClientApp`、命令列選項、偏好設定與按鍵設定，以及把各功能模組接上主程式的介面。

## 內容

### 進入點與設定

| 檔案 | 實作的功能 |
| --- | --- |
| `main.cpp` | 解析參數、找遊戲檔與資料表；從遊戲中選「回選角」時重跑一次 |
| `client_run.cpp` | `run()`：掛載 GRF、開視窗、跑登入畫面、載入表格、建立 `ClientApp` |
| `client_options.*` | 全部命令列選項與 `parse()`，沒給參數時自動找素材 |
| `preferences.*` | 讀寫 `preferences.ini`（音量、畫面、視窗位置等） |
| `key_bindings.*` | 快捷鍵清單、預設組合和玩家自訂的組合 |
| `hd_pack.*` | 找出並掛載 HD 材質包，只給地圖貼圖用，可以開關 |

### 主迴圈 `ClientApp`

| 檔案 | 實作的功能 |
| --- | --- |
| `client_app.hpp`、`client_app.cpp` | 遊戲狀態、`init()`、`frame()`、`finish()` |
| `client_update.cpp` | 每格更新：連線與封包、時間、視窗標題、寵物等同伴 |
| `client_events.cpp` | 鍵盤滑鼠事件：先問視窗，再給聊天列和世界 |
| `client_actions.cpp` | 替玩家做事：送出視窗指令與輸入的文字、商店、NPC、技能、快捷列、走路與轉向、同伴命令 |
| `client_camera.cpp` | 每格的鏡頭姿勢：一般跟隨，或 HD-2D 的平滑鏡頭、對話近景、受擊震動 |
| `client_layers.cpp` | 滑鼠下是哪個視窗，點擊交給它 |
| `client_items.cpp` | 滑鼠下是哪個物品：說明框和右鍵的物品資訊都用它 |
| `client_stack.cpp` | `ClientApp` 的視窗接上共用的前後順序；選出攻擊目標並畫鎖定箭頭；游標停在按鈕上時換成手形 |
| `client_chrome.cpp` | `ClientApp` 的視窗加上關閉鈕，所有視窗加上光框 |
| `client_scrollbars.cpp` | 把滑鼠拖曳接到各視窗的捲軸 |
| `client_hotkeys.cpp` | 執行快捷鍵與截圖 |
| `client_minimap.cpp` | 整理小地圖要顯示的標記和滑鼠提示 |
| `client_gps.cpp` | 執行 GPS 的指令，畫小地圖下的狀態列，也顯示戰場分數 |
| `client_snap.cpp` | 點擊和技能瞄準時，自動鎖定附近的目標 |
| `client_control.cpp` | 控制 socket 的主執行緒端：把請求變成輸入事件、回報狀態與截圖 |
| `client_skill_sweep.cpp` | 技能掃測和主程式之間的接線 |

### 功能模組

| 檔案 | 實作的功能 |
| --- | --- |
| `client_module.hpp` | `ClientModule` 介面：一個功能在連線、輸入、繪製各階段會被呼叫的函式 |
| `client_modules.cpp` | 18 個模組的轉接，以及每個階段的呼叫順序 |
| `module_check.cpp` | `--list-modules [--check FILE]`：列出順序並和登記表比對 |

### 外掛

沒有安裝外掛、加了 `--no-plugins`，或在離線與測試模式時，這幾個檔案都不會建立東西。

| 檔案 | 實作的功能 |
| --- | --- |
| `plugin_session.*` | 外掛宿主和它看到的遊戲，從程式啟動到結束只有一份，登入畫面和 `ClientApp` 輪流使用 |
| `frame_log.*` | `--frame-log`：每格寫一列 CSV：影格時間、外掛宿主用掉的時間、快照次數與位元組 |
| `client_resources.cpp`、`process_usage.*` | 控制指令 `resources` 和 `--resource-log`：記憶體、handle、OpenGL 物件和快取的數量 |
| `client_game_api.*` | `ClientApp` 這一側：每格給外掛看什麼，玩家的哪些動作會停下自動操作 |
| `client_hands.*` | 外掛的操作在 client 裡怎麼執行，呼叫的函式和玩家點擊時相同 |
| `player_input.*` | 判斷這一格玩家有沒有親手操作 |

### 輸入、鏡頭與狀態

| 檔案 | 實作的功能 |
| --- | --- |
| `mouse_walk.*` | 按住滑鼠連續走路（每 500 ms 送一次）、目標格、鏡頭跟著角色 |
| `grid_selector.*`、`grid_selector_draw.cpp` | 滑鼠所在格子的綠色方框：計算位置與繪製 |
| `camera_tilt.hpp` | Shift+右鍵拖曳或 Shift+滾輪調整俯角，範圍 5～89 度 |
| `lock_on.*` | 正在攻擊的目標腳下的動畫箭頭 |
| `reconnect.*` | 斷線後自動重連：最多六次，間隔 3、6、12、24、30、30 秒。用設定檔管外掛（`--plugin-policy`）時，六次之後每 60 秒再試，不會停；帳號被別處登入、密碼錯誤或停權就不再試 |
| `session_hud.*` | 畫面左上角的資訊條：地圖、格子、FPS、連線狀態 |
| `frame_step.hpp` | 卡頓後動畫一次最多前進 250 ms，走路仍照實際時間補上 |
| `frame_pace.hpp`、`window_view.*` | 主迴圈多久跑一輪、多久畫一次：視窗被擋住時不畫場景，但網路、外掛和走路照跑。`window_view.*` 每秒問兩次 Windows，看視窗有沒有被別的視窗蓋住、螢幕更新率是多少 |
| `offline_hero.hpp` | `--map` 離線逛地圖時的主角 |

## 從哪裡開始看

`main.cpp` → `client_run.cpp` 的 `run()` → `client_app.cpp` 的 `ClientApp::frame()`。要加功能時看 `client_module.hpp` 的階段（連線、輸入、繪製），再看 `client_modules.cpp` 的順序表。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 新的命令列選項加在 `client_options.cpp` 的 `parse()`，並更新 108。
- 新的快捷鍵加在 `key_bindings.cpp`。
- 加了模組或改了階段順序，更新 `../../tests/modules_expected.txt`；檢查用 `ro_client --list-modules --check ro_client/tests/modules_expected.txt` 或 CTest `ro_module_order`。
- 相關 CTest：`ro_preferences_test`、`ro_session_test`、`ro_mouse_walk_test`、`ro_camera_tilt_test`、`ro_hd_pack_test`、`ro_ui_finish_test`（`lock_on`）。

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release -R "^ro_(preferences|session|mouse_walk|camera_tilt|hd_pack|module_order)"
```

## 相關文件

- [253 ro_client 設計 §3、§4.1、§4.3、§4.9](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [108 命令列參考](../../../docs/1-guide/108-command-line-reference.md)
- [354 快捷鍵補齊](../../../docs/3-features/35-movement/354-hotkeys.md)
