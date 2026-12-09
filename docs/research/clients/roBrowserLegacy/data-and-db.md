# 資料層：`src/DB/`、官方資料表、Lua 與編碼

## 1. 結構

| 路徑 | 角色 |
|---|---|
| `src/DB/DBManager.js` | 對外 facade：`DB.getMessage()`、`DB.getItemInfo()`、`DB.getMap()`、`DB.formatMsgToHtml()`、`DB.INTERFACE_PATH`、`DB.LUA_PATH`、`DB.mapalias` 等；保有舊式可變靜態欄位做相容 |
| `src/DB/DBServices.js` | 各 domain service 的組合根 |
| `src/DB/Bootstrap/DBBootstrap.js`、`DBLoadPlan.js` | 初始化生命週期、進度、**依 PACKETVER 決定要載入哪些官方檔案** |
| `src/DB/Loaders/` | `TableLoader.js`（TXT/CSV/XML/BSON）、`LuaTableLoader.js`、`LuaAliases.js`、`LuaRuntime.js`（建 Lua VM）、`ClientFont.js` |
| `Items/`、`Skills/`、`Status/`、`Jobs/`、`Map/`、`Monsters/`、`Pets/`、`Effects/`、`System/` | 各領域資料表與常數 |
| `*Const.js` | 固定數字 ID（Job、Skill、Status、Emotion、EquipmentLocation、ItemType、WeaponType、Effect、PetMessage），有 regression 測試釘住，**不得任意改** |

固定路徑（`src/DB/DBManager.js`）：

- `INTERFACE_PATH = 'data/texture/유저인터페이스/'`（原始碼寫成 CP949 位元組字串 `\xc0\xaf\xc0\xfa...`）
- `LUA_PATH = 'data/luafiles514/lua files/'`

## 2. 內建 JS 資料表（程式碼裡就有的大表）

| 檔案 | 行數 | 內容 |
|---|---|---|
| `DB/Effects/EffectTable.js` | 24,625 | 640 個 effect ID 的視覺參數（見 renderer.md §6） |
| `DB/Skills/SkillInfo.js` | 13,642 | 技能資料（含 SP 消耗等；註解計畫改由 `leveluseskillspamount.txt` 取代） |
| `DB/Items/ItemTable.js` | 8,412 | 物品資料後備 |
| `DB/Map/MapTable.js` | 8,402 | 地圖資訊後備 |
| `DB/Monsters/MonsterTable.js` | 3,749 | 怪物 ID → sprite 名稱（含 `.gr2`） |
| `DB/Status/StatusInfo.js` | 3,121 | 狀態圖示／說明（TODO：尚缺多個 icon 編號） |
| `DB/Monsters/MonsterNameTable.js`、`DB/Items/HatTable.js`、`DB/Map/WorldMap.js`、`DB/Skills/SkillEffect.js`、`DB/Skills/SkillTreeView.js`、`DB/Skills/SkillConst.js`、`DB/Status/StatusConst.js`、`DB/TownInfo.js` | 1,300～2,500 | 怪名、頭飾、世界地圖、技能→效果、技能樹、常數、城鎮資訊 |

`src/DB/` 全部 `.js` 約 96,401 行。這些表多半是「官方 client 寫死在 exe 內、無法從 GRF 取得」的資訊的手工重建（例如 job→sprite 名、武器動作、技能效果對應）。

## 3. 從官方 client 檔案載入的資料（`DBLoadPlan.js`）

### 一律載入

| 檔案 | 用途 |
|---|---|
| `System/Font/` | client 字型（`ClientFont.js`） |
| `data/mp3nametable.txt` | 地圖 → BGM |
| `data/mapnametable.txt` | 地圖顯示名稱 |
| `data/msgstringtable.txt`（PACKETVER ≥ 20230302 改 `msgstringtable.csv`） | 系統訊息字串（`DB.getMessage(n)`） |
| `data/resnametable.txt` | 資源別名（`DB.mapalias`，會送給 Worker 做檔名改寫） |
| `data/simplemsg/msg_emotion.csv`（≥ 20230302） | 表情訊息 |
| `data/num2itemdisplaynametable.txt`、`num2itemresnametable.txt`、`num2itemdesctable.txt`、`idnum2itemdisplaynametable.txt`、`idnum2itemresnametable.txt`、`idnum2itemdesctable.txt`、`itemslotcounttable.txt` | 物品（`loadLua` 為 false 時的舊式 TXT 路線） |
| `data/skilldesctable.txt`、`data/questid2display.txt` | 技能說明、任務（舊式） |
| `data/metalprocessitemlist.txt` | 鍛造 |
| `data/num2cardillustnametable.txt`、`cardprefixnametable.txt`、`cardpostfixnametable.txt` | 卡片插圖與前後綴 |
| `data/fogparametertable.txt`、`data/indoorrswtable.txt` | 霧參數、室內地圖（影響攝影機） |
| `data/ba_frostjoke.txt`、`data/dc_scream.txt` | 詩人／舞孃技能台詞 |
| `data/pettalktable.xml` | 寵物說話 |
| `data/buyingstoreitemlist.txt`（≥ 20100427） | 收購商店 |
| `lua files/worldviewdata/` | 世界地圖 |
| `System/Towninfo.lub` ＋ `SystemEN/Towninfo.lub` | 城鎮資訊（`SystemEN` 註明「不是官方，是翻譯檔」） |
| `SignBoardList.lub` ＋ `SystemEN/Sign_Data.lub` | 地圖招牌 |
| `System/OngoingQuestInfoList.lub` ＋ `SystemEN/OngoingQuests.lub` | 任務 |

### `loadLua: true` 時（`Configs.get('loadLua')`）

`System/itemInfo.lub`（或 `customItemInfo` 指定的檔）、`datainfo/accessoryid.lub`＋`accname.lub`、`spriterobeid.lub`＋`spriterobename.lub`、`npcidentity.lub`＋`jobname.lub`（≥ 20141008）、`petinfo.lub`、`System/PetEvolutionCln.lub`、`enumvar.lub`＋`addrandomoptionnametable.lub`、`ItemDBNameTbl.lub`、`weapontable.lub`、`titletable.lub`（≥ 20170208）、`skillinfoz/skillid.lub`＋`skilldescript.lub`＋`skillinfolist.lub`＋`skilltreeview.lub`、`data/contentdata/effectdata/ez2streffect.bson`（≥ 20211103，四轉技能特效）、`navigation/navi_{map,mob,npc,link,linkdistance,npcdistance}_krpri.lub`（≥ 20111010）、Laphine 相關（≥ 20160601 / 20170726）、`ItemReform/ItemReformSystem.lub`（≥ 20200916）、`System/mapInfo.lub`（`enableMapName` 時）、`System/CheckAttendance.lub`、`System/achievement_list.lub`、`datainfo/tb_cashshop_banner.lub` 等（各自受 `enable*` 與 PACKETVER 限制）。

另外：`System/PrivateAirplane_True.lub`（≥ 20180321）、ItemMoveInfo（≥ 20150422）、`data/contentdata/repute/*.bson`（≥ 20220330，聲望）。

`getSystemAliases('System/xxx.lub')` 會依序嘗試 `xxx`、`xxx_true`、`xxx_sak`、`xxx_Sakray` 各配 `.lub`／`.lua`（`src/DB/Loaders/LuaAliases.js`），對應官方 client 正式服／Sakray 測試服的檔名差異。

### 尚未載入（DBLoadPlan 的 TODO）

`data/skillnametable.txt`、`data/skilltreeview.txt`、`data/leveluseskillspamount.txt`、`System/RecommendedQuests.lub`、`tipoftheday.txt`、`GuildTip.txt`；以及「這些檔應依 PACKETVER 載入」的總 TODO。

## 4. 載入閘門與重載

- `DB.lazyInit` 由 `LoginEngine.init` 以 `DB.startedLazyInit` 旗標保護，永不並行；換伺服器（address/port/packetver 不同）時 `GameEngine.onLoginServerSelected` 重設旗標重載（REVIEW.md「DB / Lua runtime – concurrent execution」）。
- 載入期間只顯示背景＋進度條。

## 5. Lua 執行環境

- `DB/Loaders/LuaRuntime.js`：以 `src/Vendors/wasmoon-lua5.1.js` + `liblua5.1.wasm` 建 5 個 VM（DB、Homun AI、Merc AI、兩者預設 AI）。
- `Core/LuaModuleLoader.js`（1,800 行）：把 Lua 的 `require`／`loadfile`／`dofile` 接到 VFS、遠端 URL 與 Emscripten MEMFS；VFS 與遠端各自有「世代號」避免換 client 檔後舊請求污染負向快取。可用 `luaSearchPaths`、`luaRemoteBaseUrl` 設定。
- `Core/AIDriver.js`：執行官方 `AI/AI.lua` 與 `AI/USER_AI/AI.lua`（生命體、傭兵 AI），在 Lua 內提供 `GetV`、`GetMsg`、`GetResMsg` 等官方 AI API 的轉接（`debugAI` 可開除錯）。

## 6. 編碼規則（`docs/Encoding.md`，重要）

- 沒有全域編碼。`FileManager` 只回 raw bytes，由消費端依情境解碼。
- GRF 檔名與路徑：`windows-1252`（瀏覽器字串處理較穩定；韓文路徑以位元組保留）。
- 使用者可見文字（DB、Lua、UI）：`userCharpage`，由 `langtype` 推得（見 network.md §8）；`loadTable(..., useCharPage = true)`。
- 混合／未知資料（網路）：先 UTF-8，有 `�` 再退回使用者 codepage。
- 新版 client 的 Base64 CSV：先 Base64 解碼再 UTF-8；否則視為 tab 分隔純文字。
- 禁止：在 FileManager 內解碼、用 `String.fromCharCode` 組字串、直接 `TextDecoder`、重複解碼。

## 7. 技能樹合併

`DB/Skills/SkillTreeMerge.js` 把 client 的 `skilltreeview.lub` 與內建 `SkillTreeView.js` 合併（`resetSkillTree`、`keepBuiltInSkills`），client 檔缺漏時保留內建後備。
