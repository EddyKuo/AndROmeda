# tools/twro_text/tables

NPC 對話、名稱和系統訊息的中文翻譯表，由 `tools/twro_text/build_twro_text.py` 讀取全部 `*.tsv`，合併成 client 用的 `twro_text.tsv`。

## 內容

檔名依 rAthena 的腳本資料夾分類，結尾的 `_01`、`_02` 是同一類分成多個檔。檔案開頭的 `# source:` 列出來源腳本。

| 檔案 | 內容 |
| --- | --- |
| `prontera.tsv`、`city_*.tsv` | 普隆德拉和其他城鎮居民的對話 |
| `guides*.tsv` | 各城的解說員 |
| `kafra*.tsv`、`re_kafras_*.tsv` | 卡普拉職員、其他傳送與倉庫服務 |
| `airports_*.tsv` | 飛空艇與機場 |
| `merchants_*.tsv`、`re_merchants_*.tsv` | 精煉、染色、兌換等商人 |
| `jobs*.tsv`、`re_jobs_*.tsv` | 轉職任務，包含初心者學院、三轉和 Doram |
| `quests_*.tsv`、`re_quests_*.tsv` | 任務，包含頭飾、神器封印、技能任務、伊甸園 |
| `instances_*.tsv`、`re_instances_*.tsv` | 副本 |
| `guild*.tsv`、`re_guild*.tsv` | 公會與攻城戰 |
| `battleground*.tsv` | 戰場 |
| `events_*.tsv` | 活動 |
| `other_*.tsv`、`re_other_*.tsv` | 競技場、拍賣、結婚、傭兵等其他腳本 |
| `re_custom_*.tsv` | 羅札納 |
| `talk_*.tsv` | NPC 頭上說話、廣播、公告等不在對話視窗的文字 |
| `sys_map_msg.tsv` | 地圖伺服器的系統訊息（rAthena `map_msg.conf`） |
| `sys_ro_server.tsv` | 寫在 `ro_server` 程式裡的系統訊息 |
| `sys_atcommand_help.tsv` | GM 指令的說明（rAthena `conf/atcommands.yml` 的 Help） |
| `server_names.tsv` | 副本、代理公會、它們的會長 |
| `say_branches.tsv` | 對話裡被 `if` 切開、抽取工具接不起來的句子 |
| `npc_names_clear.tsv` | 沒有圖的 NPC（844 號）的名稱 |
| `npc_names_hidden.tsv` | 沒有身體的 NPC（111、139 號）的名稱。腳本自己的代號不用列，client 不會寫出來 |
| `npc_names_states.tsv` | 腳本後來才叫出來的 NPC（`script(CLOAKED)`、`script(DISABLED)`）的名稱 |
| `npc_plates.tsv` | 拿錯隔壁 NPC 名牌的 NPC。`npc` 列（6 欄：地圖、x、y、英文、中文）優先於 twRO 的導航表 |
| `mob_names.tsv`、`npc_names.tsv` | twRO 導航表沒有的怪物名和 NPC 名 |
| `quest_monsters.tsv` | 腳本給個別怪物取的名字，例如轉職考場的怪 |
| `terms_*.tsv` | 執行時填進 `{*}` 的詞，例如方向、顏色、稱呼 |
| `zz_parts.tsv` | 腳本用變數和條件拼句子的片段 |
| `own_items.tsv`、`own_mobs.tsv`、`own_skills.tsv`、`own_statuses.tsv` | twRO 沒有中文名的物品、怪物、技能、狀態。名稱是我們自己取的，不是官方名稱，見 [345](../../../docs/3-features/34-text/345-own-names.md) |
| `own_item_texts.tsv` | 手寫的物品說明，優先於 `item_texts.py` 產生的 |
| `answers.tsv` | 玩家要打字回答時可以打的中文 |
| `adven_boards.tsv`、`pieces.tsv` | 佈告欄、副本廣播，以及函式回傳的片段 |

一行一列，以 Tab 分隔，第一欄是種類。`#` 開頭的行是註解。

| 種類 | 格式 |
| --- | --- |
| `say` | 一段 `mes` 對話：英文、中文，換行寫成 `\n` |
| `menu` | 對話選項：英文、中文 |
| `term` | 填進 `{*}` 的詞：英文、中文 |
| `talk` | 頭上說話、廣播：英文、中文 |
| `sys` | 系統訊息：英文、中文 |
| `name` | NPC 名：英文、中文 |
| `mobname` | 怪物名：魔物 ID、英文、中文 |
| `itemname` | 物品名：物品 ID、英文、中文 |
| `skillname` | 技能名：技能 ID、rAthena 的代號、中文 |
| `statusname` | 狀態名：EFST 編號、代號、中文 |
| `itemtext` | 物品說明：物品 ID、英文名、中文說明，換行寫成 `\n` |
| `itemline` | 物品說明裡的一行：物品 ID、twRO 說明裡的英文、中文 |
| `answer` | 玩家打的答案：伺服器要的英文、玩家可以打的中文。一個英文可以有好幾列，一個中文只能對到一個英文；空白、標點和大小寫不算 |
| `npc` | 某一格的 NPC 名：地圖、x、y、英文、中文 |
| `mate` | 生命體、精靈、傭兵剛得到時的名字：種類編號、英文、中文。在 `mates.tsv`；寵物的由 `build_twro_text.py` 照怪物名產生。主人改過名的不翻 |
| `foe` | 腳本給個別怪物取的名字：英文、中文。比同一種怪的 `mobname` 優先，玩家才分得出來 |

## 怎麼修改

- 新增一個表用 `extract_npc_text.py` 產生，不要手寫英文欄：英文欄是比對用的鍵。`foe` 沒有自動抽取，英文照腳本裡的名字手寫。
- 只填中文欄。`{*}` 和 `^RRGGBB` 色碼的數量與順序要和英文一樣。刻意保留英文的列，中文欄寫 `{keep}`。標籤照抄，`<INFO>` 裡面也不要翻：`<NAVI>[卡普拉]<INFO>prontera,146,89,0,100,0,0</INFO></NAVI>` 只翻方括號裡的名稱。
- 改完執行 `python tools/twro_text/twro_text_check.py tools/twro_text/tables`，再重新產生 `twro_text.tsv`，然後照 [342 §10](../../../docs/3-features/34-text/342-twro-text-all.md#10-每一句都拿去查一次表2026-12-29) 檢查。
- `own_*.tsv` 只補 twRO 沒有中文的地方，由 `tools/twro_text/own_names.py` 讀取。twRO 之後有了官方名稱，建表時會自動改用官方的，這裡的列可以刪掉。檢查時加 `--official 建好的表格資料夾`，會列出和官方名稱撞名的列，以及已經用不到的列。

## 相關文件

- [341 twRO 中文名稱與對話](../../../docs/3-features/34-text/341-twro-text.md)
