# docs/images/jobs

轉職圖文指南（`docs/1-guide/11-job-change/`）的截圖。一條轉職路線一個資料夾，檔名是走查紀錄的步驟編號，例如 `023.webp`。

全部由 `tools/docs/build_job_guide.py` 產生：它從 `tools/mcp/scenarios/job_paths_case.py` 的實機紀錄裁切截圖、存成 WebP。執行時會先刪掉整個 `jobs/` 再重寫，所以不要手動加檔案或改圖，要改請重新走查再產生：

```sh
python tools/docs/build_job_guide.py --work <job_paths_case.py 的輸出資料夾>
```

各資料夾的 README.md 不會被刪。路線和文件的對應見 [11 轉職流程](../../1-guide/11-job-change/README.md)。
