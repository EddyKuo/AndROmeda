# 公告、物品資訊、密語視窗與其他補完的元件

分支 `feature/ro-client-ui-partials`。這次把 `docs/archive/ro-client-features/ui-windows.md` §1 還標「部分」或沒做的元件補齊，對照 roBrowserLegacy `src/UI/Components/`。封包以 rathena、PACKETVER 20260219 Main 為準。視窗外觀是本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖；只有物品圖片和捕捉寵物的拉霸機是讀 client 自己 GRF 裡的檔案。

## 1. 做了什麼

| roBrowserLegacy 元件 | 狀態 | 開啟方式 | 說明 |
| :-- | :-- | :-- | :-- |
| Announce | 完成 | 伺服器廣播（`ZC_BROADCAST` `0x009a`、`ZC_BROADCAST2` `0x01c3`） | 畫面上方 40 px 置中、半透明黑底，字用公告的顏色，超過 500 px 換行，20 秒後消失。聊天框照樣也會有一行 |
| ItemObtain | 完成 | 撿到或拿到物品（`ZC_ITEM_PICKUP_ACK` 結果 0） | 畫面上方 50 px 置中，物品圖示加「名稱  獲得 N 個」，5 秒後消失。精煉過的裝備前面加 `+N` |
| MapName | 完成 | 換地圖時 | 只在 `mapInfo` 有 `notifyEnter` 而且真的換了地圖時出現。上方 90 px 一條 500×190 的橫幅：副標題 16 px，主標題 36 px。5 秒後用 1 秒淡出 |
| ItemInfo | 完成 | 背包物品按右鍵、`/iteminfo 物品ID` | 280 寬的視窗，有物品圖片（`collection` 圖）、`iteminfo` 說明（支援 `^RRGGBB` 顏色、滾輪捲動）。武器、防具、影子裝備如果已鑑定又不是製作品，下方列出卡片插槽；點已插的卡片會換成顯示那張卡的資訊。同一件物品再按一次就關掉 |
| WhisperBox | 完成 | 收到密語、`/w 名字`（不帶內容） | 每個對象一個 280×156 視窗，新視窗依序往右下錯開 20 px。收到的行是淺藍色 `對方 : 訊息`，伺服器確認送達的自己那行是黃色。輸入框最多 100 字，Enter 送出、Esc 關閉、上下鍵翻歷史，保留最近 100 行。`/wbox` 可以切回「密語走聊天框」 |
| WinPopup／WinPrompt | 完成（新增用途） | `/leave`、`/unfriend 名字`、私人飛行船用貓草果實 | 跟 roBrowser 一樣先問再做：退出隊伍（msg 357）、刪除好友（msg 356）、用貓草果實（msg 4033，用了不能退）。按「確定」才真的執行指令，按「取消」或 Esc 就放棄 |
| PrivateAirship | 完成 | `/airship 地圖`；不帶地圖時用導航目標 | 先在 client 端照官方順序檢查：這張地圖能不能出發、目的地能不能到、是不是同一張地圖、角色是不是死了，然後才列出付款道具。按了送 `CZ_PRIVATE_AIRSHIP_REQUEST`（`0x0a49`），15 秒內不重送。失敗時顯示 `ZC_PRIVATE_AIRSHIP_RESPONSE`（`0x0a4a`）的原因；成功時 rathena 直接傳送，不回封包，換到新地圖就關掉視窗 |
| MakeItemSelection 第二步 | 完成 | 用鐵鎚類道具打造武器、在製作清單選定後 | 選好要做的武器之後跳出材料視窗，列出所需材料（`metalprocessitemlist.txt`），從背包雙擊加入附加材料：星星角（1000，可放多個）或屬性石（994～997，只能一顆），合計最多 3 個。點已加的材料可以拿掉。確定後送 `CZ_REQMAKINGITEM`（`0x018e`），把材料放進封包的 `material_ID[3]` |
| SlotMachine | 完成 | 捕捉寵物選好目標後 | 用 GRF 裡的 `data/sprite/slotmachine.spr`／`.act` 畫在畫面中央，取代原本捕捉視窗的「嘗試捕捉」和結果畫面。等待時播動作 0（兩倍速）；點拉霸機送 `CZ_TRYCAPTURE_MONSTER`。收到結果先播動作 1（成功多 7 格，失敗多 3 格），再播動作 2（成功）或 3（失敗），500 ms 後消失。等待時按 Esc 取消捕捉 |
| CashShopIcon（圖層修正） | 完成 | — | 「商城」「輪盤」兩顆按鈕原本畫在所有視窗上面。現在改在 main.cpp 自己的視窗（狀態、背包、技能等）之前畫，點擊也排在最後；被背包、裝備、狀態、技能、NPC、交易視窗蓋住的地方不會點到按鈕 |

## 2. 程式放在哪裡

新功能都放在新檔案，接 `game_windows` 架構；main.cpp 只加接點（搜尋 `partials`）。

| 檔案 | 內容 |
| :-- | :-- |
| `tools/datagen/build_ui_partials.py` | 從 twRO `System/` 的 lub 和 `data.grf` 產生 `ui_partials.tsv`：`item`（名稱、插槽數、圖片資源名、說明，以及未鑑定的版本）、`map`（`mapInfo` 的 `notifyEnter`、背景、主副標題）、`airship`（`PrivateAirplane_True.lub` 的出發地、目的地、付款道具）、`process`（`metalprocessitemlist.txt` 每件武器的材料說明） |
| `ro_client/src/windows/partials_db.hpp/.cpp` | 讀 `ui_partials.tsv`（放在外觀表旁邊，也就是 `build/ui_partials.tsv`） |
| `ro_client/src/windows/partials_data.hpp/.cpp` | 線上資料：看廣播、撿東西、密語、密語確認封包；組私人飛行船請求、收回應 |
| `ro_client/src/windows/partials_hud.hpp/.cpp` | 不是視窗的畫面提示：`AnnounceBar`、`ObtainBox`、`MapNameBanner`、`SlotMachine` |
| `ro_client/src/windows/partials_ui.hpp/.cpp` | 視窗：`ItemInfoWindow`、`WhisperBox`、`AirshipWindow`、`PromptWindow`、`ForgeWindow` |
| `ro_client/src/windows/partials_windows.hpp/.cpp` | `PartialsWindows`：管視窗順序、滑鼠鍵盤、指令（`/w`、`/wbox`、`/airship`、`/iteminfo`、`/leave`、`/unfriend` 的確認），以及 `--ui-test` 用的名稱 |
| `ro_client/src/ui/game_windows.hpp/.cpp` | 多一個 `partials` 成員，把指令、按鍵、滑鼠、繪製轉給它；新增 `draw_under()`（商城按鈕）和 `covered_by_main` |
| `ro_client/src/windows/shop_enchant_windows.hpp/.cpp` | 商城按鈕拆成 `draw_icons()`、`icons_mouse_down()`、`icons_contain()`，不再跟其他商城視窗一起畫 |
| `ro_client/src/windows/equip_misc_data.hpp/.cpp` | `answer_make()` 多一個材料參數；新增 `produce_step` 掛勾，讓打造清單選定後先開材料視窗 |
| `ro_client/src/windows/misc_windows.hpp/.cpp` | `MakeSelectionWindow::pick()`：打造清單選定時先問 `produce_step` |
| `ro_client/src/ui/window_context.hpp` | 多一個 `PartialsData* partials` |
| `ro_client/src/app/main.cpp` | 接點：`Online` 多 `PartialsData partials`；`observe`／`handle`／`take_outbox`／`take_notices`／`add_lengths`；密語改走密語視窗時不寫聊天框；載入 `ui_partials.tsv`；背包右鍵、雙擊轉給 `partials`；每格更新地圖名稱、執行確認過的指令；狀態視窗之前先畫商城按鈕 |

產生資料表的指令（在 worktree 根目錄執行）：

```sh
PYTHONIOENCODING=utf-8 python tools/datagen/build_ui_partials.py --lub-tool <repo>/dist/ro_lub_dump.exe \
  --system assets/twro/System --grf-tool <repo>/dist/ro_grf_tool.exe --grf assets/twro/data.grf \
  > build/ui_partials.tsv
```

這次產生的筆數：`item` 20799、`map` 1136、`airship` 706、`process` 75。

## 3. 參考的 roBrowserLegacy 檔案與數值

| 元件 | 參考檔案 | 採用的數值 |
| :-- | :-- | :-- |
| Announce | `upstream/roBrowserLegacy/src/UI/Components/Announce/Announce.js` | 上方 40 px、`rgba(0,0,0,.5)`、12 px 字、最寬 500 px、顯示 20 秒。顏色：封包有 `fontColor` 就用；否則開頭是 `blue` 用 `#00FFFF`，`ssss` 或其他用 `#FFFF00` |
| ItemObtain | `upstream/roBrowserLegacy/src/UI/Components/ItemObtain/ItemObtain.js` | 上方 50 px、顯示 5 秒、圖示加名稱加 msg 696 |
| MapName | `upstream/roBrowserLegacy/src/UI/Components/MapName/MapName.js` | 500×190、上方 90 px、`notifyEnter` 且換了地圖才顯示，5 秒開始淡出、6 秒移除，文字取 `mapInfo` 的 `signName` |
| ItemInfo | `upstream/roBrowserLegacy/src/UI/Components/ItemInfo/ItemInfo.js` | 寬 280，高度 140～448（說明高度 + 45）；圖片 `data/texture/유저인터페이스/collection/<資源名>.bmp`；只有已鑑定、不是製作品（`card0` 不是 `0xff`／`0xfe`／`0xff00`）的武器、防具、影子裝備才列卡片 |
| WhisperBox | `upstream/roBrowserLegacy/src/UI/Components/WhisperBox/WhisperBox.js` | 280×156；起點 (100,100) 加 `(_spawnCounter % 10) × 20`；保留 100 行；輸入上限 100 字；收到的行 `#b5deef`、自己的行 `#ffff00`；去掉訊息開頭第一個 `|NN` |
| WinPrompt | `upstream/roBrowserLegacy/src/UI/Components/WinPrompt/WinPrompt.js`、`upstream/roBrowserLegacy/src/UI/UIManager.js` | 位置 `((W-280)/2, (H-120)/1.5-120)` |
| 退出隊伍、刪除好友的確認 | `upstream/roBrowserLegacy/src/UI/Components/PartyFriends/PartyFriendsCommon.js`（第 1747、1938 行附近） | msg 356（刪除好友）、msg 357（退出隊伍） |
| PrivateAirship | `upstream/roBrowserLegacy/src/UI/Components/PrivateAirship/PrivateAirship.js` | 視窗 208×110，畫面置中；每個付款道具一顆按鈕，間距 26 px；檢查順序：出發地、目的地、同一張地圖、死亡；貓草果實 6909 先問（msg 4033）；15 秒逾時；回應 1 稍後再試、2 道具不足、3 目的地不行、4 出發地不行、5 道具不能用 |
| MakeItemSelection | `upstream/roBrowserLegacy/src/UI/Components/MakeItemSelection/MakeItemSelection.js` | 標題「名稱 msg426」、說明「名稱 - msg427」加 `metalprocessitemlist` 的行；星星角 1000 不限個數、屬性石 994～997 只能一顆，合計最多 3 個 |
| SlotMachine | `upstream/roBrowserLegacy/src/UI/Components/SlotMachine/SlotMachine.js` | 畫布 270×260、原點 (140,165)、放在 `(W/2-135, H/2-130)`；每格時間 = ACT 的 interval × 25 ms |
| CashShopIcon | `upstream/roBrowserLegacy/src/UI/Components/CashShopIcon/CashShopIcon.js` | 一般元件，沒有特別的 z-index，所以會被之後打開的視窗蓋住 |

伺服器端：

- 私人飛行船：rathena `upstream/rathena/src/map/clif.cpp` 的 `clif_parse_private_airship_request`、`clif_private_airship_response`。付款道具群組是 `upstream/rathena/db/re/item_group_db.yml` 的 `PRIVATE_AIRSHIP`（`Nyangvine_Fruit` 6909、`World_Tour_Ticket` 25464）。prontera、izlude 都同時是出發地和目的地（`upstream/rathena/npc/re/mapflag/privateairship.txt`），`feature.privateairship` 是開的（`upstream/rathena/conf/battle/feature.conf`）。
- 打造：rathena `skill_produce_mix` 讀封包的三個材料欄位；短劍（1201）的配方在 `upstream/rathena/db/re/produce_db.txt`（`10,1201,1,98,1,998,1,909,10`：技能 98 `BS_DAGGER`，鐵 1、傑勒比結晶 10）。
- 捕捉寵物的拉霸機圖檔在 twRO `data.grf` 的 `data/sprite/slotmachine.spr`／`.act`。

## 4. 和 roBrowser 不一樣的地方

- 公告的字：roBrowser 是 12 px，這裡用 13 px（本 client 最小、還看得清楚的中文字級）。roBrowser 只在空白處換行，這裡逐字換行，沒有空白的中文長句也能折行。
- 物品取得與公告重疊：roBrowser 兩個都在畫面上方（40 px、50 px），會疊在一起。這裡有公告時，取得物品的框往下移到公告下方。
- ItemObtain 的文字：msg 696 在 twRO 的 `msgstringtable` 讀不到能用的文字（`window_data.hpp` 的 `msg()` 有說明），所以「獲得 N 個」是本 client 自己的寫法。私人飛行船、確認框的訊息也一樣，程式註解裡留了原本的 msg 編號。
- MapName 的底圖：roBrowser 用 `display_mapname/<backgroundBmp>.png`（官方圖）。這裡自己畫一條中間深、兩端淡的帶子，依 `backgroundBmp` 種類換色（村莊、野外、地下城、攻城或 PvP）。
- 私人飛行船的付款道具：twRO 的 `PrivateAirplane_True.lub` 列的是 6417（獼猴桃果實，rathena 的 `Silvervine`）和 25464（世界地圖移動券）；rathena 的 `PRIVATE_AIRSHIP` 群組卻是 6909 和 25464。視窗照 twRO 資料列出道具，所以用 6417 會被伺服器回「道具不能用」（實測過，見 §6）。msg 4033 的確認只對 6909 生效，用 twRO 資料時不會出現。
- 打造的第二步什麼時候出現：roBrowser 在製作清單選定後幾乎一律進第二步。這裡只對 `metalprocessitemlist.txt` 有資料的物品（打造武器）才開材料視窗，其他製作清單（藥水、箭矢等）照舊直接送出。推論：其他製作用不到附加材料。
- MakeItemSelection 的位置：`MakeItemSelection.css` 是放在左上角 (0,0)，這裡改成畫面置中。
- 拉霸機的點擊：roBrowser 點拉霸機任何地方都會送嘗試捕捉，這裡也一樣；不過等待時多了 Esc 取消（原本捕捉視窗就有的「取消」）。
- **密語視窗的提示音**（`버튼소리.wav`）沒有加。

## 5. 怎麼測

在 worktree 根目錄：

```sh
C="MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --mute --no-bgm --online --user 帳號 --password 密碼 \
  --no-prefs --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js"

# 地圖名稱、密語視窗、物品資訊、公告（GM 權限）、取得物品、確認框、私人飛行船
$C --ui-test "wait 3000;shot map1.bmp;wait 6500;say /w 自己的角色名 你好;wait 1500;shot whisper.bmp;\
say /iteminfo 1101;wait 1000;shot iteminfo.bmp;say @kami 公告測試;wait 800;shot announce.bmp;\
say @kamib 藍色公告;say @kamic FF66CC 自訂顏色;say @item 501 3;wait 1000;shot obtain.bmp;\
say /leave;wait 800;shot prompt.bmp;click prompt 2;say /airship izlude;wait 1000;shot airship.bmp;\
say @item 25464 1;wait 1500;click airship 1 25464;wait 5000;shot izlude.bmp;quit"

# 捕捉寵物拉霸機（要先有魔物）、打造材料（要 GM 權限：@job 10、@allskill）
$C --ui-test "wait 9000;say @item 619 1;say @monster poring 1;wait 1500;use 619;wait 1500;target monster;\
wait 1500;shot slot1.bmp;click slot 0;wait 1000;shot slot2.bmp;wait 4000;say @killmonster;\
say @job 10;say @allskill;say @item 613 1;say @item 998 1;say @item 909 10;say @item 1000 2;say @item 994 1;\
wait 2000;use 613;wait 1500;click make 1 1201;click make 2;wait 1000;bag 1000;bag 1000;bag 994;\
wait 500;shot forge.bmp;click forge 1;wait 2000;quit"
```

`--ui-test` 新增的名稱：`open iteminfo 物品ID`、`open whisper 名字`、`open airship 地圖`；`click` 可以用 `iteminfo`、`whisper`、`airship`、`forge`、`prompt`、`slot`。`type`／`enter`／`backspace` 會先送到有游標的密語視窗；`rbag 物品ID` 會一起打開物品資訊；`bag 物品ID` 在材料視窗開著時把物品加成材料。

## 6. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester4、角色 Tester4）

測試前用 `mariadb-dump` 備份 `char`、`login`、`inventory`、`skill`、`sc_data`、`hotkey`、`quest`、`mail`、`pet` 等 23 個表裡 Tester4 的資料列；GM 指令期間暫時把 `group_id` 改成 99。結束後全部還原，排序後與備份 `diff` 完全相同（`achievement` 只有列的順序不同）。

| 項目 | 結果 |
| :-- | :-- |
| MapName | 登入 prontera 出現「普隆德拉」橫幅（副標題「盧恩 米德加茲王國首都」）；搭私人飛行船到 izlude 後出現「依斯魯得島」 |
| WhisperBox | 對自己密語兩次，跳出「與 Tester4 密語」視窗：自己送出的兩行黃色、收到的兩行淺藍色。聊天框沒有重複顯示 |
| 密語失敗 | `/w NoSuchPerson123 hello`：伺服器回結果 1，聊天框出現「密語沒有送出：對方不在線上」 |
| `/wbox` | 關掉後對自己密語，`(To Tester4)`／`(From Tester4)` 回到聊天框 |
| ItemInfo | `/iteminfo 1101` 顯示長劍圖片與說明；背包對長劍按右鍵，標題「長劍 [3]」，下方 3 個空插槽 |
| Announce | `@kami` 黃色、`@kamib` 青色、`@kamic FF66CC` 粉紅色、`@broadcast` 黃色，都出現在上方置中 |
| ItemObtain | `@item 501 3` 出現「紅色藥水  獲得 3 個」；`@item 4001` 出現「波利卡片  獲得 1 個」 |
| WinPrompt | `/leave` 出現「確定要退出隊伍嗎？」；`/unfriend Nobody` 出現「確定要把 Nobody 從好友名單刪除嗎？」，按取消後沒有送出 |
| PrivateAirship | prontera 用 `/airship izlude`：身上沒有道具時按世界地圖移動券，伺服器回 2（道具不足）；按獼猴桃果實（6417），伺服器回 5，顯示「無法使用這個道具」；`@item 25464` 後再按，送出 `0x0a49`，伺服器直接把角色傳到 izlude，視窗關閉 |
| SlotMachine | izlude 用 `@monster poring`、未成熟的蘋果（619），點選波利後拉霸機出現在畫面中央；點拉霸機送 `0x019f`，伺服器回失敗（`0x01a0`），播完失敗動畫後消失 |
| MakeItemSelection 第二步 | `@job 10`、`@allskill` 後用鋼鐵錘子（613），製作清單選短劍，跳出「短劍 製作」：所需材料「鐵 1個、傑勒比結晶 10個」。雙擊加入星星角 ×2、火靈原石，第二顆屬性石（995）被拒絕。按確定送出 `0x018e`，伺服器回 `0x018f` |
| 商城按鈕圖層 | 背包拖到「商城」「輪盤」上面時背包蓋住按鈕；在被蓋住的位置點擊沒有打開商城（沒送 `0x08c9`）。關掉背包再點同一個位置，商城打開，商城視窗畫在按鈕上面 |

建置與測試：`cmake --build <worktree>/build --config Release` 沒有錯誤；`ctest --test-dir <worktree>/build -C Release` 18/18 通過。

## 7. 沒做的、已知問題

- 拉霸機只實測到「失敗」這條路；成功的動畫（動作 2）和成功後的寵物蛋沒有實際抽到。（成功動畫與寵物蛋：2026-12-05 已實測（見 live-verify.md））
- 私人飛行船的貓草果實確認（msg 4033）沒有實測，原因見 §4（twRO 資料沒有 6909；第二次補測再確認過，見 live-verify.md §7.7）。
- 打造成功後的結果訊息沿用原本 `ZC_ACK_REQMAKINGITEM` 的處理，這次沒改。
- ItemInfo 沒有 roBrowser 的「預覽」「比較」按鈕；右鍵時原本的物品比較視窗（`ui-equip-misc.md`）會一起打開。
- 密語視窗沒有提示音，也沒有 roBrowser 的「不收陌生人密語」偏好設定（`open1to1Stranger`），只有 `/wbox` 開關。

## 8. 完成的元件

| 元件 | 狀態 |
| :-- | :-- |
| Announce | 完成 |
| ItemObtain | 完成 |
| MapName | 完成 |
| ItemInfo | 完成 |
| WhisperBox | 完成 |
| WinPopup／WinPrompt 新用途 | 完成（退出隊伍、刪除好友、貓草果實） |
| PrivateAirship | 完成，已實測 |
| MakeItemSelection 第二步 | 完成，已實測 |
| SlotMachine | 完成，已實測（失敗那條路） |
| CashShopIcon 圖層 | 修正完成 |
