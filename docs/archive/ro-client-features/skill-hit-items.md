# 技能命中時機、弓箭普攻、物品欄位、效果列欄位（skill-hit-items）

分支 `feature/ro-client-skill-hit-items`。這輪做四件事：

1. 讀進 `SkillEffect.js` 之前漏掉的鍵，照 roBrowserLegacy 的時機播放。
2. 弓的普通攻擊：箭在攻擊動作的命中格射出，飛行後才算命中。
3. 撿到物品（0x0b41）和其他物品封包，補讀精煉、卡片、隨機選項等欄位。
4. 補上 [effects-final.md](effects-final.md) §3.3 列出的一部分 `EffectTable.js` 欄位。

截圖放在 `<tmp>/skill-hit-items/`，沒有 commit。

## 1. `SkillEffect.js` 漏讀的鍵

### 1.1 盤點腳本

新增 `tools/datagen/skill_effect_keys.py`。它列出 `SkillEffect.js` 每個鍵的四項資料：

- 用了幾個技能
- 檔頭註解有沒有說明
- `build/appearance_db.json` 保留了幾筆
- roBrowserLegacy 其他檔案讀了幾次、C++ 有沒有讀

```
PYTHONIOENCODING=utf-8 python -I tools/datagen/skill_effect_keys.py \
  <repo>/upstream/roBrowserLegacy/src/DB/Skills/SkillEffect.js build/appearance_db.json \
  <repo>/upstream/roBrowserLegacy/src ro_client/src ro_core
```

這輪補上後，表裡有資料的鍵 C++ 都有讀：

| 鍵 | 技能數 | 用到的技能 |
|---|---|---|
| `beforeHitEffectId` | 24 | 太多，不逐一列出 |
| `firstHitEffectId` | 2 | `MG_SOULSTRIKE`、`AC_DOUBLE` |
| `releaseEffectId` | 2 | `AC_SHOWER`（`ef_arrow_projectile`）、`AS_GRIMTOOTH`（123） |
| `hitEffectIdOnCaster`、`beforeHitEffectIdOnCaster` | 1 | `WZ_WATERBALL`（117、116） |
| `hitEffectOnce` | 1 | `MG_FIREBALL` |
| `hideCastBar` | 2 | `KN_BRANDISHSPEAR`、`KN_BOWLINGBASH` |
| `successEffectIdOnCasterByLevel`、`successEffectIdOnTargetByLevel` | 0 | 檔頭有說明，表裡還沒有技能用；照 `EffectManager.js` `spamSkillSuccess` 先做好 |

`successEffectGridIds`、`successEffectIdOnCasterAimed`、`...ByScreenDirection`、`...ByScreenSide`、`successEffectSpinSets`、`successEffectThrowAtTarget` 只出現在檔頭註解，表裡沒有技能用，所以沒做。

### 1.2 播放時機

照 `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js` `onEntityUseSkillToAttack` 移植，寫在 `ro_client/src/skills/skill_hit_effects.cpp` 的 `damage_cues()`。每個封包產生一串 cue（效果 ID、放在施放者或目標、延遲毫秒）：

- 逐次命中 i（`C_MULTIHIT_DELAY` = 200 ms）。條件是目標在視野內、封包有傷害，而且不是「對自己 + action 6」：
  - `beforeHitEffectId`（目標）、`beforeHitEffectIdOnCaster`（施放者）：200·i ms。
  - `hitEffectId`、`firstHitEffectId`（只有第 0 次）、`hitEffectIdOnCaster`：attackMT + 200·i ms。設了 `hitEffectOnce` 的技能只播第 0 次。
- `damageEffectIdOnCaster`／`damageEffectIdOnTarget`：立刻播。
- 兩邊都在視野內，而且 action 不是 SPLASH（5）時：`releaseEffectId` 立刻播；`effectId`／`effectIdOnCaster` 在 attackMT 播。
- attackMT 依 `Entity.js` 的寫法限制在 1～9999。

roBrowserLegacy 用 `startTick = Renderer.tick + 延遲` 排程。本專案改用 `skill_hit::Deferred` 佇列，`main.cpp` 每格呼叫一次 `online->later.run_due(...)`。其他接點：

- 0x01de（`zc_notify_skill`）改用 `damage_cues()`。
- 0x09cb（`zc_use_skill`）多加 `success_by_level()`。
- 詠唱條會跳過設了 `hideCastBar` 的技能。

`--trace` 會多印一行 `skill cue <ids> on target|caster +N ms`。

### 1.3 實測（二連矢 `AC_DOUBLE`、箭雨 `AC_SHOWER`）

帳號 tester（Tester）暫時改成弓箭手（class 3），裝備弓 1701 和箭 1750，學會 46、47 級 10。在 `prt_fild08` 用 `@monster 1008` 叫出 Pupa，用快捷鍵 F2 放二連矢。

二連矢（run9）的 trace：

```
casting 二連矢 (0 ms)
skill cue 0 on target +490 ms
skill cue 1 on target +490 ms
skill cue 0 on target +690 ms
skill cue 16 on caster +0 ms
skill cue ef_arrow_projectile on target +0 ms
二連矢 hit for 292
```

attackMT 是 490。`hitEffectId` 0 在 490 和 690 ms 各播一次（相隔 200 ms）；`firstHitEffectId` 1 只在第一下播。截圖 `ds_strafe.png`（`ds_1`～`ds_3`）可以看到效果 16 在施放者身上，接著是目標上的 pok3／lens 光芒。

箭雨（run8，`@useskill 47 10 Tester`）：trace 印出 `skill cue 0,1 on target +1 ms` 和 `skill cue ef_arrow_shower_target on target +0 ms`，效果 0、1 都有播。`releaseEffectId` 沒有觸發。推論：rathena 對範圍技能送 action 5（SPLASH），而 `Entity.js` 在 SPLASH 時不播 release。這輪沒有把封包的 action 印出來確認。

## 2. 弓的普通攻擊

### 2.1 對照

- `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js` 約 660～671 行：拿弓時，箭在攻擊動作的命中格射出，命中和受擊動作等箭到才發生。
- `upstream/roBrowserLegacy/src/Renderer/Effects/ArrowFlight.js` `bowAttackTiming`：
  - 射出時間 = hitFrame × motionSpeed × 24 ms。
  - 命中時間 = 射出時間 + 8 格 × 24 ms（192 ms）。
- motionSpeed = attackMT / 432（`AVG_ATTACK_SPEED`），attackMT 上限 864（`MAX_ATTACKMT`）。
- `src/DB/Items/EquipmentRules.js` `getPCAttackMotion`：男性 Novice 系是 5.85，其他是 6。`isBow`：武器類型 11，或 `WeaponTypeExpansion` 對到弓的 73～77。

### 2.2 武器類型

rathena 在這個 PACKETVER 送的武器外觀是物品 ID（例如 1701），不是 view。`skill_hit::weapon_type_of()` 照 `src/DB/Items/WeaponQueries.js` `getWeaponType` 處理：

1. 先查 iteminfo 的 ClassNum。
2. 查不到就用 JS 的物品 ID 範圍（1700～1749 是弓，18100～18499 也是弓，依此類推）。
3. 最後套 `WeaponTypeExpansion`。

### 2.3 接點與實測

0x08c8（`zc_notify_act`）判斷出拿弓時：

- 在射出時間把 `ef_arrow_projectile` 從攻擊者射向目標。
- 受擊動作、命中音效、傷害數字延到命中時間才出現。

`--trace` 印 `bow attack: arrow +X ms, hit +Y ms (attackMT N)` 和 `bow hit lands on ID`。

實測（`prt_fild08`，Pupa 1008；DB 暫時把 str／dex 設成 1，讓魔物不會一下就死）：

```
bow attack: arrow +153 ms, hit +345 ms (attackMT 460)   × 33
bow attack: arrow +163 ms, hit +355 ms (attackMT 490)   × 6
bow hit lands on 110028277
```

算式驗證：6 × 460 / 432 × 24 = 153.3，再加 192 = 345.3；490 時是 163.3 和 355.3。截圖 `bow_online.png`（`bow_34`～`bow_36`）中間那張可以看到箭在半路。離線用 `--effect-test ef_arrow_projectile` 也看得到箭（`off.png`）。

### 2.4 已知問題（不是這輪造成，沒有修）

- trace 有 `Missing appearance mapping for slot 7, ID 1701`：主角身上沒有畫出弓的圖。
- 命中音效用 `db->weapon_type(物品 ID)` 查，物品 ID 查不到類型，所以播的是空手的聲音。

## 3. 物品封包的欄位

`ro::protocol::InventoryItem`（`ro_core/include/ro/protocol.hpp`）新增這些欄位：

- `cards[4]`
- `options[5]`（index、value、param）和 `option_count`
- `grade`、`expire_time`、`bind_on_equip`、`look`、`damaged`、`favorite`、`place_etc_tab`

偏移照 rathena `src/map/packets_struct.hpp` 在 20260219 的結構：EQUIPSLOTINFO 是 4 個 uint32，ItemOptions 一筆 5 bytes，共 5 筆。Hercules `src/map/packets_struct.h` 的長度和這個一致。

| 封包 | 函式 | rathena 送出處 | 補上的偏移 |
|---|---|---|---|
| 0x0b41 撿到物品 | `decode_pickup_result` | `clif.cpp` `clif_additem` | damaged 11、cards 12、expire 34、bind 38、options 40、favorite 65、look 66、refine 68、grade 69 |
| 0x0b39 裝備清單 | `decode_inventory_list` | `clif_inventorylist` | cards 15、expire 31、bind 35、look 37、option 數 39、options 40、refine 65、grade 66、flag 67（1 已鑑定、2 損壞、4 其他欄） |
| 0x0b09 一般物品清單 | `decode_inventory_list` | `clif_inventorylist` | cards 13、expire 29、flag 33（2 其他欄） |
| 0x0b44／0x0b45 倉庫、手推車加入 | `decode_storage_added` | `clif_storageitemadded`、`clif_cart_additem` | damaged 14、cards 15、options 31、refine 56、grade 57 |
| 0x0b42 交易加入 | `decode_trade_item` | `clif_tradeadditem` | damaged 12、cards 13、options 29、location 54、look 58、refine 60、grade 61 |

`PickupResult` 多了完整的 `item` 和 `as_item()`。撿到時整筆放進背包，浮動文字加上「+N 」精煉前綴。`--trace` 在有卡片、選項或等級時多印一行 `pickup <id> cards a,b,c,d options N grade G`。`ro_core/tests/protocol_test.cpp` 新增撿取、裝備清單、倉庫加入三組測試。

實測：

- run10：`@item2 1207 1 1 9 0 4001 0 0 0`，`--drop-test 1207 --auto-pickup` 丟掉再撿回來。trace 是 `picked up +9 笨拙短劍 x1`。截圖 `pickup_popup.png` 是頭上的「+9 笨拙短劍」。
- run11：`@item2 1208 1 1 7 0 4001 4002 0 0`。trace 是 `pickup 1208 cards 4001,4002,0,0 options 0 grade 0` 和 `picked up +7 笨拙短劍 x1`。

隨機選項和等級：已實測（見 live-verify.md §7）。`@item2` 不能設選項，改用魔物掉落的裝備測。

## 4. `EffectTable.js` 列欄位

### 4.1 資料

`tools/datagen/build_appearance.py`：

- `EFFECT_FIELDS` 加入 `angleXRandom`、`angleYRandom`、`angleZRandom`、`rotateWithSource`、`rotateWithCamera`、`fixedPerspective`、`direction`、`stackable`、`delayFrame`、`zIndex`、`renderBeforeEntities`、`castLoop`、`repeatDelay`、`delayLate`。
- 一行的數字物件（`sizePulse: { amount: 0.05, degPerTick: 3 }`）攤平成 `sizePulseAmount`、`sizePulseDegPerTick`。

`ro_core/src/appearance.cpp`：SPR 和 CYLINDER 列也把欄位讀進 `EffectRow::numbers`。

### 4.2 這次畫出來的

新檔 `ro_client/src/effects/effect_row_fields.cpp/.hpp`（namespace `effect_fields`）。`main.cpp` 的 `PlayingEffect` 多一個 `fields`，記錄效果開始時抽的亂數和來源方向。

| 欄位 | 列 | 對照 | 做法 |
|---|---|---|---|
| `fadeInMs`、`fadeOutStartMs` | 2D 309（急救） | `TwoDEffect.js` `twoDAlpha` | 有這兩個欄位時，改用毫秒計的淡入淡出 |
| `sizePulse` | 2D 309 | `TwoDEffect.js` `twoDPulse`；`pulsePhase` 在 0～359 之間隨機 | 大小乘上 1 + amount·sin(phase + 經過 tick 數 × degPerTick) |
| `angleXRandom`／`Y`／`Z` | CYLINDER 14 列（16、366、377 等） | `Cylinder.js` 建構子：`Math.floor(Math.random() * n)` | 效果開始時抽一次 |
| `rotateWithSource` | CYLINDER 336（Kyrie） | `Cylinder.js`：`angleY += 180 + direction * -45`；方向依 `EffectManager.js` 第 745 行，取 attachedEntity 擁有者的方向 | 效果開始時記下擁有者方向 |
| `fixedPerspective`、`rotateWithCamera` | CYLINDER 15 列 | `Cylinder.js` render 約 300～360 行：矩陣再乘 Rx(Camera.angle[0] − 180)（只有 fixedPerspective）和 Ry(Camera.angle[1])，posX／posY（fixedPerspective 時還有 posZ）跟著轉 | 用本專案的 `camera.pitch`、`camera.yaw` |
| `frame`、`delayFrame` | SPR 42（祝福）等 | `EffectManager.js` 第 209～222 行 → `EntityAttachments.js` render：`Math.max(1, delay \|\| action.delay \|\| 100)` | SPR 列改播 `frame` 指定的動作，`delayFrame` 當每格時間。原本固定播動作 0 |
| `stopAtEnd` | SPR 604（Close Confine） | `EntityAttachments.js`：播完停在最後一格 | 效果循環時（地面技能、狀態效果）停在最後一格，等擁有者或狀態結束 |

推論與差異：

- `Camera.angle[0] − 180` 對應 `camera.pitch`。理由是 roBrowserLegacy `Camera.js` 的 `range` 是 230，減 180 剛好是本專案預設的 pitch 50。`Camera.angle[1]` 對應 `camera.yaw`，和 `main.cpp` 裡 3D 列 `rotateWithCamera` 的用法一樣。預設鏡頭下兩邊一致；轉動鏡頭後的正負號沒有和 roBrowserLegacy 實際對照。
- 依 `Cylinder.js` 原文，`rotateWithCamera` 沒有 `fixedPerspective` 時，posZ 不會加上去。這裡照搬。
- `stopAtEnd` 在 roBrowserLegacy 會一直停在最後一格，直到附件被移除。本專案只在效果本來就會循環時這樣做；單次播放的列仍然播完就結束，以免殘留。
- SPR 的 `direction`：`EffectManager.js` spamSprite 會傳 `direction: !!effect.direction`。但 `EntityAttachments.js` `add()` 第 55 行接著把 `attachment.direction` 設成 `hasOwnProperty('frame') ? false : true`，而 spamSprite 每次都設了 `frame` 屬性，所以在 roBrowserLegacy 裡這個欄位不會生效。本專案照這個實際行為，播 `frame`（584、645 兩列都是 0）。

單元測試 `ro_client/tests/effect_row_fields_test.cpp`（`ro_effect_row_fields_test`）用 309、336、16、42、604 的數值檢查：淡入淡出、脈動、rotateWithSource、angleZRandom（整數度）、fixedPerspective 的 posZ、delayFrame、stopAtEnd。

離線截圖（`--effect-test ID --effect-shot-ms MS`）：

- `fields_309_336.png`：309 在 200 ms 淡入中、1200 ms 全亮；336 Kyrie 的三層圓柱在 250 ms。
- `fields_16.png`：`prt_fild08` 草地上的 Bash（16），左邊是拿掉 `fixedPerspective`／`angleZRandom` 的 json（`--appearance`），右邊是這次的版本。這個效果很淡，差別只看得出光束角度不同，無法從截圖確認方向完全正確。

### 4.3 還沒做的欄位

| 欄位 | 原因 |
|---|---|
| `zIndex` | roBrowserLegacy 在 shader 裡加深度偏移：`SpriteRenderer.vs` 用 `(zIndex*0.01+depth)/max(zoom,1)`，`Cylinder.vs` 第 39 行用 `gl_Position.z -= uZindex`。要改 `map_renderer` 的 shader 和所有效果的呼叫。資料已經進 json。 |
| `renderBeforeEntities` | `EffectManager.js` 第 484～519 行把效果分成角色前、角色後兩輪畫。本專案的效果在角色之後一起畫，要拆繪製順序。資料已經進 json。 |
| `castLoop` | `EffectManager.js` 第 786 行要用詠唱結束時間（`castEndTick`），本專案的效果實例沒有帶這個值。 |
| `repeatDelay`、`delayOffset`、`delayLate` | `EffectManager.js` 第 290～303、763～781 行，只在重複播放（`noDelay`）時用。本專案的重複播放是另一套時序，要一起改。 |
| `stackable` | roBrowserLegacy 在不可疊加時，會用同一個 uid 取代舊附件。本專案不會取代，所有 SPR 都會疊加，等於全部 stackable。不可疊加的取代沒做。 |

## 5. 新增或改變的選項與輸出

- 沒有新增命令列選項。
- `--trace` 新增：`skill cue ...`、`bow attack: ...`、`bow hit lands on ...`、`pickup <id> cards ... options ... grade ...`。
- 撿到物品時，浮動文字有「+N 」精煉前綴。
- 新增工具 `tools/datagen/skill_effect_keys.py`。

## 6. 建置與測試

- `cmake --build <worktree>/build --config Release` 沒有 error 或 warning。
- `ctest --test-dir <worktree>/build -C Release`：18/18 通過。新增的是 `ro_skill_hit_effects_test` 和 `ro_effect_row_fields_test`，`ro_core` 的 protocol 測試多了三組。

## 7. DB 還原

測試前先 dump tester 的 `char`、`login`、`inventory`、`skill`、`sc_data`、`hotkey`、`char_reg_num`、`skillcooldown`、`cart_inventory`、`memo`、`storage`。測完等 `online=0` 後，刪除再寫回 dump 的內容，`char`、`login` 用 REPLACE 寫回。之後重新 dump 比對：11 張表的 INSERT 排序後完全相同（`inventory` 只是列的順序不同）。

```
class base_level base_exp zeny last_map last_x last_y hp sp
0     5          292      0    prontera 156    191    63 15
group_id
0
```

## 8. 還沒做的部分

- Water Ball（`hitEffectIdOnCaster`、`beforeHitEffectIdOnCaster`）、Grimtooth（`releaseEffectId`）、Fire Ball（`hitEffectOnce`）沒有實機測。它們分別需要巫師站在水上、刺客的隱匿狀態、魔法師，只有單元測試。（2026-12-05 已實測（見 live-verify.md））
- 箭雨沒有觸發 `releaseEffectId`，見 §1.3 的推論。
- 主角拿弓時看不到弓、命中音效是空手的聲音（§2.4）。
- §4.3 列的欄位。

## 9. 查過的資料來源

- `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js`（`onEntityUseSkillToAttack`、`onEntityAction`、`C_MULTIHIT_DELAY`、`MAX_ATTACKMT`）
- `upstream/roBrowserLegacy/src/Renderer/EffectManager.js`（`spamSkill*`、`spamSprite`、repeat、`castLoop`）
- `upstream/roBrowserLegacy/src/Renderer/Effects/ArrowFlight.js`、`Cylinder.js`、`Cylinder.vs`、`TwoDEffect.js`
- `upstream/roBrowserLegacy/src/Renderer/Entity/EntityAttachments.js`、`src/Renderer/Camera.js`
- `upstream/roBrowserLegacy/src/DB/Skills/SkillEffect.js`、`src/DB/Effects/EffectTable.js`、`src/DB/Items/EquipmentRules.js`、`src/DB/Items/WeaponQueries.js`
- `upstream/rathena/src/map/clif.cpp`（`clif_additem`、`clif_inventorylist`、`clif_storageitemadded`、`clif_cart_additem`、`clif_tradeadditem`）、`upstream/rathena/src/map/packets_struct.hpp`
- `upstream/Hercules/src/map/packets_struct.h`
