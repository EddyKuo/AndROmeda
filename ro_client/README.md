# ro_client

用 SDL3 和 OpenGL 3.3 寫的 RO 用戶端（`ro_client.exe`）。可以離線逛地圖，也可以連上 rAthena 或 `ro_server` 登入、打怪、施法、交易。讀檔和封包交給 `ro_core`，這裡負責畫面、輸入、遊戲狀態和介面。協定固定為 `PACKETVER` 20260219。

![在 3D 重製的艾爾貝塔裡玩](../docs/images/play_alberta.jpg)

## 內容

- `src/`：原始碼，依功能分資料夾，見 [src/README.md](src/README.md)。
  - `app/`：進入點、`ClientApp` 主迴圈、命令列選項、偏好設定、模組介面。
  - `net/`：`Online` 連線狀態與封包處理。
  - `world/`：角色、單位、鏡頭、動作時間軸。
  - `render/`：OpenGL、地圖繪製、文字、後處理。
  - `effects/`：特效佇列與各種特效；`effects/fx_prims/` 是程式繪製的特效。
  - `weather/`：天氣、天空、夜晚。
  - `audio/`：音效、BGM、環境音。
  - `skills/`：技能流程、動作、冷卻、狀態圖示。
  - `ui/`：視窗框架、聊天框、快捷列、小地圖、NPC 對話。
  - `windows/`：各個遊戲視窗與它們的資料模組。
  - `login/`：登入、選角、創角、PIN。
  - `locale/`：twRO 中文對照、職業名。
  - `control/`：測試用控制 socket（MCP 用）。
  - `plugins/`：外掛宿主，ro-agent 從這裡接上。
  - `game_api/`：外掛讀到的遊戲狀態和能做的操作。
  - `sweep/`：自動化測試模式（`--skill-sweep`、`--effect-sweep`）。
- `tests/`：單元測試與兩份登記表檢查清單，見 [tests/README.md](tests/README.md)。
- `CMakeLists.txt`：下載 SDL3、stb、dr_libs，`ro_client` 的原始檔清單和全部測試登記。

## 從哪裡開始看

`src/app/main.cpp` → `src/app/client_run.cpp` 的 `run()` → `src/app/client_app.cpp` 的 `ClientApp::frame()`。`frame()` 的順序（收封包 → 處理輸入 → 送出視窗指令 → 推進時間 → 畫世界 → 後處理 → 畫介面）就是整支程式的骨架。

## 怎麼修改

- 設定時加 `-DRO_BUILD_CLIENT=ON`（會一起建 `ro_city` 函式庫）。`RO_SDL3_FROM_SYSTEM=ON` 改用系統的 SDL3。
- 新檔放進 `src/` 底下對應的資料夾，不要直接放在 `src/`；include 從 `src/` 起算（`#include "net/online.hpp"`），並在 `CMakeLists.txt` 用 `target_sources(ro_client PRIVATE ...)` 加進去。
- 執行時需要使用者自己準備的 GRF（`assets/twro/*.grf`）和產生出來的 `build/appearance_db.json`，程式不附遊戲檔。

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release
build/ro_client/Release/ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt
build/ro_client/Release/ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt
cmake --install build --config Release --prefix dist
```

`ro_client.exe` 開著時會鎖住執行檔，連結會失敗，先關掉再建置。

## 相關文件

- [253 ro_client 設計](../docs/2-dev/25-programs/253-ro-client-design.md)
- [211 Client 開發指南](../docs/2-dev/21-client/211-client-development.md)
- [212 程式碼目錄結構](../docs/2-dev/21-client/212-source-layout.md)
- [108 命令列參考](../docs/1-guide/108-command-line-reference.md)
- [客戶端功能索引](../docs/3-features/README.md)
