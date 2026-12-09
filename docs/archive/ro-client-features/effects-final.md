# 效果收尾（effects-final）

分支 `feature/ro-client-effects-final`。接續 [effects-extra.md](effects-extra.md) §8 與 [body-effects.md](body-effects.md) §7 留下的三件事：殘影 blur 類型 5 的實機確認、`absoluteSpriteName` 新加 7 列的特殊動態，以及 `EffectTable.js` 欄位的全面盤點。

截圖放在 `<tmp>/effects-final/`，沒有 commit。

## 1. 殘影 blur 類型 5（線上實測）

### 1.1 觸發方式

- 類型 5 由 OPT3 BUNSIN 開啟，對應 EFST 207（`NJ_BUNSINJYUTSU`，`ro_client/src/world/second_body.hpp`）。rathena 的狀態定義在 `upstream/rathena/db/re/status.yml`（`Status: Bunsinjyutsu`，`Opt3: Bunsin`）。
- 任務說明寫的是 `@scstart`，但 rathena 沒有這個指令：`upstream/rathena/src/map/atcommand.cpp` 的指令表裡找不到 `scstart`，`conf/atcommands.yml` 也沒有。改用 `@displaystatus 207 1 600000`（`atcommand.cpp` 第 2756 行，直接呼叫 `clif_status_change` 送出狀態封包，不會真的加上狀態，也不寫進 `sc_data`）。本專案判斷殘影只看伺服器送來的狀態封包（`unit_statuses`），所以這樣就夠了。
- 地點：`prt_fild08`（`prt_fild01` 樹太多，鏡頭會被樹冠擋住）。用 `@monster 1008 2` 叫出 Pupa，`--auto-attack` 去打。

### 1.2 順手修的問題：`--auto-attack` 會點到正在倒下的魔物

第一次實測時，打死一隻後就不再攻擊。trace 顯示魔物送出 `0x0080`（死亡）之後，client 又送了一次 `0x0437`：`--auto-attack` 點到還在播死亡動作的魔物（`remove_in_ms` 還沒倒數完），`target_` 就停在一個已經不存在的單位上。修法是在 `--auto-attack` 選目標時跳過 `remove_in_ms >= 0` 的單位（`ro_client/src/app/main.cpp`，只改測試選項的邏輯）。

### 1.3 結果

新增 `--trace` 輸出：每擷取一張殘影就印一行 `after-image blur T unit N (張數)`（`ro_client/src/effects/body_effects.cpp`）。

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user tester3 --password tester --char Tester3 \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js --distance 110 --no-labels \
  --trace --auto-attack --ui-test "wait 4000;say @displaystatus 207 1 600000;wait 2000;say @monster 1008 2;wait 2000;shot b5_1.bmp;..."
```

trace 摘要：

```
status 207 on 600000 ms
[map] <- 0x08c8 (34)
after-image blur 5 unit 2000002 (1)
[map] <- 0x08c8 (34)
after-image blur 5 unit 2000002 (2)
...
[map] <- 0x08c8 (34)
after-image blur 5 unit 2000002 (5)
```

- 每次攻擊（`0x08c8`）擷取一張，到 5 張後不再增加（舊的移出），跟 `EntityRender.js` `renderSecondBody`（第 669～671 行：類型 5 間隔 560 ms、最多 5 張）相符。Pupa 攻擊間隔大於 560 ms，所以每一下都會擷取。
- `blur5_online.png`（攻擊開始後約 60、130、200 ms 的三張放大圖）：第 2、3 張的腳下可以看到兩層腿，是攻擊第一格的半透明殘影疊在之後的動作上。站著打的時候，殘影跟身體在同一個位置，只會看到這種疊影；JS 也是在擷取當下的位置畫（`renderSecondBody` 存的是位置與當格畫面），所以這是預期的樣子。
- 沒有找到要修的地方。

## 2. `absoluteSpriteName` 7 列的特殊動態

### 2.1 這幾列是什麼

| 效果 | `EffectTable.js` 行號 | 用到的技能（`upstream/roBrowserLegacy/src/DB/Skills/SkillEffect.js`） | 特殊欄位 |
|---|---|---|---|
| 117 EF_WATERBALL2 | 3585 | WZ_WATERBALL `hitEffectIdOnCaster`（第 219 行） | `arc`、`retreat`、`fromSrc`，20 個 `duplicate`（沒有 pattern） |
| 216 EF_BLOODDRAIN | 4626 | NPC_BLOODDRAIN `effectIdOnCaster`（第 337 行） | `drainPattern`、`toSrc` |
| 217 EF_ENERGYDRAIN | 4654 | NPC_ENERGYDRAIN、HW_SOULDRAIN `effectIdOnCaster`（第 338、498 行） | `drainPattern`、`toSrc` |
| 378 EF_ENERGYDRAIN2 | 8745 | PF_HPCONVERSION `effectIdOnCaster`（第 508 行） | `drainPattern`、`fromSrc` + `toSrc` |
| 383 EF_ENERGYDRAIN3 | 8879 | PF_HPCONVERSION `effectId`（第 508 行） | `drainPattern`、`fromSrc` + `toSrc` |
| 451 EF_DARKSTRIKE | 9604 | NPC_DARKSTRIKE `effectId`（第 472 行） | `soulStrikePattern`、`toSrc` |
| `ef_arrow_projectile` | 21610 | 弓的普通攻擊、幾個弓技能（`releaseEffectId` 等） | `duration` 是函式 `arrowFlightBetween(...)` |

任務說明把 117 當成靈魂之擊，查證後 117 是水球（Water Ball）；靈魂之擊（MG_SOULSTRIKE）用的是 15（`SkillEffect.js` 第 115 行），不在這 7 列裡。

### 2.2 照 JS 補上的部分

新檔 `ro_client/src/world/three_d_motion.cpp`／`.hpp`，`main.cpp` 的 `make_particle` 呼叫它：

- **`soulStrikePattern`／`drainPattern`**（`upstream/roBrowserLegacy/src/Renderer/Effects/ThreeDEffect.js` 第 418～449 行）：
  - `hitIndex`：soulStrike 是 `floor((startTick / duration) % 5)`，只在 duplicate 0 算，後面的 duplicate 沿用模組層級的 `_soulStrikeFirstEffect`；drain 每個 duplicate 各算，`hitIndex = duplicateID + 1`。
  - 起點加上半徑 2 格、角度 `hitIndex × 72` 度的位移；`retreat × (1 + hitIndex × 0.2)`、`arc × (1 + hitIndex × 0.1)`，drain 再各加 `randBetween(0, 2)`；`angle` 加 `hitIndex × 72`。
  - 本專案的 `startTick` 用 `now + delay + timeBetweenDupli × copy`（毫秒）。JS 的 `Renderer.tick` 也是毫秒，但起點不同，所以 soulStrike 的 `hitIndex` 實際值會不一樣；JS 本來就把它當成近似隨機的值，推論影響不大。
  - JS 在沒有任何 duplicate 0 之前，後面的 duplicate 會讀到 undefined（起點變 NaN、畫不出來）；本專案這種情況保留該列原本的值。
- **`duration: Params => arrowFlightBetween(...)`**（`EffectManager.js` 第 750 行允許 duration 是函式；`upstream/roBrowserLegacy/src/Renderer/Effects/ArrowFlight.js`）：8 格 × 24 ms，距離不到 40 單位（8 格）時按比例縮短，最少 1 ms。`tools/datagen/build_appearance.py` 把這個函式轉成 `"durationArrowFlight": true`，C++ 依起訖距離算。
- **沒有另一端單位時的 `otherPosition`**（`EffectManager.js` 第 690～698 行）：JS 用「本身位置 + (-5, +5, 0)」，原本本專案是直接不畫 `fromSrc`／`toSrc` 列。改成跟 JS 一樣，`--effect-test` 離線也看得到這些列。

### 2.3 實測

離線（`--effect-test`，另一端用上面的預設位置，在左上方）：

```
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --map prontera --cell 156,186 --no-map-effects \
  --distance 420 --effect-test 216 --effect-shot-ms 300 --screenshot seq_216_300.bmp
```

`seq_grid.png`（每列由左至右）：

- 216（100／300／500 ms）：5 顆紅色粒子先散在另一端周圍約 2 格的圓上，再各自繞不同的弧飛回角色，500 ms 時已聚在角色右下方。
- 451（40／130／220 ms）：5 顆粒子沿同一條弧線排成一串（soulStrike 的 duplicate 共用第一顆的形狀），一邊飛一邊從 100 放大到 500。
- 117（150／450／900 ms）：水球從角色往另一端一顆接一顆射出，有往後拉（`retreat`）再往前的動作。
- `ef_arrow_projectile`（40／120 ms）：箭從左上方飛向角色，箭頭朝角色；距離約 7 格，飛行時間 168 ms。

線上（PF_HPCONVERSION，效果 378、383、379）：

1. 測前存 `char`、`skill`、`inventory`、`hotkey`、`sc_data`、`char_reg_num`、`skillcooldown`。
2. 暫時 `class` 改成 4017（Professor）、`skill` 加 373 5 級、`char_reg_num` 加 `jobchange_level` = 1（理由見 [effects-extra.md](effects-extra.md) §5.1）、`login.group_id` 改 99。
3. 用 GM 指令 `@useskill 373 5 Tester3` 對自己施放。用商人職業直接下這個指令不會有任何回應，所以才換職業。第一次放完 SP 滿了，第二次不能用（`upstream/rathena/src/map/skill.cpp` 第 8691～8693 行：SP 滿時不能用），把 `sp` 暫時改成 40 再測。

trace：

```
used HP轉換
effect 383: data/sprite/이팩트/particle1 x5
effect 378: data/sprite/이팩트/particle1 x5
effect 379: Body 379
```

`hp_online.png`：左圖是施放後第一張，角色四周有淡藍（378）與淡綠（383）的粒子，從半徑 2 格的圓往外拉（`retreat`）再收回；右圖是約 500 ms 後，粒子已經收回、身體變藍（379 `EffectBodyColor`，`EffectTable.js` 的 379 列在 500 ms 後才開始）。

沒有線上實測的：

- 117：WZ_WATERBALL 的效果掛在 `hitEffectIdOnCaster`，本專案還沒讀這個鍵（見 §3.4）；而且要站在水格或 Deluge 上才放得出來（`upstream/rathena/src/map/skill.cpp` 第 6254～6258 行）。（2026-12-05 已實測（見 live-verify.md））
- 216、217、451：都是魔物技能，或是要用特定技能殺死魔物才會觸發（HW_SOULDRAIN）。已實測（見 live-verify.md §7）。
- `ef_arrow_projectile`：JS 是在弓的普通攻擊時由 `src/Engine/MapEngine/Entity.js` 第 660～671 行產生（另外還有魔物的 `AttackEffectTable.js`），本專案還沒做這段攻擊時序，所以線上不會出現。

## 3. `EffectTable.js` 欄位盤點

### 3.1 腳本

`tools/datagen/effect_table_keys.py`（新增）：逐列讀 `EffectTable.js`（一行的 WATERFALL 列與多行的列），列出每種列型的每個欄位，再對照：

- `build/appearance_db.json` 裡有沒有這個欄位（json 欄的數字是保留下來的列數，包含 `ez2streffect` 合併進來的列，所以 STR 比 JS 多）；
- C++（`ro_client/src`、`ro_core`）有沒有用字串引用這個欄位名（位置欄位 `posxStart` 等是在 `make_particle` 裡組字串讀的，腳本會特別處理）；
- roBrowserLegacy 的 `src/Renderer` 有沒有讀 `effect.欄位`／`Params.effect.欄位`。

```
PYTHONIOENCODING=utf-8 python -I tools/datagen/effect_table_keys.py <repo>/upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js \
  build/appearance_db.json ro_client/src ro_core --rbl <repo>/upstream/roBrowserLegacy/src/Renderer
```

列型：STR 1052、3D 275、只有聲音（沒有 type）240、CYLINDER 149、FUNC 135、SPR 69、RSM 19、2D 15、QuadHorn 12、WATERFALL 8、PRIM 4、TRAIL 2、AREA_SPAWN 2。沒有本專案完全不認得的列型。

### 3.2 這次補上的

| 欄位 | 列 | JS 依據 | 改動 |
|---|---|---|---|
| `shadowTexture` | 3D，10 列（22 Sight、62 Sight Trasher 等） | `ThreeDEffect.js` 第 523～525 行載入 `data/sprite/shadow.spr`；第 670～672 行高度改成地面高度 | 原本這些列沒有 `file` 被整列丟掉。`build_appearance.py` 保留；`appearance.cpp` 把 `file` 設成 `data/sprite/shadow`（優先於 `absoluteSpriteName`）；繪製時高度改成該點的地面高度。 |
| `fileList`、`frameDelay` | 3D，5 列（93、94、116、`ef_firebolt` 等） | 第 539～542 行：每 `frameDelay` ms（預設 10）換一張 | 原本也是整列被丟掉。`build_appearance.py` 讀單行與多行的字串陣列；`EffectRow` 新增 `file_list`；繪製時依時間換貼圖。 |
| `rotateLateDelta` | 3D，4 列 | 第 131 行：`rotateLate += rotateLateDelta × duplicateID` | 每顆粒子各自算 `rotate_late`。 |
| `sparkNumberRand` | 3D，2 列 | 第 138～139 行 | 沒有 `sparkNumber` 時從範圍抽一個。 |
| `rotateWithCamera` | 3D，43 列 | 第 743～745 行：角度加 `Camera.angle[1]` | 加上 `camera.yaw`（2D 列的位置旋轉已經把 `camera.yaw` 當成 `Camera.angle[1]`）。`TwoDEffect.js` 沒有這個欄位，2D 列不加。 |
| 算式數值 | 3D／2D／QuadHorn／CYLINDER 的 `alphaMax`、`red` 等 20 處（例如 `170 / 255`） | — | 原本只有 PRIM 類的列會算算式，其他列這些欄位直接消失（用預設值）。現在一起保留。 |
| `durationArrowFlight` | `ef_arrow_projectile` | §2.2 | — |

重新產生 `appearance_db.json` 後比對（腳本 `diff_effects.py` 放在暫存資料夾）：其他表沒變；效果數仍是 1821；22、33、62、93、94、116、452、`ef_firebolt` 多了原本被丟掉的 3D 列；24、309、374、715 等列多了算式欄位。

`effect_test` 截圖 `x_grid.png`：22（Sight 的火球，下方地面有影子）、94（`fileList` 的閃電球）、93、`ef_arrow_projectile` 在 `--yaw 0` 與 `--yaw 90`（轉 90 度後箭仍然朝向角色，`rotateWithCamera` 的方向正確）。

### 3.3 roBrowserLegacy 有用、本專案還沒做的

| 欄位 | 列型與列數 | JS 用途 | 沒做的原因 |
|---|---|---|---|
| `zIndex` | 3D 201、CYLINDER 15、2D 8 | `SpriteRenderer.zIndex`／`Cylinder.js` 第 229 行，shader 的深度偏移 | 要改 `map_renderer` 的 shader，影響所有效果。 |
| `renderBeforeEntities` | STR 222 等 | `EffectManager.js` 第 431～441、519 行：在角色之前或之後畫 | 本專案效果的繪製順序是另一套，要整體調整。 |
| `castLoop` | STR 12、FUNC 15 | `EffectManager.js` 第 266、786 行：詠唱效果循環到詠唱結束 | 需要把詠唱結束時間帶進每個效果實例。 |
| `delayOffset`、`delayLate` | 3D 17、CYLINDER 5 等 | 第 763～781 行：只在重複播放（`noDelay`）時加到開始時間 | 重複播放的時序要跟著改。 |
| `repeatDelay` | CYLINDER 2 | 第 722、290～303 行 | 同上。 |
| `fixedPerspective`、`angleZRandom`、`rotateWithSource`、`rotateWithCamera` | CYLINDER 15、14、3、19 | `Cylinder.js` 第 300～360 行 | 圓柱的矩陣要改寫，這次沒做。 |
| `direction`、`stackable`、`stopAtEnd`、`delayFrame` | SPR 2、1、1、1 | `EffectManager.js` 第 213～221 行 | 這幾列很少，SPR 播放器沒有對應的狀態。 |
| `fallback` | STR 59 | `EffectManager.js` 第 116～119 行：主檔不存在時改讀別的資料夾 | 查過 twRO 的 `data0.grf`／`data.grf`：58 列的主檔都在；另 1 列的主檔名含 `%d`（`dragon_knight/dk_stormslash/stormslash/stormslash_%d`），腳本沒有展開。對本專案的 GRF 沒影響。 |
| `min` | STR 584 | 第 99～101 行：「精簡效果」設定開啟時改用 `min` 檔 | 本專案沒有這個設定。腳本顯示 C++ 有引用是誤判（字串 `"min` 也出現在別的名稱裡）。 |
| `fadeInMs`、`fadeOutStartMs`、`sizePulse` | 2D 1（309） | `TwoDEffect.js` | 只有 1 列，數值是算式或物件；這次只把算式保留進 json，還沒畫。 |
| `delayWav` | 1 列 | 第 740 行：聲音延遲 | `build_appearance.py` 已經把它加進 WAV 列的延遲，C++ 不需要再讀。 |

### 3.4 roBrowserLegacy 本身也沒用的欄位

- `alphaMin`（3D，效果 0）、`param0_Func`、`param1_Func`（3D，效果 44）：`src/Renderer` 裡沒有任何地方讀。
- 沒有 type、只有 `file` 的 2 列（例如 671）：`EffectManager.js` 依 `type` 分派，沒有 type 就不會畫。

### 3.5 順帶發現：`SkillEffect.js` 的鍵

盤點時發現 `SkillEffect.js` 也有本專案沒讀的鍵，不在這次 `EffectTable.js` 的範圍，先列出來：`hitEffectIdOnCaster`、`beforeHitEffectId`、`beforeHitEffectIdOnCaster`、`releaseEffectId`、`firstHitEffectId`（`tools/datagen/build_appearance.py` 的 `SKILL_EFFECT_KEYS` 沒有它們；JS 在 `EffectManager.js` 第 1360、1387、1418、1435 行使用）。117（水球）和 `ef_arrow_projectile`（弓技能）要靠這些鍵才會在線上出現。

## 4. 新增或改變的選項與輸出

- 沒有新增命令列選項。
- `--trace` 多一種輸出：`after-image blur T unit N (張數)`。
- `--auto-attack` 不再點正在倒下的魔物（§1.2）。
- `--effect-test` 播 `fromSrc`／`toSrc` 列時，沒有另一端就用 JS 的預設位置（§2.2）。

## 5. 建置與測試

- `cmake --build ... --config Release` 沒有 error。
- `ctest` 15/15 通過，新增 `ro_three_d_motion_test`（soul／drain 形狀與箭的飛行時間），`ro_appearance` 加了 `shadowTexture`／`fileList` 的讀取測試。

## 6. DB 還原

只用 tester3（char_id 150002、account 2000002）。測完（角色離線後）：`char` 的 `class`、`base_exp`、`job_exp`、`max_hp`、`hp`、`max_sp`、`sp`、`last_map`／`last_x`／`last_y`、`last_login`、`body_direction` 改回測前的值；`skill` 刪掉 373，並補回被 rathena 轉職時拿掉的 36、39、41；`char_reg_num` 刪掉 `jobchange_level`；`login.group_id` 改回 0。

確認：`char` 整列 `\G` 輸出跟測前 `diff` 完全相同；`skill`、`inventory`、`hotkey`、`sc_data`、`char_reg_num`、`skillcooldown` 的 `mariadb-dump` INSERT 行跟測前相同（skill 1/9、36/5、39/10、41/1；inventory 909×5、501×3；sc_data 只有 518；hotkey 0 筆）；`group_id` 0。叫出來的 Pupa 掉在地上的東西沒有撿；`login` 表的登入次數、最後 IP 等紀錄欄位沒有改回。

## 7. 還沒做的部分

- §3.3 表中的欄位。
- §3.5 的 `SkillEffect.js` 鍵，以及弓的普通攻擊產生 `ef_arrow_projectile`（`Entity.js` 的攻擊時序）。
- 117、216、217、451、`ef_arrow_projectile` 的線上實測（§2.3）。（117 已實測（見 live-verify.md）；216、217、451 已實測（見 live-verify.md §7））

## 8. 查過的資料來源

都在本機程式碼裡找到，沒有用網路搜尋：

- roBrowserLegacy：`src/DB/Effects/EffectTable.js`、`src/DB/Skills/SkillEffect.js`、`src/DB/Monsters/AttackEffectTable.js`、`src/Renderer/EffectManager.js`、`src/Renderer/Effects/ThreeDEffect.js`、`TwoDEffect.js`、`Cylinder.js`、`ArrowFlight.js`、`src/Renderer/Entity/EntityRender.js`、`src/Engine/MapEngine/Entity.js`。
- rathena：`src/map/atcommand.cpp`（`displaystatus`、`useskill`）、`src/map/skill.cpp`（PF_HPCONVERSION、WZ_WATERBALL 的條件）、`src/map/pc.cpp`（`all_skill` 權限不含 NPC 技能）、`db/re/status.yml`、`db/re/skill_db.yml`、`conf/groups.yml`。
- GRF：`assets/twro/data0.grf`、`data.grf` 的檔案清單（`fallback` 主檔檢查）。
