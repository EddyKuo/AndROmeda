# 建置與啟動

> 只記錄 repo 中實際寫到的指令與選項。詳細安裝教學 README 指向 GitHub wiki（Windows / CentOS / Debian / FreeBSD），repo 內沒有。

## 1. 三種建置方式

`upstream/rathena/doc/source_doc.txt` 第 8 節列出三種：

1. **configure + Makefile**（POSIX 環境）：`configure.ac` → `configure` → 依 `Makefile.in` 產生 Makefile → `make`。
2. **CMake**：`upstream/rathena/CMakeLists.txt`（`cmake_minimum_required( VERSION 3.13 )`）。
3. **Visual Studio**：`upstream/rathena/rAthena.sln`（各伺服器有 `.vcxproj`，例如 `src/map/map-server.vcxproj`）。

### 1.1 configure 選項（`upstream/rathena/configure.ac`）

| 選項 | 作用 |
|---|---|
| `--enable-packetver=YYYYMMDD` | 加上 `-DPACKETVER=...`（**設定 client 版本**） |
| `--enable-prere[=yes/no]` | 加上 `-DPRERE`，編成 Pre-Renewal（預設 no） |
| `--enable-vip` | VIP 功能（預設關） |
| `--enable-epoll` | Linux 使用 epoll(4) |
| `--enable-debug`、`--enable-warn`、`--enable-buildbot`、`--enable-rdtsc`、`--enable-profiler`、`--enable-lto`、`--enable-manager`、`--disable-64bit` | 除錯／警告／CI／計時來源／profiler／LTO／記憶體管理／32 位元 |
| `--with-maxconn`、`--with-outputlogin/char/map/web`、`--with-mysql`、`--with-MYSQL_CFLAGS`、`--with-MYSQL_LIBS`、`--with-pcre`、`--with-zlib` | 最大連線數、輸出檔名、相依函式庫路徑 |

### 1.2 Makefile 目標（`upstream/rathena/Makefile.in` 的 `help`）

| 目標 | 說明 |
|---|---|
| `all` | `server` + `tools` |
| `server` | `common login char map web import` |
| `common` / `login` / `char` / `map` / `web` | 個別伺服器 |
| `libconfig` / `rapidyaml` / `yaml-cpp` / `httplib` | 第三方函式庫 |
| `tools` | `src/tool`（csv2yaml、yaml2sql、yamlupgrade、mapcache）＋ `src/map tools`（map-server-generator） |
| `import` | 從 `conf/import-tmpl`、`conf/msg_conf/import-tmpl`、`db/import-tmpl` 複製出 `import/` 資料夾（不覆蓋已存在的檔） |
| `clean`、`install`（跑 `install.sh`，裝到 `/opt/rathena`）、`bin-clean`、`uninstall` | |
| `sql` | 已廢棄，顯示「請改用 make server」 |

若 configure 沒找到 MySQL，所有目標都會變成 `needs_mysql` 而直接失敗。

### 1.3 CMake 選項（`upstream/rathena/CMakeLists.txt`）

- `-DPACKETVER=YYYYMMDD`：快取變數，會加入 `-DPACKETVER=...`。
- `ENABLE_WEB_SERVER`（預設 ON）、`ENABLE_RDTSC`、`ENABLE_EXTRA_DEBUG_CODE`、`ENABLE_EXTRA_SOCKET_POLL`（epoll）、`ENABLE_EXTRA_BUILDBOT_CODE`、`WITH_CPACK`、`INSTALL_TO_SOURCE` 等。
- **不允許在原始碼目錄建置**（除非 `-DALLOW_SAME_DIRECTORY=ON`），錯誤訊息中給的範例：

```sh
mkdir build
cd build
cmake -G"Unix Makefiles" -DINSTALL_TO_SOURCE=ON -DCMAKE_BUILD_TYPE=RelWithDebInfo ..
make install
```

### 1.4 CI 實際使用的指令（`upstream/rathena/.github/workflows/`）

- `build_servers_gcc.yml`：`./configure ... --enable-buildbot=yes CXXFLAGS='-Werror ...'` → `make clean` → `make all`
- `build_servers_cmake.yml`：`mkdir cbuild && cd cbuild && cmake -G "Unix Makefiles" .. && make`
- `build_servers_packetversions.yml`：對 `PRE`/`RE` 兩種模式 × PACKETVER `20211103`、`20200902`、`20200401`、`20180620`、`20151104` 做建置測試：
  `./configure --enable-prere=$PRERE --enable-packetver=$packetver --enable-buildbot=yes`
- 另有 `build_servers_modes.yml`、`build_servers_vip.yml`、`build_servers_msbuild.yml`、`build_servers_clang.yml`、`build_servers_cmake_osx.yml`、`npc_db_validation.yml`、`analysis_codeql.yml`。

## 2. 在原始碼中設定 PACKETVER 的位置

`upstream/rathena/src/config/packets.hpp` 中的指示：

```cpp
#ifndef PACKETVER
	/// Do NOT edit this line! To set your client version, please do this instead:
	/// In Windows: Add this line in your src\custom\defines_pre.hpp file: #define PACKETVER YYYYMMDD
	/// In Linux: The same as above or run the following command: ./configure --enable-packetver=YYYYMMDD
	#define PACKETVER 20211103
#endif
```

`src/custom/defines_pre.hpp` 預設是空的，由 `src/config/core.hpp` 最先 include。

## 3. 資料庫準備（`upstream/rathena/sql-files/README.md`）

新安裝需匯入主 schema（名稱在 `conf/inter_athena.conf` 的 `map_server_db`）：

- `main.sql`（一般資料表）
- `web.sql`（web 服務）
- `roulette_default_data.sql`（client 輪盤遊戲資料）
- `logs.sql`（建議放在另一個 schema，`log_db_db`）

若 `use_sql_db: yes`，需先用 `yaml2sql` 把 YML 轉成 SQL，再用 `tools/convert_sql.pl` 轉 mob skill DB，然後匯入對應模式（pre-re / re）的 `item_db*.sql`、`mob_db*.sql`、`mob_skill_db*.sql`。升級用 `sql-files/upgrades/upgrade_YYYYMMDD.sql`（目前最新為 `upgrade_20260225.sql`）。

`conf/inter_athena.conf` 預設所有 DB 連線都是 `127.0.0.1:3306`、帳密 `ragnarok/ragnarok`、DB 名 `ragnarok`。

## 4. 啟動

### Linux：`upstream/rathena/athena-start`

伺服器名稱在 `upstream/rathena/function.sh`：`login-server`、`char-server`、`map-server`、`web-server`。

| 指令 | 作用 |
|---|---|
| `./athena-start start [--enlog]` | 依序啟動四支（先 `check_files` 確認執行檔存在），PID 寫到 `.<name>.pid`；`--enlog` 把輸出寫到 `log/<name>.log` |
| `./athena-start stop` | 依 web → map → char → login 順序 kill |
| `./athena-start restart [delay]` | |
| `./athena-start status` | 依 pid 檔判斷 |
| `./athena-start watch [restart_count] [restart_sleep]` | 掛掉自動重啟 |
| `./athena-start val_runonce` / `valchk` | 用 valgrind 跑 |

若 `/opt/rathena` 存在且目前目錄不同，會先 cd 過去（`inst_launch_workaround`）。

### Windows：`upstream/rathena/tools/*.bat`

`runserver.bat`（自動重啟，預設 target `watch`）、`serv.bat`、`logserv.bat`、`charserv.bat`、`mapserv.bat`（`CALL serv.bat map-server.exe Map-Server`）、`webserv.bat`，以及工具用的 `csv2yaml.bat`、`yaml2sql.bat`、`yamlupgrade.bat`、`mapcache.bat`、`navigenerator.bat`。另有 `upstream/rathena/mac.rathena-start.scpt`。

### 命令列參數（`upstream/rathena/src/common/cli.cpp`）

`--help`、`--version`、`--msg-config`、`--run-once`、`--lan-config`、`--login-config`、`--char-config`、`--inter-config`、`--map-config`、`--battle-config`、`--script-config`、`--grf-path-file`、`--log-config`。（Windows 上前綴改 `/`，見 map_server_generator.md 的說明）

## 5. 工具

### `src/tool`（`upstream/rathena/src/tool/readme.md`）

| 工具 | 用途 |
|---|---|
| `csv2yaml` | 把舊 TXT/CSV DB 轉成 YAML |
| `mapcache` | 由 `conf/grf-files.txt` 列的 GRF/data 目錄讀 `.gat`、`.rsw`，產生 `db/map_cache.dat` |
| `yaml2sql` | Item/Monster YAML → SQL |
| `yamlupgrade` | YAML DB 版本升級（啟動時遇到「Database version # is not supported anymore」時使用） |

定義 `CONVERT_ALL` 可略過互動提示。

### map-server-generator（`upstream/rathena/doc/map_server_generator.md`）

`make tools` 會產出 `map-server-generator`。選項（Linux 用 `--`、Windows 用 `/`）：

| 選項 | 產出（實際路徑見原始碼） |
|---|---|
| `generate-navi` | `generated/clientside/data/luafiles514/lua files/navigation/navi_*_krpri.lub`（`src/map/navi.cpp`） |
| `generate-reputation` | `generated/clientside/data/contentdata/reputeinfodata.bson`（`src/map/pc.cpp`） |
| `generate-itemmoveinfo` | `generated/clientside/data/itemmoveinfov5.txt`（`src/map/itemdb.cpp`） |

這三個都是**給 client 用的檔案**，詳見 client-facing-notes.md。

### `upstream/rathena/tools/` 其他

`check-doc.pl`、`config.pl`、`convert_emotions.py`、`convert_monstermode.pl`、`convert_sql.pl`、`mapreg-converter.php`、`navi.py`、`update.pl`、`setup_perl.sh`、`stackdump`、`ci/`（npc/sql 驗證腳本）、`docker/`。

### Docker（`upstream/rathena/tools/docker/README.md`）

明言**不適合正式環境**。`docker-compose up -d` 起 dev container＋DB（需 3306 空閒）；`docker-compose run builder bash` 進入建置環境；DB 帳密 `ragnarok/ragnarok`；首次啟動會匯入所有 `/sql-files/*.sql`；`BUILDER_CONFIGURE` 環境變數控制 `./configure` 參數。
