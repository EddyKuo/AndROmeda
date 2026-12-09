# 跟 client 相關的事實（Hercules）

> 目的：給要做 client（例如 roBrowserLegacy、WARP 修補、openkore）或要選 client 版本的人一份速查。
> 只列 repo 中看得到的事實，並附出處路徑。協定細節見 [network-protocol.md](network-protocol.md)。

## 1. 版本選擇：編譯期決定，一個 binary 只對一版 client

- Hercules **不能**在執行期同時支援多個 client 版本：`PACKETVER`＋類型旗標在**編譯時**決定封包 ID、長度、struct 欄位、shuffle、key、訊息表。換 client 就要重新編譯。
- 預設：`PACKETVER 20190530`、main（Ragexe）（`upstream/Hercules/src/common/mmo.h`）。
- 設定方式：CMake `-DPACKETVER=YYYYMMDD`，加上 `-DENABLE_PACKETVER_RE=ON`／`_ZERO`／`_SAK`／`_AD`（`upstream/Hercules/CMakeLists.txt`）。
- 日期 = exe 檔名日期，例如 `2019-05-30aRagexe` → `20190530`；同一天的 `a`／`b`／`c` 等子版通常共用設定，`packets_keys_main.h`、`packets_shuffle_*.h` 的註解會把同組 exe 名稱全部列出，是查「我的 exe 對應哪一段」最直接的地方。
- `mmo.h` 開頭的註解表列出早期版本里程碑（例：`20080827 - 2008-08-27aRagexeRE+ - First RE Client`；`20081217` 仍用舊角色資訊結構，`20081218`（2008-12-17b）起用新結構；`20090408` 的註解寫「don't use as it overlaps with RE client packets」）。

## 2. 支援的 client 範圍（依 repo 內檔案判斷）

| 類型 | 封包長度表年份（`src/common/packets/`） | 最新 shuffle／key 段落 | 訊息表最新版本（`src/map/messages_*.h`） |
|---|---|---|---|
| main（Ragexe） | 2003–2022 | `packets_shuffle_main.h`：`… \|\| PACKETVER >= 20221019`；key 全 0（`>= 20210901`） | `20221019` |
| RE（RagexeRE） | 2008–2021 | `packets_shuffle_re.h`：`20211103 \|\| 20211105 \|\| 20211110 \|\| >= 20211117` | `20211117` |
| Zero（Ragexe_zero） | 2017–2022 | `packets_shuffle_zero.h` 最後段起於 `20210630`；`packets.h` 多處用到 `PACKETVER_ZERO_NUM >= 20221024` | `20221024` |
| Sak（Sakexe） | 2003–2009 | — | `20090617` |
| AD（RagexeAD） | 2004–2008 | — | `20080701` |

CHANGELOG 中最後一次「Added support for newer packetvers/encryption keys/client messages」是 `v2022.11.02`（**up to 20221019**，#3174）；之後的 release 沒再看到新增 client 版本的紀錄。
CI 實際測的版本：`upstream/Hercules/.github/workflows/build.yml` 測 `20100105`、`20171018`（× main／RE／Zero，Zero 排除 20100105）；`windows.yml`、`sanitizer.yml` 測 `20221024`、`20130724`；`mariadb.yml` 測 `20221024`。

## 3. Packet obfuscation／encryption keys

- 只加密 client→map-server 的**封包 ID**（不是內容）。三把 32-bit key 來自 `upstream/Hercules/src/map/packets_keys_main.h`（main＋RE 共用，約 377 組）或 `packets_keys_zero.h`（約 22 組），依 `PACKETVER == 日期` 精確比對。
- 最早的 key：2010-11-23／24／26 Ragexe → `0x49357D72, 0x22C370A1, 0x5F836591`。
- 很多新 client 的 key 是 `0x00000000, 0x00000000, 0x00000000`（等於不加密），例如 2018-03-15 之後大量 Ragexe／RagexeRE 與 `PACKETVER >= 20210901`。
- 自訂 key（例如用 WARP／Nemo 改了 client 的 key）：CMake `-DOBFUSCATIONKEY1=0x........ -DOBFUSCATIONKEY2=... -DOBFUSCATIONKEY3=...`，三把都要、格式 `0x` + 8 位 hex。
- server 端開關：`conf/map/battle/client.conf` 的 `packet_obfuscation`（0／1／2，預設 2 = 強制）。
- 演算法：`cryptKey` 初值 `((k0*k1+k2)*k1+k2)`，每個封包 `id ^= (cryptKey >> 16) & 0x7FFF`，再 `cryptKey = cryptKey*k1 + k2`（`upstream/Hercules/src/map/clif.cpp` 的 `clif_decrypt_cmd`、`clif_parse`、`clif_parse_WantToConnection`）。

## 4. 封包結構定義方式（client 開發者最常要查的地方）

| 方向 | 檔案 |
|---|---|
| client → map（收） | `upstream/Hercules/src/map/packets.h`（`packet(id, handler, offsets)`）＋ `packets_shuffle_{main,re,zero}.h` |
| map → client（送） | `upstream/Hercules/src/map/packets_struct.h`（`struct PACKET_ZC_*` + `DEFINE_PACKET_HEADER`）；仍有部分在 `clif.cpp` 以 `WBUF*` 手寫偏移 |
| 封包長度 | `upstream/Hercules/src/common/packets/packets<年>_len_<類型>.h`（`packetLen(id, len)`，-1 為可變長度） |
| login | `upstream/Hercules/src/login/packets_ca_struct.h`、`packets_ac_struct.h`、`lclif.cpp` |
| char | `upstream/Hercules/src/char/packets_hc_struct.h`、`char.cpp`（client 封包以 `switch` 處理） |
| 註解記法 | `upstream/Hercules/doc/packet_struct_notation.txt`（`CZ_`/`ZC_`/`HC_`/`AC_` 命名、`.B/.W/.L/.Q` 型別） |

`DEFINE_PACKET_HEADER` 會在編譯期 `static_assert(sizeof(struct) == PACKET_LEN_<id>)`，所以 `packets_struct.h` 與長度表在任何被選中的 PACKETVER 下都是一致的——可以把它當成「該日期 client 封包格式」的可靠來源。

### 隨版本變動的代表例子

- `ZC_ITEM_PICKUP_ACK`：`0x00A0`（最舊）→ `0x029A`（`>= 20061218`）→ `0x02D4`（`>= 20071002`）→ `0x0990`（`>= 20120925`）→ `0x0A0C`（`>= 20150226`）→ `0x0A37`（`>= 20160921`）→ `0x0B41`（main `>= 20200916`／RE `>= 20200723`／Zero `>= 20221024`）。
- 物品 ID 欄位 `nameid` 從 `uint16` 擴成 `uint32`：main `>= 20181121`、RE `>= 20180704`、Zero `>= 20181114`（同一 struct 內）。
- 精煉／等級欄位位置在 main `>= 20200916` 時移到尾端並加 `grade`。
- 單位出現封包 `idle_unitType`：0x78 → 0x1D8 → 0x22A → 0x2EE → 0x7F9 → 0x857 → 0x915 → 0x9DD → 0x9FF（`packets_struct.h` 開頭 `enum packet_headers`）。
- login 成功：`< 20170315` 用 `0x0069`，之後 `0x0AC4`（多 16 byte auth token）。
- login 失敗：`0x006A` → `0x083E`（`>= 20101123`）→ `0x0B02`（`>= 20180627`）。
- char → client 的 map-server 位址：`< 20170329` 用 `0x0071`（28 bytes），之後 `0x0AC5`（156 bytes，含 128 bytes DNS host）。
- 角色清單分頁 `HC_ACK_CHARINFO_PER_PAGE`：`0x099D`（main `>= 20130522`／RE `>= 20130327`／Zero）→ `0x0B72`（main `>= 20201007`／RE `>= 20211103`／Zero `>= 20221024`）。
- 角色資訊 buffer 依版本加欄位，`PACKETVER == 20111116` 特別處理（原始碼註解：「2011-11-16 wants 136, ask gravity.」）。

## 5. 與 client 版本綁定的上限常數（`upstream/Hercules/src/common/mmo.h`）

| 常數 | 值與條件 |
|---|---|
| `MAX_CHARS` | `PACKETVER >= 20100413` 為 12，否則 9（註解：只改這個不夠，client 也要 hex 才能顯示更多角色） |
| `MAX_INVENTORY` | main/RE `>= 20181219`、Zero `>= 20181212` 為 200，否則 100 |
| `MAX_HOTKEYS` | 27（`>= 20070711` 等）→ 36（`>= 20090603`）→ 38（`>= 20090617`）；`MAX_HOTKEYS_DB` 在 main `>= 20190522`／RE `>= 20190508`／Zero `>= 20190605` 時加倍 |
| `HOTKEY_SAVING` | main `>= 20070711`／RE `>= 20080827`／AD／SAK／Zero（註解：新 client 不再把 hotkey 存 registry） |
| `MAX_CARTS` | `NEW_CARTS`（`>= 20120201`，9 種基本手推車）＋ `CART_DECORATION`（`>= 20150805`，+3） |
| `PARTY_RECRUIT` | 只有 RagexeRE `20120410`、`20120418` |
| `NAME_LENGTH` 24、`MAP_NAME_LENGTH` 12、`MAP_NAME_LENGTH_EXT` 16、`MAX_ITEM_OPTIONS` 5、`MAX_SLOTS` 4 | 固定 |

## 6. 需要特定 client 日期的功能（`conf/map/battle/feature.conf` 等）

| 功能 | 需求（照原文） |
|---|---|
| `buying_store` | 2010-04-27aRagexeRE 以上 |
| `search_stores` | 2010-08-03aRagexeRE 以上 |
| `banking` | 2013-07-24aRagexe 以上 |
| `auction` | 2012 起不穩定，2013-05-15 起修好（預設關閉） |
| `roulette` | 2014-10-22bRagexe 以上（預設關閉） |
| `rodex` | 2015-05-13aRagexe 以上 |
| `rodex_use_accountmail` | 2016-03-16aRagexeRE（+patch）、2016-03-23aRagexe 以上、任何 Zero；RE 需 patch 並開 `ENABLE_RODEX_ACCOUNT_MAIL_RE_PATCH`（`src/config/core.h`） |
| `enable_attendance_system` | `>=` 2018-03-07bRagexeRE、2018-04-04bRagexe、2018-04-11aRagexe_zero |
| `enable_refinery_ui` | 2016-10-05 Ragexe/RE |
| `goldpc` | 2014-06-11 Ragexe（CHANGELOG 寫 packetver `20140611` 以上） |
| pincode | 2011-03-09aragexeRE 以上（`conf/char/char-server.conf`；程式為 `PACKETVER >= 20110309`） |
| `navigateto()` | 2011-10-10aRagEXE 以上（`doc/script_commands.txt`） |
| 每角色性別 | `PACKETVER >= 20141016`，否則以 'U' 處理並警告（`char.cpp`） |
| autospell 清單 | 舊 client 一次最多 7 個技能時改讀 pre-renewal `autospell_db`（CHANGELOG；`CLASSIC_AUTOSPELL_LIST`） |
| HTTP API 功能 | 需要支援 Web API 的 client；token 只在 `>= 20170315` 的 `0x0AC4` 中送給 client（見 [api-server.md](api-server.md)） |

## 7. 需要 client patch／hex 的情況

- Cash shop 預覽：CMake `CASHSHOP_PREVIEW_PATCH`（對應 Nemo patch「ExtendCashShopPreview」）、`OLD_CASHSHOP_PREVIEW_PATCH`（「ExtendOldCashShopPreview」）。
- **client flags 檢查**：`conf/login/login-server.conf` 的 `check_client_flags: true`（預設）。`upstream/Hercules/src/login/login.cpp`：若 client 送來的 version 欄位最高位元 `0x80000000` 有設，就要求等於 `0x80000000 | sysinfo->fflags()`；`fflags()`（`upstream/Hercules/src/common/sysinfo.cpp`）以 bit 1／bit 2 表示上述兩個 cash shop preview patch 是否開啟，用來確認 client 與 server 用一致的 patch 設定。最高位元沒設時才走 `check_client_version`（預設關，`client_version_to_connect: 20`）。
  - 觀察：`sysinfo_fflags()` 裡宣告 `const uint32 flags = 0;` 後又 `flags |= 1`，若真的開啟這兩個 patch 巨集，依 C++ 規則應該無法編譯（未實際編譯驗證）。
- **MD5 client hash**：`conf/login/login-server.conf` 的 `permission.hash { enabled, MD5_hashes: ({ group_id, hash }) }`。`upstream/Hercules/doc/md5_hashcheck.txt` 說 client 只有在某些 server type 才會送 hash，通常需要 patch（NEMO 的「Force Send Client Hash Packet」），NEMO 2.0 以上會產生 `*.exe.secure.txt` 記錄 hash。
  - 注意文件與設定檔不一致：`md5_hashcheck.txt` 寫的是 `conf/login/login.conf` 與 `client_hash_check`／`client_hash`，實際設定是 `conf/login/login-server.conf` 的 `hash.enabled`／`MD5_hashes`。
- 角色數超過 client 預設：`MAX_CHARS` 註解說 client 也要 hex。
- RoDEX 帳號信箱（RE client）：見上表。

## 8. client 需要（或 server 需要從 client 取得）的資料

- **地圖**：server 需要 mapcache（`maps/re/*.mcache`、`maps/pre-re/*.mcache`，各 1184 張）；產生時要用 client 的 `.gat`／`.gnd`／`.rsw` 與 `resnametable.txt`（放 repo 的 `data/` 或在 `conf/grf-files.txt` 指 GRF）。地圖名稱 ↔ index 對照在 `db/map_index.txt`，要載入的地圖列在 `conf/map/maps.conf`。
- **GRF 讀取**：`upstream/Hercules/src/common/grfio.cpp`；`conf/map/map-server.conf` 的 `use_grf: false`（預設不直接讀）。
- **訊息字串 ID**：`src/map/messages_*.h` 的 `enum clif_messages` 對應 client 的 msgstringtable 行號（附韓／英原文），server 以 ID 要 client 顯示訊息，因此 client 的 msgstringtable 必須和 PACKETVER 相符。
- **效果 ID**：`upstream/Hercules/doc/effect_list.md`（`EF_*`），對應 client 端內建效果。
- **物品外觀**：`item_db.conf` 的 `ViewSprite`（替換外觀）與 `Sprite`（送給 client 的是 SpriteID 而非 ItemID，用來「偽裝」物品）；`DropEffectMode 0` 表示依 client 的 itemInfo `EffectID`。client 端仍需要對應的 iteminfo／sprite 資源（不在 server repo 內）。
- **NPC 外觀與 cutin**：`cutin()` 讀 client `data\texture\유저인터페이스\illust` 的 BMP；`mesnavigation`／`mesmobspawn` 依賴 client navigation 檔；`mestipbox` 依賴 client TipBox lua。
- **髮型／染色範圍**：`conf/map/battle/client.conf` 的 `min/max_hair_style`（0–29）、`hair_color`（0–8）、`cloth_color`（0–4）、`body_style`（0–4）要和 client 資源一致。
- **公會徽章**：BMP 或 GIF，24×24（`conf/common/emblems.conf`）；`client_emblem_max_blank_percent` 限制透明像素比例。
- **stylist**：`db/stylist_db.conf`（髮型商店 UI 的選項）。

## 9. 其他 client 相關細節

- 未登入前，map-server 只接受 `0x0072`（`CZ_ENTER`／`pWantToConnection`）一類的連線封包；第一個封包不支援就斷線並記錄「Received first unsupported packet」。
- login-server 回 server 清單時，port 以 little-endian 寫（`lclif.cpp` 註解 `[!] LE byte order here [!]`），IP 依 `conf/network.conf` 的 `lan_subnets` 決定回 LAN 或 WAN IP。
- char-server 送角色清單時，若剛好 3 隻角色要再送一個空的 `HC_ACK_CHARINFO_PER_PAGE` 讓 client 結束等待（`char.cpp`）。
- `0x1FB`：char-server 註解「2004-04-19aSakexe+ langtype 12 char deletion packet」。
- login 也支援 `CA_SSO_LOGIN_REQ (0x0825)`（token／SSO 登入，可變長度）與 OTP 相關封包（`CA_LOGIN_OTP 0x0ACF`、`CA_OTP_CODE 0x0AD0`、`AC_LOGIN_OTP` 依版本 `0x0AD1`／`0x0AE3`）。
- 範例外掛 `sample` 示範用 `addPacket(0xF3, -1, ..., hpClif_Parse)` 攔截 client 封包。
