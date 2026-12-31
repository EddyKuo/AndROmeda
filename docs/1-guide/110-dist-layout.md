# 110 發佈資料夾 `dist/`

`cmake --install` 產生 `dist/`，裡面只有要給玩家的東西。程式都從自己的位置往外找檔案，整個資料夾搬到哪裡都能用，不用設定路徑。

## 1. 放了什麼

```text
dist/
  ro_client.exe                 遊戲；旁邊的 DLL 是它要用的
  start_ro_client.bat           連本機伺服器開始玩
  start_ro_server.bat           啟動本機的 ro_server
  說明.txt                      給玩家看的說明
  my_server.bat                 選用，自己建立：連別台伺服器時寫位址和連接埠
  ro_client.ini                 選用，自己建立：遊戲檔案放在別處時寫在這裡
  data/tables/                  client 和 studio 讀的對照表、封包長度表
  studio/                       ro_studio.exe 和它的 Qt 檔案
  tools/                        重做 data/tables/ 的工具和使用說明（§5）
  server/                       選用：ro_server（§4）
  licenses/                     本專案和用到的函式庫的授權
  logs/                         遊戲記給開發者看的東西，用到才會出現
  assets/                       玩家自己放的遊戲檔案（twro/、hd/、city/）
```

自動遊玩外掛裝在 `ro-agent/`，打包和安裝見 [ro_agent](../../ro_agent/README.md#打包與安裝)。

## 2. 程式怎麼找檔案

找檔案的規則只寫在 `ro_core/src/data_files.cpp`，client、studio 和 `ro_connect_test` 都用它。依序看執行檔的資料夾、往上三層、目前的工作目錄；在每個資料夾裡找對照表的順序是：

1. `data/tables/`：現在的位置。
2. 資料夾本身：2026-12-25 以前的 `dist/`，全部平放。只多留一版，下次改版面時拿掉。
3. `build/`、`protocol/`：在 repo 裡開發時用。

`--appearance dist/appearance_db.json` 這種舊寫法也還能用，檔案不在時會改看 `dist/data/tables/`。

### `ro_client.ini`

遊戲檔案不在 `assets/` 裡時才需要。放在 `ro_client.exe` 旁邊，存成 UTF-8，一行一個設定，`#` 開頭是註解。相對路徑從這個檔案的資料夾算起。

| 名稱 | 內容 | 沒寫的時候 |
| --- | --- | --- |
| `grf` | 放 `data.grf` 等檔案的資料夾 | `assets/twro/` |
| `hd` | HD 材質包的資料夾 | `assets/hd/` |
| `city` | 3D 地圖的資料夾，或一個 `.grf` | `assets/city/` |

命令列參數優先，再來是這個檔案，最後才自動找。寫了但找不到的路徑會記在 log，然後照沒寫處理。檔案沒有存成 UTF-8 時，有中文的那一行也一樣，遊戲照常開啟。studio 只讀 `grf`。

## 3. 產生與更新

```powershell
cmake --build build --config Release
cmake --install build --config Release --prefix dist
```

`build/` 裡有的對照表會一起裝進 `data/tables/`，沒有的略過。表怎麼產生見 [257 §2](../2-dev/25-programs/257-data-generators-design.md#2-執行順序)。

安裝不會動 `ro_client.ini`、`my_server.bat`、`assets/`、`logs/` 和 `server/`。兩個 `start_*.bat` 和 `說明.txt` 每次都會換成新的，所以不要直接改它們。

要連別台伺服器，在 `start_ro_client.bat` 旁邊新增 `my_server.bat`，`start_ro_client.bat` 會先讀它：

```bat
set HOST=192.168.1.20
set PORT=6900
```

只寫一行也可以，沒寫的照 `127.0.0.1` 和 `7900`。

## 4. 加上伺服器

```powershell
python tools/package/install_server.py dist
```

會把 `ro_server` 和它要讀的 rAthena 資料裝進 `dist/server/`。設定檔已經有的話不會覆寫，自己加的 NPC 檔也會留著。玩家的電腦還是要有 Docker Desktop 跑資料庫。內容和選項見 [102 §11](102-ro-server-quickstart.md#11-發佈到別的資料夾或電腦)。

`dist/server/` 不存在時，`start_ro_server.bat` 改用 repo 裡建好的伺服器。

## 5. 重做資料表的工具

`tools/` 裡是產生 `data/tables/` 的 Python 程式、它們要用的 `ro_grf_tool` 和 `ro_lub_dump`，以及中文翻譯表。玩遊戲用不到；更新 twRO 的遊戲檔案、rAthena，或改了翻譯之後才需要。

```text
tools/
  使用說明.txt         要準備什麼、怎麼執行、每張表由哪支程式做
  build_tables.bat     照順序重做全部資料表
  datagen/             build_*.py 和共用的 lub_json.py
  twro_text/           中文翻譯表和相關程式
  testing/             技能清單，做 agent_catalog.tsv 時用
  bin/                 ro_grf_tool.exe、ro_lub_dump.exe
```

```bat
tools\build_tables.bat --check
tools\build_tables.bat
```

`--check` 只看缺什麼，不改檔案。新表做好才會換掉舊的；做失敗、是空的，或大小不到原本的一半，就保留舊的。在 repo 裡執行 `python tools/datagen/build_tables.py` 效果相同，表寫進 `build/`。

2026-12-25 在模擬的 `dist/` 用現在的來源全部重做一次，十二張表都成功，約 5 分鐘。內容和已安裝的相同，只有兩張差在換行或開頭的註解。

`ro_grf_tool` 和 `ro_lub_dump` 要在設定時加 `-DRO_BUILD_LUB_TOOLS=ON` 才會兩支都建。

## 6. 不放進去的東西

| 東西 | 原因 | 在哪裡 |
| --- | --- | --- |
| `ro_connect_test`、`ro_appearance_audit`、`ro_map_survey`、`ro_city_viewer` | 開發工具 | `build/tools/Release/`、`build/ro_core/Release/`、`build/ro_city/Release/` |
| 產生原始碼的 `gen_*.py`、ro-agent 的 `build_agent_*.py`（目錄表除外）、[103](103-tools-usage.md) | 要有原始碼才有用 | `tools/datagen/` |
| `skill_list.tsv`、`appearance_audit.tsv` | 產生對照表的中間檔和報告，遊戲不讀 | `build/` |
| `dxcompiler.dll`、`dxil.dll` | Qt 的著色器編譯器，studio 用不到 | － |
| 測試程式、`.pdb`、舊版執行檔 | 玩家用不到 | － |
| GRF、HD 材質包、3D 地圖 | Gravity 的素材或它的衍生物 | 玩家自己準備 |
| 帳號、設定、紀錄、`logs/`、`ro_client.ini`、`my_server.bat` | 個人資料 | 留在自己的電腦 |

要把其他開發工具集中到一個資料夾：`cmake --install build --config Release --component tools --prefix <資料夾>`。

`data/tables/` 裡的物品說明、任務文字和名稱取自 twRO 的資源，公開發佈前要先確認能不能散布。 [THIRD_PARTY_NOTICES](../../THIRD_PARTY_NOTICES.md)

[回使用說明](README.md)
