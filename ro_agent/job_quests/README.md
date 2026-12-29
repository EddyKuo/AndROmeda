# 轉職任務資料

二轉，以及槍手、忍者、超級初學者這三個從初學者直接轉的職業。
每個職業一個檔，`tools/datagen/build_agent_jobs.py` 會讀這裡，產生 `presets/job_quests.json`。

任務進度只看客戶端看得到的東西：任務紀錄（quest id）、背包物品、職業、所在地圖。NPC 變數看不到。

```yaml
job: Hunter            # rathena 常數 Job_ 後面的名字
name: 獵人
from: Archer
quest_ids: [4000, 4001]      # 腳本用到的全部任務編號，依進度排
script: npc/jobs/2-1/hunter.txt   # 正式伺服器設定會載入的那一份。ro_server 自己的 NPC 寫 ro_server/data/import/npc/…。對話和座標分在兩份時寫成清單 [a.txt, b.txt]
pre:                   # 開始前要做到的
  skill_points: 0
  sex: any             # any / male / female。寫 male 或 female 時，性別不合的角色不會去轉職
  other: []            # 例如要先完成別的任務。寫中文說明和 quest id
  bring: []            # 一開始就要有的物品 {item: id, count: n}
  awaits: []           # 只有玩家給得了的物品，格式同上，見下表
  empty_handed: false  # 有沒有要求負重 0、卸裝、不能帶手推車等，寫原文條件
  zeny: 0              # 開始前身上要有多少，寫實際會花到的上限。設定裡保留的錢另外加
  fare_home: 0         # 任務會把存檔點改到遠方時，從那裡請卡普拉送回普隆德拉要多少。這筆錢一直留到轉完，不拿去買東西
  base_level: 0        # Base 幾級才開始。腳本有查，或材料的怪要這個等級才打得過，就寫
steps:
- when: {quest: 4000}  # 哪個狀態做這一步。可用 quest、no_quest: true、has: {物品: 數量}、map、quest_any: [..]、heard
                       # 看不出差別的狀態寫在 unseen，說明怎麼從 NPC 的話判斷
  do: talk             # talk / gather / trial / warp / use / wait / cast
  npc: {name: 對話框顯示的名字, map: hu_in01, x: 386, y: 373, touch: false}
  nearest_town: hugel  # 免費傳送師能直達的地圖（REGIONS，見 behavior/town/warper_table.py）
  answers:             # 依「選單裡有這個選項就選它」比對，不看順序。中文是玩家畫面上的字，要和 tables 完全一樣
  - {zh: 是的，我就是為此而來。, en: "Yes. That's what I'm here for."}
  inputs: []           # 要打字或打數字：{kind: number|text, value: .., how: 怎麼得到}
  gives: []            # 做完會拿到的物品
  next: {quest: 4001}  # 做完看得到的變化
  source: hunter.txt:89-300
- when: {quest: 4002}
  do: gather
  items: [{item: 928, count: 5, from: [{monster: 1018, map: moc_fild02, amount: 100, chance_pct: 55}], shop: ~}]
- when: {quest: 4011}
  do: trial
  trial: 用文字寫清楚：地圖、區域座標、時限、怎樣過關、怎樣失敗、失敗後變回哪個狀態、
         看不見的陷阱格、要打和不能打的怪（顯示名稱、怪物 id）、要不要進聊天室排隊、要點哪些 NPC
  needs: [chat_room]   # 需要 agent 或 client 現在沒有的能力
reward: [{item: 1718, count: 1, if: Job 50}]
hard: 最難自動化的地方，和建議做法
```

產生器另外看這幾個欄位，沒有用到就不寫：

| 欄位 | 寫在哪裡 | 意思 |
| --- | --- | --- |
| `also` | 步驟 | 同一步也可以找的其他 NPC，格式和 `npc` 一樣。人已經在那張地圖就找那一位 |
| `more_scripts` | 最上層 | 任務還用到的其他腳本。NPC 的位置和選項也會在這些檔案裡核對。`elsewhere` 只是跳過檢查，能用這個就不要用它 |
| `stops` | `talk` 步驟 | 要一個接一個找好幾個人，任務紀錄和背包又看不出說到誰了。每一項寫自己的 `npc`、`nearest_town`、`answers`、`inputs`，步驟本身就不寫 `npc`。說完最後一個還沒有變化就從第一個重來，中途停掉也是，所以每個人都要能重複說。`retry` 算的是走幾輪。範例見 `alchemist.yaml` 的 2036 和 2038 |
| `elsewhere: true` | `npc` | NPC 寫在別的腳本，不在 `script` 裡找他的座標 |
| `fight_back: true` | 步驟 | 到了 NPC 那張地圖以後，有怪追著打就先打掉再走。地圖上都是主動怪時用：一路跑只會越引越多。王不打，照平常的設定用蒼蠅翅膀躲（`mechanic.yaml`） |
| `in_turn: true` | 步驟 | 每次說完沒有變化，就換 `also` 裡的下一位。看不出該找誰時用。`warp` 步驟也能用：踩了沒反應就換下一個點，例如限時的門和開門的踏板（`mechanic.yaml` 的 10098） |
| `more_scripts` | 最上層 | 任務還會用到的其他腳本。NPC、對話和題目也會到這裡找 |
| `order` | `when`、`next` | 任務編號相同、任務紀錄看不出差別的步驟，用它分先後。說完話，agent 就把 `next` 的 `order` 記下來；重新啟動後是 0（不知道），所以一定要有一步 `order: 0` 去問清楚 |
| `told` | `talk` 步驟 | 從 NPC 的話看出下一步是第幾個：`{zh: 你見過波傑了, en: "You've met Poze!", order: 5}`。寫了以後，沒聽到其中一句就不算說過。範例是 `bard.yaml` 的雪人 |
| `takes: false` | `talk` 步驟 | `has` 只是條件，NPC 不會收走 |
| `zeny` | `gather` 步驟 | 東西齊了但錢不到這個數，就先用玩家原來的設定練功賺錢 |
| `retry` | 步驟 | 說完沒有變化時，最多再說幾次 |
| `wait_s` | 步驟 | 說完沒有變化時，隔幾秒再說。考場有人、要等他出來時用 |
| `wear` | 步驟 | 開口前要穿戴的物品編號，例如 `[2608]`。背包裡沒有或戴不上，會停下來告訴玩家 |
| `bare: true` | `talk` 步驟 | 負重要是 0 才肯說話的 NPC。agent 先把裝備全脫下來、東西全部存倉，只留幾瓶藥水走路用，到了 NPC 面前再喝完。脫下來的裝備會記住，任務結束後第一次整補就領出來穿回去。物品存不進倉庫時會停下來說是哪一件。只限制總負重的 NPC 改寫成 `{hands: true, weight: 390, kafra: {map: job3_rune01, x: 92, y: 62}}`：`weight` 是遊戲裡顯示的負重，壓到這個數字以下就好；`hands` 是手上的武器和盾牌留著；`kafra` 是就近存倉的卡普拉，不寫就用城裡的；`keep: [11624]` 是和藥水一樣留到最後才存的物品；`bottles: 0` 是路上沒有怪，連走路用的藥水都不帶（沒寫是最多 10 瓶），省得到了 NPC 面前還要一瓶一瓶喝完 |
| `light: true` | 步驟 | 只能帶任務給的東西。這一步不整補、不買東西、不撿別的掉落物，也不換裝備 |
| `arms` | `gather`、`trial` 步驟 | 任務給的箭矢編號，例如 `[1750]`。搭配 `light` 用，打怪只裝這幾種 |
| `wear` | `gather` 步驟 | 打怪時要一直戴著的物品。任務期間 agent 不會拿別的裝備換掉它 |
| `wearing` | `items` 的 `from` 裡的一種怪 | 戴著這件物品打才會掉材料，產生器會到物品腳本裡核對。範例是 `warlock.yaml` |
| `take_off` | `talk` 步驟 | 開口前要脫下來放在背包裡的物品編號 |
| `strips: true` | `talk` 步驟 | NPC 會把身上的裝備全部脫掉。先記住穿了什麼，之後穿回去 |
| `shields`、`mana`、`buffs` | `course` 試煉的房間 | `shields: {item: 12390, below: 75, against: [2040, 2041]}` 是任務發的擋傷害的東西，這幾種怪在打、HP 低於 `below`％ 時每 4 秒用一個；`mana: {item: 11624, below: 60}` 是 SP 低於 60 就喝；`buffs: true` 是怪出來前先放設定裡的輔助技能（`rune_knight.yaml` 最後一關） |
| `gems` | `course` 試煉的房間 | 任務發的、用了會放魔法的東西：`{item: 12385, against: [2047], spread: 3, hits: 2, every_s: 6, keep: [3, 1], ground: true}`。`spread` 格內有 `hits` 隻以上才用；`every_s` 是那個魔法的冷卻；`keep` 是第一批、第二批各要留幾個；`ground` 是放在地上的魔法，`at` 是固定的落點；範圍碰得到自己冰牆的地方一律不放（`warlock.yaml` 的彩虹紅寶石） |
| `stock_up: true` | `talk` 步驟 | 說完話就要打一場很耗藥水的仗。先回城買到最大 HP 的 40 倍，錢不受平常的花費比例限制，但還是受負重限制；身上有這個量的八成就不回去；已經站在 NPC 那張地圖上就不回去（`guillotine_cross.yaml`）。任務裡有步驟寫 `fight_back` 時，還會多帶蒼蠅翅膀飛過滿是怪的路，最多 60 個、花身上四分之一的錢（`rune_knight.yaml`） |
| `passed: true` | `talk`、`wait` 步驟 | 試煉已經過了，只剩說話，藥水少也不回城補（`warlock.yaml`） |
| `hurry: true` | `gather` 步驟 | 任務限時，要在幾分鐘內打完。就算要打 20 隻以上，也用蒼蠅翅膀找，不撿東西，別的怪不理（`wanderer.yaml`） |
| `gear_up: 65000` | `talk`、`trial` 步驟 | 要好裝備才打得過的一關。商店裡有明顯比較好的武器或身體防具時先買，單件最貴到這個數字。錢不夠就用玩家原來的設定練功，存到裝備加上最大 HP 27 倍的藥水錢再回來；這段時間任務不帶路。最多去買 4 趟（`rune_knight.yaml`、`wanderer.yaml`） |
| `well_pct: 70` | `talk` 步驟 | NPC 站在怪堆裡，對話中又不能喝藥水。走到旁邊時先把血補到這個百分比再開口。和 `fight_back` 一起用 |
| `away_s` | `talk` 步驟 | NPC 會暫時躲起來（例如考場有人），最多等幾秒 |
| `comes_out` | `npc` | 要踩到 `[x, y]` 才會出現的 NPC |
| `skill`、`at`、`water` | `cast` 步驟 | 走到 `at` 那一格用自己的技能。`water: true` 會核對那一格是水。範例是 `arch_bishop.yaml` 做聖水 |
| `like: kagerou` | 最上層 | 沒寫的欄位都和那個檔一樣，只寫不同的地方。同一個任務換性別時用（`oboro.yaml`） |
| `part: holy_water` | `steps` 的一列 | 把 `parts/holy_water.yaml` 的步驟插在這裡，`when` 會加進每一步。好幾個任務要做同一件事時用，現在有十字軍和賢者要的聖水 |
| `status`、`not_status` | `when` | 身上有、或沒有這個狀態（EFST 編號）。變裝、限時加工這類看狀態分辨的步驟用（`rebellion.yaml`） |
| `refined` | `when` | 背包裡有精煉到這個數字以上的物品：`refined: {13074: 7}`（`kagerou.yaml`） |
| `reach` | `talk` 步驟 | 站在幾格外就能說話。傳進去的房間走不動、NPC 又在 5 格外時寫（`soul_linker.yaml`） |
| `pages` | `talk` 步驟 | 對話最多幾頁。平常超過 150 頁就當成卡住 |
| `signs` | `talk` 步驟 | 棋盤式的房間：每一格有自己的牌子，寫 `[[x, y], …]`，agent 走去所在那一格的牌子（`kagerou.yaml` 的骰子棋） |
| `times`、`by_turns` | `answers` | 同一個選單要依次數選不同答案。`{by_turns: [{zh, en}, {zh, en}], times: 3}` 是兩個輪流選，各三次 |
| `turns` | `when` 有 `status` 的步驟 | 只給假世界用：`{status: 621, for_s: 180}`，說完話會有這個狀態 |
| `next.one_by_one: true` | 步驟 | 只給假世界用：任務編號一次只換一個 |
| `free: true` | `inputs` 的一項 | 打什麼都可以，不用在腳本裡找這個答案 |
| `own_name: true` | `inputs` 的一項 | 打角色自己的名字 |
| `shown: true` | `inputs` 的一項 | 打 NPC 剛說的那個數字，也就是 `ask`（和 `ask_en`）後面第一個數字 |
| `on_foot: true` | `talk` 步驟 | NPC 不和騎著坐騎（大嘴鳥、飛龍）的人說話，開口前先下坐騎 |
| `timer` | `when` | 看任務自己的倒數時間（`quest_db.yml` 的 `TimeLimit`）：`{quest: 7104, timer: running}` 是還在倒數，`over` 是時間到了 |
| `sold_out: 7642` | `when` | 這樣東西去商店買了兩次都沒有。用來換第二條路 |
| `do: race` | 步驟 | 毀葛的單場魔物賽跑：看狀態、押一隻、等結果、領獎牌、出場（`behavior/job_quest/race.py`）。`answers` 的順序固定 |
| `do: wait` | 步驟 | 等 `when` 的倒數結束，`timer` 要寫 `running`。五分鐘以上就先回去練功，不到五分鐘就在原地等。腳本過幾秒會自己把人送走的地方，不寫 `timer`，改在 `next` 寫送到哪張地圖（`warlock.yaml` 的石頭碎了以後） |
| `hunted: true` | `when` | 任務視窗上要打倒的怪都打完了。和 `quest` 一起寫，而且要排在打怪那一步前面，例如 `{quest: 7164, hunted: true}` |
| `kill` | `gather` 的 `items` | 要打倒幾隻怪，由任務計數：`{kill: 2076, quest: 7164, count: 1, from: [{map: tur_dun03}]}`。不能和收集物品寫在同一步。整張圖只有一隻也可以，agent 會一直瞬移找牠，路上別的怪不主動打。地圖要是免費傳送師去得了的。3 隻以內、HP 合計 10 萬以上的算「大怪」：agent 會先買好藍色糖漿、白色糖漿和蒼蠅翅膀，錢不夠就先去練功賺錢。HP 由 builder 從 `mob_db.yml` 抄進 `hp`，不用自己寫 |
| `unburdened: true` | 步驟 | 這一步之前下坐騎、放開獵鷹、卸下手推車。手推車裡的東西留在裡面 |
| `penniless: true` | 步驟 | 這一步之前把身上的 Zeny 全部存進銀行，任務結束後領回同樣的數字。有這種步驟的任務一開始做，agent 就不再整補，直到做完 |
| `cost` | `talk` 步驟 | 對話裡要付的 Zeny。花費上限剩下的額度不夠時先停下來問；存夠之後，補給不會動到這筆錢 |
| `stand` | `talk` 步驟 | NPC 在牆裡、走不到 4 格內時，站在哪一格說話，例如 `[41, 43]`。最遠 15 格。沒寫的話，離地板超過 2 格的 NPC（站在櫃檯後面）由產生器自己找最近的一格 |
| `awaits` | `pre` | 商店沒賣、怪也不掉的物品。背包和倉庫都沒有就不報名，照常練功。另外要有一個 `gather` 步驟用 `by_hand` 寫怎麼取得 |
| `slow` | `pre` | 有一步要花好幾個小時時，開始前給玩家看的提醒。寫要多久、要什麼、怎樣比較快（`warlock.yaml`） |
| `not_reborn` | `pre` | 三轉任務沒轉生很難過時，給跳過轉生的人看的提醒。只提醒，照樣會去做（`warlock.yaml`） |
| `ready: true` | 最上層 | agent 能從頭到尾自己做完。沒寫的檔案只拿來提醒玩家，不會自動跑 |
| `player` | 最上層 | agent 還不會跑這個任務時，開始前提醒玩家要準備的東西。有 `ready` 就不用寫 |
| `by_hand` | 步驟 | 這一步 agent 不會做，停下來告訴玩家的話 |
| `needs_room` | 步驟 | `{slots: 2, weight: 130}`：這一步之後會拿到東西，背包要先空幾格、負重要空多少（玩家看到的數字）。放不下就先停下來 |
| `touch: true` | `talk` 的 `npc` | 踩到就會自己開口的 NPC。人在同一張圖時直接走上去，不點他 |
| `back` | 要踩上去的步驟 | 踩了沒反應時退到哪一格再踩。沒寫就往南退四格，那裡是牆時才要寫 |
| `when.region` | `when` | `{map, x: [小, 大], y: [小, 大]}`，用座標分出同一張圖裡不相通的房間 |
| `when.guess` | `when` | 任務紀錄看不出走哪一條路時，猜是從這個編號來的。見下面說明 |
| `zeny` | `gather` 步驟 | 交材料時還要付的錢。材料齊了但錢不夠，就先打怪 |
| `nth` | `answers` 的一個答案 | 同一個選單裡同樣的字出現好幾次，只有第幾個是對的（1 是第一個） |
| `skill` | `answers` 的一個答案 | 學會這個技能才選這個答案，沒學會就看下一個。寫在同一個選單的其他答案前面，例如 `wanderer.yaml` 的女神之吻 |
| `fly: true` | `items` 的 `from` 裡的一種怪 | 這種怪在圖上是少數，旁邊都是別的怪。只找牠：附近沒有就用蒼蠅翅膀飛走，別的怪被打才還手。同一張圖、同樣寫 `fly` 的其他材料會一起找。範例是 `warlock.yaml` |
| `few: true` | `items` 的 `from` 裡的一種怪 | 走得到的數量不到 10 隻也去。只用在別處沒得拿的藥草，而且免費傳送師放人的地方要能走到整張圖的九成以上 |
| `use` | `use` 步驟 | 要用到一個都不剩的物品：`do: use`、`use: [{item: 506}]`。`when.has` 也要寫這些物品，用完才會往下一步 |
| `inputs` | 步驟 | 要打的數字或文字：`{kind: number, value: 3019, ask: 前面問的話, ask_en: 腳本原文}`。`value` 寫數字就回答數字框，寫文字就回答文字框；只有一題時 `ask` 可以不寫。`ask_en` 裡有顏色碼（`^000000`）時，會連顏色碼一起比對伺服器原文，用來分辨一首歌唱到第幾句 |
| `reach` | `warp` 步驟 | 離傳點幾格就算踩到，沒寫是 1 |
| `trial_data` | `trial` 步驟 | 考場怎麼走，見下一節。沒有的話，這一步會停下來請玩家自己過 |
| `heard` | `when` | NPC 上一次對話說過這句話，例如 `heard: {zh: 血管, en: Tendon}`。任務紀錄分不出來時才用；agent 重新啟動就忘了，所以要另外寫一步沒有 `heard` 的，再去問一次 |
| `menu` | `shop` | 商人要先選選單才開店時，寫選單的第幾項（從 1 算），例如箭矢商人的「購買箭矢」是 1 |
| `market: true` | `shop` | 伊甸園市集（`paramk`）的攤位。價格和進場要說的話由產生器填。週三公休、每天限量，買不到就改去打。也有怪會掉的東西，要用不到一半的錢才買 |
| `hint` | `talk` 步驟 | 說了幾次都沒有進展、停下來時，多告訴玩家的一句話 |
| `leave` | 最上層 | 轉職的地方走不出去時，由誰送回城，寫產生器 `LEAVE` 裡的名字。家在他的選單裡就回家（存檔點也會換過去），不然用蝴蝶翅膀，沒有翅膀才選第一個城 |
| `never_sell` | 最上層 | 任務期間不能賣、不能存倉的物品，除了各步驟 `has` 和 `items` 以外的 |

步驟由上往下比對，第一個符合的就做。所以同一個任務編號裡，有 `has`、`lacks` 的步驟要排在前面，什麼條件都沒有的收集步驟排最後。

沒有商店視窗、要在對話裡打數量的店（例如克里斯多福賣的攜帶用熔礦爐），寫成 `talk` 步驟：`when` 加 `lacks`，選單寫在 `answers`，數量寫在 `inputs`，買到的東西寫在 `gives` 和 `next.has`。`shop` 只能寫真的會開商店視窗的 NPC。

`when.guess` 的用法：流氓的四條路最後都變成 2026，每位前輩那一步就各寫一個 `guess`（2022 到 2025）。agent 看過前一個編號，就只找那一位；程式重開過、沒看到前一個編號時，照步驟順序一位一位問。說了 `retry` 次都沒有進展，就換下一位；全部問完還是沒人認得，才停下來告訴玩家。

## 試煉：`trial_data`

`kind` 決定由哪一段程式處理：

- `arena`（`behavior/job_quest/arena.py`）：場地有陷阱，而且只能打某個名字的怪。獵人和刺客用這一種，欄位照 `hunter.yaml` 寫。刺客的考場多用了幾個：`trap_boxes` 是一塊 `[x1, y1, x2, y2]`，裡面每一格都是陷阱；沒有開關就不寫 `switch`；`exit.near` 是離出口幾格算踩到，沒寫是 2；進了等候室還沒換存檔點，就在 `waiting` 寫 `saves: false`。
- `course`（`behavior/job_quest/course.py`）：沿著路線一段一段走，邊走邊打、只走不打，或站著等。騎士的兩種考場都是範例。過關只看最後一波、前面的怪到時候會自己消失的考場，寫 `save_s`（進場後幾秒）：在那之前站在 `start`，有怪打過來才普攻，沒怪就坐下回 SP，SP 有 90% 才放技能。範例是 `rune_knight.yaml`。

- `errand`（`behavior/job_quest/errand.py`）：在一張圖裡照順序辦幾件事：用卷軸叫出傭兵、跑到某處、打倒一種怪、解除傭兵、和人說話。其他的怪都跑過去。大主教用這一種，欄位照 `arch_bishop.yaml` 寫，說明在產生器的 `errand()`。
  `acts` 除了 `use`、`dismiss`、`kill`、`gives` 以外，還可以寫 `treads: true`（走上去就會有人說話，沒反應會退開再踩一次）和 `speaks: true`（和人說話，對方不給東西）。這兩種可以加 `calls: 怪物編號`（那隻怪出現就算做完）或 `carries: [x, y]`（被帶到那一格就算做完）。`kill` 不寫 `then` 時，看過那隻怪又倒下就算做完。`guards: [怪物編號]` 寫在 `acts` 外面：追上來的先打掉，最後一步除外。`cloaked: true` 寫在某一步，表示開著偽裝（盜賊系的 Cloaking，要 Lv3 以上才走得動）過去；沒學這個技能就直接跑。這時候只打 `sees: [怪物編號]` 列出的怪，也就是看得到隱身的那幾種，其他守衛不會理人。範例是 `guillotine_cross.yaml`。`kill` 可以加 `prefer`，寫法和 `course` 一樣（大主教用治癒術打不死屬性的惡夢）。這種試煉裡中了詛咒會先放天使之賜福，傭兵的 HP 低於 70% 會幫牠補血。
- `harvest`（`behavior/job_quest/harvest.py`）：啟動機器後，限時撿掉在地上的東西，夠了就走。叛亂者的熔爐用這一種，說明在產生器的 `harvest()`。
- `seek`（`behavior/job_quest/seek.py`）：一群長得一樣的怪裡，只有名字對的那一隻要打。日影忍者用這一種，說明在產生器的 `seek()`。
- `dance`（`behavior/job_quest/dance.py`）：在限定的時間站到指定的格子，時間從進場那一刻算。舞孃用這一種，欄位照 `dancer.yaml` 寫，說明在產生器的 `dance()`。

```yaml
trial_data:
  kind: course
  map: job_knt
  waits:                          # 等候室。沒有就不寫。和考場不在同一張地圖時加 map: 等候室的地圖（範例 sura.yaml）
  - {box: [82, 100, 97, 113], stand: [89, 103], room: [等候室, Waiting Room]}   # 不會改存檔點時加 saves: false
  rooms:                          # 用 box 分辨人在哪一關，所以不能重疊
  - box: [22, 126, 65, 165]
    start: [43, 146]              # 傳進來的落點
    limit_s: 180                  # 時限。畫面上會倒數；出口沒反應時，也會等到時限過了才停下來
    saves: true                   # 進到這一關，存檔點就換到考場附近
    avoid: [[38, 387, 39, 389]]   # 不能踩的格子。寫了以後，每一段都要走直線或 45 度斜線
    spawns: [[1160, 43, 137]]     # 只給測試用：假世界會在這裡放怪
    waves: [[[1068, 112, 169]]]   # 只給測試用：前一批死光後接著出來的怪，一批一個清單
    round: true                   # 走完最後一段再從第一段開始，直到被傳走。最後一段的終點到第一段的終點也要是直線
    prefer:                       # 這一關先試的技能，由上往下，放得出來就用；都不行才照方案的順序
    - {skill: 20, level: 7}       # 沒學的會跳過；學得比 level 低就用學到的等級
    - {skill: 17, hits: 3, against: [1063]}   # hits：一次打得到幾隻才放。against：只對這些怪，沒寫是全部
    - {skill: 400, alone: true}   # alone：學了這招就不放清單裡的其他招，躲在死角時連方案的招都不放。給詠唱很短、冷卻很快的招
    far: {cells: 8, from: [1068]} # 不會走但射程長的怪：會法術或拿弓的人站到離牠們這麼多格的地方打
    nook:                         # 怪太多、站在中間會被圍死的關卡：退到死角，用冰牆（87）封住入口，隔著牆放範圍魔法。沒學冰牆就不用
      to: [21, 17]                # 站的格子
      ice: [21, 18]               # 冰牆放在哪一格
      cells: [[20, 18], [21, 18], [22, 18]]  # 入口的每一格。有一格沒有冰就再放一次
      fire: [[22, 20], [20, 20]]  # 火牆放在這裡，把隔著冰牆也打得到人的怪推開。擠進來的用霜凍之術冰住。
                                  # 有學暗之障壁、身上有藍色魔力礦石的人，改站進暗之障壁裡再放法術
      ring:                       # 可以不寫。裡面那道放好、3 格內沒有怪時，在更外面再放的冰牆，讓射程長的怪也打不到人
      - {at: [21, 20], cells: [[19, 20], [20, 20], [21, 20]]}
      from: [2047, 2048]          # 這些怪活著時才躲
    hides: [1179]                 # 會隱匿的怪：看不見牠時繼續繞，有學火狩（10）就放
    legs:                         # 依序走。每段是一條直線，產生器會檢查每一格都能走
    - {to: [43, 140], clear: all}             # clear：一路上要打的怪，all 或怪物編號的清單
    - {to: [43, 146], near: 1}                # 沒寫 clear 就不出手。near：差幾格算到
    - {to: [43, 146], clear: all, hold_s: 180}  # hold_s：在這裡等多久。再加 guard: 1 就只打走到這格旁邊 1 格內的怪，其他不追
```

最後一段要停在會被傳走的地方。如果是打完或時間到才傳走，就在最後一段寫夠長的 `hold_s`。停在出口卻沒有被傳走時，會退開再踩一次，五次都沒反應才停下來；有寫 `limit_s` 的話，會等時間到、被送出去後再考一次。

進等候室前，agent 會先坐下，等 HP 和 SP 到 95%，最多等 5 分鐘（不用 SP 的職業只看 HP）。沒有開 `sit_auto` 就不等。考場裡 SP 低於一成而且沒有怪在打人時，也會坐下回到四成。

假世界另外看：`next.keep: true`（多一個任務，原來的也還在）、`next.with: [3209, 3210]`（同時多出來的其他任務）、`next.at: [x, y]`（被傳到哪一格）、`next.hunted: 2223`（任務要打的怪都打完了），和步驟的兩個欄位：`tells`（這個 NPC 會說出 `heard` 的哪一句）和 `next_until_passed`（試煉還沒過時，說完話會到哪裡）。

途中跳出的對話，照這一步的 `answers` 回答；沒有選單的只按下一頁和關閉。

`kind: ranger` 是遊俠專用的三關：只射叫某個名字的怪、帶著炸彈和文件跑過植物、叫狼去打蛋。三關接在同一張地圖，靠 `box` 分辨現在是哪一關，時間照伺服器的計時算。欄位說明在 `tools/datagen/build_agent_jobs.py` 的 `ranger()`，範例是 `ranger.yaml`。

## 檢查和測試

每個欄位的名稱都要列在 `tools/datagen/quest_files.py`，分成「有程式讀的」和「只給人看的」。兩邊都沒有就算錯，例如把 `penniless` 打成 `peniless`，不會寫檔，`test_quest_files.py` 也會失敗。教產生器讀新欄位時，記得加進去。

產生器印出 `left out:` 的，是傳送師到不了、或怪太少的打怪地點。這些地點不會用，其他的照常。一項材料列出來的地點全都不能用，又沒有商店也沒寫 `by_hand`，就算錯。

```sh
python tools/datagen/build_agent_jobs.py --rathena <rathena> --tables <dist>/data/tables --only knight   # 只檢查一個檔，結果印在畫面上
python tools/datagen/build_agent_jobs.py --rathena <rathena> --tables <dist>/data/tables                 # 重建 presets/job_quests.json
cd ro_agent && uv run pytest tests/unit/job_quest/test_every_quest.py -k knight                          # 在假世界從第一次對話走到轉職
```

假世界（`tests/unit/job_quest/course_world.py`）照檔案演：NPC 只會問 `answers` 裡有的題目，說完就照 `next` 換任務編號。所以它只能證明步驟接得起來、試煉走得完，不能證明檔案和真正的腳本一樣。那要靠產生器比對腳本，再到自己的伺服器上走一次。
