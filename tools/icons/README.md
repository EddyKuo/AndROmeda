# tools/icons

每支 C++ 程式的 Windows 圖示，和畫圖示的腳本。圖案全部由 `make_icons.py` 用 Pillow 從形狀畫出來，不使用遊戲素材。

- `make_icons.py`：產生所有 `.ico`。加 `--preview FILE` 另外輸出一張總覽圖。
- `<程式名>.ico`：CMake 的 `ro_install_program` 會把同名檔案嵌進執行檔（根目錄 `CMakeLists.txt`）。

C# 程式（`ro_server` 等）的圖示由同一支腳本寫到各自的 `.csproj` 旁邊，不在這裡。

新增程式時，在 `make_icons.py` 的 `PROGRAMS` 加一列，執行 `python tools/icons/make_icons.py`，再重新建置。`.ico` 是產物，不要手改。說明見 [257 §11](../../docs/2-dev/25-programs/257-data-generators-design.md)。
