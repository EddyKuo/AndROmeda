# 建置與執行

> 以 repo 內實際檔案為準。README 本身沒有寫建置步驟，只指向 GitHub wiki 的 Building／Installation 頁面（wiki 不在 repo 裡，本文沒讀）。

## 1. 先決條件（`upstream/Hercules/README.md`）

- git、gcc／clang／msvc、cmake、python3、建置工具（GNU make 或 Ninja；README 說 Windows 偏好 Ninja、Unix 也建議）、MariaDB。
- 只有開發時才需要：perl（含 `XML::Simple`）、Doxygen、Python —— 用來重新產生 HPM Hooks 與 `HPMDataCheck`。
- `CMakeLists.txt` 要求 `cmake_minimum_required(VERSION 3.25)`，C11／**C++20**（`CMAKE_CXX_EXTENSIONS NO`）。
- 只支援 little-endian；big-endian 直接 `FATAL_ERROR`。
- 不允許 in-source build；沒給 `CMAKE_BUILD_TYPE` 也會 `FATAL_ERROR`（可用 `Release`、`RelWithDebInfo`、`Debug`）。
- CHANGELOG `v2026.10`：移除對 Borland C++、VS2015 以前的 MSVC、GCC 8 以前版本的支援。

## 2. 建置系統沿革（`upstream/Hercules/CHANGELOG.md`）

- `v2026.06`：Makefile、Visual Studio solution、Xcode 專案全部換成 **CMake**，並引入 **Conan** 管理第三方相依（mariadb、zlib 等）；libconfig 因為 Hercules 有改過，仍放 `3rdparty/`。
- `v2026.09`：程式碼正式遷移到 **C++20**，`.c` 全部改名 `.cpp`。
- `v2026.10+2`：全專案以 clang-format（clangd 23.1.0）重排格式，並附了 fork 合併指引（`v2026.10-before-clangformat`／`v2026.10-after-clangformat` 兩個特殊 tag）。

## 3. 環境設定腳本

### `upstream/Hercules/setup_env.sh`（Unix，需用 `.` 或 `source` 載入）

```sh
. ./setup_env.sh [--help] [--build-dir <dirname>] [--build-type <Debug|Release|RelWithDebInfo>]
```

它會：
1. 偵測 Conan 2；沒有就在 repo 下建立 `.venv` 並 `pip install conan`。
2. 若 build 目錄（預設 `build`）沒有 `CMakeCache.txt`，就執行：
   ```sh
   cmake -S <herc_path> -B build [-G Ninja] \
     -DCMAKE_PROJECT_TOP_LEVEL_INCLUDES=cmake_modules/conan_provider.cmake \
     -DCMAKE_BUILD_TYPE=RelWithDebInfo -DENABLE_TESTING=ON
   ```
   有 ninja 就用 Ninja generator，否則用 CMake 預設。
3. 可重複執行以重新進入已設定好的環境。

### `upstream/Hercules/setup_env.ps1`（Windows PowerShell）

對應的 Windows 版；CHANGELOG `v2026.09` 提到它會加一個 `ninjac` alias（有彩色輸出）。另外還有 `tools/ninjabuild.ps1`、`tools/install_mariadb.bat`、`tools/setup_mariadb.ps1`、根目錄 `mariadb.bat`。

## 4. CMake 選項（`upstream/Hercules/CMakeLists.txt`）

| 選項 | 預設 | 作用 |
|---|---|---|
| `PACKETVER` | 空（用 `mmo.h` 的 `20190530`） | 定義 `PACKETVER`，即 client 日期 |
| `ENABLE_PACKETVER_RE` / `_ZERO` / `_AD` / `_SAK` | OFF | client 類型（RagexeRE／Zero／Ragexe AD／Sakexe），對應定義 `ENABLE_PACKETVER_*` |
| `OBFUSCATIONKEY1/2/3` | 空 | 自訂三把 obfuscation key，格式必須是 `0xNNNNNNNN`（8 位 hex），三把要一起給，否則 `FATAL_ERROR` |
| `CASHSHOP_PREVIEW_PATCH` / `OLD_CASHSHOP_PREVIEW_PATCH` | OFF | 對應 Nemo patch「ExtendCashShopPreview」／「ExtendOldCashShopPreview」 |
| `ENABLE_RENEWAL` | ON | OFF 時定義 `DISABLE_RENEWAL`（改用 pre-renewal） |
| `ENABLE_CLASSIC_AUTOSPELL` | OFF | 定義 `CLASSIC_AUTOSPELL_LIST` |
| `ENABLE_EPOLL` | OFF | Linux epoll |
| `MAX_CONNECTIONS` | 空 | 定義 `MAXCONN`（說明寫：無 epoll 預設 1024，有 epoll 3072） |
| `WITH_HTTP_PARSER` | `http-parser` | api-server 用的 HTTP parser：`http-parser` 或 `llhttp` |
| `MEMORY_MANAGER` | `builtin` | none／builtin／memwatch／dmalloc／gcollect／bcheck |
| `ENABLE_LIBBACKTRACE` | Linux 上 ON | 透過 Conan option `with_libbacktrace` 取得 |
| `ENABLE_SANITIZE`、`ENABLE_ASAN_LEAKREPORT`、`ENABLE_LTO`、`ENABLE_WERROR`、`ENABLE_GDB`、`ENABLE_PROFILER`、`ENABLE_RDTSC`、`ENABLE_BUILDBOT` | OFF／none | 除錯、品質、效能相關 |
| `ENABLE_TESTING` | OFF | 編譯 `src/test/` |
| `BUILD_PLUGINS` | ON | 編譯 `src/plugins/` |
| `BUILD_HPMHOOKING` | OFF | 重新產生 HPM hooks（需要 doxygen、perl） |

範例（CI `upstream/Hercules/.github/workflows/build.yml` 實際用的旗標）：
```sh
cmake -B build -S . -DCMAKE_PROJECT_TOP_LEVEL_INCLUDES=cmake_modules/conan_provider.cmake \
  -DCMAKE_BUILD_TYPE=Debug -DENABLE_WERROR=ON -DENABLE_BUILDBOT=ON \
  -DPACKETVER=20171018 -DENABLE_PACKETVER_ZERO=ON -DENABLE_EPOLL=ON -DBUILD_HPMHOOKING=ON
```

其他行為：
- configure 時若 `conf/import/` 不存在會自動建立，並把 `conf/import-tmpl/` 底下的範本複製過去（不覆蓋既有檔）。
- `CMAKE_INSTALL_PREFIX` 預設是 `<repo>/bin`；Conan 的 runtime 函式庫 deploy 到 `runtime-lib` 再安裝到 lib。
- 外掛安裝到 `herc-plugins/` 目錄（`upstream/Hercules/src/plugins/CMakeLists.txt`），HPM 也從 `<base>/herc-plugins/` 載入（`upstream/Hercules/src/common/HPM.cpp`）。

## 5. 建置指令（CI 的作法）

`upstream/Hercules/tools/ci/travis.sh` 的 `build` 子命令：

```sh
(cd tools && ./validateinterfaces.py silent)
cmake -B build -S . -DCMAKE_PROJECT_TOP_LEVEL_INCLUDES=cmake_modules/conan_provider.cmake -DENABLE_TESTING=ON <flags>
(cd build && make -j3)
(cd build && make plugins -j3)
(cd build && make plugin.script_mapquit -j3)
(cd build && make tests)
(cd build && make install)
```

外掛 target 名稱是 `plugin.<名稱>`（例如 `plugin.mapcache`）；`plugins` 是所有外掛的總 target；`sql` 是「編譯全部 server」的相容 target（`upstream/Hercules/src/CMakeLists.txt`）。

## 6. 資料庫初始化

- 匯入 `upstream/Hercules/sql-files/main.sql`（遊戲資料）與 `upstream/Hercules/sql-files/logs.sql`（log）。
- 升級：`sql-files/upgrades/` 依日期命名，`index.txt` 列清單；`main.sql` 內有 `sql_updates` 表記錄已套用的升級。也有 `eAthena-*-upgrade.sql`、`rAthena-*-upgrade.sql` 供轉換。
- 預設連線設定在 `conf/global/sql_connection.conf`（`127.0.0.1:3306`、`ragnarok`／`ragnarok`、DB `ragnarok`）。
- 需建立 server 間帳號（`login` 表 sex=`S`），並在各 server 的 `inter.userid/passwd` 對應設定（預設 `s1`／`p1`）。

## 7. 啟動

| 腳本 | 說明 |
|---|---|
| `upstream/Hercules/athena-start` | `start`／`stop`／`restart`，一次啟動 `bin/login-server`、`bin/char-server`、`bin/map-server`、`bin/api-server`，記錄 pid |
| `upstream/Hercules/login-server.sh`、`char-server.sh`、`map-server.sh`、`api-server.sh` | 各自的無限重啟迴圈（存在 `.stopserver*` 檔時不再重啟，各腳本檔名不同，如 login 用 `.stopserver2`、char 用 `.stopserver3`） |
| `upstream/Hercules/run-server.bat`、`*-server.bat`、`serv.bat` | Windows 版 |
| `upstream/Hercules/script-checker`、`script-checker.bat` | 用 map-server 檢查 script 語法 |
| `upstream/Hercules/db2sql.bat` | 跑 db2sql 外掛 |
| `upstream/Hercules/sysinfogen.sh` | 產生 sysinfo |

## 8. Mapcache（地圖碰撞資料）

`upstream/Hercules/doc/map_cache.md`：

- 2018-03 起不再用 `db/*/map_cache.dat`，改成每張地圖一個 `.mcache` 檔，放 `maps/re/`、`maps/pre-re/`；舊的 `mapcache` 執行檔移除，改成 `mapcache` 外掛（`src/plugins/mapcache`）。
- 產生方式：在 `conf/map/maps.conf` 與 `db/map_index.txt` 列好地圖；把 client 的地圖檔（`.gat`／`.gnd`／`.rsw`，含 `resnametable.txt`）放在 repo 的 `data/`，或在 `conf/grf-files.txt` 指定 GRF 路徑／`data_dir`。
- 指令：
  ```sh
  ./map-server --load-plugin mapcache --help
  ./map-server --load-plugin mapcache --rebuild-mapcache
  ./map-server --load-plugin mapcache --map <name>
  ./map-server --load-plugin mapcache --convert-old-mapcache
  ./map-server --load-plugin mapcache --fix-md5
  ```
- `conf/map/map-server.conf` 的 `use_grf: false`（預設不直接讀 GRF）。
