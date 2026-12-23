# ro_server/tests/RoServer.Protocol.Tests

`RoServer.Protocol` 封包編解碼的測試，對照三種來源：共用的測試向量、從 rAthena 錄的封包、client 的長度表。

## 內容

- `VectorTests.cs` — `protocol/packets.yaml` 的每個封包對 `protocol/vectors`：解碼 `.bin` 得到 `.json` 的值，再編碼回相同的 `.bin`。
- `GoldenTraceTests.cs` — `../golden/*.jsonl` 裡定義過的封包，解碼再編碼要得到相同的位元組。
- `LengthTableTests.cs` — 每個封包的長度要跟 `PACKETVER 20260219` client 的長度表相同；ro_server 自己的封包除外。
- `RepoPaths.cs` — 從測試的工作資料夾往上找 repo 裡的檔案。
- `RoServer.Protocol.Tests.csproj` — 專案檔。

## 怎麼修改

- 封包定義在 `protocol/packets.yaml`，C#、C++ 和測試向量都由 `tools/datagen/gen_packets.py` 產生，不要手改 `src/RoServer.Protocol/Generated/` 或 `protocol/vectors/`。改完定義後重新產生，再確認產生檔是最新的：`python tools/datagen/gen_packets.py --check`。
- 新封包不需要在這裡加測試，向量測試會自動涵蓋 `packets.yaml` 的每個封包。

```powershell
dotnet test ro_server/tests/RoServer.Protocol.Tests
```

## 相關文件

- [225 擴充手冊 §1](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增一個封包處理
- [258 ro_server 設計](../../../docs/2-dev/25-programs/258-ro-server-design.md)：里程碑 1「協定」
