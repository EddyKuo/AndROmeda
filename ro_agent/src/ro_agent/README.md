# ro_agent/src/ro_agent

ro-agent 的程式本體。它透過 client 的外掛介面看遊戲、送動作，不讀記憶體，也不碰封包。

| 檔案 | 用途 |
| --- | --- |
| `__main__.py`、`cli.py` | 命令列：檢查參數，交給 `app.py` |
| `app.py` | 把設定、來源、引擎和畫面組起來跑到結束。只有這裡知道每一塊用哪個實作 |
| `starter.py`、`starter_help.py`、`store.py` | 「開始」選單、選單裡的說明文字、記住玩家選過什麼 |
| `launch.py`、`connect.py` | 開一個 client，或找到已經開著的，拿到連線位置和權杖 |
| `live.py`、`live_controller.py` | 接上真的遊戲：進到地圖、開始一次、存統計 |
| `home.py` | ro-agent 資料夾在哪裡，裡面哪些是程式、哪些是玩家的 |
| `policy.py` | 把玩家允許的事寫成 client 讀的權限檔 |
| `watch.py` | 每秒看一次 `設定.yaml`，改過就重新讀 |
| `whole_file.py` | 整個檔案一次換掉，別人不會讀到寫一半的 |
| `__init__.py` | 版本 |

| 資料夾 | 內容 |
| --- | --- |
| [`behavior/`](behavior/README.md) | 下一步做什麼：打怪、撿物、逃命、回城、任務 |
| [`config/`](config/README.md) | 讀 `設定.yaml`、檢查、合併，產生說明檔 |
| [`engine/`](engine/README.md) | 一輪一輪的迴圈、操作票據、狀態和用語 |
| [`ipc/`](ipc/README.md) | 和 client 的連線 |
| [`rules/`](rules/README.md) | 遊戲的規則和數字，純計算 |
| [`sources/`](sources/README.md) | 畫面從哪裡來：真的遊戲、假的遊戲、錄影 |
| [`telemetry/`](telemetry/README.md) | 錄影、重播和統計 |
| [`ui/`](ui/README.md) | 終端機視窗和遊戲裡的面板 |

## 從哪裡開始看

`app.py` → `engine/controller.py` 的一輪 → `behavior/planner.py` 的 `STEPS`，由上往下就是先後順序。設計見 [267](../../../docs/2-dev/26-agent/267-python-agent-implementation.md)。

哪個子套件可以引用哪個，由 `tests/unit/test_layers.py` 檢查。
