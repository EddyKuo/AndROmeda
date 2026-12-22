# ro_server/data

ro_server 自己的遊戲資料。rAthena 的原始檔不放這裡，伺服器啟動時直接從 `ro_server/rathena` 讀；這裡只放要加上去或蓋掉的部分。

## 內容

- `import/` — 用 rAthena 格式寫的覆寫資料，對應 rAthena 的 `db/import/`、`conf/import/`、`npc/import/`。

## 怎麼修改

看 [import/README.md](import/README.md)。不要去改 `ro_server/rathena` 裡的檔案，也不要把 rAthena 的檔案複製進來（閘門 `F10` 會擋）。

## 相關文件

- [258 ro_server 設計](../../docs/2-dev/25-programs/258-ro-server-design.md)：為什麼直接讀 rAthena 的檔案
- [102 ro_server 使用說明 §7.1](../../docs/1-guide/102-ro-server-quickstart.md)：遊戲數值
