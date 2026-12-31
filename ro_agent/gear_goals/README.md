# 裝備目標

一個檔案是一個四轉職業從 1 級到畢業想要的裝備。`tools/datagen/build_agent_gear_goals.py` 讀這裡，拿伺服器的資料核對過，才產生 `presets/gear_goals.json`。ro-agent 照這份清單決定下一件要什麼，還有要買、要打，還是要找人做。

檔名是四轉的英文名，全部小寫：`windhawk.yaml`、`dragon_knight.yaml`、`soul_ascetic.yaml`。英文名看 `ro_agent/src/ro_agent/rules/job_tree.py`。

## 先跑這兩個指令

```bash
D="--rathena upstream/rathena --tables dist/data/tables"   # 在 repo 的根目錄執行
export PYTHONUTF8=1

# 這個職業 40 到 100 級能裝在右手的弓，哪裡有賣、誰會掉、哪個任務會給（最後的 Bow 可以不寫）
python tools/datagen/build_agent_gear_goals.py $D --find windhawk right_hand 40 100 Bow

# 印出一個檔案的目標：價錢、掉落率、1 倍倍率平均要打幾小時。有錯會列在前面，不會寫檔
python tools/datagen/build_agent_gear_goals.py $D --show windhawk

# 材料去哪裡拿：鋼鐵 999，自己最多打到 80 級的怪
python tools/datagen/build_agent_gear_goals.py $D --material 999 80

# 武器比傷害：斧頭路線在 125 和 175 級拿得到的每一把，比清單上那把多打幾 %、1 倍要打幾小時（路線的 key 看 ro_agent/routes）
python tools/datagen/weigh_weapons.py $D smith_axe 125 175
```

`--find` 只列得到的東西，所以不用先去查「這件伺服器有沒有」。別人的攻略推薦的裝備不在清單裡，就是這個伺服器現在拿不到。

## 寫法

```yaml
career: 風鷹狩獵者
styles: [弓箭, 箭雨]          # 這份給哪些流派。不寫就是全部
goals:
  - from: 33                  # Base 幾級開始要
    slot: right_hand
    item: 1714                # 角弓[1]，後面註解寫中文名和洞數
    refine: 7                 # 想精煉到多少，不寫就不精煉
    cards: [4035]             # 想插的卡，不寫就不插
    get:                      # 怎麼拿，喜歡的寫前面
      - { buy: true, zeny: 60000 }
      - { drop: 1276, map: gl_cas02, most_hours: 2 }
    why: 商店買得到的弓裡攻擊最高又有洞（附來源：網址加讀的日期，或 rAthena 的檔名）
```

| 目標的欄位 | 內容 |
| --- | --- |
| `from` | 幾級開始要。不能比裝備本身的等級低；三轉、四轉才能穿的，也不能比三轉（99）、四轉（200）早 |
| `until` | 過了這一級就不再去拿。不寫的話，同一個位置的下一個目標開始後，這個就不要了 |
| `slot` | `head_top`、`head_mid`、`head_low`、`armor`、`right_hand`、`left_hand`、`garment`、`shoes`、`accessory_right`、`accessory_left`。雙手武器寫 `right_hand` |
| `item` | 物品編號。同名的裝備可能有兩三個編號，洞數不同，寫錯就會去找另一件 |
| `refine` | 0 到 20。回城時照 [265 §5.28](../../docs/2-dev/26-agent/265-agent-control-files.md#528-itemsrefine自動精煉) 精煉，超過安全值的部分要玩家在 `beyond_safe` 准了才做 |
| `wear_at` | 精煉到這個數字才換上，之前先存著，身上照穿前一個目標。例：緋紅色雙手巨劍要 +5 才贏過伊甸園的武器，寫 `wear_at: 5`。缺神之金屬時會照 `ores/` 去打。寫得比安全值高（三級武器是 +5），預設的 `beyond_safe: never` 就不會去拿，因為永遠穿不到 |
| `cards` | 卡片編號，不能比洞多，也要插得進那個位置 |
| `styles` | 只給某些流派。要是檔案開頭 `styles` 或這個職業有的名稱，寫錯會列出能寫的 |
| `get` | 見下表 |
| `why` | 一定要寫。為什麼選這件，來源在哪裡 |
| `note` | 給人看的話，程式不讀 |

| `get` 的寫法 | 意思 |
| --- | --- |
| `{ buy: true, zeny: 60000 }` | 去買，最多出 60,000。哪些城有賣、多少錢由產生器填，別的城也會去。不寫 `zeny` 就用最便宜那家的價錢 |
| `{ drop: 1276, map: gl_cas02, most_hours: 2 }` | 去那張圖打那隻，打到掉為止，最多 2 小時（不寫就是 2）。玩家的 `goal_max_hours`（Base 100 以前，預設 4）和 `goal_max_hours_third`（Base 100 起，預設 80）更小時照他的。同一張圖有幾種會掉，寫 `drop: [1276, 1275]` |
| `few: true` | 加在 `drop` 那一行。那種怪在圖上不到 10 隻時要寫，表示你知道會慢 |
| `{ quest: 伊甸園訓練二 征服殭屍洞 }` | 做這個任務拿。名稱和 `eden_quests` 的一樣，要真的會給這件 |
| `{ craft: 忍者村的利劍 }` | 收齊材料，請 NPC 做。名稱是 `crafts/` 裡某個檔案的 `name` |
| `{ barter: 貴族裝備 }` | 用任務給的東西跟 NPC 換。名稱是 `exchanges/` 裡某個檔案的 `name`，那個任務會自己去做 |
| `{ forge: true }` | 鐵匠系自己打。材料和技能照 rAthena 的 `produce_db.txt`，錘子去吉芬的鐵匠鋪買。內建流派只有「鍛造」會學打造技能，那一行要限定 `styles` |
| `from: 50` | 可以加在每一行，表示這個方法 50 級以後才用 |

順序就是偏好，程式從第一個試起。算得出時間而且後面的快一倍以上時，會先用快的那個。

## 大家都一樣的目標：`shared/`

同一件裝備很多職業都要，就寫在 `shared/` 的一個檔案，內容只有 `goals`。職業的檔案在 `goals` 前面點名：

```yaml
shared:
  - zombie_hat                                      # 所有流派都要
  - { of: noblesse_attack, styles: [長矛, 盾牌] }     # 只給這幾個流派
  - { of: noblesse_magic, styles: [聖十字] }
```

| 檔案 | 內容 |
| --- | --- |
| `noblesse_attack` | 100 級起的貴族物理魔戒。鎧甲每個職業不同，寫在自己的檔案；斗篷和鞋子留著伊甸園的 |
| `noblesse_magic` | 100 級起的貴族魔法斗篷、戰靴、魔戒，湊得成一套 |
| `round_buckler` | 140 級起的圓形鋁盾，拿單手武器的流派用 |
| `zombie_hat` | 150 級起的殭屍帽，不死種族的傷害少 10% |
| `illusion_ring` | 180 級起的幻影力量戒指，給力量 100 以上的流派 |

怎麼算出這幾件的，見 [506](../../docs/5-research/506-gear-100-200.md)。

## 卡片也專程去打：`card_from`

`cards` 只寫要插哪幾張，沒撿到就空著。值得專程去打的，再加一行 `card_from`：

```yaml
  - slot: right_hand
    item: 1746            # 小精靈弓 [1]
    from: 100
    refine: 5
    cards: [4092]         # 邪骸礦工卡片
    get: [{ drop: [2827, 1253], map: gl_sew02, most_hours: 40 }]
    card_from: [{ drop: 1169, map: mjo_dun03, from: 145, most_hours: 60 }]
```

- 只能寫 `drop`，格式和 `get` 的一樣。`cards` 要是同一種卡片，幾張都行。
- 武器要先穿在身上，而且精煉到 `refine`（或安全值）才會去。一次打一張，打到了、插上去，再打下一張。
- 排在最後：同一個位置還有更好的武器等著拿時，先拿武器。
- 時間用 1 倍倍率想。魔物的卡片都是 0.01%，1 倍要打一萬隻，所以只給 145 級以後的武器寫，而且要挑又弱又多的怪。

## 精煉用的礦石：`ores/`

`wear_at` 的武器拿到了，精煉師卻沒有礦石可用時，照這裡去打。所有職業共用一份，一個檔案一種礦石：

```yaml
ore: 984                # 神之金屬
rough: 756              # 它的原石。材料商人拿幾個換一個，產生器會跟伺服器核對
get:
- {drop: 1209, map: alde_dun03, most_hours: 20}
- {rough: true, drop: 1386, map: yuno_fild09, most_hours: 20}     # 打原石回去換
```

`get` 的寫法和裝備的 `drop` 一樣。地圖一定要在練功點的帳裡（`rules/tables/grounds.json`），不然程式不知道有多危險，不會去；`test_gear_goals.py` 會檢查。順序不重要，程式選估計最快的。

## 挑裝備的幾件事

- **掉落用 1 倍倍率想。** `--show` 寫「10.5 h on average」就是平均要 10.5 小時，有一半的人要更久。0.01% 的東西平均要打一萬隻，不要寫進來，除非那張圖本來就是練功的地方。
- **`from` 要留時間。** 33 級的弓如果一到 33 級就要，錢通常還不夠。錢不夠時程式會先跳過，不會卡住。
- **同一個位置，好的蓋掉差的。** 身上或倉庫已經有清單後面的那件，前面的就不要了。清單照你希望的先後寫，不是照攻擊力。
- **王不打。** 首領（MVP 和小王）掉的裝備寫 `drop` 會報錯。
- **幻影地下城的怪會掉幻影裝備。** 寫在 rAthena 的 `map_drops.yml`，每把 0.025%，ro_server 有讀。這種是地圖給的，不吃伺服器的掉寶倍率，產生器會自己標記。要 +9 本體加幻影石去換的那些還是拿不到。
- **換武器前先比精煉安全值內的傷害。** 緋紅色武器的攻擊大半靠精煉，+5 時常常還輸伊甸園送的。武器清單 95～200 級怎麼選的，見 [506](../../docs/5-research/506-gear-100-200.md)。
- 影子裝備、時裝還沒有位置可以寫。

## NPC 做的裝備：`crafts/`

一個檔案是一個 NPC 的一樣東西，寫法和轉職任務的步驟一樣。最短的例子是 `crafts/welding_mask.yaml`：

```yaml
name: 吉芬的鋼鐵面具
item: 2292
zeny: 2000                    # 工錢，不含材料。不收就不寫
jobs: [Ninja]                 # 只幫這些職業做才寫，後面轉的職業都算
base_level: 50                # 幾級起去收材料，產生器只找等級到這裡再加 5 的怪
script: npc/quests/quests_geffen.txt
steps:
- when: {has: {999: 50}}      # 材料齊了去找他
  do: talk
  npc: {map: geffen_in, x: 144, y: 166}
  nearest_town: geffen
  cost: 2000
  answers:                    # 每個選單要選的那一句，中文照遊戲裡看到的
  - {zh: 什麼事？, en: "What is it?"}
  - {zh: 嗯……不錯。好吧。, en: Hm... Not bad. Alright.}
- when: {}
  do: gather
  items:
  - {item: 999, count: 50}    # 去哪裡買、去哪裡打，產生器會填
```

- 產生器會打開他的腳本對：給的是不是這件、收的材料和 Zeny 是不是一樣、選單的中文有沒有寫錯。有一項不對就不寫檔。
- 要去兩三次才肯做的 NPC，把每次要選的都列在 `answers`，再加 `retry: 4`。例子看 `crafts/arm_guard.yaml`。
- 材料的地點想自己指定，就在那個材料寫 `from`。有店賣但不想買，把編號寫進 `only_hunt`。

已經寫好的：吉芬的鋼鐵面具，還有忍者村的利劍、風魔翼飛鏢、風魔熱火飛鏢、有洞手臂護腕、改良型手臂護腕、上弦月圖騰護腕。

## 用任務的東西換的裝備：`exchanges/`

一個檔案是一個 NPC。他不收錢，收任務給的東西，再依職業打開不同的商店。目前只有 `exchanges/noblesse.yaml`：普隆德拉王宮的貴族裝備，100 級起，一件 10 個榮譽之證。

```yaml
name: 貴族裝備                # 目標的 get 寫 { barter: 貴族裝備 }
base_level: 100
npc: {name: 貴族裝備兌換員, map: prt_cas, x: 165, y: 260}
nearest_town: prontera
script: npc/re/quests/quests_16_1.txt
shops:                        # 職業和他的商店，商店名稱照 npc/re/merchants/barters/*.yml
  Rune_Knight: shop_ext161_JOB_RUNE_KNIGHT
```

- 一件要幾個、收不收錢，產生器從商店的檔案抄。程式換之前會再和遊戲裡的視窗核對一次，不一樣就不換。
- 收的東西要有任務會給，也就是 `eden_quests/token_*.yaml` 裡有一條的 `reward` 是它，不然產生器會報錯。
- 還差幾個就做那些任務，做完故事再做每日的。夠了就去換，換完還缺別件再繼續。

自己打造會失敗，失敗時材料全沒了。程式照等級、DEX、LUK 和技能算成功率，再乘上收材料的時間，太久就不做。打出來的武器不帶屬性也不加星。

## 做完以後

```bash
python tools/datagen/check_agent_data.py --fix     # 重建 presets/gear_goals.json 和 agent_stamps.json，一起 commit
```

兩個分支都改到 `gear_goals.json` 和 `agent_stamps.json` 時，併入會衝突，先隨便留一邊，再跑一次 `--fix`，就會照兩邊的 yaml 重做。

少一種寫法，或 `--find` 找不到你確定拿得到的東西，寫進 [283 進城和換裝的教訓](../../docs/2-dev/28-agent-testing/283-agent-lessons-town-and-host.md)。

## 有哪些檔案

| 檔案 | 職業 |
| --- | --- |
| `abyss_chaser.yaml` | 深淵追跡者 |
| `arch_mage.yaml` | 禁咒魔導士 |
| `biolo.yaml` | 生命締造者 |
| `cardinal.yaml` | 樞機主教 |
| `dragon_knight.yaml` | 盧恩龍爵 |
| `elemental_master.yaml` | 元素支配者 |
| `hyper_novice.yaml` | 終極初學者 |
| `imperial_guard.yaml` | 帝國聖衛軍 |
| `inquisitor.yaml` | 聖裁者 |
| `meister.yaml` | 機甲神匠 |
| `night_watch.yaml` | 夜行使 |
| `shadow_cross.yaml` | 十字影武 |
| `shinkiro.yaml` | 流浪忍者 |
| `shiranui.yaml` | 疾風忍者 |
| `sky_emperor.yaml` | 天帝 |
| `soul_ascetic.yaml` | 契靈士 |
| `spirit_handler.yaml` | 魂靈師 |
| `troubadour.yaml` | 天籟頌者 |
| `trouvere.yaml` | 樂之舞靈 |
| `windhawk.yaml` | 風鷹狩獵者 |

共用的部分在子資料夾：[`shared/`](shared/README.md) 好幾個職業都要的、[`crafts/`](crafts/README.md) 請 NPC 做的、[`exchanges/`](exchanges/README.md) 用代幣換的、[`ores/`](ores/README.md) 精煉的礦石。
