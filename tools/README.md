# tools

C++ 命令列工具，以及把遊戲資源、rAthena 資料和翻譯表轉成 client、server 能直接讀的檔案的 Python 腳本。另外有材質放大、文件、測試和圖示的工具。

## 內容

- `CMakeLists.txt`：建 `ro_grf_tool`、`ro_lub_dump`、`ro_connect_test`、`ro_appearance_audit`，並登記 C++ 和 Python 的自我測試。
- `src/`：上面四支 C++ 工具的原始碼。
- `tests/`：C++ 工具的單元測試。
- `datagen/`：產生 client 用的資料表、編進 client 的 `.inc`、封包程式碼與測試向量。
- `twro_text/`：怪物、NPC 名稱和 NPC 對話的 twRO 中文表。
- `hd/`：用 AI 放大地圖材質，做 HD 材質包。
- `docs/`：更新與檢查 `docs/` 的索引、檢查各資料夾的 README、產生轉職指南、檢查外部網址。
- `mcp/`：讓 MCP 主機控制 `ro_client` 的轉接程式，以及實機情境腳本。
- `testing/`：技能實測、特效掃描、重構前後比對、規則檢查和自我測試。
- `skill_cases/`：技能前置條件的測試案例。
- `icons/`：每支程式的圖示和產生圖示的腳本。
- `package/`：給玩家的 `dist/` 要用的啟動檔和說明，以及把 `ro_server` 裝進去的腳本。
- `release/`：產生公開版檔案的腳本。公開版不含這個資料夾。

### 執行檔

| 執行檔 | 輸入 | 輸出 | 建置選項 |
| --- | --- | --- | --- |
| `ro_grf_tool` | GRF，或要打包的資料夾與清單 | 檔案清單、解出的檔案、新的或修改後的 GRF、地圖用到的材質清單 | `RO_BUILD_GRF_TOOL`（預設開） |
| `ro_connect_test` | 伺服器位址、帳號、封包長度表 | 登入到進地圖的過程、收到的封包統計；全部成功回傳 0 | `RO_BUILD_CONNECT_TEST`（預設開） |
| `ro_lub_dump` | 編譯過的 `.lub`，可直接從 GRF 讀 | JSON（stdout） | `RO_BUILD_LUB_TOOLS`（預設關） |
| `ro_appearance_audit` | `appearance_db.json` 和 GRF 或資料夾 | 每個物品能不能畫的 TSV 報告 | `RO_BUILD_APPEARANCE_AUDIT`（預設關） |

## 從哪裡開始看

先看 [257 資料產生器與輔助腳本設計](../docs/2-dev/25-programs/257-data-generators-design.md) 的相依圖和「從零產生 client 的全部資料」，再看 [256 命令列工具設計](../docs/2-dev/25-programs/256-command-line-tools-design.md)。

## 怎麼修改

- C++ 工具在 repo 根目錄建置。預設只建 `ro_grf_tool` 和 `ro_connect_test`，其他要開 CMake 選項：

  ```sh
  cmake -S . -B build -DRO_BUILD_LUB_TOOLS=ON -DRO_BUILD_APPEARANCE_AUDIT=ON
  cmake --build build --config Release
  cmake --install build --config Release --prefix dist
  ```

- Python 腳本不用建置。Windows 上先設 `PYTHONUTF8=1`。多數產生器把資料寫到 stdout，用 PowerShell 7 或 Git Bash 的 `>` 存檔，Windows PowerShell 5.1 會存成 UTF-16。
- 跑工具的測試：`ctest --test-dir build -C Release -R "selftest|packets_gen|packet_lengths|render_no_send|lub_dump|connect_timing" --output-on-failure`。
- 進 Git 的產物多半有 `--check`，改了來源要重新產生，見各子資料夾的 README。

## 相關文件

- [108 C++ 程式的命令列參數](../docs/1-guide/108-command-line-reference.md)
- [103 工具使用說明](../docs/1-guide/103-tools-usage.md)
- [251 全部執行檔：總覽與從零建置](../docs/2-dev/25-programs/251-programs-overview-and-build.md)
