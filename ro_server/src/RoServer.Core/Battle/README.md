# RoServer.Core/Battle

傷害計算和戰鬥規則（Renewal）：普攻、武器與魔法傷害公式、物品 bonus 對傷害的影響、死亡復活，以及 PvP、攻城、決鬥、戰場這些戰鬥場合。

## 內容

- 攻擊流程：`Combat.cs`（普攻請求、攻擊計時器、套用傷害）、`BattleUnits.cs`（把玩家能力值包成戰鬥用的單位）、`BattleContract.cs`（戰鬥各部分共用的型別）。
- 傷害公式：`WeaponAttack.cs`（普攻與武器技能）、`MagicAttack.cs`（魔法傷害與治癒量）、`MiscAttack.cs`（其他類傷害）、`SkillDamageAdjust.cs`（`skill_damage_db` 與地圖旗標的倍率）、`StatusDamage.cs`（狀態異常對傷害的影響）。
- 物品與反射：`MagicCardFix.cs`、`ItemDefense.cs`、`ItemDrain.cs`、`ItemVanish.cs`、`MagicReflect.cs`。
- 死亡與保護：`DeathRevive.cs`（死亡時的復活效果）、`WarpInvincibility.cs`（剛出現在地圖上的短暫無敵）。
- 戰鬥場合：`Pvp.cs`、`WoeBattle.cs`（攻城地圖和守護者的目標規則）、`Duels.cs`、`Battlegrounds.cs`、`BattlegroundQueue.cs`。

## 從哪裡開始看

`Combat.cs` → `WeaponAttack.cs` → `MagicAttack.cs`。技能傷害由 `../Skills/` 呼叫這裡的公式。

## 怎麼修改

- 公式以 rAthena 的 `battle.cpp` 為準，註解寫有對照的檔案和行號。數值跟 rAthena 不同時，先確認是不是故意的差異（見 426）。
- 新的物品 bonus 欄位宣告在 `../Data/BonusState.cs`，寫入在 `../Status/BonusPort.cs`，讀取放在這裡或 `../Skills/` 的公式裡。只寫入不讀取的 bonus 會被涵蓋表判為 `unread`。
- 亂數經過 `IBattleRandom`，測試用固定亂數核對傷害。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~PvpTests|FullyQualifiedName~WoeTests|FullyQualifiedName~DeathReviveAndReflectTests|FullyQualifiedName~SkillDamageAdjustTests|FullyQualifiedName~ItemBonusTests"
dotnet test ro_server/tests/RoServer.Integration.Tests --filter "FullyQualifiedName~CombatTests"
```

整合測試需要 Docker。

## 相關文件

- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§5.3 `World`、`Units`、`Battle`、`Skills`、`Status` 的關係
- [425 物品加成涵蓋表](../../../../docs/4-status/42-coverage/425-server-item-bonus-coverage.md)
- [426 ro_server 與上游 rAthena 差異分析](../../../../docs/4-status/42-coverage/426-rathena-diff.md)
