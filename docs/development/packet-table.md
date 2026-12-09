# 封包表與產生的編解碼

封包格式只寫在 `protocol/packets.yaml` 一個地方，`tools/datagen/gen_packets.py` 依表產生 C++ 的結構與編解碼，雙向都有，之後自研 server 也能直接用（[server 計畫](ro-server-plan.md) §3）。`ro_core/src/protocol.cpp` 裡同一批封包的 `encode_*`／`decode_*` 只剩一件事：在產生的結構和客戶端自己的型別之間轉換，函式簽名都沒變。

2026-12-08 在分支 `refactor/net-layer` 完成第一批。這份文件寫怎麼用、目前收了哪些封包、怎麼驗證的。

## 1. 檔案

| 檔案 | 內容 |
| --- | --- |
| `protocol/packets.yaml` | 封包表。每個封包有名稱、號碼、方向、哪台 server、長度、rathena 出處行號、欄位 |
| `tools/datagen/gen_packets.py` | 產生器。加 `--check` 只比對，產生的檔案過期就回 1 |
| `ro_core/include/ro/packets_gen.hpp`、`ro_core/src/packets_gen.cpp` | 產生的檔案，不要手改。每個封包一個 struct，`gen::encode()`、`gen::decode()`、`gen::decode_as<T>()`，還有 `gen::packets` 長度表 |
| `ro_core/src/packets_gen_io.hpp` | 產生的程式碼用的讀寫工具：little-endian 整數、NUL 結尾字串、網路序 IP、rathena `WBUFPOS`／`WBUFPOS2` 座標 |
| `ro_core/tests/packets_gen_test.cpp` | ctest `ro_packets_gen`，見 §4 |
| `protocol/packet_lengths_20260219.txt` | client 自己的封包長度表，從 rathena 產生，見 §7 |
| `tools/datagen/gen_packet_lengths.py` | 長度表的產生器（要 MSVC），見 §7 |

欄位型別寫在 `packets.yaml` 開頭的註解：`u8`～`i64`、`str N`、`ip`、`pos`、`pos2`、`bytes N`，以及只能放在變長封包最後一欄的 `text`、`list STRUCT`。變長封包 offset 2 的長度欄位由產生器自己寫，表裡不列。

產生器會先檢查表本身，下面任何一種情況都會直接停下來，不會產生檔案：
- struct 的欄位加起來不等於宣告的大小
- 定長封包的欄位加起來不等於宣告的長度
- `text`／`list` 不在變長封包的最後一欄
- 封包號碼重複

## 2. 目前收錄的封包

共 23 個，PACKETVER 20260219，對照 rathena `1c3305835`。封包號碼取 `clif_packetdb.hpp` 加上 `clif_shuffle.hpp` 之後最後登記的那個。

| 群組 | 封包 |
| --- | --- |
| login | `CA_LOGIN` 0x0064、`AC_ACCEPT_LOGIN` 0x0ac4、`AC_REFUSE_LOGIN` 0x083e |
| char | `CH_ENTER` 0x0065、`HC_ACCEPT_ENTER` 0x006b（175 bytes 的 `CHARACTER_INFO`）、`HC_SECOND_PASSWD_LOGIN` 0x08b9、`CH_SELECT_CHAR` 0x0066、`PING` 0x0187、`HC_NOTIFY_ZONESVR` 0x0ac5 |
| 進圖、時間 | `CZ_ENTER2` 0x0436、`ZC_AID` 0x0283、`ZC_ACCEPT_ENTER` 0x02eb、`ZC_NPCACK_MAPMOVE` 0x0091、`CZ_NOTIFY_ACTORINIT` 0x007d、`CZ_REQUEST_TIME2` 0x0360、`ZC_NOTIFY_TIME` 0x007f |
| 移動 | `CZ_REQUEST_MOVE2` 0x035f、`ZC_NOTIFY_PLAYERMOVE` 0x0087、`ZC_STOPMOVE` 0x0088、`ZC_NOTIFY_VANISH` 0x0080 |
| 聊天 | `CZ_REQUEST_CHAT` 0x00f3、`ZC_NOTIFY_CHAT` 0x008d、`ZC_NOTIFY_PLAYERCHAT` 0x008e |

`protocol.hpp` 其餘約 70 個 `encode_*` 和約 100 個 `decode_*` 還是手寫，之後一組一組搬，做法照 §3。

和手寫版比，行為上只差一點：定長封包現在要收滿宣告的長度才會解。例如 `HC_NOTIFY_ZONESVR` 以前收到 28 bytes 就解，現在要 156 bytes。`PacketReader` 本來就按長度表切出完整封包，所以連線時不受影響。

## 3. 加一個封包

1. 在 `protocol/packets.yaml` 加一筆。`source` 寫 rathena 的檔案和行號；號碼要用目標 PACKETVER 最後登記的那個（[查 client 封包號碼](../research/server-research/m1b-packets-20260219.md)）。
2. 執行 `python tools/datagen/gen_packets.py`。
3. 在 `packets_gen_test.cpp` 補一組位元組向量。向量用 Python `struct.pack` 照 rathena 的 struct 組出來，不要拿 C++ 的輸出回填，否則測試只是在驗證程式碼跟它自己一致。
4. 如果 `protocol.hpp` 已經有手寫版：先在手寫版上讓新向量通過，再把函式內容改成呼叫 `gen::`，同一組向量必須繼續通過。
5. 測試裡的 `table_matches_protocol()` 會檢查新封包的號碼和長度跟 `protocol.hpp`、`add_known_lengths()` 一致。

## 4. 測試

| 測試 | 檢查什麼 |
| --- | --- |
| `ro_packets_gen` | ① 23 組獨立組出的位元組向量，對 `protocol.hpp` 公開函式逐欄比對（先在手寫版上通過，換成產生的程式碼後再跑一次）；② 每組向量 decode 再 encode 要得到原本的 bytes；③ 封包太短要拋例外、變長封包被截斷時只取完整的項目、文字超過欄位長度或 IP 格式錯誤要拋例外、`pos`／`pos2` 座標 10 bits 的上限值；④ 表與 `protocol.hpp` 的號碼、`add_known_lengths()` 的長度一致 |
| `ro_packets_gen_fresh` | 產生的檔案和表一致（`gen_packets.py --check`） |
| `ro_render_no_send` | `ro_client/src/render/` 裡沒有送封包的呼叫，見 §5 |

測試抓不抓得到錯，也實際試過：把表裡 `ZC_STOPMOVE` 的 x、y 對調，`ro_packets_gen_fresh` 回報兩個檔案過期；重新產生後，`ro_packets_gen` 在 `decode_stop_move` 失敗。改回去之後兩項都通過。

## 5. 繪製階段不送封包

原本 `render_windows.cpp` 在畫視窗的途中會送出兩種指令：確認後重送的指令（`/leave`、`/unfriend`，`PartialsWindows::take_replay()`），以及社交右鍵選單的指令（`SocialData::take_commands()`）。現在改到 `ClientApp::send_window_commands()`，由 `frame()` 在 `handle_events()` 之後、所有繪製之前呼叫（`ro_client/src/app/client_app.cpp`、`client_actions.cpp`）。這兩個佇列都是處理點擊時填入的，所以送出時間仍在同一個 frame 內，只是提早到畫面開始繪製之前。

`tools/testing/check_render_no_send.py`（ctest `ro_render_no_send`）會掃描 `ro_client/src/render/` 的程式碼，只要出現 `send_typed`、`->send(`、`encode_*(`、`take_replay(`、`take_commands(` 這類呼叫就失敗。對改之前的程式碼跑，會抓到 `render_windows.cpp:588-589` 兩行。

全專案審查提到的另一項：換圖失敗時 renderer 變成空指標（client #1），`e5630ef`（2026-12-06）已經修好，這次沒有改程式碼，只更新了[審查文件](issues/full-review-2026-12-06.md)的狀態。

## 6. 2026-12-08 驗證

| 項目 | 結果 |
| --- | --- |
| `ctest` | 63 項全過（新增 `ro_packets_gen`、`ro_packets_gen_fresh`、`ro_render_no_send`、`ro_refactor_baseline_selftest`） |
| `--list-modules --check`、`--list-handlers --check` | 15 個模組、180 個 handler，0 失敗 |
| `refactor_baseline.py` | 改動前的 exe 錄 `base`，第一步之後錄 `new1`，第二步之後錄 `new3`。`base` 對 `new1`、`base` 對 `new3` 都是 PASS，9 個情境的 trace 都相同 |
| `net_layer_case.py`（MCP，skilltest1＋skilltest3，prontera） | 14/14 通過，7 張截圖都人工看過 |

MCP 情境逐項結果：

- 登入、選角、進圖分別收到 0x0ac4、0x006b、0x0ac5、0x02eb，截圖確認已在普隆德拉。
- 點地面後送出 0x035f、收到 0x0087，角色從 156,191 走到 153,189，畫面跟著移動。
- 聊天送出 0x00f3、收到回傳的 0x008e，聊天框和角色頭上都有這一行。
- 輸入 `/leave` 先跳出確認視窗，此時沒有送出 0x0100；按「確定」後才送出 0x0100，聊天框出現離開隊伍的訊息。
- 對 SkillTest3 按右鍵出現選單，點「查看裝備」送出 0x02d6，伺服器回傳後開啟 SkillTest3 的裝備視窗。
- 結束後兩個角色的位置還原（SkillTest1 prontera 156,191；SkillTest3 prt_fild02 240,101），`party_id` 都是 0，臨時隊伍 `nettest1208` 已刪除。

為了讓基準比對可信，先把同一支 exe 錄兩次互相比對，結果原本就會 FAIL，所以調整了下面幾處（`44246eb`、`5c96f8d` 和第二步的 commit）：

- 視窗霓虹框跟著時鐘變色。新增 `--chrome-time SECONDS` 固定相位，線上情境用 `0`。
- 0x007f、0x00b0、0x0b1b、0x0b73 這幾種封包的數量會因時序多一個或少一個，比對前先排除。
- `effect315.bmp` 的粒子是隨機的，門檻放寬到 0.3%；`effect17.bmp` 的光圈跟著時鐘變化，舊 exe 自己錄三次就差到 0.412%，門檻放寬到 0.5%。
- `online_3.bmp` 有下雨。第二步之後的比對超過原本 0.3% 的門檻（0.693%），於是舊、新 exe 各再錄兩次：舊 exe 是 0.042% 和 0.616%，新 exe 是 0.044% 和 0.014%，可見是雨滴造成的雜訊，門檻改成 1%。

MCP 實測時另外發現一個既有問題：控制介面 `state` 的 `chat` 欄位讀的是每個 frame 都會清空的 `online->chat_lines`，所以幾乎都回傳空陣列。已改成讀聊天框最後 10 行（`ChatBox::last_lines`，[MCP 文件](ro-client-features/mcp-control.md) §3）。

## 7. 封包長度表（2026-12-08）

map server 送的固定長度封包沒有長度欄位，client 要查表才切得開。以前 client 讀 roBrowserLegacy 的 `src/Network/Packets/packets2025_len_main.js`（GPL-3.0，所以只能在執行時讀，不能放進 repo）。現在改用自己從 rathena 產生的 `protocol/packet_lengths_20260219.txt`，不需要 `upstream/roBrowserLegacy/` 也能連線。

### 7.1 檔案與載入順序

- 格式：一行一個 `0xID 長度`，ID 用大寫四位十六進位，由小到大排；`-1` 是變長封包，總長度在 offset 2 的 uint16。開頭的 `#` 註解寫明 PACKETVER、rathena commit（`1c3305835acb7387463b9e1395c2b58082bc8a1b`）、產生器和各來源的筆數。
- 共 1,309 筆：packet_db 956、map 結構 484、login／char 結構 51、舊式列舉表頭 25、手寫封包 31，合併後去掉重複。
- `cmake --install` 會把檔案放在 `ro_client.exe`、`ro_connect_test.exe` 旁邊（根目錄 `CMakeLists.txt`）。
- 沒給 `--packet-lengths` 時，`ro::net::find_packet_lengths`（`ro_core/src/net.cpp`）依序在執行檔所在資料夾、往上三層、工作目錄找這個檔名，每一層也找 `protocol/` 底下。`--packet-lengths 檔案` 仍然可以指定別的表，roBrowser 的 `.js` 和 Hercules 的 `.h` 也讀得懂（`PacketLengths::load_text`）。
- 載入後再疊上 ro_core 的 `add_known_lengths()` 和各模組的 `add_lengths()`，衝突時內建的優先，這點沒變。

### 7.2 怎麼產生

```sh
python tools/datagen/gen_packet_lengths.py            # 寫回 protocol/packet_lengths_20260219.txt
python tools/datagen/gen_packet_lengths.py --check    # 只比對，過期就回 1
```

rathena 的長度要等編譯時才決定，所以產生器用 MSVC 對 rathena 的標頭編譯幾支小程式，`PACKETVER` 固定為 20260219。從 Developer 命令列執行，或讓程式用 vswhere 找 `vcvars64.bat`。`upstream/rathena` 找不到時改用 `<repo>/upstream/rathena`，也可以用 `--rathena` 指定。暫存檔放在 `build/packet_lengths_work/`，其中 `provenance.tsv` 記下每筆長度來自哪個來源。

1. packet_db：把 `clif_packetdb.hpp`、`clif_shuffle.hpp` 裡的 `packet()`、`parseable_packet()` 換成記錄函式，編譯後印出最後登記的長度，同時記下有沒有 parse 函式（有的話就是 client 送出的封包）。
2. 結構封包：對 `map/packets.hpp` 和 `common/packets.hpp` 各做一次。前處理後找出這個 PACKETVER 啟用的 `HEADER_x`，用 `sizeof(PACKET_x)` 當長度；結構裡有長度欄位（`packetLength`、`PacketLength`、`packetLen`、`packetSize`、`length`）的就記成 -1。
3. 舊式表頭：`packets_struct.hpp` 的 `enum packet_headers`，用 `clif.cpp` 實際送它時的結構大小。
4. 手寫封包：前處理 `clif.cpp`、`char_clif.cpp`、`loginclif.cpp`，找 `WFIFOW(fd,0) = 0x...`，長度取後面 `WFIFOSET` 或 `clif_send` 的數字；長度是算出來的而且 offset 2 有寫入時記成 -1。

合併順序：結構的大小優先於 packet_db，因為 packet_db 留著舊版的值（例如 0x01D7 在 packet_db 是 11，實際送出的結構是 15）；packet_db 再優先於手寫封包。

做法和合併規則照 rustnarok-client 的 `tools/packet-lengths`（`run.sh`、`gen.cpp`、`old_headers.py`、`raw_headers.py`，MIT），從 bash＋g++ 改寫成 Python＋MSVC。MSVC 的 `/EP` 輸出空白排法和 g++ 不同，所以第 4 步比對前會先拿掉標點兩旁的空白，但保留行首縮排，因為要靠第 0 欄的 `}` 判斷函式結尾。

對照：產生結果和 rustnarok-client 的 `src/net/packet_lengths_20250402.txt` 逐筆相同（1,309 筆，ID 和長度都一樣）。推論：rathena 在 20250402 到 20260219 之間沒有新增或改變會影響長度表的封包。

### 7.3 和 roBrowser 表的差異

roBrowser 的表 1,740 筆，新表 1,309 筆，有 874 個 ID 不一樣，全部列在 `protocol/packet_lengths_vs_robrowser.tsv`，每筆標一個類別：

| 類別 | 筆數 | 說明 | 對 client 的影響 |
| --- | --: | --- | --- |
| `robrowser_only` | 606 | 只有 roBrowser 有；rathena 20260219 不送也不收 | 沒有。收到這些 ID 時，兩邊都要靠內建長度才能處理 |
| `client_sends` | 76（兩邊長度不同 67、只有新表有 9） | rathena 有 parse 函式，是 client 送出的封包。大多是 `clif_shuffle.hpp` 的號碼，roBrowser 一律填 2；0x09AE（`CZ_REQ_APPLY_BARGAIN_SALE_ITEM`）是結構大小 20 對 19 | 沒有。長度表只用在切收到的封包 |
| `not_sent` | 191（兩邊長度不同 25、只有新表有 166） | 只有 rathena 的 packet_db 有，是舊版長度或保留號碼（0x02FA～0x035B、0x040C～0x0435 那幾段都是 -1）。20260219 改送別的號碼，例如角色資料用 0x0B6F 而不是 0x006D，單位出現用 0x09FE／0x09FF 而不是 0x01D8～0x022C | 沒有。rathena 不會送 |
| `length_field` | 1 | 0x09CA（技能地面單位）：rathena 用 packet_db 的長度 23 送出，並把這個數字寫在 offset 2（`clif.cpp` 的 `clif_getareachar_skillunit`）。roBrowser 記 -1，新表記 23 | 沒有。兩種讀法都切 23 bytes |

`not_sent` 這一類逐一確認過：用 `/DPACKETVER=20260219` 前處理後的 `clif.cpp` 裡，這些號碼只出現在 `packetdb_readdb()`，或只出現在別的 PACKETVER 才會走到的 `switch` 分支（0x08C7、0x099F）。

只有 roBrowser 有的 606 個 ID，也到前處理後的 rathena 原始碼裡找過。唯一有寫入的是 0x016D：`clif_guild_send_onlineinfo` 用 `packet_len(0x16d)` 當長度，但 20260219 的 packet_db 沒有這個 ID，長度是 0。推論：rathena 實際上什麼都沒送出。這個 PACKETVER 的公會上線狀態改用 0x01F2（`HEADER_ZC_UPDATE_CHARSTAT`）。

### 7.4 測試

| 測試 | 檢查什麼 |
| --- | --- |
| `ro_packet_lengths` | `check_packet_lengths.py table`：開頭有 PACKETVER、rathena commit、產生器；每行都是 `0xID 長度`；沒有重複的 ID；ID 由小到大；`protocol/packets.yaml` 的 23 個封包長度和表一致 |
| `ro_packet_lengths_vs_robrowser` | `check_packet_lengths.py robrowser`：和 roBrowser 表比，差異要和 `packet_lengths_vs_robrowser.tsv` 完全一樣，並印出各類別的筆數。找不到 `.js` 時回 77，ctest 記為略過（CI 的 checkout 沒有 `upstream/`） |
| `ro_packet_lengths_builtin` | `ro_client --list-handlers --check ... --table protocol/packet_lengths_20260219.txt`：ro_core 和 12 個模組（`online_dispatch.cpp` 的 `module_lengths`）內建的 552 個長度都要和表一致。唯一允許的例外是 0x0ADC（`ZC_CONFIG_NOTIFY4`，CompanionData 照 roBrowser 給 6）：rathena 這個版本沒有這個封包，所以表裡沒有，寫在 `packet_handlers_expected.txt` 的 `table 0x0adc` |

刻意改壞表格確認測試會失敗：表裡把 0x0087 多寫一行 13、0x0088 改成 11，三項測試都失敗，分別報出重複與順序錯誤、和 `packets.yaml` 不一致、和 roBrowser 差異清單不符、和 `add_known_lengths` 不一致。改回來後全部通過。

### 7.5 實測（2026-12-08）

- 乾淨的安裝資料夾：`cmake --install build --prefix <worktree>`，裡面只有程式、`zlib1.dll` 和 `packet_lengths_20260219.txt`。從這個資料夾當工作目錄執行 `ro_connect_test --user skilltest9 --password tester --stay 3`，搜尋範圍（`<worktree>` 往上三層與工作目錄）裡沒有任何 roBrowserLegacy。結果：`packet lengths: 1309 from <worktree>\packet_lengths_20260219.txt`，登入、選 SkillTest9、進入 prt_fild10 (205, 128)，3 秒內收到 37 種、115 個封包，沒有遇到表裡沒有的 ID。
- 有畫面的 client：同一個資料夾的 `ro_client.exe`，工作目錄 `<repo>`（為了讀 `assets/`），跑 `tools/mcp/scenarios/npc_links_case.py`。log 第一行是 `Packet lengths: 1309 from <worktree>\packet_lengths_20260219.txt`，之後登入、選角、進 prontera，和普隆德拉解說員、pay_arche 的禮品包裝員對話，再用 `@warp` 換圖，23 項全部通過（[npc-markup.md](ro-client-features/npc-markup.md) §5）。
