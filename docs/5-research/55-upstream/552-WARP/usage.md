# WARP 使用方式（以 repo 實際內容為準）

> 本地沒有 Wiki（`.gitmodules` 指向 `WARP.wiki.git`，但 `upstream/WARP/Wiki/` 未 clone），README 的「Quick Links」段也是空的。所以這份只整理 `upstream/WARP/README.md`、`upstream/WARP/CHANGELOG.md`、各資料夾 README 與腳本能確認的部分。GUI 細節（按鈕位置等）repo 沒寫，這裡不臆測。

## 1. 執行環境與檔案

- 平台：只有 Windows（`upstream/WARP/README.md` → Supported Platforms）。
- 執行檔在 `upstream/WARP/win32/`（README 稱為 `<os_specific_folder>`）：
  - `WARP.exe`：主程式（CHANGELOG 稱為 **Main GUI**）
  - `WARP_bench.exe`：推測對應 **Test Bench**（CHANGELOG 中與 Main GUI 並列的第二個 GUI；以檔名判斷）
  - `WARP_console.exe`：主控台版本（repo 沒有使用說明）
  - `GATE.dll`、`YAML.dll`、Qt5 系列 DLL、`plugins/platforms/qwindows.dll`、`qml/QtQuick*` 外掛
- 工具會讀寫 repo 根目錄的：
  - `Patches.yml`、`Extensions.yml`（patch／extension 定義）
  - `Settings.yml`（工具設定，執行時產生，repo 內沒有）
  - `LastSession.yml`（上次套用 patch 的 session，執行時產生，repo 內沒有）
  - `Fonts/`（「All fonts contained in here are automatically loaded. NovaFlat is used as default.」）
  - `Languages/`、`Styles/`（介面語言與樣式，可選）
  - `Inputs/`（「Use this folder to store all your input files for Patches & Extensions」，`upstream/WARP/Inputs/README`）
  - `Outputs/`（「Use this folder to put all the files generated from Patches & Extensions. It is available as OUTDIR in script」，`upstream/WARP/Outputs/README`）

## 2. 基本流程（Main GUI）

依 CHANGELOG 拼出的流程：

1. 開啟 `WARP.exe`，載入官方 client 執行檔（可直接把 exe 或 session YAML 拖進 Main GUI，CHANGELOG 2021-10-27 v1.5.2）。
2. 載入時工具執行 `Scripts/Init/` 所有腳本（擷取 client 版本、langtype 位址等），並對每個 patch 跑 `validate`；不適用此 client 日期／類型的 patch 會被排除。
3. 從 Patch List 勾選 patch。部分 patch 會跳出 **Input Dialog** 要求輸入（數值、顏色、檔案、字型、多選…），資料型別見下方。
   - `Patches/*.yml` 的 `recommend: yes` 標記推薦 patch（共 39 個，見 [patches-catalog.md](patches-catalog.md)）。
   - `mutex: true` 的群組只能選一個（例如 `LoginMode`、`IncrHairs`、`MultiGRFs`）。
   - `needs:` 表示相依（例如 `CancelToLogin` needs `RestoreLoginWindow`；三個 `Custom*Key` needs `NoEncrForLC`；`NoPassEncr` needs `UseOldLogin`）。
   - 部分 patch 會在腳本內主動取消衝突 patch，例如選 `NoPacketEncr` 會把 `CustomEncKeys` 群組成員全部取消（`Scripts/Patches/DisableEncr.qjs`），選 `CustomJobs` 會取消 `TranslateTaekwon`（`Scripts/Patches/CustomJobs.qjs`）。
   - 一次選多個 patch 時可按 `Ctrl+Q` 中斷（CHANGELOG 2021-07-05 段）。
4. 套用後輸出新的 exe（Target Exe）。Settings 可選擇同時產生 session 檔、`.secure.txt` 檔（CHANGELOG 2021-06-22 段）。
5. 部分 patch 套用後會詢問是否把輔助檔複製到 client 目錄，例如：
   - `CustomJobs` → 複製 `Inputs/Luafiles514/Lua Files/JobInfo/*.lub` 到 `data`（`$copyCJLub`）
   - `CustomShields` → 複製 ShieldTable lub（`$copyCSLub`）
   - `NoCDefender` → 複製 `Inputs/CDClient.dll`（`$copyNCDdll`）

## 3. Session 檔

- 記錄選了哪些 patch 及其輸入值；也記錄輸入值的型別（CHANGELOG 2021-10-27）。
- Test Bench 存 session 時還會記錄選了哪些 extension、Test Dir 與 tester exe（CHANGELOG 2021-08-19）。
- Settings 有「載入 session 時保留目前輸入值」的選項。
- 可以把 NEMO profile 轉成 WARP session（內建 extension，CHANGELOG 2021-08-19；對照表在 `upstream/WARP/Tables/`）。

## 4. Test Bench

- 一次對一個資料夾裡的多個 client exe 跑所有 patch／extension，檢查哪些 pattern 失效（從 CHANGELOG「Test Dir」「tester exes」「stop running tests when the first error is encountered」推得）。
- 可把 Test Folder 或 session YAML 拖進去。
- 腳本中的 `Warp.TestMode` 為真時，patch 會略過部分互動或互斥處理（例如 `NoPacketEncr`、`CustomJobs` 只在非 TestMode 時才去取消衝突 patch）。
- 語言檔 `Languages/template_yml` 裡 Test Bench 的分頁名稱是 `Patches / Extensions / Testers / Results`。

## 5. Script Editor／Script Window

- 可直接輸入 JS 在目前載入的 exe 上執行（CHANGELOG 提到 **Script Editor**、**Output** 區、`Warp.clearEditor`、`Warp.clearOutput`）。
- Init 模組大多提供 `debug()` 函式（如 `ROC.debug()`、`PACKET.debug()`、`LANGTYPE.debug()`），可在 Script Editor 呼叫，印出擷取到的位址與狀態（`upstream/WARP/Scripts/Init/*.mjs`）。

## 6. Settings（CHANGELOG 2021-06-22）

Main GUI：
- 顯示 Build Version（連同 Build Date）
- 啟用／停用 EPI（repo 沒說明 EPI 是什麼）
- 產生 `.secure.txt`
- 隨 Target Exe 產生 session 檔
- 載入 session 時保留輸入
- 儲存 Main／Script 視窗大小為預設

Test Bench：
- 載入 session 時保留輸入
- 遇到第一個錯誤就停止測試
- 儲存視窗大小為預設

## 7. 使用者輸入型別（`Exe.GetUserInput` 的 `D_*`）

腳本實際用到：`D_Text`、`D_Bool`、`D_Int8`、`D_Uint8`、`D_Int16`、`D_Uint16`、`D_Int32`、`D_Uint32`、`D_Hex`、`D_Color`、`D_Choice`、`D_MultiChoice`、`D_InFile`、`D_OutFile`、`D_Folder`、`D_FontName`、`D_FontSize`、`D_VecI8`、`D_VecU8`、`D_VecI16`、`D_VecU16`、`D_VecU32`。CHANGELOG 另提到 `D_Float`、`D_VecF`。

- 呼叫格式：`Exe.GetUserInput('$變數名', D_型別, 標題, 提示, 預設值, {min, max, saveDefault, choices, filters...})`；回傳 `false` 表示使用者取消。
- 變數名以 `$` 開頭的會存入 session；`$$` 開頭的用在 extension（例如 `$$keyOutput`）。
- `D_Color` 的 `format` 約束決定位元組順序；RO patch 一律用 `ROC.ClrSettings = {format: 'BGR'}`（`upstream/WARP/Scripts/Init/Roc.mjs`）。

## 8. 介面自訂

- 語言：把 `Languages/template_yml` 複製成 `Languages/<名稱>.yml`，取消註解要改的項目；支援 `RTL: yes`。現有：`ภาษาไทย.yml`（泰文）、`Portuguese (BR).yml`、`Spanish (Latam).yml`。
- 樣式：`Styles/template_yml` → `Styles/<名稱>.yml`；現有 `Dark_Mode.yml`。可改圓角、字型、圖片路徑、顏色（含 `linkText`）。

## 9. 回報問題

`.github/ISSUE_TEMPLATE/bug_report.md` 要求附上：Patch/Extension 名稱、Tool Feature、受影響的 Build Dates、OS。
