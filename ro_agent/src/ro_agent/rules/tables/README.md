# ro_agent/src/ro_agent/rules/tables

程式產生的數字表，不要手改。由 [`tools/datagen/build_agent_*.py`](../../../../../tools/datagen/README.md) 從 rAthena 的資料庫和遊戲檔案產生，每個檔由同名的 `*_table.py` 讀。

| 檔案 | 用途 |
| --- | --- |
| `grounds.json`、`worth.json`、`keep.json`、`food.json`、`plant.json` | 地圖和魔物；收購價和稀有度；存倉分組；食物；植物的掉落 |
| `gear.json`、`weapon.json`、`bow.json`、`arrow.json`、`quiver.json`、`card.json`、`refining.json` | 裝備、武器、弓、箭、箭筒、卡片、精煉 |
| `boost.json`、`effect.json`、`needs.json`、`unstorable.json` | 加速藥水；物品給的狀態；技能的需求；不能存倉的物品 |
| `map_names.json`、`warper.json`、`one_way.json`、`room.json`、`wide_portals.json` | 地圖名稱；免費傳送師的選單；單向的圖；分成房間的圖；寬傳點 |
| `__init__.py` | 讀檔 |

檢查有沒有過期：`python tools/datagen/check_agent_data.py`。
