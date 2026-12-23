# ro_city

3D 重製地圖：把原版 2.5D 地圖換成在 Blender 裡做的細緻 3D 版。這裡有讀 `.glb` 並用 OpenGL 3.3 畫出來的函式庫 `ro_city`（`ro_client` 也連結它）、檢視器、匯出程式和 Blender 腳本。只換畫面，走路、點擊、NPC 和傳點仍用原版 `.gat`。

| 晚上的里希塔樂鎮 | 白天的夢羅克 |
| --- | --- |
| ![里希塔樂鎮](../docs/images/town_lighthalzen.jpg) | ![夢羅克](../docs/images/town_morocc.jpg) |

## 內容

- `include/ro_city/`：函式庫的公開標頭（`city.hpp`、`renderer.hpp`、`sky.hpp`、`lamp_light.hpp`、`water.hpp`、`river.hpp`、`casters.hpp`、`walk_grid.hpp`）。
- `src/`：函式庫實作：讀 glTF、撒草叢、找燈與水岸、算河流的流向和瀑布、噴水池和水盆的水、燈光、天色、人物影子、OpenGL 繪製。
- `viewer/`：`ro_city_viewer`，獨立視窗，用來檢查、截圖和量效能。
- `export/`：`ro_city_export`，把 GRF 裡的一張地圖寫成 `_original.glb`、`.walk`、`_source.json` 和 `_floor.txt`。
- `blender/`：在 Blender 裡建城、加工模型、調光色、檢查擋路的 Python 腳本，以及 13 座城的手工模型套件。
- `tests/`：`ro_city` 的單元測試。
- `CMakeLists.txt`：下載 SDL3、stb、cgltf（檢視器另外下載 Dear ImGui），建三個目標和測試。

repo 裡沒有做好的地圖，成品含有遊戲原圖，要用使用者自己的資源建。

## 從哪裡開始看

1. `include/ro_city/city.hpp`：`City` 結構和 `load_city()`，不含 OpenGL。
2. `include/ro_city/renderer.hpp`：`Renderer`，呼叫順序是 `draw()` → 畫人物 → `draw_water()` → `draw_weather()`。
3. `viewer/main.cpp`：最簡單的完整用法。
4. client 端的接法在 `ro_client/src/render/map_city.cpp`。

## 怎麼修改

- `RO_BUILD_CITY=ON` 建檢視器和匯出程式；`RO_BUILD_CLIENT=ON` 時只會建 `ro_city` 函式庫和測試。
- 函式庫的新檔加進 `CMakeLists.txt` 的 `add_library(ro_city STATIC ...)`。函式庫不能依賴 `ro_client` 或視窗。
- 座標：`ro_city` 和 `ro_client` 用 1 格＝5 單位、Z 向北；glTF 用 1 格＝1 單位、Z 向南，`load_city()` 負責轉換。

```powershell
cmake --build build --config Release --target ro_city_viewer ro_city_export ro_city_test
ctest --test-dir build -C Release -R "^ro_city$"
```

## 相關文件

- [255 ro_city 設計](../docs/2-dev/25-programs/255-ro-city-design.md)
- [242 3D 重製地圖：使用、建置與驗證](../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [243 3D 城市的日夜、天氣、水面和反鋸齒](../docs/2-dev/24-city/243-sky-and-weather.md)
- [108 命令列參考](../docs/1-guide/108-command-line-reference.md)
