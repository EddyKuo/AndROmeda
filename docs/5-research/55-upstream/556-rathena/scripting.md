# NPC Script 引擎

## 1. 文件與原始碼位置

| 位置 | 內容 |
|---|---|
| `upstream/rathena/doc/script_commands.txt` | 官方參考手冊，11,801 行，最後更新 20250517；約 769 個以 `*` 開頭的指令條目 |
| `upstream/rathena/src/map/script.cpp` | 引擎本體（28,660 行）：parser、虛擬機、所有 `BUILDIN_FUNC` |
| `upstream/rathena/src/map/script.hpp` | `struct script_code`、`struct script_state`、`parse_script_()`、`run_script()`、`run_script_main()`、`script_pushint/pushstr` 等巨集 |
| `upstream/rathena/src/map/script_constants.hpp` | 匯出給腳本的常數（11,092 行），例如 NPC sprite 用 `export_constant_npc(JT_4_F_ALCHE_A)` 去掉 `JT_` 前綴 |
| `upstream/rathena/src/map/npc.cpp/.hpp` | NPC 物件、top-level 指令解析、商店等 |
| `upstream/rathena/src/map/npc_chat.cpp` | PCRE 對話比對 |
| `upstream/rathena/src/map/mapreg.cpp` | 全域永久變數（`$`）存在 `mapreg` 表 |
| `upstream/rathena/src/custom/script.inc`、`script_def.inc` | 使用者自訂指令的放置點（`script.cpp` 第 27878 行與 28657 行 include） |
| `upstream/rathena/conf/script_athena.conf` | `warn_func_mismatch_paramnum`、`check_cmdcount: 655360`、`check_gotocount: 2048`、`input_max_value: 10000000` |
| `upstream/rathena/doc/sample/`、`upstream/rathena/npc/test/` | 範例與測試腳本 |
| `upstream/rathena/doc/mapflags.txt`、`doc/atcommands.txt`、`doc/item_bonus.txt`、`doc/quest_variables.txt`、`doc/whisper_sys.txt` | 相關參考 |

## 2. 新增指令的方式

`script.cpp` 第 4909–4913 行的巨集：

```cpp
#define BUILDIN_DEF(x,args) { buildin_ ## x , #x , args, nullptr }
#define BUILDIN_DEF2(x,x2,args) { buildin_ ## x , x2 , args, nullptr }
#define BUILDIN_DEF_DEPRECATED(x,args,deprecationdate) ...
#define BUILDIN_FUNC(x) int32 buildin_ ## x (struct script_state* st)
```

所有指令登錄在 `struct script_function buildin_func[]`（`script.cpp` 第 27928 行起），`add_buildin_func()` 啟動時註冊。`script.cpp` 中 `BUILDIN_DEF*` 出現 676 次。

參數型別字元（`doc/source_doc.txt` 第 9 節）：`i` 整數、`s` 字串、`v` 變數、`l` label、`r` 參照、`?` 一個可選、`*` 不定數量可選。

範例：`mes` 指令（`BUILDIN_FUNC(mes)`）對每個字串參數呼叫 `clif_scriptmes()`，送出 `ZC_SAY_DIALOG` 封包，並設定 `st->mes_active = 1`。可見 script 指令與 client 封包的關係是「一個指令 → 一個或多個 clif_* 送包函式」。

## 3. 載入結構

`script_commands.txt`「Script loading structure」節，加上 `src/map/map.cpp` 的 `map_reloadnpc()`：

- Renewal 載入 `npc/re/scripts_main.conf`，Pre-Renewal 載入 `npc/pre-re/scripts_main.conf`（以 `#ifdef RENEWAL` 切換）。
- `scripts_main.conf` 內容（Renewal）：
  ```
  npc: npc/other/Global_Functions.txt
  npc: npc/other/CashShop_Functions.txt
  import: npc/scripts_athena.conf      (以及 guild / jobs / mapflags / monsters / warps)
  import: npc/re/scripts_athena.conf   (以及 re 版本的各分類)
  import: npc/scripts_custom.conf
  ```
- `npc: <路徑>` 載入腳本、`delnpc: <路徑>` 卸載；同一檔不會載入兩次。
- 註解：`//` 與 `/* */`。

### npc/ 目錄

| 路徑 | 內容 |
|---|---|
| `npc/re/`、`npc/pre-re/` | 模式專屬：airports、cities、guides、jobs、kafras、mapflag、merchants、mobs、other、quests、warps（re 另有 battleground、custom、guild、guild3、instances） |
| `npc/`（共用） | airports、barters.yml、battleground、cities、custom、events、guild、guild2、instances、jobs、kafras、mapflag、merchants、mobs、other、quests、warps |
| `npc/custom/` | 非官方範例：healer、warper、jobmaster、stylist、card_remover、resetnpc、woe_controller… |
| `npc/test/` | 測試腳本 |

`npc/` 總大小約 29 MB。

## 4. Top-level 指令（以 TAB 分隔）

腳本在載入時先執行 top-level 指令，建立 NPC、怪物、地圖旗標等，此時還沒有變數。文件以 `%TAB%` 表示 TAB：

| 種類 | 語法 |
|---|---|
| 地圖旗標 | `<map>%TAB%mapflag%TAB%<flag>` |
| 怪物刷新 | `<map>{,x,y,xs,ys}%TAB%monster%TAB%<name>{,<lv>}%TAB%<mob id>,<amount>{,<delay1>,<delay2>,<event>,<size>,<ai>}` |
| 傳送點 | `<map>,<x>,<y>,<facing>%TAB%warp%TAB%<name>%TAB%<spanx>,<spany>,<to map>,<toX>,<toY>`（另有 `warp2`） |
| NPC | `<map>,<x>,<y>,<facing>%TAB%script%TAB%<NPC Name>%TAB%<sprite id>{,<triggerX>,<triggerY>},{<code>}` |
| 浮動 NPC | map 寫 `-` |
| 商店 | `shop`、`cashshop`、`itemshop`、`pointshop`、`marketshop` |
| 複製 | `duplicate(<NPC>)` |
| 函式 | `function%TAB%script%TAB%<name>%TAB%{<code>}` |

facing 以 45 度為單位逆時針計數，0 朝地圖上方。

實際例子（`npc/custom/healer.txt`）：

```
-	script	Healer	-1,{
	.@Price = 0;
	...
	specialeffect2 EF_HEAL2;
	percentheal 100,100;
	...
	end;
}
alberta,25,240,6	duplicate(Healer)	Healer#alb	909
```

商店例（`npc/re/merchants/shops.txt`）：

```
alberta_in,176,97,5	shop	Advanced Potion Merchant#alb	4_F_ALCHE_A,11621:-1,11622:-1,...
```

`4_F_ALCHE_A` 這種 sprite 名稱來自 `src/map/npc.hpp` 的 `enum e_job_types`（`JT_` 前綴）。NPC sprite ID 合法範圍見 `npcdb_checkid()`：`NPC_RANGE1`（44 起）、`NPC_RANGE2`（400 起，註解為官方 `JT_MON_BEGIN` 前）、`NPC_RANGE3`（10000～19999，官方 `JT_NEW_NPC_3RD_BEGIN/END`），以及 `JT_HIDDEN_WARP_NPC`、`JT_INVISIBLE`。

## 5. 變數

`script_commands.txt`「Variables」節：變數名不分大小寫，由「前綴（範圍與壽命）＋名稱＋後綴（型別）」組成。

| 前綴 | 範圍 | 儲存 |
|---|---|---|
| （無） | 角色、永久 | char-server 的 `char_reg_num`／`char_reg_str` |
| `@` | 角色、暫時 | 記憶體 |
| `$` | 全域、永久 | map-server 的 `mapreg` 表 |
| `$@` | 全域、暫時 | 記憶體 |
| `.` | NPC 變數 | NPC 重載或重啟即消失 |
| `.@` | scope 變數 | 腳本結束或函式返回即消失 |
| `'` | instance 變數 | |
| `#` | 帳號、永久（單一 char-server） | `acc_reg_num`／`acc_reg_str` |
| `##` | 帳號、永久（跨 char-server 共用，由 login 保存） | `global_acc_reg_num`／`global_acc_reg_str` |

後綴：無＝整數、`$`＝字串。

## 6. 指令分類（`script_commands.txt` 目錄）

1. Basic commands（`mes`、`next`、`close`、`menu`、`select`、`input`、`goto`、`callfunc`…）
2. Information-retrieving commands（`getiteminfo`、`strcharinfo`…）
3. Checking commands
4. Player-related commands
5. Mob / NPC-related commands
6. Other commands
7. Instance commands
8. Quest Log commands
9. Battleground commands
10. Pet commands（10.1 Pet AI）
11. Homunculus commands
12. Mercenary commands
13. Party commands
14. Channel commands
15. Achievement commands

### `mes` 文字中可嵌入的 client 標記

`mes` 支援 `^RRGGBB` 顏色碼；另外可嵌入 client 解析的標籤，例如 `<QUEST>Quest<INFO>1</INFO></QUEST>`（任務連結）、`<MSG>1</MSG>`（顯示 client msgstringtable 第 N 條）、`<TIPBOX>...<INFO>1</INFO></TIPBOX>`。

### 直接驅動 client 表現的指令（代表例）

| 指令 | 文件位置（行） | 與 client 的關係 |
|---|---|---|
| `cutin "<filename>",<position>` | 8366 | 圖檔從 client 的 `data\texture\유저인터페이스\illust` 讀取（GRF 或 data 資料夾），必須是 bitmap，洋紅 `#ff00ff` 為透明 |
| `soundeffect` / `soundeffectall` | 8430 | 檔名為 GRF 內的 `.wav`，type 0 時從 `\data\wav\` 播放；檔名含副檔名最長 23 字元 |
| `specialeffect` / `specialeffect2` | 6346 / 6369 | 播放 client 特效編號（列表見 `doc/effect_list.md`） |
| `viewpoint` / `viewpointmap` | 8294 / 8330 | 小地圖標記 |
| `showscript` | 4440 | 頭上文字 |
| `setnpcdisplay` | 7360 | 改 NPC 名稱、外觀 class |
| `camerainfo` | 8555 | client 鏡頭 |
| `openstylist`、`opendressroom`、`open_roulette` | 8585、11200、9900 | 開啟 client UI |
| `navigateto` | 11211 | client 導航系統（需 navi 檔，見 client-facing-notes.md） |
| `hateffect` | 11244 | 頭飾特效 |
| `mesitemlink` | 11372 | 對話中的物品連結 |
| `setdialogalign` | 11769 | 對話框對齊 |
| `specialpopup(<popup ID>)` | 8686 | 顯示 client `spopup.lub` 清單中的彈窗／文字；需 packet version 2022-10-05 以上 |

### 文件中明列 client 版本需求的指令

`script_commands.txt` 中寫明「requires packet version / requires client」的指令：

| 指令 | 需求 |
|---|---|
| `openstylist` | packet version 2015-11-04 以上 |
| `laphine_synthesis` | 2016-06-01 以上 |
| `laphine_upgrade` | 2017-07-26 以上 |
| `openbank` | 2015-12-02 以上 |
| `enchantgradeui` | 2020-07-24 以上 |
| `item_reform` | 2021-11-03 以上 |
| `item_enchant(<client side LUA index>)` | 2021-11-03 以上；client 重量超過 70% 時 client 自己拒絕開 UI |
| `opentips` | 2017-11-22 以上 |
| `specialpopup` | 2022-10-05 以上 |
| `open_quest_ui` | 2015-12-02 以上 |
| `navigateto` | client 2011-10-10aRagEXE 以上 |
| `hateffect` | client 2015-05-13aRagEXE 以上 |
| `mesemotion` | 2023-03-02 以上 |
