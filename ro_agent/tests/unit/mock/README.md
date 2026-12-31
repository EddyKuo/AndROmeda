# ro_agent/tests/unit/mock

假的遊戲本身。它要和真的 client 一樣會拒絕，測試才有意義。

| 檔案 | 用途 |
| --- | --- |
| `test_mock.py`、`test_mock_fights.py`、`test_mock_smith.py` | 基本情境、整場戰鬥、精煉和插卡 |
| `test_refusals.py`、`test_strict_world.py` | 拒絕的用字和真的一樣；回應遲到或不來 |
