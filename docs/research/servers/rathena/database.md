# 資料庫：db/ YAML 與 SQL schema

rAthena 的「資料」分兩種：

- **遊戲靜態資料**（物品、怪物、技能…）：放在 `upstream/rathena/db/`，大多是 YAML，由 map-server（部分由 char-server）啟動時讀入記憶體。
- **玩家動態資料**（帳號、角色、背包、公會…）：存在 MySQL/MariaDB，schema 在 `upstream/rathena/sql-files/`。

## 1. db/ 目錄結構

| 位置 | 內容 |
|---|---|
| `db/*.yml`（根目錄） | 「入口檔」：大多只有 Header 和 Footer，Footer 依模式 import `pre-re/` 或 `re/`，最後 import `db/import/` |
| `db/re/` | Renewal 資料（55 個項目，含 `generator/`） |
| `db/pre-re/` | Pre-Renewal 資料（38 個項目） |
| `db/import-tmpl/` | 使用者覆寫範本，`make import` 會複製成 `db/import/` |
| `db/map_index.txt` | 地圖名→索引（1323 行）。註解：索引永不改變、新地圖只能加在最後，索引 0 保留為錯誤 |
| `db/map_cache.dat`（約 3 MB）、`db/re/map_cache.dat`、`db/pre-re/map_cache.dat` | 地圖格子資料快取（見下） |
| `db/GeoIP.dat` | GeoIP 資料 |
| 剩餘 `.txt` | 尚未轉 YAML 的舊格式：`skill_changematerial_db.txt`、`skill_damage_db.txt`、`status_disabled.txt`、各模式的 `mob_skill_db.txt`、`produce_db.txt`、`item_noequip.txt`、`job_noenter_map.txt`、`skill_nocast_db.txt` |

`src/config/const.hpp`：`DBPATH` 在 Renewal 為 `"re/"`，否則 `"pre-re/"`；`conf/map_athena.conf`、`conf/char_athena.conf` 都有 `db_path: db`。

### 只存在 re/ 的檔（pre-re 沒有）

依 `ls` 比對：`elemental_db.yml`、`enchantgrade.yml`、`item_enchant.yml`、`item_packages.yml`、`item_randomopt_db.yml`、`item_randomopt_group.yml`、`item_reform.yml`、`job_outfits.yml`、`laphine_synthesis.yml`、`laphine_upgrade.yml`、`level_penalty.yml`、`magicmushroom_db.yml`、`map_drops.yml`、`reputation*.yml`、`spellbook_db.yml`、`stylist.yml` 等（反映 Renewal 才有的系統）。

## 2. YAML 格式

每個 YAML DB 檔都有三段：

```yaml
Header:
  Type: ITEM_DB      # 資料庫型別，載入時會比對
  Version: 3         # 格式版本

Body:
  - Id: ...          # 資料列

Footer:
  Imports:
  - Path: db/pre-re/item_db.yml
    Mode: Prerenewal # 只在編成 Pre-Renewal 時載入
  - Path: db/re/item_db.yml
    Mode: Renewal
  - Path: db/import/item_db.yml
```

（取自 `upstream/rathena/db/item_db.yml`；`db/re/item_db.yml` 再 import `item_db_usable.yml`、`item_db_equip.yml`、`item_db_etc.yml`。）

每個檔案開頭都有大段 `#` 註解，逐欄說明欄位與預設值，是最直接的格式文件。另外 `upstream/rathena/doc/yaml/db/` 與 `upstream/rathena/doc/yaml/sql/` 有欄位格式文件，`upstream/rathena/doc/item_db.txt`、`mob_db.txt`、`skill_db.txt`、`quest_db.txt` 等有更詳細說明。

### 載入器（`upstream/rathena/src/common/database.hpp/.cpp`）

- `YamlDatabase(type, version, minimumVersion)`：檢查 Header 的 Type 與 Version；版本低於 `minimumVersion` 時顯示 `Database version %hu is not supported anymore. Minimum version is: %hu`（此時用 `yamlupgrade` 工具升級）。
- `parseImports()`：讀 `Footer.Imports`，`Mode` 與編譯模式（`Renewal`／`Prerenewal`）不符就略過。
- 衍生：`TypesafeYamlDatabase<key, data>`、`TypesafeCachedYamlDatabase<key, data>`。

### 已存在的 Header Type（根目錄 YAML 掃描結果）

`ABRA_DB`、`ACHIEVEMENT_DB`、`ACHIEVEMENT_LEVEL_DB`、`ATTENDANCE_DB`、`ATTRIBUTE_DB`、`BATTLEGROUND_DB`、`CAPTCHA_DB`、`CASTLE_DB`、`COMBO_DB`、`CONSTANT_DB`、`CREATE_ARROW_DB`、`ELEMENTAL_DB`、`ENCHANTGRADE_DB`、`GUILD_EXP_DB`、`GUILD_SKILL_TREE_DB`、`HOMUN_EXP_DB`、`HOMUNCULUS_DB`、`INSTANCE_DB`、`ITEM_CASH_DB`、`ITEM_DB`、`ITEM_ENCHANT_DB`、`ITEM_GROUP_DB`、`ITEM_PACKAGE_DB`、`ITEM_REFORM_DB`、`JOB_STATS`、`LAPHINE_SYNTHESIS_DB`、`LAPHINE_UPGRADE_DB`、`MAGIC_MUSHROOM_DB`、`MAP_DROP_DB`、`MERCENARY_DB`、`MOB_CHAT_DB`、`MOB_DB`、`MOB_ITEM_RATIO_DB`、`MOB_SUMMONABLE_DB`、`PENALTY_DB`、`PET_DB`、`QUEST_DB`、`RANDOM_OPTION_DB`、`RANDOM_OPTION_GROUP`、`READING_SPELLBOOK_DB`、`REFINE_DB`、`REPUTATION_DB`、`REPUTATION_GROUP_DB`、`SIZE_FIX_DB`、`SKILL_DB`、`SKILL_TREE_DB`、`STATPOINT_DB`、`STATUS_DB`、`STYLIST_DB`。

## 3. 代表性資料庫

### 規模（Renewal）

| 檔案 | 行數 | 筆數（`  - Id:` 計數） |
|---|---|---|
| `db/re/item_db_equip.yml` | 272,224 | 12,982 |
| `db/re/item_db_etc.yml` | 102,183 | 9,959 |
| `db/re/item_db_usable.yml` | 88,665 | 6,415 |
| `db/re/mob_db.yml` | 120,900 | 2,675 |
| `db/re/skill_db.yml` | 50,782 | 1,635 |
| `db/pre-re/mob_db.yml` | — | 1,004 |

### item_db（`ITEM_DB` Version 3）

欄位：`Id`、`AegisName`（腳本用、不可有空白）、`Name`、`Type`、`SubType`、`Buy`/`Sell`、`Weight`（10 = 1 重量）、`Attack`、`MagicAttack`、`Defense`、`Range`、`Slots`、`Jobs`、`Classes`、`Gender`、`Locations`、`WeaponLevel`、`ArmorLevel`、`EquipLevelMin/Max`、`Refineable`、`Gradable`、`View`（外觀 sprite）、`AliasName`（送給 client 的是另一物品的 AegisName）、`Flags`（`BuyingStore`、`DeadBranch`、`Container`、`UniqueId`、`BindOnEquip`、`DropAnnounce`、`NoConsume`、`DropEffect`）、`Delay`、`Stack`、`NoUse`、`Trade`（`NoDrop`、`NoTrade`、`NoSell`、`NoCart`、`NoStorage`、`NoGuildStorage`、`NoMail`、`NoAuction`…）、`Script`、`EquipScript`、`UnEquipScript`。

### mob_db（`MOB_DB` Version 5）

欄位：`Id`、`AegisName`、`Name`、`Level`、`Hp`、`Sp`、`BaseExp`、`JobExp`、`MvpExp`、`Attack`/`Attack2`（Pre-Re 為最小/最大攻擊；Re 為基礎攻擊/基礎魔攻）、`Defense`、`MagicDefense`、`Resistance`、`MagicResistance`、六圍、`AttackRange`、`SkillRange`、`ChaseRange`、`Size`、`Race`、`RaceGroups`、`Element`、`ElementLevel`、`WalkSpeed`、`AttackDelay`、`AttackMotion`、`ClientAttackMotion`、`DamageMotion`、`DamageTaken`、`GroupId`、`Title`、`Ai`、`Class`、`Modes`、`MvpDrops`、`Drops`。範例第一筆：`Id: 1001, AegisName: SCORPION, Level: 16, Hp: 136`。

### skill_db（`SKILL_DB`）

欄位：`Id`、`Name`、`Description`、`MaxLevel`、`Type`、`TargetType`、`DamageFlags`、`Flags`、`Range`、`Hit`、`HitCount`、`Element`、`SplashArea`、`ActiveInstance`、`Knockback`、`GiveAp`、`CopyFlags`、`NoNearNPC`、`CastCancel`、`CastDefenseReduction`、`CastTime`、`AfterCastActDelay`、`AfterCastWalkDelay`、`Duration1/2`、`Cooldown`、`FixedCastTime`、`CastTimeFlags`、`CastDelayFlags`、`Requires`、`Unit`、`Status`。可依等級給陣列值，例如 `SM_BASH`（Id 5）的 `Requires.SpCost` 為 Lv1–5 各 8、Lv6–10 各 15。

### status.yml（`STATUS_DB`）

`Status`、`Icon`（預設 `EFST_BLANK`，client 狀態圖示）、`DurationLookup`、`States`、`CalcFlags`、`Opt1`、`Opt2`、`Opt3`、`Options`（client 特效）、`Flags`、`MinRate`、`MinDuration`、`Fail`、`EndOnStart`、`EndReturn`、`EndOnEnd`、`Script`。

## 4. 地圖資料：map_cache.dat

`upstream/rathena/doc/map_cache.txt`：map-server「不再直接讀 GRF」，而是讀 map cache（只含地圖有用的資料）。預設附上 kRO Sakray 地圖的 cache；自訂地圖用 `mapcache` 工具（讀 `conf/grf-files.txt` 指定的 GRF/data 目錄、`db/map_index.txt`，輸出 `db/(pre-)re/map_cache.dat`）。

不過現行程式碼仍保留 `use_grf` 選項（`conf/map_athena.conf`：「Read map data from GATs and RSWs in GRF files or a data directory as referenced by grf-files.txt rather than from the mapcache?」），讀取路徑為 `data\<map>.gat`、`data\<map>.rsw`（`src/map/map.cpp`、`src/tool/mapcache.cpp`）。

## 5. SQL schema（`upstream/rathena/sql-files/`）

### main.sql 的資料表

`acc_reg_num`、`acc_reg_str`、`achievement`、`auction`、`barter`、`db_roulette`、`bonus_script`、`buyingstore_items`、`buyingstores`、`cart_inventory`、`char`、`char_reg_num`、`char_reg_str`、`charlog`、`clan`、`clan_alliance`、`elemental`、`friends`、`global_acc_reg_num`、`global_acc_reg_str`、`guild`、`guild_alliance`、`guild_castle`、`guild_expulsion`、`guild_member`、`guild_position`、`guild_skill`、`guild_storage`、`guild_storage_log`、`homunculus`、`hotkey`、`interlog`、`inventory`、`ipbanlist`、`login`、`mail`、`mail_attachments`、`mapreg`、`market`、`memo`、`mercenary`、`mercenary_owner`、`sales`、`sc_data`、`skillcooldown`、`party`、`party_bookings`、`pet`、`quest`、`skill`、`skill_homunculus`、`skillcooldown_homunculus`、`skillcooldown_mercenary`、`storage`、`vending_items`、`vendings`。

### `login` 表（帳號）

欄位：`account_id`（AUTO_INCREMENT 從 2000000 開始）、`userid varchar(23)`、`user_pass varchar(32)`、`sex enum('M','F','S')`、`email`、`group_id`、`state`、`unban_time`、`expiration_time`、`logincount`、`lastlogin`、`last_ip`、`birthdate`、`character_slots`、`pincode varchar(4)`、`pincode_change`、`vip_time`、`old_group`、`web_auth_token varchar(17)`、`web_auth_token_enabled`。預設資料：`(1, 's1', 'p1', 'S', 'athena@athena.com')`（伺服器間連線用帳號）。

### 其他

- `logs.sql`：`atcommandlog`、`branchlog`、`cashlog`、`chatlog`、`feedinglog`、`loginlog`、`mvplog`、`npclog`、`picklog`、`zenylog`。
- `web.sql`：`guild_emblems`、`user_configs`、`char_configs`、`merchant_configs`。
- `roulette_default_data.sql`：client 輪盤遊戲的預設資料。
- `item_db*.sql`、`mob_db*.sql`、`mob_skill_db*.sql`：`use_sql_db` 時用（需先以 `yaml2sql` 轉換）。
- `upgrades/`：73 個 `upgrade_YYYYMMDD.sql`。`compatibility/`、`tools/`（引擎轉換、密碼轉換 `convert_passwords.sql` 等）。

### 伺服器與資料表的歸屬

`upstream/rathena/doc/source_doc.txt` 第 4 節：login 管 `login`、帳號變數；char 管角色、背包、倉庫、公會、隊伍、寵物、信件、任務、生命體、傭兵、元素精靈等；map 管 `mapreg`（全域 `$` 變數）、`buyingstores`、`vendings`。並說明「各伺服器理論上可放在不同主機各自的資料庫，但多年未維護已經壞了」。
