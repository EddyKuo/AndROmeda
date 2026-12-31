# ro_agent/tests/ui

終端機視窗和遊戲面板。

| 檔案 | 用途 |
| --- | --- |
| `ui_demo.py`、`ui_fakes.py` | 跑了一小時的假資料；記得別人問過什麼的假控制器 |
| `test_ui_start.py`、`test_ui_dashboard.py`、`test_ui_panels.py`、`test_ui_client_panel.py` | 開始選單、視窗、文字輸出、遊戲裡的面板 |
| `test_ui_news.py`、`test_ui_digest.py`、`test_ui_draw.py`、`test_ui_cells.py`、`test_ui_text.py` | 剛發生的事、紀錄、圖形、字寬、過濾文字 |
| `test_ui_runner.py`、`test_ui_stuck_terminal.py` | 執行迴圈；終端機暫時不收字時不能卡住 |
