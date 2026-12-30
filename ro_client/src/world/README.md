# ro_client/src/world

世界狀態：主角、附近單位、鏡頭、地圖，以及單位怎麼動、怎麼看起來。一格是 5 個世界單位，方向 0 朝南、順時針 0–7。

| 原本的像素 | 平滑 |
| --- | --- |
| ![像素](../../../docs/images/sprite_pixel.jpg) | ![平滑](../../../docs/images/sprite_smooth.jpg) |

## 內容

### 核心

| 檔案 | 實作的功能 |
| --- | --- |
| `world.hpp`、`world.cpp` | `World`（地圖與附近單位）、`Character`（格子、路徑、方向、動作）、`Camera`（角度、距離、投影）、換地圖 |
| `map_alias.*` | 依 `data/resnametable.txt` 把共用同一份檔案的地圖對到實際檔名 |
| `server_cells.*` | 讀 `server_cells.tsv`，把伺服器的可走格套到載入的地圖 |
| `goal_gats.hpp` | 讀目的地地圖的 `.gat`，讓 GPS 出發前就知道目的地在哪個房間 |
| `renderer_swap.hpp` | 換地圖時安全替換 renderer，載入失敗會留在原地圖 |
| `actor_sprites.hpp` | NPC 和魔物的圖，同一種單位共用一份 |
| `item_sprites.hpp` | 地上物品的圖 |
| `map_cache.hpp` | 怪物、NPC 和特效圖的快取：沒有人在用，而且這張和前兩張地圖都沒用到的才丟掉 |

### 動作與時間

| 檔案 | 實作的功能 |
| --- | --- |
| `actor_motion.*` | 攻擊、受擊、施法、技能等一次性動作的時間軸 |
| `weapon_action_table.inc` | 產生檔：各職業拿各種武器時的攻擊動作 |
| `hit_timing.hpp` | 傷害數字和倒地要等到打中的那一刻 |
| `three_d_motion.*` | Soul Strike 與吸取類粒子的飛行路線，以及箭的飛行時間 |
| `quad_horn.*` | 錐刺類特效（冰柱、土刺）升起、收回和淡出的時間曲線 |
| `look_to.hpp` | 坐著或按住 Shift 點地面時，改成轉向 |

### 外觀

| 檔案 | 實作的功能 |
| --- | --- |
| `mount_body.*`、`all_riding_bodies.inc` | 騎乘、換裝和全職業坐騎時要用哪個身體；後者是全職業坐騎的職業對身體表 |
| `mount_check.*` | `--mount-check`：檢查每個職業的坐騎身體圖檔是否都在，結果寫成 TSV |
| `weapon_look.*` | 伺服器送來的武器物品編號，換成角色手上要畫哪一種武器 |
| `doll_look.*` | 盾牌的圖；找不到的部位略過，只記一次 log |
| `second_body.*` | 狀態造成的光暈與殘影，例如 Assumptio、Energy Coat、Two-Hand Quicken |
| `cart_follow.*` | 手推車跟在角色後面的走法 |
| `companion_follow.*` | 獵人頭上的鷹、遊俠身邊的狼：用哪張圖、怎麼跟、閃電衝擊時的俯衝 |
| `damage_number.*` | 傷害數字的動作、大小、時間，一次攻擊要跳哪些數字（[329](../../../docs/3-features/32-skills/329-damage-numbers.md)） |
| `unit_model.*`、`unit_models.hpp` | 用 GR2 3D 模型顯示的單位：Emperium、守護者、公會旗、寶箱；後者讓同一個模型檔只讀一次 |
| `invisible_units.hpp` | 沒有身體圖的單位：傳點、隱藏 NPC |

### 頭上與腳下的標示

| 檔案 | 實作的功能 |
| --- | --- |
| `head_anchor.hpp` | 名字、傷害數字的高度；倒地時維持站著的高度 |
| `emotion_anchor.hpp`、`emotions.hpp` | 表情泡泡的位置，以及表情清單和對應的聊天指令 |
| `unit_labels.hpp` | 單位死亡後，名字和血條何時消失 |
| `unit_counters.hpp` | 召喚物的血條、影痕的數量 |
| `mob_elements.*` | 魔物頭上的屬性圖示（Alt+F9） |

### 選取與鏡頭

| 檔案 | 實作的功能 |
| --- | --- |
| `target_snap.*` | 點擊與技能瞄準自動鎖定附近目標，`/snap`、`/itemsnap` 開關 |
| `pvp_target.hpp` | PvP、公會戰地圖上，點哪些玩家算攻擊 |
| `camera_matrices.hpp` | 由目標、朝向、俯角、距離和視角算出鏡頭矩陣 |
| `scene_clock.hpp`、`scene_ticks.hpp` | 畫面用的亂數種子和時鐘，平常就是 `random_device` 和系統時間 |
| `camera_rig.*` | HD-2D 鏡頭：平滑跟隨、對話近景、受擊震動、視角 |
| `line_of_sight.*` | 判斷鏡頭和角色之間有沒有被模型擋住 |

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
