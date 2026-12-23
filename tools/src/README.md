# tools/src

四支 C++ 命令列工具的原始碼。檔案解析全部在 `ro_core`，這裡只處理參數和輸出。資料寫到 stdout，進度和錯誤寫到 stderr。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `grf_tool.cpp` | `ro_grf_tool` 的子命令：`info`、`list`、`verify`（檢查內容能不能解開）、`extract`、`pack`（資料夾或清單打包成 GRF）、`replace`（只把指定檔案寫進既有 GRF）、`undo`（收回上一次 `replace`）、`map-textures`（列出或解出地圖用到的材質） |
| `lub_dump.cpp` | `ro_lub_dump`：在限制指令數和記憶體的 Lua 5.1 裡執行 `.lub`，把資料表轉成 JSON。非 ASCII 字串以原始位元組輸出，由讀取的腳本決定編碼。`--record` 記下函式呼叫 |
| `connect_test.cpp` | `ro_connect_test`：不開畫面，登入、選角、進地圖並停留一段時間，統計收到的封包，可以重複連線 |
| `appearance_audit.cpp` | `ro_appearance_audit`：確認外觀表用到的 SPR／ACT／PAL 都能解析，每個職業和性別在八個方向都畫得出來，每個物品至少有一個職業能顯示 |
| `connect_timing.hpp` | `ro_connect_test` 的接收期限和整數參數解析，獨立出來讓 `tools/tests/` 不需要伺服器也能測 |
| `utf8_args.hpp` | Windows 上用 `GetCommandLineW` 取得原始參數再轉成 UTF-8，避免韓文的 GRF 路徑在進到程式前就遺失 |

`ro_map_survey` 和 `ro_map_media_scan` 不在這裡，它們和 `ro_core` 一起建。

## 怎麼修改

- 建置選項和指令見 `tools/CMakeLists.txt` 與 [256 §2.3](../../docs/2-dev/25-programs/256-command-line-tools-design.md)。`ro_lub_dump` 在 configure 時會下載 Lua 5.1.5 原始碼並修補 `lundump.c`。
- 回傳值的慣例：0 成功、1 執行失敗、2 參數錯誤。
- 不覆蓋既有檔案，或先寫暫存檔再改名，中斷時不留下寫一半的檔案。
- 新增或改了參數，同步更新 [108](../../docs/1-guide/108-command-line-reference.md)。新增一支工具時，在 `tools/icons/make_icons.py` 加圖示。
- 改完跑 `ctest --test-dir build -C Release -R "lub_dump|connect_timing" --output-on-failure`。

## 相關文件

- [256 命令列工具設計](../../docs/2-dev/25-programs/256-command-line-tools-design.md)
- [103 工具使用說明](../../docs/1-guide/103-tools-usage.md)
