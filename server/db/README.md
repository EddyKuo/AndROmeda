# server/db

要放進 rAthena `db/` 的資料。目前只有 `import/`。

- `import/`：rAthena `db/import/` 的覆寫檔，見 [import/README.md](import/README.md)。

`db/` 是建映像時就複製進容器的（`rathena.Dockerfile`），沒有掛載。這裡的檔案要另外複製進容器，見子資料夾的說明。
