# 262 Client 外掛平台與生命週期設計

2026-12-23 · v1 已實作（方案 B：獨立外部程序 Out-of-Process 外掛平台），程式在 `ro_client/src/plugins/`、`ro_client/src/game_api/`、`ro_client/src/login/plugin_consent_box.cpp` 和 `ro_client/src/windows/plugin_ui_window.cpp`。同意框、人工接管和緊急停止已在 `ro_server` 上實測通過，進度與限制見 [267 §7](267-python-agent-implementation.md)。遊戲狀態與 IPC 操作契約見 [261 Client Game API](261-client-game-api.md)。Agent 的核心邏輯、職業規則與 YAML 可修改設定檔分別見 [263](263-client-agent.md)、[264](264-agent-job-profiles.md) 與 [265](265-agent-control-files.md)。

## 1. 核心架構：為什麼採「獨立外部程序＋本機 IPC」（方案 B）

為了達成**「不想一直修改與重編 `ro_client`」**的目標，Client 外掛平台不採用將外掛靜態編進 `ro_client.exe` 的做法，也不強迫外掛與 `ro_client` 綁定脆弱的 C++ DLL ABI，而是採用**「`ro_client` 內建薄 IPC 宿主 ＋ 外掛為獨立外部子程序」**：

1. **`ro_client` 維護版本化核心**：`ro_client` 只負責遊戲主迴圈、透過本機 `127.0.0.1` Loopback Socket 提供 [261 Client Game API](261-client-game-api.md)、檢查外掛權限與控制租約，以及用單一內建模組代繪外掛送來的宣告式小面板與地圖標記。
2. **外掛完全獨立開發、獨立建置、不限語言**：`ro-agent`、DPS 統計、掉落紀錄器等外掛都放在 `ro_client/` 之外的獨立專案，安裝至 `dist/plugins/<id>/`；ro-agent 另有自己的資料夾 `dist/ro-agent/`，開遊戲時用 `--plugin-dir` 告訴 client（§2.2）。外掛要引入 YAML 解析器、換演算法、用 C++ 或 C#（.NET）撰寫，皆與 `ro_client` 無關。
3. **程序隔離與熱重啟**：由宿主監控子程序及租約，重啟不要求重新登入。60 FPS 與一秒內重啟列為 [266 §12](266-plugin-ipc-protocol.md) 的評估目標，包含逾時清理時可能超過。實測 60 FPS 在電腦閒置時達成，一秒內重啟沒達成（[284 §7.1](../28-agent-testing/284-agent-live-results.md#71-效能)）。

| 路徑 | 所屬程序 | 責任 |
| --- | --- | --- |
| `ro_client/src/game_api/` | `ro_client`（宿主） | [261](261-client-game-api.md) 的增量快照、名稱／尋路／射線查詢、輸入仲裁與票據帳本 |
| `ro_client/src/plugins/plugin_manifest.cpp` | `ro_client`（宿主） | 掃描 `plugins/*/plugin.json` 描述檔、檢查 API 版本與權限宣告 |
| `ro_client/src/plugins/plugin_process.cpp` | `ro_client`（宿主） | 按玩家啟用狀態在背景啟停外掛子程序、傳遞單次 Token、監控存活與退避 |
| `ro_client/src/plugins/plugin_ipc_server.cpp` | `ro_client`（宿主） | 擴充既有 [src/control/](../../../ro_client/src/control/control_server.hpp) 為多連線 Loopback NDJSON 伺服器 |
| `ro_client/src/windows/plugin_ui_window.cpp` | `ro_client`（宿主） | 外掛管理視窗（啟停／權限／重啟／緊急停止）及代繪外掛宣告式面板與地圖標記 |
| [Python 專案 `ro_agent/`](267-python-agent-implementation.md)（安裝至 `dist/ro-agent/program/ro-agent/`） | **外部獨立程序** | [263](263-client-agent.md) 的 Agent 執行檔、`schemas/` 與 [265](265-agent-control-files.md) 的預設 `control/*.yaml`、`jobs/*.yaml` |

Server 端的 917 外掛平台（未公開） 僅供權限與模組概念對照；Client 外掛跑在玩家本機獨立子程序，兩側執行期完全獨立。

### 1.1 為什麼 v1 用 `127.0.0.1` TCP，沒有用 Windows Named Pipe

| 比較 | `127.0.0.1` TCP（v1 採用） | Windows Named Pipe |
| --- | --- | --- |
| 作業系統 | Windows、macOS、Linux 共用同一份程式和測試 | 只有 Windows。其他系統要另寫 Unix domain socket |
| 誰能連 | 本機任何程式都連得到埠，要靠權杖擋 | 可以用系統的存取控制（ACL）限定使用者，別人連不上 |
| 埠 | 每次開 client 占用一個隨機埠 | 不占埠 |
| 外掛端 | 任何語言的標準函式庫都能用 | C# 有內建類別；Python 的 asyncio Streams 只支援 TCP 和 Unix socket，要另外處理 |

v1 選 TCP，因為跨平台，client 端、ro-agent 端和測試用的假宿主也能共用同一套連線程式。少掉的系統層存取控制，用下面幾點補：

- 只綁 `127.0.0.1`，埠由系統隨機分配。
- 每次連線用新的 256-bit 隨機權杖，用過就失效。權杖只經標準輸入或連線檔傳遞；連線檔在 Windows 上只有目前的使用者能開啟（[266 §2.1](266-plugin-ipc-protocol.md)）。
- 連上後 5 秒內沒有送出正確的 `plugin.hello` 就中斷。已經送到、只是遊戲還在載入地圖沒空處理的不算逾時。同時最多留 8 條還沒驗證的連線（`ro_client/src/plugins/plugin_ipc_server.hpp`）。

和 Named Pipe 相比，差別在於本機的其他程式仍然看得到這個埠，也能試著連線，只是沒有權杖就進不來。以同一個使用者身分執行的惡意程式讀得到連線檔，換成 Named Pipe 也一樣擋不住。

以後要改成 Named Pipe，只需要在 `PluginIpcServer`（`plugin_ipc_server.hpp` 的 `Transport` 介面）後面多一種實作，再替外掛端加上對應的連線方式；訊息格式和 266 的其他內容不變。

## 2. 外掛目錄與描述檔（`plugin.json`）

宿主只讀取外掛資料夾裡的 `<id>/plugin.json`（預設是 `dist/plugins/<id>/`，`--plugin-dir` 可以換），不解析 YAML，也不在兩個描述檔間回退。外掛程式獨立讀取 [265](265-agent-control-files.md) 的玩家 YAML。以下是 ro-agent 的描述檔，原稿在 `ro_agent/packaging/plugin.json`，`version` 由打包程式填入。資料夾名稱要和 `id` 相同，執行檔必須在外掛資料夾裡，檢查規則在 `ro_client/src/plugins/plugin_manifest.cpp`。

```json
{
  "id": "ro-agent",
  "name": "RO 自動遊玩助手",
  "version": "0.1.0",
  "client_api": {
    "major": 1,
    "min_minor": 0
  },
  "executable": {
    "windows": "ro_agent.exe",
    "macos": "ro_agent",
    "linux": "ro_agent"
  },
  "args": [
    "--host-stdin"
  ],
  "default_enabled": false,
  "default_mode": "observe",
  "permissions": [
    "read.self",
    "read.world",
    "read.bag",
    "read.skills",
    "query.catalog",
    "query.path",
    "ui.panel",
    "command.local",
    "store.own"
  ],
  "optional_permissions": [
    "control.acquire",
    "act.session.login",
    "act.char.select",
    "act.char.create",
    "act.move",
    "act.attack",
    "act.skill",
    "act.item",
    "act.pickup",
    "act.equip",
    "act.companion",
    "act.party",
    "act.navigate",
    "act.dialog",
    "act.shop.buy",
    "act.shop.sell",
    "act.shop.repair",
    "act.storage.deposit",
    "act.storage.withdraw",
    "act.allocate.stat",
    "act.allocate.skill",
    "read.party",
    "ui.map_overlay",
    "input.binding"
  ],
  "newer_permissions": [
    "act.refine"
  ]
}
```

`newer_permissions` 放 2026-12-29 以後新增的權限，意思和 `optional_permissions` 一樣，差別在 client 遇到不認得的名稱會略過。寫進 `optional_permissions` 的話，舊版 client 看到不認得的權限會整個外掛都不載入。以後新增的權限都放這裡。

**三種啟動與配對流程（涵蓋遊戲內啟用、從零全自動開局與中途附掛）**：
1. **模式一：Client 啟動外掛（`--host-stdin`）**：玩家在遊戲內的外掛視窗對 `ro-agent` 按「開始」，或開 client 時帶 `--plugin ro-agent`。`PluginHost` 在 `127.0.0.1` 監聽隨機埠、產生 `generation` 與單次 256-bit `pluginToken`，依 `executable` 與 `args`（`--host-stdin`）啟動子程序並由 **stdin 管道**餵入 `{port, token, ...}`，天然一對一綁定。
2. **模式二：Agent／Director 主動拉起 Client（`--launch` 全自動啟動器模式）**：當玩家希望**第一次執行就從開啟視窗、登入、自動創角一路全自動跑到進圖打怪升級（含多開組隊）**時，改由外部 `ro_agent --launch`（或 [268 Director](268-multi-agent-director.md)）當父程序：先為每個席位決定專屬的連線檔、視窗名稱和偏好檔（`--plugin-ipc-file <slot>.json`、`--instance <slot>`、`--prefs <slot>.ini`）再親手 `spawn` `ro_client`，由 client 把單次權杖寫進那個連線檔。連線檔的資料夾要專給這次啟動用，遊戲結束時如果是空的，client 會一起刪掉。如此**在視窗剛打開、尚未登入也還沒有任何角色的第 0 毫秒起，每個 Agent 就 100% 綁死自己的 Client 視窗，多開絕不連錯**。
3. **模式三：中途附掛探索（`--attach` ＋ `runtime/instances/<hostPid>.json`）**：對已手動開啟並允許附掛的 `ro_client`，宿主以自身作業系統 `PID` 寫入 `<設定根目錄>/runtime/instances/<hostPid>.json`（登入選角後即時更新不含帳密的 `{server, characterName, job, level, map, instanceTag, attached}` 摘要，關閉視窗時刪除），供外部 Console 互動選單或 `--character`／`--instance` 自動配對；單次 Token 一經握手即標為 `attached: true`，防止第二支 Agent 誤連同一視窗。
4. 外掛連上 `127.0.0.1:<port>` 後首行送出 `plugin.hello` 完成驗證，隨後進入 `api.poll_tick` 迴圈。首版外掛彼此獨立，不開放外掛互連或 `requires` 相依鏈。

### 2.1 宿主代管的四個整合擴充點（IPC 方法）

雖然外掛跑在獨立子程序，玩家體驗仍與內建功能一致，不需要切出遊戲視窗看黑底終端機：

| 權限與 IPC 方法 | `ro_client` 宿主責任 |
| --- | --- |
| `ui.panel`、`ui.map_overlay` → `ui.register_panel`、`ui.update_panel`、`ui.publish_overlay` | 外掛只傳送**宣告式純資料**（視窗標題、狀態列、文字／表格列、數值條、下拉選單與按鈕 ID，以及地圖上的路點／射程圈／危險格座標清單）。由 `ro_client` 內單一固定的 `PluginUiModule` 經 [WindowStack](../../../ro_client/src/ui/window_stack.hpp) 統一繪製、處理焦點與滑鼠命中測試；玩家點擊按鈕時，宿主送出 `UiControlTriggered` 事件給該外掛子程序。因為 `ro_client` 只增加這一個固定 UI 模組，首次建置更新一次 [modules_expected.txt](../../../ro_client/tests/modules_expected.txt) 與 [CMake 檢查](../../../ro_client/CMakeLists.txt#L786) 後，**未來新增十個外掛都不用再改 `ro_client` 的模組清單** |
| `command.local` → `cmd.register` | 註冊本機斜線指令如 `/agent`（支援 `/agent reload` 重載 YAML、`/agent profile <方案>`、`/agent pause`）、`/dps`。宿主先正規化名稱，拒絕覆蓋內建 `/gps`、`/navi`、`/sky`、`/plugin` 或其他已註冊外掛；已辨識的本機指令即使外掛未回應也絕不誤發到公開聊天頻道 |
| `input.binding` → `input.register_action` | 接入 [key_bindings.cpp](../../../ro_client/src/app/key_bindings.cpp) 供玩家自訂快捷鍵。「緊急停止所有外掛」為 `ro_client` 宿主保留快捷鍵，在 `ro_client` 程序內**直接切斷控制租約**，不依賴外部外掛程序是否還活著 |
| `store.own` → 宿主分配隔離目錄路徑 | 宿主在 `<設定根目錄>/plugins/<id>/` 下為外掛準備隔離目錄，並在握手中明確拆成 `configDir`（**人類編輯的 YAML 設定**，如 `control/*.yaml`、`profiles/<方案>.yaml`，詳見 [265 §2.4](265-agent-control-files.md)）與 `stateDir`（**機器寫入的統計與狀態**），搭配隨附唯讀範本 `presetDir`（外掛資料夾裡的 `presets/`）。禁止外掛修改 `preferences.ini`。`--no-prefs` 啟動時，`readOnlyStorage=true`，通知外掛僅讀取 `presetDir` 並將暫存狀態留於記憶體 |

**全域停用與測試隔離**：`--no-plugins` 優先於所有設定，啟動時不建立 `PluginIpcServer`、不掃描也不啟動任何子程序。離線看地圖，或帶任何一個自動測試參數（`--ui-test`、`--skill-sweep`、`--effect-sweep`、`--screenshot`、`--walk-test`、`--auto-attack` 等，完整清單在 `ro_client/src/app/client_options.cpp` 的 `plugins_off`）時，也等於帶了 `--no-plugins`。

### 2.2 命令列參數與資料夾

| 參數 | 作用 |
| --- | --- |
| `--no-plugins` | 這次完全不用外掛 |
| `--plugin-dir DIR` | 外掛資料夾，預設是程式旁的 `plugins/` |
| `--plugin ID` | 這次一啟動就開啟這個外掛，可以重複 |
| `--plugin-attach FILE`、`--plugin-ipc-file FILE` | 兩個名稱同一件事：不自己啟動外掛，等外面的程式連進來，連線資訊寫在 FILE。對象是第一個 `--plugin ID`；沒寫 `--plugin` 時，要剛好只裝了一個外掛 |
| `--plugin-allow-active ID` | 這次執行不再詢問這個外掛能不能自動操作，可以重複。只能由玩家在命令列給。按過緊急停止就失效，之後照樣會問 |
| `--plugin-policy FILE` | 權限、花費上限和要不要先問，都從 FILE 讀，遊戲裡不再顯示或修改這些設定。`開始.cmd` 開遊戲時會帶（§3.1） |
| `--control-may-grant` | 只給測試用：讓 `--control` 送的點擊和按鍵能在外掛視窗按「允許」、開權限和改花費上限（[108 §2.11](../../1-guide/108-command-line-reference.md)） |
| `--instance NAME` | 視窗名稱，寫進視窗資訊檔供 `--attach` 選擇，最長 64 位元組 |
| `--no-prefs` | 不讀寫偏好檔。外掛只能用唯讀範本，也不寫視窗資訊檔和紀錄 |

環境變數 `RO_CLIENT_DATA_DIR` 可以把設定根目錄換到別的資料夾，偏好檔、外掛設定、紀錄和連線檔都跟著走，ro-agent 也會讀它。測試時用它隔開玩家真正的設定。

安裝好的 ro-agent 就是用這兩個設定把東西收在同一個資料夾：從 `dist/ro-agent/開始.cmd` 開的遊戲，`--plugin-dir` 是 `ro-agent/program`，`RO_CLIENT_DATA_DIR` 是 `ro-agent/紀錄`，下表的檔案都寫在 `紀錄/` 裡。環境變數已經設好時照原本的，不會改掉。ro-agent 的方案和帳號不放在 `configDir`，全部寫在 `設定.yaml`（[265 §2](265-agent-control-files.md)）。直接點 `ro_client.exe` 開的遊戲沒有這兩個設定，`/plugin` 不會列出 ro-agent。

| 資料 | 位置（`<設定根目錄>` 預設是 `%APPDATA%\ro-research\ro_client`） |
| --- | --- |
| 權限、花費上限與已花費金額 | 偏好檔旁邊的 `preferences.plugins.json`。用 `--prefs` 換偏好檔時，檔名跟著換。檔案損壞時當成什麼都沒有允許。每次存檔前會重讀，只寫這個 client 改過的部分，所以兩個 client 同時開著也不會互相蓋掉 |
| 用 `--plugin-policy` 時的權限與花費上限 | 那個 FILE。這時不讀也不寫 `preferences.plugins.json`，已花費金額只算這一次執行 |
| 外掛的設定與狀態 | `<設定根目錄>/plugins/<id>/config`、`…/state` |
| 外掛印出的文字 | `<設定根目錄>/logs/plugins/<id>.log`，權杖會遮掉 |
| 連線檔與視窗資訊檔 | `<設定根目錄>/runtime/instances/`（[266 §2.1](266-plugin-ipc-protocol.md)） |

### 2.3 登入畫面的同意框

外掛視窗要進遊戲才有，但 `--launch` 從登入就需要權限，所以登入畫面有自己的同意框。用 `--plugin-policy` 時權限已經寫在檔案裡，不會出現這個框（`ro_client/src/plugins/plugin_consent.hpp`、`ro_client/src/login/plugin_consent_box.hpp`）：

- 用 `--plugin` 指定的外掛還缺必要權限時才出現，每個外掛問一次。
- 列出所有必要權限與可選權限。第一次使用時，一般的可選權限預先勾好；高風險的（買賣、修理、倉庫、配點、建立角色、和 NPC 對話）要玩家自己勾。
- 一開始選在「拒絕」，所以誤按 Enter 不會變成允許。Tab 和方向鍵移動，空白鍵或 Enter 按下，Esc 等於拒絕。
- 只接受真的滑鼠和鍵盤事件。`--login-script`、`--control` 和外掛協定都按不到它。
- 還沒回答前，`--user`／`--password` 的自動登入和自動選角都會等著。
- 拒絕後什麼都不給，這次執行不再問；之後可以在遊戲裡的外掛視窗改。
- 花費上限不在這裡設定，一直是 0，也就是不能花錢，要到遊戲裡的外掛視窗調整。

程式分不出按鍵是人按的，還是別的程式用 Windows 的 `SendInput` 模擬的。已經在玩家電腦上執行的惡意程式可以替玩家按「允許」，這個同意框擋不住。

## 3. 權限、控制權租約與 MCP 共存

可申請範圍為 plugin.json 的 permissions 與 optional_permissions 聯集。前者缺少任何一項就不載入，後者逐項授予，未授予只停用相應功能，主控台會寫出少了哪一項、停用了什麼；准許以後重新載入設定就會用。有效權限另取玩家同意、宿主模式、支援能力及角色限制的交集。observe 即使已獲准操作也不能派送。每次載入、換角、撤權及換方案都重算，顯示缺少權限、受影響規則與後備動作。主流程無法安全繼續時留在觀察模式。

| 授權項目 | 用途與限制 |
| --- | --- |
| `read.self`／`world`／`bag`／`skills`／`party` | 分區授予已觀測資料；永遠不含帳號密碼、PIN 碼或其他外掛的 `pluginToken` |
| `query.path` | 允許呼叫 `query.path` 與 `query.los` 使用 `ro_client` 的地形尋路與射線計算 |
| `query.catalog` | 靜態目錄與批次名稱解析。角色已學及持有量仍需對應讀權 |
| `control.acquire` | 允許請求自動操作控制租約，單獨擁有此權限不能執行任何動作 |
| `act.session.login`／`act.char.select`／`act.char.create` | 允許於登入前場景（`scene: "login"`）執行登入、選服、PIN 碼驗證、選角與依設定自動創角；**宿主永久不提供任何刪除角色（`delete`／`reserve_delete`）權限與接口** |
| `act.move`／`attack`／`skill`／`item`／`pickup` | 逐項授權單圖操作（喝水 `act.item` 與撿物 `act.pickup` 分開） |
| `act.equip`／`companion`／`navigate` | 限制換裝、生命體／傭兵協調與委派 `351 GPS`（委派導航不會自動獲得未授權的付費傳送權限） |
| `act.dialog`／`act.shop.buy`／`sell`／`repair`／`act.storage.deposit`／`withdraw` | 城鎮 NPC 對話、買入、出售、修裝、存倉與領倉各自獨立授權（可實現「只准買藥與存倉，禁止賣出與領倉」）；首版預設關閉 |
| `act.refine` | 精煉和插卡，授權頁寫「精煉、插卡」。裝備可能爆掉，卡片插上去拿不下來，所以預設關閉。2026-12-29 新增 |
| `act.allocate.stat`／`act.allocate.skill` | 素質與技能配點分別選配，預設關閉。未提供操作與逐筆確認介面的版本回 Unsupported |

宿主不解析玩家的業務級 YAML，負責下面四道安全邊界（詳見 [266 §3、§7](266-plugin-ipc-protocol.md)）。第 1、2 項寫的是在外掛視窗設定的做法；從 `開始.cmd` 開的遊戲改由 `設定.yaml` 決定，見 §3.1。第 3、4 項兩種做法都一樣：
1. **權限與模式切換確認**：玩家首次在外掛管理勾選高風險權限，或將外掛由 `observe` 切為 `active` 時，必須經玩家於宿主明確確認（`active → observe`、撤權或停止則立即先降權停派，不等待未決票據對帳）。
2. **宿主通用支出安全上限（保險絲）**：玩家在宿主授權頁設定粗粒度的「單筆支出上限、本次授權累計支出上限、最低保留餘額」（購買、修裝與付費 GPS 共用限額，重載 YAML 或重啟外掛不重置額度）。只要在此限額與已授權限內，玩家日常修改 YAML 買水數量或雜物清單並執行 `/agent reload` 完全免二次彈窗。
3. **硬性貴重品禁賣護欄**：宿主強制拒賣穿戴中、最愛鎖定、綁定、租用、精煉 `> 0`、有評級、已插卡或有製作者名字（自己這個角色做的藥水除外）、含隨機詞條的物品，未鑑定而且不是裝備的物品，還有卡片、寵物蛋、寵物裝備、任務需要的物品、會開出卡片的箱子，以及查不到名稱的物品（`ro_client/src/game_api/item_rules.cpp` 的 `sell_refusal`）。怪掉的裝備本來就是未鑑定，商店照樣收，所以沒有精煉、插卡、附加能力的裝備不用先鑑定就能賣。使用物品時同樣拒絕卡片、會開出卡片的箱子和未鑑定的物品。精煉的裝備、插卡的裝備和卡片都不能是最愛；以物易物不交出標成最愛的和任務需要的物品（[266 §15](266-plugin-ipc-protocol.md)）。
4. **緊急停止**：預設 Ctrl+Shift+F12，正在打字時也有效，也可以按外掛視窗的「緊急停止」或輸入 `/plugin stop`。宿主當幀收回控制權、把所有外掛改回只觀察，並停下自動走路和技能，不等外掛回應。外掛打開的清單、精煉視窗和以物易物商店也會關掉（[266 §9](266-plugin-ipc-protocol.md)）。先前給過的「允許」和 `--plugin-allow-active` 也一併收回，要再自動操作得重新按「允許」。按鍵可以在快捷鍵設定改，外掛不能登記它。

**詢問視窗永遠在最上面**：外掛要從 `observe` 切到 `active` 時，外掛視窗會自己打開，上面寫「『RO 自動遊玩助手』要自動操作你的角色」，下面是「允許」和「拒絕」。等待回答時，外掛自己的面板都蓋不住它（`ro_client/src/windows/plugin_ui_window.cpp` 的 `PluginUi::raise`）。兩分鐘沒回答就作廢；換了角色也要重新問。允許高風險權限時會再確認一次。

花費超過累計上限，或身上的 Zeny 低於設定的最低留存時，外掛會自動暫停。在外掛視窗儲存新的上限會讓已花費金額重新計算；用 `--plugin-policy` 時不會（§3.1）。錢一送出就算花掉並寫進檔案，等伺服器回答後才改成實際金額或退回；遊戲在中途關掉，下次開啟仍然算數。「花費上限」頁會顯示這隻角色已花費多少、還能花多少。

**單一控制者與心跳租約**：
- 多個唯讀外掛子程序與 `ro_client_mcp.py`（`observe` 模式）可同時連線並行讀取；但同一時間**最多只有一個控制者**（某個外部外掛或 `input` 模式的直接 MCP）能持有操作租約（綁定 `ownerId`、`generation`、`controlEpoch` 與單調時鐘到期時間 `leaseExpiresMs`）。
- 持有租約的外掛透過每輪 `api.poll_tick` 或 `control.heartbeat` 自動續約（例如租約期限 `3000 ms`），即使角色正在坐下回血或等王、沒有送出新 `Intent` 也能正常保活。
- **零殘留斷線與接管保護**：
  1. 玩家按下實體鍵盤或滑鼠進行移動、攻擊、施法、用物或點開對話，`ro_client` 當幀立即遞增 `controlEpoch` 撤銷租約，佇列中屬於舊 `controlEpoch` 的待派請求全部丟棄。
  2. 外掛子程序若崩潰關閉 Socket，或卡死超過 `leaseExpiresMs` 未心跳，`ro_client` 自動撤銷其租約、清除該外掛發起的待放地面技／導航與地圖覆蓋標記，關掉它打開的清單和視窗（[266 §9](266-plugin-ipc-protocol.md)），並把外掛面板狀態標為 `Disconnected / Faulted`。租約過期絕不自動轉交給其他外掛。只是電腦太忙而逾時的話，ro-agent 會自己重新申請（[263 §16.1](263-client-agent.md)）。
  3. [214 MCP](../21-client/214-mcp-control.md) 若呼叫高階代理命令（如透過宿主轉發 `agent.start`／`agent.set_profile`），實際操作租約仍歸 `ro-agent`；若 MCP 直接發送底層 `input` 控制，則先暫停 `ro-agent` 改由 MCP 持租約，結束後等待明確恢復。

### 3.1 由設定檔決定權限：`--plugin-policy`

從 `開始.cmd` 開的遊戲會帶 `--plugin-policy FILE`。玩家只改 `設定.yaml` 的 `deny`、`spending` 和 `ask_in_game`（[265 §2.2](265-agent-control-files.md)），ro-agent 把它們轉成一個 JSON 檔（`ro_agent/src/ro_agent/policy.py`），寫在 `紀錄/instances/<視窗名稱>/client.policy.json`。client 只讀這個 JSON，仍然不讀 YAML（`ro_client/src/plugins/plugin_policy.hpp`）。

```json
{
  "version": 1,
  "plugin": "ro-agent",
  "source": "設定.yaml",
  "permissions": ["read.self", "act.move", "act.attack"],
  "limits": { "maxPerPurchase": null, "maxTotal": null, "minZenyLeft": 0 },
  "allowActive": true
}
```

| 欄位 | 內容 |
| --- | --- |
| `plugin` | 這份設定給哪個外掛。遊戲只列出、也只啟動這一個 |
| `source` | 玩家實際要改的檔案，遊戲的訊息會寫這個名稱。不能空白 |
| `permissions` | 准許的權限，沒寫的就是不准。不認得的名稱會略過 |
| `limits` | 花費上限。`null` 是不限制。前兩個鍵一定要有，少了就整份不收 |
| `allowActive` | `true` 時開始自動操作前不問，作用和 `--plugin-allow-active` 相同，只在開遊戲時看一次。可以不寫，當成 `false` |

- 檔案最大 64 KiB。內容有錯時整份不採用，原因印在 stderr，改用外掛視窗的設定。
- 遊戲每秒看一次檔案，有變動就套用。撤掉的權限馬上收回。新的上限也馬上生效，但這一次執行已經花掉的照算，調高、調低或換到上限不同的方案都不會歸零。執行中檔案壞掉或不見時，沿用上一份。
- ro-agent 在開始、重載設定和換方案時重寫這個檔案。內容有變就先等 1.3 秒，讓遊戲讀到。
- 因為超過上限而暫停的外掛，累計上限調到比已花費金額高、身上的 Zeny 也不低於最低留存時，會自己繼續，不用按按鈕。
- 這份檔案由 ro-agent 代玩家寫，所以遊戲不會再向玩家確認。貴重品禁賣和緊急停止仍由 client 執行，檔案改不了。

用這個參數時，遊戲裡只有外掛自己的面板，沒有外掛視窗：

- 小地圖旁的按鈕寫「助手」，按它、輸入 `/plugin` 或 `/plugin panel`，都是顯示或隱藏 RO Agent 面板。
- 外掛還沒連上、停止或出錯而沒有面板時，換成一個小面板，寫出狀態、最後的錯誤和「開始」。
- 遊戲暫停了外掛時，面板最上面會多一列原因和「繼續」。要玩家自己按才算，從 `--control` 送來的點擊、按鍵和聊天指令都不行，先用 `/plugin stop 名稱` 或 `/plugin restart 名稱` 也繞不過去。`/plugin stop` 不加名稱是緊急停止，任何時候都能用。這一列剛出現的 0.5 秒內按下不算，免得按錯。新的錯誤會把隱藏的面板叫回來一次。
- 開始前要不要自動操作的問題是一個獨立的小框，只有「允許」和「拒絕」。`allowActive` 是 `false`、按過緊急停止，或有結果不明的操作時才會出現。
- 玩家按面板的「開始」或輸入 `/agent start`，會先解除遊戲的暫停。`--control` 送的點擊和指令不行，會回答「這一步要玩家自己按」。

`/plugin` 的完整寫法是 `/plugin [list｜start 名稱｜pause 名稱｜restart 名稱｜stop [名稱]｜attach 名稱｜panel]`，兩種做法都能用。`attach` 是等待外面的程式連線。

沒有這個參數時，外掛視窗、登入畫面的同意框和 `preferences.plugins.json` 都和以前一樣。這個功能通過了 client 的自動測試，還沒有用真的遊戲視窗配合 ro-agent 實測。

## 4. 外部程序生命週期、開發 Attach 模式與選角邊界

| 宿主外掛狀態 | `ro_client` 宿主動作 |
| --- | --- |
| `Disabled` | 未啟用。不啟動子程序、無 Token、無快照開銷 |
| `Spawning → Handshaking` | 產生 `generation` 與單次 Token，啟動子程序（或等外部程式連入，這時狀態是 `Waiting`，沒有時限）。由宿主啟動的外掛要在 15 秒內送出有效的 `plugin.hello`；打包後的 Python 程式第一次啟動要好幾秒，所以留得比較長 |
| `Active` | 握手成功，公開面板與斜線指令，允許按權限呼叫 `api.poll_tick`（此時 Agent 內部仍可處於 `observe` 或 `Paused`） |
| `Quiescing` | 玩家停用、重啟外掛或即將關機：立即撤銷控制租約、清掉待派佇列，送出 `plugin.shutdown` 通知子程序限時（如 `1.5 s`）收尾存檔 |
| `Stopped` | 子程序正常退出（逾時未退則由宿主終止子程序 handle），移除該 `generation` 的所有面板、標記、指令與佇列 |
| `Faulted` | 握手失敗、協定違規或子程序非預期退出：撤銷租約並清理 UI，保留最後錯誤訊息。依下表決定要不要自動重試；玩家隨時可以按「開始」或輸入 `/plugin restart <id>` |

外掛視窗把這些狀態寫成：未啟動、啟動中、連線中、等待連線、執行中、已暫停、停止中、已停止、發生錯誤、無法載入。

| 外掛結束的方式 | 宿主的處理 |
| --- | --- |
| 退出碼 0 | 已停止 |
| 退出碼 **77** | 設定檔有錯，重試也沒用。顯示「外掛設定檔有錯，請修正後再啟動。」，不自動重試 |
| 其他退出碼、當掉、握手逾時 | 顯示「外掛程式意外結束（代碼 N）。」，隔 1 秒、5 秒、30 秒重試。十分鐘內失敗三次就停用 |

重試只會重新啟動程式。控制權已經收回，要自動操作仍需重新取得。

由宿主啟動的外掛會跟著 client 一起結束（Windows 的 job object）。目前只有 Windows 能從遊戲裡啟動外掛，其他系統要自己執行外掛再附掛。

**開發期 `--plugin-attach` 免重開工作流**：
- 開發或除錯 `ro-agent` 時，可在外掛視窗按「等待另外啟動的外掛程式連線」、輸入 `/plugin attach ro-agent`，或啟動時帶 `--plugin ro-agent --plugin-attach <file>`：`ro_client` 不自行 spawn 子程序，而是將單次 `{port, token, …}` 寫入只有目前使用者能讀的連線檔。token 用過即失效（[266 §2](266-plugin-ipc-protocol.md)），所以前一條連線結束後，宿主須以新的 `generation` 與 token 原子改寫同一個檔案，外掛每次啟動都重新讀檔。
- 開發者在 IDE／終端機直接啟動或單步 Debug `ro_agent --connect <file>` 連上已在遊戲地圖內的 `ro_client`；改完 Agent 程式碼重編、Ctrl+C 停掉舊 `ro_agent` 再跑新 `ro_agent`，**全程完全不用重編、不用重開 `ro_client`，也不用重新登入角色**。

**全程常駐 IPC 與登入／創角／選角邊界**：
- 依 [main.cpp](../../../ro_client/src/app/main.cpp#L51)、[client_run.cpp](../../../ro_client/src/app/client_run.cpp#L234-L249) 與 [client_update.cpp](../../../ro_client/src/app/client_update.cpp#L99)，`ro_client` 先執行 `login_on_screen()`（登入、選服、PIN、選角與創角），選角成功才建立 `ClientApp`，退回選角則結束該次 `ClientApp` 回到選角迴圈。
- `PluginIpcServer`、`SessionLedger` 與單調世代分配器統一放在 `main` 外層持有，**從視窗開啟進入 `login_on_screen()` 前就啟動監聽，直到整個 `ro_client` 程序結束才關閉**：
  - 在 `login_on_screen()` 期間綁定 `LoginFlow`（暴露 `scene: "login"` 狀態與受授權的登入／創角／選角操作）；
  - 選角進入地圖建立 `ClientApp` 時，**同一條外掛 TCP 連線不斷開**，無縫切換綁定至 `ClientApp`（`scene: "map"`）並發布 `SessionChanged(newSessionEpoch)`；
  - 退回選角或 `--reconnect` 重建 `Online` 時同樣不斷線切換場景、遞增 `sessionEpoch` 並強制撤銷舊地圖的控制租約與待派動作。`SessionLedger` 僅在「相同伺服器、帳號與角色鍵」回到地圖時提供上一輪 `Unknown` 票據摘要供對帳，嚴禁跨角色讀取或續跑舊任務。

## 5. 安全、資源預算與信任邊界

- **本機專屬連線**：`PluginIpcServer` 只綁定 `127.0.0.1`，絕不監聽 `0.0.0.0` 對外網卡（取捨見 §1.1）；每外掛每次啟動使用獨立的密碼學隨機 Token，驗證失敗立即斷線。
- **主執行緒預算**：每連線獨立有界佇列（預設 16 筆），同時限制單行長度、各連線與全體每幀工作量。超額回 RateLimited，慢讀者不得拖住主執行緒。以 [266 §12](266-plugin-ipc-protocol.md) 量測渲染與其他連線受到的影響。
- **信任邊界提醒**：外掛執行檔以玩家本機作業系統帳號啟動，雖透過 IPC 隔離了 `ro_client` 記憶體與遊戲憑證，玩家仍只應放入信任的外掛執行檔；宿主不提供從網路自動下載執行檔的功能。

## 6. 代表性外掛與宿主驗收

| 外部外掛候選 | 最小權限與驗收重點 |
| --- | --- |
| `ro-dps-meter`、`ro-exp-meter` | 僅需 `read.self`、`read.world`、`ui.panel`。驗證唯讀外掛與 `ro-agent` 可同時連線互不干擾 |
| `ro-loot-tracker` | 僅需 `read.bag`、`ui.panel`。驗證撤銷 `read.bag` 後，快照與事件不再洩漏背包異動 |
| `ro-agent` | 讀取外部 `.yaml` 設定檔（[265](265-agent-control-files.md)），先以 `observe` 預覽規則行號，取得租約後跑 [263](263-client-agent.md) 練功流程；驗證 `kill -9` 強制殺掉 `ro-agent` 程序時，`ro_client` 零閃退、租約與地圖標記立即清乾淨 |

宿主最小回歸測試涵蓋：無效 Token、多外掛並行讀＋單一控制租約互斥、同幀實體鍵盤接管與 `mouse_walk` 長按續走、外掛子程序無預警斷線、狂送大封包觸發限流、緊急停止鍵在子程序休眠死鎖時仍在處理輸入當幀切斷租約、交易途中退回選角對帳，以及 `--no-plugins`／`--no-prefs` 零副作用與無外掛連線時零快照建構開銷。

## 7. 跨文件交付順序與相容擴充

下表區分「`ro_client` 宿主階段 `P0`～`P3`」與「外部 `ro-agent` 階段 `P4`～`P8`」。**一旦完成 `P3`（加計 `P6` 少量商店／倉庫轉接），日常開發與調整 Agent 就不再動到 `ro_client`**：

| 階段 | 修改位置 | 交付內容 | 對應 Agent |
| --- | --- | --- | --- |
| **P0** | 文件與盤點 | 盤點 `Online`／`World`／`UI` 讀寫入口、回覆封包與角色能力來源（[264 §4.1](264-agent-job-profiles.md)） | A0 |
| **P1** | `ro_client` 宿主 | 唯讀增量快照、`query.resolve_name`、`query.path`／`los` 與事件游標，升級多連線 `PluginIpcServer` | A0 |
| **P2** | `ro_client` 宿主 | 單圖操作票據（移動／普攻／技能／喝水／撿物）、輸入來源標記、手動接管與宿主硬性安全護欄 | A1 前置 |
| **P3** | `ro_client` 宿主 | `plugin.json` 管理、子程序啟停／Attach 模式、單一 `PluginUiModule` 代繪面板與 `/plugin` 指令（**凍結 v1 單圖核心契約**） | A1 |
| **P4** | **外部 `ro-agent`** | 建立獨立 `ro-agent` 程序、**YAML 設定解析與 Schema 驗證（[265](265-agent-control-files.md)）**、單圖巡邏／打怪／喝水／撿物／`/agent reload` | A2 |
| **P5** | **外部 `ro-agent`** | 20 條職業 `jobs/*.yaml` 預設範本、Buff、連段、風箏維距與面板規則行號預覽 | A3、A6 |
| **P6** | `ro_client` 補 `C` 批轉接 ＋ **外部 `ro-agent`** | 宿主開放 `Navigation`／`Dialog`／`Shop`／`Storage` IPC；`ro-agent` 完成回城存倉、買藥、白名單賣店與斷線對帳 | A5 |
| **P7** | **外部 `ro-agent`** | MVP `encounters/*.yaml` 危險閃避、組隊跟隨／主教支援面板 | A4、A6 |
| **P8** | 測試與 MCP | 雙端自動化整合驗證與 MCP 代理控制命令，確認標準模式連 rAthena 不依賴任何自研 Server 端點 | A7 |

`P0`～`P7` 的程式都已經寫好，`P8` 的 MCP 代理命令（`agent.start` 等）沒有做。原本規劃把導航、商店和組隊分成 API 1.1～1.3，實作時一次做完，所以 `clientApi` 就是 1.0。外掛以握手實際回報的能力為準。
