# 101 從零建置本機 RO Server 與 C++ Client

本指南以 **Windows x64＋PowerShell 7.4 以上**操作。Server 指本專案 Docker Compose 裡的 rAthena 與 MariaDB，Client 指自研的 `ro_client.exe`。預設兩者跑在同一台電腦。只想看地圖時可先建置 Client 並跑離線驗證。完整線上驗收依序確認 Server、無畫面連線、圖形 Client。想一次建出全部執行檔（含 Studio、3D 地圖檢視器和 C# 的 `ro_server`），看 [251](../2-dev/25-programs/251-programs-overview-and-build.md)。 [版本矩陣](106-version-matrix.md) · [工具手冊](103-tools-usage.md)

## 1. 準備工作區和工具

| 安裝項目 | 用途及要求 |
| --- | --- |
| Git | 取得主 repo 與固定版本的子模組。 |
| Docker Desktop | Server 需要能執行 Linux 容器。安裝後先打開 Docker Desktop，再確認 Docker Engine 和 Compose 可用。 [Docker 安裝](https://docs.docker.com/desktop/setup/install/windows-install/) |
| Visual Studio 2026 或其 Build Tools | 安裝「使用 C++ 的桌面開發」、MSVC x64/x86 編譯工具與 Windows SDK。下列命令使用 CMake 的 `Visual Studio 18 2026` x64 generator。2026-12-12 在 VS 2026 Enterprise 18.11（MSVC 14.52）實測過 client、Studio 與全部 ctest。還在用 VS 2022 的話，把 generator 換回 `Visual Studio 17 2022`。 [Visual Studio 下載](https://visualstudio.microsoft.com/downloads/) |
| CMake 4.2 以上 | 主專案設定、編譯、測試及安裝。`Visual Studio 18 2026` generator 從 CMake 4.2 開始才有；用 VS 2022 時 3.23 以上就夠。 [CMake 下載](https://cmake.org/download/) |
| vcpkg | 使用 `x64-windows` triplet 安裝 zlib 及 nlohmann-json。 [vcpkg 安裝](https://learn.microsoft.com/en-us/vcpkg/get_started/get-started) |
| Python 3，加 `pyyaml`、`pillow` | 執行外觀表等資料產生器和部分 CTest。套件用 `python -m pip install pyyaml pillow` 安裝。此指南的來源資料轉向命令使用 PowerShell 7.4 以上的原生程式輸出。 |
| twRO 資源 | 使用自己準備的 GRF 與資料檔，放在 `assets/twro/`。來源和實測格式見資源筆記。 [twRO 資源準備](../5-research/51-foundations/518-grf-extraction-tools.md) |

已有工作區時，從 repo 根目錄執行最後三行。新工作區 clone 後先確認分支包含本指南與 `upstream/` 佈局。若本指南在另一條遠端分支，可在 clone 時加 `--branch 分支名稱`。

```powershell
git clone --recurse-submodules https://github.com/EddyKuo/AndROmeda.git
Set-Location AndROmeda

git submodule update --init --recursive
git submodule status
if (-not (Test-Path 'upstream/rathena/CMakeLists.txt')) { throw '請確認目前分支與子模組' }
```

確認至少有以下四個目錄。Server 建置讀 rAthena，Client 的封包表和外觀產生器還會讀其他三個參考 repo。固定 commit 由主 repo 的 gitlink 決定。 [上游版本](../5-research/501-repos.md)

```text
upstream/rathena/
upstream/Hercules/
upstream/roBrowserLegacy/
upstream/rustnarok-client/
```

在 repo 根目錄確認工具可用。之後所有命令都以這裡為工作目錄。

```powershell
git --version
cmake --version
python --version
docker info --format '{{.OSType}}'
docker compose version
```

Docker 的 `OSType` 應為 `linux`。第一次設定 Client 需要能下載 SDL3、stb、dr_libs、Lua 5.1.5 及 vcpkg 套件。 [Client 依賴](../../ro_client/CMakeLists.txt) · [Lua 工具依賴](../../tools/CMakeLists.txt)

## 2. 建置並啟動 Server

預設 rAthena 由 `upstream/rathena/` 的固定版本建置。Dockerfile 設定 **`PACKETVER=20260219`（Main）**。MariaDB 與 login、char、map 的用途和連接埠如下。 [Compose](../../server/docker-compose.yml) · [Dockerfile](../../server/rathena.Dockerfile) · [封包版本選擇](106-version-matrix.md)

| 元件 | 預設位置 | 用途 |
| --- | --- | --- |
| MariaDB | Docker 內部服務 `db` | 儲存帳號、角色與日誌。以 `db-data` volume 保存，沒有對主機發布資料庫連接埠。 |
| login-server | `127.0.0.1:6900` | 接收帳號登入，提供角色伺服器位置。 |
| char-server | `127.0.0.1:6121` | 角色列表與選角，提供地圖伺服器位置。 |
| map-server | `127.0.0.1:5121` | 地圖、戰鬥、NPC 等遊戲狀態。 |

### 2.1 第一次建置與啟動

```powershell
$composeFile = 'server/docker-compose.yml'

docker compose -f $composeFile config --quiet
docker compose -f $composeFile build rathena
docker compose -f $composeFile up -d
docker compose -f $composeFile ps
docker compose -f $composeFile logs --tail 120 db rathena
```

逐條執行。前一步出錯時先修正，再執行下一步。首次會拉 MariaDB 與 Ubuntu 映像、編譯 rAthena，還會在空白 volume 匯入 rAthena 的 `main.sql`、`logs.sql` 與測試帳號。Compose 會等資料庫健康後才啟動 rAthena。看到 `Map Server is now online.` 後再做連線測試。要追 log 可執行 `docker compose -f $composeFile logs -f rathena`，用 Ctrl+C 離開追蹤。 [啟動程序](../../server/start.sh) · [測試帳號 SQL](../../server/sql/03-test-account.sql)

測試帳號為 `tester`／`tester`，角色 `Tester`，全新資料庫的起點是 Prontera `156,191`。另有 `tester2`、`tester3` 等測試角色。現有 volume 會沿用之前儲存的角色位置與帳號資料。預設 PIN 關閉，char 與 map 公布的位址均為 `127.0.0.1`，這個設定適用於同一台電腦的測試。 [測試帳號定義](../../server/sql/03-test-account.sql) · [char 設定](../../server/conf/char_conf.txt) · [map 設定](../../server/conf/map_conf.txt)

### 2.2 日常啟停與更新

| 變更或需求 | 命令或處理方式 |
| --- | --- |
| 平常停止伺服器 | `docker compose -f $composeFile down`。下次 `up -d` 會接回原資料庫。 |
| 改了 bind mount 的伺服器設定 | `docker compose -f $composeFile restart rathena` 後看 log。 |
| 改了 Dockerfile 或更新固定 rAthena commit | 先重跑 `build rathena`，再 `up -d`。涉及 SQL schema 變更時先備份並依符合版本的上游升級腳本處理。 |
| 改了 `03-test-account.sql` | 新增內容只會自動套用到空白資料庫。要保留現有資料時，先備份，再選擇需要的變更套用到現有資料庫。 |
| 調整測試 NPC | 配置已將 `server/npc/ro_client_test.txt` 掛到容器。重新啟動 rAthena 或依 GM 測試手冊重載該檔。 [GM 手冊](104-gm-commands.md) |

需要保留帳號、角色及設定時，可先備份 SQL。下例使用 Compose 內建的本機測試資料庫帳號。

```powershell
New-Item -ItemType Directory -Force build/backups | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
docker compose -f $composeFile exec -T db mariadb-dump -u ragnarok -pragnarok --single-transaction ragnarok > "build/backups/ragnarok-$stamp.sql"
if ($LASTEXITCODE -ne 0) { throw 'MariaDB 備份失敗' }
Get-Item "build/backups/ragnarok-$stamp.sql" | Select-Object Name, Length
```

**清空資料庫只適用於可捨棄的測試環境。** `docker compose -f $composeFile down -v` 會移除資料庫 volume，帳號、角色與背包資料都會清掉。一般停止或重建 Server 使用上表指令。 [Volume 配置](../../server/docker-compose.yml)

## 3. 第一次建置 Client

### 3.1 安裝 vcpkg 套件

下例把 vcpkg 放在 `C:/vcpkg`。若已裝好，設定成實際路徑並從最後兩行開始。

```powershell
$vcpkgRoot = 'C:/vcpkg'
git clone https://github.com/microsoft/vcpkg.git $vcpkgRoot
& "$vcpkgRoot/bootstrap-vcpkg.bat"
& "$vcpkgRoot/vcpkg.exe" install 'zlib:x64-windows' 'nlohmann-json:x64-windows'
```

### 3.2 設定、編譯、測試、安裝

以下會編譯圖形 Client、封包連線測試和產生外觀表需要的 GRF／LUB 工具。Client 用 SDL3 和 OpenGL。Qt 用於選配的 Studio。 [根目錄 CMake](../../CMakeLists.txt) · [Client CMake](../../ro_client/CMakeLists.txt)

```powershell
$cmakeOptions = @(
    '-S', '.', '-B', 'build'
    '-G', 'Visual Studio 18 2026', '-A', 'x64'
    "-DCMAKE_TOOLCHAIN_FILE=$vcpkgRoot/scripts/buildsystems/vcpkg.cmake"
    '-DVCPKG_TARGET_TRIPLET=x64-windows'
    '-DBUILD_TESTING=ON'
    '-DRO_BUILD_CLIENT=ON'
    '-DRO_BUILD_STUDIO=OFF'
    '-DRO_BUILD_GRF_TOOL=ON'
    '-DRO_BUILD_LUB_TOOLS=ON'
    '-DRO_BUILD_CONNECT_TEST=ON'
)
cmake @cmakeOptions
cmake --build build --config Release --parallel
ctest --test-dir build -C Release --output-on-failure
cmake --install build --config Release --prefix dist
```

確認 `dist/` 有 `ro_client.exe` 和 `data/tables/`（[110](110-dist-layout.md)），`build/tools/Release/` 有 `ro_connect_test.exe`、`ro_grf_tool.exe`、`ro_lub_dump.exe`。若換了 generator、triplet 或工具鏈，選新 build 目錄，並在後續命令中改用該目錄。要沿用原本的 `build/`（例如從 VS 2022 升到 2026），先刪掉 `build/CMakeCache.txt`、`build/CMakeFiles/` 以及 `build/_deps/` 底下的 `*-subbuild`、`*-build`，保留 `*-src` 可以省下重新下載，再重跑 configure。vcpkg 套件和 Qt `msvc2022_64` 跟新版 MSVC 相容，不用重裝。已有同一套設定時，改完程式碼重跑 build、CTest、install 即可。 [安裝規則](../../CMakeLists.txt)

其他程式的開關：`-DRO_BUILD_CITY=ON` 建 3D 地圖檢視器和匯出工具，`-DRO_BUILD_MAP_SURVEY=ON` 建地圖普查工具，`-DRO_BUILD_APPEARANCE_AUDIT=ON` 建外觀稽核工具。每支程式的說明在 [251](../2-dev/25-programs/251-programs-overview-and-build.md) §1。

需要 **Studio** 時，把 CMake 選項改成 `-DRO_BUILD_STUDIO=ON`，並加入 `-DCMAKE_PREFIX_PATH=C:/Qt/6.8.1/msvc2022_64`，路徑用實際 Qt MSVC x64 的位置。Studio 的 CMake 要求 Qt 6.5 以上。已知 Windows 基準用 Qt 6.8.1。 [Studio CMake](../../ro_studio/CMakeLists.txt) · [Studio 使用說明](103-tools-usage.md)

### 3.3 在 Linux（WSL）建置 Studio

2026-12-08 在 WSL 的 Ubuntu 24.04.2（GCC 13.3.0、CMake 3.28.3）建過一次 `ro_studio`，Qt 是自己從原始碼編的 6.12.1。用發行版的 Qt 套件（有 fontconfig）或 CI 裝的 Qt，不需要本節的字型處理。CI 的 `ubuntu-24.04` 工作用 `jurplel/install-qt-action` 裝 Qt 6.8.1，Client 和 Studio 一起建（[ro-client.yml](../../.github/workflows/ro-client.yml)）。

**Qt 6.12.1 只編 qtbase。** 從 `qt-everywhere-src-6.12.1.zip` 只解出 `qtbase/`，用下面的設定編譯，裝到 `~/qt6.12.1`：

```sh
cmake -G Ninja ~/qtsrc/qt-everywhere-src-6.12.1/qtbase -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_INSTALL_PREFIX=$HOME/qt6.12.1 -DQT_BUILD_EXAMPLES=OFF -DQT_BUILD_TESTS=OFF \
  -DFEATURE_xcb=OFF -DFEATURE_sql=OFF -DFEATURE_network=ON
ninja && ninja install
```

那台機器沒裝 `libfontconfig1-dev` 和 `libfreetype-dev`，所以 Qt 的 `CMakeCache.txt` 裡 `FEATURE_fontconfig` 是 `OFF`，FreeType 和 HarfBuzz 用 Qt 內附的版本（`FEATURE_system_freetype`、`FEATURE_system_harfbuzz` 都是 `OFF`）。`FEATURE_xcb=OFF` 之後，`plugins/platforms/` 只剩 `offscreen`、`vnc`、`eglfs`、`linuxfb` 這類外掛，開不了 X11 視窗，所以下面都用 `offscreen` 截圖。

**建置 Studio。** nlohmann-json 裝在 `~/local`，Client 沒開：

```sh
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DRO_BUILD_STUDIO=ON \
  "-DCMAKE_PREFIX_PATH=$HOME/qt6.12.1;$HOME/local"
cmake --build build --parallel
QT_QPA_PLATFORM=offscreen ctest --test-dir build
```

這次用 commit `26259a1` 建出 `build/ro_studio/ro_studio`。CTest 25 項過了 24 項，`ro_studio_logic` 有過；沒過的 `ro_refactor_baseline_selftest` 是 WSL 的 Python 少了 Pillow（`ModuleNotFoundError: No module named 'PIL'`），跟 Studio 無關。CI 會先跑 `pip install pyyaml pillow`。

**字型。** 沒有 fontconfig，Qt 就不讀系統字型，只看 `~/qt6.12.1/lib/fonts`（或 `QT_QPA_FONTDIR` 指定的資料夾）。實測結果：

| 資料夾裡的字型 | 結果 |
| --- | --- |
| `msjh.ttc` | 中文介面全是方框 |
| `kaiu.ttf`、`arial.ttf` | 中文介面正常，職業選單裡的韓文（例如「0 NOVICE (초보자)」）還是方框 |
| `kaiu.ttf`、`arial.ttf`、`malgun.ttf` | 中文、韓文都正常 |

三個檔都從 Windows 的 `C:\Windows\Fonts` 複製（WSL 路徑 `/mnt/c/Windows/Fonts/`）：`kaiu.ttf`（標楷體）顯示中文，`arial.ttf` 顯示英數，`malgun.ttf`（Malgun Gothic）顯示韓文。`.ttc` 字型集合為什麼不能用沒有查；推論是 Qt 內附的字型資料庫在沒有 fontconfig 時沒列出 `.ttc` 裡的字型。`msjh.ttc` 留在資料夾裡不影響結果：放四個檔和只放三個 `.ttf`，紙娃娃分頁的截圖逐位元組相同。

```sh
cp /mnt/c/Windows/Fonts/{kaiu,arial,malgun}.ttf ~/qt6.12.1/lib/fonts/
cd <repo>    # 要有 assets/twro/ 和 build/appearance_db.json
QT_QPA_PLATFORM=offscreen QT_QPA_FONTDIR=$HOME/qt6.12.1/lib/fonts \
  ~/ro-linux/build/ro_studio/ro_studio --tab 1 --screenshot /tmp/x.png
```

`--tab 0`（資源瀏覽，加 `--preview "data/sprite/몬스터/poring.spr"`）和 `--tab 2`（物品列表，加 `--item-filter 天使`）也截圖看過：中文標籤、韓文路徑 `data/sprite/몬스터/` 和物品名稱都正常（參數見 [工具使用說明](103-tools-usage.md) §3.5）。Linux 上記住的 GRF 和外觀表路徑存在 `~/.config/ro-research/ro_studio.conf`，不是 Windows 登錄檔（`QSettings`；組織名稱 `ro-research` 在 `ro_studio/src/main.cpp` 設定）。

### 3.4 程式圖示

Windows 上每個執行檔都有自己的圖示：仙女座星座加上銀河，每個程式用不同底色，工具類另外標上名稱（GRF、LUB、SERVER 等）。圖是 `tools/icons/make_icons.py` 用 Pillow 畫的，沒有用到遊戲素材。

- C++ 程式：圖示在 `tools/icons/<程式名>.ico`，`CMakeLists.txt` 的 `ro_install_program` 會自動產生 `.rc` 並嵌進執行檔。新程式只要放一個同名的 `.ico`，就會自動套用。
- ro_server 的程式（`ro_server`、`ro_bot`、`ro_diff`、`ro_proxy`）：圖示放在各自的專案資料夾，由 `.csproj` 的 `ApplicationIcon` 指定。
- 改了顏色或文字以後，重跑 `python tools/icons/make_icons.py`；加上 `--preview 檔名.png` 會另外輸出一張總覽圖。

## 4. 準備 Client 資源和外觀表

最小建議佈局如下。GRF 提供地圖、貼圖和角色圖。物品名稱與外觀 ID 還需要 `iteminfo_new.lub` 和其餘資料表。

```text
assets/twro/
  data0.grf
  data.grf
  event.grf                  # 有才放
  System/
    iteminfo_new.lub
  BGM/                       # 選配
```

檢查 GRF 能被工具打開，再產生外觀表。明確列出的 GRF 按順序掛載，後面優先。此處用一份 `$grfs` 給產生器和 Client，讓查找順序一致。 [GRF 實測](../5-research/51-foundations/518-grf-extraction-tools.md) · [外觀表選項](103-tools-usage.md#5-build_appearancepy產生外觀表)

```powershell
& ./build/tools/Release/ro_grf_tool.exe info assets/twro/data.grf

$grfs = @('assets/twro/data0.grf')
if (Test-Path -LiteralPath 'assets/twro/event.grf') {
    $grfs += 'assets/twro/event.grf'
}
$grfs += 'assets/twro/data.grf'

$appearanceArgs = @(
    '--grf-tool', 'build/tools/Release/ro_grf_tool.exe'
    '--lub-tool', 'build/tools/Release/ro_lub_dump.exe'
    '--tables', 'assets/twro/data.grf'
    '--job', '0:초보자'
    '--job-reference', 'upstream/roBrowserLegacy/src/DB/Jobs'
    '--status-reference', 'upstream/roBrowserLegacy/src/DB/Status'
    '--effect-reference', 'upstream/roBrowserLegacy/src/DB'
    '--skill-effect-extra', 'upstream/rustnarok-client/src/fx/effects.txt'
    '--status-effect-extra', 'upstream/rustnarok-client/src/fx/effects.txt'
    '--item-info', 'assets/twro/System/iteminfo_new.lub'
    '--item-db', 'upstream/rathena/db/re/item_db_equip.yml'
    '--item-db', 'upstream/Hercules/db/re/item_db.conf'
)
python tools/datagen/build_appearance.py @appearanceArgs @grfs > build/appearance_db.json.tmp
if ($LASTEXITCODE -ne 0) { throw '外觀表產生失敗' }
python -m json.tool build/appearance_db.json.tmp > $null
if ($LASTEXITCODE -ne 0) { throw '外觀表不是有效 JSON' }
Move-Item -LiteralPath build/appearance_db.json.tmp -Destination build/appearance_db.json -Force
```

如果換了素材、外觀資料來源或產生器，再重跑這一步。先產生到暫存檔，驗證成功才覆蓋原表。下列補充資料依驗收範圍追加，從各頁的產生指令開始。

| 要驗證的功能 | 資料與做法 |
| --- | --- |
| 背景音樂 | 把合法取得的音樂資料放進 `assets/twro/BGM/`，啟動加 `--bgm-dir assets/twro/BGM`。 |
| twRO 怪物名、NPC 名稱及對話 | 產生 `build/twro_text.tsv`。 [twRO 文字產生流程](../3-features/34-text/341-twro-text.md) |
| 物品冷卻提示 | 產生 `build/item_delay_db.tsv`，放在外觀表旁。 [物品延遲資料](../3-features/32-skills/327-cooldown-fan.md) |
| 魔物屬性圖示 | 產生 `build/mob_element_db.tsv`，放在外觀表旁。 [屬性圖示](../3-features/33-ui/339-mob-elements.md) |
| 大地圖的掉落物、`/drops` 視窗 | 先有 `build/agent_catalog.tsv`，再產生 `build/mob_drops.tsv`，兩個都放在外觀表旁。 [產生方式](../2-dev/25-programs/257-data-generators-design.md) |
| 任務、寵物、附魔、導航等視窗資料 | 依功能產生對應 TSV。 [工具手冊](103-tools-usage.md) |
| 自動遊玩外掛 ro-agent | 產生 `build/agent_catalog.tsv`，放在外觀表旁；沒有它，外掛查不到物品重量、價格與怪物種族等資料。 [產生方式](../2-dev/25-programs/257-data-generators-design.md) 再打包外掛，裝到 `dist/ro-agent/`，從裡面的 `開始.cmd` 開始玩。 [ro_agent](../../ro_agent/README.md#打包與安裝) |

## 5. 確認 Client 與 Server 能正常運作

### 5.1 先做離線畫面檢查

沿用上一節的 `$grfs`。此步能先確認 Client 啟動、讀 GRF、載入外觀表及渲染地圖。

```powershell
& ./dist/ro_client.exe --map prontera --no-prefs --appearance build/appearance_db.json @grfs
```

預期可見 Prontera 地圖與可操作角色。要留下可比對的畫面，可在同一命令上加入 `--screenshot build/prontera-smoke.bmp --screenshot-frame 60`，存檔後會結束。 [Client 啟動參數](../../ro_client/src/app/client_options.cpp) · [截圖流程](../../ro_client/src/app/client_app.cpp)

### 5.2 用命令列先驗證三段連線

```powershell
& ./build/tools/Release/ro_connect_test.exe --host 127.0.0.1 --port 6900 --user tester --password tester --char Tester --stay 5
if ($LASTEXITCODE -ne 0) { throw '尚未完成 login、char、map 三段連線' }
```

預期輸出包含讀到的封包表、登入／選角過程，以及進入地圖的結果。用同一帳號接著進 GUI 前，若看到角色仍在線上訊息，稍等再試。封包表是從 rAthena `20260219 Main` 產生的 `packet_lengths_20260219.txt`，`cmake --install` 會放在執行檔旁邊，程式會自己找到；要換表才加 `--packet-lengths`。 [封包表產生方式](../2-dev/21-client/213-packet-table.md) [連線測試說明](103-tools-usage.md#112-ro_connect_test) · [M1B 封包表](../5-research/53-server/535-m1b-packets-20260219.md)

### 5.3 啟動圖形 Client 進入測試地圖

```powershell
& ./dist/ro_client.exe --online --host 127.0.0.1 --port 6900 --appearance build/appearance_db.json @grfs
```

在登入畫面輸入 `tester`／`tester`，選伺服器與角色 `Tester`，確認能進地圖、走動和與 NPC 對話。第一台本機 Server 應以第 2 節的預設位置測試。若要驗收技能或地形的 MCP 測試，再依控制介面文件打開測試模式。 [線上模式](103-tools-usage.md#41-線上模式--online) · [MCP 工具與測試](../2-dev/21-client/214-mcp-control.md)

### 5.4 改用自研的 `ro_server`

`ro_server` 是 C# 寫的伺服器，可以取代第 2 節的 rAthena。建置要 .NET SDK 10.0.405 以上的 10.0 版，並用目錄連結讓它找到 rAthena 的資料檔：

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena
dotnet build ro_server/RoServer.slnx -c Release
```

PostgreSQL、設定檔和啟動方式見 [102](102-ro-server-quickstart.md)。

## 6. 排查最常見的失敗

| 現象 | 先查的項目 |
| --- | --- |
| Docker CLI 能執行但無法連到 Engine | 啟動 Docker Desktop，檢查 `docker info` 和 Linux 容器模式。 |
| Compose 找不到 Dockerfile 或 SQL | 確認命令在 repo 根目錄，且 `upstream/rathena/` 已初始化。先執行 `docker compose -f server/docker-compose.yml config --quiet`。 |
| MariaDB 不健康或 Map Server 尚未上線 | 看 `docker compose -f server/docker-compose.yml ps` 和兩個服務的 log，分辨 SQL 初始化、資料庫連線或 rAthena 啟動錯誤。 |
| 6900 已被使用或連不上 | 用 `Test-NetConnection 127.0.0.1 -Port 6900` 檢查；進到選角或換圖失敗也查 6121、5121。若改了公開埠，連同伺服器宣告的 char／map 位址與連接埠一起核對。 |
| GUI 可登入，但選角或進地圖失敗 | 先跑 `ro_connect_test`。查三段連線、PIN 狀態、`PACKETVER`、封包表以及具體失敗訊息。 |
| CMake 找不到 MSVC、ZLIB 或 nlohmann_json | 檢查 VS C++ 工作負載與 Windows SDK，核對 vcpkg 安裝的 `x64-windows` 與 `CMAKE_TOOLCHAIN_FILE`，並檢查 build cache 的 generator。 |
| 找不到 `ro_lub_dump.exe` 或 Client | 重新 configure，確認 `RO_BUILD_LUB_TOOLS`／`RO_BUILD_CLIENT` 為 ON，再跑 Release build 及 install。 |
| Client 找不到 GRF、封包表，或角色缺圖 | 先跑 GRF 檢視，明確指定 `--packet-lengths`、`--appearance` 與 `$grfs`。核對後掛優先順序、`System/iteminfo_new.lub` 與外觀表生成結果。 |
| 修改後仍跑到舊行為 | 對照 `build/ro_client/Release/ro_client.exe` 與 `dist/ro_client.exe` 的時間，重跑 build 和 install，並確認啟動路徑。 |

## 7. 驗收完成條件

- [ ] `git submodule status` 顯示 `upstream/` 下的固定版本。
- [ ] Compose 的資料庫健康，rAthena log 顯示 map server 已上線。
- [ ] Release 建置成功，CTest 通過，`dist/` 有 Client，`build/tools/Release/` 有所需工具。
- [ ] GRF 可讀，外觀表是有效 JSON，離線 Prontera 可繪製。
- [ ] `ro_connect_test` 能登入、選角並進入地圖。
- [ ] 圖形 Client 能以測試帳號進場、移動及開啟 NPC 對話。
- [ ] 要用自動遊玩外掛時：`dist/data/tables/agent_catalog.tsv` 和 `dist/ro-agent/program/ro-agent/plugin.json` 都在，從 `dist/ro-agent/開始.cmd` 開的遊戲輸入 `/plugin` 看得到 ro-agent。直接點 `ro_client.exe` 開的不會列出來。

回報失敗時保存所用 commit、磁碟路徑、`PACKETVER`、命令及第一個失敗步驟。Server log、截圖、封包錯誤有助於重現。 [版本與實測紀錄](106-version-matrix.md)

[回使用說明索引](README.md)
