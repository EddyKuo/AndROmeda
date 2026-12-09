# ro_client 繪製缺口：武器外觀、手推車、特效表順序欄位

這份記錄補上四個先前文件留下的缺口（`skill-hit-items.md`、`effects-final.md` §3.3、`ui-shop-enchant.md` 都提過）：

1. 弓畫不出來（trace 出現 `Missing appearance mapping for slot 7, ID 1701`），打擊與揮擊音效也要跟著武器類型走。
2. 商人系有手推車時，要把車畫出來，並且跟在角色後面。
3. 特效表的 `zIndex`、`renderBeforeEntities`、`castLoop`、`repeatDelay`、`delayOffset`／`delayLate`、SPR `stackable`。
4. 生命體自動攻擊（有時間才做）：**沒做**，見 §5。

截圖與 log 放在 `<tmp>/render-gaps/`，沒有 commit。

新程式都放在新檔，`ro_client/src/app/main.cpp` 只加接點：

| 檔案 | 內容 |
|------|------|
| `ro_client/src/world/weapon_look.hpp/.cpp` | 武器 look → 外觀 view ID、音效用武器類型、攻擊動作 |
| `ro_client/src/world/weapon_action_table.inc` | 由 `tools/datagen/gen_weapon_action.py` 從 `WeaponAction.js` 產生 |
| `ro_client/src/world/cart_follow.hpp/.cpp` | 手推車圖號、位置與跟隨 |
| `ro_client/src/effects/effect_order.hpp/.cpp`、`effect_order_draw.cpp` | 特效列的深度偏移、castLoop、repeat、stackable、延後繪製清單 |
| `ro_client/tests/render_gaps_test.cpp` | 上面三組的單元測試（`ro_render_gaps_test`） |

另外動到的既有檔案：`ro_client/src/render/map_renderer.cpp/.hpp`（shader 加 `u_depth_pull`）、`ro_core/src/appearance.cpp`（STR 列也讀數值欄位）、`ro_client/src/login/login_ui.cpp`（角色選擇畫面的武器也走同一套對照）。

## 1. 武器外觀與音效

### 1.1 為什麼弓畫不出來

這個 PACKETVER 下，rathena 在 look 裡送的是武器的物品 ID（弓是 1701），不是 view ID。trace 可以看到：`look 2000000 type 2 = 1701/0`（`on4.log`）。外觀表的武器部件卻是用 view ID（`weapontable.lub` 的編號，弓是 11）當鍵，所以直接拿 1701 去查一定查不到。

### 1.2 對照的 JS 邏輯

- `upstream/roBrowserLegacy/src/Renderer/Entity/EntityView.js` 的 `UpdateGeneric('weapon', 'getWeaponPath', 'getWeaponViewID')`：先試 `getWeaponPath(val)`；載不到就試 `getWeaponPath(getWeaponViewID(val))`；路徑還是一樣就退到 `getWeaponPath(getWeaponType(val, true))`。
- `upstream/roBrowserLegacy/src/DB/Items/EquipmentRules.js`：`getWeaponPath` 先做 `getWeaponType(id)`；`getWeaponViewID` 在 `WeaponType.MAX`（103，`src/DB/Items/WeaponType.js`）以下直接用 ID，否則用物品的 `ClassNum`，再不行才用 `getWeaponType`。
- `upstream/roBrowserLegacy/src/DB/Items/WeaponQueries.js` 的 `getWeaponType`：`ClassNum` 經 `WeaponTypeExpansion` 換算，查不到再用物品 ID 範圍（例如 1700–1749 是弓）。

`weapon_look::candidates()` 依序產生這三個候選並去重；`view_for()` 取外觀表（以身體職業為 context）第一個有圖的候選。都找不到就沿用原本的值，讓 `resolve()` 照舊列為 skipped part。

範例（`ro_client/tests/render_gaps_test.cpp`）：

| 物品 | 候選 | 結果 |
|------|------|------|
| 1701 Bow（ClassNum 11） | 11 | 11 |
| 1207 Knife（ClassNum 1207） | 1207 | 1207（自己的圖） |
| 1208 Main Gauche（ClassNum 31） | 1, 31 | 先試 1（通用短劍） |
| 1720（不在物品表） | 11（依範圍） | 11 |

Main Gauche 依 JS 順序會先拿到通用短劍圖，不是 ClassNum 31 的專屬圖。這是照抄 JS 的結果（推論：JS 的 `getWeaponPath(val)` 第一次就用 `getWeaponType`，所以專屬圖只有在通用圖不存在時才會用到）。

### 1.3 音效

揮擊音效（`WeaponSoundTable`）與打擊音效（`WeaponHitSoundTable`）都用 `getWeaponType(id, true)` 當索引（`EquipmentRules.js` 的 `getWeaponSound`、`getWeaponHitSound`）。原本 `main.cpp` 的兩個地方（`queue_hit_sound` 與 "atk" 揮擊）直接拿 look 值查 `db->weapon_type`，現在改用 `weapon_look::sound_type()`，也就是 `skill_hit::weapon_type_of`。

### 1.4 攻擊動作

實測時發現弓雖然有了，攻擊時卻看不到。原因是 Archer 的弓 ACT 只在動作 32–39 與 80–87 有圖層，其他動作的圖層索引都是 -1（用暫存的 `py/act.py` 讀 `data/sprite/인간족/궁수/궁수_남_활.act` 得到）。也就是說，弓只會出現在站立與 ATTACK2（動作群 10）裡，而原本的程式一律播動作 5（ATTACK1）。

JS 的做法（`upstream/roBrowserLegacy/src/Renderer/Entity/EntityAction.js` `setAction`）：玩家攻擊時用 `DB.getWeaponAction(this.weapon, this._job, this._sex)` 取 0／1／2，再對應到 `[ATTACK1, ATTACK2, ATTACK3]` = 動作群 5／10／11（`TYPE_PC`）。表在 `upstream/roBrowserLegacy/src/DB/Jobs/WeaponAction.js`，依職業（部分職業再依性別）與武器類型查。

- `tools/datagen/gen_weapon_action.py` 把這個表轉成 `weapon_action_table.inc`（1311 列），`duplicateEntry` 也一併展開。
- JS 有兩種會「什麼都不做」的情況，產生器照樣處理：`JobConst.js` 沒有的名字（`ARCHBISHOP_2ND`，JS 裡是 `undefined`），以及來源職業本身沒有表（`DO_SUMMONER`、`DRUID`）。
- `weapon_look::attack_action(job, sex, type)` 回傳 5／10／11；`main.cpp` 的普通攻擊（`zc_notify_act`）改用 `player_attack_action()`，非玩家或查不到時維持 5。
- 技能命中（`zc_notify_skill`）仍然播動作 5，沒改。

單元測試：Archer（3）拿弓 → 10；Hunter（11）拿弓 → 11；Novice 拿短劍依性別不同（女 2、男 1）。

### 1.5 測試方式與結果

線上（tester 暫時改成 Archer、裝備 1701，在 prontera 用 `@monster 1008 1` 叫一隻 Pupa 來打，打完 `@killmonster2`）：

```
ro_client --mute --no-bgm --no-prefs --online --user tester --password tester \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --trace --distance 160 --auto-attack \
  --ui-test "wait 6000;say @monster 1008 1;shot s_1.bmp;wait 30;...;say @killmonster2;quit"
```

- `b_idle.png`、`c_idle.png`：站立時手上有弓。trace 沒有 `Missing appearance`。
- `bow_strip.png`（改攻擊動作後，`on6.log`）：第一張是拉弓動作，弓與弦都看得到；改之前的 `s_strip.png`（`on5.log`）攻擊那一格是空手揮拳的姿勢。
- 打擊音效：`sound _hit_arrow.wav volume 0.9075`（`on6.log` 第 175 行），是 `WeaponHitSoundTable[11]`。
- 弓的揮擊音效 `attack_bow` 沒出現。推論：這個 ACT 的動作群 10 沒有 "atk" 事件，所以揮擊音效沒有觸發；沒有再往下查。

離線（`--doll`）：`off_bow11.png`、`off_bow_0.png`、`off_bow_270.png` 是 `--doll 3,1,0,0,0,11,0,0` 在三個視角下的站立樣子；`off_sword.png` 是 Swordman 拿劍（view 2）的對照。

## 2. 手推車

### 2.1 對照的 JS 邏輯

- 車型來源：option 的 CART1–5 位元（0x8、0x80、0x100、0x200、0x400），或狀態 `EFST_ON_PUSH_CART`（673）的 val1。rathena 端是 `SC_PUSH_CART`（`upstream/rathena/src/map/status.hpp` 的 sc_type，518）；`@cart` 走 `pc_setcart`（`upstream/rathena/src/map/pc.cpp`），改造型號走 `clif_parse_SelectCart`（`upstream/rathena/src/map/clif.cpp`）。
- 圖號（`upstream/roBrowserLegacy/src/Renderer/Entity/Entity.js` `setCart`）：Super Novice 系一律用 0，其他用 `CartNum || 1`；檔名由 `DBManager.getCartPath`（0–13）決定。Super Novice 職業清單在 `cart_follow::super_novice()`。
- 位置與跟隨（`upstream/roBrowserLegacy/src/Renderer/Entity/EntityWalk.js` `entitiesWalkProcess`）：
  - 車放在角色背後：方向 `(6 - dir)·π/4` 的反方向。
  - 距離 `retDist`：騎乘時 1.6，否則 1.0（騎乘判斷：option 0x20、0x80000、0x200000、0x400000、0x800000–0x4000000）。
  - 離角色超過 5 格就直接放回背後；超過 `retDist` 就沿連線拉回 `retDist`，並用 `offsetToFloatDir` 加量化轉向角色。
  - 角色在走、車也被拉動時，車播 WALK。

`cart_follow::Follower` 以單位 ID 記住每台車的位置，每幀 `update()`；`sweep()` 清掉這一幀沒出現的單位。自己與其他玩家都走同一條路（`main.cpp` 的 `CartOwner`）。

### 2.2 測試方式與結果

tester3（Merchant，`sc_data` 本來就有 518、val1 1）：

```
ro_client --mute --no-bgm --no-prefs --online --user tester3 --password tester \
  --packet-lengths ... --trace --distance 160 --walk-to 147,191 \
  --ui-test "wait 3300;shot w_1.bmp;...;shot cart1.bmp;say @cart 11;wait 2000;shot cart11.bmp;say @cart 13;wait 2000;shot cart13.bmp;say @cart 1;..."
```

- `walk_strip.png`：角色往西北走，車跟在背後（畫面上在角色右下方）。
- `cart_types.png`：由左至右是 `@cart 1`、`@cart 11`、`@cart 13`，三種車的外觀不同，13 號有發光的裝飾。每次都收到 `chat: Cart Added.` 與 `status 673`（`on8.log`）。
- 第一次測試（`on7.log`）角色面向南方，車在正北，剛好被身體擋住，從截圖看不出來，所以第二次改成往西北走。

## 3. 特效表的順序欄位

### 3.1 zIndex 與 renderBeforeEntities

JS 用 shader 從 clip-space z 減去一個偏移：

| 種類 | 偏移 | 出處 |
|------|------|------|
| 3D、2D、SPR | `(zIndex·0.01 + depth) / max(zoom, 1)` | `upstream/roBrowserLegacy/src/Renderer/SpriteRenderer.vs` |
| SPR 附在單位上 | zIndex 用 1（renderBefore）或 500 | `upstream/roBrowserLegacy/src/Renderer/Entity/EntityAttachments.js` |
| 單位身體 | zIndex 1 | `upstream/roBrowserLegacy/src/Renderer/Entity/EntityRender.js` |
| Cylinder | `z -= zIndex` | `upstream/roBrowserLegacy/src/Renderer/Effects/Cylinder.vs` |
| STR | `z -= 0.1` | `upstream/roBrowserLegacy/src/Renderer/Effects/StrEffect.vs` |

我們的 projection 和 JS 不同（near 10、far 5000，深度測試 GL_LESS），不能照抄 clip-z 的數字。`effect_order::depth_pull_cells()` 把偏移換算成「往鏡頭拉近幾格」：

- 拉近格數 ≈ `(偏移 − 身體的 0.01/zoom) · d / 2`，d 是鏡頭到角色的距離（格），zoom 取 2d。
- 這個換算是**推論**：用 near-plane 近似估計 clip-z 偏移對應的距離，zoom ≈ 2d 則來自 `upstream/roBrowserLegacy/src/Renderer/Camera.js` 的 `translateZ((altitude - zoom) / 2)`。

shader（`ro_client/src/render/map_renderer.cpp`）新增 `uniform float u_depth_pull`：只改深度，不改投影位置。做法是把 eye-space z 加上拉近量後重新投影，取新的 NDC z 乘回原本的 w。`MapRenderer::set_depth_pull()` 在每次畫特效前設定，迴圈結束後歸零。

`renderBeforeEntities` 的列不在原位置畫，而是放進 `effect_order::Deferred`，下一幀在畫單位之前重播。這比 JS 晚一幀（JS 在同一幀先畫），列為已知差異。

離線比對（`--effect-test ID --effect-shot-ms MS`；「無 before」那張用暫存的 `nobefore.json` 外觀表，裡面拿掉了 `renderBeforeEntities`）：

- SPR 1240：`spr_before.png` 角色在特效前面；`spr_nobefore.png` 特效蓋住角色。
- STR 2229：`str_before.png` 角色沒被染色；`str_nobefore.png` 角色被特效蓋上一層顏色。一開始兩張看起來一樣，因為 STR 的深度跟身體相同；補上 `StrEffect.vs` 的 0.1 偏移後才分得出來。`ro_core/src/appearance.cpp` 也因此改成 STR 列一樣讀數值欄位。

### 3.2 castLoop

JS（`upstream/roBrowserLegacy/src/Renderer/EffectManager.js`）：`spamSkillCast` 用 `beginCastEffectId` 播放時把 `castEndTick` 設成開始時間加施法時間；`spamEffect` 中 castLoop 列的 `repeatEnd = endTick = castEndTick`，施法結束時 `stopEndedCastLoop` 收掉。沒有施法時間就只播一次。

- 線上：spawn 時 castLoop 列且 `duration_ms > 0` 的，`cast_end_ms = now + duration_ms`。
- STR 列在 `looping` 時用 fmod 重播，`ended` 時結束。
- 新選項 `--effect-cast-ms MS`：搭配 `--effect-test`，給 castLoop 列一個施法時間。

結果（effect 1446，看 9 秒）：沒給施法時間時播了 8 次（`castloop_0.log`，這是舊行為的對照）；給 `--effect-cast-ms 4000` 時播 3 次後停止（`castloop_4000.log`）。截圖：`cast_before.png`、`cast_nobefore.png`。

### 3.3 repeatDelay、delayOffset、delayLate

JS `repeatEffect`（`EffectManager.js`）：

- `endTick = start + (noDelay ? delayOffset : 0) + duration`。
- 現在超過 `endTick + repeatDelay` 時，從 `endTick + repeatDelay` 重新開始；否則等播完再從 `now + repeatDelay` 開始。
- 新的一份從 `重新開始時間 + delayOffset + delayLate` 起播（noDelay），每一份只重播一次（`_AlreadyRepeated`）。
- 列上的 `repeat` 會覆蓋 `EF_Init_Par` 的 `persistent`。

`effect_order::next_repeat()` 照這個算；`main.cpp` 對「3D＋粒子」與 Cylinder 列在時間到時推一份新的 `PlayingEffect`。原本 Cylinder 用 fmod 循環，這段已拿掉。

單元測試用 316（`repeat`、`repeatDelay -300`、duration 500：在 1200 重新開始，比結束早 300 ms）與 138（`delayOffset 1000`、duration 5000：第一次重播 6000，第二次 13000）驗證。離線：`rep_316.png` 只 spawn 一次，3.1 秒時圓環仍在。`off_316.png`、`off_317.png` 是對照。

### 3.4 SPR stackable

JS `upstream/roBrowserLegacy/src/Renderer/Entity/EntityAttachments.js` 的 `add`：同一個 uid（effect ID）的附件，除非 `stackable`，否則先移除舊的。只影響附在單位上的 SPR 列。

`main.cpp` 在 spawn 時，把同一單位、同一 effect ID 的舊 SPR 附件標成 `replaced`，繪製時跳過，trace 印出 `effect X: replaces the one on U`。

線上：tester 連打兩次 `@effect 39`，trace 出現 `effect 39: replaces the one on 2000000`（`on1.log`）。

## 4. 測試

```
cmake --build <worktree>/build --config Release
ctest --test-dir <worktree>/build -C Release
```

`ro_render_gaps_test` 涵蓋武器候選、攻擊動作、車型與跟隨、深度偏移、castLoop、repeat 與 stackable。

## 5. 沒做或與 JS 不同的地方

- **生命體自動攻擊（任務 4）沒做**：時間都花在前三項與線上實測，沒有研究 openkore 與 rathena 的生命體 AI，也沒寫程式。
- `renderBeforeEntities` 晚一幀（§3.1）。3D 類的 before 列沒有延後，只有 Cylinder 與 STR 會延後。
- 深度換算是推論（§3.1），只用截圖目測確認前後關係。
- 重播時粒子沿用同一組設定重新產生，沒有逐欄位對照 JS 的粒子重置。
- JS 的 `removeCastLoops`（施法被打斷時收掉）沒做；只會在施法時間到時結束。
- 技能命中仍播動作 5（§1.4）。
- 弓的揮擊音效沒出現（§1.5，推論是 ACT 沒有 "atk" 事件）。
- 測試中出現的 `attack_fist` 是怪物揮擊的音效，不是我們這邊的問題，沒處理。
