# ro_client/src/locale

中文文字對照。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `twro_text.hpp`、`twro_text.cpp` | 伺服器送來的英文（怪物名、NPC 名、NPC 對話）查 `twro_text.tsv` 換成 twRO 中文。表格裡的換行寫成 `\n` 兩個字元 |
| `job_titles.hpp`、`job_titles.cpp` | 伺服器可能送來的每個職業編號對應的職業名 |

## 怎麼修改

- 翻譯內容不在這裡：NPC 對話、NPC 名、怪物名在 `tools/twro_text/tables/*.tsv`，由 `tools/twro_text/` 的腳本產生 `twro_text.tsv`。介面上的字寫在各視窗的程式裡。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 相關 CTest：`ro_twro_text_test`。`ro_twro_text_replay` 是手動程式，把錄下的 NPC 對話跑過對照表，列出還是英文的句子。

```powershell
ctest --test-dir build -C Release -R "^ro_twro_text_test$"
```

## 相關文件

- [341 怪物、NPC 名稱與 NPC 對話改成 twRO 中文](../../../docs/3-features/34-text/341-twro-text.md)
- [342 twRO 中文：對話視窗以外的文字](../../../docs/3-features/34-text/342-twro-text-all.md)
- [211 Client 開發指南 §4.4](../../../docs/2-dev/21-client/211-client-development.md)
