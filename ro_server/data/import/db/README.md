# ro_server/data/import/db

新增或覆寫的遊戲資料表，取代 rAthena 的 `db/import/`。rAthena 的 YAML 在 `Footer: Imports` 讀 import 檔，ro_server 在那一步改讀這裡的同名檔案；同一個 `Id` 的資料會蓋掉 rAthena 原本那筆，只會改到有寫出來的欄位。

## 內容

- `item_db.yml` — ro_server 自己的物品，目前是範例 C# NPC（`src/RoServer.Content/Npcs/PronteraGreeter.cs`）送的 990001。
- `item_cash.yml` — 商城（client 的 `/cashshop`）的分頁、物品和點數價格。rAthena 自己的 `db/item_cash.yml` 是空的，會匯入這個檔。
- `skill_db.yml` — 改 rAthena 原有技能的數值。目前只有一項：瞬間移動（`AL_TELEPORT`）不用 SP，侍祭和戴克瑞米卡片的人都適用。
- `quest_db.yml` — ro_server 自己的任務編號，給 `src/RoServer.Content/Npcs/BioloJobQuest.cs` 用。
- `instance_db.yml` — ro_server 自己的副本，目前是無限之塔試煉（9001），給 `../npc/tower_trial_tw.txt` 用。
- `battleground_db.yml` — 只把戰場 Id 3 的名稱改成 twRO client 送來的名稱，報名時才查得到。

## 怎麼修改

- 格式照 rAthena 的 YAML，`Header` 的 `Type` 和 `Version` 要跟 rAthena 對應的表相同。各檔開頭的註解寫了格式說明在 rAthena 哪個檔。
- 新物品用 rAthena 沒用過的 `Id`；用已有的 `Id` 會蓋掉原本那筆。twRO client 的物品表沒有新物品的名稱和圖示。
- 讀檔用嚴格 UTF-8，遇到不是 UTF-8 的位元組會丟例外。
- 改完要重啟伺服器。資料表的讀取測試在 `tests/RoServer.Core.Tests`，例如 `BattlegroundDbTests`：

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~BattlegroundDbTests"
```

## 相關文件

- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)：「新資料：data/import」一節
- [105 測試商店](../../../../docs/1-guide/105-test-shops.md)：商城清單
- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)
