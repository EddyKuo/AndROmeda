# ro_agent/src/ro_agent/telemetry

錄影、重播和跨次執行的統計。錄影預設關著。

| 檔案 | 用途 |
| --- | --- |
| `recorder.py`、`writer.py`、`format.py`、`changes.py` | 寫錄影，不拖慢執行；檔案格式；只存改變的部分 |
| `redact.py` | 把人名換成代號，拿掉聊天和密碼 |
| `replay_runner.py`、`compare.py`、`summary.py` | 重跑一次看決定是不是一樣；列出不同的地方；印出摘要 |
| `stats_store.py`、`trips.py`、`characters.py` | `stats.sqlite3` 裡的統計；每一趟的結果；每隻角色要記得的事 |
| `__init__.py` | 空的 |
