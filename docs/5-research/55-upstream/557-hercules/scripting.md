# NPC Script（`npc/`、`doc/script_commands.txt`）

## 1. 載入結構

- map-server 依 renewal 與否讀 `npc/re/scripts_main.conf` 或 `npc/pre-re/scripts_main.conf`（寫死在 `upstream/Hercules/src/map/map.cpp` 的 `map_reloadnpc()`、`map_read_npclist()`）。
- 格式是 libconfig 的 `npc_global_list: ( "npc/xxx.txt", ..., @include "npc/yyy.conf" )`；同一檔只載入一次。要排除某些檔，寫在 `npc/scripts_removed.conf` 的 `npc_removed_list`。
- `npc/re/scripts_main.conf` 的順序：`npc/other/Global_Functions.txt`、`npc/other/CashShop_Functions.txt` → 共用的 `npc/scripts.conf`、`scripts_woe.conf`、`scripts_jobs.conf`、`scripts_mapflags.conf`、`scripts_monsters.conf`、`scripts_warps.conf` → re 專屬的 `npc/re/scripts*.conf` → `npc/scripts_dev.conf` → `npc/scripts_custom.conf`。
- `npc/` 目錄：`airports`、`battleground`、`cities`、`custom`、`dev`、`events`、`instances`、`jobs`、`kafras`、`mapflag`、`merchants`、`mobs`、`other`、`quests`、`warps`、`woe-fe`、`woe-se`，以及 `re/`、`pre-re/` 底下同類子目錄（`re/` 另有 `guides`、`instances`、`events`、`battleground`、`woe-fe` 等）。`npc/MOTD.txt` 是登入訊息。
- 範例 script：`upstream/Hercules/doc/sample/`（`bank_test.txt`、`npc_dynamic_shop.txt`、`npc_rodex.txt`、`npc_test_pcre.txt`、`localized_npc.txt`、`goldpc.txt`…共 30 個）。
- 語法檢查：根目錄 `script-checker`（Unix）／`script-checker.bat`。

## 2. 語言重點（`upstream/Hercules/doc/script_commands.txt`，11227 行）

- 頂層指令（top-level）以 **TAB** 分隔欄位，文件中寫成 `%TAB%`，例如：
  - `<map>%TAB%mapflag%TAB%<flag>`
  - `<map>,<x>,<y>,<xs>,<ys>%TAB%monster%TAB%<name>%TAB%<mob id>,<amount>,<delay1>,<delay2>,<event>{,<mob size>,<mob ai>}`
  - 還有 `warp`、`shop`、`cashshop`、`trader`、`script`、`duplicate`、`function` 等。
- README 的 troubleshooting 也特別舉例：少一個 TAB 會出現 `npc_parsesrcfile: Unable to parse, probably a missing or extra TAB`。
- 註解 `//`、`/* */`；地圖名稱寫 `mapname`（不加 `.gat`）。
- 指令分章：1 Basic（含 1.1 訊息格式化 tag）、2 Information-retrieving（2.1 Item、2.2 Guild）、3 Checking、4 Player-related（4.1 Item、4.2 Guild、4.3 Marriage）、5 Mob/NPC（5.1 Time、5.2 Guild…）、6 Other、7 Instance、8 Quest Log、9 Battleground、10 Mercenary、11 Queue、12 NPC Trader 等。
- `doc/script_commands.txt` 中以 `*command(` 開頭的條目約 603 個；`upstream/Hercules/src/map/script.cpp` 中 `BUILDIN_DEF` 約 598 處（grep 粗估）。
- script 引擎設定：`conf/map/script.conf`；`v2026.09` 起 script 解析錯誤改用 C++ exception `script_parse_exception`（原為 `longjmp`）。
- 外掛可用 `addScriptCommand("name", "args", func)` 新增指令（見 [plugins-hpm.md](plugins-hpm.md)）。

## 3. 跟 client 綁定的 script 指令（例）

這類指令產生的效果完全依賴 client 端資源或 client 版本：

| 指令 | 說明（出自 `doc/script_commands.txt`） |
|---|---|
| `mesnavigation()`、`mesmobspawn()`、`mesurl()`、`mestipbox()` | 產生 `<NAVI>`、`<URL>`、`<TIPBOX>` tag，會依「current packetver」產生；client 不支援時退回純文字（CHANGELOG `v2024.06`，#3300）。`NAV_MODE_NPC`／`NAV_MODE_MOB` 要 client 的 navigation 檔有對應 NPC／魔物，否則 client 顯示錯誤；`mestipbox` 的 tip_id 來自 client 的 TipBox lua |
| `navigateto()` | 啟動導航，註明「Requires client 2011-10-10aRagEXE or newer」 |
| `cutin("<filename>", <position>)` | 圖檔從 client 的 `data\texture\유저인터페이스\illust` 讀（GRF 或 data 資料夾），須為 bitmap，洋紅 `#ff00ff` 為透明 |
| `soundeffect()`／`soundeffectall()` | 播放 client 的音效檔 |
| `specialeffect()`／`specialeffectnum()` | 效果 ID 列表在 `upstream/Hercules/doc/effect_list.md`（`EF_*` 常數，client 能產生的視覺／音效） |
| `hateffect()`、`showscript()`、`progressbar()`、`showdigit()`、`setfont()`、`questinfo()`、`showevent()`、`camerainfo()` | 各種 client UI／特效 |
| `openstorage()`、`openmail()`、`openstylist()`、`openrefineryui()`、`openlapineddukddakboxui()`、`openlapineupgradeui()`、`opengradeui()`、`openreformui()` | 開啟 client 端的 UI 視窗（需要 client 支援該 UI） |

## 4. atcommand 與權限

- `upstream/Hercules/doc/atcommands.txt`：所有 `@` 指令（GM 指令）；外掛可用 `addAtcommand()` 新增。
- `upstream/Hercules/doc/permissions.md` 與 `conf/groups.conf`：群組權限（每個群組有 `id`、`name`、`level`、`commands`、`log_commands`、`permissions`、`inherit`）。
- HUSS（`v2026.07`）後 `@storage`、`@storeall`、`@storagelist`、`@clearstorage` 與 script `openstorage` 都需要指定倉庫 ID／名稱。
