# ro_agent/tests/ipc

和 client 外掛介面的連線，協定是 [266](../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md)。

| 檔案 | 用途 |
| --- | --- |
| `fake_host.py`、`demo_names.py`、`conftest.py` | 照 266 寫的假主機、它會回答的名稱、共用的準備 |
| `test_ipc_client.py`、`test_ipc_parts.py`、`test_ipc_queries.py` | 訊息格式、狀態同步、查詢 |
| `test_ipc_control.py`、`test_ipc_panel.py`、`test_ipc_way_back.py` | 控制權、遊戲裡的面板、斷線後找回來 |
| `test_ipc_run.py`、`test_ipc_live.py`、`test_live_run.py`、`test_ipc_replay.py` | 完整跑一次、錄影後重播要一樣 |
| `test_ipc_real_host.py` | 對真的 C++ 主機 `ro_plugin_test_host`；沒設 `RO_PLUGIN_TEST_HOST` 會跳過 |
