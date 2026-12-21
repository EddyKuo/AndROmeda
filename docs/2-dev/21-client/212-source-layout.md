# 212 程式碼目錄結構

> 2026-12-08 整理（分支 `refactor/source-layout`）。原本 `ro_client/src/` 有 354 個檔案全部平放，`tools/` 混放 C++ 工具、Python 產生器、測試腳本和翻譯表。這次依用途分資料夾，所有專案用同一套規則。檔案都用 `git mv` 搬，`git log --follow` 查得到搬檔前的歷史。

## 1. 共同規則

| 規則 | 說明 |
| --- | --- |
| 每個 C++ 專案都是 `CMakeLists.txt`＋`src/`＋`tests/` | `ro_core/` 另外有 `include/ro/`（給其他專案用的公開標頭） |
| `src/` 底下依「做什麼」分資料夾 | 不依檔案類型分；同一功能的 `.cpp`、`.hpp`、`.inc` 放在一起 |
| include 一律從 `src/` 起算 | 寫成 `#include "net/online.hpp"`。ro_client 的 `CMakeLists.txt` 把 `src/` 設為所有 target 的 include 目錄，測試也一樣 |
| 不在 `ro_client/src/` 或 `tools/` 根目錄放新檔 | 新檔放進對應的資料夾；沒有合適的再開新資料夾，並更新這份文件 |

## 2. 各專案

| 專案 | 內容 |
| --- | --- |
| `ro_core/` | 檔案格式與通訊協定：GRF、GAT、RSW／RSM、SPR／ACT、外觀表、封包。`include/ro/` 公開標頭、`src/` 實作、`tests/` |
| `ro_client/` | SDL3 遊戲 client，見 §3 |
| `ro_city/` | Blender 重製城市的讀檔與繪圖函式庫（client 也用）、檢視器 `viewer/`、匯出工具 `export/`、Blender 腳本 `blender/`，見 [242](../24-city/242-payon-city-build-and-use.md) |
| `ro_studio/` | Qt 6 資源檢視器與紙娃娃，`src/` |
| `tools/` | 工具，見 §4 |
| `server/` | 本機 rathena 的 Docker 設定與自訂 NPC |

## 3. `ro_client/src/`

| 資料夾 | 檔數 | 內容 |
| --- | --- | --- |
| `app/` | 35 | 程式進入點 `main.cpp`、`ClientApp`（`client_*.cpp`）、命令列選項、偏好設定、按鍵設定、攝影機、滑鼠走路、模組介面（`client_module.hpp`、`module_check.cpp`） |
| `net/` | 23 | `Online`（`online.hpp`）與封包處理檔 `online_*.cpp`、封包分派表、伺服器時間 |
| `render/` | 29 | OpenGL、文字、地圖繪製（`map_*`，重製城市在 `map_city.*`）、`render_*.cpp`、陰影、後製、畫質選項 |
| `world/` | 25 | `World`、角色圖層、動作時間軸、坐騎、武器外觀、手推車、地圖別名、`weapon_action_table.inc` |
| `effects/` | 45 | 效果佇列與排序、STR／SPR／FUNC 效果、身體效果、`fx_procedural`，以及 `fx_prims/`（程式繪製的效果，移植自 rustnarok-client） |
| `weather/` | 16 | 天氣、雨、閃電、天空、夜晚、天氣音效、`/weather` 指令 |
| `audio/` | 4 | 音效、背景音樂 |
| `skills/` | 15 | 技能動作表（`skill_action_table.inc`）、技能流程、命中效果、取消詠唱、冷卻、狀態圖示、生命體 AI |
| `sweep/` | 9 | 自動化測試：`--skill-sweep`、`--effect-sweep`、連技步驟 |
| `control/` | 6 | 測試用控制 socket、事件紀錄、JSON（[214-mcp-control.md](214-mcp-control.md)） |
| `login/` | 10 | 登入畫面、選角、創角、PIN 碼 |
| `locale/` | 4 | twRO 中文對照（`twro_text`）、職業名 |
| `ui/` | 43 | 視窗框架：外框、圖層、堆疊順序、游標、聊天框、快捷列、小地圖、NPC 對話視窗 |
| `windows/` | 103 | 各個遊戲視窗與它們的資料模組：背包、裝備、技能、商店、郵件、精煉、公會、隊伍、世界資訊、partials 等 |

`tests/` 維持平放，每個 `*_test.cpp` 是一個測試執行檔，加上 `modules_expected.txt`、`packet_handlers_expected.txt` 兩份檢查清單。

## 4. `tools/`

| 資料夾 | 內容 |
| --- | --- |
| `src/` | C++ 工具：`ro_grf_tool`、`ro_lub_dump`、`ro_connect_test`、`ro_appearance_audit`（由 `tools/CMakeLists.txt` 建置） |
| `datagen/` | 產生 `build/` 底下資料表的 Python 腳本：`build_appearance.py`、`build_*_db.py`、`gen_skill_action.py`、`gen_weapon_action.py` 等 |
| `twro_text/` | 中文對照的腳本（`build_twro_text.py`、`extract_npc_text.py`、`twro_text_*.py`），翻譯表在 `twro_text/tables/` |
| `testing/` | 技能全測（`skill_sweep*.py`）、技能總帳、效果截圖掃描、重構基準 |
| `mcp/` | MCP 轉接程式 `ro_client_mcp.py`，回歸腳本在 `mcp/scenarios/` |

搬動後要注意的地方：

- **推算 repo 根目錄**：`skill_sweep.py`、`skill_sweep_parallel.py`、`effect_scan.py`、`refactor_baseline.py` 從自己的位置往上推兩層。
- **翻譯表的預設位置**：`build_twro_text.py`、`twro_text_prepare.py`、`twro_text_gaps.py` 預設讀 `tools/twro_text/tables/`。
- **安裝**：`cmake --install` 把 `tools/datagen/build_appearance.py` 複製到 `dist/`。

## 5. 怎麼驗證

| 檢查 | 結果 |
| --- | --- |
| 在全新的 build 資料夾從頭 configure 和 build：ro_core、ro_client、ro_studio，以及全部 C++ 工具 | 成功，0 error |
| ctest | 59/59 通過 |
| `--list-modules --check`、`--list-handlers --check` | 0 failures |
| 用 `gen_skill_action.py`、`gen_weapon_action.py` 重新產生 `.inc` | 跟搬檔前逐 byte 相同 |
| 用 `build_twro_text.py` 重新產生 `twro_text.tsv` | 跟搬檔前逐 byte 相同 |
| 實機：`cmake --install` 到 `dist/`，以測試帳號登入、傳送 | 正常；`ro_studio.exe`、`ro_grf_tool.exe` 能啟動 |
| 全 repo 掃一遍指向不存在檔案的路徑 | 只剩 2 筆：Hercules 自己的工具路徑，以及一個在 git 歷史裡從未存在過的檔名 |

文件、skills 和程式註解裡的路徑都用腳本改成新位置，共改寫 466 個檔。`docs/9-archive/93-logs/` 這類舊紀錄的路徑也一併改成新位置，方便直接點開檔案。
