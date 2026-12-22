# RoServer.Modules.Network/Login

登入伺服器：收 `CA_LOGIN`，驗證帳號密碼和帳號狀態，通過就發登入票證並回 `AC_ACCEPT_LOGIN`（帶 char server 的位址和連接埠），否則回 `AC_REFUSE_LOGIN`。

## 內容

- `LoginServer.cs` — `HandleAsync` 的 `switch (id)` 處理 `CA_LOGIN`；`0x0204`、`0x0200` 忽略；其他封包直接斷線。拒絕代碼（`UnregisteredId`、`IncorrectPassword`、`Expired`、`Rejected`、`Banned`）跟 rAthena 相同。

## 怎麼修改

- 密碼驗證用 `RoServer.Bootstrap/Login/PasswordHasher.cs`，帳號查詢只透過 `IAccountStore`。
- 票證由 `../AuthRegistry.cs` 發出，30 秒內在 char server 用掉一次就失效。
- 測試：`dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~M1Tests|FullyQualifiedName~LoginOrderWireTests|FullyQualifiedName~AuthRegistryTests"`（需要 Docker）。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§4.3 三服務派發
- [102 ro_server 使用說明](../../../../docs/1-guide/102-ro-server-quickstart.md)：建立帳號
