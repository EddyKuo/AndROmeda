# 從 WARP 反推的官方 RO client（Ragexe 系列）內部行為

> WARP 的 patch 必須先在 client 裡「找到」目標，才能改；所以腳本裡的搜尋字串、pattern 註解、`validate` 日期條件，本身就是一份 client 逆向筆記。
> 本文**只寫腳本裡看得到的事實**，標「推論」的是作者據程式碼推得、腳本沒明講的部分。函式／變數名（如 `CLoginMode::OnChangeState`、`g_serviceType`）是 WARP 作者在註解裡用的名稱，不是 client 裡的符號（官方 client 沒有符號表）。
> 路徑以 repo 根目錄為根。日期格式為 `Exe.BuildDate`（YYYYMMDD）。

---

## 1. client 種類判斷：Main／Renewal（RE）／Zero／Sakray

`upstream/WARP/Scripts/Init/Roc.mjs`：

| 屬性 | 判斷方式 |
|---|---|
| `IsRenewal` | exe 內含字串 `rdata.grf` |
| `IsZero` | exe 內含字串 `Software\Gravity Soft\RenewSetup Zero`（Zero client 的登錄檔路徑） |
| `IsMain` | 兩者皆非 |
| `Post2010` | `BuildDate > 20100000` |
| `HasLWhidden`（登入視窗被藏起來） | `BuildDate > 20100803 && (BuildDate < 20171018 \|\| (BuildDate < 20181114 && !IsZero))` |
| `HasPktKeys`（有封包混淆 key） | `BuildDate >= 20110817` |
| `HasFP`（用 frame pointer） | CODE 區段開頭附近找得到 `CC CC CC CC CC 55 8B EC`（或 NOP 版本）；2022+ client 從 +0x3000 開始找 |

**Sakray（測試服）**：沒有獨立旗標；而是透過檔名分辨——
- clientinfo：2008-11 之後先找 `sclientinfo.xml`，找不到才用 `clientinfo.xml`（同檔）。
- lub：RE client 的 lub 多用 `_sak`／`_Sakray` 後綴，Main client 用 `_true`／`_True`（`upstream/WARP/Scripts/Patches/CustomPath.qjs` 的 `parts` 定義，選後綴的依據是 `ROC.IsRenewal`）。
- `g_serverType`：字串 `sakray` 之後有 `mov [g_serverType], 1`（`upstream/WARP/Scripts/Init/ServerType.mjs`）。

**其他版本標記**：
- 視窗標題原值 `Ragnarok`，Zero 為 `Ragnarok : Zero`（`upstream/WARP/Scripts/Patches/WindowFrame.qjs`）。
- 沒用 launcher 啟動時的訊息是 `Please run Ragnarok.exe` 或 RE 的 `Please run Ragnarok_RE.exe`（`upstream/WARP/Scripts/Patches/CustomMissingLauncherMsg.qjs`）。
- 編譯器：`Exe.Version` 6／9／10／11／14（VC6、VC9、VC10、VC11、VC14），VC14 又分 `14.16`、`14.29`（新 client）。幾乎每個 patch 都要依此換 pattern；例如 VC14.29 的 client 不再 PUSH `america`、`sakray` 字串，而是用 `cmp dword ptr [reg], 'amer'` 分段比對（`Init/LangType.mjs`、`Init/ServerType.mjs`）。
- 早期 client 的主 GRF 叫 `sdata.grf`，2010 之後是 `data.grf`（`upstream/WARP/Scripts/Init/DataPack.mjs`）。

## 2. langtype（服務類型）

`upstream/WARP/Scripts/Init/LangType.mjs`：
- langtype 存在全域 `g_serviceType`；client 解析服務名稱字串時，比對 `america` 後執行 `mov dword ptr [g_serviceType], 1`，WARP 以此取出位址。
- 大量功能用 `cmp [g_serviceType], N` 開關，WARP 很多 patch 就是把這些比較改成無條件跳躍：
  - `msgStringTable.txt`：`InitMsgStrings` 中 `g_serviceType == 0`（韓國）時用內建韓文表，非 0 才讀 txt；`MsgStrings` patch 強制讀 txt（`upstream/WARP/Scripts/Patches/ReadTxtFile.qjs`）。
  - `questID2display.txt`：原本只在 langtype 0 讀（`Patches/Data.yml` 的 `QuestDisplay` 說明；Zero client 不適用）。
  - 登入封包：見第 4 節，與 langtype 0、4、7、0x12（18）、0xB（11）比較。
  - `/who`、`/showname`、公會括號（langtype 0 用日式括號）、刪角改用 email、信箱寫信、國旗表情、官方調色盤、說明訊息等都是 langtype 限定（見 [patches-catalog.md](patches-catalog.md) 的 `EnableWho`、`GuildBrackets`、`DeleteCharWithEmail`、`EnableMailAccess`、`EnableFlagEmotes`、`OfficialPal`、`NoHelpMsg`）。
- `InitClientInfo`／`InitDefaultClientInfo` 內有依服務類型的 switch（錯誤字串 `Unknown ServiceType !!!`），韓服分支呼叫 `SelectKoreaClientInfo()` 後**跳過** `SelectClientInfo()`；`CallKoreaClientInfo` patch 讓兩者都被呼叫（`upstream/WARP/Scripts/Patches/CallKoreaClientInfo.qjs`）。
- 韓服 ExternalSettings：`Lua Files\service_korea\ExternalSettings_kr`、Zero 為 `Lua Files\service_korea\zero_server\ExternalSettings_kr`，依 `g_serviceType` 決定是否載入（`upstream/WARP/Scripts/Patches/LoadKrExtSettings.qjs`）。

## 3. client 怎麼決定登入伺服器

### 3.1 clientinfo.xml / sclientinfo.xml
- 檔名：2008-11 前固定 `clientinfo.xml`；之後先找 `sclientinfo.xml` 再找 `clientinfo.xml`（`upstream/WARP/Scripts/Init/Roc.mjs`）。
- 讀取點緊跟在 `data.grf` 被加入（`CFileMgr::AddPak`）之後——`CustomClientInfo` 只在 `DGRF.RefAddr` 後 0x100 bytes 內找 clientinfo 字串的引用（`upstream/WARP/Scripts/Patches/CustomPath.qjs`）。推論：clientinfo.xml 是在主 GRF 掛上之後才讀，所以它可以放在 GRF 裡。
- VC11+ 用 `movq/movups xmm, [nameAddr]` 複製檔名字串（不是 PUSH），sclientinfo 還會多一段 `movss/movq [nameAddr+8]`——改檔名時要改多處，且長度限制 9–20 字元（同檔）。
- XML 解析：用 `XMLElement::FindChild("port")` 之類的呼叫取子節點（`upstream/WARP/Scripts/Patches/EnableDnsSupport.qjs` 找 `push "port"; mov ecx, reg; call FindChild`）。
- 命令列 `/account:` 參數會讓 client 改走另一條 clientinfo 載入路徑（`strstr` 比對後 `jz _loadClientInfo`）；`IgnoreAccArg` 讓它忽略此參數（`upstream/WARP/Scripts/Patches/ClientArgs.qjs`）。
- `ShowRegisterBtn` 說明提到 clientinfo 的 `<registrationweb>` 欄位會被註冊按鈕開啟（`upstream/WARP/Patches/Window.yml`）。
- `RestoreClientInfo`（「恢復 clientinfo.xml 讀取並停用硬編碼伺服器位址」）是加密的 `.ejs`，細節看不到；但從描述可知**較新的 client 預設不讀 clientinfo.xml，改用硬編碼位址**。

### 3.2 硬編碼位址
- 舊預設帳號伺服器位址：`g_accountAddr` 預設指向字串 `211.172.247.115`（`EnableDnsSupport.qjs` 以此找 `mov [g_accountAddr], offset "211.172.247.115"`）。client 原生不做 DNS 解析；patch 是在讀到 clientinfo 的 `port` 時插入 `gethostbyname`（ws2_32 #52）＋`sprintf("%d.%d.%d.%d")` 把網域換成 IP。
- 2018-11-13+（Zero 為 2017-10-19+）的 client 有硬編碼的 login／OTP 位址與埠：字串 `127.0.0.1`、埠字串 `6900`，以及 `g_serverType` 為 switch 的位址選擇（`cmp regA, 3; ja default; jmp [regA*4+table]`）。2020-06-30 之後改成 `snprintf(g_auth_host, 0x81, "%s:%d", "kro-agency.ragnarok.co.kr", port)`。`NoHardCodedAddr` 把這些改成 clientinfo 的位址與埠（`upstream/WARP/Scripts/Patches/NoHardCodedAddr.qjs`；`validate` 也要求 `ROC.ClInfoAddr > 0`）。
- 2017+ client 硬編碼 HTTP 服務位址：`http://112.175.128.140:3000`、`http://112.175.128.30:3000`、`http://192.168.5.54:3000`；`NoHardCodedIP` 改成 `http://0.0.0.0/`（`upstream/WARP/Scripts/Patches/NoHardCodedIP.qjs`）。
- 其他硬編碼 URL：錯誤處理中有 `http://www.ragnarok.co.in/index.php`（`LoginMode.qjs` 註解；2026-12-19 查，網址已失效）、改設定後會開 `ro.gnjoy.com`（`NoGNJoyLaunch`）、MerchantStore 存取 URL（`CustomMerchantURL`）。
- 換伺服器（login → char → map）時 client 會改連 server 回傳的 IP；`EnableProxy` 在 `CConnection::Connect` 裡改為沿用第一次的 IP（錨點字串 `Failed to setup select mode`，`upstream/WARP/Scripts/Patches/EnableProxy.qjs`）。

## 4. 登入流程與登入封包

`upstream/WARP/Scripts/Patches/LoginMode.qjs`、`DisableEncr.qjs`、`SkipServiceSelect.qjs`、`ClientArgs.qjs`、`NoFilenameCheck.qjs`：

- **啟動檢查**
  - 執行檔名稱檢查：`WinMain` 呼叫 `SearchProcessIn9X`／`SearchProcessInNT`，失敗就顯示韓文 `정상적인 라그나로크 클라이언트를 실행시켜 주시기 바랍니다.`（請執行正常的 Ragnarok client）並結束。
  - 啟動參數：用 `strstr` 檢查 `1rag1`（及 `1sak1` 等「1*1」參數），沒帶就要求經 patcher 啟動。
  - 主執行緒在 `CoInitialize` 之後可能呼叫 `CreateMutexA` 做多開限制；WARP 的 `NoMultiWindow`（**禁止**多開）若 client 沒有就自己插入 `CreateMutexA("Global\Surface")`＋`WaitForSingleObject`，逾時（已存在）就 `ExitProcess`（`upstream/WARP/Scripts/Patches/NoMultiWindow.qjs`）。WARP 沒有「允許多開」的 patch。
- **服務選擇／帳號清單**：字串 `passwordencrypt` 附近設定 `g_hideAccountList`；`SkipServiceSelect` 強制它為 1。
- **登入視窗被藏**：`HasLWhidden` 的 client（2010-08-03 之後、2017-10-18／2018-11-14 之前）在 `CLoginMode::OnChangeState` 裡原本 `UIWindowMgr::MakeWindow(3)`（建立登入視窗）的呼叫被拿掉，改成檢查 `g_Tparam`（token 登入）。`RestoreLoginWindow` 把 `push 3; mov ecx, g_windowMgr; call MakeWindow` 寫回去。
  - 同時修改 `CModeMgr::SendMsg` 的錯誤處理：原本錯誤（密碼錯、連線失敗）會 Quit，patch 改成切回 mode 3（Login）並傳 idle 值 `0x271D`；錯誤處理中有 `cmp [g_serviceType], 0Bh` 分支。
  - 2013-03-20～2014-02-26 的 client 還要額外修一個函式回傳 1。
- **送哪種登入封包**（`CLoginMode::ChangeState`）：
  ```
  cmp byte ptr [g_passwordencrypt], 0 ; jne skip
  mov reg, [g_serviceType]
  test reg, reg ; jz _sendSSO      ; langtype 0 → SSO 封包 0x825（舊 client 為 0x2B0）
  cmp reg, 12h  ; jz _sendSSO      ; langtype 18 → SSO
  ...否則送 0x64
  ```
  - `UseSSOLogin`：所有 langtype 都送 SSO 封包（給 launcher 帶帳密）。
  - `UseOldLogin`：強制送 0x64（給沒有登入視窗介面的新 client）；適用 `BuildDate > 20100803 && !HasLWhidden`。
  - `NoPassEncr`：在其後 `cmp reg, 7`／`cmp reg, 4` 的分支（langtype 7、4 會加密 0x64 的密碼）改成不加密；適用 `!HasLWhidden && BuildDate > 20170000`。
  - `NoLoginEncr`：2008-06～2010-08-03 的 client 送 0x2B0 前會呼叫加密函式（`push reg; call Encryptor; mov ecx, 6`），patch 改成直接用原始密碼。
- **OTP**：2018-10-19 之後（或 Zero）有 OTP 登入封包，`NoLoginOTP` 停用（`upstream/WARP/Scripts/Patches/NoLoginOTP.qjs` 的 validate）。
- 帳號、角色名、密碼有 4／6 字最短長度限制（`NoLetterLimit` 群組）。
- 送出的 `version` 值可帶 client flag：`SendClientFlags` 在字串 `langtype` 附近把 version 位址換成 `0x80000000 | (PreviewInShop?1) | (PreviewInDealer?2)`（`upstream/WARP/Scripts/Patches/SendClientFlags.qjs`）。

## 5. 封包加密／混淆 key

`upstream/WARP/Scripts/Init/Packet.mjs`、`upstream/WARP/Scripts/Patches/DisableEncr.qjs`、`CustomEncKeys.qjs`、`upstream/WARP/Inputs/PacketKeyMap.yml`：

- 2011-08-17 起的 client 才有 key（`ROC.HasPktKeys`）。
- 三把 32-bit key 由 `CRagConnection::ObfuscateOrInit`（WARP 稱 `KeySetter`）設定，`ecx = dword ptr [KeyAddr]`（連線物件）。找法：
  1. 錨點：字串 `PACKET_CZ_ENTER` 被 PUSH 處；或 `CRagConnection::instanceR → GetPacketSize → SendPacket → CConnection::SetBlock` 的呼叫序列；2020-08 之後的 client 這些都沒了，改用 `RegSetValueExA(…, "CASH_CATEGORY", REG_DWORD)` 當錨點。
  2. 在錨點前 0x100 bytes 內判斷 key 設定方式：

| `KS_Type` | client 寫法 | key 在哪 |
|---|---|---|
| `Pusher` | `mov ecx,[KeyAddr]; push key3; push key2; push key1; call KeySetter` | 直接是 PUSH 的立即值 |
| `Mover` | `mov ecx,[KeyAddr]; push 1; call ObfuscateOrInit`，函式內 `mov [reg+disp], keyN` ×3（順序不固定，以 `disp/4-1` 決定第幾把） | 函式開頭 0x60 bytes 內 |
| `Sharer` | 函式內 `cmp eax,1; jne; mov eax, keyA; mov [ecx+dA],eax; mov [ecx+dC],eax; mov [ecx+dB], keyB`（兩把 key 共用同值） | 同上 |
| `Virtual` | 函式被虛擬化（保護殼），抓不到 | `BuildDate <= 20180308` 時查 `Inputs/PacketKeyMap.yml`（49 筆，日期→三把 key）；更新的 client 程式碼直接設 `[0,0,0]` |

  - `Exe.Version > 11`（即 VC14）的 client 在函式內用 `eax` 當基底暫存器，舊版用 `ecx`。
- `NoPacketEncr`（map server）：`Pusher` 型把加密呼叫改成 `xor eax,eax`；其他型直接把 `KeySetter` 開頭改成 `xor eax,eax; retn 4`。
- `NoEncrForLC`（2018-03-09 之後，login/char server）：hook `ObfuscateOrInit` 呼叫，遇到下列封包 ID 就不混淆、直接回傳 0：
  `0x64, 0x277, 0x2b0, 0x27c, 0x825, 0x1db, 0xacf, 0x200, 0x204, 0x827, 0x829, 0x82b, 0x65, 0x66, 0x68, 0x1fb, 0xa39, 0x187, 0x28d, 0x28f, 0x8fc, 0x7e5, 0x7e7, 0x8b8, 0x8c5, 0x8be, 0x8ba, 0x8d4, 0x9a1`
  推論：2018-03 之後的 client 對送往 login/char server 的封包也會走混淆流程，這份清單就是登入／選角階段會送出的封包。
- `CustomFirst/Second/ThirdKey` 都 `needs: NoEncrForLC`，三者透過 `CACHE` 的 `EncKeys` 標籤共用一段 key 設定碼。
- Cheat Defender（新 client）：`CDClient.dll` 也會加密封包；全域 `g_CCheatDefenderMgr` 的 `enc_enabled` 成員被設為 1，`NoCDefender` 改成 0（`upstream/WARP/Scripts/Patches/DisableProtect.qjs`）。

## 6. GRF／data 讀取順序

- **主 GRF 掛載**：`push offset "data.grf"; mov ecx, g_FileMgr; call CFileMgr::AddPak`（VC14.16 為 `mov ecx, g_fileMgr; test eax,eax; setne [x]; push "data.grf"`）。部分版本（VC14.16、2010 前）的 AddPak 之後緊接 `push "rdata.grf"`（或 `"1pvpsak1"`），WARP 拿它當 pattern；RE client 才有 `rdata.grf` 字串，推論是再掛一個 GRF（`upstream/WARP/Scripts/Init/DataPack.mjs`、`upstream/WARP/Scripts/Patches/MultiGRFs.qjs`）。
- **多 GRF（`GRFsFromIni`）**：patch 把 data.grf 的 AddPak 換成自訂函式，用 `GetPrivateProfileStringA("Data", key, …, ".\DATA.INI")` 依序讀 key `9`→`0`（每個都呼叫一次 AddPak）；一個都沒有時用 `WritePrivateProfileStringA` 寫入 `2=data.grf` 後重來。RE client 會把 `rdata.grf` 字串第一個位元組改成 0（不再掛 rdata.grf），所以 rdata.grf 要自己寫進 INI。範例 INI：`[data] 0=adata.grf 1=bdata.grf`（`Inputs/Sample_DATA.INI`）。
  - 推論：AddPak 呼叫順序是 9→0；若 client 是「後掛的優先」，則 key 0 優先權最高（與 NEMO 慣例一致），但腳本沒有明寫優先權。
- **data 資料夾優先**：全域旗標 `g_readFolderFirst`，在字串 `loading` 被 PUSH 前後依條件設定（VC6–10：`jz +7; mov byte [g_readFolderFirst], 1`；VC11+：`cmovne` + `mov [g_readFolderFirst], r8`）。client 在多處 `cmp byte [g_readFolderFirst], 0; jz` 決定先查 data 還是 GRF，**有些比較甚至在旗標被設定之前就執行**，所以 `DataFolderFirst` 同時強制設定與 NOP 掉所有 jz（`upstream/WARP/Scripts/Patches/DataFolderFirst.qjs`）。推論：原本旗標來自設定（登錄檔或 clientinfo），預設是 GRF 優先。

## 7. Lua／lub 載入

`upstream/WARP/Scripts/Init/Lualnterface.mjs`、`upstream/WARP/Scripts/Patches/CustomPath.qjs`、`CustomJobs.qjs`、`SkipLub.qjs`、`ItemInfoPerServer.qjs`、`AddLuaOverrides.qjs`：

- client 內有一個全域 lua state（`GlobLuaState`），載入檔案的方式是 `mov ecx, [GlobLuaState]; push offset "Lua Files\...\檔名"; call CLua::Load`；**路徑字串不含副檔名**（如 `Lua Files\DataInfo\jobName`、`Lua Files\DataInfo\NPCIdentity`）。推論：client 自己補 `.lub`／`.lua`（`CustomQuestLua` 範例清單同時有 `.lua` 與 `.lub`）。
- 呼叫 lua 函式：`sub esp, N; mov ecx, esp; push offset "ReqJobName"; call Allocator` 配置函式名，再 push 格式字串（`d>s`＝輸入 int、回傳 string；`d>d`、`dd>d`、`dd>s`）後 `call FnInvoker`。`ReqJobName` 用於怪物與生命體名稱。
- `Lua Files\DataInfo\` 一系列表（`jobName`、`NPCIdentity`、`accName`、`ShadowTable`、`SpriteRobeName`、`WeaponTable`、`AddRandomOption`、`ShieldTable`…，`_F` 結尾為函式檔），見 `Inputs/LuaOvrdSpec.yml` 的對照。
- `System/` 下的 lub 與命名規則（`CustomPath.qjs`）：

| patch | Main client | RE client（Sakray 後綴） |
|---|---|---|
| `CustomItemInfoLub` | `System/iteminfo_true.lub` 或 `iteminfo.lub` | `System/iteminfo_Sak.lub` 或 `iteminfo.lub` |
| `CustomMonSizeEffLub` | `System/monster_size_effect_new.lub` / `.lub` | `_sak_new.lub` / `_sak.lub` / `.lub` |
| `CustomPetEvoClnLub` | `system\PetEvolutionCln_true.lub` / `.lub` | `_sak.lub` / `.lub` |
| `CustomPrivAirplaneLub` | `System\PrivateAirplane_True.lub` | `_Sakray.lub` |
| `CustomMapInfoLub` | `system\mapInfo_true.lub` | `_sak.lub` |
| `CustomOngQuestInfoLub` / `CustomRcmdQuestInfoLub` | `system\OngoingQuestInfoList_True`、`RecommendedQuestInfoList_True`（前綴，不含 `.lub`） | `_Sakray` |
| 固定檔名 | `system\Achievement_list.lub`、`System/Towninfo.lub`、`System/tipbox.lub`、`System/CheckAttendance.lub` | 同 |

  - 2021-10 之後的 client 路徑分隔符從 `/` 改成 `\`（patch 找不到時會改用 `\` 再找）。
- iteminfo 載入後會呼叫 lua 的 `main` 函式（錨點字串 `ItemInfo file Init`）；`ItemInfoPerServer` 改成把角色伺服器名稱當參數傳給 `main`。
- `Towninfo`（錨點 `TownInfo file Init`）、`Lua Files\SignBoardList`、`SignBoardList_F` 可被跳過（`SkipLub.qjs`）。
- 狀態圖示有硬編碼表，也會讀 `stateiconimginfo.lub`（`UseStateLubIcon`）。
- 2022-09 之後的新 client 有「分支載入」：某些 lua 檔的載入需要 `LUA.loadLuaAfter` 特別處理（CHANGELOG 2022-09-24）。
- lua 錯誤（如 `attempt to call nil value`）預設跳 MessageBox，`IgnoreLuaErr` 改送 debugger。

## 8. txt 資料表

- `msgStringTable.txt`：client 內也內嵌一份訊息表，結構為連續的 `{int32 index, char* string}`（8 bytes／筆，index 從 0 遞增），`ExtractMsgStrings` 依此匯出（`upstream/WARP/Scripts/Extensions/ExtractMsgStrings.qjs`）。
- `questID2display.txt`（`ITEM_INFO::InitItemInfoTables` 內 langtype 判斷）、`mp3NameTable.txt`（BGM 對照；`NoBGMAudio` 把它清空）、`manner.txt`（髒話過濾）、`dc_scream.txt`、`ba_frostjoke.txt`（技能喊話）、`ViewPointTable.txt`（鏡頭鎖定）、`..\licence.txt`（EULA，錯誤訊息 `No EULA text file. (licence.txt)`）。
- `ExtractTxtNames` extension 可列出某版 client 內所有 `.txt` 名稱。

## 9. 職業／外觀相關的硬編碼表

### 9.1 職業（`upstream/WARP/Scripts/Patches/CustomJobs.qjs`、`Inputs/Luafiles514/Lua Files/JobInfo/`）
- client 在程式裡以**硬編碼字串表**決定每個職業的：sprite 路徑前綴、imf 前綴、調色盤前綴、手部（武器）路徑前綴、職業名稱。WARP 用這些韓文字串當錨點：
  - `산타`（Santa 服裝 sprite 後綴，`mov [reg+68h], offset`）
  - `결혼`（婚禮服 imf 後綴，Santa 也共用）
  - `궁수`（弓箭手調色盤，`mov [reg+0Ch], offset`）、`궁수\궁수`（弓箭手手部路徑）
  - `Acolyte`（英文職業名表，`mov [reg+10h], offset`）
  - `TaeKwon Girl`（依性別的名稱指派；2019-08（RE）／2019-08-10（Main）前後寫法不同）
- 有效職業 ID 範圍：`0`～`0x2C`（0–44）與 `0xFA1`（4001）～上限；patch 預設上限 4400（可設 4400–5000）。`PCIds.lub` 註解也寫「IDs need to be within 0 - 44 or 4001 - 4400」。
- 自訂職業 lua 在 `Lua Files\DataInfo\NPCIdentity` 載入後接著載入 `Lua Files\JobInfo\PCIds/PCPaths/PCImfs/PCHands/PCPals/PCNames/PCFuncs`；函式介面為 `ReqPCPath`、`ReqPCImf`、`ReqPCPal`、`ReqPCHandPath`、`ReqPCJobName`、`MapPC*`、`GetPCNameOvrd`、`GetHalter`（坐騎）、`IsDwarf`（Doram 判斷）、`GetSprScale`。
- client 也有硬編碼的 sprite 大小檢查（Doram 縮小）與坐騎取得函式，`CustomJobs` 一併改成呼叫 lua。
- 需要 2010 後的 client（`validate = IsPost2010`）。

### 9.2 生命體、盾牌、技能
- 生命體：名稱表以 `LIF` 為起點（`mov [reg+5DC4h], offset "LIF"`），ID 從 6001 開始；`CustomHomuns` 改用 `ReqJobName` 查名稱，上限預設 6080（可設到 7000）（`upstream/WARP/Scripts/Patches/CustomHomuns.qjs`）。
- 盾牌：sprite 後綴硬編碼 `_가드`（Guard）、`_버클러`（Buckler）等；`CustomShields` 改讀 `Lua Files\DataInfo\ShieldTable`／`ShieldTable_F`，類型數預設 10（最少 6）（`upstream/WARP/Scripts/Patches/CustomShields.qjs`）。
- 3D 怪物（Granny）：`model\3dmob_bone\%d_%s.gr2`，`C3dGrannyBoneRes::GetAnimation` 只允許小編號（比較 `cmp esi, 9`／`0Ah`）；`No3DBoneLimit` 移除（`upstream/WARP/Scripts/Patches/No3DBoneLimit.qjs`）。

### 9.3 髮型與頭飾（`upstream/WARP/Scripts/Patches/IncrHairs.qjs`、`IncrViewID.qjs`、`SharedPal.qjs`）
- 頭部 sprite 路徑格式含 `\머리통\%s\%s`（머리통＝頭），調色盤 `머리\머리%s_%s_%d.pal`（VC6／早期 VC9 為 `머리\머리%s%s_%d.pal`）。新 client 有 Doram 時同類格式字串會出現多次。
- client 有一張**硬編碼的髮型對照表**加上上限比較；`IncrHairStyles`／`Allow65kHairs` 改成直接用數字產生 ID、放寬比較（65535 時直接把比較後的跳躍改成無條件）。另外一部分中層頭飾 sprite 依髮型編號而定，超過已知值時改用 idx 1（stage 2，只在 VC9+）。
- 頭飾 ViewID 上限：`< 2013` 為 1000、`2013～2020-03` 為 2000、`> 2020-03` 為 3000；位置在 `ReqAccName`（lua 頭飾名稱函式）被 PUSH 處附近的 2–3 個 `mov/cmp/push 常數`；`IncrViewID` 最高可改到 64000。
- 共用調色盤格式：`body_%s_%d.pal`、`body_%d.pal`、`head_%s_%d.pal`、`head_%d.pal`（patch 產生的格式，見 `Patches/Data.yml`）。
- 創角視窗另有髮型／髮色上限（`IncrNewCharHairs`；`CustomCharCreateSecond` 的 Doram 預設髮型上限輸入為 6）。Doram 創角預設職業 ID 輸入 `0x107A`（4218）。

## 10. 其他硬編碼限制與數值

| 項目 | 值 | 依據 |
|---|---|---|
| 最低解析度 | 1024×768（字串 `OLD_HEIGHT` 附近的比較） | `CustomMinResolution.qjs` |
| 鏡頭距離 | `NEAR_DIST` 230.0、`FAR_DIST` 400.0、室內 `FAR_DIST` 300.0（float 常數連續存放）；有 `/zoom` 指令的 client 另有 480.0 | `IncrZoom.qjs` |
| 鏡頭角度 | 常數 -25.0、-65.0（VC6 為 20.0）；patch 改 29.5／42.0／65.0 | `IncrCamAngle.qjs` |
| 聊天輸入上限 | 70 字（主／聊天室／密語） | `Patches/Client.yml` |
| NPC 輸入上限 | 0x804（2052），patch 可到 4096 | `ResizeBox.qjs` |
| 重複發言上限 | 2 行 | `Patches/Client.yml` |
| 擺攤上限 | 10 億 zeny | `Patches/UI.yml`、`CustomVendingLimit.qjs` |
| 傷害數字位數 | 6 | `Patches/UI.yml` |
| 公會經驗上繳上限 | 50% | `Patches/Data.yml` |
| 帳號／角色名／密碼最短 | 4（或 6）字 | `Patches/Window.yml` |
| 截圖 JPEG 品質 | patch 預設輸入 50 | `CustomSSQuality.qjs` |
| 好友上限／隊伍顯示上限 | patch 預設輸入 40／12 | `CustomFriendWin.qjs` |
| 公會徽章檔案上限 | patch 預設輸入 0xC800（51200） | `CustomMaxEmbFileSize.qjs` |
| Rodex 稅 | patch 預設輸入 0x9C4（2500）／件；2015+、非 Zero | `CustomRodexTax.qjs` |
| 冒險者仲介所等級範圍 | patch 預設輸入 -5～+5 | `CustomAdvAgencyLimits.qjs` |
| 走路點擊延遲 | patch 預設輸入 600 ms | `WalkDelay.qjs` |
| 自動跟隨延遲 | patch 預設輸入 1000／停止 10000 | `CustomAutoFollow.qjs` |
| 同地圖傳送淡出 | patch 預設輸入 255 ms | `CustomFadeDelay.qjs` |
| 多 GRF 上限 | 10 個（INI key 0–9） | `MultiGRFs.qjs`、`Patches/Data.yml` |

（「patch 預設輸入」是 `Exe.GetUserInput` 的預設值，多半等於 client 原值，但腳本沒有逐一聲明。）

## 11. 防護與環境

| 機制 | 錨點／行為 | 依據 |
|---|---|---|
| HackShield | `aossdk.dll` import、`webclinic.ahnlab.com`、`CHackShieldMgr::Monitoring() failed`；2009～2011-02-28 的非 RE client 有額外流程 | `DisableProtect.qjs`（`NoHShield`） |
| nProtect GameGuard | `GameGuard Error: %lu`、`nProtect GameGuard`、`GGHash Init Error` | `DisableProtect.qjs`（`NoGGuard`） |
| Cheat Defender | `CDClient.dll`、`g_CCheatDefenderMgr`（`init` 呼叫、`enc_enabled`） | `DisableProtect.qjs`（`NoCDefender`） |
| 系統管理員權限 | 資源區 manifest `<requestedExecutionLevel level="requireAdministrator"`（2010 後） | `NoAdminNeeded.qjs` |
| 登錄檔 | 所有 `push 80000002h`（HKEY_LOCAL_MACHINE）；Zero 的鍵為 `Software\Gravity Soft\RenewSetup Zero` | `HKLMtoHKCU.qjs`、`Roc.mjs` |
| 除錯器偵測 | `IsDebuggerPresent` | `Patches/Env.yml` |
| 音效外掛 | `InitMSS` 內依 `SOUNDMODE` 決定是否載入 client plug-in | `LoadClientPlugins.qjs` |
| 網頁 | 內建 `ROWebBrowser`、商城用 IExplore | `UseDefaultBrowser`、`DefShopBrowser` |
| 封包監看工具 | client 原本會洩漏 PEEK／BPE 所需資訊（實作為 `.ejs` 看不到） | `HidePacketsFromPEEK` |

## 12. UI 與遊戲邏輯片段

- 視窗管理：`UIWindowMgr::MakeWindow(id)` 建立視窗，`g_windowMgr` 從字串 `NUMACCOUNT` 被 PUSH 處取得（`upstream/WARP/Scripts/Init/WinManager.mjs`）；登入視窗 ID 為 3（`LoginMode.qjs`）。`HideGameWindows` 依 Window ID 清單隱藏視窗（`Inputs/WindowIDs.yml`）。
- 主視窗由 `CreateWindowExA` 建立（`Init/WinMaker.mjs`），字型由 GDI32 `CreateFontA` 建立（`Init/FontUpdater.mjs`）。
- `CSession::GetJobID`、`CSession::IsThirdJob`：Base 經驗條座標常數 `push 4Eh; push -0C8h` 之前會呼叫（`upstream/WARP/Scripts/Init/Session.mjs`）；經驗條各職業的等級上限是硬編碼的（`CustomBarLimits` + `Inputs/ExpSpec.yml`）。
- 光環顯示門檻依職業 ID 與等級硬編碼（`Inputs/AuraSpec.yml` 範例：Job ID `[0,30]`、`[4001,4052]` 等共用 99–255 級門檻）。
- 地圖天氣：`CGameMode::Initialize` 依地圖名硬編碼呼叫 `CWeather::LaunchCloud/LaunchSnow/LaunchMaple/LaunchSakura/LaunchPokJuk/LaunchNight`，錨點 `xmas_fild01.rsw`、`gef_fild07.rsw`、`yuno.rsw`；`CGameMode::OnInit` 設定 `g_renderer` 的 clear color，`g_useEffect` 控制是否啟用（`upstream/WARP/Scripts/Extensions/GenMapEffectPlugin.qjs`）。
- 商城字串 `NC_CashShop`、輪盤圖 `유저인터페이스\basic_interface\roullette\RoulletteIcon.bmp`、`adventurerAgency`（`Roc.mjs`）。
- 登入背景的 Gravity 圖像如 `\T_중력성인.tga`（`NoGravityImages.qjs`）。
- 生命體 AI：2017-09-20 之後的 client 有生命體不會自動攻擊的問題（`FixHomunAI`）。
- 自動跟隨：Zero client（2018+）移除了自動跟隨（`RestoreAutoFollow.validate = IsZero && BuildDate > 20180000`）。
- 詩人／舞孃合奏地面效果在最新 client 被拿掉（`RestoreSongsEffect`）。

## 13. 版本差異速查（從 validate 條件整理）

| 日期／條件 | 變化 | 依據 |
|---|---|---|
| < 2008-11 | 只有 `clientinfo.xml` | `Roc.mjs` |
| 2008-06～2010-08-03 | 0x2B0 登入封包密碼加密 | `DisableEncr.qjs` |
| < 2010 | 主 GRF 名 `sdata.grf`；無 UAC 要求；無 CustomJobs/Homuns/LuaOverrides 支援 | `DataPack.mjs`、`NoAdminNeeded.qjs`、`CustomJobs.qjs` |
| 2010-08-03～2017-10-18（Zero）／2018-11-14（其他） | 登入視窗被隱藏（token 登入） | `Roc.mjs` |
| ≥ 2011-08-17 | 封包混淆 key | `Roc.mjs` |
| 2013～2020-03 | 頭飾 ViewID 上限 2000 | `IncrViewID.qjs` |
| 2014-07～2017-07 | import table 結構特殊，`CustomDLL` 不支援 | `CustomDLL.qjs` |
| 2017+ | 硬編碼 HTTP 服務 IP；`NoPassEncr` 適用 | `NoHardCodedIP.qjs`、`DisableEncr.qjs` |
| 2017-09-20+ | 生命體 AI 問題 | `Patches/UI.yml` |
| ≤ 2018-03-08 | Virtual 型 key 可查對照表 | `Packet.mjs` |
| > 2018-03-09 | login/char 封包也混淆 | `DisableEncr.qjs` |
| > 2018-10-19（或 Zero） | OTP 登入封包 | `NoLoginOTP.qjs` |
| ≥ 2018-11-13（Zero ≥ 2017-10-19） | 硬編碼 login 位址／埠 | `NoHardCodedAddr.qjs` |
| > 2020-03 | 頭飾 ViewID 上限 3000 | `IncrViewID.qjs` |
| ≥ 2020-06-30 | 改用 `kro-agency.ragnarok.co.kr` + `%s:%d` | `NoHardCodedAddr.qjs` |
| > 2020-08 | `PACKET_CZ_ENTER`／SendPacket 序列消失 | `Packet.mjs` |
| > 2021-10 | lub 路徑分隔改 `\` | `CustomPath.qjs` |
| 2022+ | VC14.29；CODE 區段前段 +0x3000 才是函式；msgstring 表 pattern 改變 | `Roc.mjs`、`ExtractMsgStrings.qjs` |
| 2024 | Init 模組更新支援，LUA 部分仍待驗證 | `CHANGELOG.md` 2024-08-07 |

## 14. 和本資料夾其他研究的接點

- 封包 key／登入封包 ID（0x64、0x2B0、0x825、0x277 …）可對照 `rathena`、`Hercules` 的 packet DB 與 `openkore` 的 `recvpackets`、server types。
- GRF 讀取、`data` 優先、lub 路徑可對照 `ragnarokresearchlab.github.io` 的 GRF 格式文件（`docs/5-research/55-upstream/559-ragnarokresearchlab/file-formats/GRF-RGZ.md`）與 `roBrowserLegacy` 的檔案載入實作。
- 職業 ID 範圍（0–44、4001+）與髮型、ViewID 上限，可對照 rathena 的 `db/job_db`／`itemdb` 設定與 client lua（`jobName`、`accName`）。
