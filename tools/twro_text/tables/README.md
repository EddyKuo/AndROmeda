# tools/twro_text/tables

NPC 對話和名稱的中文翻譯表，由 `tools/twro_text/build_twro_text.py` 讀取全部 `*.tsv`，合併成 client 用的 `twro_text.tsv`。

- 對話表一行一列，Tab 分隔：`種類<TAB>英文<TAB>中文`。種類有 `say`（一段 `mes`）、`menu`（選項）、`term`（填進 `{*}` 的詞）。`#` 開頭的行是註解，通常寫來源腳本。
- 檔名依腳本分類：`city_*`（城鎮）、`jobs*`、`re_jobs*`（轉職）、`quests*`、`re_quests*`（任務）、`re_instances_*`（副本）、`guides*`（解說員）、`kafra*`、`terms_*`（填詞）等。
- `mob_names.tsv`、`npc_names.tsv` 是導航表沒有的怪物名和 NPC 名，格式不同，看檔案開頭的註解。

新增一個表用 `extract_npc_text.py` 產生，不要手寫英文欄：英文欄是比對用的鍵。只填第三欄，`{*}` 和 `^RRGGBB` 色碼的數量與順序要和英文一樣。改完執行 `python tools/twro_text/twro_text_check.py` 再重新產生 `twro_text.tsv`。檔案清單和列數見 [341](../../../docs/3-features/34-text/341-twro-text.md)。
