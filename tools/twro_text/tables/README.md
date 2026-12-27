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
| `mob_names.tsv`、`npc_names.tsv` | twRO 導航表沒有的怪物名和 NPC 名 |
| `quest_monsters.tsv` | 腳本給個別怪物取的名字，例如轉職考場的怪 |
| `terms_*.tsv` | 執行時填進 `{*}` 的詞，例如方向、顏色、稱呼 |
| `zz_parts.tsv` | 腳本用變數和條件拼句子的片段 |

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
| `foe` | 腳本給個別怪物取的名字：英文、中文。比同一種怪的 `mobname` 優先，玩家才分得出來 |

## 怎麼修改

- 新增一個表用 `extract_npc_text.py` 產生，不要手寫英文欄：英文欄是比對用的鍵。`foe` 沒有自動抽取，英文照腳本裡的名字手寫。
- 只填中文欄。`{*}` 和 `^RRGGBB` 色碼的數量與順序要和英文一樣。刻意保留英文的列，中文欄寫 `{keep}`。
- 改完執行 `python tools/twro_text/twro_text_check.py tools/twro_text/tables/*.tsv`，再重新產生 `twro_text.tsv`。

## 相關文件

- [341 twRO 中文名稱與對話](../../../docs/3-features/34-text/341-twro-text.md)
