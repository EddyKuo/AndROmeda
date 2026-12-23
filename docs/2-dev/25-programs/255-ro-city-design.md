# 255 ro_city 設計：3D 重製地圖

`ro_city` 把原版 2.5D 地圖換成細緻的 3D 版。這份涵蓋繪圖函式庫 `ro_city`、檢視器 `ro_city_viewer.exe`、匯出程式 `ro_city_export.exe`、Blender 建置腳本，以及從原始地圖到 client 畫面的整條流程。使用和建置指令在 [242](../24-city/242-payon-city-build-and-use.md)，日夜與天氣的操作在 [243](../24-city/243-sky-and-weather.md)。

## 1. 用途與範圍

| 程式 | 用途 |
| --- | --- |
| `ro_city_export` | 把 GRF 裡的一張地圖寫成 Blender 能讀的 `.glb`，另外寫出可走格子和模型清單 |
| `ro_city/blender/*.py` | 在 Blender 裡組裝或加工模型，輸出新的 `.glb`，並檢查有沒有擋到路 |
| `ro_city`（靜態函式庫） | 讀 `.glb`，用 OpenGL 3.3 畫出來，包含影子、水、日夜和天氣 |
| `ro_city_viewer` | 獨立視窗，用來檢查、截圖和量效能 |
| `ro_client` 的 `MapCity` | 在遊戲裡用 3D 版取代原版的地面、模型和水 |

只換畫面。走路、點擊、NPC 和傳點仍然使用原版 `.gat`，伺服器完全不知道 client 畫的是哪一版。repo 裡沒有做好的地圖，因為成品含有遊戲原圖，要用自己的資源建。

## 2. 需求與限制

- 模型位置和高度必須跟原版一致，否則人物會浮空或穿牆。`check_city.py` 逐格檢查。
- 繪圖只能用 OpenGL 3.3 core，跟 `ro_client` 相同。
- 一張地圖可能有上百萬個三角形，讀檔不能卡住遊戲畫面。
- 函式庫不能依賴 `ro_client` 或視窗，檢視器和 client 才能共用。
- Blender 腳本在 Blender 5.3 的背景模式執行，路徑一律給絕對路徑，並設 `PYTHONUTF8=1`。原版模型的檔名是韓文。
- 地圖打包成 `.grf` 時，單一檔案不能超過 256 MiB（`GrfArchive` 的讀取上限）。

## 3. 架構與資料流

```mermaid
flowchart TB
    G["data0.grf、event.grf、data.grf<br/>（可加 HD 材質包）"] --> EX["ro_city_export"]
    EX --> O["地圖_original.glb"]
    EX --> W["地圖.walk"]
    EX --> J["地圖_source.json"]
    PH["Poly Haven CC0 照片"] --> FT["fetch_textures.py"] --> GR["grade_textures.py"] --> MT["made/ 貼圖"]
    MK["make_textures.py"] --> MT
    O --> TP["take_pictures.py"] --> MT
    O --> EP["extract_pictures.py"] --> P["PICTURES＋標記"] --> RP["refine_pictures.py"] --> R["REFINED"]
    O --> BC["build_city.py<br/>手工模型"]
    MT --> BC
    O --> BT["build_town.py<br/>自動加工"]
    P --> BT
    R --> BT
    MT --> BT
    J --> BT
    W --> BT
    BC --> N["地圖.glb"]
    BT --> N
    N --> CK["check_city.py"]
    O --> CK
    W --> CK
    N --> SUN["戶外地圖：<br/>拿掉 ro_sun、ro_lights"]
    SUN --> V["ro_city_viewer"]
    SUN --> PACK["ro_grf_tool pack<br/>city.grf"]
    PACK --> V
    PACK --> C["ro_client --city-dir"]
    SUN --> C
```

### 3.1 為什麼中間要經過 glTF

Blender 看不懂 RSW、GND 和 RSM。寫 Blender 匯入外掛要用 Python 重做一次解析，而 `ro_core` 已經有測試過的 C++ 版本。所以由 C++ 匯出標準的 `.glb`，Blender 用內建的匯入器讀。

成品也用 `.glb`。貼圖、網格和擺放都在同一個檔案裡，一張地圖就是一個檔案。

### 3.2 座標

| 空間 | 單位和方向 |
| --- | --- |
| `ro_city`、`ro_client` | 1 格＝5 單位，X 向東、Y 向上、Z 向北，原點在地圖西南角 |
| glTF | 1 格＝1 單位，Y 向上、Z 向南 |
| Blender | X 向東、Y 向北、Z 向上，由匯入匯出器轉換 |

讀檔時用 `S = diag(5, 5, -5)` 轉換。Z 反向會讓三角形正反面顛倒，所以同時交換頂點順序。不做這一步，牆會只剩背面。

### 3.3 glb 裡的自訂欄位

標準 glTF 沒有「這是水」或「這個會轉」的欄位，所以放在 `extras`。Blender 匯入後會變成自訂屬性，匯出時再寫回來。

| 欄位 | 位置 | 內容 |
| --- | --- | --- |
| `ro_layer` | 物件 | `terrain`、`building`、`foliage`、`water` |
| `ro_source` | 物件 | 對應的原版模型名稱，用來找替換模型 |
| `ro_index` | 物件 | 原版地圖上的第幾個擺放，同一個模型的多個零件靠它歸在一起 |
| `ro_motion` | 物件 | 自己會動的方式 |
| `ro_lamps` | 物件 | 晚上會亮的位置 |
| `ro_springs` | 節點 | 水源 `x y 寬;…`，單位是格，水流的方向從這裡算起 |
| `ro_sun` | 場景 | 經度、緯度、主光源 RGB、環境光 RGB |
| `ro_lights` | 場景 | 地圖放的光源：`x y z r g b 範圍;…`，座標用 glTF 的格 |
| `ro_tint` | 場景 | 戶外光線的顏色 RGB，日夜照常 |
| `ro_day_dim` | 場景 | 白天的光乘上多少；夜裡不變 |
| `ro_day_vivid` | 場景 | 白天的飽和度，1 是不調整；夜裡不變 |
| `ro_own_glow` | 場景 | 有 `ro_sun` 的地圖，燈有多亮（0～1） |
| `ro_floor_light` | 場景 | 原版畫在地面的彩色光，每格一個 RGB |
| `ro_floor_over` | 場景 | 大於 0 時，把 `ro_floor_light` 直接疊在畫好的地面上，白天也看得到；有日夜的城，夜裡只留三成 |
| `ro_tile_color` | 場景 | 原版每格地面的染色 |
| `ro_basin_color` | 場景 | 噴水池和水池的水乘上的顏色 RGB |

從 `ro_tint` 到 `ro_basin_color` 都由 `ro_city/blender/town_light.py` 寫入，各城的設定在同一層的 `town_light.txt`。沒有這些欄位的城，畫面和以前一樣。

**`ro_sun` 會讓地圖變成室內模式。** 讀檔時只要有這個欄位，就固定用原版的光線，背景是黑色，沒有日夜、雲影和天氣。`ro_city_export` 會替每一張地圖寫這兩項，Blender 腳本又會原樣帶進成品，所以戶外地圖建完後必須拿掉，做法有兩種：主城和有設定的城鎮跑 `town_light.py`，它會拿掉這兩項，再照原版地圖補上色調；其他戶外地圖照 [242 §3](../24-city/242-payon-city-build-and-use.md#戶外地圖拿掉室內光源) 的小腳本處理。

## 4. 主要模組與關鍵資料結構

### 4.1 函式庫

| 檔案（`ro_city/`） | 內容 |
| --- | --- |
| `include/ro_city/city.hpp`、`src/city.cpp` | 用 cgltf 讀檔，轉座標，解貼圖，算會動的東西現在的位置 |
| `src/scatter.cpp`、`src/tufts.hpp` | 在草地上撒草叢和小石頭 |
| `src/survey.cpp` | 找出燈和窗戶、把燈分到區塊、算水深和離岸距離 |
| `include/ro_city/sky.hpp`、`src/sky.cpp` | 時刻、天氣預報、光線顏色，不碰 OpenGL |
| `include/ro_city/casters.hpp`、`src/casters.cpp` | 把人物輪廓收進一張圖，給陰影用 |
| `include/ro_city/walk_grid.hpp`、`src/walk_grid.cpp` | 讀 `.walk` |
| `include/ro_city/renderer.hpp`、`src/renderer.cpp`、`src/shader_parts.hpp` | OpenGL 物件、著色器和繪製 |

主要資料：

| 型別 | 內容 |
| --- | --- |
| `City` | 圖片、材質、網格、擺放、草叢、燈、水岸、（室內才有的）`own_light` |
| `Instance` | 用哪個網格、哪一層、矩陣、來源名稱、會不會動 |
| `Motion` | 種類有 `turn`、`swing`、`slide`、`hour`、`minute`、`cloth`、`tied`、`frames` |
| `Lamp` | 位置、範圍、是不是火、窗戶朝哪裡、（地圖光源的）顏色 |
| `Frame` | 一格怎麼畫：矩陣、太陽、天色、霧、雨雪、建築透明範圍、要畫哪幾層 |

`City` 不含 OpenGL，可以在背景執行緒讀完，再交給主執行緒的 `Renderer` 上傳。

### 4.2 繪製順序

呼叫順序固定是 `draw()` → 畫人物等遊戲內容 → `draw_water()` → `draw_weather()`。水要透明地蓋在水底和人物上，雨絲再蓋在最前面。

`draw()` 內部：

1. 從太陽或月亮的方向畫一張 4096×4096 的陰影圖，範圍以人物為中心。中心對齊整個陰影像素，鏡頭移動時影子邊緣才不會抖。
2. 畫天空背景。
3. 依「層、網格、是否鏡射」分組，用 instancing 一次畫完同一種模型。先用包圍球剔除畫面外的物件。
4. 地面依權重圖混合草、土、岩石三種材質，再加上濕地、水窪和積雪。
5. 擋住人物的建築和樹變透明。有 MSAA 時用 alpha to coverage，取樣數不到 2 時改用網點圖樣。
6. 畫燈的光暈。

### 4.3 固定數值

| 項目 | 值 |
| --- | --- |
| 草叢、石頭密度 | 每格 7.5 叢、0.5 顆，亂數種子固定為 7，每次讀檔結果相同 |
| 草叢分塊 | 12 格一塊，整塊一起剔除 |
| 燈的範圍 | 火 95、窗 55 單位 |
| 燈的格子 | 每 20 單位（4 格）一塊，最多 16 盞 |
| 水岸圖格距 | 2.5 單位 |
| 波紋圖 | 256×256，由 70 道波疊成，用 4 種尺寸流動 |
| 雨雪粒子 | 最多 9,000 |
| 一天 | 30 分鐘；5:00～19:00 佔 20 分鐘 |
| 天氣 | 每 10 分鐘抽一次，晴 52%、多雲 22%、雨 16%、霧 10% |
| 沒有指定時刻時 | 9.7（9:42） |

### 4.4 `.walk` 格式

小端序。開頭 4 個位元組是 `WALK`，接著寬、高各一個 u32，上限 4096。之後每格 20 位元組，從西南角往東、再往北：西南、東南、西北、東北四個角的高度（float），最後一個 u32，最低位元是 1 表示可走。高度的單位是 Blender 的格。

### 4.5 匯出程式

`ro_city_export TWRO_DIR MAP OUT_DIR [HD_PACK.grf]` 依序掛載 `data0.grf`、`event.grf`、`data.grf`，有給材質包就掛在最後。輸出三個檔案：

| 檔案 | 內容 |
| --- | --- |
| `<地圖>_original.glb` | 原版地面、模型和水，含原版的動作（`frames` 種類） |
| `<地圖>.walk` | 可走格和高度 |
| `<地圖>_source.json` | 每種模型的路徑、層、三角形數、貼圖、會動的部分和擺放位置，UTF-8 |

模型屬於建築還是植物，依模型所在的資料夾名稱判斷。矩陣含 NaN 的模型會略過。沒有任何地面面的地圖不寫地面模型，否則 Blender 匯入會失敗。

### 4.6 Blender 腳本

所有腳本在 `ro_city/blender/`。標「Blender」的要用 `blender --background --factory-startup --python 腳本 -- 參數` 執行，其餘直接用 Python。

| 腳本 | 執行環境 | 參數 | 用途 |
| --- | --- | --- | --- |
| `fetch_textures.py` | Python | `FOLDER [--record]` | 依 `textures.json` 下載 Poly Haven 的 2k 照片，比對 SHA-256。`--record` 把下載到的檢查碼寫回 `textures.json` |
| `grade_textures.py` | Python | `DOWNLOADS FOLDER` | 把照片調成遊戲的色調 |
| `make_textures.py` | Python＋Pillow | `FOLDER [NAME…]` | 畫瓦片、格子窗、木匾。需要標楷體和微軟正黑體 |
| `take_pictures.py` | Blender | `ORIGINAL.glb FOLDER [NAME…]` | 從原版貼圖裁出招牌、花磚、帆布和樹葉 |
| `build_city.py` | Blender | `SOURCE TEXTURES OUT [--blend FILE] [--town NAME] [--keep-ground] [--keep-plants]` | 用手工模型組城。`--town` 預設取自檔名，兩個 `--keep` 保留原版地面或植物，方便只檢查一部分 |
| `extract_pictures.py` | Python | `SOURCE PICTURES` | 依標記檔取出每張原版貼圖，並複製三個標記檔 |
| `refine_pictures.py` | Blender | `PICTURES TEXTURES OUT [PART OF]` | 加細紋、做法線和夜光圖。`PART OF` 是「第幾份、共幾份」，從 0 開始 |
| `build_town.py` | Blender | `SOURCE PICTURES REFINED TEXTURES OUT [--blend FILE] [--made NAME=SOURCE.json]… [--walk FILE]` | 自動加工整張地圖。`--made` 借用已經手工做好的模型，`--walk` 找出人會站上去的模型，不當成會搖的植物 |
| `town_light.py` | Python | `EXPORT_DIR MAP TOWN.glb OUT.glb [選項]` | 把原版地圖的光色和地磚顏色加回成品，並拿掉 `ro_sun`、`ro_lights`（用 `--own` 的地圖保留）。每座城的選項在 `town_light.txt` |
| `grade_<城>.py` | Python | 看各檔開頭 | 把照片材質調成那座城原版的顏色 |
| `check_city.py` | Blender | `ORIGINAL NEW WALK [--list 12] [--allow 0]` | 檢查擋路和地板高度，超過 `--allow` 格就回傳 1 |
| `preview.py` | Blender | `TEXTURES OUT.png NAME…\|all\|plants [--town payon] [--yaw 25] [--tilt 38] [--columns 0] [--size 1800]` | 只畫指定的模型 |
| `sheet.py` | Blender | `FILE OUT [--match 文字] [--columns 6] [--skip-foliage\|--only-foliage] [--from 0] [--count 36] [--yaw 25]` | 把 `.glb` 裡的模型排成一覽圖 |
| `originals.py` | Blender | `library`、`describe`、`compare` 三個子命令 | 建立原版模型庫、列出尺寸和貼圖、新舊並排比較 |

零件函式在 `builder.py`、`roofs.py`、`walls.py`；斐揚的模型在 `buildings.py`、`props.py`、`plants.py`；其他主城各有自己的套件資料夾（`prontera/`、`izlude/`、`geffen/` 等，見 [ro_city/blender](../../../ro_city/blender/README.md)）；地面在 `ground.py`；自動加工在 `refine.py`。`towns.py` 決定每座城用哪些模組，設環境變數 `RO_TOWN_MODULES=模組1,模組2` 可以只載入其中幾個。它不影響斐揚，斐揚的模組一律全部載入。

`build_town.py` 對每種模型做四件事：把原本想做成圓的地方細分變圓、在牆角和接縫把頂點顏色壓暗、替樹加葉子、把有燈光標記的窗戶和路燈寫成 `ro_lamps`。

### 4.7 client 接法

`ro_client/src/render/map_city.cpp` 的 `MapCity`：

1. 進地圖時找 `<資料夾>/<地圖名>.glb`。`--city-dir` 指到 `.grf` 時，改在包的最上層找，檔名不分大小寫。
2. 用 `std::async` 在背景讀檔，這段時間仍畫原版。
3. 讀完後在主執行緒建立 `Renderer`。上傳貼圖時畫面會停一下。
4. 換地圖時若還沒讀完，把工作先留著。等待它會拖慢下一張地圖；回到同一張地圖時可以接著用。
5. 讀檔失敗時印出原因，繼續用原版。

`--city-dir` 沒給時會自動用 `assets/city` 資料夾，裡面要是一張張的 `.glb`。放在那裡的 `city.grf` 不會被自動找到，打包檔一定要用 `--city-dir` 指定。

`ro_client/src/weather/city_sky.cpp` 處理 `/sky`，並把城市天氣和 client 原有的雨雪連在一起。3D 城市在畫面上時，`ro_client/src/render/render_world.cpp` 至少用 200% 超取樣，由「3D 城市反鋸齒（2x）」控制；開景深時超取樣停用。

## 5. 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 保留原版碰撞 | server 和 client 不必改，任何伺服器都能用。代價是模型不能比原版大太多 |
| 兩種建法 | 14 座主城的主要模型手工重做，品質最好但很慢。其他地圖用原版模型加工，才做得完幾百張 |
| 貼圖標記公開、圖片不公開 | 材質種類和窗戶位置要靠人逐張看，標記只有路徑和種類，不含圖。使用者用自己的資源取出圖片後就能套用 |
| 時刻和天氣只由電腦時鐘算 | 不改協定，時鐘準的 client 看到同一片天空 |
| 日月交換時兩邊都沒有直射光 | 光源方向在這時換邊，沒有影子就看不出跳動 |
| 太陽最低約 24 度 | 光線方向的向上分量不低於 0.44。再低的話影子會長到蓋滿畫面 |
| 燈依區塊分配 | 一個像素最多查 16 盞，整座城的燈就能同時亮。太擠時縮小火光範圍，避免整片過曝 |
| 人物影子用直立的輪廓 | 人物是永遠面向鏡頭的圖。照圖的方向投影，轉鏡頭時影子會變形，所以讓輪廓面向太陽 |
| 打包沿用 GRF | 讀取程式、韓文檔名和大檔支援都已經有，不必多做一種格式 |

## 6. 從零做出來的步驟順序

1. 讓 `ro_core` 能完整載入 RSW、GND、GAT 和 RSM（[252](252-ro-core-design.md)），先用 `ro_map_survey` 掃過全部地圖。
2. 寫 `ro_city_export`，把一張小地圖匯出後在 Blender 打開，確認方向、比例和貼圖都對。
3. 寫 `load_city()` 和最簡單的繪製，用檢視器打開剛才那個原版檔。這時還沒有新模型，正好拿來驗證座標。
4. 加遊戲鏡頭，跟 `ro_client` 同一格的畫面比對。
5. 寫 `check_city.py`。先拿原版比原版，結果應該是 0 格，之後做任何模型都能馬上知道有沒有擋路。
6. 手工做一種房子，從 `preview.py` 看單一模型，再用 `build_city.py` 放進地圖。
7. 接進 `ro_client`，確認人物腳底和地面貼合。
8. 加陰影、植物擺動、水面、遮擋透明。
9. 加日夜、燈光、天氣和人物影子。
10. 累積夠多零件後，才寫 `build_town.py` 處理其他地圖，並建立貼圖標記。

先做 5 再做 6 可以省很多返工。模型做完一整座城才發現擋路，要改的地方會多到難以處理。

## 7. 建置

| 選項 | 預設 | 作用 |
| --- | --- | --- |
| `RO_BUILD_CITY` | `OFF` | 建 `ro_city_viewer`、`ro_city_export` |
| `RO_BUILD_CLIENT` | `OFF` | 建 `ro_client` 時一併建 `ro_city` 函式庫 |

```powershell
cmake -S . -B build -DRO_BUILD_CLIENT=ON -DRO_BUILD_CITY=ON
cmake --build build --config Release --target ro_city_viewer ro_city_export ro_city_test
```

相依套件由 CMake 下載並固定版本：SDL3 3.4.22、stb、cgltf 1.15、Dear ImGui 1.93.1（只有檢視器用）。`ro_city_export` 另外需要 vcpkg 的 `nlohmann_json`。

| 產物 | 位置 |
| --- | --- |
| `ro_city_viewer.exe` | `build/ro_city/Release/`，安裝後也在 `dist/` |
| `ro_city_export.exe` | 只在 `build/ro_city/Release/`，沒有安裝規則 |

Blender 端需要 Blender 5.3 和 Python 加 Pillow。繪製瓦片和木匾時使用 Windows 內建的標楷體與微軟正黑體。

### 7.1 整條流程

1. 用 `ro_city_export` 匯出地圖。
2. 準備 `made/` 貼圖，整個專案只要做一次。
3. 手工城市執行 `build_city.py`；其他地圖執行 `extract_pictures.py`、`refine_pictures.py`、`build_town.py`。
4. 執行 `check_city.py`。
5. 有設定的城鎮用 `town_light.txt` 的選項跑 `town_light.py`；其他戶外地圖拿掉 `ro_sun` 和 `ro_lights`。
6. 用檢視器看成品，跟原版切換比較。
7. 放進 `assets/city/`，或用 `ro_grf_tool pack` 打包後以 `--city-dir` 指定。

每一步的指令在 [242 §3](../24-city/242-payon-city-build-and-use.md#3-自己建出來)。

## 8. 命令列參數

`ro_city_export` 和 `ro_city_viewer` 的完整參數在 [108 命令列參考](../../1-guide/108-command-line-reference.md)，Blender 腳本的參數在 §4.6。

檢視器的幾個預設值和檢查結果有關：

- 開視窗時時間和天氣自動；`--shot`、`--bench` 固定在 9:42 晴天，並且不顯示視窗，數字和圖片才能重複。
- `--aa` 預設 2，先畫兩倍寬高再縮小。
- 開啟中的 `.glb` 被重新匯出時會自動重讀。每 0.5 秒檢查一次修改時間，檔案至少 1 秒沒變才讀，避免讀到寫一半的檔案。
- 檔案參數可以寫成 `city.grf/payon.glb`。
- 回傳值：參數錯誤 2，其他錯誤 1。

## 9. 怎麼驗證

```powershell
ctest --test-dir build -C Release -R "^ro_city$" --output-on-failure
```

`ro_city/tests/city_test.cpp` 自己造小型 `.glb` 和 `.walk`，檢查座標轉換、各種動作的方向、燈的分配、可走格、鏡頭、人物輪廓、時刻與天氣，以及日月交換時沒有影子。

自動測試看不出「好不好看」，所以每張地圖還要做：

1. `check_city.py`：角色高度 0.7～1.9 格之間、周圍 0.4 格內不能碰到新模型，地面高度差不能超過 0.45 格。原版本來就擋住的不算。
2. 檢視器 `--original` 載入原版，按 `Tab` 切換比較。
3. 檢視器 `--walk` 載入可走格，按 `G` 檢查格子是否落在路面上。
4. `--time 21:00` 看夜燈；室內地圖確認背景是黑的，戶外地圖確認會變暗。最後一項可以抓到忘記拿掉 `ro_sun` 的地圖。
5. `--bench 600` 量每格時間。
6. 連線走一遍，確認人物、影子和 NPC 位置。

## 10. 已知限制

- 沒有跑 `town_light.py` 的戶外地圖，要另外拿掉 `ro_sun`、`ro_lights`，`build_city.py` 和 `build_town.py` 沒有這個選項。
- 讀檔在背景，上傳顯示卡在主執行緒，完成那一刻畫面會停頓。
- 夜燈不投射影子，光會穿過牆。
- 人物影子比動作晚一格。用 GR2 模型顯示的單位沒有太陽影子。
- 沒有畫太陽、月亮和星星。
- 小地圖仍使用原版圖片。
- 資源檔裡沒有的地圖做不出來。
- 檢視器的中文字型固定用 Windows 的微軟正黑體；其他系統的顯示結果沒有查到驗證紀錄。
