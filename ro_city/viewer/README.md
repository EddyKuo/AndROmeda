# ro_city/viewer

`ro_city_viewer`：用 `ro_client` 的鏡頭在獨立視窗顯示一張 3D 城市，用來檢查、截圖、跟原版比較和量效能。面板用 Dear ImGui 畫。

## 內容

- `main.cpp`：命令列、視窗、面板和主迴圈。城市檔可以寫成 `city.grf/payon.glb`，從打包檔裡讀。開啟中的 `.glb` 被重新匯出時會自動重讀。
- `viewer_math.hpp`：跟 `ro_client` 相同的鏡頭算法，`ro_city_test` 也引用它。

常用參數：`--original`（載入原版，按 `Tab` 切換）、`--walk`（載入可走格，按 `G` 顯示）、`--view game|top|free`、`--cell`、`--time`、`--weather`、`--shot`、`--bench`、`--aa`；`--no-shadows`、`--no-lamp-shadows` 分別關掉影子和燈的影子，用來比較效能。`--shot` 和 `--bench` 固定在 9:42 晴天、不顯示視窗，結果可以重複。其他參數見 108 §9。

## 從哪裡開始看

`main.cpp` 解析命令列的部分 → 主迴圈；鏡頭看 `viewer_math.hpp`。

## 怎麼修改

- 只在 `RO_BUILD_CITY=ON` 時建置；新檔加進 `../CMakeLists.txt` 的 `add_executable(ro_city_viewer ...)`。
- 鏡頭要跟遊戲畫面一致，改 `viewer_math.hpp` 前先對照 `ro_client` 的 `Camera`，改完跑 `ctest --test-dir build -C Release -R "^ro_city$"`。

```powershell
cmake --build build --config Release --target ro_city_viewer
```

## 相關文件

- [108 命令列參考](../../docs/1-guide/108-command-line-reference.md)
- [242 3D 重製地圖：使用、建置與驗證](../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../docs/2-dev/25-programs/255-ro-city-design.md)
