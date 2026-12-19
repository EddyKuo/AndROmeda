# 與官方 client／官方協定相關的事實整理

本篇專門整理 OpenKore 原始碼中「跟官方 RO client 與官方伺服器協定」直接相關的事實，方便和 rathena / Hercules（伺服器端）、roBrowserLegacy（JS client）、WARP（client 修補）、ragnarokresearchlab（檔案格式）交叉比對。路徑相對於 `upstream/openkore/` repo 根目錄。

---

## 1. 支援的官方伺服器（`tables/servers.txt`）

### 1.1 可用（未標 dead）的區段

| 區段名稱 | serverType（→ 類別） | 帳號伺服器 | master_version / version | 編碼 | charBlockSize | 其他協定相關選項 |
|---|---|---|---|---|---|---|
| Asia (MSP) - aRO: Baphomet | `aRO` | 18.136.20.146:6900 | 15 / 15 | Western | 175 | pinCode、itemListType 1 |
| Brazil - bRO: Valhalla / Thor | `bRO` | 200.229.50.36 / .3 :6900 | 22 / 1 | Western | 147 | secureLogin 0、storageEncryptKey、ignoreAntiCheatWarning 0 |
| China - cRO: Prontera | `cRO` | acc.ro.zhaouc.com:6900 | 4 / 1 | GBK | 155 | **gameGuard 1** |
| European - euRO: Revo Classic | `euRO` | 185.47.158.72:6800 | 24 / 1 | Western | 155 | 注意：本 clone 的 `src/Network/Receive/`、`Send/` **沒有 `euRO.pm`**，`PacketParser::create` 會丟「Cannot load server message parser」（依程式碼推得） |
| Indonesia - idRO: Yggdrasil | `idRO_Renewal`（→ `idRO::Renewal`） | 202.93.26.198:6900 | 12 / 2 | Western | 155 | **secureLogin 1**、patchserver `wpatch.ragnarok.co.id` |
| International - iRO: Chaos/Thor/Freya | `iRO_Renewal`（→ `iRO::Renewal`） | 128.241.92.36:6800 | 1 / 18 | Western | 155 | addTableFolders `iRO/Renewal;iRO`、patchserver `ropatch1.gravityus.com` |
| Japan - jRO: Urdr | `jRO` | 18.182.57.240:6900 | 3 / 10 | Japanese | 155 | 登入需 `jRO_auth` 外掛（見 §3） |
| Korea - kRO: Zero | `Zero` | 112.175.128.137:6950，**OTP** 112.175.128.135:6900 | 0 / 19 | Korean | 155 | **gameGuard 1**、**sendCryptKeys 0x2FC330DD, 0x4D914DE2, 0x01C04E1F**、`kRO/Zero;kRO` |
| Korea - kRO: Sara/Rangidis/Thanatos | `kRO_RagexeRE_0`（→ `kRO::RagexeRE_0`） | 112.175.128.137:6900 | 0 / 19 | Korean | 112 | **gameGuard 1** |
| Korea - kRO: Sakray | `Sakray` | 112.175.128.138:6900 | 2 / 29 | Korean | 155 | gameGuard 0、`kRO/Sakray;kRO` |
| Landverse America - laRO: Muka | `laRO`（繼承 `kRO::RagexeRE_2021_11_03`） | 103.234.239.1:6900 | 1 / 55 | Western | 247 | `accountIdFromBuffer 1`、`fields_folder fields/laRO` |
| Latam - ROla: Freya/Nidhogg/Yggdrasil | `ROla` | lt-account-01.gnjoylatam.com:6900，OTP 同主機 :6951 | 1 / 22 | Western | 155 | **gameGuard 1**、`fields_folder fields/ROla` |
| Russia - rRO: Renewal | `rRO` | 109.105.140.145:6800 | 25 / 1 | Russian | 145 | — |
| Taiwan - twRO: Sarah, Alice, Bakili, Charles, Poli | `twRO` | twro-acc.gnjoy.com.tw:6900 | 5 / 1 | Big5 | 175 | pinCode、`field_morocc morocc-old` |
| Thailand - tRO: Chaos, Thor, Iris, Odin | `tRO` | thro-acc1.gnjoy.in.th:**50001** | 7 / 24 | Thai | 175 | pinCode |
| Localhost | `kRO_RagexeRE_2009_11_04a` | localhost:6900 | 1 / 20 | Western | — | `private 1`、`translated/kRO_english;kRO`（給自架私服） |

`storageEncryptKey`（8 個 32-bit 值）在 bRO、cRO、idRO、jRO、kRO Zero/Sara/Sakray、ROla、rRO、twRO 都有，數值幾乎相同（`0x050B6F79, 0x0202C179, 0x0E20120, 0x04FA43E3, 0x0179B6C8, 0x05973DF2, 0x07D8D6B, 0x08CB9ED9`，部分寫法補零）。

### 1.2 標記 dead 的區段
euRO（舊，2010-09-30 關閉）、iRO Re:Start（2019-07-11 併入 Renewal）、iRO Loki Classic（2019-07-11）、fRO（2019-08-12）、mRO（2019-07 併入 phRO）、GGamerzRO（2021-02-15）、pRO Valhalla / Yggdrasil（2021-10-07）、FreeRO（2022）、RMS 測試服 Renewal / Pre-Re（2022）、iRO Poring（Transcendence，2022-03-31）。（皆出自各區段 `dead_message`）

### 1.3 README 的官方服現況表（`README.md`「Status of botting on Official Servers」）

| 伺服器 | 保護 | 狀態 |
|---|---|---|
| aRO Baphomet | CheatDefender | Not working |
| bRO | EAC | Not working |
| cRO | nProtect | Not working |
| euRO Prime | Frost Security | Not working |
| iRO Chaos/Thor/Freya | EAC | Not working |
| idRO Classic | nProtect | Not Working |
| idRO Yggdrasil | EAC | Not Working |
| jRO | nProtect | Not working |
| kRO / kRO Zero | nProtect | Not working |
| laRO | Custom | Not working |
| ROla | nProtect | Not working |
| ruRO Prime | Frost Security | Not Working（supporter 欄位寫 ya4ept） |
| tRO Chaos/Thor、tRO Classic | nProtect | Not Working |
| tRO Baphomet（Landverse / Landverse Genesis） | Custom | Not Working |
| twRO | CheatDefender | Not Working |

也就是說，**程式碼保留了各官方服的協定實作，但 README 自述目前全部無法在官方服掛機**。

## 2. 各伺服器封包差異怎麼實作

詳見 [network-protocol.md §3](network-protocol.md#3-receive--send-類別階層servertype)。重點：

1. **類別選擇**：`serverType` 字串 → `Settings::parseServerType` → `Network::Receive::<國別>[::<子型>]` 與 `Network::Send::<同>`。
2. **兩條繼承線**：
   - 國別類別（aRO、bRO、cRO、idRO、iRO、jRO、rRO、tRO、twRO、ROla、Sakray、Zero）都繼承 `ServerType0`，只覆寫少量封包格式與 `packet_lut`。
   - `kRO` 依 **官方 client exe 建置日期**命名的類別鏈：`Sakexe_0`、`Sakexe_2004_07_05a` … `Sakexe_2009_04_08a` → `RagexeRE_0` → `RagexeRE_2008_08_27a` … `RagexeRE_2021_11_03`，另有 `Ragexe_2018_07_04a` … `Ragexe_2018_11_14c`（從 `RagexeRE_2018_06_21a` 分支）。laRO 掛在 `RagexeRE_2021_11_03` 之下。
3. **封包長度**：`tables/<國別>/recvpackets.txt`；**封包 ID 對換**：`shuffle.txt`；**同步挑戰**：`sync.txt`。
4. **登入封包**各服不同（`Send/*.pm`）：

| 伺服器 | master_login ID | 格式／特點 |
|---|---|---|
| 一般／舊 | `0064` | `V Z24 Z24 C`（laRO 也用 `0064` 明文） |
| aRO、tRO | `0A76`；game_login `0275` | `reconstruct_master_login` 用 Rijndael 32/32 加密密碼，塞假 IP `192.168.0.2`、假 MAC `111111111111`、`isGravityID` |
| bRO | `02B0` | — |
| cRO | `0AAC` | `V Z30 a32 C`（password_rijndael） |
| jRO | `027C` | `V Z24 a40 x12 c x a12`（username_salted、password_salted、mac）；沒有 salted 值時 `die "don't forget to add jRO_auth plugin to sys.txt"` |
| idRO Renewal | `01DD`/`01FA` | secure login（MD5+salt） |
| twRO | `0064` | `V Z24 a24 C`，Rijndael 24/24 |
| kRO Zero / Sakray | `0ACF` ＋ `0825 token_login` | `a4 Z25 a32 a5`，`game_code '0036'` |
| ROla | `0C26` ＋ `0825 token_login` | `a4 Z51 a32 a5`；token_login 帶連字號 MAC 與隨機 `192.168.x.x` |

   Rijndael 金鑰／chain 在各服使用同一組位元組序列（key 開頭 `06 A9 21 40 36 B8 A1 5B…`、chain 開頭 `3D AF BA 42 9D 9E B4 30…`），只差長度 16/24/32（`Send.pm::reconstruct_game_login` 的 MAC 加密、twRO、aRO、ROla）。

5. **Receive.pm 內的國別分支**：例如 `map_loaded` 依 serverType 決定要不要送 `sendReqRemainTime`（Zero、Sakray）、`sendGuildRequestInfo`（twRO、ROla 不送）、`sendRequestCashItemsList`（bRO、idRO_Renewal、twRO、ROla）。

## 3. Client 版本日期（從類別名與表頭可見）

- kRO client：`Sakexe_2004_07_05a` 到 `RagexeRE_2021_11_03`；`tables/kRO/` 下另有約 80 個 client 日期資料夾的 recvpackets（例：`RagexeRE_2020_09_02b`、`RagexeRE_2020_07_09a`、`Ragexe_2021_11_03`、`Ragexe_2018_11_14d`、`Sakexe_2007_10_02a`）。
- 舊數字 serverType 的檔頭：ServerType0「June 21 2007 … pRO」、ServerType1「oRO, February 2006」、ServerType13「rRO and vRO, 2006-12-18a protocol」、ServerType14/15「pRO Thor, Dec 2006」、ServerType16「euRO, Dec 20 2006」、ServerType17「tRO 2007-05-22bRagexe」、ServerType18「iRO June 21 2007」、ServerType19/20「pRO Valkyrie, Oct 2007」、ServerType21/22「tRO 2008-09-16Ragexe12_Th」、ServerType8「kRO before February 2007 / eAthena packet_ver 22」、ServerType8_5「kRO Client 2009-02-25b」。
- 各服 recvpackets / sync / shuffle 檔頭日期：

| 伺服器 | 檔頭 |
|---|---|
| kRO Zero | recvpackets `# Encryption: 0x2FC330DD, 0x4D914DE2, 0x01C04E1F` / `# kRO Zero Date: 2018-03-14n` / `# Thanks to @4144`；shuffle `2018-03-14n` |
| kRO Sakray | `# Encryption: 0x00000000…` / `# kRO Date: 2018-07-18` |
| aRO | `# 2023-01-17 12:36 PM` |
| bRO | recvpackets `# 2021-04-11`；sync `Aug 26, 2019` |
| cRO | recvpackets `Generated: 2020-02-27`；sync `# 2018-05-17ARAgExE_Cro` / `# By 4144` |
| idRO | recvpackets `# 2021-04-11`；sync `2017-11-23` |
| iRO | recvpackets `# 2021-04-11`；sync `2020-01-08 by alisonrag` |
| jRO | `# jRO # by sctnightcore` |
| rRO | `Packet Extract by alisonrag / Generated in Oct 23, 2018`（recvpackets、sync、shuffle） |
| tRO | `Generated: 2021-07-15` |
| twRO | recvpackets 無表頭（1,598 行）；sync `Generated: 2021-07-14` |
| ROla | recvpackets 無表頭（1,722 行）；sync `Packet Extractor by OvoKore / Generated in 16:52:03 - 20/05/2025` |

## 4. recvpackets.txt 怎麼來

- repo 內**沒有**從 client exe 抽封包長度的工具；表頭與註解顯示來自外部「Packet Extractor」（`MessageTokenizer.pm` 註解：長度 `-1` 是「packet extractor v3」慣例）。
- repo 內的 `tables/eA/packet_db2recvpackets`：把 eAthena/rAthena 的 `packet_db.txt` 依 `packet_ver` 切成 `tables/eA/recvpackets-v<N>.txt`（v5–v30）。
- 對照用：`tables/packetlist.txt` 把每個 ID 對到 Aegis 官方封包名（`CA_LOGIN`、`AC_ACCEPT_LOGIN`、`HC_NOTIFY_ZONESVR`、`ZC_ACCEPT_ENTER`、`CZ_ENTER`…）與 Hercules 處理函式。

## 5. 封包 obfuscation／反外掛相關（程式中實作或偵測到的）

| 機制 | 位置 | 說明 |
|---|---|---|
| Message ID 加密 | `src/Network/Send.pm::encryptMessageID` | `key = key*k3 + k2`；`ID ^= (key>>16)&0x7FFF`；`map_login` 時重設為 k1；三把 key 由 servers.txt `sendCryptKeys` 提供（目前只有 kRO Zero 設定）。伺服器以 `02AE` 啟用 |
| sync_ex | `tables/*/sync.txt` + `Receive.pm::sync_request_ex` | 伺服器送特定 ID，client 必須回對應 ID |
| shuffle | `tables/*/shuffle.txt` + `Send/ServerType0.pm::shuffle` | 每個 client build 重排送出封包 ID |
| Padded packets | `src/auto/XSTools/PaddedPackets/`、`src/Network/PaddedPackets.pm` | 16 種雜湊演算法、依 sync/mapSync/accountID 選擇；euRO/iRO/rRO 舊時代 |
| GameGuard / HackShield 查詢 | `0227`/`02A6`/`09CF` → `0228`/`09D0`/`02A7`；`0258`→`0259` | 交給 Poseidon 由真 client 回答 |
| Easy Anti-Cheat | `0A7B` → `EAC_key` | 偵測到直接 `quit()`，除非 `ignoreAntiCheatWarning` |
| Hack Shield alarm | `0449` | 被強制斷線訊息 |
| Captcha / macro detector | `07E8/07E9`、`0A53–0A55`、`0A58/0A59`、`0A6A/0A6B`；送出 `07E7`、`0A52`、`0A54`、`0A69` | Wx 有 `Interface/Wx/CaptchaDialog.pm` |
| ROla 封包 checksum | `plugins/LatamChecksum/LatamChecksum.pl` | 每包尾端加 1 byte CRC8（以封包計數器為種子） |
| Login token / OTP | `0AE3 received_login_token`、`0825 token_login`、`plugins/otp` | TOTP 6 位數 30 秒 |
| PIN code 鍵盤亂序 | `Send.pm::pinEncode` | 以 seed 計算 `seed = 0x881234 + seed*0x3498` 洗牌數字鍵盤 |
| 假 MAC / IP | `reconstruct_game_login`、aRO/ROla 登入 | `macAddress` 未設時隨機 `E0311Exxxxxx`；IP 用 `192.168.x.x` |
| Client bot detection patch | `src/Network/XKore.pm::hackClient` | XKore 1 時在 client 記憶體搜尋特定指令樣式，把 `jl` 改 `jmp` |

## 6. XKore：如何與官方 client 共存

- **XKore 1（注入）**：`NetRedirect.dll` 以 `CreateRemoteThread + LoadLibraryA` 注入（`src/auto/XSTools/win32/utils.cpp`），DLL 用 MinHook hook `ws2_32` 的 `send/recv/connect/select/WSA*`；把官方 client 的封包改經 `localhost:2350` 的 OpenKore（訊框 `'S'|'R'|'K'|'C' + uint16 len + data`）。OpenKore 可改寫（mangle）或丟棄伺服器封包再交給 client，也可插入自己的動作。預設找 `ragexe.exe`。
- **XKore 2**：OpenKore 自己連線，同時假扮 account(6900)/char/map 伺服器讓官方 client 連進來看畫面；過濾 `sync_request_ex`、`map_loaded`、`map_changed`、`02AE` 等。
- **XKore 3（Proxy）**：官方 client 連 `:6901`，OpenKore 改寫伺服器清單（`0069`/`0AC4`/`0AC9`/`0B07`/`0B60`/`0C32`…）與 map 資訊（`0071`/`0AC5`）讓 client 後續連線也經過 proxy；可用 config 帳密替換 client 的 `0C26`/`0825`。
- XKore 1/3 下 sync_ex、login token 交給官方 client 自己處理；GameGuard 只在 `gameGuard 2` 時由 OpenKore 處理。

細節見 [network-protocol.md §10](network-protocol.md#10-x-kore-模式與官方-client-共存)。

## 7. Map/field 資料怎麼從 client 轉出

- 工具：`fields/tools/gat_to_fld2.pl`（讀 client 的 `.gat`，加上 `.gnd`≥1.8 或 `.rsw` 的水位）→ `.fld2` → `fld2_to_fld2gz.pl` 壓縮。
- GAT 解析：14 bytes 檔頭（width/height 在 offset 6/10，uint32）、每格 20 bytes（4×float 高度＋1 byte 類型）；類型 0–6 映射到 OpenKore 位元旗標（WALK 1、SNIPE 2、WATER 4、CLIFF 8）。
- 水位：GND 1.8+ 從檔內水面區塊讀（多 zone 不支援）；舊 RSW 依版本讀 offset 166/167/171 的 float；RSW ≥ 0x0206 代表水在 GND。
- 取得 client 檔：`tools/patch.pl`（iRO patch server + 外部 `grf_extract` + `tools/rgz.pl`），抽 `.txt/.lua/.lub/.gat/.gnd/.rsw`。
- 詳見 [field-format.md](field-format.md)。

## 8. 其他 client 資料表來源

- `tables/<國別>/` 的 `items.txt`、`itemsdescriptions.txt`、`itemslotcounttable.txt`、`skillnametable.txt`、`resnametable.txt`、`msgstringtable.txt`、`statusnametable.txt`、`title_name.txt` 等名稱與 client data（GRF 內 txt / lub）同名，`patch.pl` 也是抽這些檔；`iteminfo.lub` 透過外部 `SeperateItemInfo.lua`（ROClientSide/Translation repo）轉出。
- `*_id_handle.txt`（`SKILL_id_handle`、`STATUS_id_handle`、`LOOK_id_handle`、`MAPPROPERTY_*`、`ITEMOPTION_id_handle`）對應 client 常數名稱與數值。
- 文字編碼依 servers.txt `serverEncoding`（Western、Korean、Big5、GBK、Japanese、Russian、Thai）在 `I18N::bytesToString/stringToBytes` 轉換。

## 9. 與其他 repo 交叉比對的建議切入點（推論）

- 封包格式：對 `src/Network/Receive/ServerType0.pm` / `kRO/*.pm` 的 unpack 字串 ↔ rathena `src/map/packets*.hpp`、Hercules `src/map/packets*.h`、`tables/packetlist.txt` 的 Aegis 名稱。
- 加密金鑰：`sendCryptKeys` / kRO 類別中註解掉的 `cryptKeys(...)` ↔ rathena `packet_keys` 設定、WARP 的「Packet Encryption Keys」相關 patch。
- 地圖：`gat_to_fld2.pl` 的 GAT/GND/RSW 讀法 ↔ ragnarokresearchlab 的檔案格式文件、roBrowserLegacy 的 loader。
