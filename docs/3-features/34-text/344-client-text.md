# 344 client 自己的文字：全中文，和防止英文回來的檢查

> 2026-12-29。[341](341-twro-text.md)、[342](342-twro-text-all.md) 處理伺服器送來的對話和訊息，這份處理 client 自己寫在程式裡的字：視窗標題、按鈕、說明、選單、聊天視窗的系統訊息、錯誤畫面、`/` 指令。也補上前兩份漏掉的伺服器文字（§5、§6）。對應 [287 §2 的 J 項](../../2-dev/28-agent-testing/287-full-career-scripts.md)。

## 1. 原本缺什麼

| 哪裡 | 例子 | 怎麼處理 |
| --- | --- | --- |
| C++ 程式裡的英文字串，和 twRO 用語不同的中文 | `Replay`、`Sound`、「密語」、「氏族」 | 直接改字串，用語照 §7 |
| 查不到名稱時的代號 | `item 501`、`#1002` | `ro_client/src/locale/fallback_names.hpp`，統一寫成「物品 501」「技能 5」 |
| twRO 的 `msgstringtable.csv` 自己沒翻的列 | `Navigation`、`Target Monster` | `message_texts.inc`（§4） |
| 斷線和登入失敗的原因 | `map: server closed the connection` | `network_text.cpp`。程式內部和記錄檔仍是英文，顯示時才翻 |
| 聊天以外、伺服器直接給的字 | 任務目標、副本名、代理公會名、公會職位、系統寄的信 | `server_words.cpp`（§5） |
| 伺服器程式和 GM 指令說明 | `Release date is:`、`@help` 的內容 | 翻譯表加列（§6） |
| 免費傳送師選單裡的地圖代號 | 「卡米達山麓（dic_fild01）」 | `ui/menu_labels.hpp`。畫面上改成「卡米達山麓 1」「卡米達山麓 2」。ro-agent 靠代號選地圖，所以選項內容不動，只改畫出來的字 |
| 直接畫出來的地圖代號 | 小地圖下方的 `prontera`、隊伍視窗、角色選擇畫面、`/where`、空間移動的選單 | `locale/map_titles.cpp`（§5） |
| 開頭幾句系統訊息 | 登入後的 `Welcome to rAthena! Enjoy!` | 翻譯表原本到第一次畫面更新才載入，比第一批封包晚。現在在處理封包之前載入（`ClientApp::give_twro_text`） |
| 腳本裡的 EUC-KR 符號 | 「Mansion Manager α」「▶ Storage 1」、艾爾迪卡斯特居民說的「⊂∑∀ ∠」 | 翻譯表和 client 都改成看得懂這種編碼（§6） |
| twRO 沒翻的任務標題 | `The Sign`、`# Note_01` | 標示（物品 7314 的名稱）、筆記，在 `quest_window.cpp` 讀表時換掉 |
| 沒有圖的 NPC | 844 號（`CLEAR_NPC`）的 694 個 NPC、255 個名稱 | `tools/twro_text/tables/npc_names_clear.tsv` |
| 沒有身體的 NPC | 111 號（`HIDDEN_NPC`）和 139 號（`HIDDEN_WARP_NPC`）的 481 個 NPC、219 個名稱 | `tools/twro_text/tables/npc_names_hidden.tsv` |
| 寵物、生命體、傭兵、精靈 | 頭上和視窗裡的預設名字：`Poring`、`Lif`、`Mina`、`Agni` | `tables/mates.tsv`（68 列）和依 `pet_db.yml` 產生的寵物列，見下 |
| 腳本後來才叫出來的 NPC | `script(CLOAKED)`、`script(DISABLED)` 的 298 個 | 工具原本不認得這種寫法，整批略過。補認後缺 17 個名稱，在 `npc_names_states.tsv` |

844 號 NPC 沒有圖，`twro_text_gaps.py` 之前當成看不到而略過，所以報告一直是 0。client 會寫出它們的名字，現在已從略過清單拿掉。

111 號和 139 號也一樣，但到實際進遊戲才發現：普隆德拉的公布欄頭上寫著「Wanted Notice」。這兩號有 1,574 個 NPC、587 個名稱沒有中文，要分兩種處理：

- 給玩家看的（通緝令、書架、箱子、伊甸園市集的招牌、城池的傳送旗幟）：翻成中文，共 219 個。
- 腳本自己用的代號（`trap_n8`、`AyoFootprint1`、計時器）：368 個。client 不寫這些名字，規則在 `invisible_units.hpp` 的 `helper_name`：外觀沒有身體、表裡沒有中文，而且 `#` 前面全是 ASCII。名稱資料沒有改，ro-agent 和 MCP 讀到的還是原本的名字。

`twro_text_gaps.py` 把第二種列在 `helper_names.tsv`。加了新腳本之後要看一遍，裡面如果有玩家該看到的名字，就補一列。

同伴的中文名：生命體四種取自 twRO 物品 5253、5405、5766、5289（麗芙、飛里樂、艾咪斯可魯、巴尼米樂斯），精靈取自 twRO 技能 2457～2460、5375～5379。變異後的五種沿用對話已有的譯名（艾拉、拜耶利、瑟拉、迪特爾、艾莉諾），傭兵 6017～6046 是自己音譯的，這兩類不是 twRO 的用字。

## 2. 掃描工具

`tools/testing/client_text_scan.py` 讀 `ro_client/src` 的 C++ 原始碼，取出每個字串，去掉玩家看不到的（比較、索引鍵、檔名、shader、記錄），剩下的如果有英文單字就回報。

```powershell
python tools/testing/client_text_scan.py          # 有漏就列出來，結束碼 1
python tools/testing/client_text_scan.py --all    # 連放行的也列，附理由
```

- 改之前的 main 數到 79 句，現在是 0。
- 直接畫到畫面或寫進聊天視窗的呼叫（程式裡的 `SHOWS`）一律檢查，就算那個檔案整份放行也一樣。
- 放行清單是 `tools/testing/client_text_ok.tsv`，每列要寫理由。有四種：`word` 是哪裡都能用的字（HP、Zeny、Alt）、`file` 是整個檔案、`all` 是連畫面呼叫也放行、`text` 是單獨一句。沒用到的放行列也算錯，清單才不會越積越多。
- CTest：`ro_client_text`、`ro_client_text_selftest`。

它看不到執行時才組出來的字，例如資料表裡的內容。那部分靠 §4 到 §6 和實際截圖。

### 斷行

`ui/line_break.hpp` 決定一行在哪裡結束，道具與技能說明、裝備視窗、其他視窗、聊天框、對話框和登入訊息共用。句號、逗號、右括號不放在行首，左括號不放在行尾，數字和英文單字不拆開。原本裝備說明會出現單獨一個「。」成一行，「P.ATK+15」斷成「P.ATK+1」和「5」。超過 16 個字元的英文還是會從中間斷開。

滑鼠移到技能上的提示框也照這個規則斷行（`ui/tooltip_rows.hpp`）：寬 300 px、最多 16 列，再多就顯示「……（右鍵看完整說明）」，超出畫面時移到滑鼠另一側。原本一段說明畫成一行，說明最長的「偽裝戰術」遠遠超出畫面。skilldescript 用 `^ffffff_^000000`（白底上的白色底線）當空行，共 548 列，現在讀成空行，不再畫出「_」。

腳本用 `mesitemicon` 送來的 `^i[1001583]` 是道具圖示，對話框改成顯示道具名稱，點了會開說明。官方 client 畫的是圖，這裡沒有畫圖。

## 3. 新增文字時怎麼做

1. 先查 twRO 有沒有現成的說法：`msgstringtable.csv` 的編號、`navi_*_tw.lub`、物品和任務說明。
2. 沒有才用台灣一般的說法，同一個東西只用一個詞（§7）。
3. 按鈕和欄位的寬度有限，改完要開視窗看。
4. 跑 `ctest -R "ro_client_text|ro_server_text"`。真的要留英文，在放行清單加一列並寫理由。

## 4. msgstringtable 沒翻的列

`ro_client/src/locale/message_texts.inc` 有 400 列左右，寫法是 `{"twRO 原本的列", "要顯示的字"}`。`read_message_table`（`ui/chat_box.cpp`）讀表時每一列都會經過 `message_texts::in_chinese`，世界地圖名稱、成就名稱（`world_info_db.cpp`）和附魔視窗的說明（`shop_enchant_db.cpp`）也是。

比對的是文字，不是編號。編號會隨 client 版本移動；而且 twRO 以後自己翻了某一列，原文就對不上，官方的字會直接顯示出來。

`ro_client/tests/client_text_test.cpp` 檢查每一列的 `%d`、`%s` 順序相同、顏色碼相同、譯文真的有中文。

## 5. 伺服器給視窗的字

這些字不走聊天也不走對話，之前沒有人翻。`ro_client/src/locale/server_words.cpp` 負責翻，`ro_client/src/net/online_localize.cpp` 在收到相關封包後套用，翻譯表比封包晚載入時會再套一次。任務目標留著伺服器原本的字（`QuestObjective::sent`），每次都從原文翻，不會把翻好的中文再翻一次。

| 文字 | 伺服器送的 | 顯示 |
| --- | --- | --- |
| 任務目標 | `Poring` 加怪物編號 | 依編號查怪物名：波利 |
| 任務目標（條件） | `Demihuman, Medium`（`clif_quest_string` 的「地圖, 種族, 體型, 屬性」，最長 23 位元組，最後一個字可能被切斷） | 人類系、中型 |
| 任務目標（某張地圖的任何怪） | `pay_d03_i`，也可能是空的 | 地圖名稱；空的寫「目標」 |
| 副本名稱 | `Sealed Catacomb` | 封印的地下墓穴 |
| 代理公會的名稱、會長、同盟 | `Swordman Clan` | 劍之代理公會 |
| 公會職位的預設名稱 | `GuildMaster`、`Newbie`、`Position 7` | 公會會長、新進成員、職位 7。會長自己取的名稱不動 |
| 系統寄的信 | `<MSG>2949</MSG>` | msgstringtable 的那一列 |
| 成就獎勵的信 | `Achievement Reward Mail` | 成就獎勵 |

目標不是特定怪物時，伺服器送的怪物編號不是 0，而是波利的 1002，因為 0 在官方 client 會顯示成 Novice（rAthena `clif_quest_add` 的註解）。所以編號是 1002、名字卻不是 `Poring` 的，一律當成條件來翻（`server_words::any_monster`），`goal.mob_id` 也改成 0，任務視窗和外掛才不會寫成「波利」。只有全是小寫英文、數字和 `_`、`-`、`@` 的字才拿去查地圖名稱；`MapName` 寫的是地名就照原文顯示。

### 標籤

伺服器和資料表的文字會夾著標籤：對話用 `<NAVI>[卡普拉]<INFO>prontera,146,89,0,100,0,0</INFO></NAVI>`，聊天裡的道具連結用 `<ITEML>…</ITEML>`。有四個地方以前直接把標籤畫出來，2026-12-29 修好：

| 地方 | 現在 |
| --- | --- |
| 任務視窗、任務小視窗 | 只顯示標籤裡的名稱 |
| 裝備改造視窗的說明 | 同上 |
| 聊天、隊伍、公會頻道的 `<ITEML>` | 顯示道具名稱（`npc_markup.cpp` 的 `item_links`、`chat_line`） |
| 滑鼠移到道具上的提示框 | 去掉連結標籤（`item_tooltip.cpp` 的 `strip_links`） |

測試是 `ro_npc_markup_test` 和 `ro_item_tooltip_test`。翻譯表這一邊由 `twro_text_check.py` 比對標籤（[342 §10](342-twro-text-all.md#10-每一句都拿去查一次表2026-12-29)）。

副本、代理公會的名稱在 `tools/twro_text/tables/server_names.tsv`，用 `menu` 列。twRO 沒有開放的副本，名稱是照意思翻的（推論），例如「星座之塔」「懺悔之墓」。

### 地圖名稱

伺服器和資料表都用代號稱呼地圖（`prontera.gat`）。要畫到畫面上時一律經過 `ro_client/src/locale/map_titles.cpp`，依這個順序找名稱：

1. `ui_partials.tsv` 的 `map` 列，來自 twRO 的 `System/mapInfo.lub`。
2. `world_info.tsv` 的 `map` 列，來自 twRO 導航表。
3. `families()`：依代號開頭歸類，例如 `new_` 是新手修練場、`2009rwc` 是世界大賽競賽場。
4. 都沒有就顯示「未知的地區」。

`maps_athena.conf` 的 1265 張地圖，前三步依序找到 1101、43、74 張，剩 47 張是「未知的地區」。這 47 張（`ch1_*`、`vr_*`、`hem_*` 等）twRO 沒有，rAthena 的腳本也沒用到。第三類裡，twRO 的 `mapnametable.txt` 有同系列地圖的，用它的名稱；其餘照腳本的用途命名（推論）。

名稱太長時先拿掉首都前面的國名，「盧恩 米德加茲王國  首都普隆德拉」寫成「首都普隆德拉」。還是放不下，才從前面截斷，留下能分辨地圖的後半段，例如「…地下監獄2樓」。外掛叫 GPS 出發時只給代號，`Navigator::start` 會換成名稱，聊天框和外掛讀到的都是「GPS：出發，目的地 普隆德拉內部」這種句子。空間移動的選單只換顯示的字，回給伺服器的和給外掛讀的（`ClientHands::warp_menu`）仍是代號。導航視窗搜尋地圖時，中文名稱和代號都能輸入。

離線的地圖檢視器（`--map`）是開發工具，左上角仍顯示代號。

## 6. 伺服器程式裡的字

`map_msg.conf` 的訊息都有 `sys` 列，但寫在 `ro_server` 程式裡的句子容易漏。`tools/twro_text/server_text_scan.py` 掃 `ro_server/src`，取出會送到玩家眼前的字串（`Display`、`DisplayMessage`、`Announce` 等呼叫，以及 GM 指令模組的全部字串），逐句找翻譯表有沒有對應的列。

```powershell
python tools/twro_text/server_text_scan.py
python tools/twro_text/server_text_scan.py --rathena upstream/rathena   # 再加 GM 指令說明、副本名、代理公會名
```

頭上的名字另外查：畫面只認 `name` 列，同一句有 `sys` 列也沒用。MVP 死掉後留下的墓碑就漏在這裡，`map_msg.conf` 656 有 `sys` 列，名字卻一直顯示 `Tomb`（2026-12-29 補上）。現在程式拿 `map_msg.conf` 的字當名字時，沒有 `name` 列也算漏翻。

看過 858 個字串，缺的都補了，現在是 0。CTest：`ro_server_text`、`ro_server_text_selftest`。

| 新的翻譯檔 | 列數 | 內容 |
| --- | --- | --- |
| `sys_ro_server.tsv` | 53 | 寫在程式裡的訊息：`@exprate`、`@mapflag`、外掛指令、戰場離開通知 |
| `sys_atcommand_help.tsv` | 595 | `conf/atcommands.yml` 的 Help，就是 `@help`、`@go`、`@jobchange` 不加參數時的說明 |
| `server_names.tsv` | 46 | 副本、代理公會 |
| `say_branches.tsv` | 57 | 對話裡被 `if` 切開的句子。抽取工具看不出它們會連在一起，從遊玩記錄 `twro_text_missing.tsv` 找到 |
| `npc_names_clear.tsv` | 255 | 沒有圖的 NPC |
| `npc_names_hidden.tsv` | 219 | 沒有身體的 NPC |
| `npc_names_states.tsv` | 17 | 腳本後來才叫出來的 NPC |
| `npc_plates.tsv` | 51 | 拿錯隔壁 NPC 名牌的 NPC（見下），以及名牌只剩問號的 11 個 |

rAthena 有 30 份腳本夾著 EUC-KR 編碼的字，伺服器照原樣送出。抽取工具原本用 UTF-8 讀，讀不懂的位元組變成 U+FFFD，翻譯表裡有 259 列因此永遠對不上，玩家看到的是英文加問號。現在 `tools/twro_text/script_text.py` 和 `ro_core` 的 `readable_text` 用同一個規則：先當 UTF-8，不行就當 CP949，再不行當 Latin-1。這 259 列已照腳本補回原字，`test_script_text.py` 會擋下含 U+FFFD 的列。

### 頭上的名字拿錯

twRO 的導航表只有座標和中文名，所以工具照座標找 3 格內最近的一列。rAthena 有些 NPC 站在 twRO 沒有的位置，就拿到隔壁的名牌：郵筒寫「卡普拉傳送服務」，魔導戰甲管理員寫「碎片商人」。已載入的腳本裡有 62 個看得見的 NPC 是這樣。

現在 `build_twro_text.py` 的 `own_rows` 多看一步：最近的那一列如果屬於站得更近的另一個 NPC，就不用它，改用 `name` 列的譯名。兩列一樣近時，用沒有人要的那一列。旁邊沒有別的 NPC、但那一列明顯是別的東西（佈告欄、教室門牌、附魔機、遊蕩的幽靈）的 18 個，寫在 `tables/npc_plates.tsv`，這份優先。測試是 CTest `ro_npc_plates_selftest`。

判斷依據是腳本的座標、同格的 twRO 列和 NPC 自己的台詞。例如 `moc_para01` 的四位管理員，twRO 叫艾蜜、涂崙、米賀爾、皮凱伊，rAthena 的 Thorn 剛好站在 twRO 米賀爾的格子上，發音對得上的是涂崙。同一格就是 twRO 的名稱，即使和對話裡的稱呼不同也不改（例如智者助理和智者楓）。連帶改了 66 列對話，說話的人原本也寫成隔壁 NPC 的名字。

`波克斯特婆婆`、`文治`、`哈洛蘇`、`發明家 賈克斯`、`古物守護者` 是自己取的，twRO 沒有對應的列。

twRO 的導航表有 13 列名稱在製作時掉了字，只剩「?????」。其中 11 個 NPC 會站在畫面上，名稱照腳本的英文名補進 `npc_plates.tsv`，例如杜爾（Dew）、拉馮泰（Laponte）、調查員。導航視窗的清單由 `build_world_info.py` 的 `NAVI_NAMES` 補，其他只有問號的 NPC 列不放進清單。英文原本就叫 `???` 的 NPC 照舊。

刻意留英文的，在翻譯檔裡標 `{keep}`：

- 玩家必須照打的字：吟遊詩人轉職的歌詞、魅影追蹤者任務的暗號。其他要打字的地方都可以打中文（[341](341-twro-text.md)「玩家要打字回答的地方」）。
- GM 指令的參數值：`reset`、`party`、地圖旗標名稱。伺服器只認英文。
- 劇情裡虛構的語言、ATK 和 INT 這類能力值縮寫。

## 7. 用語

| 用 | 不用 | 依據 |
| --- | --- | --- |
| 悄悄話 | 密語、私訊 | twRO msgstringtable |
| 代理公會 | 氏族 | twRO 的 NPC「代理公會助手」 |
| 初學者、服事、祭司、十字斬首者 | 自己翻的職業名 | `locale/job_titles.cpp`，取自 msgstringtable 1629～1687 |
| 〈職業〉（小孩） | Baby 〈職業〉 | 沒有官方字，加註在後面 |
| 魔物、人類系、中型、念力屬性 | 怪物種族的英文 | twRO 物品說明 |
| 米德加爾特大陸 | 米德加茲 | twRO 地圖名「米德加爾特聯盟營區」 |

可以留在畫面上的英文是 twRO 自己也用的：HP、SP、AP、Base、Job、Lv、Zeny、NPC、MVP、Boss、MISS，能力值縮寫，以及鍵盤上印的字。完整清單和理由在 `client_text_ok.tsv` 的 `word` 列。

## 8. 更新玩家手上的版本

只換 `ro_client.exe` 不夠，`data/tables/twro_text.tsv` 也要重產，指令見 [tools/twro_text](../../../tools/twro_text/README.md)。

## 9. 實測

2026-12-29 在測試伺服器（7910）用兩隻角色開 client，截圖後逐張看過。

| 看過，全中文 | 內容 |
| --- | --- |
| 登入前 | 登入畫面、角色選擇（含角色所在地圖） |
| 視窗 | 背包、道具說明、裝備、能力值、技能、技能說明、隊伍（空的和有隊員的）、好友、公會（空的和有內容的）、任務（空的和有兩個任務的）、成就、巨集、表情、指令說明、設定、選項、快捷鍵設定、手推車、生命體和它的技能、寵物、傭兵、銀行、代理公會、建立聊天室、世界地圖 |
| 買賣和倉庫 | 道具商人的購買與賣出、以物易物、倉庫（空的和放了道具的） |
| 兩隻角色之間 | 交易（邀請、放物品、完成）、郵件（列表、寫信、附加物品、讀信、領取）、公會邀請、組隊邀請、隊伍設定 |
| 製作和強化 | 鍛造（鐵鎚和熔爐的清單、附加材料、成功與失敗）、精煉（成功、進行中、失敗損毀）、裝備等級強化（成功、失敗損毀） |
| 副本和同伴 | 過去的克雷斯特漢姆古城：福金的預約對話、記憶迷宮視窗、關閉副本的確認；火精靈頭上的「阿格尼」 |
| 物品比較 | 點右鍵的道具說明，和旁邊的「物品比較」 |
| 外掛 | ro-agent 執行中的面板和方案清單；沒有用 `--plugin-policy` 時的外掛視窗，三個分頁和缺少權限的訊息 |
| 遊戲中 | 斷線與重新連線的提示、進圖橫幅、小地圖下方的地名、`/where`、登入公告、免費傳送師三層選單、吟遊詩人對話、`ba_maison` 的 NPC 名稱 |

公會視窗沒有分頁，資訊、成員和技能都在同一頁。

武器的隨機屬性原本只寫「隨機屬性 5 項」，現在逐項寫出名稱和數值，例如「ATK + 12」、「MATK + 5%」。名稱來自 twRO 的 `addrandomoptionnametable.lub`，存成 `ui_partials.tsv` 的 `option` 列，共 253 列。滑鼠提示框、道具說明、物品比較三處在 7910 上看過；露天商店和郵件用同一段程式，只跑過單元測試，沒有開畫面看。

同一天的最後一輪，用補完的翻譯表再開一次 client：

- 任務視窗：給了 8 個任務，標題都是中文；內容原本帶 `<NAVI>` 標籤的，畫面上只剩地名和人名。
- 沒有身體的 NPC：普隆德拉的「通緝令」、伊甸園市集的「[天地樹的祝福]」「[奇異植物]」。
- 哎喲泰雅迷宮的 `AyoFootprint1` 就在角色旁邊，畫面上沒有寫出來。
- 聊天框裡的道具連結只跑過單元測試，沒有在畫面上看到實例。

拍賣和組隊招募（booking）這兩個視窗不做，不是漏掉：

- 拍賣：官方從 2014-11-12 的 client 起就拿掉了，rAthena 的 `conf/battle/feature.conf` 這樣寫，預設也是 `feature.auction: off`。這個 client 對應的是 2026-02-19 版，`ro_server` 也刻意不做（[426](../../4-status/42-coverage/426-rathena-diff.md)）。
- 組隊招募：舊的 booking 封包（0x0802 起）已經被「冒險者公會」取代（Hercules `packets.h` 的 0x0AE6、0x0AF8）。招募清單要靠另外的網頁服務寫進資料表 `party_bookings`，伺服器只處理加入。`ro_server` 沒有這項服務（`Social/PartyService.cs` 的註解），client 沒有任何按鈕會開出這個視窗，所以畫面上看不到缺字。

任務 NPC 頭上的「Quest」泡泡是遊戲原本的圖，沒有改。

實測時看到、已經修掉的問題：道具說明的斷行、技能提示框超出畫面、技能說明裡的「_」（以上見 §2 斷行）、對話裡的 `^i[1001583]`、精煉視窗標題列寫著 GM 指令 `@refineui`，還有 19 個 NPC 頭上的名字和對話裡的名字不同（例如吞卡龍、對話裡寫頓卡隆），對話改成用 twRO 頭上的名字。

第二輪看視窗時又修掉這些：

- 數量框開在背包左邊 40 px，背包靠左時整個標題和數字都在畫面外。公會、好友、隊伍視窗跟著人數變長，會超出畫面下緣。現在畫之前都會移回畫面內，公會和好友超過 16 列就捲動（[334 §1](../33-ui/334-scrollbar.md)）。
- 數量框寫「最多 5000000」，實際最多只送出 1,000,000。交易放 Zeny 和露天商店定價都受影響，現在照寫的上限送。
- 外掛叫 GPS 出發時，聊天框寫「GPS：出發，目的地 prt_in」，改成地圖名稱。
- 小地圖旁的「Agent」按鈕改成「助手」。
- 普隆德拉的地名在小地圖下方寫成「…米德加茲王國  首都普隆德拉」，改成「首都普隆德拉」。
