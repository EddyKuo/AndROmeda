# ro_client/src/render

OpenGL 3.3 繪圖：地圖、單位、特效的繪製入口、文字、介面貼圖、後處理和超取樣。

| 關閉 HD-2D | 開啟 HD-2D |
| --- | --- |
| ![關閉](../../../docs/images/hd2d_off.jpg) | ![開啟](../../../docs/images/hd2d_on.jpg) |

## 內容

### 基礎

| 檔案 | 實作的功能 |
| --- | --- |
| `gl.hpp`、`gl.cpp` | 載入 OpenGL 3.3 core 的函式（經由 `SDL_GL_GetProcAddress`） |
| `math.hpp` | 4×4 矩陣、投影、法線矩陣 |
| `text.hpp`、`text.cpp` | 用 stb_truetype 把 UTF-8 文字畫成圖 |
| `image_textures.hpp`、`image_key.hpp` | 視窗、名字、單位這類一張一張畫的圖：內容沒變就不重傳到顯示卡，用大小和像素總和判斷是不是同一張 |
| `recent_cache.hpp` | 有容量上限的快取，超過時先丟最久沒用的 |
| `background_reader.hpp` | 在另一條執行緒讀大檔案（例如 3D 城市），換地圖時可以放棄沒讀完的 |

### 地圖

| 檔案 | 實作的功能 |
| --- | --- |
| `map_renderer.*` | 地圖的地表、光照圖、模型批次、單位看板圖和介面貼圖 |
| `map_model_animation.cpp` | RSM 模型的網格；有關鍵影格的模型（例如風車）依地圖時間換姿勢 |
| `map_water.*` | 水面：波浪起伏、32 張貼圖輪播、多個水域各自設定 |
| `map_fog.*` | 依 `fogparametertable.txt` 替每張地圖加上遠處的霧 |
| `map_occluder_fade.*` | 把擋在鏡頭和主角之間的模型變淡 |
| `map_city.*` | 地圖有對應的 `.glb` 時，在背景讀取 3D 重製城市並取代原本的地表、模型和水 |
| `map_effect_model.cpp` | 用 RSM 模型做的特效，例如獵人的陷阱 |
| `map_unit_model.cpp` | 用 GR2 3D 模型顯示的單位 |

### 每格的繪製順序

| 檔案 | 實作的功能 |
| --- | --- |
| `render_world.cpp` | 地圖、看板圖、手推車、單位、水面 |
| `render_effects.cpp` | 技能特效、光環、氣彈和對應的音效 |
| `render_effects_procedural.cpp` | 把程式繪製的特效接進特效迴圈和單位繪製 |
| `render_overlays.cpp` | 天氣與全螢幕狀態效果、名字與血條、左上角資訊、FPS、滑鼠游標 |
| `render_numbers.cpp` | 傷害、補血、`Miss`、`Lucky`：用 `숫자.spr` 的圖畫，暴擊加紅色爆炸底 |
| `plugin_overlay_draw.*` | 外掛在地上畫的標記（格子、範圍、路徑）和文字，沒有外掛時不畫 |
| `render_windows.cpp` | 小地圖、所有視窗、物品說明框 |

### 單位與特效的輔助計算

| 檔案 | 實作的功能 |
| --- | --- |
| `entity_shadow.*` | 單位腳下的影子 |
| `sprite_filter.hpp`、`sprite_filter_gl.hpp` | 人物圖用最近點還是平滑取樣（Alt+F10）；前者是計算，後者上傳貼圖 |
| `doll_pictures.hpp` | 好幾個單位共用的紙娃娃合成圖：怪物、NPC、地上物品，同一張只合成一次 |
| `str_layout.hpp` | STR 特效圖要對在單位腳下或格子上的哪個位置 |

### 畫質選項

| 檔案 | 實作的功能 |
| --- | --- |
| `graphics_option.*` | 全部畫面設定值、存取，以及 `/graphics`、`/smooth`、`/element`、`/city` 指令 |
| `graphics_option_window.cpp`、`graphics_option_tables.hpp` | 「畫面設定」視窗，以及開關與滑桿的對照表 |
| `post_process.*` | 後處理：光暈、模糊、FXAA、CAS 銳化、卡通線條、鮮豔度、景深、色調映射、調色、暗角 |
| `gl_census.*` | 數還活著的 OpenGL 物件和它們的大小，查洩漏用 |
| `dof_math.hpp` | 景深的模糊量計算 |
| `supersample.*`、`supersample_plan.hpp` | 超取樣：以 1.5、2、3 倍解析度繪製再縮回；後者是尺寸、濾鏡、何時重建緩衝的純計算 |
| `gpu_timer.*` | `--gpu-timing`：量場景與後處理的 GPU 時間 |

## 從哪裡開始看

`render_world.cpp`（地圖 → 單位 → 水 → 特效 → 天氣）→ `map_renderer.hpp` → `post_process.hpp`。介面最後在 `render_windows.cpp` 以視窗原始解析度畫上去。

## 怎麼修改

- 這個資料夾的程式不送封包：不呼叫 `send_typed`、`->send(` 或 `encode_*`。CTest `ro_render_no_send`（`tools/CMakeLists.txt` 登記）會掃原始碼檢查。
- `render_windows.cpp` 的繪製順序被 `ro_window_layers_test`、`ro_ui_finish_test` 讀取檢查，改順序時一起看這兩個測試。
- 新的畫面效果預設關閉；全部關閉時畫面要和加入前相同。
- 不碰 GL 的計算放在獨立標頭（像 `supersample_plan.hpp`、`dof_math.hpp`），才能寫單元測試。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- `add_texture()` 放的圖只屬於目前這張地圖的 `MapRenderer`，換地圖就沒了。每次畫之前先問 `has_texture()`，沒有就再放一次；ctest `ro_render_textures` 會檢查（[329 §7](../../../docs/3-features/32-skills/329-damage-numbers.md)）。改了畫面要換過地圖再看一次。
- 相關 CTest：`ro_render_map_test`、`ro_dof_math_test`、`ro_supersample_test`、`ro_str_layout_test`、`ro_render_no_send`。改了畫面要截圖自己看過：`ro_client --map prontera --no-prefs --screenshot out.bmp`。

```powershell
ctest --test-dir build -C Release -R "^ro_(render|dof_math|supersample|str_layout)"
```

## 相關文件

- [253 ro_client 設計 §4.5](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [311 HD-2D 畫面](../../../docs/3-features/31-render/311-hd2d.md)
- [312 超取樣（SSAA）](../../../docs/3-features/31-render/312-supersampling.md)
- [313 HD 材質包](../../../docs/3-features/31-render/313-hd-texture-pack.md)
