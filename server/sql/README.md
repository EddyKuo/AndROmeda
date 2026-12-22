# server/sql

MariaDB 容器第一次啟動時匯入的 SQL。`docker-compose.yml` 依序匯入 rAthena 的 `main.sql`、`logs.sql`，再匯入這裡的 `03-test-account.sql`。

- `03-test-account.sql`：三個測試帳號，密碼都是 `tester`（明碼，rAthena 預設不用 MD5）。`tester` 有一個在普隆德拉的初心者 `Tester`；`tester2` 的 `Tester2` 用來測組隊、交易這類要兩個玩家的功能；`tester3` 的 `Tester3` 是有手推車的商人。

這個檔只在資料庫 volume 是空的時候執行。新增帳號時，除了改這個檔，已經建好的資料庫要自己把新的 INSERT 灌進去，或在可以捨棄資料時用 `docker compose -f server/docker-compose.yml down -v` 清空後重建。帳號 ID 和角色 ID 不要和既有的重複。
