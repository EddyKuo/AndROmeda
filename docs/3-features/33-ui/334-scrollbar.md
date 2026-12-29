# 334 捲軸拖曳

分支 `fix/scrollbar-drag`，2026-12-08。使用者回報：滑鼠滾輪可以捲，捲軸卻拖不動。原因是每個視窗都自己畫一條細捲軸，但完全沒有處理滑鼠。這次改成和原版 client、roBrowserLegacy 一樣，可以拖捲軸，也可以點軌道翻頁。

## 1. 哪些視窗有捲軸

逐一看過有滾輪捲動的視窗，只有下面這幾個會畫捲軸，現在都能拖：

| 視窗 | 程式 | 捲軸 |
| --- | --- | --- |
| 背包、倉庫、手推車（同一個 `InventoryWindow`） | `ro_client/src/windows/inventory_window.cpp` | 格子右邊 2 px 的線 |
| 商店（NPC 商店、露天商店、收購商店、商店搜尋結果共用 `ShopWindow`） | `ro_client/src/windows/shop_window.cpp` | 清單右邊 3 px |
| 技能視窗清單頁 | `ro_client/src/windows/skill_window.cpp` | 4 px，含軌道底色 |
| 技能視窗技能樹頁 | 同上 | 4 px，含軌道底色；這頁放得下時不畫 |
| NPC 對話的選單（超過 10 項時，見 §7） | `ro_client/src/ui/npc_dialog.cpp` | 選項右邊 3 px，含軌道底色 |
| 公會（成員加技能超過 16 列時，2026-12-29 起） | `ro_client/src/windows/guild_window.cpp` | 清單右邊 2 px |
| 好友（超過 16 人時，2026-12-29 起） | `ro_client/src/windows/friend_window.cpp` | 清單右邊 2 px |

倉庫和手推車原本連滾輪都沒有接，這次一起補上。

下面這些視窗沒有畫捲軸，維持原樣：

| 視窗 | 怎麼捲 |
| --- | --- |
| 聊天框（`ui/chat_box.cpp`） | 只有滾輪 |
| 指令說明（`settings_window.cpp` 的 `CommandHelp`） | 滾輪與 ▲▼ 按鈕 |
| 任務視窗（`quest_window.cpp`） | 滾輪與 ▲▼ 按鈕 |
| 成就視窗（`achievement_window.cpp`） | 滾輪與 ▲▼ 按鈕 |
| 導航視窗（`world_map_window.cpp` 的 `NavigationWindow`） | 滾輪與 ▲▼ 按鈕 |
| 物品說明（`partials_ui.cpp`） | 滾輪與 ^ v 按鈕 |
| 密語框（`partials_ui.cpp`） | 只有滾輪 |
| 商店背包（`shops_inv_windows.cpp`）的商品清單與材料清單 | 只有滾輪，商品清單下方寫「1-10 / N」 |
| 書本（`equip_misc_windows.cpp`） | 滾輪翻頁 |
| 寄信／精煉、社群、圖形設定、記憶迷宮、商店附魔等 `ui::Panel` 視窗 | 滾輪只會被視窗吃掉，不會捲 |

## 2. 行為

依照 roBrowserLegacy `src/UI/Scrollbar.js`（GPL-3.0，只參考行為，程式是自己寫的）：

1. 在捲軸滑塊上按左鍵，再移動滑鼠，清單會跟著捲，滑塊停在按下時的相對位置（`thumb` 的 `pointermove`：`newThumbTop / maxThumbTop * maxScrollTop`）。在任何地方放開都會結束拖曳，滑鼠移出視窗也一樣（SDL3 按住滑鼠時會自動攔截游標）。拖曳期間不會移動視窗，也不會拿起物品。
2. 在滑塊上方或下方的軌道按一下，就往那個方向捲一頁，也就是顯示的列數（`track` 的 `mousedown`：`scrollTop -= / += clientHeight`）。按一下只捲一次，按住不會連續捲。
3. 點擊範圍 10 px 寬，以畫出來的線為中心。這個數字取自 Scrollbar.js 皮膚的 `width: 10`（dialscr 貼圖）。技能樹頁最右邊那欄的小「+」會畫到 x=289，所以那頁的點擊範圍從格子右緣（x=290）開始，到視窗邊框為止，共 9 px（推論：避免搶走「+」的點擊）。
4. 滑塊高度是顯示列數佔總列數的比例，最小值沿用各視窗原本的 12 或 16 px（Scrollbar.js 的 `min-height` 是 10 px）。
5. 滑鼠停在捲軸上時，游標會變成可點的手形（MouseMode.js `CLICKABLE_SELECTOR` 有列入捲軸）。

## 3. 程式

- `ro_client/src/ui/scroll_bar.{hpp,cpp}`：不用 GL 也不用 SDL 的 `ui::ScrollBar`。它負責：從軌道、總列數、顯示列數、第一列算出滑塊位置（`thumb_h`、`thumb_top`）；判斷一個點落在滑塊、上方軌道、下方軌道或外面（`part_at`）；拖曳時依滑鼠 y 與抓住的位置算出第一列（`first_for_drag`）；點軌道後的第一列（`first_for_page`）。滑塊位置和反推第一列都四捨五入，所以沒移動時放開，清單不會跳一列。
- 各視窗新增 `scroll_bar()`（視窗座標的捲軸）和 `scroll_to(first)`，畫捲軸也改用 `scroll_bar()`，畫的和點的一定是同一個位置。`scroll_to` 會把視窗標成需要重畫，所以拖曳時快取的視窗圖會跟著更新。
- `ro_client/src/app/client_scrollbars.cpp`：`ClientApp::scroll_bar_press`、`scroll_bar_motion`、`scroll_bar_release`。只有滑鼠下最上層的視窗會接到（`on_top`）。拖到一半視窗被關掉，或清單變短到放得下，拖曳就直接結束。
- `client_events.cpp` 只加了幾行：左鍵按下時（關閉鈕之後、其他視窗處理之前）先問捲軸；滑鼠移動時呼叫 `scroll_bar_motion`；左鍵放開時呼叫 `scroll_bar_release`；倉庫、手推車接上滾輪。

## 4. MCP 狀態

`state` 新增 `scrollbars` 欄位（[214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md) §3）。清單比一頁長的視窗各有一筆，鍵是視窗名稱（`inventory`、`storage`、`cart`、`shop`、`skill`、`npc`）：

```json
"inventory": {"track": [250, 222, 2, 204], "thumb": [250, 248, 2, 153], "hit": [246, 222, 10, 204],
              "total": 8, "shown": 6, "first": 1, "max_first": 2, "dragging": true}
```

三個矩形都是 `[x, y, w, h]` 邏輯像素，可以直接拿來點。`tools/mcp/ro_client_mcp.py` 的 `state` 也接受這個欄位。

## 5. 驗證

- `ro_scroll_bar_test`（`ro_client/tests/scroll_bar_test.cpp`）：滑塊大小與位置、10 px 點擊範圍的左右邊界、每一列從自己的滑塊位置都能反推回同一列、拖到很上面或很下面會停在頭尾、翻頁與頭尾的限制、一頁放得下時不作用、技能樹縮窄的點擊範圍。
- ctest 80/80 通過，`--list-modules --check` 和 `--list-handlers --check` 也都通過。
- 實測：`tools/mcp/scenarios/scrollbar_case.py`，只用 skilltest1，本機 rathena，39/39 通過。
  - 背包：用 `@item 701`～`754` 放 54 種雜物（其他頁 8 列），Alt+E 打開切到「其他」。在滑塊上 `down`，往下 `move` 兩次，清單跟著捲，滑塊停在滑鼠下（第一列 0→1）；再移到視窗外、軌道下方 40 px 並 `up`，捲到最後一頁（第一列 2），拖曳結束，視窗沒有移動，左上第一格的物品也換了。之後在滑塊上方點軌道，回到第一頁（2→0）。滾輪照樣能捲。
  - 技能視窗清單頁：11 個技能，同樣的拖曳與點軌道（0→1→2，再 2→0）。跆拳童子的技能樹一頁放得下，沒有捲軸，所以技能樹頁另外用 skilltest6（char 150014，Star Emperor 4239，樹狀頁共 5 列、一次顯示 4 列）測：`--user skilltest6 --char-id 150014 --steps skill`，21/21 通過。拖曳 0→1、拖到視窗外放開、點軌道 1→0 都正常，資料庫還原後和快照一致。截圖 `<tmp>/scrollbar_tree/skill_tree_*.png`。這次也修了腳本：原本中途只拖可移動範圍的三分之一，只能捲 1 列的清單會四捨五入回第 0 列，誤判成沒跟著動，改成拖到可移動範圍的 60%。
  - 商店：`@warp prontera 178 241`，點 Amatsu Trader#nin（rathena `npc/re/merchants/shops.txt:146`，18 項），按「購買」，拖曳 0→3→最後一頁 8，點軌道 8→0。按「取消」送出 CZ_NPC_TRADE_QUIT（`0x09d4`），視窗關閉。
  - 截圖每步一張（`bag_1_before.png`～`shop_4_track.png`），都看過：清單內容、滑塊位置都跟著變，游標停在捲軸上時是手形。
  - 結束後在離線狀態還原 skilltest1 的位置、背包（原本是空的）和技能，再和開始前的快照比對，完全一致（`report.json` 的 `restored_equal: true`）。

## 6. 沒做的

- 按住軌道不會連續翻頁，roBrowserLegacy 也是這樣。原版 client 按住時會不會連續翻頁，這次沒有查到資料，所以沒做。
- 沒有畫捲軸的視窗（§1 第二張表）還是只能用滾輪或按鈕，要拖的話得先幫它們畫捲軸。

## 7. NPC 選單捲動（2026-12-22）

分支 `fix/npc-menu-scroll`。使用者回報：普隆德拉南門外的免費傳送師點位太多，視窗拉不到下面，選不到後面的地點。

原因是 NPC 對話視窗會照選項數量往下長。傳送師的城鎮頁有 37 項，每項 22 px，光選單就有 814 px，比 720 px 的畫面還高。

改法：

- 選單最多同時顯示 10 列（`NpcWindow::menu_rows_shown`），超過就捲動。視窗高度不再跟著選項數量長高，37 項的視窗和剛好 10 項的一樣高。
- 捲動方式有三種：滑鼠滾輪；方向鍵上下移動選取時，清單會跟著捲，讓選取的那項一直看得到（從第 1 項往上會繞到最後一項，清單也跟著跳到底）；拖曳捲軸或點軌道翻頁（和 §2 相同，`client_scrollbars.cpp` 加上 `MainLayer::npc`）。
- 空的選項（rAthena `select()` 會隱藏空字串）不佔列。
- 下一個選單從頭開始顯示。
- 測試和自動點選用的 `option_centre(n)` 會先把第 n 項捲進畫面，再回傳它的位置。

驗證：`ro_npc_menu_scroll_test`（`ro_client/tests/npc_menu_scroll_test.cpp`）測 4 項不捲；37 項的視窗高度和 10 項相同、方向鍵與繞圈、滾輪在頭尾停住、看不到的選項先捲進畫面再點中、點捲軸不會選到選項、空選項不佔列、新選單回到頂端。ctest 121 通過、1 略過（`ro_build_hd_pack_selftest`）。

實機：`tools/mcp/scenarios/npc_menu_scroll_case.py`，本機 ro_server（7900），npccov_gm，11/11 通過。和傳送師說話，選「城鎮」後選單有 38 項（37 個城鎮加上「下一頁／回上一層／離開」），畫面上顯示 10 列。視窗高 448 px，沒有超出畫面。滾輪往下捲 3 列；按上鍵繞到「離開」，清單跟著捲到最後；拖滑塊回到頂端；滾輪捲到底後點「港口都市 羅札納」，角色傳送到 lasagna。結束後角色位置還原。
