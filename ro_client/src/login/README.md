# ro_client/src/login

從開視窗到進地圖之間的畫面：登入、伺服器列表、選角、創角、改名、換位置、PIN 碼。和遊戲畫面在同一個視窗裡，連線動作在工作執行緒上跑。

| 登入 | 選角 |
| --- | --- |
| ![登入](../../../docs/images/login.jpg) | ![選角](../../../docs/images/char_select.jpg) |

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `login_screen.hpp`、`login_screen.cpp` | 登入、伺服器列表、選角、創角、刪角各畫面的流程和繪製（登入背景只讀 JPEG） |
| `login_ui.hpp`、`login_ui.cpp` | 這些畫面用的輸入框、按鈕等元件 |
| `login_messages.hpp`、`login_messages.cpp` | 畫面上的訊息文字，訊息表沒有對應列時用這裡的文字 |
| `char_manage_ui.hpp`、`char_manage_ui.cpp` | 選角畫面的 Doram 創角、改名、換位置 |
| `pincode_pad.hpp`、`pincode_pad.cpp` | char server 要求 PIN 時的螢幕鍵盤，數字位置依伺服器給的種子打亂 |
| `login_steps.hpp`、`login_steps.cpp` | 外掛在這些畫面能做的五個步驟：登入、選伺服器、輸入 PIN、選角、創角。不能刪角、改名或換位置 |
| `plugin_consent_box.hpp`、`plugin_consent_box.cpp` | 詢問玩家要不要允許外掛的同意框，只接受真的滑鼠和鍵盤，`--login-script` 和 `--control` 按不到 |

連線本身（三段登入、選角封包、PIN 換算）在 `ro_core` 的 `net.hpp`、`char_select.hpp`、`char_manage.hpp`、`pincode.hpp`；登入工作執行緒和主執行緒之間的傳遞在 `../net/login_channel.hpp`。

## 從哪裡開始看

`login_screen.hpp` → `../app/client_run.cpp` 裡呼叫登入畫面的地方。

## 怎麼修改

- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- `ro_login_steps_test` 檢查外掛的登入步驟，`ro_plugin_ui_test` 檢查同意框，`ro_session_test` 檢查登入工作執行緒的 PIN 通道；登入畫面本身沒有 CTest。改了畫面要連本機伺服器實際登入一次，帳號錯誤、伺服器沒開、PIN 三種情況都要看到訊息。

## 相關文件

- [253 ro_client 設計 §4.1](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [252 ro_core 設計 §4.6](../../../docs/2-dev/25-programs/252-ro-core-design.md)
