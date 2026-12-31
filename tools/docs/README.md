# tools/docs

維護文件的腳本：更新 `docs/` 總索引、檢查連結和各資料夾的 README，以及產生轉職相關文件裡由程式寫的部分。

## 內容

- `build_index.py`：更新 `docs/README.md` 標記之間的全部文件清單，並檢查編號、標題、相對連結和標題錨點。有問題時回傳 1。
- `check_readmes.py`：檢查每個資料夾都有 `README.md`，而且用反引號寫到資料夾裡的每個檔案。可以寫檔名、不含副檔名的名稱，或 `*.bin` 這種樣式。README 提到的原始碼檔名在 repo 和 `upstream/` 都找不到時也會列出。有問題時回傳 1。`docs/` 底下的附表資料夾不用另寫，由旁邊同名的文件說明，例如 `151-solo-routes.md`。
- `check_urls.py`：檢查文件裡的外部網址還能不能開，同一站的請求之間會停頓。`--all` 連歸檔文件一起查。
- `build_job_paths.py`：由 `ro_server/tools/gate/npc_walks/job_paths.json` 產生 [238](../../docs/2-dev/23-story/238-job-paths.md) 標記之間的各職業表。
- `build_job_guide.py`：由 `tools/mcp/scenarios/job_paths_case.py` 的實機紀錄產生轉職圖文指南 `docs/1-guide/11-job-change/112`～`119`、111 的產生段落，以及 `docs/images/jobs/` 的截圖。需要 Pillow。
- `job_guide_notes.py`：上一支使用的手寫說明（條件、略過的步驟、路線分組），不能單獨執行。

## 怎麼修改

- 改完任何文件就跑：

  ```sh
  python tools/docs/build_index.py          # 更新清單再檢查
  python tools/docs/build_index.py --check  # 只檢查
  ```

- 新增、改名或刪除任何檔案後，檢查那個資料夾的 README：

  ```sh
  python tools/docs/check_readmes.py                  # 整個 repo
  python tools/docs/check_readmes.py ro_core tools    # 只查這些資料夾
  ```

  `upstream/` 沒有內容時不檢查 README 提到的檔名是否存在；放在別處時用 `--upstream DIR` 指定。`.github/`、`upstream/` 和 `docs/` 的歸檔文件不在檢查範圍。
- `build_job_paths.py` 讀 `build/twro_text.tsv`，`build_job_guide.py` 還讀 `build/ui_partials.tsv`，要先產生這些表。238 標記外的文字是手寫的，腳本不會動。
- `build_job_guide.py --work DIR` 執行時會先刪掉整個 `docs/images/jobs/` 再重寫，並覆寫 112～119。這些檔案裡手加的內容會不見，要改說明請改 `job_guide_notes.py`。
- 文件編號規則寫在 [docs/README.md](../../docs/README.md)。

## 相關文件

- [257 §6](../../docs/2-dev/25-programs/257-data-generators-design.md)
- [111 轉職總覽](../../docs/1-guide/11-job-change/111-job-change-basics.md)
