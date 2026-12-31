# ro_agent/src/ro_agent/config

玩家的設定：讀檔、找名字、合併、檢查，以及由程式產生的說明檔。每個欄位的意思見 [265](../../../../docs/2-dev/26-agent/265-agent-control-files.md)。

| 檔案 | 用途 |
| --- | --- |
| `models.py`、`values.py`、`titles.py` | 每個欄位的型別和預設值；值的型別；每個欄位的中文名稱 |
| `loader.py`、`yaml_reader.py`、`tree.py`、`merge.py`、`walk.py`、`profile.py` | 讀進一個方案：讀 YAML 並記得每個值在哪一行、合併、找名字，最後的成品 |
| `book.py`、`book_edit.py`、`plan_name.py`、`private_file.py`、`credentials.py` | `設定.yaml` 一個檔案的讀法；選單改單行；方案名稱；只有自己讀得到的檔案；帳號密碼 |
| `check.py`、`rules.py`、`validate.py`、`problem.py`、`compare.py` | 單一欄位和跨欄位的檢查；`--validate`；錯在哪裡；遊戲和表格的名稱不一致 |
| `resolver.py`、`catalog.py`、`catalog_build.py`、`demo_catalog.json` | 名稱換成編號；測試用的名稱表和產生它的程式 |
| `shortcuts.py`、`step_layers.py`、`route_layer.py`、`job_path.py`、`denied.py` | 簡短寫法展開成完整設定：城鎮和整類物品、`route` 和 `party`、`job_change`、`deny` |
| `auto_use.py`、`in_force.py`、`rule_words.py`、`own_styles.py`、`style_words.py` | `auto_use` 和 `styles`：讀進來、照原本的寫法列回去、寫成一句話 |
| `builds.py`、`careers.py`、`routes.py`、`maps.py`、`one_map.py`、`ladder.py`、`towns.py` | 讀 `presets/` 裡的配點、職業腳本、路線、地圖和城鎮 |
| `gear_goals.py`、`job_quests.py`、`exp_quests.py` | 讀裝備清單和任務 |
| `needs.py` | 方案要哪些權限 |
| `manual.py`、`reference.py`、`new_options.py`、`listing.py`、`schema.py`、`gone.py`、`spoken.py` | 產生「怎麼寫設定」和「全部選項」、更新後新增的選項、設定頁的清單、`schemas/`；拿掉的選項；程式自己提到的物品 |
| `__init__.py` | 空的 |

## 怎麼修改

加一個設定時，欄位和預設值寫在 `models.py`、中文名稱寫在 `titles.py`、說明寫在 265，再重新產生 `schemas/` 和說明檔：

```bash
uv run python -m ro_agent.config.schema
uv run python -m ro_agent.config.manual
```
