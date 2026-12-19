# WARP 架構：怎麼執行、怎麼找 code、怎麼改 exe

> 路徑以 repo 根目錄為根。WARP 的 C++ 原始碼**不在這個 repo**，只有 `upstream/WARP/win32/` 底下編好的執行檔；以下對工具本體的描述來自 `upstream/WARP/README.md`、`upstream/WARP/CHANGELOG.md` 與腳本的實際用法。

## 1. 兩層結構

```
┌──────────────────────────────────────────────┐
│ C++ / Qt5 工具（upstream/WARP/win32/）                 │
│  WARP.exe（Main GUI）、WARP_bench.exe（Test   │
│  Bench）、WARP_console.exe、GATE.dll、YAML.dll│
│  ─ 讀 PE、做搜尋、暫存修改、輸出新 exe        │
│  ─ 內嵌 JS 引擎（Qt QML/JS，見 Qt5Qml.dll）   │
│  ─ 對腳本暴露 Exe / Warp / System / TextFile │
│    / BinFile 等物件                            │
└──────────────────────────────────────────────┘
                 ▲ 呼叫
┌──────────────────────────────────────────────┐
│ JS 腳本（upstream/WARP/Scripts/）                      │
│  Support/  通用函式庫（.qjs / .mjs）          │
│  Init/     每次載入 exe 都跑的初始化模組      │
│  Patches/  patch 實作（函式名 = patch ID）    │
│  Extensions/ extension 實作                   │
└──────────────────────────────────────────────┘
                 ▲ 描述
   Patches.yml / Patches/*.yml / Extensions.yml
   （標題、說明、作者、推薦、needs、mutex 群組）
```

- README 原文：「The core tools were written in C++ utilizing the versatile Qt Framework, while the tools themselves provide APIs extending traditional JS for writing the scripts.」（`upstream/WARP/README.md`）
- 推測 JS 引擎是 Qt 的 QJSEngine（`win32/` 內有 `Qt5Qml.dll`、`Qt5Quick.dll` 等），但 repo 沒有直接寫明，以 DLL 檔名判斷。

## 2. 三種腳本副檔名

| 副檔名 | 意義 | 依據 |
|---|---|---|
| `.qjs` | 一般腳本，在全域環境執行（patch、support 都是這種） | `upstream/WARP/README.md` 目錄樹 |
| `.mjs` | ES module。檔內 `// MODULE_NAME => XXX` 定義模組名（沒寫就用檔名）；只載入一次，export 的變數只能在模組內更新；**不能加密** | `upstream/WARP/CHANGELOG.md` 2021-08-19 段 |
| `.ejs` | 加密腳本，可保留明文授權標頭。CHANGELOG 說「Do not try to create this manually」，由 `Warp.EncryptFile` 產生、`Warp.LoadEJS` 載入 | `upstream/WARP/CHANGELOG.md` 2021-08-19 段 |

repo 內的 `.ejs`：`Scripts/Patches/EnableIcon.ejs`、`HideBuildInfo.ejs`、`HidePacketsFromPEEK.ejs`、`PreviewInTrader.ejs`、`RestoreClientInfo.ejs`。打開只看得到授權標頭，後面是二進位（內含 `W.A.R.P.E.D.` 標記），所以這 5 個 patch（含 `RestoreIcon`/`CustomIcon`、`RestoreClientInfo`）的實作細節**無法閱讀**，只能看 yml 描述。

## 3. 腳本載入與初始化流程

依各資料夾的 README 與 `Initializer.qjs`：

1. `Scripts/Support/`：「Contains all scripts which add supporting data & functions for Patches & Extensions」（`upstream/WARP/README.md`）。例如 `Constants.qjs` 定義萬用字元、`Instructions*.qjs` 定義指令產生器、`AllFuncs.qjs` 定義 `AutoHook` 等。
2. `Scripts/Init/`：「All the scripts in this folder will be loaded each time a new Executable is loaded.」（`upstream/WARP/Scripts/Init/README`）
   - `Scripts/Init/Initializer.qjs` 依序呼叫：
     `CACHE.init()` → `ROC.load()` → `DGRF.init()`、`WINMGR.init()`、`LANGTYPE.init()`、`SRVRTYPE.init()`、`LUA.init()`、`PACKET.init()`、`MBAR.init()`、`FONTAIN.init()`、`WINMKR.init()`、`SSN.init()` → 幾組 `CACHE.setup(...)`（Case-insensitive、Custom skill、EncKeys、MobHP、ButtonTbl 共用標籤）→ `InitFnStore()`。
   - 注意只有 `ROC.load()` 是立即掃描；其他模組 `init()` 只是重設，等 patch 需要時才 `load()`（lazy，結果與錯誤會快取，見各模組的 `Valid`/`ErrMsg` 寫法）。
3. `Scripts/Patches/`：每個 patch 是一個**與 patch ID 同名的全域函式**，例如 `DataFolderFirst = function(_) {...}`。多個相關 patch 常放在同一檔，例如 `LoginMode.qjs` 內有 `UseSSOLogin`、`UseOldLogin`、`RestoreLoginWindow`；或用別名共用實作，例如 `GRFsFromIni = MultiGRFs; GRFsEmbedded = MultiGRFs;`（`upstream/WARP/Scripts/Patches/MultiGRFs.qjs`）。
4. `Scripts/Extensions/`：同理，函式名 = `Extensions.yml` 的 key。
5. `Patches.yml` 支援 `include`（2021-08-19 起），把各類別拆到 `Patches/*.yml`。

### patch 函式的生命週期 hook（從腳本統計）

| 成員 | 出現次數 | 用途（依程式碼與 CHANGELOG） |
|---|---|---|
| `X.validate` | 123 | 回傳 false 時此 client 不提供此 patch（例如 `NoLoginEncr.validate = () => Exe.BuildDate > 20080600 && Exe.BuildDate < 20100803`） |
| `X.cleanup` | 18 | patch 被取消選取時清掉共享的暫存修改（例如 `CustomEncKeys.cleanup`） |
| `X.onApplied` | 3 | 套用輸出後做額外動作，例如複製 `CDClient.dll`、lub 檔到 client 目錄（`DisableProtect.qjs`、`CustomJobs.qjs`） |
| `X.onSelected` | 2 | 被選取時的動作 |
| `X.init` / `initvars` / `clearvars` | — | CHANGELOG 2021-10-27：載入 client 時執行／初始化成員變數 |

共用 validate 定義在 `upstream/WARP/Scripts/Patches/1ForAll.qjs`：`HasCashShop`、`HasHiddenLogWin`、`HasPktKeys`、`IsPost2010`。

patch 函式的第一個參數 `_` 是 patch 名稱（用於 log 與分流），內部用 `$$(_, 步驟編號, 說明)` 記錄步驟、用 `throw Error(...)` 表示失敗、用 `Cancel(...)` 表示使用者取消（`upstream/WARP/Scripts/Support/AllFuncs.qjs`、`AllDebug.qjs`）。

## 4. Exe 物件模型

### 位址空間
- `PHYSICAL`：檔案偏移；`VIRTUAL`：載入後的虛擬位址。轉換用 `Exe.Phy2Vir(addr, CODE)`、`Exe.Vir2Phy(addr, CODE)`、`Exe.Rva2Phy(rva)`。
- 區段常數：`CODE`、`DATA`、`RSRC`、`DIFF`，搭配 `Exe.GetSectBegin()`／`Exe.GetSectEnd()`。
- 目錄項目：`Exe.GetDirAddr(D_Import, PHYSICAL)`、`D_Res`（資源樹，見 `Scripts/Support/Class_RsrcEntry.qjs`、`ROC.getRsrcTree()`）。
- 慣例：`Exe.FindHex` 回傳 PHYSICAL；`Exe.FindText` 預設回傳 VIRTUAL（可傳 `PHYSICAL`）。例如 `Roc.mjs` 用 `Exe.FindText("rdata.grf", PHYSICAL)`，`Packet.mjs` 用 `Exe.FindText("PACKET_CZ_ENTER")` 再 `Exe.FindHex(PUSH(addr))`。

### 版本屬性
- `Exe.BuildDate`：client 建置日期（整數，如 `20180309`），是幾乎所有 validate 的判斷依據（全腳本用了 242 次）。
- `Exe.Version`：編譯器版本（程式碼分支出現 6、9、10、11、14 → VC6、VC9、VC10、VC11、VC14），`Exe.MinorVer` 搭配成 `ROC.FullVer`（例如 `14.16`、`14.29`）。很多 pattern 依此分支，例如 `DataFolderFirst.qjs` 的 `switch (Exe.Version)`。
- `Exe.FilePath`、`Exe.FileSize`、`Exe.ImageBase`。

### 修改是「暫存」的
- `Exe.Set*`（`SetHex`、`SetJMP`、`SetNOPs`、`SetInt32`、`SetFloat`、`SetText`…）只是把變更登記到目前的 active patch；工具最後才輸出新 exe。
- 新 code／資料放到工具附加的 `DIFF` 區段：`Exe.Allocate(size, snap)` 回傳 `[PHYSICAL, VIRTUAL]`（並保留）；`Exe.Add*`（`AddHex`、`AddText`、`AddUint32`、`AddFloat`…）是配置＋寫入一次完成（CHANGELOG 2021-10-27）。
- 變更可以用 tag 分組：`Exe.BeginTag`／`EndTag`／`DelTag`／`HasTag`；跨 patch 共享的修改放到隱藏的「Global」patch（`Exe.ActivateGlobal`／`ClearGlobal`）（CHANGELOG 2021-08-17）。`Init/Cache.mjs` 的 `CACHE.setup(key, tag, options)` 就是包這套機制，讓例如三個「Customize Packet Key」patch 共用同一段 key 設定碼。

## 5. Pattern scan 的寫法

WARP 不靠固定位址，而是「先找字串 → 找引用該字串的指令 → 在附近用 hex pattern 找目標指令」。

### hex pattern 語法（`upstream/WARP/Scripts/Support/Constants.qjs`）
- hex 字串以空白分隔位元組，`??` 是任意位元組，`0?` 是半位元組萬用；`[0.......]` 是位元層級萬用（最高位為 0）。
- 預設常數：`WC`（` ??`）、`WCp`／`WCn`（正／負號位元組）、`ALLWC`（四個 `??`）、`POS3WC`（` ?? ?? ?? 00`，典型的 .data 位址）、`POS4WC`、`NEG2WC`/`NEG3WC`（負位移）、`PUSH_R`（` [01010...]` 任一 push reg）、`FP_START`（`55 8B EC`）。

### 指令產生器（`upstream/WARP/Scripts/Support/Instructions*.qjs`）
- `PUSH(x)`、`MOV(dst, src)`、`CALL()`、`JMP()`、`JZ(WCp)`、`CMP([LANGTYPE], 0)`、`LEA(...)`、`MOVUPS(XMM0, [...])` 等函式會產生對應 x86 機器碼的 hex 字串；參數可以是萬用常數，所以同一個函式既能「產生要寫入的 code」也能「產生要搜尋的 pattern」。
- 暫存器物件 `EAX`、`ECX`、`R32`（任一 32 位元暫存器）、`R8`、`XMM$` 等定義在 `Class_Register.qjs`。
- 範例（`upstream/WARP/Scripts/Patches/DataFolderFirst.qjs`，VC6–VC10）：

```js
code =
    JZ(0x07)                    //jz short _skip#1
+   MOV(BYTE_PTR, [POS4WC], 1)  //mov byte ptr [g_readFolderFirst], 1
+   PUSH(addr)                  //push offset "loading"
;
```

### 典型流程
1. `Exe.FindText("某個獨特字串")` 取得字串位址（Korean 字串用 CP949 位元組寫，如 `"\xB8\xD3\xB8\xAE"`＝머리）。
2. `Exe.FindHex(PUSH(strAddr))` 找到 push 該字串的地方。
3. 在其前後一個範圍內（`Exe.FindHex(code, from, to)`／`Exe.FindLastHex`）用指令 pattern 找比較或跳躍。
4. 用 `Instr.FromAddr(addr)`（`Class_Instr.qjs`）解碼指令，讀 `ins.Disp`、`ins.Immd`、`ins.MRM` 等欄位擷取全域變數位址。
5. 以 `Exe.SetJMP`（把條件跳躍改成無條件）、`Exe.SetNOPs`、或 `AutoHook`（在 DIFF 放一段新 code，再從原處 JMP/CALL 過去）完成修改。

`AutoHook(fromAddr, codes, argMap)`（`upstream/WARP/Scripts/Support/AllFuncs.qjs`）是最常用的高階 hook：自動 `Exe.Allocate`、填入 `Filler` 佔位的目標位址、最後 `Exe.SetJMP`/`SetCALL`。`MapAddrs(parts)` 會算出 code 陣列中各段的相對位址，配合 `localTgts` 做區域跳躍。

## 6. 和 NEMO 的關係

- `upstream/WARP/Tables/Patch.yml` 是「NEMO patch 編號 → WARP patch 名稱」對照（1～238，部分註解「Didnt implement this in NEMO either」）；`Tables/Input.yml` 是 NEMO 輸入變數對照；`Tables/NemoMap.yml` 只是 `include` 前兩者。
- CHANGELOG 2021-08-19：「Updated the inbuilt extension for converting NEMO profiles to WARP session files」——工具內建把 NEMO profile 轉成 WARP session 的功能。
- 編號 105～113 都對應到 `HideOldButtons`、233 對應 `HideNewButtons`，表示 NEMO 多個個別「隱藏按鈕」patch 在 WARP 被合併成一個多選 patch。
