# 網路協定：PACKETVER、封包定義、加密

> 本篇是 rAthena 與 client 相容性的核心。所有結論都以原始碼為準，附檔案路徑可回查。

## 1. PACKETVER：編譯期決定 client 版本

### 1.1 定義位置

`upstream/rathena/src/config/packets.hpp`：

```cpp
#ifndef PACKETVER
	#define PACKETVER 20211103
#endif
```

設定方式（同檔註解）：Windows 在 `src/custom/defines_pre.hpp` 加 `#define PACKETVER YYYYMMDD`；Linux 同上或 `./configure --enable-packetver=YYYYMMDD`；CMake 用 `-DPACKETVER=YYYYMMDD`（`upstream/rathena/CMakeLists.txt`）。`src/common/mmo.hpp` 若沒定義會 `#error Please define PACKETVER in src/config/packets.hpp`。

**重點：rAthena 沒有執行期的多版本支援**。整支伺服器在編譯時就綁定一個 client 日期；`clif.cpp` 中 `clif_parse_WantToConnection_sub` 的註解仍提到「try to identify which is the packet version used」與錯誤碼「1 - Unknown packet_ver」，但 map-server 的 `packet_db` 是單一靜態表（見 §3），沒有 per-session 的 packet_ver 欄位。

### 1.2 Main / RE / Zero 三條 client 線

`packets.hpp` 依日期自動判定是否為 RE（RagexeRE）client：

```cpp
#ifndef PACKETVER_RE
	/// From November 2015 only RagexeRE are supported.
	/// After July 2018 only Ragexe are supported.
	#if ( PACKETVER > 20151104 && PACKETVER < 20180704 ) || ( PACKETVER >= 20200902 && PACKETVER <= 20211118 )
		#define PACKETVER_RE
	#endif
#endif
```

之後：

- 非 RE：定義 `PACKETVER_MAIN_NUM = PACKETVER`，`PACKETVER_RE_NUM` 未定義。
- RE：定義 `PACKETVER_RE = PACKETVER_RE_NUM = PACKETVER`，`PACKETVER_MAIN_NUM` 未定義。

因此程式中大量使用以下寫法，同一功能對 Main/RE/Zero 三條線各給一個起始日期（未定義的巨集在 `#if` 中視為 0）：

```cpp
#if PACKETVER_MAIN_NUM >= 20181121 || PACKETVER_RE_NUM >= 20180704 || PACKETVER_ZERO_NUM >= 20181114
```

**預設值 20211103 落在 2020-09-02～2021-11-18 區間，所以預設是 RagexeRE 2021-11-03。**

Zero client：程式碼引用 `PACKETVER_ZERO`（`defined(PACKETVER_ZERO)`）與 `PACKETVER_ZERO_NUM`，但 `src/config/packets.hpp`、`configure.ac`、`CMakeLists.txt` 都沒有定義或提供開關，需要使用者自行在 `src/custom/defines_pre.hpp` 定義（這是依「找不到定義處」推得的結論）。

### 1.3 支援的日期範圍（依程式碼中出現的條件判斷）

- 最舊：條件中出現 `PACKETVER < 4`、`>= 5`、`> 6`、`< 7` 這類極早期的小數字版本（例：`src/map/packets_struct.hpp` 的 `idle_unitType`、`src/map/clif.cpp` 多處），以及從 `20040419`、`20040705` 開始的日期。`clif_packetdb.hpp` 第一個日期區塊是 `#if PACKETVER >= 20040705`。
- 最新：`PACKETVER_MAIN_NUM >= 20250402`（`src/map/packets.hpp` 第 2113 行、`clif.cpp` 第 23394 行）、`>= 20250122`（`clif_packetdb.hpp` 最後一個區塊：`CZ_MOVE_ITEM_TO_PERSONAL`）、`>= 20240502`（`CZ_GM_CHECKER`）。
- CI 實際測試建置的版本（`.github/workflows/build_servers_packetversions.yml`）：`20211103`、`20200902`、`20200401`、`20180620`、`20151104`，各在 Pre-Re 與 Re 模式各編一次。
- 已知小筆誤：`clif_packetdb.hpp` 第 1303 行 `#if PACKETVER >= 2009122`（少一位數）。

### 1.4 PACKETVER 影響的其他常數（`upstream/rathena/src/common/mmo.hpp`、`src/config/packets.hpp`）

| 常數 | 規則 |
|---|---|
| `MAX_HOTKEYS` | <20090603：27；<20090617：36；之後 38 |
| `MAX_CHARS`（每帳號角色欄） | ≥20180124：15；≥20100413：12；否則 9（註解：只改這個不夠，client 也要 hex 修改） |
| `INVENTORY_EXPANSION_SIZE` | Main/RE ≥20181031 或 Zero ≥20181114：100（總背包 200），否則 0 |
| `MAIL_BODY_LENGTH`、`MAIL_MAX_ITEM` | <20150513：200 / 1；之後 500 / 多件 |
| `NEW_CARTS`、`MAX_CARTS` | ≥20120201 啟用新手推車；≥20191106：13 種、≥20150826：12 種、否則 9 |
| `PACKET_OBFUSCATION` | <20110817 會被 undef |
| `PACKETVER_SUPPORTS_PINCODE` | ≥20110309 |
| `PACKETVER_CHAR_DELETEDATE` | (20130000, 20141022] 或 ≥20150513：刪角時間送「剩餘秒數」 |
| `PACKETVER_SUPPORTS_SALES` | ≥20131223 |
| `OFFICIAL_GUILD_STORAGE` | ≥20131223 |
| `WEB_SERVER_ENABLE` | `#define WEB_SERVER_ENABLE PACKETVER > 20200300`；`src/web/web.cpp` 用 `#ifndef WEB_SERVER_ENABLE` 決定是否以「PACKETVER too old」停止。註：`#ifdef/#ifndef` 只檢查巨集是否被定義，而這行是無條件定義，所以依字面看該檢查不會觸發 |

## 2. 封包結構定義方式

rAthena 現在混用三種寫法：

### 2.1 packed struct ＋ `DEFINE_PACKET_HEADER`（新式，主流）

- login/char ↔ client：`upstream/rathena/src/common/packets.hpp`（66 個 `struct PACKET_*`）
- map ↔ client：`upstream/rathena/src/map/packets.hpp`（281 個）

```cpp
#define DEFINE_PACKET_HEADER( name, id ) const int16 HEADER_##name = id

#pragma pack( push, 1 )
struct PACKET_CA_LOGIN{
	int16 packetType;
	uint32 version;
	char username[NAME_LENGTH];
	char password[NAME_LENGTH];
	uint8 clienttype;
} __attribute__((packed));
DEFINE_PACKET_HEADER( CA_LOGIN, 0x64 );
```

同一個邏輯封包依 PACKETVER 給不同 struct 與 ID，例如 `PACKET_ZC_ACCEPT_ENTER`（`src/map/packets.hpp` 第 553–583 行）：

| 條件 | ID | 差異 |
|---|---|---|
| `PACKETVER < 20080102` | `0x73` | startTime、posDir[3]、xSize、ySize |
| `< 20141022` 或 `>= 20160330` | `0x2eb` | ＋`font` |
| 其他（20141022～20160329） | `0xa18` | ＋`font`、`sex` |

共用的 `CHARACTER_INFO`（`src/common/packets.hpp`）也隨版本變動：`exp`/`jobexp` 在 ≥20170830 變 int64；HP/SP 在 RE ≥20211103 或 Main ≥20220330 變 int64，≥20081217 為 int32/int16，更早全 int16；≥20141022 多 `body` 欄位等。

### 2.2 `enum packet_headers`（舊式，源自 Hercules）

`upstream/rathena/src/map/packets_struct.hpp` 檔頭同時標 rAthena 與 Hercules 版權。以 enum 依版本給 ID，例如：

```cpp
#if PACKETVER < 4
	idle_unitType = 0x78,
#elif PACKETVER < 7
	idle_unitType = 0x1d8,
...
#elif PACKETVER < 20150513
	idle_unitType = 0x9dd,
#else
	idle_unitType = 0x9ff,
#endif
```

### 2.3 註解文件格式

`upstream/rathena/doc/packet_struct_notation.md` 規定封包註解寫法（little-endian；`.B` 1 byte、`.W` 2、`.L` 4、`.F` float、`.Q` 8；`nB`、`?B`、`nS`、`{}*` 重複區塊、`[]` 可選；最後括號寫 AEGIS 名稱或 `PACKETVER >= ...`）。`src/map/clif.cpp` 中有 699 段這種 `/// 0xxx ...` 註解，例如：

```
/// 00b5 <npc id>.L (ZC_WAIT_DIALOG)
/// Client behavior (dialog window):
/// - disable mouse targeting
/// - open the dialog window
/// - add 'next' button
```

注意：`upstream/rathena/doc/packet_client.txt` 只有 11 行標頭（說明「List of all packets used by login-serv (A), char-serv (H), and map-serv (Z) to communicate to the client」，最後更新 20140718），**沒有實際內容**。

## 3. 收包流程

### 3.1 login / char：`PacketDatabase<T>`

`upstream/rathena/src/common/packets.hpp` 末尾的樣板類別，以 `std::unordered_map<int16, s_packet_info>` 存 `{fixed, size, func}`：

- 固定長度：剩餘 bytes ≥ size 才處理，之後 `RFIFOSKIP(size)`。
- 變動長度：讀 `packetLength` 欄位，需 > 最小 size。
- 未知 ID → `Received unknown packet` 並斷線。

login 註冊（`src/login/loginclif.cpp` 的 `LoginPacketDatabase`）：

| Header | ID | 處理 |
|---|---|---|
| `CA_LOGIN` | 0x64 | 明文密碼 |
| `CA_LOGIN_PCBANG` | 0x277 | 明文＋ip＋mac |
| `CA_LOGIN_CHANNEL` | 0x2b0 | 明文 |
| `CA_LOGIN2` | 0x1dd | MD5 密碼（`passwordMD5[16]`） |
| `CA_LOGIN3` | 0x1fa | MD5＋`clientinfo` |
| `CA_LOGIN4` | 0x27c | MD5＋mac |
| `CA_SSO_LOGIN_REQ` | 0x825 | 變動長度，token 直接當密碼用（註解：「For the time being, just use token as password」） |
| `CA_REQ_HASH` | 0x1db | 要求 MD5 salt，回 `AC_ACK_HASH` 0x1dc |
| `CA_EXE_HASHCHECK` | 0x204 | client 送執行檔 MD5（見 client-facing-notes.md） |
| `CA_CONNECT_INFO_CHANGED` | 0x200 | keepalive |
| `CT_AUTH` | 0xacf | OTP 登入（66 bytes `unknown`），回 `TC_RESULT` 0xae3 |

MD5 模式（`logclif_parse_reqauth_md5`）在 `use_MD5_passwords: yes` 時會直接拒絕（回 3「Rejected from Server」），因為伺服器存的是雜湊、無法再做 challenge 比對。

char 註冊（`src/char/char_clif.cpp` 的 `CharPacketDatabase`）：`CH_SELECT_CHAR` 0x66、`CH_MAKE_CHAR`（0x67 / 0x970 / 0xa39 依版本）、`CH_DELETE_CHAR`（0x68 / 0x1fb）、`CH_DELETE_CHAR3_*`（0x827/0x829/0x82b）、`PING` 0x187、改名 0x28d/0x28f/0x8fc、換欄位 0x8d4、`CH_CHARLIST_REQ` 0x9a1、`CH_SELECT_ACCESSIBLE_MAPNAME` 0x841、PIN code 0x8b8/0x8c5/0x8be/0x8ba。另外 `0x65`（進入 char server）與 `0x2af8`（map-server 登入）以 switch 特別處理。

### 3.2 map：靜態 `packet_db[]` ＋ 欄位偏移

`upstream/rathena/src/map/clif.hpp`：

```cpp
enum e_PacketDBVersion {
	MIN_PACKET_DB  = 0x064,
	MAX_PACKET_DB  = 0xCFF,
	MAX_PACKET_POS = 20,
};
struct s_packet_db {
	int16 len;
	void (*func)(int32, map_session_data *);
	int16 pos[MAX_PACKET_POS];
};
```

`clif.cpp` 的 `packetdb_readdb()` 在啟動時 `#include "clif_packetdb.hpp"` 再 `#include "clif_shuffle.hpp"`，兩檔都是一連串巨集呼叫：

```cpp
#define packet(cmd,length) packetdb_addpacket(cmd,length,nullptr,0)
#define parseable_packet(cmd,length,func,...) packetdb_addpacket(cmd,length,func,__VA_ARGS__,0)

parseable_packet(0x0072,19,clif_parse_WantToConnection,2,6,10,14,18);
parseable_packet( HEADER_CZ_CONTACTNPC, sizeof( PACKET_CZ_CONTACTNPC ), clif_parse_NpcClicked, 0 );
```

- `length` 為 `-1` 表示變動長度（讀 offset 2 的 WORD）。
- 後面的數字是各欄位的 byte offset，處理函式用 `RFIFOL(fd, packet_db[cmd].pos[n])` 取值。這使得同一個處理函式能吃不同版本、不同欄位排列的封包。
- 新寫法直接用 `sizeof(PACKET_...)` 與 offset `0`，函式內再把 buffer cast 成 struct。
- `clif_packetdb.hpp`：2048 行、774 個 `parseable_packet`，依 PACKETVER 區塊累加；後定義者覆蓋先定義者。

`clif_parse()`（`clif.cpp` 約 25700 行起）的規則：

- ID 超出 `MIN_PACKET_DB`～`MAX_PACKET_DB` 或 `len == 0` → 「Received unsupported packet」並斷線。
- 變動長度封包的長度須在 4～32768。
- 尚未建立 session（`sd == nullptr`）時只接受 `clif_parse_WantToConnection`；已連線但尚未進入地圖（`sd->prev == nullptr`）時只接受 `clif_parse_LoadEndAck`。
- `DUMP_UNKNOWN_PACKET`、`DUMP_INVALID_PACKET`（`src/config/packets.hpp`，預設關）可 dump 封包內容。

### 3.3 送包

新式寫法：在 `packet_buffer` 上 cast 成 struct，填欄位後 `clif_send(p, len, &sd, target)`。例：`clif_scriptmes()` 送 `PACKET_ZC_SAY_DIALOG`（`clif.cpp` 第 2469 行）。舊式寫法用 `WFIFOHEAD/WFIFOW/WFIFOL/WFIFOSET`。

## 4. Packet shuffle（`upstream/rathena/src/map/clif_shuffle.hpp`）

- 4763 行，從 `#if PACKETVER == 20130515`（2013-05-15aRagexe）到 `#elif PACKETVER == 20180307`，共 153 個「精確日期」區塊；註解中 26 個標為 Ragexe、127 個標為 RagexeRE。
- 每個區塊重新指定一組常用 CZ 封包的 ID（走路、攻擊、撿物、丟物、使用技能、進入地圖、倉庫存取、露天商店、組隊…），對應官方 client 每版打亂封包 ID 的行為。例如 2013-05-15aRagexe 中 `WantToConnection` 是 `0x0943`、`WalkToXY` 是 `0x0437`；2013-05-22Ragexe 中分別是 `0x08A9`、`0x0360`。
- `#elif PACKETVER > 20180307`：註解「Clients after 2018-03-07bRagexeRE do not have shuffled packets anymore」，給一組固定 ID：`0x0436` WantToConnection（RE ≥20211103 或 Main ≥20220330 時長度 23、gender 在 offset 22；否則 19）、`0x035F` WalkToXY、`0x0360` TickSend、`0x0361` ChangeDir、`0x0362` TakeItem、`0x0363` DropItem、`0x0364`/`0x0365` 倉庫、`0x0366` UseSkillToPos、`0x0367` UseSkillToPosMoreInfo（≥20190904 長度 31，否則 90）、`0x0368` GetCharNameRequest、`0x0369` SolveCharName、`0x0437` ActionRequest、`0x0438` UseSkillToId 等。
- 因為比對是 `==`，**若 PACKETVER 設成 2013-05-15～2018-03-07 之間但不在表內的日期，就不會套用任何 shuffle**，連線封包會對不上。

更早期（2004–2005）的版本差異則寫在 `clif_packetdb.hpp` 內：例如 WantToConnection 從 `0x0072`(19) → `0x0072`(22) → `0x0072`(39) → `0x007e`(33/37) → `0x00f5`(29～34) 多次改變長度與欄位位置。

## 5. 封包加密（obfuscation）

### 5.1 開關

`src/config/packets.hpp`：

```cpp
#if PACKETVER >= 20110817
	#ifndef PACKET_OBFUSCATION
		#define PACKET_OBFUSCATION
		// Define these inside src/custom/defines_pre.hpp or src/custom/defines_post.hpp
		//#define PACKET_OBFUSCATION_KEY1 <key1>
		//#define PACKET_OBFUSCATION_KEY2 <key2>
		//#define PACKET_OBFUSCATION_KEY3 <key3>
		#define PACKET_OBFUSCATION_WARN
	#endif
#else
	#if defined(PACKET_OBFUSCATION)
		#error ... Minimum supported client is 2011-08-17.
	#endif
#endif
```

### 5.2 Key 表（`upstream/rathena/src/map/clif_obfuscation.hpp`）

- 每個 client 日期三個 32-bit key：`packet_keys(a,b,c)` → `static uint32 clif_cryptKey[] = { a, b, c };`。共 200 組 `packet_keys(0x...)`。
- 第一組 `PACKETVER == 20110817`：`0x053D5CED, 0x3DED6DED, 0x6DED6DED`；最後一組 `20180307`（2018-03-07bRagexeRE）：`0x47DA10EB, 0x4B922CCF, 0x765C5055`。
- `PACKETVER > 20180307`：key 全為 0，註解「Clients after 2018-03-07bRagexeRE do not obfuscate packets anymore」。
- 自訂 key：三個 `PACKET_OBFUSCATION_KEY1~3` 都要定義，否則 `#error`。
- 在 20110817～20180307 之間但不在表內的日期 → `#error Unsupported packet version.`

### 5.3 演算法（`upstream/rathena/src/map/clif.cpp`）

只作用在 **client → map-server 的封包 ID（前 2 bytes）**；login/char 沒有，送出方向也沒有對應處理。

```cpp
// 尚未建立 session（第一個封包，CZ_ENTER）
cmd ^= ((((k0 * k1) + k2) >> 16) & 0x7FFF);

// WantToConnection 成功後初始化 session key（約第 10724 行）
sd->cryptKey = ((((k0 * k1) + k2) & 0xFFFFFFFF) * k1 + k2) & 0xFFFFFFFF;

// 之後每個封包
cmd ^= ((sd->cryptKey >> 16) & 0x7FFF);
...（處理完後）
sd->cryptKey = ((sd->cryptKey * k1) + k2) & 0xFFFFFFFF;   // 更新給下一個封包
```

即一個 LCG（乘 k1 加 k2）產生的 key stream，用高 15 bits XOR 封包 ID。解碼後的 ID 會寫回 buffer（`RFIFOW(fd,0) = cmd`）。

`PACKET_OBFUSCATION_WARN`：若收到無法辨識的封包，伺服器會再嘗試用加密 key 解一次，若解出 WantToConnection，就提示「It looks like you have disabled PACKET_OBFUSCATION on server side, but enabled it on client side.」啟動時會印出 `Packet Obfuscation: Enabled. Keys: 0x..., 0x..., 0x...`。

## 6. 登入到進入地圖的流程（client 視角）

1. **連 login（6900）**：送 `CA_LOGIN`(0x64) 或 MD5 變體（先 `CA_REQ_HASH` 0x1db 取 salt）、或 `CA_SSO_LOGIN_REQ`(0x825)。
2. **login 回覆**：成功 `AC_ACCEPT_LOGIN` — PACKETVER ≥20170315 用 `0xac4`（含 `token[WEB_AUTH_TOKEN_LENGTH]`，每個 char server 項目多 128 bytes `unknown`），否則 `0x69`。內容：`login_id1`、`AID`、`login_id2`、`last_ip`、`last_login[26]`、`sex`、char server 清單（ip、port、name[20]、users、type、new_）。失敗 `AC_REFUSE_LOGIN` — PACKETVER ≥20120000 用 `0x83e`（error 為 uint32），否則 `0x6a`；錯誤碼 0～15、99～104 的意義列在 `src/login/loginclif.cpp` 的 `logclif_auth_failed` 註解。封鎖通知 `SC_NOTIFY_BAN` 0x81。
3. **連 char（6121）**：client 送 `0x65`（17 bytes：AID、login_id1、login_id2、…、sex@16）。char-server **先回 4 bytes 原始 account_id（不是封包格式）**（`src/char/char_clif.cpp` 約第 851 行 `WFIFOL(fd,0) = account_id`），之後送角色清單：`HC_ACCEPT_ENTER` 0x6b、`HC_ACCEPT_ENTER2` 0x82d、分頁 `HC_CHARLIST_NOTIFY` 0x9a0／`HC_ACK_CHARINFO_PER_PAGE`（0x99d 或 Main ≥20201007/RE ≥20211103 的 0xb72）、`HC_BLOCK_CHARACTER` 0x20d、PIN code `HC_SECOND_PASSWD_LOGIN` 0x8b9。
4. **選角**：`CH_SELECT_CHAR` 0x66 → `HC_NOTIFY_ZONESVR`（≥20170315 用 0xac5，多 `domain[128]`；否則 0x71）告知 map 名稱（`MAP_NAME_LENGTH_EXT`，含 `.gat`）、map-server IP、port。
5. **連 map（5121）**：送 WantToConnection（ID 依版本，見 §4），欄位 AID、CID、login_id1、client tick、sex。伺服器回 PACKETVER ≥20070521 時送 `0x283 <account id>.L`，更早則送 4 bytes 原始 account id（`clif.cpp` 約第 10730 行）。
6. 驗證通過後送 `ZC_ACCEPT_ENTER`（0x73 / 0x2eb / 0xa18）；client 載入完地圖後送 `LoadEndAck`（0x7d），此後才接受其他封包。

## 7. 伺服器端可調的 client 相關 battle 設定

見 client-facing-notes.md §5（`conf/battle/client.conf`、`conf/battle/feature.conf`）。
