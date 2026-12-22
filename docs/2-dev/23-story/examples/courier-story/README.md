# docs/2-dev/23-story/examples/courier-story

「失蹤的信差」：普隆德拉的衛兵隊長請玩家去南門外找信差，打倒 5 隻波利後回去報告領獎。進度存在角色變數 `CN_CourierStage`（0 沒接、1 去找信差、2 打波利、3 回報、4 完成），任務編號 900001。

| 檔案 | 內容 | 複製到 |
| --- | --- | --- |
| `CourierStory.cs` | 兩個 NPC（衛兵隊長、迷路的信差）的對話和所有分支，用 `RoServer.Content` 的 `ContentNpc` 與 `Talk` 寫成 | `ro_server/src/RoServer.Content/Npcs/` |
| `quest_db.yml` | 伺服器的任務定義（rAthena `QUEST_DB` 格式） | `ro_server/data/import/db/` |
| `CourierStoryTests.cs` | 用真的連線點 NPC，檢查拒絕時進度不變、每一步進度正確、獎勵只給一次 | `ro_server/tests/RoServer.Integration.Tests/` |
| `quest_db.tsv` | client 任務視窗用的一列 | 內容加到 `build/quest_db.tsv` 最後 |

複製好之後跑測試：

```sh
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~CourierStoryTests"
```

改對話只要重新 `dotnet build ro_server/src/RoServer.Content`，server 會換上新的；改 `quest_db.yml` 要重開 server。`build/quest_db.tsv` 重新產生後要再加一次那一列。逐步說明見 [231 §3](../../231-adding-story-quests.md)，`Talk` 的操作見 [232](../../232-content-npc-howto.md)。
