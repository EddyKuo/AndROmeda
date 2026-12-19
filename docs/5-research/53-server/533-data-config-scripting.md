# 533 資料、設定與腳本

## 1. 靜態資料庫

| 項目 | rathena | Hercules |
|---|---|---|
| 格式 | YAML，分 Header／Body／Footer 三段，有版本號，例如 `ITEM_DB` Version 3、`MOB_DB` Version 5 | libconfig `.conf` |
| Renewal 切換 | 編譯期由 `renewal.hpp` 決定，依 Mode 匯入 `db/re/` 或 `db/pre-re/` | 編譯期的 `DBPATH` 決定（`src/config/const.h`） |
| 規模 | `db/re/` 有 55 個檔，根目錄 49 個 YAML | `db/re/` 有 31 個檔 |
| 轉換工具 | `csv2yaml`、`yaml2sql`、`yamlupgrade`（`src/tool/`） | `db2sql` 外掛 |
| 物品外觀 | `AliasName`：送給 client 另一個物品的 AegisName | `ViewSprite`、`Sprite`：送給 client 的是 SpriteID |
| 地圖 | `db/map_cache.dat`，單一檔案，附 kRO Sakray 的地圖 | `maps/{re,pre-re}/*.mcache`，每張地圖一個檔，各 1184 張 |
| rathena 才有的 | 有 `laphine_*`、`enchantgrade`、`reputation`、`item_enchant` 等新系統的 YAML；`map-server-generator` 可以產生 client 用的 lub、bson、txt | — |

細節：[upstream/rathena/database.md](../55-upstream/556-rathena/database.md)、[hercules/database.md](../55-upstream/557-hercules/database.md)

## 2. 設定

| 項目 | rathena | Hercules |
|---|---|---|
| 執行期設定 | `conf/*_athena.conf`（`key: value` 格式）加上部分 YAML（`groups.yml`、`atcommands.yml`、`inter_server.yml`）；用 `conf/import-tmpl/` 覆寫 | `conf/<server>/*-server.conf`（libconfig），用 `conf/import/` 搭配 `@include` 覆寫 |
| 編譯期設定 | `src/config/core.hpp`、`renewal.hpp`、`secure.hpp`、`packets.hpp` | `src/config/core.h`、`renewal.h`、`const.h`、`secure.h`；`mmo.h` 定義 PACKETVER 和上限常數 |
| 和 client 有關的 battle 設定 | `conf/battle/client.conf`（髮型範圍、`pet_hair_style` 等）、`feature.conf`（各功能需要的最低 client 版本） | `conf/map/battle/client.conf`（`packet_obfuscation` 0/1/2）、`feature.conf` |
| 額外功能 | — | HUSS 多倉庫 |

## 3. NPC Script

- 兩邊的語法同源（eAthena script），文件都放在 `doc/script_commands.txt`；Hercules 這份有 11227 行。
- 新增指令的方式：rathena 用 `BUILDIN_DEF` 和 `BUILDIN_FUNC` 巨集；Hercules 除了原始碼，也可以用 HPM 外掛 `addScriptCommand`。
- NPC 載入的進入點：rathena 是 `npc/scripts_*.conf`，Hercules 是 `npc/(pre-)re/scripts_main.conf`。
- 很多 script 指令會直接驅動 client，例如 `cutin`、`soundeffect`、`specialeffect`、`navigateto`、`mesnavigation`。這些指令要求 client 端有對應的資源，也有最低版本限制，見 [upstream/rathena/scripting.md](../55-upstream/556-rathena/scripting.md) 和 [hercules/scripting.md](../55-upstream/557-hercules/scripting.md)。

## 4. HTTP 服務（新版 client 的 Web API）

| 項目 | rathena web-server | Hercules api-server |
|---|---|---|
| port | 8888 | 7121 |
| 功能 | userconfig、charconfig、emblem、MerchantStore、party 招募 | userconfig、charconfig、公會徽章、冒險者仲介所 |
| 認證 | `AuthToken` 加 `AID`；token 由 login 在 0xAC4 封包送出（PACKETVER ≥ 20170315） | 相同的流程，POST 欄位是 `AID`、`WorldName`、`AuthToken`、`GID` |
| client 怎麼知道位址 | repo 裡看不到；推論是要 patch exe 裡硬編碼的 URL（WARP 的 `NoHardCodedIP`、`CustomMerchantURL`） | 同左 |
