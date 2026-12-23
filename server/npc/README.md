# server/npc

只給本機 rAthena 測試 `ro_client` 用的 NPC 腳本，不屬於 rAthena。

- `ro_client_test.txt`：開機就載入。`docker-compose.yml` 把它唯讀掛到 `/rathena/npc/custom/`，由 `server/conf/map_conf.txt` 的 `npc:` 行載入。內容：
  - 「Input Tester」（普隆德拉 150,186）：測試輸入數字和輸入文字的對話框。
  - `@scstart 狀態編號 毫秒 [數值]`：GM 指令，在自己身上開始一個狀態，用來看狀態圖示和特效。
  - 「No Gemstone」：隱形 NPC，讓所有角色施法不用魔力礦石。
  - 14 個免費服飾商店（普隆德拉 140～158,181 和 184）：頭上、頭中、頭下、披肩、多部位，賣 twRO 有的服飾。
- `ro_client_bgm_test.txt`：測 NPC 換背景音樂和音效，預設不載入。複製進容器後用 GM 帳號下 `@loadnpc npc/custom/ro_client_bgm_test.txt`，測完 `@unloadnpc BGM Tester#roc`。

## 怎麼修改

- 改完 `ro_client_test.txt`，用 GM 帳號下 `@reloadnpcfile npc/custom/ro_client_test.txt` 只重載這個檔，或重建 rathena 容器。
- 容器是單檔掛載，跟著 inode 走。要原地寫回檔案，不要「寫新檔再取代」，否則容器看不到新內容。可以用 `docker compose -f server/docker-compose.yml exec -T rathena tail /rathena/npc/custom/ro_client_test.txt` 確認。
- 商店那幾行一行不要超過約 2000 bytes，否則 map-server 會當機。

## 相關文件

- [103 工具使用說明 §11](../../docs/1-guide/103-tools-usage.md)
- [105 測試商店](../../docs/1-guide/105-test-shops.md)
- [104 GM 指令](../../docs/1-guide/104-gm-commands.md)
