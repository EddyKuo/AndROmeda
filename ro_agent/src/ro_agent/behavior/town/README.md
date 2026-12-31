# ro_agent/src/ro_agent/behavior/town

回城一趟：為什麼回去、在城裡做哪些事、怎麼回練功圖。`trip.py` 是入口，`errands.py` 排城裡的順序。

| 檔案 | 用途 |
| --- | --- |
| `trip.py`、`why_go.py`、`departure.py`、`state.py`、`rest.py` | 回城的三段；回城的理由；決定出發；記得的事；休息時間 |
| `errands.py`、`places.py`、`talk.py`、`windows.py`、`counter.py` | 城裡要辦的事；東西在哪裡；一次一段對話；開著的視窗；商店櫃台 |
| `travel.py`、`across.py`、`fly_on.py`、`warper.py`、`warper_table.py`、`way_out.py`、`wing_shops.py`、`areas.py` | 移動；普隆德拉南北之間；長路用翅膀；免費傳送師和它的選單表；沒有翅膀時怎麼離開；在哪裡買蝴蝶翅膀；現在用哪張練功圖 |
| `goods.py`、`storing.py`、`stock.py`、`goals.py`、`looks.py`、`identify.py`、`magnify.py` | 身上有什麼、哪些要賣；存倉和取出；要存夠的東西；目標達成沒有；鑑定的結果、清單和放大鏡 |
| `money.py`、`bank.py`、`ledger.py`、`balance.py`、`pace.py` | 能花多少；銀行；等背包證實的交易；打一趟賺不賺錢；每分鐘用掉多少 |
| `buying.py`、`potions.py`、`drinker.py`、`food.py`、`catalysts.py`、`quivers.py`、`arrows.py`、`far_arrows.py` | 買什麼；藥水；誰會喝；撿到的食物；技能要用的石頭和符；箭筒；用掉落物做箭；只有一個地方賣的箭 |
| `bench.py`、`worktable.py`、`fletching.py`、`brews.py`、`brewing.py`、`blue_herbs.py`、`pharmacist.py` | 做東西的共用部分和清單；做箭；配藥；藍色藥草換藥水 |
| `forge.py`、`refine.py`、`ores.py`、`anvil.py`、`cards.py` | 精煉到多少、去找鐵匠、礦石、脫下和穿回、插卡 |
| `gear_goals.py`、`outfitting.py` | 裝備清單怎麼湊；在城裡買新裝備 |
| `jobs.py`、`next_job.py`、`academy.py`、`lessons.py` | 轉職；下一個職業；克里圖拉學院；依斯魯得店員送的翅膀 |
| `rental.py`、`steeds.py`、`barrow.py`、`pushcart.py` | 租坐騎和獵鷹；手推車的東西和租用 |
| `__init__.py` | 說明 |
