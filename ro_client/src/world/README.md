# ro_client/src/world

世界狀態：主角、附近單位、鏡頭、地圖，以及單位怎麼動、怎麼看起來。一格是 5 個世界單位，方向 0 朝南、順時針 0–7。

## 內容

- 核心：`world.hpp`／`.cpp`（`World`、`Character`、`Camera` 和周邊小函式）、`actor_sprites.hpp`、`item_sprites.hpp`、`renderer_swap.hpp`（換地圖時載入失敗不會留下空的 renderer）。
- 動作：`actor_motion.*`（攻擊、技能等一次性動作的時間軸）、`three_d_motion.*`（3D 特效列的位移規則、箭的飛行時間）、`hit_timing.hpp`、`look_to.hpp`（坐著點地面改成轉向）。
- 外觀：`mount_body.*`、`all_riding_bodies.inc`、`mount_check.*`（`--mount-check`）、`weapon_look.*`、`doll_look.*`（盾的外觀）、`second_body.*`（光環和殘影）、`cart_follow.*`（手推車跟隨）、`quad_horn.*`、`unit_model.*`、`unit_models.hpp`（用 Granny 模型顯示的單位）、`invisible_units.hpp`。
- 標示位置：`head_anchor.hpp`、`emotion_anchor.hpp`、`emotions.hpp`、`unit_labels.hpp`、`unit_counters.hpp`、`mob_elements.*`（魔物頭上的屬性圖示）。
- 選取與鏡頭：`target_snap.*`（點擊與瞄準的自動鎖定）、`pvp_target.hpp`、`camera_rig.*`（HD-2D 鏡頭）、`line_of_sight.*`。
- 地圖：`map_alias.*`（依 `data/resnametable.txt` 的地圖別名）。
- 產生檔：`weapon_action_table.inc`。

## 從哪裡開始看

`world.hpp`（`Character` 的格子、路徑、方向、動作，`Camera` 的角度和距離）→ `actor_motion.hpp`。

## 怎麼修改

- `weapon_action_table.inc` 由 `tools/datagen/gen_weapon_action.py` 產生，不要手改。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。純計算放在不碰 GL 的檔案，才能寫測試。
- 相關 CTest：`ro_camera_rig_test`、`ro_line_of_sight_test`、`ro_target_snap_test`、`ro_look_to_test`、`ro_pvp_target_test`、`ro_unit_counters_test`、`ro_renderer_swap_test`、`ro_emotion_anchor_test`、`ro_head_anchor_test`、`ro_unit_model_test`、`ro_three_d_motion_test`、`ro_doll_look_test`、`ro_invisible_units_test`、`ro_mount_body_test`、`ro_mob_elements_test`、`ro_render_gaps_test`、`ro_skill_motion_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(camera_rig|line_of_sight|target_snap|look_to|mount_body|unit_)"
```

## 相關文件

- [253 ro_client 設計 §4.4](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [325 技能與攻擊的角色動作](../../../docs/3-features/32-skills/325-skill-motion.md)
- [319 坐騎身體](../../../docs/3-features/31-render/319-mount-bodies.md)
- [318 Granny 2（.gr2）模型](../../../docs/3-features/31-render/318-gr2.md)
- [353 技能瞄準與點擊的自動鎖定](../../../docs/3-features/35-movement/353-target-snap.md)
