# FUNC 效果移植（func-effects）

分支 `feature/ro-client-func-effects`。把 roBrowserLegacy `src/DB/Effects/EffectTable.js` 裡 `type: 'FUNC'` 的列，能做的移植到 `ro_client`。

## 1. FUNC 列盤點

`EffectTable.js` 共有 145 個含 `type: 'FUNC'` 字樣的列（含被註解掉的）。依函式內容分類如下，「列數」是 `tools/datagen/build_appearance.py` 現在寫出的 `{type: "FUNC", func}` 列數；已支援的類別在本分支之前就做好的標「既有」。

| 類別（roBrowserLegacy 檔案） | 效果 | 列數 | 狀態 |
|---|---|---|---|
| 歌舞地板：`FlatColorTile` + `Tiles.HoveringTexture`（`Renderer/Effects/Songs.js`） | 277～294_ground、370_ground、405_ground、522_ground、674（Bragi 288 只有 HoveringTexture） | 22 + 22 | 本分支 |
| `Camera.setQuake`（`Renderer/Camera.js`） | 79、92、102、142、183、220、303、365、380、387、512、522_ground、537、563、666、668、732、quake、quake_magnum | 19 | 本分支 |
| `CastCone` / `CastRing` / `CastCircle` / `CastFunnel` | 830 等 | 8 / 6 / 6 / 2 | 既有 |
| `BoltRain` / `IceSpikes` / `LockOnTarget` | 26、31 / 27、28 / 60 | 2 / 2 / 1 | 既有 |
| `PropertyGround`（`PropertyGround.js`） | 239 火山、240 洪水、241 暴風（地面物件） | 3 | 本分支 |
| `CasterMarks`（`CasterMarks.js`） | 502、934、2373 | 3 | 本分支（只做顏色） |
| `FlatTexture` 子類別：`SpiderWeb.js`、`LPEffect.js` | 404、242 | 2 | 本分支 |
| `FlatColorTile`（直接用） | 394 | 1 | 本分支 |
| `MagicTarget`（`MagicTarget.js`、`MagicTargetSim.js`） | 513 EF_GROUNDSAMPLE | 1 | 本分支，並補上觸發 |
| `MagicRing`（`MagicRing.js`） | 496_beforecast | 1 | 本分支 |
| `startCasterStrobe`（`CasterStrobe.js`） | 812 | 1 | 本分支 |
| `SwirlingAura`（`SwirlingAura.js`） | 200 EF_LEVEL99 | 1 | 本分支（只有繪製） |
| `GroundAura`（`GroundAura.js`） | 201 EF_LEVEL99_2 | 1 | 本分支（只有繪製） |
| `RotateLine`（`RotateLine.js`、`RotateLineSim.js`） | 986 | 1 | 本分支 |
| `SpiritSphere` | 228、504、629、833 | 4 | 不經過 FUNC：`ro_client` 原本就依 `ZC_SPIRITS` 畫氣球（`main.cpp` 的 `spirits`） |
| `Level99Bubble` | 202 EF_LEVEL99_3 | 1 | 未做 |
| `WarlockSphere` | temporary_warlock_sphere | 1 | 未做 |
| 天氣：Rain／Snow／Sakura／Cloud／PokJuk `WeatherEffect.startOrRestart` | 161～163、229、230、233、297、333、515、516、592、697、698 | 13 | 未做 |
| 畫面 shader：`Blind.setActive`、`Poison.setActive` | 334、335 | 2 | 未做 |
| 角色動畫與變色：`entity.animations.add`、`EffectBodyColor`、`recalculateBlendingColor` | 122、217（2 列）、339_beforecast、366、377、379、380、399、400、402、403、420、422、805、885、1111、ef_rush_windmill、ef_swing_dance | 19 | 未做 |
| 直接改角色：`EffectSmall`／`EffectBig`（421、423）、`_enableTrail`（166）、`Events.setTimeout` 轉向（501、775、ef_moonslasher、ef_windmill） | | 7 | 未做 |
| 聊天：`ChatBox.onRequestTalk`（295、296） | | 2 | 已做（見 [fx-family.md](fx-family.md)） |
| 音效：`maximize_power_sounds` | | 1 | 已做（見 [fx-family.md](fx-family.md)） |
| 沒有函式（`type: 'FUNC'` 被註解或只剩 `wav`）：6、32、45、80、82、98～100、white_pulse 等 | | — | 無事可做 |

列數用暫存腳本數 `new XXX(` 與函式呼叫得出；腳本不在 repo。

## 2. 實作位置

- `tools/datagen/build_appearance.py`
  - `read_func_tables`：讀 `Renderer/Effects/MagicTargetSim.js` 的 `AREAS`（技能名稱經 `DB/Skills/SkillConst.js` 換成 ID）和 `Renderer/Effects/Songs.js` 各清單的顏色與貼圖。
  - `func_rows`：把上表「本分支」的 FUNC 列寫成 `{type: "FUNC", func, arg, attachedEntity}`。各類的 `arg` 格式寫在函式註解裡。
  - 既有的 `ro_core` 載入程式（`ro_core/src/appearance.cpp` 讀 `func`、`arg`）不用改。
- `ro_client/src/effects/func_effects.hpp` / `.cpp`（新檔）：`FuncEffects` 類別。
  - 自己的小 shader（貼圖 × 顏色，加上各 roBrowserLegacy shader 的丟棄條件：「任一色版低於 X 丟棄」、「全黑丟棄」、「alpha 改成固定值」、貼圖轉 180 度、UV 旋轉、clip 空間深度偏移）。貼圖透過 `MapRenderer::texture` 載入。
  - `spawn`：效果開始時建立一次播放；改角色顏色和鏡頭的類別記在 `FuncEffects` 裡，回傳一個不畫東西、只等時間結束的播放（讓 `--effect-test` 能正常重播）。
  - `draw`：每幀畫一次，回傳是否結束。
  - `body_color(unit, now)`：角色貼圖要乘上的顏色；`quake_side(now)`：鏡頭左右晃動量。
- `ro_client/src/app/main.cpp` 的接點（共約 40 行）：
  - `EffectEvent` 加 `skill` 欄位；`PlayingEffect` 加 `func`；宣告 `FuncEffects func_effects`。
  - `zc_useskill_ack`：指定地面格子的詠唱（目標不是別的單位，`cast.at` 不為 0）送出效果 513，帶技能 ID 與詠唱時間，對照 `Engine/MapEngine/Entity.js` onSkillCast 的 `EF_GROUNDSAMPLE`。
  - 效果事件處理：`FuncEffects::handles(row.func)` 就交給 `spawn`。
  - 繪製迴圈：`effect.func` 不為空就交給 `draw`（地面高度用 `world.map->altitude`，詠唱中與否用 `online->casts`）。
  - 角色繪製：`tint` 乘上 `body_color`。
  - `camera.update`：目標點沿畫面右方移動 `quake_side`。
- `ro_client/CMakeLists.txt`：加入兩個新檔。

## 3. 各類對照與數值

單位換算：roBrowserLegacy 的 GL 座標以格為單位、y 負值朝上；本專案世界座標 5 單位一格、y 朝上。程式裡把 GL 位移 (x, y, z) 格換成世界 (5x, -5y, 5z)。60 tick／秒。

- **MagicTarget（513）**：`magic_target.tga` 鋪在 N×N 格上，貼著地形（`Renderer/Map/Altitude.js` `generatePlane`：N 為偶數時以該格左下角為中心）。N = area + 2，area 來自 `MagicTargetSim.js` 的 `AREAS`，沒列的技能 area 0（2×2），-2 不畫。貼圖在方格裡每 tick 轉 0.5/N 弧度，alpha = (128 + int(40 sin(角度)))/255；丟掉任一色版 < 0.1 的像素（`MagicTarget.fs`）。詠唱時間到或施法者不再詠唱（對應 `onEntityCastCancel` 的移除）就結束。
- **PropertyGround（239～241）**：20 段的錐環，底環半徑 1 格、頂環 3 格、高 2 格，頂環錯開半段（`generatePropertyGround`）。兩個半徑乘上 max(0.5, sin(tick/(360π) + 隨機 0～10))；繞垂直軸轉 (ix/16)·2π + tick/8 度，ix 是第幾個實例 mod 16。alpha 固定 0.42，任一色版 < 0.5 丟棄（`PropertyGround.fs`）。沒有自己的長度，跟著地面物件存在。
- **MagicRing（496_beforecast，Preserve 等）**：同一種錐環，頂 2.45、底 0.8、高 2.8 格，`ring_jadu.tga`，轉 tick/4 度，alpha 0.7，任一色版 < 0.5 丟棄。開始後 10 秒或施法者詠唱結束就消失。
- **FlatColorTile（歌舞地板、394 Sheltering Bliss）**：單色平面，半寬 0.5 格，一般 alpha 混色；顏色從 `Songs.js`／`EffectTable.js` 讀（例如 394 是 (0xff, 0x8a, 0xbb)/255、alpha 0.6）。
- **HoveringTexture（歌舞地板上的圖）**：平放貼圖，半寬依清單（多半 0.5 格，蘋果與 Evil Land 1 格），離地 0.4 - 0.2·sin(單雙號·π + tick/(540π)) 格；貼圖轉 180 度（`Tiles.js` `loadTexture` 的 canvas rotate），alpha 依清單（0.7，Abyss 1、Bragi 0.61），任一色版 < 0.1 丟棄（`Tiles.fs`）。Abyss 三種寶石、Bragi 的 `spell_01～08.bmp` 每個實例隨機選一張。
- **FlatTexture（404 SpiderWeb、242 LPEffect）**：平放貼圖，半寬 1.5（蜘蛛網）／0.8（`aaa copy.bmp`）格再加 0.05·sin(單雙號·π + tick/(540π))，轉 180 度，alpha 0.7，任一色版 < 0.5 丟棄。
- **CasterStrobe（812）**：tick 6～60 奇數白、偶數黑，之後每 tick 回復 8/255（`casterStrobeShade`）。
- **CasterMarks（502、934、2373）**：只做顏色。2373 在 tick ≤ 30 紅 (255, 0, 0)；502 在 tick ≤ 140 偶數黃 (250, 250, 100)、奇數白；`colorAt` 的「每 tick 回復 8」與結束後的 `recoverColor` 都照做。長度：502、2373 是詠唱時間/16 tick，934 是 300 tick。
- **SwirlingAura（200）**：3 條帶子各 21 點、跨 315 度（每點 15.75 度），每 25 ms 轉 3/4/5 度，起點 0/90/180 度；腳離中心 (3.9 + 0.2·ec)·0.22·0.6 格、高 (15 - 2·ec)·0.22 格、傾斜 55/50/45 度，前 90 步慢慢長出來。藍 (100, 100, 255)、alpha 120、加法混色。
- **GroundAura（201）**：兩片平放的 `pikapika2.bmp`，轉 0 與 23 度，大小 (100 + 15)/35 與 (100 + 30)/35 格起跳，每 25 ms 依 `calculateSize` 變化；原始碼把角度數字直接丟進 `Math.sin`／`Math.cos`（當弧度用），這裡照抄。白色 alpha 0.8、加法混色。
- **RotateLine（986）**：四條 `cloud11.tga` 帶子，第 L 條從 90·L 度開始、高 28 - 5L 單位、半徑 7 - L 單位、傾斜 80 + 隨機 0～20 度；每 tick 依 `stepLines` 更新（頭轉 5 度、跨度 +3 到 180、前 13 tick alpha +1、之後半徑 +0.1、50 tick 後 alpha -1）。圓圈跟著鏡頭轉（`cameraFrame`：0 度是畫面右方）。986 深灰 (50, 50, 50) 一般混色；1000 藍色加法（目前表裡只有 986 用到）。長度為詠唱時間/16 tick。
- **Quake**：`Camera.setQuake(start, duration = 650)`，arg 是「延遲 ms|長度 ms」。在長度內每幀把鏡頭目標沿畫面右方移動 (隨機 -0.25～0.25 + side)·0.1 格，side 每幀正負交替。

`--effect-test` 播放時沒有詠唱時間：需要詠唱時間的類別（MagicTarget、RotateLine、CasterMarks 的 `cast`）改用 2000 ms（本專案自訂，只為了測試能看到）。

## 4. 怎麼測

```
cd <worktree>
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester3 --password tester --char Tester3 \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --effect-test 239 --distance 300 --screenshot out.bmp --screenshot-frame 500 --trace
```

`--trace` 會印出 `effect 239: PropertyGround 3.0|1.0|2|ring_red`。貼圖找不到時 stderr 印 `func effect: no texture ...`（每張只印一次）。

## 5. 實測結果（2026-12-05，Tester3，普隆德拉）

- `--effect-test` 截圖（角色先用 `--walk-to 150,184` 離開 NPC 旁）：
  - 513：角色腳邊左下有 2×2 格的淡藍色轉圈方陣（技能 ID 0，area 0）。
  - 239：腳邊有淡紅色的錐環。496_beforecast：角色兩側有紫色的翼狀錐環。404：腳下有約 3 格寬的蜘蛛網。242：腳下有一小塊淡紫色紋樣。
  - 394：腳下有粉紅色方塊。200：腳邊有藍色漩渦。201：腳下有青白色光暈。
  - 277_ground、284_ground、288_ground：貼圖只有 1 格大，大部分被角色自己擋住；和不播效果的截圖相減，差異只在腳邊 23×28 到 50×44 像素，放大看得到圖案。白色地板（alpha 0.05）看不出來，和原始數值一致。
  - 986：灰色帶子在淺色石板上很淡；和不播效果的截圖相減再放大 8 倍，看得到四圈螺旋帶子繞在角色上半身。
  - 2373：角色整個變紅；502：變黃；812：變暗（本專案的 `apply_tint` 把顏色對應成 0.35 + 0.65·tint，全黑會變 35%，見 `main.cpp` `apply_tint`）。
  - quake：同樣條件跑兩次沒有效果的截圖完全相同；播 quake 的截圖整張都有差異（鏡頭移動了）。
- 實際詠唱：Tester3 暫時設 group 99，`--chat-test "@useskill 83 1 Tester3"`（隕石術 1 級，詠唱 6487 ms）：trace 出現 `casting 隕石術 (6487 ms)` 與 `effect 513: MagicTarget ...`，截圖上角色周圍是 11×11 格（area 9）的轉圈方陣，加上原本的火屬性詠唱光環。
- 測完 `login.group_id` 改回 0；`char` 的 class 5、prontera 154,191、hp 118、sp 37、base_exp 142、zeny 0 都改回；`sc_data`（type 518 一筆）、`skill`（1、36、39、41）、`inventory`（909×5、501×3）、`hotkey`（0 筆）與測試前相同。
- `ctest`：11/11 通過。

沒有和官方 client 或 roBrowserLegacy 實際畫面對照大小與顏色。

## 6. 和 roBrowserLegacy 的差異（含推論）

- roBrowserLegacy 把 FlatTexture、FlatColorTile、MagicTarget 等排在角色之前畫（`renderBeforeEntities`），本專案的效果都在角色之後畫並做深度測試。站在效果上的角色因此會擋住腳下的圖，看起來和先畫地板再畫角色差不多（推論）。
- 深度偏移：roBrowserLegacy 在 clip 空間減 0.01 或 0.02/latitude，兩邊的近遠平面不同，這裡統一用 0.01～0.05 的 clip 空間偏移，數值是試出來的。
- HoveringTexture／FlatTexture 的貼圖在 roBrowserLegacy 會先縮放成 64 或 128 像素的正方形 canvas，這裡直接用原圖。
- `Songs.js` 的 `AbyssEffects` 是函式，`EffectTable.js` 284_ground 卻對它呼叫 `.forEach`（推論：roBrowserLegacy 這裡會丟出錯誤，什麼都不畫）；本專案照函式內容畫一張隨機寶石。
- `BragiRandNumbers` 用 `Math.round(Math.random() * 7) + 1`，1 和 8 機率較低；這裡平均挑選。
- Quake：roBrowserLegacy 把晃動加進鏡頭位置，之後鏡頭位置再逐幀拉回目標；這裡只在當幀偏移目標點，沒有累積（簡化）。666 的 `duplicate: 3` 沒有照做，只晃一次。緯度與縮放的晃動（0.02 度、0.024）沒做。
- CasterMarks 的「加亮身體」「發光分身」「分身殘影」需要另外的角色繪製模式，沒做；934 只有這些，所以看不到變化。
- 812 CasterStrobe 中毒時立即回復的條件沒做。

## 7. 沒做的部分

- **Level99Bubble（202）**：`Renderer/Effects/Level99Bubble.js` 有 660 行，是依鏡頭方向排列的泡泡粒子，還有除錯介面；份量大，這次沒做。
- **等級 99 光環的觸發**：200～202 要在角色等級達 99 時開始（`Renderer/Entity/EntityAura.js`），本專案還沒有讀單位的等級，這次只做了 200、201 的繪製，可用 `--effect-test 200`／`201` 看。
- **WarlockSphere**：要知道術士召喚球（`entity.Summon1～5`）的狀態，本專案沒有這個系統。
- **天氣**（雨、雪、櫻花、雲、PokJuk）：要另外做天氣系統（全畫面粒子）。
- **Blind、Poison**：畫面後製 shader（`Renderer/Effects/Shaders/Blind.js`、`PoisonEffect.js`）。
- **角色動畫與變色**（`entity.animations.add`、`EffectBodyColor`、轉向、縮放、殘影）：每列都是不同的 JS 程式，要逐列翻譯。變色類可以沿用 `FuncEffects::body_color` 的作法補上；轉向、縮放要改角色資料，沒做。
- **聊天**（295、296）：這一輪沒做；之後由 fx-family 補上，主角會說出 `data/ba_frostjoke.txt`／`dc_scream.txt` 裡隨機一句，見 [fx-family.md](fx-family.md)。
- **maximize_power_sounds**：這一輪沒做；之後由 fx-family 補上 4 個定時音效，見 [fx-family.md](fx-family.md)。
- 地面物件的觸發：重新產生的 `build/appearance_db.json` 裡，`skill_units` 表已把 239～242、277～294_ground、370_ground、404、405_ground、522_ground、674 對到地面物件種類，所以伺服器送來地面物件時會播放；但沒有實際放過歌舞、Volcano／Deluge／Violent Gale（要樂器或寶石）來確認。
