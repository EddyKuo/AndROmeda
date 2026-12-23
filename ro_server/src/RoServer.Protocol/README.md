# RoServer.Protocol

`PACKETVER 20260219` 的封包編解碼。最底層的專案，不引用任何自己的專案，伺服器、測試工具（`ro_proxy`、`ro_diff`、`ro_bot`）都用它。

## 內容

- `Generated/` — 由 `protocol/packets.yaml` 產生的封包類別，不手改。
- `PacketIo.cs` — `IPacket`、`PacketReader`、`PacketWriter`（little-endian 整數、補 NUL 的固定長文字、網路位元組序 IP、3／6 位元組壓縮座標 `Pos`／`Pos2`）、`ProtocolException`。
- `PacketLengths.cs` — 讀 `protocol/packet_lengths_20260219.txt`，再用 `packets.yaml` 的定義覆蓋，得到「封包編號 → 長度」表，用來切 TCP 串流；`-1` 是變動長度，offset 2 是 `u16` 總長。
- `PacketJson.cs` — 把任意封包解成 JSON，給 proxy 的紀錄檔和 MCP 共用同一種格式。
- `PacketTrace.cs` — MCP 的 `packet_stream`、`trace_mark`、`trace_export`。
- `RoServer.Protocol.csproj` — 專案檔，沒有任何引用。

## 從哪裡開始看

`PacketIo.cs` → `Generated/Packets.g.cs` 裡任一個封包類別（`Encode`、`Decode`）→ `PacketLengths.cs`。

## 怎麼修改

- 新增或修改封包：改 `protocol/packets.yaml`，執行 `python tools/datagen/gen_packets.py`。它會同時更新 `Generated/Packets.g.cs`、C++ 的 `ro_core` 封包程式和 `protocol/vectors/` 的測試向量。
- 長度表要涵蓋所有封包，不能只列用到的；它由 `tools/datagen/gen_packet_lengths.py` 產生，`packets.yaml` 的長度要跟它一致。
- 測試：

```bash
python3 tools/datagen/gen_packets.py --check
dotnet test ro_server/tests/RoServer.Protocol.Tests
```

`VectorTests` 檢查每個封包編碼解碼來回一致，`GoldenTraceTests` 用錄下來的真實封包檢查，`LengthTableTests` 檢查長度表。

## 相關文件

- [222 系統架構](../../../docs/2-dev/22-server/222-architecture.md)：§4.1 協定與封包來源
- [223 API 設計](../../../docs/2-dev/22-server/223-api-design.md)：C. 網路協定 API
- [225 擴充手冊](../../../docs/2-dev/22-server/225-how-to-extend.md)：§1 新增一個封包處理
- [226 ro_server 自己的封包](../../../docs/2-dev/22-server/226-custom-packets.md)
