# 全職業技能清單與逐技能自動實測（skill-sweep）

使用者要的是「所有職業的技能清單，一個一個測、一個一張截圖，再留一份文件記錄全部測過」。這份文件說明為此做的工具：

1. **清單產生器** `tools/testing/skill_sweep_list.py`：輸出 `build/skill_list.tsv`（給 client 讀）與 [skill-list.md](skill-list.md)（人看的表）。
2. **自動實測** `ro_client --skill-sweep`：登入測試角色，逐職業換職、逐技能施放，每個技能截一張圖，並記下伺服器的回應。
3. **執行與整理** `tools/testing/skill_sweep.py`：`run` 負責啟動 client、斷掉時接著跑；`report` 把原始紀錄分類，輸出 `results.tsv` 與 [skill-sweep-results.md](skill-sweep-results.md)。

另外兩個 agent 正在修效果繪製（`skill-fx`）和施放流程（`skill-flow`）。等他們的修正合併後，再用這套工具把全部職業完整跑一輪。這次先把工具本身做到正確、可重跑、可續跑，並用 5 個職業試跑。

## 1. 清單產生器

```
python tools/testing/skill_sweep_list.py --appearance build/appearance_db.json \
    --rathena <repo>/upstream/rathena --tsv build/skill_list.tsv \
    --markdown docs/development/ro-client-features/skill-list.md
```

- 職業的技能樹、技能中文名稱、最大等級、技能用到的效果 ID，來自 `build/appearance_db.json` 的 `skill_tree`、`skills`、`skill_effects`。這些由 `tools/datagen/build_appearance.py` 從 twRO GRF（`skilltreeview.lub`、`skillinfolist.lub`）和 roBrowserLegacy `src/DB/Skills/SkillEffect.js` 產生。
- 施放對象、需要的物品、彈藥、武器、狀態（`State`）、前置狀態（`Status`）、氣彈、施放後延遲與冷卻，來自 `upstream/rathena/db/re/skill_db.yml` 的 `TargetType`、`Requires`、`AfterCastActDelay`、`Cooldown`。沒有 `TargetType` 的技能算被動。物品的 AegisName 轉 ID 用 `upstream/rathena/db/re/item_db_*.yml`；彈藥與武器各挑一件同類型、`EquipLevelMin` ≤ 1 的物品當代表。
- 規模：79 個職業、1356 格、1137 個不重複技能（主動 991、被動 146；這裡的被動照 rathena `TargetType` 判定）。
- 同一技能出現在多個職業時，只在「首次出現」的職業實測一次（順序照 `skill_tree`：初心者、一轉、二轉……）。其他職業在清單的「首次出現」欄寫出那個職業，結果表也直接沿用。
- 產生器只讀 rathena，不在裡面寫任何檔案。YAML 用內建的小型解析器讀（`db/*.yml` 只用到區塊 mapping、序列和純量），不需要另外裝套件。

`build/skill_list.tsv` 欄位：`job_id job skill_id aegis name max_level kind target cast_on inf effects items ammo weapons state status spheres delay_ms cooldown_ms flags first_job_id first_job`。物品寫成 `ID:數量`，彈藥和武器寫成 `類型:代表物品ID`，多筆之間用 `;` 隔開。

## 2. 自動實測：`ro_client --skill-sweep`

### 2.1 用法

建議透過 `tools/testing/skill_sweep.py run` 執行（見 §3）。直接下指令的話：

```
./build/ro_client/Release/ro_client.exe --online --user skilltest2 --password tester --no-prefs --mute --no-bgm \
    --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
    --skill-sweep build/skill_list.tsv --sweep-out <repo>/assets/skill-test/skill-sweep \
    --sweep-jobs 4,8,4057
```

| 選項 | 預設 | 說明 |
|---|---|---|
| `--skill-sweep PLAN.tsv` | — | 清單（§1 的 TSV）；有給才會啟動 |
| `--sweep-out DIR` | `.` | 寫 `DIR/raw.tsv`，截圖存在 `DIR/shots/` |
| `--sweep-jobs 4,8` | 全部 | 只跑這些職業 ID（執行順序仍照清單） |
| `--sweep-skills 41,50` | 全部 | 只施放這些技能 ID。清單裡同職業的其他列不施放，但其中的 IsQuest 技能仍會先 `@questskill`（例如 AM_CALLHOMUN 要先學 AM_BIOETHICS） |
| `--sweep-spot MAP,X,Y` | `prt_fild08,170,370` | 測試地點 |
| `--sweep-mob ID` | `2410` | 目標魔物（`DUMMY_100`，`upstream/rathena/db/re/mob_db.yml`：Ai 06、99,999,999 HP、`Class: Boss`）。Boss 會被 rathena 當成狀態免疫（`mob.cpp` `MobDatabase::loadingFinished` 加上 `MD_STATUSIMMUNE`），所以 SA_ELEMENT 四屬性、KG_KYOMU、KG_KAGEMUSYA 改叫 `MM_MAGIC_SEAL`（2938：Ai 06、不是 Boss、10,000,000 HP、沒有魔物技能），見 `skill_sweep_combo.cpp` 的 `target_mob` |
| `--sweep-limit N` | 0（不限） | 施放 N 個技能後停止（除錯用） |
| `--sweep-party NAME` | — | 開始前先 `@party NAME`（需要隊伍的技能用；給了 `--sweep-ally` 而沒給這個時，隊名是 `SkillSweep`） |
| `--sweep-ally NAME` | — | 隊友角色名稱：邀請他入隊，`ally` 技能放在他身上（§6.2） |
| `--sweep-mob-at DX,DY` | `0,0` | 從測試點偏移這麼多格的地方叫魔物，再回到測試點（§6.2） |
| `--sweep-partner MAP,X,Y` | — | 不跑 sweep，當另一個 sweep 的隊友在這格待命（§6.2） |
| `--sweep-stay 1` | — | 跑完不關 client |
| `--sweep-motion-shots 0,300,800` | — | 技能第一個效果或數字出現後，在這幾個時間點（ms）各多截一張圖，檔名 `NAME_m{ms}.png`，另有對準自己角色的 `_on.png`，用來看動作（[skill-motion.md](skill-motion.md)） |

### 2.2 每個職業、每個技能做的事

程式在 `ro_client/src/sweep/skill_sweep.cpp`（流程）、`skill_sweep_plan.cpp`（讀清單和續跑檔，沒有 SDL／OpenGL 相依，可以單獨做單元測試）、`client_skill_sweep.cpp`（接上 `ClientApp`）。

- **職業開始**：`@option 0 0 0`（清掉手推車、鷹、騎乘、隱匿）→ `@jobchange ID` → `@blvl 999`、`@jlvl 999`（rathena 會壓到該職業的上限）→ `@allskill` → `@allstats` → `@heal` → 不在測試點就 `@warp`。接著等伺服器回報職業已換（`ZC_PAR_CHANGE` 的 SP_JOB）並送來技能清單，最多等 10 秒；職業沒換成功的話，這個職業的技能全部記為「無法測」。
- **每個技能施放前**：
  - 如果上一個技能開了技能選單（瞬間移動 Lv2 的地點清單、自動念咒等，`CoverageExtras::owns_dialog`），先選「取消」（0xff）。rathena 在選單沒回覆時，會**不回應地丟掉**下一個技能請求（`upstream/rathena/src/map/clif.cpp` `clif_parse_UseSkillToId` 的 `menuskill_id` 判斷）。
  - 進入新的 `State` 群組時套用對應指令（`skill_sweep_plan.cpp` `state_setup`）：`Cart`→`@cart 1`、`Falcon`→`@option 0 0 16`、`Wug`→`@option 0 0 1048576`、`Riding`／`Ridingdragon`／`Mado`／`Ridingwug`→`@mount`。選項位元出自 `upstream/rathena/src/map/status.hpp`（OPTION_FALCON 0x10、OPTION_WUG 0x100000）。同一職業的技能會先測不需要 State 的，再依 State 分組測。
  - 角色死亡時 `@alive`；處於隱匿類 option（0x2／0x4／0x4000）時 `@option 0 0 0`；被傳走時 `@warp` 回測試點。
  - `@heal`、`@resetcooltime`，四轉職業（job ID ≥ 4252）再加 `@healap`。
  - 依 `Requires` 補需要的東西：物品不夠就 `@item` 給 10 倍（`Amount: 0` 表示「身上要有但不會消耗」，至少給 1 個）、彈藥 300 個並裝上、武器或盾牌沒裝就 `@item` 後裝備，需要氣彈就 `@spiritball N`。
  - 製作類技能的材料不在 `Requires` 裡，另外補（2026-12-08，`skill_sweep_combo.cpp` `list_materials`）：AC_MAKINGARROW 給 Jellopy 909×5（`upstream/rathena/db/create_arrow_db.yml`），SA_CREATECON 給 Blank Scroll 7433、Red Blood 990 各 5 個（`upstream/rathena/db/re/produce_db.txt` 第 392 行）。
  - 魔導機甲群組開始的那一列只送一次 `@mount`。之前「被自爆卸下就再騎上」的檢查在同一列又送了一次，把剛騎上的機甲卸掉，NC_PILEBUNKER 之前就是因此被拒絕（2026-12-08 修正）。
- **目標**：對象是敵人或地面的技能，要找 12 格內的 `--sweep-mob` 魔物。找不到就 `@monster ID 1`，最多叫 3 次，還是沒有才改用身邊其他魔物，或記為「無法測（身邊叫不出目標魔物）」。
  - 有些技能對假人沒有反應，改叫別的魔物（2026-12-08，`skill_sweep_combo.cpp` `target_mob`）：
    - SA_ELEMENT 四屬性、KG_KYOMU、KG_KAGEMUSYA 叫 `MM_MAGIC_SEAL`（2938）。假人是 Boss，伺服器當它狀態免疫。
    - HT_POWER 只打動物、獸人、昆蟲（`upstream/rathena/src/map/skills/archer/beaststrafing.cpp`），GS_CRACKER 的暈眩會被 Boss、VIT 和高等級抵抗。這兩個叫 `NIHILITY_ZEM`（2035：昆蟲、Ai 06、等級 90、VIT 0、沒有魔物技能）。
- **施放**：用技能清單裡的等級（`@allskill` 後就是最高等級）。
  - Attack：`Online::use_skill(技能, 魔物)`
  - Self／Support：`use_skill(技能, 自己)`
  - Ground：`use_skill_ground` 放在魔物所在的格子
  - Trap：放在角色右邊 2 格。TargetType 是 Trap 的技能（HT_REMOVETRAP、HT_SPRINGTRAP）不是放陷阱，而是對陷阱施放：先放一個自己的 HT_TALKIEBOX，等它的技能單位出現，再用 `use_skill(技能, 單位 ID)` 施放。rathena 收到地面施放會直接丟掉（`upstream/rathena/src/map/clif.cpp` `clif_parse_UseSkillToPos` 要 `INF_GROUND_SKILL`），HT_REMOVETRAP 也只收自己的陷阱（`upstream/rathena/src/map/skills/archer/removetrap.cpp`）。
- **連段與前置步驟**（2026-12-07，`ro_client/src/sweep/skill_sweep_combo.cpp`）：有些技能要先有上一招開的連段（rathena `SC_COMBO`）或某個狀態，找到目標後先跑這些步驟再施放。
  - 武僧：`@spiritball 5`，普攻假人直到伺服器送來 `ZC_COMBODELAY`（0x01d2，三段掌按機率觸發，`upstream/rathena/src/map/battle.cpp` `battle_weapon_attack`），再依序接 MO_CHAINCOMBO → MO_COMBOFINISH → CH_TIGERFIST／CH_CHAINCRUSH（`upstream/rathena/src/map/skill.cpp` `skill_combo`）。
  - 跆拳道踢技：先關掉其他三個架式、開這招的架式，普攻到伺服器對主角送出該架式的 `ZC_USE_SKILL`（踢技準備好的訊號，`upstream/rathena/src/map/status.cpp` SC_COMBO 開始時的 `clif_skill_nodamage`；跆拳道不送 0x01d2），再踢。
  - SR_FALLENEMPIRE 接在 SR_DRAGONCOMBO 之後；SJ_SOLARBURST 接在 SJ_PROMINENCEKICK 之後（要太陽架式）；SL_SMA 在 SL_STUN 打中、主角出現 EFST_SMA_READY 後；SP_SWHOO 在 SP_SPA 之後、主角出現 EFST_USE_SKILL_SP_SPA 後。
  - 連段要等 0x01d2 的 delay 過了才能放（太早放會被 `USESKILL_FAIL_SKILLINTERVAL` 拒絕，`clif.cpp` `clif_parse_skill_toid` 的 `canact_tick`），而且 SC_COMBO 只再多留 300 ms（`status.cpp` SC_COMBO，`combo_delay_rate` 100），所以在 delay 後 60 ms 送出（60 ms 是推論的安全值）。
  - 連段技能施放時 client 不再送停止攻擊：rathena 對連段技能不停攻擊，而且 MO_COMBOFINISH、踢技這類 `NoTargetSelf` 連段要用正在攻擊的目標（`upstream/rathena/src/map/unit.cpp` `unit_skilluse_id2` 的 `ud->target`），送了 `CZ_CANCEL_LOCKON` 目標就清掉了。
  - 某一步逾時（普攻 30 秒、其他 4～6 秒）就照樣施放，`note` 記 `combo:timeout-技能ID`；施放後沒有任何效果，就整串重跑一次（普攻還在打，數字不算）。連段或陷阱技能送出後 1.5 秒內伺服器都沒回應，就每 200 ms 再送一次：rathena 在 canact 延遲內收到技能會直接丟掉、不給訊息（`upstream/rathena/src/map/clif.cpp` `clif_skill_fail` 預設不顯示 `USESKILL_FAIL_SKILLINTERVAL`），普攻也會設這個延遲（`upstream/rathena/src/map/unit.cpp` `unit_attack_timer_sub`），而踢技的訊號不帶延遲長度。
- **觀察**（每一幀，在 `render_effects` 取走效果事件之前）：
  - 伺服器回應：`Online::status()` 的每次變化，例如 `casting X`、`used X`、`X hit for N`、`X failed (cause N)`、`X failed`。
  - 詠唱條：`Online::casts`。
  - 播了哪些效果 ID：`Online::effect_events`，分成詠唱中和詠唱後兩組，只算主角、目標、新的地面技能單位，以及主角附近格子上的效果。
  - 目標被暈眩或睡眠時，伺服器送的是 opt1（`ZC_STATE_CHANGE` 的 body state 3／4），不是 EFST。client 在頭上畫 `status-stun`／`status-sleep`，sweep 把它記成效果 `status-stun`／`status-sleep`（2026-12-08）。
  - 數字：新出現的 `Online::popups`。
  - 狀態：主角的 `Online::statuses` 有新增或刷新的，以及目標的 `unit_statuses` 有新增的。
  - 新的地面技能單位種類：`Online::skill_units`。
- **截圖**：時機依序是（a）伺服器拒絕時立刻截；（b）詠唱後第一個效果或數字出現後 350 ms；（c）都沒有的話，詠唱結束後 900 ms。圖存成半尺寸 PNG，畫面讀取方式和 `ClientApp::take_screenshot` 相同，寫檔用 `hotkeys::write_screenshot`，但不加日期戳記和 logo。檔名是 `職業ID_技能ID_aegis.png`。
- **結束一個技能**：伺服器拒絕後再等 300 ms，或詠唱結束 1.8 秒、且第一個效果出現 1.5 秒後才結束；最長等 20 秒。如果什麼回應都沒有（沒有任何狀態行、聊天訊息、效果、數字、詠唱或狀態變化），就在原地再施放一次。早期版本會先 `@warp` 回測試點再重放，結果角色一直在地圖上跳；伺服器端殘留的技能選單現在改成每個技能前直接取消（傳送地點選單送 0xff，物品鑑定這類物品清單送 index -1，見 `upstream/rathena/src/map/clif.cpp` `clif_parse_ItemIdentify`），所以不再傳送。寫進 `raw.tsv` 後，等該技能的 `AfterCastActDelay`（最多 3 秒）再測下一個。
- **全部結束**：`@killmonster`，然後關掉 client。

### 2.3 續跑

`raw.tsv` 每寫一列就 flush。啟動時讀取已經有的 `(job_id, skill_id)` 並跳過，所以中途被關掉或斷線，重跑同一個指令就會接著做。被動、無法測的技能也會寫一列，同樣不會重做。

### 2.4 `raw.tsv` 欄位

`job_id skill_id job aegis name target level note lines cast_ms cast_effects effects popups self_status target_status units shot target_unit chat cast_on crop`

- `note`：空白表示有施放；`passive`；`skip:not-learned`、`skip:no-target`、`skip:jobchange`、`skip:no-ally`（帶 `NoTargetSelf` 的隊友技能，但沒有隊友）；`ally:self`（隊友技能，但沒有隊友，改放自己）
- `cast_on`：這一次放在誰身上（§6）；`crop`：以目標為中心的裁切圖（§6.3）
- `lines`：`Online::status()` 的變化，用 ` | ` 隔開
- `effects`／`cast_effects`：效果 ID，重複的寫成 `IDxN`
- `popups`：`self:+1431`、`target:4092` 這類
- `target_unit`：目標魔物的 `class 名稱 (x,y)`

## 3. 執行與整理：`tools/testing/skill_sweep.py`

```
# 跑指定職業（不給 --jobs 就是全部），跑完自動產生報告
python tools/testing/skill_sweep.py run --jobs 1,4,8,4057,4256 \
    --out <repo>/assets/skill-test/skill-sweep \
    --user skilltest2 --password tester --char-id 150009 \
    --markdown docs/development/ro-client-features/skill-sweep-results.md

# 把「伺服器拒絕」和「沒有回應」的列拿掉重測
python tools/testing/skill_sweep.py run --jobs 4256 --redo rejected,noresponse --user skilltest2 --password tester --char-id 150009
# 只重測某些技能
python tools/testing/skill_sweep.py run --redo-skills 28,29 --user skilltest2 --password tester --char-id 150009
# 只施放某些技能（同職業其他列只拿來 @questskill，不施放）
python tools/testing/skill_sweep.py run --skills 147,1007 --user skilltest2 --password tester --char-id 150009

# 只重新分類、產生報告（不連線）
python tools/testing/skill_sweep.py report --jobs 1,4,8,4057,4256 --markdown docs/development/ro-client-features/skill-sweep-results.md
```

- `run` 啟動前，會用 `docker compose ... exec -T db mariadb` 查 `char.online`，等角色離線（`--char-id`）。client 的輸出附加到 `OUT/client.log`。client 提早結束時會自動重開，最多 `--restarts` 次（預設 3）；如果某次重開後完全沒進度，就停下來，避免無限重開。
- 預設路徑：清單 `build/skill_list.tsv`、client `build/ro_client/Release/ro_client.exe`、封包長度表 `protocol/packet_lengths_20260219.txt`（[封包表](../packet-table.md) §7；2026-12-08 前是 roBrowserLegacy 的 `packets2025_len_main.js`）。
- `report` 輸出 `OUT/results.tsv`。清單裡每一格一列，包括非首次出現的職業，這些列的 `tested_at` 寫出實測的職業。加上 `--markdown` 時會同時產生結果頁。

### 3.1 結果分類

| 類別（`class`） | 中文 | 判定 |
|---|---|---|
| `effect` | 成功有效果 | 播放了 SkillEffect.js 為這個技能列的效果 ID 之一，或出現新的地面技能單位。SkillEffect.js 沒列這個技能時，只要有播任何效果就算，並在備註寫明 |
| `noeffect` | 成功但無效果 | 伺服器有接受（`casting`／`used`／`hit for`），或有數字、狀態變化，但沒播到這個技能自己的效果。備註寫「沒播 SkillEffect.js 列的 X」或「SkillEffect.js 沒列這個技能」 |
| `rejected` | 伺服器拒絕 | `ZC_ACK_TOUCHSKILL`（`X failed (cause N)`，cause 名稱從 `upstream/rathena/src/map/clif.hpp` `enum useskill_fail_cause` 讀取，常見的附中文）；或 `ZC_USE_SKILL` 的結果為 0（`X failed`） |
| `passive` | 被動 | 不施放 |
| `untestable` | 無法測 | 工具沒辦法準備好：`@allskill` 後技能清單沒有這個技能、叫不出目標、職業換不過去 |
| `noresponse` | 無法測（沒有回應） | 原地施放第二次，還是什麼回應都沒有 |

- 不算數的狀態：EFST 46（`EFST_POSTDELAY`，roBrowserLegacy `src/DB/Status/StatusConst.js` `POSTDELAY: 46`）是每次施放都會刷新的施放後延遲圖示，不算這個技能造成的狀態。
- 「成功有效果」的意思是 **client 把效果交給了繪製**，不代表畫面上真的畫出來了。例如 STR 效果讀到了卻什麼都沒畫，這種問題要看截圖才能判斷。

## 4. 試跑結果（2026-12-06）

帳號 `skilltest2`（char_id 150009），地圖 `prt_fild08` (170, 370)，目標 `DUMMY_100`。跑的是 Swordman（1）、Acolyte（4）、Priest（8）、Arch Bishop（4057）、Cardinal（4256）。結果在 [skill-sweep-results.md](skill-sweep-results.md)，原始資料與截圖在 `<repo>/assets/skill-test/skill-sweep/`（`raw.tsv`、`results.tsv`、`client.log`、`shots/`，Git 忽略）。

- 5 個職業共 80 個技能（各職業首次出現的），施放 67 次，5 個職業約 5 分鐘（平均每個技能約 4.5 秒）。照這個速度，全部 991 個主動技能大約要 75 分鐘再加上換職的時間（推論）。
- 第一次跑時，Cardinal 的「驅魔風暴」「神聖權能」被拒絕，原因是 cause 100 `USESKILL_FAIL_AP_INSUFFICIENT`（AP 不足）。之後加了 `@healap`，再用 `run --jobs 4256 --redo rejected` 重測，兩個都成功。這也順便驗證了 `--redo` 和續跑。
- 截圖：67 張，每張約 1.8 MB（960×600 PNG）。全部跑完估計約 2 GB（推論）。
- `@monster` 叫出的 Dummy 在結束時用 `@killmonster` 清掉了（`client.log` 有 `say @killmonster`）。

| 職業 | 成功有效果 | 成功但無效果 | 伺服器拒絕 | 被動 | 無法測 | 無法測（沒有回應） |
|---|---|---|---|---|---|---|
| Swordman（1） | 3 | 1 | 0 | 5 | 1 | 0 |
| Acolyte（4） | 7 | 2 | 3 | 2 | 1 | 0 |
| Priest（8） | 12 | 1 | 1 | 1 | 1 | 1 |
| Arch Bishop（4057） | 12 | 8 | 1 | 0 | 0 | 0 |
| Cardinal（4256） | 15 | 0 | 0 | 2 | 0 | 0 |

代表截圖（`assets/skill-test/skill-sweep/shots/`）：

- `4256_5280_CD_DILECTIO_HEAL.png`：博愛治癒，主角身上有綠色的效果，數字 +11078。
- `8_79_PR_MAGNUS.png`：十字驅魔攻擊，地面上的光柱與傷害數字 2480。
- `1_5_SM_BASH.png`：狂擊，打擊效果與數字 1178。
- `4057_2040_AB_ADORAMUS.png`：謳歌，傷害 14880。
- `4_26_AL_TELEPORT.png`：瞬間移動 Lv2，畫面上是「請選擇空間移動的位置」的選單。

### 4.1 試跑找到、屬於其他 agent 範圍的問題（只記錄，沒有修改）

給 `skill-flow`／`skill-fx` 參考，都要再查證：

- **AL_RUWACH（光獵）**：伺服器回 `used`，但沒播 SkillEffect.js 列的效果 1。
- **PR_TURNUNDEAD（轉生術）**：只有 `casting`，之後沒有任何結果行或效果（目標是 Boss 類的 Dummy，可能是伺服器端本來就沒有結果；待查）。
- **SM_PROVOKE（挑釁）**：只有 `casting`，沒有 `used`，也沒播效果 67（同上，可能和 Boss 有關；待查）。
- **Arch Bishop 的 8 個「成功但無效果」**（AB_CLEMENTIA、AB_PRAEFATIO、AB_LAUDAAGNUS、AB_CANTO、AB_RENOVATIO、AB_LAUDARAMUS、AB_EXPIATIO、AB_VITUPERATUM）：伺服器接受，也出現狀態或數字，但 roBrowserLegacy `SkillEffect.js` 沒有列這些技能的效果，所以施放後什麼效果都沒播。要看官方 client 這些技能是不是靠狀態效果（EFST）來表現（待查）。
- **AB_SILENTIUM（靜寂）**：SkillEffect.js 沒列，實際播的是 87（推論：來自目標的沉默狀態效果）。

### 4.2 被拒絕的技能（伺服器端原因，不是 client 的問題）

- AL_HOLYWATER、PR_BENEDICTIO：cause 0（條件不符）。前者需要站在水上（`State: Water`），後者需要兩側有服事類隊友（推論，依 rathena `skill.cpp` 的條件，待查）。
- AL_WARP：cause 0（沒有記錄點，推論）。
- AL_DECAGI：`ZC_USE_SKILL` 結果為失敗。Dummy 是 Boss 類，推論對 Boss 無效。
- AB_CONVENIO：cause 0（需要隊長與隊伍，推論）。

## 5. 已知限制

- **目標是 Boss 類的 Dummy**：不死、不動、不反擊，方便重複測試；但 Boss 對很多狀態異常有抗性，降速、沉默、挑釁這類技能可能被判為無效。必要時可以換目標，例如 `--sweep-mob 1002`（Poring），不過這種魔物一打就死，會一直重叫。
- **前一個技能的效果會殘留**：
  - 地面技能（聖靈降臨祈禱、光耀之堂）的持續補血會在後續技能中跳數字、播 1808／312。分類時只認這個技能自己的效果 ID，但「數字」「效果」欄仍可能混入殘留的值。
  - buff 在換職後也還在（截圖上方的狀態列）。
  - 目前沒有在技能之間清掉所有狀態；`@die`＋`@alive` 可以清，但會讓畫面和數字更亂，所以沒用。
- **`@allskill` 不給的技能**：任務技能（例如 AL_HOLYLIGHT、SM_AUTOBERSERK、PR_REDEMPTIO）會記為「無法測（技能清單沒有）」。要測就得先用 `@skill`／任務取得，這個工具沒做。
- **需要特定狀態的技能**：
  - 已處理：手推車、鷹、狼、騎乘、魔導機甲、盾牌。`Mado`／`Ridingdragon`／`Ridingwug` 都用 `@mount`，是依 rathena `ACMD_FUNC(mount_peco)` 推論，還沒實測。
  - 星帝的 `Sunstance`／`Moonstance`／`Starstance`／`Universestance`（2026-12-07）：清單產生器把對應架式技能填進 `pre_skill`／`pre_status`，主角身上沒有那個狀態才先放架式（架式是開關，再放一次會關掉）。之前 SJ_PROMINENCEKICK 回「使用技能失敗」，是前一列的 SJ_LUNARSTANCE 把太陽架式換掉了（`upstream/rathena/src/map/skill.cpp` `skill_check_condition_castbegin` 的 `ST_SUNSTANCE`）。
  - 沒處理：`Water`、`Elementalspirit`、`Move_Enable`、`Recover_Weight_Rate` 等，以及 `Status` 欄的前置狀態（32 個技能）。這些照常施放，結果會是「伺服器拒絕」並附上原因。
- **需要隊友或隊伍的技能**：`PartyOnly` 技能可以用 `--sweep-ally` 開第二個角色測（§6.2）。合奏、婚姻、公會技能還是測不了（合奏要兩個人同時演奏，第二個角色只會待命）。
- **其他**：
  - 需要選單回應的技能（瞬間移動 Lv2、傳送之陣、自動念咒等）只截到選單，然後就取消。
  - 會移動或傳送角色的技能，下一個技能前會 `@warp` 回測試點。
  - 杜蘭族（Summoner／Spirit Handler）不能從人類換過去，那幾個職業會記為「職業換不過去」（推論，還沒實測）。
- **截圖時機是估的**：依第一個效果出現的時間截圖。效果很長或延遲出現的技能，截到的可能是開頭或結尾。
- **測試點必須能站**：rathena 收到不能站的座標時會回「Invalid coordinates, using random target cell」，把角色丟到隨機位置（`upstream/rathena/src/map/atcommand.cpp` `ACMD_FUNC(mapmove)`）。`prt_fild01 200,200` 就是不能站的格子（GAT 類型 1），2026-12-06 的完整測試因此讓角色在地圖上亂跳。現在開始前會先檢查測試點，不能站就報錯停止；完整測試改用 `prt_fild01,188,206`，周圍 15×15 格都能走。
- **必須單獨使用帳號**：sweep 會一直下 GM 指令（`@killmonster` 會清掉整張地圖的魔物）。完整跑的時候，不要讓其他人同時在 `prt_fild08` 測試。

## 6. 施放對象分開測（使用者 2026-12-06 要求，2026-12-07 完成）

使用者要求：技能的施放對象要分好。很多技能要放在魔物身上，不是自己身上；很多技能要放在隊友或自己身上；也有技能兩種都能放，兩種都要測。

### 6.1 判定規則

清單產生器多了一欄 `cast_on`（`tools/testing/skill_sweep_list.py` `cast_on()`），依據是 rathena 伺服器實際怎麼檢查目標：

- `upstream/rathena/src/map/skill.cpp` `skill_castend_id_check`：
  - `Attack` 技能，以及帶 `NoTargetSelf` 的 `Self` 技能（連招），用 `BCT_ENEMY` 檢查，只能放敵人。
  - 帶 `NoTargetEnemy` 的技能用 `BCT_NOENEMY`。
  - 其他技能不檢查目標，所以 `Support` 技能也能放在敵人身上（例如治癒術打不死屬性）。
  - 帶 `PartyOnly`／`GuildOnly` 的技能，目標不是自己時再加上 `BCT_PARTY`／`BCT_GUILD`。
- `upstream/rathena/src/map/clif.cpp` `clif_parse_UseSkillToId`：`Self` 技能不管 client 指定誰，伺服器都改成施法者自己。
- `upstream/rathena/src/map/unit.cpp` `unit_skilluse_id2`：帶 `NoTargetSelf` 的技能不能放自己。連招會改用正在攻擊的目標（`ud->target`）。

| `cast_on` | 條件（rathena `skill_db.yml`） | 技能數（每個技能算一次） | 實測時放在 |
| --- | --- | --- | --- |
| `enemy` 敵人 | `Attack`；`Self` 加 `NoTargetSelf`（連招 10 個） | 332 | 目標魔物 |
| `self` 自己 | `Self` | 417 | 自己 |
| `ally` 隊友 | `Support` 加 `PartyOnly`、`GuildOnly` 或 `NoTargetEnemy` | 24 | 隊友（沒有隊友時放自己；帶 `NoTargetSelf` 的記為「沒有隊友」） |
| `both` 敵人＋隊友 | 其他 `Support`；`Attack` 加 `PartyOnly`（RK_PHANTOMTHRUST、AB_CLEARANCE、SA_DISPELL、PF_SOULCHANGE） | 74 | 各放一次：先放魔物，再放隊友 |
| `ground` 地面 | `Ground` | 120 | 目標魔物所在的格子 |
| `trap` 陷阱 | `Trap` 或 `IsTrap` | 24 | 自己右邊 2 格 |
| `passive` 被動 | 沒有 `TargetType` | 146 | 不施放 |

合計 1137 個技能。`ally` 包括 CR_DEVOTION、AM_POTIONPITCHER、SA_FLAMELAUNCHER 系列和 Cardinal 的 CD_DILECTIO_HEAL 等。`both` 包括 AL_HEAL、AL_BLESSING、AL_INCAGI、AL_CURE、PR_KYRIE、SL_* 靈魂連結系列等（完整清單見 [skill-list.md](skill-list.md) 的「施放對象」欄）。

`both` 的意思是「伺服器允許放在敵人身上」，不代表對敵人一定有效果。例如對非不死屬性的魔物放治癒術，會直接補魔物的血。§6 原本第 4 點「需要特定敵人的技能要叫對應的魔物」這次還沒做（例如治癒術打不死屬性要叫不死魔物）。

### 6.2 隊友怎麼來

隊友是第二個 client，用另一個帳號登入後在旁邊待命：

- `ro_client --online --user skillally --password tester --sweep-partner MAP,X,Y`
  - 站在指定格子，不在那裡就 `@warp` 回去（每 4 秒最多一次）。
  - 死了就 `@alive`，被隱匿類 option 藏起來就 `@option 0 0 0`。
  - 收到組隊邀請一律接受（`ro_client/src/sweep/skill_sweep.cpp` `Partner::step`）。
- 主角加 `--sweep-ally 角色名稱`：
  - 開始時如果還沒有隊伍，先 `@party SkillSweep`（隊名可用 `--sweep-party` 改）。
  - 接著每 3 秒送一次組隊邀請（`CZ_PARTY_JOIN_REQ`），直到隊伍名單裡出現這個角色；30 秒內沒加入就不等了，之後 `ally` 改放在自己身上。
  - 放 `ally` 技能時找畫面上、9 格內的這個角色。不在視野內就最多等 10 秒（隊友會自己 warp 回來）。
- `tools/testing/skill_sweep.py run` 給了 `--ally-user` 時，會在每次啟動主角前先開隊友的 client（輸出寫到 `OUT/partner.log`），主角結束後關掉。
- 測試用帳號：
  - 主角 `skilltest1`（char 150008，GM 99）。
  - 隊友 `skillally`（account 2000007，char 150010 `SkillAlly`，GM 99）。這個帳號是 2026-12-07 為了這個測試新建的，直接寫進 DB 的 `login` 和 `char` 表；不需要時可以刪掉。

指令範例（地圖 `prt_fild05` (222, 242) 周圍 17×17 格都能走；Cardinal 的帳號在 `pay_fild04`，完整測試在 `prt_fild01`，兩張都不要用）：

```
python tools/testing/skill_sweep.py run --jobs 4,14,4256 \
    --out <repo>/assets/skill-test/targets/party \
    --user skilltest1 --password tester --char-id 150008 \
    --spot prt_fild05,222,242 --mob-at 3,0 \
    --ally-user skillally --ally-password tester --ally-name SkillAlly --ally-char-id 150010 \
    --ally-spot prt_fild05,220,243 --cwd <repo>
```

- `--mob-at 3,0`：叫魔物前，主角先 `@warp` 到測試點右邊 3 格，`@monster` 之後再 warp 回來，魔物就不會疊在主角身上。以前的截圖裡，魔物常和主角站在同一格，看不出特效到底在誰身上。
- `--cwd <repo>`：worktree 裡沒有 `assets`，要從這裡找 GRF。
- 不給 `--ally-*` 時，`ally` 技能放自己，行為和以前一樣。`both` 技能仍然會放兩次，第二次放自己。

### 6.3 輸出的變化

- `raw.tsv` 多了兩欄：`cast_on`（這一次放在誰身上）和 `crop`。續跑時用（職業、技能、`cast_on`）判斷做過沒有；舊的 `raw.tsv` 沒有 `cast_on` 欄，就視為這個技能每一種都做過了。
- `both` 技能的截圖檔名後面加 `_enemy`／`_ally`。
- 放在單位身上的技能（敵人、隊友、地面技能的目標魔物），另外存一張 400×400 的原尺寸裁切圖 `NAME_on.png`，中心是那個單位的腳底。要看特效在魔物身上哪個位置，看這張就好。
- `results.tsv` 和結果頁：每一次施放一列，「對象」欄寫敵人、隊友、自己、地面。

### 6.4 實測（2026-12-07，`assets/skill-test/targets/`）

| 資料夾 | 職業 | 魔物 | 結果 |
| --- | --- | --- | --- |
| `acolyte/` | Acolyte（4） | DUMMY_100 | 19 次施放。治癒術、治療術、加速術、天使之賜福各放魔物、隊友一次，8 次都成功有效果。隊友頭上有 +1431 綠字（`4_28_AL_HEAL_ally.png`） |
| `party/` | Crusader（14）、Cardinal（4256） | DUMMY_100 | 42 列。CR_DEVOTION、CD_DILECTIO_HEAL、CD_ARGUTUS_VITA 等 `PartyOnly` 技能放在隊友身上都成功。CD_REPARATIO 放魔物時被拒絕（cause 0），放隊友成功 |
| `after-dummy/` | Sky Emperor（4302）、Shinkiro（4304）、Night Watch（4306） | DUMMY_100 | 54 列，用來看四轉技能的特效位置 |
| `large/`、`large2/` | Assassin（12）、Monk（15）、Magician（2） | BARRICADE（1905）、MM_MAGIC_SEAL（2938） | 用來看大體型魔物。BARRICADE 對大多數技能回 cause 0，不適合當目標；MM_MAGIC_SEAL 可以 |
| `anchor/` | — | — | §6.5 的修正前後對照 |

### 6.5 放在魔物身上的特效位置（使用者 2026-12-06 要求）

使用者實測發現：技能放在魔物身上時，很多特效和動畫沒有出現在魔物的中心。

#### 6.5.1 參考 client 怎麼放

- roBrowserLegacy `src/Renderer/EffectManager.js` `spamSTR`：建立 `StrEffect` 時不會給 `ownerEntity`。`attachedEntity` 只是讓位置跟著單位移動。
  - 只有帽子特效走 `ownerEntity` 這條路：`src/Renderer/Entity/EntityAttachments.js` 會設定 `strEffect.ownerEntity`。
  - 因此 `src/Renderer/Effects/StrEffect.js` `layout()` 對所有技能特效的放法是：
    - EZ2 列（有 `xOffset`／`yOffset`）：畫面中心 (320, 240) 對準位置，再依 PosX/PosY 移動，5 單位一格。
    - 一般列：(320, 320) 對準位置，再往下半格（`StrEffect.vs` `uVerticalBase`）。
- rustnarok-client `src/fx/effects.rs` `STR_RISE`：STR 的 (320, 240) 畫在主人腳底上方 80 個螢幕像素，也就是 (320, 320) 落在腳底，沒有往下半格。
  - 這和 roBrowserLegacy 差半格，兩邊說法不同，這裡不裁決。
  - 本 client 的做法：放在單位身上照 rustnarok，放在格子上照 roBrowserLegacy。
- **兩邊都不依魔物體型調整高度。**
  - rustnarok `src/fx/world_str.rs` `head_offset` 的說明寫「它不跟著圖的大小」。
  - roBrowserLegacy 只有帽子特效會依 `xSize` 縮放大小。
  - 所以對小魔物（例如 DUMMY_100 只有約 40 像素高）來說，打擊特效的中心會在牠頭上方；對大魔物（MM_MAGIC_SEAL 約 150 像素高）來說，中心會在下半身。照兩個參考 client 的寫法，原版就是這樣（推論，沒有官方 client 可以對照）。

#### 6.5.2 找到並修正的錯誤

`ro_client/src/render/render_effects.cpp` 的舊邏輯是：EZ2 列只要掛在單位身上，就改用帽子特效的放法，(320, 320) 對準腳底。這樣技能特效的中心會比兩個參考 client 高 80 個 STR 像素（約 2.3 格），畫在目標頭上。

修正後（`ro_client/src/render/str_layout.hpp`，單元測試 `ro_str_layout_test`）：

- 只有帽子 STR（`entity_fx.cpp` 的 `hat:` 列）保留 (320, 320) 的放法。
- 技能的 EZ2 列一律以 (320, 240) 為中心。

修正前後對照（`assets/skill-test/targets/anchor/`，主角身上用 `--effect-test` 播放，取主角附近 400×400）：

- `before_chargingpierce_hit_1_c.png`／`before_efst_nightmare_2_c.png`：橘色環在頭上方，中心大約在腳底上方 200 像素。
- `after_chargingpierce_hit_1_c.png`／`after_efst_nightmare_1_c.png`：橘色環圍著身體，中心在胸口。

影響範圍：appearance_db 裡 474 列 EZ2 STR，全部是 `attachedEntity`。例如：

- 狀態特效 `efst_nightmare`（SS_SEKIENHOU 打中後魔物身上的黑煙）。
- 四轉技能的 `*_hit`、`*_cast` 列。
- SH_CHUL_HO_BATTERING、SKE_SKY_MOON、SS_RAIDENPOU、NW_WILD_SHOT 等清單上的效果。

大多數四轉技能實際播的是從 rustnarok 移植的 `ef_*` 列，那些是一般列，不受影響。

#### 6.5.3 其他檢查結果

- 目標效果用的是單位的即時位置：
  - `ro_client/src/net/online_skills.cpp` 的效果事件都帶單位 ID。
  - `render_effects.cpp` 在開始時取 `unit_body` 的座標。
  - `attachedEntity` 列每一幀都跟著單位更新。
  - 沒有用到施放當下的格子或施法者的位置。
- 3D、2D 列（`ThreeDEffect.js` 的 `posz`）是固定高度，roBrowserLegacy 也不依體型調整，本 client 沒有改。

### 6.6 施法者動作檢查（2026-12-07）

這一節原本記錄的問題（停格列被忽略、動作結束回 idle 而不是 READYFIGHT、動作被拉長到 holdDelay、切片沒套用、連續揮擊每下 240 ms 和位移技能 600 ms 的猜測）已經在 `feature/ro-client-motion` 修掉。依據、三個參考不一致的地方、詠唱結束後姿勢的比較，都整理在 [skill-motion.md](skill-motion.md)。

## 7. 測試與驗證

- 單元測試 `ro_client/tests/skill_sweep_test.cpp`（CTest `ro_skill_sweep_test`）：用欄位名稱讀清單、跳過壞列、首次出現的判定、State 分組順序、選職業、續跑檔（含 `cast_on`，舊檔視為全部做過）、`both` 拆成兩次施放、State 指令、TSV 跳脫。
- 單元測試 `ro_client/tests/str_layout_test.cpp`（CTest `ro_str_layout_test`）：STR 特效對準點的規則（§6.5.2）。
- 2026-12-07：CTest 44 個全部通過。
- 實機測試見 §4、§6.4。`--list-modules --check`、`--list-handlers --check` 都沒變（sweep 不是 module，也沒有新增封包 handler）。

## 7. 不要整批重測：用總帳挑技能

測過的技能不再重測。每一輪只測「沒測過」或「上次測完之後有修正」的技能：

1. 修好某個技能後，在 `docs/development/ro-client-features/skill-ledger-notes.tsv` 加一列：`skill_id`、`state`（`fixed`／`server`／`ok`／`open`）、`area`、`done_at`（修正時間）、`note`（做了什麼、出處）。
2. 列出要重測的技能，只對它們施放（同一個結果資料夾，`--redo-skills` 只會拿掉這些列重跑）：

```sh
ids=$(python tools/testing/skill_ledger.py --plan build/skill_list.tsv --results <repo>/assets/skill-test/full2   --notes docs/development/ro-client-features/skill-ledger-notes.tsv --retest)
python tools/testing/skill_sweep.py run ... --out <repo>/assets/skill-test/full2 --redo-skills "$ids"
```

3. 重新產生總帳：

```sh
python tools/testing/skill_ledger.py --plan build/skill_list.tsv --results <repo>/assets/skill-test/full2   --notes docs/development/ro-client-features/skill-ledger-notes.tsv   --tsv docs/development/ro-client-features/skill-ledger.tsv --markdown docs/development/ro-client-features/skill-ledger.md
```

只改了分類規則（`tools/testing/skill_sweep.py` 的 `classify`）時，不用施放，`skill_sweep.py report --out 資料夾` 會用原始紀錄重新分類。

### 7.1 多開：8 個帳號同時測

`tools/testing/skill_sweep_parallel.py` 同時開最多 8 個 client，每個帳號負責一組職業、站在不同地圖（各自中心周圍 21×21 格都可以走，範圍技能不會打到別人）。帳號 `skilltest2`～`skilltest9`（密碼 tester；`skilltest9` 是女性，負責女性限定職業），對隊友的技能由帶著 `skillally` 的第一個帳號測。每個帳號的結果先寫在 `OUT/runners/時間-帳號/`，全部結束後合併回 `OUT/raw.tsv`（同一技能以新的為準）、複製截圖、更新 `cast_times.tsv`，再重新產生報表。

```sh
ids=$(python tools/testing/skill_ledger.py --plan build/skill_list.tsv --results <repo>/assets/skill-test/full2   --notes docs/development/ro-client-features/skill-ledger-notes.tsv --retest)
python tools/testing/skill_sweep_parallel.py --out <repo>/assets/skill-test/full2 --skills "$ids" [--dry-run]
```

其他選項（2026-12-08 加）：

- `--accounts skilltest2,skilltest5`：只用這些帳號（其他帳號別人在用時）。第一個帳號帶隊友，隊友站在它的測試點西邊兩格。沒列女性帳號時，女性限定職業會跳過。
- `--client`、`--packet-lengths`：交給 `skill_sweep.py run`。在 worktree 裡跑時，`upstream/` 是空的，要指到 `<repo>/upstream/...`（`--rathena` 也一樣）。
- `--appearance 檔案`：client 用這份外觀表畫圖（例如 worktree 自己產生的 `build/appearance_db.json`）。
- 有給 `--skills` 時，每個帳號只施放分到的技能（`skill_sweep.py run --skills`、`ro_client --sweep-skills`）；同職業的 IsQuest 列放進計畫只是為了 `@questskill`，不會重測。

`cast_times.tsv` 記下每一列實際施放的時間；總帳拿它和註記的 `done_at` 比較，決定修正之後有沒有測過。

