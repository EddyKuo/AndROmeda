# ro_server/data/import/npc

ro_server 在 rAthena 的 NPC 之外額外載入的腳本。啟動時先讀這裡每個 `.conf`（格式同 rAthena 的 `scripts_main.conf`），再把還沒列到的 `.txt` 依檔名順序加入，全部排在 rAthena 的 `npc/re/scripts_main.conf` 之前。`.conf` 裡的路徑從 `ro_server/data/import` 算起。

## 內容

- `ro_client_test.conf` — 載入 repo 的 `server/npc/ro_client_test.txt`，讓 ro_server 跟 Docker 的 rAthena 有同一組測試 NPC，NPC 編號的起點也相同。
- `warper_tw.conf` — 載入 `warper_tw.txt`。
- `warper_tw.txt` — 普隆德拉南門外（`prt_fild08` 166,372）的免費傳送師，ro_server 自己加的 NPC。產生的檔案。

## 怎麼修改

- `warper_tw.txt` 由 `tools/datagen/build_warper_npc.py` 產生，不要手改。改產生器或資料後重跑：

```powershell
python tools/datagen/build_warper_npc.py --world-info dist/world_info.tsv --report
```

- 新增自己的 NPC：放一個 `.txt`，或寫一個 `.conf` 用 `npc:` 列出檔案。
- 用 `--script-check` 確認新腳本能編譯：`ro_server --script-check`。
- 改完要重啟伺服器。

## 相關文件

- [102 ro_server 使用說明 §10](../../../../docs/1-guide/102-ro-server-quickstart.md)：免費傳送師
- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)
- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)
