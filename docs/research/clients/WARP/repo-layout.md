# WARP repo 目錄逐一說明

> 根目錄：`upstream/WARP/`。二進位檔只列檔名與大小，未讀內容。

## 根目錄檔案

| 檔案 | 說明 |
|---|---|
| `README.md` | 簡介與目錄樹；「Quick Links」段是空的 |
| `CHANGELOG.md` | 2021-05 ～ 2024-08-07 的變更紀錄（約 1040 行），分 Tool／Script／Patch／Extension Updates |
| `LICENSE` | GPL-3.0 |
| `ICON_attribution` | 圖示與 logo 來自 FlatIcon 的 Nhor Phai |
| `Patches.yml` | 只有 `include:` 11 個 `Patches/*.yml`（其中 `Misc.yml`、`Premium.yml` 不存在） |
| `Extensions.yml` | 5 個 extension 定義（`title`、`tooltip`、`author`、`icon`） |
| `.gitmodules` | `Wiki` → `https://github.com/Neo-Mind/WARP.wiki.git`（本地未 clone，`upstream/WARP/Wiki/` 不存在） |

## `.github/`
- `FUNDING.yml`：`ko_fi: neo_mind`
- `ISSUE_TEMPLATE/bug_report.md`（要求填 Patch/Extension 名稱、Tool Feature、Build Dates、OS）、`feature_request.md`、`config.yml`（`blank_issues_enabled: false`）

## `Patches/`（patch 描述 YAML）
`Character.yml`、`Client.yml`、`Data.yml`、`Env.yml`、`Network.yml`、`Sound.yml`、`Special.yml`、`UI.yml`、`Window.yml`。

結構：

```yaml
<群組ID>:
    title : 群組標題（可含 HTML）
    mutex : true/false      # true = 群組內單選
    color : peru            # 可選，群組標題顏色
    patches:
        - <PatchID>:
            title : ...
            recommend : yes/no
            author : ...
            desc : ...（可含 <b>、<a href> 等 HTML）
            needs : <另一個 PatchID>   # 可選
```

注意 `Network.yml` 第 32 行 `color : peru` 後面接了 tab 字元，標準 YAML parser（如 PyYAML）會報錯，WARP 自己的 `YAML.dll` 顯然能接受。完整清單見 [patches-catalog.md](patches-catalog.md)。

## `Scripts/`
見 [architecture.md](architecture.md) 與 [scripting-api.md](scripting-api.md)。
- `Init/`：`Initializer.qjs`、`Roc.mjs`、`Cache.mjs`、`DataPack.mjs`、`WinManager.mjs`、`LangType.mjs`、`ServerType.mjs`、`Lualnterface.mjs`、`Packet.mjs`、`MobBar.mjs`、`FontUpdater.mjs`、`WinMaker.mjs`、`Session.mjs`、`README`
- `Support/`：`Addons.qjs`、`AllDebug.qjs`、`AllFuncs.qjs`、`Class_*.qjs`（IPrefix、Instr、ModRM、OpData、PtrSize、Register、RsrcEntry、SIBase）、`Constants.qjs`、`Instructions.qjs`、`Instructions_ST.qjs`、`Instructions_XMM.qjs`、`Log.mjs`、`OcList.mjs`
- `Patches/`：159 個 `.qjs` ＋ 5 個 `.ejs`（`EnableIcon`、`HideBuildInfo`、`HidePacketsFromPEEK`、`PreviewInTrader`、`RestoreClientInfo`）＋ `README`；另有共用檔 `1ForAll.qjs`（共用 validate 與 `GetImpTable`、`FetchTillEnd` 等輔助）
- `Extensions/`：5 個 `.qjs` ＋ `README`

## `Tables/`（NEMO 相容對照）
| 檔案 | 內容 |
|---|---|
| `Patch.yml` | NEMO patch 編號 → WARP patch ID（1～238；有註解標出 NEMO 也沒實作的 7 `ChangeGravityErrorHandler`、205 `EnableMonsterTables`、224 `IncrNpcIDs`；105–113 合併為 `HideOldButtons`、233 合併為 `HideNewButtons`）。表中部分名稱與現行 ID 不同，例如 `CustomWindowTitle`（現為 `CustomWinTitle`）、`Zoom150Percent`/`Zoom175Percent`、`RemoveGMSprite`、`NoAutofollow`、`CustomFontSize` |
| `Input.yml` | NEMO 輸入變數 → WARP 型別與目標變數（例：`$cashShopXY` → `D_VecI16` 拆到 `$cashShopX/$cashShopY`；`$firstkey` → `D_Hex`） |
| `NemoMap.yml` | 只 `include` 上面兩個檔 |

## `Inputs/`（patch／extension 輸入檔）
| 檔案 | 用途 | 使用者 |
|---|---|---|
| `PacketKeyMap.yml` | 建置日期 → 三把封包 key（2011～2018-03-06 之間、無法用 pattern 擷取的 client，共 49 行） | `Init/Packet.mjs` |
| `Translations_EN.yml` | 硬編碼韓文字串翻譯（`find` 為位元組、`replace`、`startDate`/`endDate`、`startDateRE`/`endDateRE`、`startDate0`/`endDate0` 分別對應 Main／RE／Zero） | `TranslateClient` |
| `MsgStrMap_EN.yml` | msgstringtable 韓→英對照（13109 行） | `ExtractMsgStrings` extension |
| `Luafiles514/Lua Files/JobInfo/PC{Ids,Paths,Imfs,Hands,Pals,Names,Funcs}.lub` | 自訂職業 lua（UTF-8 純文字） | `CustomJobs` |
| `Luafiles514/Lua Files/Datainfo/ShieldTable.lub`、`ShieldTable_F.lub` | 自訂盾牌 | `CustomShields` |
| `Luafiles514/Lua Files/SkillInfoz/SkillType.lub`、`SkillType_F.lub` | 自訂技能 | `CustomSkills` 系列 |
| `LuaOvrdSpec.yml` | Chris' lua 覆寫對照（`Swap:` 取代原檔、`LoadAfter:` 在原檔之後載入；名稱不含 `Lua files\` 前綴） | `AddLuaOverrides` |
| `QuestLuaList.yml` | 自訂任務 lua 清單（範例 `lua files\quest\file1.lua`） | `CustomQuestLua` |
| `AuraSpec.yml` | 各職業 ID 範圍的光環等級門檻 | `CustomAuraLimits` |
| `ExpSpec.yml` | 各職業 ID 範圍的 Base/Job 等級上限 | `CustomBarLimits` |
| `BookSkipList.yml` | 組隊招募要移除的職業 ID | `RemoveBookingJobs` |
| `FlagSpec.yml` | 國旗表情 1–9 對應常數 | `EnableFlagEmotes` |
| `WindowIDs.yml` | 要隱藏的視窗 ID（範例 47） | `HideGameWindows` |
| `DLLSpec.yml` | 自訂 DLL 與要 import 的函式（名稱或序號；範例 `Splash.dll`） | `CustomDLL` |
| `Sample_DATA.INI` | `[data]` 段 `0=adata.grf`、`1=bdata.grf` | `GRFsEmbedded`（範例） |
| `mapeffecttable.txt` | 地圖天氣效果表 | `GenMapEffectPlugin` |
| `CDClient.dll`（12288 B，二進位） | 給停用 Cheat Defender 後複製到 client 目錄 | `NoCDefender` |
| `rdll2.asi`（8192 B，二進位） | MapEffect 外掛範本 | `GenMapEffectPlugin` |
| `NemoMap.yml` | 舊版 NEMO 對照（2021-05-15，與 `Tables/Patch.yml` 前段相同） | — |
| `Sample.ico`、`files.png`、`import.png`、`key.png`、`LICENSE_Icons.txt` | 範例圖示與 extension 圖示 | — |
| `README` | 「Use this folder to store all your input files for Patches & Extensions」 | — |

## `Languages/`
- `template_yml`：所有可翻譯項目（全部註解），含 `RTL`、Test Bench 分頁名稱 `tabs`、對話框標題等；所有項目皆可省略。
- `ภาษาไทย.yml`（498 行）、`Portuguese (BR).yml`（2248 行）、`Spanish (Latam).yml`（2145 行，最新 commit 加入）。

## `Styles/`
- `template_yml`：圓角 `radius`、字型（預設 `Nova Flat` 9pt、編輯器 `Cambria` 10pt）、按鈕圖片路徑、顏色等。
- `Dark_Mode.yml`（149 行）。

## `Fonts/`
`NovaFlat.ttf`、`NovaFlat-Bold.ttf`（自動載入，NovaFlat 為預設）。

## `Images/`
工具 UI 圖示（45 個 png ＋ `Dark_Mode/` 子資料夾）。README 目錄樹提到的 `Images/Wiki` 不存在。

## `Outputs/`
`README`（「It is available as OUTDIR in script」）、`ExtnResults/README`（「…files generated from Patches & Extensions during tests」，即 Test Bench 的輸出目錄）。

## `win32/`（Windows 工具本體，只有二進位）
| 檔案 | 大小 | 推測用途 |
|---|---|---|
| `WARP.exe` | 1,137,152 | Main GUI |
| `WARP_bench.exe` | 1,230,336 | Test Bench |
| `WARP_console.exe` | 177,152 | 主控台版 |
| `GATE.dll` | 176,128 | 核心 exe 處理（CHANGELOG 2021-08-31、2022-10-05 提到修過 GATE 的 bug） |
| `YAML.dll` | 172,544 | YAML 解析 |
| `Qt5Core/Gui/Network/Qml/QmlModels/QmlWorkerScript/Quick/QuickTemplates2.dll` | — | Qt 5 執行庫 |
| `d3dcompiler_47.dll`、`libEGL.dll`、`libGLESv2.dll` | — | Qt Quick 繪圖後端（ANGLE） |
| `msvcp140.dll`、`vcruntime140.dll` | — | MSVC 執行庫 |
| `plugins/platforms/qwindows.dll` | — | Qt Windows 平台外掛 |
| `qml/QtQuick.2/`、`qml/QtQuick/Layouts/`、`qml/QtQuick/Templates.2/` | — | QML 模組（`qmldir` 寫 `depends QtQml 2.15`） |

「推測用途」欄是依檔名與 CHANGELOG 判斷，repo 沒有明文說明。
