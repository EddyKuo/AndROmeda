# tools/package

組出給玩家的 `dist/` 要用的檔案。`dist/` 裡有什麼、程式怎麼找檔案，見 [110](../../docs/1-guide/110-dist-layout.md)。

## 內容

- `start_ro_client.bat`、`start_ro_server.bat`：玩家雙擊的啟動檔，安裝時放在 `dist/` 最上層。
- `build_tables.bat`、`tools_readme.txt`：讓玩家自己重做 `data/tables/` 的啟動檔和說明。
- `readme.txt`：給玩家看的說明，安裝後叫 `說明.txt`。
- `LGPL-3.0.txt`：Qt 的授權，跟 `ro_studio` 一起裝進 `dist/licenses/`。
- `install_server.py`：把 `ro_server` 和它要讀的 rAthena 資料裝進 `dist/server/`，連同免費服飾商店。使用者自己加的 NPC 和資料檔會留著，測試是 `ro_install_server_selftest`。

## 怎麼修改

- 要多裝一種檔案：改根目錄的 `CMakeLists.txt`，並更新 110。client 會讀的新對照表還要加進那裡的清單。
- 資料夾要改名或搬家：先改 `ro_core/include/ro/data_files.hpp` 和 `ro_core/src/data_files.cpp`，測試是 `ro_data_files`。
- 啟動檔裡不寫完整路徑，用 `%~dp0` 從自己的位置算起。
