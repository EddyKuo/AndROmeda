# server/db/import

放進 rAthena 容器 `/rathena/db/import/` 的資料表。

- `item_cash.yml`：本機測試伺服器的商城清單。內容是 twRO 物品表裡的服飾，依裝備位置分成五個分頁，每件 1 點。格式照 `upstream/rathena/db/import-tmpl/item_cash.yml`。rAthena 不接受價格 0，所以用 1。

這個檔案沒有掛進容器。複製進去再用 GM 帳號重新載入：

```sh
docker compose -f server/docker-compose.yml cp server/db/import/item_cash.yml rathena:/rathena/db/import/item_cash.yml
```

接著在遊戲裡下 `@reloadcashdb`。重建容器後檔案會不見，要再複製一次。商店和商城的說明見 [105 測試商店](../../../docs/1-guide/105-test-shops.md)。
