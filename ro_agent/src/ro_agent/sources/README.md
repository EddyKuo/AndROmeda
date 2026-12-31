# ro_agent/src/ro_agent/sources

引擎看到的畫面從哪裡來、動作送到哪裡去。三種可以互換：真的遊戲、假的遊戲、錄影。

| 檔案 | 用途 |
| --- | --- |
| `live.py`、`live_sink.py` | 真的遊戲：讀畫面；送動作，每個只送一次 |
| `replay.py` | 重播錄影，只比對決定，碰不到遊戲 |
| `mock.py`、`mock_world.py`、`mock_scenarios.py` | 假的遊戲、它的小世界和四個基本情境 |
| `mock_town.py`、`mock_trips.py`、`mock_smith.py`、`mock_fights.py`、`mock_boss.py`、`mock_party.py`、`mock_upkeep.py` | 其他情境：城鎮、回城、精煉和插卡、戰鬥、王、隊伍、寵物和手推車 |
| `__init__.py` | 空的 |
