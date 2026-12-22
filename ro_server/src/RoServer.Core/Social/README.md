# RoServer.Core/Social

玩家之間的組織和關係：隊伍、好友、聊天室、公會（含同盟、城堡、守護者、公會倉庫）、氏族、婚姻與領養、名聲排行。rAthena 把這些分在 map server 和 char server 兩邊，這裡合在同一個程式裡。

## 內容

- 世界層級：`SocialHub.cs`（隊伍和好友清單的集中處）、`SocialState.cs`（玩家身上的邀請、隊伍、聊天室狀態）。
- 隊伍與好友：`Party.cs`、`PartyService.cs`、`PartyRewards.cs`（經驗和掉寶分配）、`FriendService.cs`、`NoAsk.cs`（`@noask` 的拒絕）。
- 聊天室：`ChatRooms.cs`。
- 公會：`Guild.cs`（公會資料）、`GuildService.cs` 和 partial 檔 `GuildService.Members.cs`、`.Alliance.cs`、`.Storage.cs`、`.Castles.cs`、`.CastlePackets.cs`、`.Guardians.cs`；`GuildRequests.cs`（client 的公會請求）、`GuildPackets.cs`、`GuildCastle.cs`。
- 氏族、家庭、名聲：`ClanService.cs`、`Family.cs`、`Fame.cs`、`FameLists.cs`。
- 儲存介面：`IGuildStore.cs`、`ISocialStore.cs`，由 `RoServer.Modules.Persistence` 實作。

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
