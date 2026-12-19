# 353 技能瞄準與點擊的自動鎖定（/snap、/itemsnap）

2026-12-18 加入。使用者回報：放單體技能時游標很難點中角色或魔物，尤其是走動中的魔物；希望像原版一樣，滑鼠靠近就會鎖定。這次改了五件事。

## 1. 做了什麼

| 項目 | 做法 | 程式 |
| --- | --- | --- |
| 磁吸範圍 | 單體技能瞄準中（含生命體、傭兵的單體技能與命令），滑鼠下沒有任何單位框時，改選附近最近的有效單位：離單位框 40 px 以內，或站在滑鼠所指那格的 1 格內。滑鼠下有好幾個框時，照舊選最靠近鏡頭的那個 | `ro_client/src/world/target_snap.cpp` `choose` |
| 游標吸附與預覽 | 瞄準中，遊戲游標畫在會被打中的單位中心，那個單位腳下出現鎖定箭頭（原本是攻擊目標才有的 `lockon`），按下去之前就看得出會打誰 | `ro_client/src/render/render_overlays.cpp` `render_cursor`、`ro_client/src/app/client_stack.cpp` `lock_on_target` |
| 穩定的點擊框 | 點擊框改用單位站立動作第一格的大小，不再跟著走路、攻擊動作的每一格變大變小。最小 24×24 px 不變 | `ro_client/src/app/client_snap.cpp` `idle_frame`、`target_snap::IdleFrames` |
| `/snap`、`/itemsnap` | 聊天列輸入切換，預設都是開。訊息用 msgstringtable 271／272、276／277，存在偏好設定 `Controls.snap`、`Controls.itemsnap`。`/snap` 也讓一般左鍵點在魔物旁邊時直接攻擊它；`/itemsnap` 讓左鍵點在地上物品旁邊時撿起它 | `target_snap::command`、`ro_client/src/app/client_actions.cpp`、`ro_client/src/app/preferences.cpp` |
| 地面技能不吸附 | 火牆這類地面技能照舊用滑鼠下的格子，不會吸到單位上。一般走路不受影響：點在離單位夠遠的地方還是走路 | `ro_client/src/app/client_events.cpp` |

## 2. 哪些單位算有效

規則都在 `target_snap::choose`，點擊（`client_events.cpp`）和游標預覽（`render_overlays.cpp`）共用同一個函式，看到的就是點下去會打到的。

- 滑鼠下的單位：跟改之前一樣。瞄準時物品、NPC 不算；一般點擊時，不能攻擊的玩家不算（Shift 或 PvP／GvG 才能攻擊，`ro_client/src/world/pvp_target.hpp`）。
- 磁吸只在對應的開關打開時作用：
  - 攻擊類技能（`inf_attack`，以及生命體、傭兵的攻擊命令和捕捉寵物）：魔物，加上一般點擊就能攻擊的玩家；不會吸到自己。依據是 roBrowserLegacy `src/UI/Components/SkillTargetSelection/SkillTargetSelection.js` `intersectEntity`：ENEMY 技能跳過 `Session.Entity`，玩家要 Shift、`/noshift` 或地圖狀態允許才算。
  - 輔助類技能（有 `inf_support`、沒有 `inf_attack`）：只吸玩家，包含自己。同一段程式裡，`TYPE_PC` 對應 FRIEND。
  - 一般左鍵：`/snap` 吸魔物，`/itemsnap` 吸物品，不吸玩家和 NPC。
- 躲藏、隱身中的單位本來就不會進點擊框清單（`render_world.cpp` 的 `hidden_options`），所以也不會被吸到。
- 生命體、傭兵的技能從技能清單帶出 `inf`（`CompanionAim::inf`，`ro_client/src/windows/companion_windows.cpp`），用同樣的規則分攻擊或輔助。

## 3. 來源與推論

- `/snap`、`/itemsnap` 的行為照 roBrowserLegacy（GPL-3.0，只參考行為，沒有複製程式）：
  - `src/Controls/ProcessCommand.js` 的 `snap`、`itemsnap`：切換 `Preferences.Controls.snap`／`itemsnap`、存檔，訊息是 `DB.getMessage(271 + snap)`、`DB.getMessage(276 + itemsnap)`，取的是切換前的值，所以原本關著時顯示 271「開啟」。
  - `src/UI/CursorManager.js` `render`：開著時游標畫在魔物（`TYPE_MOB`、`NPC_ABR`、`NPC_BIONIC`）或物品邊框的中心。
  - `src/Preferences/Controls.js`：roBrowser 兩者預設都是關。這裡依使用者要求預設開。
- 訊息文字：twRO `data.grf` 的 `data/msgstringtable.csv` 第 271、272、276、277 列（2026-12-18 讀出）是「攻擊時自動鎖定游標功能開啟／關閉」「/itemsnap:撿拾道具時自動鎖定游標功能開啟／關閉」。表沒載入時用同樣的字當備援。
- roBrowser 只在滑鼠已經在單位圖上時才吸附，沒有外圍的磁吸範圍。40 px 和 1 格這兩個數字找不到原版客戶端的來源，是推論，寫在 `target_snap.hpp` 的 `magnet_px`、`magnet_cells`。
- 站立動作的框：站立是 ACT 動作 0（`ro_core/include/ro/paperdoll.hpp` `is_head_pose_action`），每個單位依外觀與面向各算一次，外觀或面向變了才重算，單位離開畫面就丟掉。

## 4. 驗證（2026-12-18）

### 單元測試

`ro_client/tests/target_snap_test.cpp`（`ro_target_snap_test`）：

- 重疊時選最靠近鏡頭的框；滑鼠在框內不算吸附。
- 框外 30 px 會吸、50 px 不會；兩個框時選近的；同距離選靠鏡頭的；離得很遠的空地不吸。
- 單位站在滑鼠格子 1 格內會吸，2 格不會。
- `/snap` 關掉時沒有磁吸，但直接點在框上照樣有效；一般點擊在魔物旁邊，`/snap` 開時攻擊、關時走路。
- 瞄準時物品、NPC 不算；`/itemsnap` 開時一般點擊吸物品，關掉就不吸；NPC 不吸。
- 攻擊技能不吸城鎮裡的玩家和自己，會吸 PvP 可攻擊的玩家；輔助技能只吸玩家（含自己），不吸魔物。
- `widen` 把小框撐到 24 px、大框不動；`IdleFrames` 在走路的各格之間回傳同一個站立框，面向或外觀變了才重算，沒畫到的單位會被清掉。
- `/snap`、`/itemsnap` 的訊息列號（271／272、276／277）和沒載入表時的備援字。

另外 `ro_preferences_test` 加了 `Controls.snap`、`Controls.itemsnap` 的預設值與讀寫，`ro_command_table_test` 檢查指令選單列出兩個指令。全部 106 個 ctest 通過（`ro_packet_lengths_vs_robrowser`、`ro_build_hd_pack_selftest` 照例在沒有 `upstream/` 的工作樹裡略過），`--list-modules`、`--list-handlers` 檢查通過。

### 實機

本機 ro_server（`ro_server/conf` 以外另用一份設定：port 8490–8492，資料庫 `ro_snap`，測完刪除），帳號 snapgm、角色 SnapGM，`@jobchange 2`、`@allskill` 後到 prt_fild08 叫出波利。腳本用 `--control` 送按鍵與滑鼠，截圖存在 `<work>\par\snap\shots\`（Gravity 美術素材，不進 Git）。

| 情境 | 結果 | 截圖 |
| --- | --- | --- |
| F1 冰箭術，滑鼠移到波利框外右邊 25 px | 游標畫在波利中心，波利頭上出現鎖定箭頭；點下去送出 `skill_use target 110045691`，伺服器回 `skill_hit` 10 下共 80 傷害 | `run3/A0_aim_beside_monster.png`、`run3/A0_aim_beside_monster_zoom.png`、`run3/A0_after_click.png` |
| 同上，但魔物在移滑鼠時走開，滑鼠離框約 60 px | 沒有吸附、沒有送技能 | `run2/A0_aim_beside_monster.png`、`run2/A0_aim_too_far_zoom.png` |
| F1 後點在離所有單位 260 px 以上的空地 | 游標留在滑鼠位置，沒有箭頭，3 秒內沒有 `skill_use` | `run4/B_aim_empty_spot.png` |
| `/snap` 關掉後，同樣點在魔物旁邊 | 聊天列顯示「攻擊時自動鎖定游標功能關閉」，沒有送技能；再打 `/snap` 顯示「…開啟」 | `run4/E_snap_off_beside_monster.png` |
| F2 火牆點在波利旁邊 | 送出的是格子 `(188, 376)`（波利在 `(187, 375)`），沒有吸到單位，伺服器回成功 | `run3/D_firewall_beside_monster.png` |
| 波利走動 12 秒，每 0.15 秒讀一次點擊框 | 框的寬高只隨離鏡頭遠近慢慢變（每走一格約 0.1～0.2 px），不再跟著動作格跳動 | `run3/report.json` 的 `box_stability` |

## 5. 沒做的

- 設定視窗（Alt+O）沒有加 `/snap`、`/itemsnap` 的開關，只能用聊天指令切換。
- 磁吸距離固定 40 px 和 1 格，沒有做成設定。
- 陷阱（`TYPE_TRAP`）、寵物捕捉時只吸可捕捉魔物這類細分，沒有另外處理。
