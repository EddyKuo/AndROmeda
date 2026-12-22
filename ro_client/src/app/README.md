# ro_client/src/app

程式進入點與主迴圈：`main.cpp`、`ClientApp`、命令列選項、偏好設定與按鍵設定，以及把各功能模組接上主程式的介面。

## 內容

- 進入點：`main.cpp`（參數、找資源、從選角重跑）、`client_run.cpp`（`run()`：掛載檔案、開視窗、登入畫面、載表、建 `ClientApp`）、`client_options.*`（命令列選項與 `parse()`）。
- `ClientApp`：`client_app.hpp`／`.cpp`（建構、`init()`、`frame()`、`finish()`），其餘依階段拆成 `client_update.cpp`、`client_events.cpp`、`client_actions.cpp`、`client_camera.cpp`、`client_layers.cpp`、`client_stack.cpp`、`client_chrome.cpp`、`client_scrollbars.cpp`、`client_hotkeys.cpp`、`client_minimap.cpp`、`client_gps.cpp`、`client_snap.cpp`、`client_control.cpp`、`client_skill_sweep.cpp`。
- 模組介面：`client_module.hpp`（`ClientModule`）、`client_modules.cpp`（各模組的轉接和每個階段的順序表）、`module_check.cpp`（`--list-modules [--check FILE]`）。
- 設定：`preferences.*`（`preferences.ini`）、`key_bindings.*`（自訂快捷鍵）。
- 輸入與鏡頭：`mouse_walk.*`、`grid_selector*.cpp`、`camera_tilt.hpp`、`lock_on.*`。
- 其他：`reconnect.*`（斷線重連）、`session_hud.*`（左上角資訊）、`hd_pack.*`（HD 材質包）、`frame_step.hpp`（每格時間步長）、`offline_hero.hpp`（離線時的主角）。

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
