# RoServer.Core/Economy

商城、銀行、帳號點數，以及 marketshop、cashshop、barter 這幾種特殊 NPC 商店。一般 NPC 買賣、交易、倉庫在 `../Items/`。

## 內容

- `AccountPoints.cs` — 帳號上的商城點數、Kafra 點數和銀行存款。角色變數載入後直接讀寫腳本變數（`#CASHPOINTS` 等），跟腳本看到的是同一份。
- `CashShop.cs` — 商城和點數。
- `Bank.cs` — 銀行存提款。
- `EconomyWrite.cs` — 讓商城購買、銀行、成就獎勵走 `../Items/EconomyCommit.cs`，跟 zeny 和道具寫在同一筆交易；失敗時把 `EconomyCommit` 不知道的部分（點數、存款、成就）還原。
- `NpcShops.cs` — marketshop、cashshop NPC 的視窗、購買、關閉。
- `NpcMarket.cs` — marketshop 的限量庫存。
- `NpcBarter.cs` — `npc/barters.yml` 的交換商店、視窗、交換和庫存。

## 從哪裡開始看

先看 `../Items/EconomyCommit.cs` 的交易模型，再看 `EconomyWrite.cs` 怎麼用它。

## 怎麼修改

- 會改變道具、zeny、點數的動作一律當場寫資料庫，跟相關玩家放在同一筆交易，不能等自動存檔。照 `EconomyWrite.cs` 的方式包起來。
- 庫存的資料庫讀寫是 `RoServer.Modules.Persistence` 的 `NpcMarketStore`、`NpcBarterStore`，這裡只透過介面呼叫。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~BankTests|FullyQualifiedName~CashShopTests|FullyQualifiedName~BarterTests|FullyQualifiedName~EconomyCommitTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~NpcMarketShopTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~EconomyTests|FullyQualifiedName~BarterWireTests"
```

整合測試需要 Docker。

## 相關文件

- [258 ro_server 設計](../../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.7 經濟動作當場寫資料庫
- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§6.3 持久化與存檔策略
