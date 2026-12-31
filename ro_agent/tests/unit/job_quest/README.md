# ro_agent/tests/unit/job_quest

做任務。大多在假的世界裡把資料檔從第一句話走到最後。

| 檔案 | 用途 |
| --- | --- |
| `course_world.py`、`quest_world.py`、`scholar_world.py`、`juno_world.py`、`exam_papers.py`、`exam_papers.json` | 假的世界和考卷 |
| `test_every_quest.py`、`test_job_quest_data.py`、`test_quest_files.py`、`test_quest_options.py`、`test_choice.py` | 每個標成 `ready` 的任務都走一遍；資料檔的欄位；選哪個任務 |
| `test_eden_quests.py`、`test_exp_quests.py`、`test_story_quests.py`、`test_lessons.py` | 伊甸園、討伐、劇情、教技能的任務 |
| `test_alchemist.py`、`test_assassin.py`、`test_bard.py`、`test_blacksmith.py`、`test_crusader.py`、`test_dancer.py`、`test_gunslinger.py`、`test_hunter_quest.py`、`test_monk.py`、`test_priest.py`、`test_rogue.py`、`test_sage.py`、`test_wizard.py` | 二轉和從初學者轉的職業 |
| `test_rebirth.py`、`test_valhalla.py`、`test_bank.py`、`test_bare.py` | 轉生：清空背包、錢存銀行、進階二轉 |
| `test_ranger.py`、`test_rune_knight.py`、`test_sura.py`、`test_third_b.py`、`test_third_quests.py`、`test_wanderer.py` | 三轉 |
| `test_dialog.py`、`test_way.py`、`test_doors.py`、`test_step_in.py`、`test_beside.py`、`test_roams.py`、`test_silent.py`、`test_using.py`、`test_wear.py`、`test_cipher.py`、`test_maze.py`、`test_tour.py`、`test_own_party.py` | 單一種步驟：對話、走路、開門、密碼、迷宮、副本 |
| `test_gather.py`、`test_pieces.py`、`test_exchange.py`、`test_made.py`、`test_materials_kept.py`、`test_holy_water.py` | 材料和裝備 |
