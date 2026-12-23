# ro_server/tests/RoServer.Core.Tests/Parties

隊伍相關的測試（`RoServer.Core/Social`、`Instances`），預期值參考 rAthena `party.cpp`、`mob.cpp` 的行為，出處寫在各檔開頭。

## 內容

- `PartyTests.cs` — 隊伍、經驗均分、掉寶分配、好友、聊天室。
- `PartyInstanceTests.cs` — 隊伍和副本，以及腳本指令背後的隊伍操作。
- `PartyBoundAndLockTests.cs` — 隊伍綁定道具、禁止改隊伍的地圖、邀請順序，以及寫信時收到交易邀請怎麼回覆。

## 怎麼修改

隊伍規則的新測試放這裡。需要兩個真實連線的流程放 `RoServer.Integration.Tests`（例如 `SocialTests`）。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Parties"
```
