# 22 C++ 客戶端 MCP 除錯實作清單

目標是在本機測試服重現一次技能問題，讓 LLM 取得同次施放的輸入、伺服器結果、特效畫面與音訊診斷，也能重拍固定場景的地形接縫。先在現有 C++20／SDL3 客戶端加上可直接測試的控制介面，再以獨立程序提供 MCP。首版（MCP-01 至 10）已於 2026-12-07 實作，勾選表示驗收完成，未勾選的項目在狀態欄列出還缺什麼，用法與實測見[客戶端控制介面與 MCP](ro-client-features/mcp-control.md)。 [Rust 版對照](../research/clients/rustnarok-client/mcp-debugging.md) · [目前客戶端缺口](../research/client-research/09-client-gap-review.md)

## P0 建立可重現的客戶端控制介面

- [x] **MCP-01 共用輸入路徑。** 盤點 `--ui-test` 的點擊、游標與快捷鍵。讓腳本和新控制介面共用同一個輸入入口，保留 SDL 座標、UI 命中、焦點和快捷鍵規則。以有界命令佇列把跨程序請求交給主執行緒，在一個明確的影格階段處理。驗收時對同一個視窗分別用真實輸入、現有腳本和控制命令，三者應得到相同視窗及焦點狀態。 [遊戲迴圈](../../ro_client/src/app/client_app.cpp#L186) · [現有腳本](../../ro_client/src/app/client_app.cpp#L227) · [SDL 輸入](../../ro_client/src/app/client_events.cpp#L14) **狀態（2026-12-07）**：已實作：`ClientApp::run_control()` 在 `handle_events()` 前把請求轉成 SDL 事件，點擊沿用 `--ui-test` 的 `push_click`。真實輸入／腳本／控制命令三方的狀態對照尚未做。 [實作紀錄](ro-client-features/mcp-control.md)
- [x] **MCP-02 查狀態與截圖。** `state` 先回傳場景、地圖、角色格子、載入狀態、開啟視窗、焦點、瞄準狀態、可見單位的畫布範圍與 `frame_seq`。截圖沿用 framebuffer 讀取，在 render 完成、swap 前擷取，回傳 PNG 和同一個 `frame_seq`。保留現有 BMP 腳本行為。驗收時在 100%／150% DPI 與視窗縮放後，用狀態中的座標點中相同目標，截圖須對應該影格。 [現有截圖](../../ro_client/src/world/world.cpp#L69) · [截圖與 swap](../../ro_client/src/app/client_app.cpp#L352) **狀態（2026-12-07）**：已完成：`state` 與 `present()` 內的 PNG 截圖，縮放 1.5 與 2 實測過。 [實作紀錄](ro-client-features/mcp-control.md)
- [x] **MCP-03 等事件與超時。** 用有界事件紀錄，欄位先有 `seq`、時間、影格、類型及必要的事件資料。`wait_event` 接受 `after_seq`、類型、逾時和必要條件。先取得事件游標再執行輸入，等待時從游標後查找，避免漏掉快回應。佇列溢出、換圖失效與關閉要能回報失敗原因。測立即、延後、未收到與多筆相同事件，確認客戶端持續更新。 [線上更新](../../ro_client/src/app/client_update.cpp#L138) · [Rust 等待實作](../../upstream/rustnarok-client/src/control.rs#L451) **狀態（2026-12-07）**：已完成：`ro_client/src/control/control_events.cpp`，`ro_control_test` 測立即、延後、逾時、溢出、換圖與關閉。 [實作紀錄](ro-client-features/mcp-control.md)

## P1 串起技能與音效證據

- [ ] **MCP-04 追蹤單次施放。** 在快捷鍵／技能入口建立本地 `action_id`。紀錄技能 ID、施放者、目標或格子、詠唱、伺服器結果與失敗原因。用來源、技能、目標和時間關聯事件。協定無法唯一歸因時，把候選事件標成未確定。驗收涵蓋施放成功、伺服器拒絕、取消詠唱、延遲命中，以及其他角色同時使用相同技能。 [快捷鍵與技能入口](../../ro_client/src/app/client_actions.cpp#L708) · [技能封包處理](../../ro_client/src/net/online_skills.cpp#L17) **狀態（2026-12-07）**：已實作，待驗收：冰箭術成功案例實測通過；伺服器拒絕、取消詠唱、多人同技能尚未實測。 [實作紀錄](ro-client-features/mcp-control.md)
- [ ] **MCP-05 區分效果排程、繪製與地面單位。** 紀錄選到的效果 ID、資源路徑、排程影格與實際繪製影格。地面單位事件保持獨立。可選擇同一個低干擾場景做局部像素比對。測僅詠唱、僅地面單位、缺素材、短效與延遲效果，報表應能區分每一種。 [效果繪製](../../ro_client/src/render/render_effects.cpp) · [現有離線掃描](../../ro_client/src/sweep/effect_sweep.cpp) · [既有分類缺陷](../research/client-research/09-client-gap-review.md) **狀態（2026-12-07）**：已實作，待驗收：`effect`／`effect_draw`／`skill_unit`／`asset_missing` 事件；僅地面單位、缺素材與延遲效果尚未實測，像素比對未做。 [實作紀錄](ro-client-features/mcp-control.md)
- [ ] **MCP-06 音效分階段回報。** 讓 `Audio::play()` 暴露查找路徑及結果，區分缺檔、解碼失敗、靜音、節流、無裝置、stream 失敗及已送入裝置。保留現有使用端依賴的播放與節流行為，再讓掃描與 trace 讀取同一份結果。用自製 WAV 和無裝置環境測各分支。另以已知可播放技能驗證實機可聽，並將聽辨結果獨立記錄。 [播放實作](../../ro_client/src/audio/audio.cpp#L24) · [效果音訊呼叫](../../ro_client/src/render/render_effects.cpp#L518) **狀態（2026-12-07）**：已實作，待驗收：`Audio::play_result()` 八種結果，`ro_audio_result_test` 測無裝置分支；實機聽辨待人工記錄。 [實作紀錄](ro-client-features/mcp-control.md)
- [ ] **MCP-07 整合現有掃描。** 讓手動控制與 `--skill-sweep` 共用事件紀錄。保留封包結果、效果與音效各自的欄位，並保留前次嘗試。單職驗收及失敗重跑時，全量原始資料仍可追溯。掃描報表的驗收和優先順序沿用缺口總表。 [C++ 掃描輸出](../../ro_client/src/sweep/skill_sweep.cpp#L105) · [Python 報表](../../tools/testing/skill_sweep.py#L191) · [既有工作](20-project-gap-and-bug-master.md) **狀態（2026-12-07）**：已實作，待驗收：掃描自動寫 `OUT/events.jsonl` 與 `sweep_row`，尚未在掃描中實跑。 [實作紀錄](ro-client-features/mcp-control.md)

## P2 接上 MCP 與回歸場景

- [x] **MCP-08 本機傳輸。** 控制介面由測試參數顯式開啟。Windows 先做 loopback 加每程序 token，其他平台再選 Unix socket。限制請求和圖片大小、佇列長度及等待時間。測未啟用、錯誤 token、超時、重啟及請求中斷。 **狀態（2026-12-07）**：已完成（Windows loopback）：token、上限、逾時、重啟與取消見 `adapter_check.py`；Unix socket 留待其他平台。 [實作紀錄](ro-client-features/mcp-control.md)
- [x] **MCP-09 MCP 轉接。** 用獨立 stdio 程序提供下表工具。工具名稱、欄位及巢狀操作逐層驗證。模式由測試程序啟動時決定，限制可見狀態和可用操作。首版連接已啟動的測試客戶端，沿用既有本機登入方式。驗收時從 MCP host 列工具、呼叫、取消等待、關閉與重連，並查錯誤不會發送遊戲輸入。 **狀態（2026-12-07）**：已完成：`tools/mcp/ro_client_mcp.py`，以腳本模擬 host 驗收 18 項；尚未接實際 MCP host。 [實作紀錄](ro-client-features/mcp-control.md)
- [ ] **MCP-10 回歸場景。** 先寫兩個可直接執行的測試腳本。技能場景固定於本機 rAthena `20260219`，先用冰箭術當正例，再記錄使用者回報的無聲技能。地形場景固定鏡頭、地圖、位置、解析度和光照，輸出坡面接縫與應保留的牆面硬邊。每次交付 commit／執行參數、事件紀錄、PNG、音效結果及失敗步驟。 [本機連線基準](../research/server-research/m1b-packets-20260219.md) · [地形診斷](../archive/issues/terrain-flat-shading.md) **狀態（2026-12-07）**：已實作，待補案例：`tools/mcp/scenarios/skill_case.py`（冰箭術通過）與 `terrain_case.py`；使用者回報的無聲技能尚無 ID。 [實作紀錄](ro-client-features/mcp-control.md)

| 首版 MCP 工具 | 輸入與輸出 |
| --- | --- |
| `state` | 可選欄位清單。回傳當前可見狀態、畫布尺寸和影格編號。 |
| `input` | 明確列出的點擊、游標、按鍵與輸入文字。回傳請求是否被接收及事件游標，遊戲成功另由事件確認。 |
| `wait_event` | 事件類型、`after_seq`、逾時、可選的 `action_id` 或技能／來源條件。回傳符合事件、逾時或紀錄已被淘汰。 |
| `screenshot` | 可選裁切。回傳 PNG、畫布資訊與 `frame_seq`。 |

## P3 精準畫面診斷

- [ ] **MCP-11 動畫步進。** 先只替換該測試場景需要的特效動畫時鐘，提供 pause／step／resume，保留網路、輸入和逾時的真實時間。記錄事件進來和被畫出的影格。驗收時同一短效在相同步長下可重拍，暫停期間能處理伺服器事件和正常離開。 [現有畫面推進](../../ro_client/src/app/client_update.cpp#L1156) · [Rust 時鐘](../../upstream/rustnarok-client/src/control.rs#L784)
- [ ] **MCP-12 地形診斷快照。** 若固定截圖已能重現亮暗接縫，加入法線／直射光、lightmap 和深度／線框三種診斷畫面，取得指定位置的頂點法線及 lightmap 資訊。先驗證連續坡面兩側的接縫，再測牆面與硬邊。 [地形法線](../../ro_core/src/terrain.cpp#L25) · [Rust 對照與診斷方法](../archive/issues/terrain-flat-shading.md)

**首版完成條件。** 一個 MCP host 能連到本機測試 client，透過四項工具重現已知技能案例，留下同次施放的事件序列、畫面和音效診斷。地形案例可用同一套控制介面重新拍攝。共享聊天、代登入及可選的語意點擊留待另行規劃。

## 首版後可加的診斷能力

Rust 版已有截圖、狀態、事件等待、封包摘要與動畫步進，上游的場景腳本也能操作、斷言及比對截圖。下列擴充針對本專案的 twRO 資源、技能音效、地圖與測試服，把這些觀測結果串成可重現、可比較的證據。工具名稱是實作提案，可先從同一份診斷資料延伸。 [Rust 已有能力](../research/clients/rustnarok-client/mcp-debugging.md) · [上游場景工具](../../upstream/rustnarok-client/.claude/skills/rustnarok-dev/visual.py)

| 項目 | 想回答的除錯問題與建議能力 | 驗收方式 |
| --- | --- | --- |
| **MCP-13 技能因果時間線** `explain_action` | 「這次冰箭術停在哪一關？」用 `action_id` 查輸入、伺服器結果、cue、資源、繪製與音效，每個節點帶事件序號和證據。標出最後觀測到的階段與資料缺口。沿用 MCP-04 至 06 的欄位。 | 同場有兩個角色施放同技能，結果能分別歸因或回傳歸因未確定。僅收到詠唱、拒絕與成功未繪製各有可辨識的時間線。 |
| **MCP-14 資源查找解釋** `inspect_asset` | 「這次到底讀了哪份 WAV、STR、SPR 或 LUB？」輸出請求名稱、正規化路徑、資源掛載優先序、命中來源、覆寫表列與解碼結果。只查已掛載的資源名稱。 [VFS 讀取](../../ro_core/src/grf.cpp#L391) | 同名素材存在兩個來源時能指出勝出的來源及順序。錯路徑、安全之壁的重複目錄及無效 WAV 能各自辨識。 |
| **MCP-15 音訊訊號取樣** `capture_audio_probe` | 「音效有排入，但真的產生非零聲音嗎？」針對一次施放從客戶端可觀察的 PCM 階段取短樣本，回傳峰值、RMS、聲道、取樣率及取樣點。只有接得到混音輸出時才提供混音結果，裝置輸出另有驗證。 | 用正常測試 WAV、全靜音 WAV 與無裝置場景，能分辨非零訊號、零訊號和無裝置。採樣結果附階段，能看出數值屬來源 PCM 或混音。 |
| **MCP-16 指定像素與渲染階段** `inspect_pixel` | 「坡面這點為什麼比隔壁暗？」以固定鏡頭與影格取樣兩點，回傳命中的 tile／三角形、法線、lightmap 與可取得的深度資料。測試模式按需輸出法線、地形光照或渲染階段圖層。沿用 MCP-12 的地形快照。 | 在同一坡面跨接縫取兩點，能比對幾何與光照數值。另用牆面硬邊和刻意遮擋的特效確認圖層與可見性。 |
| **MCP-17 離線重播與首次差異** `replay_case` | 「改動後從哪一個事件或影格開始不一樣？」匯出版本、固定輸入、去敏後的已解碼事件、隨機種子及相對時間。只在離線測試實例向客戶端事件層重播。同一個案例在兩個 build 上比較選定狀態、事件和影像。 | 同一建置重播兩次，在既定容差內一致。已知回歸能指出第一個不同的狀態欄位或影格。測試資料不含登入資訊。 |
| **MCP-18 測試服前置狀態** `setup_test_case` | 「接手的人怎麼重現同樣的地圖、職業、裝備和目標？」從本機測試專用情境目錄選定固定案例，設定測試角與目標，驗證前置條件，再開始操控。遇到失敗可重置本輪資料。 [現有測試服](../../server/docker-compose.yml) · [GM 測試手冊](../guides/13-gm-test-command-list.md) | 重複執行同一案例得到一致的初始狀態。案例失敗後能回到可重跑的狀態。操作範圍固定在本機測試服。 |
| **MCP-19 短時間效能取樣** `profile_scene` | 「卡一下是 GRF 讀取、解碼、主執行緒等待還是繪圖？」在固定場景的時間窗收集影格耗時、各階段耗時、快取命中與上傳量。若 GPU 支援時間查詢，單獨列 GPU 時間。 | 同樣的冷啟／暖啟進圖各重跑，輸出樣本數、P50／P95 與最慢影格，能定位人工加上的已知延遲。 |
| **MCP-20 問題證據包** `export_issue_bundle` | 「客戶端卡住後，Claude 能拿到哪些線索？」由控制端保留最後幾個已確認狀態和命令，再匯出版本、場景、相關事件、PNG、音效摘要、崩潰日誌與重現步驟。 | 模擬逾時或程序退出，控制端仍能匯出已收集的資料，並標明缺失證據。匯出包可在另一個工作區用無帳密的案例讀取。 |

建議先做 **MCP-13 至 16**。技能時間線與資源查找先回答特效或音效在哪一步中斷，音訊取樣和像素診斷再處理「已排程，玩家卻沒聽到或沒看到」的案例。已有穩定的重現資料後，再做離線重播、測試情境、效能與證據匯出。
