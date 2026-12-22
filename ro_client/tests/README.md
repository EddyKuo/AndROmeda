# ro_client/tests

`ro_client` 的單元測試和登記表檢查。資料夾維持平放：每個 `*_test.cpp` 是一支測試執行檔，只連它需要的幾個 `src/` 檔案，不開視窗。全部登記在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)` 區塊，CTest 名稱和執行檔同名（`ro_xxx_test`）。

## 內容

依測的東西分組（括號內是對應的 `src/` 資料夾）：

- 規則與幾何（`world/`、`skills/`、`app/`）：`ro_camera_rig_test`、`ro_line_of_sight_test`、`ro_target_snap_test`、`ro_look_to_test`、`ro_pvp_target_test`、`ro_skill_reach_test`、`ro_skill_flow_test`、`ro_skill_motion_test`、`ro_skill_polish_test`、`ro_cooldowns_test`、`ro_mouse_walk_test`、`ro_camera_tilt_test`、`ro_mount_body_test` 等。
- 介面（`ui/`、`windows/`）：`ro_window_layers_test`、`ro_ui_finish_test`、`ro_window_chrome_test`、`ro_round_corners_test`、`ro_window_alpha_test`、`ro_dpi_scale_test`、`ro_scroll_bar_test`、`ro_hotkeys_test`、`ro_npc_dialog_rules_test`、`ro_npc_markup_test`、`ro_gps_test`、`ro_minimap_marks_test` 等。
- 特效（`effects/`、`effects/fx_prims/`、`sweep/`）：`ro_fx_procedural_test`、`ro_fx_prims_group_*_test`、`ro_body_effects_test`、`ro_effect_row_fields_test`、`ro_effect_sweep_test`、`ro_entity_fx_test` 等。
- 繪圖輔助（`render/`）：`ro_render_map_test`、`ro_dof_math_test`、`ro_supersample_test`、`ro_str_layout_test`。
- 其他：`ro_preferences_test`、`ro_session_test`、`ro_control_test`、`ro_mouse_plan_test`、`ro_audio_result_test`、`ro_ambient_sound_test`、`ro_twro_text_test`、`ro_packet_dispatcher_test`。

登記表檢查（直接執行 `ro_client`，不開視窗）：

- `modules_expected.txt`：CTest `ro_module_order`，比對 `ro_client --list-modules` 列出的模組各階段順序。
- `packet_handlers_expected.txt`：CTest `ro_packet_dispatch`（每個封包都有處理函式、沒有重複登記）和 `ro_packet_lengths_builtin`（內建長度和 `protocol/packet_lengths_20260219.txt` 一致）。

不進 CTest 的手動程式：`bgm_probe.cpp`（`ro_bgm_probe`，需要音效裝置和 BGM 資料夾）、`twro_text_replay.cpp`（`ro_twro_text_replay`，把錄下的 NPC 對話跑過中文對照表）。

`ro_mob_elements_test` 和 `ro_npc_markup_test` 會讀建置資料夾裡產生的 `mob_element_db.tsv`、`twro_text.tsv`，有檔案時多做一段整表檢查。

## 怎麼修改

新增一支測試，照附近的區塊在 `../CMakeLists.txt` 加：

```cmake
add_executable(ro_xxx_test tests/xxx_test.cpp src/area/xxx.cpp)
target_compile_features(ro_xxx_test PRIVATE cxx_std_20)
target_include_directories(ro_xxx_test PRIVATE src)
if(MSVC)
    target_compile_options(ro_xxx_test PRIVATE /utf-8)
endif()
add_test(NAME ro_xxx_test COMMAND ro_xxx_test)
```

用到 `ro::` 的再加 `target_link_libraries(ro_xxx_test PRIVATE ro_core)`。要測的邏輯放在不碰 OpenGL 的檔案裡，才能這樣單獨連結。

加了封包處理函式或模組，要同步更新 `packet_handlers_expected.txt` 或 `modules_expected.txt`。

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release -R "^ro_(skill|fx)"
```

## 相關文件

- [253 ro_client 設計 §9](../../docs/2-dev/25-programs/253-ro-client-design.md)
- [211 Client 開發指南 §2](../../docs/2-dev/21-client/211-client-development.md)
