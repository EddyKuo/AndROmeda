# rAthena 中與 client 相關的事實彙整

> 給跨專案（openkore、roBrowserLegacy、WARP、ragnarokresearchlab）比對用。只列在 rAthena repo 裡看得到的事實，每點附路徑。推論處會明講是推論。

## 1. client 版本與 PACKETVER 對應

| 事實 | 來源 |
|---|---|
| client 版本以 `PACKETVER = YYYYMMDD` 表示，**編譯期**決定，一支伺服器只對應一個 client 日期 | `upstream/rathena/src/config/packets.hpp` |
| 預設 `PACKETVER 20211103` | 同上 |
| client 命名慣例出現在註解中，如 `2011-10-05aRagexeRE`、`2011-11-02aRagexe`、`2013-05-15aRagexe`、`2018-03-07bRagexeRE`、`2015-05-13aRagEXE`；同日可能有 a/b 版 | `upstream/rathena/src/map/clif_obfuscation.hpp`、`upstream/rathena/src/map/clif_shuffle.hpp`、`upstream/rathena/doc/script_commands.txt` |
| RE（RagexeRE）判定：`(PACKETVER > 20151104 && < 20180704) \|\| (>= 20200902 && <= 20211118)`；註解「From November 2015 only RagexeRE are supported. After July 2018 only Ragexe are supported.」 | `upstream/rathena/src/config/packets.hpp` |
| 因此 **預設 20211103 = RagexeRE 2021-11-03** | 推論自上述條件 |
| 三條 client 線：`PACKETVER_MAIN_NUM`（Ragexe）、`PACKETVER_RE_NUM`（RagexeRE）、`PACKETVER_ZERO_NUM`／`PACKETVER_ZERO`（Zero）。前兩者由 config 自動設定；Zero 在 config 中**沒有**定義處，需自行定義 | `upstream/rathena/src/config/packets.hpp`；`grep` 全 repo |
| 程式碼中最舊的版本條件是 `PACKETVER < 4`、`< 7` 這類小數字與 `20040419`、`20040705`；最新的是 `PACKETVER_MAIN_NUM >= 20250402` | `src/map/packets_struct.hpp`、`src/map/clif.cpp`、`src/map/clif_packetdb.hpp`、`src/map/packets.hpp` |
| CI 驗證可編譯的 PACKETVER：`20211103`、`20200902`、`20200401`、`20180620`、`20151104` | `upstream/rathena/.github/workflows/build_servers_packetversions.yml` |

## 2. 封包加密（obfuscation）keys

| 事實 | 來源 |
|---|---|
| 支援區間：client 2011-08-17 ～ 2018-03-07（2018-03-07bRagexeRE）；更早不能開（`#error ... Minimum supported client is 2011-08-17`），更晚 key 全 0 | `upstream/rathena/src/config/packets.hpp`、`upstream/rathena/src/map/clif_obfuscation.hpp` |
| 每個 client 日期一組三個 uint32 key，共 200 組，**精確日期比對**（`#elif PACKETVER == 20110824`），不在表內的日期 `#error Unsupported packet version.` | `clif_obfuscation.hpp` |
| 範例：`20110817` → `0x053D5CED,0x3DED6DED,0x6DED6DED`；`20180117` → `0x21F477F4,0x37F437F4,0x37F437F4`；`20180307` → `0x47DA10EB,0x4B922CCF,0x765C5055` | 同上 |
| 可自訂：`PACKET_OBFUSCATION_KEY1/2/3`（放 `src/custom/defines_pre.hpp` 或 `defines_post.hpp`），用於自己 patch 過 key 的 client | `src/config/packets.hpp`、`clif_obfuscation.hpp` |
| 只加密 **client→map-server 的 2-byte 封包 ID**；login/char 不加密；伺服器→client 不加密 | `upstream/rathena/src/map/clif.cpp`（`clif_parse` 約 25711–25783 行、`clif_parse_WantToConnection` 約 10724 行） |
| 演算法：初始 `cmd ^= (((k0*k1)+k2) >> 16) & 0x7FFF`；session key 初始化為 `((k0*k1+k2)*k1 + k2)`，之後每包 `cmd ^= (key>>16)&0x7FFF`、`key = key*k1 + k2`（皆 & 0xFFFFFFFF） | 同上 |
| `PACKET_OBFUSCATION_WARN` 會偵測「伺服器關閉但 client 開啟加密」的情況並提示 | 同上 |

## 3. 封包 ID 洗牌（shuffle）

| 事實 | 來源 |
|---|---|
| 2013-05-15 ～ 2018-03-07 的官方 client 每版都打亂一組常用 CZ 封包的 ID；rAthena 以 153 個 `PACKETVER ==` 區塊逐版對應（26 個 Ragexe、127 個 RagexeRE） | `upstream/rathena/src/map/clif_shuffle.hpp` |
| `PACKETVER > 20180307`：「Clients after 2018-03-07bRagexeRE do not have shuffled packets anymore」，改用固定 ID（如 `0x0436` 進入地圖、`0x035F` 走路、`0x0360` tick、`0x0437` 攻擊、`0x0438` 對目標用技能） | 同上檔尾 |
| `0x0436` 進入地圖封包：RE ≥20211103 或 Main ≥20220330 長度 23（sex 在 offset 22），否則 19 | 同上 |
| 2004–2005 年間進入地圖封包 ID/長度/欄位位置也多次變動（0x72 → 0x7e → 0xf5） | `upstream/rathena/src/map/clif_packetdb.hpp` |

## 4. 封包結構與文件

| 事實 | 來源 |
|---|---|
| login/char 封包 struct：66 個 `struct PACKET_*` | `upstream/rathena/src/common/packets.hpp` |
| map 封包 struct：`packets.hpp` 281 個、`packets_struct.hpp` 417 個（後者源自 Hercules） | `upstream/rathena/src/map/` |
| 收包表：`packet(id,len)` / `parseable_packet(id,len,func,offsets...)`，map 收包 ID 範圍 `0x064`～`0xCFF`，變動長度上限 32768 | `src/map/clif_packetdb.hpp`、`src/map/clif.hpp`、`src/map/clif.cpp` |
| 封包註解記號規範（`.B/.W/.L/.F/.Q`、`{}*`、AEGIS 名稱如 `ZC_ENTER_ROOM`） | `upstream/rathena/doc/packet_struct_notation.md` |
| `doc/packet_client.txt` **只有標頭沒有內容**；client 封包說明實際在 `clif.cpp` 的 699 段 `/// xxxx ...` 註解，常附「Client behavior」描述 | `upstream/rathena/doc/packet_client.txt`、`upstream/rathena/src/map/clif.cpp` |
| 伺服器間封包完整列表 | `upstream/rathena/doc/packet_interserv.txt` |

## 5. client 端行為假設（伺服器依賴 client 的行為）

| 事實 | 來源 |
|---|---|
| **char-server 收到 0x65 後先回 4 bytes 原始 account_id**（非封包格式），再送角色清單 | `upstream/rathena/src/char/char_clif.cpp`（約 851 行） |
| map-server 收到進入地圖封包後：PACKETVER ≥20070521 回 `0x283 <aid>.L`，更早回 4 bytes 原始 aid | `upstream/rathena/src/map/clif.cpp`（約 10730 行） |
| map-server 在 client 送 `LoadEndAck` 之前只接受 LoadEndAck | `clif.cpp` `clif_parse` |
| 地圖名稱送給 client 時一律補 `.gat` 副檔名（`MAP_NAME_LENGTH_EXT = 12+4`） | `upstream/rathena/src/common/mapindex.cpp` `mapindex_getmapname_ext`、`src/common/mmo.hpp` |
| client 端的距離判定一律是圓形，AEGIS 伺服器多為方形（`CIRCULAR_AREA` 註解） | `upstream/rathena/src/config/core.hpp` |
| client 用 mob 封包的「hair style」欄位區分寵物與怪物，`pet_hair_style` 須大於該 client 最大髮型：舊 sakexe 20、sakexe 0614 為 24、0628 以後 100 | `upstream/rathena/conf/battle/client.conf` |
| 合法染髮/髮型/衣服顏色範圍需符合 client（預設 `max_hair_style: 42`、`max_hair_color: 8`、`max_cloth_color: 7`）；若 client 缺某些服裝的調色盤可用 `*_ignorepalette` | 同上 |
| `max_lv`/`aura_lv`：送給 client 的等級值決定是否顯示光環，「You also need to adjust the client」 | 同上 |
| `display_status_timers`：2009 年以後 client 支援狀態計時 | 同上 |
| `motd_type`：client 有 langtype 問題無法正確顯示 motd 時設 1 | 同上 |
| `mvp_exp_reward_message`：kRO 從 2013-12-23cRagexe 起拿掉該封包 | 同上 |
| `show_skill_scale`：2015-12-23 以後 client | 同上 |
| `drop_connection_on_quit`：開啟會讓「使用 REST API 呼叫的 client」出問題 | 同上 |
| `hide_woe_damage`：把傷害欄位送 -1，防 GM/bot/hexed client 看到傷害 | 同上 |
| `client_reshuffle_dice`：伺服器端隨機骰子表情，防 client 偽造 | 同上 |
| `update_enemy_position: no` 可對付 WPE「Maya Purple Hack」 | 同上 |
| 銀行：官方 client 不回報銀行 UI 狀態（`feature.banking_state_enforce` 預設 no） | `upstream/rathena/conf/battle/feature.conf` |
| 生命體自動餵食：預設由 client 依寫死的門檻自己送餵食封包，伺服器設定只用於「client side LUAs are bugged」時 | 同上 |
| `item_enchant`：玩家負重超過 70% 時 client 自己拒絕開啟 UI | `upstream/rathena/doc/script_commands.txt` |
| 怪物 `ClientAttackMotion`：client 播到 .act 傷害影格（Act Editor 中 sound 設為 "atk"，未設定時為倒數第二格）的時間；Act Editor 的 25ms 實際為 24ms | `upstream/rathena/doc/mob_db.txt` |
| 物品 `AliasName`：送給 client 另一個物品的 AegisName，不改 client data 就能讓物品外觀變成別的 | `upstream/rathena/doc/item_db.txt`、`db/re/item_db_equip.yml` 檔頭 |

## 6. client 需要/使用的檔案

| 檔案或資料 | 說明 | 來源 |
|---|---|---|
| **GRF** | 伺服器端 `grfio` 支援 GRF 標頭 `"Master of Magic"`、版本 0x01xx（檔名經 DES 加密）與 0x02xx，其他版本「not supported」；DES 實作是「為 rAthena 修改過的」 | `upstream/rathena/src/common/grfio.cpp`、`src/common/des.cpp`、`doc/source_doc.txt` |
| `conf/grf-files.txt` | `grf:`（如 `C:\Program Files\Gravity\RO\rdata.grf`、`data.grf`）與 `data_dir:`（指 base 目錄，不是 `data\`） | `upstream/rathena/conf/grf-files.txt` |
| `data\<map>.gat`、`data\<map>.rsw` | map-server（`use_grf: yes` 時）與 mapcache 工具讀的地圖檔；RSW 僅支援版本 0x104～0x205（讀水位用，0x202、0x205 為分界） | `src/map/map.cpp`、`src/tool/mapcache.cpp`、`src/common/grfio.cpp` |
| `db/map_cache.dat` | 預設不讀 GRF，讀這個快取；附的是 kRO Sakray 地圖 | `upstream/rathena/doc/map_cache.txt`、`conf/map_athena.conf` |
| `data\texture\유저인터페이스\illust\*.bmp` | `cutin` 立繪；bitmap、洋紅透明；約 700x700 以上會讓 client 短暫卡住；一般約 320x480 | `doc/script_commands.txt`（8366 行起） |
| `\data\wav\*.wav` | `soundeffect`；檔名含 `.wav` 最多 23 字元，超過會出錯 | 同上（8430 行起） |
| `data/luafiles514/lua files/navigation/navi_{mob,link,npc,map,npcdistance,linkdistance}_krpri.lub` | 由 `map-server-generator --generate-navi` 產生，給 `navigateto`（client 2011-10-10aRagEXE 以上）用 | `upstream/rathena/src/map/navi.cpp`、`doc/map_server_generator.md` |
| `data/contentdata/reputeinfodata.bson` | `--generate-reputation` 產生（nlohmann json → BSON） | `upstream/rathena/src/map/pc.cpp` |
| `data/itemmoveinfov5.txt` | `--generate-itemmoveinfo` 產生，欄位：ItemID、Drop、Vending、Storage、Cart、Npc Sale、Mail、Auction、GuildStorage（由 item_db 的 Trade 限制轉出） | `upstream/rathena/src/map/itemdb.cpp` |
| `achievement_list.lub` | 成就的 `UI_Type`（0 非累進、1 顯示進度條）需與伺服器的成就條件配合 | `upstream/rathena/doc/achievements.md` |
| `spopup.lub` | `specialpopup` 指令顯示的 ID 清單（2022-10-05 以上） | `doc/script_commands.txt` |
| client side LUA index | `item_enchant(<client side LUA index>)` 的參數 | 同上 |
| msgstringtable | `mes` 中 `<MSG>n</MSG>` 顯示 client 訊息表第 n 條 | 同上 |
| client 特效編號 | `doc/effect_list.md`：client 收到 `0x1f3 (01f3 <ID>.l <type>.l)` 時播放的特效（`EF_*` 常數），配合 `specialeffect` | `upstream/rathena/doc/effect_list.md` |
| 狀態圖示 | `status.yml` 的 `Icon`（`EFST_*`，預設 `EFST_BLANK`），`Opt1/2/3`、`Options` 為 client 特效 | `upstream/rathena/db/status.yml` |
| NPC sprite ID | `npcdb_checkid()` 允許的範圍：44 起（`NPC_RANGE1`）、400 起至 `JT_MON_BEGIN` 前（`NPC_RANGE2`）、10000～19999（`JT_NEW_NPC_3RD`）、`JT_HIDDEN_WARP_NPC`、`JT_INVISIBLE`；腳本用去掉 `JT_` 的名稱如 `4_F_ALCHE_A` | `upstream/rathena/src/map/npc.hpp`、`src/map/script_constants.hpp` |
| 怪物 sprite | `SpriteName`：怪物的 sprite 名稱（`.act` & `.spr`） | `upstream/rathena/doc/mob_db.txt` |
| captcha 圖 | `Filename: db/import/captcha/rathena.bmp`（巨集偵測） | `upstream/rathena/doc/captcha_db.txt` |
| 輪盤資料 | `sql-files/roulette_default_data.sql`：「client's roulette game」資料 | `upstream/rathena/sql-files/README.md` |

## 7. 需要 client 修改／patch 的地方

| 項目 | 來源 |
|---|---|
| `ENABLE_CASHSHOP_PREVIEW_PATCH`、`ENABLE_OLD_CASHSHOP_PREVIEW_PATCH`：搭配 Nemo patch「ExtendCashShopPreview」「ExtendOldCashShopPreview」，會改變封包結構 | `src/config/core.hpp`、`src/map/packets_struct.hpp`、`src/map/clif.cpp` |
| `MAX_CHARS`：只改伺服器不夠，client 也要 hex 修改；測過最大 265 | `src/common/mmo.hpp` |
| client MD5 檢查：client 只在某些 server type 下會送 hash，需要 diff「Force Send Client Hash Packet」（文件提到 WeeDiffGen plugin） | `upstream/rathena/doc/md5_hashcheck.txt` |
| 自訂 obfuscation key：client 也要 patch 成同一組 key（推論自 `PACKET_OBFUSCATION_KEY*` 的存在） | `src/config/packets.hpp` |

### 7.1 client 執行檔 MD5 檢查

- client 送 `CA_EXE_HASHCHECK`（0x204，`hash[16]`），login 存入 session（`logclif_parse_updclhash`）。
- `conf/login_athena.conf`：`client_hash_check: off`；`client_hash: <group_id>, <md5>`，group_id ≥ 指定值的玩家可用該 client；`disabled` 表示該群組以上不檢查（例：`client_hash: 99, disabled`）。
- 用途（`doc/md5_hashcheck.txt`）：防止被竄改的 client，或讓 GM 用另一支 hex 過的 client（例如開雙開、關閉洗頻限制）。
- 失敗時錯誤碼 5「Your Game's EXE file is not the latest version」（`src/login/loginclif.cpp`）。

### 7.2 密碼與 token

- 明文登入封包 0x64/0x277/0x2b0；MD5 challenge 0x1db→0x1dc→0x1dd/0x1fa/0x27c；`use_MD5_passwords: yes` 時 MD5 challenge 模式會被拒（`src/login/loginclif.cpp`）。
- web auth token：PACKETVER ≥20170315 時 `AC_ACCEPT_LOGIN`（0xac4）帶 `token[17]`，client 之後呼叫 web-server（`/userconfig`、`/charconfig`、`/emblem`、`/MerchantStore`、`/party/*`）時用 `AuthToken` + `AID` 驗證（`src/common/packets.hpp`、`src/login/account.cpp`、`src/web/auth.cpp`、`src/web/web.cpp`）。client 如何得知 web-server 位址，rAthena repo 中沒有看到相關設定。

## 8. 功能與最低 client 版本（`conf/battle/feature.conf` 的 Requires 註解）

| 功能 | 最低 client |
|---|---|
| `feature.buying_store` | 2010-04-27aRagexeRE |
| `feature.search_stores` | 2010-08-03aRagexeRE |
| `feature.auction` | 2012 以後不穩，2013-05-15 修好，2014-11-12 以後再被移除（預設 off） |
| `feature.banking` | 2013-07-24aRagexe |
| `feature.bgqueue` | 2012-04-10aRagexe |
| `feature.roulette` | 2014-10-22bRagexe |
| `feature.achievement` | 2015-05-13aRagexe |
| `feature.refineui` | 2016-10-12aRagexeRE |
| `feature.equipswitch` | 2017-02-08bRagexeRE |
| `feature.petevolution`、`feature.petautofeed` | 2014-10-08aRagexe |
| `feature.homunculus_autofeed` | 2017-09-20bRagexeRE |
| `feature.attendance` | 2018-03-07bRagexeRE |
| `feature.privateairship` | 2018-03-21aRagexeRE |
| `feature.barter` | 2019-01-16RagexeRE |
| `feature.barter_extended` | 2019-11-06RagexeRE |
| `feature.itemlink` | 2015-11-04Ragexe |
| `feature.mesitemlink` | 2010-01-01 |
| `feature.mesitemicon` | 2023-03-02 |
| `feature.stylist` | 2015-11-04 |

script 指令的版本需求見 [scripting.md](scripting.md) 最後一節。

## 9. 其他受 PACKETVER 影響、client 看得到的數值

見 [network-protocol.md](network-protocol.md) §1.4：角色欄數（9/12/15）、快捷鍵數（27/36/38）、背包擴充（+100）、信件內文長度（200/500）、手推車種類（9/12/13）、PIN code（≥20110309）、刪角時間表示法等。

## 10. 跨專案比對時值得驗證的問題（待查，非 rAthena 內的事實）

- openkore / roBrowserLegacy 的 obfuscation key 表與 `clif_obfuscation.hpp` 是否一致。
- 其他 client 實作是否也處理 char-server 先送 4 bytes account_id 的行為。
- 其他專案支援的 GRF 版本是否超出 rAthena `grfio` 的 0x01xx／0x02xx。
