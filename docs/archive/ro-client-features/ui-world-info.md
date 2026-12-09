# 世界地圖、導航、成就、銀行與其他資訊視窗

分支 `feature/ro-client-ui-world-info`。這次照 roBrowserLegacy `src/UI/Components/` 補上 `docs/archive/ro-client-features/ui-windows.md` §1 列為「未做」的一批視窗，封包以 rathena、PACKETVER 20260219 Main 為準。視窗外觀用本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖；世界地圖底圖是讀 client 自己 GRF 裡的圖檔。

## 1. 做了什麼

| roBrowserLegacy 元件 | 狀態 | 開啟方式 | 說明 |
| :-- | :-- | :-- | :-- |
| WorldMap | 完成 | `Alt+0`、`/worldmap` | 4 張世界地圖分頁（米德加爾特、東方王國、南方地區、異世界），地圖格子依 episode 篩選。目前所在的地圖標金色，導航路線經過的地圖標綠色、目的地標紅色。滑鼠移到格子上顯示地圖名稱和地圖 ID；「魔物：開」時再列出該地圖的魔物（等級、名稱、數量，最多 8 筆）。點格子就導航到那張地圖 |
| Navigation | 完成 | `/navi`、`/navigation` | 搜尋地圖、NPC、魔物名稱（不分大小寫、部分符合），可依種類篩選。點結果開始導航。「傳送服務」開關決定路線能不能用卡普拉等服務 NPC。下方列出每一段路線與目前走到第幾段，小地圖上用綠點畫出這一段要走的路，紅點標出這段的目標（傳點、NPC 或終點） |
| `/navi 地圖 x y` | 完成 | 聊天框 | 照 `ProcessCommand.js` 的 `navi` 指令。`/navi stop`（或 `off`）停止導航 |
| NPC `navigateto` | 完成 | 伺服器送 `ZC_NAVIGATION_ACTIVE`（`0x08e2`） | 依封包的地圖、座標開始導航；`hideWindow` 為 1 時不打開導航視窗，只畫小地圖 |
| NPC 對話裡的 `<NAVI>` 連結 | 完成 | NPC 對話 | 對話文字裡的 `<NAVI>[名稱]<INFO>地圖,x,y,...</INFO></NAVI>` 改顯示成名稱，連結收進導航視窗的「NPC 提到的地點」（最多 4 筆），點了就導航。`<ITEM>`／`<ITEMLINK>` 標籤也一併換成物品名稱 |
| QuestHelper | 完成 | `/questhelp` | 顯示任務視窗目前選中任務的標題、摘要、說明、狩獵目標。說明裡的 `<NAVI>` 連結變成「導航：…」按鈕，點了就導航 |
| Achievement | 完成 | `Alt+K`、`/achievement` | 上方顯示成就等級、總點數、到下一級的進度條。左邊是 7 個大類和各自的小類。「總覽」列出全部與各大類的完成數，以及最近完成的 2 筆。分類清單可切「已完成優先」「未完成優先」，選中的成就顯示說明、目標進度、獎勵，完成且還沒領時可以按「領取獎勵」（`CZ_REQ_ACH_REWARD`）。新完成成就時畫面上方出現橫幅 5 秒，聊天框也會提示 |
| Bank | 完成 | `Ctrl+B`、`/bank` | 顯示銀行存款、身上 Zeny，輸入金額後存款或提款。送出前先檢查金額與餘額（照 `Bank.js`），伺服器回的錯誤也會顯示。關視窗送 `CZ_REQ_CLOSE_BANKING` |
| CheckAttendance | 完成，伺服器沒有活動期間 | `/attendance` | 送 `CZ_OPEN_UI 5`，伺服器回 `ZC_UI_OPEN 7` 時打開。顯示 `CheckAttendance.lub` 的活動期間與 20 天獎勵，已簽到的天數標「已簽到」，今天那格有「領取」按鈕（`CZ_REQ_CHECK_ATTENDANCE`）。目前伺服器回「不是活動期間」，見 §7 |
| Clan | 完成 | `Ctrl+G`、`/clan` | 氏族名稱、族長、領地、線上／總人數、同盟與敵對氏族（`ZC_CLANINFO`、`ZC_NOTIFY_CLAN_CONNECTINFO`）。`/cl 訊息` 送氏族聊天，收到的氏族聊天以綠色 `[氏族]` 顯示在聊天框 |
| Reputation | 完成 | `/reputation`、`/repute` | 依 `reputegroupdata.bson` 分組，每項聲望一條從負到正的長條，中間白線是 0。依 `Invisible` 欄位隱藏（`isReputeVisible`）。伺服器送 `ZC_REPUTE_OPEN` 時切到該組並打開 |
| Sense | 完成 | 對魔物用「怪物情報」（`WZ_ESTIMATION`） | 收到 `ZC_MONSTER_INFO` 時打開，顯示魔物 ID、等級、HP、體型、種族、屬性、DEF／MDEF，以及受到 9 種屬性傷害的百分比（低於 100 紅字、高於 100 綠字，照 `Sense.js`） |
| PvPCount、PvPTimer | 完成 | 進入 PvP 地圖 | `ZC_NOTIFY_RANKING` 只取自己的那一筆，在小地圖下方顯示「排名 x / y」。第 1 名且總人數大於 0 時加上「第一名維持 hh:mm:ss」計時 |
| PCGoldTimer | 只做了接收 | `/goldpc` | 收到 `ZC_GOLDPCCAFE_POINT` 時顯示點數與遊玩分鐘數。rathena 不會送這個封包，見 §7 |
| Captcha（外掛檢測） | 部分實測 | `/macro_register`、`/captcha_register`、`/captcha_preview`、`/macro_detector` | 登錄驗證圖片（BMP 先 zlib 壓縮再分段上傳）、預覽、選附近玩家送出檢測，以及被檢測時的作答視窗（圖片、剩餘次數、倒數秒數、輸入框）。作答視窗沒有實測，見 §7；2026-12-05 已實測（見 live-verify.md） |

`Esc` 會關掉這批視窗裡最上層的那個；正在輸入時 `Esc` 先結束輸入。輸入框有焦點時 `Ctrl`／`Alt` 快捷鍵照樣能用（例如銀行金額框還在輸入時按 `Ctrl+B` 關銀行）。

## 2. 程式放在哪裡

新檔案：

| 檔案 | 內容 |
| :-- | :-- |
| `tools/datagen/build_world_info.py` | 產生 `world_info.tsv`：roBrowserLegacy `src/DB/Map/WorldMap.js` 的世界地圖格子、GRF 裡的 `navi_map／link／npc／mob_tw.lub`、`System/achievement_list.lub`、`System/CheckAttendance.lub`、聲望的 `reputegroupdata.bson`／`reputeinfodata.bson`。twRO 的文字是 CP950 |
| `ro_client/src/windows/world_info_db.hpp/.cpp` | `WorldInfoDb`：讀 `world_info.tsv` |
| `ro_client/src/windows/world_info_data.hpp/.cpp` | `WorldInfoData`：解析伺服器封包、組送出的封包、聊天框提示、封包長度（`add_lengths`） |
| `ro_client/src/windows/navigation.hpp/.cpp` | `Navigator`：跨地圖路線規劃、換地圖時跟上路線、地圖內走法（`GatMap::find_path`） |
| `ro_client/src/windows/world_info_ui.hpp/.cpp` | 共用的半透明色塊、縮放貼圖、JPEG／BMP／PNG 解碼（stb_image）、zlib 壓縮／解壓縮 |
| `ro_client/src/windows/world_map_window.hpp/.cpp` | `WorldMapWindow`、`NavigationWindow` |
| `ro_client/src/windows/achievement_window.hpp/.cpp` | `AchievementWindow` |
| `ro_client/src/windows/info_windows.hpp/.cpp` | `BankWindow`、`AttendanceWindow`、`ClanWindow`、`ReputationWindow`、`SenseWindow`、`GoldPcWindow`、三個 Captcha 視窗、`QuestHelperWindow`，以及 `<NAVI>` 標籤處理 |
| `ro_client/src/windows/world_info_windows.hpp/.cpp` | `WorldInfoWindows`：管理上面這些視窗的順序、快捷鍵、指令、拖曳、輸入、伺服器開關視窗、`--ui-test` 動作 |

改動到的舊檔案（只加接點）：

- `game_windows.hpp/.cpp`：加 `WorldInfoWindows world_info` 成員，各事件轉給它（標 `// world_info` 的行）；`--ui-test` 的 `open`／`click`／`type`／`enter`／`backspace` 也認得這批視窗。
- `window_context.hpp`：加 `WorldInfoData* world` 與讀 GRF 檔的 `read_file`。
- `quest_window.hpp`：加 `selected()`，給任務小幫手讀目前選中的任務。
- `main.cpp`：`WorldInfoData` 成員、封包分派（放在 default 分支最前面）、送出佇列與提示、封包長度、載入 `world_info.tsv`、每幀設定主角位置、小地圖畫路線、NPC 對話文字先經過 `npc_line()`。
- `ro_client/CMakeLists.txt`：加新檔案，連結 `ZLIB::ZLIB`。

`world_info.tsv` 要放在 `appearance_db.json` 旁邊（和 `quest_db.tsv` 一樣）。產生方式：

```sh
PYTHONIOENCODING=utf-8 python -B tools/datagen/build_world_info.py --lub-tool dist/ro_lub_dump.exe \
  --grf-tool dist/ro_grf_tool.exe --grf assets/twro/data.grf --system assets/twro/System \
  --robrowser upstream/roBrowserLegacy > build/world_info.tsv
```

這次產生的檔案有 18458 行：世界地圖 4、格子 207、地圖 766、連結 4514、NPC 9662、魔物 2908、成就 351、出席獎勵 20、聲望組 6、聲望 19。

## 3. 參考的 roBrowserLegacy 檔案與數值

| 項目 | 出處 | 數值或做法 |
| :-- | :-- | :-- |
| 快捷鍵 | `src/Preferences/ShortCutControls.js` | WorldMap `Alt+0`、Achievement `Alt+K`、Bank `Ctrl+B`、Clan `Ctrl+G` |
| 世界地圖座標 | `src/UI/Components/WorldMap/WorldMap.js` `C_BASEWIDTH = 1280` | 格子座標以 1280×1024 為準，這裡縮成 760×608（同為 5:4） |
| episode | `WorldMap.js` `Configs.get('worldMapSettings', { episode: 98 ... })`、`isEpisodeInRange` | 預設 98；`ep >= ep_from && ep < ep_to` 才顯示 |
| 點格子導航 | `WorldMap.js` onWorldMapSectionClick → `Navigation.navigateToMap` | 同 |
| 魔物數量 | `src/DB/Map/NavigationSystem.js` getNavigationMobAmount | Navi_Mob 的數量欄高 16 位元 |
| 路線規劃 | `src/UI/Components/Navigation/MapPathFinder.js` | 先比換地圖次數，同次數時走路的傳點（type 200）優先於服務 NPC（201～205），再比走路距離。服務只在開關打開時使用 |
| `/navi` | `src/Controls/ProcessCommand.js` `navi` | `/navi 地圖 x y` |
| 成就分類 | `src/UI/Components/Achievement/Achievement.js`，msgstringtable 2656～2678 | 7 個大類；twRO 的 msgstringtable 這幾行是亂碼（U+FFFD），名稱用本專案自己的翻譯，對照 `upstream/openkore/tables/iRO/msgstringtable.txt` 的英文 |
| 成就篩選 | `Achievement.js` renderList | 已完成優先／未完成優先，再點一次同一個按鈕就取消篩選、依 ID 排序 |
| 銀行檢查 | `src/UI/Components/Bank/Bank.js`、`src/Engine/MapEngine/Bank.js` | 開銀行收到 `ZC_ACK_OPEN_BANKING` 後立刻送 `CZ_REQ_BANKING_CHECK`；存款失敗原因 2／3、提款失敗原因 1 對應 msg 2780／2783／2786 |
| 出席簽到 | `src/UI/Components/CheckAttendance/CheckAttendance.js` | 計數 = 天數 × 10 + 今天是否已領；按領取後先把今天標成已領 |
| 氏族聊天 | `ProcessCommand.js` `cl` | 送出「名字 : 訊息」 |
| 聲望顯示 | `src/UI/Components/Reputation/Reputation.js` isReputeVisible | `VISIBLE_FALSE` 不顯示、`VISIBLE_EXIST` 點數不為 0 才顯示 |
| PvP | `src/Engine/MapEngine/MapState.js` onNotifyRanking、`src/UI/Components/PvPCount`、`PvPTimer` | 第 1 名且總人數 > 0 時顯示計時，其他情況隱藏 |
| Sense | `src/UI/Components/Sense/Sense.js`、`src/Engine/MapEngine/Skill.js` | 屬性傷害低於 100 與高於 100 用不同顏色 |
| Captcha | `src/Engine/MapEngine/Captcha.js`、`src/UI/Components/Captcha/*.js` | 圖片是 zlib 壓縮的 BMP；選人時排除自己，範圍 1～9 格；作答預設 3 次、60 秒，直到伺服器送 `ZC_REQ_ANSWER_MACRO_DETECTOR` |
| QuestHelper、`<NAVI>` | `src/UI/Components/Quest/QuestHelperCommon.js`、NpcBox processNAVITags | 連結格式 `地圖,x,y,0,000,flag`（rathena `npc/other/Global_Functions.txt` F_Navi） |

client→server 的封包號碼用編譯後的封包表（`clif_packetdb.hpp` + `clif_shuffle.hpp`，最後一筆定義為準）查過；server→client 長度和 `packets2025_len_main.js` 一致，另外在 `WorldInfoData::add_lengths` 設一次，不依賴外部表。

## 4. 和 roBrowser 不一樣的地方

- 成就獎勵回應：rathena `src/map/achievement.cpp` `achievement_get_reward` 成功送 1、失敗送 0；roBrowserLegacy `Engine/MapEngine/Achievement.js` onRequestAchievementRewardACK 把這個欄位當成 `failed`（0 = 成功）。兩邊相反，這裡照 rathena。
- 上傳驗證圖片的分段大小：roBrowserLegacy 每段 1024 bytes。rathena 讀玩家連線的緩衝區只有 2 KB（`src/common/socket.cpp` `RFIFO_SIZE`），封包被切在緩衝區尾端時直接斷線（`src/map/clif.cpp` clif_parse「expected packet length ... disconnecting」）。實測連送兩段 1024 時被斷線，所以改成每段 504 bytes（整個封包 512 bytes），而且每幀只送一段。推論：roBrowserLegacy 經 websocket proxy 轉送，可能剛好沒遇到這個情況。
- `/navi 地圖 -1 -1`：roBrowserLegacy 說明寫「走到地圖中央」。這裡沒有座標時，路線終點是進入那張地圖的位置（最後一段連結的落點）。
- 地圖內的路線距離：`MapPathFinder.js` 讀 Navi_LinkDistance 表；這裡用進入點到傳點的直線距離估算（推論：只影響同樣換圖次數時的取捨）。
- PvP 排名：roBrowserLegacy 用精靈圖字型畫數字；這裡用文字。
- 出席簽到、外掛檢測選人：roBrowserLegacy 從 BasicInfo 選單或點地面開；這裡用指令，選人範圍以主角為中心。
- 登錄驗證圖片：roBrowserLegacy 有 CaptchaUpload 視窗選檔；這裡用 `/captcha_register 答案 圖片.bmp` 指令讀本機檔案。

## 5. 怎麼測

GM 指令要帳號 `group_id` 夠高（測試時暫時設成 99，測完改回 0）。`--ui-test` 可用的視窗名稱：`worldmap`、`navi`、`achievement`、`bank`、`attendance`、`clan`、`reputation`、`sense`、`goldpc`、`captcha`、`captchapreview`、`captchaselect`、`questhelp`，動作編號見各視窗 `.hpp` 的 `enum Action`。`open attendance` 會直接顯示出席視窗（方便在沒有活動期間時截圖）。

```sh
# 共用參數
C="MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user 帳號 --password 密碼 \
  --no-prefs --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js"

# 世界地圖、導航、搜尋、成就
$C --ui-test "wait 9000;key Alt+0;wait 2500;shot s1.bmp;click worldmap 3 0;say /navi izlude;wait 2000;shot s2.bmp;\
key Alt+0;click navi 1 0;type 卡普拉;enter;wait 1000;shot s3.bmp;key Alt+K;wait 1500;shot s4.bmp;\
click achievement 1 6;wait 1000;shot s5.bmp;quit"

# 世界地圖滑鼠移到格子上、點格子（103 是 worldmap.jpg 裡 prt_fild08 的格子序號）
$C --ui-test "wait 9000;key Alt+0;click worldmap 3 0;drag 275 115 757 495;wait 1000;shot h.bmp;click worldmap 2 103;wait 1500;shot c.bmp;quit"

# 領成就獎勵、銀行（GM）
$C --ui-test "wait 9000;key Alt+K;click achievement 1 6;click achievement 4 240001;click achievement 5 240001;wait 1500;shot a.bmp;\
key Alt+K;say @zeny 10000;key Ctrl+B;wait 1500;click bank 1 0;type 5000;click bank 2 0;wait 1200;shot b.bmp;quit"

# 驗證圖片、PvP（GM）
$C --ui-test "wait 9000;say /captcha_register R0B26 captcha.bmp;wait 3000;say /captcha_preview 0;wait 2000;shot p.bmp;\
say /macro_detector;click captchaselect 3 0;say @warp pvp_y_8-2;wait 6000;shot v.bmp;quit"

# NPC 對話的 <NAVI> 連結、任務小幫手（GM，@setquest）
$C --npc-test "Guide:1,1" --ui-test "wait 16000;say /navi;click navi 9 0;wait 1500;shot n.bmp;say @setquest 3134;\
open quest;click quest 2 3134;say /questhelp;click questhelp 1 0;wait 1500;shot q.bmp;say @erasequest 3134;quit"

# 氏族（GM，@warp 到 prt_in 的 Raffam Oranpere）
$C --npc-test "Raffam Oranpere:2,1,1" --npc-input "角色名" --ui-test "wait 8000;say @warp prt_in 33 111;wait 25000;\
key Ctrl+G;say /cl 測試;wait 1500;shot g.bmp;quit"

# Sense（GM；先在 hotkey 表放技能 93 到 F1，@jobchange 9、@allskill 後重新登入）
$C --skill-use-test 93 --ui-test "wait 9000;say @monster poring;wait 2500;key F1;wait 4000;shot s.bmp;quit"
```

## 6. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester2、角色 Tester2，prontera 158,191）

每項都截了圖確認。截圖放在工作暫存資料夾，沒有進 repo。

| 項目 | 做法 | 結果 |
| :-- | :-- | :-- |
| 世界地圖 | `Alt+0` | 米德加爾特底圖與格子正確疊合，普隆德拉格子標金色 |
| 滑鼠移到格子 | 移到 prt_fild08 | 顯示「普隆德拉原野」「prt_fild08」和 7 種魔物（波利、瘋兔、綠棉蟲等）與「點一下開始導航」 |
| 點格子 | 點 prt_fild08 | 導航視窗打開，路線 2 段：普隆德拉 (156,22) → 普隆德拉原野，終點 (170,375) |
| `/navi izlude` | 聊天框 | 路線 3 段：普隆德拉 (156,22) → 普隆德拉原野 (371,212) → 依斯魯得島 (24,98)。小地圖從主角到南門畫出綠色路線，南門紅點；世界地圖上路線經過的格子標色 |
| 搜尋 | 輸入「卡普拉」 | 列出卡普拉職員、卡普拉傳送服務等 NPC 與所在地圖，可捲動 |
| NPC `navigateto` | `@warp iz_int 10 30` 後走進學院入口 OnTouch 範圍 | 收到 `0x08e2`，目的地「介紹地圖 (52,30)」，`hideWindow` 為 1 所以視窗沒自己打開，小地圖標出紅點。兩個房間不相通，所以這張地圖內沒有畫出走法 |
| NPC `<NAVI>` 連結 | Prontera Guide 選「Main Facilities → Tool Shop」 | 聊天框提示「對話中的地點已加入導航視窗」，導航視窗出現「Tool Shop（普隆德拉 134,221）」，點了以後小地圖畫出往道具店的路線 |
| 任務小幫手 | `@setquest 3134` 後在任務視窗選它，`/questhelp` | 顯示「懸賞通緝Z團 - Z集團掃蕩結束」的說明，`<NAVI>` 變成「導航：保安隊長（普隆德拉 148,326）」按鈕，點了開始導航 |
| 成就總覽 | `Alt+K` | 成就等級 1、總點數 30、12/31；達成 3/351，基本 1/72、偉大成就 2/21；最近達成「朋友呀~朋友呀~」「成就等級1達標」 |
| 成就清單、領取 | 偉大成就 → 240001 → 領取獎勵 | 「成就等級1達標」標「可領取」；領取後變「已領取」，主角得到加速術 30 秒，伺服器寄出獎勵郵件（禮物箱）。第一次測時把回應的 1 當成失敗、顯示了錯誤訊息，已依 rathena 修正（§4） |
| 新成就橫幅 | `@zeny 10000` 觸發「富翁(1)」 | 聊天框顯示「達成成就 < 富翁(1) >」 |
| 銀行 | `Ctrl+B`，存 5000、提 2000、提 99999 | 存款後 5,000／5,000，提款後銀行 3,000、身上 7,000；提 99999 時顯示「銀行存款不足」，沒有送封包 |
| 聲望 | `/reputation` | 7 個分組按鈕，「全部」列出獸人部落、哥布靈部落，各 0 點 |
| 出席簽到 | `/attendance`、`open attendance` | 伺服器回一行紅字（`MSI_CHECK_ATTENDANCE_NOT_EVENT`），視窗沒開；直接打開時顯示活動期間 7/28～8/24 與 20 天獎勵 |
| 氏族 | 和 Raffam Oranpere 對話加入，`Ctrl+G`、`/cl 測試氏族聊天` | 顯示 Swordman Clan、族長 Raffam Oranpere、領地 prontera.gat、1 / 500、同盟 Golden Mace Clan；聊天框出現「[氏族] Tester2 : 測試氏族聊天」 |
| Sense | 改成巫師、F1 放「怪物情報」，對波利使用 | 視窗顯示 #1002、等級 1、HP 55、中型、植物、水屬性、DEF 2、MDEF 5，水 25（紅）、火 90（紅）、風 150、毒 150（綠） |
| PvP | `@warp pvp_y_8-2`（沒有其他人） | 小地圖下方顯示「排名 1 / 1」與「第一名維持 00:00:10」 |
| 驗證圖片 | `/captcha_register R0B26 captcha.bmp`、`/captcha_preview 0` | 聊天框「驗證圖片已上傳」，預覽視窗顯示上傳的圖。用 1024 bytes 分段時被伺服器斷線，改分段後正常（§4） |
| 外掛檢測選人 | `/macro_detector`、搜尋附近 | 視窗打開，顯示「沒有其他玩家」（附近沒有其他人，也不對別的測試角色送檢測） |
| 建置與測試 | `cmake --build build --config Release`、`ctest --test-dir build -C Release` | 建置沒有錯誤；16 項測試全部通過 |

測完把 Tester2 還原：`char`、`login` 整列換回測試前的備份（class 0、zeny 0、prontera 158,191、hp 42、sp 11、clan_id 0、group_id 0）；刪掉新增的成就 200007、220030、240002，240001 的 rewarded 改回 NULL；刪掉 `acc_reg_num` 的 `#BANKVAULT`、`char_reg_num` 的 `jobchange_level`、`skill`、`hotkey`、`sc_data`（長劍戰隊）、獎勵郵件與附件。之後再 dump 一次和測試前比對，17 個表都相同。

測試留下的伺服器狀態（不在資料庫）：

- 上傳的驗證圖片存在 map-server 記憶體裡，重開 rathena 才會消失（rathena 的 `captcha_db.yml` 沒有內容，登錄的圖片不寫檔）。
- `prt_fild08` 多了一隻 `@monster` 叫出來的波利（第一次 Sense 測試沒成功施放時留下的）。prontera 叫出來的那隻已經用 `@killmonster2` 清掉。

## 7. 沒做的、已知問題

| 項目 | 原因與出處 |
| :-- | :-- |
| 出席簽到的領取 | 已實測（見 [live-verify.md](live-verify.md) §4.1）。rathena `db/re/attendance.yml` 的 Body 是空的，要在 `db/import/attendance.yml` 加一段目前日期的期間再 `@reloadattendancedb`。client 的 `CheckAttendance.lub` 期間是 7/28～8/24（已過），伺服器開了別的期間時，視窗上的日期和獎勵仍是 lub 裡的 |
| PCGoldTimer | rathena 只有 `PACKET_ZC_GOLDPCCAFE_POINT` 結構（`src/map/packets_struct.hpp`），沒有任何地方送它。Hercules 有完整功能（`src/map/goldpc.*`、`clif_goldpc_info`、`conf/map/battle/feature.conf` 的 `goldpc`、`db/goldpc_db.conf`）。點 roBrowser 計時器會送 `CZ_DYNAMICNPC_CREATE_REQUEST "GOLDPCCAFE"`，這裡沒做。沒測到（第二、三次補測都再確認過，見 live-verify.md §7.7、§10.6） |
| 外掛檢測作答 | 要由另一個 GM 對 Tester2 送檢測，或 Tester2 對別人送；選人時排除自己，又不能動其他測試角色。答錯的處罰是 `conf/battle/client.conf` `macro_detection_punishment: 0`（封鎖帳號）。作答視窗、倒數、`ZC_CLOSE_MACRO_DETECTOR` 關窗都寫了但沒測到；已實測（見 live-verify.md） |
| 聲望變動、`ZC_REPUTE_OPEN` | 點數只有腳本指令會改。用 `@set RepPointsOrc 1500` 後重新登入，列表顯示正確：已實測（見 live-verify.md §7）。遊戲中即時變動和 `ZC_REPUTE_OPEN` 也已實測（見 live-verify.md §10.6），用暫時加的道具腳本執行 `add_reputation_points`、`reputationui` |
| 氏族同盟／敵對清單排版 | 只在一個氏族（1 個同盟、0 個敵對）測過 |
| Sense 的魔物名稱 | 只顯示魔物 ID（#1002）。roBrowserLegacy 用 `DB.getMonsterName`，本專案的 `appearance_db.json` 沒有魔物顯示名稱 |
| 任務視窗本身的 `<NAVI>` 標籤 | 舊的任務視窗（`quest_window.cpp`）說明欄仍顯示原始標籤，這次只在任務小幫手處理 |
| NPC 選單裡的 `<NAVI>` | 只處理對話文字，選單選項沒處理 |
| 自動走路 | 導航只畫路線，不幫主角走。roBrowserLegacy 也是畫路線讓玩家自己走 |
| 地圖別名 | `@warp pvp_y_1-1` 時 client 找不到 `data/pvp_y_1-1.rsw` 而斷線（twRO 用 resnametable 把它對到別的檔案，client 還沒處理 resnametable）。斷線後程式結束時 segfault（exit 139），不是這次的程式造成的，但沒有再追 |
| 偶發的啟動 segfault | 第一次連線測試時在載入地圖後 segfault 一次，之後重新建置、十幾次連線都沒再出現。推論是那次建置時 `main.cpp` 和新標頭不同步 |
| 世界地圖的設定 | `worldMapSettings` 的 `add`／`remove` 清單和 episode 都沒有選項，固定 98 |

## 8. 完成的元件

對照 `docs/archive/ro-client-features/ui-windows.md` §1 的清單，這次完成：WorldMap、Navigation、Achievement、Bank、CheckAttendance（伺服器沒有活動期間）、Clan、Reputation、Sense、PvPCount、PvPTimer、Captcha（作答已實測（見 live-verify.md））、QuestHelper，以及 NPC 對話的導航連結。PCGoldTimer 只做了接收，rathena 不送。PrivateAirship、CashShop、Roulette 不在這次範圍。
