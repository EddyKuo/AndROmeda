# 生命體、傭兵與寵物（技能清單、指令、捕捉、自動餵食、進化）

分支 `feature/ro-client-companions`。這一輪接著上一輪的寵物、生命體、傭兵視窗（`docs/archive/ro-client-features/ui-windows.md`）往下做，補了三塊：

1. 生命體和傭兵的技能清單：可以升級技能、使用技能（選目標或點地面）。
2. 生命體和傭兵的指令：攻擊、移動、跟隨、待命。
3. 寵物：捕捉、自動餵食、進化。

視窗外觀沿用 `ro_client/src/ui/ui_panel.hpp` 的樣式，是本專案自己的設計，沒有照搬官方介面圖。郵件、精煉、登入與選角、設定存檔、效果都沒有動到。

## 1. 做了什麼

### 新檔案

- `ro_client/src/windows/companion_data.hpp/.cpp`：`CompanionData`，負責下面這些事：
  - 解析封包：技能清單、技能更新、捕捉、設定（自動餵食）、進化結果。
  - 組要送出的封包（升級技能、使用技能、攻擊、移動、回到主人身邊、捕捉、設定、進化），先放進 outbox，由 `Online::update()` 送出。
  - 跑 client 端的同伴 AI：跟隨模式、追著攻擊目標打、技能射程不夠時先走過去再放。
  - `PetDb` 讀 `pet_db.tsv`，內容是寵物蛋與寵物的對照、進化配方、可以自動餵食的寵物。
- `ro_client/src/windows/companion_windows.hpp/.cpp`：
  - `CompanionSkillWindow`：生命體技能視窗和傭兵技能視窗，含指令按鈕。
  - `CaptureWindow`：捕捉寵物。
  - `PetEvolutionWindow`：寵物進化。
  - `CompanionAim`：等玩家點目標的狀態。
- `tools/datagen/build_pet_db.py`：產生 `pet_db.tsv`（見 §4）。

### 改到的既有檔案

- `ro_client/src/ui/game_windows.hpp/.cpp`：
  - 加了四個視窗（`homskill`、`merskill`、`capture`、`evolve`）。
  - 加了 `aiming()`、`aim_unit()`、`aim_cell()`、`cancel_aim()`。
  - 加了 Alt+T／Ctrl+T、`/homskill`、`/merskill`。
  - `--ui-test` 多了 `target`、`alt`、`altright` 三種步驟。
- `ro_client/src/pet_window.*`：寵物視窗多一列，放「自動餵食：開／關」和「進化」兩顆按鈕。
- `ro_client/src/homun_window.*`：生命體視窗和傭兵視窗各多一顆「技能與指令」按鈕。
- `ro_client/src/ui/window_context.hpp`：多一個 `CompanionData* companions` 欄位。
- `ro_client/src/app/main.cpp`，只加接點：
  - `Online` 加 `CompanionData companions` 成員。
  - 收到的封包先給 `WindowData`，它不處理的再交給 `companions.handle()`。
  - `update()` 送出 outbox、把提示加進聊天框。
  - 載入封包長度表後呼叫 `CompanionData::add_lengths()`。
  - `window_context()` 填入 `companions`、技能名稱查詢，並載入 `pet_db.tsv`。
  - 每格呼叫一次 `companions.update()`，把主人位置和同伴位置傳進去。
  - 滑鼠：左鍵把點到的單位或格子交給 `aim_unit`／`aim_cell`；右鍵取消選目標；Alt+左鍵指揮傭兵，Alt+右鍵指揮生命體。
  - 選目標時，滑鼠旁會顯示提示。
  - `--ui-test` 的 `target` 步驟。
- `ro_client/CMakeLists.txt`：加一行 `target_sources`。
- `tools/src/lub_dump.cpp`：新增 `--record NAME` 選項（見 §4）。

## 2. 功能與對照的 roBrowserLegacy

### 2.1 生命體、傭兵技能清單（SkillListMH）

| 項目 | 做法 | 對照 |
| :-- | :-- | :-- |
| 開法 | 生命體視窗或傭兵視窗的「技能與指令」按鈕，或 `/homskill`、`/merskill` | `upstream/roBrowserLegacy/src/UI/Components/HomunInformations/HomunInformations.js`：`.skill` 按鈕呼叫 `SkillListMH.homunculus.toggle()`。roBrowser 沒有替這個視窗設快捷鍵 |
| 清單 | 每列顯示技能名稱、等級、SP，以及「+」或「使用」按鈕；被動技能標「被動」 | `upstream/roBrowserLegacy/src/UI/Components/SkillListMH/SkillListMH.js`：共用 `SkillList` 的 list-only 模式 |
| 技能名稱 | 先用 client 技能表（`appearance_db.json`）的名稱，沒有的話用封包裡的 rathena 名稱 | 同上 |
| 「+」 | 生命體技能點數大於 0，而且伺服器標記 `upgradable`，才顯示。按下去送 `CZ_UPGRADE_SKLVL`（`0x0112`） | `upstream/roBrowserLegacy/src/Engine/MapEngine/Skill.js`：`SkillListMH.homunculus.onIncreaseSkill`；`upstream/rathena/src/map/pc.cpp` `pc_skillup` 遇到生命體技能（`SKILL_CHK_HOMUN`）就轉給 `hom_skillup` |
| 傭兵技能 | rathena 送的 `upgradable` 固定是 0，所以傭兵技能沒有「+」 | `upstream/rathena/src/map/clif.cpp` `clif_mercenary_skillblock`（`// Skillable for Mercenary?` 那行寫死 0） |
| 使用 | 自身技能直接放。其他技能進入選目標模式：點單位，或點地面（地面技能）。送 `CZ_USE_SKILL`／`CZ_USE_SKILL_TOGROUND`，封包跟玩家技能一樣，伺服器依技能 ID 判斷是誰放的 | `Skill.js` `onUseSkill`、`SkillTargetSelection.onUseSkillToPos`；`upstream/rathena/src/map/clif.cpp` `clif_parse_UseSkillToId_homun`、`clif_parse_UseSkillToPos_homun`、`..._mercenary` |
| 射程不夠 | 先送 `CZ_REQUEST_MOVENPC` 讓同伴走過去。等它進入射程，或停下來超過 300 ms，再送原本的技能封包；5 秒內沒送出就放棄 | `Skill.js` `onUseSkill`：先存進 `Session.moveAction`，再送 `REQUEST_MOVENPC`；`upstream/roBrowserLegacy/src/Engine/MapEngine.js` `onWalkEnd` 送出存著的封包。rathena 的 `unit_skilluse_id2` 只有玩家走路時會保留技能（`src/map/unit.cpp`），同伴射程不夠就直接丟掉，所以 client 要自己先走。300 ms 和 5 秒是本專案自己定的 |
| 生命體與傭兵的技能 ID 範圍 | 8000～8061、8200～8242 | `upstream/roBrowserLegacy/src/DB/Skills/SkillConst.js` `HOMUN_BEGIN`～`MERCENARY_LAST` |

### 2.2 生命體、傭兵指令

roBrowser 把同伴的指令交給 Lua AI 處理（`upstream/roBrowserLegacy/src/Core/AIDriver.js`）。AI 再透過 `MoveToOwner`、`Move`、`Attack` 這三個函式送 `CZ_REQUEST_MOVETOOWNER`、`CZ_REQUEST_MOVENPC`、`CZ_REQUEST_ACTNPC`。AI 腳本放在官方 client 的 `AI/` 資料夾，twRO 的 GRF 裡找不到（用 `ro_grf_tool list` 搜過 `data.grf`、`data0.grf`），這個 client 也不跑 Lua AI。所以下面的行為由 `CompanionData::update()` 在 C++ 裡做，規則參考 openkore 的同伴 AI。

| 指令 | 操作 | 行為 | 出處 |
| :-- | :-- | :-- | :-- |
| 攻擊 | 技能視窗按「攻擊」再點魔物；或 Alt+右鍵點魔物（生命體）、Alt+左鍵點魔物（傭兵） | 目標還看得到時，每 500 ms 檢查一次：超出攻擊距離（`ZC_PROPERTY_HOMUN` 的 ATKRange、`ZC_MER_INIT` 的 range）就送 `CZ_REQUEST_MOVENPC` 走向目標，在距離內就送 `CZ_REQUEST_ACTNPC`（action 0） | `upstream/roBrowserLegacy/src/Controls/MapControl.js`：Alt+右鍵給生命體 AI 發 `3,<GID>`，Alt+左鍵給傭兵；`Homun.js` `reqAttack` 的 action 填 0。rathena `unit_attack`／`unit_attack_timer_sub`（`src/map/unit.cpp`）收到 action 0 只打一下，而且要在距離內才打，所以要 client 一直重送；openkore `src/AI/SlaveAttack.pm` 也是先走近再 `sendAttack`。500 ms 是推論 |
| 移動 | 技能視窗按「移動」再點地面；或 Alt+右鍵／Alt+左鍵點地面 | 送 `CZ_REQUEST_MOVENPC` | `MapControl.js`：沒點到單位時發 `1,<x>,<y>`；`Homun.js` `reqMoveTo` |
| 跟隨 | 技能視窗按「跟隨」；Alt+T（生命體）、Ctrl+T（傭兵）在跟隨與待命之間切換 | 預設就是跟隨。同伴離主人超過 3 格時送 `CZ_REQUEST_MOVETOOWNER`，最多一秒一次。正在攻擊、或正在等技能射程時，不會被拉回來 | openkore `control/config.txt` `homunculus_followDistanceMin 3`、`src/AI/Slave.pm` `processIdleWalk`（`sendSlaveStandBy` 就是 `0x0234`）、`control/timeouts.txt` `ai_homunculus_standby 2`；快捷鍵見 `upstream/roBrowserLegacy/src/Preferences/ShortCutControls.js` `HomunState`（Alt+T）、`MercState`（Ctrl+T） |
| 待命 | 技能視窗按「待命」，或用上面的快捷鍵切換 | 不主動跟隨，留在原地；攻擊和移動指令照樣有效 | roBrowser 的 Alt+T 切換的是 `HOM_AGGRESSIVE`（`HomunInformations.js` `toggleAggressive`），要搭配 AI 腳本才有作用。這裡改成「跟隨／待命」，是本專案的選擇 |
| 生命體自動餵食 | 生命體技能視窗的「自動餵食」 | 送 `CZ_CONFIG` type 3 | `HomunInformations.js` `homunToggleAutoFeed`（PACKETVER 20170920 以上才送） |

生命體和傭兵在畫面上的走路、攻擊、受傷、技能特效，原本的單位處理就有做（`ZC_NOTIFY_MOVE`、`ZC_NOTIFY_ACT`、`ZC_USE_SKILL` 等都不分單位種類），這次沒有改。實測確認動作有正確顯示（§6）。

### 2.3 寵物

| 項目 | 做法 | 對照 |
| :-- | :-- | :-- |
| 捕捉 | 使用捕捉道具（例如青澀蘋果 619），伺服器回 `ZC_START_CAPTURE`（`0x019e`），這時跳出「捕捉寵物」視窗，游標進入選目標模式。點魔物後按「嘗試捕捉」，送 `CZ_TRYCAPTURE_MONSTER`（`0x019f`），收到 `ZC_TRYCAPTURE_MONSTER`（`0x01a0`）後顯示成功或失敗 | `upstream/roBrowserLegacy/src/Engine/MapEngine/Pet.js` `onStartCapture`、`onCaptureResult`；roBrowser 用 `SlotMachine` 拉霸動畫，按下 `onTry` 才送封包，這裡改成一顆按鈕 |
| 取消捕捉 | Esc、右鍵或「取消」：送 `CZ_TRYCAPTURE_MONSTER`，目標填 0 | roBrowser 取消時什麼都不送，伺服器那邊的捕捉就一直掛著。`upstream/rathena/src/map/pet.cpp` `pet_catch_process_end` 收到不是魔物的 ID 時，會回失敗並清掉這次捕捉，所以送 0 可以收尾。這是本專案的選擇 |
| 捕捉距離 | 伺服器限制 5 格內 | `upstream/rathena/conf/battle/pet.conf` `pet_distance_check: 5` |
| 自動餵食 | 寵物視窗的「自動餵食：開／關」，送 `CZ_CONFIG`（`0x02d8`）type 2；伺服器回 `ZC_CONFIG`（`0x02d9`）後更新按鈕，聊天框也印一行 | `upstream/roBrowserLegacy/src/UI/Components/PetInformations/PetInformations.js`（`.pet_auto_feed` 呼叫 `onConfigUpdate(2, …)`）、`upstream/roBrowserLegacy/src/Engine/MapEngine.js` `onConfig`（type 2：msg 2579／2580；type 3：msg 3282／3283）、`onConfigNotify`（`ZC_CONFIG_NOTIFY4` `0x0adc`） |
| 自動餵食的限制 | 只有寵物資料裡 `AutoFeed: true` 的寵物，伺服器才會接受（例如波利之王），波利不行。按鈕照 roBrowser 一律顯示 | `upstream/rathena/src/map/clif.cpp` `clif_parse_configuration`（`allow_autofeed`）、`upstream/rathena/db/re/pet_db.yml` |
| 進化 | `pet_db.tsv` 裡有這隻寵物的進化配方時，「進化」按鈕才能按。親密度不到 1000 只提示「親密度要『忠誠』才能進化」，不開視窗。進化視窗列出現在的寵物蛋、進化後的寵物蛋、親密度、材料（背包數量／需要數量）；材料都夠才能按「進化」，送 `CZ_PET_EVOLUTION`（`0x09fb`，長度 8，蛋的物品 ID 用 4 bytes） | `PetInformations.js` `reqEvolution`（msg 2576）、`upstream/roBrowserLegacy/src/UI/Components/PetEvolution/PetEvolution.js`（`hasEnoughMaterials`、`onRequestEvolve`）、`upstream/roBrowserLegacy/src/Network/PacketStructure.js` `CZ.PET_EVOLUTION`（PACKETVER 20181121 起改成 4 bytes） |
| 進化結果 | `ZC_PET_EVOLUTION_RESULT`（`0x09fc`）：0 未知錯誤、1 沒有寵物、2 不是可以進化的蛋、3／4 材料不足、5 親密度不夠、6 成功。結果印在聊天框 | `PetEvolution.js` `onPetEvolveResult`（msg 2571～2576）；`upstream/rathena/src/map/clif.hpp` `e_pet_evolution_result` |

### 文字

twRO 的 `msgstringtable` 有不少行讀出來是亂碼（見 `ui-windows.md` §2「文字」），所以這次的提示一樣用本專案自己寫的中文，程式註解標出原本的 msg 編號。

## 3. 封包（PACKETVER 20260219 Main）

client→server 的長度以 `upstream/rathena/src/map/clif_packetdb.hpp` 為準，server→client 的欄位對照 `upstream/rathena/src/map/clif.cpp`、`upstream/rathena/src/map/packets.hpp`。這些長度另外寫進 `CompanionData::add_lengths()`。

| 封包 | 方向 | 長度 | 欄位 |
| :-- | :-- | :-- | :-- |
| `0x0235` ZC_HOSKILLINFO_LIST | 收 | 可變 | 每筆 37 bytes：id.W inf.W unknown.W level.W sp.W range.W name.24B upgradable.B（`packets.hpp` `PACKET_ZC_HOSKILLINFO_LIST_sub`） |
| `0x0239` ZC_HOSKILLINFO_UPDATE | 收 | 11 | skill_id.W level.W sp.W range.W upgradable.B（`clif_homskillup`） |
| `0x029d` ZC_MER_SKILLINFO_LIST | 收 | 可變 | 每筆 37 bytes：id.W inf.L level.W sp.W range.W name.24B upgradable.B（`clif_mercenary_skillblock`） |
| `0x029e` ZC_MER_SKILLINFO_UPDATE | 收 | 11 | 欄位同 `0x0239`（`upstream/roBrowserLegacy/src/Network/PacketStructure.js`）；rathena 沒有送這個封包 |
| `0x0112` CZ_UPGRADE_SKLVL | 送 | 4 | skill_id.W（沿用 `ro::protocol::encode_upgrade_skill`） |
| `0x0438`／`0x0366` 使用技能（對單位／對地面） | 送 | 10 | 沿用 `ro::protocol::encode_use_skill`／`encode_use_skill_ground` |
| `0x0232` CZ_REQUEST_MOVENPC | 送 | 9 | GID.L dest.3B（座標打包方式同 `CZ_REQUEST_MOVE`；`clif_parse_HomMoveTo` 用 `RBUFPOS` 解） |
| `0x0233` CZ_REQUEST_ACTNPC | 送 | 11 | GID.L targetGID.L action.B（`clif_parse_HomAttack`） |
| `0x0234` CZ_REQUEST_MOVETOOWNER | 送 | 6 | GID.L（`clif_parse_HomMoveToMaster`） |
| `0x019e` ZC_START_CAPTURE | 收 | 2 | （`clif_catch_process`） |
| `0x019f` CZ_TRYCAPTURE_MONSTER | 送 | 6 | targetAID.L（`clif_parse_CatchPet`） |
| `0x01a0` ZC_TRYCAPTURE_MONSTER | 收 | 3 | result.B（`clif_pet_roulette`） |
| `0x02d8` CZ_CONFIG | 送 | 10 | type.L value.L（`clif_parse_configuration`；type 見 `clif.hpp` `e_config_type`） |
| `0x02d9` ZC_CONFIG | 收 | 10 | type.L value.L（`clif_configuration`）。type 0、1、5 不在這裡處理，交回 `handle()` 回 false |
| `0x0adc` ZC_CONFIG_NOTIFY4 | 收 | 6 | show_eq.B call.B pet_autofeed.B homun_autofeed.B（`PacketStructure.js` `CONFIG_NOTIFY4`）；這次測試期間 rathena 沒送過，登入時改送四次 `0x02d9`（`pet_autofeed_always: yes`） |
| `0x09fb` CZ_PET_EVOLUTION | 送 | 可變（8） | len.W egg.L（`clif_parse_pet_evolution`） |
| `0x09fc` ZC_PET_EVOLUTION_RESULT | 收 | 6 | result.L（`clif_pet_evolution_result`） |

這次送出的封包號碼（`0x0112`、`0x019f`、`0x0233`、`0x0234`、`0x02d8`、`0x09fb`）都直接寫在 `upstream/rathena/src/map/clif_packetdb.hpp` 的 `parseable_packet`，`0x0232` 用的是 `HEADER_CZ_REQUEST_MOVENPC`。實測時伺服器對這些封包都有回應（§6），沒有被 packetdb shuffle 換掉號碼。

## 4. `pet_db.tsv` 與 `ro_lub_dump --record`

roBrowser 的寵物資料來自兩個 client 檔案（`upstream/roBrowserLegacy/src/DB/Pets/PetDatabase.js`）：

- `data/luafiles514/lua files/datainfo/petinfo.lub`：`PetEggItemID_PetJobID`（寵物蛋 → 寵物魔物 ID）。要先載入 `npcidentity.lub`、`jobidentity.lub`，`jobtbl` 才有定義。
- `System/PetEvolutionCln.lub`：沒有全域表格，資料寫在 `main()` 裡，呼叫 client 提供的 `InsertEvolutionRecipeLGU(基礎蛋, 目標蛋, 材料, 數量)` 和 `InsertPetAutoFeeding(蛋)`。

原本的 `ro_lub_dump` 只會輸出全域表格，讀不出第二個檔案的內容，所以加了 `--record NAME`：定義一個全域函式 `NAME`，把每次呼叫的參數記下來（回傳 1，和 `PetDatabase.js` 一樣），載入完呼叫 `main()`，最後把紀錄輸出在 JSON 的 `NAME` 欄位。

`tools/datagen/build_pet_db.py` 把兩邊的結果寫成 `pet_db.tsv`，一行一筆：

```
egg       <TAB> 蛋物品ID <TAB> 寵物魔物ID
evolution <TAB> 基礎蛋 <TAB> 目標蛋 <TAB> 材料物品ID <TAB> 數量
autofeed  <TAB> 蛋物品ID
```

twRO 這次產生 411 行：158 隻寵物、194 筆進化材料、59 隻可以自動餵食的寵物。例如波利蛋 9001 → 波利之王蛋 9069，需要天地樹葉子 610 ×10、青澀蘋果 619 ×3，和 `upstream/rathena/db/re/pet_db.yml` 裡 `PORING` 的 `Evolution` 一致。

```sh
PYTHONIOENCODING=utf-8 python tools/datagen/build_pet_db.py \
  --lub-tool <repo>/build/tools/Release/ro_lub_dump.exe \
  --grf assets/twro/data.grf --evolution assets/twro/System/PetEvolutionCln.lub > build/pet_db.tsv
rm -rf tools/__pycache__
```

`--lub-tool` 要給絕對路徑（理由同 `build_quest_db.py`）。`pet_db.tsv` 放在 `appearance_db.json` 旁邊，ro_client 會自己找；找不到時「進化」按鈕不能按，其他功能照常。

## 5. 新選項與測試步驟

沒有新增命令列選項。`--ui-test` 多了這些：

- 視窗名稱：`homskill`、`merskill`、`capture`、`evolve`。動作編號見 `companion_windows.hpp`：`CompanionSkillWindow::Action` 是 plus 1、use 2、follow 3、standby 4、attack 5、move 6、autofeed 7；`CaptureWindow` 是 try 1、cancel 2、done 3；`PetEvolutionWindow` 是 evolve 1、cancel 2、next 3。寵物視窗新增 autofeed 9、evolve 10；生命體和傭兵視窗的 skills 分別是 7 和 4。
- `target monster`：點離主角最近的魔物（單位種類 5）。
- `target cell DX DY`：點主角所在格子加 (DX, DY) 的那一格。
- `alt monster|cell …`：同上，但當成按著 Alt 的左鍵，用來指揮傭兵。
- `altright monster|cell …`：Alt+右鍵，用來指揮生命體。

模擬點擊不帶按鍵狀態，所以 `alt` 步驟改用 main.cpp 的 `test_alt_click` 旗標，讓下一次點擊當成按著 Alt。

例：

```sh
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user 帳號 --password 密碼 --mute --no-bgm --trace \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --ui-test "wait 7000;say @makehomun 6001;say @homlevel 9;wait 2000;open homskill;click homskill 1 8001;\
wait 800;say @monster poring 1;wait 1500;click homskill 5;target monster;wait 3000;shot h.bmp;quit"
```

## 6. 實測結果（2026-12-05，rathena 測試伺服器，角色 Tester2，prt_fild01 204,208～211,208；移動指令在 prontera 158,191）

GM 指令要帳號 `group_id` 夠高，測試期間暫時設成 99。截圖放在工作暫存資料夾，沒有進 repo。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 生命體技能清單 | `@makehomun 6001`、`@homlevel 9`、開生命體視窗、按「技能與指令」 | 收到 `0x0235`（41 bytes，1 筆：治癒之手）。視窗顯示技能點數 3，治癒之手 Lv 0，「+」可以按 |
| 升級生命體技能 | 按治癒之手的「+」 | 送 `0x0112`，收到 `0x0239` 和新的 `0x0235`、`0x0ba4`。治癒之手變成 Lv 1、SP 13，技能點數變 2 |
| 使用生命體技能 | `@item 545 5`（紅色纖細藥水，治癒之手的消耗品），按「使用」 | rathena 的 `HLIF_HEAL` 是 `TargetType: Self`（`db/re/skill_db.yml`），所以直接送 `0x0438`，收到 `0x09cb`，播出治癒音效 |
| 生命體攻擊（視窗） | `@monster poring 1`，按「攻擊」再 `target monster` | 每 500 ms 送 `0x0233`，收到 `0x08c8`，波利死亡（`0x0080`）。截圖看得到 Lif 的攻擊動作 |
| 生命體攻擊（Alt+右鍵） | `@monster fabre 1`、`altright monster` | 同上，綠棉蟲的 HP 條下降後死亡，掉落物出現在地上 |
| 修正前的問題 | 第一版只送一次 `0x0233` | 伺服器只回 `0x0088`（fixpos），沒有攻擊，原因見 §2.2 的 `unit_attack`。改成 client 端追擊後正常 |
| 移動 | prontera 158,191：`@makehomun 6001`、按「待命」，`altright cell 5 0`，再按「移動」、`target cell -4 3` | 兩次都送 `0x0232`（9 bytes），Lif 依序走到主角右邊 5 格、左上方 |
| 待命 | 按「待命」，主角往右走 7 格 | 沒有送 `0x0234`，Lif 留在原地 |
| 跟隨 | 按「跟隨」 | 送 `0x0234`，Lif 走回主角旁邊 |
| 傭兵技能清單 | `@item 12153`，使用弓箭手傭兵卷軸 | 收到 `0x029b`、`0x029d`（78 bytes，2 筆：狂暴狀態 Lv1、二連矢 Lv2），兩個都沒有「+」 |
| 使用傭兵技能 | 二連矢「使用」再 `target monster` | 送 `0x0438`，收到 `0x01de`（技能傷害），波利死亡 |
| 傭兵攻擊（Alt+左鍵） | `alt monster` | 連續送 `0x0233`、收到 `0x08c8`，目標死亡 |
| 捕捉成功 | `@item 619 3`、`@monster poring 1`、使用青澀蘋果、`target monster`、按「嘗試捕捉」 | 收到 `0x019e` 後跳出捕捉視窗，滑鼠旁顯示提示；送 `0x019f`，收到 `0x01a0` 成功，背包多一顆波利蛋 9001，聊天框「捕捉成功！」 |
| 捕捉失敗 | 同上，第二次 | 收到 `0x01a0` 失敗，視窗顯示「捕捉失敗」 |
| 取消捕捉 | 使用青澀蘋果後按「取消」 | 送 `0x019f`（目標 0），伺服器回 `0x01a0` 失敗，捕捉結束 |
| 進化（親密度不足） | `@hatch` 孵化波利，按「進化」 | 沒有開視窗，聊天框「親密度要『忠誠』才能進化」 |
| 進化 | `@petfriendly 1000`、`@item 610 10`、`@item 619 3`，按「進化」 | 視窗顯示波利寵物蛋 → 波利之王寵物蛋、親密度 1000 / 1000、天地樹葉子 10 / 10、青澀蘋果 3 / 3。按「進化」送 `0x09fb`（8 bytes），收到 `0x01a2`、`0x09fc`（6），聊天框「寵物進化成功！」，寵物變成 Mastering |
| 自動餵食 | 進化成波利之王後按「自動餵食」兩次 | 每次送 `0x02d8`、收到 `0x02d9`；按鈕在「開」和「關」之間切換，聊天框各印一行 |
| 登入時的設定 | 登入 | 收到四次 `0x02d9`，聊天框印出寵物、生命體的自動餵食狀態（roBrowser `onConfig` 也會每次都印） |
| 建置與單元測試 | `cmake --build`、`ctest` | 建置成功；`ctest` 14 項全部通過 |

### 測試前後的資料

- 測試前：用 mariadb-dump 備份 `char` 列（char_id 150001）和 `login` 列（account 2000001）。`inventory`、`skill`、`pet`、`homunculus`、`skill_homunculus`、`mercenary`、`mercenary_owner`、`char_reg_num`、`hotkey`、`sc_data`、`cart_inventory` 原本都是 0 筆。
- 測試後（測了兩輪，每輪結束都還原一次）：
  - 刪掉多出來的列：生命體（homun_id 2、3）和 `skill_homunculus`、傭兵、`mercenary_owner`、寵物（pet_id 2）、背包、`sc_data`。
  - 刪掉測試期間新增的成就（220023、220024、220025、230101、230201、240002）。原本就有的 220003、240000、240001 留著。
  - 用備份還原 `char` 列，重新 dump 比對結果相同。
  - `group_id` 改回 0。
  - 角色最後在 prontera 158,191。
- `atcommandlog`、`picklog`、`charlog` 這類紀錄表沒有清。

## 7. 沒做的

| 項目 | 原因 |
| :-- | :-- |
| 生命體、傭兵的 Lua AI（`AI/AI.lua`、`USER_AI`） | twRO 的 GRF 裡沒有 AI 腳本，ro_client 也沒有內建 Lua 執行環境。目前的跟隨、追擊規則寫在 C++，不會自己找怪打（roBrowser 的「Assist」模式要靠 AI 腳本） |
| 生命體地面技能 | 程式有做（`use_skill_ground`）。已實測（見 live-verify.md §7），用 Dieter 的熔岩滑動、火山灰 |
| 捕捉的拉霸動畫（SlotMachine） | 改成一顆「嘗試捕捉」按鈕，沒有動畫 |
| 寵物進化的插圖 | roBrowser 的進化視窗會顯示 `PetIllust` 圖，這裡只列文字 |
| 生命體技能拖到快捷列 | 沒做 |
| 技能說明視窗 | 沒做 |
| `ui-windows.md` §1、§7 的狀態 | 那份是上一輪的文件，表格裡 SkillListMH、PetEvolution、SlotMachine 仍寫「未做」；合併時再一起更新 |

## 8. 查過的資料

- roBrowserLegacy：
  - `src/UI/Components/SkillListMH/SkillListMH.js`、`HomunInformations/HomunInformations.js`、`PetInformations/PetInformations.js`、`PetEvolution/PetEvolution.js`
  - `src/Engine/MapEngine/Homun.js`、`Mercenary.js`、`Pet.js`、`Skill.js`，以及 `src/Engine/MapEngine.js`（`onConfig`、`onConfigNotify`、`onConfigUpdate`、`onWalkEnd`）
  - `src/Controls/MapControl.js`、`src/Controls/EntityControl.js`、`src/Core/AIDriver.js`、`src/Preferences/ShortCutControls.js`
  - `src/DB/Pets/PetDatabase.js`、`src/DB/Skills/SkillConst.js`、`src/Network/PacketStructure.js`、`src/Network/Packets/packets2025_len_main.js`
- rathena：
  - `src/map/clif.cpp`（`clif_homskillinfoblock`、`clif_homskillup`、`clif_mercenary_skillblock`、`clif_parse_HomMoveTo`、`clif_parse_HomAttack`、`clif_parse_HomMoveToMaster`、`clif_parse_UseSkillToId_homun`、`clif_catch_process`、`clif_pet_roulette`、`clif_parse_CatchPet`、`clif_parse_configuration`、`clif_configuration`、`clif_pet_autofeed_status`、`clif_parse_pet_evolution`、`clif_pet_evolution_result`）
  - `src/map/clif.hpp`、`src/map/clif_packetdb.hpp`、`src/map/packets.hpp`、`src/map/unit.cpp`（`unit_attack`）、`src/map/pet.cpp`（`pet_catch_process_end`、`pet_evolution`）、`src/map/pc.cpp`（`pc_skillup`）
  - `db/re/pet_db.yml`、`db/re/skill_db.yml`、`db/re/achievement_db.yml`、`conf/battle/feature.conf`、`conf/battle/pet.conf`
- openkore：`src/AI/Slave.pm`、`src/AI/SlaveAttack.pm`、`src/Network/Send.pm`（`sendSlaveAttack`、`sendSlaveStandBy`）、`control/config.txt`、`control/timeouts.txt`
- twRO client：`System/PetEvolutionCln.lub`；`data.grf` 裡的 `data/luafiles514/lua files/datainfo/petinfo.lub`、`npcidentity.lub`、`jobidentity.lub`

這次沒有用到網路資料。
