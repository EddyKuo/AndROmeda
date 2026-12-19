# 524 官方 client 內部行為（exe 層）

> 初稿：2023-02（整理自 WARP patch 腳本與 exe 行為比對）｜2026-12-03 同步新版 kRO GRF 與實測註記。

主要來源是 WARP 的 patch 腳本。官方 client 沒有符號表，像 `CFileMgr::AddPak` 這類函式名稱是 WARP 作者在註解裡取的，用 roBrowser、伺服器和 RRL 的資料交叉補充。完整細節見 [clients/WARP/client-facing-notes.md](../55-upstream/552-WARP/client-facing-notes.md)。

## 1. 啟動到登入

1. **執行檔與啟動參數檢查**：client 會用 `SearchProcessIn9X`／`InNT` 檢查執行檔，並檢查命令列有沒有帶 `1rag1`（或 `1sak1` 等）。缺少時要求經由 patcher 啟動（`upstream/WARP/Scripts/Patches/NoFilenameCheck.qjs`、`ClientArgs.qjs`）。
2. **掛上 GRF**：`CFileMgr::AddPak("data.grf")`。2010 年以前的主 GRF 叫 `sdata.grf`；RE 版還會再掛 `rdata.grf`。
3. **讀 clientinfo**：讀取點在主 GRF 掛上之後，推論檔案可以放在 GRF 裡。
   - 2008-11 以前只讀 `clientinfo.xml`。
   - 之後先找 `sclientinfo.xml`，找不到再找 `clientinfo.xml`。
   - 較新的 client 預設**不讀** clientinfo，改用硬編碼位址，所以才需要 `RestoreClientInfo`、`NoHardCodedAddr` 這類 patch。
4. **決定登入伺服器位址**：
   - 舊版預設是 `211.172.247.115`。
   - 2018-11-13 以後有 `127.0.0.1:6900`，並依 `g_serverType` 用 switch 選擇。
   - 2020-06-30 以後改成 `kro-agency.ragnarok.co.kr:%d`。
   - client 本身不做 DNS 解析，`EnableDnsSupport` 會插入 `gethostbyname`。
5. **登入視窗**：2010-08-03 到 2018-11-14 之間的 client（Zero 到 2017-10-18）把登入視窗藏起來，改用 token 登入；`RestoreLoginWindow` 會把它加回來。
6. **選登入封包**：
   - langtype 0 或 0x12 送 SSO 封包 0x825，舊版是 0x2B0，其他 langtype 送 0x64。
   - langtype 4、7 會加密密碼。
   - 2018-10-19 以後（Zero 不限日期）有 OTP 流程。
7. **切換伺服器**：從 login 換到 char、再換到 map 時，client 會改連伺服器回傳的 IP；`EnableProxy` 讓它沿用第一次連線的 IP。

對照：roBrowser 用 `ROConfig.servers` 或讀 `data/clientinfo.xml` 決定伺服器（`src/Engine/GameEngine.js` 的 `loadClientInfo`），還支援自訂的 `<renewal>` 標籤。

## 2. 檔案讀取順序

| 規則 | 說明 | 來源 |
|---|---|---|
| 多 GRF | patch 後改讀 `DATA.INI` 的 `[Data]` 段，key 從 9 依序讀到 0，最多 10 個；RE 版會停掉 `rdata.grf`，要自己寫進 INI | `upstream/WARP/Scripts/Patches/MultiGRFs.qjs` |
| 優先順序 | WARP 只是**推論** key 0 優先；roBrowser 的實作則是「數字越小越優先」 | WARP 同上；`upstream/roBrowserLegacy/src/Core/FileManager.js` |
| data 資料夾優先 | 由全域旗標 `g_readFolderFirst` 控制，預設推論是 GRF 優先；有些判斷在旗標設定之前就會執行，所以 patch 要把所有分支都改掉 | `upstream/WARP/Scripts/Patches/DataFolderFirst.qjs` |
| 大小寫 | 官方 client 查 GRF 時不分大小寫 | roBrowser 程式註解 |

## 3. Lua／lub

- client 只有一個全域 lua state。載入時傳的路徑**不含副檔名**，例如 `Lua Files\DataInfo\jobName`，推論是 client 自己補上 `.lub` 或 `.lua`。
- lua 函式用格式字串呼叫，例如 `d>s` 表示輸入 int、回傳 string，代表函式是 `ReqJobName`。
- System 底下的 lub 依版本有不同後綴：Main 用 `_true`，RE／Sakray 用 `_sak` 或 `_Sakray`，例如 `iteminfo_true.lub` 和 `iteminfo_Sak.lub`。2021-10 以後路徑分隔符改成 `\`。
- roBrowser 用 Wasmoon（Lua 5.1）直接執行 `.lub` bytecode，`require` 支援 RO 慣用的反斜線路徑（`upstream/roBrowserLegacy/docs/LuaModuleResolution.md`）。
- 伺服器端會產生 client 要讀的 lub：rathena 的 `map-server-generator` 產生 `navi_*_krpri.lub`、`reputeinfodata.bson`、`itemmoveinfov5.txt`。

## 4. 硬編碼的表與上限

| 類別 | 內容 | 來源 |
|---|---|---|
| 職業 | 有效 ID 為 0–44 和 4001–4400；sprite、imf、調色盤、手部路徑是以韓文字串（산타、결혼、궁수）為錨點的硬編碼表 | `upstream/WARP/Scripts/Patches/CustomJobs.qjs` |
| 生命體 | ID 從 6001 開始，預設上限 6080 | `CustomHomuns.qjs` |
| 頭飾 ViewID | 2013 年以前上限 1000，2013 到 2020-03 是 2000，之後 3000 | `IncrViewID.qjs` |
| 髮型 | 硬編碼對照表加上限比較；伺服器端預設 `max_hair_style: 42`（rathena）或 29（Hercules） | `IncrHairs.qjs`；`upstream/rathena/conf/battle/client.conf` |
| 寵物和怪物的區分 | client 靠 mob 封包的 hair style 欄位判斷，所以 `pet_hair_style` 必須大於該 client 的最大髮型數 | `upstream/rathena/conf/battle/client.conf` |
| 角色數 | `MAX_CHARS`，伺服器和 client 兩邊都要改，client 要用 hex 修改；rathena 註記測過最大 265 | rathena `src/common/mmo.hpp` |
| 鏡頭 | `NEAR_DIST` 230、`FAR_DIST` 400，室內 300；角度常數 -25 和 -65 | `IncrZoom.qjs`、`IncrCamAngle.qjs` |
| 解析度、輸入 | 最低 1024×768；聊天最多 70 字；NPC 輸入最多 2052 | `CustomMinResolution.qjs`、`ResizeBox.qjs` |
| 地圖天氣 | 依地圖名稱硬編碼在 `CGameMode::Initialize` | `upstream/WARP/Scripts/Extensions/GenMapEffectPlugin.qjs` |
| 特效 | 大量效果 ID 的表現寫在 exe 內；roBrowser 用 640 筆手工資料表重建，伺服器端只知道 `EF_*` 編號 | `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js`、`upstream/rathena/doc/effect_list.md` |
| 訊息表 | exe 內嵌一份 msgstringtable，每筆是 `{int32 index, char*}`；伺服器以行號要求 client 顯示訊息，所以 client 的 msgstringtable 必須和 PACKETVER 對應 | `ExtractMsgStrings.qjs`；Hercules `src/map/messages_*.h` |

## 5. 跑一個 client 需要的官方資源

roBrowser 列出的清單（`docs/5-research/55-upstream/551-roBrowserLegacy/client-facing-notes.md` §A）：

- GRF（0x200 或 0x300）和 `DATA.INI`
- `BGM/*.mp3`
- `data/clientinfo.xml`
- `System/*.lub`、`data/luafiles514/lua files/**`
- `data/*.txt`、csv、xml、bson
- `AI/*.lua`
- `System/Font/`
- `data/texture/유저인터페이스/**`
- `data/texture/워터/`
- `data/wav/`
- 官方 exe 為選用，只用來讀 PE 時間戳判斷 PACKETVER

伺服器端需要的是 client 地圖檔：`.gat`、`.gnd`、`.rsw` 加上 `resnametable.txt`，用來產生 mapcache。rathena 預設讀 `db/map_cache.dat`，Hercules 讀 `maps/{re,pre-re}/*.mcache`。

2026-03 的 kRO `data.grf` 已經是 0x300（2026-12-03 實測，見 [523-file-formats.md](523-file-formats.md) §2 第 10 項），rathena 的 `grfio` 讀不了；推論地圖檔要先從 GRF 解出來。

## 6. 防護

client 端用過的防護包括 HackShield（`aossdk.dll`）、nProtect GameGuard、Cheat Defender（`CDClient.dll`，也會加密封包），以及 HKLM 登錄檔和 `IsDebuggerPresent`。這些在 WARP 都有對應的停用 patch（`upstream/WARP/Scripts/Patches/DisableProtect.qjs`）。openkore 則記錄了各官方服目前使用的反外掛（EAC 等）。
