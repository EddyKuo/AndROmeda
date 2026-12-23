# protocol/vectors

`packets.yaml` 裡每個封包的測試向量，讓 C++ 和 C# 的編解碼用同一份資料檢查。目前 636 個封包，共 1,272 個檔案。

## 內容

每個封包兩個檔案，檔名就是 `packets.yaml` 裡的封包名：

- `*.bin`：完整的封包位元組，包含開頭的封包編號；變動長度的封包還有長度欄。`HC_ACCOUNT_ID` 沒有封包編號，只有 4 個位元組的帳號 ID。
- `*.json`：同一個封包的欄位值，鍵是 `packets.yaml` 的欄位名，依字母排序。

封包名的字首表示誰送給誰：

| 字首 | 方向 |
| --- | --- |
| `CA_`、`AC_` | client 送登入伺服器、登入伺服器送 client |
| `CH_`、`HC_` | client 送角色伺服器、角色伺服器送 client |
| `CZ_`、`ZC_` | client 送地圖伺服器、地圖伺服器送 client |
| `SC_` | 伺服器送 client，例如踢下線通知 `SC_NOTIFY_BAN` |

`PING` 沒有字首，是角色伺服器連線的保持連線封包。`ZC_ROSERVER_*` 是 `ro_server` 自己的封包，rAthena 沒有。

## 怎麼產生

`python tools/datagen/gen_packets.py` 用它自己的 Python 編碼器寫出全部檔案，跟產生的 C++、C# 程式互相獨立。欄位值由封包編號依固定規則算出，不是真實的遊戲資料，清單一律放兩筆。同樣的 `packets.yaml` 每次產生的位元組都相同。

`packets.yaml` 改了就重跑一次，新增封包時會自動多出一組。這裡的檔案不要手改；從 `packets.yaml` 刪掉或改名的封包，舊檔案要自己刪除。

## 誰在用

| 測試 | 檢查什麼 |
| --- | --- |
| C++ `ro_packets_gen`（`ro_core/tests/packets_gen_test.cpp`） | 每個 `.bin` 解開再編回得到相同位元組；`protocol.hpp` 的函式對上 `.json` 的欄位值 |
| C# `VectorTests`（`ro_server/tests/RoServer.Protocol.Tests/`） | 解 `.bin` 得到 `.json` 的值，再編回同樣的 `.bin` |
| `ro_packets_gen_fresh`（`gen_packets.py --check`） | 這些檔案和 `packets.yaml` 同步 |

## 相關文件

- [213 封包表與產生的編解碼](../../docs/2-dev/21-client/213-packet-table.md)
