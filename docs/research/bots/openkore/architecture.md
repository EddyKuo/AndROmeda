# 架構：進入點、主迴圈、模組分層

## 1. 進入點

### `openkore.pl`
- `use lib` 加入 `src/` 與 `src/deps/`（隨附的第三方 Perl 模組：`Carp`、`Class`、`Exception`、`JSON`、`LWP`、`URI`…，見 `src/deps/`）。
- `__start()` 的順序：
  1. 載入 `ErrorHandler`、`XSTools`（原生模組）、`Utils::Rijndael`、`Translation`、`Settings`。
  2. 嘗試 `use OpenKoreMod;`（選用的客製化模組，失敗忽略）。
  3. `parseArguments()` → `Settings::loadSysConfig()`（讀 `control/sys.txt`）→ `Translation::initDefault($sys{locale})`。
  4. `Interface->loadInterface($Settings::interface)` 建立 UI；`selfCheck()` 檢查 Windows TCP/IP、殘留舊檔、`XSTools::majorVersion() == 5`。
  5. `require 'functions.pl'`，`use` 一大串核心模組（Network、AI、Actor、Task、Poseidon::Client…），並以 `Modules::register` 註冊可熱重載的模組。
  6. `$interface->mainLoop()`。
- 命令列參數（`src/Settings.pm` 的 `getUsageText`）：`--control`、`--tables`、`--plugins`、`--fields`、`--logs`、`--config`、`--mon_control`、`--items_control`、`--shop`、`--sys`、`--interface`、`--headless`、`--lockdown`、`--ai=on|manual|off`、`--command`、`--no-connect`、`--help`、`--version`。

### `start.pl`
- 註解寫明是「Win32 Perl script launcher」，給 PerlApp 編譯成 exe 用；非 Windows 直接執行會印提示訊息。依環境變數 `BUILDING_WX` 決定預先 `require` Wx / Tk / Win32::GUI。
- 被 launcher 執行時會設 `INTERPRETER` 環境變數，主腳本據此自己呼叫 `__start()`。

## 2. 主迴圈（`src/Interface.pm` + `src/functions.pl`）

`Interface::mainLoop`：`while (!$quit) { usleep($config{sleepTime} || 10000); $self->iterate(); main::mainLoop(); }`

`main::mainLoop`（`src/functions.pl`）是一個**初始化狀態機**：

| 狀態常數 | 動作 |
|---|---|
| `STATE_LOAD_PLUGINS` | `Plugins::loadAll()`，呼叫 hook `start` |
| `STATE_LOAD_DATA_FILES` | `loadDataFiles()`：登記所有 control/table 檔，`servers.txt` 先載（`onLoaded => processServerSettings`），接著 recvpackets |
| `STATE_INIT_NETWORKING` | `initNetworking()`：依 `$config{XKore}` 選網路實作；啟動 Bus；`Network::PaddedPackets::init()` |
| `STATE_INIT_PORTALS_DATABASE` | 檢查／編譯 portals（`portalCompile`） |
| `STATE_PROMPT` | 非 XKore 1 時詢問帳號密碼 |
| `STATE_FINAL_INIT` | 建立 `MessageTokenizer`、`TaskManager`、各 `ActorList`，hook `initialized` |
| `STATE_INITIALIZED` | 每圈呼叫 `mainLoop_initialized()`（前後有 `mainLoop_pre` / `mainLoop_post` hook） |

`mainLoop_initialized()` 每圈做的事（依程式順序）：
1. `$net->checkConnection()`：連線狀態機（重連、登入各階段）。
2. `$net->serverRecv` → `$incomingMessages->add` → `$packetParser->process(...)`，回傳的封包再 `$net->clientSend`（XKore 模式下轉給官方 client）。
3. `$net->clientRecv` → `$messageSender->process($outgoingClientMessages, $clientPacketHandler)` → `sendToServer`（官方 client 送出的封包經 OpenKore 再送伺服器）。
4. GameGuard：若 `$masterServer->{gameGuard}`，向 `Poseidon::Client` 取查詢結果並送出（hook `PoseidonReply` 可攔截）。
5. AI：`IN_GAME` 且 `timeout{ai}` 到時，`AI::CoreLogic::iterate()`、`AI::SlaveManager::iterate()`。
6. `$taskManager->iterate()`、`$bus->iterate()`、autoRestart、autoConfChange 等雜項。

## 3. 連線狀態（`src/Network.pm`）

`NOT_CONNECTED=1`、`CONNECTED_TO_MASTER_SERVER=2`、`CONNECTED_TO_LOGIN_SERVER=3`、`CONNECTED_TO_CHAR_SERVER=4`、`IN_GAME=5`、`IN_GAME_BUT_UNINITIALIZED=-1`（只在 XKore / XKoreProxy：官方 client 比 OpenKore 先進遊戲，缺角色資訊）。程式中另用 `1.2`、`1.3`、`1.5` 等小數狀態表示 GameGuard 等待、外掛暫停等中間態（`src/Network/DirectConnection.pm`）。

## 4. 模組分層

| 層 | 主要檔案 | 職責 |
|---|---|---|
| 全域狀態 | `src/Globals.pm` | `%config`、`$char`、`$field`、`$net`、`$packetParser`、`$messageSender`、`$masterServer`、`%rpackets`、各 `*_lut` 對照表、actor 清單… 透過 export tag（如 `network`）匯出 |
| 設定／檔案 | `src/Settings.pm`、`src/FileParsers.pm` | 路徑解析、control/table 檔登記與載入、`parseServerType`、各檔 parser |
| 網路 | `src/Network.pm`、`src/Network/*` | 連線實作（Direct / XKore / XKore2 / XKoreProxy）、封包切割、解析、組裝 → 詳見 [network-protocol.md](network-protocol.md) |
| 協定伺服器骨架 | `src/Base/Ragnarok/{AccountServer,CharServer,MapServer,SessionStore}.pm`、`src/Base/Server.pm` | 讓 XKore 2 能假扮 RO 伺服器給官方 client 連 |
| 遊戲物件 | `src/Actor.pm`、`src/Actor/*`（You、Player、Monster、NPC、Pet、Portal、Party、Item、Elemental、Slave/*）、`src/ActorList.pm`、`src/InventoryList*` | 世界中的實體與背包 |
| 地圖 | `src/Field.pm`、`src/Utils/PathFinding`（XS） | 可走性、LOS、尋路 → [field-format.md](field-format.md) |
| AI | `src/AI.pm`、`src/AI/CoreLogic.pm`、`src/AI/Attack.pm`、`src/AI/Slave*.pm`、`src/Task/*`、`src/TaskManager.pm` | → [ai-and-automation.md](ai-and-automation.md) |
| 指令 | `src/Commands.pm` | 主控台指令（`Commands::initHandlers` 以 `register([...])` 登記） |
| 雜項 | `src/Misc.pm`（7,302 行）、`src/Utils.pm`、`src/Utils/*` | 共用函式；`Utils/Crypton.pm`、`Utils/Rijndael`（XS）等加解密 |
| 外掛 | `src/Plugins.pm` | hook 系統 → [plugins.md](plugins.md) |
| UI | `src/Interface.pm`、`src/Interface/*` | Console（Unix/Win32/Curses/Simple）、Wx（含 MapViewer、NpcTalk、CaptchaDialog）、Tk、Vx、Win32、Socket |
| Bus | `src/Bus/*`（`bus-server.pl`、Client、Handlers、Messages…） | 多個 OpenKore 實例間通訊；Poseidon 的訊息格式也沿用 Bus（見 `src/Poseidon/TECHNICAL.TXT`） |
| GameGuard | `src/Poseidon/*` | → [network-protocol.md](network-protocol.md#9-gameguard-與-poseidon) |
| 原生加速 | `src/XSTools.pm`、`src/auto/XSTools/*` | PathFinding、PaddedPackets、Translation、Rijndael、Whirlpool、HttpReader、consoleui… → [build-and-test.md](build-and-test.md) |
| 文件產生 | `src/doc/`（`createdoc.pl`、`Extractor.pm`） | 從原始碼 `##` 註解產生 API 文件 |

## 5. 熱重載

`Modules::register(...)` 登記的模組可在執行中重新載入；`main::mainLoop` 每圈最後呼叫 `Modules::reloadAllInQueue()`（`src/functions.pl`）。`Network::PacketParser::create` 也會 `Modules::register($class)` 註冊載入的 serverType 類別。

## 6. 除錯輔助

- `DEBUG` 常數開啟時，`finalInitialization` 會用 `Tie::BlessedRef` / `Tie::ActorHash` 防止 autovivification。
- `Benchmark::begin/end` 包住主迴圈各段（`src/Utils/Benchmark.pm`）。
- `Misc::checkValidity` 在 AI、封包處理前後檢查不變量。
