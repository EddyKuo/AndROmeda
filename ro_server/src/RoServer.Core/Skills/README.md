# RoServer.Core/Skills

技能。一個技能一個繼承 `SkillImpl` 的類別，依職業分檔（`<職業>Skills.cs`），共 120 個檔案，涵蓋初心者到四轉、擴充職業、生命體、傭兵、精靈、公會和魔物技能。施放流程、地面技能、技能樹這些共用部分也在這裡。

## 內容

- 共用骨架：`SkillImpl.cs`（基底類別 `SkillImpl`，以及 `StatusSkillImpl`、`WeaponSkillImpl`、`SplashSkillImpl`，和依編號查技能的 `SkillImpls`）、`SkillIds.cs`（`SKILL_*` 編號）。
- 施放流程：`UnitSkill.cs`（從 client 請求到技能生效）、`SkillAttack.cs`（技能攻擊和範圍工具）、`SkillTimers.cs`、`SkillItems.cs`（道具施放技能）、`SkillDummy.cs`。
- 地面技能：`SkillUnits.cs`、`SkillUnitBlocks.cs`、`CasterUnits.cs`（跟著施放者移動的技能單位）、`SkillUsave.cs`、`WallOfThornFire.cs`。
- 技能樹與製作：`SkillTree.cs`（技能點和轉職）、`ProduceMix.cs`、`WarpMenu.cs`。
- 狀態異常的技能部分：`SkillStatusHooks.cs`、`ThirdJobHooks.cs`、`ThirdJobHooks2.cs`、`ExpandedJobHooks.cs`、`TaekwonHooks.cs`、`NinjaGunHooks.cs`。
- 物品效果：`SkillItemBonus.cs`、`ItemAutoEffects.cs`。
- 外掛：`SkillHooks.cs`、`PluginSkillImpl.cs`，讓外掛的技能 Hook 排在內建實作前面。
- 各職業：`NoviceSkills.cs`、`SwordmanSkills.cs`、`KnightSkills.cs`、`RuneKnightSkills.cs`、`DragonKnightSkills.cs`……，另有 `HomunSkills.cs`、`MercenarySkills.cs`、`MonsterUnitSkills.cs`、`NpcAttackSkills.cs` 等。

## 從哪裡開始看

1. `SkillImpl.cs`：基底類別的虛擬方法（`CastEndDamageId`、`CastEndNoDamageId`、`CastEndPos2`、`CalculateSkillRatio`、各種 `Check*`）和 `SkillImpls` 的登記清單。
2. `UnitSkill.cs`：一次施放從開始詠唱到結束的流程，看它在哪裡呼叫這些虛擬方法。
3. 挑一個熟悉職業的 `<職業>Skills.cs` 看實際寫法。

## 怎麼修改

- 新技能：`SKILL_*` 編號不在 `SkillIds.cs` 就照 rAthena 的 `skill.hpp` 加上；在該職業檔寫一個 `SkillImpl`（或三種現成子類別之一）的類別，並在檔內的 `Register(Action<SkillImpl> add)` 加 `add(new ...())`。只覆寫跟共用流程不同的部分。
- 新的職業檔：在 `SkillImpl.cs` 的 `SkillImpls` 靜態建構子加一行 `<職業>Skills.Register(Add);`，沒登記的話施放時不會執行。
- 地面技能的 `UNT_*` 行為寫在 `SkillUnits.cs`。
- 技能資料（射程、消耗、詠唱時間等）由 `../Data/SkillDb.cs` 讀 rAthena 的 `db/skill_db.yml`（含 Renewal 與 import 檔），不寫死在這裡。
- 測試放在 `ro_server/tests/RoServer.Core.Tests/<職業>SkillTests.cs`，每個技能至少一個。`ConstantAuditTests` 會核對程式裡的技能和狀態編號跟 rAthena 是否一致。

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~SkillTests|FullyQualifiedName~ConstantAuditTests"
python3 ro_server/tools/gate/unit_coverage.py
```

改了地面技能時跑 `unit_coverage.py`，它會重新產生 424 涵蓋表（不要手改那份表）。實作範圍的變化記在 423。

## 相關文件

- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§6 新增一個技能、一種狀態或一項物品 bonus
- [423 技能涵蓋](../../../../docs/4-status/42-coverage/423-server-skills-coverage.md)
- [424 技能單元涵蓋表](../../../../docs/4-status/42-coverage/424-server-skill-units-coverage.md)
- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§5.3
