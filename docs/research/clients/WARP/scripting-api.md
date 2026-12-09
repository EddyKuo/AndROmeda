# WARP 腳本 API

> 本地沒有 Wiki（submodule 未 clone），所以這份 API 說明是從 `upstream/WARP/Scripts/` 的**實際呼叫**與 `upstream/WARP/CHANGELOG.md` 整理出來的；參數意義以程式碼中的用法為準，沒用到的 overload 不寫。
> 原生 API（`Exe`、`Warp`、`System`、`TextFile`、`BinFile`）由 C++ 工具提供，JS 函式庫在 `upstream/WARP/Scripts/Support/`，初始化模組在 `upstream/WARP/Scripts/Init/`。

## 1. 原生物件：`Exe`（載入中的 client）

用量統計（`grep` 全部 `Scripts/`，次數僅供參考）：

| 分類 | API（使用次數） | 說明（依用法） |
|---|---|---|
| 搜尋 | `FindHex`(568)、`FindHexN`(108)、`FindLastHex`(40)、`FindText`(162)、`FindTextN`(6)、`FindFunc`(22) | `FindHex(pattern[, from, to])` 回傳 PHYSICAL 位址，找不到回傳負值；`FindHexN` 回傳全部結果（可給 `min,max` 數量範圍，不符回傳空陣列）；`FindLastHex(pattern, from, to)` 由後往前找（`from` > `to`）；`FindText(str[, PHYSICAL/VIRTUAL][, CASE_INSENSITIVE][, 是否要求前後 NULL 分隔])`；`FindFunc(名稱[, 序號][, DLL])` 回傳 import 的 IAT 位址 |
| 讀取 | `GetHex`、`GetText`、`GetInt8/16/32`、`GetUint8/16/32`、`GetBytes`、`GetTgtAddr`(99) | `GetTgtAddr(addr[, PHYSICAL])` 解析相對 CALL/JMP 目標 |
| 位址 | `Phy2Vir`(89)、`Vir2Phy`(26)、`Rva2Phy`、`GetSectBegin/End(CODE/DATA/RSRC)`、`GetDirAddr(D_Import/D_Res, PHYSICAL)`、`SetDirAddr`、`SetDirSize` | 檔案偏移／虛擬位址轉換、PE 區段與目錄 |
| 修改 | `SetHex`(84)、`SetJMP`(61)、`SetNOPs`(51)、`SetCALL`、`SetInt8/16/32`、`SetUint8/16/32`、`SetFloat`、`SetText`、`SetTgtAddr`、`SetFromVar`(28) | 暫存到目前 active patch；`SetJMP(addr)` 單參數時把條件跳躍改成無條件、`SetJMP(src, tgt, nops)` 寫入 JMP；`SetFromVar(addr, '$var')` 把使用者輸入值寫入 |
| 新增到 DIFF | `Allocate`(14)、`AddHex`、`AddText`、`AddUint32`、`AddInt32`、`AddFloat`、`AddFromVar` | `Allocate(size, snap)` 回傳 `[PHYSICAL, VIRTUAL]`（2021-10-27 起改名自 `FindSpace` 並一律保留）；`Add*` 回傳 `[phy, vir, size]` |
| patch 狀態 | `ActivePatch`、`SetActivePatch`、`ClearPatch`、`ActivateGlobal`、`BeginTag`/`EndTag`/`DelTag`、`GetSavedInput`、`ClearSavedInput` | 變更分組與共用（CHANGELOG 2021-08-17） |
| 使用者輸入 | `GetUserInput`(76) | 見 [usage.md](usage.md) 第 7 節 |
| 屬性 | `BuildDate`(242)、`Version`(240)、`MinorVer`、`FilePath`、`FileSize`、`ImageBase` | `Version` 為 VC 版本（6/9/10/11/14），`MinorVer` 搭配成 `14.16`、`14.29` |

CHANGELOG 另提到但腳本裡沒用到的：`Exe.UndoChanges`、`Exe.FreeUp`、`Exe.HasTag`、`Exe.Reserve`、`Exe.ConcealChanges`/`RevealChanges`、`Exe.SetBytes`、`Exe.GetFloat`、`Exe.FindLastTextN`、`Exe.ClearGlobal`。

常數：`PHYSICAL`、`VIRTUAL`、`CODE`、`DATA`、`RSRC`、`DIFF`、`CASE_INSENSITIVE`、`OUTDIR`、`ASCII`。

## 2. 原生物件：`Warp`、`System`、檔案類別

| API | 用途（依腳本用法） |
|---|---|
| `Warp.TestMode` | Test Bench 中為真；patch 依此略過互動 |
| `Warp.GetPatchState(name)` / `Warp.SetPatchState(name, bool)` | 查詢／設定其他 patch 的勾選狀態（例：`IncrHairs.qjs` 檢查 `HeadPalMF` 是否選取） |
| `Warp.LoadYaml(path)` | 讀 YAML（例：`Packet.mjs` 讀 `Inputs/PacketKeyMap.yml`） |
| `Warp.Show(path)`、`Warp.ShowInDir(path)` | 開檔／在檔案總管顯示 |
| `Warp.Path`、`Warp.TgtExe` | 工具路徑、輸出 exe（`onApplied` 用來決定複製目的地） |
| `Warp.identify` | 註冊名稱到 Script Editor 語法提示（`AllFuncs.qjs` 的 `Identify` 是它的別名） |
| `Warp.Execute` | 執行加密 hex（CHANGELOG 另有 `Warp.Encrypt`、`Warp.Define`、`Warp.EncryptFile`、`Warp.LoadEJS`、`Warp.clearEditor`、`Warp.clearOutput`、`Warp.InformUser`、`Warp.WarnUser`、`Warp.BlockMsgs`/`AllowMsgs`） |
| `System.Copy`、`System.MkDir`、`System.DirPath`、`System.BaseName`、`System.LocalTime` | 檔案系統；CHANGELOG 另有 `System.Trash` |
| `TextFile(path[, ASCII], 'w')`、`BinFile(path)` | `.Valid`、`.WriteLine`、`.WriteHex`、`.Open`、`.Close`、`.Path` |

## 3. Support 函式庫（`upstream/WARP/Scripts/Support/`）

| 檔案 | 內容 |
|---|---|
| `Constants.qjs` | 萬用字元與常用 hex：`WC`、`WCp`、`WCn`、`ALLWC`、`POS1WC`～`POS4WC`、`NEG1WC`～`NEG4WC`、`ALL00`、`ALLFF`、`PUSH_0/1/2`、`PUSH_R`、`PUSH_EAX`、`POP_R`、`FP_START`(`55 8B EC`)、`FP_STOP`；錯誤物件 `NO_EXE`、`NO_OUTPUT`；`YMLFILTER` |
| `Instructions.qjs` | x86 指令產生器：`PUSH`、`POP`、`CALL`、`JMP`、`RETN`、`ENTER`、`LEAVE`、`LEA`、`MOV`、`MOVSX`、`MOVZX`、`ADD`、`AND`、`CMP`、`TEST`、`INC`、`DEC`、`IMUL`、`MUL`、`DIV`、`NEG`、`NOT`、`SHL`、`ROL`、`XOR` 等、全部 `Jcc`（`JZ`/`JE`/`JNE`/`JB`/`JL`…）、`CMOVcc`、`SETcc`、字串指令、`PUSHAD`/`POPAD`、`NOP`/`NOP2`～`NOP9`/`NOPs(n)`、`INT3`，以及 `PUSH_STR(str)`（用 PUSH+JMP 把字串內嵌在 code 裡） |
| `Instructions_ST.qjs`、`Instructions_XMM.qjs` | x87（`FFREEP`、`FSTSW`、`FUCOMI`…）與 SSE（`MOVD`、`MOVQ`、`MOVUPS`、`MOVSS`…）指令 |
| `Class_Register.qjs` | 暫存器物件（`EAX`…`EDI`、`R32`／`R8` 萬用、`XMM$`、`R32.List`） |
| `Class_Instr.qjs` | 指令解碼器：`Instr.FromAddr(addr)` → `.Codes`、`.MRM`、`.SIB`、`.Disp`、`.Immd`、`.Size`、`.NextAddr`、`.moveToNext()`、`.getNext(n)`、`.toString()` |
| `Class_ModRM.qjs`、`Class_SIBase.qjs`、`Class_IPrefix.qjs`、`Class_OpData.qjs`、`Class_PtrSize.qjs`、`OcList.mjs` | 指令編碼細節（ModR/M、SIB、前綴、運算元、`BYTE_PTR`/`WORD_PTR` 等大小、opcode 分類表 `OpCodeList`） |
| `Class_RsrcEntry.qjs` | PE 資源樹走訪（2022-10 加入 dump 功能；給 icon patch 用） |
| `Addons.qjs` | 原型擴充：`Number.toHex()`、`toIEEE()`、`toBits()`；`String.toHex()`、`toAscii()`、`toInt()`、`byteCount()`、`le2be()`、`isHex()`、`remove()`、`replaceAt()`；`Array.byteCount(i,j)`、`findAs()`、`isEmpty()`、`last()`；`Map.open()` 等 |
| `AllFuncs.qjs` | 高階工具：`AutoHook`、`MapAddrs`、`Filler`/`SwapFillers`/`SetFillTargets`（code 範本佔位填值）、`MultiAlloc`、`CaseAddr`（取 switch case 目標）、`FindInstr`、`GetInstr`、`GetImpRefs`/`InitFnStore`、`Cancel`、`UserChoice`、`MakeMap`、`ReloadPatch`、`Identify*`、`PatchReporter` |
| `AllDebug.qjs` | `$$()` 步驟記錄、`Info`、`ShowAddr`、`ShowArr` 等除錯輸出 |
| `Log.mjs` | log 模組：`Log.dive(模組, 函式)`／`Log.rise()`（巢狀深度）、`start`、`stop`、`setDepth` |

### Filler／AutoHook 的典型寫法

（摘自 `upstream/WARP/Scripts/Patches/NoMultiWindow.qjs`，概念示意）

```js
const parts = [
    CALL([CoInit]) + ... + JE(Filler(1,1)) + ... + JNZ(Filler(2,1)),   // 0
    PUSH(ROC.Kernel32) + ...,                                         // 1: _quit
    POP(ESI) + JMP(Filler(3))                                         // 2: _return
];
const [, _quit, _return, allocSize] = MapAddrs(parts);
AutoHook(jmpAddr, parts, {
    allocSize,
    localTgts: { '1,1': _quit, '2,1': _return },  // 區域短跳
    targets:   { 3: Exe.Phy2Vir(jmpAddr + 6, CODE) }, // 跳回原處
    nops: 1
});
```

`Filler(idx, byteCount)` 產生可辨識的佔位 bytes；`localTgts` 的 key `'1,1'` 代表「第 1 號、1 byte 寬」的相對跳躍；`targets` 是絕對位址目標；`isCall: true` 時改用 CALL 進入 hook。

## 4. Init 模組（`upstream/WARP/Scripts/Init/`，每載入一個 exe 執行一次）

| 模組名（檔案） | 擷取的資料 | 怎麼找 |
|---|---|---|
| `ROC`（`Roc.mjs`） | `IsRenewal`、`IsZero`、`IsMain`、`Post2010`、`HasFP`/`StkReg`（是否用 frame pointer）、`HasLWhidden`、`HasPktKeys`、`CashShopAddr`、`RouletteAddr`、`AdvAgencyAddr`、`Kernel32`、`BaseName`、`FullVer`、`ClientInfo`/`ClInfoAddr`；`findImports()` 取 `GetModuleHandleA`、`GetProcAddress`、`OutputDebugStringA`、`MessageBoxA`、`sprintf`/`wsprintfA`、`CreateWindowExA`；`getRsrcTree()` | 字串比對（見 client-facing-notes） |
| `CACHE`（`Cache.mjs`） | 每個 client session 的共享儲存；`setup(key, tag, opts)`、`addUser`/`delUser`、`allocate`/`deallocate`、`cleanTag` | 讓多個 patch 共用一段 DIFF code（如三把 key） |
| `DGRF`（`DataPack.mjs`） | `Name`（`data.grf` 或 2010 前的 `sdata.grf`）、`RefAddr`（PUSH 處）、`MovFMgr`（`mov ecx, g_FileMgr`） | 找 `data.grf` 字串與 PUSH，VC14.16 另有 `setne` pattern |
| `WINMGR`（`WinManager.mjs`） | `MovECX`（`mov ecx, g_windowMgr`）、`MakeWin`（`UIWindowMgr::MakeWindow`） | 字串 `NUMACCOUNT` 被 PUSH 前的 MakeWindow 呼叫 |
| `LANGTYPE`（`LangType.mjs`） | `g_serviceType` 位址（`valueOf`/`toString` 可直接嵌入 pattern，如 `CMP([LANGTYPE], 0)`） | 字串 `america` 後的 `mov [g_serviceType], 1`；VC14.29 無字串時比對 `'amer'`/`'ic'`/`'a'` 分段 CMP |
| `SRVRTYPE`（`ServerType.mjs`） | `g_serverType` 位址 | 字串 `sakray` 後的 `mov [g_serverType], 1`；VC14.29 比對 `'sakr'`/`'ay'` |
| `LUA`（`Lualnterface.mjs`，檔名就是這樣拼） | `ReqJN`（`ReqJobName` 字串）、`FnInvoker`（呼叫 lua 函式的 C 函式）、`FileLoader`（`CLua::Load`）、`Allocator`、`Pushers`（`d>s`、`d>d`、`dd>d`、`dd>s` 格式字串）；`createCaller(name, fmt, ...)` 產生呼叫 lua 函式的 code；`addLoaders(files, refName[, skipOrig][, tgt])` 在某個既有 lua 載入點前／後插入額外檔案；`loadLuaAfter(...)` | `ReqJobName` 的 PUSH 與 `Lua Files\DataInfo\jobName` 的載入呼叫 |
| `PACKET`（`Packet.mjs`） | `KeySetter`、`KS_Type`（`Pusher`/`Mover`/`Sharer`/`Virtual`/`Unknown`）、`MovECX`、`Assigner`、`Keys` | 見 client-facing-notes |
| `MBAR`（`MobBar.mjs`） | 怪物 HP 條模式、尺寸、hook 點 | 給 `ResizeMobBar` 系列 |
| `FONTAIN`（`FontUpdater.mjs`） | `CreateFontA`（GDI32）呼叫點；`stage`/`unstage`/`changeWeight` | 給字型 patch 共用 |
| `WINMKR`（`WinMaker.mjs`） | 主視窗 `CreateWindowExA` 呼叫點；`stage`/`unstage` | 給視窗框架 patch 共用 |
| `SSN`（`Session.mjs`） | `g_session`、`CSession::GetJobID`、`CSession::IsThirdJob` | 以 Base 經驗條座標 `push 4Eh; push -0C8h` 為錨點往回找 |
| — （`Initializer.qjs`） | 依序 `init()` 以上模組並設定 CACHE 標籤、`InitFnStore()` | — |

模組共同慣例：`init()` 重設、`load()` 只做一次並快取 `Valid`/`ErrMsg`、`debug()` 印出結果（可在 Script Editor 呼叫）。

## 5. Patch 撰寫慣例（從現有 patch 歸納）

```js
// 檔案：Scripts/Patches/Foo.qjs
Foo = function(_)            // _ = patch 名稱
{
    $$(_, 1.1, `說明這一步`)
    const addr = Exe.FindText("某字串");
    if (addr < 0)
        throw Error("找不到");           // 失敗 → 工具顯示錯誤
    ...
    const v = Exe.GetUserInput('$fooVal', D_Uint16, "標題", "提示", 預設值, {min, max});
    if (v === false)
        Cancel("Limit", 預設值);          // 使用者取消
    Exe.SetJMP(...);
    return true;
};
Foo.validate = () => Exe.BuildDate > 20170000;  // 不適用的 client 不顯示
Foo.cleanup  = function(patchName) {...};        // 取消選取時
Foo.onApplied = function() {...};                // 輸出後（複製輔助檔等）
```

一個實作常服務多個 patch ID：`Allow65kHairs = IncrHairs; IncrHairStyles = IncrHairs;`，在函式內用 `switch (_)` 分流（`upstream/WARP/Scripts/Patches/IncrHairs.qjs`）；資料用 `X.Data = MakeMap('PatchA', 值, 'PatchB', 值)`（`IncrZoom.qjs`、`IncrCamAngle.qjs`）。
