# 資料庫（`db/`）與 SQL（`sql-files/`）

Hercules 把資料分兩類：

1. **靜態遊戲資料**（物品、魔物、技能、職業…）：放 `upstream/Hercules/db/` 的 libconfig `.conf`（少數舊格式 `.txt`），map-server 啟動時讀進記憶體。`upstream/Hercules/src/map/itemdb.cpp` 讀 item 資料時沒有任何 SQL 查詢，只讀 `.conf`。
2. **執行期狀態**（帳號、角色、物品欄、公會…）：存 MariaDB／MySQL，schema 在 `upstream/Hercules/sql-files/main.sql`。

## 1. renewal 與 pre-renewal 切換

- 編譯期決定：CMake `ENABLE_RENEWAL=ON`（預設）→ `upstream/Hercules/src/config/renewal.h` 定義 `RENEWAL` 與 `RENEWAL_CAST`／`RENEWAL_DROP`／`RENEWAL_EXP`／`RENEWAL_LVDMG`／`RENEWAL_EDP`／`RENEWAL_ASPD`；OFF 時定義 `DISABLE_RENEWAL`，以上全部不定義。
- 路徑：`upstream/Hercules/src/config/const.h` 定義 `DBPATH_RE "re/"`、`DBPATH_PRE "pre-re/"`，依 `RENEWAL` 選出 `DBPATH`。程式中用 `DBPATH "item_db.conf"` 等字串組路徑（例：`upstream/Hercules/src/map/itemdb.cpp`）。
- 同樣分 re／pre-re 的還有：`npc/re/` vs `npc/pre-re/`（`npc/(pre-)re/scripts_main.conf`）、`maps/re/` vs `maps/pre-re/`（mapcache）、char-server 的 `start_point_re`／`start_point_pre`、`sql-files/item_db_re.sql` vs `item_db.sql`。

## 2. `db/` 結構

### 分 re／pre-re 的檔（`db/re/`、`db/pre-re/`）

`achievement_db.conf`、`attr_fix.conf`、`autospell_db.conf`、`enchant_db.conf`、`exp_group_db.conf`、`exp_guild.txt`、`grade_db.conf`、`homunculus_db.conf`、`item_chain.conf`、`item_combo_db.conf`、`item_db.conf`、`item_group.conf`、`item_lapineddukddak.conf`、`item_lapineupgrade.conf`、`item_packages.conf`、`item_reform_info.conf`、`item_reform_list.conf`、`job_db.conf`、`map_zone_db.conf`、`mob_db.conf`、`mob_group.conf`、`mob_skill_db.conf`、`pet_db.conf`、`refine_db.conf`、`sc_config.conf`、`size_fix.txt`、`skill_db.conf`、`skill_tree.conf`、`statpoint.txt`、`unit_parameters_db.conf`。
`db/re/` 多一個 `level_penalty.conf`。

### 共用檔（`db/` 根目錄）

- 「2」系列是給使用者自訂、覆寫用的：`item_db2.conf`、`mob_db2.conf`、`mob_skill_db2.conf`、`mob_group2.conf`、`skill_db2.conf`、`pet_db2.conf`、`homunculus_db2.conf`。例：`itemdb.cpp` 依序讀 `DBPATH "item_db.conf"` 再讀 `"item_db2.conf"`，後者覆寫前者同 ID 項目。
- `constants.conf`：script 常數（`Identifier: value` 或 `{ Value:, Deprecated: }`）。
- `map_index.txt`：地圖名稱 ↔ index。
- 其他：`attendance_db.conf`、`achievement_rank_db.conf`、`captcha_db.conf`、`cashshop_db.conf`、`castle_db.conf`、`clans.conf`、`goldpc_db.conf`、`item_options.conf`、`option_drop_groups.conf`、`quest_db.conf`、`roulette_db.conf`、`stylist_db.conf`、`translations.conf`、`GeoIP.dat`，以及舊 txt 格式的 `abra_db.txt`、`create_arrow_db.txt`、`elemental_db.txt`、`job_db2.txt`、`mercenary_db.txt`、`mob_chat_db.txt`、`produce_db.txt`、`spellbook_db.txt` 等。

## 3. 代表例子：`item_db.conf`

每個檔開頭都有完整的「Entry structure」註解。`db/re/item_db.conf`：

```
item_db: (
{
	Id: 501
	AegisName: "Red_Potion"
	Name: "Red Potion"
	Type: "IT_HEALING"
	...
},
)
```

欄位重點（必填 `Id`、`AegisName`、`Name`）：`CloneItem`（複製另一物品再覆寫）、`Type`、`Buy`／`Sell`、`Weight`、`Atk`、`Matk`（pre-re 忽略）、`Def`、`Range`、`Slots`、`Job`（布林群組或 bitmask）、`Upper`、`Gender`、`Loc`、`WeaponLv`、`EquipLv`（可 `[min, max]`）、`Refine`、`Grade`、`DisableOptions`、`Subtype`、**`ViewSprite`**、`BindOnEquip`、`ForceSerial`、`BuyingStore`、`Delay`、`KeepAfterUse`、`DropAnnounce`、`ShowDropEffect`、`DropEffectMode`、`Trade`／`Nouse` 限制群組、`Stack`、**`Sprite`**、`Script`／`OnEquipScript`／`OnUnequipScript`／`OnRentalStartScript`／`OnRentalEndScript`（script 用 `<" ... ">` 多行字串）。

跟 client 顯示有關的欄位（`upstream/Hercules/doc/item_db.txt`）：
- `ViewSprite`：替換外觀 sprite。
- `Sprite`：「SpriteID will be sent to the client instead of ItemID」，server 端分開、client 端看起來是另一個物品。
- `DropEffectMode` 0 = 「Client Based (itemInfo EffectID)」。

其他格式文件：`doc/item_db.txt`、`doc/mob_db.txt`、`doc/mob_skill_db.md`、`doc/pet_db.txt`、`doc/unit_parameters_db.md`、`doc/option_drop_group.md`、`doc/item_bonus.md`、`doc/mob_db_mode_list.md`、`doc/quest_variables.md`、`doc/goldpc.md`。
常數文件 `doc/constants_re.md`、`doc/constants_pre-re.md` 由 `constdb2doc` 外掛產生（CHANGELOG `v2026.04` 提到它也會匯出 `item_options.conf` 常數）。

## 4. SQL（`sql-files/`）

| 檔案 | 說明 |
|---|---|
| `main.sql` | 主 schema。表格：`account_data`、`acc_reg_num_db`、`acc_reg_str_db`、`auction`、`autotrade_data`、`autotrade_merchants`、`char_achievements`、`cart_inventory`、`char`、`char_reg_num_db`、`char_reg_str_db`、`charlog`、`elemental`、`friends`、`hotkey`、`global_acc_reg_num_db`、`global_acc_reg_str_db`、`guild`、`guild_alliance`、`guild_castle`、`guild_expulsion`、`guild_member`、`guild_position`、`guild_skill`、`guild_storage`、`homunculus`、`interlog`、`inventory`、`ipbanlist`、`login`、`map_reg_num_db`、`map_reg_str_db`、`npc_market_data`、`sc_data`、`mail`、`memo`、`mercenary`、`mercenary_owner`、`party`、`pet`、`quest`、`ragsrvinfo`、`skill`、`skill_homunculus`、`sql_updates`、`storage`、`rodex_items`、`rodex_mail`、`npc_barter_data`、`npc_expanded_barter_data`、`emotes`、`hotkeys`、`adventurer_agency` |
| `logs.sql` | `atcommandlog`、`branchlog`、`chatlog`、`loginlog`、`mvplog`、`npclog`、`picklog`、`zenylog` |
| `upgrades/*.sql` | 以 `YYYY-MM-DD--HH-MM.sql` 命名（最早 2013-02-14，最新 2024-11-03），`index.txt` 為清單，`sql_updates` 表記錄已套用的時間戳 |
| `upgrades/eAthena-*-upgrade.sql`、`rAthena-*-upgrade.sql` | 從 eAthena／rAthena 資料庫轉換 |
| `item_db.sql`／`item_db_re.sql`／`item_db2.sql`、`mob_db*.sql`、`mob_skill_db*.sql` | **由 `db2sql` 外掛產生**（檔頭寫「GENERATED FILE DO NOT EDIT」，要改請改 `db/` 的 `.conf` 再重跑 db2sql）。map-server 本身不讀它們，用途是給外部工具／控制台查詢 |
| `tools/convert_engine_innodb.sql`、`convert_engine_myisam.sql`、`convert_passwords.sql` | 維護工具 |

表名可在 `conf/common/inter-server.conf` 的 `database_names` 改。
`v2023.04.12` 為 api-server 新增：`emotes`、`hotkeys`（hotkey v2）、`adventurer_agency`；`guild.emblem_data` 改為 `mediumblob`。

## 5. 轉換／維護工具（`tools/`）

舊格式轉新格式的腳本：`itemdbconverter.pl`、`mobdbconverter.py`、`mobskilldbconverter.py`、`petdbconverter.py`、`homundbconverter.py`、`questdbconverter.pl`、`constdbconverter.pl`、`skilldbconverter.php`、`itemcombodbconverter.py`、`level_penalty_converter.py`、`mob_race2_db_converter.py`、`mobavailconverter.py`、`mobgroupconverter.py`、`petevolutionconverter.py`、`scconfigconverter.py`、`attr_fix_converter.php`、`itemdb_jobmask_converter.pl`、`mapreg-converter.php`、`configconverter.pl`、`item_merge.lua` 等；`checksql.py`、`validate_sql-files.py` 檢查 SQL。
