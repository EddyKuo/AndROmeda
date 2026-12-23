# ro_studio

用 Qt 6 寫的資源瀏覽器和紙娃娃工具（`ro_studio.exe`）。三個分頁：資源瀏覽（樹狀目錄、預覽 SPR／ACT／BMP／TGA／PAL／GAT／RSM）、紙娃娃（選職業與裝備、播放動作、匯出 PNG）、物品列表。它只讀資源，不改 GRF、不連伺服器；解析和合成都交給 `ro_core`。

| 資源瀏覽 | 紙娃娃 |
| --- | --- |
| ![資源瀏覽](../docs/images/studio_browser.jpg) | ![紙娃娃](../docs/images/studio_doll.jpg) |

## 內容

- `src/`：主程式、主視窗、畫布、物品表格，以及不依賴 Qt 的 `studio_logic`，見 [src/README.md](src/README.md)。
- `tests/`：`studio_logic` 的單元測試，見 [tests/README.md](tests/README.md)。
- `CMakeLists.txt`：`ro_studio_logic` 靜態庫、`ro_studio` 執行檔、Windows 上建置後執行 `windeployqt`、測試登記。

## 從哪裡開始看

`src/main.cpp`（命令列與啟動順序）→ `src/studio_window.hpp`（主視窗與三個分頁的狀態）→ `src/studio_logic.hpp`（可測試的判斷）。

## 怎麼修改

- 預設不建。設定時加 `-DRO_BUILD_STUDIO=ON`，並讓 CMake 找得到 Qt 6.5 以上的 Widgets（`CMAKE_PREFIX_PATH`）。
- 新的視窗程式加進 `qt_add_executable(ro_studio ...)`；不需要 Qt 的判斷放進 `studio_logic.*`，才能寫單元測試。
- 執行時需要使用者自己準備的 GRF 和產生出來的 `appearance_db.json`；沒有外觀表時只剩資源瀏覽能用。

```powershell
cmake --build build --config Release --target ro_studio ro_studio_logic_test
ctest --test-dir build -C Release -R ro_studio_logic
```

## 相關文件

- [254 ro_studio 設計](../docs/2-dev/25-programs/254-ro-studio-design.md)
- [108 命令列參考](../docs/1-guide/108-command-line-reference.md)
- [103 工具使用說明](../docs/1-guide/103-tools-usage.md)
