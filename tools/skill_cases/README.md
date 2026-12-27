# tools/skill_cases

技能前置條件的測試案例。只列技能再逐一施放時，很多失敗其實是條件不對，例如沒裝弓、治癒的目標不是不死系、陷阱放在已經有陷阱的格子。案例把條件寫清楚，剩下的失敗才值得查。

## 內容

- `gen_skill_cases.py`：產生 `cases.json`。每個案例寫明職業、技能、目標、需要的武器與狀態、施放前後的指令，以及怎樣算成功。預設讀 `build/appearance_db.json`、`upstream/rathena`、`build/ui_partials.tsv`（只選 twRO 有的裝備）。
- `cases.json`：上一支的產物，由 `tools/testing/skill_sweep.py --cases` 使用。公開版不附這個檔案，要自己執行腳本產生。
- `ledger-setup-notes.tsv`：哪些技能因為前置條件改了而需要重測，由 `tools/testing/skill_ledger.py --notes` 讀取。

## 怎麼修改

- 重新產生：`python tools/skill_cases/gen_skill_cases.py`，加 `--summary` 印出各職業的案例數。其他參數見 [257 §10](../../docs/2-dev/25-programs/257-data-generators-design.md)。
- 改了某個技能的條件，在 `ledger-setup-notes.tsv` 加一列（`skill_id`、`state`、`area`、`done_at`、`note`），讓總帳把它列為要重測。
- 案例的欄位寫在 `gen_skill_cases.py` 開頭的說明。
