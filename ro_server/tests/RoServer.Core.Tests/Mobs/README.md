# ro_server/tests/RoServer.Core.Tests/Mobs

魔物的測試：出生、AI、普攻戰鬥、MVP 相關的通知。大多用 `MobEnv` 的手動時鐘和固定種子的亂數。

## 內容

- `MobEnv.cs` — 共用環境：60x60 的空地、手動時鐘、固定種子的亂數、rAthena 的遊戲資料、會記錄封包的假玩家、手動放的魔物。
- `MobTests.cs` — 出生、AI 判斷、普攻戰鬥。
- `MobHardAiScheduleTests.cs` — 空地圖時哪些魔物在哪個時間點思考。
- `DynamicMobsTests.cs` — 第一個玩家進地圖才生魔物、最後一個離開後移除。
- `ConvexMirrorTests.cs` — 凸面鏡的 MVP 位置通知。
- `BossMarksTests.cs` — ro_server 自己加的小地圖 MVP／小王標記，跟 rAthena 刻意不同。
- `ReviewFixMobTests.cs` — 延遲傷害、剛出生時的 AI、MVP 傷害計算的回歸測試。

## 怎麼修改

新的魔物測試用 `MobEnv` 搭環境，時間用時鐘推進。魔物技能的測試在根目錄的 `MobSkillTests.cs`、`MobSummonTests.cs`。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Mobs"
```

## 相關文件

- [426 和 rAthena 的差異](../../../../docs/4-status/42-coverage/426-rathena-diff.md)：小地圖標記為什麼不同
