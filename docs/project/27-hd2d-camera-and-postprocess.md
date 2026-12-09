# 27 HD-2D 視覺後處理、空氣感天氣與動態鏡頭系統規劃

日期：2026-12-09

關聯文件：[28 自研 C# 後端伺服器規劃](28-csharp-server-and-roadmap.md) · [26 Blender 3D 地圖管線規劃](26-blender-3d-map-pipeline.md) · [HD 材質包](../development/hd-texture-pack.md) · [程式碼目錄結構](../development/source-layout.md) · [17 客戶端系統清單](17-client-systems.md)

## 實作狀態（2026-12-09 更新）

| 步驟 | 狀態 | 說明 |
| --- | --- | --- |
| Step 1 暗角、冷暖色調、色調映射 | 完成（分支 `feat/hd2d`） | 色調映射改用 0.95 起的肩部曲線；第二階段起，HD-2D 畫面選項開著時場景是 `GL_RGBA16F`（§2.1 第 2 部分） |
| Step 2 五層光暈 | 完成 | 獨立開關 `bloomMips`，原本的單層 Bloom 保留；門檻 0.95、貼圖 `R11F_G11F_B10F` |
| Step 3 景深 | 完成（第二階段） | `dof`、`dofStrength`、`dofAperture`、`dofTilt`，在一鍵模式裡；深度另外 blit 到貼圖，保留 MSAA 邊緣 |
| Step 4 平滑鏡頭、對話特寫、受擊震動、FOV | 完成 | 特寫依視線測試選俯角，不再固定 34 度；受擊震動只有單元測試；沒有前瞻偏移 |
| Step 5 光塵、陽光束 | 完成（第二階段） | `/weather dust`、`/weather sunbeam` 與 HD-2D 分頁的選項，不在一鍵模式裡；另有預設關閉的依地圖自動 |
| Step 6 一鍵模式與設定 | 完成需要的部分 | 畫面設定視窗的 HD-2D 分頁、`/graphics` 指令、Alt+F11、`--graphics` |

第一階段（使用者 2026-12-09 決定先做 Step 1、2、4、6）和第二階段（同日核准：修特寫遮擋、查實機後處理變慢、調數值、Step 3、HDR 場景、Step 5）的做法、驗證（和 main 的逐像素比對、MSAA 邊緣、FPS、實機卡普拉特寫）、和本文的差異與待辦，都寫在 [HD-2D 畫面](../development/ro-client-features/hd2d.md)。以下各節是 2026-12-09 的原始規劃，沒有跟著改；和實作不同的地方見該文 §5。

查證本文時發現的出入：

- §0 第 2 點：地圖 shader 的丟棄條件是 `color.a < u_alpha_cut`，`u_alpha_cut` 是 0.1（`ro_client/src/render/map_renderer.cpp` 的 `scene_alpha_cut`），不是寫死的 0.1。
- §2.1 的行號：`GL_RGBA8` 在 main 的 `post_process.cpp` 第 346 行，深度 renderbuffer 在第 354–359 行。
- §1 第 5 點說鏡頭「僵硬死鎖座標」不正確：原本就有平滑跟隨（`ro_client/src/app/mouse_walk.hpp` 的 `CameraFollow`，照 Camera.js 每格移動 `min(dt*0.006, 1)`，預設開啟），只是手感隨幀率改變。
- §2.6 第 4 點建議的快捷鍵 Alt+G 已經是公會視窗。

---

## 0. 背景與現有程式碼地基（原始碼查證）

RO 先天就是「3D 場景網格 ＋ 2D 像素紙娃娃立牌（Billboard）」的 2.5D 結構，與《歧路旅人》（Octopath Traveler）代表的 **HD-2D** 美術架構完全同源。檢查目前 `ro_client` 原始碼，實作 HD-2D 最關鍵的三項底層條件其實已經就位：

1. **介面與 3D 後處理已徹底分離**：`ro_client/src/app/client_app.hpp` 將每幀繪製切為 12 個階段。階段 1～7（地形、紙娃娃、水面、技能特效、天氣）在 `post_process.begin()` 與 `post_process.finish()` 之間畫入離屏 FBO；階段 8～12（頭頂名字與血條、UI 視窗、HUD、游標）則在 `finish()` 之後以全螢幕原生解析度疊上（見 `ro_client/src/render/post_process.hpp`）。因此無論疊加多強的景深模糊與暗角，**文字與 UI 視窗永遠保持 100% 銳利**。
2. **紙娃娃透明邊緣已做深度丟棄（Alpha Discard）**：`ro_client/src/render/map_renderer.cpp` Fragment Shader 已執行 `if (... color.a < 0.1) discard;`，角色立牌四周的透明像素不會寫入深度緩衝，開啟真實 3D 景深時角色周圍不會切出長方形清晰框。
3. **已有後處理、HD 材質包、全俯角鏡頭與多樣天氣骨架**：`ro_client/src/render/post_process.cpp` 已具備 Ping-Pong FBO 與單層 Bloom／FXAA／CAS／Vibrance；`assets/hd/` 已完成全地圖 AI 放大 HD 材質包即時切換（見 [hd-texture-pack.md](../development/hd-texture-pack.md)）；`ro_client/src/app/camera_tilt.hpp` 已解鎖 `5°～89°` 鏡頭俯角；`ro_client/src/weather/weather.hpp` 已實作雨（含地面水窪反射與閃電）、雪、櫻花、楓葉、煙火與雲朵，且支援 3D 深度測試與加色混合（Additive Blending）。

本規劃在此基礎上，無須依賴重做地圖或新 Server，直接讓既有與新製地圖都具備完整的 HD-2D 光影、空氣感與電影感鏡頭，並保留一鍵切回經典原味畫面的開關。

---

## 1. 實作的效果

完成後在遊戲內可呈現以下五項視覺與互動效果：

1. **真實 3D 移軸微縮景深（Tilt-Shift Bokeh Depth of Field）**：
   鏡頭自動對焦於主角（或對話焦點）所在的真實 3D 距離，主角與同距離的地面紋理銳利清晰；比主角更遠的遠方城牆、山景，以及比主角更貼近鏡頭的前景屋頂、樹冠，隨真實深度差自然散開成柔和的圓盤散景（Bokeh），讓整座城鎮呈現精緻立體的袖珍模型箱庭感。
2. **多層 HDR 柔和空氣光暈（Multi-Mip Bloom）**：
   改善目前單層 `1/4` 緩衝光暈過窄的問題。升級為浮點 HDR 與 5 層降／升採樣光暈後，街燈、火把、傳送陣、魔法技能與水面高光會向外自然暈開大範圍且無方格邊緣的溫暖光氣。
3. **電影感暗角與冷暖色調分級（Vignette & Color Grading）**：
   畫面四個角落柔和壓暗，把視覺重心自然聚攏在角色周圍；同時提供可微調的冷暖色調對比（陰影微偏冷藍、受光亮部偏暖金），消除早期點陣貼圖灰平的色感。
4. **空氣感環境天氣（飄浮光塵／螢火 ＋ 斜射陽光束 God Rays）**：
   森林、神殿與室內地圖空氣中緩慢漂浮微小的發光塵埃（夜晚或特定地圖可切換為螢火光點），當光塵飄進前景或遠景失焦區時，會自動被 3D 景深糊成夢幻的大顆光斑；搭配從畫面斜上方灑落的半透明暖色陽光束，補齊 HD-2D 招牌的空氣體積感。
5. **動態電影感鏡頭與一鍵風格切換**：
   - **平滑阻尼跟隨**：角色起步與停下時，鏡頭帶約 `0.1 秒` 的柔和彈簧慣性滑動，不再僵硬死鎖座標。
   - **NPC 對話自動特寫**：點選 NPC 開啟對話框時，鏡頭自動平滑拉近、微壓低俯角並將焦點移至主角與 NPC 中間，背景因景深自動虛化；對話結束平滑退回原視角。
   - **戰鬥打擊微震動**：暴擊或大招命中時產生極短促的衰減微震動（可於設定開關）。
   - **透視感與一鍵切換**：支援調整垂直視角（原版長焦 `FOV 15°` ↔ 箱庭透視 `FOV 25°～28°`），並提供快捷鍵（及 `/graphics hd2d on|off`）一秒在「經典 RO 原味畫面」與「HD-2D 現代畫面」之間無縫切換。

---

## 2. 實作的方法

### 2.1 `PostProcess` FBO 升級：可取樣深度貼圖與 `GL_RGBA16F`（`ro_client/src/render/post_process.hpp/.cpp`）

目前 `post_process.cpp` 有兩處限制了 HD-2D 效果：
- 第 354–359 行：`ping_[0].depth` 使用 `GL_RENDERBUFFER`（`GL_DEPTH24_STENCIL8`），Fragment Shader 無法取樣像素深度。
- 第 347 行：顏色貼圖使用 8-bit `GL_RGBA`，亮度超過 `1.0` 在進後處理前就被截斷。

**具體改法**：
1. **深度緩衝改為 `GL_TEXTURE_2D`**：
   對 `with_depth == true` 的 `ping_[0]`，改用 `glGenTextures(1, &t.depth)` 建立 2D 貼圖，呼叫 `glTexImage2D(GL_TEXTURE_2D, 0, GL_DEPTH24_STENCIL8, w, h, 0, GL_DEPTH_STENCIL, GL_UNSIGNED_INT_24_8, nullptr)`，濾鏡設為 `GL_NEAREST` 與 `GL_CLAMP_TO_EDGE`，並以現有已載入的 `framebuffer_texture(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_TEXTURE_2D, t.depth, 0)` 綁上 FBO（不需新增任何 OpenGL 擴充函式指標，macOS OpenGL 4.1 Core 與 Windows 皆原生支援）。
2. **HDR 浮點顏色緩衝**：
   將 `ping_[0..1].texture` 與 Bloom Mip 貼圖的 internal format 改為 `GL_RGBA16F`（type `GL_HALF_FLOAT`），讓魔法特效、閃電與高光疊加可保留 `> 1.0` 的真實動態範圍，直到最後一個 Tone Mapping Pass 再壓回螢幕 `[0, 1]`。

### 2.2 真實 3D 移軸景深 Shader（Depth Linearization & Vogel Disk Bokeh）

1. **還原真實 Eye-Space 深度**：
   對照 `ro_client/src/world/world.hpp`，投影矩陣固定使用 `near = 10.0f`、`far = 5000.0f`（之後若改為動態則由 uniform `uNear`、`uFar` 傳入）。在 DoF Fragment Shader 取樣 `uDepthTexture` 得到非線性深度 $d \in [0, 1]$，轉為 NDC $z = 2d - 1$ 後還原真實距離：
   $$z_{\text{eye}} = \frac{2 \cdot u_{\text{near}} \cdot u_{\text{far}}}{u_{\text{far}} + u_{\text{near}} - z \cdot (u_{\text{far}} - u_{\text{near}})}$$
2. **計算彌散圓（Circle of Confusion, CoC）**：
   鏡頭注視點（主角腳底或對話中點）到鏡頭的真實距離即為對焦平面 $z_{\text{focus}} = \text{camera.distance}$。設清晰區半寬 `uDofClear`（例如 `35.0` world units，約 7 格）與過渡寬度 `uDofRange`（例如 `160.0` world units）：
   $$\text{coc}_{\text{depth}} = \text{clamp}\left(\frac{|z_{\text{eye}} - u_{\text{focusDist}}| - u_{\text{dofClear}}}{u_{\text{dofRange}}}, 0.0, 1.0\right)$$
   另提供輕微移軸輔助係數 `uTiltShift`（依垂直螢幕座標 `abs(vUv.y - 0.52)` 補強上下邊緣失焦），使室內小房間或平坦廣場同樣保有微縮箱庭感：
   $$\text{coc} = \text{clamp}(\max(\text{coc}_{\text{depth}}, \text{tiltMask} \cdot u_{\text{tiltShift}}), 0.0, 1.0)$$
3. **散景取樣與防前景滲色（Anti-Bleeding）**：
   在全解析度（或 `1/2` 解析度緩衝）使用 **16 點黃金角螺旋（Vogel Disk）** 圓盤取樣，半徑為 $\text{coc} \cdot u_{\text{maxBlurRadius}}$（約 `6.0～10.0` px）。為防止清晰主角的邊緣顏色外溢糊到背後的遠景上：當鄰近取樣點 $i$ 比中心點更靠近焦平面（$z_i$ 落在清晰區而中心點在遠景失焦區）時，該取樣點權重乘上自身的 $\text{coc}_i$，即可徹底消除主角外圍的模糊殘影。

### 2.3 五層 Mip-Chain 柔和光暈（Dual-Kawase / Tent Filter Bloom）

將 `PostProcess` 原本單一的 `Target bloom_` 擴充為 `std::array<Target, 5> bloom_mips_`（尺寸依序為場景的 `1/2`、`1/4`、`1/8`、`1/16`、`1/32`，皆無深度附件）：

1. **Prefilter + Downsample 第 0 層**：沿用現有 Soft-Knee 亮度門檻擷取高光，並加入 4 區塊 Karis 亮度加權平均，抑制單一極亮像素在鏡頭轉動時閃爍（Fireflies）。
2. **逐層 Downsample（`0 → 4`）**：每層以雙線性取樣偏移（Dual-Kawase 5-tap 或 Call of Duty 13-tap 濾鏡）平滑縮小一半。
3. **逐層 Tent Upsample（`4 → 0`）**：從最小的 `1/32` 層開始，用 `3×3` Tent 濾鏡（權重 `1, 2, 1 / 2, 4, 2 / 1, 2, 1` 除以 16）放大並以衰減權重（`uBloomScatter`，預設 `0.75`）加回上一層，最後將第 0 層疊回主畫面。五層加總的顯示卡耗時在現代 GPU 上通常低於 `0.2 ms`（推論），卻能產生極寬廣柔和的空氣光暈。

### 2.4 暗角與冷暖色調映射（Vignette & Tone Mapping Pass）

在 Bloom 與 DoF 之後、FXAA／CAS 之前新增 `tone_vignette_` Shader：
1. **冷暖色調分級**：計算像素亮度 $L$，暗部混入微幅冷藍陰影色（如 `vec3(0.93, 0.96, 1.04)`）、中亮部混入微幅暖金色（如 `vec3(1.03, 1.00, 0.95)`），強度由 `uWarmCool` 控制（`0.0` 為原色）。
2. **ACES 近似 Tone Mapping**：將 `GL_RGBA16F` 的高動態範圍柔和壓回 `[0, 1]`，確保強光中心飽和不死白。
3. **橢圓暗角（Vignette）**：
   ```glsl
   vec2 centered = (vUv - vec2(0.5)) * vec2(uAspect * 0.75, 1.0);
   float vig = 1.0 - uVignetteStrength * smoothstep(uVignetteInner, uVignetteOuter, length(centered));
   color *= vig;
   ```

### 2.5 空氣感環境天氣（擴充 `ro_client/src/weather/weather.hpp/.cpp`）

直接利用 `Weather` 現有的 `Batch`（`additive = true, depth_test = true`）新增兩種環境效果，因為 `ClientApp::render_weather()`（`ro_client/src/render/render_overlays.cpp`）在呼叫 `weather.draw()` **之後**才執行 `post_process.finish()`，這兩種粒子會自動套用上面的 HDR Bloom 與 3D 景深：
1. **飄浮光塵／螢火（`Dust`）**：
   - 在主角周圍 `±60` world units（`±12` 格）、高度 `1.0～35.0` 的盒狀區域內維持約 80～120 顆微粒；主角移動時超出邊界的粒子以環狀捲動（Wrap-around）重定位到前方，無須重新生成。
   - 貼圖由程式啟動時動態點陣化一張 `32×32` 徑向二次衰減柔光圓點（不依賴 GRF 外部圖檔），每顆粒子以獨立相位做緩慢正弦漂浮與明暗呼吸，色彩依地圖日夜（`ro_client/src/weather/night.hpp`）自動在「暖白微塵」與「黃綠螢火」間切換。
2. **斜射陽光束（`Sunbeams`）**：
   - 在主角視野範圍內擺放 6～10 道沿主光源方向斜切向地面的長條半透明漸層 Quad（程序化生成橫向高斯柔邊、縱向頂強底弱的漸層貼圖），隨時間緩慢橫移明暗。
   - 當某道光束與鏡頭或主角距離過近（`< 25` world units）時自動將 Alpha 淡出至 `0`，防止擋住戰鬥視線。

### 2.6 動態電影感鏡頭控制器（擴充 `ro_client/src/world/world.hpp` 與 `ro_client/src/app/client_update.cpp`）

將 `struct Camera`（`ro_client/src/world/world.hpp`）由原本直接寫入當前值，升級為**「目標值（Goal）＋ 指數阻尼平滑值（Current）」**雙層結構：

1. **與幀率無關的指數平滑（Frame-rate Independent Damping）**：
   新增 `Vec3 focus_pos`（當前注視點）與 `float fov = vertical_fov`（當前視角），以及對應目標值 `goal_pos`、`goal_yaw`、`goal_pitch`、`goal_distance`、`goal_fov`。每幀依經過時間 $\Delta t$（ms）推進：
   $$\text{current} \mathrel{+}= (\text{goal} - \text{current}) \cdot \left(1 - e^{-\Delta t / \tau}\right)$$
   - 位置跟隨時間常數 $\tau_{\text{pos}} \approx 85\text{ ms}$（並可依主角移動方向加 `1.0～1.5` 格的微小前瞻偏移 Look-ahead）；
   - 距離／俯角／FOV 時間常數 $\tau_{\text{lens}} \approx 130\text{ ms}$；
   - 過圖（傳送或剛進場第 0 幀）時直接 `snap()` 將 Current 對齊 Goal，避免鏡頭從 `(0,0)` 飛過來；關閉平滑鏡頭選項時 $\tau \to 0$ 退回原版即時鎖定。
2. **NPC 對話自動特寫**：
   當 `npc_dialog` 處於開啟狀態且記錄了互動 NPC 的世界座標 $P_{\text{npc}}$ 時（可於設定開關）：
   - `goal_pos` 自動移往 $\frac{1}{2}(P_{\text{hero}} + P_{\text{npc}}) + (0, 3.5, 0)$；
   - `goal_distance` 縮近為 $\min(\text{user\_distance}, 260.0\text{f})$、`goal_pitch` 柔和壓至 $\min(\text{user\_pitch}, 34.0\text{f})$；
   - 由於 DoF 的 $z_{\text{focus}}$ 綁定當前 `camera.distance`，主角與 NPC 會正好落在清晰焦平面上，背後的街道與路人自然虛化。關閉對話框後自動平滑彈回玩家原本的 `user_distance` 與 `user_pitch`。
3. **打擊微震動（Trauma Shake）**：
   `Camera` 新增 `float trauma = 0`（範圍 `0..1`，每秒線性衰減 `3.0`）。收到自身暴擊或大招命中封包時呼叫 `add_trauma(0.35f)`，在 `Camera::update` 計算 `eye` 時疊加振幅與 $\text{trauma}^2$ 成正比的高頻正弦微偏移（最大約 `1.2` world units）。
4. **HD-2D 一鍵預設組與設定持久化（`ro_client/src/render/graphics_option.hpp/.cpp`）**：
   - 在 `GraphicsOptions` 加入：`hd2d`（總開關，可與既有 HD 材質包開關搭配）、`dof`、`dof_aperture`、`vignette`、`vignette_strength`、`warm_cool`、`dust`、`sunbeams`、`smooth_camera`、`dialog_camera`、`camera_shake`、`fov`（預設經典 `15°`，開啟 `hd2d` 時推薦 `26°` 並配低俯角 `35°` 搭配既有 `ro_client/src/weather/sky.hpp` 與 `ro_client/src/render/map_fog.hpp` 融合地平線）。
   - 全數寫入 `Preferences`（`Graphics.*`）存檔，支援聊天指令 `/graphics hd2d on|off` 與快捷鍵（可在 `ro_client/src/app/key_bindings.hpp` 新增一項預設快捷鍵，如 `F11` 或 `Alt+G`）即時切換。

---

## 3. 實作的步驟

這套系統可直接拿現有的 `prontera`、`payon`、`geffen` 實機驗證，建議分六步依序合入：

### Step 1：升級 `PostProcess` FBO 為 HDR `GL_RGBA16F` ＋ 可取樣深度貼圖，實作暗角與調色
- **修改位置**：`ro_client/src/render/post_process.hpp/.cpp`、`ro_client/src/render/graphics_option.hpp/.cpp`。
- **做法**：將 `ping_[0].depth` 改為 `GL_TEXTURE_2D`（`GL_DEPTH24_STENCIL8`），顏色緩衝改為 `GL_RGBA16F`，新增 `tone_vignette_` Pass（含暗角與冷暖調色）及 `/graphics vignette on|off`。
- **驗收**：編譯通過全套 `ctest`；執行 `./dist/ro_client --map prontera` 切換 `/graphics vignette on` 確認四角柔和壓暗、UI 視窗與文字不受影響且無 OpenGL 錯誤。

### Step 2：升級為 5 層 Mip-Chain HDR Bloom
- **修改位置**：`ro_client/src/render/post_process.hpp/.cpp`。
- **做法**：以 5 層 `bloom_mips_`（Downsample + Karis 防閃爍 + Tent Upsample）取代原本單張 `1/4` `bloom_` 緩衝。
- **驗收**：在 `prontera` 傳送點與 `geffen` 魔法塔旁開啟 `/graphics bloom on`，比對新舊截圖確認光暈柔和擴散、轉動鏡頭時高光邊緣無像素閃爍。

### Step 3：實作真實 3D 移軸景深（Tilt-Shift Bokeh DoF）
- **修改位置**：`ro_client/src/render/post_process.hpp/.cpp`、`ro_client/src/render/render_overlays.cpp`（呼叫 `post_process.finish` 處傳入 `camera.distance`、`near`、`far`）。
- **做法**：將 `ping_[0].depth` 綁入 `GL_TEXTURE2`，實作線性深度轉換、CoC 計算與 16 點 Vogel Disk Anti-Bleeding 散景 Shader，加入 `/graphics dof on|off`。
- **驗收**：在 `prontera` 把鏡頭俯角壓到 `30°`（Shift＋右鍵拖曳），確認主角與腳下石磚銳利清晰、遠方教堂與貼近鏡頭的前景樹頂自然圓盤虛化，且主角身體輪廓周圍無透明長方形硬邊。

### Step 4：實作動態鏡頭（平滑跟隨、FOV、NPC 對話特寫、微震動）
- **修改位置**：`ro_client/src/world/world.hpp`、`ro_client/src/app/client_update.cpp`、`ro_client/src/ui/npc_dialog.hpp`、`ro_client/tests/`（新增 `camera_hd2d_test.cpp`）。
- **做法**：為 `Camera` 加上指數阻尼平滑、過圖 `snap()`、`fov` 參數、對話中點特寫目標切換與 `trauma` 衰減震動。
- **驗收**：單元測試驗證阻尼收斂與過圖瞬移不殘留舊座標；實機測試走路鏡頭滑順跟隨、點普隆德拉卡普拉對話時鏡頭自動推近並虛化背景、關閉對話平滑復位。

### Step 5：加入空氣光塵（`Dust`）與斜射陽光束（`Sunbeams`）天氣
- **修改位置**：`ro_client/src/weather/weather.hpp/.cpp`、`ro_client/src/weather/weather_command.cpp`、`ro_client/tests/weather_extra_test.cpp`。
- **做法**：在 `Weather` 實作程序化柔光圓點貼圖與斜射光幕批次，支援 `/weather dust`、`/weather sunbeam` 及地圖預設自動啟用。
- **驗收**：在 `payon`（斐揚竹林）開啟光塵與陽光束，確認光塵在前景失焦區化為柔和散景光斑、陽光束靠近主角時自動淡出不刺眼。

### Step 6：整合「HD-2D 一鍵模式」與設定介面驗收
- **修改位置**：`ro_client/src/render/graphics_option_window.cpp`、`ro_client/src/app/key_bindings.hpp/.cpp`、`ro_client/src/app/preferences.cpp`。
- **做法**：在圖像設定視窗補齊 HD-2D 總開關與細項滑桿，綁定一鍵切換快捷鍵，設定自動寫入偏好設定檔。
- **驗收**：以 `--screenshot` 導出同一場景「經典原味模式 vs HD-2D 模式」對照圖，確認 Apple Silicon Mac 與 Windows 在 `1280×800`（含 Retina 高 DPI 縮放）穩定維持 60+ FPS，並通過全套 `ctest`。
