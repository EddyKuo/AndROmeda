# ro_client/src

`ro_client` 的原始碼，依「做什麼」分資料夾，同一功能的 `.cpp`、`.hpp`、`.inc` 放在一起。`CMakeLists.txt` 把這個資料夾設為所有目標（含測試）的 include 目錄，所以一律寫 `#include "資料夾/檔名.hpp"`。

## 內容

| 資料夾 | 內容 |
| --- | --- |
| [app/](app/README.md) | `main.cpp`、`ClientApp`（`client_*.cpp`）、命令列選項、偏好設定、按鍵設定、滑鼠走路、模組介面 |
| [net/](net/README.md) | `Online`、封包處理 `online_*.cpp`、封包分派表、伺服器時間 |
| [world/](world/README.md) | `World`、`Character`、`Camera`、動作時間軸、坐騎、武器外觀、地圖別名 |
| [render/](render/README.md) | OpenGL 載入、地圖繪製（`map_*`）、`render_*.cpp`、文字、後處理、超取樣 |
| [effects/](effects/README.md) | 特效表各類型（STR、FUNC、PRIM、RSM）、身體效果、效果排序；[fx_prims/](effects/fx_prims/README.md) 是程式繪製的特效 |
| [weather/](weather/README.md) | 天氣、雨與閃電、天空、夜晚、3D 城市的日夜、`/weather` |
| [audio/](audio/README.md) | 音效、BGM、地圖環境音 |
| [skills/](skills/README.md) | 技能動作表、技能流程、命中效果、取消詠唱、冷卻、狀態圖示、生命體 AI |
| [sweep/](sweep/README.md) | `--skill-sweep`、`--effect-sweep` 自動測試 |
| [control/](control/README.md) | 測試用控制 socket、事件紀錄、JSON |
| [login/](login/README.md) | 登入畫面、伺服器列表、選角、創角、PIN 鍵盤 |
| [locale/](locale/README.md) | twRO 中文對照、職業名 |
| [ui/](ui/README.md) | 視窗框架：外框、圖層、堆疊順序、游標、聊天框、快捷列、小地圖、NPC 對話 |
| [windows/](windows/README.md) | 各個遊戲視窗和它們的資料模組 |

## 從哪裡開始看

`app/main.cpp` → `app/client_run.cpp` → `app/client_app.hpp`（`ClientApp`）→ `net/online.hpp`（`Online`）。功能模組怎麼接到主程式看 `app/client_module.hpp` 和 `app/client_modules.cpp`。

## 怎麼修改

- 不要在這一層直接放新檔。放進對應的資料夾；沒有合適的再開新資料夾，並更新 212。
- 新檔要在 `../CMakeLists.txt` 用 `target_sources(ro_client PRIVATE ...)` 加進 `ro_client`；有單元測試的，也要加進那支測試的 `add_executable`。
- `render/` 底下的程式不送封包（CTest `ro_render_no_send`）。視窗點擊產生的指令在 `ClientApp::send_window_commands()` 送出。
- 時間、大小等數字，在註解寫出依據；自己估的標 `inference`。

## 相關文件

- [212 程式碼目錄結構](../../docs/2-dev/21-client/212-source-layout.md)
- [253 ro_client 設計](../../docs/2-dev/25-programs/253-ro-client-design.md)
- [211 Client 開發指南](../../docs/2-dev/21-client/211-client-development.md)
