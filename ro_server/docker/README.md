# ro_server/docker

Docker Compose 設定：ro_server 平常用的 PostgreSQL，以及兩份給測試比對用的 rAthena。

## 內容

- `compose.yml` — 專案名 `ro-server`。PostgreSQL 17（`postgres:17-alpine`），只綁 `127.0.0.1:5440`，帳號、密碼、資料庫名稱都是 `ro`，資料放在 volume `pg-data`。
- `compose.conformance.yml` — 專案名 `ro-conformance`。另開一台 rAthena 和用完即丟的 MariaDB（tmpfs），載入 `tests/script_conformance/` 的測試 NPC，連接埠 16900、16121、15121。給 `tools/RoServer.Diff/conformance.py`（閘門 `G-S3`）和 `tools/gate/g6_rathena.py` 用。
- `compose.disasm.yml` — 專案名 `ro-disasm`。用完即丟的 MariaDB 加一個開了 `DEBUG_DISASM` 的 rAthena map-server，輸出全部腳本的反組譯，不開連接埠。給反組譯比對（`G-S2` 的摘要）用。
- `rathena-disasm.Dockerfile` — `compose.disasm.yml` 的映像：從 `upstream/rathena` 建置 map-server，套用 `tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-fileline.patch`。
- `conformance/` — `compose.conformance.yml` 掛進 rAthena `conf/import/` 的設定。
- `disasm/` — `compose.disasm.yml` 掛進 rAthena `conf/import/` 的設定。

## 從哪裡開始看

平常只需要 `compose.yml`：

```powershell
$pg = 'ro_server/docker/compose.yml'
docker compose -f $pg up -d                  # 啟動
docker compose -f $pg ps                     # 狀態要是 healthy
docker compose -f $pg exec pg psql -U ro ro  # 進資料庫
docker compose -f $pg down                   # 停止，資料會留著
```

`down -v` 會連資料一起刪掉。另外兩份由閘門腳本自己開關，平常不用手動開。

## 怎麼修改

- 三份檔都用相對路徑引用 `upstream/rathena` 和 repo 的 `server/`，從 repo 根目錄用 `-f` 指定檔案執行。
- 比對用的 rAthena 不碰平常用的 `server/docker-compose.yml`；改這兩份時也不要讓它們共用連接埠或資料庫。
- 改了連接埠，`tools/` 底下的腳本和 [259 §5](../../docs/2-dev/25-programs/259-server-test-tools-design.md) 的連接埠表要一起改。

## 相關文件

- [109 伺服器命令列參考 §10](../../docs/1-guide/109-server-command-line-reference.md)：Docker 指令
- [102 ro_server 使用說明 §3](../../docs/1-guide/102-ro-server-quickstart.md)：啟動資料庫
- 427 腳本反組譯比對（未公開）：`compose.disasm.yml` 的完整步驟
- 439 ro_server 本地閘門（未公開）
