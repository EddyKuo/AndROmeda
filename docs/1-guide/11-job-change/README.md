# docs/1-guide/11-job-change

轉職流程的圖文指南。111～119 是每個職業從初學者到四轉的步驟，附實機截圖；11a 是任務材料從哪裡來。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 111 | [轉職總覽、新手與轉生](111-job-change-basics.md) | 20 條路線的總表、每一段的條件、轉生怎麼做 |
| 112 | [劍士系](112-swordman.md) | 盧恩龍爵、帝國聖衛軍 |
| 113 | [魔法師系](113-mage.md) | 禁咒魔導士、元素支配者 |
| 114 | [弓箭手系](114-archer.md) | 風鷹狩獵者、天籟頌者、樂之舞靈 |
| 115 | [服事系](115-acolyte.md) | 樞機主教、聖裁者 |
| 116 | [商人系](116-merchant.md) | 機甲神匠、生命締造者 |
| 117 | [盜賊系](117-thief.md) | 十字影武、深淵追跡者 |
| 118 | [跆拳系](118-taekwon.md) | 天帝、契靈士 |
| 119 | [其他擴充職業](119-expanded.md) | 流浪忍者、疾風忍者、夜行使、終極初學者、魂靈師 |
| 11a | [轉職材料從哪裡來](11a-materials.md) | 每個任務要的材料和要打倒的怪：商店價錢、哪張地圖、機率、大約幾分鐘；要先存多少錢、伊甸園市集、聖水 |

## 從哪裡開始看

先看 111 的總表，找到要走的路線，再看對應職業系的文件。

## 怎麼修改

112～119 整份，以及 111 裡 `<!-- job-guide:begin ... -->` 和 `<!-- job-guide:end ... -->` 之間的段落，都由 `tools/docs/build_job_guide.py` 產生，截圖寫到 [../../images/jobs/](../../images/jobs/README.md)。不要直接改這些部分：條件和補充說明改 `tools/docs/job_guide_notes.py`，再用 `tools/mcp/scenarios/job_paths_case.py` 的紀錄重新產生：

```sh
python tools/docs/build_job_guide.py --work <job_paths_case.py 的輸出資料夾>
python tools/docs/build_index.py
```

111 標記以外的文字是手寫的，可以直接改。11a 的 §6 由 `tools/datagen/compare_agent_materials.py --table` 產生，改過 `ro_agent/job_quests/` 的材料就重新產生一次；§1～§5 是手寫的。

11 已經有 10 份，新文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [1 使用說明](../README.md)。

## 相關文件

- [238 每個職業從初心者到四轉](../../2-dev/23-story/238-job-paths.md)：路線資料與自動測試
- [257 §6](../../2-dev/25-programs/257-data-generators-design.md)：`tools/docs` 的腳本
