# RoServer.Bootstrap/Login

帳號密碼的雜湊與驗證。放在 `Bootstrap` 是因為登入伺服器和資料庫模組都要用，而這兩個模組互不引用。

## 內容

- `PasswordHasher.cs` — PBKDF2-HMAC-SHA256，16 位元組鹽、32 位元組雜湊。`Hash` 建帳號時用（`RoServer.Modules.Persistence/AccountStore.cs`），`Verify` 登入時用（`RoServer.Modules.Network/Login/LoginServer.cs`），比對用固定時間比較。

## 怎麼修改

- 迭代次數不寫在這裡，由呼叫端傳入（設定鍵在 `ServerConfig.PasswordIterations`）。
- 改演算法或長度會讓既有帳號無法登入，要連同資料庫裡的帳號一起處理。
- 測試：`dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~M1Tests"`（真的 socket 登入，試密碼對和錯；需要 Docker）。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§4.3 三服務派發
