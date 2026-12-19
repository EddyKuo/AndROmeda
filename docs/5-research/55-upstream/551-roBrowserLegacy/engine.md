# Engine：Login／Char／Map 流程與遊戲邏輯

目錄：`src/Engine/`。`GameEngine.js`、`LoginEngine.js`、`CharEngine.js`、`MapEngine.js`、`MapEngine/`（30 個 `.js`）、`SessionStorage.js`、`Replay/`。

封包路由慣例（`src/Engine/AGENTS.md`）：`PACKET.AC.*`／`SC.*` → LoginEngine；`HC.*` → CharEngine；`ZC.*` → MapEngine 或 `MapEngine/*.js`。出站一律 `new PACKET.XX.YYY()` 填欄位後 `Network.sendPacket(pkt)`。Engine 內共 574 處 `hookPacket`（含 UI 中少數）。

## 1. GameEngine（`src/Engine/GameEngine.js`）

見 [architecture.md](architecture.md) §2。要點：

- 伺服器清單來源：`servers` 陣列，或 `data/clientinfo.xml`（預設值）。解析 `clientinfo connection` 下的 `display/desc/address/port/version/langtype/packetver/registrationweb/renewal`，`yellow admin`、`aid admin` 轉成 `adminList`。註解指出很多 clientinfo.xml 格式不正確，所以先砍掉 `<?xml` 前的雜訊再用 `DOMParser`。`<renewal>` 是 roBrowser 自訂標籤。
- 按鈕音效直接用 CP949 位元組字串 `'\xB9\xF6\xC6\xB0\xBC\xD2\xB8\xAE.wav'`（「버튼소리.wav」），程式註解也自承可能有編碼問題。

## 2. LoginEngine（`src/Engine/LoginEngine.js`）

1. `Configs.setServer(server)`；`Session.LangType = server.langtype`（預設 1 = SERVICETYPE_AMERICA）；`Session.isRenewal = Configs.get('renewal')`。
2. `DB.userCharpage = detectEncodingByLangtype(...)`。
3. 設定 PACKETVER（見 network.md）。
4. **DB 延遲初始化閘門**：`!DB.isLoaded && !DB.startedLazyInit` 時，只顯示背景圖＋進度條跑 `DB.lazyInit()`，完成後 `DB.onReady` 重新呼叫 `LoginEngine.init`。REVIEW.md 詳述為何此流程不會並行（不可在載入中切伺服器）。
5. `PluginManager.init()`、`WinLogin.selectUIVersion()`、`Background.setLoginBackground()`。
6. 登入：`Network.connect(address, port)` → 視設定送 `CA.EXE_HASHCHECK` → `CA.LOGIN` 或 `CA.LOGIN_HAN`。
7. 登入成功 `AC.ACCEPT_LOGIN(3)`：存 `AuthCode/AID/userLevel/Sex/webAuthToken`；列出 char server（`DB.getMessage(482/483/484)` 組字串），單一且 `skipServerList` 時直接 `CharEngine.init`；設 10 秒 ping；PACKETVER ≥ 20170315 且有 token 時從 web server 讀快捷列。
8. 各種拒絕：`AC.REFUSE_LOGIN/_R2/3/_EX`、`REFUSE_LOGIN_USA`、`LOGIN_TAREN_REFUSE(2)`、`SC.NOTIFY_BAN`。
9. `autoLogin: [user, pass]` 會自動送出一次後清空。
10. 註冊帳號慣例（README Demo）：帳號加 `_M`／`_F` 後綴（rAthena/Hercules 的新帳號功能），或按 Register 開 `registrationweb`。

## 3. CharEngine（`src/Engine/CharEngine.js`）

- 連 char server：`CH.ENTER`（AID、AuthCode、userLevel、Sex、clientType），之後 `Network.read` 讀 4 bytes 原始 AID。
- Hook：`HC.ACCEPT_ENTER_NEO_UNION(_HEADER/_LIST/_LIST2)`（分段角色清單）、`REFUSE_ENTER`、`ACCEPT_MAKECHAR(_NEO_UNION)`、`REFUSE_MAKECHAR`、`ACCEPT/REFUSE_DELETECHAR`、`DELETE_CHAR3(_RESERVED)`、`NOTIFY_ZONESVR(2)`、`NOTIFY_ACCESSIBLE_MAPNAME`、`SECOND_PASSWD_LOGIN`（PIN code）、`CHARLIST_NOTIFY`。
- PIN code：`CH.PINCODE_REQUEST/CHECK/FIRST_PIN/CHANGE`；角色清單解析用 `PacketVerManager.parseCharInfo`。
- 選角：`CH.SELECT_CHAR` → `HC.NOTIFY_ZONESVR` → `Network.expectClose()` → `MapEngine.init(ip, port, mapName)`。
- 檔尾 TODO：captcha（`07e5/07e7/07e8/07e9`）、改名（`028d/028e/028f`、`08fc`）、換欄位（`08d4/08d5`）尚未實作，並以註解列出這些 opcode。
- `UIVersionManager.selectAllChar()` 為 CharSelect／CharCreate 選版本。

## 4. MapEngine（`src/Engine/MapEngine.js`）

### 進入地圖

1. 連 zone server（`isZone=true` → PacketCrypt 初始化）；送 `CZ.ENTER2`（≥ 20180307）或 `CZ.ENTER`（AID/GID/AuthCode/clientTime/Sex）。
2. < 20070521 時讀 4 bytes 原始 AID。
3. 設定 ping（`CZ.REQUEST_TIME(2)`、可選 `CZ.HBT`）。
4. 第一次初始化時：`MapControl.init()`、hook `ZC.AID`、`ACCEPT_ENTER(2/3)`、`NPCACK_MAPMOVE`、`NPCACK_SERVERMOVE(2)`、`ACCEPT/REFUSE_QUIT`、`RESTART_ACK`、`ACK_REQ_DISCONNECT`、`NOTIFY_TIME`、`PING_LIVE`、`CONFIG(_NOTIFY1~4)`、`REFUSE_ENTER`，並初始化各子 engine（Group、Guild、Friends、Bank…）。
5. `ZC.ACCEPT_ENTER` → 重設 session（寵物、隊伍、公會、mapState 等）→ `onMapChange`。

### `onMapChange`（`ZC.NPCACK_MAPMOVE`）

`MapRenderer.setMap(mapName)` 載完地圖後的 `onLoad`：

- 把 `Session.Entity` 放回 EntityManager（用 `Session.AID` 當 GID，因為換圖清理時 GID 會被設成 -1）。
- 依 `effectState` 生成獵鷹（FALCON）、座狼（WUG）附屬 entity；手推車；aura 重載；招牌（`DB.getAllSignboardsForMap`）。
- 加入整套遊戲 UI（MiniMap、ChatBox、BasicInfo、Inventory、Equipment、ShortCut、SkillList、PartyFriends、Guild、WorldMap、Navigation、MobileUI、JoystickUI…），部分受設定與 PACKETVER 限制（Achievement ≥ 20150513、CheckAttendance ≥ 20180307）。
- `PluginManager.init()`（一次性）。
- 送 `CZ.NOTIFY_ACTORINIT` 告知伺服器載入完成（官方 client 的 LoadEndAck）；≥ 20130320 另送 `CZ.PC_CASH_POINT_ITEMLIST`、`CZ.BLOCKING_PLAY_CANCEL`。

### 走路

`MapControl` → `onRequestWalk` → `walkIntervalProcess`，以 `CZ.REQUEST_MOVE(2)` 送目的地；`checkFreeCell`／`isFreeCell` 查 GAT 可走格。

## 5. MapEngine 子系統（`src/Engine/MapEngine/`，30 個檔）

AGENTS.md 寫 29 個；實際含 `StatusEffects.js` 共 30 個。

| 檔案 | 職責 | hookPacket 數 |
|---|---|---|
| `Entity.js`（3,078 行） | 單位出生／移動／動作／消失／狀態／技能動畫／名稱查詢／表情／MVP／EXP 等。處理 `NOTIFY_STANDENTRY/NEWENTRY/MOVEENTRY` 第 1～11 版、`NOTIFY_ACT(2/3)`、`USE_SKILL(2)`、`NOTIFY_SKILL(2)`、`STATE_CHANGE(3)`、`MSG_STATE_CHANGE(1~5)`、`SKILL_ENTRY(1~5)`、商店／聊天室招牌、`HAT_EFFECT` 等 | 93 |
| `Main.js` | 角色數值、狀態屬性、server tick、warp／重生 | 30 |
| `Item.js` | 撿取／丟棄／背包／裝備／卡片／精煉／改造／附魔／Laphine | 67 |
| `Skill.js` | 技能清單、詠唱、地面技能、auto-spell | 41 |
| `Guild.js` | 公會資訊、成員、職位、技能、徽章、同盟 | 45 |
| `Store.js` | NPC 買賣、露天商店、收購商店 | 28 |
| `Group.js` | 隊伍 | 20 |
| `Rodex.js`／`Mail.js` | 新／舊郵件 | 18／9 |
| `Storage.js` | 倉庫／公會倉庫 | 18 |
| `NPC.js` | 對話、選單、輸入、cutin、進度條、導航 | 16 |
| `Homun.js`／`Mercenary.js`／`Pet.js` | 同伴系統 | 15／5／7 |
| `Quest.js`、`Achievement.js`、`Clan.js`、`Friends.js`、`PrivateMessage.js`、`ChatRoom.js`、`Trade.js`、`CashShop.js`、`Bank.js`、`Roulette.js`、`Captcha.js`、`PCGoldTimer.js`、`MapState.js`、`UIOpen.js` | 其他系統 | 1～14 |
| `OffhandWeapon.js`、`StatusEffects.js` | 雙手武器／盾判斷、狀態開始／循環特效（讀 `DB/Status/StatusEffectTable.js`） | 0 |

`UIOpen.js`（`ZC.UI_OPEN` / `UI_OPEN_V3`）列出官方 UI 類型 0–10（BANK、STYLIST、CAPTCHA、MACRO、UNUSED、TIPBOX、RENEWQUEST、ATTENDANCE、ENCHANTGRADE、CHANGE_MATERIAL、ENCHANT），**只實作 7（簽到）、8（附魔等級）、10（附魔）**，其餘印 `not implemented`。

## 6. Session（`src/Engine/SessionStorage.js`）

全域執行期狀態：`Session.Entity`（玩家）、`Character`、`AuthCode`、`AID`、`GID`、`Sex`、`LangType`、`isRenewal`、`AdminList`、`WebToken`、`ping`、party／guild／同伴旗標、`mapState`（PVP／GVG／Siege／BattleField 等）。

## 7. Replay（`src/Engine/Replay/`）

- **播放官方 RO 回放檔 `.rrf`**（WinLogin 介面選檔，`src/UI/Components/WinLogin/WinLoginCommon.js` 第 81 行）。AGENTS.md 寫 `.rrec`，實際程式與 UI 用的是 `.rrf`。
- `ReplayParser.js`：檔頭註明規格取自 `adsonpleal/rrfparser`。檔頭 112 bytes（100 bytes 字串前綴＋版本＋簽章＋錄製時間），24 個 container 描述（每個 10 bytes）；**只支援 version 5**。資料以錄製時間導出兩把 key（`k1 = int32(year,month,day) >> 5`、`k2 = int32(0,hour,min,sec) >> 3`），逐 4 bytes XOR `imul(k1 + i + 1, k2)` 解密。
- `ReplayPlayer.js`：狀態機 `IDLE → LOADING_REPLAY → APPLYING_SESSION → LOADING_MAP → PLAYING_INITIAL_DATA → INITIAL_DATA_COMPLETE → PLAYING_PACKET_STREAM → REPLAY_FINISHED`，透過 `ReplaySocket` 把錄下的封包餵給一般的封包處理流程。
- `ReplayTypes.js`：opcode、container 類型、視窗 ID 對應元件。

## 8. 參考文件（官方 client 行為）

Engine 改動前要先看 `docs/reference/`（guild、pet、chat），那些筆記記錄了「原版 Windows client 實際怎麼做」以及刻意的偏離（Deviations）。摘要見 [client-facing-notes.md](client-facing-notes.md)。
