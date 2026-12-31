# 各章的劇情任務

一個檔案是一段，照檔名順序做。`tools/datagen/build_agent_story_quests.py` 讀這裡，檢查後產生 `presets/story_quests.json`。

做的程式和伊甸園的課程是同一套：`behavior/job_quest/chains.py` 決定做哪一段，`behavior/job_quest/run.py` 去做。玩家的設定見 [265 §5.35](../../docs/2-dev/26-agent/265-agent-control-files.md#535-story_quests做各章的劇情任務)。

可以重做、打怪拿經驗的任務不寫在這裡，寫在 [exp_quests](../exp_quests/README.md)。要先做完某一段才接得到的，在那邊的檔案最外層寫 `after: <這裡的 name>`。

## 檔名

`<章>_<兩位數>_<英文短名>.yaml`，例如 `ep14_3_01_rift.yaml`。同一章的開頭要一樣，數字是先後。各章之間，第一段等級低的先做。

一段大約 5 到 30 步，切在「任務視窗看得出來」的地方：做完會留下一個任務，下一段從那個任務開始。

## 欄位

最外層和 [eden_quests](../eden_quests/README.md) 一樣，步驟和 [job_quests](../job_quests/README.md) 一樣。另外有：

| 欄位 | 內容 |
| --- | --- |
| `chapter` | 哪一章，玩家看的中文，例如 `EP14.3 夢羅克`。同一章每個檔都要一樣 |
| `after` | 要先做完哪一段，寫它的 `name`；要好幾段就寫清單。可以是別章的 |
| `opens` | 做完打得開什麼：地圖、副本、每日任務。一句中文或一個清單，會列在玩家的 `劇情任務.txt` |

每天可以重做的跑腿和收集（沒有怪要數的），寫 `kind: daily` 和 `again: <冷卻任務>`。它們排在所有劇情後面，玩家用 `errands` 決定做不做。任務視窗裡沒有它的任務了，就算做完。如果那時候還要回去找發任務的人，前一步寫 `next: {order: 5}`，再寫一步 `when: {no_quest: true, order: 5}` 去找他，最後 `next: {quest: <冷卻任務>, order: 99}`（`ep16_2_57_babysit.yaml`）。

一個人打得完的副本也是這樣寫，檔名是 `instance_<兩位數>_<英文短名>.yaml`，範例是 `instance_01_poring_village.yaml`。冷卻任務大多在進場的那一刻就開始倒數，任務視窗裡又沒有別的東西，所以程式看的是「人還在不在副本裡」：第一步寫 `when: {map: 1@…}`，人一出來就算做完。冷卻到期以後，多半要先找 NPC 一次，把舊紀錄銷掉，那一步寫 `when: {quest: <冷卻任務>, timer: over}`。

常用的欄位在這裡的寫法：

| 欄位 | 內容 |
| --- | --- |
| `name` | 這一段的名稱，不能和別段一樣，最後一個字不能是數字，不能有 `：`、`＋`、`＠` |
| `levels` | `[最低, 最高]`。最低照腳本查的等級；沒有上限就寫 `275`。超過最高就不開始，除非後面還有等級合適的篇章在等它 |
| `quest_ids` | 這一段用到的所有任務編號，包括前一段留下來的那一個 |
| `exp` | `[Base, Job]`，整段加起來。只給人看，沒有就寫 `[0, 0]` |
| `zeny` | 開始前身上要有多少錢 |
| `needs` | 身上要先有哪些東西才開始 |
| `gives` | 這一段的人中途就給、但屬於後面那段每日任務的任務編號，見「怎麼知道做完了」 |
| `never_sell` | 任務期間不能賣掉、也不存進倉庫的東西。步驟的 `has` 裡有、又沒有地方可以打或買的（對話給的），產生器會自己加進去。任務送的裝備要永遠留著的，另外寫進 `src/ro_agent/rules/story_gear.py` |

## 怎麼知道做完了

客戶端看不到 NPC 變數，做完的任務（`completequest`）也會從任務視窗消失。所以每一段都要寫得出「從哪裡看出來做完了」，下面幾種任選，一種就夠：

- `done: {quest: 7583}`：做完時任務視窗裡會有這個任務。可以寫清單。這一段的步驟不能拿它當條件。
- 後面還有別段：後面那幾段才會出現的任務編號，產生器會自己拿來當證據，不用寫。所以這一段的人在中途就順便給了後面那段的任務時，一定要講明白，不然拿到那一刻就算做完，其餘的都不做了。後面那段是劇情，就把那個編號也寫進這一段的 `quest_ids`；後面那段是每日任務，就寫 `gives: [5425, 5431]`（`ep16_1_51_prison_round.yaml`）。
- 最後一次對話寫 `next: {order: 99}`：說完就算做完，記進角色的紀錄檔。
- `finished: [{zh: …, en: …}]`：NPC 會說的話，做完以後才聽得到的。角色以前手動做過、或紀錄檔不見時，只有這個有用，有的話盡量寫。中途不能聽得到同一句，不然那一段會提早結束；腳本裡同一句寫了兩次、其中一次在步驟的 `source` 範圍內時，產生器會擋下來。

任務視窗看不出走到哪裡的步驟，用 `order` 分先後（見 job_quests 的說明）。這裡的 `order` 會記進角色的紀錄檔，重開程式後接得下去；卡住放棄時會清掉，下次從 `order: 0` 問起。所以有用 `order` 的，還是要有一步 `order: 0`。

一段裡沒有任何一步能在「沒有任務」時做的（遊戲自己把任務放進視窗的），會等到那個任務出現才開始。

## 檢查

```bash
# 只看一個檔，不寫入任何東西。別的檔案寫錯不影響
python tools/datagen/build_agent_story_quests.py --rathena upstream/rathena --tables build --only ep14_3_01_rift
# 全部重建
python tools/datagen/check_agent_data.py --fix
```

除了 job_quests 會查的（NPC 座標、任務編號、選項的中英文、物品、怪物），還會查 `after` 有沒有這一段、同一章的 `chapter` 一不一樣、名稱有沒有重複。

## 有哪些章

| 檔案 | 章 | 段數 |
| --- | --- | --- |
| `brasilis_*.yaml` | 巴西 | 4 |
| `dewata_*.yaml` | 德瓦他 | 2 |
| `dun200_*.yaml` | 200 級地城的雜事 | 4 |
| `eclage_*.yaml` | 埃克拉珠 | 14 |
| `einbroch_*.yaml` | 艾音布羅克 | 3 |
| `ep13_1_*.yaml` | EP13.1 進入異界 | 5 |
| `ep13_2_*.yaml` | EP13.2 與異種族的相遇 | 4 |
| `ep13_3_*.yaml` | EP13.3 艾爾迪卡斯特 | 3 |
| `ep14_3_*.yaml` | EP14.3 夢羅克 | 5 |
| `ep15_1_*.yaml` | EP15.1 夢幻祕境 | 7 |
| `ep15_2_*.yaml` | EP15.2 被遺忘的實驗室 | 7 |
| `ep16_1_*.yaml` | EP16.1 七王 | 18 |
| `ep16_2_*.yaml` | EP16.2 星火同盟 | 14 |
| `ep17_1_*.yaml` | EP17.1 虛幻浮現 | 11 |
| `ep17_2_*.yaml` | EP17.2 賢者遺跡 | 12 |
| `ep18_*.yaml` | EP18 祈禱的方向 | 29 |
| `garden_*.yaml` | 時間庭園 | 2 |
| `hugel_*.yaml` | 毀葛 | 1 |
| `illusion_ant_*.yaml` | 幻影螞蟻地獄 | 1 |
| `illusion_ice_*.yaml` | 極凍幻影 | 1 |
| `illusion_moon_*.yaml` | 月夜貓的惡夢 | 1 |
| `illusion_sea_*.yaml` | 深淵海底洞穴 | 2 |
| `illusion_teddy_*.yaml` | 羅斯里安帝國 | 1 |
| `illusion_turtle_*.yaml` | 死寂良龜村 | 2 |
| `illusion_vampire_*.yaml` | 第250頁 | 1 |
| `instance_*.yaml` | 單人副本 | 2 |
| `lighthalzen_*.yaml` | 里希塔樂 | 5 |
| `malangdo_*.yaml` | 綿綿島 | 2 |
| `malaya_*.yaml` | 馬來港 | 12 |
| `mora_*.yaml` | 穆拉 | 8 |
| `morocc_*.yaml` | 夢羅克 | 1 |
| `moscovia_*.yaml` | 莫斯科 | 1 |
| `rachel_*.yaml` | 拉赫 | 1 |
| `rockridge_*.yaml` | 洛克理奇岩嶺 | 8 |
| `thanatos_*.yaml` | 達納托斯塔 | 1 |
