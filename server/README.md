# server

本機的 rAthena 測試伺服器，用 Docker 啟動：一個 MariaDB 容器，加上一個用 PACKETVER 20260219 編譯的 rAthena 容器。rAthena 原始碼在建置時從 `upstream/rathena` 複製進容器，子模組本身不會被寫入。本專案自己的 C# 伺服器在 `ro_server/`，不在這裡。

## 內容

- `docker-compose.yml`：兩個服務 `db`、`rathena`，以及要掛進容器的設定和 SQL。連接埠 login 6900、char 6121、map 5121，只開在 127.0.0.1。
- `rathena.Dockerfile`：在 Ubuntu 上用 CMake 編譯 rAthena，`PACKETVER` 是建置參數。
- `start.sh`：容器內依序啟動 login、char、map 三個伺服器，任何一個結束就把其他的正常停止。
- `start_rathena.bat`、`stop_rathena.bat`：雙擊啟動、停止這兩個容器。`rathena.bat`：用 `dist/ro_client.exe` 連上來。
- `conf/`：覆寫 rAthena 設定，見 [conf/README.md](conf/README.md)。
- `db/`：要放進 rAthena `db/import/` 的資料，見 [db/README.md](db/README.md)。
- `npc/`：測試用 NPC 腳本，見 [npc/README.md](npc/README.md)。
- `sql/`：第一次建資料庫時匯入的測試帳號，見 [sql/README.md](sql/README.md)。

## 從哪裡開始看

在 repo 根目錄：

```sh
docker compose -f server/docker-compose.yml build    # 第一次或 rathena 子模組更新後
docker compose -f server/docker-compose.yml up -d
docker compose -f server/docker-compose.yml logs -f rathena   # 出現 "Map Server is now online." 就可以連
docker compose -f server/docker-compose.yml down     # 停止，資料庫保留在 volume db-data
```

`down -v` 會連資料庫 volume 一起刪掉，帳號和角色都會清空。

## 怎麼修改

- 改 `conf/` 或 `npc/ro_client_test.txt`：這些是唯讀掛載，改完 `docker compose -f server/docker-compose.yml restart rathena` 或重建容器。
- 改 `rathena.Dockerfile` 或換 PACKETVER：重跑 `build`。PACKETVER 的選擇見 [106 版本對照表](../docs/1-guide/106-version-matrix.md)。
- 改 `sql/`：只在空白資料庫第一次啟動時執行，既有資料庫要自己把新的 SQL 灌進去。

## 相關文件

- [101 從零建置 Server 與 Client](../docs/1-guide/101-build-server-and-client.md)
- [103 工具使用說明 §11](../docs/1-guide/103-tools-usage.md)
- [105 測試商店](../docs/1-guide/105-test-shops.md)
