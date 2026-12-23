# ro_city/include/ro_city

`ro_city` 的公開 API。`ro_client`（`render/map_city.cpp`、`weather/city_sky.cpp`）、`ro_city_viewer` 和 `ro_city_test` 都從這裡引用。

## 內容

- `city.hpp`：`City`、`Instance`、`Motion`、`Lamp` 等資料結構和 `load_city()`。從一個 `.glb` 讀出網格、材質、擺放、草叢、燈、水岸和瀑布，不含 OpenGL，可在背景執行緒讀。
- `renderer.hpp`：`Renderer` 和每格的 `Frame`（矩陣、太陽、天色、霧、雨雪、要畫哪幾層），用 OpenGL 3.3 core 畫 `City`，整個生命週期都需要有效的 GL context。
- `sky.hpp`：時刻、天氣預報和光線顏色，不碰 OpenGL。
- `lamp_light.hpp`：燈光的規則：`lamp_falloff()` 是隨距離減弱的程度，`lamp_cone()` 讓路燈往下照，`LampKind` 列出窗戶、火焰、彩色燈、玻璃燈、紙窗、燈籠、炭火、蠟燭各自的顏色、大小和照射距離，`ShadowLayers` 分配哪些燈有影子。`shader_parts.hpp` 的著色器用同一組數字。
- `water.hpp`：噴水池、水盆和水桶裡的水：`find_basins()` 找出水面，`find_spills()` 找出上層溢到下層的水，另外有水花、漣漪和倒影用的鏡像矩陣。
- `river.hpp`：河流和瀑布：`current()` 依水深和出入口算出每格的流向和流速（池塘和護城河沒有水流），`fall_from()` 從源頭 `ro_springs` 沿最低處找出瀑布的路徑，`run_down()` 算水沿路的速度。
- `casters.hpp`：把一格畫面裡所有人物的輪廓排進一張圖，給陰影用。
- `walk_grid.hpp`：讀 `ro_city_export` 寫的 `<地圖>.walk`（`WALK`、寬、高，接著每格四角高度和可走旗標）。

## 從哪裡開始看

`city.hpp` 開頭的座標說明 → `City` → `renderer.hpp` 的 `Renderer::draw()` 系列。

## 怎麼修改

- 對應的實作在 `../../src/`，新 `.cpp` 要加進 `../../CMakeLists.txt` 的 `add_library(ro_city STATIC ...)`。
- 除了 `renderer.hpp`，其他標頭保持不含 OpenGL，測試才能不開視窗執行。
- `.glb` 的自訂欄位（`ro_layer`、`ro_source`、`ro_motion`、`ro_lamps`、`ro_springs`、`ro_sun`、`ro_lights`、`ro_tint`、`ro_floor_light`、`ro_floor_over`、`ro_tile_color`、`ro_day_dim`、`ro_day_vivid`、`ro_own_glow`、`ro_basin_color` 等）由 Blender 腳本寫入、`load_city()` 讀取，改欄位時兩邊一起改。
- 改完跑 `ctest --test-dir build -C Release -R "^ro_city$"`。

## 相關文件

- [255 ro_city 設計 §3.3、§4](../../../docs/2-dev/25-programs/255-ro-city-design.md)
- [243 3D 城市的日夜、天氣、水面和反鋸齒](../../../docs/2-dev/24-city/243-sky-and-weather.md)
