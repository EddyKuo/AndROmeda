# ro_agent/presets

隨程式附上的範本和資料，打包時整個放進 `ro-agent` 資料夾。JSON 都是程式產生的，不要手改；改來源再重新產生。

| 檔案 | 用途 |
| --- | --- |
| `player.yaml` | 自己寫的方案從這裡開始：`control/` 的預設值再蓋上這一份 |
| `builds.json`、`routes.json`、`maps.json`、`one_map.json`、`grounds.json` | 配點、路線、單張地圖、單地圖練功和打寶的排序、地圖收入。來源是 [`builds/`](../builds/README.md)、[`routes/`](../routes/README.md)、[`maps/`](../maps/README.md) |
| `gear.json`、`gear_goals.json`、`towns.json` | 裝備強度、[裝備清單](../gear_goals/README.md)、城鎮裡的 NPC |
| `job_quests.json`、`skill_quests.json`、`eden_quests.json`、`exp_quests.json`、`story_quests.json` | 任務，來源是 `ro_agent/` 底下同名的資料夾 |
| `options_before.json` | 舊版有哪些選項，更新後用來告訴玩家新增了什麼 |
| `auto_use_list.txt`、`card_list.txt`、`keep_list.txt` | 給玩家看的清單：自動使用的規則、會插的卡片、存倉和賣掉的分組 |
| `怎麼寫設定.md` | [12f](../../docs/1-guide/12-agent-leveling/12f-how-to-write-yaml.md) 的複本，由 `python -m ro_agent.config.manual` 產生 |

| 資料夾 | 內容 |
| --- | --- |
| [`profiles/`](profiles/README.md) | 現成的方案 |
| [`careers/`](careers/README.md) | 二十種四轉職業的腳本，程式產生 |
| [`jobs/`](jobs/README.md) | 每種打法的技能規則 |
| [`encounters/`](encounters/README.md) | 每隻王的打法 |
| [`control/`](control/README.md) | 每個設定的預設值 |

檢查有沒有過期：`python tools/datagen/check_agent_data.py`。產生器列在 [tools/datagen](../../tools/datagen/README.md)。
