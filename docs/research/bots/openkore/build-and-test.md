# 建置與測試

## 1. 為什麼要建置

OpenKore 主體是純 Perl，但有一個原生擴充庫 **XSTools**（Windows：`XSTools.dll`；Unix：`.so`；macOS：`XSTools.bundle`），以及 Windows 專用的 **NetRedirect.dll**（XKore 1 注入用）。repo 根目錄附有預編譯的 Windows 版 `XSTools.dll`、`NetRedirect.dll`。

`openkore.pl::selfCheck` 要求 `XSTools::majorVersion() == 5`。`src/XSTools.pm` 在載入失敗（例如 Perl ABI 不合）時會印「XSTools native library could not be loaded; rebuilding for the active Perl ABI.」並以 `system('make', '-C', $dir)` 自動重編（`XSTools::compile`，會先保留舊 library）。

## 2. Makefile → SCons

- `Makefile` 只是包裝（檔內註解：「We use the SCons build system … This makefile is just a wrapper」）。使用 repo 內附的 `src/scons-local-3.1.2/scons.py`。
- Python 選擇：`SCONS_PYTHON` 環境變數優先；否則依序試 `python`、`python3`，要求 Python 2.7 或 ≥ 3.5。
- Targets：`make`/`make all`（編譯）、`make test`（`cd src/test && perl unittests.pl`）、`make clean`（`scons -c`）、`make doc`（`src/doc/createdoc.pl`）、`make dist`／`make bindist`（`bash makedist.sh [--bin]`）。
- `SConstruct`：偵測平台（cygwin/win32/darwin）、Windows 用 mingw 工具鏈；macOS 透過 `brew --prefix readline` 加入 include/lib；`CheckPerl` 產生 `.perlconfig.txt`（perl 路徑、typemap、xsubpp、CORE 目錄…）；`XSTOOLS_PERL`、`XSTOOLS_REBUILD` 環境變數可指定 Perl 與強制重編。預設編譯旗標 `-Wall -O3 -pipe`。

## 3. XSTools 內容（`src/auto/XSTools/SConscript`）

| 模組 | 原始碼 | 用途 |
|---|---|---|
| PathFinding | `PathFinding/algorithm.cpp`、`PathFinding.xs` | A* 尋路（註解：預設 diagonal distance 啟發式，可改 manhattan「to mimic client」）、tile 檢查（`checkTile`、`checkPathFree`、`calcRectArea`） |
| Translation | `Translation/*.cpp`（win/unix filereader） | gettext `.mo` 讀取（`src/po/`） |
| unix | `unix/unix.xs`、`unix/consoleui.cpp` | Unix 主控台 UI（非 Windows） |
| win32 | `win32/utils.cpp`、`win32/wrapper.xs` | Windows API 包裝：列舉 process、`InjectDLL`、`ReadProcessMemory`/`WriteProcessMemory`/`VirtualProtectEx` 等（`Utils::Win32`） |
| utils | `http-reader.cpp` 等、`whirlpool-algorithm.c`、`Rijndael.cpp` + `rijndael-*-fst.c`、`aes-cfb.c` | HTTP 讀取、Whirlpool 雜湊、Rijndael/AES（登入密碼、MAC 加密用） |
| PaddedPackets | `PaddedPackets/{engine,block}.cpp`、`Algorithms/{cast,feal8,mcg_cipher,misty1,rmd128,safer,seal,snefru,tiger,turtle}.c`、`algorithms.cpp` | padded packets 雜湊（見 network-protocol.md §7） |
| misc | `misc/misc.xs`、`misc/fastutils.xs` | `makeDistMap`、`makeWeightMap` 等加速函式 |
| Benchmark | `utils/perl/Benchmark.xs` | 非 macOS 才編 |

非 Windows 會 `ParseConfig('curl-config --cflags --libs')`，並連結 readline（及可選 ncurses）。`OSL/`（OpenKore Standard Library）的 SCons 設定目前整段被註解掉。

### NetRedirect.dll（只在 win32）
`SConscript` 的「NetRedirect.dll」段：`win32/netredirect.cpp`、`win32/utils-netredirect.cpp` ＋ `thirdlib/minhook/src/{buffer,hook,trampoline}.c`、`hde/hde32.c`，`CC = 'g++'`、`LIBS = ['ws2_32']`。（只編 `hde32.c`，推論 DLL 以 32 位元 client 為目標（推論）。）

## 4. 測試

- `src/test/unittests.pl`：`Test::More`，依序跑模組：`Utils::TextReaderTest`、`Utils::DataWaitingTest`、`CallbackListTest`、`ObjectListTest`、`ActorListTest`、`WhirlpoolTest`、`RijndaelTest`、`SetTest`、`SkillTest`、`InventoryListTest`、`ItemsTest`、`HandConditionsTest`、`CastConditionsTest`、`TeleportFallbackTest`、`ShopTest`、`TaskManagerTest`、`TaskWithSubtaskTest`、`TaskChainedTest`、`TaskTalkNPCTest`、`PluginsHookTest`、`FileParsersTest`、`DynamicPortalGroupsTest`、`NetworkTest`、`RodexCoreTest`、`QuestReceiveTest`、`AreaSpellReceiveTest`、`FieldTest`、`NativeClosestWalkableTest`、`XConfTest`；Windows 另加 `HttpReaderTest`。可用參數只跑指定測試：`perl unittests.pl FieldTest`。
- 測試資料就放在 `src/test/`（`items.txt`、`portals.txt`、`resnametable.txt`、`teleport_items*.txt`、`data/`…）。
- 其他：`src/test/XSToolsCompileTest.pl`（XSTools 編譯隔離與失敗復原）、`test_makefile_python.sh`（Makefile 的 Python 偵測）、`test_windows_launchers.ps1`、`consoleui-test.cpp`、`http-reader-test.cpp`、`bus-client-test.pl`、`server.pl`。
- 外掛自帶測試：`plugins/eventMacro/test/unit_tests.pl`、`plugins/breakTime/test/unit_tests.pl`、`plugins/macro/test/`。

## 5. CI（`.github/workflows/build_XSTools.yml`）

| Job | 平台 | 主要步驟 |
|---|---|---|
| XSTools macOS | `macos-15`（arm64）、`macos-15-intel` | 編 XSTools、`lipo -archs` 驗證架構、驗證不相容 bundle 會自動重編、`XSToolsCompileTest.pl`、跑測試 |
| XSTools Windows | `windows-2022`（Python 2.7 + Strawberry Perl 5.12）、`windows-2025`（Python 3.x + Perl 5.32） | `make all` 產出 `XSTools.dll` 與 `NetRedirect.dll` 並上傳 artifact |
| PerlApp launchers | Windows | 測試隨附的 `*.exe` launcher |
| Linux | `ubuntu-22.04`（Python 2.7 + Perl 5.12）、`ubuntu-latest`（Python 3.11 + 最新 Perl） | `XSToolsCompileTest.pl`，再 `make test`、`perl plugins/eventMacro/test/unit_tests.pl`、`perl ./openkore.pl --version` |

README 徽章即此 workflow。

## 6. 發佈

- `makedist.sh`：以日期為版本（`date +%Y-%m-%d`）打包原始碼 tarball；`--bin` 打包二進位版。依各資料夾的 `Distfiles` 清單決定收哪些檔（幾乎每個子資料夾都有 `Distfiles`）。
- `script-launcher/`：Windows launcher（`launcher.cpp`、`core.cpp`、`generator.pl`/`generator.exe`）原始碼。
- `src/doc/createdoc.pl` + `Extractor.pm`：從原始碼 `##` 註解區塊產生 API 文件。
