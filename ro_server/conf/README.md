# ro_server/conf

伺服器設定。`ro_server` 不加 `--config` 時讀這裡的 `ro_server.json`。

## 內容

- `ro_server.json` — 連接埠、資料庫連線字串、每個帳號的角色格數（30）和倉庫可放的道具種類上限（32767）。連接埠和連線字串跟程式預設值相同，列出來方便修改；其他沒寫的鍵用預設值。

## 怎麼修改

- 預設值定義在 `src/RoServer.Bootstrap/ServerConfig.cs`。沒寫的鍵用預設值，不認得的鍵會被忽略，不會提醒。
- 檔案可以寫 `//` 註解，鍵名不分大小寫，最後一個項目後面不能有逗號。
- 檔案裡的相對路徑從 `ro_server/` 算起。
- 改完要重啟伺服器。
- 要同時跑另一份設定（例如測試用的資料庫），另存一個檔，啟動時加 `--config 檔案路徑`。
- 遊戲數值（經驗倍率、起始道具、起點）不在這裡，在 `../data/import/conf/`。
- 新增設定鍵時，同時更新 [109 §3](../../docs/1-guide/109-server-command-line-reference.md) 的表格。

## 相關文件

- [102 ro_server 使用說明 §7](../../docs/1-guide/102-ro-server-quickstart.md)：常改的欄位
- [109 伺服器命令列參考 §3](../../docs/1-guide/109-server-command-line-reference.md)：全部的鍵、預設值和範圍
