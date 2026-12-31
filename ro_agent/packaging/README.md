# ro_agent/packaging

把 ro-agent 包成不用裝 Python 的資料夾，再裝進遊戲旁邊。指令見 [ro_agent/README](../README.md#打包與安裝)。

| 檔案 | 用途 |
| --- | --- |
| `build.py` | 用 PyInstaller 做出 `ro-agent/`，連同範本、授權文字和外掛說明檔。各資料夾的 README 不會包進去 |
| `release.py` | 列出檔案和雜湊（`check`），裝進 client 的資料夾（`install`）。玩家的 `設定.yaml` 不會動 |
| `entry.py` | `ro_agent.exe` 執行的程式 |
| `plugin.json` | 給 client 看的外掛說明：名稱、版本、要哪些權限 |
| `start-agent.cmd` | `開始.cmd` 的原稿 |

[`licenses/`](licenses/README.md) 是用到的 Python 套件的授權文字。
