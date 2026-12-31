# tools/twro_text

產生 `twro_text.tsv`：伺服器送來的是英文的怪物名、NPC 名和對話，client 用這張表換成 twRO 中文。官方有的名稱從 twRO 的導航表取，對話來自 `tables/` 的翻譯。

## 內容

- `build_twro_text.py`：合併官方名稱和 `tables/` 的翻譯，寫出 `twro_text.tsv`。`--report` 另外寫出沒有中文名的清單。
- `extract_npc_text.py`：從指定的 NPC 腳本抽出對話和選項，寫進一個翻譯表。已有的中文會保留。
- `twro_text_prepare.py`：掃過伺服器載入的所有腳本，產生待翻譯的列。
- `twro_text_parts.py`：找出腳本用變數和條件拼出句子的片段。
- `twro_text_fill.py`：用「英文＋Tab＋中文」的檔案填入中文欄。
- `twro_text_check.py`：檢查 `{*}` 和色碼的數量、標籤（`<NAVI>`、`<INFO>` 等）、簡體字、忘記翻的列，以及一個中文答案對到兩個英文。`--strict` 時中文空白也算錯。可以給檔案或整個資料夾。自我測試是 `test_twro_text_check.py`。
- `twro_text_sweep.py`：把伺服器載入的每一頁、每個選項交給 client 的查表程式，列出出來還是英文的，以及同一選單裡看起來一樣的選項。說明見 [342 §10](../../docs/3-features/34-text/342-twro-text-all.md#10-每一句都拿去查一次表2026-12-29)。
- `twro_text_gaps.py`：比對腳本和成品，列出仍是英文的內容。
- `script_text.py`：讀 NPC 腳本。一行不是 UTF-8 時當成 CP949（EUC-KR），和 client 的 `readable_text` 相同。其他工具讀腳本都用它，自我測試是 `test_script_text.py`。
- `server_text_scan.py`：找出 `ro_server/src` 會送到玩家眼前、但翻譯表沒有的句子。加 `--rathena` 時也查 GM 指令說明、副本名和代理公會名。自我測試是 `test_server_text_scan.py`。
- `test_npc_plates.py`、`test_twro_text_parts.py`：自我測試，前者是 NPC 名牌和比對順序，後者是拼出來的句子。CTest 名稱是 `ro_npc_plates_selftest`、`ro_text_parts_selftest`。
- `own_names.py`：twRO 沒有中文名時，改用 `tables/own_*.tsv` 裡我們自己取的名稱。
- `item_script.py`、`item_texts.py`：從伺服器的物品腳本產生中文說明，給 twRO 沒有說明的物品用。
- `tables/`：翻譯表，見 [tables/README.md](tables/README.md)。

## 從哪裡開始看

[341](../../docs/3-features/34-text/341-twro-text.md) 說明資料來源、翻譯檔格式和 client 的比對方式，[342](../../docs/3-features/34-text/342-twro-text-all.md) 是全部翻譯的流程，[345](../../docs/3-features/34-text/345-own-names.md) 是 twRO 沒有中文的物品、怪物、技能和狀態。

## 怎麼修改

- 新腳本或腳本更新後，抽出要翻的列：`python tools/twro_text/extract_npc_text.py tools/twro_text/tables/<名稱>.tsv <NPC 腳本>`。
- 翻完一定要檢查，`{*}` 數量不對時 client 填進去的值會錯位：`python tools/twro_text/twro_text_check.py tools/twro_text/tables`。
- 重新產生表，指令和參數見 [257 §4](../../docs/2-dev/25-programs/257-data-generators-design.md)。需要 `ro_lub_dump`，並要先有 `appearance_db.json`。產物放在 `appearance_db.json` 同一個資料夾。
- 一句英文可以配到好幾列時：先看整句相同的列，再看有 `{*}` 的列。有 `{*}` 的由 `build_twro_text.py` 排成字多的在前（`most_words_first`），client 用第一個配得上的。相連的 `{*}{*}` 永遠配不上，不要寫。
- 重建後跑 `twro_text_sweep.py`，再跑四支任務產生器的 `--check`，ro-agent 靠選項的文字認選項。
- `ro_server` 新增給玩家看的訊息時，在 `tables/sys_ro_server.tsv` 加一列，再跑 `python tools/twro_text/server_text_scan.py`。漏掉時 CTest `ro_server_text` 會失敗，見 [344 §6](../../docs/3-features/34-text/344-client-text.md)。
- `--report` 不要寫成 `build/twro_text_missing.tsv`，那是 client 遊玩時記錄沒翻到的英文用的檔名。
