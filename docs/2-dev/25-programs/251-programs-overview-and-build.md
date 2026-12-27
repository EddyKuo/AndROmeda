# 251 全部執行檔：總覽與從零建置

這個專案會產生 17 支執行檔：13 支 C++、4 支 C#。這份列出每一支的用途、原始碼、開關和設計文件，再給一套指令，從空白的電腦建出全部。為什麼照這個順序做，見 [202](../202-from-research-to-programs.md)。

## 1. 執行檔一覽

### 1.1 C++（CMake）

| 執行檔 | 做什麼 | 進入點 | CMake 開關（預設） | 會裝到 `dist/` | 設計 |
| --- | --- | --- | --- | --- | --- |
| `ro_client` | 遊戲 client，也能離線逛地圖 | `ro_client/src/app/main.cpp` | `RO_BUILD_CLIENT`（關） | 是 | [253](253-ro-client-design.md) |
| `ro_studio` | 資源瀏覽、紙娃娃、物品列表 | `ro_studio/src/main.cpp` | `RO_BUILD_STUDIO`（關） | 是 | [254](254-ro-studio-design.md) |
| `ro_city_viewer` | 獨立的 3D 地圖檢視器 | `ro_city/viewer/main.cpp` | `RO_BUILD_CITY`（關） | 否 | [255](255-ro-city-design.md) |
| `ro_city_export` | 把遊戲地圖匯出給 Blender | `ro_city/export/main.cpp` | `RO_BUILD_CITY`（關） | 否 | [255](255-ro-city-design.md) |
| `ro_grf_tool` | 列出、解出、檢查、打包 GRF | `tools/src/grf_tool.cpp` | `RO_BUILD_GRF_TOOL`（開） | 否 | [256](256-command-line-tools-design.md) |
| `ro_lub_dump` | 把遊戲的 Lua 資料表轉成 JSON | `tools/src/lub_dump.cpp` | `RO_BUILD_LUB_TOOLS`（關） | 否 | [256](256-command-line-tools-design.md) |
| `ro_appearance_audit` | 檢查每個職業、物品的圖檔 | `tools/src/appearance_audit.cpp` | `RO_BUILD_APPEARANCE_AUDIT`（關） | 否 | [256](256-command-line-tools-design.md) |
| `ro_connect_test` | 沒有畫面的登入測試 | `tools/src/connect_test.cpp` | `RO_BUILD_CONNECT_TEST`（開） | 否 | [256](256-command-line-tools-design.md) |
| `ro_map_survey` | 掃過所有地圖，列出載不起來的 | `ro_core/tests/manual_map_survey.cpp` | `RO_BUILD_MAP_SURVEY`（關） | 否 | [256](256-command-line-tools-design.md) |
| `ro_map_media_scan` | 找出地圖缺的貼圖和模型 | `ro_core/tests/manual_map_media_scan.cpp` | `RO_BUILD_MAP_SURVEY`（關） | 否 | [256](256-command-line-tools-design.md) |
| `ro_gps_test` | 導航的單元測試，也能手動查路線 | `ro_client/tests/gps_test.cpp` | `RO_BUILD_CLIENT` 加 `BUILD_TESTING` | 否 | [256](256-command-line-tools-design.md) |
| `ro_bgm_probe` | 試播背景音樂 | `ro_client/tests/bgm_probe.cpp` | `RO_BUILD_CLIENT` 加 `BUILD_TESTING` | 否 | [256](256-command-line-tools-design.md) |
| `ro_twro_text_replay` | 用真的對話檢查中文對照表 | `ro_client/tests/twro_text_replay.cpp` | `RO_BUILD_CLIENT` 加 `BUILD_TESTING` | 否 | [256](256-command-line-tools-design.md) |

不會安裝的程式留在 `build/<專案>/Release/`。開了 `BUILD_TESTING` 還會多出約 110 支 `*_test.exe`，由 `ctest` 執行，不用自己開。

### 1.2 C#（.NET 10）

| 執行檔 | 做什麼 | 專案 | 設計 |
| --- | --- | --- | --- |
| `ro_server` | 遊戲伺服器，登入、選角、地圖都在同一個程序 | `ro_server/src/RoServer.Host` | [258](258-ro-server-design.md) |
| `ro_bot` | 大量假玩家，做負載測試 | `ro_server/tools/RoServer.Bot` | [259](259-server-test-tools-design.md) |
| `ro_diff` | 同一組動作在兩邊各做一次，比較封包 | `ro_server/tools/RoServer.Diff` | [259](259-server-test-tools-design.md) |
| `ro_proxy` | 夾在 client 和 server 之間錄封包 | `ro_server/tools/RoServer.Proxy` | [259](259-server-test-tools-design.md) |

輸出在 `build/ro_server/bin/<專案>/Release/`。

### 1.3 程式之間的關係

```mermaid
flowchart LR
    core["ro_core<br/>靜態函式庫"]
    core --> client["ro_client"]
    core --> studio["ro_studio"]
    core --> tools["GRF、外觀稽核、<br/>連線、地圖普查工具"]
    core --> cityexp["ro_city_export"]
    cityrender["ro_city_render<br/>3D 地圖繪製"] --> client
    cityrender --> viewer["ro_city_viewer"]
    yaml["protocol/packets.yaml"] --> core
    yaml --> proto["RoServer.Protocol"]
    proto --> server["ro_server"]
    proto --> stools["ro_bot、ro_diff、ro_proxy"]
```

參數查 [108 C++ 程式](../../1-guide/108-command-line-reference.md)和 [109 C# 程式](../../1-guide/109-server-command-line-reference.md)。

## 2. 要先裝的東西

| 工具 | 版本 | 哪些程式需要 |
| --- | --- | --- |
| Git | 任何新版 | 全部 |
| Visual Studio 2026 或 Build Tools，含「使用 C++ 的桌面開發」 | MSVC 14.5 | 全部 C++ |
| CMake | 4.2 以上 | 全部 C++ |
| vcpkg，裝 `zlib`、`nlohmann-json` | triplet `x64-windows` | 全部 C++ |
| Qt，MSVC x64 版 | 6.5 以上，實測 6.8.1 | 只有 `ro_studio` |
| .NET SDK | 10.0.405 以上的 10.0 版（`ro_server/global.json`） | 全部 C# |
| Python 3，加 `pyyaml`、`pillow` | 3.10 以上 | 資料產生器、部分 `ctest` |
| Docker Desktop | 任何新版 | rAthena、`ro_server` 的 PostgreSQL、server 整合測試 |
| Blender，加 Python 套件 `numpy`、`scipy` | 見 [242](../24-city/242-payon-city-build-and-use.md) | 只有自己重做 3D 地圖時 |

第一次 configure 會自動下載固定版本的 SDL3、stb、dr_libs、cgltf、Dear ImGui、libwebp 和 Lua 5.1.5，所以要有網路。

遊戲資源不在 repo 裡。沒有資源也能建置和跑大部分測試，要看畫面才需要，準備方式見 [101](../../1-guide/101-build-server-and-client.md) §4。

## 3. 建出全部 C++ 程式

以下都在 repo 根目錄用 PowerShell 執行。

```powershell
git clone --recurse-submodules https://github.com/EddyKuo/AndROmeda.git
Set-Location AndROmeda

$vcpkgRoot = 'C:/vcpkg'                      # 換成自己的位置
$qtRoot    = 'C:/Qt/6.8.1/msvc2022_64'       # 換成自己的位置
& "$vcpkgRoot/vcpkg.exe" install 'zlib:x64-windows' 'nlohmann-json:x64-windows'
python -m pip install pyyaml pillow

$cmakeOptions = @(
    '-S', '.', '-B', 'build'
    '-G', 'Visual Studio 18 2026', '-A', 'x64'
    "-DCMAKE_TOOLCHAIN_FILE=$vcpkgRoot/scripts/buildsystems/vcpkg.cmake"
    '-DVCPKG_TARGET_TRIPLET=x64-windows'
    "-DCMAKE_PREFIX_PATH=$qtRoot"
    '-DBUILD_TESTING=ON'
    '-DRO_BUILD_CLIENT=ON'
    '-DRO_BUILD_STUDIO=ON'
    '-DRO_BUILD_CITY=ON'
    '-DRO_BUILD_GRF_TOOL=ON'
    '-DRO_BUILD_LUB_TOOLS=ON'
    '-DRO_BUILD_CONNECT_TEST=ON'
    '-DRO_BUILD_APPEARANCE_AUDIT=ON'
    '-DRO_BUILD_MAP_SURVEY=ON'
)
cmake @cmakeOptions
cmake --build build --config Release --parallel 8
cmake --install build --config Release --prefix dist
```

不裝 Qt 的話，拿掉 `CMAKE_PREFIX_PATH` 那行，把 `RO_BUILD_STUDIO` 設成 `OFF`，其他程式不受影響。

只改了一支程式時，指定 target 比較快：

```powershell
cmake --build build --config Release --target ro_client
```

其他開關：

| 開關 | 預設 | 作用 |
| --- | --- | --- |
| `RO_WITH_WEBP` | 開 | 讀 WebP 材質（HD 材質包用）。關掉就不下載 libwebp |
| `RO_SDL3_FROM_SYSTEM` | 關 | 用系統已裝的 SDL3，不自己下載 |

## 4. 建出全部 C# 程式

`ro_server` 要讀 rAthena 的資料檔。repo 裡不放副本，用目錄連結指到子模組：

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena
dotnet build ro_server/RoServer.slnx -c Release
```

要放到別的資料夾執行，用 `python tools/package/install_server.py dist` 裝進 `dist/server/`（[102 §11](../../1-guide/102-ro-server-quickstart.md#11-發佈到別的資料夾或電腦)）。測試工具用 `publish`：

```powershell
foreach ($tool in 'Bot', 'Diff', 'Proxy') {
    dotnet publish "ro_server/tools/RoServer.$tool" -c Release -o build/ro_server_tools
}
```

第一次啟動要先準備 PostgreSQL 和設定檔，見 [102](../../1-guide/102-ro-server-quickstart.md)。

要拿掉目錄連結，用 `cmd /c rmdir ro_server\rathena`，不要加 `/s`，也不要用 `Remove-Item -Recurse`，不然會連 `upstream/rathena` 的檔案一起刪掉。

## 5. 測試

```powershell
ctest --test-dir build -C Release --output-on-failure -j 4
dotnet test ro_server/RoServer.slnx -c Release
```

`dotnet test` 的整合測試會用 Testcontainers 開一個 PostgreSQL，所以 Docker 要開著。需要遊戲資源的 `ctest` 找不到檔案時會顯示略過，不算失敗。

## 6. 確認每一支都能用

沒有遊戲資源也能先檢查：

```powershell
& ./dist/ro_client.exe --help
& ./dist/ro_client.exe --list-modules
& ./build/tools/Release/ro_grf_tool.exe --help
& ./build/tools/Release/ro_connect_test.exe --help
& ./build/ro_server_tools/ro_diff.exe --help
```

`ro_server` 和 `ro_bot` 沒有 `--help`，加了也會直接啟動：`ro_server` 會去連 PostgreSQL，`ro_bot` 會開始登入假玩家。`ro_client --help` 印完用法後回傳 2，不是錯誤。

有資源以後，照 [101](../../1-guide/101-build-server-and-client.md) §4 產生外觀表，再試每一支：

```powershell
& ./build/tools/Release/ro_grf_tool.exe info assets/twro/data.grf
& ./dist/ro_client.exe --map prontera --no-prefs --appearance build/appearance_db.json assets/twro/data0.grf assets/twro/data.grf
& ./dist/studio/ro_studio.exe
```

## 7. 實測紀錄

2026-12-22 從全新的 `git clone` 開始，照 §3～§5 的指令做過一次（Windows 11、VS 2026、Qt 6.8.1）：

| 步驟 | 時間 | 結果 |
| --- | --: | --- |
| `git clone --recurse-submodules` | 5 分 4 秒 | 成功 |
| CMake configure（含下載依賴） | 2 分 15 秒 | 成功 |
| Release 編譯全部 C++ | 3 分 47 秒 | 13 支都有產生 |
| `ctest` | 11 秒 | 121 項，120 項通過，1 項略過（`ro_build_hd_pack_selftest`） |
| `dotnet build` | 27 秒 | 4 支都有產生 |
| `dotnet publish` 四支 | 不到 1 分鐘 | 成功 |

這次沒有跑 `dotnet test`，因為它要開 Docker。

## 8. 新增一支程式時要做的事

1. 決定放哪裡：和畫面無關、只讀檔案的放 `tools/src/`；只有開發時會用的放該專案的 `tests/`；有自己一套畫面的才開新資料夾。
2. 在對應的 `CMakeLists.txt` 加 `add_executable`，用 `option()` 給它一個開關。重的依賴預設關閉。
3. 要給使用者用的，呼叫根目錄 `CMakeLists.txt` 的 `ro_install_program()`，它會處理安裝、DLL 和圖示。`ro_client`、`ro_studio`，和做資料表要用的 `ro_grf_tool`、`ro_lub_dump` 會裝進 `dist/`，其他的歸在 `tools` 元件，平常不裝（[110 §6](../../1-guide/110-dist-layout.md#6-不放進去的東西)）。圖示放 `tools/icons/<程式名>.ico`。
4. 處理 `--help`，未知的參數要印錯誤並回傳非 0。現有程式還沒全部做到，見 [108](../../1-guide/108-command-line-reference.md)。
5. 更新這份的一覽表、[108](../../1-guide/108-command-line-reference.md) 的參數表，以及 [212](../21-client/212-source-layout.md) 的目錄說明。

[回開發索引](../README.md)
