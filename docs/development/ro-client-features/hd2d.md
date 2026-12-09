# HD-2D 畫面：暗角、調色、光暈、景深、環境天氣與動態鏡頭

日期：2026-12-09。規劃見 [27 HD-2D 視覺後處理與動態鏡頭規劃](../../project/27-hd2d-camera-and-postprocess.md)。

- 第一階段（commit `ad8a89e`、`1ee2159`）：27 的第 1、2、4 步，加上切換用的第 6 步（設定、`/graphics` 指令、一鍵模式）。
- 第二階段（使用者 2026-12-09 核准，commit `157f827`～`5c0bda5`）：修 NPC 對話特寫被擋（§4.8）、查實機後處理比離線慢的原因（§4.6）、調整第一階段的推論數值（§4.9）、景深（第 3 步，§4.10）、全 HDR 場景（27 §2.1 第 2 部分，§4.12）、光塵與陽光束（第 5 步，§4.11）。

每個效果都有自己的開關，預設全部關閉。全部關著時，畫面和 main 相同（§4.1 有逐像素比對）。

## 1. 開關一覽

| 項目 | `/graphics` 指令 | 偏好設定鍵 | 預設 | 作用 |
| --- | --- | --- | --- | --- |
| HD-2D 一鍵模式 | `hd2d on\|off` | `Graphics.hd2d` | 關 | 一次打開或關閉暗角、冷暖色調、色調映射、多層光暈、景深、平滑鏡頭、NPC 對話特寫，視角設成 24 度。受擊震動和環境天氣不在裡面，要另外開 |
| 暗角 | `vignette on\|off` | `Graphics.vignette` | 關 | 四個角柔和壓暗 |
| 暗角強度 | `vignetteStrength 0~1` | `Graphics.vignetteStrength` | 0.3 | 角落最多暗多少 |
| 冷暖色調 | `colorGrading on\|off` | `Graphics.colorGrading` | 關 | 暗部偏冷藍、亮部偏暖金 |
| 冷暖強度 | `warmCool 0~1` | `Graphics.warmCool` | 0.35 | 0 是原色 |
| 色調映射 | `toneMapping on\|off` | `Graphics.toneMapping` | 關 | 最亮的通道超過 0.95 的部分柔和壓回，光暈疊上去不會一片死白 |
| 多層光暈 | `bloomMips on\|off` | `Graphics.bloomMips` | 關 | 五層光暈，開著時取代原本 1/4 大小的單層 Bloom；強度沿用 `bloomIntensity` |
| 景深 | `dof on\|off` | `Graphics.dof` | 關 | 主角（對話特寫時是主角和 NPC 中間）所在的深度清楚，前後依距離模糊 |
| 景深模糊強度 | `dofStrength 0~1` | `Graphics.dofStrength` | 0.3 | 完全模糊時的半徑，0.3 是 800 像素高畫面的 4.8 像素（2026-12-09 使用者覺得 0.5 太糊，調淺） |
| 景深光圈 | `dofAperture 0~1` | `Graphics.dofAperture` | 0.35 | 越大，清楚範圍外越快變糊（過渡寬度 260～60 單位，0.35 是 190） |
| 景深移軸 | `dofTilt 0~1` | `Graphics.dofTilt` | 0.15 | 畫面上下緣額外模糊的最大量，模仿移軸鏡頭的微縮感 |
| 空氣光塵 | `ambientDust on\|off` | `Graphics.ambientDust` | 關 | 主角周圍飄浮的光點，白天暖白、夜晚黃綠 |
| 斜射陽光束 | `ambientSunbeams on\|off` | `Graphics.ambientSunbeams` | 關 | 順著地圖光線方向斜照的柔和光束 |
| 依地圖自動光塵／光束 | `ambientByMap on\|off` | `Graphics.ambientByMap` | 關 | 開著時，payon、payon 原野和室內地圖自己帶光塵（payon 一帶也帶光束） |
| 平滑鏡頭 | `smoothCamera on\|off` | `Graphics.smoothCamera` | 關 | 鏡頭用與幀率無關的指數阻尼跟著角色，換地圖或瞬移時直接對齊 |
| NPC 對話特寫 | `dialogCamera on\|off` | `Graphics.dialogCamera` | 關 | 開 NPC 對話時鏡頭移到角色和 NPC 中間、拉近、壓低（不會壓到被擋住），關掉對話後回到原本的距離和俯角 |
| 受擊震動 | `cameraShake on\|off` | `Graphics.cameraShake` | 關 | 自己被打中，或自己打出爆擊時，鏡頭短暫微震 |
| 視角 | `fov 15~30` | `Graphics.fov` | 15 | 垂直視角（度）。15 是原版。調大時鏡頭會自動靠近，角色在畫面上的大小不變，只多了透視感 |

聊天指令另外多了 `/weather dust`、`/weather sunbeam`（或 `sunbeams`），只在自己畫面上啟動光塵或光束，`/weather off` 和換地圖會停掉（§3.6）。

程式：選項在 `ro_client/src/render/graphics_option.hpp`（`GraphicsOptions`、`graphics_option::set_hd2d`），指令與偏好設定鍵在 `graphics_option_tables.hpp`。

## 2. 怎麼開

- 畫面設定視窗（聊天框打 `/graphics`）的「HD-2D」分頁，第一列是一鍵模式，下面是各個細項和滑桿（`ro_client/src/render/graphics_option_window.cpp`）。「全部重設」和其他分頁一樣，把所有畫面設定改回預設。第二階段加了景深三個滑桿和環境天氣三個開關，分頁共 21 列（實機截圖 `F/online_tab/step3.png`）。
- 快捷鍵 **Alt+F11** 切換一鍵模式，離線看地圖時也能用（`ro_client/src/app/key_bindings.cpp` 的 `HD2D`、`client_hotkeys.cpp`）。可以在快捷鍵設定視窗改鍵。
- 聊天框：`/graphics hd2d on`、`/graphics dof off`、`/graphics fov 26` 等，指令表見 §1。
- 命令列（離線截圖用）：`--graphics "hd2d on"`，多個用分號隔開，例如 `--graphics "hd2d on;dof off"`。在讀完偏好設定之後套用，所以加 `--no-prefs` 一樣有效（`ro_client/src/app/client_options.cpp`、`client_app.cpp`）。
- 設定會跟其他畫面設定一起存進偏好設定檔（沒加 `--no-prefs` 時）。

## 3. 做法

### 3.1 後處理

所有新效果都在既有的 `PostProcess`（`ro_client/src/render/post_process.cpp`）裡，只有開了至少一項時才會畫進離屏緩衝；全部關閉時 `begin()` 直接畫到視窗，跟 main 一樣。

- **場景緩衝改成多重取樣**：視窗有 MSAA（`client_run.cpp` 要 4 個 sample）時，場景先畫進同樣 sample 數的多重取樣 FBO，`finish()` 一開始用 `glBlitFramebuffer` 解析到第一張 ping-pong 貼圖。以前開任何後處理（包括原本的 FXAA、Bloom），場景都畫進單一取樣的貼圖，樹葉和柵欄靠 alpha to coverage 做出的柔邊就沒了。現在 `hd_pack::set_scene_samples` 讀到的也是 4，HD 材質包的 mipmap 截點維持 0.5，和沒開後處理時相同（§4.2）。`--no-msaa` 或驅動拒絕時，退回原本的單一取樣緩衝。
- **順序**：景深 → 多層光暈 → 調色（色調映射、冷暖色調、暗角）→ Blur → FXAA → CAS → 卡通 → Vibrance。調色開著時，光暈直接在調色 pass 裡加上去，少一次全螢幕 pass（§4.6）。
- **調色 pass（`grade_`）**：
  - 色調映射：只處理最亮的通道超過 0.95 的部分，以保持色相的方式壓回去（1.0 變 0.975、2.0 約 0.995）。完整的 ACES 曲線會把原版偏 8 位元的畫面整張壓暗，所以沒用。
  - 冷暖色調：照 27 §2.4，暗部乘 `(0.93, 0.96, 1.04)`、亮部乘 `(1.03, 1.00, 0.95)`，依亮度 `smoothstep(0.15, 0.75)` 混合，再依強度和原色混合。
  - 暗角：27 §2.4 的橢圓公式，內外半徑 0.45、1.0。
- **多層光暈（`bloom_mips`）**：五層 `GL_R11F_G11F_B10F`，大小是場景的 1/2 到 1/32（27 §2.3）。往下縮用 Jimenez 2014（SIGGRAPH，《Call of Duty: Advanced Warfare》後處理）的 13 點濾鏡，第一層每個 2×2 區塊再乘 `1/(1+亮度)`（Karis 平均），避免單一極亮像素在轉鏡頭時閃爍；亮部門檻 0.95、knee 0.45。往上放用 3×3 tent 濾鏡，每層以 0.75 倍加回上一層，最後把總和正規化成一層的權重，再乘 1.5 倍疊回畫面。
- 名字、血條、視窗、游標在 `finish()` 之後才畫（`client_app.hpp` 的第 8～12 階段），不受暗角、光暈、景深影響，維持原生解析度的清晰度。

### 3.2 鏡頭

`ro_client/src/world/camera_rig.hpp` / `.cpp` 不碰 GL，可以單獨測試。`ClientApp::aim_camera`（`ro_client/src/app/client_camera.cpp`）每格呼叫它；鏡頭選項全關、也沒有特寫正在收回時，直接走原本的 `camera.update`，結果和 main 一樣。

- **使用者的值不被改寫**：`Camera` 的 `yaw`、`pitch`、`distance` 仍然只由滑鼠和滾輪改。特寫和視角只影響這一格畫出來的 `view_pitch`、`view_distance`、`fov`（`world.hpp` 的 `Camera::update` 多了一個多載）。關掉對話後一定回到使用者原本的設定。點地面走路、點選單位、名字和表情的位置都用畫出來的那組矩陣，不會對不上。
- **平滑跟隨**：每格往角色移動 `1 - exp(-dt/85ms)`（27 §2.6）。原本的跟隨（`mouse_walk.hpp` `CameraFollow`，Camera.js 的 `min(dt*0.006, 1)`）會隨幀率改變手感；新的不會，單元測試驗證一次走 100 ms 和十次各走 10 ms 停在同一點。換地圖，或一格內移動超過 8 格（同地圖傳送；8 格是推論值，最快走速下卡 250 ms 約 6 格）時直接對齊。27 提到的前瞻偏移沒有做。
- **NPC 對話特寫**：對話開著、NPC 在 15 格內時，鏡頭中心移到角色和 NPC 中間，距離降到 `min(使用者距離, 260)`，用 130 ms 時間常數過去，關掉對話再同樣回來。對話中使用者滾輪或 Shift＋拖曳改了距離或俯角，特寫就把距離和俯角交回使用者，直到下一次對話。第二階段的改動（§4.8）：
  - 俯角不再固定壓到 34 度。從 34 度起每 2 度往使用者的俯角試，用 CPU 的視線測試（`ro_client/src/world/line_of_sight.hpp`：先用世界座標的外框排除，再對模型三角形做 Möller–Trumbore）檢查眼睛到角色和 NPC 的小腿、頭頂四個點，每點再往左右各偏 3 單位試一次。第一個全部看得到的俯角就用；每個都被擋時，維持使用者自己的俯角。結果存在 `close_up_sight`，只有 NPC、位置、鏡頭參數或對話框位置變了才重算。
  - 兩人放進對話框下緣和快捷列上緣之間的空檔，而不是畫面正中央（`camera_rig::fit_drop`、`drop_shift`：鏡頭中心沿地面往前移）。以前兩人剛好在對話框正下方，被視窗本身蓋住。
  - 特寫期間，遮擋物淡化同時看四個點（`map_occluder_fade` 的 shader 最多四個膠囊，取最強的淡化），使用者沒開淡化時自動用平滑（alpha）那種。
- **受擊震動**：自己被打中加 0.4，自己打出爆擊加 0.55（`camera_rig::hit_trauma`、`critical_trauma`，§4.9），每秒減 3，畫面偏移最多 `1.2 × trauma²`。偏移用三個 7～10 Hz 的正弦組成，不用亂數。觸發點在 `online_units.cpp` 的 `on_zc_notify_act`（弓箭在箭落地時），存在 `Online::camera_trauma`，只有開了震動才會用。
- **視角**：限制在 15～30 度，同樣以 130 ms 過去。距離乘上 `tan(7.5°)/tan(fov/2)`，角色大小不變。鏡頭靠近後，霧也跟著往後推同樣的距離（`MapRenderer::set_fog_shift`，§4.4），地城的霧不會變淡。

### 3.3 GPU 計時

`--gpu-timing`（`ro_client/src/render/gpu_timer.hpp`）在 3D 場景開始、後處理開始、後處理結束各放一個 `glQueryCounter` 時間戳，四格後才讀回，所以不會讓 CPU 等 GPU。每 120 格印一行 `gpu-timing:`，包含平均幀時間、FPS、場景 GPU 時間、後處理 GPU 時間，以及送出後處理指令花的 CPU 時間（`post cpu`）。

`--post-bench N` 在地圖載入 5 秒後，把上一格的後處理連續跑 N 次，量每次的 GPU 時間（`post-bench:` 那行）。這會讓 GPU 持續忙碌、升到高時脈，用來比較兩種做法；不代表平常每格的時間（§4.6）。

### 3.4 景深

`ro_client/src/render/dof_math.hpp` 放不碰 GL 的公式，`post_process.cpp` 的 `dof_source` 照抄同一套（`ro_dof_math_test` 測公式）。

1. **深度**：`finish()` 先把場景的深度 `glBlitFramebuffer` 到一張 `GL_DEPTH24_STENCIL8` 貼圖（多重取樣時每個像素取一個 sample）。顏色仍照原本的方式解析，MSAA 柔邊不變。
2. **還原距離**：投影是 `world.hpp` `Camera::update` 的 near 10、far 5000，依 27 §2.2 的公式把深度值換回眼睛空間的距離。
3. **焦點**：每格在 `render_world.cpp` 算主角腳下的點（特寫時是 `close_up_targets` 的平均，也就是主角和 NPC 中間）在眼睛空間的距離和畫面高度，交給 `PostProcess::set_dof_focus`。
4. **模糊量（CoC，0～1）**：離焦點 35 單位（7 格）內清楚，之後在 `range` 單位內線性增加到 1。`range` = 260 − 200 × 光圈。移軸項：離焦點那條水平線 0.15 個畫面高以內是 0，到 0.5 時是 `dofTilt`，取兩者大的。半徑 = CoC × 強度 × 16 像素 × 場景高 / 800。
5. **取樣**：16 點 Vogel 圓盤（黃金角螺旋）。半徑不到 0.5 像素的像素直接輸出。比這個像素更靠近鏡頭的取樣點，只有在它自己的模糊半徑涵蓋到這個像素時才算（防滲色），所以清楚的主角不會把顏色糊到後面已經模糊的地面上。
6. **不寫深度的東西**：水面、技能特效、天氣不寫深度，會拿到它們後面那個表面的模糊量。主角腳邊的特效因此和主角一樣清楚，遠處上空的特效跟著遠景一起糊。紙娃娃和模型都會寫深度（`map_renderer.cpp` 的 alpha 小於 0.1 才丟棄），角色周圍不會切出長方形。
7. **HDR**：景深開著時第二張 ping-pong 貼圖和場景同格式，模糊後超過 1 的光仍留給光暈和色調映射。

### 3.5 HDR 場景

暗角、冷暖色調、色調映射、多層光暈、景深任一項開著時（`GraphicsOptions::hdr_scene`），多重取樣場景和第一張 ping-pong 貼圖用 `GL_RGBA16F`。加色混合的特效疊在一起時可以超過 1，交給光暈和色調映射處理，不會在寫入時就截成 1。

地圖、模型、紙娃娃的 fragment shader 最後一行把顏色限制在 1 以內（`map_renderer.cpp`）。8 位元緩衝寫入時本來就會這樣截；少了這行，打了光又加上光照圖的地面在 16 位元緩衝裡會超過 1，整片發光。只開 FXAA、原本的 Bloom 等 roBrowserLegacy 的效果，或全部關閉時，緩衝維持 8 位元。

### 3.6 光塵與陽光束

本專案自己的效果，沒有對應的 roBrowserLegacy 或 EffectTable 來源。`ro_client/src/weather/ambient.hpp` / `.cpp` 不碰 GL（`ro_ambient_test`），`weather/ambient_draw.cpp` 把它們轉成天氣的四邊形，用加色混合、有深度測試、不寫深度，畫在 `post_process.finish()` 之前，所以會跟著吃到光暈和景深。

- **光塵**：100 顆（27 寫 80～120），放在以主角為中心、半寬 90 單位、高 2～40 單位的盒子裡。每顆有自己的緩慢漂移（每秒 0.5～2 單位）加上小幅擺盪，跑出盒子就從對面回來（`ambient::wrap`），角色走多遠都不會變空。亮度在 0.35～1 之間慢慢閃。白天暖白 `(1.0, 0.95, 0.82)`、夜晚（`night.hpp` 的夜晚狀態）黃綠 `(0.75, 1.0, 0.45)`，像螢火蟲。貼圖是程式產生的 32×32 柔和圓點。
- **陽光束**：8 條（27 寫 6～10），寬 12～24、高 80～130 單位，頂端朝地圖光線方向（`MapRenderer::light_direction`，RSW 的經緯度）傾斜，寬度方向同時垂直光束和視線。每秒往旁邊漂 6 單位（略多於一格），同樣繞回。每條光束的亮度在 45%～100% 之間緩慢起伏，寬度在 0.8～1.2 倍之間搖擺，各條的相位不同，不會一起閃（2026-12-09 使用者要光束看得出在動；原本每秒 1.2 單位，幾乎看不出來）。離鏡頭 20～80 單位內淡出，腳下離主角 18 單位內最多淡到 25%，不會擋住角色。夜晚改成很淡的藍白。
- **開關**：選項、依地圖自動、`/weather dust|sunbeam` 三者任一開著就畫，切換時 1.5 秒淡入淡出。`/weather off` 和換地圖只清掉指令開的部分，選項開的會留著。依地圖自動的名單（推論）：`payon`、`pay_arche`、`pay_fild*` 有光塵和光束；名稱含 `_in` 或 `church` 的室內地圖只有光塵。
- 參數都是推論值，在 payon 和 prt_church 看過（§4.11）。

## 4. 驗證

截圖用的是 Gravity 的美術，不放進 git。第一階段的存在本機 `<hd-tools>/report/hd2d/`，第二階段的存在 `<hd-tools>/report/hd2d2/`（下文的路徑都相對於這兩個資料夾）。

### 4.1 預設畫面和 main 相同

main（722f67e）另外在 `ro-wt/hd2d-base` 編一份，和本分支的 exe 都用 `--map prontera|payon|geffen --no-prefs --no-hud --ui-scale 1 --map-time 0 --chrome-time 0 --screenshot`。比對用 `report/hd2d2/same.py`：逐像素比較，把不同的像素分群，每群都不超過 64×64 時標成「只有游標」（桌面滑鼠停在視窗上時，遊戲游標和它底下的格子框會被畫進截圖）。

第二階段結束時（`5c0bda5`）：

| 地圖 | main | 本分支 |
| --- | --- | --- |
| prontera | 11 次中 7 次和第 1 次完全相同，4 次差 1 個像素 (631,321) | 11 次中 8 次和 main 第 1 次完全相同，3 次差同一個像素 |
| payon | 2 次完全相同 | 1 次完全相同，1 次只差游標 |
| geffen | 2 次之間只差游標 | 2 次都只差游標 |

prontera 那個像素在主角頭髮邊緣，main 自己也會時有時無，是原本就有的不確定性。第二階段中途也逐一確認過：`157f827`、`57a4933`、`f196f23` 各編一份，都和 main 完全相同。

一開始比對時兩邊視窗大小不同（1280×800 對 1920×1200），原因是 Windows 的顯示縮放在測試途中改成 150%，視窗跟著放大。之後的截圖都加 `--ui-scale 1`。

第一階段的比對（main 4 次、本分支 3 次，結果相同）見 commit `1ee2159` 版本的本文。

### 4.2 MSAA 邊緣

`--graphics "vignette on;vignetteStrength 0"` 會開後處理，但數值上什麼都不改，拿來和沒開後處理的畫面比：

- 有 MSAA：prontera 有 43,897 個像素不同，幾乎都在幾何邊緣和花圃（alpha to coverage）上，差 1～20 階居多。放大比對（`best4_msaa_edges.png`：沒開後處理、開後處理、`--no-msaa`）可以看到柵欄和路燈的柔邊都還在，`--no-msaa` 才是硬邊。推論差異來自解析方式：視窗的解析由驅動處理（例如 NVIDIA 的 gamma 校正反鋸齒），和 `glBlitFramebuffer` 的平均方式不同，sample 數並沒有少。
- 沒有 MSAA（兩邊都 `--no-msaa`）：只有 950 個像素差 1 階。
- HD 材質包：`--hd-pack on` 加上一鍵模式時，log 一樣是 `HD pack: 4 samples, mipmap coverage cutoff 0.5`，和 main 相同。

### 4.3 光暈

- 第一階段的亮度量測：prontera 預設強度 0.5，原本的 Bloom 平均每個像素加 7.1 階灰階。多層光暈的增益是 2.5 時加 14.6，明亮的石板路整片泛白霧，所以改成 1.5，量到 9.9。第二階段再把門檻從 0.88 提到 0.95（§4.9）。
- 轉鏡頭：`--yaw 0, 0.5 … 3` 七張，多層光暈平均加量的最大最小差 0.056 階（0.4%），原本的 Bloom 是 0.031 階。實機右鍵拖曳三次、每次 2 度的截圖（`live/03_rotate_*.png`）也看不到閃爍。
- 特效：Magnus Exorcismus 見 §4.12。

### 4.4 視角與霧

視角調大時鏡頭會一起靠近，畫面下方和中間幾乎不變，最上緣看得比較遠。用鏡頭幾何推算畫面上緣的地面離角色多遠（推論，假設地面平坦）：

| 俯角 | 15 度 | 24 度 | 30 度 |
| --- | --- | --- | --- |
| 50（預設） | 約 15 格 | 約 17 格 | 約 18 格 |
| 25 | 約 35 格 | — | 約 58 格 |

rathena 送出的單位範圍是 14 格（`upstream/rathena/conf/battle/client.conf` 的 `area_size: 14`）。預設俯角下，一鍵模式的 24 度只比原版多看到 2 格左右。俯角壓低時，原版本身就看得到 14 格外，視角加大會更明顯。所以一鍵模式只用 24 度，滑桿上限 30。

**霧**（第二階段）：鏡頭靠近後，整個畫面離眼睛變近，地圖霧（`map_fog.cpp`，霧量和眼睛距離成線性）就變淡。第一階段的一鍵模式在 pay_dun00、gef_dun01、niflheim 上，原本藍紫色的霧幾乎不見（`C/C_niflheim.png` 中間那張，平均亮度從 56.1 掉到 35.9，因為少了霧的亮色）。現在 `MapRenderer::fog()` 把霧的起點和終點往前移「使用者距離 − 畫出來的距離」，霧回到原版鏡頭看到的位置（`C/cmp1_*.png`）。沒開 HD-2D 鏡頭時這個差是 0，霧和 main 一樣。

### 4.5 實機（`tools/mcp/scenarios/hd2d_case.py`）

第一階段：skilltest1（char 150008）連本機 rathena，`--no-prefs`，`@warp prontera 146 84`，沒有叫出魔物。29 項檢查全部通過，結束後 DB 還原並比對快照，`restored_equal: true`。

- 點地面走路：腳本用畫出來的鏡頭（`state` 的 `canvas.camera`：`aim`、`yaw`、`view_pitch`、`view_distance`、`fov`）自己算出點擊位置應該是哪一格，和角色停下的格子比較，三次都對。
- 平滑鏡頭：走路時鏡頭中心落後角色最多 2.75 單位（原版 Camera.js 跟隨是 5.23），停下後差距 0。
- 卡普拉（prontera 146,89）對話特寫、對話中滾輪拉遠、右鍵拖曳轉鏡頭、`/graphics hd2d on|off`、HD-2D 分頁按鈕、Alt+F11，都確認過。

受擊震動沒有實機測：城鎮不叫魔物，只有單元測試（`ro_camera_rig_test`）。

### 4.6 效能

RTX 3090，1280×800。第二階段測試時螢幕更新率是 120 Hz，「同螢幕」的 FPS 上限是 120；第一階段量的時候沒有這個上限（約 400 FPS），兩次的 FPS 不能直接比。

**實機後處理比離線慢的原因**：第一階段量到實機一鍵模式的後處理 1.11 ms、離線 0.30 ms。原因是 GPU 的電源狀態，不是工作量變多。

| 情境 | GPU 狀態（nvidia-smi） | 後處理 GPU |
| --- | --- | --- |
| 離線，不限幀 | P0（核心約 1.7 GHz、記憶體 9.75 GHz） | 0.16–0.31 ms |
| 離線，`fpslimit 120` | P3／P5 | 1.06 ms |
| 離線，`fpslimit 60` | P8（210 MHz／405 MHz） | 1.2 ms |
| 實機，不限幀（約 200 FPS，GPU 使用率約 30%） | P3／P5（約 1.05 GHz、記憶體 3.2–3.9 GHz） | 1.04–1.3 ms |
| 實機，`fpslimit 120` | P5（記憶體 810 MHz） | 1.54 ms |
| 實機，`fpslimit 60` | P8 | 2.7 ms |

實機時 client 卡在 CPU，GPU 只忙三成，驅動就降頻；後處理這種吃記憶體頻寬的 pass，時鐘時間跟著變成三四倍。離線限幀時一樣會慢。送出後處理指令的 CPU 時間離線 0.11 ms、實機 0.14 ms，每格也沒有重新配置緩衝。結論：每格的 GPU 時間反映的是時脈，不是負擔；要比較做法，用 `--post-bench`（GPU 忙碌、時脈拉高）比較準。

**優化**：調色開著時光暈在調色 pass 裡加上去（少一次全螢幕 pass 和一次 `RGBA16F` 讀寫），五層光暈改用 `R11F_G11F_B10F`（位元組少一半）。`--post-bench 20000` 五輪：舊 0.115–0.184 ms、新 0.102–0.187 ms，差距在量測雜訊內；畫面和改之前最多差 2 階。實機 `--post-bench` 為 0.226–0.229 ms。

**第二階段的 FPS**（`B/F_*.log`、`fps/online_prontera/report.json`，120 格平均）：

| 情境 | FPS | 場景 GPU | 後處理 GPU |
| --- | --- | --- | --- |
| 離線 prontera，原版 | 119.7–120.0 | 0.58–0.70 ms | 0.001 ms |
| 離線 prontera，一鍵模式（含景深、HDR） | 118.3–120.0 | 0.55–1.01 ms | 0.44–0.61 ms |
| 離線 prontera，一鍵模式＋光塵＋光束 | 118.4–119.8 | 0.61–1.01 ms | 0.43–0.53 ms |
| 實機 prontera 146,84，原版（兩次） | 120.0 | 1.77–3.36 ms | 0.001 ms |
| 實機 prontera 146,84，一鍵模式（兩次） | 113.0–117.6 | 2.20–2.23 ms | 1.50–1.62 ms |

實機一鍵模式偶爾掉到 113 FPS，GPU 當時在 P2／P3。景深單獨的成本見 §4.10，光塵和光束在離線量不出差別。

### 4.7 單元測試與檢查

- `ro_camera_rig_test`：幀率無關、首格與換地圖對齊、瞬移對齊、經典設定原樣輸出、視角平滑過去且角色大小不變、特寫的位置與鏡頭、關掉後復原、對話中滾輪交回、太遠的 NPC 不特寫、震動衰減與上限；第二階段加了 `drop_shift`、`screen_y`、`fit_drop`、`sight_targets`、`close_up_eye`、`clear_close_up_pitch`（牆擋住時往上找、全擋時維持使用者俯角）與選到的俯角平滑過去。
- `ro_line_of_sight_test`（第二階段）：外框、三角形、模型擺放矩陣、`Scene::blocked`。
- `ro_dof_math_test`（第二階段）：深度還原和 `perspective()` 互為反函數、清楚範圍與過渡、移軸、選項換算與夾值、Vogel 點都在圓內且分散、防滲色權重。
- `ro_ambient_test`（第二階段）：`wrap` 兩個方向和多圈、主角走 500 單位後 100 顆光塵都還在他周圍、卡頓不會讓光塵跳走、閃爍範圍、光束數量與漂移、光束朝光線傾斜且寬度垂直視線、淡出、白天和夜晚的顏色、兩張貼圖的漸層、依地圖名單。
- `ro_weather_extra_test`：多了 `/weather dust`、`/weather sunbeam(s)`。
- 完整建置、`ctest`（92 項，`ro_build_hd_pack_selftest` 和 main 一樣略過）、`--list-modules --check`、`--list-handlers --check` 都通過。

### 4.8 對話特寫被擋（`tools/mcp/scenarios/hd2d_closeup_case.py`）

**原因**：第一階段的特寫照 27 把俯角壓到 34 度，鏡頭貼近地面，角色前方的路燈、旗幟、樹（prontera、geffen）擋住兩人；遮擋物淡化預設關閉（`--no-prefs`），一鍵模式也沒開它，而且它只看主角腳下 0.7 格的範圍。另外，兩人被擺在畫面正中央，剛好在 NPC 對話框正下方，被視窗本身蓋住（第一階段的 `best3_kafra_closeup.png`）。

**修法**：見 §3.2 的三點（依視線測試選俯角、擺進對話框和快捷列之間、特寫時四點淡化）。

**實機**：skilltest1，`--graphics "hd2d on"`，三個卡普拉，每個都照腳本走完（下一步 → 選單「取消」→ 關閉，送出 `0x00b6`、`0x0146`），21 項檢查全部通過，`restored_equal: true`。

| 地點 | 主角位置 | 選到的俯角 | 淡化 |
| --- | --- | --- | --- |
| prontera（`kafras.txt:289`） | 146,84 | 50（34～48 都被路燈或旗幟擋住） | 4 點，強度 1 |
| payon（`kafras.txt:190`） | 181,99 | 34 | 4 點，沒有東西要淡 |
| geffen | 120,57 | 48 | 4 點，強度 1 |

修正前後對照：`A_closeup_prontera.png`、`A_closeup_payon.png`、`A_closeup_geffen.png`（左：修正前，右：修正後）。最終版（含景深）三地：`closeup_final_all.png`。

### 4.9 數值調整

第一階段的光暈增益、色調映射起點、暗角、冷暖強度、受擊震動都是推論值。第二階段在 prontera、payon、geffen、pay_dun00、gef_dun01、niflheim、prt_church 離線截圖（`--map-time 0`），用平均亮度、亮度標準差、≥250 的像素比例（`stats.py`）和肉眼比較。原則是保守：一鍵模式不該讓畫面整體變暗或變灰。

| 數值 | 第一階段 | 第二階段 | 原因 |
| --- | --- | --- | --- |
| 五層光暈門檻 | 0.88 | 0.95 | prontera 石板路本身亮度 0.85～0.95，0.88 讓整片路面發光，石縫被白霧填平，看起來對比低（`C/crop4_prontera.png`） |
| 光暈增益 | 1.5 | 1.5（不變） | 試過等效 1.0（`bloomIntensity 0.33`），平均亮度只差 0～2 階，提高門檻後白霧已經消失 |
| 色調映射起點 | 0.9 | 0.95 | 0.9 讓原本 0.9～1 的亮部也被壓，prontera 的白石板偏灰；0.95 只碰真正過亮的地方 |
| 暗角內外半徑 | 0.35／0.95 | 0.45／1.0 | 原本暗到畫面中段，城鎮邊的建築被壓得太黑 |
| 暗角強度 | 0.35 | 0.3 | 同上 |
| 冷暖強度 | 0.5 | 0.35 | payon 的草地和 niflheim 的紫色被拉偏太多 |
| 受擊震動（被打／爆擊） | 0.25／0.35 | 0.4／0.55 | 推論：一鍵模式下 1 單位約 7.6 像素，震幅 `1.2 × t²`，0.25 只動 0.6 像素、0.35 動 1.1 像素，幾乎看不出來；0.4／0.55 約 1.5／2.8 像素。城鎮不叫魔物，沒有實機確認 |

調整後的平均亮度（括號裡是 ≥250 的像素比例）：

| 地圖 | 原版 | 第一階段一鍵模式 | 第二階段一鍵模式 |
| --- | --- | --- | --- |
| prontera | 191.2（5.96%） | 182.6（0%） | 194.2（3.15%） |
| payon | 92.6 | 76.3 | 90.9 |
| geffen | 148.6 | 139.9 | 146.8 |
| pay_dun00 | 47.3 | 50.8（霧變淡，藍色不見） | 47.0 |
| gef_dun01 | 48.1 | 38.0 | 45.9 |
| niflheim | 56.1 | 35.9 | 54.0 |
| prt_church | 93.7 | 93.4 | 95.3 |

第一階段變暗的主因其實是霧（§4.4）和暗角。對照圖 `C/C_{地圖}.png`（左到右：原版、第一階段、第二階段）。

### 4.10 景深

- 畫面：預設俯角 50 時，主角附近的地面幾乎在同一個深度，效果主要來自移軸項，畫面上下緣輕微模糊（`D/D_prontera.png`、`D/D_payon.png`）。俯角壓到 30（`--pitch 30`）時，遠處的城牆和屋頂明顯虛化，主角和腳下的石板清楚，前方的路燈邊緣乾淨，背景沒有被主角的顏色糊到（`D/D30_prontera.png`、`D/crop30_prontera_0.png`、`D/D30_payon.png`）。
- 對話特寫時焦點在兩人中間（`closeup_final_all.png`）。
- 介面：名字、視窗、聊天在 `finish()` 之後畫，不會被模糊（`F/online_tab/step3.png`）。
- 成本（`B/D_*`，prontera 俯角 30，`--post-bench 1000`，三輪）：沒有景深的一鍵模式 0.108–0.116 ms，加上景深 0.174–0.190 ms，景深約 0.06–0.08 ms。
- 清楚範圍 35 單位、過渡 160、半徑 8 像素是 27 §2.2 的建議；強度與光圈的換算方式和移軸的 0.15／0.5 是推論值，只在 prontera、payon 看過。

### 4.11 光塵與陽光束

- 離線：payon、prt_church 一鍵模式加光塵和光束，和沒加的比（`F/F_payon.png`、`F/crop_payon.png`、`F/F_prt_church.png`、`F/crop_prt_church.png`）。光塵是畫面上零星的暖白小光點，光束在 payon 是草地上斜斜一道淡淡的亮帶，在教堂是地板上的柔光。差異圖放大 8 倍才看得清楚光束形狀（`F/diff_payon.png`），刻意調得很淡。
- 實機：skilltest1 在 payon 181,99，依序 `/graphics hd2d on`、`/weather dust`、`/weather sunbeam`、`/weather off`，聊天框回覆「Dust drifts in the air.」「Sunbeams fall.」，光點和右上的光束出現，介面清楚（`F/F_online_payon.png`），`restored_equal: true`。
- 夜晚的黃綠色只有單元測試：夜晚要實機狀態 149 或 160（`night.hpp`）。
- 俯視時光束頂端朝光線傾斜，投影到畫面上比較像斜躺的光帶，不像側視那樣從天而降。

### 4.12 HDR 場景

- niflheim `--effect-test 113`（Magnus Exorcismus），一鍵模式下 8 位元和 16 位元場景比較（8 位元用暫時的環境變數切換，已移除）：平均亮度都是 57.3；≥250 的像素 8 位元 0.93%、HDR 0%。HDR 的天使和光柱亮部有層次，邊緣帶一點暖色光暈，8 位元則是一片白（`E/E_magnus.png`：原版、8 位元、HDR；`E/E_magnus_crop.png` 放大）。
- 一般地圖：prontera、payon、niflheim 的一鍵模式在 HDR 前後的平均亮度相差不到 0.3 階，只有特效疊加處不同。

## 5. 和 27 的差異

| 27 寫的 | 實際做法與原因 |
| --- | --- |
| 鏡頭目前「僵硬死鎖座標」 | 原本就有平滑跟隨，預設開啟（`mouse_walk.hpp` `CameraFollow`，Camera.js 的 lerp），只是會隨幀率變化。新的平滑鏡頭是另一個選項，原本的保留不動 |
| 場景顏色緩衝改 `GL_RGBA16F` | 只在 HD-2D 畫面選項開著時用 `GL_RGBA16F`；地圖 shader 自己把顏色限制在 1 以內，只有加色混合能超過 1（§3.5） |
| 把 `ping_[0].depth` 綁進景深 | 場景是多重取樣的 renderbuffer，不能直接取樣；另外 blit 到一張深度貼圖（§3.4） |
| 景深在全解析度或 1/2 解析度 | 全解析度，一個 pass |
| 移軸遮罩 `abs(vUv.y - 0.52)` | 以焦點自己在畫面上的高度為中線，特寫時跟著移動 |
| ACES 近似色調映射 | 改成超過 0.95 才作用的肩部曲線 |
| 多層光暈「取代」單層 Bloom | 做成獨立的 `bloomMips` 開關，開著時取代單層，原本照 roBrowserLegacy 的 Bloom 保留 |
| 光暈直接疊回 | 五層總和先正規化，再乘 1.5 倍（§4.3） |
| 對話特寫俯角壓到 34 度 | 從 34 度往上找第一個看得到兩人的俯角（§3.2、§4.8） |
| 位置跟隨加 1～1.5 格前瞻 | 沒做 |
| `/graphics hd2d` 時配 35 度低俯角 | 一鍵模式不改俯角；壓低俯角會看到 14 格以外（§4.4） |
| 一鍵模式 FOV 26 | 用 24：在 prontera、payon 霧遮不住畫面上緣 |
| 光塵、光束用既有的天氣 `Batch` | 照做；另外有選項和依地圖自動，27 沒提 |
| 夜晚或特定地圖切換為螢火光點 | 夜晚（`night.hpp`）時光塵變黃綠；沒有另外的螢火地圖名單 |
| 快捷鍵 F11 或 Alt+G | Alt+G 已經是公會，改用 Alt+F11 |
| 修改 `npc_dialog.hpp` | 不用改：特寫從 `NpcWindow::npc()` 和單位位置算出來（`client_camera.cpp`） |
| Apple Silicon Mac 60 FPS | 只在 Windows（RTX 3090）量過 |

## 6. 還沒做與已知問題

- prontera 卡普拉特寫選到俯角 50 時，兩人比對話框和快捷列之間的空檔高，卡普拉頭頂碰到對話框下緣（`closeup_final_all.png` 左）。
- 受擊震動（0.4／0.55）只有單元測試和推算，還沒在野外實機確認手感。
- 景深：不寫深度的特效拿後面表面的模糊量，遠景上空的特效會跟著糊；模糊的前景不會擴散到後面清楚的像素上（只做「收集」，沒做前景外擴）。預設俯角下效果很輕。
- 光塵和光束的數量、亮度、依地圖名單都是推論值，夜晚顏色沒有實機看過。
- 開後處理時邊緣和沒開時並非逐像素相同（§4.2），截圖基準若是開著後處理拍的，需要重拍。
- 實機一鍵模式的每格 GPU 時間受驅動降頻影響（§4.6）；在 120 Hz 螢幕上偶爾低於 120 FPS。
