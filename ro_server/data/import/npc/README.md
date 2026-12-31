# ro_server/data/import/npc

ro_server 在 rAthena 的 NPC 之外額外載入的腳本。啟動時先讀這裡每個 `.conf`（格式同 rAthena 的 `scripts_main.conf`），再把還沒列到的 `.txt` 依檔名順序加入，全部排在 rAthena 的 `npc/re/scripts_main.conf` 之前。`.conf` 裡的路徑從 `ro_server/data/import` 算起。

## 內容

- `ro_client_test.conf` — 載入 repo 的 `server/npc/ro_client_test.txt`，讓 ro_server 跟 Docker 的 rAthena 有同一組測試 NPC，NPC 編號的起點也相同。只在 repo 裡用；裝進 `dist/server/` 時，安裝程式只拿其中要給玩家的部分，例如免費服飾商店寫成 `costume_shops_tw.txt`（[105 §2](../../../../docs/1-guide/105-test-shops.md#2-npc-商店zeny價格-0)）。
- `warper_tw.conf` — 載入 `warper_tw.txt`。
- `warper_tw.txt` — 普隆德拉南門外（`prt_fild08` 166,372）的免費傳送師，ro_server 自己加的 NPC。產生的檔案。
- `fourth_job_tw.conf` — 載入 `fourth_job_tw.txt`。
- `fourth_job_tw.txt` — 普隆德拉南門內（`prontera` 160,38）的四轉轉職官，自己寫的腳本，直接改這個檔。條件的出處見 [536](../../../../docs/5-research/53-server/536-fourth-job-change.md)。
- `tower_trial_tw.conf` — 載入 `tower_trial_tw.txt`。
- `tower_trial_tw.txt` — 無限之塔試煉的入口（`prt_fild08` 156,372 和 `e_tower` 79,108）、46 座女神像和 22 種強化，自己寫的腳本，直接改這個檔，每天次數等設定在最上面。改強化的數值時，`F_TwBoonScript` 的效果和 `F_TwBoonText` 的說明要一起改。做法見 [539](../../../../docs/5-research/53-server/539-tower-trial.md)。
- `library_tw.conf` — 載入 `library_tw.txt`。
- `library_tw.txt` — 舊圖書館（`prt_in` 157,66）通往新圖書館（`prt_elib`）的傳點，出來照 twRO 回到 `prontera` 192,264。rAthena 沒有進 `prt_elib` 的路，幻影深海洞窟的任務 NPC 傑利蒙就在裡面。加傳點或改位置後要重新產生 `world_info.tsv`（`build_world_info.py --import`），GPS 才知道。
- `ring_engraving_tw.conf` — 載入 `ring_engraving_tw.txt`。
- `ring_engraving_tw.txt` — 普隆德拉的「證書和婚戒刻字」（`prt_in` 285,167），收 30,000 Zeny 把配偶的名字刻在婚戒上，自己寫的腳本，直接改這個檔。位置照 twRO，出處見 [53e §4](../../../../docs/5-research/53-server/53e-names-on-items.md#4-婚戒刻字)。
- `rune_room_tw.conf` — 載入 `rune_room_tw.txt`。
- `rune_room_tw.txt` — 看不見的 NPC，把沒人用卻還記成有人的盧恩騎士測驗場（`job3_rune02`）空出來。rAthena 的腳本先記有人才傳送，玩家在中間斷線就會卡到重開伺服器。

## 怎麼修改

- `warper_tw.txt` 由 `tools/datagen/build_warper_npc.py` 產生，不要手改。改產生器或資料後重跑：

```powershell
python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv --report
```

- 新增自己的 NPC：放一個 `.txt`，或寫一個 `.conf` 用 `npc:` 列出檔案。
- 用 `--script-check` 確認新腳本能編譯：`ro_server --script-check`。
- 改完要重啟伺服器。

## 相關文件

- [102 ro_server 使用說明 §10](../../../../docs/1-guide/102-ro-server-quickstart.md)：免費傳送師、四轉轉職官、無限之塔試煉、婚戒刻字
- [232 C# NPC 操作參考](../../../../docs/2-dev/23-story/232-content-npc-howto.md)
- [224 Script 設計](../../../../docs/2-dev/22-server/224-script-design.md)
