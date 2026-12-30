# 321 skill-flow：技能施放流程、傷害數字與狀態圖示位置

分支 `feature/ro-client-skill-flow`。使用者 2026-12-06 用樞機主教實測後回報兩件事：buff（狀態圖示）位置不對，懷疑和介面放大有關；攻擊、補助技能的動畫與特效常常沒出來。這份文件記錄找到的問題、根因、修法，以及代表職業的實測結果。

STR 效果本身畫不出來、效果 renderer 的問題由 `skill-fx` 處理；逐技能自動實測工具由 `skill-sweep` 處理。這裡只動施放流程、施法條、狀態圖示、傷害數字與受擊動作。

## 1. 狀態圖示位置

### 1.1 問題與根因

- 舊版把狀態圖示畫在畫面上方正中間（`ro_client/src/render/render_overlays.cpp`，`left = width / 2 - 130`），每個狀態一列：圖示加名稱加秒數。roBrowserLegacy 不是這樣排的。
- roBrowserLegacy `src/UI/Components/StatusIcons/StatusIcons.css`：元件在 `top: 166px; right: 20px`，每個圖示是 32×32 的 canvas；說明框 `.description` 在圖示左邊（`right: 33px; top: 0`），只有滑鼠移上去才顯示。
- `StatusIcons.js` `addElement`：第 n 個圖示放在 `top = (n % max) * 36`、`right = (n / max) * 45`，`max = (Renderer.height - 166) / 36`，順序是狀態進來的先後；`renderStatus` 在圖示上畫一個從 12 點鐘方向順時針的扇形，表示已經過去的時間（最後一分鐘改成橘色），`9999` ms 代表沒有期限（`update` 的註解「9999 means Infinity」）。
- 和 DPI 的關係：介面排版本來就用邏輯像素（`docs/9-archive/94-client-features/dpi-scale.md` §1.2，150% 時視窗 1920×1200、介面座標 1280×800），舊版在 1 倍和 1.5 倍下的位置比例其實一樣。位置不對的原因是排法和 roBrowserLegacy 不同，不是縮放算錯（推論：使用者在 150% 下看到的是同一個置中排法）。
- 另外發現一個重疊問題：我們的小地圖比 roBrowserLegacy 大。`ro_client/src/ui/minimap.hpp` 的 `side = 160`，畫在 y 8，下面還有 18 px 的座標列，底邊到 188；roBrowserLegacy 的 `MiniMapV2.css` 是 `top: 16px` 加 128 px 地圖和一列按鈕，底邊大約在 160（按鈕列高度是推論），所以它的 166 剛好在小地圖下方。照搬 166 會讓第一個圖示被我們的小地圖座標列蓋住（截圖 `icons_1x.png` 第一版）。

### 1.2 修法

- 新檔 `ro_client/src/skills/status_icons.hpp`／`.cpp`：`slot()` 照 `addElement` 算位置，`pie()` 照 `renderStatus` 算扇形顏色與比例，`compose()` 把圖片和扇形合成 32×32 圖示，`time_left()` 產生「m 分 s 秒」（`DB.getMessage(1807/1808)`，twRO 的 msgstringtable 讀不到時用「分」「秒」）。
- `column_top()`：小地圖顯示時，圖示欄從小地圖底邊下方 6 px 開始（和 roBrowserLegacy 166 與小地圖底邊的距離一樣），否則用 166。
- `ro_client/src/net/online_units.cpp` `on_zc_msg_state_change`：記下狀態開始時間與進來的順序；同一個狀態再進來時保留原本的位置、重算時間；`9999` ms 視為沒有期限。
- `render_overlays.cpp`：改成右側一欄圖示，滑鼠移上去時在圖示左邊顯示名稱、剩餘時間與說明（stateiconinfo.lub 的內容）。
- 全部用邏輯像素，所以 100% 和 150% 的位置比例相同；150% 時圖示用 `draw_overlay` 的平滑放大。

### 1.3 實測（skilltest1，Priest，prt_fild01）

| 縮放 | 截圖 | 結果 |
| --- | --- | --- |
| 1 倍（1280×800） | `icons_1x.png`、`icons_hover_1x.png` | EFST 9、10、12、15、19、20（AL_ANGELUS、AL_BLESSING、AL_INCAGI、PR_IMPOSITIO、PR_KYRIE、PR_MAGNIFICAT 給的狀態）共 6 個圖示排在右側小地圖下方，從 y 194 起每 36 px 一個；移到第二個圖示上，說明框出現在左邊，顯示「天使之賜福(Blessing)／3 分 56 秒／說明」 |
| 1.5 倍（1920×1200） | `icons_1.5x.png`、`icons_hover_1.5x.png` | 位置與 1 倍等比例（第一個圖示在實際像素 y 291 = 194 × 1.5），說明框位置相同；剩一分鐘內的圖示扇形變橘色 |

截圖都在 `<repo>/assets/skill-test/skill-flow/`（Git 忽略）。

## 2. 技能施放流程

對照 roBrowserLegacy `src/Engine/MapEngine/Entity.js` 的 `onEntityCastSkill`（ZC_USESKILL_ACK）、`onEntityUseSkill`（ZC_USE_SKILL）、`onEntityUseSkillToAttack`（ZC_NOTIFY_SKILL），`src/Engine/MapEngine/Skill.js` 的 `onSkillResult`（ZC_ACK_TOUSESKILL）與 `onSkillToGround`，`src/DB/Skills/SkillAction.js`、`src/Renderer/Effects/Damage.js`。逐項比對結果：

| 項目 | roBrowserLegacy 的做法 | 修正前 | 修正後 |
| --- | --- | --- | --- |
| 施法條 | 有施法時間就 `cast.set(delayTime)`，`hideCastBar` 的技能不顯示 | 已正確（`render_windows.cpp` 檢查 `hide_cast_bar`） | 不變 |
| 施法動作 | 玩家（`TYPE_PC`）做 `ACTION.SKILL`；有施法時間時停在第一格（`play: false`），沒有就播完回 READYFIGHT；魔物不做 | 沒有施法動作 | `Character::pose()` 在施法時間內停在 SKILL 第一格（`world.hpp`、`render_world.cpp`）；沒施法時間就播 400 ms |
| 施法方向 | 對單位時轉向目標，對地面時 `lookTo(xPos, yPos)` | 只轉向單位 | 地面技能也轉向格子 |
| 施法光環、LockOn、地面框 | `EF_BEGINSPELL*`、`EF_LOCKON`、`EF_GROUNDSAMPLE` | 已正確 | 不變 |
| 技能名稱 | 玩家、寵物、生命體、傭兵、元素精靈施法時頭上顯示「技能名 !!」，`SkillNameDisplayExclude` 的技能除外 | 沒有 | `skill_flow::shows_skill_name`，寫進頭上對話（`Online::shout_skill`） |
| 攻擊技能的施放者動作 | `SkillAction.js`，`holdDelay = max(attackMT, 400)` | 動作已有，長度用 `clamp(attackMT, 200, 2000)` | 改成 `max(attackMT, 400)` |
| 補助技能的施放者動作 | `onEntityUseSkill` 一樣播 `SkillAction.js` 的動作 | 補助、補血技能沒有動作 | 播 `skill_action::choose` 的動作，400 ms |
| 補助技能的效果 | 只有目標在視野內才播 `effectId`／`effectIdOnCaster`，`result` 為 1 才播 `successEffectId` | 目標不在視野也會播 | 加上目標在視野的條件 |
| 補血數字 | `AL_HEAL`、`AB_HIGHNESSHEAL`、`AB_CHEAL` 的 level 欄位是補血量，綠色 HEAL 數字，播 `_heal_effect.wav` | 只有 AL_HEAL，顯示「+N」 | 三個技能都顯示，綠色、往上飄、淡出，播音效 |
| 受擊動作 | `onEntityWillBeHitSub`：有傷害且不是 endure（action 4／9）或 lucky（11）時，每一段在 `attackMT + 200 i` 受擊 | 一次、立刻受擊 | 每段各受擊一次，時間照 JS |
| 傷害數字 | 每段 `damage / count`，在 `attackMT + 200 i` 出現；目標不是玩家且多段時另外顯示累計（黃色 COMBO，最後一段 COMBO_FINAL，3000 ms）；打玩家是紅色；沒傷害不顯示 | 一次顯示總傷害；0 傷害顯示「Miss」 | `skill_flow::damage_numbers`，數字照 `Damage.js` 的顏色、時間，往右上飄、淡出。2026-12-29 起改用原版的圖和動作，見 [329](329-damage-numbers.md) |
| 技能失敗訊息 | `onSkillResult` 依 skill、NUM、cause 對應 msgstringtable 列號；1536 代入物品名與數量 | 「技能 failed (cause N)」 | `skill_flow::failure_message`，例如武器不符顯示「用這武器無法使用此技能」；沒有對應列號（cause 0、14、100 等）時保留原本的「failed (cause N)」 |
| 地面技能 | `onSkillToGround` 只播 `effectId`（位置在格子），施放者除了位移類技能外不另外做動作；格子效果來自 ZC_SKILL_ENTRY | 已正確 | 不變（施法姿勢在施法時間結束後回到站立，JS 會一直停在 SKILL 第一格直到下一個動作，這點不同，待使用者決定） |

程式位置：`ro_client/src/skills/skill_flow.hpp`／`.cpp`（純函式，有單元測試）、`ro_client/src/net/online_skills.cpp`、`ro_client/src/net/online.hpp`（`unit_kind`、`shout_skill`、`statuses` 的時間與順序）、`ro_client/src/app/client_update.cpp`（popup 依各自壽命移除）、`ro_client/src/render/render_overlays.cpp`（數字的移動方式）。

測試用工具：`--ui-test` 新增兩個步驟。`cast ID self|monster|cell DX DY` 用已學的等級對自己、最近的魔物或主角相對格子施放技能；`move X Y` 只移動滑鼠（看狀態圖示的說明框）。程式在 `game_windows.cpp`、`client_app.cpp`。

## 3. 代表職業實測（2026-12-06，skilltest1，prt_fild01，對 `@monster 2410`（DUMMY_100）施放）

每個技能各存兩張截圖：`<前綴>_<技能ID>_a.png`（施放後約 0.5～1.5 秒）與 `_b.png`（再過 1 秒）。表中「結果」以 `--trace` log 為準，截圖用來確認畫面。

### 3.1 Cardinal（4256，前綴 `cd`、`cd2`、`s15`）

| 技能 | ID | 結果 |
| --- | --- | --- |
| 治癒術 AL_HEAL | 28 | 施法條、頭上「治癒術 !!」、綠色補血數字 3682、治癒效果 |
| 高階治癒術 AB_HIGHNESSHEAL | 2051 | 補血數字 11782、效果 |
| 燦爛聖光 AB_CHEAL | 2043 | 補血數字、效果 |
| 博愛治癒 CD_DILECTIO_HEAL | 5280 | 施法 1500 ms，`ef_cd_dilectio_heal`／`_cast` STR 有讀也有畫 |
| 聖光治癒 CD_REPARATIO | 5268 | 施法 2000 ms，`ef_cd_reparatio`／`_cast` |
| 治癒誓言 CD_MEDIALE_VOTUM | 5269 | 狀態 1197 圖示，效果 |
| 光耀天命 CD_ARGUTUS_VITA | 5271 | 狀態 1198 |
| 爆裂聖光 CD_PRESENS_ACIES | 5275 | 狀態 1200 |
| 全心奉獻 CD_RELIGIO | 5281 | 狀態 1227 |
| 祝福讚歌 CD_BENEDICTUM | 5282 | 狀態 1228 |
| 慈悲術 AB_CLEMENTIA | 2041 | 天使之賜福狀態 |
| 制裁謳歌 CD_ARBITRIUM | 5273 | LockOn、2 段傷害（白 144778 ×2，黃色累計 289556），受擊 |
| 聖靈鎮魂 CD_FRAMEN | 5284 | 傷害數字與音效。`ef_cd_framen` 在 EffectTable 只有 WAV 一列（`appearance_db.json`），所以沒有畫面效果，這是資料本身如此 |
| 聖光打擊 CD_PETITIO | 5283 | 裝備 Mace（1501）後兩筆傷害數字；沒武器時顯示「用這武器無法使用此技能」 |
| 破壞擊 CD_EFFLIGO | 5277 | 7 段 `ef_cd_effligo_hit`，傷害與累計數字 |
| 神聖權能 CD_COMPETENTIA | 5278 | AP 足夠時施法 4000 ms 成功；AP 不足時 cause 100（`USESKILL_FAIL_AP_INSUFFICIENT`，rathena `src/map/clif.hpp`） |
| 驅魔風暴 CD_PNEUMATICUS_PROCELLA | 5279 | 地面技能，skill unit type 276 出現，對假人造成傷害 |

1.5 倍縮放（`s15_5283_a.png`、`s15_28_a.png`）：傷害數字、補血數字、頭上技能名稱的位置與 1 倍等比例。

AP：`@allstats` 不會給 AP，rathena 的 max AP 依 base level 計算（`src/map/status.cpp` `status_calc_maxap_pc`）。測試時先 `@blvl` 到 250、登出，再用 SQL 把 `char.ap` 設成 `max_ap`（200）。

### 3.2 Arch Bishop（4057，前綴 `ab`）

| 技能 | ID | 結果 |
| --- | --- | --- |
| 審判 AB_JUDEX | 2038 | 施法 740 ms，傷害數字 |
| 謳歌 AB_ADORAMUS | 2040 | 雷柱效果，兩筆傷害 8090、4820 |
| 二道聖光 AB_DUPLELIGHT | 2054 | 狀態 350 |
| 感恩歌 AB_PRAEFATIO | 2045 | 狀態 19 |
| 祈禱文 AB_ORATIO | 2046 | 施放成功 |
| 淨化 AB_RENOVATIO | 2050 | 狀態 336 |
| 羔羊歌頌／折枝讚頌 | 2047／2048 | 狀態 331、332 |
| 十字驅魔攻擊 PR_MAGNUS | 79 | 33 格 skill unit（type 132），大十字效果與傷害數字 |
| 聖靈降臨祈禱 AB_EPICLESIS | 2044 | cause 14（`USESKILL_FAIL_ANCILLA`，沒帶 Ancilla），沒測到效果 |
| 治癒術對魔物 | 28 | 綠色補血數字出現在假人頭上 |

### 3.3 Priest（8，前綴 `icons`）

AL_BLESSING（34）、AL_INCAGI（29）、AL_ANGELUS（33）、PR_MAGNIFICAT（74）、PR_IMPOSITIO（66）、PR_KYRIE（73）都有狀態圖示；PR_GLORIA（75）這次沒送出（`use_skill` 查到的等級是 0，`@allskill` 後的技能清單裡沒有，原因沒追）。

### 3.4 Knight（7，前綴 `kn`）

| 技能 | ID | 結果 |
| --- | --- | --- |
| 狂擊 SM_BASH | 5 | 動作 10、傷害 1455、hit 效果 0／1 |
| 怪物互擊 KN_BOWLINGBASH | 62 | 沒有施法條（`hideCastBar`），施放者效果 149，2 段傷害與黃色累計 3680 |
| 怒爆 SM_MAGNUM | 7 | 傷害、hit 效果 49／17 |
| 霸體 SM_ENDURE | 8 | 狀態 1 |
| 反擊 KN_AUTOCOUNTER | 61 | 1000 ms 施法條、狀態 43 |
| 挑釁 SM_PROVOKE | 6 | 對 Boss 類的假人沒有回應 |

Swordman 的技能（5、6、7、8）用 Knight 一起測。Rune Knight 沒測到（見 §5）。

### 3.5 Wizard（9，前綴 `wz`）

MG_NAPALMBEAT 11、MG_SOULSTRIKE 13、MG_COLDBOLT 14、MG_FROSTDIVER 15、MG_FIREBALL 17、MG_FIREBOLT 19、MG_LIGHTNINGBOLT 20、WZ_JUPITEL 84、WZ_EARTHSPIKE 90 都有施法條、施法光環、LockOn 與傷害數字（多段的有黃色累計）；冰凍術對 Boss 凍不住，顯示「冰凍術 failed (cause 0)」。地面技能 MG_FIREWALL 18（type 127，三格）、MG_THUNDERSTORM 21、WZ_STORMGUST 89（type 134，多格）都有 skill unit，截圖看得到火牆與暴風雪；WZ_HEAVENDRIVE 91、WZ_METEOR 83、WZ_VERMILION 85 有施法與魔法陣，落下的效果在截圖時間點不一定拍到。WZ_FROSTNOVA 88 有傷害。這個位置被樹擋住，截圖只看得到部分效果（`--occluder-fade` 沒有調）。

### 3.6 Hunter（11，前綴 `ht`）

AC_DOUBLE 46（Bow 1701 + 箭 1750）：2 段傷害與累計；AC_CONCENTRATION 45：施放成功；HT_LANDMINE 116、HT_SHOCKWAVE 118：skill unit 147、148 出現，地雷被假人觸發爆炸。AC_SHOWER 47 在 renewal 是地面技能，用 `monster` 目標沒送出；HT_BLITZBEAT 129 用 `@option 0 16 0` 給鷹後仍 cause 0；HT_ANKLESNARE 117、HT_FREEZINGTRAP 121、HT_CLAYMORETRAP 123 是 cause 0（推論：格子已有陷阱或太近）。

## 4. 交給 skill-fx 的效果問題

- CD_MEDIALE_VOTUM（5269）、CD_ARGUTUS_VITA（5271）、CD_ARBITRIUM（5273）、CD_PRESENS_ACIES（5275）、CD_REPARATIO（5268）播放時，效果周圍有一大塊深色方塊（`cd_5269_b.png`、`cd_5271_b.png`、`cd_5273_b.png`、`cd_5275_b.png`、`cd_5268_b.png`）。效果 ID 分別是 `ef_cd_mediale_votum`、`ef_cd_argutus_vita`、`ef_cd_arbitrium`、`ef_cd_presens_acies`、`ef_cd_reparatio`（都是 STR）。推論是 STR 圖層的混色或透明處理，屬於 `skill-fx` 的範圍，這裡沒改。

## 5. 沒做到或沒測到

- Rune Knight、Acolyte、Swordman、Magician、Archer 一轉沒有單獨換職業測；一轉技能在二轉、三轉裡一起測過。Rune Knight 的符文技能需要符文道具，這次沒準備。
- 失敗原因沒有 roBrowserLegacy 對照列號的（cause 0、14、100 等），仍顯示「failed (cause N)」；官方 client 對這些原因顯示什麼沒查到。
- 地面技能施法結束後，roBrowserLegacy 會一直停在 SKILL 第一格到下一個動作；這裡是施法時間結束就回到站立。待使用者決定。
- 傷害數字用字型畫，不是 roBrowserLegacy 的數字圖片（`Damage.js` 用 sprite），移動曲線依 `Damage.js` 的公式換成螢幕像素（每格約 10 px 是推論）。
- 很多截圖被樹擋住或時間點太早（施法 2～4 秒的技能），結果以 log 為準。
- 召喚的假人每個職業測完都用 `@killmonster` 清掉（log 有「All monsters killed!」）。

## 6. 驗證

- 建置零錯誤；`ctest` 41 項全過（新增 `ro_skill_flow_test`：圖示位置、小地圖下方起點、扇形、時間文字、多段傷害數字、顏色、補血技能、失敗訊息列號、技能名稱顯示規則）。
- `--list-modules --check ro_client/tests/modules_expected.txt`：`OK 15 modules, 15 phases, 184 module claims, 4 shared IDs, 0 failures`。
- `--list-handlers --check ro_client/tests/packet_handlers_expected.txt`：`OK 179 handlers expected, 179 registered, 0 failures`。
