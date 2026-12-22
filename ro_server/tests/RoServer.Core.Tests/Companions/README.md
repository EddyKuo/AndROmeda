# ro_server/tests/RoServer.Core.Tests/Companions

生命體和傭兵的測試：規則、技能、狀態，用手動時鐘。預期值參考 rAthena 的資料表（`homunculus_db.yml`、`exp_homun.yml`、`mercenary_db.yml`）和公式，出處寫在各檔開頭。

## 內容

- `CompanionTests.cs` — 生命體與傭兵的基本規則和 AI。
- `HomunSkillTests.cs` — 生命體技能樹與技能。
- `HomunSSkillTests.cs` — 生命體 S 的技能和生命體身上的狀態。
- `HomunTimeTests.cs` — 主人身上的 `SC_HOMUN_TIME`。
- `MercenarySkillTests.cs` — 傭兵技能。

## 怎麼修改

生命體或傭兵的新規則、新技能就在這裡加測試。要跟真的伺服器連線測的，放 `RoServer.Integration.Tests`（例如 `MercenarySkillWireTests`）。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~RoServer.Core.Tests.Companions"
```
