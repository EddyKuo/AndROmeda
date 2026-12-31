# ro_agent/tests/release

檢查打包好的資料夾。先打包，再設 `RO_AGENT_RELEASE=<資料夾>/ro-agent` 執行。

| 檔案 | 用途 |
| --- | --- |
| `conftest.py` | 找到打包好的資料夾 |
| `test_release_folder.py` | 檔案清單和安裝 |
| `test_release_program.py` | 把程式放到別的位置執行 |
