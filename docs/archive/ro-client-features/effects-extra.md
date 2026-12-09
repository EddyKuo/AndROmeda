# 效果補完（effects-extra）

分支 `feature/ro-client-effects-extra`。補上 [rsm-effects.md](rsm-effects.md) §2.3、§7，[body-effects.md](body-effects.md) §7，[prim-trail.md](prim-trail.md) §6 列為「還沒做」的效果項目，並在線上實際放了陷阱。另外照使用者的決定，把 RSM 效果的關鍵影格時間改成地圖模型的讀法（§3）。

截圖都放在 `<tmp>/effects-extra/`，沒有 commit。

## 1. RSW 地圖效果物件：49 種 ID 的處理

### 1.1 盤點方式

沿用 rsm-effects 分支的暫存腳本：解析 `data0.grf` 的 1041 個 RSW，共 67 種效果 ID。其中 18 種本來就有表可以播（rsm-effects.md §2.3）。其餘 49 種逐一到 roBrowserLegacy 查：

- `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js`：有沒有這個數字鍵。
- `upstream/roBrowserLegacy/src/DB/Effects/Ez2EffectMerge.js`：client 的 `ez2streffect.bson` 合併進 EffectTable 時用的是效果**名稱**（例如 `EffectTable[effectName]`，第 289 行），不會補數字 ID。
- `upstream/roBrowserLegacy/src/Renderer/EffectManager.js` `spam`：`if (!(EF_Init_Par.effectId in EffectDB)) return;`（第 630～633 行），表裡沒有的 ID 什麼都不畫。
- `upstream/roBrowserLegacy/src/Renderer/Map/Effects.js`、`src/Loaders/World.js`：地圖效果只把 RSW 的 `id` 交給 `EffectManager.spam`，沒有其他處理。全專案搜尋 `EF_EMITTER`、`974` 也沒有別的地方用到。

結論：

| 狀況 | ID | 物件數 | 處理 |
|---|---|---|---|
| 表裡有，只有 `absoluteSpriteName` 的 3D 列 | 47（`EF_TORCH`，火把） | 4448（106 張地圖） | **補上**（§1.2） |
| 表裡有，是 FUNC 列但沒有 `func` | 45（`EF_FIREFLY`，螢火蟲） | 2294（53 張地圖） | roBrowserLegacy 也沒有畫：`EffectTable.js` 第 2011～2018 行只有 `type: 'FUNC'` 和 `attachedEntity`，`file` 被註解掉；`EffectManager.js` 第 852～853 行只在 `Params.effect.func` 存在時才執行。沒做。 |
| EffectTable 裡沒有 | 下表 47 種 | 23435 | roBrowserLegacy 也沒有。沒做。 |

EffectTable 裡沒有的 47 種（名稱取自 `upstream/roBrowserLegacy/src/DB/Effects/EffectConst.js`；地圖欄列物件最多的兩張）：

| ID | 名稱 | 物件數 | 地圖數 | 例如 |
|---|---|---|---|---|
| 231 | EF_MAPPILLAR | 64 | 11 | yuno, ra_san05 |
| 247 | EF_MAPPILLAR2 | 52 | 19 | yuno, 8@thts |
| 259 | EF_MAPPILLAR3 | 10 | 5 | yuno_in02, valkyrie |
| 260 | EF_MAPPILLAR4 | 2 | 1 | job_duncer |
| 307 | EF_FORESTLIGHT | 54 | 13 | um_fild02, gefenia04 |
| 322 | EF_FORESTLIGHT2 | 88 | 16 | um_fild02, gefenia04 |
| 323 | EF_FORESTLIGHT3 | 66 | 14 | gefenia04, gefenia02 |
| 324 | EF_FORESTLIGHT4 | 322 | 8 | glast_01, 1@glast |
| 358 | EF_GHOST | 259 | 9 | 1@xm_d2, 1@xm_d |
| 359 | EF_BAT | 43 | 7 | niflxmas, niflheim |
| 360 | EF_BAT2 | 56 | 6 | niflxmas, niflheim |
| 557 | EF_BLUEFALL | 44 | 5 | jupe_area2, jupe_area1 |
| 558 | EF_BLUEFALL_90 | 50 | 5 | jupe_area2, jupe_area1 |
| 559 | EF_FASTBLUEFALL | 4 | 1 | jupe_ele |
| 560 | EF_FASTBLUEFALL_90 | 4 | 1 | jupe_ele |
| 561 | EF_BIG_PORTAL | 1 | 1 | jupe_area2 |
| 562 | EF_BIG_PORTAL2 | 1 | 1 | jupe_gate |
| 650 | EF_MAP_MAGICZONE | 3 | 3 | ice_dun04, ice_dun03 |
| 651 | EF_MAP_MAGICZONE2 | 23 | 5 | que_qsch01, ice_dun03 |
| 681 | EF_MAPSPHERE | 2 | 2 | moc_fild22b, moc_fild22 |
| 687 | EF_MAP_MAGICZONE3 | 5 | 3 | que_qsch01, 2@cata |
| 688 | EF_MAP_MAGICZONE4 | 10 | 2 | 2@cata, 1@4inq |
| 689 | EF_DUST | 84 | 5 | 4@tower, 3@tower |
| 690 | EF_TORCH_RED | 762 | 20 | prt_prison, 4@tower |
| 691 | EF_TORCH_GREEN | 285 | 8 | dic_in01, 3@tower |
| 693 | EF_GLOW1 | 697 | 9 | 2@nyd, man_fild02 |
| 694 | EF_GLOW2 | 86 | 9 | spl_in01, man_in01 |
| 695 | EF_GLOW4 | 19 | 4 | 3@tower, 2@tower |
| 696 | EF_TORCH_PURPLE | 14 | 3 | spl_in01, 2@nyd |
| 700 | EF_MAPSPHERE2 | 17 | 5 | dali02, dali |
| 701 | EF_GLOW11 | 337 | 7 | 1@jtb, moro_vol |
| 702 | EF_GLOW12 | 250 | 8 | 1@jtb, moro_cav |
| 703 | EF_CIRCLELIGHT | 156 | 5 | spl_fild01, spl_fild02 |
| 710 | EF_MAP_GREENLIGHT | 153 | 9 | 1@nyd, splendide |
| 712 | EF_MAP_GREENLIGHT2 | 25 | 2 | spl_in01, splendide |
| 713 | EF_YELLOWFLY1 | 288 | 15 | 1@nyd, gld2_gef |
| 714 | EF_YELLOWFLY2 | 274 | 8 | 2@nyd, nyd_dun02 |
| 821 | EF_WATERFALL_ANI | 81 | 3 | bra_fild01, ma_fild02 |
| 838 | EF_WATER_BELOW | 63 | 2 | bra_fild01, bra_dun01 |
| 846 | EF_WATER_SMOKE | 44 | 2 | bra_fild01, bra_dun01 |
| 946 | EF_YELLOWFLY3 | 1172 | 34 | lasa_fild01, lasa_fild02 |
| 974 | EF_EMITTER | 16995 | 236 | 1@ch_t, lasa_dun_q |
| 1025 | EF_MAGIC_FLOOR | 33 | 8 | ba_pw02, 8@thts |
| 1039 | EF_EVILS_PAW | 76 | 1 | 1@eom |
| 1073 | EF_ANIMATED_EMITTER | 182 | 18 | verus01, 1@slw |
| 1412 | （EffectConst.js 沒有這個數字） | 10 | 1 | ba_bath |
| 2343 | （EffectConst.js 沒有這個數字，`EF_MAX` 是 1884） | 169 | 33 | herosria, air_if |

物件數只算 `data0.grf` 的 RSW（同 rsm-effects.md §2.3 的限制）。推論：974、1073 這類 emitter 是新版 RSW 帶參數的粒子發射器。roBrowserLegacy 沒有實作，本專案也沒有依據可照做，所以沒做。

### 1.2 火把（47）：`absoluteSpriteName`

JS 的列（`EffectTable.js` 第 2020～2034 行）：`type: '3D'`、`absoluteSpriteName: 'data/sprite/이팩트/torch_01'`、`playSprite`、`duration: 600`、`posz: 0.8`、`posx: 0.1`、`size: 100`、`angle: 270`、`rotateToTarget`、`repeat`。`ThreeDEffect.js` 第 526～531 行先用 `absoluteSpriteName`（完整路徑加 `.spr`／`.act`），沒有才用 `spriteName`（`data/sprite/이팩트/` 底下）。

| 位置 | 改動 |
|---|---|
| `tools/datagen/build_appearance.py` | 3D 列只要有 `file`、`spriteName` 或 `absoluteSpriteName` 就保留。重新產生 `build/appearance_db.json` 後比對：`effects` 從 1816 個變 1821 個，其他表沒變。新增或改變的效果有 8 個：47（火把）、117、216、217、378、383、451、`ef_arrow_projectile`，後 7 個是原本被跳過的 `absoluteSpriteName` 列（水球、吸取類粒子、靈魂之擊的粒子、弓箭的箭）。 |
| `ro_core/include/ro/appearance.hpp`、`ro_core/src/appearance.cpp` | `EffectRow` 新增 `sprite_absolute`。3D 列有 `absoluteSpriteName` 時，`file` 是完整路徑，`sprite_3d`、`sprite_absolute` 都設為 true；比 `spriteName` 優先。 |
| `ro_core/tests/appearance_test.cpp` | 新增 3D 精靈列的讀取測試（`absoluteSpriteName` 優先、`spriteName` 不設 `sprite_absolute`）。 |
| `ro_client/src/app/main.cpp` | 效果路徑：`sprite_absolute` 時直接用 `file`。 |
| `ro_client/src/app/main.cpp` `effect_frame` | **修正既有問題**：效果精靈的影格合成時，原本每個圖層都放在 (0, 0)，沒有用 ACT 的圖層位置。`torch_01.act` 兩個圖層的位置是 (-11, -56) 和 (-7, -73)，不修正的話火焰會畫在火把下方。JS 的 `ThreeDEffect.js`（第 866 行 `renderer.offset[0] = layer.pos[0] + ctE[0]`）有用這個位置，所以改成 `{0, layer, layer.position.x, layer.position.y}`。這會影響所有 SPR 列與 3D 精靈列；抽查 165 號效果（SPR，腳下紅光），仍在腳下正中。 |

火把列其他欄位都由既有的 3D 繪製處理：`rotateToTarget` 在起訖點相同時 `atan2(0, 0) = 0`，角度變成 270 + 90 = 360，等於正立（`ThreeDEffect.js` 第 409～413 行）；`playSprite` 依 ACT 間隔換影格；地圖效果是 `persistent`，會循環播。

還沒處理的：新加進來的 117、216、217、378、383、451 帶 `soulStrikePattern`／`drainPattern`（`ThreeDEffect.js` 會另外建立殘影實體），本專案的 3D 繪製沒有這部分；這幾列需要另一端的單位（`fromSrc`／`toSrc`），只能線上觸發。216、217、451 已實測（見 live-verify.md §7）。

### 1.3 實測（離線）

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map comodo --cell 140,104 \
  --trace --screenshot torch.bmp --screenshot-frame 200
```

- trace：`map effects: 43`、`map effects: 5 in sight, 0 out of sight`，5 次 `effect 47: data/sprite/이팩트/torch_01 x1`，沒有 not found。
- `torch_compare.png`（左：`--no-map-effects`，右：預設）：左邊只有火把的模型（杆子和碗），右邊碗上有火焰往上燒，下方另一支火把也有火。修正圖層位置之前，火焰是掛在碗的下方（那張截圖已被覆蓋，沒有保留）。
- 第 200、203、207 格的火焰形狀不同（`playSprite` 有在換影格）。

## 2. 殘影 blur 類型 3／4／5 與 ASSUMPTIO 光暈

### 2.1 對照的 JS

`upstream/roBrowserLegacy/src/Renderer/Entity/EntityRender.js`：

- `renderElement`（第 831～854 行）：`enableHalo = getOpt3(ASSUMPTIO) || _enableHalo`；`enableTrail` 在 ENERGYCOAT、BUNSIN、HALLUCINATIONWALK、QUICKEN、OVERTHRUST、EXPLOSIONSPIRITS、BERSERK 任一成立時開啟（另有 `_fastMoveTrail`、`_enableTrail`）；`blurType = BUNSIN ? 5 : HALLUCINATIONWALK ? 3 : _blurType || 1`。
- `renderSecondBody`（第 594～740 行）：

| blur 類型 | 擷取時機 | 間隔 | 最多幾張 | 存在時間 | alpha | 顏色 |
|---|---|---|---|---|---|---|
| 1（EF_MAKEBLUR） | 走路 | 80 ms | 5 | 400 ms | 0.4 × (1 − age / 400) | 身體顏色 |
| 3（EF_MAKEBLUR3） | 走路 | 560 ms | 5 | 800 ms | 上式 × 2 | 白色 |
| 4 | 只擷取一次（沒有快照時） | — | 1 | 不過期 | 0.4 × (1 − age / 800)，不跳過 | 白色 |
| 5（EF_MAKEBLUR5） | 攻擊（ATTACK、ATTACK1～3、SKILL） | 560 ms | 5 | 400 ms | 0.4 × (1 − age / 400) | 白色 |

`isFastMoving` 時間隔改為 30 ms、`performanceMode` 時張數減半，這兩項本專案沒有對應狀態，沒做。roBrowserLegacy 裡沒有任何地方把 `_blurType` 設成 4（全專案只有 `EffectTable.js` 第 4189 行設成 1），所以類型 4 只能用測試選項觸發。

`upstream/roBrowserLegacy/src/Renderer/Entity/EntityState.js` 第 60～95 行 `_stateToVirtue` 是狀態（EFST）對應 OPT3 位元的表。本專案用伺服器送的狀態（`unit_statuses`，`0x0196`、`0x0984` 等狀態封包）判斷，EFST 編號對照 rathena `src/map/status.hpp` 的 `efst_type`（用腳本列舉算出，跟 `upstream/roBrowserLegacy/src/DB/Status/StatusConst.js` 一致）：

| OPT3 | EFST |
|---|---|
| ASSUMPTIO（光暈） | 110 ASSUMPTIO、473 ASSUMPTIO2 |
| QUICKEN | 2 TWOHANDQUICKEN、68 SPEARQUICKEN、105 LKCONCENTRATION、161 ONEHANDQUICKEN |
| OVERTHRUST | 25 OVERTHRUST、188 OVERTHRUSTMAX、154 SWOO |
| ENERGYCOAT／EXPLOSIONSPIRITS／BERSERK | 31／86／107 |
| BUNSIN（類型 5） | 207 NJ_BUNSINJYUTSU |
| HALLUCINATIONWALK（類型 3） | 334 HALLUCINATIONWALK |

推論：伺服器在單位出現時送的 OPT3（`virtue`）本專案沒有解碼，只靠狀態封包；rathena 對看得到的狀態會在單位進入視野時補送，所以結果應該一樣，沒有逐一確認。

### 2.2 改了什麼

| 位置 | 內容 |
|---|---|
| `ro_client/src/world/second_body.cpp`／`.hpp`（新檔） | `from_statuses`（狀態 → 光暈、殘影、blur 類型）、`rule`、`capture`、`alpha`（上表的規則）。 |
| `ro_client/src/effects/body_effects.cpp`／`.hpp` | `Sprite` 加 `attacking`、`statuses`、`blur_test`。`draw_before`：光暈在 `_enableHalo` 或 ASSUMPTIO 時畫；殘影在 EF_MAKEBLUR 的期限內或狀態開啟時畫，依 blur 類型擷取、淡出，類型 3／4／5 用白色。 |
| `ro_client/src/app/main.cpp` `draw_doll` | 傳入單位的狀態與「正在攻擊」（本專案只播玩家動作 5、其他單位動作 2，見 `Character::OneShot`）。 |

### 2.3 新增的選項

| 選項 | 說明 |
|---|---|
| `--blur-test 1\|3\|4\|5` | 主角強制開殘影，用這個 blur 類型（離線也可以；離線時主角用替代的單位 ID）。 |
| `--status-test EFST[,EFST...]` | 主角當成身上有這些狀態（取代伺服器送的狀態），例如 `--status-test 110` 看 ASSUMPTIO 光暈。 |

### 2.4 實測（離線）

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 150,180 --walk-to 165,180 \
  --no-map-effects --blur-test 3 --distance 250 --screenshot blur3.bmp --screenshot-frame 100
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 150,180 \
  --no-map-effects --status-test 110 --distance 150 --screenshot halo.bmp --screenshot-frame 60
```

- `blur.png`（由上而下 1、3、4）：類型 1 是緊跟在後、身體顏色的 3 個淡影；類型 3 是落後約 2 格、較亮的白色單一殘影；類型 4 是起點附近的一張白色殘影。
- `halo.png`（左：沒有狀態，右：`--status-test 110`）：右邊角色外圍多一圈放大 1.15 倍的白色輪廓。
- 類型 5 要「正在攻擊」才擷取。離線主角不會攻擊，`--status-test` 也只套在主角，這次**沒有截圖確認**，只有程式邏輯。

## 3. RSM 效果的關鍵影格時間（使用者決定）

2026-12-05 使用者決定：舊格式 RSM 的關鍵影格當毫秒（跟地圖模型一樣），不用 `RsmEffect.js` 的每秒 30 影格。

- `ro_client/src/effects/rsm_effects.cpp`：影格改成 `ro::rsm_time_from_ms(rsm, age_ms)`（`ro_core/src/rsm_pose.cpp`：RSM2 依 `frames_per_second` 換算，舊版直接用毫秒），`sample_rsm(..., true)` 依動畫長度循環。註解保留 JS 的讀法。沒有相關的單元測試要改（`ro_core` 的 `rsm_pose_test` 測的是 `rsm_time_from_ms` 本身）。
- [rsm-effects.md](rsm-effects.md) §1.3 表格、§1.4、§6、§7 已改寫，保留 JS 讀法的說明並加註使用者的決定。

實測（離線）：

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 156,191 --no-map-effects \
  --effect-test ef_trap_01 --effect-cell 157,190 --distance 70 --effect-shot-ms 1500 --screenshot trap_1500.bmp
```

`trap_frames.png`（100、700、1200、1500、3000 毫秒）：100 和 700 毫秒鋸齒在上方（張開），1200 毫秒正在合，1500 和 3000 毫秒鋸齒在下方（合上），兩張相同。跟 `트랩01.rsm` 影格 800～1440 毫秒的動作相符，約 1.5 秒時已經合上。

## 4. QuadHorn 的 `fadeOut`／`animationOut` 與 AREA_SPAWN 的 `scaleRange`

### 4.1 QuadHorn

對照 `upstream/roBrowserLegacy/src/Renderer/Effects/QuadHorn.js` `render`（第 131～208 行）與 `EffectManager.js` 第 779～782 行（`endTick = startTick + duration`，沒有 duration 時是 -1，表示不結束）：

- 升起動畫 1～4：到上限的那一刻 `_endAnimation` 變成 true；動畫 0 一開始就是 true；其他數字永遠不會結束。
- `fadeOut`：`alpha = baseAlpha × clamp((endTick − tick) / fadeOut, 0, 1)`。
- 過了 `endTick`：`animationOut` 且升起動畫已結束時，整根往地下沉，`offsetZ = −(deltaEnd / animationSpeed) × height`（取代原本的 offsetZ），沉到 `< −(height + offsetZ)` 才移除；否則立刻移除。

`ro_client/src/world/quad_horn.cpp`／`.hpp`（新檔）的 `quad_horn::pose` 照上面計算高度、offsetZ、alpha 與是否結束；main.cpp 的 `effect.row->quad_horn` 分支改呼叫它，原本的升起動畫 switch 移進這個函式。地面技能單位的效果（`loops()`）沒有結束時間，跟 JS 的 endTick -1 一樣。

有這兩個欄位的列：`animationOut` 是 79（Earth Spike，5 列，duration 5000）、132（3 列）、732（1 列）；`fadeOut: 170` 是 TRAIL 123 與 `ef_jackfrost` 的 spawn 子列（duration 670）。

實測（離線）：

- `earthspike.png`（`--effect-test 79 --effect-cell 158,191 --effect-shot-ms` 4950／5040／5070／5100）：5000 毫秒前尖刺完整，之後一張比一張低，5100 毫秒只剩小半截。
- `jackfrost.png`（`--effect-test ef_jackfrost --effect-shot-ms` 300／560／640）：640 毫秒時冰錐明顯變淡（剩 30 毫秒，alpha 約 0.18）。

### 4.2 AREA_SPAWN 的 `scaleRange`

對照 `upstream/roBrowserLegacy/src/Renderer/Effects/AreaSpawner.js` `spawnScale`（第 70～79 行，[min, max] 之間以 0.01 為單位均勻抽）與 `StrEffect.js`：`layout` 的 `k = this.scale || 1` 乘在圖層離錨點的位移上（第 441～474 行，EZ2 的 `xOffset`／`yOffset` 位移不乘），`renderAnimation` 的 `cornerScale` 乘在四個角上（第 494 行）。

| 位置 | 內容 |
|---|---|
| `ro_client/src/effects/prim_effects.cpp`／`.hpp` | `State` 加 `scale_range`，`Spawn` 加 `scale`；`area_spawns` 每個落點照 `spawnScale` 抽一個大小。 |
| `ro_client/src/app/main.cpp` | `EffectEvent`、`PlayingEffect` 加 `scale`（預設 1），AREA_SPAWN 的落點事件帶入；STR 繪製把 `scale` 乘在角與圖層位移上。`--trace` 在 scale 不是 1 時多印 `scale N`。 |

表裡只有 `ef_nw_mission_bombard_field` 有 `scaleRange`（[0.5, 1]）。實測 `--effect-test ef_nw_mission_bombard_field --trace`：19 個 `ef_nw_mission_bombard_drop`，scale 分別是 0.73、0.61、0.91、0.78、0.57、0.87、0.89……，都在 0.5～1 之間、兩位小數。

## 5. 陷阱技能的實際施放（線上）

### 5.1 過程

只用 tester3（Tester3，char_id 150002）。測前把整列 `char`、`skill`、`inventory`、`hotkey`、`sc_data` 存下來。

1. 第一次：GM 99 加 `@useskill 115 1 Tester3` 等。失敗（`滑動陷阱 failed (cause 0)`）。原因有兩個：
   - `@useskill` 對地面技能是放在角色自己的格子（`upstream/rathena/src/map/atcommand.cpp` 第 6550～6551 行），陷阱有 `UF_NOFOOTSET`，有角色站著的格子放不下（`upstream/rathena/src/map/skill.cpp` 第 491 行 `skill_check_unit_range2`）。
   - 商人的技能樹沒有陷阱，登入時 `pc_calc_skilltree` 會把直接寫進 `skill` 表的陷阱技能拿掉。
2. 新增測試選項 `--skill-ground-test ID:DX,DY[|...]`：進地圖 3 秒後，每 3 秒用 `0x0366`（CZ_USE_SKILL_TOGROUND，PACKETVER 20260219 實際號碼，查過之前編出來的 packetdb 表）對主角格子加位移的地方放一個地面技能。
3. 暫時把 class 改成 11（Hunter），寫入 115、116、117 各 1 級。第一次登入時 rathena 把轉職等級變數 `jobchange_level` 記成 50（`upstream/rathena/src/map/pc.cpp` 第 2915～2929 行），因為技能點不夠，技能樹被當成 Archer，陷阱又被拿掉，商人技能 36、39、41 也被刪掉。把 `char_reg_num` 的 `jobchange_level` 暫時改成 1、重新寫入陷阱技能後成功。
4. 測完全部還原（§5.3）。

### 5.2 結果

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user tester3 --password tester --char Tester3 \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js --distance 150 --trace \
  --skill-ground-test "115:2,0|116:0,-2|117:-2,0" --screenshot trap_online.bmp --screenshot-frame 12000
```

trace 摘要（prt_fild01，主角在 190,205）：

```
skill ground test 115 at 192,205
[map] -> 0x0366 (10)
[map] <- 0x09ca (23)
skill unit 1986 type 144 at (192, 205)
effect ef_trap_02: RSM data/model/외부소품/트랩02.rsm
skill ground test 116 at 190,203
skill unit 1987 type 147 at (190, 203)
effect ef_trap_03: RSM data/model/외부소품/트랩03.rsm
skill ground test 117 at 188,205
skill unit 1988 type 145 at (188, 205)
effect ef_trap_01: RSM data/model/외부소품/트랩01.rsm
effect ef_ht_landmine: data/texture/effect/landmine.str
[map] <- 0x0120 (6)
skill unit 1987 gone
```

- 伺服器的技能物件 `0x09ca` 有觸發 `ef_trap_*` 的 RSM 模型：Skid Trap（單位 144）→ `트랩02`，Land Mine（147）→ `트랩03`，Ankle Snare（145）→ `트랩01`。
- 一隻 Lunatic 踩到地雷，播了 `ef_ht_landmine`，伺服器送 `0x0120` 後地雷的模型跟著消失。
- `trap_online.png`：主角左邊是已經合上的捕獸夾（`트랩01`，毫秒讀法下早就合上），右邊是畫著箭頭的木板（`트랩02`），腳下是地雷爆炸的特效。

### 5.3 還原與確認

測完（角色離線後）執行：`char` 的 class、max_hp、hp、max_sp、sp、last_map／last_x／last_y、last_login 改回測前的值；`skill` 刪光後寫回 1/9、36/5、39/10、41/1；`inventory` 刪掉 1065；`char_reg_num` 刪掉 `jobchange_level`；`login.group_id` 改回 0。

確認結果：`char` 整列 `\G` 輸出跟測前的檔案 `diff` 完全相同；`skill` 是 1/9、36/5、39/10、41/1；`inventory` 是 909×5、501×3；`sc_data` 只有 type 518；`hotkey` 0 筆；`char_reg_num`、`skillcooldown` 沒有資料；`group_id` 0。`login` 表的登入次數、最後 IP 等登入紀錄欄位沒有改回。

## 6. 新增的選項總表

| 選項 | 說明 |
|---|---|
| `--blur-test 1\|3\|4\|5` | §2.3 |
| `--status-test EFST[,EFST...]` | §2.3 |
| `--skill-ground-test ID:DX,DY[\|ID:DX,DY...]` | §5.1，線上用；技能要角色學得到才會成功 |

## 7. 建置與測試

`cmake --build ... --config Release` 沒有 error；`ctest` 12/12 通過（含新增的 3D 精靈列讀取測試）。

## 8. 還沒做的部分

- 45（螢火蟲）與 §1.1 表中 47 種 ID：roBrowserLegacy 也沒有畫，沒有可照做的依據。
- 新加進來的 `absoluteSpriteName` 列（117、216、217、378、383、451、`ef_arrow_projectile`）的 `soulStrikePattern`／`drainPattern`，以及這幾列的線上實測。
- 殘影類型 5 沒有截圖確認；`isFastMoving`（30 ms 間隔）與 `performanceMode` 沒做；OPT3 只看狀態封包，沒有解碼單位出現時的 `virtue`。
- `effect_frame` 改用圖層位置會影響所有 SPR 列，只抽查了 165 號效果。

## 9. 查過的資料來源

這次的問題都在本機的程式碼裡找到答案，沒有用到網路搜尋：

- roBrowserLegacy：`src/DB/Effects/EffectTable.js`、`EffectConst.js`、`Ez2EffectMerge.js`，`src/Renderer/EffectManager.js`，`src/Renderer/Effects/ThreeDEffect.js`、`QuadHorn.js`、`AreaSpawner.js`、`StrEffect.js`、`RsmEffect.js`，`src/Renderer/Entity/EntityRender.js`、`EntityState.js`、`EntityAction.js`，`src/Renderer/Map/Effects.js`，`src/Loaders/World.js`，`src/DB/Status/StatusConst.js`。
- rathena：`src/map/status.hpp`（`efst_type`）、`src/map/atcommand.cpp`（`@useskill`）、`src/map/skill.cpp`（`UF_NOFOOTSET`、`skill_unconditional`）、`src/map/pc.cpp`（`jobchange_level`）、`db/re/skill_db.yml`、`db/re/skill_tree.yml`、`conf/groups.yml`。
- GRF：`data/sprite/이팩트/torch_01.act`／`.spr`（圖層位置與影格大小）、`data/comodo.rsw`／`.gnd`（火把位置）。
