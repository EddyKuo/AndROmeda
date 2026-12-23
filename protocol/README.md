# protocol

client 和 server 共用的封包定義，以 PACKETVER 20260219 為準。C++（`ro_core`）和 C#（`ro_server`）的封包編解碼都由這裡的 `packets.yaml` 產生。

## 內容

- `packets.yaml`：封包的名稱、編號、長度、方向和欄位，目前 636 個，涵蓋登入、角色、地圖三個伺服器。欄位型別的寫法在檔案開頭。
- `packet_lengths_20260219.txt`：rAthena 在這個 PACKETVER 用的封包長度，一行一個 `0xID 長度`，`-1` 是變動長度。由 `tools/datagen/gen_packet_lengths.py` 產生，`ro_client`、`ro_connect_test`、`ro_server` 都會讀。
- `packet_lengths_vs_robrowser.tsv`：上面那份長度表和 roBrowserLegacy 長度表的每一筆差異，以及差異的種類。
- `diff_rules.yaml`：比對兩個 server 封包紀錄時的規則，由 `ro_server/tools/RoServer.Diff/diff_run.py` 讀取。每條規則都寫了理由。
- `vectors/`：每個封包的測試向量（`*.bin`、`*.json`），見 [vectors/README.md](vectors/README.md)。

## 從哪裡開始看

先讀 `packets.yaml` 開頭的格式說明，再看 [213 封包表與產生的編解碼](../docs/2-dev/21-client/213-packet-table.md)。

## 怎麼修改

- 改封包：只改 `packets.yaml`，再執行 `python tools/datagen/gen_packets.py`。它會重寫 `ro_core/include/ro/packets_gen.hpp`、`ro_core/src/packets_gen.cpp`、`ro_server/src/RoServer.Protocol/Generated/Packets.g.cs` 和 `vectors/`。這些產物不要手改。之後重新建置 client 和 server。
- 確認產物是最新的：`python tools/datagen/gen_packets.py --check`，`ctest` 的 `ro_packets_gen_fresh` 也會檢查。
- 重新產生長度表：`python tools/datagen/gen_packet_lengths.py`，需要 MSVC。加 `--check` 只比對不寫檔。
- 長度表和 `packets.yaml` 的一致性、和 roBrowserLegacy 的差異是否都已登記，由 `tools/testing/check_packet_lengths.py` 檢查（`ctest` 的 `ro_packet_lengths`、`ro_packet_lengths_vs_robrowser`）。新的差異要加進 `packet_lengths_vs_robrowser.tsv`。
- `ro_server` 自己的封包在 `packets.yaml` 標 `custom: ro_server`，說明見 [226](../docs/2-dev/22-server/226-custom-packets.md)。

## 相關文件

- [213 封包表與產生的編解碼](../docs/2-dev/21-client/213-packet-table.md)
- [257 資料產生器 §3.7](../docs/2-dev/25-programs/257-data-generators-design.md)
- [535 M1B 封包表](../docs/5-research/53-server/535-m1b-packets-20260219.md)
