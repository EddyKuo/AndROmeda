# 網路協定實作

本篇是整份 review 的重點：OpenKore 怎麼把 RO 協定拆成「通用 handler ＋ 各伺服器封包表」、怎麼處理各版本差異、反外掛機制（加密、sync_ex、shuffle、padded packets、GameGuard/Poseidon、checksum），以及 X-Kore 三種與官方 client 共存的模式。

---

## 1. 基本封包格式與切割

- RO 封包前 2 bytes 是 little-endian 的 **packet switch / message ID**（文件中以 4 位大寫 hex 表示，例如 `0064`）。
- 長度分兩種：固定長度；或變長（`-1`，舊慣例 `0`），變長封包第 3–4 bytes 是總長度。
- **長度表不在程式碼裡**，而是 `%rpackets`（由 recvpackets.txt 載入）。`src/Network/MessageTokenizer.pm` 的 `readNext()`：
  - `size > 1`：固定長度切割。
  - `size == 0`（「old Kore convention」）或 `size == -1`（註解寫「packet extractor v3」）：讀 offset 2 的 `v` 當長度。
  - 查不到：整個 buffer 當作 `UNKNOWN_MESSAGE`。
  - 特例 `ACCOUNT_ID`：char server 連線後第一個 4 bytes 可能是裸 account ID；`0283` 會把 ID 包在封包裡；servers.txt 的 `accountIdFromBuffer` 會直接從 buffer 取 account ID（laRO 有設）。

## 2. 解析框架：`Network::PacketParser`

檔案：`src/Network/PacketParser.pm`（`Network::Receive` 與 `Network::Send` 共同的父類別）。

每個 parser 物件有兩張表：

```perl
# {packet_list}: 'switch' => ['handler 名稱', 'unpack 格式', [欄位名...]]
'0097' => ['private_message', 'v Z24 V Z*', [qw(len privMsgUser flag privMsg)]],
# {packet_lut}: 'handler 名稱' => 'switch'（組封包／送封包時用哪個 ID）
```

- `create($base, $net, $serverType)`：`Settings::parseServerType` 把字串拆成 `(mode, class, param)`，組出類別名稱：
  - 數字開頭（如 `0`、`8_5`、`22`）→ `ServerType<數字>`（舊式）。
  - 其他 → `^([a-zA-Z0-9]+)(?:_([a-zA-Z0-9_]+))?`，例如 `kRO_RagexeRE_2009_11_04a` → `Network::Receive::kRO::RagexeRE_2009_11_04a`；`iRO_Renewal` → `Network::Receive::iRO::Renewal`；`twRO` → `Network::Receive::twRO`。
  - 建立後若類別有 `shuffle` 方法就呼叫（Send 端，見 §6）。
- `parse($msg)`：用 `packet_list` 找 handler → `unpack("x2 $format")` 填欄位 → 若有 `parse_<handler>` 先做自訂解析 → 呼叫 hook `packet_pre/<handler>` → 呼叫 `$handleContainer-><handler>(\%args)` → hook `packet/<handler>`。hook 設 `$args{return}` 可略過 handler。
- `reconstruct($args)`：反向組封包；`switch` 可以給 handler 名稱，經 `packet_lut` 換成 ID；`reconstruct_<handler>` 可前處理；依 `%rpackets` 長度補齊或寫入變長長度。
- `process($tokenizer, ...)`：主迴圈用，逐一切出封包解析；支援 **mangle**（XKore 模式下改寫或丟棄要轉給 client 的封包）：hook `<prefix>/willMangle`、`<prefix>/mangle`，或在 hook 裡設 `$args->{mangle}`（0 不改、1 改寫後 reconstruct、2 丟棄）。
- `parse_pre` 依 `debugPacket_*` 設定輸出 dump（`DUMP_LINE.txt`、`DUMP_HEAD.txt` 等）。

## 3. Receive / Send 類別階層（serverType）

### 3.1 兩棵樹

```
Network::PacketParser
├── Network::Receive                     (src/Network/Receive.pm，13,251 行：幾乎所有 handler 實作)
│   ├── Network::Receive::ServerType0    (src/Network/Receive/ServerType0.pm：~674 筆預設封包表)
│   │   ├── ServerType1 … ServerType22, ServerType8_1 … 8_5   (舊式數字 serverType，多為 2006–2009 的 oRO/vRO/pRO/euRO/tRO/iRO)
│   │   ├── ServerType11 → ServerType16
│   │   ├── aRO, bRO, cRO, idRO(→ idRO::Renewal), iRO(→ iRO::Renewal / Sakray / Transcendence),
│   │   │   jRO, rRO, tRO, twRO, ROla, Sakray, Zero
│   └── Network::Receive::kRO            (空殼，直接繼承 Network::Receive)
│       └── kRO::Sakexe_0 (~662 筆) → Sakexe_2004_07_05a → … → Sakexe_2009_04_08a
│           → RagexeRE_0 → RagexeRE_2008_08_27a → … → RagexeRE_2018_06_21a
│               ├── Ragexe_2018_07_04a → … → Ragexe_2018_11_14c
│               └── RagexeRE_2018_11_21 → RagexeRE_2020_03_04a → RagexeRE_2020_04_01b
│                   → RagexeRE_2020_07_23 → RagexeRE_2021_11_03 → laRO
└── Network::Send                        (src/Network/Send.pm：send* 函式、加密、sendToServer)
    ├── Network::Send::ServerType0 (~307 筆) → 同上各國別／數字型
    └── Network::Send::kRO → kRO::Sakexe_0 (~284 筆) → … 同樣的日期鏈 → laRO
```

（以各檔 `use base` 實際確認；kRO 目錄下 Receive / Send 各 237 個 `.pm`：Sakexe 74、RagexeRE 148、Ragexe 15。）

### 3.2 子類別通常只做三件事

以 `src/Network/Receive/twRO.pm`、`src/Network/Send/twRO.pm` 為例：
1. **覆寫／新增 `packet_list`**：例如 twRO 對 `09FD/09FE/09FF`（actor_moved/connected/exists）、`0A37`（inventory_item_added）重新定義欄位格式。
2. **改 `packet_lut`**：指定此服用哪個 ID 送某功能。twRO 的 Send：`sync 0360`、`character_move 035F`、`actor_action 0437`、`skill_use 0438`、`map_login 0436`、`item_take 0362`、`item_drop 0363`、`storage_item_add 0364`、`char_create 0A39`…；Receive：`received_characters 099D`、`skills_list 0B32`、`inventory_expansion_info 0B18`。
3. **設定子結構 pack 字串**：如 `$self->{vender_items_list_item_pack}`、`buy_bulk_openShop_size`、`char_create_version = 0x0A39`。
4. 必要時覆寫 `parse_*` / `reconstruct_*` / `send*`：twRO 的 `master_login` 用 **Rijndael（24 bytes key/chain）加密密碼**，`sendMapLogin` 塞固定 `unknown => 21033001`。

kRO 日期類別大多只新增少量封包或直接空殼（例如 `RagexeRE_2021_11_03.pm` 只有 `SUPER::new`），差異以「每個 client 日期相對前一版的 diff」累積。

### 3.3 「同 handler、不同版本」的 pack 變體

`Network::Receive::ServerType0::new` 內有像 `items_nonstackable` / `items_stackable` 的 `type1..type7` 表，記錄不同年代道具結構長度與欄位（例如 type7：`len 34, 'a2 V C v V a16 l C'`），由 handler 依實際封包選用。`Network::PacketParser::refineUIItemIDFormat` 則依 `%rpackets{'0AA3'}` 長度判斷 item ID 是 `v` 或 `V`。

### 3.4 伺服器特化的 `if` 分支

`Network::Receive` 本身也有以 `$masterServer->{serverType}` 判斷的分支，例如：
- `parse_account_server_info`：`0276` 在 tRO 2020 / aRO 2022 的特殊格式。
- `map_loaded`：Zero、Sakray 送 `sendReqRemainTime`；twRO、ROla 不送 `sendGuildRequestInfo`；bRO、idRO_Renewal、twRO、ROla（或有 `08C9` 的 kRO）才送 `sendRequestCashItemsList`。

## 4. recvpackets.txt

- 載入：`src/functions.pl` 的 `loadDataFiles()` 以 `Settings::getRecvPacketsFilename()`（預設 `recvpackets.txt`）登記；servers.txt 可用 `recvpackets <檔名>` 覆寫；搜尋路徑會先加上該服的 `addTableFolders`（例如 `kRO/Zero;kRO`），所以實際讀到 `tables/kRO/Zero/recvpackets.txt`。
- 格式（`FileParsers::parseRecvpackets`）：`<ID> <length> [minLength] [repeat] [function]`，`#` 開頭為註解。`function` 欄可當除錯描述。
- 各服檔頭記錄來源／日期，例：
  - `tables/kRO/Zero/recvpackets.txt`：`# Encryption: 0x2FC330DD, 0x4D914DE2, 0x01C04E1F` / `# kRO Zero Date: 2018-03-14n` / `# Thanks to @4144`
  - `tables/kRO/Sakray/recvpackets.txt`：`# Encryption: 0x00000000, ...` / `# kRO Date: 2018-07-18`
  - `tables/bRO/recvpackets.txt`、`tables/idRO/recvpackets.txt`：`# 2021-04-11 ...`
  - `tables/laRO/recvpackets.txt` 是 4 欄格式（`0187 6 6 0`）
- **怎麼取得**：repo 內沒有從 client exe 抽取的工具。檔頭與 sync/shuffle 的註記顯示是外部工具產生（「Packet Extractor by OvoKore」「Packet Extract by alisonrag」「Generated: …」）。`MessageTokenizer` 註解提到 `-1` 是「packet extractor v3」的慣例。repo 內唯一的轉換腳本是 `tables/eA/packet_db2recvpackets`：讀 eAthena/rAthena 的 `packet_db.txt`，依 `packet_ver:` 分段輸出 `recvpackets-v<N>.txt`（`tables/eA/recvpackets-v5.txt` … `-v30.txt`），並補上 packet_db 缺的 `08B9 12`。
- `tables/kRO/<client 日期>/recvpackets.txt`：約 80 個以 client 版本命名的資料夾（`RagexeRE_2009_11_04a` … `RagexeRE_2020_09_02b`、`Ragexe_2021_11_03`、`Sakexe_2007_10_02a`…），供私服依 client 日期選用。

## 5. Message ID 加密（Packet Prefix Encryption）

`src/Network/Send.pm` 的 `encryptMessageID`，在 `sendToServer` 送出前套用：

- 金鑰來源：servers.txt 的 `sendCryptKeys 0x..., 0x..., 0x...`（`Network::Send::new` 讀進 `cryptKeys(k1,k2,k3)`）。目前只有 `[Korea - kRO: Zero]` 設 `sendCryptKeys 0x2FC330DD, 0x4D914DE2, 0x01C04E1F`。kRO 日期類別裡有大量 `#$self->cryptKeys(...)` 被註解掉的歷史值（例如 `src/Network/Send/kRO/RagexeRE_2017_11_01b.pm`）。
- 演算法：送出 `map_login` 時把 `crypt_key` 重設為 `k1`；之後每送一個封包 `key = (key * k3 + k2) & 0xFFFFFFFF`，`messageID ^= (key >> 16) & 0x7FFF`。不在 `IN_GAME` 就關閉。
- 舊路徑：沒有三把 key 時用 `$enc_val1/$enc_val2`，乘數固定 `0x000343FD`。
- XKore 模式要反向解：`src/Network/XKoreProxy.pm::decryptMessageID`、`src/Network/XKore.pm`（收到 `0071`/`0092` 換 map server 時重設 key；`kore_map_changed`）、`src/Poseidon/RagnarokServer.pm::DecryptMessageID`；XKore 2 的 `src/Network/XKore2/MapServer.pm` 會把 key 透過 `cryptKeys` 告知連進來的 client。
- 伺服器端用 `02AE`（`initialize_message_id_encryption`）通知；XKore 1/Proxy 會把 `02AE` 從轉給 client 的資料中移除（`XKore.pm::clientSend`、`XKoreProxy.pm::modifyPacketIn`）。

## 6. sync_ex 與 shuffle（封包 ID 對照表）

- **sync.txt**（`tables/<server>/sync.txt`）：每行 `<伺服器送的 ID> <client 應回覆的 ID>`，例 `085A 0884`。`Network::Receive::ServerType0::new` 載入後把每個來源 ID 註冊成 handler `sync_request_ex`；`Network::Receive::sync_request_ex` 查表後 `sendReplySyncRequestEx($SyncID)`。**XKore 1 / 3 不處理**（交給官方 client 自己回）。檔案存在於 bRO、cRO、idRO、iRO、kRO/Zero、kRO/Sakray、ROla、rRO、tRO、twRO。
- **shuffle.txt**：每行 `<原 ID> <新 ID>`，例 `tables/kRO/Zero/shuffle.txt`：`0089 0918`、`0113 094A`、`0437 094E`。`Network::Send::ServerType0::shuffle` 在 parser 建立時把 `packet_list` 與 `packet_lut` 依表重新對應（只改目前這服實際使用的 handler，並正確處理互換）。存在於 kRO/Zero、kRO/Sakray、rRO。
- 兩者都是 per-client-build 的對照，表頭註記產生日期與來源（見 §4）。

## 7. Padded packets

- 說明文件：`src/auto/XSTools/PaddedPackets/README.TXT`。原文重點：某些伺服器（文中舉 euRO、iRO、rRO）的 client 會在部分送出封包（通常是 sit、stand、attack、use skill）塞入看似垃圾的資料，其實是 packet switch 的雜湊；有 **16 種雜湊演算法**，選哪種取決於最後收到的 map sync、sync 與 account ID，因此同一封包長度會變。只影響 client→server。
- 實作：C++ `src/auto/XSTools/PaddedPackets/{engine.cpp,block.cpp,Algorithms/*}`（cast、feal8、mcg_cipher、misty1、rmd128、safer、seal、snefru、tiger、turtle…），Perl 包裝 `src/Network/PaddedPackets.pm`：`generateSitStand`、`generateAtk`、`generateSkillUse`，每次先 `setHashData()` 設入 accountID、`$syncMapSync`、`$syncSync`。
- 開關：servers.txt 的 `paddedPackets`、`paddedPackets_attackID`（預設 `0x89`）、`paddedPackets_skillUseID`（預設 `0x113`），hook `Network::serverConnect/master` 與 `map_loaded` 時 reset。
- 使用者：舊 serverType，例如 `src/Network/Send/ServerType11.pm`、`ServerType20.pm`（檔頭註記 pRO Valkyrie 2007 的 `paddedPackets_attackID 0x0190` 等）。目前 servers.txt 沒有任何可用伺服器開啟 `paddedPackets`。
- XKore 1 時從 client 送出的 sync 封包擷取 `$syncSync`（`src/Network/ClientReceive.pm`，該段落目前被 `=pod` 包起來）。

## 8. 登入流程（`src/Network/DirectConnection.pm::checkConnection`）

1. `NOT_CONNECTED`：依 serverType 建立 `$packetParser` / `$messageSender`；連 `OTP_ip:OTP_port`（若有）否則 `ip:port`。
2. `gameGuard == 2`：先送 `0258` 要求登入許可，進入狀態 1.2 等 Poseidon 回應（逾時 `timeout{poseidon_wait_reply}`，預設 15 秒）。
3. `secureLogin >= 1`：送 `client_hash`（`secureLogin_requestCode` 或 `secureLogin_type`）＋ `secure_login_key_request`，收到 salt 後 `sendMasterSecureLogin`（MD5(password+salt) 或反向，依 type 奇偶；`01DD`/`01FA`）。
4. 一般：`sendMasterLogin(username, password, master_version, version)`；可先 `sendPreLoginCode`。
5. Token / OTP（新官方服）：伺服器回 `0AE3 received_login_token`（`v l Z20 Z*`：len、login_type、flag、token）。`login_type == 0` → `sendTokenToServer`（斷線重連後送 `0825 token_login`）；`400`/`1000` → 需要 `otpSeed`，呼叫 hook `request_otp_login`（`plugins/otp/otp.pl` 以 TOTP 6 位數、30 秒產生）→ `sendOtpToServer`；`300/500/600/900` 各為格式錯、OTP 錯、密碼錯、未設定 OTP。
6. 選 char server → `sendGameLogin`（`reconstruct_game_login` 會用 Rijndael 16 bytes 加密 MAC，`macAddress` 未設時隨機 `E0311Exxxxxx`）→ PIN code（`Send::pinEncode` 以 seed 洗牌鍵盤）→ 選角 → map server `map_login`。
7. 倉庫／角色密碼需要 servers.txt 的 `storageEncryptKey`（`src/Network/Receive.pm` 約 11753 行）。

各服的 `master_login` 封包差異（摘錄）：
| 伺服器 | 檔案 | ID 與格式 | 密碼處理 |
|---|---|---|---|
| 一般 | `Send/ServerType0.pm` | `0064`（舊）；`0ACF 'a4 Z25 a32 a5'`（game_code、username、password_rijndael、flag） | — |
| kRO Zero | `Send/Zero.pm` | `master_login 0ACF`，`game_code => '0036'`（註解「kRO Ragnarok game code」）；`token_login 0825` | `encrypt_password`（Rijndael） |
| twRO | `Send/twRO.pm` | `0064 'V Z24 a24 C'` | Rijndael 24/24 |
| ROla | `Send/ROla.pm` | `0C26 'a4 Z51 a32 a5'`；`token_login 0825 'v V C Z51 a17 a15 a*'`（含連字號 MAC、偽造 192.168.x.x IP） | Rijndael 32/32 |

## 9. GameGuard 與 Poseidon

### 9.1 伺服器側封包（`src/Network/Receive/ServerType0.pm` / `Receive.pm`）
- `0227`、`02A6`、`09CF` → `gameguard_request`：把整包原始資料丟給 `Poseidon::Client::getInstance()->query(...)`。條件：`gameGuard` 非 0；XKore 1 時只有 `gameGuard eq '2'` 才處理。
- `0259` → `gameguard_grant`：`server==0` 拒絕（GG 回覆錯誤或逾時）、`1` 允許登入 account server、其他允許 char/map。
- `0449` → `hack_shield_alarm`（被 Hack Shield 斷線）。
- `0A7B` → `EAC_key`：若 servers.txt 沒設 `ignoreAntiCheatWarning`，記錄「Easy Anti-Cheat Detected」並 `quit()`。
- 驗證碼類：`07E8/07E9`（captcha）、`0A53/0A55`、`0A58/0A59`（`macro_detector`）、`0A6A/0A6B`（captcha_preview）。

### 9.2 Poseidon 原理（`src/Poseidon/TECHNICAL.TXT`）
1. Poseidon 架一個假 RO 伺服器（PoseidonRO，預設 `127.0.0.1:6900`，`control/poseidon.txt`）。
2. 另開 Query Server（預設 `24390`）給 OpenKore 連。
3. 使用者用**真正的官方 client**（帶著 GameGuard / HackShield 等）連到 PoseidonRO。
4. 真伺服器送 GG 查詢給 OpenKore → OpenKore 轉給 Poseidon → Poseidon 轉給官方 client → client 回覆 → 回 Poseidon → 回 OpenKore → 送真伺服器。
- 訊息格式沿用 Bus 系統：請求 `"Poseidon Query"`（key `packet`），回覆 `"Poseidon Reply"`。
- `src/Poseidon/RagnarokServer.pm` 要模擬足夠的登入流程讓 client 進到能回答 GG 的狀態：
  - `01DB`/`0204` secure login：回固定 `01DC`；依 client 送的 18 bytes 判斷 `secureLogin_type` 1–5（寫死的 byte 序列）。
  - `0ACF`/`0C26` token 請求：回假 `0AE3`，token 字串 `"OpenkoreClientToken"`。
  - 多種 `master_login`（`0064`、`01DD`、`01FA`、`0277`、`027C`、`02B0`、`0825`、`0987`、`0A76`、`0AAC`、`0B04`）：回假的 `0069` 伺服器清單（伺服器名「Poseidon server」）。
  - client 送 `0228` / `09D0`（GG 回覆）或 `02A7`（hShield 回覆）時存成 `response`。
  - client 送 `0258`：直接回 `0259 01`（第一次）／`0259 02`，省略真實 challenge。
  - 註解明說「switch packets 是 pRO 專用、假設 secureLogin 1」，其他國別可能要另調。
- `src/Poseidon/servertypes.txt`：各服的封包 ID 對照（`[Default]`、`[cRO_2021-06-25]`…：`received_characters 099D`、`map_login 0436`、`map_loaded 02EB`、`actor_exists 09FF`…），`control/poseidon.txt` 的 `server_type` 選用。
- `src/Poseidon/EmbedServer.pm`：「XKore Integrated version」。
- OpenKore 端設定：`control/config.txt` 的 `poseidonServer 127.0.0.1`、`poseidonPort 24390`、`poseidonTimeout 5`。

## 10. X-Kore 模式（與官方 client 共存）

`src/functions.pl::initNetworking` 依 `$config{XKore}`：

| 值 | 類別 | 行為 |
|---|---|---|
| `0`/空 | `Network::DirectConnection` | 獨立 client，不需要官方 client |
| `1` | `Network::XKore` | 注入 `NetRedirect.dll` 到執行中的官方 client |
| `2` | `Network::DirectConnection` + `Network::XKore2::start()` | OpenKore 自己連伺服器，同時假扮 account/char/map server 讓官方 client 連進來「觀看」 |
| `3` | `Network::XKoreProxy` | 真 proxy：官方 client 連 OpenKore，OpenKore 轉送給伺服器 |

（`control/config.txt` 註解寫「1 = hook into RO client, 2 = Act as stand-alone proxy, proxy = act as true proxy」，但程式判斷的是字串 `"3"`。）

### 10.1 XKore 1：DLL 注入（`src/Network/XKore.pm`、`src/auto/XSTools/win32/`）
- OpenKore 在 `XKore_listenIp:XKore_port`（預設 `localhost:2350`，`common.h` 的 `XKORE_SERVER_PORT 2350`）開 TCP server。
- `checkConnection`：Windows 下 `Utils::Win32::listProcesses()` 找 `XKore_exeName`（預設 `ragexe.exe`），只有一個且 `XKore_autoAttachIfOneExe` 就自動選。
- `inject($pid)`：找 `src/auto/XSTools/NetRedirect.dll`、`src/auto/XSTools/win32/` 或根目錄，呼叫 `Utils::Win32::InjectDLL`。C 實作在 `src/auto/XSTools/win32/utils.cpp`：`VirtualAllocEx` 寫入 DLL 路徑後 `CreateRemoteThread(..., LoadLibraryA, ...)`。DLL 另有 `injectSelf(hwnd)`：用 `SetWindowsHookEx`（NT 用 `WH_CALLWNDPROC`）的舊注入法（註解「DLL injection support for Win9x」）。
- `NetRedirect.dll`（`src/auto/XSTools/win32/netredirect.cpp`）：用 **MinHook**（`src/auto/XSTools/thirdlib/minhook`）hook `ws2_32.dll` 的 `send`、`recv`、`sendto`、`recvfrom`、`WSASend`、`WSARecv`、`WSASendTo`、`WSARecvFrom`、`connect`、`select`、`WSAAsyncSelect`（`GetProcAddress` hook 已註解掉）。
  - `MyConnect`：除了 2350、80、443、8888、0、2052、3000 以外的連線，視為 RO 伺服器 socket（`roServer`）。
  - `MySend`：Kore 在線時，不把資料送伺服器，而是包成 `'S' + len(2) + data` 交給背景 thread 送到 OpenKore；Kore 不在時直接送。
  - `MyRecv`：回傳 OpenKore 塞進來的資料（OpenKore 送 `'R'` 類型 = 「假裝伺服器送來的」）。
  - 另有 `'K'` keep-alive，與 `'C'` 連線資訊（`appendConnectionContext`，OpenKore 端解析 IP/port 判斷是否換回 master server）。
- OpenKore 端（`XKore::recv`）解析 `R`（伺服器→client 的資料，給 OpenKore 解析）、`S`（client→伺服器）、`C`、`K`；`serverSend` 送 `"S"`、`clientSend` 送 `"R"`、`injectSync` 送 `"K"`。
- `XKore_bypassBotDetection`：`hackClient($pid)` 以 `ReadProcessMemory`/`WriteProcessMemory` 掃整個 process，找特定 x86 位元組樣式（`66 A3 .... A0 .... 3C 0A 66 89 0D ....` 後接 `7C 6D`），把 `jl` 改成 `jmp`（`EB 6D`），註解為「Patching client to remove bot detection」。
- 同時有 `$clientPacketHandler`（`src/Network/ClientReceive.pm`）解析 client 送出的封包，維持狀態同步（例如 client 手動關店）。

### 10.2 XKore 2（`src/Network/XKore2.pm`、`src/Network/XKore2/{AccountServer,CharServer,MapServer}.pm`）
- 以 `Base::Ragnarok::*` 假伺服器在 `XKore_publicIp:XKore_listenPort`（預設 `127.0.0.1:6900`）提供 account server，char/map 用 `XKore_listenPort_char`/`_map`（未設時傳 `undef`，推論由系統指派埠號（推論））。
- 掛 hook：`sync_request_ex`、`map_loaded`、`map_changed`、`initialize_message_id_encryption` 一律 `mangle = 2`（不轉給 client）；map 切換時自行重組 `map_change` 給 client；`Network::clientSend` 把伺服器封包廣播給所有連進來的 client；`Network::clientRecv` 收 client 的動作。
- `XKoreProxy.pm` 檔頭註解：「XKore2 可以 headless（自己處理所有伺服器訊息），XKoreProxy 讓 RO client 處理許多訊息」。

### 10.3 XKore 3 / Proxy（`src/Network/XKoreProxy.pm`）
- 在 `XKore_listenIp:XKore_listenPort`（預設 `0.0.0.0:6901`）等 client；內部用一個 `Network::DirectConnection` 連真伺服器。
- `modifyPacketIn`：攔截伺服器清單封包（`0069`、`0276`、`0A4D`、`0AC4`、`0AC9`、`0B07`、`0B60`、`0C32`），把選定 char server 的 IP/port 改成 proxy 自己，再 `reconstruct` 給 client；`0071`/`0AC5`（map server 資訊）同理改寫。過濾重複的 `0259`；移除 `02AE`。
- `serverSend`：client 送 `0C26` / `0825` 時，若 config 有帳密，會改用 config 的帳密重組。
- 收到 `0AE3` token 時 XKore 1/3（`version == 1`）不自動處理，交給 client。

## 11. 其他網路相關

- `src/Network/ClientReceive.pm`：解析「官方 client 送出」的封包（hook prefix `Network::ClientReceive`，debug 標題「<< Sent by RO client」）。
- `src/Network/Send.pm::injectMessage` / `injectAdminMessage`：XKore 模式往 client 注入假的隊伍聊天（`0109`）或系統訊息（`009A`）。
- `src/Bus/*`：多實例通訊；`sys.txt` 的 `bus`、`bus_server_host/port`。
- `tables/packetdescriptions.txt`：`[Recv]`/`[Send]` 區段的封包中文化前描述，用於 debug dump。
