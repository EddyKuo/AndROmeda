# ro_client/src/render

OpenGL 3.3 繪圖：地圖、單位、特效的繪製入口、文字、介面貼圖、後處理和超取樣。

## 內容

- 基礎：`gl.hpp`／`.cpp`（建在 `SDL_GL_GetProcAddress` 上的 OpenGL 3.3 core 載入器）、`math.hpp`（4×4 矩陣）、`text.hpp`／`.cpp`（用 stb_truetype 畫 UTF-8 文字）。
- 地圖：`map_renderer.*`（`ro::MapScene` 的地表、光照圖、模型批次）、`map_model_animation.cpp`、`map_effect_model.cpp`、`map_unit_model.cpp`、`map_water.*`、`map_fog.*`（依 `fogparametertable.txt`）、`map_occluder_fade.*`（淡化擋住角色的模型）、`map_city.*`（有 `.glb` 時改畫 3D 城市，見 `ro_city`）。
- 每格的繪製：`render_world.cpp`（世界）、`render_effects.cpp`、`render_effects_procedural.cpp`（特效）、`render_overlays.cpp`（名字、HP 等）、`render_windows.cpp`（視窗的繪製順序）。
- 單位：`entity_shadow.*`（地面影子）、`sprite_filter.hpp`、`sprite_filter_gl.hpp`（人物最近點或平滑取樣）、`str_layout.hpp`（STR 特效圖相對單位或格子的位置）。
- 畫質：`post_process.*`（景深、光暈、調色等）、`dof_math.hpp`、`supersample.*`、`supersample_plan.hpp`（超取樣的純計算部分）、`graphics_option.*`、`graphics_option_window.cpp`、`graphics_option_tables.hpp`、`gpu_timer.*`（`--gpu-timing`）。

## 從哪裡開始看

`render_world.cpp`（地圖 → 單位 → 水 → 特效 → 天氣）→ `map_renderer.hpp` → `post_process.hpp`。介面最後在 `render_windows.cpp` 以視窗原始解析度畫上去。

## 怎麼修改

- 這個資料夾的程式不送封包：不呼叫 `send_typed`、`->send(` 或 `encode_*`。CTest `ro_render_no_send`（`tools/CMakeLists.txt` 登記）會掃原始碼檢查。
- `render_windows.cpp` 的繪製順序被 `ro_window_layers_test`、`ro_ui_finish_test` 讀取檢查，改順序時一起看這兩個測試。
- 新的畫面效果預設關閉；全部關閉時畫面要和加入前相同。
- 不碰 GL 的計算放在獨立標頭（像 `supersample_plan.hpp`、`dof_math.hpp`），才能寫單元測試。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 相關 CTest：`ro_render_map_test`、`ro_dof_math_test`、`ro_supersample_test`、`ro_str_layout_test`、`ro_render_no_send`。改了畫面要截圖自己看過：`ro_client --map prontera --no-prefs --screenshot out.bmp`。

```powershell
ctest --test-dir build -C Release -R "^ro_(render|dof_math|supersample|str_layout)"
```

## 相關文件

- [253 ro_client 設計 §4.5](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [311 HD-2D 畫面](../../../docs/3-features/31-render/311-hd2d.md)
- [312 超取樣（SSAA）](../../../docs/3-features/31-render/312-supersampling.md)
- [313 HD 材質包](../../../docs/3-features/31-render/313-hd-texture-pack.md)
