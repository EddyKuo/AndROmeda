# 生命體 AI、取消詠唱、技能動作與弓的音效（skill-polish）

分支 `feature/ro-client-skill-polish`。這輪做了五件事：

1. 生命體會自己找怪打：client 端的最小 AI，預設關閉。
2. 取消詠唱時，收掉 `castLoop` 效果和詠唱特效。
3. 3D 列也走 `renderBeforeEntities`。
4. 技能命中時，照 `SkillAction.js` 選動作，不再固定播動作 5。
5. 弓的揮擊音效：查清楚來源，並修掉同方向連續攻擊會漏播的問題。

截圖與 log 放在 `<tmp>/skill-polish/`，沒有 commit。

## 檔案

| 檔案 | 內容 |
|------|------|
| `ro_client/src/skills/homun_ai.hpp/.cpp` | `HomunAi`：決定生命體要打誰、什麼時候回主人身邊 |
| `ro_client/src/skills/skill_action.hpp/.cpp` | 技能命中時的動作（`SkillAction.js`＋`EntityAction.js`） |
| `ro_client/src/skills/skill_action_table.inc` | 由 `tools/datagen/gen_skill_action.py` 從 `SkillAction.js` 產生（206 列） |
| `ro_client/src/skills/cast_cancel.hpp/.cpp` | 取消詠唱時要移除哪些效果 |
| `tools/datagen/gen_skill_action.py` | 產生上面的 `.inc` |
| `ro_client/tests/skill_polish_test.cpp` | 單元測試 `ro_skill_polish_test` |

改到的既有檔案（只加接點）：

- `ro_client/src/app/main.cpp`：`zc_notify_skill` 改用 `skill_action::choose()`；`zc_notify_act`、`zc_notify_skill` 把命中事件交給 `homun_ai.on_hit()`；`zc_dispel` 排進 `cast_cancels`，主迴圈移除效果；3D 列的延後繪製；每幀呼叫 `HomunAi::update()`；`--homun-ai` 選項；`Character::plays` 計數（§5）。
- `ro_client/src/windows/companion_data.hpp`：加 `attack_target()`、`retreat()`。
- `ro_client/src/effects/effect_order.hpp`：`Tag` 加 `owner`（效果的 ownerAID）。
- `ro_client/src/windows/settings_window.hpp/.cpp`、`preferences.cpp`、`game_windows.cpp`：設定值 `homun_ai`、設定視窗的「生命體」一列、`Client.homunAI`、`/homai`。
- `ro_client/CMakeLists.txt`：新檔與新測試。

## 1. 生命體自動戰鬥

### 1.1 查到的來源

- roBrowserLegacy 用 `src/Core/AIDriver.js` 執行官方 client 的 `AI/AI.lua`（第 463 行起載入 `AI/Util.lua`、`AI/Const.lua`、`AI/AI.lua`，有 `AI/USER_AI/` 時改用自訂版）。twRO 的 GRF 沒有這些腳本（[companions.md](companions.md) §2.2 查過）。
- Gravity 預設 AI 的公開副本：GitHub `Shaktohh/AzzyAI` 的 `DEFAULT/AI.lua`、`DEFAULT/Util.lua`、`DEFAULT/Const.lua`（最後修改的 commit `a079deab`，2026-12-05 用 `gh api` 下載查看）。已記在下面，`docs/research/references.md` 合併時再補。
  - `OnIDLE_ST`：先 `GetOwnerEnemy`（目標是主人的單位，取離生命體最近的），再 `GetMyEnemy`，都沒有而且離主人超過 3 格就切到 `FOLLOW_ST`。
  - `GetMyEnemy`：Lif、Amistr 用 `GetMyEnemyA`（目標是生命體自己的單位）；Filir、Vanilmirth 用 `GetMyEnemyB`（視野內任何魔物，取最近的）。
  - `OnCHASE_ST`、`OnATTACK_ST`：目標離開視野（`Util.lua` `IsOutOfSight`：超過 20 格）或死亡才放棄。
  - 距離用 `Util.lua` `GetDistance`：`floor(sqrt(dx² + dy²))`。
  - 預設 AI 沒有「HP 低就退回」的規則。
- openkore：
  - `src/AI/Slave.pm` `processAutoAttack`：`homunculus_attackAuto_party` 開啟時，主人打過（`dmgFromYou`、`missedFromYou`）或打主人的魔物會進入 party 清單，優先於一般魔物。
  - `control/config.txt`：`homunculus_followDistanceMax 10`（也用來當 `attack_follow_distance`）、`homunculus_teleportAuto_hp 10`（低 HP 時傳送，不是退回）。
  - `control/timeouts.txt`：`ai_homunculus_check_monster_auto 0.2`、`ai_homunculus_standby 2`。
- rathena 端行為沿用 [companions.md](companions.md) §2.2：`CZ_REQUEST_ACTNPC` 只打一下，所以由 `CompanionData::update()` 每 500 ms 重送、超出距離先走過去。

### 1.2 規則（`HomunAi::update()`）

每 200 ms 判斷一次（`ai_homunculus_check_monster_auto 0.2`）：

1. HP 低於 25% 時進入「退回」：放下目標、送 `CZ_REQUEST_MOVETOOWNER`（離主人超過 3 格時，最多一秒一次）；HP 回到 50% 才恢復戰鬥。25% 和 50% 是本專案自己定的，預設 AI 沒有這條。
2. 目前的攻擊目標還活著、在 20 格內，就繼續打（`CHASE_ST`／`ATTACK_ST`）。
3. 依序挑選，每一類都取離生命體最近的：
   - 5 秒內打過主人的魔物（對應 `GetOwnerEnemy`）
   - 5 秒內被主人打過的魔物（對應 openkore `attackAuto_party`）
   - 5 秒內打過生命體的魔物（對應 `GetMyEnemyA`）
4. 模式 2（主動）時，再找離主人 10 格內的任何魔物（對應 `GetMyEnemyB`，範圍取 openkore `homunculus_followDistanceMax 10`）。2026-12-06 依使用者決定改成照 roBrowserLegacy `src/Core/AIDriver.js` `GetActors`：以生命體／傭兵自己為中心，取距離（`sqrt(dx²+dy²)`）小於 32 的最近一隻，不限主人距離，見 [verify-companions.md](verify-companions.md) §8。

封包沒有 `V_TARGET`（Lua 的 `GetV(V_TARGET, id)`），所以「目標是主人」改用「最近 5 秒內有 `ZC_NOTIFY_ACT`／`ZC_NOTIFY_SKILL` 從它打向主人」來判斷，這是**推論**；5 秒也是本專案定的。決定攻擊後交給 `CompanionData::attack()`，走路與重送攻擊沿用上一輪的程式。

### 1.3 開關

| 方式 | 說明 |
|------|------|
| 設定視窗（Alt+O） | 新增「生命體」一節，「自動戰鬥（/homai）」按鈕在「關閉 → 協助主人 → 協助＋主動」之間切換 |
| `/homai` | 依序切換；`/homai 0`、`/homai 1`、`/homai 2` 直接指定。roBrowserLegacy 沒有這個指令（它跑 Lua AI），是本專案自訂的 |
| 偏好設定 | `Client.homunAI=0/1/2`，預設 0 |
| `--homun-ai 0\|1\|2` | 測試用；有給的話不讀也不寫偏好設定裡的值（同 `--no-fog` 的做法） |

設定視窗截圖：`settings.png`（同時看得到聊天框的「生命體自動戰鬥：協助主人」）。

### 1.4 實測（prt_fild08 170,370，Lif）

| 項目 | 做法 | 結果 |
|------|------|------|
| 協助（被打） | `--homun-ai 1`，`@monster 1184 1`（主動型綠棉蟲，`upstream/rathena/db/re/mob_db.yml` Ai 04） | 綠棉蟲先打生命體，trace `homun ai: attack 110029483 (attacks the homunculus)`，接著連續送 `0x0233`，綠棉蟲死亡（`a.log`、`a_grid.png`） |
| 協助模式不主動 | 同一場，`@monster 1002 1` 放一隻波利在旁邊 | 4 秒內沒有送 `0x0233`，Lif 站著不動（`a_0.png`、`a_4.png`） |
| 主動 | 同一場 `/homai 2` | `homun ai: attack 110029482 (nearby)`，之後連續找附近的魔物打（`a_6.png`） |
| 協助（主人攻擊） | Archer 拿弓，`--auto-attack --homun-ai 1`，`@monster 1002 3` | 每次主人射箭後都出現 `homun ai: attack … (attacked by the owner)`，Lif 跟著打同一隻（`b2.log`、`b_strip.png`） |
| 低 HP 退回 | 下線時把 `homunculus.hp` 改成 40／305，`--auto-attack --homun-ai 2` | `homun ai: back to owner (hp 40/305)`，送 `0x0234`，整場沒有送 `0x0233`；主人打波利時 Lif 一直站在旁邊（`r.log`、`r_strip.png`） |

第一次在 prt_fild01 204,208 測，截圖被樹擋住（`s1_strip.png`），所以改到 prt_fild08。

## 2. 取消詠唱

照 `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js` `onEntityCastCancel`（`ZC_DISPEL`，`Network.hookPacket` 在第 3060 行）：

- `EffectManager.remove(null, GID, [12, 1709, 54, 55, 56, 57, 58, 59, 830, 2368, 454, 60, 513, 831, 840, 841, 842, 843, 845])`：owner 是施放者、ID 在清單裡的效果。
- `EffectManager.removeCastLoops(GID)`（`src/Renderer/EffectManager.js`）：owner 是施放者、標了 `castLoop` 的列。

做法：`effect_order::Tag` 多記 `owner`（`EffectEvent::unit`，對應 `EF_Init_Par.ownerAID`）。收到 `ZC_DISPEL` 時把施放者排進 `Online::cast_cancels`，主迴圈用 `cast_cancel::removes()` 從 `playing_effects` 刪掉符合的列。

`EF_LOCKON`（60）在 `onEntityCastSkill` 裡的 owner 是目標，不是施放者，所以 JS 的 `remove` 不會刪到它；這裡照做。

### 實測

Archer，`@useskill 5479 1 Tester2`（`SS_SHINKIROU`，`upstream/rathena/db/re/skill_db.yml`：CastTime 2000、SP 25；`beginCastEffectId` 1774 是 castLoop＋renderBeforeEntities 的 STR），700 ms 後 `@heal -1`。`@heal` 負值會呼叫 `status_damage`（`upstream/rathena/src/map/atcommand.cpp` ACMD_FUNC(heal)），`status_damage` 再呼叫 `unit_skillcastcancel(target, 2)`（`upstream/rathena/src/map/status.cpp`），技能預設 `CastCancel: true`。

```
casting 海市蜃樓 (2641 ms)
effect 1774: data/texture/effect/mystery_illusion/.../mystery_illusion_cast_bottom.str
[map] <- 0x01b9 (6)
cast cancel 2000001: removed 1 effect rows
```

`c_strip.png`：左邊是詠唱中（詠唱條和腳下的圈），右邊是取消後（都消失了）。log 在 `k.log`。

## 3. 3D 列的 `renderBeforeEntities`

上一輪只有 Cylinder 和 STR 列會延後到畫單位之前（[render-gaps.md](render-gaps.md) §3.1）。這輪 3D 列（含 2D、帶 SPR 的 3D）在 `before_units` 時也改用 `effects_before_units.effect()`，一樣晚一幀。

離線比對：effect 321 只留 3D 列（`pok1.tga`，`size` 放大到 120 方便看），一份保留 `renderBeforeEntities`、一份拿掉：

```
ro_client --mute --no-bgm --no-prefs --map prontera --cell 156,191 --appearance only3d_before.json \
  --effect-test 321 --effect-shot-ms 1300 --screenshot d3_before.bmp
```

`d3_compare.png`：左邊（有 before）角色在光點前面，顏色正常；右邊（沒有）光點蓋在角色腿上，腿被洗白。

## 4. 技能命中的動作

照下面三處移植，寫在 `skill_action::choose()`：

- `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js` `onEntityUseSkillToAttack`：施放者不是死亡或坐下時才換動作。技能在表裡就用表；不在表裡時，Doram 用 `DEFAULT_DORAM`、Monk 系用 `DEFAULT_MONK`，其餘用 `DEFAULT`。
- `upstream/roBrowserLegacy/src/DB/Skills/SkillAction.js`：`tools/datagen/gen_skill_action.py` 讀成 `skill_action_table.inc`。`makeAttackSkillAction`、`makeGenericSkillAction`、`makeSliceAttackAction`、`false`、`function` 五種寫法都會解析。`SKID_BD_ROKISWEIL` 不在 `SkillConst.js`，JS 裡是 `SkillAction[undefined]`，所以略過。
- `upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js`：各單位類型的動作編號（玩家 SKILL 12、PICKUP 3、READYFIGHT 4；生命體 ATTACK 2、ATTACK2 5；魔物只有 IDLE、WALK、ATTACK 等）。`setAction(ATTACK)` 遇到玩家時，依武器選 ATTACK1/2/3（`weapon_look::attack_action`）；類型沒有 ATTACK（-2）就改成 ATTACK1；名稱是 -1 時播 IDLE。
- Doram、Monk 職業清單：`src/DB/Jobs/JobClassification.js` `isDoram`、`src/DB/Jobs/JobGroups.js` `S_JOBS_MONK`（ID 查 `JobConst.js`）。

例子（單元測試）：SM_BASH 讓拿弓的 Archer 播 10、魔物播 2；MG_COLDBOLT 不在表裡，玩家播 SKILL 12，魔物沒有 SKILL，播 IDLE；NV_BASIC 是 `false`，動作不變。

### 實測

Archer 拿弓、`@blvl 40`、`@monster 1002 30`：

- `@useskill 7 10 Tester2`（SM_MAGNUM）：trace 有 `skill 7 action 10`（`m.log` 11 行、`n.log` 3 行，一隻命中一行）。`n_strip.png` 第二張是拉弓動作；改之前固定播 5，這個 ACT 的動作 5 沒有弓的圖層（[render-gaps.md](render-gaps.md) §1.4）。
- `@useskill 88 1 Tester2`（WZ_FROSTNOVA，不在表裡）：trace 有 `skill 88 action 12`（DEFAULT → SKILL；`m.log` 19 行、`n.log` 11 行）。截圖被冰柱與生命體擋住，看不出動作，以 trace 為準。
- 波利放的技能 184：`m.log`、`k.log` 有 `skill 184 action idle`（魔物沒有 SKILL 動作，照 JS 播 IDLE）。

### 和 JS 不同、沒做的部分

- `frame`／`length`（Monk 連段只播動作的一段，例如 `MO_TRIPLEATTACK` 從第 5 格播 4 格）：表裡有資料，`Character::OneShot` 沒有起始格，沒做。
- `speed`（`AC_SHOWER` 50、合奏 250）、`repeat`（合奏重複）、`play: false`（`KN_AUTOCOUNTER` 停在第一格）、`next` 連鎖（`AS_SONICBLOW` 8 段、`CG_ARROWVULCAN` 9 段）與之後的 READYFIGHT：都還是「整段動作攤在 attackMT 內播一次」。
- 單位類型取自封包的 objecttype；自己固定當玩家。傭兵、元素、寵物照 `EntityAction.js` 分類。傭兵、元素已實測（見 live-verify.md §7）；寵物已實測（見 live-verify.md §10.1）：`SM_BASH` 播 2（ATTACK），`NPC_WATERATTACK` 播 IDLE。

## 5. 弓的揮擊音效

上一輪推論「ACT 沒有 "atk" 事件」不正確。用暫存的 `py/actsnd.py` 讀 `data0.grf` 的 `data/sprite/인간족/몸통/남/궁수_남.act`（身體 ACT）：

```
sounds ['attack_bow.wav', 'attack_short_sword.wav', 'player_clothes.wav']
80..87 [(1, 'attack_bow.wav')]      ← 動作群 10（ATTACK2）第 1 格
88..95 [(4, 'attack_short_sword.wav')]
```

弓的 ACT（`인간족/궁수/궁수_남_활.act`）沒有音效。所以弓的揮擊音是身體 ACT 直接寫的檔名，不是 "atk"。roBrowserLegacy 的做法：`src/Renderer/Entity/EntityRender.js` 每畫一個圖層（身體、頭、武器……）時，遇到有音效的格就呼叫 `entity.sound.play()`（`src/Renderer/Entity/EntitySound.js`），同一組（action, frame, 檔名）只播一次。`EntityAction.js` `setAction` 會呼叫 `sound.free()`，所以新的動作可以再播。

本專案原本就會播身體 ACT 的音效，上一輪的 `on6.log` 其實已經有 `sound attack_bow.wav`。真正的問題是：同一方向連續攻擊時，（action, frame, 檔名）跟上一次一樣，被當成重複而略過（這輪第一次測的 `b.log`：5 次攻擊只有 4 次有音效）。修法是 `Character::play()` 每次加一的 `plays` 計數也放進去重的鍵，對應 `setAction` 的 `sound.free()`。修正後的 `b2.log`：3 次 `bow attack`，3 次 `sound attack_bow.wav`。

另外，JS `EntityView.js` 第 871 行把武器音效寫進 `_this.attackFile`（單位本身），而 `EntitySound.js` 讀的是 `this.sound.attackFile`。所以有武器圖的時候，JS 遇到 "atk" 其實不會播。本專案遇到 "atk" 仍然照 `WeaponSoundTable` 播，沒有照抄這個差異。

## 6. 測試

```
cmake --build <worktree>/build --config Release
ctest --test-dir <worktree>/build -C Release
```

20 項全部通過，其中新增的 `ro_skill_polish_test` 涵蓋動作選擇、取消詠唱的判斷，以及 AI 的各條規則（模式、記憶 5 秒、退回與恢復、視野外）。

線上測試用 tester2（GM 暫時 99），截圖與 log 在暫存資料夾：`a*.png`／`a.log`（AI）、`b2.log`／`b_strip.png`（弓的音效、主人攻擊時協助）、`r.log`／`r_strip.png`（退回）、`k.log`／`c_strip.png`（取消詠唱）、`n.log`／`n_strip.png`（技能動作）、`d3_compare.png`（3D 列）。

### 測試前後的資料

- 測試前 dump `char`（150001）、`login`（2000001）、`achievement` 列。
- 測試中：`group_id` 99；`class` 改 3、加入弓 1701（equip 34）與箭 1750（equip 32768）；`@makehomun 6001`（homun_id 4）；`@blvl 40`；把 `homunculus.hp` 改成 40。
- 測試後：刪掉生命體 4（`skill_homunculus` 0 筆）、背包 2 筆、`sc_data` 1 筆（type 755）、新增的成就 200005、200006、230201、240002；用 dump 還原 `char` 列；`group_id` 改回 0。重新 dump 比對 `char`、`login`、`achievement`，三份都相同。角色在 prontera 158,191。

## 7. 還沒做

- 技能動作的 `frame`／`length`、`speed`、`repeat`、`next` 連鎖（§4）。
- 生命體 AI 只看生命體，傭兵沒有接；AI 不會自己放技能（預設 AI 的 `MySkill` 永遠是 0，也沒有放）。
- AI 在「待命」模式下也會出手；預設 AI 的 `HOLD_CMD_ST` 只打射程內的敵人，這裡沒有區分。
- 取消詠唱沒有處理 `Session.underAutoCounter` 的 `EF_AUTOCOUNTER`（`Entity.js` 同一個函式）。
- 狀態列在取消後仍顯示「casting 海市蜃樓」（`status_` 沒清），這輪沒改。
- `renderBeforeEntities` 仍晚一幀；粒子（PRIM 類）的 batch 沒有延後。
