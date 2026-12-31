# ro_agent/src/ro_agent/ui

終端機視窗（用 Textual 寫）和遊戲裡的面板。這裡只讀引擎給的資料、送命令，不做決定。

| 檔案 | 用途 |
| --- | --- |
| `start.py`、`banner.py` | 「開始」選單和標題 |
| `dashboard.py`、`pages.py`、`widgets.py`、`style.py`、`look.py` | 視窗、分頁、元件、版面、深色和淺色 |
| `hero.py`、`parts.py`、`members.py`、`news.py`、`digest.py` | 總覽頁的內容：正在做什麼、卡片、隊友、剛發生的事、紀錄 |
| `panels.py` | 不開視窗時印的文字，以及設定頁和詳情頁 |
| `client_panel.py` | 遊戲裡的面板寫什麼 |
| `draw.py`、`cells.py`、`text.py`、`labels.py` | 畫量表和小圖；全形字的寬度；過濾控制字元；只在畫面上用的中文 |
| `runner.py` | 推動引擎一步一步跑，不開視窗時也用它 |
| `__init__.py` | 空的 |
