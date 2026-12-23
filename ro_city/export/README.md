# ro_city/export

`ro_city_export`：把 GRF 裡的一張原版地圖寫成 Blender 和 `ro_city_viewer` 都能開的檔案。

## 內容

- `main.cpp`：`ro_city_export TWRO_DIR MAP OUT_DIR [HD_PACK.grf]`。依序掛載 `data0.grf`、`event.grf`、`data.grf`，有給 HD 材質包就掛在最後，輸出：
  - `<地圖>_original.glb`：原版地面、模型和水，含原版動作。
  - `<地圖>.walk`：可走格和高度。
  - `<地圖>_source.json`：每種模型的路徑、層、三角形數、貼圖和擺放位置。
  - `<地圖>_floor.txt`：每格地面上畫的彩色光和地面的染色，給 `../blender/town_light.py` 用。

模型屬於建築還是植物，依模型所在的資料夾判斷。輸入的 GRF 由使用者自己準備。

## 從哪裡開始看

`main.cpp` 開頭的說明 → `main()`，輸出順序跟上面的清單對照著看。

## 怎麼修改

- 只在 `RO_BUILD_CITY=ON` 時建置，需要 vcpkg 的 `nlohmann_json`；沒有安裝規則，執行檔只在建置資料夾。
- `.glb` 的自訂欄位（`ro_layer`、`ro_source`、`ro_index`、`ro_motion`、`ro_sun`、`ro_lights`）要跟 `../src/city.cpp` 和 `../blender/` 的腳本一致。
- `<地圖>_floor.txt` 由 `../blender/town_light.py` 讀，改格式時兩邊一起改。
- `.walk` 格式寫在 `../include/ro_city/walk_grid.hpp`，改格式時讀寫兩邊一起改。

```powershell
cmake --build build --config Release --target ro_city_export
```

## 相關文件

- [255 ro_city 設計 §4.5](../../docs/2-dev/25-programs/255-ro-city-design.md)
- [242 3D 重製地圖：使用、建置與驗證](../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [108 命令列參考](../../docs/1-guide/108-command-line-reference.md)
