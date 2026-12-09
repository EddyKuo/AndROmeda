# rsm-effects：RSM 效果列與 RSW 地圖效果物件

分支 `feature/ro-client-rsm-effects`。這份文件說明兩件事：

1. `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js` 裡 `type: 'RSM'` 的 19 列（陷阱模型）現在可以播了。
2. 進地圖時，RSW 裡的效果物件（瀑布、煙囪的煙等）會在原位置循環播放。

為了測這兩項，離線模式也接上了效果系統（`--effect-test` 不再限定 `--online`）。

## 1. RSM 效果列

### 1.1 有哪些列

`grep -n "'RSM'" upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js` 找到 19 列，全部是 `ef_trap_*`，都只有 `type`、`file`、`attachedEntity: true` 三個欄位（`EffectTable.js` 第 22966～23119 行）：

- `ef_trap_01`～`ef_trap_05`、`ef_trap_03_2`～`ef_trap_03_6`：`data/model/외부소품/트랩NN.rsm`（JS 字串裡的 `\x5c` 是反斜線）
- `ef_trap_3_thorn`、`_cobalt`、`_maze`、`_verdure`、`_magenta`、`_ice`、`_cluster`、`_shock`、`_fire`：`data/model/event/3차트랩_*01.rsm`

19 個檔案在 `assets/twro/data0.grf` 都找得到（`ro_grf_tool list` 確認）。

### 1.2 改了什麼

| 位置 | 內容 |
|---|---|
| `tools/datagen/build_appearance.py` | `PRIM_TYPES` 加上 `"RSM"`、`"RSM2"`，比照 PRIM／WATERFALL 保留所有欄位。重新產生 `build/appearance_db.json` 後跟原本比對，`effects` 表多了這 19 個效果，其他 1767 個效果完全沒變，其他表也沒變。 |
| `ro_core/include/ro/appearance.hpp`、`ro_core/src/appearance.cpp` | `EffectRow` 新增 `rsm` 旗標（`RSM` 或 `RSM2`），數值欄位（如 `size`）照 PRIM 的做法放進 `numbers`。 |
| `ro_core/include/ro/map_scene.hpp`、`ro_core/src/map_scene.cpp` | 把地圖載模型的那段抽成 `load_model_asset(vfs, path)`：讀 RSM，算貼圖路徑與舊版 RSM 的 pivot。地圖載入改呼叫它，行為不變。 |
| `ro_core/tests/appearance_test.cpp` | 新增 RSM／RSM2 列的讀取測試。 |
| `ro_client/src/effects/rsm_effects.cpp`／`.hpp`（新檔） | `RsmEffects`：快取模型，依經過時間算出影格，用 `sample_rsm`／`build_rsm_mesh`（地圖模型動畫用的同一套，見 `map_model_animation.cpp`）擺好姿勢，換成世界座標後按貼圖分批畫出。 |
| `ro_client/src/render/map_effect_model.cpp`（新檔）、`map_renderer.hpp` | `MapRenderer::draw_effect_model`：不打光、一般 alpha 混合、開深度測試並寫入深度、套用地圖霧。 |
| `ro_client/src/app/main.cpp` | 事件處理加一個 `row.rsm` 分支，繪製迴圈加一個 `effect.row->rsm` 分支。 |

### 1.3 對照 `RsmEffect.js` 的數值

| 項目 | JS（`upstream/roBrowserLegacy/src/Renderer/Effects/RsmEffect.js`、`RsmEffect.vs`、`RsmEffect.fs`） | 本專案 |
|---|---|---|
| 檔案 | `'data\\model\\' + file + '.rsm'` | 反斜線換成 `/`，`data/model/{file}.rsm` |
| 影格 | `fps = model.frameRatePerSecond \|\| 30`、`frame = floor((elapsed * fps / 1000) % animLen)` | 不照 JS，改用地圖模型的讀法（`ro::rsm_time_from_ms`）：舊版 RSM 的影格值是毫秒，RSM2 是 `frames_per_second` 的影格，見 1.4 節 |
| 縮放 | `createInstance` 的 scale `[-0.075, -0.075, 0.075]`（格／RSM 單位），shader 再乘 `size`，y 再翻一次（`wp.y * -uSize`） | 等同地圖模型縮放 `(-0.075, 0.075, 0.075) × size × 5`（世界單位），x 是鏡像。直接呼叫 `map_model_transform`，2.2 版以上的 y 翻轉與 pivot 跟地圖模型一致 |
| 位置 | `(x + 0.55, -height - 0.5, y)`，x、y 是單位所在的整數格 | 錨點是格子中心，所以從錨點往東 0.05 格、往上 0.5 格、往南 0.5 格 |
| 光照 | ambient `π × 1`、diffuse 0，夾到 1 之後等於貼圖原色 | 不打光（`u_lit` 0） |
| 透明 | 貼圖 alpha 為 0 的像素丟掉，`fragColor.a *= alpha`（`Model.js`：1.4 版以上是檔頭的 alpha byte / 255） | 頂點色的 alpha 用 `model.alpha / 255`；共用 shader 會丟掉 alpha < 0.1 的像素 |
| 混合／深度 | `afterRender` 把 blend 設回 `SRC_ALPHA, ONE_MINUS_SRC_ALPHA`；JS 沒動 depth mask | 同樣的 blend；深度寫入開著（推論：沿用 renderer 的預設狀態） |
| 結束 | `RsmEffect` 不會自己設 `needCleanUp`，由 EffectManager 移除（技能單位消失時） | 不會自己結束；屬於地面技能單位的效果，單位消失時一起移除（既有的 `skill_unit` 邏輯） |

### 1.4 關鍵影格的時間單位（改用地圖模型的讀法）

`--trace` 印出的模型資訊（全部都是 1.4 版舊格式 RSM，沒有 fps）：

- `트랩01.rsm`：3 個節點，2 個有關鍵影格。`Object01` 的影格是 0、800、1120、1440；`polySurf03` 是 800、1120、1440。動畫長度 16000。
- `트랩02.rsm`：`Mesh01` 的影格是 160、480、800、1120，動畫長度 4800。
- 其他 17 個模型都沒有關鍵影格，是靜態模型。

兩種讀法：

- `RsmEffect.js`：把舊版 RSM 的影格值當成「每秒 30 格」來推進，`트랩01` 的夾子要大約 48 秒（1440 ÷ 30）才合上，一輪 16000 ÷ 30 ≈ 533 秒。這是第一版的做法。
- 地圖模型（`AnimatedModels.js`，以及本專案 `ro_core/src/rsm_pose.cpp` 的 `rsm_time_from_ms`）：舊版 RSM 的影格值是毫秒，夾子 1.44 秒合上，一輪 16 秒。

2026-12-05 使用者選了地圖模型的讀法。`ro_client/src/effects/rsm_effects.cpp` 改成 `ro::rsm_time_from_ms(rsm, age_ms)`，交給 `sample_rsm` 循環取樣。離線截圖（`--effect-test ef_trap_01 --effect-shot-ms N`）：100、700 毫秒時夾子張開，1200 毫秒正在合，1500 和 3000 毫秒已經合上，兩張相同。詳見 [effects-extra.md](effects-extra.md) §3。

## 2. RSW 地圖效果物件

### 2.1 對照的 JS

- `upstream/roBrowserLegacy/src/Loaders/World.js`（type 4）：`pos` 讀進來先除以 5（換成格），`id`、`delay × 10`，加上 4 個參數。
- `upstream/roBrowserLegacy/src/Renderer/MapRenderer.js` `onGroundComplete`：`pos[0] += width - 0.5`，`pos[1] = pos[2] + height - 0.5`，高度 `= -pos[1] + 1`（原始碼註解寫「WTF」）。`width`、`height` 是 GND 的寬高，也就是地圖格數的一半；減 0.5 是為了抵消效果繪製時一律加的 0.5。
- `upstream/roBrowserLegacy/src/Renderer/Map/Effects.js` `spam`：每畫格比對主角位置。距離（格，含高度）`< 25` 而且還沒播，就 `EffectManager.spam({effectId: id, position: pos, persistent: true})`；已經在播但距離 `>= 25`，就 `EffectManager.remove`。效果 ID 直接拿 RSW 的 `id` 去查 EffectTable，`delay` 和參數都沒用到。

`ro_core` 的 `ro/rsw.hpp` 本來就有讀 `SceneEffect`（名稱、位置、id、delay、4 個參數），這次不用補。

### 2.2 本專案的做法

`ro_client/src/effects/map_effects.cpp`／`.hpp`（新檔）的 `MapEffects::update(map, name, hero, cell_size)`：

- 換地圖（scene 指標或地圖名稱不同）時重建清單，回報 `reset`，`main.cpp` 移除所有舊地圖效果。
- 換算成世界座標：x 加 `0.5 × GND 寬 × GND scale`，z 同理（跟 `map_model_transform` 的地圖置中方式一樣），錨點高度是 `-y + 5`（JS 的 +1 格）。
- 跟主角腳底的 3D 距離除以 5，`< 25` 就開始播，`>= 25` 就停。

`main.cpp` 的改動：

- `EffectEvent`、`PlayingEffect` 各加兩個欄位：`height`（指定錨點高度，不用地面高度）、`map_effect`（RSW 效果物件的編號 + 1，用來移除）。地圖效果送出的事件是 `spot` 加上 `height`，`endless = true`（對應 `persistent`，會循環播），沒有 owner。
- 事件處理完一個事件後，把這個事件新增的 `PlayingEffect` 都標上 `height` 和 `map_effect`，所以各種列型（STR、3D、WATERFALL 等）都不用個別改。
- 繪製時，有 `height` 的效果用它當錨點高度。

WATERFALL 的底部照 `WaterfallEffect.js` 在錨點下方 1 格，加上地圖效果多出的 +1 格，剛好落在 RSW 記錄的高度（`prim-trail.md` §6 提過的問題，地圖物件這邊沒有偏差）。

### 2.3 覆蓋率

用暫存腳本解析 `data0.grf` 全部 1041 個 RSW（解析方式照 `ro_core/src/rsw.cpp`；`data.grf` 裡有覆蓋的版本沒有另外算，例如 prontera 在 data0 有 152 個效果物件，實際載入的版本有 155 個）：

- 514 張地圖有效果物件，共 33365 個，用到 67 種 ID。
- 其中 18 種 ID 在外觀表 `effects` 裡找得到，共 3188 個物件可以播。數量最多的是 `44`（煙囪的煙，3D 列）1370 個、`109`（STR）1216 個、`199`（STR）209 個、`110`（STR）135 個、`165`（SPR）111 個、`349`／`353`／`355`（WATERFALL）共 54 個。
- 播不出來的大宗：`974`（16995 個）、`710`、`713`、`690`、`693` 等在 roBrowserLegacy 的 EffectTable 裡根本沒有這些 ID；`47`（火把，4448 個）是 3D 列但只有 `absoluteSpriteName`，`build_appearance.py` 沒有讀；`45`（螢火蟲，2294 個）是 FUNC 列。這些都沒做。

## 3. 離線模式的效果系統

原本效果事件的處理與繪製都包在 `if (online && db)` 裡，所以離線看不到效果。這次改成 `if (db)`：

- 事件佇列改用 `online ? online->effect_events : offline_effect_events`。
- 查單位位置改走 `unit_body(id)`，離線時一律回傳 `nullptr`，所以附在單位上的效果離線時不會播；`--effect-test` 改用 `spot`／`cell` 指定位置。
- 技能單位、狀態、詠唱、氣彈、伺服器送的音效、地圖格子變更這幾段只在線上執行（加上 `if (online)`）。

## 4. 新增的選項

| 選項 | 說明 |
|---|---|
| `--effect-test ID`（既有，擴充） | 離線也能用：在主角所在的格子播放。重播條件從「沒有任何效果在播」改成「沒有地圖效果以外的效果在播」。RSM 效果不會結束，所以只會播一次。 |
| `--effect-cell X,Y`（新） | `--effect-test` 改在這一格播，不跟著主角（線上也適用）。適合測陷阱這類放在地上的效果，主角不會擋住。 |
| `--no-map-effects`（新） | 不播 RSW 的效果物件。 |

`--trace` 新增的訊息：`effect ID: RSM data/model/...rsm`、`effect model ...: version 14, 3 nodes (2 key-framed), 55 faces, length 16000, fps 0`（加上每個節點的影格清單），以及 `map effects: N`（地圖效果總數）、`map effects: A in sight, B out of sight`（每次有效果進入或離開範圍時）。

## 5. 怎麼測

```
cd <worktree>
# 陷阱：主角站在 156,191，在 157,190 放 ef_trap_01
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 156,191 \
  --effect-test ef_trap_01 --effect-cell 157,190 --distance 70 --trace --screenshot out.bmp --screenshot-frame 90
# 瀑布：yggdrasil01
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map yggdrasil01 --cell 197,120 \
  --trace --screenshot out.bmp --screenshot-frame 300
# 煙囪的煙，順便看進出範圍
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 156,191 \
  --walk-to 195,204 --trace --screenshot out.bmp --screenshot-frame 6000
```

## 6. 實測結果（2026-12-05，全部離線，沒有連伺服器）

截圖存在 `<tmp>/rsm-effects/`，沒有 commit。

| 項目 | trace 摘要 | 截圖觀察 |
|---|---|---|
| 19 個 `ef_trap_*`（`--effect-cell 157,190`） | 每個都印出 `effect model ...`，沒有 not found 或讀檔錯誤 | 19 個模型都畫在主角右下方那一格（`all_traps.png`）：木框夾子、木板、灰色六角座（燈色各異）、橘黃條紋箱、各色 3 轉陷阱座、藍色長型座、帶刺的草堆 |
| `ef_trap_01` 動畫 | 影格 0／800／1120／1440 | 第 30 格和第 14000 格（大約經過 30 幾秒）的截圖不同：夾子兩側的鋸齒從上方轉到下方（`trap01_frames.png`）。第 30、600、1800、3000、4000、6000 格之間沒有差異，跟當時「每秒推進 30 影格」的讀法相符（之後已改成毫秒，見 1.4 節） |
| 17 個靜態陷阱 | — | 第 60 格和第 100 格的截圖完全相同 |
| yggdrasil01 瀑布 | `map effects: 26`，`effect 349: WATERFALL large` ×2 | 主角（實際站在 200,113）右邊和上方各有一道水幕，右邊那道落進下方的水池（`ygg.png`）。加 `--no-map-effects` 時 trace 沒有任何效果訊息 |
| prontera 煙囪 | `map effects: 155`；走到 195,204 的途中有 4 次 `effect 44: data/sprite/이팩트/굴뚝연기 x10`，另外有 3 次 `0 in sight, 1 out of sight` | 走路途中有地圖效果進入或離開範圍。站在 195,204 時，兩個煙囪口上方有淡白色的煙（`pront_smoke.png`）。沒有跟官方畫面比對 |

建置：`cmake --build ... --config Release` 成功，沒有 error 或 warning。`ctest` 12/12 通過（含新的 RSM 列測試，`ro_map_scene` 測試也照常通過）。

沒有登入伺服器，也沒有改資料庫。

## 7. 還沒做的部分

- **線上實測**：沒有連伺服器測陷阱技能單位（例如 `upstream/roBrowserLegacy/src/DB/Skills/SkillUnit.js` 的陷阱單位）。陷阱模型的位置、技能單位消失時移除，只用程式邏輯推論，沒有在線上看過。
- **影格單位**：2026-12-05 改成地圖模型的毫秒讀法（使用者決定，見 1.4 節），仍沒有跟官方 client 對照。
- **RSM 效果的光照與法線**：JS 的 shader 會算 `vLightWeighting`，但 diffuse 是 0，不影響結果，所以這裡沒有算法線。
- **RSW 效果物件的 `delay` 與參數**：roBrowserLegacy 也沒用到（`World.js` 的註解寫 `effectClass.apply(effect, effect.param) ?`），這裡同樣沒用。
- **地圖效果裡播不出來的 ID**：見 2.3 節，`47`（火把，`absoluteSpriteName`）、`45`（FUNC）、以及 EffectTable 裡沒有的 `974` 等。
- **效果的距離剔除**：`EffectManager.render` 另外還會依 `GraphicsSettings` 剔除遠處效果，這裡沒做；地圖效果只靠 25 格的進出範圍控制。
- **離線時附在單位上的效果**：離線沒有其他單位，`unit_body` 一律回傳 `nullptr`，所以 `attachedEntity` 列在離線時都改成固定在格子上播。
