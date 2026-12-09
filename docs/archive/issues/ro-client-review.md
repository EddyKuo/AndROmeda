# `ro_client` 程式碼審查紀錄

- 審查日期：2026-12-05（增量更新至 `1f5cb9b`）
- 涵蓋範圍：`ro_client/CMakeLists.txt`、`ro_client/src/*`、`ro_client/tests/*`
- 相關既有紀錄：[2026-12-05 程式碼審查](code-review-2026-12-05.md)（已記錄丟棄確認競態、彈藥狀態、裝備／背包點擊層級與傳送例外退出等問題）、[GND 坡面明暗斷層](terrain-flat-shading.md)

---

## Critical

### 1. 地圖切換失敗時 `world.renderer` 變為空指標，主迴圈隨即空指標解參考當機
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L471-L479)（`enter`）、[L956-L960](../../../ro_client/src/app/main.cpp#L956-L960)（`Online::update`）、[L3240](../../../ro_client/src/app/main.cpp#L3240)（`run`）
- **現象與原因**：
  `enter()` 在載入新場景與建構 `MapRenderer` 之前就先執行 `world.renderer.reset()`（第 472 行）。線上換圖時若 `load_scene()` 或 `MapRenderer` 拋出例外（例如新地圖缺檔或損毀），`Online::update()`（第 956–960 行）會捕捉 `const std::exception&`、重置 `link_` 並正常回到主迴圈；主迴圈接著在第 3240 行無條件呼叫 `world.renderer->draw(...)`，立即觸發空指標當機。
- **建議修正**：先將 `next_map` 與 `next_renderer` 建構在區域變數中，確認完全成功後再原子替換 `world.map` 與 `world.renderer`（且在繪圖前仍防禦性檢查 `if (world.renderer)`）。

---

## High

### 2. [部分已修] GPU Shader Program 洩漏（`glDeleteProgram` 未載入也未呼叫）
- **2026-12-05 增量追蹤（`1f5cb9b`）**：[ro_client/src/render/gl.hpp](../../../ro_client/src/render/gl.hpp#L38) 已載入 `glDeleteProgram`（且新 renderer 皆有呼叫），但 `MapRenderer::~MapRenderer()`（[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L280-L293)）仍未釋放 `program_`。
- **位置**：[ro_client/src/render/gl.hpp](../../../ro_client/src/render/gl.hpp#L7-L36)（`RO_GL_FUNCTIONS`）、[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L115)、[L254-L267](../../../ro_client/src/render/map_renderer.cpp#L254-L267)
- **現象與原因**：`MapRenderer` 建構時建立 `program_ = glCreateProgram()`，但 `gl.hpp` 未載入 `glDeleteProgram`，解構子 `~MapRenderer()` 也完全沒有釋放 `program_`。線上模式每次換圖都會重建 `MapRenderer`，持續洩漏 OpenGL program 物件。
- **建議修正**：在 `RO_GL_FUNCTIONS` 加入 `X(PFNGLDELETEPROGRAMPROC, glDeleteProgram)`，並在 `~MapRenderer()` 釋放 `program_`。

### 3. 缺檔貼圖共用 `white_` fallback，解構時對同一 handle 重複呼叫 `glDeleteTextures`
- **位置**：[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L263-L280)（`MapRenderer::~MapRenderer`、`MapRenderer::texture`）
- **現象與原因**：任何缺失或解析失敗的貼圖都會把 `white_` 存入 `textures_`（第 271、278 行）。解構時第 263 行對每個 `textures_` 項目呼叫 `glDeleteTextures`，第 264–266 行又再刪除一次 `white_`，造成同一個 GL texture handle 被重複刪除多次。
- **建議修正**：在 `textures_` 迴圈中跳過 `white_`（`if (id && id != white_)`），或於 `textures_` 內存 `0` 並在查詢時回傳 `id ? id : white_`。

### 4. Shader 編譯／連結或 `MapRenderer` 建構期拋例外時洩漏 GPU 物件，且未輸出 link log
- **位置**：[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L69-L81)（`compile`）、[L114-L252](../../../ro_client/src/render/map_renderer.cpp#L114-L252)（`MapRenderer::MapRenderer`）
- **現象與原因**：
  - `compile()` 編譯失敗拋例外前未呼叫 `glDeleteShader(shader)`。
  - `MapRenderer` 連結失敗（第 123 行）既未呼叫已載入的 `glGetProgramInfoLog` 記錄錯誤，也未刪除 `vs`、`fs`、`program_`。
  - 建構子中段拋例外時不會執行 `~MapRenderer()`，已建立的 VAO/VBO/貼圖／shader 全部洩漏。
- **建議修正**：失敗路徑補齊 `glDeleteShader`/`glDeleteProgram` 與 `glGetProgramInfoLog`，並將資源清理抽成 `destroy()`，在解構子與建構子 `catch (...)` 共用（或以小型 RAII 封裝）。

### 5. 視窗最小化（`width == 0`）造成 `perspective()` 與 `pick()` 除以零（`+inf`/`NaN`）及無窮迴圈風險
- **位置**：[ro_client/src/render/math.hpp](../../../ro_client/src/render/math.hpp#L37-L46)（`perspective`）、[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L353-L354)（`Camera::update`）、[L364-L374](../../../ro_client/src/app/main.cpp#L364-L374)（`pick`）、[L384-L397](../../../ro_client/src/app/main.cpp#L384-L397)（`save_screenshot`）、[L2743](../../../ro_client/src/app/main.cpp#L2743)
- **現象與原因**：Windows 視窗最小化時 `SDL_GetWindowSizeInPixels` 回傳 `0, 0`。`Camera::update` 僅防 `height == 0` 未防 `width == 0`，使 `aspect == 0.0f` 傳入 `perspective()` 產生 `m[0] = +inf` 並污染投影與逆矩陣。`pick()` 未檢查 `width == 0`、`height == 0`、`p[3] == 0` 或 `length` 為 `+inf`（`for (float t = 0; t < length; t += 0.5f)` 會陷入無窮迴圈）。`save_screenshot()` 亦未檢查 `width <= 0 || height <= 0`。
- **建議修正**：`aspect` 分子分母皆用 `std::max(..., 1)`；`pick()` 與 `save_screenshot()` 驗證尺寸與有限性；最小化時跳過該幀繪製。

### 6. `TextRenderer` 讀取空白／截斷字型檔會越界讀取，`render()` 有無號配置下溢風險
- **位置**：[ro_client/src/render/text.cpp](../../../ro_client/src/render/text.cpp#L44-L52)（`TextRenderer::TextRenderer`）、[L78-L96](../../../ro_client/src/render/text.cpp#L78-L96)（`TextRenderer::render`）
- **現象與原因**：`stbtt_GetFontOffsetForIndex` 不收長度參數，直接從指標讀表頭；若字型檔為空或小於 12 bytes 會空指標解參考或越界讀取。`render()` 未擋 `pixel_height <= 0` 或負字距導致 `w <= 0`／`h <= 0`，使 `std::size_t(w) * h` 下溢成超大數字觸發 `std::bad_alloc`。
- **建議修正**：呼叫 `stbtt_GetFontOffsetForIndex` 前確認 `font_->data.size() >= 12` 並檢查 `offset < font_->data.size()`；`render()` 檢查 `pixel_height > 0` 並對 `w`、`h` 下限夾為 `1`。

### 7. 頭上表情（Emote）把所有 ACT 圖層壓在 `(0, 0)` 且未防護 `NaN`／非正數 `action.interval`
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L3410-L3417)
- **現象與原因**：`ro::rasterize()` 以 `DrawCommand::x, y` 決定圖層位置（見 `ro_core/src/sprite_raster.cpp:80-81`），而第 3416 行傳入 `{0, layer, 0, 0}` 而非 `{0, layer, layer.position.x, layer.position.y}`（對照 `ro_studio/src/studio_window.cpp:383`），導致多圖層表情氣泡全部重疊在原點。此外若 `action.interval` 為 `NaN`，`std::size_t(shown.age_ms / frame_ms)` 為 UB；若 `<= 0` 會被夾成 `1.0ms`（1000 FPS）而非 `150ms` 預設值。
- **建議修正**：傳入 `{0, layer, layer.position.x, layer.position.y}`，並以 `(std::isfinite(action.interval) && action.interval > 0) ? double(action.interval) * 24.0 : 150.0` 計算影格時間。

---

## Medium

### 8. OpenGL Texture Unit 狀態污染、`draw_overlay`/`draw_billboard` 缺設定與 `lightmap_` 邊界滲色
- **位置**：[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L83-L101)、[L161-L166](../../../ro_client/src/render/map_renderer.cpp#L161-L166)、[L350-L391](../../../ro_client/src/render/map_renderer.cpp#L350-L391)、[L393-L439](../../../ro_client/src/render/map_renderer.cpp#L393-L439)
- **現象與原因**：
  - `draw_overlay()`（第 352 行）與 `draw_billboard()`（第 396 行）都在 `glActiveTexture(GL_TEXTURE0)` 之前就 `glBindTexture(GL_TEXTURE_2D, sprite_)`，若當下啟用中的是 `GL_TEXTURE1`，會覆蓋 `GL_TEXTURE1` 綁定。
  - `draw_overlay()` 未設 `GL_CLAMP_TO_EDGE`，兩函式均未綁定 `u_texture_ = 0`。
  - `lightmap_`（第 162–165 行）沿用 `upload_texture()` 的 `GL_REPEAT` 再改 `GL_LINEAR`，圖集最外緣像素會跨邊界滲色。
- **建議修正**：先 `glActiveTexture(GL_TEXTURE0)` 再 `glBindTexture`；為 `sprite_` 與 `lightmap_` 明確設定 `GL_CLAMP_TO_EDGE`；補設 `u_texture_` uniform。

### 9. Shader 問題：非等比／鏡像縮放法線錯誤、`normalize(vec3(0))` 產生 `NaN`、`alpha < 0.1` 裁切反鋸齒文字
- **位置**：[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L35)、[L53-L57](../../../ro_client/src/render/map_renderer.cpp#L53-L57)
- **現象與原因**：
  1. `mat3(u_model) * a_normal` 在 RSW 常見的非等比或負縮放（鏡像）擺設下會造成法線偏移或翻轉，影響打光方向。
  2. 退化三角形（零法線）呼叫 `normalize(v_normal)` 在 GLSL 中為未定義（可能輸出 `NaN` 黑塊）。
  3. UI 與字型 overlay 共用同一個 fragment shader，第 54 行 `if (color.a < 0.1) discard;` 會硬切掉反鋸齒文字與半透明框邊緣。
- **建議修正**：改用逆轉置法線矩陣（`transpose(inverse(mat3(u_model)))` 或 CPU 預傳 uniform）；`normalize` 前檢查 `length(v_normal) > 0.0`；overlay 關閉 alpha discard 或改用專用 UI shader。

### 10. NPC 文字／數字輸入對話框按下空白鍵會直接送出關閉
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L2806-L2814)
- **現象與原因**：只要 `npc_window.place.visible` 為真，按 `SDLK_SPACE` 就會呼叫 `npc_button()`，導致在 `Wait::text` / `Wait::number` 輸入模式下打空白鍵直接送出未完成文字。
- **建議修正**：僅在非文字／數字輸入模式時允許空白鍵觸發 `npc_button()`。

### 11. 主迴圈 `ms`（delta-time）未設上限，載圖或拖曳視窗後時間暴衝
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L3210-L3235)
- **現象與原因**：`ms = double(now - last) / 1e6` 未做夾限。換圖或 Windows 拖曳視窗標題列造成數秒阻塞後，單幀 `ms` 暴衝會讓所有移動中的實體直接跳到終點，並一次清除所有傷害數字、對話泡泡、表情與詠唱條。
- **建議修正**：將 `ms` 夾限（如上限 `100.0ms`），並在阻塞載圖結束後重設 `last = SDL_GetTicksNS()`。

### 12. Billboard 深度排序忽略地形高度（固定 `y = 0`）
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L3260-L3262)（`depth_of`）
- **現象與原因**：繪製、拾取與標籤皆取 `feet_y = altitude.height_at(who.x, who.z)`，但 `depth_of` 寫死 `y = 0`。在 50° 俯角下，斜坡／橋面高度對視空間 Z 影響顯著（約 `0.77 * feet_y`），造成前後遮擋順序錯亂。
- **建議修正**：在 `depth_of` 中同樣取用 `feet_y` 計算視空間深度。

### 13. `name_images` 文字快取無限成長且快取鍵漏掉 alpha
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L2218-L2224)
- **現象與原因**：每次變動的 HP 文字、傷害數字、聊天泡泡、物品堆疊標籤都會寫入 `name_images` 且永不釋放；同時快取鍵只取 RGB 未含 `color[3]`。長時間執行會持續佔用記憶體。
- **建議修正**：改為有上限的 LRU／過期回收快取（並於換圖時清理），且將 `color[3]` 納入鍵值。

### 14. 初始化期例外會洩漏 SDL3 Window / GL Context 且未呼叫 `SDL_Quit`
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L1851-L1862)、檔尾清理區段
- **現象與原因**：`SDL_Init`、`SDL_CreateWindow`、`SDL_GL_CreateContext` 僅在函式末尾手動釋放，中間任何例外都會跳過清理。
- **建議修正**：以 RAII guard 封裝三者並宣告在 `World` 之前，確保任何退場路徑皆依正確順序先銷毀 `World` 再釋放 GL context 與 SDL。

### 15. UI 視窗層級與點擊順序不一致（延伸）、`--no-labels` 下隱藏彈窗仍攔截輸入、拖曳丟棄漏判多個視窗
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L2806-L2814)、[L3158-L3163](../../../ro_client/src/app/main.cpp#L3158-L3163)、[L3454-L3619](../../../ro_client/src/app/main.cpp#L3454-L3619)
- **現象與原因**：除 [code-review-2026-12-05.md](code-review-2026-12-05.md) 已記的裝備／背包點擊重疊外，另發現：
  1. `npc_window` 繪在 `shop`、`amount_prompt`、`death_notice` 之上，但點擊命中順序與繪製順序不一致。
  2. 在 `--no-labels` 或缺字型（`!text`）時，封包仍會開啟 `npc_window`／`shop` 並攔截鍵盤滑鼠輸入，但畫面完全沒畫出視窗。
  3. 物品拖曳放開時的 `over_window`（第 3158–3163 行）漏列 `storage_window`、`shop`、`party_window`、`invite_box`、`basic_info`、`amount_prompt`、`death_notice`，拖到商店或倉庫外框放開可能誤判為丟到地上。
- **建議修正**：統一由單一 Z-order 清單驅動繪製與反序點擊判定；`!text` 時不讓隱藏視窗攔截輸入；補齊 `over_window` 涵蓋所有可見 UI 視窗。

### 16. SDL3 實體像素尺寸與邏輯滑鼠座標混用（HiDPI 縮放偏移）
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L2743)、滑鼠事件與 UI 繪製座標
- **現象與原因**：畫面版面與 `pick()` 使用 `SDL_GetWindowSizeInPixels`（實體像素），但 SDL3 滑鼠事件座標為邏輯視窗座標。當 `SDL_GetWindowPixelDensity(window) != 1.0f`（HiDPI macOS / Wayland）時，所有點擊、拾取與拖曳都會偏移。
- **建議修正**：依 `SDL_GetWindowPixelDensity(window)` 轉換滑鼠座標，或將 UI／輸入統一維持在邏輯座標、僅在 `glViewport` 與 `save_screenshot` 使用實體像素。

### 17. 每次 overlay／billboard 繪製皆重建 `glTexImage2D` 與 `glBufferData`，靜態網格誤用 `GL_DYNAMIC_DRAW`
- **位置**：[ro_client/src/render/map_renderer.cpp](../../../ro_client/src/render/map_renderer.cpp#L246)、[L289](../../../ro_client/src/render/map_renderer.cpp#L289)、[L354-L372](../../../ro_client/src/render/map_renderer.cpp#L354-L372)、[L398-L424](../../../ro_client/src/render/map_renderer.cpp#L398-L424)
- **現象與原因**：每幀數十至上百次 overlay/billboard 繪製都反覆配置 `std::vector<float>`、呼叫 `glBufferData` 與 `glTexImage2D` 造成 GPU pipeline stall；靜態地形／模型／水面以 `GL_DYNAMIC_DRAW` 上傳；無水地圖仍建立空的 `water_` batch。
- **建議修正**：改用堆疊定長陣列 + `glBufferSubData`，靜態幾何改用 `GL_STATIC_DRAW`，快取常用 UI／文字貼圖，並略過空水面 batch。

---

## Low

### 18. 命令列參數未驗證（`--pitch`、`--distance`、`--shop-test`、`--appearance`）與換圖殘留狀態
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L148-L180)、[L1830-L1835](../../../ro_client/src/app/main.cpp#L1830-L1835)、[L2539-L2560](../../../ro_client/src/app/main.cpp#L2539-L2560)
- **現象與原因**：`--pitch ±90` 會讓視角向量平行上方向產生奇異 view 矩陣；`--distance <= 0` 使相機重合或反轉；`--appearance` 開檔未檢查 `if (!file)`；`--shop-test` 解析未先驗證兩個 `:` 分隔符且捲動迴圈可能無窮迴圈；換圖時未清除 `casts`、`speech`、`emotes`、`awaiting_move_`。
- **建議修正**：對 CLI 數值做範圍夾限與格式驗證、檢查開檔失敗，並於 `zc_npcack_mapmove` 清空跨圖無效的暫時狀態。

---

## 2026-12-05 增量審查（`fe392b3` → `1f5cb9b`）

針對 `fe392b3` 之後新增的登入／PIN／重連系統、特效／天氣／BGM／地圖渲染補齊，以及 73 個新遊戲 UI 視窗與資料載入模組審查結果如下。

### 既有項目狀態更新
- **#2（`glDeleteProgram`）**：**部分已修**（見上方註記）。
- **#17（`GL_STATIC_DRAW` / 空水面 batch）**：**部分已修**——新的 `MapWater`（[ro_client/src/render/map_water.cpp](../../../ro_client/src/render/map_water.cpp#L119)、[L149](../../../ro_client/src/render/map_water.cpp#L149)）已改用 `GL_STATIC_DRAW` 並跳過無水地圖，但 `MapRenderer` 本身未改。
- **#14（初始化例外洩漏 SDL/GL）**：**影響擴大**——`open_window()`（[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L3731-L3765)）移至 `load_packet_lengths()`、`login_on_screen()` 與 `load_db()` 之前，仍無 RAII guard。
- **其餘既有項目**（#1、#3–#13、#15、#16、#18）：**尚未修復**。

### 新增 Critical

#### 19. 選角連線／PIN 交握期間關閉視窗可能造成永久死鎖
- **位置**：[ro_client/src/login/login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L179-L184)、[L580-L592](../../../ro_client/src/login/login_screen.cpp#L580-L592)、[L1619-L1642](../../../ro_client/src/login/login_screen.cpp#L1619-L1642)（`Channel`、`LoginFlow::enter_server`、`LoginFlow::run`）
- **現象與原因**：關閉視窗時主執行緒解除當時已排隊的 `channel_->request`（第 1624–1630 行）後即阻塞等待 `enter_task_.get()`（第 1639 行）。若背景連線執行緒剛好在釋鎖後才進入 `ask_pincode_keypad`，會塞入新的 `PinRequest` 並永遠阻塞在 `answer.get()`（第 591 行），與主執行緒互相死鎖。
- **建議修正**：在 `Channel` 加入受 `mutex` 保護的 `bool cancelled = false;`；關閉時先設為 `true` 再回應待決請求，背景執行緒入隊前檢查 `if (channel->cancelled) return {};`。

#### 20. 弓箭延遲命中回呼在斷線後對 `link_` 空指標解參考當機
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L2093-L2101)（`Online::handle`）、[L7120-L7130](../../../ro_client/src/app/main.cpp#L7120-L7130)（`run`）
- **現象與原因**：弓箭攻擊排程的延遲回呼第 2100 行無條件存取 `link_->trace`。若箭矢飛行期間斷線，`drop_link()` 會將 `link_` 重置為空，而重連倒數或 `--no-reconnect` 下主迴圈仍會執行 `online->later.run_due(...)`，觸發空指標當機。
- **建議修正**：改為 `if (link_ && link_->trace) ...`。

### 新增 High

#### 21. 重連過程中 `enter()` 拋例外未捕捉，直接中止客戶端並洩漏 SDL/GL 資源
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L5308-L5312)、[L671-L676](../../../ro_client/src/app/main.cpp#L671-L676)
- **現象與原因**：重連換圖呼叫 `enter(world, files, zone_map)` 未包 `try/catch`，若新地圖缺檔或損毀會直接跳出 `run()`，跳過 `save_prefs()`、`bgm.reset()` 與 `close_window()`。
- **建議修正**：包覆 `try/catch (const std::exception&)` 並退回斷線／重連狀態（同時修復 #1 讓 `enter()` 先於區域變數建構完成再替換）。

#### 22. Escape「回選角」流程清空帳密且未重置 `resume`，破壞後續自動重連與 `--on-disconnect login`
- **位置**：[ro_client/src/login/login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L381-L388)、[L1613-L1617](../../../ro_client/src/login/login_screen.cpp#L1613-L1617)；[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L4138-L4145)、[L5359-L5362](../../../ro_client/src/app/main.cpp#L5359-L5362)、[L9789-L9794](../../../ro_client/src/app/main.cpp#L9789-L9794)
- **現象與原因**：回選角重跑 `run(*options)` 未傳遞先前互動輸入的 `login_account`；`LoginFlow` 在 `resume` 模式仍清空並回寫空帳密蓋掉 `account_`；`--on-disconnect login` 複製 `login_options` 時未清除 `screen.resume`，導致斷線後拿過期登入 token 重試而非顯示登入畫面。
- **建議修正**：回選角時保留 `login_account`；`options_.resume` 啟用時不覆寫空帳密；`--on-disconnect login` 明確呼叫 `screen.resume.reset()`。

#### 23. `chat.typing` 與 `game_windows.typing()` 並存造成鍵盤與文字輸入互相劫持
- **位置**：[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L6308-L6342)、[L6516-L6525](../../../ro_client/src/app/main.cpp#L6516-L6525)
- **現象與原因**：`SDL_EVENT_TEXT_INPUT` 優先送給 `game_windows.typing()`，但 `SDL_EVENT_KEY_DOWN` 優先送給 `chat.typing`。聊天輸入中點擊遊戲視窗文字框會讓兩者同時為 `true`，導致打字進視窗欄位而 Backspace/Enter/Esc 被聊天框吃掉並過早呼叫 `SDL_StopTextInput`。
- **建議修正**：進入 `game_windows.typing()` 時取消 `chat.typing`，統一兩個事件的優先順序，僅在沒有任何輸入框啟用時才呼叫 `SDL_StopTextInput`。

#### 24. `preferences.ini` 非原子寫檔、INI 換行注入與 Windows 非 ASCII 路徑開檔失敗拋例外
- **位置**：[ro_client/src/app/preferences.cpp](../../../ro_client/src/app/preferences.cpp#L30-L34)、[L46-L57](../../../ro_client/src/app/preferences.cpp#L46-L57)
- **現象與原因**：`save()` 直接 `std::ios::trunc` 覆寫原檔（寫到一半當機即毀損全部設定），開檔失敗時呼叫 `file_.string()` 在 Windows 非 ANSI 使用者名稱下可能拋 `std::system_error`；`set()` 未過濾 `\r`/`\n` 可破壞或注入 INI 鍵值。
- **建議修正**：寫入同目錄暫存檔並檢查 `flush`/`close` 後原子取代；過濾或拒絕 `\r`/`\n`；錯誤訊息改以 UTF-8 `u8string()` 轉換路徑。

#### 25. `BodyEffects` 與 `FuncEffects` 缺少解構子造成 GPU 資源洩漏，且物件可被複製
- **位置**：[ro_client/src/effects/body_effects.hpp](../../../ro_client/src/effects/body_effects.hpp#L35)、[body_effects.cpp](../../../ro_client/src/effects/body_effects.cpp#L471-L496)；[ro_client/src/effects/func_effects.hpp](../../../ro_client/src/effects/func_effects.hpp#L63)、[func_effects.cpp](../../../ro_client/src/effects/func_effects.cpp#L215-L251)
- **現象與原因**：兩者皆建立 `program_`、`vao_`、`vbo_`（`BodyEffects` 另含 `texture_`），卻無解構子釋放也未刪除拷貝建構／指派。
- **建議修正**：補上解構子釋放非零 GL handle，並 `= delete` 拷貝建構與拷貝指派。

#### 26. `RainPuddles` Fragment Shader 呼叫 `pow(負數, 2.5)` 觸發 GLSL UB（`NaN`）
- **位置**：[ro_client/src/weather/rain_puddles.cpp](../../../ro_client/src/weather/rain_puddles.cpp#L50-L62)
- **現象與原因**：四角 `dist` 可達 `0.707`，使第 53 行 `combined = ... * (1.0 - dist * 2.0)` 在 `dist > 0.5` 時為負數，第 59、62 行執行 `pow(combined, 2.5)` 與 `pow(combined, 8.0)` 為 GLSL 未定義行為（產生 `NaN` 黑塊）。第 57 行 `fresnel` 亦有浮點誤差導致底數微負的風險。
- **建議修正**：呼叫 `pow()` 前以 `max(0.0, combined)` 與 `clamp(1.0 - max(0.0, dot(...)), 0.0, 1.0)` 夾限。

#### 27. `EquipMiscData::handle` 攔截所有 `ZC_CONFIG`（`0x02d9`），導致寵物／人工生命體自動餵食失效
- **位置**：[ro_client/src/windows/equip_misc_data.cpp](../../../ro_client/src/windows/equip_misc_data.cpp#L129-L135)（影響 [companion_data.cpp](../../../ro_client/src/windows/companion_data.cpp#L159-L173)、[main.cpp](../../../ro_client/src/app/main.cpp#L3636-L3639)）
- **現象與原因**：`main.cpp` 先呼叫 `equip_misc.handle()` 再呼叫 `companions.handle()`；`EquipMiscData::handle` 對所有 `zc_config` 一律回傳 `true`，吃掉了 `config_pet_autofeed`（2）與 `config_homun_autofeed`（3）。
- **建議修正**：當 `in.u32(2) != config_open_equipment` 時回傳 `false`。

#### 28. `AchievementWindow::refresh` 對固定 10 格 `AchievementState::counts` 越界讀取
- **位置**：[ro_client/src/windows/achievement_window.cpp](../../../ro_client/src/windows/achievement_window.cpp#L236-L242)（陣列定義於 [world_info_data.hpp](../../../ro_client/src/windows/world_info_data.hpp#L71)）
- **現象與原因**：`info.objectives` 為動態 `std::vector`，但 `s->counts` 是 `std::array<std::uint32_t, 10>`，若成就目標超過 10 項即越界讀取。
- **建議修正**：加上 `i < s->counts.size()` 邊界檢查。

#### 29. `wi::inflate` 解壓網路收到的驗證碼（Captcha）資料無大小上限（Zip Bomb OOM）
- **位置**：[ro_client/src/windows/world_info_ui.cpp](../../../ro_client/src/windows/world_info_ui.cpp#L82-L99)
- **現象與原因**：解壓迴圈未限制 `out.size()`，惡意或損壞的壓縮封包可耗盡記憶體使客戶端當機。
- **建議修正**：於迴圈內加入輸出上限（如 4 MiB），超過即 `inflateEnd(&z)` 並回傳 `std::nullopt`。

#### 30. `WorldInfoData::handle` 處理截斷的 `ZC_ACK_UPLOAD_MACRO_DETECTOR` 封包時越界讀取
- **位置**：[ro_client/src/windows/world_info_data.cpp](../../../ro_client/src/windows/world_info_data.cpp#L341-L353)
- **現象與原因**：`in.u32(6)` 在封包不足 10 bytes 時回傳 `0`，恰好滿足 `in.u32(6) == 0`，若封包不足 6 bytes 則 `memcpy(..., packet.data() + 2, 4)` 越界讀取。
- **建議修正**：改檢查 `if (in.has(2, 8) && in.u32(6) == 0 && !upload_.empty())`。

#### 31. `GameWindows` 的繪製層級與點擊／滾輪命中順序不一致
- **位置**：[ro_client/src/ui/game_windows.cpp](../../../ro_client/src/ui/game_windows.cpp#L207-L218)、[L319-L324](../../../ro_client/src/ui/game_windows.cpp#L319-L324)、[L371-L375](../../../ro_client/src/ui/game_windows.cpp#L371-L375)
- **現象與原因**：`draw` 由底至頂為 `order_ → world_info → mail_refine → equip_misc → shop_enchant → partials`，但 `mouse_down` 與 `wheel` 把 `mail_refine` 排在 `equip_misc` 與 `shop_enchant` 之前，重疊時會點穿到下層視窗。
- **建議修正**：`mouse_down` 與 `wheel` 嚴格使用 `draw` 的反序：`partials → shop_enchant → equip_misc → mail_refine → world_info → order_`。

#### 32. 4 個新視窗缺少或未啟用 dirty 快取檢查，開啟期間每幀完整 CPU 重繪
- **位置**：[ro_client/src/windows/misc_windows.cpp](../../../ro_client/src/windows/misc_windows.cpp#L200-L213)（`EquipBar`）、[L300-L335](../../../ro_client/src/windows/misc_windows.cpp#L300-L335)（`SwitchEquipWindow`）、[L347-L399](../../../ro_client/src/windows/misc_windows.cpp#L347-L399)（`ItemCompareWindow`，宣告了 `dirty_` 卻未檢查）、[L531-L562](../../../ro_client/src/windows/misc_windows.cpp#L531-L562)（`MakeSelectionWindow`，宣告了 `drawn_` 卻未檢查）
- **建議修正**：補上狀態簽章／`dirty_` 檢查，內容未變更時提早返回。

### 新增 Medium

#### 33. `Sky::draw()` 缺雲層貼圖時從第 2 幀起畫出 150 個白色大方形並改寫 `white_` wrap 模式
- **位置**：[ro_client/src/weather/sky.cpp](../../../ro_client/src/weather/sky.cpp#L195-L206)（另見 `func_effects.cpp:257-265`、`weather.cpp:394-401`）
- **現象與原因**：以 `missing_textures` 增量判斷是否缺圖，但 `MapRenderer::texture()` 第 2 次查同一缺失路徑時直接回傳快取的 `white_` 而不遞增 `missing_textures`。
- **建議修正**：在 `MapRenderer` 提供 `texture_or_zero()` 或 `is_fallback(id)` 供各特效／天空系統判斷。

#### 34. `map_fog` 未驗證 `strtof` 與 `start < end`，可能觸發 GLSL `smoothstep` UB
- **位置**：[ro_client/src/render/map_fog.cpp](../../../ro_client/src/render/map_fog.cpp#L52-L60)、[L77](../../../ro_client/src/render/map_fog.cpp#L77)
- **建議修正**：檢查 `strtof` 結束指標、有限性與 `fog.start < fog.end`；`fog_glsl` 加上 `if (u_fog_far <= u_fog_near) return 0.0;`。

#### 35. 8 個新渲染器的 Shader 編譯／連結失敗路徑洩漏 GL 物件並快取壞掉的非零 `program_`
- **位置**：`map_water.cpp`、`sky.cpp`、`body_effects.cpp`、`func_effects.cpp`、`rain_lightning.cpp`、`rain_puddles.cpp`、`screen_effects.cpp`、`weather.cpp` 的 `compile()` 與 `ensure_program()`
- **建議修正**：編譯／連結先用區域變數建構，失敗時印出 `glGetProgramInfoLog` 並刪除 shader／program，全部成功才指派至 `program_`。

#### 36. `--pincode-ui-test` 遇非法字元會越界讀取或無窮迴圈；`LoginFlow` 遇 0 可用欄位或最小化會除以零
- **位置**：[ro_client/src/login/login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L116-L123)、[L959-L963](../../../ro_client/src/login/login_screen.cpp#L959-L963)、[L1697](../../../ro_client/src/login/login_screen.cpp#L1697)、[L1707-L1744](../../../ro_client/src/login/login_screen.cpp#L1707-L1744)
- **建議修正**：驗證 `DIGITS` 為空或 4 位 `'0'..'9'` 並限制 `slot < 10`；`LoginFlow::key` 將 `total` 下限夾為 `1`；最小化時略過 `draw_background`。

#### 37. `ShortcutWindow::capture` 允許綁定 `LGUI`/`RGUI` 導致快捷鍵失效；重連後殘留 `amount_prompt`/`chat.typing`/`last` 與遺漏 PIN 記憶
- **位置**：[ro_client/src/ui/shortcut_window.cpp](../../../ro_client/src/ui/shortcut_window.cpp#L71-L79)、[ro_client/src/app/main.cpp](../../../ro_client/src/app/main.cpp#L5308-L5341)、[ro_client/src/app/reconnect.cpp](../../../ro_client/src/app/reconnect.cpp#L74-L81)
- **建議修正**：`capture()` 忽略 `SDLK_LGUI`/`SDLK_RGUI`；重連完成時關閉 `amount_prompt`、取消 `chat.typing`、呼叫 `SDL_StopTextInput`、重設 `last`，並在 `Reconnect::update` 的 `screen_` 分支補呼 `remember_pincode`。

#### 38. 新 UI 視窗邏輯與效能缺陷（寄信收件人未重驗、銀行預設提款、`stoul` 未捕捉、搜尋每幀重跑與 `draw_coloured` O(L²)）
- **位置**：
  - [ro_client/src/windows/mail_window.cpp](../../../ro_client/src/windows/mail_window.cpp#L367-L377)、[L514-L536](../../../ro_client/src/windows/mail_window.cpp#L514-L536)：編輯收件人後未清除 `draft.checked`，送出時仍寄給上次驗證的舊角色。
  - [ro_client/src/windows/info_windows.cpp](../../../ro_client/src/windows/info_windows.cpp#L81-L104)：`BankWindow::on_hot` 把所有非 `deposit` 動作預設走 `bank_withdraw`。
  - [ro_client/src/windows/companion_data.cpp](../../../ro_client/src/windows/companion_data.cpp#L86) 與 [ro_client/src/windows/misc_windows.cpp](../../../ro_client/src/windows/misc_windows.cpp#L466)：`std::stoul` 未包 `try/catch`（`PetDb::load` 也未剝除 `\r`）。
  - [ro_client/src/windows/cash_shop_window.cpp](../../../ro_client/src/windows/cash_shop_window.cpp#L119-L124)：搜尋分頁在快取早退前先呼叫 `shown(ctx)` 每幀全表搜尋。
  - [ro_client/src/windows/misc_windows.cpp](../../../ro_client/src/windows/misc_windows.cpp#L139-L171) 與 [ro_client/src/windows/partials_ui.cpp](../../../ro_client/src/windows/partials_ui.cpp#L127-L134)：`draw_coloured` 逐字重繪整段字串量寬（O(L²)），`ItemInfoWindow` 每次滾輪捲動都重配約 2.7 MB 畫布重畫。
- **建議修正**：編輯收件人時清空 `draft.checked`；銀行明確白名單 `deposit`/`withdraw`；`stoul` 加 `try/catch`；快取檢查移至 `shown(ctx)` 之前；改用字形 advance 量寬並快取說明畫布。

### 新增 Low

#### 39. 零星資源與邊界問題（`Audio`、`BodyEffects`、`WeatherSound`、`LoginFlow`、`WorldInfoDb`、`CashShopWindow`、`from_big5`）
- **位置**：
  - [ro_client/src/audio/audio.cpp](../../../ro_client/src/audio/audio.cpp#L7-L19)：`SDL_OpenAudioDevice` 失敗時未呼叫 `SDL_QuitSubSystem(SDL_INIT_AUDIO)`。
  - [ro_client/src/effects/body_effects.cpp](../../../ro_client/src/effects/body_effects.cpp#L435-L445)：`/aura` 在 1 與 2 間切換不會更新已顯示角色的光環。
  - [ro_client/src/weather/weather_sound.cpp](../../../ro_client/src/weather/weather_sound.cpp#L17)：寫死 `sound_volume = 0.5`，未連動偏好音量／靜音。
  - [ro_client/src/login/login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L692-L701) 與 [pincode_pad.hpp](../../../ro_client/src/login/pincode_pad.hpp#L38)：`ask_delete` 回呼缺 `if (!session_) return;`；`PincodePad::close()` 未清空 `fields_`。
  - [ro_client/src/windows/world_info_db.cpp](../../../ro_client/src/windows/world_info_db.cpp#L69-L74)：迴圈內 `std::move(s)` 遇多筆相同 `picture` 時發生 use-after-move。
  - [ro_client/src/windows/cash_shop_window.cpp](../../../ro_client/src/windows/cash_shop_window.cpp#L57-L73)、[L224-L253](../../../ro_client/src/windows/cash_shop_window.cpp#L224-L253)：修改購物車或點數文字未重設 `confirming_`。
  - [ro_client/src/windows/misc_windows.cpp](../../../ro_client/src/windows/misc_windows.cpp#L60-L63)：`from_big5` 未檢查 `WideCharToMultiByte` 回傳 `n <= 0`。
