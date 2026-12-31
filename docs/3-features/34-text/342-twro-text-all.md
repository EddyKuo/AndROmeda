# 342 twRO 中文：對話視窗以外的文字

> 2026-12-29 補上沒有圖的 NPC、`ro_server` 程式裡的訊息和 GM 指令說明，見 [344 §5、§6](344-client-text.md)。

> 2026-12-08。前三輪見 [341-twro-text.md](341-twro-text.md)，那三輪只處理 NPC 對話視窗（`mes`）、選單，以及跟 twRO 座標對得上的 NPC 與怪物名。這一輪補上伺服器送出的其他英文。

## 1. 為什麼還有英文

實際玩的時候，還有四類文字是英文：

| 類別 | 從哪裡來 | client 收到的封包 | 數量 |
| --- | --- | --- | --- |
| NPC 頭上的話、廣播、聊天框訊息 | 腳本的 `npctalk`、`unittalk`、`mapannounce`、`announce`、`areaannounce`、`dispbottom`、`message`、`showscript`，以及 `waitingroom` 的聊天室標題 | 0x008d、0x008e、0x009a、0x01c3、0x02c1（`Online::on_zc_notify_chat`），聊天室標題走 `on_zc_room_newentry` | 9,306 句 |
| map-server 自己的系統訊息 | `upstream/rathena/conf/msg_conf/map_msg.conf` | 同上 | 1,263 條 |
| NPC 名稱 | 伺服器上看得到的 NPC 有 3,944 個，座標或地圖跟 twRO 的 `navi_npc_tw.lub` 對不上（例如複製出來的副本地圖），只能用英文名查 | unit 出現的封包 | 1,102 個名稱 |
| 怪物名稱 | 副本、活動、競技場、轉職考試生出的怪物，twRO 的 `navi_mob_tw.lub` 沒有它們的 ID | 同上 | 665 隻 |

rathena 本身有多語系功能，但 `LANG_ENABLE` 是編譯期開關（`upstream/rathena/src/common/msg_conf.hpp`，預設 0），而且它附的 `map_msg_chn.conf` 是簡體中文、只有 1,064 條（英文 1,278 條）。這一輪沒有改伺服器，只把 `map_msg_chn.conf` 當翻譯參考。

## 2. client 這邊的改動

`ro_client/src/locale/twro_text.hpp`、`twro_text.cpp` 加了三種列：

- `name<TAB>英文<TAB>中文`：NPC 名只用英文名查。查表順序是 twRO 的地圖＋座標＋名稱，對不上才用 `name` 列。
- `talk<TAB>英文<TAB>中文`、`sys<TAB>英文<TAB>中文`：比對方式跟對話的 `say` 列一樣，`{*}` 依序填入。
- `TwroText::chat()`：聊天行如果是「名字 : 內容」（`npctalk` 的格式），在第一個「 : 」切開，名字和內容分開翻。

`ro_client/src/net/online_chat.cpp` 把每一行聊天、廣播和 NPC 聊天室標題送進 `chat()`，但自己說的話不翻。玩家打的字查不到表，會原樣顯示。

怪物名沒有新增列種類。`tools/twro_text/build_twro_text.py` 讀 `mobname<TAB>ID<TAB>英文<TAB>中文`，在 twRO 沒有這個 ID 時，轉成一般的 `mob` 列。

單元測試在 `ro_client/tests/twro_text_test.cpp`（名稱、npctalk 兩半、廣播、系統訊息帶欄位）。

## 3. 工具

| 工具 | 做什麼 |
| --- | --- |
| `tools/twro_text/twro_text_gaps.py` | 依 `npc/re/scripts_main.conf`（含 `npc:`、`import:`、`delnpc:`）和 `server/npc/*.txt` 列出伺服器實際載入的腳本，統計還是英文的 NPC 名、怪物、talk 句子，寫到 `build/twro_gaps/` |
| `tools/twro_text/twro_text_prepare.py` | 產生待翻檔（見下），並寫翻譯用的參考資料。重跑時，已經翻好的列會保留 |
| `tools/twro_text/extract_npc_text.py` 的 `extract_talk()` | 從腳本抽出上面那九種指令的文字；`sprintf("…%s…", …)` 的 `%s`、`%d` 換成 `{*}` |
| `tools/twro_text/twro_text_fill.py` | 把「英文<TAB>中文」對照檔填進待翻檔。翻譯者不直接編輯 TSV，英文 key 就不會被改壞 |
| `tools/twro_text/twro_text_check.py` | 檢查每一列：`{*}` 數量、`^RRGGBB` 色碼數量、有沒有留英文、有沒有常見簡體字；`--strict` 時空白也算錯 |

`twro_text_prepare.py` 寫出的待翻檔（都在 `tools/twro_text/tables/`）：

| 檔案 | 列數 |
| --- | --- |
| `talk_01.tsv`～`talk_14.tsv` | 9,306（每檔 700 列，各檔不重複） |
| `sys_map_msg.tsv` | 1,263（printf 欄位換成 `{*}`，`%%` 換成 `%`） |
| `npc_names.tsv` | 1,102 |
| `mob_names.tsv` | 665 |

參考資料（`build/twro_gaps/`，不進 git）：

- `map_msg_ref.tsv`：每條系統訊息的編號、英文模板、rathena 的簡中譯文。
- `npc_names_context.tsv`：每個名稱的 NPC 數、地圖、外觀、來源腳本，以及 twRO 表裡同英文名 NPC 的中文名。
- `mob_names_context.tsv`：ID、AegisName、等級、出現地圖、twRO 卡片名（由 `mob_db.yml` 的掉落卡片對到 `appearance_db.json` 的道具名）、腳本給的名字、twRO 同英文名怪物的中文名。
- `mapnametable.txt`：從 `data.grf` 抽出的 `data/mapnametable.txt`，轉成 UTF-8，是官方地名的來源。

## 4. 翻譯流程

用 Claude Code 的 Workflow 跑多個 agent，翻譯用 Sonnet，審查用 Opus。

### 4.1 第一輪 workflow（37 個 agent）

1. **翻譯**：18 個單位，各由一個 Sonnet agent 處理：14 個 talk 檔、`sys_map_msg.tsv`、`npc_names.tsv`、`mob_names.tsv`（當時 207 隻），以及舊檔裡 `twro_text_check.py` 報「left in English」的 362 列。
2. **逐檔審查**：每個單位翻完，由一個 Opus agent 逐列審，直接修正。
3. **一致性審查**：最後一個 Opus agent 跨全部 217 個檔，統一同一個名字的寫法。

給 agent 的規則重點：

- 繁體中文、台灣用語、全形標點。
- `{*}` 的數量和順序要跟英文一樣，因為 client 依序填入。需要時改句型配合。
- 名稱的依據依序為：
  1. twRO 官方資料：`build/twro_text.tsv` 的 npc／mob 列、`mapnametable.txt`、`appearance_db.json` 的道具與技能名、`build/quest_db.tsv`
  2. 既有對話的譯法
  3. 網路（twRO 官網、巴哈姆特 RO 板、RO 資料庫網站）
  4. 自己翻，並在回報裡列出
- 刻意保留英文的列寫 `{keep}`，例如腳本自創的語言、玩家必須照打的英文、字母重組題。`build_twro_text.py` 不會把這些列放進表。
- 一律用 `twro_text_fill.py` 填，最後跑 `twro_text_check.py --strict`，結果要是 0 problems、0 empty。

結果：

| 單位 | 列數 | 審查改了幾列 |
| --- | --- | --- |
| talk_01～talk_14 | 9,306 | 3,476 |
| sys_map_msg | 1,263（5 列 `{keep}`） | 118 |
| npc_names | 1,102（7 列 `{keep}`） | 87 |
| mob_names | 207 | 33 |
| 舊檔的英文列 | 362（358 列改成 `{keep}`，4 列翻成中文） | 7 |
| 一致性審查（跨 217 檔） | — | 舊檔中文欄 2,125 列 |

逐檔審查修的主要問題：

- `{*}` 順序錯了。例如攻城廣播把公會名和玩家名對調；系統訊息照 `upstream/rathena/src/map/atcommand.cpp` 的參數順序核對過。
- 名稱沒用官方寫法。例如 Airship 飛行船→飛空艇、Okolnir 歐寇尼爾→奧克尼勒、Geffenia 吉芬尼亞→葛帔尼亞，依據是 `mapnametable.txt`。
- 怪物名沒有冠詞頭。rathena 的冠軍怪 C1～C5 改用 twRO 的前綴：迅捷、雄壯、菁英、憤怒、狡猾。
- 錯譯。例如競技場的 Helper 原本翻成「新婚服務人員」，改為「小幫手」。

一致性審查做的事：

- 依 twRO 裝備說明（`build/ui_partials.tsv` 的「可裝備職業」行）統一職業名，共 460 列。例如：
  - 初心者→初學者（官方說明裡「初學者」出現 734 次、「初心者」6 次）
  - 詩人→吟遊詩人
  - 武僧→武道家
  - 悲憫之子→悟靈士
  - 元素使→妖術師
  - 大法師→咒術士
- 把各檔審查者標出的同名不同譯改成同一種，共 1,251 列。例如 Newoz、Airship、Runane、Bakonawa。
- 說話者標籤、`npctalk` 的「名字 : 」和 `npc_names.tsv` 互相對齊，共 43 列。
- 半形的 `???` 遮名改成全形「？？？」，共 368 列。

### 4.2 第二輪 workflow：腳本指令生出的怪物

第一輪只收了腳本開頭 `map,x,y monster` 那種 spawn 列。一致性審查發現 2996 Celine Kimi 沒有中文，因為它是副本腳本用 `monster` 指令生出來的（`upstream/rathena/npc/re/instances/HorrorToyFactory.txt:1071`）。`twro_text_prepare.py` 改成也掃 `monster`、`areamonster` 指令後，多出 458 隻，其中 192 隻有英文名相同的 twRO 怪物可以沿用。這 458 列由一個 Sonnet agent 翻譯，再由一個 Opus agent 審查。

結果：458 列全部翻完。Opus 審查改了 12 列，例如：

- 1542 是 1492 元靈武士的召喚版，原本自翻成「詠唱武士」，改回「元靈武士」。
- 1546、1547 的兩種犬妖對調了，改照 1134 榔頭犬妖、1135 刺錘犬妖。
- 2375、2376 改成本尊 1921、1919 的官方名。

### 4.3 第三輪 workflow：怪物名上網核對

`mob_names.tsv` 有 345 隻怪物的名稱不是直接沿用 twRO 卡片名或同名怪物，而是照對話譯法或自己翻的。清單放在 `build/twro_gaps/mob_names_verify.tsv`。

1. **查證**：分成 4 批，每批由一個 Sonnet agent 上網查，只回報、不改檔。主要來源是 divine-pride 的怪物頁（`https://www.divine-pride.net/database/monster/<id>`，有 twRO 欄位）。
2. **寫入**：一個 Opus agent 逐筆打開來源，確認是同一隻怪物、繁體中文，才寫進表。

結果：

| 結果 | 隻數 |
| --- | --- |
| 改成 twRO 官方名 | 237 |
| 來源確認原譯正確 | 87 |
| 查不到，維持原譯 | 14 |

改動的例子：

- 1592 幫派份子→流氓
- 1951～1954 水晶→天使彩蛋
- 2415～2427 騎士 賽依連等→闇●騎士等
- 2943 冰地雷→寒冰麻仁

1959 Thorn of Recovery 官方寫成簡體字「恢复藤蔓」，所以沒有改，仍是「治癒荊棘」。

**怪物名改了，對話裡的稱呼沒有跟著改。** twRO 自己就有兩套名稱：怪物表用怪物名，任務文字（`build/quest_db.tsv`）和 NPC 表用人物名。例如：

- 2031 的怪物名是「蒲公英幹部」，同一個人在 NPC 表和任務裡叫「丹達倫」。
- 2022 的怪物名是「尼德豪克的影子」，任務裡寫「尼德霍格」。
- 1875 的怪物名是「特里斯坦三世」，任務裡寫「特力斯坦」。

所以對話繼續照任務文字的寫法。

### 4.4 我另外處理的

- **序數**：無盡之塔的樓層、賓果號碼用 `F_GetNumSuffix`（`upstream/rathena/npc/other/Global_Functions.txt:606`）產生「26th」這種字串，填進「第 {*} 層」會變成「第 26th 層」。`terms_fills.tsv` 加了 1st～255th 對應到數字的 term 列。後綴照 rathena 的寫法，只有 11、12、13 本身算例外，所以是「111st」。
- **抽查**：agent 交回的檔，英文欄和 git 上一版逐列比對，0 列被改動。也抽查官方名的依據，例如「歷史學家三屁特」確實是 `navi_npc_tw.lub` 裡 dali02 的 NPC 名。
- **實機抽查**：用 `dist/ro_client.exe` 和控制介面（[214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md)）以 skilltest1 登入普隆德拉，下 `@baselvl 1`、`@baselvl -1`、`@go 0`。聊天框顯示「基本等級已提升。」「基本等級已降低。」「已傳送。」，周圍 NPC 名也是中文。測試後等級已調回原值。NPC 頭上的話和副本怪物名沒有在實機上看過，只靠單元測試和表格檢查。
- **人名分隔點統一成「．」**（使用者 2026-12-08 要求）：原本 `·`、`‧`、`．` 三種混用。twRO 官方資料以「．」最多，任務文字 112 處、道具說明 236 處，`‧` 和 `·` 加起來約 60 處。所以把中文欄裡兩個中文字之間的 `·`、`‧` 都換成「．」，共 1,374 處；另外有 2 個夾英文字母的名字（史蒂芬．J．E．沃爾夫、茱莉．E．德爾芙）手動改。
- **舊文件更正**：[341-twro-text.md](341-twro-text.md) §7 的三轉職業名原本寫「大法師、元素使、浪跡舞者」，改成官方的咒術士、妖術師、浪姬舞者。

## 5. 重新產生與檢查

```sh
python tools/twro_text/twro_text_gaps.py --rathena upstream/rathena --table build/twro_text.tsv --custom server/npc --out build/twro_gaps
python tools/twro_text/twro_text_prepare.py --rathena upstream/rathena --table build/twro_text.tsv \
  --appearance build/appearance_db.json --gaps build/twro_gaps --custom server/npc
python tools/twro_text/twro_text_check.py --strict tools/twro_text/tables/talk_*.tsv tools/twro_text/tables/sys_map_msg.tsv \
  tools/twro_text/tables/npc_names.tsv tools/twro_text/tables/mob_names.tsv
python tools/twro_text/build_twro_text.py --lub-tool "$PWD/build/tools/Release/ro_lub_dump.exe" \
  --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena --appearance build/appearance_db.json --out build/twro_text.tsv
cp build/twro_text.tsv dist/      # cmake --install 不會複製這份表
```

腳本更新後重跑 `twro_text_prepare.py`，只會多出新的英文列（中文欄空白），翻好再跑 `twro_text_check.py`。

## 6. 還沒定案的

目前的選擇和理由：

- **沒有官方寫法、取多數的名字**（使用者 2026-12-08 同意）：Croix 克洛伊、Valkyrie 巴基力、Gergath 傑爾高斯、Koshei 不死之神科雪伊。
- **官方和慣用不同，兩種都還在用**：Ebel（艾貝爾／官方艾貝樂）、Vincent（文森特／官方賓珊特）、Minstrel（舊的搞笑藝人／三轉的宮廷樂師）。
- **泛稱刻意保留多種寫法**，因為 twRO 自己的 NPC 表就不一致：Guard 警衛／警備兵／守衛、Tourist 旅行家／觀光客／旅客。
- **可能是不同人物、沒有合併**：Allen 艾倫／亞倫、Margaret 瑪格麗特／瑪格蕾、Louis 路易斯／路易。
- **`Bingo` 是「賓果」，`BINGO` 是「賓果連線」**：`hugel_bingo.txt:472` 比對玩家打的 `"Bingo"`，另一個活動比對 `"BINGO"`。client 會把中文換回英文，兩個中文要分得開（[341](341-twro-text.md)「玩家要打字回答的地方」）。

## 7. 跟伺服器的關係，以及其他做法

翻譯全部在 client 端完成，沒有改 rathena 的資料庫、腳本或設定。伺服器照舊送英文，`ro_client` 收到後才查 `twro_text.tsv` 換成中文（`ro_client/src/locale/twro_text.cpp`）。所以：

- 換一個 client（例如官方 exe 或 roBrowser），看到的還是英文。
- 玩家角色名、公會名、玩家打的字不受影響，因為查不到表就原樣顯示。
- rathena 更新腳本後，新的或改過的句子會變回英文，要重跑 `twro_text_prepare.py` 補翻。

伺服器端的翻譯方式有三種：

1. **直接把腳本翻成中文**：把 `npc/` 底下的英文字串改成中文。之後跟 rathena 合併更新會一直衝突。
2. **rathena 的多語系**：只涵蓋 map-server 系統訊息（`conf/msg_conf/map_msg_*.conf`），玩家用 `@langtype` 切換（`upstream/rathena/doc/atcommands.txt:1259`）。要先在 `upstream/rathena/src/common/msg_conf.hpp` 打開 `LANG_ENABLE` 並重新編譯。NPC 腳本不在範圍內。
3. **Hercules 的腳本翻譯**：用 `--generate-translations` 匯出腳本字串，翻成 .po 檔，再由 `db/translations.conf` 載入。`upstream/Hercules/conf/map/map-server.conf` 的 `default_language` 是找不到翻譯時的備用語言。腳本和系統訊息都能翻，而且每個玩家可以用不同語言。

官方伺服器（twRO）的原始碼沒有公開。推論：官方的 NPC 腳本和伺服器訊息本身就是中文，伺服器直接送中文；client 端自己的介面文字放在 GRF 的 `msgstringtable.txt` 這類檔案。

這個專案選 client 端做，是為了不改 rathena、保持跟上游同步，而且 twRO 的官方名稱表（`navi_*_tw.lub`、`mapnametable.txt`）本來就在 client 的 GRF 裡。

## 8. 覆蓋率與查漏紀錄

> 這一節的 0 只代表「寫在 `mes` 後面的字都有對應的列」，不代表畫面上沒有英文。後來又找到兩批漏的，見 §9 和 §10。

**靜態統計**（2026-12-08，`twro_text_gaps.py --mapnames build/twro_gaps/mapnametable.txt`）：伺服器載入的 837 個腳本裡，以下全部是 0。

| 項目 | 結果 |
| --- | --- |
| 看得到但沒有中文名的 NPC（twRO 的 1,228 張地圖上，以及全部地圖） | 0 |
| 生出來但沒有中文名的怪物（1,135 種） | 0 |
| 沒有對應翻譯的 talk 句子 | 0 |
| 中文欄空白的列 | 0 |

最後補的幾類：

- 7 個代號型 NPC 名標成 `{keep}`，照原文顯示：實驗體「Type_**Gren」、機器人「SWT_8309」、競技場與轉職考試的內部 NPC。
- 21 句 talk 也是 `{keep}`：`quests_17_2.txt` 機器人的韓文編碼表情符號，以及「Hello, World!」這類程式梗。

`--mapnames` 會分開統計 twRO 地圖上的內容。twRO 沒有的地圖和內容不必翻（使用者 2026-12-08 確認），但目前兩邊都已經是 0。

**靜態統計抓不到的**：執行時才組出來的句子，例如腳本把變數和字串拼在一起。另外，rathena 送出的名稱最多 23 bytes（`NAME_LENGTH`，`upstream/rathena/src/common/mmo.hpp:154`），「Advanced Potion Merchant」會變成「Advanced Potion Merchan」，表裡查不到。`TwroText::add_row` 現在會把長名稱的前 23 bytes 也登記一份。

**查漏紀錄**：client 會把查不到的文字寫進 `twro_text_missing.tsv`：從 `dist/` 執行時在 `dist/logs/`，在 repo 裡用 `build/` 的表時在 `build/`。格式是「種類<TAB>英文<TAB>地圖或來源」，每句只記一次，重開 client 也會沿用已記過的。

| 種類 | 記錄時機 |
| --- | --- |
| `say` | NPC 對話視窗沒翻到的行（`npc_dialog.cpp`） |
| `menu` | 沒翻到的選項 |
| `chat` | 沒翻到的廣播、系統訊息、NPC 頭上的話。其他玩家說的話不記：0x008d 的發話者 ID 小於 100000000 時，視為玩家帳號 |
| `name` | 沒有中文名的 NPC（`online_units.cpp`） |
| `mob` | 沒有中文名的怪物，記成「ID 英文名」 |

只記含英文單字的行，也就是至少連續 3 個英文字母；純數字和表情符號不記。

玩一段時間後，把這個檔交給翻譯流程（§4），就能補上靜態統計漏掉的部分。實機用 skilltest1 在普隆德拉和摩洛克來回傳送，只記到上面那筆截斷名稱，修好後重跑是 0 筆。

這個檔案會一直累積，裡面有很多是舊版寫的，已經翻好了。看它之前先用現在的表重播一次（`ro_twro_text_replay`，§9.1）。2026-12-29 `dist/logs` 有 479 行，去掉已經是中文的（例如「斐揚洞穴 1樓（pay_dun00）」，只因為帶著地圖代號才被記下）和看不見的傳點代號，剩 34 行對話、27 個選項，重播後真正漏翻的只有墓碑的名字 `Tomb`（[344 §6](344-client-text.md)）。其他是角色自己的名字，還有空間移動清單的地圖檔名，那個清單由 `map_titles` 換成中文地名。同一天 17 個 client 跑了 15 分鐘，新記下的 60 行全部已經是中文。

## 9. 腳本拼出來的句子（2026-12-20）

使用者回報還有很多 NPC 對話是英文。§8 的靜態統計全是 0，因為它只看寫在 `mes` 後面的字面文字。實際漏掉的有這幾種：

| 原因 | 例子 | 修法 |
| --- | --- | --- |
| 文字先存進變數、傳給函式或用 `? :` 選，之後才說出來 | `.@menu$ = "Register for the Academy:…"` | `twro_text_parts.py` 抽出這些片段，翻在 `tables/zz_parts.tsv` |
| 句子裡填進物品名、怪物名 | `getitemname()`、`getmonsterinfo()` | `build_twro_text.py --appearance` 產生 `noun` 列（英文名→twRO 名） |
| 填進去的字只查 `term` 列 | 「Enter the Endless Tower」 | `TwroText::fill` 也查 `say`、`menu`、`noun` 和 NPC 名，並處理 `[名字]`、色碼、物品連結、前面的數量、複數 s |
| 一頁中間有一行只有變數，抽取時被略過，前後黏成一列 | `mes .@npc_name$;` | `extract_npc_text.py` 遇到這種行就切開 |
| `{*}` 跨行，吞掉上一行的說話者 | 「[Kafra Employee]」接「Kafra Services proudly…」 | `{*}` 只能落在同一行 |
| 從最長的列開始配，配完剩下幾行落單 | 旅館員工的「I hope you / enjoy your rest~」 | 改選留下英文最少的切法 |
| MVP 墓碑走對話視窗，文字卻在 `sys` 列 | 「Has met its demise」 | 對話行最後也查 `sys` 列 |

自己的角色名不翻（`TwroText::own_name`）。角色叫 Cardinal 時，`[Cardinal]` 照樣顯示 Cardinal，不會變成「樞機主教」。

### 9.1 用真的對話檢查

靜態統計看不到執行時的結果，所以改用伺服器的 NPC 爬行工具錄下對話，再用 client 的查表程式重播：

```sh
RO_CRAWL_TEXT=<資料夾> python ro_server/tools/gate/npc_coverage.py --work <工作資料夾> --db ro_twrotext --port-base 8400 --shards 8 --no-variants --no-click --party 0 --max-paths 8 --towns prontera,izlude,…
build/ro_client/Release/ro_twro_text_replay.exe build/twro_text.tsv left.tsv <資料夾>/said_*.tsv
```

`left.tsv` 列出還有英文的行，三欄是種類、伺服器送的原文、畫面上的樣子。

2026-12-20 的結果（城鎮和室內地圖的 235 個 NPC，1,205 頁不重複的對話。爬行沒有跑完 2,481 個 NPC 就停了）：

| 項目 | 舊表 | 新表 |
| --- | --- | --- |
| 還夾著英文的對話行 | 124 / 3,527 | 44 / 3,526 |
| 還夾著英文的選項 | 80 / 450 | 7 / 450 |

新表剩下的是 Zeny、DEX、BBQ、酒名、Zzz 這類刻意保留的字，以及測試角色的名字。

沒爬到的部分改用靜態方式補查：837 個腳本的每段台詞把變數代入數字後重播，共 99,306 段。跟原文一字不差的剩 419 種，列出來看過的前 70 種都是魔怒克語、巫布拉語這類虛構語言、暗號和代號。查一頁平均 0.4 毫秒。

實機用 `dist/ro_client.exe` 連測試伺服器，角色取名 Cardinal，跟學院接待員、艾爾貝塔卡普拉職員、初學者自動販賣機對話，文字和選項都是中文，`twro_text_missing.tsv` 沒有新增任何一行。

找新缺口的步驟：

```sh
python tools/twro_text/twro_text_parts.py --rathena upstream/rathena --custom server/npc --out parts.tsv --context ctx.tsv
```

`parts.tsv` 只列表裡沒有的片段。翻好後加進 `tables/zz_parts.tsv`，再照 §5 重建。

## 10. 每一句都拿去查一次表（2026-12-29）

使用者要求「有沒有翻譯到的英文也都翻譯完成」。前面的工具都在問「這句英文有沒有列」，問不出下面這些：

| 看不出來的原因 | 例子 | 修法 |
| --- | --- | --- |
| 函式的回傳值存進數字變數，抽取工具沒有往裡面看；也沒看 `instance_announce` | 佈告欄、副本裡的廣播，共 474 句 | `twro_text_parts.py` 兩種都看，翻在 `adven_boards.tsv`、`pieces.tsv` |
| 有列，但是被另一列更籠統的句型先配到 | 「`{*}` is …」吃掉專門的那一句，填進去的還是英文 | `build_twro_text.py` 的 `most_words_first`：字多的句型排前面，client 用第一個配得上的 |
| 答案先放在變數或陣列，之後才比對 | 24 個盧恩石名稱、拉赫的誓詞、五個咒語、德瓦他的許願 | 補進 `answers.tsv` |
| 中文裡夾著沒翻的字 | 選項寫「中文（English）」、同一種怪有兩個名字 | 逐列改掉 |

現在用 `twro_text_sweep.py` 檢查。它把伺服器載入的每一頁、每個選項都交給 client 自己的查表程式，再看出來的結果：

```sh
python tools/twro_text/twro_text_sweep.py --rathena upstream/rathena --table build/twro_text.tsv \
  --replay build/ro_client/Release/ro_twro_text_replay.exe --custom ro_server/data/import/npc
```

`--custom` 會把 ro_server 自己的中文腳本（傳送師、四轉、無限之塔加強、刻戒、符文工坊）也算進去。大約一分鐘。

2026-12-30 的結果：841 個腳本、90,135 頁、14,100 個選項、8,489 個選單。

- 還是英文的有 479 行對話和 18 個選項，全部看過，都不該翻：魔怒克、史波浪壯麗、汶巴拉的虛構語言，打呼聲 `Zzz`，`500 Zeny`、`MATK+2%`、座標，密碼和咒文，GM 才看得到的變數（`dts_warper.txt`）。
- 同一個選單裡有兩個選項顯示成一樣的字：0 個。有的話結束碼是 1，因為玩家分不出來該選哪個。

2026-12-30 之前加上 `--custom` 會多報 392 筆，都不是漏翻：

| 多報的 | 筆數 | 實際情形 | 現在的做法 |
| --- | --- | --- | --- |
| 傳送師的地圖代碼，例如 `prt_fild08` | 358 | 腳本拿來傳送用的陣列；畫面上的選項是另一串中文 | 在 `db/map_index.txt` 裡的代碼不算文字 |
| 無限之塔加強的道具效果，例如 `bonus bAspdRate,…` | 29 | 給伺服器執行的程式碼 | 有 `bonus…` 的不算文字 |
| 攻城廣播 3 句、困難地下水道的任務名稱 2 句 | 5 | 早就翻了，但登記在 `talk` 或 `menu`，檢查工具只拿 `say` 去問 | 從變數裡抓出來的片段，另一類有中文就算翻好 |

改完翻譯後要做的事：

1. `python tools/twro_text/twro_text_check.py tools/twro_text/tables`（ctest `ro_text_tables` 也會跑）。除了 `{*}` 和色碼，也比對標籤：`<NAVI>`、`<INFO>`、`<URL>`、`<B>`、`<FONT …>` 要和英文一樣，`<INFO>` 裡的地圖、座標、編號不能動。`<item name>` 這種要玩家自己填的字不算標籤，要翻。
2. 重建 `twro_text.tsv`，跑一次 `twro_text_sweep.py`。
3. 跑四支任務產生器的 `--check`：`build_agent_jobs.py`、`build_agent_eden_quests.py`、`build_agent_exp_quests.py`、`build_agent_skill_quests.py`。ro-agent 靠選項的文字認選項，而 `check_agent_data.py` 看不到 `build/` 裡的表變了。
