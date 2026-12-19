# 325 技能與攻擊的角色動作（skill-motion）

> 分支：`feature/ro-client-motion`（2026-12-07）
> 目標：施法者和目標的動作跟原版 client 一致，包括詠唱姿勢、攻擊或技能動作、停格、受擊、回到哪一種待機、播放速度。

參考來源與授權：roBrowserLegacy、open-midgard 是 GPL-3.0，只讀行為，沒有複製程式碼。rustnarok-client（MIT OR Apache-2.0）這次也只參考行為。

## 1. 動作的資料模型

舊做法是 `OneShot`：把整段動作拉長或壓縮到一個時間（例如 holdDelay 400 ms）。roBrowserLegacy 的做法不一樣，所以整個換掉。

- roBrowserLegacy `src/Renderer/Entity/EntityAction.js` `setAction` 的參數是 `{action, frame, length, speed, repeat, play, next}`。`next` 是下一個動作，`next.delay` 大於 1e9 時是絕對時間（`tick + holdDelay`），否則是從動作播完那一刻起算。
- `src/Renderer/Entity/EntityRender.js:922` `calcAnimation`：播放中、不重複的動作，格數是 `min(floor(t / delay), count - 1) + frame`，播到最後一格就停住，再套用 `next`。`play: false` 停在指定格，而且不會套用 `next`。`repeat` 會循環。
- 本 client 改成一串步驟：`ro_client/src/world/actor_motion.hpp` 的 `Step`（動作、起始格、長度、速度、repeat、play、`not_before`、`after_end`、`cut`）。`locate()` 在繪製時算出現在是哪一步、哪一格。`Character` 只累計經過的時間，不需要知道 ACT 的格數。
- 每格時間：ACT 的 `interval × 24`（本 client 和 open-midgard 都這樣算）；roBrowserLegacy 用 `× 25`（`EntityRender.js` getAnimationDelay）。`speed` 不為 0 時直接當每格毫秒數。

## 2. 這次修正的項目

| # | 項目 | 依據 | 位置 |
| --- | --- | --- | --- |
| 1 | 停格列：KN_AUTOCOUNTER 停在 ATTACK 第 0 格；MO_INVESTIGATE、MO_FINGEROFFENSIVE 停在 SKILL 第 4 格；MO_BLADESTOP 停在 SKILL 第 3 格（它的 `next` 3000 ms 因為 `play: false` 永遠不會觸發） | `upstream/roBrowserLegacy/src/DB/Skills/SkillAction.js` | `skill_action.cpp` `steps()`、`skill_action_table.inc` |
| 2 | 攻擊類技能（`makeAttackSkillAction`）結束後接 READYFIGHT（4），時間是 `tick + holdDelay`；一般技能（DEFAULT，`makeGenericSkillAction`）接 IDLE。holdDelay = `max(attackMT, 400)`，沒有 attackMT 時是 400 | `SkillAction.js:18`、`:41`、`:64`、`:364` | `skill_action.cpp` `steps()` |
| 3 | 動作照 ACT 自己的速度播，播完停在最後一格，等到 holdDelay 才換下一個動作，不再拉長 | `EntityRender.js:922` `calcAnimation` | `actor_motion.cpp`、`render_world.cpp` `draw_doll` |
| 4 | 攻擊切片：武僧系空手或拳套是 `{0, 5}`，Doram 空手是 `{0, 4}`；MO_TRIPLEATTACK 等技能列自己的切片（拳套時 5、4） | `SkillAction.js` `makeSliceAttackAction`、`getSkillAttackSlice`；`EntityAction.js` `getAttackSlice` | `skill_action.cpp` `attack_slice()`、`apply_attack_slice()` |
| 5a | 連續揮擊：AS_SONICBLOW 8 下、CG_ARROWVULCAN 9 下、GC_CROSSIMPACT（2022）7 下。第一下照 ACT 速度，之後每下 `speed: 30`（每格 30 ms），最後立刻接 READYFIGHT。取代舊的「每下 240 ms」猜測 | `SkillAction.js:435` 起的巢狀 `next` | `gen_skill_action.py` 產生 `chain`、`chain_speed` |
| 5b | 位移類地面技能：姿勢只維持在 `fastMoveTo` 的移動期間，`max(1, hypot(dx, dy) × 15)` ms，移動結束設 IDLE；原地施放（同一格）不擺姿勢。取代舊的 600 ms 猜測 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js:149`、`:164`、`:177`、`:190`；`src/Renderer/Entity/EntityWalk.js:502` `fastMoveTo` | `online_skills.cpp` `on_zc_notify_groundskill` |
| — | AC_SHOWER 每格 50 ms；舞蹈類 SKILL 第 1 格起 3 格、每格 250 ms、循環 | `SkillAction.js` | 產生的表 |
| 8a | 一般攻擊：玩家每格 `attackMT / m_attackMotion` ms（attackMT 上限 864、預設 432；`m_attackMotion` 通常 6，男性初心者 5.85），停到 `tick + attackMT`（弓改用命中時間）再接 READYFIGHT；魔物照 ACT 速度，之後 IDLE | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:590` `onEntityAction`、`:623`、`:646`、`:656` | `online_motion.cpp` `attack_steps()` |
| 8b | 受擊：每一下在 `attackMT + 200 × i`（左手 `+350 × i`）播 HURT，照 ACT 速度，播完再過 attackedMT（預設 288）接 READYFIGHT（非玩家接 IDLE）。endure（4、9）和 lucky（11）不播。舊做法是封包一到就播、拉長到 attackedMT | `Entity.js:101`、`:104`、`:2807` `onEntityWillBeHitSub` | `online_motion.cpp` `schedule_hurts()`、`hurt_steps()` |
| 8c | 死亡：非玩家等最後一下命中（`_deathSyncTick`）再加 200 ms 才倒下；DIE 播一次停在最後一格，5000 ms 內淡出後移除。玩家倒下後留在畫面上 | `Entity.js:102`、`:293` `onEntityVanish`、`:390`；`src/Renderer/Entity/Entity.js:516`、`EntityRender.js:1139` | `online_units.cpp`、`online_motion.cpp` `start_death()`、`render_world.cpp` 淡出 |
| — | 撿東西：PICKUP 照 ACT 速度播完接 IDLE（原本固定 300 ms）；坐下、站起、白刃取物結束會清掉停格動作 | `Entity.js` `onEntityAction` | `online_units.cpp`、`online.cpp` |

READYFIGHT 只有玩家有：`EntityAction.js` 只為 TYPE_PC 設 4，其他種類是 -1，`setAction` 會當成 IDLE（`online_motion.cpp` `ready_step()`）。

## 3. 三個參考不一致的地方（第 6 項）

本 client 都維持 roBrowserLegacy 的做法。open-midgard 是對原版 client 的還原，一併列出。

| 情況 | roBrowserLegacy | rustnarok-client | open-midgard | 本 client |
| --- | --- | --- | --- | --- |
| 沒有詠唱時間的技能 | 播 SKILL，接 READYFIGHT（`Entity.js:1742` `onEntityCastSkill`） | 不動（`upstream/rustnarok-client/src/skill_motions.rs:551` `cast_moves`） | 自己的角色等伺服器結果才動（`upstream/open-midgard/src/gamemode/GameModePacket.cpp:5457` `HandleSkillCastAck`，`castTimeMs <= 0 && ownedCaster` 時 return） | roBrowserLegacy |
| 一般地面技能 | 不設動作（`Skill.js` `onSkillToGround` 只處理位移技能） | 播技能動作、轉向目標格，再接 READY（`upstream/rustnarok-client/src/game.rs:3552` `skill_motion`） | 轉向目標格，`SetState(skillMotionType)`，預設播一次 SKILL（`upstream/open-midgard/src/world/GameActorMsgHandler.cpp:684` `Am_Groundskill`） | roBrowserLegacy |
| 魔物放傷害技能 | 照 SkillAction 表，DEFAULT 是 SKILL，魔物沒有 SKILL（-1）所以 IDLE | 播攻擊動作 | 未查 | roBrowserLegacy |

為什麼沒有改用 rustnarok：這三項沒有一項能從程式碼看出 rustnarok 明顯比較對。第二項 open-midgard 和 rustnarok 一致，是最可能需要改的地方，但要不要改由使用者決定。

## 4. 地面技能詠唱完之後，是維持詠唱姿勢還是站起來？（第 7 項，只列資料）

| 參考 | 行為 | 出處 |
| --- | --- | --- |
| roBrowserLegacy | 詠唱姿勢是 SKILL 第 0 格、`play: false`、`next: false`。地面技能封包不設動作（位移技能除外），所以姿勢會一直維持到下一個動作（走路、攻擊、受擊） | `Entity.js:1742` `onEntityCastSkill`；`Skill.js` `onSkillToGround` |
| rustnarok-client | 詠唱期間 `hold_for(cast_pose, cast_ms)`；地面技能封包到時播一次技能動作（ACT 速度），然後 READY | `upstream/rustnarok-client/src/game.rs:3552`、`src/events.rs:3985` |
| open-midgard | 詠唱狀態 8 停在動作 96，直到伺服器送來下一個狀態；地面技能封包讓角色轉向目標格並播技能動作（狀態 7），結束後回到狀態 0。因為前一個狀態是 7（不是受擊、攻擊、詠唱），`CPc::SetState(0)` 不會切到 READYFIGHT（動作 32），角色站起來 | `upstream/open-midgard/src/world/GameActor.cpp:1782`、`:8774` 起；`GameActorMsgHandler.cpp:684` |

本 client 目前在詠唱時間到時結束詠唱姿勢、回到站立（`online_skills.cpp`，`pose(12, 12, delay)`），跟三者都不完全一樣。可能的選項：

1. 照 roBrowserLegacy：詠唱姿勢一直停到下一個動作。
2. 照 open-midgard：地面技能封包到時播一次 SKILL，然後站立。
3. 照 rustnarok：地面技能封包到時播一次 SKILL，然後 READY。
4. 維持現狀。

## 5. 實機檢查

2026-12-07，帳號 `skilltest1`，`prt_fild05` 222,242，用 sweep 新選項 `--sweep-motion-shots 0,150,300,500,800,1200,2000` 在技能第一個效果或數字出現後的這幾個時間點各截一張圖（`ro_client/src/sweep/skill_sweep.cpp`）。結果在 `assets/skill-test/motion/run1/`（`results.tsv`、`shots/*_m{ms}_on.png`）。

| 技能 | 看到的 |
| --- | --- |
| SM_BASH（5） | 0 ms 揮擊中；2000 ms 是戰鬥待機姿勢 |
| AS_SONICBLOW（136） | 300 ms 還在連續揮擊；2000 ms 回到戰鬥待機 |
| MO_INVESTIGATE（266） | 2000 ms 仍停在出拳的那一格 |
| MG_THUNDERSTORM（21） | 第一個效果出現時已經站起來（第 4 節的現狀） |
| MO_BODYRELOCATION（264） | 伺服器沒有回地面技能封包（推論：沒有氣彈），沒測到位移姿勢 |

## 6. 測試

- `ro_client/tests/skill_motion_test.cpp`（`ro_skill_motion_test`）：格數與時間（照 ACT 速度、切片和 speed、停格不接 next、holdDelay 後接 READYFIGHT、受擊後 attackedMT、cut），以及各技能的步驟（Bash 玩家／魔物、DEFAULT、反擊、浸透勁、白刃取物、三段掌拳套／鈍器、音速投擲 9 步、箭雨 50、舞蹈循環、加速術 IDLE、基本技能不動）。
- `ctest` 50 個測試全部通過；`--list-modules --check`、`--list-handlers --check` 通過。

## 7. 還沒做

- 第 4 節詠唱結束後的姿勢，等使用者決定。
- 第 3 節三個不一致的地方，等使用者決定。
- 位移技能的姿勢有了，但角色本身還是用原本的移動方式，沒有改成 `fastMoveTo` 的每格 15 ms 直線移動。
- MO_BODYRELOCATION 等位移技能沒有實機截圖（需要先準備氣彈）。
- 死亡時間只照 roBrowserLegacy。rustnarok 是命中那一刻倒下、屍體 6120 ms 淡出（`upstream/rustnarok-client/src/main.rs:637`、`:914`），這點沒有採用。
- 玩家死亡動作：roBrowserLegacy 用 `repeat: is_pc` 循環（`src/Renderer/Entity/Entity.js:507`）；本 client 照 rustnarok 和 open-midgard（PC 死亡動作 64 type 1，停格）停在最後一格。
- ACT 每格時間 ×24 和 roBrowserLegacy 的 ×25 差 4%，沒有改。
