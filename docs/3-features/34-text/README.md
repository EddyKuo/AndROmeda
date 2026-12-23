# docs/3-features/34-text

`ro_client` 中文化的說明，編號 341～343：伺服器送來的英文名稱、對話和系統訊息怎麼換成 twRO 中文，以及對話裡的樣式標籤。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 341 | [怪物、NPC 名稱與 NPC 對話](341-twro-text.md) | 資料來源、覆蓋率、翻譯檔格式、client 的比對方式 |
| 342 | [對話視窗以外的文字](342-twro-text-all.md) | 廣播、系統訊息、頭上的話 |
| 343 | [對話裡的標籤](343-npc-markup.md) | `<b>`、`<i>`、`<font>` 與連結 |

- `341-twro-quest-names.tsv`：341 用的譯名修正表，每列是英文、原譯名、twRO 官方寫法和任務編號。

![中文的 NPC 對話](../../images/npc_dialog.jpg)

## 從哪裡開始看

先看 341 的資料來源和翻譯檔格式，要翻新的腳本時照 342 的流程做。

## 怎麼修改

翻譯檔在 `tools/twro_text/tables/`，產生和檢查的腳本在 [tools/twro_text](../../../tools/twro_text/README.md)。改了比對規則或流程，更新 341 或 342。新文件用 34 開頭的下一個編號，並加進 [3 功能說明](../README.md) 的表格和這份清單，改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [527 在地化](../../5-research/52-client/527-localization.md)
- [257 §4](../../2-dev/25-programs/257-data-generators-design.md)
