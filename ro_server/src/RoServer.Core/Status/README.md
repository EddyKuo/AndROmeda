# RoServer.Core/Status

角色的數值和身上的狀態：能力值計算（Renewal）、狀態異常的開始、計時與結束、物品 bonus、經驗與升級、自然回復、能力點分配，以及登出後要保存的狀態。

## 內容

- 能力值：`StatusCalcPort.cs`（整合職業、裝備、卡片、精煉、隨機屬性、附魔、狀態異常，算出最終能力值）、`StatusNotify.cs`（重算並通知 client 有變的數值）、`StatPoints.cs`、`ScriptStats.cs`、`ApPort.cs`（四轉的 AP）。
- 狀態異常：`StatusChange.cs`（`Sc` 編號、`StatusChanges` 容器、開始／計時／結束）、`StatusChangeCalc.cs`（狀態對能力值的影響）、`StatusDisabled.cs`、`StatusMapChange.cs`、`ScDisplay.cs`、`ScData.cs`（登出保存）。
- 物品 bonus：`BonusPort.cs`（`bonus`～`bonus5` 寫入哪個欄位）、`AutoBonus.cs`、`BonusScripts.cs`（`bonus_script`）、`ItemCombos.cs`。
- 經驗與其他：`Experience.cs`（經驗、升級、死亡懲罰）、`NaturalHeal.cs`、`WeightStatus.cs`、`Manner.cs`、`Jail.cs`、`DieCounter.cs`、`BossMapInfo.cs`、`PlayerCommands.cs`（GM 指令和腳本對玩家的治療、復活、改等級）、`PlayerParamsPort.cs`。

## 從哪裡開始看

`StatusCalcPort.cs` → `StatusChange.cs` → `StatusChangeCalc.cs` → `BonusPort.cs`。

## 怎麼修改

- 新狀態：程式要指名時，在 `StatusChange.cs` 的 `Sc` 加上 rAthena `status.hpp` 的 `SC_*` 數值；開始時的 `val1`～`val4`、週期效果、結束清理寫在 `StatusChange`。只靠 `db/status.yml` 的 `Icon`、`States`、`Flags` 就夠的狀態不用另外寫程式。影響能力值的寫在 `StatusChangeCalc.cs`。
- 登出是否保存由 `ScData.Capture` 依 `db/status.yml` 的旗標決定，不要繞過 `StatusDb`。
- 新物品 bonus：在 `BonusPort.cs` 對應的 `switch` 寫入欄位，欄位宣告在 `../Data/BonusState.cs`，再到實際用到的公式（本資料夾、`../Battle/`、`../Skills/`）讀取。之後跑 `bonus_coverage.py` 重新產生 425 涵蓋表，不要手改那份表。
- `ConstantAuditTests` 會核對程式裡的 `SC_*` 和狀態圖示編號跟 rAthena 是否一致。
- 測試：

```bash
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~StatusGoldenTests|FullyQualifiedName~ItemBonusTests|FullyQualifiedName~BonusCoverageTests|FullyQualifiedName~ScDataTests|FullyQualifiedName~NaturalHealTests|FullyQualifiedName~ConstantAuditTests"
python3 ro_server/tools/gate/bonus_coverage.py
```

## 相關文件

- [225 擴充手冊](../../../../docs/2-dev/22-server/225-how-to-extend.md)：§6 B 新增一種狀態、§6 C 新增一項物品 bonus
- [425 物品加成涵蓋表](../../../../docs/4-status/42-coverage/425-server-item-bonus-coverage.md)
- [222 系統架構](../../../../docs/2-dev/22-server/222-architecture.md)：§5.3
