# 26 Blender 3D 地圖重製與 `.glb`／`.gat` 資源管線規劃

日期：2026-12-09

關聯文件：[28 自研 C# 後端伺服器規劃](28-csharp-server-and-roadmap.md) · [27 HD-2D 視覺與動態鏡頭規劃](27-hd2d-camera-and-postprocess.md) · [HD 材質包](../development/hd-texture-pack.md) · [程式碼目錄結構](../development/source-layout.md) · [06 Blender 地圖早期評估](../research/foundations/06-3d-maps-blender.md) · [07 素材重建研究](../research/foundations/07-rebuild-with-ro-assets.md) · [03 檔案格式對照](../research/client-research/03-file-formats.md) · [04 素材授權邊界](../research/foundations/04-new-game-assets-legal.md)

---

## 0. 背景與定位

原版 RO 一張地圖拆成四種二十年前的專用格式：`.gnd`（方塊地表與每格 `8×8` 低解析 Lightmap）、`.rsm`／`.rsm2`（無頂點法線的 3ds Max 剛體節點模型）、`.rsw`（物件擺放、光源與水位）及 `.gat`（2D 行走與高度格）。傳統製圖工具 BrowEdit 操作老舊且受限於方塊地形，難以製作現代箱庭關卡。

本規劃建立一條**以 Blender 為核心、沿用既有 RO 貼圖與模型積木、匯出標準 glTF 2.0（`.glb`）並自動同步產出 `.gat` 行走格**的新地圖管線。2026-12-09 本機 macOS 實測已安裝 `/Applications/Blender.app`（版本 `5.3.0`），可直接執行無頭 `bpy` 匯出腳本與 Blender 5.1+ MCP 工具鏈。

---

## 1. 實作的效果

完成後在開發流程與遊戲畫面會達到以下四項效果：

1. **自由 3D 箱庭造型與 Cycles 全局光影**：
   不再受 `.gnd` 方格地形限制，可在 Blender 製作圓滑坡道、雙層拱橋（視覺立體層次）、懸崖與室內外街景，並用 Blender Cycles 光線追蹤把柔和天光環境遮蔽（AO）、屋簷陰影與街燈暖光直接烘焙進 `.glb` 的高解析 Lightmap，執行期不必耗費即時光追算力。
2. **既有 RO 建築與貼圖變身「樂高積木庫」**：
   把 `assets/twro/*.grf` 裡數千個現成 `.rsm`／`.rsm2` 房屋、櫻花樹、路燈、攤販與去背貼圖批次轉入 Blender Asset Browser（資產瀏覽器），從側邊欄拖拉既有建築就能快速拼出風格一致的新城鎮，也能隨時混搭 AI 4x 高清化後的 `.png` 貼圖或 CC0 原創素材。
3. **保留全部 RO 原生互動體驗（遮擋淡出、泡水、小地圖、風車動畫）**：
   - 角色走到大樹或房屋後方時，只有擋住鏡頭的那棟建築單獨變成半透明（`OccluderFade`），地板不會跟著變透明。
   - 角色踩進淺水池時，水面正確覆蓋在角色腳踝上方，不會整個人浮在水面貼圖上。
   - 風車葉片、招牌搖擺等節點動畫照常運轉；右上角 `MiniMap` 自動顯示該地圖的正交俯視圖。
4. **新舊地圖無縫並存，後端 Server 零修改**：
   - `ro_client` 進入地圖 `<map>` 時，有 `<map>.glb` 就走新渲染管線，沒有就照舊讀 GRF 內的 `<map>.rsw`／`.gnd`／`.rsm`，不必一次重做上千張舊地圖。
   - Blender 匯出時自動由光線投射（Raycast）產出標準 `<map>.gat`，因此未來的 **C# Server**（或現有 `rAthena`）以及 `ro_client` 的滑鼠點地綠框、角色站立高度內插與 A* 尋路，**一行程式碼都不用為新地圖特例修改**。

---

## 2. 實作的方法

### 2.1 既有資源轉入 Blender：自建 `ro_map_to_gltf`（取代舊外掛限制）

社群雖有 Blender 匯入外掛 `cmbasnett/io_scene_rsw`，但 2026-12-09 網路查證該外掛不支援新版 `RSM 2.2 / 2.3`（`.rsm2`）。相對地，本專案 `ro_core` 已完整解決所有格式細節（原始碼查證）：
- `ro_core/src/rsm.cpp` 與 `ro_core/src/rsm_pose.cpp` 已支援 `RSM 1.1`～`1.6` 與 `2.2`～`2.3` 的父子階層矩陣與新舊版 Pivot 對齊差異。
- `ro_core/src/rsm_mesh.cpp` 已實作依 `shading` 與三角形 `smoothing` 群組現場計算頂點法線。
- `ro_core/src/texture.cpp` 已處理 `.bmp` 的 `BmpTransparency::magenta_key`（洋紅色 `#FF00FF` 轉透明）。

因此直接在 `tools/` 新增一支輕量 CLI 工具 **`ro_map_to_gltf`**：
- **單一模型模式**：輸入 `data/model/**.rsm`（或批次目錄），輸出標準 `.glb`（含算好的頂點法線、UV 與節點階層）及去背 `.png` 貼圖。去背時對 `Alpha == 0` 像素做 2～4 px **邊緣色彩外擴（Alpha Bleed / Color Dilation）**，防止在 Blender 或 Mipmap 縮小時滲出洋紅紫邊。
- **整張地圖模式**：呼叫 `ro::load_map_scene`（`ro_core/include/ro/map_scene.hpp`），把現有地圖的 `Terrain` 與各個 `SceneModel` 節點整張匯出成 `.gltf`／`.glb`，可直接放進 Blender `5.3.0` 改建。

### 2.2 Blender 建模規範（比例尺、座標系與三層 Collection）

對照 `ro_client/src/world/world.hpp`（第 27 行 `cell_size = 5`）與 `ro_client/src/render/map_renderer.hpp`（世界空間定義：`X 朝東、Y 朝上、Z 朝北`，西南角為原點，1 個 GAT 格 = `5.0` world units），Blender 場景統一遵守以下四條規則：

| 項目 | Blender 內設定 | 匯出／載入轉換規則 | 對應的 `ro_client` 機制 |
| --- | --- | --- | --- |
| **比例尺與原點** | `1 m（1 Blender 格）= 1 個 RO 走路格`；地圖西南角對齊 `(0, 0, 0)`，向 `+X`（東）與 `-Y`（北，Blender Z-up 下對應 glTF `-Z`／RO `+Z` 需注意鏡像對齊）延伸 | glTF 2.0 自動將 Blender `Z-up` 轉為 `Y-up`；匯出腳本將座標乘上 `5.0` 並對齊西南角 `(0, 0)` 至東北角 `(5W, 5H)` | 與 `Camera` 距離（`400`）、`vertical_fov = 15°` 及角色 `sprite_scale` 身高比例 100% 吻合 |
| **`Terrain` Collection** | 地面、道路、橋面、山壁網格 | 匯出時標記節點自訂屬性 `ro_layer = "terrain"` | 寫入深度、正常受光與 Lightmap，**不參與**遮擋半透明淡出 |
| **`Occluders` Collection** | 每棟房屋、每棵大樹、高牆維持**獨立 Object**（不可把所有房子 `Ctrl+J` 合併成單一 Mesh；重複樹木用 `Alt+D` Linked Duplicate 共用 Mesh） | 每個 Object 成為 `.glb` 內一個獨立 Node，標記 `ro_layer = "occluder"` | `ro_client/src/render/map_occluder_fade.hpp` 依各 Node 世界包圍盒判斷是否擋在鏡頭與主角之間，單獨將該棟建築降為半透明 |
| **`Water` Collection** | 水池、河流、海岸平面網格 | 標記 `ro_layer = "water"` | 不在階段 1 畫，改在 `ClientApp::render_water()`（階段 5，即角色立牌畫完之後）才開啟混合繪製，確保涉水角色下半身泡在水面下 |

- **可選輔助層 `Collision`（不匯出進 `.glb`）**：用於擺放隱形空氣牆，或標記矮欄杆／懸崖為 `ro_cell_type = 5`（不可行走，但弓箭與魔法視線可穿過）。
- **坡度規範（防 2D 立牌穿模）**：由於 2D 紙娃娃是面向鏡頭的平面 Quad，可行走坡道斜率建議控制在 `30°` 以內或做成階梯，配合 `MapRenderer::set_depth_pull` 避免角色紙牌左右底角切入陡坡。
- **Lightmap UV 規範**：使用 Cycles 烘焙光影時，`TEXCOORD_0` 放漫射貼圖 UV，`TEXCOORD_1` 放不重疊的 Lightmap UV，烘焙貼圖存成單張 PNG 嵌入或隨附於 `.glb`。

### 2.3 Blender 一鍵三輸出腳本：`tools/blender_export_map.py`

以 `blender --background <map>.blend --python tools/blender_export_map.py -- --out <dir>/<map>` 執行，一次產出三個檔案：

1. **`<map>.glb`（3D 視覺場景）**：
   過濾掉 `Collision` 輔助層，將 `Terrain`、`Occluders`、`Water` 連同 `ro_layer` extras、兩組 UV、材質貼圖與節點 TRS 關鍵影格動畫匯出為二進位 `.glb`。
2. **`<map>.gat`（自動 Raycast 行走高度表）**：
   依場景設定的地圖格數 $W \times H$，對每個格子 $(x, y)$ 從高空（$Z = +500\text{ m}$）向 $-Z$ 對可見與 `Collision` 網格做 `scene.ray_cast`：
   - 取四角（SW、SE、NW、NE）命中高度換算為 `.gat` 檔案高度值（對照 `ro_core/src/gat.cpp` 的高度正負號慣例，確保 `GatMap::height_at` 回傳正確的 `Y-up` 世界高度）。
   - 依中心與四角命中物件決定 `uint32_t terrain`：
     - 命中 `Collision` 指定型別（如 `1` 牆壁、`5` 可遠攻不可走）$\rightarrow$ 直接採用該型別；
     - 命中 `Occluders`（屋頂／牆體）、未命中任何地板、或表面法線與垂直軸夾角 $> 45^\circ$ $\rightarrow$ `terrain = 1`（不可走）；
     - 命中 `Terrain` 可走表面 $\rightarrow$ `terrain = 0`（可走）。
   - 以 `"GRAT"` 檔頭與版本 `1.2`（`0x01, 0x02`）寫出標準 `.gat` 二進位檔。
3. **`<map>_minimap.png`（自動俯視小地圖）**：
   腳本暫時在 $(W/2, H/2, +300)$ 建立一台正往下看的正交相機（`cam.type = 'ORTHO'`，`cam.ortho_scale = max(W, H)`），關閉透視變形渲染一張 `512×512` 透明底 PNG，輸出至覆蓋目錄的 `data/texture/유저인터페이스/map/<map>.png`（擴充 `ro_client/src/ui/minimap.cpp` 在找不到 `.bmp` 時讀取同名 `.png`／`.webp`）。

### 2.4 `ro_core` 與 `ro_client` 載入器對接

這套設計讓引擎改動極小，甚至能直接共用現有 `MapRenderer` 的 OpenGL 3.3 Shader：

1. **新增輕量依賴**：
   - 以 `FetchContent`（或單檔 vendor）引入 header-only 的 **`cgltf.h`**（解析 `.glb` JSON 與 binary buffer）及 `stb` 倉庫內現成的 **`stb_image.h`**（注意 `ro_client/CMakeLists.txt` 第 22–25 行**已經下載了整個 `stb` repo**，連新下載都不用，直接 `#include <stb_image.h>` 即可解碼 `.png` 貼圖！）。
2. **擴充 `ro::read_map_texture`（`ro_core/src/texture.cpp`、`ro_core/include/ro/texture_hd.hpp`）**：
   - 現有 `ro_core` 已支援 `.bmp`、`.tga` 與 HD 材質包的 `.webp`（`libwebp`，見 [hd-texture-pack.md](../development/hd-texture-pack.md)）；再補上 `.png`（含 `.glb` 內嵌記憶體區塊的 PNG／WebP bytes）。
3. **`World` 地圖載入分流（`ro_client/src/world/world.hpp` / `world.cpp`）**：
   - `enter(world, files, name)` 先檢查 `files` 是否存在 `data/<name>.glb`：
     - **不存在**：維持現狀呼叫 `ro::load_map_scene(files, "data/" + name + ".rsw")`。
     - **存在**：只用 `ro::GatMap` 讀取 `data/<name>.gat` 填入 `MapScene::altitude`，接著以新模組 `ro_client/src/render/glb_scene.hpp/.cpp` 解析 `data/<name>.glb`。
4. **直接匯入 `MapRenderer` 現有 16-float 頂點管線（`ro_client/src/render/map_renderer.cpp`）**：
   - 看 `map_renderer.cpp` 第 23–34 行，現有頂點格式已經是 `position(3) + uv(2) + color(4) + normal(3) + lightmap_uv(2) + tile_uv(2)`（共 16 個 `float`），且 Fragment Shader（第 80–108 行）已內建漫射貼圖、方向光 `N·L`、`u_lightmap` 疊加、`occluder_fade`、Alpha-to-Coverage 與遠景 `fog_amount`！
   - 因此 `.glb` 的 `Terrain` 與 `Occluders` 頂點可直接轉填進同一種 16-float VBO（`TEXCOORD_0` 填 `a_uv`、`TEXCOORD_1` 填 `a_lightmap`），**直接重用整套 `MapRenderer` 繪製、遮擋半透明與霧氣管線**，也會自動吃進 [27 號文件](27-hd2d-camera-and-postprocess.md) 的 HD-2D 景深與光暈。

---

## 3. 實作的步驟

按以下五個步驟推進，每一步都能在 macOS／Windows 獨立驗收：

### Step 1：開通 `ro_core` 的 `.png` 貼圖讀取
- **修改位置**：`ro_core/include/ro/texture.hpp`、`ro_core/src/texture.cpp`、`ro_core/tests/texture_test.cpp`（將 `stb` 的 `stb_image.h` 路徑提供給 `ro_core` 或獨立單檔解碼）。
- **做法**：實作 `ro::read_png(bytes)`，並在 `ro::read_map_texture(path, bytes)` 遇到 `.png` 副檔名（以及在 VFS 查找 `.bmp` 貼圖時若同路徑存在 `.png` 覆蓋檔）優先使用 PNG 解碼。
- **驗收**：新增 PNG 單元測試，`ctest --test-dir build -R ro_texture` 通過；把一張測試地板貼圖換成 4x 高清 `.png` 放入覆蓋目錄，開 `ro_client --map prontera` 確認地面正常顯示高清貼圖。

### Step 2：建立 `ro_map_to_gltf` 匯出工具與 Blender 積木庫
- **新增位置**：`tools/src/map_to_gltf.cpp`、`tools/CMakeLists.txt`（選項 `RO_BUILD_MAP_EXPORT`，遵循 [程式碼目錄結構](../development/source-layout.md)）。
- **做法**：讀取 `assets/twro/*.grf`（或 `assets/hd/*.grf` 高清貼圖包）內的指定 `.rsm`／`.rsm2` 或 `.rsw`，呼叫 `ro_core` 計算好的網格與法線，將貼圖做 `#FF00FF` 去背＋Alpha Bleed 存為 `.png`，寫出標準 `.glb`。
- **驗收**：匯出普隆德拉的噴水池、房屋、路燈與斐揚的樹共 10 個模型，在 macOS 的 Blender `5.3.0` 匯入確認貼圖透明邊緣乾淨、無紫邊、方向與法線正確。

### Step 3：撰寫 Blender 一鍵匯出腳本 `tools/blender_export_map.py`
- **新增位置**：`tools/datagen/blender_export_map.py`。
- **做法**：用 `bpy` 建立一張 `60×60` 格的原型測試地圖 `test_plaza.blend`（含高低石階廣場、`Terrain`／`Occluders` 兩棟積木房屋與幾棵樹、`Water` 小水池、Cycles 烘焙 Lightmap），實作匯出腳本一次輸出 `test_plaza.glb`、`test_plaza.gat` 與 `test_plaza_minimap.png`。
- **驗收**：執行無頭指令 `/Applications/Blender.app/Contents/MacOS/Blender --background test_plaza.blend --python tools/blender_export_map.py` 成功產出三檔；用 `ro_core` 測試程式載入 `test_plaza.gat`，確認房屋位置為不可走（`!walkable()`）、石階高度遞增且兩點間 `find_path` 尋路繞過房屋。

### Step 4：`ro_client` 串接 `cgltf` 渲染 `.glb` 地圖
- **新增／修改位置**：`ro_client/CMakeLists.txt`（FetchContent `cgltf`）、`ro_client/src/render/glb_scene.hpp/.cpp`、`ro_client/src/world/world.cpp`、`ro_client/src/render/map_renderer.hpp/.cpp`、`ro_client/src/ui/minimap.cpp`。
- **做法**：偵測到 `data/<map>.glb` 時走 glTF 載入，將 `Terrain`、`Occluders`（含選用的 TRS 節點旋轉動畫）與 `Water` 分別送入 `MapRenderer` 對應批次，並支援讀取 PNG 小地圖。
- **驗收**：執行 `./dist/ro_client assets/custom_maps assets/twro/data0.grf assets/twro/data.grf --map test_plaza`，驗證：① 角色可在廣場與石階正確上下行走且無法穿過房屋；② 走到房屋後面時該房屋自動半透明淡出；③ 踩入水池下半身泡在水下；④ 右上角小地圖位置與玩家游標同步。

### Step 5：連線 Server 對接驗證
- **做法**：將 `test_plaza.gat` 掛入後端伺服器（初期可用測試服 `mapcache`，後續直接給自研 **C# Server** 的 `GatLoader` 讀取），放一個傳送 NPC 從 `prontera` 傳入 `test_plaza` 並配置幾隻波利刷怪點。
- **驗收**：雙開 `ro_client --online` 一同傳送進入 `test_plaza`，確認多人移動同步、怪物 A* 追擊、隔矮欄杆遠程攻擊判定均與原版地圖行為一致。
