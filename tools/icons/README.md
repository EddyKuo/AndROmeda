# tools/icons

每支 C++ 程式的 Windows 圖示，和畫圖示的腳本。圖案全部由 `make_icons.py` 用 Pillow 從形狀畫出來，不使用遊戲素材。

## 內容

`make_icons.py` 產生所有 `.ico`，加 `--preview FILE` 另外輸出一張總覽圖。每支程式用不同的底色和標籤，32 像素以下的尺寸不畫連線和標籤。

| 圖示 | 給哪支程式用 | 圖上的標籤 |
| --- | --- | --- |
| `ro_client.ico` | 遊戲客戶端 `ro_client` | 無 |
| `ro_studio.ico` | 資源瀏覽與紙娃娃工具 `ro_studio` | STUDIO |
| `ro_grf_tool.ico` | GRF 工具 `ro_grf_tool` | GRF |
| `ro_lub_dump.ico` | Lua 資料表轉 JSON 的 `ro_lub_dump` | LUB |
| `ro_map_survey.ico` | 地圖普查程式 `ro_map_survey` | MAP |
| `ro_appearance_audit.ico` | 外觀表檢查工具 `ro_appearance_audit` | LOOK |
| `ro_connect_test.ico` | 無畫面連線測試 `ro_connect_test` | NET |

根目錄 `CMakeLists.txt` 的 `ro_install_program` 會把 `<程式名>.ico` 嵌進同名的執行檔。`ro_city_viewer` 還沒有圖示。

C# 程式 `ro_server`、`ro_bot`、`ro_diff`、`ro_proxy` 的圖示由同一支腳本寫到各自的 `.csproj` 旁邊，不在這裡。

## 怎麼修改

新增程式時，在 `make_icons.py` 的 `PROGRAMS` 加一列，執行 `python tools/icons/make_icons.py`，再重新建置。`.ico` 是產物，不要手改。

## 相關文件

- [257 §11](../../docs/2-dev/25-programs/257-data-generators-design.md)
