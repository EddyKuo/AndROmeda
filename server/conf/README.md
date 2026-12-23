# server/conf

rAthena 設定的覆寫檔。`docker-compose.yml` 把它們唯讀掛成容器裡的 `/rathena/conf/import/`，rAthena 讀完預設設定後再套用這裡的值。

- `inter_conf.txt`：所有資料庫主機改成 `db`（MariaDB 容器）。
- `char_conf.txt`：對 client 公布的位址 127.0.0.1、關閉 pincode、角色名稱允許中文（`char_name_option: 0`）。
- `map_conf.txt`：對 client 公布的位址 127.0.0.1，並載入 `npc/custom/ro_client_test.txt`（來源是 [../npc/README.md](../npc/README.md) 的測試 NPC）。

要改其他設定時，先在 `upstream/rathena/conf/` 找到原本的鍵，寫進對應的檔案，每行附上理由。改完執行 `docker compose -f server/docker-compose.yml restart rathena`，再看 log 確認。新增一個 import 檔時，也要在 `docker-compose.yml` 加一行掛載。
