# ro_server/data/import/conf

伺服器數值的覆寫，取代 rAthena 的 `conf/import/`。rAthena 原本的 `.conf` 先讀，這裡的檔案後讀，同一個鍵以最後讀到的值為準。每行寫一個 `名稱: 數值`，`//` 開頭是註解。

## 內容

- `char_conf.txt` — 覆寫 `conf/char_athena.conf`：新角色起點、起始道具和金錢、角色名稱長度、刪角等待時間、信件保留天數。目前改了出生點（`iz_int` 18,26）和起始道具（拿掉 23484），檔頭列出 ro_server 會讀的鍵。
- `inter_conf.txt` — 覆寫 `conf/inter_athena.conf`：起始素質點 `start_status_points`、隊伍平分經驗的等級差 `party_share_level`、公會徽章透明度上限 `emblem_transparency_limit`。目前只有註解列出 rAthena 的值，沒有改動。
- `battle_conf.txt` — 覆寫 rAthena `conf/battle/*.conf` 的鍵，例如 `base_exp_rate`、`job_exp_rate`。目前只有註解範例，沒有改動。

## 從哪裡開始看

讀這些檔的程式是 `src/RoServer.Core/Data/CharConf.cs`（`char_conf.txt`、`inter_conf.txt`）和 `src/RoServer.Core/Data/BattleConfig.cs`（`battle_conf.txt`）。

## 怎麼修改

- 只寫要改的鍵，沒寫的沿用 rAthena 的值。改完要重啟伺服器。
- 格式寫錯，或地圖、道具不存在時，啟動畫面會出現 `char settings:` 開頭的訊息，那一項不會生效。
- ro_server 還沒用到 rAthena 的每個 battle 設定。改了沒有作用時，在 `ro_server/src` 搜尋那個鍵名。
- 不要改 `ro_server/rathena` 裡的原始 `.conf`。

## 相關文件

- [102 ro_server 使用說明 §7.1](../../../../docs/1-guide/102-ro-server-quickstart.md)：每個鍵目前的值和意思
