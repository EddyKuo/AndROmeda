# ro_agent/tests

ro-agent 的測試，不用開遊戲，只會用到本機連線。

| 資料夾 | 用途 |
| --- | --- |
| `unit/` | 規則、設定、引擎和回城，用假的遊戲跑，最多也最快 |
| `ipc/` | 和 client 的連線，對著假的外掛主機；設了 `RO_PLUGIN_TEST_HOST` 時也對真的 C++ 主機 |
| `ui/` | 終端機視窗和遊戲面板 |
| `release/` | 打包後的程式，要先打包並設定 `RO_AGENT_RELEASE` |
| `manual/` | 手動執行的量測和新舊版比對，pytest 不會跑到 |

```bash
uv run pytest -n 6 --dist worksteal          # 全部
uv run pytest tests/unit/town -n 6           # 一個資料夾
```

每個測試檔開頭的說明寫了它守住什麼，很多是實機遇到過的問題。測試檔的名稱不能重複，pytest 用檔名匯入。
