# prim-trail：PRIM、WATERFALL、TRAIL、AREA_SPAWN 效果列

分支 `feature/ro-client-prim-trail`。這份文件交代 `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js` 裡非 FUNC、之前沒播的效果列型別，現在支援到哪裡。

## 1. 列型別統計

用 `grep -o "type: *'[A-Za-z0-9_]*'" upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js | sort | uniq -c` 數出來的結果（巢狀在 TRAIL `spawn` 裡的列也算進去）：

| type | 列數 | 這次之前 | 這次之後 |
|---|---|---|---|
| STR | 1053 | 支援 | 不變 |
| 3D | 276 | 支援 | 不變 |
| CYLINDER | 149 | 支援 | 不變 |
| FUNC | 145 | 部分支援 | 不變（另一個 agent 負責） |
| SPR | 70 | 支援 | 不變 |
| RSM | 19 | 未支援 | 仍未支援，原因見 §6 |
| 2D | 16 | 支援 | 不變 |
| QuadHorn | 15 | 支援 | 不變（其中 2 列在 TRAIL `spawn` 裡，現在也會播） |
| WATERFALL | 8 | 未支援 | 支援 |
| PRIM | 4 | 未支援 | 支援 |
| TRAIL | 2 | 未支援 | 支援 |
| AREA_SPAWN | 2 | 未支援 | 支援 |

各型別用到的效果 ID：

- PRIM：`17`（EF_MAGNUMBREAK，ring ×2、sphere ×1）、`812`（EF_BLACKBODY，quad ×1）
- WATERFALL：`349`～`356`（large／small／dark-large／dark-small，各有水平與 `_90` 版本），都寫成單行 `\tID: [{ type: 'WATERFALL', ... }],`
- TRAIL：`123`（EF_GRIMTOOTH，石刺）、`ef_jackfrost`（8 方向冰刺）
- AREA_SPAWN：`ef_ig_cross_rain_field`、`ef_nw_mission_bombard_field`（由 `upstream/roBrowserLegacy/src/DB/Skills/SkillUnit.js` 的 UNT_CROSS_RAIN、UNT_MISSION_BOMBARD 使用）
- RSM：`ef_trap_*` 系列（陷阱模型，`upstream/roBrowserLegacy/src/DB/Skills/SkillUnit.js` 第 26～36 行等）

## 2. 做了什麼

### 2.1 `tools/datagen/build_appearance.py`

- 新增 `js_arithmetic()`：PRIM 與 AREA_SPAWN 列有算式欄位（`alphaSpeed: 254 / 15`、`radiusAccel: -(1.75 / 30) * 0.5`、`duration: (57 * 1000) / 60`、`intervalByLevel: [150, 400 / 3, ...]`），用 `ast` 白名單（只允許數字與 `+ - * /`、括號）算出值。算式欄位只會併進 `PRIM_TYPES` 列，其他列型的輸出不變。
- 新增 `PRIM_TYPES = ("PRIM", "TRAIL", "AREA_SPAWN", "WATERFALL")`：比照 3D 列，保留所有單行欄位。
- 讀 TRAIL 的 `spawn: [ { ... } ]`：巢狀列在四個 tab 處開始，欄位在五個 tab。只留下 client 會播的 QuadHorn 列（需有 `textureFile`）。
- 讀 WATERFALL 的單行項目。
- 驗證：用 HEAD 版的 `read_effects` 對照，把 `PRIM_TYPES` 列拿掉後，兩邊 1252 個效果完全相同。重新產生的 `build/appearance_db.json` 跟原本比較，只有 `effects` 表裡 `17`、`812`、`123`、`ef_jackfrost`、`349`～`356`、`ef_ig_cross_rain_field`、`ef_nw_mission_bombard_field` 這 14 個效果有變動。

### 2.2 `ro_core`

- `ro_core/include/ro/appearance.hpp` 的 `EffectRow` 新增：`prim`、`waterfall`、`trail`、`area_spawn` 旗標，`shape`（PRIM 的 `prim`：ring／sphere／quad；WATERFALL 的 `variant`），以及 `spawn`（TRAIL 的子列）。PRIM 的 `file` 是 `texture`，AREA_SPAWN 的 `file` 是 `spawnEffectId`。所有數值放在 `numbers`，陣列拆成 `key[0]`、`key[1]`，跟 3D 列的做法一樣。
- `ro_core/src/appearance.cpp`：新增 `read_effect_numbers()`、`read_spawn_row()`（TRAIL 的 spawn 列，目前只處理 QuadHorn）。
- `ro_core/tests/appearance_test.cpp`：加一段測試，涵蓋四種列型與 TRAIL 子列。

### 2.3 `ro_client`

邏輯放在新檔 `ro_client/src/effects/prim_effects.cpp`／`.hpp`。這兩個檔案不呼叫 OpenGL，只回傳世界座標的三角形（`Batch`），由 `main.cpp` 交給 `MapRenderer::draw_effect_triangles` 畫。`main.cpp` 只加了以下接點：

- `#include "prim_effects.hpp"`
- `EffectEvent::spot`：用世界座標 x／z 指定位置，取代 unit 或 cell（AREA_SPAWN 投下的效果會用到）
- `PlayingEffect::prim_state`：WATERFALL 的噴霧種子、AREA_SPAWN 的計數
- 效果事件處理：`row.trail` 與 `row.prim || row.waterfall || row.area_spawn` 兩個分支
- 繪製迴圈：在 STR 分支前加一個 `effect.row->prim || waterfall || area_spawn` 分支

各型別的移植方式：

| 型別 | 對照檔 | 重點數值與邏輯 |
|---|---|---|
| PRIM | `upstream/roBrowserLegacy/src/Renderer/Effects/EffectPrim.js`、`EffectPrimSim.js` | 60 tick／秒、5 單位一格。每格畫面都從 frame 0 重新 `stepPrim` 推到目前的 tick（最多 `frames` 步）。預設 `frames` 100、`segments` 10、`bands` 5、`uStep` 0.25、`alpha` 254、`alphaMax` 254。過了 `fadeOutFrame` 後，alpha 以直線降到 0。貼圖用 `data/texture/effect/{texture}.tga`，顏色是 `color/255`，一般 alpha 混合（blend 8），不寫深度。過了 `frames` 個 tick 就結束。屬於地面技能單位或 endless 的效果會重播。 |
| WATERFALL | `upstream/roBrowserLegacy/src/Renderer/Effects/WaterfallEffect.js`、`WaterfallParticle.vs` | 4 層 × 5 段；每段高 40 client 單位（8 格），每 24 ms 一個 process。第 n 層的捲動週期是 `80 - 13n`，3 張貼圖 `waterfall{1｜3}{1..3}.tga` 輪替；寬度 large 36、small 18 client 單位，每層再加 1；不透明度 80/255。`vertical` 時繞垂直軸轉 90 度。原點照 JS 的 `translate([x + 0.5, 1 - z, y + 0.5])`，所以底部在地面下 1 格。噴霧：large 640 顆、small 320 顆；週期 `(38 / 0.05) × 24` ms，前 30 單位等待，之後上升 8 單位；`freeze_a_small.bmp`，顏色 (0.65, 1, 0.75)，加法混合（blend 2），面向鏡頭。不會自己結束（JS 也沒有結束條件）。 |
| TRAIL | `upstream/roBrowserLegacy/src/Renderer/Effects/Trail.js` | 效果開始時就把所有生成點算好。從 source 往 target 前進（有 `angles` 時改成從 owner 沿各角度往外）；預設 `speed` 24 格／秒、`interval` 17 ms；`startOffset`、`stopAtTarget` + `overshoot`、`spread`（數字或 `[min, max]`）、`sourceIsOwner` 都照 JS。持續 `duration`，沒設就 2500 ms。每個生成點用 `main.cpp` 既有的 `make_horn` 建一個 QuadHorn 效果，延遲到該點的時間才開始。沒有 other 單位時，other 就等於 owner，方向是 `[0, -1]`，跟 JS 一樣。 |
| AREA_SPAWN | `upstream/roBrowserLegacy/src/Renderer/Effects/AreaSpawner.js` | 寬度看 `areaByLevel[level - 1]`；沒有等級時用 `2 × range + 1`，再沒有就用 `area` 或 `areaByLevel[0]`。間隔看 `intervalByLevel`，沒有就用 `interval`，再沒有就 1000 ms。每個間隔投 `count` 個點；每格 50 步，在 `[-寬/2, 寬/2]` 內均勻取點。等級與 range 取自 `skill_units` 的 `level`／`range`。投下的效果透過 `online->effect_events` 帶 `spot` 送出，下一個畫格才開始播。效果在技能單位存在期間持續生效；沒有技能單位（`--effect-test`）時不會結束。 |

座標換算：roBrowser GL 的 `x = cell + 0.5 + x/5`、`up = -y`；本專案 `world = anchor + (x, up, y) × cell_size / 5`。

## 3. 新增的選項

沒有新增命令列選項。測試沿用既有的 `--effect-test ID`。

## 4. 怎麼測

```
cd <worktree>
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester2 --password tester \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --effect-test 17 --trace --screenshot out.bmp --screenshot-frame 420
```

`--trace` 會印出 `effect 17: PRIM ring ring_yellow`、`effect 123: TRAIL x3`、`effect 349: WATERFALL large`、`effect ef_x: AREA_SPAWN  ef_y` 這類訊息。

## 5. 實測結果（2026-12-05，prontera 158,191，帳號 tester2）

`--effect-test` 只在 client 播效果，不需要 GM 權限，也沒有改資料庫。截圖存在 `<tmp>/prim-trail/`，沒有 commit。

| 效果 | trace 摘要 | 截圖觀察 |
|---|---|---|
| `17` Magnum Break | 跑 400 格：`PRIM ring ring_yellow` ×14、`PRIM sphere 대폭발` ×7（每次播放 2 個 ring、1 個 sphere，共重播 7 次） | 角色周圍有一顆黃橘色火球，兩側看得到黃色環帶往外擴散（`prim17.png`） |
| `812` EF_BLACKBODY | `PRIM quad fashasha` ×4 | 腳下有一片很淡的暗色方形條紋（`prim812.png`）。`fashasha.tga` 本身的 alpha 低，截到的時間點也可能已經在淡出 |
| `ef_jackfrost` | `TRAIL x240`（1000 ms ÷ 34 ms ≈ 30 步 × 8 方向） | 冰刺從角色往 8 個方向排開（`trail_jf.png`） |
| `123` Grimtooth | `TRAIL x3`（沒有目標，往 -y 走 overshoot 3 格，每 50 ms 前進 1.2 格） | 角色南方一排 3 根石刺（`trail123.png`） |
| `349` 瀑布（large） | `WATERFALL large` | 角色後方有一道半透明水幕往上延伸（`wf349.png`） |
| `353` 瀑布（dark-large，`--yaw 45`） | `WATERFALL dark-large` | 斜著看得到水幕（`wf353.png`） |
| `354` 瀑布（dark-large，vertical） | `WATERFALL dark-large` | 轉 90 度後，從預設鏡頭方向看過去是側面，只剩一條細線（`wf354c.png`），跟旋轉方向一致 |
| `ef_nw_mission_bombard_field` | `AREA_SPAWN  ef_nw_mission_bombard_drop` ×1；之後 `ef_nw_mission_bombard_drop` ×42（每 250 ms 3 個） | 爆炸散落在角色周圍 9×9 格內（`area_mb.png`） |

建置：`cmake --build ... --config Release` 成功，沒有 error。`ctest` 結果是 11/11 通過（含新的 `appearance_test` 段落）。

測完之後查 DB，tester2 的 `class` 0、`prontera` 158,191、`hp` 42、`sp` 11、`base_level` 1、`base_exp` 0、`zeny` 0、`online` 0，`login.group_id` 0；inventory、skill、hotkey、sc_data 都是 0 列，跟測試前一樣。

## 6. 還沒做的部分

- **RSM（19 列）**：`upstream/roBrowserLegacy/src/Renderer/Effects/RsmEffect.js`（912 行）要載入 RSM／RSM2 模型，並播放節點的關鍵影格動畫（位置、旋轉、縮放 slerp）。這需要在 `map_renderer` 加上能畫任意模型、可套用動畫姿勢的介面，屬於地圖繪製範圍，這次沒做。
- **AREA_SPAWN 的 `scaleRange`**：`ef_nw_mission_bombard_field` 每次投下的效果會在 0.5～1 之間隨機縮放（`AreaSpawner.js` `spawnScale`），但目前 STR 播放沒有縮放參數，所以都用原尺寸。
- **WATERFALL 的地圖物件**：瀑布原本是 RSW 地圖上的效果物件，但目前 client 不會播 RSW 效果物件，只有效果事件或 `--effect-test` 會觸發。用效果事件觸發時，底部照 JS 在地面下 1 格（JS 是為了抵消地圖效果位置多加的 +1 高度；推論：直接對角色播時，看起來會比預期低 1 格）。噴霧的升起範圍是 -1～+0.6 格，所以大部分在地面下，看不太到。
- **噴霧的 alpha**：JS 每顆各自計算 alpha；這裡分成 16 階，每階一次 draw call。也沒有套用霧。
- **TRAIL 的 spawn 子列**：目前只讀 QuadHorn（表裡也只有這種）。如果之後出現其他型別，要在 `read_spawn_row()` 與 `main.cpp` 的 TRAIL 分支補上。
- **QuadHorn 的 `fadeOut`**（觀察，不是這次的範圍）：TRAIL 子列有 `fadeOut: 170`，但既有的 QuadHorn 繪製（`main.cpp` 的 `effect.row->quad_horn` 分支）沒有讀這個欄位，所以結束前不會淡出。
