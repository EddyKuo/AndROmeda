# 212 程式碼目錄結構

這份說明每個資料夾放什麼、新檔案該放哪裡。檔數是 2026-12-22 的。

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
| `ro_core/` | 檔案格式與通訊協定：GRF 讀寫、GAT、GND、RSW／RSM、GR2、SPR／ACT、STR、HD 材質、外觀表、封包、連線。`include/ro/` 公開標頭、`src/` 實作、`tests/` |
| `ro_client/` | SDL3 遊戲 client，見 §3 |
| `ro_city/` | Blender 重製城市的讀檔與繪圖函式庫（client 也用）、檢視器 `viewer/`、匯出工具 `export/`、Blender 腳本 `blender/`，見 [242](../24-city/242-payon-city-build-and-use.md) |
| `ro_studio/` | Qt 6 資源檢視器與紙娃娃，`src/` |
| `ro_server/` | C# 伺服器，`src/` 各專案、`tests/`、`tools/`、`conf/`、`data/import/`、`db/migrations/`，見 [222](../22-server/222-architecture.md) |
| `protocol/` | 封包表、長度表、共用測試向量，見 [213](213-packet-table.md) |
| `tools/` | 工具，見 §4 |
| `server/` | 本機 rathena 的 Docker 設定與自訂 NPC |

## 3. `ro_client/src/`

| 資料夾 | 檔數 | 內容 |
| --- | --- | --- |
| `app/` | 43 | 程式進入點 `main.cpp`、`ClientApp`（`client_*.cpp`）、命令列選項、偏好設定、按鍵設定、攝影機、滑鼠走路、模組介面（`client_module.hpp`、`module_check.cpp`） |
| `net/` | 23 | `Online`（`online.hpp`）與封包處理檔 `online_*.cpp`、封包分派表、伺服器時間 |
| `render/` | 40 | OpenGL、文字、地圖繪製（`map_*`，重製城市在 `map_city.*`）、`render_*.cpp`、陰影、後製、畫質選項 |
| `world/` | 47 | `World`、角色圖層、動作時間軸、坐騎、武器外觀、手推車、地圖別名、`weapon_action_table.inc` |
| `effects/` | 54 | 效果佇列與排序、STR／SPR／FUNC 效果、身體效果、`fx_procedural`，以及 `fx_prims/`（程式繪製的效果，參考 rustnarok-client） |
| `weather/` | 21 | 天氣、雨、閃電、天空、夜晚、天氣音效、`/weather` 指令 |
| `audio/` | 6 | 音效、背景音樂 |
| `skills/` | 16 | 技能動作表（`skill_action_table.inc`）、技能流程、命中效果、取消詠唱、冷卻、狀態圖示、生命體 AI |
| `sweep/` | 9 | 自動化測試：`--skill-sweep`、`--effect-sweep`、連技步驟 |
| `control/` | 7 | 測試用控制 socket、事件紀錄、JSON（[214-mcp-control.md](214-mcp-control.md)） |
| `login/` | 10 | 登入畫面、選角、創角、PIN 碼 |
| `locale/` | 4 | twRO 中文對照（`twro_text`）、職業名 |
| `ui/` | 57 | 視窗框架：外框、圖層、堆疊順序、游標、聊天框、快捷列、小地圖、NPC 對話視窗 |
| `windows/` | 126 | 各個遊戲視窗與它們的資料模組：背包、裝備、技能、商店、郵件、精煉、公會、隊伍、世界資訊、partials 等 |

`tests/` 維持平放，每個 `*_test.cpp` 是一個測試執行檔，加上 `modules_expected.txt`、`packet_handlers_expected.txt` 兩份檢查清單。

## 4. `tools/`

| 資料夾 | 內容 |
| --- | --- |
| `src/` | C++ 工具：`ro_grf_tool`、`ro_lub_dump`、`ro_connect_test`、`ro_appearance_audit`（由 `tools/CMakeLists.txt` 建置） |
| `datagen/` | 產生 `build/` 底下資料表的 Python 腳本：`build_appearance.py`、`build_*_db.py`、`gen_skill_action.py`、`gen_weapon_action.py` 等 |
| `twro_text/` | 中文對照的腳本（`build_twro_text.py`、`extract_npc_text.py`、`twro_text_*.py`），翻譯表在 `twro_text/tables/` |
| `testing/` | 技能全測（`skill_sweep*.py`）、技能總帳、效果截圖掃描、重構基準 |
| `mcp/` | MCP 轉接程式 `ro_client_mcp.py`，回歸腳本在 `mcp/scenarios/` |
| `docs/` | 文件索引與連結檢查、轉職指南的產生器 |
| `hd/` | HD 材質包 |
| `icons/` | 程式圖示和產生器 |
| `skill_cases/` | 需要前置條件的技能測試案例 |

搬動後要注意的地方：

- **推算 repo 根目錄**：`skill_sweep.py`、`skill_sweep_parallel.py`、`effect_scan.py`、`refactor_baseline.py` 從自己的位置往上推兩層。
- **翻譯表的預設位置**：`build_twro_text.py`、`twro_text_prepare.py`、`twro_text_gaps.py` 預設讀 `tools/twro_text/tables/`。
- **安裝**：`cmake --install` 從 `tools/package/` 拿啟動檔和說明；`dist/` 的內容見 [110](../../1-guide/110-dist-layout.md)。

## 5. 搬檔案之後怎麼確認

1. 從空的 build 資料夾重新 configure 和 build，指令見 [251](../25-programs/251-programs-overview-and-build.md)。舊的 build 資料夾可能還留著搬走前的檔案，看不出漏改的路徑。
2. 跑完整 `ctest`，以及 `ro_client.exe` 的 `--list-modules --check`、`--list-handlers --check`（[211](211-client-development.md) §2）。
3. 重跑會產生程式碼的腳本，加 `--check` 確認輸出沒有變。
4. 執行 `python tools/docs/build_index.py --check`，找出斷掉的文件連結。

[回開發索引](../README.md)
