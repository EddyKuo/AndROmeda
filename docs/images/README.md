# docs/images

文件用的遊戲截圖。根目錄的 `README.md` 和部分文件（例如 231、339）會引用這裡的圖。

- `*.jpg`：功能截圖，檔名說明內容，例如 `hd2d_on.jpg`、`minimap.jpg`、`studio_doll.jpg`。
- `jobs/`：轉職圖文指南的截圖，由程式產生，見 [jobs/README.md](jobs/README.md)。

## 怎麼重拍或新增

- 大部分 `*.jpg` 可以用 `tools/mcp/scenarios/readme_shots_case.py` 重拍。它會建一個暫用的 `ro_server` 資料庫和角色，PNG 先存到 `--out`，看過之後加 `--publish` 才轉成 JPEG 寫進這裡。畫面上只能出現這支腳本建的角色。
- 城市、Studio、HD 材質包、景深、劇情等圖片不在這支腳本的步驟裡。
- 新增圖片用 JPEG，檔名照現有的寫法（小寫英文和底線），再從文件用相對路徑引用。只放 client 畫面截圖，不要放解出來的遊戲原始素材。
