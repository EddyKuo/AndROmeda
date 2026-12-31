# ro_agent/tests/unit/config

設定、範本，以及 `tools/datagen/build_agent_*.py` 產生的資料。

| 檔案 | 用途 |
| --- | --- |
| `conftest.py`、`rows.py`、`settings_folders.py` | 共用的準備；逐欄比對；設定資料夾 |
| `build_rules.json`、`skill_jobs.json`、`skill_kinds.json` | 檢查配點和技能用的規則 |
| `test_loader.py`、`test_yaml_reader.py`、`test_tree.py`、`test_book.py`、`test_schema.py`、`test_validate.py`、`test_compare.py` | 讀檔、合併、檢查 |
| `test_auto_use.py`、`test_shortcuts.py`、`test_own_styles.py`、`test_denied.py`、`test_party.py`、`test_one_map.py`、`test_maps.py`、`test_routes.py`、`test_options.py` | 每種寫法 |
| `test_builds.py`、`test_fights.py`、`test_gear_goals.py`、`test_food_settings.py`、`test_build_careers.py`、`test_career_scripts.py`、`test_presets.py`、`test_plans.py` | 配點、打法、裝備清單、職業腳本和範本 |
| `test_generated_data.py`、`test_ground_rows.py`、`test_job_quest_rows.py`、`test_agent_items.py`、`test_agent_numbers.py`、`test_listed_weapons.py`、`test_weapon_power.py`、`test_catalog_build.py`、`test_catalog_facts.py` | 產生的資料沒有過期、沒有漏欄位 |
| `test_names.py`、`test_job_names.py`、`test_spoken.py`、`test_in_force.py`、`test_config_listing.py`、`test_manual.py`、`test_reference.py`、`test_permission_needs.py` | 名稱、設定清單、說明檔、需要的權限 |
