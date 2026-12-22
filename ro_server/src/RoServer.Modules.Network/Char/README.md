# RoServer.Modules.Network/Char

選角伺服器：收登入票證、送角色清單、建立角色、刪除角色（預約、確認、取消）、選角後發 map 票證。

## 內容

- `CharServer.cs` — `HandleAsync` 的 `switch (id)` 處理 `CH_ENTER`、`CH_CHARLIST_REQ`、`CH_SELECT_CHAR`、`CH_MAKE_CHAR`、`CH_DELETE_CHAR3_RESERVED`、`CH_DELETE_CHAR3`、`CH_DELETE_CHAR3_CANCEL` 和 ping。驗票前只接受 `CH_ENTER`。

## 怎麼修改

- 對 `CH_ENTER` 的第一個回應是 4 位元組的帳號編號，沒有封包編號；之後的角色清單封包順序以 `ro_server/tests/golden/rathena-login-tester.jsonl` 為準。
- 角色上限、刪除等待時間等來自設定（`ServerConfig.MaxCharacters`、`char_conf.txt`），不要寫死。
- 新封包在 `switch (id)` 加 `case`，資料庫存取只透過 `ICharStore`。
- 測試：`dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~M1Tests|FullyQualifiedName~LoginOrderWireTests"`（需要 Docker）。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§4.3 三服務派發、§4.4 循序圖
