# ro_agent/src/ro_agent/engine

讓一次執行順利跑下去：收命令、看畫面、結清送出的動作、決定、最多送一個動作。這裡不知道怎麼打怪，那是 [behavior](../behavior/README.md) 的事。

| 檔案 | 用途 |
| --- | --- |
| `controller.py` | 主迴圈 |
| `ports.py`、`types.py`、`events.py` | 各部分之間的介面、共用的型別、當作證據的事件 |
| `ticket_book.py` | 每個送出的動作後來怎麼了，付過的錢不會再送一次 |
| `command_bus.py`、`profile_swap.py` | 視窗、遊戲面板和程式自己下的命令；換設定 |
| `state_store.py`、`resume.py`、`comeback.py` | 什麼情況要停手、停下後等什麼、怎麼自己接著做 |
| `clock.py`、`leader.py` | 時鐘；隊長是誰、在哪裡 |
| `play.py`、`progress.py`、`stats.py`、`view.py` | 一輪走到哪裡、經過幾分鐘、帶回什麼，整理成畫面要的資料 |
| `status.py`、`words.py`、`reasons.py`、`host_words.py` | 執行狀態和停下的原因；給玩家看的中文；把遊戲回的代碼換成中文 |
| `recorder.py` | 不錄影時用的空記錄器 |
| `__init__.py` | 空的 |
