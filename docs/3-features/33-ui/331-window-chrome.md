# 331 視窗外框、關閉鈕、離開遊戲、技能樹與裝備視窗

2026-12-08 一起修的幾件事：
- 每個視窗加上關閉鈕（X），外框加上霓虹光（8 種效果，可以關掉），登入與選角畫面也有。
- 離開遊戲不再要等 10 秒。
- 技能視窗看得到轉職前所有職業的技能，並畫出技能之間的前置連線。
- 裝備視窗改成原版的左右兩欄，中間是會動的角色。

## 1. 關閉鈕（X）

畫在視窗標題列的右上角，大小 16×16，離上緣和右緣各 4 像素。

- **用到的視窗**：狀態、技能、背包、手推車、倉庫、裝備、商店、數量輸入、聊天室、擺攤／收購攤、交易邀請與交易、隊伍、公會、好友，以及各種邀請框和 NPC 對話。GameWindows 的 `ui::Panel` 視窗本來就有關閉鈕，這次把樣式改成一樣的紅底白叉（`ro_client/src/ui/ui_panel.cpp` `Panel::begin`）。
- **沒加的視窗**：
  - 基本資訊、聊天框：一直都在，不能關。
  - 快捷列：已經有自己的關閉鈕（`ShortCut.html .close`）。
  - 死亡通知：還沒復活的話，關掉下一格又會出現（`ro_client/src/render/render_windows.cpp:557`）。
- **按下去的效果**：跟按 Esc 或視窗自己的取消鈕一樣（`ro_client/src/app/client_chrome.cpp` `close_layer`）。伺服器在等回應的視窗會照樣送出取消：
  - NPC 對話：`npc_cancel`。2026-12-21 起依伺服器正在等的步驟決定（`ro_client/src/ui/npc_dialog_rules.hpp`）：「下一步」頁等於按下一步，視窗留著；輸入框和關閉鈕送 `CZ_CLOSE_DIALOG` 後關窗；選單送 0xff；已經回答、還在等伺服器時什麼都不做。rAthena 在「下一步」收到關閉會讓腳本繼續跑（`npc_scriptcont`），以前直接關窗會讓後面的對話跑在看不到的地方。
  - 交易：`trade_cancel`
  - 倉庫：`storage_close`
  - 商店：`npc_trade_quit`
  - 各種邀請框：回答「拒絕」
- **點擊判定**：只看滑鼠下最上層的視窗。被別的視窗蓋住的 X 點不到，跟官方 client 一樣。
- **跟快捷鍵提示錯開**：標題列右邊的快捷鍵提示（如「Alt+E」）往左移 20 像素，放在 X 左邊（`ro_client/src/ui/ui.cpp` `window`、`ro_client/src/windows/inventory_window.cpp`）。裝備視窗的「卸下」鈕也一起左移（`ro_client/src/windows/equip_window.cpp` `off_x`）。

每個視窗的範圍取它最大的那張圖。`ro_client/src/ui/window_stack.cpp` `LayerRecorder::flush` 畫視窗時順便記下範圍，控制介面的 `state.window_frames` 也會回報（[214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md)）。

## 2. 霓虹外框

每個視窗外圍有一圈彩色光帶，包括 GameWindows 的面板和快捷列：

- **形狀**：從邊框內 1 像素到外 3 像素是不透明的彩色線，外面再加 10 像素往外漸淡的光暈。
- **顏色**：沿著外框繞一圈色相，每 4 秒順時針轉一圈，同時有一段比較亮的區塊跟著轉。
- **畫法**：分兩層畫在視窗底下。光暈用「加亮」混色，彩色線用一般混色（`window_chrome::Part::glow`、`Part::line`）。只有加亮的話，在登入畫面那種很亮的背景上幾乎看不到，所以加了一般混色的線。
- **登入與選角畫面**：登入、伺服器選擇、選角、PIN 數字鍵盤的面板也有。這些畫面在地圖之前，沒有 `MapRenderer`，所以 `ro_client/src/login/login_screen.cpp` 的 `ScreenOverlay::neon` 自己用一個帶頂點顏色的小 shader 畫。

### 效果與開關（2026-12-22）

使用者覺得只有旋轉的彩虹太單調，要多幾種效果，也要能關掉。「設定」視窗（Alt+O）「畫面」段加了一列「視窗光框」：左邊的按鈕切換開／關，右邊的按鈕每按一下換下一種效果。

| 編號 | 名稱 | 樣子 |
| --- | --- | --- |
| 0 | 彩虹旋轉 | 原本的樣子，預設值 |
| 1 | 呼吸 | 整圈同一個顏色，每 3.5 秒亮暗一次，色相一分鐘慢慢換一輪 |
| 2 | 流星 | 暗藍色的線上有兩顆亮點互相追著跑，後面拖著漸暗的尾巴，3 秒一圈 |
| 3 | 雙色 | 粉紅和青色各兩段，慢慢滑動 |
| 4 | 霓虹燈管 | 固定的粉紅燈管，偶爾閃一下、暗一下 |
| 5 | 極光 | 綠、青、紫的波浪緩緩飄動 |
| 6 | 火焰 | 紅到黃的火舌沿著外框竄動 |
| 7 | 輪替 | 0～6 輪流出現，每種 12 秒，換的時候用 1.5 秒淡入下一種 |

- 存在偏好設定的 `Client.windowGlow`（`true`／`false`，預設 `true`）和 `Client.windowGlowStyle`（0～7，預設 0；沒存過或超出範圍都當 0）。
- 命令列：`--no-window-glow` 這次關掉，`--window-glow 0..7` 這次用指定的效果，兩者都不會寫回偏好設定。
- 登入畫面在載入完整偏好設定之前就會畫，所以 `client_run.cpp` 會先讀這兩個值，和 `Client.windowOpacity` 一樣。
- 程式：顏色都在 `window_chrome::style_rgb`，`neon_outline` 多一個 `Style` 參數，預設是彩虹，所以原本的截圖基準不變。開關狀態放在 `window_chrome::set_glow` / `glow_on` / `glow_style`，遊戲內（`client_chrome.cpp`）和登入畫面（`ScreenOverlay::neon`）都會先檢查。
- 設定視窗多了一列，列距從 26 px 改成 25 px，整個視窗高度不變（692 px），在 1280×720 下仍然放得下。
- 驗證：`ro_window_chrome_test` 新增檢查，包括預設效果和原本的彩虹逐點相同、每種效果的顏色都在 0～1 之間且會隨時間變化、輪替依序顯示並淡入下一種、名稱與範圍、開關。ctest 121 個測試通過（略過 1 個）。另外用本機 ro_server 登入，每種效果各截一張圖（`--window-glow N --chrome-time 2.3`），8 張看起來都不一樣，`--no-window-glow` 時沒有光框。

這是本專案自己的外觀，參考 client 都沒有。幾何計算放在不碰 GL 的 `ro_client/src/window_chrome.{hpp,cpp}`，單元測試是 `ro_client/tests/window_chrome_test.cpp`。實際繪製用 `MapRenderer::draw_overlay_triangles`：每個頂點各帶一個顏色，用白色貼圖，所以不用每格重傳材質。

## 3. 離開遊戲不用等 10 秒

原因在伺服器端。rathena 的 `prevent_logout: 10000` 加上 `prevent_logout_trigger: 14`，會在攻擊、施放技能、被打之後的 10 秒內拒絕離開（`upstream/rathena/conf/battle/player.conf:143-152`、`upstream/rathena/src/map/clif.cpp:11449` `clif_parse_QuitGame` 回 `clif_disconnect_ack(sd, 1)`）。以前 client 收到拒絕就顯示「現在無法離開遊戲，請等 10 秒後再試」。

本專案不改伺服器設定，只改 client：收到拒絕時照樣關閉程式。直接斷線本來就是伺服器允許的。rathena 遇到斷線時，如果還在 10 秒內，會讓角色在世界上多留 10 秒才登出（`upstream/rathena/src/map/clif.cpp:2138-2149` `clif_quitsave` → `clif_delayquit`），所以規則沒有被繞過，只是不用盯著畫面等。程式在 `ro_client/src/windows/equip_misc_data.cpp`（`zc_ack_req_disconnect`）。

「回到角色選擇」維持原本的行為：被拒絕就提示等 10 秒。這時角色還留在世界上，馬上重登會被伺服器擋下。

## 4. 技能視窗顯示所有轉職前的技能

**原因**：技能視窗的分頁是順著 `jobinheritlist.lub` 的 `JOB_INHERIT_LIST` 往上找父職業，每個職業一頁。以前碰到「自己沒有技能樹」的父職業就停下來。例如樞機主教 4256 的父職業是轉生大主教 4063，它在 `skilltreeview.lub` 裡沒有樹，所以樞機主教只看得到自己那一頁。

**修法**：照 rustnarok-client（MIT）的做法（`upstream/rustnarok-client/src/lua.rs:1764-1790` `skill_trees_from`、`SkillTrees::lineage`）：
- 父職業一路照 `JOB_INHERIT_LIST` 找上去，沒有樹的職業也不中斷。
- 沒有樹的職業，改用 `JOB_INHERIT_LIST2` 對應職業的樹。例如轉生大主教 4063 用大主教 4057 的樹。
- 真的沒有樹的職業（例如寶寶職業本身）不顯示分頁，但會繼續往上找。

| 檔案 | 內容 |
| --- | --- |
| `tools/datagen/build_appearance.py` `read_skill_tree` | 外觀表的 `skill_tree` 從 79 筆變 145 筆，包含沒有樹的中間職業 |
| `ro_core/src/appearance.cpp` `skill_tree_pages` | 空白頁跳過但繼續往上 |
| `ro_client/src/app/client_update.cpp` | 伺服器有列、但不在任何分頁上的技能，放進最後的「其他」分頁 |
| `ro_client/src/windows/skill_window.cpp` | 技能更新時留在原本的分頁；分頁變多時，名稱放不下就自動縮小字 |

改了 `build_appearance.py`，要照 [103-tools-usage.md](../../1-guide/103-tools-usage.md) §5 重新產生 `build/appearance_db.json`，再跑 `cmake --install`。

樞機主教現在有 6 個分頁：Novice、Acolyte、Priest、High Priest、Arch Bishop、Cardinal。分頁名稱來自 twRO 的 `pcjobname.lub`，是英文。

### 4.1 全職業檢查（`tools/datagen/check_skill_tree.py`）

以 rathena `db/re/skill_tree.yml` 為準，算出每個職業能學的技能（自己的，加上 `Inherit` 列出的職業的；被標 `Exclude` 的不繼承），再檢查這些技能有沒有出現在技能視窗的分頁上。

```sh
python tools/datagen/check_skill_tree.py --appearance build/appearance_db.json --rathena upstream/rathena \
    --out docs/3-features/32-skills/326-skill-tree-check.tsv
```

結果：twRO 有的 144 個職業全部有分頁，沒有任何職業沒有分頁（結束碼 0）。完整結果在 [326-skill-tree-check.tsv](../32-skills/326-skill-tree-check.tsv)。

坐騎身體的職業編號（Knight2 等）不算，因為伺服器送的是騎乘者原本的職業。

不在分頁上的技能共 262 個，全部是 twRO 的 `skilltreeview.lub` 本來就沒排進去的：
- 結婚與領養技能：`WE_CALLBABY`、`WE_BABY`、`WE_CALLPARENT`、`WE_CHEERUP`
- 收購攤：`ALL_BUYING_STORE`
- 手推車裝飾：`MC_CARTDECORATE`

這些技能學會之後會出現在「其他」分頁。

### 4.2 技能前置連線

樹狀檢視裡，每個技能和它在同一頁上的前置技能之間畫一條灰線。滑鼠移到技能上時，它的整串前置技能（一路往前追）變成粉紅色。每個前置技能左上角標出需要的等級。這是照 rustnarok-client（MIT）的做法（`upstream/rustnarok-client/src/ui/skills.rs` `chain`、`NEEDED_LINE`、`NEED_AT`）。

- **資料**：前置條件來自 twRO 的 `skillinfolist.lub`。`_NeedSkillList` 是所有職業共用的（943 個技能）。`NeedSkillList[職業]` 是依職業不同的（26 個技能），轉生三轉沿用 `JOB_INHERIT_LIST2` 對應的三轉。`tools/datagen/build_appearance.py` `read_skills` 把它們寫進外觀表的 `needs`、`job_needs`，`ro_core` 讀成 `SkillInfo::needs`、`job_needs`。
- **用哪一份**：先找角色自己職業的 `NeedSkillList`，再往上找職業線上的，都沒有才用 `_NeedSkillList`（`ro_client/src/app/client_update.cpp`）。
- **繪製**：`ro_client/src/windows/skill_window.cpp` `SkillWindow::chain`、`image`。

改了 `build_appearance.py`，外觀表要重新產生（[103-tools-usage.md](../../1-guide/103-tools-usage.md) §5）。

## 5. 裝備視窗：原版排法與角色

以前的裝備視窗是一欄一個部位的清單，看不到角色。現在照原版排（版面參考 `upstream/roBrowserLegacy/src/UI/Components/Equipment/EquipmentV4/EquipmentV4.html` 的 `#general`、`#costume`，只取排法，沒有抄程式）：

| | 左欄 | 右欄 |
| --- | --- | --- |
| 一般裝備 | 頭上、頭下、武器、披肩、飾品（`EQP_ACC_R` 0x8） | 頭中、鎧甲、盾牌、鞋子、飾品（`EQP_ACC_L` 0x80） |
| 特殊裝備 | 造型頭上、造型頭下、影子武器、造型披肩、影子飾品 | 造型頭中、影子鎧甲、影子盾牌、影子鞋子、影子飾品 |

- **中間的角色**：用遊戲裡的樣子畫（有造型就顯示造型），換裝後重畫。一般裝備頁在角色下面放箭矢欄。
- **動畫**：跟選角畫面一樣，循環播放準備戰鬥的動作（action 4，`ro_client/src/login/login_screen.cpp` 選角那段、`upstream/roBrowserLegacy/src/UI/Components/CharSelect/CharSelectCommon.js` `moveCursorTo`）。`EquipMiscData::animate_doll`（`ro_client/src/app/client_actions.cpp`）把外觀和每一格畫好的圖存起來；`client_update.cpp` 只在格數或外觀變了的時候重畫視窗。
- **寬的造型**：例如超大布偶貓，超出中間框的部分會切掉，不會蓋到旁邊的欄位。
- **名稱**：太長就折成兩行，還放不下用「…」結尾。雙擊照樣卸下。
- 影子裝備的位元（0x10000–0x200000）照 `upstream/rathena/src/common/mmo.hpp` 的 `equip_pos`。

## 6. 驗證

單元測試：`ro_client/tests/window_chrome_test.cpp`、`ro_core/tests/appearance_test.cpp`，ctest 共 58 項全部通過。

2026-12-08 用 `tools/mcp/scenarios/chrome_case.py` 在本機 rathena 實測，帳號是 `skilltest1`：
- 先轉職成樞機主教、`@allskill`，開技能（樹狀）、背包、裝備、狀態四個視窗。截圖上每個視窗都有彩色光框和 X，技能視窗有 6 個分頁。
- 依序點裝備、狀態、技能、背包的 X，四個視窗都關掉，`state.windows` 只剩基本資訊、聊天框、快捷列。
- 用 F1 放天使之賜福，馬上按 Esc 選「離開遊戲」。伺服器設定是施放技能後 10 秒內拒絕離開，client 在 0.8 秒內關閉。12 秒後角色在 DB 上是離線。
- 測完還原了職業（4046）和 F1 快捷鍵。

同日其他實測（帳號都是 `skilltest1`）：
- **技能連線**：`tools/mcp/scenarios/tree_lines_case.py` 轉成樞機主教，在 Acolyte 分頁滑到瞬間移動（`AL_TELEPORT`），前置技能光獵（`AL_RUWACH`）變粉紅色並標 1，其他前置連線是灰線。
- **登入畫面的光框**：`--login-script` 隔 30 格各截一張，兩張的光框顏色不同。
- **裝備視窗**：暫時讓角色穿上造型頭上、超大布偶貓、貓咪甜甜圈、雷神腰帶。兩頁的欄位都對，中間的角色有穿造型；每 0.12 秒截一張，連續 10 張角色畫面都不一樣。花園髮圈要 100 級，99 級的測試角色登入時被伺服器卸下，所以第二次截圖頭中是空的，這是伺服器規則。測完刪掉物品，並把 `char` 的 `head_top`、`head_mid`、`robe` 改回 0。
- **快捷鍵提示**：依序開技能、能力值、隊伍、好友、任務、公會、寵物、成就、設定視窗，截標題列右端，X 都沒有蓋到提示。

```sh
python tools/mcp/scenarios/chrome_case.py --client build/ro_client/Release/ro_client.exe \
    --cwd <repo> --out OUT --user skilltest1 --char-id 150008
```

## 7. 還沒做

- 分頁名稱用的是 twRO `pcjobname.lub` 的英文職業名，沒有換成中文。
- 霓虹外框沒有設定開關，也不能調速度或顏色。
- 裝備視窗的角色不能轉方向，也沒有稱號、傷害顯示分頁（原版 `EquipmentV4.html` 有 `#title`、`#damageskin`）。
- 0x018b 的結果值沒有寫進 trace，「伺服器拒絕」是從伺服器設定和時間推出來的（推論）。
