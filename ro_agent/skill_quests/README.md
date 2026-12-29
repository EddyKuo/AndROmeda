# 任務技能

每個檔是一個要做任務才學得到的技能。`tools/datagen/build_agent_skill_quests.py` 會讀這裡，產生 `presets/skill_quests.json`，形狀和轉職任務相同，所以由同一套程式去做（`behavior/job_quest/`）。要不要去學由 `behavior/job_quest/lessons.py` 決定。

| 檔案 | 技能 |
| --- | --- |
| `arrow_crafting.yaml` | 製作箭矢（147），找夢羅克舊城的爵納利學。設定見 [265 §5.27](../../docs/2-dev/26-agent/265-agent-control-files.md#527-itemscraft_arrows用材料做箭) |
| `crazy_uproar.yaml` | 大聲吶喊（155），商人系，找艾爾貝塔的內寇學。開關是 `job_quests.learn_skills` |

## 欄位

| 欄位 | 內容 |
| --- | --- |
| `skill`、`name` | 技能編號和名稱 |
| `jobs` | 哪些職業教得會，之後的職業也算 |
| `first_job_level` | 還是一轉時，Job 要幾級 |
| `base_level` | Base 幾級才去。腳本沒有這個限制，是我們怕太早去打不動材料 |
| `until_base_level` | Base 到幾級還沒學，又打算轉生，就不學了：轉生後會白送。不寫是不管 |
| `zeny` | 身上有多少錢才開始，材料要用買的才寫。要買的已經在背包裡就不看 |
| `script` | rAthena 腳本 |
| `steps` | 寫法和 [job_quests](../job_quests/README.md) 一樣。任務視窗看不到進度的，就用背包有什麼（`has`）來分 |

產生器會檢查 NPC 座標、對話選項、材料有沒有人掉、那張圖有沒有這種怪、商店有沒有賣，也會核對腳本教的技能、Job 等級，以及要收的材料和數量。有一項不對就不寫檔。

```bash
python tools/datagen/build_agent_skill_quests.py --rathena <rathena> --tables <dist>/data/tables           # 重建
python tools/datagen/build_agent_skill_quests.py --rathena <rathena> --tables <dist>/data/tables --check   # 只檢查
```
