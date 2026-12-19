# 343 NPC 對話裡的 `<b>`、`<i>`、`<font>` 與連結標籤

分支 `fix/npc-markup`，2026-12-08。連結可以點是同一天在分支 `feature/packet-table-links-ci` 補上的，見 §5。

## 1. 問題

汽水販賣機（prontera 170,125，`upstream/rathena/npc/re/quests/juno_monster_society.txt:12`、`:25`）的中文對話直接顯示出 `<b>`、`<i>`、`<font color = DF0101>` 這些字。

英文原文本來就有這些標籤（同一檔案 `:16`、`:20`），twRO 翻譯也照樣保留，所以要改的是 client 怎麼顯示，翻譯不用動。twRO 表（`build/twro_text.tsv`）的中文欄裡，`<NAVI>` 有 223 處，`<font>` 191 處，`<b>` 53 處，`<item>` 7 處，`<url>` 5 處，`<tipbox>` 3 處，`<i>` 1 處。

roBrowserLegacy 的 NPC 對話框也只留下 `<font>`、`<i>`、`<b>` 三種（`upstream/roBrowserLegacy/src/Utils/HtmlHelper.js:28`），`<NAVI>`、`<ITEM>` 則換成連結（`upstream/roBrowserLegacy/src/UI/Components/NpcBox/NpcBox.js`）。這裡只參考它的行為，沒有複製程式碼（GPL-3.0）。

## 2. 做法

新檔 `ro_client/src/ui/npc_markup.hpp/.cpp` 把一行拆成多段，每段有自己的顏色、粗體、斜體和字級。`NpcWindow`（`ro_client/src/ui/npc_dialog.cpp`）的換行、內文和選單選項都改用它。

| 寫法 | 顯示 |
| --- | --- |
| `^RRGGBB` | 換色；`^000000` 回到預設色（深色視窗上黑字會看不見） |
| `<b>…</b>` | 粗體：同一張字圖往右 1 px 再疊一次（高 DPI 副本依倍率疊） |
| `<i>…</i>` | 斜體：每列往右移「下方剩餘列數 ÷ 5」px，字圖跟著加寬 |
| `<font color = RRGGBB, size = N>` | 顏色與字級。N 是官方 12 px 框的字級，換算成本視窗的 14 px，再限制在 10–18 px，才放得進 19 px 的一列（推論：roBrowser 沒設字級，套用的是 12 px 預設） |
| `<NAVI>名稱<INFO>…</INFO></NAVI>` | 只顯示名稱，用導航連結色 |
| `<ITEM>`、`<ITEMLINK>`、`<URL>`、`<TIPBOX>` 同樣格式 | 只顯示名稱，用物品連結色 |

其他規則：

- 角括號裡不是上面這幾種標籤時，照原樣當文字。twRO 對話裡真的會出現 `<Alt + S>`、`<Zzz>`、`<STR+1, VIT+1, ...>` 這種字。
- 沒關上的標籤效果延續到行尾；多出來的結尾標籤直接丟掉。
- 關閉順序交錯時（表裡有 `<FONT SIZE = 14><B>…</FONT></B>`），關掉最近一個同名標籤，在它之後才開的標籤重新套用。
- 每段往右推進的距離是字寬（`TextRenderer::measure`），粗體再加 1 px。字圖左右各有 2 px 外框空間，舊程式用字圖寬度往前推，每段樣式字後面就多出一格空白（「來一杯␣清涼␣的」）。

## 3. 查表要保留 `<NAVI>`

以前 `client_update.cpp` 會在查 twRO 表之前，先用 `WorldInfoWindows::npc_line` 把 `<NAVI>` 拿掉。但表裡的英文欄本身帶著 `<NAVI>`（206 列），拿掉之後就對不上，那些行只能顯示英文，例如岩石鎮警長助理的「I've marked the location of the Inn」。現在 `npc_line` 只拿來登記導航連結，傳給對話視窗的那一行保留標籤。

腳本用 `F_Navi` 時，`<NAVI>[地點]<INFO>…</INFO></NAVI>` 是放在 `{*}` 裡（`upstream/rathena/npc/re/guides/navigation.txt:37`）。`TwroText::fill`（`ro_client/src/locale/twro_text.cpp`）現在只翻標籤裡的地名，標籤原樣保留。

## 4. 驗證

- `ro_npc_markup_test`（`ro_client/tests/npc_markup_test.cpp`）：汽水販賣機那一行、`^` 色碼、交錯的 `</FONT></B>`、`<Alt + S>` 等字面角括號、四種連結、字級換算、粗體與斜體的字圖寬度。另外把整份 twRO 表跑一遍：198,792 格中有 1,196 格含 `<`，解析完沒有任何一格留下標籤。
- `ro_twro_text_test` 加一條：`{*}` 抓到 `<NAVI>[Tool Shop]<INFO>…</INFO></NAVI>` 時，翻成 `<NAVI>[道具店]<INFO>…</INFO></NAVI>`。
- ctest 64/64，`--list-modules --check` 與 `--list-handlers --check` 都通過。
- 實測：`tools/mcp/scenarios/npc_markup_case.py`，帳號 skilltest1，24 項全過，結束後角色位置還原。三個 NPC 都照腳本自己的流程走到結束，最後按「關閉」送出 0x0146：
  - 汽水販賣機：兩頁對話之後腳本開商店並結束（0x0b7a、0x00b6），按 Esc 關商店（0x09d8），再按關閉。截圖上看得到斜體「清涼」、粗體物品名、紅色「脹氣」、藍色「暢通無阻」；第二頁是較小的紅字警語。
  - 普隆德拉解說員（prontera 154,187，`upstream/rathena/npc/re/guides/guides_prontera.txt:10`）：選 [ Tool Shop ]，畫面顯示「我幫你在小地圖上標出[道具店]的位置。」，地名用連結色，`twro_text_missing.tsv` 沒有新增這一行。之後選 Previous Menu、Cancel 結束。
  - 岩石鎮警長助理（harboro1 356,211，`upstream/rathena/npc/re/guides/guides_rockridge.txt:9`）：選 [Inn]，顯示「旅館的位置已經標在小地圖上了」。修正前這行是英文。之後選 Cancel. 結束。

## 5. 點連結（2026-12-08 補上）

原本「還沒做的」第一項是「連結只換顏色，點了沒有作用」，分支 `feature/packet-table-links-ci` 補上了。行為參考 roBrowserLegacy 的 `src/UI/Components/NpcBox/NpcBox.js`（點擊事件委派）和 `src/UI/Components/Navigation/Navigation.js` 的 `setNaviInfo`，只看行為，沒有複製程式碼。

### 5.1 點了會怎樣

| 連結 | 動作 | 依據 |
| --- | --- | --- |
| `<NAVI>名稱<INFO>map,x,y,…</INFO></NAVI>` | 打開導航視窗，從角色目前的位置排路線到 map 的 (x, y)，目的地名稱用連結文字（去掉 `[ ]`）。導航視窗開著、目的地也一樣時再點一次，會把視窗關掉 | NpcBox.js `.navi-link` → `Navigation.setNaviInfo`，只讀 INFO 的前三段；同一個 `naviInfo` 再點就 `hide()` |
| `<ITEM>`、`<ITEMLINK>` `名稱<INFO>物品 ID</INFO>` | 打開物品說明視窗（`ItemInfoWindow`），當作已鑑定；同一個 ID 再點一次就關掉 | NpcBox.js `.item-link` → `ItemInfo.setItem({ITID, IsIdentified: true})`；`ItemInfo.uid` 相同時 `remove()` |
| `<URL>名稱<INFO>網址,寬,高</INFO></URL>` | 把網址複製到剪貼簿，聊天框顯示「網址已複製到剪貼簿：…」（複製失敗時只顯示網址）。不會自動開瀏覽器。INFO 最後兩個數字是官方 client 網頁視窗的大小，會先去掉 | 自己的決定。roBrowser 的 NpcBox 沒有處理 URL；腳本裡的網址也不該讓 client 直接打開 |
| `<TIPBOX>名稱<INFO>編號</INFO></TIPBOX>` | 沒有反應，也不算可點的地方（游標不變成按鈕） | client 沒有提示資料（tipbox 編號對應的內容），roBrowser 也沒有處理 |

INFO 讀不出來時不會有任何反應：NAVI 少於三段或座標不是數字、ITEM 的 ID 不是正整數、URL 是空的。

### 5.2 怎麼做的

- `npc_markup::parse`（`ro_client/src/ui/npc_markup.cpp`）在連結那一段的 `Piece` 加上 `Link`（種類和 INFO 原文）。相鄰兩個連結就算顏色一樣，INFO 不同也不會併成一段。
- 換行從 `NpcWindow::image` 搬到 `npc_markup::wrap`，`npc_markup::link_boxes` 依同一個字寬函式算出每段連結文字在視窗裡的範圍。一段連結文字被換到兩列時，兩列各有一個框，指向同一個連結。
- `NpcWindow`（`ro_client/src/ui/npc_dialog.cpp`）畫的時候把框存起來，`pick()` 點到框裡時回傳 `Part::link` 和連結編號。點擊交給 `ClientApp::npc_link`（`ro_client/src/app/client_actions.cpp`）：NAVI 呼叫 `WorldInfoWindows::navigate_link`，ITEM 呼叫 `PartialsWindows::toggle_item_info`，URL 用 `SDL_SetClipboardText`。
- 滑鼠移到連結上時游標變成按鈕（`client_stack.cpp`，和下一步、關閉按鈕一樣）。
- 控制介面的 `state` 多了 `npc_links`：每個可點連結的文字、種類、INFO 和點擊座標（`ro_client/src/app/client_control.cpp`）。

順便修了一個顯示問題：連結文字本身帶 `^RRGGBB` 時（twRO 表裡有 30 處，例如拉薩納原野的 `<NAVI>^4D4DFF[牧羊人]^000000<INFO>…`），以前會把色碼當字印出來，現在照色碼換色，`^000000` 回到連結色。

以前的 `WorldInfoWindows::npc_line` 仍然照舊，把對話裡的 NAVI 連結加進導航視窗的清單。

### 5.3 驗證

- `ro_npc_markup_test` 新增 `link_mapping`：各種連結的種類與 INFO、相鄰連結不合併、`navi_target`／`item_id`／`url_address`／`bare_label` 的讀法、哪些種類可點；用每 byte 10 px 的假字寬檢查框的位置（左右邊界不含）、捲動後只算顯示中的列、TIPBOX 沒有框、換列的連結有兩個框、連結文字裡的色碼、同一個連結中間換色仍只有一個框。
- ctest 全過，`--list-modules --check`、`--list-handlers --check` 都通過。
- 實測：`tools/mcp/scenarios/npc_links_case.py`，帳號 skilltest9，client 是安裝到乾淨資料夾 `<worktree>` 的 `ro_client.exe`（同時驗證 client 自己的封包長度表，[封包表](../../2-dev/21-client/213-packet-table.md) §7），23 項全過，截圖在 `<worktree>/`，都人工看過：
  - 普隆德拉解說員（prontera 154,187）選 [ Main Facilities ] → [ Tool Shop ]，對話出現連結色的「[道具店]」（`1_navi_page.png`）。`state.npc_links` 回報一個 navi 連結，INFO 是 `prontera,134,221,0,000,0`。點下去之後導航視窗打開，路線寫著「Tool Shop」、目的地 prontera (134, 221)，NPC 視窗還在（`2_navi_clicked.png`）。接著按下一步、選 Previous Menu、Cancel，收到 0x00b6 後按關閉送出 0x0146。最後用 `/navi stop` 和 `/navi` 停掉路線、關掉視窗。
  - `@warp pay_arche 44 118`，禮品包裝員（`upstream/rathena/npc/re/instances/WeekendDungeon.txt:120`）第二頁出現兩個 `<ITEM>` 連結 Minor Job Elixir（23143）和 Minor Growth Elixir（23142）（`3_item_page.png`）。點第一個打開物品說明視窗，有圖和說明（`4_item_clicked.png`）。物品視窗蓋住了連結，所以用它的關閉鈕關掉，再按下一步，選單選 Cancel，腳本說完「Come back whenever…」後收到 0x00b6，按關閉送出 0x0146（`5b_clerk_close.png`）。
  - 結束後 SkillTest9 的位置還原成 prt_fild10 205,128，沒有改其他資料。
- URL 沒有實測：附近沒有帶 `<URL>` 的 NPC（twRO 表裡的 5 處都在宅宅的說明對話）。剪貼簿和聊天行只用單元測試與程式碼檢查確認。

## 6. 還沒做的

- 字級只看 `<font size>`，`<font face>` 這類其他屬性直接忽略。
- TIPBOX 要等 client 有提示資料才能顯示內容。
