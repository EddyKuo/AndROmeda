# ro_client/src/skills

技能在 client 端的部分：施放前走到射程內、技能封包帶來的數字與訊息、命中時機、角色動作、取消詠唱、冷卻、狀態圖示，以及簡單的生命體 AI。傷害和成敗由伺服器決定。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `skill_reach.hpp` | 技能超出射程時先走到哪一格；射程算法和伺服器一致（直線距離減 0.1 再取整數） |
| `skill_flow.*` | 技能封包帶來的傷害與治療數字（顏色、多段顯示；動作在 `world/damage_number.*`）、施法姿勢、失敗訊息 |
| `skill_hit_effects.*` | 施放、命中前、命中時的特效各在什麼時候播，以及弓的普通攻擊時機 |
| `skill_action.*`、`skill_action_table.inc` | 單位用技能命中時播的動作；後者是產生檔，每個技能一列 |
| `cast_cancel.*` | 詠唱被打斷時，移除施法圈、鎖定框等還在播的效果 |
| `cooldowns.*` | 記錄技能和物品的冷卻，算出圖示上深色扇形要遮多少 |
| `status_icons.*` | 畫面右上的狀態圖示：排列位置、剩餘時間的扇形、滑鼠停留時的說明 |
| `homun_ai.*` | client 端的簡單生命體 AI，決定何時攻擊、追哪個目標，預設關 |

封包處理在 `../net/online_skills.cpp`，動作時間軸在 `../world/actor_motion.*`。

## 怎麼修改

- `skill_action_table.inc` 由 `tools/datagen/gen_skill_action.py` 產生，不要手改；改產生器後重新執行。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 相關 CTest：`ro_skill_reach_test`、`ro_skill_flow_test`、`ro_skill_hit_effects_test`、`ro_skill_polish_test`、`ro_skill_motion_test`、`ro_cooldowns_test`、`ro_gameplay_fix_test`（`homun_ai`）。
- 對單位、對地面、對自己、失敗四種情況都要連線各試一次。

```powershell
ctest --test-dir build -C Release -R "^ro_(skill|cooldowns)"
```

## 相關文件

- [321 技能施放流程、傷害數字與狀態圖示位置](../../../docs/3-features/32-skills/321-skill-flow.md)
- [325 技能與攻擊的角色動作](../../../docs/3-features/32-skills/325-skill-motion.md)
- [327 冷卻扇形](../../../docs/3-features/32-skills/327-cooldown-fan.md)
- [253 ro_client 設計 §4.7](../../../docs/2-dev/25-programs/253-ro-client-design.md)
