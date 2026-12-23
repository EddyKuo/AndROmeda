# RoServer.Core/Status

角色的數值和身上的狀態：能力值計算（Renewal）、狀態異常的開始、計時與結束、物品 bonus、經驗與升級、自然回復、能力點分配，以及登出後要保存的狀態。

## 內容

### 能力值

| 檔案 | 實作的功能 |
| --- | --- |
| `StatusCalcPort.cs` | 把職業、裝備、卡片、精煉、隨機屬性、附魔、被動技能與狀態異常合起來，算出最終能力值 |
| `StatusNotify.cs` | 重算能力值，只把有變的數值通知 client |
| `StatPoints.cs` | 用素質點與特性點加點 |
| `ScriptStats.cs` | 腳本加素質的指令，以及查詢加點所需點數 |
| `ApPort.cs` | 四轉的 AP：上限、增加、消耗 |
| `PlayerParamsPort.cs` | 腳本 `readparam` 能讀的角色參數 |

### 狀態異常

| 檔案 | 實作的功能 |
| --- | --- |
| `StatusChange.cs` | 狀態異常的編號、抗性計算、開始、計時與結束 |
| `StatusChangeCalc.cs` | 各狀態對能力值的加減 |
| `StatusDisabled.cs` | 哪些地圖類型不能有某些狀態 |
| `StatusMapChange.cs` | 換地圖時要解除的狀態 |
| `ScDisplay.cs` | 讓後來看到的人也看得到的狀態外觀 |
| `ScData.cs` | 登出時保存、登入時恢復的狀態 |
| `WeightStatus.cs` | 負重達 70% 與 90% 時的超重狀態 |
| `Manner.cs` | 禁言 |
| `Jail.cs` | 監獄：關入、剩餘時間與釋放 |
| `BossMapInfo.cs` | 凸面鏡：在小地圖上標出 MVP 的位置與重生時間 |

### 道具加成

| 檔案 | 實作的功能 |
| --- | --- |
| `BonusPort.cs` | `bonus`～`bonus5` 各自加到哪個欄位 |
| `AutoBonus.cs` | `autobonus` 系列：攻擊、被打、用技能時機率觸發的限時加成 |
| `BonusScripts.cs` | `bonus_script`：掛在玩家身上、有時限的加成腳本 |
| `ItemCombos.cs` | 判斷身上湊齊哪些套裝 |

### 經驗、回復與指令

| 檔案 | 實作的功能 |
| --- | --- |
| `Experience.cs` | 取得經驗、升級、死亡扣經驗 |
| `DieCounter.cs` | 角色死亡次數 |
| `NaturalHeal.cs` | HP 與 SP 自然回復，含坐下與回復技能 |
| `PlayerCommands.cs` | GM 指令與腳本對玩家的治療、殺死、復活、改等級、改素質與重置 |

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
