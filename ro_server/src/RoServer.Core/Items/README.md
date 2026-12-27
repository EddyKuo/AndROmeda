# RoServer.Core/Items

道具相關的一切：背包與容器、使用和裝備、倉庫、手推車、地上的道具、交易、擺攤、收購商店、信件、精煉、各種道具視窗，以及把經濟動作寫進資料庫的 `EconomyCommit`。

## 內容

### 背包、容器與存檔

| 檔案 | 實作的功能 |
| --- | --- |
| `InventoryItem.cs` | 容器裡的一疊道具：數量、鑑定、精煉、卡片、隨機屬性、品階、綁定 |
| `InventoryOps.cs` | 背包增減、穿脫裝備、疊加上限與負重檢查 |
| `Storage.cs` | 帳號倉庫（卡普拉倉庫）的開關、存入與取出 |
| `GuildStorage.cs` | 公會倉庫：同時只給一人使用、權限檢查、存取紀錄 |
| `Cart.cs` | 商人手推車的存取與換外觀 |
| `InventoryExpansion.cs` | 用擴充券增加背包格數 |
| `MergeItem.cs` | 把相同但分開放的道具合併成一疊 |
| `InsertCard.cs` | 插卡：列出能插這張卡的裝備，並把卡片放進空的卡槽 |
| `Rentals.cs` | 租用道具的到期提醒與收回 |
| `BrokenItems.cs` | 找出損壞的裝備並修理 |
| `ICharVariables.cs` | 讓 Core 讀寫永久角色變數的介面（例如輪盤點數） |
| `EconomyCommit.cs` | NPC 買賣、倉庫、交易在同一筆資料庫交易裡寫入，成功後才回覆玩家；介面是 `IEconomyStore` |
| `MarketStore.cs` | 手推車、擺攤、收購商店、信件的資料庫介面 |

### 使用、裝備與地上道具

| 檔案 | 實作的功能 |
| --- | --- |
| `ItemUsePort.cs` | 從背包使用道具，以及補血、解除異常等消耗品效果 |
| `ItemUseHooks.cs` | 讓外掛接管指定道具的使用 |
| `ItemScripts.cs` | 請腳本層執行道具腳本的介面 |
| `EquipRequest.cs` | 玩家要求穿脫裝備時的檢查 |
| `EquipScripts.cs` | 裝備與卡片的穿上、脫下腳本 |
| `FloorItems.cs` | 地上的道具：丟下、撿取、搶撿保護時間與消失 |
| `AutoLoot.cs` | `@autoloot`、`@alootid`、`@aloottype`：自動撿取的設定與執行 |
| `MobRewards.cs` | 魔物死亡後的經驗分配、MVP 獎勵與掉寶 |
| `LevelPenalty.cs` | 依等級差調整經驗值與掉寶率 |
| `SpecialItemBroadcast.cs` | 取得稀有道具時的全伺服器公告 |
| `ItemGroupGiving.cs` | 從道具群組抽獎並發給玩家 |

### 玩家交易與商店

| 檔案 | 實作的功能 |
| --- | --- |
| `Trade.cs` | 玩家對玩家的交易 |
| `Trade.Remote.cs` | 兩人在不同地圖時的交易（`@trade` 或有權限的群組） |
| `Vending.cs` | 商人擺攤：開店、瀏覽、購買與稅 |
| `BuyingStore.cs` | 收購商店：開店、賣給店主 |
| `Autotrade.cs` | `@autotrade` 離線擺攤，伺服器重開後也會恢復 |
| `SearchStore.cs` | 露天商店搜尋視窗 |
| `Mail.cs` | RODEX 信件：寄信、附件與 zeny、收取、退回、刪除 |
| `NpcShop.cs` | 一般 NPC 商店的買與賣；其他商店在 `../Economy/` |

### 精煉、附魔與其他道具視窗

| 檔案 | 實作的功能 |
| --- | --- |
| `Refine.cs` | 精煉視窗與精煉腳本指令，含失敗損壞與降級 |
| `EnchantGrade.cs` | 裝備品階提升視窗 |
| `ItemEnchant.cs` | 附魔視窗：隨機、指定、升級附魔與重置 |
| `ItemReform.cs` | 裝備改造視窗 |
| `Laphine.cs` | 拉芬合成與拉芬升級視窗 |
| `Roulette.cs` | 輪盤視窗：轉盤、領獎、金銀銅點數 |
| `Stylist.cs` | 造型師視窗：換髮型、髮色、衣服顏色與頭飾並扣費用 |
| `RandomOptions.cs` | 讀寫裝備上的隨機屬性 |
| `RandomOptionApply.cs` | 把隨機屬性群組套到一件道具上 |
| `ItemUiState.cs` | 每位玩家的道具視窗狀態（哪個視窗開著），是其他 `ItemUiState.*.cs` 的共用部分 |
| `ItemUiState.Enchant.cs`、`ItemUiState.Laphine.cs`、`ItemUiState.Reform.cs`、`ItemUiState.Roulette.cs` | 附魔與品階、拉芬、改造、輪盤各自的狀態欄位 |

### 顯示

| 檔案 | 實作的功能 |
| --- | --- |
| `ItemViews.cs` | 把道具轉成手推車、擺攤、收購、信件封包裡的格式 |
| `ItemLink.cs` | 聊天列裡可以點的道具連結 |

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
