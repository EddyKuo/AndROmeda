# ro_studio/src

`ro_studio` 的原始碼。

## 內容

- `main.cpp`：命令列解析、啟動順序；`--screenshot`、`--export-sequence` 做完就結束。
- `studio_window.hpp`／`.cpp`：主視窗、三個分頁、掛載來源、預覽、穿脫裝備、匯出。
- `sprite_canvas.hpp`／`.cpp`：顯示一張圖的畫布，整數倍縮放、平移、錨點十字。
- `item_model.hpp`／`.cpp`：物品表格（`QAbstractTableModel`）、過濾、圖示快取。
- `studio_logic.hpp`／`.cpp`：不用 Qt 的判斷（影格間隔、SPR 圖片順序、脫裝備、列號檢查），編成 `ro_studio_logic` 靜態庫，給主程式和測試共用。

## 從哪裡開始看

`studio_window.hpp` 的成員：`files_`（`ro::Vfs`）、`appearance_`（外觀表）、`doll_`（目前造型解析好的部件）。紙娃娃分兩步：改造型時 `resolve_doll()` 讀檔，改動作或影格時只呼叫 `render_doll()`。

## 怎麼修改

- 新檔要加進 `../CMakeLists.txt`：視窗相關的加到 `qt_add_executable(ro_studio ...)`，不碰 Qt 的加到 `ro_studio_logic`。
- 原始碼含繁體中文字串，MSVC 已設 `/utf-8`。
- Qt 的 slot 裡不要讓例外跑出去，壞檔的錯誤寫到狀態列或資訊欄。
- 改了 `studio_logic.*` 就在 `../tests/studio_logic_test.cpp` 補測試，跑 `ctest --test-dir build -C Release -R ro_studio_logic`。

## 相關文件

- [254 ro_studio 設計](../../docs/2-dev/25-programs/254-ro-studio-design.md)
- [252 ro_core 設計](../../docs/2-dev/25-programs/252-ro-core-design.md)
