# 自有程式碼審查與重構建議

## 增量審查 · `fe392b3` → `1f5cb9b`

用上一輪報告定稿的 `fe392b3` 當可重現的起點，對照 `1f5cb9b` 的自有程式差異。範圍共 212 個檔案、增加 34,855 行、刪除 378 行，集中在 `ro_client`、`ro_core`、資料產生工具及本機測試腳本。這輪追蹤新增功能的整合路徑，重點是登入與重連、UI 輸入、物品操作、封包及渲染。原有 Studio 和 CI 檔案無差異，沿用前次結論。現有 `build/` 的 Release CTest **19/19 通過**。這次沒有重建，也沒有執行本機伺服器或 GUI 情境，因此既有二進位的通過結果與下方靜態發現應分開看。

### 新增發現

| 優先 | 觀察與影響 | 建議與可重跑驗收 |
| --- | --- | --- |
| P1 | **RODEX 郵件附件確認擴大了舊有的槽位身分問題。** 拖入堆疊時，`MailWriteWindow::attach()` 暫存索引與上限。確認時直接送出該索引和數量。畫面還會用目前索引查名稱。若原堆疊在等待期間移除而同一索引被複用，可能附加替代物品；這取決於伺服器對該槽位的最新狀態。交易、倉庫及手推車也開始共用同一個數量確認入口。 | 建立共用的待確認物品操作，記錄來源容器、槽位身分／世代及數量，確認時核對最新狀態。先重播「開啟附件數量框 → 原物品移除 → 該槽位填入其他物品 → 確認」，斷言沒有附件封包，再對交易與倉庫測同樣案例。 [暫存附件](../../ro_client/src/windows/mail_window.cpp#L501) · [確認附件](../../ro_client/src/windows/mail_window.cpp#L567) · [共用數量確認](../../ro_client/src/app/main.cpp#L4579) |
| P2 | **自動重連移到背景執行，但視窗退出仍可能等網路。** 背景模式用 `std::async` 執行登入和 map 連線，`Reconnect` 解構會直接 `wait()`。底層 `connect()` 仍是阻塞式，互動登入畫面的重連分支也同步建立 map 連線。若目標無回應，關窗後程序可能卡到 TCP 連線逾時。 | 替登入與重連共用可取消、帶 deadline 的連線流程。用無回應的本機測試端點測重試中按關閉，確認程序可在明訂時間內退出；另測互動回登入畫面後仍可操作取消。 [重連解構](../../ro_client/src/app/reconnect.cpp#L15) · [互動與背景分支](../../ro_client/src/app/reconnect.cpp#L64) · [socket 連線](../../ro_core/src/net.cpp#L65) |
| P2 | **新增視窗後，文字和控制鍵的焦點順序分歧。** `SDL_EVENT_TEXT_INPUT` 先派給 `game_windows`，`SDL_EVENT_KEY_DOWN` 卻先派給聊天，接著才是 `game_windows` 和數量／NPC 視窗。當兩個輸入狀態同時為真，文字和 Enter／Esc／Backspace 可以分別進到不同視窗。 | 由單一焦點擁有者決定文字與按鍵去向，modal 取得焦點時明確移交。驗收用事件序列嘗試先打開聊天再點郵件、密語或數量欄位。輸入、刪除、送出都應落在同一欄位，關閉後能恢復先前焦點。 [SDL 事件](../../ro_client/src/app/main.cpp#L6309) · [新增視窗按鍵路由](../../ro_client/src/ui/game_windows.cpp#L109) |
| P2 | **地圖別名快取綁在程序首次查找的 VFS。** `map_files_of()` 接受 VFS 參考，但以函式內 `static` 和 `std::call_once` 只讀第一次的 `resnametable.txt`。同程序若使用第二組資源，或第一次沒有該表，後續查詢仍沿用第一次的結果。現行 CLI 單一掛載組合可運作。 | 把別名表交由該資源工作階段持有，將解析與查找分開。在同一程序掛兩個有不同映射的自製 VFS，並測第一個無表、第二個有表，兩個查找結果各自符合資料來源。 [地圖別名快取](../../ro_client/src/world/map_alias.cpp#L38) |

### 上一輪問題的複核

| 舊問題 | 本輪結論 |
| --- | --- |
| 換圖失敗後 renderer 為空 | **仍成立。** 別名修正能避免一部分資源名稱找不到的情況。`enter()` 仍先銷毀舊 renderer，再載入，真正缺資源或 GPU 建立失敗時空指標路徑仍存在。 [換圖入口](../../ro_client/src/app/main.cpp#L671) |
| 模型載入後留下無效索引 | **主要觸發條件已移除。** `legacy_pivot()` 被包入 `load_model_asset()`，成功才拿到 asset。索引仍先於 `push_back()` 寫入，遇到容器加入失敗仍可能不一致。建議將索引發布移到加入成功後，並保留失敗 fixture。 [載入和插入順序](../../ro_core/src/map_scene.cpp#L77) |
| OpenGL program 生命週期 | **部分改善。** GL loader 現有 `glDeleteProgram`，新增的水面、天空等元件已各自釋放 program。`MapRenderer` 的析構仍未釋放自己的 program，白色 fallback 的快取所有權也未改。 [地圖 renderer](../../ro_client/src/render/map_renderer.cpp#L280) · [水面 renderer](../../ro_client/src/render/map_water.cpp#L166) |
| 重複封包長度、送出失敗 | **各有改善。** 舊例 `zc_close_store` 現只登錄一次。七組功能模組會在啟動時接續加入長度表，仍需要跨模組重複檢查。`Online::send()` 已記錄傳送錯誤並交回斷線流程，原來的 C++ 例外直接結束程式路徑已改善。底層阻塞式 I/O 和 POSIX `SIGPIPE` 問題仍待驗證。 [長度表](../../ro_core/src/protocol.cpp#L119) · [註冊入口](../../ro_client/src/app/main.cpp#L3815) · [送出錯誤處理](../../ro_client/src/app/main.cpp#L1793) · [socket 送出](../../ro_core/src/net.cpp#L96) |

### 後續重構的切入點

1. **先整理功能模組與主迴圈的交界。** 新增視窗已有各自的資料與渲染模組，沿用這個拆分。`main.cpp` 仍約 9,800 行，需手動清空每個模組的 outbox、同步視窗狀態、攔截輸入並負責腳本測試。先把登入／重連、視窗事件路由和測試腳本移出主迴圈，再從郵件與物品選擇抽取可獨立驗證的操作狀態。 [outbox](../../ro_client/src/app/main.cpp#L1775) · [視窗群組](../../ro_client/src/ui/game_windows.cpp) · [連線管理](../../ro_client/src/app/reconnect.cpp)
2. **讓封包相容性有一處可驗證入口。** `WindowData`、`MailRefineData`、`CompanionData` 與其他模組各自有長度登錄，有些也各自實作小型 `Out`。保留領域分檔，把共同的 LE 寫入與長度登錄檢查集中。加一個全模組共用長度表測試，明列預期覆寫，再跑登入、交易、郵件和 UI 回覆的固定 bytes。 [通用視窗](../../ro_client/src/ui/window_data.cpp) · [郵件／精煉](../../ro_client/src/windows/mail_refine_data.cpp) · [同行角色](../../ro_client/src/windows/companion_data.cpp) · [玩法資料](../../ro_client/src/windows/world_info_data.cpp)
3. **把效果與渲染按時鐘和 pass 驗收。** 水面、遮擋、天氣、身體效果、武器、手推車和順序參數已有各自模組。把主迴圈中仍混在一起的效果排程及資源所有權集中，讓 render pass 明確接收時間、深度和混色情境。既有 `effect_row_fields`、`render_gaps` 可保留；另用固定鏡頭與時間戳驗證地圖、天氣、前後景效果和角色疊層。 [遮擋 pass](../../ro_client/src/render/map_renderer.cpp#L367) · [效果排程](../../ro_client/src/effects/effect_order.cpp) · [測試定義](../../ro_client/CMakeLists.txt#L117)
4. **將新工具與 GUI 驗收接到 CI。** 新資料產生器已有多個用途，先為小型 fixture 明列輸出欄位與來源版本。使用相同輸出餵 C++ 載入器；再把這次本機可跑的 GUI 相關離線測試加入 CI。目前預設 workflow 仍以 core 為主，容易漏掉介面整合問題。 [世界資訊產生器](../../tools/datagen/build_world_info.py) · [介面資料產生器](../../tools/datagen/build_ui_partials.py) · [CI](../../.github/workflows/ro-core.yml)

## 原始審查基線

審查日期為 2026-12-05。以 `c356a46` 及審查時的工作樹為準，盤點自有原始碼、標頭、測試、工具、CMake、CI 與本機測試伺服器，共 106 個檔案。審查期間工作樹仍在變動（例如新增小地圖），行號以審查當時為準。六個上游子模組只當參考來源。這是靜態審查，看的是各自有模組的入口、狀態與資料流、錯誤路徑和測試，沒有實際跑 GUI、CTest 或 Docker。本文補充先前的[線上功能 review](issues/code-review-2026-12-05.md)與[地形明暗問題](issues/terrain-flat-shading.md)。

## 優先處理的正確性問題

| 優先 | 問題與影響 | 修正與驗收 |
| --- | --- | --- |
| P1 | **換圖失敗會留下空的 renderer。** `enter()` 先清除 renderer，再讀地圖並建立新的 renderer。若資源缺失、解析或 GPU 初始化失敗，`Online::update()` 捕捉例外後主迴圈仍可往下畫圖，後續解參考空指標。目前的地圖名稱也可能比 renderer 先更新。 | 先建立完整候選場景，確認成功後一次替換。以缺 GND 及 renderer 初始化失敗各測一次，確認畫面能顯示失敗原因，且不再使用空 renderer 或把舊場景當成已成功進入新圖。 [換圖](../../ro_client/src/app/main.cpp#L474) · [線上更新](../../ro_client/src/app/main.cpp#L1020) |
| P1 | **模型載入失敗時可能保留未成立的索引。** `load_map_scene()` 在 `legacy_pivot()` 和 `push_back()` 前就寫入 asset 索引。若 pivot 計算失敗，`failed_models` 有紀錄，但 placement 仍拿到索引。後續可能讀到另一個模型，或存取索引範圍外。 | 等模型完整加入後才發布索引，並將「索引存在就必定指向有效 asset」定為場景契約。新增一個可解析但 pivot 失敗的模型，分別放在正常模型之前、之後，確認失敗 placement 為空。 [場景組裝](../../ro_core/src/map_scene.cpp#L92) · [renderer 使用索引](../../ro_client/src/render/map_renderer.cpp#L228) |
| P2 | **換圖時 OpenGL program 的生命週期缺一段。** 每個 renderer 建立自己的 program，解構時釋放 buffer、VAO 和 textures，未見釋放 program。shader 編譯或連結丟例外時也可能留下已建立的物件。貼圖 fallback 會把共用白色貼圖 ID 記進多個快取項，再和 `white_` 各自釋放，所有權不明確。 | 先為 shader、program、buffer、VAO、texture 定義單一所有者，確保部分建構失敗也會清理，並在 GL context 存活時釋放。測試多次換圖及 shader 建構失敗，追蹤物件建立和銷毀數。 [GL 建立](../../ro_client/src/render/map_renderer.cpp#L69) · [解構與貼圖 fallback](../../ro_client/src/render/map_renderer.cpp#L254) · [GL loader](../../ro_client/src/render/gl.hpp) |
| P2 | **封包長度表會靜默覆蓋重複值。** `add_known_lengths()` 內的 `zc_close_store` 重複註冊，兩筆目前都是 `2`。外部長度表先載入，再由手寫表覆蓋。目前沒有證據顯示重複項造成錯包，但兩筆長度不同時，很難查出最後用的是哪一筆。 | 將接收長度與發送編碼各自管理，保留明確的版本覆寫語意，同一來源的重複項應在測試或建置時報出。用本機 rAthena 版本及 fixture 核對變動長度、TCP 拆包／併包和相依的欄位長度。 [長度表](../../ro_core/src/protocol.cpp#L118) · [表載入順序](../../ro_core/src/net.cpp#L276) |

先前 review 提到的背包索引、彈藥狀態、重疊視窗、阻塞 I/O 與外觀表技能依賴，改到相關模組時要逐項複核。工作樹之後又加了功能，重構前要依當時的程式碼和測試結果，判斷哪些問題還會觸發。

## `ro_client`

| 範圍 | 觀察與重構建議 | 驗收 |
| --- | --- | --- |
| 程式入口與主迴圈 | `main.cpp` 約四千行，混合參數、資源搜尋、登入、世界座標、SDL 事件、UI、渲染與測試模式。先把參數和 `--*-test` 情境移到各自檔案，再讓主迴圈明確依序處理收包、狀態更新、輸入和繪製。抽離以資料依賴為準，避免把原本互相依賴的 lambda 原樣搬到多個檔案。 [入口與資料結構](../../ro_client/src/app/main.cpp#L64) · [主迴圈](../../ro_client/src/app/main.cpp#L1988) | 既有離線、線上、截圖和測試旗標維持相同入口與輸出。 |
| 線上狀態 | `Online::handle()` 同時改角色移動、背包、倉庫、交易、隊伍、技能與對話，UI 又在其他區段讀取版本計數和待處理清單。保留一個 Map session，由移動、物品、技能和社交各自擁有狀態。把解碼後的事件交給對應狀態處理，再以唯讀快照和 UI 事件呈現。先拆背包／倉庫，因為可透過既有封包和索引清楚定義輸入。 [封包處理](../../ro_client/src/app/main.cpp#L1088) · [背包模型](../../ro_client/src/windows/inventory_window.hpp) · [交易面板](../../ro_client/src/windows/trade_window.hpp) | 依序重播清單頭尾、拾取、使用、裝備、交易取消與斷線；檢查重複 ACK、關窗和換圖後的狀態。 |
| UI 層級、輸入和焦點 | 視窗已有共用 `Placement`，但繪製、滑鼠命中、滾輪、拖放與文字輸入在主迴圈各自決定順序。由同一串視窗層級導出繪製及反向命中，集中管理 modal、鍵盤焦點、文字輸入與拖曳來源。保留背包、技能、隊伍、商店等視窗各自的版面。 [共用 UI](../../ro_client/src/ui/ui.hpp) · [聊天](../../ro_client/src/ui/chat_box.cpp) · [NPC 對話](../../ro_client/src/ui/npc_dialog.cpp) · [商店](../../ro_client/src/windows/shop_window.cpp) · [組隊](../../ro_client/src/windows/party_window.cpp) · [快捷列](../../ro_client/src/ui/hotkey_bar.cpp) | 覆蓋視窗重疊、禁用按鈕、拖出後取消、繁中輸入及不同 DPI 的命中；同時驗證點地行走不會穿透視窗。 |
| 繪製、文字與小地圖 | overlay 和 billboard 每次都把像素送進 `glTexImage2D`，即使 UI 的 CPU 影像已有 dirty cache。名稱、傷害與對話等不同生命週期的文字也共用以文字為鍵的快取。先量測每幀上傳次數、資料量與長時間快取大小，再分常駐 UI、暫態文字和角色影格管理。小地圖可保留背景快取，只重繪圖示和座標；GAT 輸入應集中驗證尺寸。 [上傳路徑](../../ro_client/src/render/map_renderer.cpp#L350) · [文字繪製](../../ro_client/src/render/text.cpp) · [小地圖](../../ro_client/src/ui/minimap.cpp) | 以固定地圖、同樣的角色數和鏡頭量測幀時間與上傳量，再比對文字清晰度、透明邊與小地圖方向。 |
| 相機、角色與資源 | 遊戲相機、格位射線、移動及動畫狀態和資源解析都集中在入口。把格位與世界座標轉換集中，保留目前 GAT 行走、GND 地形和 RSW／RSM 轉換的分工。角色與掉落物的 sprite 快取應以相同生命週期和失效條件管理。 [相機與點地](../../ro_client/src/app/main.cpp#L349) · [矩陣](../../ro_client/src/render/math.hpp) · [RSM 擺放](../../ro_core/src/map_scene.cpp#L119) | 用四個方向、非正方形地圖、坡面及站立／行走影格驗證；地形法線修正維持獨立變更。 |

## `ro_core`

| 範圍 | 觀察與重構建議 | 驗收 |
| --- | --- | --- |
| GRF、VFS 與路徑 | GRF 索引、解壓、舊版加解密、CP949 轉碼和目錄掛載集中在 `grf.cpp`。保留公開 `Vfs` API，把 GRF 容器解析、路徑解碼與掛載來源各放到適合的位置。若需要新增掛載型別，再考慮額外介面。 [GRF／VFS](../../ro_core/src/grf.cpp) · [檔案映射](../../ro_core/src/mapped_file.hpp) · [Cipher fixture](../../ro_core/tests/grf_cipher_test.cpp) | 保留後掛載優先、跨平台路徑、`0x102`／`0x200`／`0x300` 和已知 DES 結果。 |
| 二進位格式 | SPR／ACT、GAT、GND、RSW 和 RSM 各有讀取器或 LE 輔助函式。先共用有界取樣、LE 整數／浮點、資料筆數檢查與偏移錯誤資訊。保留每種格式的字串、版本與寬鬆政策，包含舊資源尾端及 GAT 非有限高度的處理。貼圖先保留獨立的列序和像素格式規則。 [SPR／ACT](../../ro_core/src/sprite.cpp) · [GAT](../../ro_core/src/gat.cpp) · [GND](../../ro_core/src/gnd.cpp) · [RSW](../../ro_core/src/rsw.cpp) · [RSM](../../ro_core/src/rsm.cpp) · [貼圖](../../ro_core/src/texture.cpp) | 每次遷移一種格式，使用既有有效檔、截短檔、版本邊界與合成長度錯誤做回歸。 |
| 地圖、路徑、網格及模型 | `MapScene` 同時持有解析資料、擺放、地形三角形與載入診斷。先定義資源索引契約，再將載入診斷和建網格的階段明確化。保留 `rsm_pose`、`rsm_mesh` 分工。GAT 的 A* 有不同路徑規則，先用測試定義預設與 rAthena 的步數、角落通過條件及路徑成本，再提取可共用的規則部分。 [場景](../../ro_core/src/map_scene.cpp) · [地形與光照圖](../../ro_core/src/terrain.cpp) · [地圖尋路](../../ro_core/src/gat.cpp) · [動畫取樣](../../ro_core/src/rsm_pose.cpp) · [模型網格](../../ro_core/src/rsm_mesh.cpp) | 同一批地圖比較三角形、空 placement 與缺檔清單；固定 GAT fixture 對照確切路徑。 |
| 外觀、合成與點陣 | `AppearanceDb` 負責 JSON 索引、裝備外觀規則、資源解析與技能資料。可先用單一資料契約定義可選表、世代與來源資訊，再整理 header 及 parser。`has_part()` 目前透過例外表示查無資料，適合改成明確的可選查找，必需的身體資源仍以具體錯誤回報。保留紙娃娃輸出繪圖指令及 CPU 點陣化的現有邊界。 [外觀索引](../../ro_core/src/appearance.cpp) · [合成](../../ro_core/src/paperdoll.cpp) · [點陣化](../../ro_core/src/sprite_raster.cpp) | 用舊版和新版 JSON、Doram、盾、披風、多欄頭飾及八方向影格驗證。同樣輸入應維持腳底原點、層序及輸出像素。 |
| 協定與連線 | 版本、opcode、長度、欄位偏移分布在協定標頭、codec、測試、外部長度表及 Docker。先建立 20260219 的版本描述與可核對的來源，再按登入、地圖、物品、社交等功能拆 codec。將 socket I/O 與登入流程分開測試，讓 GUI 和 `ro_connect_test` 共用連線生命週期與失敗語意。 [封包定義](../../ro_core/include/ro/protocol.hpp) · [編解碼](../../ro_core/src/protocol.cpp) · [Socket](../../ro_core/src/net.cpp) · [測試伺服器版本](../../server/rathena.Dockerfile) | 同版本的 golden bytes、固定／變動長度、錯誤長度、連線超時和登入重跑結果可對照，先保留現有 API。 |

## `ro_studio`、資料工具與專案基礎設施

| 範圍 | 觀察與重構建議 | 驗收 |
| --- | --- | --- |
| Studio 資源載入 | `StudioWindow` 同時控制設定、掛載、樹狀索引與預覽。Client 有另一份類似的搜尋與優先順序邏輯。共用搜尋及排序規則，Qt 設定、記憶掛載與對話框由 Studio 負責。啟動時先完成一批掛載再建樹，用實際成功數回報。 [Studio 掛載與搜尋](../../ro_studio/src/studio_window.cpp#L103) · [資源樹](../../ro_studio/src/studio_window.cpp#L275) · [Client 搜尋](../../ro_client/src/app/main.cpp#L228) | 比對多封存覆蓋順序、自動／手動掛載、單一封存載入失敗和繁中／韓文路徑。 |
| Studio 紙娃娃與匯出 | 即時預覽、表格試穿、控制項狀態與序列匯出集中在視窗。可提取共同的 pose 建立與序列規劃，再以 Qt canvas 顯示。匯出的同尺寸畫布可先收集邊界，再批次拷貝像素並逐張寫出；用量測決定是否值得改為兩次點陣化。 [Studio 預覽](../../ro_studio/src/studio_window.cpp#L617) · [匯出](../../ro_studio/src/studio_window.cpp#L738) · [畫布](../../ro_studio/src/sprite_canvas.cpp) · [物品模型](../../ro_studio/src/item_model.cpp) | 保留 CLI 預設、裝備衝突規則、八方向輸出命名、對齊、透明像素和匯出張數。 |
| Python 產生器與外觀稽核 | 產生器同時讀 LUB、伺服器資料、JS 參考表，選優先來源並產生 JSON。可先把各資料來源轉成正規化資料，再讓純映射流程建立索引。將技能表明列可選，保留資料來源缺失的診斷。稽核與 Studio 共用裝備部位和候選圖查找語意，讓稽核集中處理資料品質與報表。 [產生器](../../tools/datagen/build_appearance.py) · [稽核工具](../../tools/src/appearance_audit.cpp) · [外觀契約](../../ro_core/include/ro/appearance.hpp) | 固定小型 fixture 核對映射結果順序，分別驗證精簡／完整資源、來源覆蓋和輸出穩定性。 |
| 命令列工具與 Lua 建置 | `ro_grf_tool`、`ro_lub_dump`、`ro_connect_test` 各自維持小型入口。共用目前重複的執行環境與掛載選項即可。Lua loader 由 CMake 字串替換生成，雖已有 marker 檢查，仍建議以明確可審查的相容補丁和 fixture 說明 32／64 位 LUB 差異。 [GRF CLI](../../tools/src/grf_tool.cpp) · [LUB 匯出](../../tools/src/lub_dump.cpp) · [連線工具](../../tools/src/connect_test.cpp) · [UTF-8 參數](../../tools/src/utf8_args.hpp) · [Lua 建置](../../tools/CMakeLists.txt) | 保留退出碼與 stdout 資料格式，測試中英韓路徑、32／64 位 LUB 及無資源環境下的錯誤。 |
| CMake、安裝與 CI | CI 一般 push／PR 目前只跑 macOS，也未觸發兩個 GUI 的路徑，且 GUI 選項預設關閉。安裝會掃描各執行檔旁的所有 DLL，Qt 另執行部署工具。先建立最小 core、GUI compile smoke 與乾淨目錄安裝驗證。等確認現行套件依賴後，再縮小安裝檔案集合，並單獨驗證 macOS app bundle。 [根 CMake](../../CMakeLists.txt) · [Client CMake](../../ro_client/CMakeLists.txt) · [Studio CMake](../../ro_studio/CMakeLists.txt) · [CI](../../.github/workflows/ro-core.yml) | Windows／Linux／macOS 分開公開建置與測試結果，GUI 能建置後再加入可使用自製資源跑的 smoke test。 |
| 本機伺服器 | Compose 有 DB health check，但 login、char、map 啟動用固定 `sleep` 排序。初始化 SQL 只在資料卷首次建立時應用。導入明確的就緒檢查，把測試帳號、測試資料準備和伺服器生命週期分開，讓既有卷也能補入新 fixture。保持所有測試服務在本機使用。 [Compose](../../server/docker-compose.yml) · [啟動腳本](../../server/start.sh) · [測試資料](../../server/sql/03-test-account.sql) · [伺服器映像](../../server/rathena.Dockerfile) | 驗證乾淨卷、既有卷、啟動慢和單一服務退出時的行為，以及兩個測試帳號能進圖。 |
| 測試結構 | 現有解析、場景、外觀、紙娃娃及封包 fixture 已提供回歸基礎。`protocol_test.cpp` 可按協定領域拆分，保留一組完整登入／進圖 bytes 測試。新增測試應優先覆蓋 GUI 事件、狀態更新與失敗路徑，這些是單純 codec 測試看不到的行為。 [測試入口](../../ro_core/CMakeLists.txt#L25) · [協定測試](../../ro_core/tests/protocol_test.cpp) · [場景測試](../../ro_core/tests/map_scene_test.cpp) · [資源普查](../../ro_core/tests/manual_map_survey.cpp) | CTest 可在沒有 twRO 檔案時跑，實際資源普查單獨帶固定資料版本執行。 |

## 建議實作順序

1. **固定可回歸的基線。** 先對現有工作樹記下 build options、協定版本、測試資料與 GUI 截圖。新增換圖失敗、模型索引和 GL 建構失敗的最小案例，各自修正。
2. **拆出線上狀態與 UI 路由。** 先獨立背包／倉庫的事件處理，再整合輸入順序及焦點。每一批都跑裝備、撿取、商店和交易，保留現有快捷鍵。
3. **整理協定及 socket。** 在長度與欄位可驗證後按領域拆分，配合 GUI 與無畫面工具核對相同流程。把重連、timeout 和跨圖的狀態處理分成可測試的變更。
4. **收斂資源與資料流程。** 共用搜尋，逐檔案格式整理基本讀取器，再針對外觀資料與 Studio 匯出建立可重跑 fixture。
5. **依量測改善渲染與發布。** 先確認 GPU 上傳、幀時間和包裝依賴，再調整快取、建置矩陣、安裝和本機伺服器生命週期。

每一批都保留原有入口與可驗收範圍。相容性調整、畫面改動與純搬移分開提交，出現回歸時才分得出是規則、渲染還是程式結構造成的。
