# 324 程式繪製的技能效果（fx-proc）

分支：`feature/ro-client-fx-proc`（2026-12-07）

## 1. 要解決的問題

技能表指到 209 個效果 ID，`appearance_db.json` 卻沒有它們的繪製列（`EffectTable.js` 沒定義），所以施放時畫面上什麼都沒有。使用者回報的 Arch Bishop 技能（Renovatio 等）就是這種情況。

這 209 個 ID 大多在 rustnarok-client（MIT 或 Apache-2.0）裡有畫法，分成兩種：

- 有資料可用：`upstream/rustnarok-client/src/fx/effects.txt` 的 `str`／`spr`／`wav` 列，以及同資料夾 `world_str.txt` 的具名 STR 檔。
- 寫在程式裡：`upstream/rustnarok-client/src/fx/effects.rs` 的 `show()` 加上 `src/fx/prims/*.rs`、`src/actor.rs`。

能用資料就用資料，資料沒有的才移植程式。roBrowserLegacy 與 open-midgard 是 GPL-3.0，這次只讀不抄。

## 2. 資料匯入（46 個 ID）

`tools/datagen/build_appearance.py` 的 `--skill-effect-extra` 多讀兩份檔案（`read_extra_effect_rows`、`add_extra_effect_rows`）：

- `effects.txt` 的 `str`、`spr`（`delayFrame`、`yOffset`、`xOffset`、`scale`、`repeat`、`head`、幀數乘 16 ms 當 `duration`、`delay` 當 `delayStart`）與 `wav` 列。
- `world_str.txt` 的具名 STR：`attachedEntity` 設為 true，`texturePath` 用 STR 所在資料夾，檔名有 `%d` 的給 `rand` [1,3]；`w<tick>:<file>` 轉成 `delayStart = tick × 16` 的 WAV 列。

只補「目前沒有 STR／SPR 列」的效果；WAV 只補完全沒有列的效果，避免已經有聲音的效果重複播放。2026-12-07 重建後多了 1324 個效果鍵，和 `<worktree>/build/appearance_db.json` 比對，原有效果中只有 450 多了一列 WAV（原本是空的）。

因此畫得出來的 46 個 ID：1904、1053、1394–1397、1424、1254、1255、2382、1273、1269、1063、1008、1123、1141、1142、2186、2252、2239、2257、961、962、2340、2339、2320、2321、2331、2332、2334、947–958、2024、2103、2108、2013。

重建指令照 [103-tools-usage.md](../../1-guide/103-tools-usage.md) §5，加上 `--skill-effect-extra upstream/rustnarok-client/src/fx/effects.txt`。

## 3. 程式繪製（18 個 ID）

新檔案：

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/effects/body_glow.hpp/.cpp` | 身體發光的共用部分：旗標、`look()`（移植 `src/actor.rs` `glow_copies`，約第 2528 行）、`copies_alpha`、`blue_alpha`、`breath`（`src/draw.rs` 第 913 行）、`mix`（`effects.rs` `mix_tints`）、畫分身的 `BodyGlowDraw` |
| `ro_client/src/effects/fx_procedural.hpp/.cpp` | `ProceduralFx`：純邏輯，以 16 ms 為一拍推進，輸出網格、面向鏡頭的方塊與身體效果 |
| `ro_client/src/render/render_effects_procedural.cpp` | 接到 `ClientApp`：開始、繪製、身體上色、加亮身體與分身 |
| `ro_client/tests/fx_procedural_test.cpp` | `ro_fx_procedural_test`，數值取自 rustnarok 各檔自己的測試 |

`render_effects.cpp` 與 `render_world.cpp` 只加了幾行掛勾（標 `fx-proc`）：效果迴圈在 `if (!rows) continue;` 前呼叫 `start_procedural_effect`，`track_effects.draw` 後呼叫 `draw_procedural_effects`；`--effect-test` 與 `--effect-sweep` 等待 `procedural_fx.idle()`，sweep 清場時呼叫 `procedural_fx.clear()`；`draw_doll` 依效果幫身體上色、加亮並畫分身。離線時主角用 `procedural_hero`（0xfffffffe）當單位鍵。

| ID | rustnarok 名稱 | 畫法 | 出處 |
| --- | --- | --- | --- |
| 424 | SOUL_BODY | 玩家兩個藍色分身（放大 1%、2%），alpha 為 min(e, 200) | `prims/body.rs`、`actor.rs` |
| 427 | 魔物 stack | 魔物外圍 10 層白色外框 | `prims/body.rs`、`actor.rs` |
| 417 | 白光 | 白色加亮分身，`flash_alpha` | `prims/body.rs` |
| 625／626 | 藍／紅閃爍 | 每 4 拍閃一次，到第 56 拍 | `prims/body.rs` |
| 488 | Comfort | 8 個藍色錐（`ring_blue`）加 soul 外框 | `prims/soul.rs` |
| 503 | SOUL_LINK_FX | 白光小點繞行，SOUL／LINK 字母方塊 | `prims/soul.rs` |
| 538／768 | 綠／紫 Outlined | 前 30 拍偶數拍加亮上色，之後顏色每拍回 8 | `prims/guard.rs` |
| 505 | Memorize | 閃爍 | `prims/guard.rs` |
| 521 | Double Cast | 閃爍 | `prims/guard.rs` |
| 500 | CHEMICAL_BODY | 31 拍閃爍後藍色漸退 | `prims/ground.rs` |
| 425 | 四方分身 | 第 30–99 拍四個分身往四邊滑開 | `prims/brawl.rs` |
| 886 | CHI_BURST | 新月形光帶、藍色閃光，前 30 拍分身滑開 | `prims/walls.rs`、`guard.rs`、`brawl.rs` |
| 936–938 | 火／風／地 爆發 | 光帶換成紅／黃／褐色環貼圖，閃光 FF0000／FFFF00／502800 | `prims/walls.rs`、`effects.rs` 第 4526 行 |
| 719 | Renovatio | 4 根 `cloud11` 五角柱斜向 (-70, 300, -70)，加亮 | `prims/shafts.rs` |
| 450 | Grand Darkness | 黑色弧與十字橫條 | `prims/walls.rs` `grand_darkness`（第 683 行） |

### Arch Bishop

- 2041 → 42、2042 → 37、2045 → 112、2047 → 66：本來就有 STR 列，sweep 截圖有畫出來。
- 2050 → 719：原本只有 WAV 列，現在由程式畫光柱。
- 施法時的光環 830（CastCone）屬於 FUNC 類，由另一個分支處理；2046 的 725 在 rustnarok 是借用 Detecting 的環；2052 的 1557／1558 在 rustnarok 也是空的。

## 4. 驗證

- `ctest -C Release`：44 項全過（含新的 `ro_fx_procedural_test`）。
- `--list-modules --check`、`--list-handlers --check`：都 OK，預期檔不用改。
- 截圖（離線，工作目錄 `<repo>`）：
  - `assets/skill-test/fx-proc/batch1/`：程式繪製的 19 個 ID，`sweep.tsv` 記每個時間點變動的像素數。
  - `assets/skill-test/fx-proc/ab/`：Arch Bishop 用到的 42、37、112、66、719，以及資料匯入的 1904、1053、947、2024、1254。
- 看過的截圖：886 角色變藍、地上有藍光；488 角色周圍藍白光；503 字母方塊在角色左上方；719 一道斜向白色光柱；1904 地面一圈淡色 STR。都沒有和官方 client 或 rustnarok 實機畫面並排比對。
- 450 在淺色石板上看起來是淡灰色十字。查過原因：`ring_black.tga` 其實是由白到透明的漸層（64×64，底部 255/255，往上 alpha 漸減）。rustnarok `prims/walls.rs` 的 `Cross::walls`（第 501 行）把弧形用 `DARK_ARC_RGB`（50/255 灰）正常混色，十字的牆面用白色正常混色，地板兩層用加亮。本專案的移植和它一致，所以淡灰色就是 rustnarok 的畫法，不改。
- 719 在普隆德拉截圖上只看得到水池上方那一段光柱。光柱底部確實在角色腳下：`shafts.rs` 的底圈就是 `at`（施放點的腳），頂圈在 (-70, 300, -70)。下半段是因為 `cloud11` 加亮混色疊在淺色石板上，看不出差別。換到暗色地圖 `gef_dun00` 拍（`assets/skill-test/fx-proc/b2/719_gef_dun00.png`），光柱從角色腳邊斜向左上，很清楚。錨點不用改。

## 5. 第二批（2026-12-07）

### 架構

- `ro_client/src/effects/fx_proc_types.hpp`：共用的形狀（`Mesh`、可自訂四角的 `Square`、`SpriteDraw`）和 `fx_proc::Prim` 介面。`Start` 多了單位面向（`actor.rs` `rot_of`：0 朝南、往西轉，每方向 45 度）和目標位置（效果事件的 `other` 單位）。
- `ro_client/src/effects/fx_prims/group_a..d.cpp`：按 rustnarok 的 prims 檔分四組移植，`fx_prims/all.cpp` 統一登記。每組各有一支測試 `ro_fx_prims_group_X_test`，數值取自 rustnarok 自己的 `#[test]`。
- `render_effects_procedural.cpp` 新增 `draw_procedural_sprites`，用 SPR 效果列同一套 `effect_sprite`／`effect_frame` 畫各組要的精靈圖格。
- `body_glow`：分身可以旋轉、上移、壓扁。新增 446 LAND_BODY（玩家從空中轉著落下並淡入，`src/draw.rs` 第 1010–1020 行、`prims/body.rs` `drop_lift`／`drop_alpha`／`drop_spin`）與 413 PRESSED_BODY（Down Kick 從第 17 拍起壓扁，`body.rs` `reshape`、`squash_scale`）。壓扁時 rustnarok 每格用 `rand(6)` 抖動，這裡改用拍數雜湊代替。
- 503 Soul Link 開始時會一起開始 506 靈魂光點（`soul.rs` 第 248 行、`effects.rs` 第 6031 行）。

### 新增的效果 ID

| 組 | rustnarok 來源 | 效果 ID |
| --- | --- | --- |
| A | `prims/brawl.rs`、`kicks.rs` | 330、429、431、439、442／443、435、460、461、548、623、894 |
| B | `prims/guard.rs`、`circle.rs`、`radar.rs`、`mechanic.rs`、`first.rs` | 495、725、755、770、777／779、781、782、786、788／789／940、794、820、1032、1600 |
| C | `prims/souls.rs`、`sphere.rs`、`petals.rs`、`songs.rs`、`transcend.rs`、`sniper.rs`、`spears.rs`、`linker.rs`、`knight.rs` | 385、395、408、411、506、599、602、819、848／864、863、892、931、1082、1206–1208、1210 |
| D | `prims/cells.rs`、`ground.rs`、`walls.rs`、`spray.rs`、`wheels.rs`、`balls.rs`、`boomerang.rs`、`stone.rs`、`elemental.rs`、`monk.rs` | 172–179、223、494、497、518、624、723、751、773、806、901、916–918、921、923、935、941、944、1399、2338 |
| 身體 | `prims/body.rs`、`src/draw.rs` | 413、446 |

各段程式都註明 rustnarok 的檔名與行號。

### 只做了一部分的地方

第三批（§7）補上了大部分，剩下的是：

- 需要目標的效果（624、751、806、935、494、723）沒有目標就不畫，和 rustnarok 相同（`game.rs` `aimed`，第 2275 行）。439／623 沒有目標時改用面向。
- 1207／1208 還沒有 `kaute_sparks`（`fx/prims.rs` 第 605 行，共用的鬼火粒子系統 Ghost，第 105–135、455–530、792 行）。
- 1106 隕石落地時的鏡頭震動（`world_fx/summoner.rs` `IMPACT`，第 233 行）沒做。
- 901／941 光暈的顏色：rustnarok 寫的是「圖層的紅色，綠藍各 55」，這裡固定用 (255, 55, 55)，是推論。

### 驗證

- `ctest -C Release`：48 項全過（含四組測試）。`--list-modules --check`、`--list-handlers --check` 都 OK。
- 截圖：`assets/skill-test/fx-proc/b2/sweep/`（49 個 ID，`sweep.tsv` 記變動像素數）、`b2/body/`（446、413）、`b2/719_*.png`。
- 看過的截圖：1032 角色周圍橘紅色圓頂；901 角色四周一圈火焰爆炸；446 角色在水池上方半透明、轉著；413 角色被壓扁。442、548、602 的變動像素很少（幾百），分別是足跡、紅色分身、只有變色，沒有逐一確認。都沒有和官方 client 或 rustnarok 實機並排比對。
- 補記（第三批發現）：從 fx-func 合併之後，離線的 `--effect-test`、`--effect-sweep` 其實一個程式繪製效果都沒啟動。離線主角的單位 ID 是 `0xfffffffe`，`start_procedural_effect` 在沒連線時直接 return。上面這批截圖的像素數因此偏低，§7 已修正。

## 6. 還沒做的

§5 原本列 75 個 ID；`build/scratch/missing.py` 重新對照外觀表後算出約 61 個 rustnarok 沒畫的 ID（原本寫 62 個）。第三批畫掉一部分之後，剩下的依原因分組如下。

### rustnarok 有做法，這一批沒移植

| ID | 用到的技能（外觀表） | rustnarok 出處 | 沒做的原因 |
| --- | --- | --- | --- |
| 1207、1208 | — | `fx/prims.rs` `kaute_sparks`（第 605 行） | 要先移植整套 Ghost 粒子系統 |
| 180、184 | 190、2600、2602 | `game.rs` 第 2349 行（EF_HIT1 的 ring_blue 圓柱加 particle1） | 寫在打擊效果的程式裡，不是 prims |
| 299、541（另有 539、914、980、981、983、989） | 231、446 等 | `fx/prims/throw.rs` | 整套丟擲物品系統，約 300 行，留到下一批 |
| 1030 | 715 | `world_fx/sniper.rs` 第 270 行 | 時間不夠 |
| 801 | 720 | `game.rs` 第 1941 行、`effects.rs` 第 5630 行（10 列深藍冰刺） | 時間不夠 |
| 1052 | 722 | `fx/prims.rs` 第 569 行 | 時間不夠 |
| 943 | 8434 | `fx/prims/waves.rs` 第 241 行 | 時間不夠 |
| 1081 | 5010 | `actor.rs` 第 2882 行（黃色身體和殘影） | 要動角色繪製，和 motion 分支衝突 |
| 419 | 狀態 153 | `actor.rs` 第 2494、2544 行 `GLOW_REFLECT` | open-midgard 只設旗標、沒畫，兩邊說法不同 |
| 310、942、778、676 | — | `fx/prims/first.rs`（第 58、364、777、608、65、648、30、75 行） | 時間不夠 |
| 620 | — | `fx/prims/sage.rs` 第 28–30、355 行 | 時間不夠 |
| 1000、984、991、1002 | — | `world_fx/ninja.rs` | 時間不夠 |
| 865、867、871、873、875 | — | `effects.rs` 第 2051–2077 行（freeze_a 小團） | 時間不夠 |
| 1197–1199 | — | `world_fx/star.rs` | 時間不夠（1202、1203 已在 2026-12-12 補上，見 935-client-fixes-2026-12-12.md（未公開） P） |
| 1232 | SJ_BOOKOFCREATINGSTAR | `world_fx/star.rs` `SPIRITS` | 2026-12-12 加上（935-client-fixes-2026-12-12.md（未公開） P） |

### 只有 open-midgard 有做法

open-midgard 是 GPL-3.0，只能看行為、自己寫程式。這一批沒做：196（curse.bmp 旋轉）、224（cloud11 四條帶子）、401（lens 光條）、432／433（elec1 帶子）、487（ring_black 詠唱圈）、498／499（rustnarok 改播 574／575）、514（ring_blue 帶子）、546（rustnarok 改播 542）、601（Sight.spr 繞圈）、617（變色加殘影）。出處見 `open-midgard` 的 `RagEffect.cpp`。198 在 open-midgard 是明確的「什麼都不畫」，不用做。

### 找不到任何參考

739–742（陷阱）、753（rustnarok 改播 1557–1560）、787、915、919。korangar 沒有技能效果的程式；roBrowserLegacy 這些 ID 只有空殼。照規定不自己發明。

## 7. 第三批（2026-12-07，fx-rest 分支）

### 繪製器新功能

| 功能 | 做法 | 用到的效果 |
| --- | --- | --- |
| 狀態解除事件 | `on_zc_msg_state_change` 把開／關記進 `Online::status_changes`；開的時候依 `effects.txt` 的 `status` 列啟動效果（`fx_proc::status_effects`），關的時候呼叫各組的 `forget_status` | 755、788、789、940、744、443、396 |
| 畫在最上層 | `Mesh`、`Square`、`SpriteDraw` 加 `on_top`，第二輪繪製關掉深度測試（`effects.rs` `top_meshes`，第 6518 行） | 439／623、894、892、944、723、820 |
| 精靈圖選項 | `SpriteDraw` 加 `angle`（旋轉）、`grow`（放大幾 px 的副本）、`plain`（不用 ACT 圖層顏色）、`mirrored` | 901／941／923 光暈、923 顏色、751 火球旋轉、916–918 外框、921 |
| 逐頂點顏色 | `Mesh::colors`，`draw_effect_triangles` 新增有顏色陣列的版本 | 781 改成每個磁場一個網格 |
| 身體震動 | `Glow::shaking`，`body_glow::shake_edge`（`draw.rs` 第 949–983 行，玩家 5、其他 10） | 458、602 |
| 身體甩動 | `body_glow::swing`、`swing_spin`（`actor.rs` 第 2674 行） | 466 |
| 隱身 | `Glow::alpha`，50 起，狀態解除後每 tick 加 8（`brawl.rs` 第 667–717 行） | 744（狀態 360、379、1301、394） |
| 施放者轉身 | `Prim::turn`，每 tick 30°，48 tick（`brawl.rs` `caster_spin`，第 615 行） | 435 |
| 精靈圖的幀數 | `Start::frames` 回報精靈圖動作的幀數，讓播完就結束的卡片知道何時停 | 1231 等 |

另外修了上面提到的離線啟動錯誤：沒連線時，單位是離線主角就照樣啟動。

### 新畫的效果 ID

| ID | rustnarok 出處 | 內容 |
| --- | --- | --- |
| 458、466、744 | `prims/brawl.rs` | 身體震動、甩動、隱身 |
| 396 | `actor.rs` `status_body`（第 2492 行） | Marionette 的粉紅身體（加法混色、#FF59B6 外框），狀態 121、122、1142 期間 |
| 225、236、237、238 | `prims/sage.rs` `ribbons`（第 130 行） | 火山、洪水、暴風、大地守護落地時的四條旋轉帶子，110 tick |
| 1231、1233–1237、1242 | `world_fx/star.rs` `Spirit`（第 731 行） | 靈魂系精靈圖，每 4 tick 一幀，播完結束 |
| 990 | `world_fx/ninja.rs` `Flame`（第 489 行） | m_ef03 放大 1.5 倍，100 tick |
| 1106、1112 | `world_fx/summoner.rs` `Fall`（第 222 行） | 貓薄荷隕石，1106 透明度 100、1112 不透明 |
| 912 | `prims/cells.rs` `looks_of`（第 218 行） | 荊棘之牆的綠色樹 |
| 929 | `prims/cells.rs` `IMP_RING`（第 99 行） | Warmer 的兩圈小惡魔，9999 tick |
| 564、826 | `effects.rs` `bloom`（第 1769 行）、`aura_look`（第 1679 行） | 詠唱光環：564 ring_red #FF59B6 加法、60 tick；826 ring_black #323232、56 tick |

### 技能全測「成功但無效果」的修正

`assets/skill-test/full2/results.tsv` 裡 noeffect 的 60 列都查過原因：

- `tools/testing/skill_sweep.py` `classify`：詠唱中播出的、SkillEffect.js 有列的效果也算數（7 列，例如 CH_SOULCOLLECT、Kyrie）。
- `tools/testing/skill_sweep_list.py`：不再把 `groundEffectId` 當成預期效果。roBrowserLegacy 和本 client 都不播它（5 列）。
- `online_skills.cpp`：技能封包只在技能編號和詠唱中的技能相同時才結束詠唱條（`cast_cancel::ends_cast`）。roBrowserLegacy 只在 `ZC_DISPEL` 時清掉（`Entity.js` `onEntityCastCancel`）。
- `tools/datagen/build_appearance.py`：rustnarok `effects.txt` 的 `struck` 列改對到 `damageEffectIdOnCaster`／`damageEffectIdOnTarget`。rustnarok 在封包一到就播，每個傷害封包都播；原本對到的 `effectId` 要等 attackMT，而且跳過 splash 封包（例如 KO_BAKURETSU 990）。外觀表重新產生後有 75 個技能的鍵改了，其他內容相同。
- 不是 client 的問題：Boss 假人免疫、WL_STASIS／Ki Sul Rampage 擋住技能、單人測隊伍技能、和 roBrowserLegacy 一樣的 splash 封包差異。
- 還沒做：`skill_sweep.cpp` 的詠唱時間判斷（`Driver::observe`）、重複狀態行被吃掉、`self:+` 數字；影武者狀態 656 → 1004 殘影、Tuna Party 919 → 1097 繞圈；SU_SVG_SPIRIT 原因不明。這幾項都要重跑線上全測才能確認。

### 驗證

- `ctest -C Release`：49 項全過。`--list-modules --check`、`--list-handlers --check` 都 OK。
- 截圖：`assets/skill-test/fx-rest/step1/`（繪製器功能）、`step2/`（912、929、564、826）、`step3/`（396、225、236–238、1231–1242、990、1106、1112），各有 `sweep.tsv`。
- 看過的截圖：744 主角半透明；923 藍色爆炸加光暈；916 Ifrit 有外框；929 主角四周一圈火紅小惡魔；564 主角四周粉紅光環；826 灰黑光環；1106 地上淡淡的隕石；912 腳邊淡綠的樹（很淡）。都沒有和官方 client 或 rustnarok 實機並排比對。

## 8. 狀態特效（2026-12-07，status-fx 分支）

rustnarok-client 的 `src/fx/effects.txt` 有 203 列 `status <EFST> <效果>`，本 client 原本只用 roBrowserLegacy `StatusEffectTable.js` 的 20 個狀態，加上 `fx_proc::status_effects` 寫死的 18 列。這一批分兩條路補。

### 外觀表：`--status-effect-extra`

`tools/datagen/build_appearance.py` 新增 `--status-effect-extra`（用法見 [103-tools-usage.md](../../1-guide/103-tools-usage.md) §5）。roBrowserLegacy 沒列、效果在外觀表裡畫得出來的狀態，照 rustnarok 的列補進 `status_effects`，共 71 個。例如：

| 狀態（EFST） | 效果 | 技能 |
| --- | --- | --- |
| 646 | 394（roBrowserLegacy `EffectTable.js` 的鮭魚色地板，FUNC 列） | KO_MEIKYOUSISUI（3011） |
| 760 | 1136（`RL_anti_material/anti` STR，頭上粉紅記號） | RL_AM_BLAST（2569） |

外觀表的 loop 列如果也是 `fx_proc::status_effects` 會在程式裡啟動的效果（674 → 1012、676 → 1019、1230 → 2052），`render_effects_procedural.cpp` 的 `start_procedural_effect` 會跳過，同一個狀態只啟動一次。

### 程式畫的狀態效果（`ro_client/src/effects/fx_prims/group_f.cpp`）

| 狀態 → 效果 | 技能 | rustnarok 出處 | 內容 |
| --- | --- | --- | --- |
| 1040 → 1214、1038 → 1215、1043 → 1216、1039 → 1217 | SJ_SUNSTANCE（2591）、SJ_LUNARSTANCE（2575）、SJ_STARSTANCE（2578）、SJ_UNIVERSESTANCE（2583） | `src/fx/world_fx/star.rs` `Glyphs`（第 548–608 行） | 三張 6 × 6 符文卡繞著單位轉，半徑 8、高 10，每 tick 0.02 弧度，加法混色；1217 是日、月、星三種圖 |
| 659 → 1005 | OB_OBOROGENSOU（3027） | `src/fx/world_fx/ninja.rs` `Orbs`、`look`（第 131–245 行） | 十團 fog1.tga 霧，每團兩個方塊，半徑 4、高 8，每 tick 轉 0.25°，透明度每 tick 加 1 到 201 |
| 606、655、659 → 963 | OB_OBOROGENSOU 等 | `src/fx/prims/guard.rs` `grey`、`body_tint`（第 536、636 行） | 身體染成 #696969；狀態解除後每 tick 淡回 8，19 tick 後消失 |
| 657 → 1003 | OB_ZANGETSU（3026） | `src/actor.rs` `status_body`（第 2488 行） | 兩個 #0505FF、透明度 160 的加法副本（`GLOW_BLUE`） |
| 919 → 1097 | SU_TUNAPARTY（5039） | `src/fx/world_fx/summoner.rs` `Orbit::tuna`、`tuna_frame`（第 133、175 行） | su_tunaparty 鮪魚繞著單位游，半徑 10、高 10，每 tick 0.05 弧度，依角度和鏡頭選 8 方向的幀；狀態再送一次不重開 |

這些列加進 `fx_proc::status_effects`（`ro_client/src/effects/fx_procedural.cpp`），狀態開啟時啟動，解除時由 `Prim::forget_status` 收掉。

### 身體殘影（`ro_client/src/world/second_body.cpp`、`body_effects.cpp`）

| 狀態 | 技能 | rustnarok 出處 | 內容 |
| --- | --- | --- | --- |
| 656（效果 1004） | KG_KAGEMUSYA（3025） | `src/actor.rs` `SHADOW_TINT`、`SHADOW_BEHIND`、`shadow_alpha`、`leave_ghost`（第 2414–2417、2668、3000 行） | 每 tick 在背後 5 單位留一個 #C0C0C0 殘影，透明度 100 − 16 (t + 1) |
| 358（效果 166） | RA_WUGDASH（2242） | `src/actor.rs` `blur_colour`、`ghost_alpha`、`step_blur`（第 2694、2685、2969 行） | 每 10 tick 在腳下留一個 #E1E1FF 殘影，透明度 180 − 8 (t + 1)，站著也留 |

殘影在 `BodyEffects::draw_before` 用單位的狀態集合判斷，線上是 `Online::unit_statuses`，離線可用 `--status-test 656`。狼衝刺的 752 在 rustnarok 沒有任何畫法（`effects.txt` 沒有 str／spr 列，程式也沒用到），所以沒做；rustnarok 另外會把身體染成 [225, 225, 255]（`actor.rs` `body_tint`），這一批也沒做。

### 順手修正

`ro_client/src/effects/body_glow.cpp` `BodyGlowDraw::draw`：和身體同大小的副本（Zangetsu、Hovering 的藍色、Sky Net Blow 的紅色）和身體在同一個深度，預設的 `GL_LESS` 讓它們全被身體擋掉，畫面上看不到。改成繪製副本時用 `GL_LEQUAL`。

### 驗證

- 單元測試 `ro_client/tests/fx_prims_group_f_test.cpp`，數字取自 rustnarok 的 `#[test]`（`star.rs`、`ninja.rs`、`summoner.rs`、`guard.rs`、`actor.rs`）。`ctest -C Release` 52 項全過；`--list-modules --check`、`--list-handlers --check` 都 OK。
- 離線截圖（`--effect-sweep`、`--effect-test`、`--status-test`），自己看過：1217 主角旁三張日月星符文；1005 主角周圍一團白霧；1097 主角腳邊一條鮪魚；963 主角變暗灰；1003 主角整個偏藍紫；394 腳下鮭魚色地板；1136 頭上粉紅記號；656 主角背後一個灰色殘影。358 站著時殘影在腳下、被身體蓋住，要移動才看得出來，離線沒有確認。
- 都還沒上線實測，也沒和官方 client 或 rustnarok 實機並排比對。

## 9. Cold Slower 和 Snap（2026-12-08，pending-skills 分支）

### 外觀表

`build_appearance.py --skill-effect-extra` 多讀 rustnarok `effects.txt` 的兩種列，只補 `SkillEffect.js` 沒列的技能：

- `caster <技能> <效果>` 寫成 `damageEffectIdOnCaster`（16 和 -1 略過）。約 35 個技能因此有施法者效果，例如機械工的 2034、2262–2274 播 441。
- `ground <技能> caster <效果>` 寫成新的鍵 `groundEffectIdOnCaster`。`ZC_NOTIFY_GROUNDSKILL` 時在施法者身上播，並瞄準技能的格子（`EffectEvent::aim`）。共 6 個技能，例如 2260 → 791。

### 程式畫的 791（`ro_client/src/effects/fx_prims/group_g.cpp`）

移植 rustnarok `fx/prims/snow.rs` `cold_slower`（第 196 行）：

- 3 組各 4 片 `E9_snow03.tga` 雪片，從施法者腳下丟向技能格子。每片拖 5 個漸淡的副本，用加法混色。
- 施法者在第 6–40 tick 藍白交替閃，之後顏色慢慢回復。
- 整個效果持續 200 tick。

數字取自 rustnarok 的 `#[test]`，單元測試在 `ro_client/tests/fx_prims_group_g_test.cpp`。tanji.rs 的 `bearing` 在 +z、-z 方向算出 91 和 269，不是 90 和 270（double 的 cos 90° 是 6e-17），照原樣保留。

### Snap 的殘影（`ro_client/src/net/online.cpp`）

MO_BODYRELOCATION 成功時，伺服器只送 0x08d2（`upstream/rathena/src/map/skills/acolyte/snap.cpp` → `clif_snap`），沒有技能封包，所以畫面上只有角色換位置。rustnarok 收到時會讓玩家模糊 100 tick（`events.rs` 第 1488 行 `actor.snap()`），roBrowserLegacy 也會設 `_fastMoveTrail`。這裡對玩家播 EF_MAKEBLUR 166 的殘影 1600 ms。

### 驗證

- `ctest -C Release` 66 項全過，`--list-modules --check`、`--list-handlers --check` 都 OK。
- 線上技能全測（2026-12-08），截圖自己看過：
  - 2260 記到 791，截圖裡機甲有白色外框閃光和傷害數字。假人就在旁邊一格，雪片飛的距離很短，看不出軌跡。
  - 264 記到 166，角色移到假人的格子上。
- 離線 `--effect-sweep` 沒有瞄準的格子，雪片不會飛出去，所以 791 沒有用離線截圖確認。

## 10. Reverberation 的 1569、1594（2026-12-08，pending-skills 分支）

### 外觀表

`SkillEffect.js` 對 2414 只列了 `groundEffectId: 856`，原本 `--skill-effect-extra` 遇到 `SkillEffect.js` 有列的技能就整個跳過，所以 rustnarok `effects.txt` 第 4539、4540 行的 `struck 2414 target 1569／1594` 沒進外觀表。`build_appearance.py` 新增 `STRUCK_FOR_KNOWN`，目前只有 2414：這類技能照樣收 `struck … target` 列，寫成 `damageEffectIdOnTarget`，和原有的鍵合併。重新產生後，外觀表只有 2414 多了 `damageEffectIdOnTarget: ["1569", "1594"]`，其他內容相同。

### 程式畫的 1569、1594（`ro_client/src/effects/fx_prims/group_h.cpp`）

移植 rustnarok（MIT OR Apache-2.0），出處行號寫在程式註解裡：

- 1569（`fx/effects.rs` 第 4534 行）分兩部分：
  - 目標頭上一個 `new_reverberation/melody_a.bmp` 白色音符，加法混色，上下浮動、轉動，邊角每格畫面亂抖，持續 150 tick（`crowds.rs` `reverb_note`、`quads`）。
  - 目標腳下兩組紫色（#6C1AFF）環帶，第 0、100 tick 各一組，每組 3 圈 `ring_white.tga`，效果開始 150 tick 後全部截掉（`holes.rs` `reverb`、`paced_bands`）。
- 1594（`fx/effects.rs` 第 4678 行）：第 0、10、20 tick 各放一波，每波 `rev_note_01`、`rev_note_02` 各 4 條帶子。每條帶子有兩個音符，各自隨機轉向、往上或往下飄；畫面上只畫第一個，白色加法混色、左右翻轉、蓋在最上層（`notes.rs` `Kind::Reverb`）。

還沒做：`/mineffect` 用的圖。聲音由外觀表 1569 的 WAV 列播放。

數字取自 rustnarok 的 `#[test]`（`holes.rs` 第 459、476 行，`notes.rs` 第 525、547 行，`crowds.rs` 第 477 行），單元測試在 `ro_client/tests/fx_prims_group_h_test.cpp`。

### 驗證

- `ctest -C Release` 67 項全過，`--list-modules --check`、`--list-handlers --check` 都 OK。
- 線上只重測 2414（skilltest2，Minstrel 4068，prt_fild01 的假人），截圖 `4068_2414_WM_REVERBERATION.png` 自己看過：假人腳下有紫色環，身上有白色音符，播放的效果記到 1569、1594。測完角色資料已還原。
