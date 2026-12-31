# ro_agent/schemas

設定檔的 JSON Schema，讓編輯器能提示和檢查。由 `python -m ro_agent.config.schema` 從 `config/models.py` 產生，不要手改。

| 檔案 | 用途 |
| --- | --- |
| `settings.schema.json`、`plan.schema.json` | `設定.yaml` 整份、單獨一個方案檔 |
| `job.schema.json`、`encounter.schema.json` | `presets/jobs`、`presets/encounters` |
| `config.schema.json`、`items.schema.json`、`monsters.schema.json`、`timeouts.schema.json` | `presets/control` 的四個檔 |
