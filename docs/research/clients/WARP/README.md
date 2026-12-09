# WARP（Win App Revamp Package）研究筆記：索引與總覽

> 來源：`upstream/WARP/`（GitHub `Neo-Mind/WARP` 的 clone，最後一筆 commit 是 2026-05-07 的 merge PR #202「add-spanish-latam-translation」）。
> 本資料夾的文件只整理 repo 裡「實際看得到」的內容；沒看到的就不寫。文中路徑一律以 repo 根目錄為根，例如 `upstream/WARP/Scripts/Init/Roc.mjs`。
> repo 是唯讀參考資料，這裡沒有修改任何 repo 內的檔案。

## 一句話說明

WARP 是一套「用 JS（ECMA-262）腳本查詢與修補 32 位元 Windows 執行檔」的工具。核心工具用 C++／Qt 寫成（只附 Windows 編譯好的二進位），對外提供 `Exe`、`Warp`、`System` 等 JS API；這個 repo 主要內容是**針對 Ragnarok Online 官方 client（Ragexe 系列）的 patch／extension 腳本**，可以看成 NEMO patcher 的後繼者（repo 內有 NEMO patch 編號對照表）。

- 授權：GPL-3.0（`upstream/WARP/LICENSE`）
- 支援平台：README 寫「目前只有 Windows 版」（`upstream/WARP/README.md` → Supported Platforms）
- 作者：主要是 Neo-Mind；許多 patch 來自 Shinryo、Ai4rei/AN、Andrei Karas (4144)、CH.C (jchcc)、Secret、llchrisll 等（見各 `upstream/WARP/Patches/*.yml` 的 `author` 欄位）

## 文件索引

| 檔案 | 內容 |
|---|---|
| [architecture.md](architecture.md) | WARP 怎麼跑：Qt 前端＋JS 腳本引擎、腳本載入順序（Support → Init → Patches/Extensions）、`.qjs/.mjs/.ejs` 三種腳本、Exe 物件模型（PHYSICAL/VIRTUAL 位址、DIFF 區段）、pattern scan 寫法 |
| [usage.md](usage.md) | 以 repo 內容為準的使用方式：Main GUI、Test Bench、Script Editor、Session 檔、Settings、NEMO profile 轉換、拖放 |
| [patches-catalog.md](patches-catalog.md) | 全部 262 個 patch（59 個群組、9 個 yml 檔）依類別整理，含中文一句話說明、推薦標記、相依／互斥 |
| [extensions.md](extensions.md) | 5 個 Extension（Get Packet Keys、Extract txt names、Extract msgstringtable、Dump Import Table、Generate MapEffect Plugin） |
| [scripting-api.md](scripting-api.md) | 腳本 API：`Exe.*`／`Warp.*`／`System.*` 實際用法統計、Support 函式庫（指令產生器、萬用字元、AutoHook、Filler）、Init 模組（ROC、PACKET、LANGTYPE、LUA…）、patch 生命週期 hook |
| [repo-layout.md](repo-layout.md) | 目錄逐一說明：Tables/、Inputs/、Languages/、Styles/、win32/、Outputs/、Fonts/、Images/、.github/、.gitmodules |
| [client-facing-notes.md](client-facing-notes.md) | **重點**：從 patch 腳本反推的官方 client 內部行為（登入伺服器選擇、clientinfo.xml／sclientinfo.xml、封包加密 key、GRF/data 讀取、lua/lub 載入、職業／髮型表、硬編碼上限、各版本差異） |

## 快速總覽

### repo 主要組成
- `upstream/WARP/Patches.yml` → `include` 了 `upstream/WARP/Patches/*.yml`（patch 的標題、說明、作者、推薦、`needs`、群組 `mutex`）
- `upstream/WARP/Extensions.yml` → 5 個 extension 的描述
- `upstream/WARP/Scripts/`
  - `Support/`：通用函式庫（x86 指令產生器、hex 字串工具、ModRM/SIB/Instr 類別、AutoHook…）
  - `Init/`：每次載入新的 exe 都會執行的初始化模組（從 client 擷取 langtype 位址、封包 key、data.grf 參考點、Lua 介面…）
  - `Patches/`：164 個 patch 實作檔（159 個 `.qjs`，5 個是加密的 `.ejs`）
  - `Extensions/`：5 個 extension 實作
- `upstream/WARP/Inputs/`：patch 用的輸入檔（翻譯表、封包 key 對照表、自訂職業 lub、DLL 規格、範例 DATA.INI…）
- `upstream/WARP/Tables/`：NEMO patch 編號 → WARP patch 名稱、NEMO 輸入變數對照
- `upstream/WARP/win32/`：Windows 版工具本體（`WARP.exe`、`WARP_console.exe`、`WARP_bench.exe`、`GATE.dll`、`YAML.dll`、Qt5 DLL 等）——只有二進位，未讀內容

### 值得注意的現況
- `upstream/WARP/Patches.yml` 的 `include` 列了 11 個檔，但 `Patches/Misc.yml` 與 `Patches/Premium.yml` **在 repo 裡不存在**，實際只有 9 個 yml。
- `.gitmodules` 指向 `Wiki`（`https://github.com/Neo-Mind/WARP.wiki.git`），但 clone 下來**沒有 `upstream/WARP/Wiki/` 目錄**（submodule 未初始化）。所以 API 正式說明文件不在本地，`scripting-api.md` 是從腳本實際用法與 CHANGELOG 反推的。
- README 提到的 `Settings.yml`、`LastSession.yml` 是執行時產生的檔，repo 裡沒有。
- CHANGELOG 最新一段是 2024-08-07：「Fixed Init modules to work with latest clients (i.e. 2024)」，並註明 LUA 相關仍待驗證（`upstream/WARP/CHANGELOG.md`）。

### 最重要的 client 相關發現（摘要，細節見 [client-facing-notes.md](client-facing-notes.md)）
1. client 以字串 `rdata.grf` 是否存在判斷 Renewal、以 `Software\Gravity Soft\RenewSetup Zero` 判斷 Zero（`upstream/WARP/Scripts/Init/Roc.mjs`）。
2. 2008-11 以後的 client 先找 `sclientinfo.xml`（Sakray）再找 `clientinfo.xml`；之前固定 `clientinfo.xml`（同上）。
3. 封包混淆 key 在 2011-08-17 之後的 client 才有；三把 key 可能是 PUSH 給 key setter、在 `ObfuscateOrInit` 內 MOV、或被虛擬化（需查 `Inputs/PacketKeyMap.yml`）（`upstream/WARP/Scripts/Init/Packet.mjs`）。
4. langtype 存在全域 `g_serviceType`，透過字串 `america` 附近的 `mov [g_serviceType], 1` 找到；`g_serverType` 則從 `sakray` 找（`Init/LangType.mjs`、`Init/ServerType.mjs`）。
5. 「Read data folder first」就是強制全域旗標 `g_readFolderFirst` 為真（`upstream/WARP/Scripts/Patches/DataFolderFirst.qjs`）。
