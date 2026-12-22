# ro_server/docker/disasm

`compose.disasm.yml` 的 map-server 設定，唯讀掛成容器的 `conf/import/inter_conf.txt`。

## 內容

- `inter_conf.txt` — 把 `map_server_ip` 和 `log_db_ip` 指到同一個 compose 專案裡的 `db` 服務。map-server 要先連上資料庫才會載入腳本。

## 怎麼修改

這台 map-server 只用來輸出反組譯，不開連接埠，一般不需要改。完整步驟見 427 腳本反組譯比對（未公開）。
