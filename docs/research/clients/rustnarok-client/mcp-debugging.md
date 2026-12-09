# rustnarok-client MCP 的控制能力與除錯用途

核對工作區固定版本 `a44ffce`。以下是原始碼與上游測試腳本的核對結果。本機環境找不到 `cargo`，本輪未建置或連線執行 Rust 客戶端。 [上游專案](https://github.com/kindraywind/rustnarok-client) · [本地固定版本](../../repos.md)

## LLM 怎麼控制遊戲

LLM 呼叫 MCP 工具。獨立的 `rustnarok-client-mcp` 程序透過 stdio 接收逐行 JSON-RPC，再把工具名稱與參數轉成控制 socket 的 JSON 指令。客戶端透過 `winit::EventLoopProxy` 將需讀寫遊戲狀態的工作交給遊戲事件迴圈。滑鼠、按鍵和聊天沿用遊戲的輸入處理，畫面由 renderer 擷取並以 PNG 回傳，狀態則由遊戲物件轉成 JSON。等待事件、封包 trace 和 MCP 收件匣由 socket worker 處理。 [MCP 工具與轉接](../../../../upstream/rustnarok-client/src/bin/rustnarok-client-mcp.rs#L185) · [客戶端轉送](../../../../upstream/rustnarok-client/src/control.rs#L399) · [事件迴圈](../../../../upstream/rustnarok-client/src/main.rs#L5375) · [截圖](../../../../upstream/rustnarok-client/src/control.rs#L1108)

控制端點只在設有 `RUSTNAROK_CLIENT_CONTROL` 時啟用。Unix 使用權限設為 `0600` 的 Unix socket，Windows 監聽 `127.0.0.1` 的臨時 TCP port，並要求連線第一行的 token。`launch` 可從帳密檔啟動並選角，服務保留遊戲程序及登入狀態。預設 `shared=true`，玩家可以用真實滑鼠鍵盤一起操作，遊戲聊天的 MCP 分頁可讓玩家送給代理訊息，並顯示代理操作與回覆。獨占模式忽略玩家真實滑鼠鍵盤，適合固定重現步驟。 [啟動](../../../../upstream/rustnarok-client/src/bin/rustnarok-client-mcp.rs#L225) · [本機通訊](../../../../upstream/rustnarok-client/src/control.rs#L357) · [共享模式](../../../../upstream/rustnarok-client/src/mcp.rs#L24)

## 能操作到什麼程度

| 模式 | 正式列出的工具 | 實際用途 |
| --- | --- | --- |
| `fair`，14 個 | `launch`、`quit`、`screenshot`、`move`、`click`、`wheel`、`drag`、`key`、`type`、`say`、`inbox`、`reply`、`state`、`wait` | 逐步登入、移動、透過畫面選目標、與 NPC 對話、買賣、穿裝、拖曳快捷欄、聊天及施放技能。可讀結構化的視窗、玩家與對話狀態，並等待具名事件。 |
| `assist`，18 個 | 增加 `click_unit`、`click_item`、`click_cell`、`cell_point` | 可依當前單位 ID 或格子座標選擇實際可點位置，取得更多畫面可見的提示。單位隱藏、在畫面外或被遮住時，語意點擊可回報失敗。 |
| `all`，20 個 | 再加 `clock`、`trace`，開放 `wait` 的封包比對與暫停參數 | 可看近期封包摘要與除錯狀態、暫停並逐步推進動畫、檢查近期音效。測試帳號如果具有伺服器 GM 權限，可以透過聊天執行建置情境用的 GM 指令。 |

工具分級來自原始碼的註冊清單。未設定模式時預設 `all`。狀態欄位另有可見性裁切。轉職、精煉、給道具等結果仍由伺服器規則與帳號權限決定。一般 UI 流程由 LLM 一步步讀狀態、選動作、等回應，長任務仍仰賴場景條件和模型的判斷。上游另有給外部程式用的測試級 auto-hunt socket 介面，在正式 MCP 工具清單外，決策由外部程序負責。 [工具清單](../../../../upstream/rustnarok-client/src/bin/rustnarok-client-mcp.rs#L24) · [模式預設](../../../../upstream/rustnarok-client/src/play.rs#L37) · [狀態裁切](../../../../upstream/rustnarok-client/src/control.rs#L2775) · [外部程式介面](../../../../upstream/rustnarok-client/src/autohunt.rs#L1)

## 怎麼拿來 debug

| 問題 | 可以怎麼做 | 結果怎麼判讀 |
| --- | --- | --- |
| 技能有詠唱、沒有特效 | `wait` 用 `do` 送快捷鍵或點擊，等待這次施放的具名客戶端事件。場景具備條件時用事件等待加 `pause`，接著 `clock step`、`screenshot`，對照對應技能的狀態及 log。 | 把輸入、伺服器回應、動畫時間與畫面分開判讀。測試場景中一個動作應只有一個預期來源，避免把隊友或上一招的事件算進來。 |
| 有動畫、沒有聲音 | 確認測試啟用聲音，等待 `Sound <file>` 或查 `state` 的 `sounds_recent`。對照同一招的效果事件和圖像，先用已知可播音效做正例。 | Rust hook 記在找到資料、解碼、通過音量與聲道上限檢查後、加入 mixer voice 前。事件證明這一路走到混音佇列，實際可聽仍需錄音或人工聽辨。缺少事件時，還要額外 trace 才能分辨路徑、解碼、靜音等原因。 |
| 坡面兩個三角形交界明暗跳變 | 固定地圖、位置、鏡頭、解析度和光照，拍修正前後的 PNG。比較坡面接縫，同時保留一道硬邊當對照。 | 可把看到的差異存為回歸案例。定位根因時仍需檢視地形頂點法線、光照與 lightmap 的程式或診斷數據。 |
| 點背包、NPC 或技能沒有反應 | 先查 `state` 的 UI 狀態與焦點，用 `click` 的 hit 判斷落在哪個視窗，再等待預期事件並比對後續狀態。 | 可區分被 UI 攔截、已送出但伺服器拒絕、收到後 UI 未更新。涉及線上操作最好同時保留角色與測試地圖條件。 |

`wait.do` 先設定事件序號標記再執行動作，以免漏掉快回應。封包接收紀錄可早於對應事件送進遊戲迴圈，暫停在已解碼的事件通常較適合截技能。`clock` 暫停的是本地動畫時鐘，伺服器與網路仍照常推進。GUI 事件迴圈若卡死，MCP 只有逾時等外部證據，程序堆疊和記憶體要用原生 debugger 檢查。 [事件等待](../../../../upstream/rustnarok-client/src/control.rs#L451) · [時鐘](../../../../upstream/rustnarok-client/src/control.rs#L784) · [聲音事件](../../../../upstream/rustnarok-client/src/control.rs#L545) · [混音器](../../../../upstream/rustnarok-client/src/sound.rs#L224)

## 本專案可以借鏡的做法

交付順序、程式入口與驗收條件見 [22 C++ 客戶端 MCP 除錯實作清單](../../../development/22-client-mcp-implementation-checklist.md)。

1. 保留 C++20 客戶端與現有 `--ui-test`、`--effect-sweep`、`--skill-sweep`。先把可重用的狀態查詢、截圖、指定事件及單次施法接到本機測試介面。沿用 SDL 的輸入與主執行緒處理，讓 LLM 查到的狀態和玩家實際操作一致。 [現行測試參數](../../../../ro_client/src/app/client_options.cpp#L40)
2. 針對使用者已回報的技能與地形問題，各保留一份可重跑證據。技能記錄動作 ID、伺服器結果、效果 cue、畫面及找檔／解碼／混音／音訊輸出。地形記錄固定場景的 PNG 差異。用簡單的場景腳本執行同一批步驟，再用 MCP 讓 LLM 追查失敗。上游的 `visual.py` 直接用 socket 跑情境與截圖，可供固定回歸參考。 [上游場景工具](../../../../upstream/rustnarok-client/.claude/skills/rustnarok-dev/visual.py) · [本地驗收清單](../../client-research/09-client-gap-review.md)
3. 若加入 MCP，啟動前固定測試模式與帳號，明確拒絕未註冊工具，所有內層命令同樣檢查權限，並用本地白名單決定可讀狀態與可用操作。上游 MCP 對無分級的工具名稱仍轉送，socket 檢查主要擋測試級操作，`launch` 也可在啟動時選模式。這套分級適合作為開發者使用設定。 [MCP 呼叫](../../../../upstream/rustnarok-client/src/bin/rustnarok-client-mcp.rs#L202) · [socket 分級](../../../../upstream/rustnarok-client/src/control.rs#L433)
