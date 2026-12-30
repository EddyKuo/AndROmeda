# docs/3-features/32-skills

`ro_client` 技能與特效的說明，編號 321～329：施放流程、特效、角色動作、技能說明和冷卻顯示。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 321 | [技能施放流程](321-skill-flow.md) | 傷害數字、施法姿勢、狀態圖示 |
| 322 | [技能特效](322-skill-fx.md) | 特效畫不出來的根因與全表掃描 |
| 323 | [FUNC／PRIM／TRAIL 特效](323-fx-func.md) | 這三類特效列的實作 |
| 324 | [程式繪製的技能效果](324-fx-procedural.md) | 沒有特效檔的技能怎麼畫 |
| 325 | [技能與攻擊的角色動作](325-skill-motion.md) | 停格、動作速度、受擊與死亡時間 |
| 326 | [技能說明](326-skill-description.md) | 還沒學的技能與快捷列上的技能 |
| 327 | [冷卻扇形](327-cooldown-fan.md) | 技能與物品圖示上的冷卻效果 |
| 328 | [喝藥水的特效與打死魔物後的血條](328-item-use-effects.md) | 物品特效與血條 |
| 329 | [傷害數字](329-damage-numbers.md) | 普攻、暴擊、連擊、Miss、補血 |

- `326-skill-tree-check.tsv`：326 的檢查結果，每個職業可學的技能有沒有出現在技能視窗的分頁上。

![技能特效](../../images/skills_effect.jpg)

## 從哪裡開始看

先看 321 的施放流程，特效畫不出來時看 322。

## 怎麼修改

功能改了就更新對應文件的做法和實測紀錄。新文件用這個小分類的下一個編號，標題以編號開頭，並加進 [3 功能說明](../README.md) 的表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [tools/testing](../../../tools/testing/README.md)：技能實測與特效掃描腳本
