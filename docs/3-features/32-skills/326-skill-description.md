# 326 技能說明：還沒學的技能與快捷列上的技能

使用者 2026-12-18 回報兩件事：還沒學的技能看不到說明，放到快捷列上的技能也看不到說明。這份文件記錄原因、改法、跟 roBrowserLegacy 對照的結果，以及當天在本機 ro_server 上的實測。

## 1. 原因

技能說明視窗是 `SkillDescriptionWindow`（`ro_client/src/windows/misc_windows.hpp`），在技能視窗的技能上按右鍵就會打開，由 `EquipMiscWindows::skill_right_click` 開關。說明內容從 client 的技能資料（skilldescript）讀出來，跟技能等級無關，所以等級 0 的技能本來就查得到。實際問題出在下面三個地方：

| 位置 | 原本的情況 |
| --- | --- |
| 技能視窗「清單」檢視（預設） | 只列伺服器 `ZC_SKILLINFO_LIST` 送來的技能。伺服器只送前置條件已經達成的技能（等級可以是 0）；條件還沒達成的技能整列不存在，右鍵和滑鼠停留都沒有對象。例如剛轉劍士、初心者技能還沒點滿時，清單裡只有「基本技能」一列。 |
| 技能視窗「技能樹」檢視 | 變暗的未學技能按右鍵本來就能開說明（`SkillWindow::pick` 對每個格子都回傳 `row`）。但滑鼠停留時的說明框用的是 `SkillWindow::entry()`，它只找伺服器送來的技能，所以變暗的技能停上去什麼都不會出現。 |
| 快捷列 | 右鍵一律清空那一格（本專案以前的做法，見 ui-polish.md（未公開） §3），沒有開說明的入口，滑鼠停留也沒有提示。 |

伺服器只送條件已達成的技能，這點跟 rAthena 一樣：ro_server `SkillTree.cs` 的 `pc_calc_skilltree` 移植版只把條件成立的技能放進技能樹，連前一個職業的技能點有沒有用完也會檢查（`upstream/rathena/src/map/pc.cpp` `pc_calc_skilltree`）。

## 2. roBrowserLegacy 的做法

- PACKETVER 20090601 以後的技能視窗是 `SkillListV2`（`upstream/roBrowserLegacy/src/UI/Components/SkillList/SkillList.js` 的 `versionInfo.common`）。它照 skilltreeview 把職業每一頁的技能全部列出來，伺服器沒送的技能加上 `disabled` class、等級顯示 0（`SkillListCommon.js` `prepareSkillTree`）。迷你清單（mini）也是這樣列。
- 技能列按右鍵：開說明，同一個技能再按一次就關掉（`SkillListCommon.js` 的 `contextmenu`）。沒送的技能也一樣，因為 `_resolveSkillID` 直接讀格子上的技能 ID。
- 技能列滑鼠停留：勾了「技能資訊」選項（`_preferences.skillInfo`，預設關）才會在滑鼠停留時開說明（`SkillListCommon.js` 的 `mouseover`）。
- 快捷列右鍵：`ShortCut.js` `onElementInfo`。技能格開關 `SkillDescription`，同一個技能再按一次就關掉；物品格開 `ItemInfo`。
- 快捷列滑鼠停留：只顯示一行「`[ 快捷鍵 ] 名稱`」（`ShortCut.js` `onContainerMouseEnter`、`updateAllTooltips`），放在快捷列下方，下方空間不夠就改放上方。完整說明一定要按右鍵。
- 說明視窗位置：滑鼠位置加 10，超出畫面就往內推（`SkillDescription.js` `setSkill`）。本專案原本就照這個做，這次沒改。

## 3. 改了什麼

### 3.1 技能視窗：列出還不能學的技能

- 清單檢視先列伺服器送來的技能（照 ID 排序，跟以前一樣），後面接著列技能樹各頁還沒送來的技能，照頁面順序（從最早的職業開始）和格子順序排，跟 roBrowser 迷你清單逐頁列出的順序相同。「其他」頁只放伺服器送來的技能，不會重複列。
- 這些列的圖示變暗（跟技能樹檢視同樣的 `shade`），名稱用灰字，第二行寫「`Lv - / 最高等級   還不能學`」。`-` 沿用技能樹檢視原本的寫法。沒有 SP、種類，也沒有「+」。
- 右鍵開關說明，滑鼠停上去會出現說明框，跟已經學會的技能一樣。說明框改用新的 `SkillWindow::shown()`：先找伺服器送來的技能，找不到就找技能樹上的技能。
- 雙擊和拖曳不會有作用：`ClientApp::start_skill` 遇到沒學會的技能直接返回，放到快捷列時也會檢查等級（`client_events.cpp` 的 `drop_on_bar`）。
- 程式：`SkillWindow::Entry::unlisted`、`TreePage::infos`（技能樹頁面上每個技能的 client 資料，由 `client_update.cpp` 填入）、`SkillWindow::rebuild_rows()`、`rows()`、`shown()`。`entry()` 還是只回傳伺服器送來的技能，技能樹檢視判斷「學過沒」的邏輯不受影響。

### 3.2 快捷列：右鍵開說明、滑鼠停留顯示名稱

- 技能格按右鍵：開關技能說明，同一個技能再按一次就關掉，跟技能視窗共用同一個說明視窗（`ShortCut.js` `onElementInfo`）。判斷寫在 `ui_polish::hotkey_right_click`。
- 物品格按右鍵：維持原本的清空。roBrowser 在這裡會開物品資訊，這次沒有跟著改，因為交代的範圍是不動物品格。
- 技能格不能再用右鍵清空，所以加了另一個清除方式：把快捷列上的圖示拖到地圖上（沒有任何視窗的地方）放開，那一格就會清空。roBrowser 的 `dragend` 只是把圖示顯示回來，沒有這個功能；這是照原版 client 的操作習慣補上的（推論，出處是玩家操作經驗，沒有程式來源）。拖到另一格（移動或複製）和原地點一下（使用）都跟以前一樣。
- 滑鼠停在有東西的格子上：顯示「`[ F1 ] 狂擊`」這樣的一行提示，沒有綁定按鍵時只顯示名稱，物品格也有。提示放在快捷列下方，空間不夠就放上方，照 `onContainerMouseEnter` 的 `showAbove`。拖曳時不顯示。空格不顯示：roBrowser 在空格上會顯示快捷鍵，但本專案的快捷列格子下方已經印出按鍵，所以省略。
- 程式：`HotkeyBar::Slot::name`、`HotkeyBar::tooltip()`，提示在 `render_windows.cpp` 畫快捷列之後繪製，跟技能視窗的說明框一樣放在最上層。

## 4. 測試

- 單元測試 `ro_client/tests/skill_desc_test.cpp`（`ro_skill_desc_test`）：
  - 清單的列順序：伺服器送來的在前，未送的接在後面。「其他」頁不會重複列。
  - 未送技能的 `entry()` 回傳空值，`shown()` 有資料，名稱取自 client 資料。
  - 清單檢視點在未送技能那一列，取到的是 `row` 和那個技能 ID，不會取到「+」。
  - 技能清單更新後，新送來的技能從未送清單移走，不再送的技能則移進來。
  - 技能樹檢視點在未送技能上取到 `row`，空格取到 `frame`。
  - 快捷列提示：`[ F1 ] 名稱`、沒有按鍵時只有名稱、空格和範圍外沒有提示、名稱改了會更新。
- `ro_ui_polish_test` 加上 `hotkey_right_click`：技能格回傳 `skill_info` 和技能 ID（第 1 排和第 4 排都測），物品格回傳 `clear`，空格、範圍外、清單還沒收到時回傳 `none`。
- 完整建置、`ctest` 108 項全部通過（2 項略過：`ro_packet_lengths_vs_robrowser`、`ro_build_hd_pack_selftest`，原因是測試用的 clone 裡 `upstream/` 是空的）。`--list-modules` 和 `--list-handlers` 檢查都通過（17 個模組、184 個 handler）。

### 4.1 2026-12-18 本機 ro_server 實測

用這個分支建的 ro_server（連接埠 8790–8792、資料庫 `ro_skilldesc`，測完已刪除）。測試帳號 `sdesc`（GM）建了一個初心者，`@jobchange 1` 轉成劍士，透過 MCP 控制介面操作 client。截圖放在 `<work>\par\skilldesc\shots\`。

| 截圖 | 結果 |
| --- | --- |
| `unlearned_list_rightclick.png` | 清單檢視在「狂擊」（伺服器沒送、標示還不能學）按右鍵，開出完整說明（MAX Lv 10、各等級 ATK 與 SP）。同一列再按一次右鍵就關掉。 |
| `unlearned_list_hover.png` | 滑鼠停在「狂暴狀態」（還不能學）上，出現名稱和說明的提示框。 |
| `unlearned_tree_rightclick.png` | 技能樹檢視的劍士頁，在變暗的「單手劍使用熟練度」按右鍵開出說明。這張是改程式前的建置拍的：技能樹檢視的右鍵原本就有作用，這次沒有改。 |
| `hotbar_hover.png` | `@allskill` 之後把狂擊、挑釁拖到 F1、F2，滑鼠停在 F1 上，快捷列上方出現「`[ F1 ] 狂擊`」。 |
| `hotbar_skill_rightclick.png` | F1 按右鍵開出狂擊的說明。再按一次右鍵，說明就關掉（從 `window_frames` 確認 `equip_misc` 不見了）。 |
| `hotbar_item_hover.png` | 背包的紅色藥水拖到 F2，滑鼠停留時顯示「`[ F2 ] 紅色藥水`」。之後在 F2 按右鍵，那一格照舊被清空。 |

另外也確認了把 F2 的挑釁拖到地圖上放開，F2 會清空，F1 不受影響。

## 5. 還沒做的

- roBrowser 的「技能資訊」選項（滑鼠停在技能上就開說明視窗）沒有做。本專案的技能視窗在滑鼠停留時本來就會出現說明框（最多 10 行），作用差不多。
- 快捷列物品格的右鍵還是清空，沒有改成 roBrowser 的開物品資訊。
