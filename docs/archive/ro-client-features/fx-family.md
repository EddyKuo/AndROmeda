# 九個技能效果與結婚／收養邀請（fx-family）

分支 `feature/ro-client-fx-family`。這一輪做兩件事：

1. 把 `mechanics-coverage.md` §1.4 列的 9 個「roBrowser 有、ro_client 沒有」的效果移植過來：11、15、295、296、450、517、white_pulse、maximize_power_sounds、ef_arrow_shower_target。
2. 處理結婚與收養的封包：ZC_REQ_COUPLE、ZC_REQ_BABY（0x01f6）和對應的 CZ 回覆，以及 ZC_COUPLENAME、ZC_CONGRATULATION、ZC_DIVORCE、ZC_BABYMSG。

## 1. 九個效果

### 1.1 一覽

| 效果 | roBrowser 定義 | 哪個技能用到 | ro_client 做法 |
| :-- | :-- | :-- | :-- |
| 11 EF_ENDURE | `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js:981` 展開 `endureEffect`（`src/DB/Effects/EndureEffect.js`），動態在 `src/Renderer/Effects/EndureSim.js` | SM_ENDURE `successEffectIdOnCaster: 11`（`src/DB/Skills/SkillEffect.js:106`） | FUNC `Endure`，`ro_client/src/effects/track_effects.cpp` |
| 15 EF_SOULSTRIKE | `EffectTable.js:1089` `15: soulStrikeEffect`（`src/DB/Effects/SoulStrikeEffect.js`、`src/Renderer/Effects/SoulStrikeSim.js`） | MG_SOULSTRIKE `damageEffectIdOnCaster: 15`（`SkillEffect.js:116`） | FUNC `SoulStrike`，同上 |
| 295 EF_TALK_FROSTJOKE | `EffectTable.js:6410`，FUNC 呼叫 `getEffectJoke()` 後 `ChatBox.onRequestTalk(..., PUBLIC)` | BA_FROSTJOKE `beginCastEffectId: 295`（`SkillEffect.js:447`） | FUNC `Talk`，主角自己喊一句 |
| 296 EF_TALK_SCREAM | `EffectTable.js:6426`，`getEffectScream()` | DC_SCREAM `beginCastEffectId: 296`（`SkillEffect.js:455`） | 同上 |
| 450 | `EffectTable.js:9598`，只有註解 `EF_GRANDCROSS2 Darkcross` | NPC_DARKCROSS `effectId: 450`（`SkillEffect.js:470`） | 收進表裡但沒有列，畫不出東西 |
| 517 | `EffectTable.js:11178`，只有註解 `EF_BOTTOM_HERMODE (Nothing)` | CG_HERMODE `groundEffectId: 517`（`SkillEffect.js:635`） | 同上 |
| white_pulse | `EffectTable.js:17848`，`type: 'FUNC'` 被註解掉 | LK_AURABLADE、KN_CHARGEATK `beginCastEffectId`（`SkillEffect.js:486`、`739`） | 同上 |
| maximize_power_sounds | `EffectTable.js:17827`，FUNC 裡用 `Events.setTimeout` 排 4 個 `SoundManager.play` | BS_MAXIMIZE `beginCastEffectId`（`SkillEffect.js:233`） | 轉成 4 列 WAV，`delayStart` 照 setTimeout 的毫秒數 |
| ef_arrow_shower_target | `EffectTable.js:21959` 展開 `arrowShowerEffects()`（`src/DB/Effects/ArrowShowerEffects.js`） | AC_SHOWER `damageEffectIdOnTarget`（`SkillEffect.js:172`），MA_SHOWER 共用（`SkillEffect.js:1849`） | 9 列一般的 3D 列（skel_archer_arrow），走既有的效果系統 |

450、517、white_pulse 在 roBrowser 也是空的。這次保留空的 key，是為了讓「技能引用到效果表沒有的 ID」統計能分清楚「兩邊都沒畫」和「表裡沒有」。

### 1.2 build_appearance.py

`tools/datagen/build_appearance.py` 的修改：

- `read_special_effects`：讀 `EndureEffect.js`、`SoulStrikeEffect.js`、`ArrowShowerEffects.js`。11 寫成 FUNC `Endure` 加一列 WAV `effect/ef_endure`；15 寫成 FUNC `SoulStrike`（參數 `particle1|effect/ef_soulstrike`）；箭雨拆成 9 列。
- `read_effects`：認得三種寫法，分別是 `15: soulStrikeEffect,`、`...endureEffect` 展開，以及 `...arrowShowerEffects(),`。另外新增 `keep_empty` 參數，技能有引用的空 key（450、517、white_pulse）會留下來。
- `read_talk_files`：從 `src/DB/Bootstrap/DBLoadPlan.js:439-440` 讀出台詞檔路徑，Joke 是 `data/ba_frostjoke.txt`，Scream 是 `data/dc_scream.txt`。
- `func_rows`：`getEffectJoke`／`getEffectScream` 轉成 FUNC `Talk`，參數是檔名。`Events.setTimeout(... SoundManager.play('X') ..., N)` 轉成 WAV 列，`delayStart` 設成 N。

重新產生的 `appearance_db.json` 跟原本的比，只有這 9 個 key 有變化，效果從 1822 筆增加到 1831 筆。

### 1.3 Endure 與 Soul Strike 的動態

兩個效果都是 roBrowser `ThreeDEffect.js` 的 `track(age)` 列。age 以 tick 為單位（每秒 60 個，`EffectPrimSim.js` PRIM_TICK_MS）；位移和尺寸用 sprite 像素表示（一格 35 像素），y 軸朝下，在畫面平面上旋轉之後再加上去（`src/Renderer/Effects/SpriteRenderer.vs`）。`ro_client/src/effects/track_effects.cpp` 的 `track_fx` 命名空間把 `EndureSim.js`、`SoulStrikeSim.js` 的函式逐一改寫：

- Endure：壽命 80 tick，往上提 20。`endure.tga` 圓圈的半寬從 150 開始，45 tick 內縮到 40；`alpha_down.tga` 光條在 50 tick 內陸續出現，每條活 40 tick，往主角滑進來。只保留在第 81 tick 前結束的光條，所以會畫出 42 條。透明度 20 tick 內升到 254，最後三分之一淡出。
- Soul Strike：每次命中一個靈魂（`particle1`），第 k 個在 tick 11k−5 出現。弧度依命中數取 `[0,1,180,90,60,45,30,25]`，命中超過一次時從 −90 度開始。每個靈魂活 40 tick，帶 12 段拖尾，每個靈魂播一次 `effect/ef_soulstrike`。
- 測試值：用 node 跑 roBrowser 的 Sim 函式，算出 `ringHalfSize(1)=145.111`、`primAlpha(60,80)=195.38`、`soulAt(...)` 等數值，再寫進 `ro_client/tests/fx_family_test.cpp` 比對。

`--effect-test 15` 離線時沒有另一個單位，目標預設在主角西邊 5 格、北邊 5 格（推論：只是為了離線截圖，roBrowser 沒有這個情境）。

### 1.4 Frost Joke 與 Scream 的台詞

- 台詞表在 twRO `data.grf` 的 `data/ba_frostjoke.txt`、`data/dc_scream.txt`，編碼是 Big5，ro_client 讀進來後轉成 UTF-8。
- 解析方式照 `src/DB/Loaders/TableLoader.js` 的 loadTable：用 `\t` 切開，丟掉 `//` 開頭的行並修剪空白，最後一段不用。
- 抽台詞照 `src/DB/System/SystemDatabase.js`，用 `Math.round(random*(len-1))`。
- 只有施放者是主角時才送公開聊天（`EffectTable.js:6417-6419` 檢查 owner 是不是自己）。

`--effect-test 295` 在離線模式會一直重播。為了不讓它每幀送一句聊天，`TrackEffects::idle` 在 Talk 之後會擋 2 秒才能重播（這是本專案自己的處理，roBrowser 沒有）。

### 1.5 main.cpp 接點

- `ro_client/src/app/main.cpp:4414`：宣告 `TrackEffects`，`read_file` 從 GRF 讀檔。
- `main.cpp:8260`：效果事件迴圈裡，FUNC 是 Endure、SoulStrike、Talk 時交給 `track_effects.start`，然後把回傳的音效排進 `pending_sounds`，台詞交給 `online->say`。
- `main.cpp:8225`：`--trace` 時，空的效果會印出 `nothing to draw`。
- `main.cpp:9578`：每幀呼叫 `track_effects.draw`，用 `renderer->draw_effect` 以一般 alpha 混合畫出（src 5、dst 6，和 roBrowser 的預設一樣）。
- `main.cpp:8204`：`--effect-test` 等 `track_effects.idle()` 之後才重播。

## 2. 結婚與收養

### 2.1 封包

roBrowser 只在 `src/Network/PacketRegister.js` 登記這些封包（0x1e2:265、0x1e6:267、0x1ea:269、0x1f6:280、0x205:286、0x216:297），`src/Engine`、`src/UI` 都沒有處理函式。所以下面的處理方式是本專案自己決定的，格式依 rathena。

| 封包 | 長度 | 格式 | rathena |
| :-- | --: | :-- | :-- |
| ZC_REQ_COUPLE 0x01e2 | 34 | AID.L GID.L name.24B | `clif_marriage_proposal`（`upstream/rathena/src/map/clif.cpp:9505`）整段註解掉，不會送 |
| CZ_JOIN_COUPLE 0x01e3 | 14 | AID.L GID.L answer.L | 只登記長度，沒有 parser |
| CZ_REQ_JOIN_COUPLE 0x01e5 | 6 | AID.L | 只登記長度，沒有 parser |
| ZC_COUPLENAME 0x01e6 | 26 | name.24B | `clif_callpartner`（`clif.cpp:9452`），送給施放者的 AREA |
| ZC_CONGRATULATION 0x01ea | 6 | GID.L | `clif_wedding_effect`（`clif.cpp:9440`） |
| ZC_REQ_BABY 0x01f6 | 34 | 父 AID.L、母 AID.L、名字.24B | `clif_Adopt_request`（`clif.cpp:17583`） |
| CZ_JOIN_BABY 0x01f7 | 14 | 父 AID.L、母 AID.L、accepted.L | `clif_parse_Adopt_reply`（`clif.cpp:17616`） |
| CZ_REQ_JOIN_BABY 0x01f9 | 6 | 小孩的 AID.L | `clif_parse_Adopt_request`（`clif.cpp:17598`） |
| ZC_DIVORCE 0x0205 | 26 | 對方名字.24B | `clif_divorced`（`clif.cpp:9491`） |
| ZC_BABYMSG 0x0216 | 6 | type.L | `clif_Adopt_reply`（`clif.cpp:17570`）：0 已經有小孩、1 父母要 70 級、2 對方已婚 |

長度以 rathena `src/map/clif_packetdb.hpp` 為準，ZC_REQ_BABY、CZ_JOIN_BABY 的欄位另外跟 Hercules `src/map/packets_struct.h` 對過。

### 2.2 文字

msgstringtable 的編號照 Hercules `src/map/messages_main.h`：

| 編號 | 名稱 | 用途 |
| --: | :-- | :-- |
| 737 | MSG_SUGGEST_COUPLE（`messages_main.h:3809`） | 求婚框第一行 |
| 794 | MSG_SUGGEST_BABY（`:4172`） | 收養框第一行 |
| 836 | MSG_DIVORCE（`:4420`）「%s先生和 %s小姐已離婚了」 | ZC_DIVORCE |
| 887 | MSG_REQ_JOIN_BABY（`:4742`） | 玩家選單的「邀請領養」 |
| 899、900、916 | MSG_BABY1～3（`:4809`、`:4814`、`:4918`） | ZC_BABYMSG 的 type 0、1、2 |
| 2965 | MSG_SUGGEST_BABY3（`:18530`） | 收養框的警告，依字面的 `\n` 分行 |

離婚訊息把丈夫的名字放前面：主角是男性時填「自己、對方」，女性時填「對方、自己」（推論：openkore `src/Network/Receive.pm` 的 divorced 也是自己的名字配上封包裡的名字）。

### 2.3 程式

- `ro_client/src/windows/family_data.hpp`／`.cpp`：`FamilyData` 解析上表的 ZC 封包、組 CZ 封包，提供邀請框文字（`invite_text`）、回覆（`answer`）和送出收養請求（`adopt`）。
- 婚禮效果：ZC_CONGRATULATION 在該單位身上播效果 347（EF_COLORPAPER）。這是推論，手邊的 client 原始碼都沒寫這個封包要播哪個效果。roBrowser 的 347 只有一列 WAV `effect/wedding`，所以實際上只會播音效。
- 玩家選單（`ro_client/src/windows/social_windows.cpp:78`）：自己學會 WE_CALLPARTNER（336，戴上結婚戒指才有），而且對方是隊友時，選單會多出 msg 887 這一項。按下去就送 CZ_REQ_JOIN_BABY。條件出自 rathena `pc_try_adopt`（`upstream/rathena/src/map/pc.cpp:1672`）：已婚、同隊、戴戒指。
- `main.cpp` 接點：封包分派（`main.cpp:3874`）、長度（`:4150`）、每 tick 送出 outbox（`:1886`）、邀請框（`:10401`，用 `NoticeWindow`，按鈕是「同意」「拒絕」）、`--family-test 0|1` 會自動按下拒絕或同意。

## 3. 測試

### 3.1 單元測試

`ro_client/tests/fx_family_test.cpp`（ctest `ro_fx_family_test`）：

- Endure、Soul Strike 的軌跡數值和 node 跑出的結果一致。
- 台詞表的解析。
- Talk 只在主角施放時說話，而且有 2 秒的靜默時間。
- Soul Strike 的音效時間與畫出的四邊形數量。
- 十個封包的解析和組裝。
- 離婚、70 級兩則訊息的文字。

### 3.2 離線截圖

`ro_client.exe --map prontera --cell 156,186 --no-map-effects --effect-test ID --effect-shot-ms N`：

- 11：300 ms 時看得到綠色圓圈和白色光條往主角收（`--trace` 印出 `Endure x42`）。
- 15：400 ms、700 ms 時靈魂往西北方向飛（`SoulStrike x1`）。
- ef_arrow_shower_target：560 ms 時 9 支箭在西北方出現。
- maximize_power_sounds：`--trace` 印出 4 種音效（circle、sword 兩次、sword_bic）。
- 450、517、white_pulse：`--trace` 印出 `nothing to draw`。
- 295：離線時沒有主角單位，所以印出 `Talk (not the hero)`。

截圖放在暫存資料夾，沒有進 repo。

### 3.3 實機（2026-12-06，rathena PACKETVER 20260219，tester 與 tester2）

兩個帳號暫時把 `login.group_id` 設成 99，用 GM 指令觸發；所有測試都在 prt_fild08，沒有在 prontera 叫魔物。

| 項目 | 方式 | 結果 |
| :-- | :-- | :-- |
| 11 | `@useskill 8 1 self` | 印出 `effect 11: Endure x42` 與 `ef_endure.wav`，截圖可以看到效果 |
| 295 | `@useskill 318 1 self` | 主角在聊天框喊出「精鍊的安定值是+10喔.....」，伺服器回送的 0x008e 也收到 |
| 296 | `@useskill 326 1 self` | 主角喊出「唉-」 |
| maximize_power_sounds | `@useskill 114 1 self` | 4 個音效依序播放，效果 104 也有播 |
| white_pulse | `@useskill 355`／`1001`（LK_AURABLADE、KN_CHARGEATK） | 這時是初心者，伺服器回技能失敗（ZC_ACK_TOUSESKILL）。後來用 `@job 2`、`@blvl 60` 改成 60 級魔法師再用 355，伺服器有送 ZC_USESKILL_ACK 和狀態，但 roBrowser 的 white_pulse 本來就是空的，所以畫面沒有變化。KN_CHARGEATK 一樣失敗（cause 0） |
| 15 | 轉魔法師（`@job 2`）後對波利用 `--skill-use-test 13` | 收到 0x01de，印出 `SoulStrike x5`，播 5 次 `ef_soulstrike.wav`；截圖可以看到靈魂從主角身上飛出 |
| ef_arrow_shower_target | 轉弓箭手（`@job 3`）、裝弓和箭，叫 6 隻波利後 `@useskill 47 10 self` | 命中後 9 列效果全部啟動（`--trace` 印出 9 行 `skel_archer_arrow`） |
| 結婚 | tester `/organize`、`/invite Tester2`（tester2 用 `--party-test 1` 同意）、`@marry Tester2` | 兩邊都收到 0x01ea，播 `effect/wedding.wav`；兩人都拿到戒指，tester2 用 `use 2635` 戴上 |
| WE_CALLPARTNER | `@useskill 336 1 self` | 收到 ZC_COUPLENAME「Tester2」，tester2 那邊也收到同一個封包 |
| 收養請求 | 右鍵點 Tester2，選單出現「邀請領養(Tester2)先生/小姐，做為您的小孩」，點下去 | 送出 0x01f9（6 bytes），收到 ZC_BABYMSG type 1，聊天框顯示「兩位父母雙方都要等級超過70級以上，才能領養小孩」 |
| 離婚 | `@divorce Tester` | 兩邊都收到 0x0205，tester 顯示「Tester先生和 Tester2小姐已離婚了」；戒指由伺服器刪除 |

實機測到一件事：ZC_COUPLENAME 會送給施放者周圍所有人，而且內容是施放者的伴侶名字。被呼叫的 tester2 收到的是自己的名字。所以 `FamilyData::partner` 只記「最近一次收到的名字」，trace 印成 `partner call:`，不把它當成主角自己的伴侶。

### 3.4 測試後還原

- 測試前用 `mariadb-dump` 把兩個角色在下列資料表的資料存起來：inventory、cart_inventory、skill、hotkey、sc_data、char_reg_num/str、achievement、quest、memo、friends（兩個方向）、skillcooldown、bonus_script、mail（寄件人或收件人）、pet、homunculus、mercenary、elemental、storage、acc_reg_num/str，另外記下 `char` 整列、`login` 與 `party`。
- 測完之後，`char` 的每個欄位都用原值寫回（職業、等級、經驗、HP/SP、能力點、技能點、位置、party_id、partner_id、父母、小孩、`uniqueitem_counter`、`last_login` 都包含在內）。inventory、skill 刪掉後照原樣重新插入；測試建的隊伍 fxfam（party_id 4）刪除；`group_id` 改回 0。
- 再 dump 一次逐表比對，全部和測試前相同（inventory 只有列的順序不同，排序後一致）。tester 的技能剩 `(150000,1,7,0)`，hotkey 是 `(0,0,501,0)`，背包 9 列；tester2 的成就只有 220003、240000、240001，背包 0 列。`@marry` 沒有讓 achievement 表多出資料。
- char-server、map-server 都沒有重啟，記憶體裡可能還留著 party 4 的快取（推論：兩個角色都已離線，party_id 是 0，不會再讀到它）。

### 3.5 收養邀請實機測試（2026-12-06，tester、tester2、tester4）

分支 `feature/ro-client-adopt`。第一輪只有兩個帳號，送不出 ZC_REQ_BABY；這次加上 tester4 當小孩，補測邀請框和 CZ_JOIN_BABY。

#### rathena 的收養條件

收養請求的入口有三個，都先呼叫 `pc_try_adopt`（`upstream/rathena/src/map/pc.cpp:1672-1716`），通過才把小孩的 `adopt_invite` 設成請求者的 AID，再送 ZC_REQ_BABY：

- 封包 CZ_REQ_JOIN_BABY 0x01f9：`clif_parse_Adopt_request`（`upstream/rathena/src/map/clif.cpp:17598`），另一位家長取請求者的 `partner_id`。
- GM 指令 `@adopt`：`upstream/rathena/src/map/atcommand.cpp:11034`。
- script 指令 `adopt`：`upstream/rathena/src/map/script.cpp:24569`。

`pc_try_adopt` 依序檢查下面幾項。前五項失敗時，client 收不到任何封包（只有 `@adopt` 會用 `conf/msg_conf/map_msg.conf` 744～748 顯示文字）；後三項會送 ZC_BABYMSG：

| 順序 | 條件 | 不符合時 |
| --: | :-- | :-- |
| 1 | 三個人都在線上（`map_charid2sd` 找得到） | ADOPT_CHARACTER_NOT_FOUND，不送封包 |
| 2 | 小孩沒有 father、mother，`adopt_invite` 也是 0（沒有其他邀請在等回覆） | ADOPT_ALREADY_ADOPTED |
| 3 | 請求者已婚、有隊伍，而且和小孩同隊 | ADOPT_MARRIED_AND_PARTY |
| 4 | 兩位家長互為 partner，而且兩人同隊 | ADOPT_MARRIED_AND_PARTY |
| 5 | 兩位家長都戴著結婚戒指（`WEDDING_RING_M` 或 `WEDDING_RING_F`） | ADOPT_EQUIP_RINGS |
| 6 | 兩位家長都還沒有小孩（`child` 是 0） | ZC_BABYMSG type 0 |
| 7 | 兩位家長的 base level 都在 70 以上 | ZC_BABYMSG type 1 |
| 8 | 小孩沒有結婚 | ZC_BABYMSG type 2 |
| 9 | 小孩的職業是 JOB_NOVICE～JOB_THIEF（初心者或一轉），或超級初心者（含 JOB_SUPER_NOVICE_E）（`pc.cpp:1713`） | ADOPT_NOT_NOVICE，不送封包 |

程式裡沒有檢查距離、地圖、小孩的等級，也沒有「這個角色以前收養過」的紀錄，只看當下的 father／mother／child 欄位。

小孩回覆 CZ_JOIN_BABY 後，`clif_parse_Adopt_reply`（`clif.cpp:17616-17649`）的處理：

- accepted 是 0：清掉 `adopt_invite` 就結束，不通知家長。
- 封包裡的 father_AID、mother_AID 兩人都要在線上，而且 father_AID 要等於 `adopt_invite`。所以 client 要把 ZC_REQ_BABY 的第一個 AID（請求者）原樣放回第一個欄位，`FamilyData::answer` 正是這樣送的。
- 接著呼叫 `pc_adoption`（`pc.cpp:1722-1768`）：再跑一次 `pc_try_adopt`，用 `pc_jobchange` 把小孩換成 `class_|JOBL_BABY` 的寶寶職業，保留原本的 job level 與 job exp，再設定 child／father／mother。小孩學到 WE_BABY、WE_CALLPARENT、WE_CHEERUP，兩位家長學到 WE_CALLBABY，三人都存檔，並更新 AG_BABY 成就（小孩 ARG0=1，家長 ARG0=2）。

結婚 `@marry` 走 `pc_marriage`（`pc.cpp:12811`），只要求兩人都未婚、都不是寶寶職業；atcommand 另外檢查背包空格與負重。

#### 流程

tester 與 tester2 的 `login.group_id` 暫時設成 99，tester4 維持 0。全部在 prontera，沒有叫魔物。三個 client 都用 `--online --user X --password tester --no-prefs --mute --no-bgm --trace --packet-lengths …/packets2025_len_main.js`，靠 `--ui-test` 的步驟自動操作：

1. 準備：tester `say @blvl 69`（5→74）、`say /organize adoptp`、`say /invite Tester2`、`say /invite Tester4`、`say @marry Tester2`、`use 2634` 戴上戒指。tester2 `say @blvl 69`（1→70）、`use 2635`。tester2、tester4 用 `--party-test 1` 接受組隊。DB 確認：tester lv74、tester2 lv70，三人 party_id 5，互為 partner，戒指的 `equip` 都是 8。
2. 拒絕：tester4 加 `--family-test 0`；tester 跑 `rtarget player Tester4;wait 1500;shot …;click context 1 23`（23 是 `SocialWindows::e_adopt`）。
3. 同意：tester4 改用 `--family-test 1`，其餘相同。
4. 收尾：tester `say @divorce`；三人依序 `say /leave;click prompt 1` 退出隊伍（ro_client 的 `/leave` 會先跳確認框，`ro_client/src/windows/partials_windows.cpp:181`），最後一人離開時 rathena 自動刪掉 party 5。

#### 結果

| 項目 | 結果 |
| :-- | :-- |
| 右鍵選單 | tester 對 Tester4 按右鍵，選單最後一項是「邀請領養(Tester4)先生/小姐，做為您的小孩」（msg 887）。tester 已經學會 WE_CALLPARTNER，Tester4 也是隊友，所以這一項有出現 |
| 送出請求 | tester 送出 `0x01f9 (6)`，trace 印出 `adoption request to Tester4 (2000003)` |
| 邀請框 | tester4 收到 `0x01f6 (34)`，trace 印出 `adoption offer from Tester (2000000, 2000001)`，也就是請求者 tester 的 AID 和配偶 tester2 的 AID。畫面中央跳出標題「領養」的框，內容依序是 msg 794「有人想要領養您，請問您要答應嗎?」、請求者名字「Tester」、msg 2965 分成兩行的警告「變成小孩後不能轉生，素質會受限，HP和SP會減少，確定要繼續嗎?」，下方是「同意」「拒絕」兩個按鈕 |
| 拒絕 | 1.5 秒後自動按下「拒絕」，送出 `0x01f7 (14)`，trace 印出 `adoption refused`。DB 裡三人的 class、father、mother、child 都沒變，家長端也沒有收到任何封包（和 `clif_parse_Adopt_reply` 的 accepted=0 分支一致） |
| 同意 | 送出 `0x01f7 (14)`，trace 印出 `adoption accepted`。伺服器隨即對三個 client 廣播 Tester4 的外觀：`look 2000003 type 0 = 4023/0`（職業換成 4023 NOVICE_B），type 13 也是 4023 |
| 小孩畫面 | 狀態視窗的職業從「初心者」變成「Baby」；Tester4 的角色明顯比旁邊的 Tester2 小（`main.cpp:5700` 的 `job_titles::is_baby` 縮小規則）；聊天框出現「達成成就 <你願意收養我嗎?>」。學到技能 408（WE_BABY）、409（WE_CALLPARENT）、5065（WE_CHEERUP） |
| 家長 | tester、tester2 各自收到 `skill 410 level 1`（WE_CALLBABY），也看到 Tester4 的外觀更新 |
| DB | tester4 `class=4023`、`father=150000`、`mother=150001`；tester、tester2 的 `child=150003`。另外新增成就 220007（Tester4，Can you grow?）、220008（兩位家長，Being a parent），tester2 還多了 240002（Reaching Level 2） |
| 離婚 | 兩邊都收到 `0x0205 (26)`，戒指由伺服器刪除。父母和小孩的關係不會因為離婚解除（`pc_divorce`，`pc.cpp:12832`，只清 partner_id 與戒指），所以後面直接改 DB 還原 |

截圖（暫存資料夾，沒有進 repo）：tester 的右鍵選單、tester4 的邀請框、收養後的 Baby 狀態與縮小的角色。

這次沒有找到要修的 client bug，程式沒有改。另外看到兩件事，都沒有動：

- 右鍵選單在對方已經是隊友時，仍然列出「邀請 Tester4 加入隊伍」。roBrowser `src/Controls/EntityControl.js:519-524` 也只看 `Session.hasParty && Session.isPartyLeader`，行為一樣。
- 拒絕那一輪，tester 在最後的 10 秒等待期間多送了一次 CZ_USE_ITEM（`0x0439`），用掉 1 瓶紅色藥水（`id=10`，2→1）。腳本裡沒有用道具的步驟，同意那一輪跑同一份腳本也沒有發生。推論：測試視窗在前景時收到外部按鍵（F1 快捷列是 501 紅色藥水）。還原時已經把數量改回 2。

#### 還原

- 測試前用 `mariadb-dump --skip-extended-insert` 把三個角色、三個帳號在這些表的資料存下來，排序後當基準：achievement、bonus_script、cart_inventory、char_reg_num/str、elemental、guild_member、homunculus、hotkey、inventory、memo、mercenary、mercenary_owner、quest、skill、guild、party_bookings、buyingstores、vendings（以上用 char_id）；acc_reg_num/str、global_acc_reg_num/str、login、storage（用 account_id）；`char`（char_id，或 partner_id、father、mother、child 指到這三人的列）、friends（兩個方向）、mail（寄件人或收件人）、pet、sc_data、skillcooldown、party（leader_id）、guild_expulsion。基準共 48 列，包含 tester 的 guild_member `(10,150000,0,0)` 與 char_reg_num `PC_DIE_COUNTER`。
- 測完等三人離線後，`char`、`login` 三列都用基準的 INSERT 改成 `REPLACE INTO` 整列寫回（等級、經驗、HP/SP、能力點、partner／父母／小孩、class、last_login、`login` 的 group_id、logincount、lastlogin、web_auth_token 全部回到原值）。刪掉新增的 4 筆成就與 5 筆技能，重新插入 tester 原本的 `(150000,1,7,0)`，紅色藥水的數量改回 2。party 5 已經由伺服器刪除。
- 再 dump 一次，排序後和基準 `diff` 完全相同（48 列對 48 列）。
- rathena 沒有重啟，`server/conf` 和 container 都沒動。`atcommandlog`、`picklog`、`zenylog` 這類 log 表的新紀錄沒有刪。

## 4. 沒做到的

- **收不到 ZC_REQ_BABY（已補測）**：第一輪只有兩個帳號，只測到 ZC_BABYMSG。後來加上第三個角色，ZC_REQ_BABY、邀請框和 CZ_JOIN_BABY 的同意與拒絕都已實機測過，見 §3.5。
- **ZC_REQ_COUPLE、CZ_JOIN_COUPLE**：rathena 不送也不收（見 §2.1），只有單元測試。
- **white_pulse、450、517**：roBrowser 是空的，沒有東西可以移植。
- **ef_arrow_shower_target 的實機截圖**：效果在命中後 432 ms 才出現，只持續 192 ms，實機截圖沒有拍到箭；有 trace 可以證明效果有啟動，離線截圖也看得到箭。
- `docs/archive/ro-client-features/func-effects.md` 第 1 節還把 295、296、maximize_power_sounds 標成「未做」。這次依規定沒有改那份文件。

## 5. 檔案

- `tools/datagen/build_appearance.py`
- `ro_client/src/effects/track_effects.hpp`、`ro_client/src/effects/track_effects.cpp`
- `ro_client/src/windows/family_data.hpp`、`ro_client/src/windows/family_data.cpp`
- `ro_client/src/windows/social_data.hpp`、`ro_client/src/windows/social_windows.hpp`、`ro_client/src/windows/social_windows.cpp`（選單項目）
- `ro_client/src/app/main.cpp`（只加接點）
- `ro_client/tests/fx_family_test.cpp`、`ro_client/CMakeLists.txt`
