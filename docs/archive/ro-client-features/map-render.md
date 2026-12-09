# map-render 交接：RSM 動畫、水面、霧、腳下陰影、遮擋淡出

分支 `feature/ro-client-map-render`。補的是 `docs/project/11-ro-core-progress.md` 第 4 點「`ro_client` 第一版沒做的部分」裡跟地圖繪製有關的五項。技能特效、音效、連線、UI 視窗都沒有動。

## 做了什麼

| 項目 | 新檔案 | 對照的 roBrowserLegacy |
|------|--------|------------------------|
| RSM 模型動畫 | `ro_client/src/render/map_model_animation.cpp` | `src/Renderer/Map/AnimatedModels.js`、`src/Loaders/MapLoader.js` `compileModels`、`src/Loaders/Model.js` `hasAnimation` |
| 水面波動＋水紋貼圖 | `ro_client/src/render/map_water.cpp/.hpp` | `src/Renderer/Map/Water.js`、`Water.vs`、`Water.fs`、`src/Loaders/MapLoader.js` `loadGroundTextures`、`src/Loaders/World.js` |
| 霧 | `ro_client/src/render/map_fog.cpp/.hpp` | `src/DB/Map/MapDatabase.js` `parseFogEntry`、`src/DB/Loaders/TableLoader.js` `loadTable`、`src/Renderer/MapRenderer.js` `onMapComplete`、`src/Renderer/Map/Ground.fs` |
| 角色腳下陰影 | `ro_client/src/render/entity_shadow.cpp/.hpp` | `src/Renderer/Entity/EntityRender.js` `renderEntity`、`src/Renderer/Entity/EntityView.js`、`src/DB/Monsters/ShadowTable.js` |
| 建築遮擋（see-through） | `ro_client/src/render/map_occluder_fade.cpp/.hpp` | `src/Renderer/Map/OccluderFade.js`、`src/Renderer/Effects/Shaders/GLSL/OccluderFade.glsl`、`src/Preferences/Graphics.js` |

既有檔案只動了接點：

- `ro_client/src/render/map_renderer.cpp/.hpp`：shader 加上霧和 occluder 的 uniform（`v_eye_depth`、`v_world`）；模型網格改由 `build_model` 產生；拿掉舊的平面水；新增 `draw_water`、`draw_faded`、`draw_shadow`、`advance`、`set_time`、`set_map_fog`、`set_fog_enabled`、`set_occluder_fade`。`draw_billboard` 改成呼叫私有的 `billboard(..., depth_write)`。
- `ro_client/src/app/main.cpp`：四個新選項；`enter()` 載入霧並印出統計；每格先 `advance(ms)` 再 `draw`；角色迴圈在 `draw_doll` 前畫陰影；`draw_cart()` 之後呼叫 `draw_water`、`draw_faded`。
- `ro_client/src/render/gl.hpp`：多載入 `glDeleteProgram` 和 query 系列（`glGenQueries`、`glBeginQuery`、`glEndQuery`、`glGetQueryObjectuiv`、`glDeleteQueries`）。
- `ro_client/CMakeLists.txt`：加入新檔。

### 1. RSM 模型動畫

- 判定方式照 `Model.js` `hasAnimation`：任一節點有旋轉、位移或縮放 key frame，就算動畫模型。其餘模型跟以前一樣只建一次網格（時間 0）。
- 動畫模型每隔 `1000 / (fps / 1.14)` ms 重新取一次姿勢，`fps` 用 RSM2 檔頭的 `frames_per_second`，沒有就用 30（`AnimatedModels.js` `updateModelBuffer`、`add` 的 `fps: modelData.frameRatePerSecond || 30`）。重新取姿勢時，在 CPU 用 ro_core 的 `sample_rsm` + `build_rsm_mesh` 重建頂點，再 `glBufferData` 整段上傳。roBrowserLegacy 的做法是把節點矩陣放進 matrix texture，交給 GPU 套用。推論：兩種做法算出的姿勢相同，差在效能；這裡先用寫起來簡單的 CPU 版。
- 時間換算：`sample_rsm(model, rsm_time_from_ms(model, t), loop=true)`。**跟 roBrowserLegacy 的差異**：`AnimatedModels.js` 直接把 `tick % animLen` 當 key frame 單位使用，RSM2 也沒有乘 fps（`Model.js` `loadRsm2` 的註解寫 `frameNum in RSM2`）。`ro_core` 的 `rsm_time_from_ms` 依 Korangar 把 RSM2 的毫秒換成影格（見 `ro_core/src/rsm_pose.cpp`）。舊版 RSM（1.x）的 key 本來就是毫秒，兩邊結果相同。這次測的地圖全是 1.4 版 RSM，沒有測到 RSM2。
- `duration` 為 0 時，roBrowserLegacy 會用最大 key frame + 1 當長度；`sample_rsm` 遇到 duration 0 則不循環，停在最後一格。這部分沒有改。
- 沒有用到 RSW 擺放資料裡的 `animation`、`animation_speed`（`SceneModel`）。roBrowserLegacy 的 `World.js` 有讀 `animType`、`animSpeed`，但 `AnimatedModels.js` 沒有使用。

### 2. 水面

- 網格沿用 `ro::build_water`（已經依 GND water zone 分區，水位與浪高用原始值）。每個區域用自己的設定，分開畫。roBrowserLegacy 整張圖只用一組 `world.water`。
- 頂點起伏照 `Water.vs`：`sin(rad(offset + 0.5 * pitch * (x + z + diff))) * waveHeight`。roBrowserLegacy 的座標以 GAT 格為單位（本專案 5 個世界單位），浪高也先除以 5，所以 shader 先把 x、z 除以 5，浪高直接用原始值。roBrowserLegacy 的 Y 軸朝下，這裡朝上，所以是減去起伏量。
- 時間照 `Water.js` `render`：`frame = t / (1000/60)`；`offset = (frame * waveSpeed % 360) - 180`；貼圖編號 `(frame / animSpeed) % 32`。`animSpeed` 為 0 時，JS 會得到 NaN，`| 0` 後變成 0，這裡也固定用第 0 張。
- 貼圖：`data/texture/워터/water{type}{00..31}.jpg`（`MapLoader.js`）。ro_core 的 `read_map_texture` 不支援 JPG，所以 `map_water.cpp` 用 stb_image 解碼。為了避免日後別的檔案也引入 stb_image 時撞符號，加了 `STB_IMAGE_STATIC` 和 `STBI_ONLY_JPEG`。
- 透明度：type 4、6 是 1.0，其他是 0.8（`Water.js` `init`）。`Water.fs` 先把 alpha 設成 opacity，再乘一次 opacity，所以實際 alpha 是 0.64，這裡照抄。
- 繪製順序：照 `MapRenderer.js`，先畫角色再畫水（深度測試開、深度寫入關），讓角色在水面下的部分被水蓋住。

### 3. 霧

- 讀 `data/fogparametertable.txt`（在 `data.grf` 裡），解析方式照 `TableLoader.js` `loadTable`：先刪掉行首的 `//` 註解，再用 `#` 切開、去掉前後空白，每 5 欄一組：`map.rsw#near#far#color#factor#`。顏色用 `parseInt(color, 16)` 的低 24 位元當 RGB（alpha 位元組忽略）。地圖名稱完全比對 `"<map>.rsw"`，跟 `MapTable[key]` 一樣，同名的後一筆會蓋掉前一筆。
- 霧的強度照 `Ground.fs`：`smoothstep(near*240, far*240, gl_FragCoord.z / gl_FragCoord.w)`，最後 `mix` 成霧的顏色。roBrowserLegacy 的 depth 是在它自己的 `perspective(fov, aspect, 1, 1000)`（`Renderer.js`）下算出來的，而本專案的近遠平面是 10／5000 世界單位。為了不受這個差異影響，shader（`map_fog.cpp` 的 `fog_glsl`）從 eye 深度（除以 5 換成格）重算 roBrowserLegacy 那條公式。
- 套用範圍：地形、模型、水、角色 billboard（`SpriteRenderer.fs` 也有霧）。技能特效和畫面文字不套霧：`draw()` 和 billboard 結束時會把 `u_fog_use` 關掉，所以沒有改到特效函式。
- `factor` 欄位有讀進來，但 roBrowserLegacy 的 shader 沒用到，這裡也沒用。
- roBrowserLegacy 的霧可以用 `/fog` 切換（`MapPreferences.fog`，預設開）；這裡用 `--no-fog` 關掉。
- 注意（推論）：霧表的數值是配合 roBrowserLegacy 的鏡頭距離。roBrowserLegacy 預設 `zoom` 125，鏡頭約在 `(altitudeFrom - zoom) / 2` 格外（`Camera.js`），大約 62 格，相當於 300 多個世界單位；本專案預設 `--distance 400`。鏡頭拉遠時霧會很濃，例如 `veins` 在 `--distance 600` 時整個畫面都是霧色，照公式算就是這樣，不是 bug。

### 4. 角色腳下陰影

- `data/sprite/shadow.spr` / `.act`（在 `data0.grf` 裡），取 action `(action*8 + direction) % 數量` 的第 0 格（`calcAnimation` 對 shadow 回傳 0）。這個 ACT 實際算出來是 35x17 像素，原點在中心（17,8）。目前固定用 action 0。
- 大小：圖層 scale 乘上 `ShadowTable.js` 的值（351 筆完整搬進 `entity_shadow.cpp`，表上沒有的是 1.0）。
- 不畫的情況：坐下、死亡、job 45（傳送點），以及隱身（tint alpha 0）。物品不畫。這些條件照 `EntityRender.js` 第 370 行附近。
- 位置：`Altitude.getCellHeight + 0.05`（格）。`getCellHeight` 回傳負的 GAT 高度，也就是往上為正，所以這裡是往上 0.25 世界單位。
- 深度：照 `runWithDepth(true, false, ...)`，深度測試開、深度寫入關，然後才畫角色本身。roBrowserLegacy 的 sprite shader 另外有「垂直平面深度修正」（`SpriteRenderer.vs`），本專案的 billboard 沒有這個機制，沿用既有做法：往鏡頭拉 5 個單位。所以斜坡或路緣模型邊上的陰影，下半部可能被遮掉一點（實測在 `izlude` 路緣看得到）。
- 沒做：`SpriteRenderer.shadow = Ground.getShadowFactor(...)`，也就是依地面 lightmap 把角色本身調暗。手推車的陰影（`cartshadow`）也沒做。
- `--no-shadows` 可以關掉。

### 5. 建築遮擋角色

roBrowserLegacy 有實作（`src/Renderer/Map/OccluderFade.js`），而且**預設是關的**（`Preferences/Graphics.js`：`occluderFade: 'off'`、`occluderFadeOpacity: 0.25`、`occluderFadeRadius: 5.0`）。這裡照搬，預設同樣關閉：

- 每格畫完模型後，在 `GL_ANY_SAMPLES_PASSED` query 裡再畫一次模型，關掉顏色寫入、深度寫入和深度測試，shader 用 mode 4，只留下鏡頭到角色之間、半徑 0.7 格膠囊裡的片段。roBrowserLegacy 用的是 WebGL2 的 `ANY_SAMPLES_PASSED_CONSERVATIVE`，OpenGL 3.3 core 沒有這個，所以改用 `ANY_SAMPLES_PASSED`。
- 下一格開始時，用 `GL_QUERY_RESULT_AVAILABLE` 檢查結果是否回來，不會卡住等待。被擋住時強度在 150 ms 內升到 1，沒擋住時在 300 ms 內降到 0（dt 上限 100 ms）。
- `dither`：模型的不透明 pass 用 Bayer 4x4 篩點。`alpha`：不透明 pass 把膠囊挖空，畫完角色和水之後再用 `draw_faded` 半透明補畫膠囊內的部分（`renderFaded`）。
- GLSL 裡的距離（膠囊半徑、`OCCLUDER_FADE_END` 0.5 格、query 的 -0.5 格切面）都乘 5 換成世界單位。focus 是主角腳底，跟本專案鏡頭的 target 相同；roBrowserLegacy 在第三人稱近距離時，focus 會加 `zOffset` 1.5，這裡沒加。
- 只作用在 RSM 模型，地形不受影響。

## 新增選項

| 選項 | 作用 |
|------|------|
| `--map-time MS` | 地圖時鐘（模型動畫、水）的起始時間，方便固定截圖 |
| `--no-fog` | 不套 `fogparametertable.txt` 的霧 |
| `--no-shadows` | 不畫腳下陰影 |
| `--occluder-fade off\|dither\|alpha` | 遮擋淡出，預設 `off`（同 roBrowserLegacy） |

載入地圖時，stderr 會多印一行：`N animated models, M water regions[, fog]`。

## 怎麼測

全部用離線模式，在 worktree 根目錄執行（Git Bash 前面加 `MSYS_NO_PATHCONV=1`）：

```
./build/ro_client/Release/ro_client.exe --map izlude --cell 128,30 --distance 400 --screenshot-frame 2 --map-time 0 --screenshot w0.bmp
./build/ro_client/Release/ro_client.exe --map izlude --cell 128,30 --distance 400 --screenshot-frame 2 --map-time 1000 --screenshot w1000.bmp
./build/ro_client/Release/ro_client.exe --map izlude --cell 128,158 --distance 250 --screenshot-frame 2 --map-time 1600 --no-shadows --screenshot h1600.bmp
./build/ro_client/Release/ro_client.exe --map veins --cell 200,150 --distance 325 --screenshot-frame 3 --screenshot fog.bmp   # 加 --no-fog 對照
./build/ro_client/Release/ro_client.exe --map izlude --cell 128,150 --distance 60 --screenshot-frame 5 --screenshot shadow.bmp # 加 --no-shadows 對照
./build/ro_client/Release/ro_client.exe --map izlude --cell 128,158 --distance 250 --screenshot-frame 40 --occluder-fade dither --screenshot dither.bmp
```

## 實測結果（2026-12-05，截圖放在暫存資料夾，沒有 commit）

- 建置：`cmake --build build --config Release` 成功，沒有新的 warning；`ctest -C Release` 11/11 通過。
- 動畫模型數（載入時的 stderr）：`izlude` 9、`prontera` 4、`alberta` 5、`comodo` 26；全部是 1.4 版 RSM，`fps=0`，所以用 30。例如 `izlude` 的 `크리스마스마을/xmas_목마.rsm`（6400 ms，格子約 126,163）和 `아인브로크/비공정.rsm`（3200 ms，約 217,73）。
- RSM 動畫：`izlude` 128,158 在 `--map-time` 0、1600、3200 各截一張，木馬會前後搖、旁邊的玩具機器人會動（差異框只在模型範圍內）。飛空艇（217,73）在 0／800／1600 ms 會上下浮動。
- 水：`izlude` 128,30 在 0、250、1000 ms 各截一張，水紋貼圖會換、表面有起伏；差異像素分別約 8.8 萬、9.0 萬（1280x800）。水是半透明（alpha 0.64），看得到水底地形。
- 霧：`veins`（`0.1#0.5#0xffAA7755`）在 `--distance 325` 有明顯的橘色霧；`prontera`（`0.23#0.9#0xffffffff`）是很淡的白霧。`--no-fog` 對照圖就是原本的顏色。
- 陰影：`izlude` 128,150 拉近到 `--distance 60`，腳下有橢圓形的半透明暗影；`--no-shadows` 時沒有。
- 遮擋：`izlude` 128,158 的路燈原本擋住主角，`dither` 時燈柱膠囊範圍內變成篩點，`alpha` 時變成半透明，主角看得到。
- 效能：`comodo`（26 個動畫模型）從第 30 格到第 330 格約 2.6 秒（含水、霧），約每格 8.7 ms。

## 還沒做或跟 roBrowserLegacy 不同的地方

- RSM2 的時間單位：本專案依 ro_core 換成影格，roBrowserLegacy 直接用毫秒（見第 1 節）；`duration` 0 的處理也不同。沒有 RSM2 地圖實測。
- RSM2 的貼圖 UV 動畫（`ModelNodeMesh::uv`）沒有套用。
- RSW 擺放的 `animation_speed` 沒有使用（roBrowserLegacy 也沒有）。
- 角色依地面 lightmap 調暗（`Ground.getShadowFactor`）、手推車陰影沒做。
- 陰影沒有 roBrowserLegacy 的垂直平面深度修正，斜面上可能被吃掉一部分。
- 霧沒有改天空或清除色（roBrowserLegacy 由 `Sky.js` 依天氣設定清除色，不在這次範圍）。
- 遮擋淡出的 focus 沒有加第三人稱近距離的 `zOffset` 1.5。
