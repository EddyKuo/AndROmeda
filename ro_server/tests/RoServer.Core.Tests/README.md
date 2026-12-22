# ro_server/tests/RoServer.Core.Tests

`RoServer.Core` 遊戲規則的單元測試。不開連接埠、不用資料庫：地圖用手動時鐘，亂數可以指定，遊戲資料直接讀 rAthena 的檔案，預期值依 rAthena 的公式和資料推算，來源寫在各檔開頭的註解。

## 內容

根目錄約 200 個 `.cs` 檔，依主題命名：

- 地圖與世界：`MapActorTests`、`MapInstanceTests`、`PathSearchTests`、`EnterSequenceTests`、`WallClockTests` 等。
- 資料載入：`DataTests`、`JobDbTests`、`MobDbTests`、`MsgTableTests`、`CharConfTests`、`BattlegroundDbTests` 等。
- 能力值與狀態：`StatusGoldenTests`、`ItemBonus*Tests`、`ScDataTests`、`WeightStatusTests` 等。
- 技能：每個職業一檔（`WizardSkillTests`、`RuneKnightSkillTests`……），加上共同流程的 `Skill*Tests`。
- 經濟與社交：`EconomyCommitTests`、`MarketTests`、`BarterTests`、`GuildTests`、`GuildStorageTests`、`CastleTests`、`InstanceTests` 等。
- 實機跟 rAthena 比對找到的差異（`LiveCompare*Tests`、`LiveBatch*Tests`）和程式審查找到的問題（`CodeReview*Tests`），各檔開頭的註解寫了對應的紀錄。

子資料夾：

- `Battle/` — 普攻傷害和屬性、體型修正。
- `Companions/` — 生命體、傭兵和它們的技能。
- `ItemUi/` — 隨機屬性、輪盤、道具改造、拉菲涅合成。
- `Mobs/` — 魔物出生、AI、戰鬥、MVP 標記。
- `Parties/` — 隊伍、經驗與掉寶分配、隊伍副本。
- `Pets/` — 寵物。
- `Rewards/` — 經驗、掉寶、自動撿取、地上物品。

共用的輔助檔：

- `TestData.cs` — 從 `ro_server/rathena` 讀一次遊戲資料，給所有測試共用。
- `TestWait.cs` — 等其他執行緒完成某件事，不用固定的 sleep。
- `Mobs/MobEnv.cs`、`Rewards/RewardEnv.cs` — 魔物和獎勵測試用的地圖、時鐘、亂數和玩家。

## 從哪裡開始看

`MapActorTests.cs` 看地圖佇列和計時器怎麼在測試裡手動推進；`Mobs/MobEnv.cs` 看一個完整的測試環境怎麼搭。

## 怎麼修改

- 新技能、狀態或物品加成至少加一個測試，放進對應職業或主題的檔案。
- 用手動時鐘推進時間、用指定的亂數，不要依賴真實時間或隨機結果。
- 預期值要寫出依據（rAthena 的檔案和行號，或算式）。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~WizardSkillTests"
```

物品加成和地面技能的涵蓋表由 `tools/gate/bonus_coverage.py`、`unit_coverage.py` 產生，改了相關程式後重跑。

## 相關文件

- [225 擴充手冊 §6](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增技能、狀態、物品加成
- [423 技能涵蓋](../../../docs/4-status/42-coverage/423-server-skills-coverage.md)
- [222 系統架構 §8](../../../docs/2-dev/22-server/222-architecture.md)
