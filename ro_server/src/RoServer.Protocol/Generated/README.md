# RoServer.Protocol/Generated

產生出來的封包程式，不要手改。

## 內容

- `Packets.g.cs` — 由 `tools/datagen/gen_packets.py` 讀 `protocol/packets.yaml` 產生。每個封包和子結構一個 `public sealed class`（共 718 個），有 `Encode()` 和 `Decode()`；檔尾是 `PacketTable`（`All` 清單和 `Decoders` 字典）。類別名稱是封包名稱轉成 PascalCase，例如 `CZ_ENTER2` → `CzEnter2`。

## 怎麼修改

改 `protocol/packets.yaml`，然後重新產生：

```bash
python3 tools/datagen/gen_packets.py
python3 tools/datagen/gen_packets.py --check
dotnet test ro_server/tests/RoServer.Protocol.Tests
```

同一次產生也會更新 C++ 端的封包程式和 `protocol/vectors/`，要一起提交。手改這個檔，閘門 `G0`（`gen_packets.py --check`）會失敗。

## 相關文件

- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§1 新增一個封包處理
