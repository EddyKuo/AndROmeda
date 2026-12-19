# 設定檔（control/）與資料表（tables/）

## 1. 載入機制

- 所有檔案在 `src/functions.pl::loadDataFiles()` 用 `Settings::addControlFile(...)` / `Settings::addTableFile(...)` 登記，每個檔指定 `loader => [\&FileParsers::parseXxx, \%目標雜湊]`、`internalName`、`mustExist`、`createIfMissing` 等。Parser 都在 `src/FileParsers.pm`。
- 搜尋路徑：`--control`、`--tables` 可給多個資料夾（Windows 用 `;`，其他用 `:` 分隔）。servers.txt 的 `addTableFolders`（例：`kRO/Zero;kRO`、`iRO/Renewal;iRO`、`translated/kRO_english;kRO`）會在 `processServerSettings` 時插進 table 搜尋路徑前面，所以同名檔（items.txt、recvpackets.txt…）會優先讀伺服器專屬版本。
- `sys.txt` 的 `locale_compat 1` 會把 `tables/Old` 加進路徑最前面（相容舊 2.0 設定）。
- 載入順序重點：**`servers.txt` 第一、recvpackets 第二**（註解原文 "Load Servers.txt first" / "Load RecvPackets.txt second"），接著 `teleport_items.txt`，然後其他表。

## 2. control/ 設定檔

| 檔案 | 行數 | Parser / 用途 |
|---|---|---|
| `control/config.txt` | 1,007 | 主設定（`parseConfigFile` → `%config`），含 block 語法 |
| `control/sys.txt` | 62 | 全域系統設定（locale、Wx/Vx 介面、bus、外掛載入策略），由 `Settings::loadSysConfig` 最早載入 |
| `control/timeouts.txt` | 277 | 各種 timeout（`parseTimeouts` → `%timeout`），例：`master 12`、`gamelogin 12`、`charlogin 12`、`maplogin 12`、`play 40` |
| `control/items_control.txt` | 1,757 | `<item> <minimum> <auto-store> <auto-sell> [put in cart] [get from cart]` |
| `control/mon_control.txt` | 222 | `<monster> <attack> <teleport> <search> <skillcancel> <lv> <joblv> <hp> <sp> <weight>`；attack：-1 永不打、0 被打才打、1 主動打、2 永遠積極、3 挑釁一次 |
| `control/pickupitems.txt` | 12 | `<item> <flag>`：-1 丟掉、0 不撿、1 撿、2 盡快撿；預設 `all 1` |
| `control/priority.txt` | 17 | 怪物攻擊優先序（越上面越優先） |
| `control/routeweights.txt` | 57 | 跨地圖尋路時各地圖權重 |
| `control/shop.txt` / `buyer_shop.txt` | 21 / 14 | 擺攤／收購攤設定（第一行為店名，`<name>\t<price>[..<max>]\t[<amount>]`） |
| `control/avoid.txt` | 65 | `[Players]`、`[GM]` 等區段：見到時斷線／瞬移／聊天斷線（註解明說範例是 iRO GM 名單、可能過時） |
| `control/responses.txt`、`chat_resp.txt` | 109 / 18 | 自動回話範本 |
| `control/arrowcraft.txt` | 15 | 自動製箭 |
| `control/consolecolors.txt` | 55 | 主控台配色（`parseSectionedFile`） |
| `control/overallAuth.txt` | 0 | 遠端指令授權 |
| `control/poseidon.txt` | 21 | Poseidon 伺服器設定（`ragnarokserver_ip/port`、`queryserver_ip/port 24390`、`server_type`、`fake_ip`、`debug`） |

### 2.1 config.txt 重要區段（依檔內 `########` 標題）

- **Login options**：`master`、`server`、`username`、`password`、`char`、`loginPinCode`、`poseidonServer`/`poseidonPort`/`poseidonTimeout`、`bindIp`、`forceMapIP`、`macAddress`、`otpSeed`（見 Receive.pm 的 OTP 流程）。
- **XKore**：`XKore 0`、`XKore_port 2350`、`XKore_dll NetRedirect.dll`、`XKore_injectDLL 1`、`XKore_autoAttachIfOneExe 1`、`XKore_silent 1`、`XKore_lookForProcess 1`、`XKore_bypassBotDetection 0`、`XKore_exeName ragexe.exe`；XKore 2/Proxy 用 `XKore_listenIp`、`XKore_listenPort 6901`、`XKore_listenPort_map`、`XKore_listenPort_char`、`XKore_publicIp`、`XKore_ID`。
- **Main configuration**：`attackAuto`、`route_*`（隨機走、瞬移、`route_warpByItem*`、`route_maxNpcTries`、`route_avoidWalls`…）、`lockMap*`、`portalCompile` 等。註解特別提醒：部分攻擊距離選項「只在私服（rAthena/Hercules）有效，官方服開了角色行為會怪」。
- **Mercenary / Homunculus Support**、寵物餵食。
- **Block options**：可複製的區塊（`name { ... }`），檔內出現的有 `autoBreakTime`、`autoConfChange`、`attackSkillSlot { lvl dist maxDist maxCastTime monsters notMonsters equip_* ... }`、`attackComboSlot`、`doCommand`、`useSelf_skill`、`partySkill`、`monsterSkill`、`autoSwitch`、`equipAuto`、`useSelf_item`、`buyAuto`、`getAuto`、`avoidObstaclesDefaultPortals`，內含共用的 `[checkSelfCondition]` / `[checkMonsterCondition]` 條件。`teleportAuto_*` 一系列控制自動瞬移（hp、maxDmg、minAggressives、deadly…）。
- **Autostorage/autosell**。
- **Debugging**：`debug`、`debugAssertOnNetwork`、`debugPacket_unparsed`、`debugPacket_received`、`debugPacket_ro_received`、`debugPacket_ro_sent`、`debugPacket_sent`、`debugPacket_exclude`、`debugPacket_include`、`debugPacket_include_dumpMethod`（1–5：簡述、visualDump、dumpData、`DUMP_LINE.txt`、`DUMP_HEAD.txt`）。
- **Plugins**：`eventMacro_*`、`avoidObstacles_enable_move` 等外掛設定。

### 2.2 sys.txt

`locale`、`locale_compat`、`wxHideConsole`、`wxFont`、`bus 0`、`bus_server_host/port`、`bus_userAgent`、Vx 面板設定、`loadPlugins 2` 與 `loadPlugins_list macro,profiles,breakTime,raiseStat,raiseSkill,map,reconnect,eventMacro,item_weight_recorder,xconf,OTP,LatamChecksum,AdventureAgency,LATAMTranslate`、`skipPlugins_list`、`sendAnonymousStatisticReport 0`。

## 3. tables/ 資料表

`tables/` 共 60 個項目（檔案＋子資料夾）。

### 3.1 協定相關

| 檔案 | 說明 |
|---|---|
| `tables/servers.txt` | 伺服器定義（見 §4） |
| `tables/<server>/recvpackets.txt` | 封包長度表；aRO、bRO、cRO、idRO、iRO、jRO、kRO（及 `kRO/Zero`、`kRO/Sakray`、約 80 個 `kRO/<client 日期>/`）、laRO、ROla、rRO、tRO、twRO |
| `tables/<server>/sync.txt` | sync_ex 對照（bRO、cRO、idRO、iRO、kRO/Zero、kRO/Sakray、ROla、rRO、tRO、twRO） |
| `tables/<server>/shuffle.txt` | 送出封包 ID 重排（kRO/Zero、kRO/Sakray、rRO） |
| `tables/eA/recvpackets-v5.txt … -v30.txt` | 依 eAthena `packet_ver` 產生；轉換腳本 `tables/eA/packet_db2recvpackets` |
| `tables/packetlist.txt` | 3,108 行「PACKETS HISTORY SINCE 2004 UPDATED IN 2018-08-27 BY ALISONRAG」；欄位：`ID LEN TYPE(recv/send) OPENKORE_SUB PACKET_NAME(Aegis) HERCULES_FUNCTION`，例：`0064 55 send master_login CA_LOGIN lclif->p->parse_CA_LOGIN` |
| `tables/packetdescriptions.txt` | `[Recv]`/`[Send]` 封包描述，debug 輸出用 |

### 3.2 遊戲資料（多來自 client 資料檔，依伺服器覆寫）

- 通用（根目錄）：`cities.txt`、`directions.txt`、`elements.txt`、`emotions.txt`、`equiptypes.txt`、`haircolors.txt`、`headgears.txt`、`itemtypes.txt`、`item_hand_type.txt`、`item_options.txt`、`item_stack_limit.txt`、`item_weights.txt`、`msgstringtable.txt`、`statusnametable.txt`、`title_name.txt`、`skillsarea.txt`、`skillsencore.txt`、`spells.txt`、`teleport_items.txt`、`no_teleport_maps.txt`、`monsters_table.txt`（含 AI mode 旗標欄位如 `isAIMode_Aggressive`、`isAIMode_Looter`）、`npc_shops.txt`、`portals*.txt`（`portals.txt` 3,527 行，格式 `<來源圖 x y> <目的圖 x y> [zeny] [ticket] [對話序列]`）、`achievement_list.txt` 等。
- `*_id_handle.txt`（`SKILL_id_handle.txt`、`STATUS_id_handle.txt`、`LOOK_id_handle.txt`、`MAPPROPERTY_*`、`ITEMOPTION_id_handle.txt`…）：client/伺服器的常數 ID ↔ 名稱對照。
- 各服子資料夾（例 `tables/twRO/`）：`items.txt`、`itemsdescriptions.txt`、`itemslots.txt`、`itemslotcounttable.txt`、`maps.txt`、`resnametable.txt`、`skillnametable.txt`、`skillsdescriptions.txt`、`skillssp.txt`、`quests.txt`、`msgstringtable.txt`、`title_name.txt`、`recvpackets.txt`、`sync.txt`…。twRO 另有 `chinese/` 子資料夾。
- `resnametable.txt` 以 `parseROLUT(..., 1, ".gat")` 載入到 `%mapAlias_lut`（地圖別名 → 共用同一份地形）。
- `tables/translated/`、`tables/Old/`：翻譯版與舊版資料。
- `tables/tools/`：`itemdb_equip_yml_to_item_hand_type_txt.pl`、`mobdb_yml_to_monsters_table_txt.pl`、`rathena_npcfolder_to_shops_table_txt.pl`（從 rAthena 資料產生表格）。

## 4. servers.txt 詳解

- 檔頭說明：「Do not change server identifiers (in [])」；可用 `title` 改顯示名稱。
- `processServerSettings`：`config{master}` 沒設時跳選單（排除 `dead`）；選到 dead 的顯示 `dead_message` 後結束。XKore 1 只要求 `serverType`，其他模式要求 `ip port master_version version serverType`。
- 選項出現次數（實測）：`ip/port/master_version/version/serverType/serverEncoding/addTableFolders` 各 17、`charBlockSize` 16、`dead` 12、`blockingPlayerCancel` 12、`storageEncryptKey` 11、`rankingSystemType` 10、`pinCode` 10、`charDeleteDateType` 10、`itemListType` 9、`secureLogin*` 5、`ignoreAntiCheatWarning` 5、`gameGuard` 5、`patchserver/patchpath` 2、`OTP_ip/OTP_port` 2、`fields_folder` 2、`sendCryptKeys` 1、`private` 1、`field_morocc` 1、`accountIdFromBuffer` 1、`itemListUseOldType` 1。
- 其他程式會讀但目前檔內沒用到的：`recvpackets`、`paddedPackets*`、`preLoginCode`、`fieldsFolder`、`field_<map>`（通用形式）。

各伺服器的實際值整理在 [client-facing-notes.md](client-facing-notes.md#1-支援的官方伺服器tablesserverstxt)。
