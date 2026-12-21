# 213 封包表與產生的編解碼

封包格式只寫在 `protocol/packets.yaml` 一個地方。`tools/datagen/gen_packets.py` 依表產生 C++ 和 C# 兩份編解碼，還有一套兩邊共用的測試資料。改封包只改表，兩邊就會一起變。

```mermaid
flowchart LR
    Y["protocol/packets.yaml"] --> G["gen_packets.py"]
    G --> A["ro_core：packets_gen.hpp／.cpp"]
    G --> B["ro_server：Packets.g.cs"]
    G --> V["protocol/vectors/*.bin、*.json"]
    V --> T1["ctest ro_packets_gen"]
    V --> T2["C# VectorTests"]
```

## 1. 檔案

| 檔案 | 內容 |
| --- | --- |
| `protocol/packets.yaml` | 封包表。每個封包有名稱、號碼、方向、哪台 server、長度、rAthena 出處、欄位 |
| `tools/datagen/gen_packets.py` | 產生器。加 `--check` 只比對，產生的檔案過期就回 1 |
| `ro_core/include/ro/packets_gen.hpp`、`ro_core/src/packets_gen.cpp` | 產生的 C++，不要手改。每個封包一個 struct，加上 `gen::encode()`、`gen::decode()`、`gen::decode_as<T>()` 和長度表 `gen::packets` |
| `ro_server/src/RoServer.Protocol/Generated/Packets.g.cs` | 產生的 C#，不要手改 |
| `protocol/vectors/` | 每個封包一份 `.bin`（位元組）和 `.json`（欄位值），由產生器自己的 Python 編碼器寫出 |
| `ro_core/src/packets_gen_io.hpp` | 產生的 C++ 用的讀寫工具：little-endian 整數、NUL 結尾字串、網路序 IP、rAthena 的 `WBUFPOS`／`WBUFPOS2` 座標 |
| `ro_core/tests/packets_gen_test.cpp` | ctest `ro_packets_gen`，見 §4 |
| `protocol/packet_lengths_20260219.txt` | client 用的封包長度表，從 rAthena 產生，見 §7 |
| `tools/datagen/gen_packet_lengths.py` | 長度表的產生器（要 MSVC），見 §7 |

欄位型別：

| 寫法 | 內容 |
| --- | --- |
| `u8` `u16` `u32` `i16` `i32` `i64` | little-endian 整數 |
| `str N` | 補 0 到 N bytes 的文字，最多寫 N－1 bytes |
| `ip` | 網路序的 IPv4 |
| `pos`、`pos2` | 3 bytes 的座標加方向、6 bytes 的起點加終點 |
| `bytes N` | 原始位元組 |
| `text`、`list STRUCT` | 一直到封包結尾，只能放在變長封包的最後一欄 |
| `text 欄位`、`list STRUCT 欄位` | 長度或筆數寫在前面的某個整數欄位，可以放在封包中間。那個整數由編碼器自己填 |
| 整數欄位加 `bits: [a:1, b:1, rest:30]` | 位元欄位，低位在前，寬度加起來要等於整數大小 |

封包可以另外標三種屬性：`id: none`（整包沒有號碼）、`layout_of: 名稱`（同一個號碼的另一種排法）、`custom: ro_server`（本專案自己的封包，見 [226](../22-server/226-custom-packets.md)）。變長封包 offset 2 的長度欄位由產生器寫，表裡不列。

產生器會先檢查表本身，下面任何一種情況都會停下來，不產生檔案：

- struct 的欄位加起來不等於宣告的大小
- 定長封包的欄位加起來不等於宣告的長度
- 一直到結尾的 `text`／`list` 不在變長封包的最後一欄
- 封包號碼重複

## 2. 目前收錄的封包

636 個封包、82 個結構（2026-12-22），`PACKETVER` 20260219，對照 rAthena `1c3305835`。

| Server | client 送出 | server 送出 |
| --- | --: | --: |
| login | 1 | 2 |
| char | 8 | 15 |
| map | 219 | 391 |

封包號碼取 `clif_packetdb.hpp` 加上 `clif_shuffle.hpp` 之後最後登記的那個，後登記的會蓋掉先登記的。

client 端的 `ro_core/src/protocol.cpp` 還有手寫的 `encode_*`／`decode_*`。用到產生結構的那些，只負責在產生的結構和 client 自己的型別之間轉換。

定長封包要收滿宣告的長度才會解。`PacketReader` 會先按長度表切出完整封包，所以連線時不受影響。

## 3. 加一個封包

1. 在 `protocol/packets.yaml` 加一筆。`source` 寫 rAthena 的檔案和行號；號碼用目標 `PACKETVER` 最後登記的那個（[M1B 封包表](../../5-research/53-server/535-m1b-packets-20260219.md)）。
2. 執行 `python tools/datagen/gen_packets.py`。C++、C# 和 `protocol/vectors/` 會一起更新。
3. 對照 rAthena 的 struct 檢查新產生的 `.bin`。產生器、C++ 和 C# 都讀同一張表，表寫錯的話三邊會一起錯，測試不會發現。最可靠的做法是從 rAthena 錄一個真的封包來比。
4. `protocol.hpp` 已經有手寫版時，先確認手寫版能通過同一組向量，再把函式內容改成呼叫 `gen::`。
5. 跑 `ctest --test-dir build -C Release -R ro_packets_gen` 和 `dotnet test ro_server/tests/RoServer.Protocol.Tests -c Release`。

## 4. 測試

| 測試 | 檢查什麼 |
| --- | --- |
| `ro_packets_gen` | ① `protocol.hpp` 的公開函式和共用向量一致；② 每個 `.bin` 解開再編回去，位元組相同；③ 太短、被截斷、超過長度的輸入會被拒絕；④ 表和 `protocol.hpp` 的號碼、`add_known_lengths()` 的長度一致 |
| `ro_packets_gen_fresh` | 產生的檔案和表一致（`gen_packets.py --check`） |
| C# `VectorTests` | 用同一批向量檢查 C# 的編解碼 |
| `ro_render_no_send` | `ro_client/src/render/` 裡沒有送封包的呼叫，見 §5 |

## 5. 繪製階段不送封包

視窗點擊產生的指令先放進佇列，由 `ClientApp::send_window_commands()` 送出。`frame()` 在 `handle_events()` 之後、開始繪製之前呼叫它，所以同一格畫面裡的點擊會在同一格送出，畫圖的程式只管畫圖。

`tools/testing/check_render_no_send.py`（ctest `ro_render_no_send`）掃描 `ro_client/src/render/`，出現 `send_typed`、`->send(`、`encode_*(`、`take_replay(`、`take_commands(` 這類呼叫就失敗。

## 6. 容易出錯的地方

| 現象 | 原因 |
| --- | --- |
| 收到某個封包後，後面全部亂掉或斷線 | 長度表裡那個號碼的長度不對，或沒有收錄 |
| 號碼在 rAthena 標頭裡查得到，但 server 不理 | 查到的是舊登記，後面被 `clif_shuffle.hpp` 蓋掉 |
| 兩邊測試都過，實際連線欄位卻錯位 | 表寫錯。照 §3 第 3 步拿真的封包比對 |
| `ro_packets_gen_fresh` 失敗 | 改了表沒有重跑產生器，或手改了產生的檔案 |

## 7. 封包長度表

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
| `ro_packet_lengths` | `check_packet_lengths.py table`：開頭有 PACKETVER、rathena commit、產生器；每行都是 `0xID 長度`；沒有重複的 ID；ID 由小到大；`protocol/packets.yaml` 的封包長度和表一致 |
| `ro_packet_lengths_vs_robrowser` | `check_packet_lengths.py robrowser`：和 roBrowser 表比，差異要和 `packet_lengths_vs_robrowser.tsv` 完全一樣，並印出各類別的筆數。找不到 `.js` 時回 77，ctest 記為略過（CI 的 checkout 沒有 `upstream/`） |
| `ro_packet_lengths_builtin` | `ro_client --list-handlers --check ... --table protocol/packet_lengths_20260219.txt`：ro_core 和 14 個模組（`online_dispatch.cpp` 的 `module_lengths`）內建的長度都要和表一致。唯一允許的例外是 0x0ADC（`ZC_CONFIG_NOTIFY4`，CompanionData 照 roBrowser 給 6）：rathena 這個版本沒有這個封包，所以表裡沒有，寫在 `packet_handlers_expected.txt` 的 `table 0x0adc` |

[回開發索引](../README.md)
