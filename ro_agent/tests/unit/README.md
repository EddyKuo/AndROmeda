# ro_agent/tests/unit

不碰網路和遊戲的測試，依程式的分工放在子資料夾。直接放在這一層的是跨全部程式的。

| 檔案 | 用途 |
| --- | --- |
| `test_layers.py`、`test_contracts.py`、`test_names_of_tests.py` | 哪個子套件可以引用哪個；共用介面；測試檔名不能重複 |
| `test_grounds.py`、`test_potions.py`、`test_whole_file.py`、`test_last_steps.py` | 地圖收入和危險；選藥水；整個檔案換掉；中斷的路程走完才說話 |

| 資料夾 | 測什麼 |
| --- | --- |
| [`config/`](config/README.md) | 設定、範本和產生的資料 |
| [`engine/`](engine/README.md) | 迴圈、打怪、逃命、隊伍 |
| [`town/`](town/README.md) | 回城、買賣、裝備、轉職的整趟流程 |
| [`job_quest/`](job_quest/README.md) | 轉職、伊甸園、劇情任務 |
| [`mock/`](mock/README.md)、[`replay/`](replay/README.md)、[`live/`](live/README.md) | 假的遊戲、錄影、接真的遊戲 |
| [`shown/`](shown/README.md) | 給玩家看的字都是中文 |
| [`starter/`](starter/README.md)、[`login/`](login/README.md)、[`connect/`](connect/README.md)、[`cli/`](cli/README.md)、[`app/`](app/README.md) | 開始選單、登入、連線、命令列、整個程式組起來 |
