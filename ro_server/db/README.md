# ro_server/db

ro_server 的 PostgreSQL 資料庫結構。資料表不沿用 rAthena 的 MySQL 結構，自己設計。

## 內容

- `migrations/` — 一個個編號的 `.sql` 遷移檔，啟動時依序套用。

## 怎麼修改

看 [migrations/README.md](migrations/README.md)。

## 相關文件

- [222 系統架構 §6.2](../../docs/2-dev/22-server/222-architecture.md)：每個遷移檔建了哪些表，以及 ER 圖
- [258 ro_server 設計 §5.8](../../docs/2-dev/25-programs/258-ro-server-design.md)：為什麼用 PostgreSQL、為什麼自己設計結構
