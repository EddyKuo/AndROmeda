# ro_agent/src/ro_agent/behavior/job_quest

做任務。步驟寫在資料檔（[job_quests](../../../../job_quests/README.md)、[eden_quests](../../../../eden_quests/README.md)、[story_quests](../../../../story_quests/README.md)），這裡是照著做的程式。

| 檔案 | 用途 |
| --- | --- |
| `run.py`、`choice.py`、`state.py`、`progress.py` | 輪到任務時做什麼；這一刻做哪個任務；記得的事；做到第幾步 |
| `chains.py`、`lessons.py`、`untaught.py`、`offers.py` | 伊甸園和劇情的連續任務；教技能的任務；還缺哪個技能；可以重做的討伐任務划不划算 |
| `dialog.py`、`way.py`、`using.py`、`wear.py`、`bare.py`、`leave.py`、`cast.py` | 對話和選項；走到 NPC；用任務道具；先穿上什麼；先全部脫下存倉；放下坐騎和手推車；在指定地點放技能 |
| `gather.py`、`pieces.py`、`exchange.py`、`forging.py`、`gems.py`、`smash.py` | 收集材料；打裝備清單上的東西；用代幣換；自己打造；會放技能的任務道具；打破箱子 |
| `readiness.py`、`rewards.py` | 裝備夠不夠過試煉；課程送的裝備有沒有比較好 |
| `arena.py`、`floor.py`、`course.py`、`dance.py`、`errand.py`、`harvest.py`、`seek.py`、`ranger.py`、`tour.py` | 試煉：有陷阱的場地、安全的格子、一路打過去、照拍子站格子、依序做完一串事、撿東西、找出名字不同的那隻、遊俠的三個考試、整個副本 |
| `cipher.py`、`race.py`、`beset.py`、`own_party.py` | 三位數的密碼鎖；毀葛的賽跑下注；路上被圍時停下來打；開副本要的單人隊伍 |
| `__init__.py` | 空的 |
