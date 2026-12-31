# ro_agent/tests/unit/engine

引擎的迴圈，以及打怪時的判斷。

| 檔案 | 用途 |
| --- | --- |
| `engine_fakes.py`、`fight_fakes.py` | 做假畫面和假隊伍的工具 |
| `test_engine_*.py` | 迴圈：控制器、順序、控制權、規則、代碼、重播、回城的零件 |
| `test_fight_*.py` | 打王、照顧裝備和坐騎、逃命、隊伍 |
| `test_comeback.py`、`test_setbacks.py`、`test_rests.py`、`test_stop_codes.py`、`test_after_a_pause.py`、`test_kept.py` | 停下後自己接著做；每個停止代碼；失敗後再試；重開也記得 |
| `test_until.py`、`test_ticket_book.py`、`test_only_what_went_out.py`、`test_windows.py`、`test_item_args.py` | 記憶的期限、動作票據、沒關的倉庫、指定背包裡的哪一疊 |
| `test_low_hp_first.py`、`test_mend.py`、`test_party_part.py`、`test_out_of_sight.py`、`test_step_back.py`、`test_walled_in.py`、`test_behind_a_wall.py`、`test_pits.py`、`test_rooms.py`、`test_roaming.py` | 先保命、補血、隊伍裡的角色、躲王、後退、被困住、隔著牆、地洞、房間、沒見過的地圖 |
| `test_needs.py`、`test_next_skill.py`、`test_thrift.py`、`test_wasted_casts.py`、`test_where_it_will_be.py`、`test_spent_on_the_way.py`、`test_auto_use_play.py`、`test_plants.py`、`test_refining.py`、`test_map_names.py` | 技能條件、SP、打空的地面技能、`auto_use`、藥草、精煉、地圖名稱 |
| `test_fire_wizard.py`、`test_mage_close.py`、`test_monk_opens.py`、`test_spell_fist.py`、`test_mild_wind.py`、`test_hatred.py`、`test_hiding.py`、`test_steal.py` | 單一職業的打法 |
