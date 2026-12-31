# ro_agent/src/ro_agent/ipc

和 client 外掛介面的連線，一行一個 JSON。協定見 [266](../../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md)，另一頭在 [`ro_client/src/plugins`](../../../../ro_client/src/plugins/README.md)。

| 檔案 | 用途 |
| --- | --- |
| `framing.py`、`protocol.py`、`errors.py` | 一行的格式；每種訊息；錯誤代碼 |
| `client.py`、`session.py` | 一條連線；連上、同步、斷掉後重來 |
| `mirror.py`、`convert.py`、`host_clock.py` | 跟著更新的遊戲狀態；換成引擎用的畫面；遊戲那邊的時鐘 |
| `control.py`、`ledger.py` | 要到控制權才能送動作；還沒有結果的動作 |
| `queries.py` | 只問不做：名稱、路徑、視線、價錢 |
| `panel.py` | 遊戲裡的面板、`/agent` 和快捷鍵 |
| `__init__.py` | 空的 |
