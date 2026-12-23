# RoServer.Core/Social

玩家之間的組織和關係：隊伍、好友、聊天室、公會（含同盟、城堡、守護者、公會倉庫）、氏族、婚姻與領養、名聲排行。rAthena 把這些分在 map server 和 char server 兩邊，這裡合在同一個程式裡。

## 內容

### 隊伍、好友與聊天室

| 檔案 | 實作的功能 |
| --- | --- |
| `SocialHub.cs` | 隊伍與好友清單的集中處 |
| `SocialState.cs` | 玩家身上的隊伍、邀請、好友與聊天室狀態 |
| `Party.cs` | 隊伍與隊員的資料 |
| `PartyService.cs` | 隊伍規則：建立、邀請、退出、踢人、換隊長、分配設定、隊伍頻道、位置與 HP 同步 |
| `PartyRewards.cs` | 隊伍平分經驗與撿取道具 |
| `FriendService.cs` | 好友的加入、刪除與上下線通知 |
| `NoAsk.cs` | `@noask`：自動拒絕交易與邀請 |
| `ChatRooms.cs` | 聊天室的建立、進出、踢人、換房主，以及 NPC 的等待室 |
| `ISocialStore.cs` | 隊伍與好友的存檔介面 |

### 公會與公會城

| 檔案 | 實作的功能 |
| --- | --- |
| `Guild.cs` | 公會、成員、職位的資料 |
| `GuildService.cs` | 公會服務的主體：載入與儲存、經驗、成員上下線 |
| `GuildService.Members.cs` | 建立、邀請、退出、除名、職位、公告、徽章、換會長、公會技能、公會頻道、解散 |
| `GuildService.Alliance.cs` | 同盟與敵對 |
| `GuildService.Storage.cs` | 公會倉庫的載入與保管 |
| `GuildService.Castles.cs` | 公會城資料、佔領、攻城戰開關與旗幟 |
| `GuildService.CastlePackets.cs` | 公會視窗裡的城堡清單與付費傳送 |
| `GuildService.Guardians.cs` | 公會城的守護者與華麗金屬 |
| `GuildCastle.cs` | 執行中的一座公會城 |
| `GuildRequests.cs` | 處理 client 送來的公會封包 |
| `GuildPackets.cs` | 組出送給 client 的公會封包 |
| `IGuildStore.cs` | 公會與公會城的存檔介面 |

### 氏族、家庭與名聲

| 檔案 | 實作的功能 |
| --- | --- |
| `ClanService.cs` | 氏族：加入、離開、氏族頻道、同盟與人數 |
| `Family.cs` | 結婚、離婚、收養與條件檢查 |
| `Fame.cs` | 增加名聲點數，以及上榜者的加成 |
| `FameLists.cs` | 鐵匠、鍊金術師、跆拳三種排行榜的前 10 名 |

存檔介面由 `RoServer.Modules.Persistence` 實作。

## 從哪裡開始看

隊伍：`Party.cs` → `PartyService.cs`。公會：`Guild.cs` → `GuildService.cs` → `GuildService.Members.cs`。

## 怎麼修改

- 這些系統牽涉不同地圖上的玩家，服務放在 `GameWorld` 底下，自己管執行緒安全（各有自己的鎖），不在某張地圖的佇列上。要改地圖上的玩家時用 `Post` 排回那張地圖，不能讓一張地圖等另一張。
- 送給 client 的公會封包集中在 `GuildPackets.cs` 和 `GuildService.CastlePackets.cs`，收進來的請求由 `RoServer.Modules.Network` 的路由交給 `GuildRequests.cs`。
- 資料庫的讀寫只透過 `IGuildStore`、`ISocialStore`。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~GuildTests|FullyQualifiedName~CastleTests|FullyQualifiedName~FameTests|FullyQualifiedName~WoeTests"
dotnet test ro_server/tests/RoServer.GameApi.Tests --filter "FullyQualifiedName~SocialApiTests|FullyQualifiedName~GuildApiTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~SocialTests|FullyQualifiedName~GuildWireTests"
```

整合測試需要 Docker。

## 相關文件

- [258 ro_server 設計](../../../../docs/2-dev/25-programs/258-ro-server-design.md)：里程碑 9 社交與大型系統
- [223 API 設計](../../../../docs/2-dev/22-server/223-api-design.md)：`ISocialApi`、`IGuildApi`、`ICastleApi`
