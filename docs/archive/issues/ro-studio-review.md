# `ro_studio` 程式碼審查紀錄

- 審查日期：2026-12-05
- 涵蓋範圍：`ro_studio/CMakeLists.txt`、`ro_studio/src/main.cpp`、`ro_studio/src/item_model.{hpp,cpp}`、`ro_studio/src/sprite_canvas.{hpp,cpp}`、`ro_studio/src/studio_window.{hpp,cpp}`

---

## High

### 1. 在任何裝備下拉選單選擇「（無）」時紙娃娃完全不會更新
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L469-L477)（`StudioWindow::build_paperdoll`）、[L974-L981](../../../ro_studio/src/studio_window.cpp#L974-L981)（`StudioWindow::take_off`）
- **現象與原因**：
  使用者選「（無）」（`item == 0`）時，第 472 行呼叫 `take_off(*owners_[i])`，而 `take_off()` 會在 `QSignalBlocker` 封鎖訊號的狀態下把相關 spinbox 設回 `0`（第 978–979 行）。接著第 473 行呼叫 `slot_box(slot)->setValue(0)` 時，因為數值**早就是 0**，Qt 不會發出 `valueChanged` 訊號，導致 `resolve_doll()` 與 `fill_pickers()` 永遠不被觸發：已脫下的裝備仍留在畫面上，佔多格頭飾的其他欄位也卡在「（被 ... 佔用）」。
- **建議修正**：在 `item == 0` 分支完成 `take_off(...)` 與 `setValue(0)` 後，明確呼叫 `resolve_doll();` 與 `fill_pickers();`。

### 2. 物品表雙擊未檢查代理索引有效性，且跨巢狀 `QMenu::exec()` 事件迴圈持有懸空參考（Use-After-Free）
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L881-L898)（`StudioWindow::build_items`）
- **現象與原因**：
  1. `item_proxy_->mapToSource(index)` 未先檢查 `.isValid()`；若為無效索引會回傳 `-1`，轉成 `std::size_t(-1)` 傳入 `rows_.at(...)` 在 Qt slot 內拋出 `std::out_of_range` 觸發 `std::terminate()`。
  2. 第 882 行取得 `const auto& row`（指向 `ItemTableModel::rows_` 元素的參考）後，第 893 行呼叫 `menu.exec(...)` 啟動巢狀 Qt 事件迴圈；若期間觸發模型重載，第 897 行存取 `row.id` 即為 Use-After-Free。
- **建議修正**：先檢查 `if (!source.isValid()) return;`，並在 `menu.exec()` 前將 `row.id` 與 `row.state` 以值複製至區域變數。

### 3. Qt slot 內未捕捉例外（`preview_action()`、`export_sequence()`），發生錯誤會直接 `std::terminate()`
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L266)、[L370-L386](../../../ro_studio/src/studio_window.cpp#L370-L386)（`preview_action`）、[L503-L504](../../../ro_studio/src/studio_window.cpp#L503-L504)、[L738-L809](../../../ro_studio/src/studio_window.cpp#L738-L809)（`export_sequence`）
- **現象與原因**：
  - `preview_action()` 直接連接 `valueChanged`，內部的 `actions.at(index)`、`sprite_texture()`、`rasterize()` 拋例外時會逃出 Qt event loop 導致行程直接中止。
  - `export_sequence()` 未以 `try/catch` 包住 `doll_->compose()`／`ro::rasterize()`，且在模態 `QFileDialog::getExistingDirectory()`（第 740 行）關閉後未重新檢查 `doll_` 是否仍有效。
- **建議修正**：於 `preview_action()` 與 `export_sequence()` 加上 `try/catch (const std::exception&)` 回報錯誤訊息，並在資料夾選擇對話框關閉後重新確認 `doll_` 與 `doll_->assets` 狀態。

---

## Medium

### 4. `mount()` 後未清除物品圖示快取也未重繪紙娃娃；切換職業／性別後 `owners_` 與選單狀態過期
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L103-L124)（`mount`）、[L536-L547](../../../ro_studio/src/studio_window.cpp#L536-L547)（`build_paperdoll`）、[ro_studio/src/item_model.cpp](../../../ro_studio/src/item_model.cpp#L123-L128)（`ItemTableModel::data`）
- **現象與原因**：
  - `ItemTableModel::data()` 查不到圖示時會將空的 `QPixmap()` 永久快取進 `icons_`。事後透過 `mount()` 掛載新 GRF 或覆寫資料夾時未清空 `icons_` 且未呼叫 `resolve_doll()`，導致圖示永遠空白、紙娃娃不更新。
  - 切換 `job_` 或 `variant_` 時未重新檢核 `owners_` 並呼叫 `fill_pickers()`，選單可能持續顯示對新職業／性別已不可穿或外觀 ID 改變的舊裝備。
- **建議修正**：為 `ItemTableModel` 增加 `clear_icons()` 並於 `mount()` 呼叫（同時若已載入 `appearance_` 則重跑 `resolve_doll()`）；切換職業或性別時同步更新 `owners_` 與 `fill_pickers()`。

### 5. 動畫計時器 `timer_` 在空動作／靜態姿勢持續空轉、`NaN` 間隔 UB、頭部轉向時紅十字錨點取錯影格
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L624-L664)（`StudioWindow::render_doll`）
- **現象與原因**：
  1. `!doll_`、`actions.empty()`、`frames.empty()` 或 `compose()` 拋例外時皆未呼叫 `timer_->stop()`；站立／坐下等單影格靜態姿勢（`body_frame_count() == 1`）也會不斷重畫同一幀。
  2. `int(action.interval * 24.0f)` 遇 `NaN`/`Inf` 為 UB，遇 `<= 0` 會夾成 `1ms` 造成 1000 FPS 空轉。
  3. 站立／坐下模式（`pose.idle_head_pose == true`）下 `compose_character()` 會依 `pose.head_direction` 選影格，但第 649 行紅十字錨點固定取 `action.frames[frame_ % size]`（永遠是第 0 格），頭部左右轉時十字線位置錯誤。
- **建議修正**：不可播放或單影格時呼叫 `timer_->stop()`；檢查 `std::isfinite(action.interval) && action.interval > 0` 否則回退 `150ms`；錨點計算比照 `compose_character()` 處理 `idle_head_pose`。

### 6. 資源瀏覽器預覽無 `.act` 的 `.spr` 時完全忽略全彩影格
- **位置**：[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L327-L328)、[L374-L377](../../../ro_studio/src/studio_window.cpp#L374-L377)
- **現象與原因**：沒有配對 `.act` 時，`count` 只算 `art.sprite.indexed.size()`，`preview_action()` 也寫死 `true_color = false`，導致全彩影格與純全彩 `.spr` 無法預覽。
- **建議修正**：`count` 改為 `indexed.size() + true_color.size()`，依索引區間切換 `true_color` 旗標與局部索引。

### 7. 多處明顯效能瓶頸（啟動重複建樹、逐格棋盤重畫、逐像素匯出複製、重複解析與過濾）
- **位置**：
  - [ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L116)、[L167](../../../ro_studio/src/studio_window.cpp#L167) 與 [ro_studio/src/main.cpp](../../../ro_studio/src/main.cpp#L46)：每掛載一個 GRF 就呼叫 `refresh_paths()` 重建並排序約 25 萬筆節點的樹狀模型（掛兩個 GRF 就重做兩次）。
  - [ro_studio/src/sprite_canvas.cpp](../../../ro_studio/src/sprite_canvas.cpp#L53-L59)：每次 `paintEvent` 呼叫約 5,500 次 `painter.fillRect()` 畫棋盤格，未改用快取的 24×24 平鋪 `QBrush`。
  - [ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L788-L793)：`export_sequence()` 以 `pixelColor()`/`setPixelColor()` 逐像素複製影像而非 `QPainter::drawImage`（`CompositionMode_Source`）。
  - [ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L1032-L1033)：`equip_item()` 觸發 `valueChanged -> resolve_doll()` 後又手動呼叫第二次 `resolve_doll()`。
  - [ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L905-L907) 與 [ro_studio/src/item_model.cpp](../../../ro_studio/src/item_model.cpp#L82)：`dataChanged` 與 `set_drawable_only` 連續觸發兩次完整 proxy 過濾。
- **建議修正**：批次掛載完畢後再執行一次 `refresh_paths()`；棋盤格改為快取 `QBrush`；匯出改用 `QPainter` 整張繪製；`equip_item()` 設值時先 `QSignalBlocker` 再呼叫單次 `resolve_doll()`；合併過濾失效通知。

### 8. CMake 尋找 `windeployqt` 將可執行檔路徑串接 `/..` 當作目錄提示
- **位置**：[ro_studio/CMakeLists.txt](../../../ro_studio/CMakeLists.txt#L19-L20)
- **現象與原因**：`_qmake` 為 `qmake.exe` 完整檔路徑（或 `NOTFOUND`），`HINTS "${_qmake}/.."` 把檔案路徑當目錄再往上層，在 Windows 檔案系統語意上非標準且可能失效。
- **建議修正**：先判斷 `if(_qmake)`，改用 `cmake_path(GET _qmake PARENT_PATH _qt_bin)` 取得目錄後傳入 `HINTS "${_qt_bin}"`。

---

## Low

### 9. `SpriteCanvas` 水平滾輪誤縮放、非左鍵覆寫拖曳起點、`--screenshot` 忽略存檔失敗、匯出序列未自動建目錄
- **位置**：[ro_studio/src/sprite_canvas.cpp](../../../ro_studio/src/sprite_canvas.cpp#L77-L85)、[ro_studio/src/main.cpp](../../../ro_studio/src/main.cpp#L80-L86)、[ro_studio/src/studio_window.cpp](../../../ro_studio/src/studio_window.cpp#L738-L800)
- **現象與原因**：
  - `wheelEvent` 在 `angleDelta().y() == 0`（水平捲動）時會走 `else` 縮小畫面；`mousePressEvent` 在右鍵／中鍵也會覆寫 `drag_start_`/`pan_start_`。
  - `--screenshot` 忽略 `save()` 回傳值，存檔失敗仍回傳退出碼 `0`。
  - CLI 指定不存在的 `--export-sequence` 目標目錄時未呼叫 `QDir().mkpath(directory)`，全部 PNG 靜默存檔失敗。
- **建議修正**：忽略 `y == 0` 滾輪事件與非左鍵按下；檢查 `save()` 回傳值失敗時回傳非零；匯出前呼叫 `QDir().mkpath(directory)` 並檢查結果。
