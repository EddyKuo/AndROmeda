# ro_client/src/windows

各個遊戲視窗和它們的資料模組。一個功能通常分兩半：`*_data` 放在 `Online`，處理封包和待送請求；`*_windows`／`*_window` 處理輸入和繪製。資料那半不碰 OpenGL，可以單獨測試。

| 背包 | 技能樹 | 商城 |
| --- | --- | --- |
| ![背包](../../../docs/images/inventory.jpg) | ![技能樹](../../../docs/images/skill_tree.jpg) | ![商城](../../../docs/images/cash_shop.jpg) |

## 內容

這裡有 65 組視窗與資料模組。同一列寫 `*.*` 的是一對 `.hpp`／`.cpp`；快捷鍵是預設值，可以在設定視窗改。

### 角色、技能與物品

| 檔案 | 實作的功能 |
| --- | --- |
| `status_window.*` | 左上角的基本資訊框，以及能力值視窗（Alt+A）：六項能力、加點、攻防等數值 |
| `trait_panel.*` | 四轉的特性點（POW、STA、WIS、SPL、CON、CRT）和加點 |
| `skill_window.*` | 技能視窗（Alt+S）：清單與技能樹兩種畫面、加點、前置技能連線、冷卻扇形；還沒開放的技能以暗色顯示 |
| `inventory_window.*` | 背包（Alt+E）：三個分頁、圖示與數量、負重；倉庫和手推車也用同一個視窗類別 |
| `equip_window.*` | 裝備視窗（Alt+Q）：一般與服飾／影子兩頁、角色立繪、箭矢，雙擊卸下；同檔還有丟東西時的數量輸入框 `AmountPrompt` |
| `item_tooltip.*` | 滑鼠停在物品上的說明框：名稱、備註、插著的卡片、物品說明文字 |
| `item_source.hpp` | 把背包、手推車、倉庫的物品轉成說明框要的資料，也能轉回來給物品資訊視窗用 |
| `item_pick_window.*` | 伺服器要玩家「選一個物品」的視窗：孵化寵物蛋、鑑定、插卡、武器精煉、修理 |
| `equip_misc_data.*` | Esc 選單、查看他人裝備、裝備切換、造箭與製作清單的封包和狀態 |
| `equip_misc_windows.*` | 持有 `misc_windows` 那些視窗，轉送輸入和繪製 |
| `misc_windows.*` | Esc 與死亡選單、「公開我的裝備」開關、查看他人裝備、裝備切換、物品比較、試穿預覽、技能說明、聊天分頁設定、製作選擇、讀書 |

### 商店、強化與手推車

| 檔案 | 實作的功能 |
| --- | --- |
| `shop_window.*` | NPC 商店：先選買或賣，再點清單、輸入數量、放進購物車一次送出；露天商店和收購商店也用這個視窗 |
| `shops_inv_data.*` | 市場、以物易物、點數商店、背包擴充、背包常用分頁、材料清單的封包和狀態 |
| `shops_inv_windows.*` | 上述三種商店的視窗、擴充背包的詢問框、材料清單視窗 |
| `cash_shop_window.*` | 商城（九個分頁、搜尋、最多八項的購物車）、輪盤，以及畫面右上打開它們的按鈕 |
| `shop_enchant_db.*` | 讀 `shop_enchant_db.tsv`：附魔、道具改造、拉菲內的規則表 |
| `shop_enchant_data.*` | 商城、輪盤、附魔、裝備升階、改造、拉菲內、手推車外觀、擺攤報告、公會建立解散的封包和狀態 |
| `shop_enchant_windows.*` | 持有上述視窗，轉送輸入和繪製 |
| `shop_ui_common.hpp` | 上述視窗共用的小函式：物品圖示格、加精煉值的名稱、文字截短 |
| `enchant_window.*` | 附魔（隨機、指定、升級、重置）、裝備升階（grade）、道具改造（reform）三個視窗 |
| `laphine_window.*` | 拉菲內合成與拉菲內升級 |
| `refine_window.*` | 精煉視窗：放入裝備、選材料、看成功率與費用、鐵匠的祝福、敲打動畫 |
| `cart_windows.*` | 換手推車外觀、手推車裝飾、收攤後的銷售報告、建立與解散公會的對話框 |

### 郵件、公告與小視窗

| 檔案 | 實作的功能 |
| --- | --- |
| `mail_window.*` | RODEX 信箱、讀信與領取附件、寫信（最多五件附件）、未讀信件圖示 |
| `mail_refine_data.*` | RODEX 郵件和精煉視窗的封包和狀態 |
| `mail_refine_windows.*` | 持有郵件與精煉視窗，轉送輸入和繪製 |
| `partials_db.*` | 讀 `ui_partials.tsv`：物品說明與洞數、地圖招牌名、私人飛空艇表、鍛造材料說明 |
| `partials_data.*` | 公告、取得物品、密語、私人飛空艇的封包和狀態 |
| `partials_hud.*` | 不擋滑鼠的提示：公告列、取得物品框、進地圖時的地名橫幅；還有捕捉寵物的拉霸機 |
| `partials_ui.*` | 物品資訊、一人一個的密語視窗、私人飛空艇、是／否確認框、鍛造選材料的步驟 |
| `partials_windows.*` | 持有 `partials_hud` 和 `partials_ui` 的東西，轉送輸入和繪製 |

### 隊伍、公會與社交

| 檔案 | 實作的功能 |
| --- | --- |
| `party_window.*` | 隊伍視窗（Alt+Z）：隊長標記、等級職業、所在地圖、HP 條 |
| `guild_window.*` | 公會視窗（Alt+G）：等級經驗、公告、成員，並能使用已學的主動公會技能 |
| `friend_window.*` | 好友視窗（Alt+H），上線的排前面 |
| `trade_window.*` | 玩家交易：雙方物品與 Zeny、確定、成交 |
| `social_data.*` | 隊伍設定、公會權限與除名清單、稱號、徽章上傳、寵物動作等封包和狀態 |
| `social_windows.*` | 對玩家和同伴按右鍵的選單、隊伍設定、小型隊員 HP 框、開聊天室、稱號清單、公會資訊 |
| `family_data.*` | 結婚、離婚、領養的封包，以及夫妻技能的喊話文字 |

### 寵物、生命體與傭兵

| 檔案 | 實作的功能 |
| --- | --- |
| `pet_window.*` | 寵物視窗（Alt+J）：飢餓、親密度、改名一次、餵食、表演、收回蛋裡、卸下飾品 |
| `pet_talk.*` | 寵物說話：依飢餓度和發生的事查 `pettalktable.xml` |
| `homun_window.*` | 生命體（Alt+R）與傭兵（Ctrl+R）視窗：能力、飢餓、親密度、餵食、刪除、契約期限 |
| `companion_data.*` | 生命體與傭兵的技能和命令、捕捉寵物、自動餵食、寵物進化的封包、狀態與 `pet_db.tsv` |
| `companion_windows.*` | 生命體與傭兵的技能視窗（含跟隨、待命、攻擊、移動命令）、捕捉視窗、寵物進化視窗，以及要點目標時的瞄準 |

### 地圖、導航與世界資訊

| 檔案 | 實作的功能 |
| --- | --- |
| `world_map_window.*` | 世界地圖（Alt+0）與導航視窗（`/navi`） |
| `map_monsters.*` | 世界地圖上每張圖的魔物清單和建議等級 |
| `mob_drops.*` | 讀 `mob_drops.tsv`：魔物掉什麼、機率、等級差、哪裡找得到某樣物品 |
| `drop_window.*` | 掉落物視窗（`/drops`、大地圖右鍵）：看一張地圖、一種魔物或一樣物品 |
| `navigation.*` | 跨地圖路線規劃：傳點、卡普拉和其他服務 NPC，挑換圖次數少的路 |
| `gps.*` | GPS 自動尋路的狀態機：分段走路、進傳點、和卡普拉對話，失敗時避開那條路重算 |
| `gps_services.*` | GPS 會搭的其他服務：船、樂園團傳送員、朱諾飛空艇，以及各自要選的選單 |
| `quest_window.*` | 任務日誌（Alt+U）：進行中、未啟用、限時三類，狩獵數量和時限；`QuestDb` 讀 `quest_db.tsv` |
| `achievement_window.*`、`achievement_date.hpp` | 成就視窗（Alt+K）：等級、分類、目標、領獎；後者把完成時間換成本地日期 |
| `info_windows.*` | 銀行（Ctrl+B）、簽到、代理公會（Ctrl+G）、聲望、魔物情報、Gold PC 計時、巨集偵測的驗證碼視窗、任務說明 |
| `world_info_db.*` | 讀 `world_info.tsv`：地圖、傳點連線、魔物、成就、聲望等靜態表 |
| `world_info_data.*` | 成就、銀行、簽到、代理公會、聲望、PvP 排名、魔物情報、Gold PC、驗證碼、NPC 要求導航的封包和狀態 |
| `world_info_ui.*` | 這組視窗共用的小工具：疊半透明底色、縮放貼圖、解圖檔、解壓縮驗證碼圖、千分位數字 |
| `world_info_windows.*` | 持有上述視窗，處理快捷鍵與指令 |

### 副本與戰場

| 檔案 | 實作的功能 |
| --- | --- |
| `memorial_data.*`、`memorial_window.*` | 副本（記憶迷宮）：預約順位、進場與閒置倒數、關閉副本前先確認 |
| `bg_queue_data.*`、`bg_queue_window.*` | 戰場排隊（`/battleground`）：個人、隊伍、公會申請，等待人數，20 秒的進場詢問，雙方分數 |

### 指令與設定

| 檔案 | 實作的功能 |
| --- | --- |
| `command_table.*` | client 處理的 `/` 指令分類表：視窗、同伴、隊伍好友、公會、聊天室商店、設定 |
| `command_menu.*` | 小地圖左邊「指令」按鈕打開的選單，點了直接執行，或填進聊天列等玩家補完 |
| `coverage_extras.*` | `/who`、`/where`、`/memo`、`/ex`、排行榜與 GM 等聊天指令；另有傳送點清單、自動念咒選單、NPC 進度條、連線保持和多種系統訊息 |
| `plugin_ui_window.*` | 外掛視窗（`/plugin`）：啟動與停止、權限、花費上限，以及外掛自己的面板。用 `--plugin-policy` 啟動時沒有這個視窗：小地圖旁的「Agent」按鈕和 `/plugin` 直接開關外掛的面板，暫停或停止的原因和「繼續」「開始」顯示在面板最上面 |
| `settings_window.*` | 設定（Alt+O：音量、介面縮放、視窗光框、HD 材質、超取樣等）、表情選單（Alt+L）、指令說明（`/help`） |
| `standing_resurrection.hpp` | 死亡選單何時出現「原地復活」（背包裡有齊格飛的代幣等條件） |

## 從哪裡開始看

挑一組 `*_data` 和 `*_windows` 對照著看，例如 `memorial_data.hpp` 和 `memorial_window.hpp`。它們怎麼接到主程式，看 `../app/client_module.hpp` 和 `../app/client_modules.cpp`。GPS 的狀態機在 `gps.hpp`：每格收一份 `View`，回傳 `Command`，不碰 SDL、OpenGL 和封包。

## 怎麼修改

- 新視窗的資料和畫圖分開寫，新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`，再接成一個 `ClientModule` 並更新 `../../tests/modules_expected.txt`。
- 伺服器打開、等待回覆的視窗（製作清單、露天商店等），關閉時一定要送取消。
- 有快捷鍵就加在 `../app/key_bindings.cpp`。
- 部分視窗讀建置時產生的表（`world_info.tsv`、`ui_partials.tsv` 等，由 `tools/datagen/` 的 `build_*.py` 產生）；這些表不進 Git。
- 相關 CTest：`ro_gps_test`、`ro_map_monsters_test`、`ro_mob_drops_test`、`ro_command_table_test`、`ro_item_tooltip_test`、`ro_item_hover_test`、`ro_shop_hover_test`、`ro_shops_inv_test`、`ro_social_test`、`ro_memorial_test`、`ro_bg_queue_test`、`ro_coverage_extras_test`、`ro_skill_desc_test`、`ro_achievement_date_test`、`ro_final_polish_test`、`ro_gameplay_fix_test`、`ro_fx_family_test`、`ro_guild_skill_test`、`ro_unit_counters_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(gps|map_monsters|mob_drops|command_table|item_tooltip|item_hover|shop|social|memorial|bg_queue)"
```

## 相關文件

- [211 Client 開發指南 §4.2](../../../docs/2-dev/21-client/211-client-development.md)
- [253 ro_client 設計 §4.3、§4.10](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [351 GPS 自動尋路](../../../docs/3-features/35-movement/351-gps.md)
- [336 世界地圖的魔物與建議等級](../../../docs/3-features/33-ui/336-world-map-monsters.md)
- [337 記憶迷宮（副本）視窗](../../../docs/3-features/33-ui/337-memorial.md)
- [421 ro_client 涵蓋盤點](../../../docs/4-status/42-coverage/421-client-coverage.md)
