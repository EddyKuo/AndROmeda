# ro_agent/tests/unit/replay

錄影、重播和統計。

| 檔案 | 用途 |
| --- | --- |
| `kept_runs.py`、`replay_fakes.py` | 讀統計檔；照劇本演的小引擎 |
| `test_replay_format.py`、`test_replay_changes.py`、`test_replay_recorder.py`、`test_replay_run.py` | 檔案格式、只存改變、寫入、重播 |
| `test_redact_frame.py` | 錄影裡不能有人名 |
| `test_stats_store.py`、`test_telemetry_summary.py`、`test_trips.py` | 統計、摘要、每一趟 |
