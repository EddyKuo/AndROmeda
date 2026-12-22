# tools/twro_text

產生 `twro_text.tsv`：伺服器送來的是英文的怪物名、NPC 名和對話，client 用這張表換成 twRO 中文。官方有的名稱從 twRO 的導航表取，對話來自 `tables/` 的翻譯。

## 內容

- `build_twro_text.py`：合併官方名稱和 `tables/` 的翻譯，寫出 `twro_text.tsv`。`--report` 另外寫出沒有中文名的清單。
- `extract_npc_text.py`：從指定的 NPC 腳本抽出對話和選項，寫進一個翻譯表。已有的中文會保留。
- `twro_text_prepare.py`：掃過伺服器載入的所有腳本，產生待翻譯的列。
- `twro_text_parts.py`：找出腳本用變數和條件拼出句子的片段。
- `twro_text_fill.py`：用「英文＋Tab＋中文」的檔案填入中文欄。
- `twro_text_check.py`：檢查 `{*}` 和色碼的數量、簡體字、忘記翻的列。`--strict` 時中文空白也算錯。
- `twro_text_gaps.py`：比對腳本和成品，列出仍是英文的內容。
- `tables/`：翻譯表，見 [tables/README.md](tables/README.md)。

## 從哪裡開始看

[341](../../docs/3-features/34-text/341-twro-text.md) 說明資料來源、翻譯檔格式和 client 的比對方式，[342](../../docs/3-features/34-text/342-twro-text-all.md) 是全部翻譯的流程。

## 怎麼修改

- 新腳本或腳本更新後，抽出要翻的列：`python tools/twro_text/extract_npc_text.py tools/twro_text/tables/<名稱>.tsv <NPC 腳本>`。
- 翻完一定要檢查，`{*}` 數量不對時 client 填進去的值會錯位：`python tools/twro_text/twro_text_check.py tools/twro_text/tables/*.tsv`。
- 重新產生表，指令和參數見 [257 §4](../../docs/2-dev/25-programs/257-data-generators-design.md)。需要 `ro_lub_dump`，並要先有 `appearance_db.json`。產物放在 `appearance_db.json` 同一個資料夾。
- `--report` 不要寫成 `build/twro_text_missing.tsv`，那是 client 遊玩時記錄沒翻到的英文用的檔名。
