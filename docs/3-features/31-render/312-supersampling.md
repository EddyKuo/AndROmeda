# 312 超取樣（SSAA）

分支 `feat/hd-render`，2026-12-09。使用者要求：3D 畫面用較大的內部解析度畫，再縮回視窗大小，讓邊緣更平滑；開分支做，預設關閉時原本的繪製路徑不能變。

## 1. 怎麼用

| 方式 | 說明 |
| --- | --- |
| 設定視窗（Alt+O）「畫面」→「超取樣（SSAA）」 | 點一下依序切換 關、1.5x、2x、3x（`ro_client/src/windows/settings_window.cpp`） |
| 偏好設定 `Client.renderScale` | 存 100、150、200、300，不認得的值當成關（`ro_client/src/app/preferences.cpp`） |
| `--render-scale 1\|1.5\|2\|3` | 優先於偏好設定，也接受 `150` 這種百分比寫法（`ro_client/src/app/client_options.cpp`） |
| `--render-scale-msaa 0\|2\|4\|8` | 測試用：大圖裡的 MSAA 取樣數。不給就跟目標畫面一樣（見 §3.2） |
| `--gpu-timing` | 測試用：每 120 格在 stderr 印一次世界繪製的 GPU 時間（`GL_TIME_ELAPSED`） |
| MCP `state` 的 `render_scale` | `{percent, width, height, msaa, gpu_ms}`；關閉時 `width`、`height` 是 0（`ro_client/src/app/client_control.cpp`） |

倍率是**每軸**的倍數，2x 就是 4 倍像素。

## 2. 做法

每一格的畫法分成幾個階段（`ro_client/src/app/client_app.cpp` `ClientApp::frame`）：`render_map` 到 `render_weather` 畫世界（地面、模型、水、單位、特效、天氣），之後 `render_labels`、`render_windows`、`render_hud`、`render_cursor` 在螢幕座標上畫名字、HP 條、視窗和游標。

超取樣只包住世界這一段，在既有程式裡只加兩行：

- `ro_client/src/render/render_world.cpp` `render_map`：在 `post_process.begin` 之後呼叫 `supersample.begin(...)`。
- `ro_client/src/render/render_overlays.cpp` `render_weather`：在 `post_process.finish` 之前呼叫 `supersample.finish()`。

`Supersample::begin`（`ro_client/src/render/supersample.cpp`）讀出當下綁定的 framebuffer 和 viewport，當作「目標」。沒開 GraphicsOption 特效時目標是視窗；有開（FXAA、Bloom、「Details」低於 100% 等）時是 `PostProcess` 的場景緩衝。接著建一張 round(w × s) × round(h × s) 的大圖（顏色材質加 depth/stencil renderbuffer，有 MSAA 時另有多重取樣的 renderbuffer），綁上去、viewport 設成大圖的尺寸，世界就畫在大圖上。`finish` 先把多重取樣解析到材質，再用濾鏡縮回目標的 viewport，最後清掉目標的深度，跟 `PostProcess::finish` 的處理相同。所以 GraphicsOption 特效仍然在原本的解析度上跑，吃到的是已經平滑過的畫面。

名字、HP 條、視窗、游標都在 `finish` 之後畫，解析度跟原本一樣，文字不會變糊，滑鼠座標和介面座標也完全沒動。

大圖什麼時候重建、什麼時候釋放，由不碰 GL 的 `ro_client/src/render/supersample_plan.hpp` 決定：尺寸或取樣數變了就重建（視窗縮放、DPI 改變都會讓目標的像素尺寸改變），設定回到 1 就釋放。尺寸超過 `GL_MAX_TEXTURE_SIZE`／`GL_MAX_RENDERBUFFER_SIZE` 時直接不開，korangar 遇到大圖放不下也是這樣處理（`upstream/korangar/korangar/src/graphics/engine.rs` `check_ssaa_requirements`）。大圖的總像素上限是 7680×4320，超過時改用小一級的倍率，例如 3840×2160 選 3x 時實際畫 2x（[216](../../2-dev/21-client/216-load-and-memory.md) §3）。

**倍率 1（預設）時**，`begin` 和 `finish` 在呼叫任何 GL 函式之前就 return，畫面走的是原本的路徑（§5.2 有像素比對）。

## 3. 選擇與理由

### 3.1 縮圖濾鏡

| 情況 | 濾鏡 | 理由 |
| --- | --- | --- |
| 剛好 2x（大圖正好是目標的兩倍） | `box2_linear`：在 2×2 區塊的共用角落做一次線性取樣 | 一次雙線性取樣剛好就是四個 texel 的平均，等於 2×2 box filter，由硬體算。korangar 的後製 blitter 也是對超取樣材質做一次線性取樣（`upstream/korangar/korangar/shaders/passes/postprocessing/blitter.slang`） |
| 1.5x、3x，或 2x 但尺寸經過四捨五入 | `area`：視窗像素在大圖裡蓋到的範圍，每個 texel 依被蓋到的面積加權 | 3x 就是 3×3 平均。1.5x 每軸權重是 1 和 0.5，每個視窗像素都剛好平均它自己蓋到的那塊。單次雙線性取樣在 1.5x 只看 2×2 texel，權重也不對，會漏掉一部分取樣；tent filter 會多糊一圈。所以 1.5x 用面積平均 |

`area` 的權重算法在 `supersample_plan.hpp` `area_taps` 有一份 C++ 版，單元測試會檢查權重總和是 1、每軸最多 5 個 texel；shader 跑的是同一個迴圈。

### 3.2 大圖裡要不要開 MSAA

視窗本身有 4x MSAA（`ro_client/src/app/client_run.cpp` 第 57 行起）。模型繪製在有 MSAA 時，會用 alpha to coverage 處理樹葉、柵欄這類鏤空邊緣，而且那段時間關掉混色（`ro_client/src/render/map_renderer.cpp` 第 562–579 行）。

實測兩種做法（RTX 3090，1920×1200 實際像素，payon，2x）：

- **大圖不開 MSAA**：武器架、柵欄的邊比原本 1x 加 MSAA 4 還鋸齒，石柱旁多出一條原本看不到的深色細線（`assets/hd-render/cmp_payon_thin_gap.png` 最右欄、`cmp_payon_weapon_rack.png`、`cmp_prontera_fence.png`）。推論：單一取樣的緩衝沒有 sample buffer，alpha to coverage 不起作用，而這時混色又關著，半透明的邊就整片畫成不透明。
- **大圖開 MSAA（取樣數跟目標一樣）**：邊緣最平滑，細線消失。

所以預設跟目標的取樣數一樣（`GL_SAMPLES`）：目標是視窗就是 4，目標是 `PostProcess` 的單一取樣緩衝就是 0，跟倍率 1 時世界吃到的條件相同，只是像素變多。代價是 GPU 時間和記憶體（§5.4）。

## 4. 會讀深度或做世界→螢幕投影的地方

逐一 grep 檢查過（`glReadPixels`、`glCopyTex*`、`gl_FragCoord`、`glViewport`、`GL_VIEWPORT`、framebuffer 綁定、`to_screen`、`pick`）：

| 項目 | 位置 | 結果 |
| --- | --- | --- |
| 點地面走路、格子游標 | `ro_client/src/render/render_world.cpp` `pick(..., mouse_x, mouse_y, width, height)` | 用邏輯座標和相機矩陣算，不讀深度，不受影響。實測 2x 點同一點走到同一格（§5.5） |
| 名字、HP 條、點選框 | `render_world.cpp` `to_screen(..., width, height)`，畫在 `finish` 之後 | 用邏輯座標算。實測 2x 卡普拉的點選框跟 1x 完全一樣 |
| 小地圖 | `ro_client/src/render/render_windows.cpp` | 2D 圖，畫在 `finish` 之後 |
| 地圖霧 | `ro_client/src/render/map_fog.cpp`（`gl_FragCoord.z / gl_FragCoord.w`） | 只用深度，跟解析度無關 |
| 遮擋淡出的 dither | `ro_client/src/render/map_occluder_fade.cpp` 第 97 行（`gl_FragCoord.xy & 3`） | 4×4 圖樣在大圖上變細，縮回後比較像平滑的半透明。推論：外觀會跟 1x 略有不同，這次沒有特別實測 |
| 遮擋判斷的 occlusion query | `map_occluder_fade.cpp`（`GL_ANY_SAMPLES_PASSED`） | 只看有沒有通過，不看數量，不受影響 |
| 中毒、失明、幻覺等畫面特效 | `ro_client/src/effects/screen_effects.cpp` 第 176 行（`glCopyTexSubImage2D`） | 在 `finish` 之後才複製目標畫面，讀到的是縮回後的圖 |
| HD-2D 景深 | `post_process.cpp` 的景深 shader 讀場景深度（`uDepth`） | `Supersample::finish` 縮回後會清掉場景深度，景深就讀不到東西。合併 main 時改成開景深就不做超取樣（`render_world.cpp` `render_map`）。實測 `--render-scale 2 --graphics "dof on"` 畫面正常，log 沒有 `supersample:` 那行 |
| GraphicsOption 後製 | `ro_client/src/render/post_process.cpp` | 超取樣包在裡面，見 §2。實測 quality 50 加 1.5x 時大圖是 1440×900（PostProcess 960×600 的 1.5 倍），開 FXAA 後大圖改成 0 取樣 |
| 截圖、`--effect-sweep`、MCP 截圖 | `client_app.cpp`、`client_control.cpp`、`client_hotkeys.cpp`（`glReadPixels`） | 讀的是畫完的視窗，裡面已經是縮回的畫面 |

## 5. 驗證

### 5.1 建置與單元測試

- `ro_supersample_test`（`ro_client/tests/supersample_test.cpp`）：選項順序、標籤、`--render-scale` 解析、尺寸四捨五入、濾鏡選擇、超過 GPU 上限就關、視窗大小為 0 就關、什麼時候重建或釋放、`area` 權重。
- 完整建置、ctest 83/83、`--list-modules --check`、`--list-handlers --check` 都通過。

### 5.2 倍率 1 的畫面和 main 一樣

先在這個 worktree 不改任何程式碼建一份 main（`dc54cf0`）的 `ro_client.exe` 當基準，再用同一組參數離線截圖比對像素：

```sh
ro_client.exe --map prontera --no-prefs --appearance build/appearance_db.json --map-time 0 --no-hud --screenshot-frame 60 --screenshot X.bmp
```

main 自己跑 12 次，彼此也不全然相同：多數一模一樣，少數差 4–10 個像素（範圍在主角頭上 931–946 × 473–494 那一小塊），有一次差 1,609 個像素（噴水池一帶）。推論：動畫時鐘按實際每格時間前進，第 60 格停在哪一刻每次略有不同。

分支在不給 `--render-scale` 時跑 6 次：3 次跟 main 某一次**逐位元組相同**（其中一次同時跟 8 次 main 結果一樣），另外 3 次彼此相同，跟 main 差 3 個像素，位置也在那一塊。另外加 `--render-scale 1` 也跑出跟 main 相同的結果。程式上，`Supersample::begin` 在倍率 100 而且還沒建過大圖時直接 return，`finish` 在 `active_` 為 false 時也直接 return，兩者都不呼叫 GL。

會在倍率 1 時改變的只有介面：設定視窗多一列（高度多 26 px），偏好設定檔多存一個 `Client.renderScale=100`，MCP `state` 多一個 `render_scale` 欄位。

### 5.3 前後對照

離線截圖：`--map prontera`、`--map payon`，各倍率都在第 1500 格截圖，視窗 1920×1200 實際像素（介面縮放 150%）。整張圖：`assets/hd-render/{prontera,payon}_{1,1_5,2,3}_auto.png`，大圖不開 MSAA 的 2x 是 `*_2_0.png`。

放大 3 倍的對照圖（由左到右：1x 加 MSAA 4、1.5x、2x、3x、2x 不開 MSAA）：

| 圖 | 看什麼 |
| --- | --- |
| `assets/hd-render/cmp_payon_weapon_rack.png` | 武器架細長的棍子：1.5x 起邊緣明顯比 1x 平順，3x 最好；不開 MSAA 的 2x 反而比 1x 鋸齒 |
| `assets/hd-render/cmp_prontera_fence.png` | 鐵柵欄、花圃：2x、3x 的柵欄欄杆線條連續；不開 MSAA 的 2x 柵欄和花朵邊緣都變硬 |
| `assets/hd-render/cmp_payon_thin_gap.png` | 石柱：不開 MSAA 時出現一條細線，開 MSAA 時沒有 |
| `assets/hd-render/cmp_payon_tree_leaves.png` | 屋簷和葉子：差別小，2x、3x 葉緣稍平滑 |
| `assets/hd-render/cmp_payon_hero_sprite.png` | 角色精靈：原本是最近點取樣的硬邊，超取樣後外框變軟 |
| `assets/hd-render/cmp_prontera_fountain_edge.png` | 噴水池邊緣：1x 已有 MSAA，差別小 |

這些圖是 Gravity 的美術，`assets/` 不進 git（`.gitignore`）。放在 `<repo>/assets/hd-render/`，要重新產生就照上面的命令改 `--map`、`--render-scale`、`--screenshot-frame 1500` 截圖。

### 5.4 效能

視窗開 vsync，畫面上的 FPS 在 1x、1.5x、2x、3x 都是 119–120（payon，`--screenshot-frame 600` 截下左上角讀數），看不出差別。所以改量世界這一段的 GPU 時間：`--gpu-timing`，每個設定跑 1500 格，取 11 次 120 格平均的中位數（RTX 3090，1920×1200 實際像素）。

| 倍率 | 大圖尺寸 | MSAA | prontera GPU ms | payon GPU ms | 大圖記憶體（推論，依格式計算） |
| --- | --- | --- | --- | --- | --- |
| 1（關） | — | 視窗 4 | 0.39 | 0.51 | 0 |
| 1.5x | 2880×1800 | 4 | 0.62 | 0.86 | 約 187 MB |
| 2x | 3840×2400 | 4 | 0.73 | 0.85 | 約 332 MB |
| 3x | 5760×3600 | 4 | 1.27 | 1.34 | 約 747 MB |
| 1.5x | 2880×1800 | 0 | 0.51 | 0.63 | 約 41 MB |
| 2x | 3840×2400 | 0 | 0.75 | 0.76 | 約 74 MB |
| 3x | 5760×3600 | 0 | 0.79 | 0.97 | 約 166 MB |

記憶體的算法：MSAA 4 時每個大圖像素有 4 份 RGBA8 加 4 份 DEPTH24_STENCIL8（32 bytes），再加一張解析用的 RGBA8 材質（4 bytes）；不開 MSAA 時是材質加深度（8 bytes）。驅動可能另外對齊或壓縮，實際數字沒有量。

這張卡上每格最多多 1 ms 左右，離 120 FPS 每格 8.3 ms 還很遠。較弱的顯示卡或 4K 螢幕上，3x 加 MSAA 4 的記憶體可能放不下；放不下時建立 framebuffer 會失敗，程式記一行 log、維持原本的畫法，同一尺寸不會每格重試。

### 5.5 線上實測

`tools/mcp/scenarios/supersample_case.py`，帳號 skilltest1（SkillTest1，char_id 150008），本機 rathena，沒有重開伺服器、沒有改設定、沒有叫出怪物。結果在 `assets/hd-render/live/`（`report.json`、截圖、`client.log`）。15 項檢查全過，資料庫還原後跟快照相同（`restored_equal: true`）：

- 開始時 `render_scale` 是 100、沒有大圖。
- 1x 在 prontera 146,86 看到卡普拉（146,89），記下她的點選框；從 156,191 點畫面右下（790, 490 邏輯座標），走到 160,188。
- 在設定視窗按兩下「超取樣」到 2x（`settings_200.png`），`state` 回報大圖 3840×2400、MSAA 4，正好是 1920×1200 的兩倍。
- 2x 從 156,191 點同一點，一樣走到 160,188；卡普拉的點選框跟 1x 完全相同。
- 2x 點卡普拉，出現她的對話（`kafra_2x_dialog.png`），下一步、選單裡選「Cancel」、按關閉，伺服器收到 `0x0146`，對話框關掉。
- 再按到 3x（大圖 5760×3600，`kafra_3x.png`），再按一次回到關，`state` 的大圖尺寸回到 0，表示已釋放。
- 名字、HP 條、視窗、小地圖在 1x（`kafra_1x.png`、`kafra_1x_zoom.png`）和 2x（`kafra_2x.png`、`kafra_2x_zoom.png`）位置一樣，字一樣清楚。

另外用同一個帳號做了一次縮放檢查（腳本沒有放進 repo）：2x 時輸入 `/graphics screensize 2` 把視窗改成 800×600，大圖重建成 1600×1200；改成 1400×900 後重建成 2800×1800；再 `/graphics fxaaEnabled on`，目標換成 PostProcess 的單一取樣緩衝，大圖改成 0 取樣重建。資料庫還原後相同。DPI 改變沒有實測，它在程式裡走的是同一條路（目標的像素尺寸改變就重建）。

## 6. 來源

- korangar（MIT，`upstream/korangar`）：超取樣的整體結構是前向繪製畫到較大的材質，再由 blit pass 取樣回螢幕大小（`korangar/src/graphics/mod.rs` `create_supersampled_texture`、`korangar/src/graphics/engine.rs`、`korangar/shaders/passes/postprocessing/blitter.slang`），以及大圖放不下就關掉（`engine.rs` `check_ssaa_requirements`）。korangar 的倍率是像素總數（x2 是每軸 √2，`korangar/src/graphics/settings.rs` `Ssaa::calculate_size`），這裡依使用者要求用每軸倍數。程式碼沒有逐行照抄，引用處在 `supersample.hpp`、`supersample_plan.hpp` 的註解裡。
- 視窗的 4x MSAA 與 alpha to coverage 是既有程式（`client_run.cpp`、`map_renderer.cpp`）。
- roBrowserLegacy、open-midgard 是 GPL，這次沒有參考。

## 7. 限制與待辦

- 精靈（角色、NPC、怪物）原本是最近點取樣的硬邊，超取樣後外框會變軟（`cmp_payon_hero_sprite.png`）。要不要讓精靈不吃超取樣，請使用者決定。
- 平均是在 sRGB 數值上直接算，沒有先轉成線性亮度。推論：高對比的邊在縮回後會稍微偏暗一點。
- 遮擋淡出 dither 模式在超取樣時外觀不同（§4），沒有實測。
- 3x 加 MSAA 4 在 1920×1200 要約 747 MB 顯示記憶體。目前沒有依顯示記憶體自動降級，只在建立失敗時退回原畫法。
- 登入、選角畫面不受這個設定影響（它們不走 `ClientApp` 的繪製階段）。
- 開景深時不做超取樣（§4）。要兩個一起用，得先把大圖的深度縮回場景緩衝，這次沒做。
- 已在 2026-12-10 合併進 main，並裝到 `dist/`。
