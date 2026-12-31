# ro_agent/tests/unit/live

接真的遊戲時的控制器，用假的 client 測。

| 檔案 | 用途 |
| --- | --- |
| `conftest.py`、`live_fakes.py` | 共用的準備；照測試說的顯示畫面的 client |
| `test_live_controller.py`、`test_watch.py` | 進地圖、開始、統計；存檔後重新讀 `設定.yaml` |
