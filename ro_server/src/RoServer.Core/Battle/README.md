# RoServer.Core/Battle

傷害計算和戰鬥規則（Renewal）：普攻、武器與魔法傷害公式、物品 bonus 對傷害的影響、死亡復活，以及 PvP、攻城、決鬥、戰場這些戰鬥場合。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `Combat.cs` | 普攻：攻擊請求、攻速計時、命中後延遲扣血、死亡 |
| `BattleUnits.cs` | 把玩家的能力值包成計算用的戰鬥單位 |
| `BattleContract.cs` | 戰鬥各部分共用的型別 |
| `WeaponAttack.cs` | 普攻與武器技能的傷害、命中、迴避、爆擊與武器類被動加成 |
| `MagicAttack.cs` | 魔法技能傷害與治癒量 |
| `MiscAttack.cs` | 不屬於物理或魔法的傷害（陷阱、獵鷹等） |
| `MagicCardFix.cs` | 裝備與卡片對魔法傷害的加減 |
| `SkillDamageAdjust.cs` | 依技能傷害表與地圖旗標調整單一技能的傷害 |
| `StatusDamage.cs` | 狀態異常對傷害的增減與格擋 |
| `ItemDefense.cs` | 裝備讓物理、魔法或其他傷害減免或無效 |
| `ItemDrain.cs` | 裝備攻擊時吸取 HP、SP |
| `ItemVanish.cs` | 裝備攻擊時讓目標依比例損失 HP、SP |
| `MagicReflect.cs` | 把單體魔法反射給施放者 |
| `DeathRevive.cs` | 死亡當下自動復活的狀態（凱易哲、終極犧牲） |
| `WarpInvincibility.cs` | 換地圖後短暫的無敵時間 |
| `Pvp.cs` | PvP 地圖的屬性、排名、積分與重生 |
| `WoeBattle.cs` | 攻城戰地圖上的目標與傷害規則：守護者、華麗金屬、同盟 |
| `Duels.cs` | `@duel` 決鬥：邀請、接受、離開，只能打同場的人 |
| `Battlegrounds.cs` | 戰場隊伍：建立、加入、計分、重生點、隊伍頻道與小地圖 |
| `BattlegroundQueue.cs` | 戰場報名佇列：個人、隊伍、公會報名，等待視窗與開場 |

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
