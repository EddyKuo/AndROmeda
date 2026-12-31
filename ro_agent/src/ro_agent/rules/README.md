# ro_agent/src/ro_agent/rules

遊戲的規則和數字。全部是純計算，不碰遊戲、不讀設定，所以測試和資料產生器也能用。名稱是 `*_table.py` 的檔案讀 [`tables/`](tables/README.md) 裡的 JSON。

| 檔案 | 用途 |
| --- | --- |
| `conditions.py`、`logic.py`、`resources.py`、`geometry.py` | 一條規則成不成立、三值邏輯、還剩多少可用、格子距離 |
| `names.py`、`job_names.py`、`status_names.py`、`map_names.py`、`map_names_table.py`、`error_words.py`、`permissions.py` | 名稱：物品和怪物、職業、狀態、地圖；檔案和連線錯誤的中文；權限 |
| `job_tree.py`、`job_forms.py`、`first_jobs.py`、`levels.py`、`roles.py` | 轉職的先後和等級；進階型態；一轉的公會；滿級；隊伍裡的角色 |
| `grounds.py`、`grounds_table.py`、`looters.py`、`one_a_blow.py`、`plant_table.py` | 一張地圖一小時的收入和危險；會撿東西的怪；一下只扣 1 HP 的植物和它們的掉落 |
| `gates.py`、`ways_out.py`、`far_star.py`、`one_way_table.py`、`room_table.py`、`wide_portals_table.py`、`pits.py` | 地圖怎麼進、怎麼出：要走傳點才到的圖、免費離開的地方、喵族的島、單向的圖、被牆隔開的房間、比看起來寬的傳點、踩到會死的洞 |
| `potions.py`、`boost_table.py`、`food.py`、`food_table.py`、`effects.py`、`effect_table.py` | 帶哪種藥水、加速藥水、撿到的食物、物品給的狀態 |
| `bag.py`、`keep_table.py`、`worth_table.py`、`unstorable_table.py`、`story_gear.py` | 負重；存倉和賣掉的分組；收購價；不能存倉的；只給一次的任務裝備 |
| `weapon_table.py`、`bow_table.py`、`gear_table.py`、`gear_fit.py`、`gear_styles.py`、`eden_gear.py` | 武器、弓和裝備的強度，誰能穿，每種打法用什麼 |
| `arrow_table.py`、`quiver_table.py`、`brewing.py`、`pharmacist.py` | 做箭、箭筒、配藥、艾爾貝塔的老藥師 |
| `refining.py`、`refining_table.py`、`card_table.py` | 精煉的成功率和花費；卡片 |
| `needs.py`、`needs_table.py`、`blasts.py` | 技能要的東西；王的範圍技能多遠 |
| `__init__.py` | 空的 |
