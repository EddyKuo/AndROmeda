# 外掛系統與內建外掛

## 1. 外掛機制（`src/Plugins.pm`）

- **載入**：`Plugins::loadAll()` 在主迴圈第一個狀態（`STATE_LOAD_PLUGINS`）執行。`getPluginsFiles()` 從外掛資料夾（`--plugins` 或預設 `plugins/`）找 `*.pl`，**遞迴深度 1**（`getFilesFromDirs(\@folders, 'pl', 'cvs', 1)`），所以 `plugins/<名稱>/<名稱>.pl` 會被找到；`plugins/needs-review/<名稱>/...` 在第二層以下，不會被自動載入（依遞迴深度推得）。
- **載入策略**（`control/sys.txt` 的 `loadPlugins`）：0 不載、1 全載、2 只載 `loadPlugins_list`、3 全載但跳過 `skipPlugins_list`；未設時預設全載。目前 sys.txt 是 `2`，清單為 `macro,profiles,breakTime,raiseStat,raiseSkill,map,reconnect,eventMacro,item_weight_recorder,xconf,OTP,LatamChecksum,AdventureAgency,LATAMTranslate`。
- **API**：
  - `Plugins::register(name, description, unload_cb, reload_cb)`
  - `Plugins::addHook(hookName, \&cb, userData)` / `addHooks([...], ...)`，回傳 handle；`delHook` / `delHooks`。
  - `Plugins::callHook(hookName, \%args)`：callback 簽章 `($hookName, $args, $userData)`；在 callHook 期間增刪 hook 不影響本次呼叫。
  - `Plugins::hasHook(hookName)`。
- 原始碼中 `callHook('…')` 的不同 hook 名稱約 327 種（`grep` 統計）。常見類別：
  - 生命週期：`start`、`start3`、`initialized`、`mainLoop_pre`、`mainLoop_post`、`parse_command_line`。
  - AI：`AI_start`、`AI_pre/manual`、`AI_pre`、`AI_middle`。
  - 封包：`packet_pre/<handler>`、`packet/<handler>`（接收）；`packet_send/<ID>`（送出前，可設 `return` 取消）；`parseMsg/pre`、`RO_sendMsg_pre`；`Network::Receive/willMangle`、`Network::Receive/mangle`；`Network::serverSend/pre`（可直接改 `$$msg`）。
  - 連線：`Network::serverConnect/master`、`Network::stateChanged`、`checkConnection`、`disconnected`、`serverDisconnect/success|fail`、`XKore_start`、`PoseidonReply`、`request_otp_login`。
  - 其他：`packet_mapChange`、`field_nameToBaseName`、`mainLoop::setTitle`、`taskTeleport_mapChanged`、`actor_setName`…
- 主控台指令可由外掛透過 `Commands::register` 新增。

## 2. 內建外掛（`plugins/`，可直接使用）

| 外掛 | 檔案 | 說明（依檔頭／register 描述） |
|---|---|---|
| AdventureAgency | `plugins/AdventureAgency/AdventureAgency.pl` | 「Simple POC for Adventure Agency integration」，在 OpenKore 實作冒險者仲介（組隊媒合）流程 |
| alertSound | `plugins/alertSound/alertSound.pl` | 特定事件播放音效（附 `sounds/`） |
| avoidAssisters | `plugins/avoidAssisters/avoidAssisters.pl` | 目標周圍「會協助」的怪太多就不打 |
| avoidObstacles | `plugins/avoidObstacles/avoidObstacles.pl` | 依 config 定義的動態障礙物做尋路與選怪的距離懲罰 |
| breakTime | `plugins/breakTime/` | 依星期／時段自動斷線與重連（`autoBreakTime` 區塊；原本是核心 `processAutoBreakTime`） |
| checkAggressive | `plugins/checkAggressive/checkAggressive.pl` | 依 `monsters_table.txt` 的 AI 資料判斷主動怪 |
| checkLooter | `plugins/checkLooter/checkLooter.pl` | 依 `monsters_table.txt` 判斷會撿東西的怪（`check_attackLooter` hook） |
| customCaption | `plugins/customCaption/customCaption.pl` | 自訂視窗標題（`windowTitle`） |
| eCast | `plugins/eCast/eCast.pl` | 擴充技能選擇與放置的怪物條件 |
| edenPortalExitSync | `plugins/edenPortalExitSync/edenPortalExitSync.pl` | 同步 config 的 `EdenPortalExit` 與實際伊甸園出口 |
| eventMacro | `plugins/eventMacro/`（`eventMacro/` 下有 Automacro、Condition、Runner、Validator…） | 新版巨集系統（README：作者對舊 macro 外掛的重寫），config 的 `eventMacro_file eventMacros.txt` |
| fixKafraPositionAndPortals | `plugins/fixKafraPositionAndPortals/…` | 修正卡普拉位置與 `portals.txt` 中過時的卡普拉／Zonda 傳送資料 |
| item_weight_recorder | `plugins/item_weight_recorder/…` | 記錄道具重量到 `tables/item_weights.txt` |
| killcountFix | `plugins/killcountFix/`（含 `quests_killcount.txt`） | 修正部分伺服器任務擊殺計數 |
| **LatamChecksum** | `plugins/LatamChecksum/LatamChecksum.pl` | **ROla 專用封包 checksum**，見 §3 |
| **LATAMTranslate** | `plugins/LATAMTranslate/`（`strings.json`） | 只在 serverType `ROla` 啟用，hook `actor_setName`、`packet_pre/public_chat`、`local_broadcast`、`system_chat`、`npc_talk` 等，修正在地化字串 |
| macro | `plugins/macro/`（`Macro/` 下 Automacro、Parser、Script…） | 舊版巨集外掛 |
| map | `plugins/map/map.pl` | 顯示目前地圖（`map_showWater` 等選項） |
| **OTP** | `plugins/otp/`（`OTP/TOTP.pm`） | 監聽 `request_otp_login`，用 `otpSeed` 產生 6 位數、30 秒 TOTP |
| profiles | `plugins/profiles/profiles.pl` | 多組設定檔選擇器 |
| raiseSkill / raiseStat | `plugins/raiseSkill/`、`plugins/raiseStat/` | 自動點技能／素質 |
| reconnect | `plugins/reconnect/reconnect.pl` | 斷線退避重連，依 `timeouts.txt` 的 `reconnect_backoff 30,60,180`、`reconnect_random 20` |
| saveMapReset | `plugins/saveMapReset/saveMapReset.pl` | 回城後地圖與 `saveMap` 不符就清空 `saveMap` |
| teleToDest | `plugins/teleToDest/` | 以瞬移接近指定目的地（`teleToDestOn`、`teleToDestMap`、`teleToDestXY`） |
| timeoutRandomizer | `plugins/timeoutRandomizer/` | 讓 `timeouts.txt` 的值在範圍內隨機 |
| vendingLog | `plugins/vendingLog/` | 擺攤紀錄（支援 `shop_sold_long` 的伺服器） |
| xConf | `plugins/xConf/xConf.pl` | 指令 `iconf`、`mconf`、`pconf`、`sconf`、`priconf` 等，直接改 items_control / mon_control / pickupitems / shop / priority |

## 3. 與官方協定直接相關的外掛

### LatamChecksum（`plugins/LatamChecksum/LatamChecksum.pl`）
- `start3` 時判斷 serverType 為 `ROla` 才掛 hook：`serverDisconnect/fail|success`（重置）、`Network::serverSend/pre`。
- 啟用時機：`$counter == 0` 時遇到送出 `0B1C`（ping）或 `map_login`（後者會再主動 `sendPing()`）。
- 連線狀態 ≥ 4（char server 以後）時，**每個送出的封包尾端附加 1 byte CRC8**：先用 32-bit 封包計數器的四個 byte 經 CRC8 表連鎖查表得到初值，再對封包每個 byte `crc = table[crc ^ byte]`；每送一包 `counter++`。
- CRC8 表是 polynomial 0x07 的標準表（`0x00, 0x07, 0x0E, 0x09, …`）。

### OTP（`plugins/otp/otp.pl`）
- 對應 `Network::Receive::received_login_token` 中 `login_type == 400 || 1000` 的分支（註解「This event must be triggered by OpenKore PR #4036」）。

## 4. `plugins/needs-review/`

約 80 個未維護的舊外掛（例：`packet-recorder`、`packetMiner`、`avoidSyncEx`、`vRO_auth`、`patchconnect`、`ircControl`、`webMonitor`、`mapViewer`、`MediaServer`、`busParty`、`WoE Watcher`…）。依 `Plugins::getPluginsFiles` 的遞迴深度，這些不會被自動載入。本次未逐一閱讀。
