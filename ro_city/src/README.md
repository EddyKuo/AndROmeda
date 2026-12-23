# ro_city/src

`ro_city` 靜態函式庫的實作。

## 內容

- `city.cpp`：用 cgltf 讀 `.glb`、轉座標（同時交換頂點順序）、解貼圖、算會動的物件現在的位置。
- `scatter.cpp`／`scatter.hpp`：依地面權重在草地撒草叢、在泥土撒小石頭；亂數種子固定，同一張地圖每次結果相同。
- `tufts.hpp`：草叢和石頭的網格與著色器，只給 `renderer.cpp` 用。
- `survey.cpp`／`survey.hpp`：讀檔時找出燈和窗戶、分配到區塊，算水深、離岸距離、水流和瀑布的落點。
- `river.cpp`：算河水的流向和流速，從源頭找出瀑布往下流的路徑。
- `water.cpp`：找出噴水池、水盆和水桶的水面，算溢水、水花、漣漪和倒影。
- `sky.cpp`：時刻、天氣和光線顏色。
- `casters.cpp`：人物輪廓圖，給陰影用。
- `walk_grid.cpp`：讀 `.walk`。
- `renderer.cpp`：OpenGL 物件、著色器和繪製（陰影圖、天空、instancing、地面材質混合、遮擋透明、燈的光暈、水、雨雪）。
- `shader_parts.hpp`：多個著色器共用的 GLSL 片段：雜訊、天空和雲、燈光、地面染色、漣漪、色調。
- `water_shaders.hpp`：水的著色器：河流、池塘和護城河，瀑布，噴水池和水盆，溢水，水花和水霧。

## 從哪裡開始看

`city.cpp` 的 `load_city()` → `renderer.cpp` 的 `Renderer::draw()`。固定數值（草叢密度、燈的範圍、一天 30 分鐘、天氣機率）整理在 255 §4.3。

## 怎麼修改

- 新 `.cpp` 或內部標頭要加進 `../CMakeLists.txt` 的 `add_library(ro_city STATIC ...)`。
- cgltf 和 stb 只在這個目標內使用（`SYSTEM PRIVATE`），不要把它們的型別放進公開標頭。
- 讀檔可能在背景執行緒，`city.cpp`、`scatter.cpp`、`survey.cpp`、`river.cpp`、`water.cpp`、`sky.cpp` 不呼叫 OpenGL；GL 只在 `renderer.cpp`。
- 測試在 `../tests/city_test.cpp`，CTest 名稱 `ro_city`。

```powershell
cmake --build build --config Release --target ro_city_test
ctest --test-dir build -C Release -R "^ro_city$"
```

## 相關文件

- [255 ro_city 設計](../../docs/2-dev/25-programs/255-ro-city-design.md)
- [243 3D 城市的日夜、天氣、水面和反鋸齒](../../docs/2-dev/24-city/243-sky-and-weather.md)
