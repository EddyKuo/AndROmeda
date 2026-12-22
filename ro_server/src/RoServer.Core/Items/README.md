# RoServer.Core/Items

道具相關的一切：背包與容器、使用和裝備、倉庫、手推車、地上的道具、交易、擺攤、收購商店、信件、精煉、各種道具視窗，以及把經濟動作寫進資料庫的 `EconomyCommit`。

## 內容

- 經濟交易：`EconomyCommit.cs`（`IEconomyStore`，一次動作的所有玩家寫在同一筆交易）、`MarketStore.cs`（手推車、擺攤、收購、信件的資料庫介面）。
- 背包與容器：`InventoryItem.cs`、`InventoryOps.cs`、`Storage.cs`（帳號倉庫）、`GuildStorage.cs`、`Cart.cs`、`InventoryExpansion.cs`、`MergeItem.cs`、`Rentals.cs`、`BrokenItems.cs`。
- 使用與裝備：`ItemUsePort.cs`、`ItemUseHooks.cs`（外掛接管道具使用）、`ItemScripts.cs`、`EquipRequest.cs`、`EquipScripts.cs`。
- 地上與掉落：`FloorItems.cs`、`AutoLoot.cs`、`MobRewards.cs`（經驗分配、MVP 獎勵、掉寶）、`SpecialItemBroadcast.cs`、`LevelPenalty.cs`。
- 玩家之間：`Trade.cs`、`Trade.Remote.cs`（不同地圖的交易）、`Vending.cs`、`BuyingStore.cs`、`Autotrade.cs`、`SearchStore.cs`、`Mail.cs`。
- NPC 商店：`NpcShop.cs`（一般買賣），特殊商店在 `../Economy/`。
- 道具視窗：`Refine.cs`、`ItemEnchant.cs`、`EnchantGrade.cs`、`ItemReform.cs`、`Laphine.cs`、`Roulette.cs`、`Stylist.cs`、`RandomOptions.cs`、`RandomOptionApply.cs`，各視窗的玩家狀態在 `ItemUiState.*.cs`。
- 其他：`ItemViews.cs`（道具送給 client 的格式）、`ItemLink.cs`、`ItemGroupGiving.cs`、`ICharVariables.cs`（Core 讀寫永久角色變數的介面）。

## 從哪裡開始看

`InventoryItem.cs` → `InventoryOps.cs` → `EconomyCommit.cs` 檔頭的說明 → `Trade.cs`。

## 怎麼修改

- 改變道具或 zeny 的動作（NPC 買賣、倉庫、交易、擺攤、信件）要經過 `EconomyCommit`：在地圖佇列上先改記憶體，要送的封包先扣住，寫入成功才送出，失敗就還原。不要只改記憶體等自動存檔。
- 背包操作在玩家所在的地圖佇列上執行。不同地圖的玩家之間（`Trade.Remote.cs`）先在各自的佇列上拍快照（`IEconomySnapshot`），再一起寫入。
- 道具都在資料庫的 `item` 表，用 container 區分背包、倉庫、公會倉庫等；新的容器種類要同時改 `RoServer.Modules.Persistence` 的讀寫。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~EconomyCommitTests|FullyQualifiedName~MarketTests|FullyQualifiedName~GuildStorageTests|FullyQualifiedName~EnchantTests|FullyQualifiedName~AutotradeTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~InventoryTests|FullyQualifiedName~CrossMapTradeTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~EconomyTests|FullyQualifiedName~SaveRaceTests|FullyQualifiedName~MarketWireTests"
```

整合測試需要 Docker。

## 相關文件

- [258 ro_server 設計](../../../../docs/2-dev/25-programs/258-ro-server-design.md)：§5.7 經濟動作當場寫資料庫、§5.8 資料表設計
- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§6.3 持久化與存檔策略
