# HPM：Hercules Plugin Manager

`upstream/Hercules/CONTRIBUTING.md` 的原則：官方 RO 功能、bug 修正放 core；**自訂功能應做成外掛**，避免 core 被少數人才用的功能拖累。HPM 就是這個機制。

## 1. 基本架構

| 檔案 | 作用 |
|---|---|
| `upstream/Hercules/src/common/HPM.cpp`、`HPM.h` | 核心端的外掛管理：讀 `conf/plugins.conf`（檔名寫死，有 `FIXME hardcoded name` 註解）、從 `<base>/herc-plugins/<name><DLL_EXT>` 載入動態函式庫、管理符號、hook、外掛附加資料 |
| `upstream/Hercules/src/common/HPMi.h` | 外掛端 API：`HPM_VERSION "1.3"`、`struct hplugin_info`、`HPM_DECLARE_PLUGIN()`、`addAtcommand`、`addScriptCommand`、`addCPCommand`、`addPacket`、`addBattleConf`、`addLoginConf`、`addCharConf`、`addArg`、`addToMSD`／`getFromMSD`…等巨集，以及 `enum HPluginPacketHookingPoints` |
| `upstream/Hercules/src/common/HPMDataCheck.h` | 結構大小檢查（外掛必須**最後** include），確保外掛與核心的 struct 版本一致 |
| `upstream/Hercules/src/common/HPMSymbols.inc.h` | 匯出給外掛的符號（各 interface 指標） |
| `upstream/Hercules/src/{login,char,map,api}/HPM{login,char,map,api}.cpp` | 各 server 的 HPM 連接層 |
| `upstream/Hercules/src/plugins/HPMHooking/` | hook 外掛本體與自動產生的 `HPMHooking_<server>.{HookingPoints,Hooks,HPMHooksCore,sources}.inc` |
| `upstream/Hercules/tools/HPMHookGen/` | 產生上述 `.inc` 與 `HPMDataCheck.h` 的工具（`HPMHookGen.pl`、`HPMDataCheckGen.pl`、`preprocess.py`、`doxygen.conf`）；需 doxygen＋perl＋python3，CMake 的 `hooks` target（`BUILD_HPMHOOKING=ON`） |

## 2. 寫一個外掛（以 `upstream/Hercules/src/plugins/sample/sample.cpp` 為例）

```cpp
#include "common/hercules.h"   // 一定要第一個 include
...
#include "plugins/HPMHooking/HPMHooking.h"
#include "common/HPMDataCheck.h" // 一定要最後一個 include

HPM_DECLARE_PLUGIN(
    "Sample",
    (enum server_types)(SERVER_TYPE_CHAR | SERVER_TYPE_LOGIN | SERVER_TYPE_MAP | SERVER_TYPE_API),
    "0.1"
)

HPExport void plugin_init(void)   { /* 伺服器啟動時 */ }
HPExport void server_preinit(void){ /* 讀設定前，例如 addBattleConf() */ }
HPExport void server_online(void) { /* 伺服器上線後 */ }
HPExport void plugin_final(void)  { /* 關閉時 */ }
```

- `HPM_DECLARE_PLUGIN()` 是 `v2026.09` 新增的巨集，取代手寫 `pinfo` struct，自動填 `req_version`，且只有用它時才宣告 `HPMi`、`import_symbol` 等符號（讓多個 `.cpp` 組成的外掛不會重複定義）。`HPM_VERSION` 同時升到 1.3，**舊外掛需要改寫**。
- 在 `plugin_init()` 可做的事（sample 都有示範）：
  - `addAtcommand("sample", sample)`：新增 `@sample`（`ACMD(sample)`）
  - `addScriptCommand("sample", "i", sample)`：新增 script 指令（`BUILDIN(sample)`）
  - `addCPCommand("this:is:a:sample", sample)`：新增 console 指令（`CPCMD(sample)`，`:` 表示分類）
  - `addPacket(0xF3, -1, sample_packet0f3, hpClif_Parse)`：攔截／新增**收到的**封包（-1 = 可變長度）
  - `addHookPre(pc, dropitem, my_pc_dropitem_pre)`、`addHookPost(pc, dropitem, my_pc_dropitem_post)`：對 interface 函式掛 hook
  - `addHookPrePriv(lclif, parse_CA_CONNECT_INFO_CHANGED, ...)`：對 private interface（`lclif->p->...`）掛 hook
  - `addBattleConf("my_setting", parse, return, false)`：讓 battle conf 認得新設定
  - `addToSession`／`getFromSession`、`addToMSD`／`getFromMSD`：在 socket session 或 `map_session_data` 上掛外掛自己的資料
- 外掛也能讀自訂編譯旗標（sample 檢查 `TESTVAR`、`TESTVAR2`，由該外掛的 `CMakeLists.txt` 給 `CDEFS`）。

### 封包 hooking point（`enum HPluginPacketHookingPoints`）

`hpClif_Parse`（client→map）、`hpChrif_Parse`（char→map）、`hpParse_FromMap`（map→char）、`hpParse_FromLogin`（login→char）、`hpParse_Char`（client→char）、`hpParse_FromChar`（char→login）、`hpParse_Login`（client→login）、`hpParse_ApiLogin`、`hpParse_LoginApi`、`hpProxy_ApiLogin` 等。

## 3. Hook 的運作（`upstream/Hercules/src/plugins/HPMHooking/HPMHooking.h`）

- `addHookPre/Post` 展開為 `HPMi->hooking->AddHook(HOOK_TYPE_PRE|POST, "ifname->funcname", hook, pid)`，並用型別比對（`HPMHOOK_pre_<if>_<func>` typedef）在編譯期檢查 hook 函式簽章。
- pre-hook 參數是原函式參數的**指標**（可修改）；post-hook 第一個參數是原函式回傳值 `retVal`，可改寫回傳。
- `hookStop()`：pre-hook 呼叫後，原函式不會執行（其他 hook 仍會跑）。
- **要用 hook 的外掛必須在 `conf/plugins.conf` 一併啟用 `"HPMHooking"`**（`HPM.cpp` 會優先載入它）。
- hook 點與 interface 一一對應，所以「核心模組全部包成 interface」（見 [architecture.md](architecture.md)）就是 HPM 能 hook 任何函式的前提。

## 4. 建置與啟用

- `upstream/Hercules/src/plugins/CMakeLists.txt`：自動掃描 `src/plugins/*/`，有 `CMakeLists.txt` 的子目錄就加入；每個外掛用 `add_plugin_target(<name> CFILES ... [CDEFS ...] [CFLAGS ...])` 建成 `SHARED` library，target 名 `plugin.<name>`，輸出檔名就是 `<name>`，安裝到 `herc-plugins/`。全部外掛的總 target 是 `plugins`。
- 啟用：`conf/plugins.conf`
  ```
  plugins_list: [
      //"HPMHooking",
      //"db2sql",
      //"sample",
      //"httpsample",
  ]
  ```
  （此檔註解仍寫「存成 `.cpp` 放在 `/src/plugin/` 資料夾」，實際上要放在 `src/plugins/<name>/` 並附 `CMakeLists.txt` 才會被 CMake 抓到。）
- 也可用命令列臨時載入：`./map-server --load-plugin mapcache ...`（見 `doc/map_cache.md`）。

## 5. 隨附外掛

| 外掛 | 用途 |
|---|---|
| `HPMHooking` | hook 機制本體 |
| `sample` | 示範所有 API |
| `httpsample` | api-server 外掛範例：示範 `/httpsample/login`、`/httpsample/char`、`/httpsample/map`、`/httpsample/user` 等 URL，以及透過 login／char／map 往返取資料 |
| `db2sql` | 把 `db/` 的 item／mob／mob_skill `.conf` 轉成 `sql-files/*.sql` |
| `mapcache` | 產生 `maps/*/*.mcache` |
| `constdb2doc` | 產生 `doc/constants_*.md` |
| `generate-translations` | 命令列參數 `--generate-translations`：把 script 中可翻譯字串輸出到 `generated_translations/**/*.pot`，完成後結束 server |
| `script_mapquit` | 新增 script 指令 `mapquit({retval})`：設定回傳值並關閉 map-server（CI 用來跑 script 測試後結束） |
| `test_equippos` | 測試用外掛（CHANGELOG `v2026.09` 有修正它的 gcc 擴充與 enum 衝突） |
