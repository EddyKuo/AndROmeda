# protocol/vectors

`packets.yaml` 裡每個封包的測試向量，每個封包兩個檔案：

- `<封包名>.bin`：完整的封包位元組。
- `<封包名>.json`：同一個封包的欄位值。

全部由 `python tools/datagen/gen_packets.py` 用它自己的 Python 編碼器產生，不要手改。`packets.yaml` 改了就重跑一次，新增封包時也會自動多出一組。

使用的測試有兩個：C++ 的 `ro_packets_gen`（`ro_core/tests/packets_gen_test.cpp`）和 C# 的 `VectorTests`（`ro_server/tests/RoServer.Protocol.Tests/`）。兩邊都檢查「解 `.bin` 得到 `.json` 的值，再編回去得到同樣的 `.bin`」。`python tools/datagen/gen_packets.py --check` 會檢查這些檔案是不是最新的。
