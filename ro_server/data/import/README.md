# ro_server/data/import

ro_server 用來取代 rAthena `import` 資料夾的地方。rAthena 的 YAML 在 `Footer: Imports` 讀入 `db/import/*.yml`，conf 讀 `conf/import/*.txt`；ro_server 在同樣的位置改讀這裡的檔案，所以寫在這裡的設定會蓋過 rAthena 的值。

## 內容

- `conf/` — 伺服器數值：起點、起始道具、經驗倍率等（對應 `conf/import/`）。
- `db/` — 新增或覆寫的資料表：物品、商城、任務、戰場名稱（對應 `db/import/`）。
- `npc/` — ro_server 額外載入的 NPC 腳本（對應 `npc/import/`）。

## 從哪裡開始看

路徑對應寫在 `src/RoServer.Core/Data/RathenaYaml.cs` 的 `RathenaPaths.Resolve`。NPC 檔怎麼載入在 `src/RoServer.Scripting/Rathena/NpcFileList.cs` 的 `AddImport`。

## 怎麼修改

- 格式跟 rAthena 一樣。檔名要跟 rAthena 預期的 import 檔名相同才會被讀到，例如 `db/item_db.yml`、`conf/battle_conf.txt`。
- 沒有設定鍵可以改這個資料夾的位置。
- 改完要重啟伺服器。

## 相關文件

- [232 C# NPC 操作參考](../../../docs/2-dev/23-story/232-content-npc-howto.md)：「新資料：data/import」一節
- [102 ro_server 使用說明 §7.1](../../../docs/1-guide/102-ro-server-quickstart.md)
- [258 ro_server 設計 §5.4](../../../docs/2-dev/25-programs/258-ro-server-design.md)
