# Esc 選單、看裝備、裝備切換與其他小視窗

分支 `feature/ro-client-ui-equip-misc`。這次補上 `docs/archive/ro-client-features/ui-windows.md` §1 盤點表裡幾個還沒做的 roBrowserLegacy 元件：Esc 選單、看別人的裝備、裝備切換、物品比較與預覽、技能說明、聊天分頁設定、表情圖示、製作箭矢／物品的選單，以及讀書。視窗外觀用本專案自己的 `ui::Panel`（`ro_client/src/ui/ui_panel.hpp`），沒有用官方介面圖。封包以 PACKETVER 20260219（Main）為準。

## 1. 做了什麼

| 元件（roBrowserLegacy） | 狀態 | 說明 |
| :-- | :-- | :-- |
| Escape | 本次 | 遊戲中按 `Esc`（沒有其他視窗要關時）開關選單。活著時有「回到角色選擇、設定、快捷鍵設定、離開遊戲、取消」；死亡時換成「回到儲存點、回到角色選擇、離開遊戲、取消」。回到儲存點送 `CZ_RESTART` 0，和原本死亡提示框的按鈕一樣；回到角色選擇送 `CZ_RESTART` 1；離開送 `CZ_REQ_DISCONNECT`，伺服器回 0 就關閉程式，1 秒內沒回應也關（照 `Escape.js` 的 1 秒計時） |
| PlayerViewEquip | 本次 | 收到 `ZC_EQUIPWIN_MICROSCOPE`（`0x0b37`）時打開：名字、角色站姿（頭飾、披肩換成對方身上裝備的外觀）、各部位的裝備、精煉值、卡片。分「一般」和「造型／影子」兩頁 |
| （開放裝備查看） | 本次 | 裝備視窗（Alt+Q）下方多一條按鈕列，「開放裝備查看」送 `CZ_CONFIG` type 0，狀態以 `ZC_CONFIG`／`ZC_CONFIG_NOTIFY` 為準 |
| SwitchEquip | 本次 | 裝備視窗下方的「裝備切換」或 `/switchequip` 打開。視窗開著時，在背包雙擊武器、防具、彈藥、影子裝備就加入（`0x0a97`）；雙擊視窗裡的列就取出（`0x0a99`）。「切換裝備」送 `0x0a9c`，之後 10 秒按鈕停用並顯示倒數 |
| ItemCompare | 本次 | 在背包對裝備按右鍵，打開比較視窗：左邊是這件，右邊是同部位目前穿著的裝備。再按一次同一件就關閉 |
| ItemPreview | 本次 | 比較視窗的「預覽」按鈕（只有頭飾、造型披肩可按）。用主角目前的外觀加上這件的外觀畫出來，`<`／`>` 轉方向，「拿掉／戴上」切換 |
| SkillDescription | 本次 | 技能視窗裡對技能按右鍵，在滑鼠旁邊顯示 `skilldescript` 的說明，`^RRGGBB` 照顏色畫。只保留主角職業系的那幾行（見 §3）。再按一次同一個技能就關閉 |
| ChatBoxSettings | 本次 | 聊天框上方多一排分頁：預設「一般」和「戰鬥」兩個，`+` 新增分頁，「設定」打開目前分頁的訊息篩選（22 種），可以全部開啟或刪除分頁。分頁設定存進偏好設定檔 |
| Emoticons | 本次 | 表情選單（Alt+L）的按鈕改成表情圖，下面附指令名稱，每頁 30 個，可以翻頁 |
| MakeArrowSelection | 本次 | 收到 `ZC_MAKINGARROW_LIST`（`0x01ad`）時打開清單，點選後按「確定」或雙擊送 `0x01ae`，「取消」或關閉送 -1 |
| MakeItemSelection | 部分 | 收到 `ZC_MAKABLEITEMLIST`（`0x018d`）或 `ZC_MAKINGITEM_LIST`（`0x025a`）時用同一個清單視窗；送 `0x018e`／`0x025b`。鍛造時選星星角、屬性石的第二步沒做 |
| MakeReadBook | 本次 | 背包裡的雜項物品有 `data/book/<物品 ID>.txt` 時，按右鍵打開書。分頁顯示、上一頁／下一頁、夾書籤（同一本書下次從書籤那頁開始） |
| （回到角色選擇） | 本次 | 收到 `ZC_RESTART_ACK` 1 後，關掉地圖畫面，用原本的登入結果直接重新連角色伺服器，回到選角畫面（不重新輸入帳密） |

另外加了兩個聊天指令（本專案自訂，roBrowser 是從右鍵選單和裝備視窗打開）：

- `/viewequip [名字]`：看附近玩家的裝備；不加名字或寫自己的名字就看自己。
- `/switchequip`：開關裝備切換視窗。

## 2. 程式放在哪裡

| 檔案 | 內容 |
| :-- | :-- |
| `ro_client/src/windows/equip_misc_data.hpp/.cpp` | 封包號碼與長度、收封包後的狀態、送出的要求 |
| `ro_client/src/windows/misc_windows.hpp/.cpp` | 每個視窗的畫法與按鈕，`^RRGGBB` 上色換行，Big5 書本轉碼 |
| `ro_client/src/windows/equip_misc_windows.hpp/.cpp` | 管這些視窗的順序、點擊、拖曳、`Esc`、指令、`--ui-test` 名稱，以及表情圖的讀取 |
| `ro_client/src/ui/chat_tabs.hpp/.cpp` | 聊天分頁、篩選編號、存讀偏好設定 |
| `ro_client/src/chat_box.*` | 畫分頁列、依目前分頁篩選訊息 |
| `ro_client/src/settings_window.*` | `EmotionMenu` 改成圖示和翻頁 |
| `ro_client/src/game_windows.*`、`window_context.hpp` | 轉接（標 `// equip_misc` 的行）、`--ui-test` 新步驟 |
| `ro_client/src/login_screen.*` | `LoginScreenOptions::resume`：用保留的登入結果直接進角色伺服器 |
| `ro_client/src/app/main.cpp` | 接點：收封包、送出、聊天訊息加上篩選編號、右鍵、背包雙擊、`Esc`、`run()` 重跑回到選角 |

## 3. 參考的 roBrowserLegacy 檔案與數值

| 檔案 | 用到的地方 |
| :-- | :-- |
| `upstream/roBrowserLegacy/src/UI/Components/Escape/Escape.js` | 按鈕組合（活著、死亡時不同）、離開時 1 秒後關閉、視窗位置（畫面中央、往下 3/4） |
| `upstream/roBrowserLegacy/src/Engine/MapEngine.js` | `onRestartAnswer`（`ZC_RESTART_ACK`：0 要等，其他回到角色伺服器）、`onDisconnectAnswer`（0 離開，1 拒絕）、`onConfig`（`ZC_CONFIG` type 0：更新勾選狀態，聊天框顯示 msg 1358／1359） |
| `upstream/roBrowserLegacy/src/UI/Components/Equipment/EquipmentCommon.js` | 「開放裝備查看」勾選框送 `onConfigUpdate(0, 值)`（666 行） |
| `upstream/roBrowserLegacy/src/UI/Components/PlayerViewEquip/PlayerViewEquipCommon.js` | `checkEquipLoc`：用裝備的外觀編號畫頭飾和披肩；一般／造型兩頁 |
| `upstream/roBrowserLegacy/src/Engine/MapEngine/Item.js` | `onShowPlayerEquip` 收到 `ZC_EQUIPWIN_MICROSCOPE` 時打開看裝備視窗 |
| `upstream/roBrowserLegacy/src/UI/Components/SwitchEquip/SwitchEquip.js` | 能加入的種類（武器、防具、彈藥，已鑑定、沒損壞）、雙擊取出、切換後 10 秒停用 |
| `upstream/roBrowserLegacy/src/UI/Components/ItemCompare/ItemCompare.js` | 跟同部位已穿的裝備並排；第一個卡片欄是 `0x00ff`／`0x00fe`／`0xff00` 時，這幾欄放的不是卡片（鍛造品、署名物品） |
| `upstream/roBrowserLegacy/src/UI/Components/ItemPreview/ItemPreview.js` | `applyPreviewItem`：下段→accessory、中段→accessory3、上段→accessory2、造型披肩→robe；`rotatePreview` 轉方向 |
| `upstream/roBrowserLegacy/src/UI/Components/ItemInfo/ItemInfo.js` | `canPreviewItem`（頭飾、造型披肩才能預覽）；雜項物品有書就能讀 |
| `upstream/roBrowserLegacy/src/UI/Components/SkillDescription/SkillDescription.js` | 顯示在滑鼠位置 +10、`_resolveJobLines` 依職業系挑說明行 |
| `upstream/roBrowserLegacy/src/UI/Components/SkillList/SkillListCommon.js` | 技能右鍵打開說明，同一個技能再按就關閉 |
| `upstream/roBrowserLegacy/src/UI/Components/ChatBox/ChatBox.js` | `FILTER` 編號 0–21；預設分頁：第一個（msg 1291）是除了戰鬥、隊伍戰鬥、經驗值、隊伍經驗值以外全開，第二個（msg 1292）全開 |
| `upstream/roBrowserLegacy/src/UI/Components/ChatBoxSettings/ChatBoxSettings.js` | 切換目前分頁的篩選、全部開啟 |
| `upstream/roBrowserLegacy/src/UI/Components/Emoticons/Emoticons.js` | 圖取自 `data/sprite/이팩트/emotion.spr`／`.act`，每個動作取第 `floor(長度 / 5)` 格；每頁 30 個 |
| `upstream/roBrowserLegacy/src/UI/Components/MakeArrowSelection/MakeArrowSelection.js`、`MakeItemSelection/MakeItemSelection.js` | 清單、雙擊選取、取消送 -1 |
| `upstream/roBrowserLegacy/src/UI/Components/MakeReadBook/MakeReadBook.js` | `data/book/<id>.txt`，第一行 `%RRGGBB` 是頁面底色，內文有 `^RRGGBB`；同一本書回到上次的頁 |

rathena 這邊（封包格式和行為）：

- 封包結構：`upstream/rathena/src/map/packets_struct.hpp`（`PACKET_ZC_EQUIPWIN_MICROSCOPE`、`EQUIPITEM_INFO` 68 bytes）、`upstream/rathena/src/map/packets.hpp`。客戶端送出的號碼和長度用編譯後的封包表查（`clif_packetdb.hpp` + `clif_shuffle.hpp`，最後的定義為準）。
- `upstream/rathena/src/map/clif.cpp` 的 `clif_parse_ViewPlayerEquip`：對象要在同一張地圖，而且開了「開放裝備查看」或自己有權限，否則回「拒絕」訊息。自己看自己也會回應，所以實測用 Tester4 看自己。
- `upstream/rathena/src/map/clif.cpp` 的 `clif_parse_equipswitch_request`：冷卻用技能 `ALL_EQSWITCH`（5067）的冷卻時間。`upstream/rathena/src/map/skills/other/equipswitch.cpp` 施放成功時也送 `ZC_ACK_FULLSWITCH`（`0x0a9d`），內容是 0。所以 0 不代表失敗，這裡把 0 當成「已切換」。
- `upstream/rathena/src/map/mail.cpp` 532 行：開信箱會寫 `sc_data` type 672。這次沒開信箱。

## 4. 和 roBrowser 不一樣的地方

- 加入裝備切換：roBrowser 是把物品拖進視窗；這裡是視窗開著時在背包雙擊。
- ItemInfo 沒有獨立視窗，比較視窗直接由右鍵打開。物品說明、卡片細節沒有顯示。
- 技能說明的職業行：roBrowser 用 `findLineageJob` 往回找職業系；這裡用 `AppearanceDb::skill_tree_pages(job)` 的頁面，從最新的職業往前找第一個有對應行的職業。
- 聊天篩選：roBrowser 在訊息進來時決定放進哪些分頁；這裡全部訊息都留著，畫的時候才依目前分頁篩選。所以重新打開某個篩選後，之前被藏起來的訊息會再出現。
- 書本：官方視窗是淺色底深色字。本專案的文字都有深色外框（`ro_client/src/render/text.hpp`），淺底會糊掉，所以改成深色頁面，書檔第一行的頁面顏色拿來當文字顏色和頁框。分頁依視窗大小決定（roBrowser 是每 15 行或 460 字切一頁）。
- 回到角色選擇：roBrowser 是 `CharEngine.reload`；這裡結束這次 `run()`，再用同一份登入結果跑一次（`--resume-script` 可以給回到選角後的登入腳本）。

## 5. 怎麼測

新的命令列選項：`--resume-script STEPS`，回到角色選擇後使用的登入腳本（格式同 `--login-script`）。

新的 `--ui-test` 步驟：

- `open`／`click`／`dclick` 多了視窗名稱 `escape`、`equipbar`、`viewequip`、`switchequip`、`compare`、`preview`、`skilldesc`、`chatset`、`make`、`book`。
- `rskill ID X Y`：在技能上按右鍵（技能說明）。
- `rbag ITEM_ID`：在背包物品上按右鍵（比較或讀書）。
- `sbag ITEM_ID`：把背包物品雙擊進裝備切換視窗。

實測用的指令（在 worktree 根目錄執行，`$S` 是暫存資料夾）：

```sh
./build/ro_client/Release/ro_client.exe --online --mute --no-bgm --no-prefs \
  --user tester4 --password tester \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js --trace \
  --ui-test "wait 5000;say @item 2220;say @item 2208;say @item 11000;say @item 909 5;key Alt+Q;click equipbar 1;
say /viewequip;wait 1500;shot $S/viewequip.bmp;click equipbar 2;sbag 2208;click switchequip 2;rbag 2220;click compare 1;
rbag 11000;click book 2;rskill 1 300 200;open emotion;open chatset;click chatset 1 1;say @job 3;
say @useskill 147 1 Tester4;dclick make 1 909;key Escape;say @die;key Escape;click escape 1;open escape;click escape 5"
```

回到角色選擇：

```sh
... --ui-test "wait 5000;key Escape;click escape 2;wait 8000;quit" --resume-script "until:chars;wait:30;shot:$S/charselect.bmp;quit"
```

## 6. 實測結果（2026-12-05，rathena 測試伺服器，帳號 tester4、角色 Tester4，prontera 160,191）

測試期間暫時把 `login.group_id` 改成 99（用 GM 指令拿物品、轉職、`@useskill`、`@die`），也直接改過 `inventory.equip` 讓角色穿上帽子和衣服。測前用 `mariadb-dump` 存了 `char`、`login` 兩列和角色相關的表，測後全部刪除再還原，重新 dump 比對結果完全相同（`group_id` 回到 0、`class` 0、`show_equip` 0，背包、技能、`sc_data`、快捷鍵、任務、信件、技能冷卻都是 0 筆）。截圖放在工作暫存資料夾，沒有放進 repo。

| 項目 | 結果 |
| :-- | :-- |
| Esc 選單 | 活著時按 `Esc` 出現 5 個按鈕；`@die` 之後是 4 個（多「回到儲存點」，少設定類）。按「回到儲存點」送 `0x00b2` 0，角色在儲存點復活。按「離開遊戲」送 `0x018a`，收到 `0x018b` 後程式結束 |
| 回到角色選擇 | 送 `0x00b2` 1，收到 `0x00b3` 1。重新連上角色伺服器（`0x0065` → `0x006b`），出現選角畫面，角色顯示為弓箭手（截圖 `charselect`） |
| 開放裝備查看 | 送 `0x02d8`，收到 `0x02d9`，聊天框顯示「其他玩家可以查看你的裝備」，勾選狀態跟著改 |
| 看裝備 | `/viewequip` 和 `/viewequip Tester4` 都送 `0x02d6`。沒穿裝備時收到 47 bytes 的 `0x0b37`；穿上帽子（2220）和棉襯衫（2301）後收到 183 bytes（47 + 2 × 68），視窗列出兩件，角色戴著帽子 |
| 裝備切換 | 雙擊紫蝶髮帶（2208）加入：送 `0x0a97`，收到 `0x0a98`。按切換：送 `0x0a9c`，伺服器施放技能 5067，收到 `0x0a9d`（0）、`0x0a9a`、`0x0999`，帽子換成紫蝶髮帶，按鈕顯示 9 秒倒數 |
| 物品比較、預覽 | 對漁夫帽按右鍵，左右並排漁夫帽和身上的紫蝶髮帶；預覽畫出主角戴漁夫帽的樣子，可以轉方向 |
| 技能說明 | 對基本技能（1）按右鍵，顯示 `skilldescript` 全文，紅色、藍色的字照原本顏色 |
| 表情 | 30 個圖示都畫得出來（`emotion.act`），翻頁正常 |
| 聊天分頁 | 關掉「一般」分頁的「一般聊天」後說話，那句不顯示；再打開後出現 |
| 製作箭矢 | `@job 3` 轉弓箭手後 `@useskill 147 1 Tester4`，收到 `0x01ad`，清單列出傑勒比結晶（909）；雙擊送 `0x01ae`，拿到 4 支箭矢（1750） |
| 讀書 | 普隆德拉歷史書（11000）右鍵打開，共 3 頁，Big5 正常轉成中文，`^RRGGBB` 有上色，翻頁正常 |

## 7. 沒做的、沒測到的

- 看別人的裝備：規定只能用 Tester4，所以只測了看自己。看其他玩家時找不到名字會提示「附近沒有叫 … 的玩家」；對方沒開放時伺服器回的拒絕訊息沒測到。（2026-12-05 已實測（見 live-verify.md））
- MakeItemSelection 的鍛造材料步驟（星星角、屬性石）沒做，送出時材料欄填 0。`ZC_MAKABLEITEMLIST`、`ZC_MAKINGITEM_LIST`、`ZC_ACK_REQMAKINGITEM` 沒有實測（需要鍛造或料理技能和材料）。（拖放加入材料：已實測（見 live-verify.md））
- 回到角色選擇被拒、離開遊戲被拒（`0x018b` 回 1）：已實測（見 live-verify.md §7）。
- 聊天分頁存進偏好設定檔的部分沒有實測（測試都用 `--no-prefs`）。（2026-12-05 已實測（見 live-verify.md））
- Esc 選單沒有齊格飛之證復活按鈕。
- 書本的螢光筆、自動朗讀沒做。
- 物品比較只顯示名稱、部位、類型，沒有屬性與說明（本專案還沒有 ItemInfo 視窗）。
- 書本只能從背包右鍵打開；roBrowser 還能從 ItemInfo 的按鈕打開。

## 8. 完成的元件

Escape、PlayerViewEquip、SwitchEquip、ItemCompare、ItemPreview、SkillDescription、ChatBoxSettings、Emoticons（圖示）、MakeArrowSelection、MakeReadBook；MakeItemSelection 只做了清單部分。
