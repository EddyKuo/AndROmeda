# 12f 怎麼寫設定檔：從一行寫到自己的方案

> 更新日期：2026-12-30

ro-agent 要做什麼，全部寫在一個叫 `設定.yaml` 的文字檔裡。這篇從打開檔案開始教，不需要會寫程式。急著用的人可以先跳到[§5 我想要……](#5-我想要)或[§6 完整範本](#6-完整範本)，整塊複製再改角色名稱。

這篇的每一個範例都由程式實際載入檢查過，錯誤訊息也是程式真的會說的話。

## 1. 檔案在哪、怎麼改、怎麼檢查

打開 `ro-agent` 資料夾會看到這些：

| 名稱 | 做什麼用 |
| --- | --- |
| `開始.cmd` | 按兩下開始玩，會出現選單 |
| `設定.yaml` | 你的全部設定，要改的只有這一個 |
| `範本` | 拿來抄的方案和查詢用的清單。更新時會換新，不要把自己的東西放在這裡 |
| `紀錄` | 程式寫的統計和紀錄 |
| `program` | 程式本身，不用打開 |

### 打開和存檔

1. 按兩下 `開始.cmd`，選「6 打開設定檔」，會用記事本打開。直接對 `設定.yaml` 按右鍵、選「開啟檔案」、選記事本也一樣。
2. 改完按 Ctrl+S。用別的編輯器時，編碼要選 UTF-8。
3. 遊戲正在跑也可以改。存檔後一兩秒就會換成新的設定，不用重開。

寫錯了也不會停下來：舊的設定會繼續用，畫面上方出現「設定有誤，沿用舊版」，後面說第幾行、哪裡錯。改好再存一次就好。

不想一存檔就生效，在檔案最外層寫 `auto_reload: false`，之後改好了按 F4 才會換。

### 更新以後多了新的選項

更新不會動你的 `設定.yaml`。有新的選項時，更新後第一次按 `開始.cmd` 會列出來，說明在 `範本/全部選項.yaml`。沒寫的照預設值，不用做什麼。這段話只會出現一次。

### 不進遊戲先檢查

`開始.cmd` 選「4 檢查方案有沒有寫錯」，再選方案。沒問題會說「的設定正確」，有錯會說第幾行。每張地圖、每個等級階段都會一起檢查，要等幾秒到半分鐘。畫面會說看過幾段，不想等就按 Esc。

習慣用命令列的人，在 `ro-agent` 資料夾裡執行：

```text
program\ro-agent\ro_agent.exe --validate --profile 我的方案
```

這兩種檢查都不開遊戲。物品、怪物和技能的名字會拿遊戲附的名稱表（`data/tables/agent_catalog.tsv`）核對，打錯了會說「找不到物品「……」」，並列出相近的名字。找不到遊戲程式時只認得一部分名字，其他的命令列會列在「待查的名稱」，開始後才核對。

還是不放心，選單選「3 只觀察」。它會說現在想做什麼，不會動你的角色。

## 2. YAML 十分鐘

YAML 是一種寫設定的格式，會下面這幾條就夠用。

```yaml
# 井字號後面是註解，寫給人看的，程式會跳過
plans:                        # 冒號後面換行、往右縮排：下面都屬於 plans
  我的方案:                   # 方案的名字，自己取
    character:
      name: 小明              # 名稱、冒號、一個空白、值
    route: pay_fild02
    exp_quests: false         # 開關只有 true（開）和 false（關）
    goal: { max_minutes: 120, base_level: 40 }   # 短的可以用大括號寫在同一行
    items:
      pickup:
        priority_items: [青蛇卡片, 草莓]          # 清單用中括號，逗號分開
      each:
        "@equipment": sell    # @ 開頭的要加引號
        "藍寶石 #726": store  # 裡面有 # 的要加引號
    recovery_items:           # 清單也可以一項一行，前面寫「- 」
      - { item: 白色藥水, hp_below: 40% }
      - { item: 紅色藥水, hp_below: 70% }
```

| 規則 | 說明 |
| --- | --- |
| 縮排 | 用空白鍵，一層兩格。同一層的要對齊。不能用 Tab |
| 冒號 | 用半形的 `:`，後面空一格 |
| 標點 | 冒號、逗號、括號、引號、井字號都用半形。中文只出現在名字和註解裡 |
| 引號 | 名字裡有 `#`、`:`，或開頭是 `@` 時，前後加 `"`。帳號、密碼、PIN 一定要加 |
| 數字 | 直接寫 `1000000`，不加逗號、不加引號 |
| 百分比 | `hp_below: 55%` 要寫 `%`。名稱最後是 `pct` 的只寫數字，例如 `return_weight_pct: 69` |
| 註解 | `#` 前面要有一個空白。整行不想用，在最前面加 `#` 就好 |

大括號和換行縮排是同一件事的兩種寫法，挑自己看得順眼的：

```yaml
plans:
  寫成一行:
    route: pay_fild02
    goal: { max_minutes: 120, base_level: 40 }
  寫成好幾行:
    route: pay_fild02
    goal:
      max_minutes: 120
      base_level: 40
```

### 常見的寫錯

每一種都是先放寫錯的樣子，再放程式說的話。行數從那一塊的第一行算起。

**縮排用了 Tab。** 改成空白鍵。

```yaml wrong
plans:
  我的方案:
	route: pay_fild02
```

```text
設定.yaml 第 3 行第 1 欄：寫法有錯：縮排不能用 Tab，請改用空白
```

**冒號後面沒有空白，或用了全形的「：」。** 正確是 `route: pay_fild02`。

```yaml wrong
plans:
  我的方案:
    character: { name: 小明 }
    route：pay_fild02
```

```text
設定.yaml 第 5 行第 1 欄：寫法有錯：這一行少了冒號「:」，或縮排不對
```

這種錯誤會報在下一行，因為程式讀到那裡才發現不對。說的那一行看不出問題時，往上看一行。

**同一層沒有對齊。** `route` 要和 `character` 切齊。

```yaml wrong
plans:
  我的方案:
    character: { name: 小明 }
      route: pay_fild02
```

```text
設定.yaml 第 4 行第 7 欄：寫法有錯：寫到一半就換了格式，請檢查縮排、括號與逗號
```

**該往右縮的沒有縮。** `each` 要比 `items` 再往右兩格，不然程式會以為 `items` 是空的。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    items:
    each:
      蛇鱗: sell
```

```text
設定.yaml 第 4 行第 5 欄：「items」後面沒有值。不需要就刪掉這一行；空清單寫 []，空的對照表寫 {}，要取消門檻寫 null
```

**`@` 開頭的沒加引號。** 正確是 `"@others": store`。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    items:
      each:
        @others: store
```

```text
設定.yaml 第 6 行第 9 欄：寫法有錯：這個符號不能放在開頭，文字請加引號
```

**名字裡有 `#` 沒加引號。** 從 `#` 開始全被當成註解，那一行就只剩「藍寶石」。正確是 `"藍寶石 #726": sell`。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    items:
      each:
        藍寶石 #726: sell
```

```text
設定.yaml 第 6 行第 9 欄：要寫成「名稱: 值」的對照表；空的寫 {}（目前寫的是「藍寶石」）
```

**開關寫成 yes 或「是」。** 只能寫 `true` 或 `false`。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    exp_quests: yes
```

```text
設定.yaml 第 4 行第 17 欄：只能寫 true 或 false（目前寫的是「yes」）
```

**數字加了逗號。** 正確是 `zeny: 1000000`。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    goal:
      zeny: 1,000,000
```

```text
設定.yaml 第 5 行第 13 欄：要寫整數，不加引號、小數點或 %（目前寫的是「1,000,000」）
```

**同一個名稱寫了兩次。** 合成一個。`plans:` 也一樣，整個檔案只能有一個，新的方案加在它下面。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
plans:
  另一個方案:
    route: 自動
```

```text
設定.yaml 第 4 行第 1 欄：「plans」重複了，第 1 行已經寫過
```

**選項的名稱拼錯。** 照它猜的改就好。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    goal: { max_minute: 60 }
```

```text
設定.yaml 第 4 行第 13 欄：不認得的欄位「max_minute」，你是不是指「max_minutes」？
```

**好幾樣東西同名。** 從它列出來的挑一個，連引號一起貼。同名的裝備多半是洞數不同，中括號裡的就是洞數。

```yaml wrong
plans:
  我的方案:
    route: pay_fild02
    items:
      each:
        棉襯衫: store
```

```text
設定.yaml 第 6 行第 9 欄：有好幾個物品都叫「棉襯衫」，請連引號一起改寫成其中一個："棉襯衫 #2301"（Cotton_Shirt）、"棉襯衫 [1] #2302"（Cotton_Shirt_）
```

## 3. 設定.yaml 長什麼樣子

檔案分兩層。最外層寫每個方案共用的東西，`plans` 底下一個方案一段。這是一個縮小版：

```yaml
# ---- 遊戲和帳號 ----
start: ""                       # 填方案名稱，按兩下就直接開始。空白＝先出現選單
client: ..\ro_client.exe        # 遊戲在哪裡，從 ro-agent 資料夾算起
server: "127.0.0.1:7900"        # 伺服器的位址和連接埠
account:                        # 沒有加密。把資料夾給別人之前先清成 ""
  user: "我的帳號"
  password: "我的密碼"
  pin: ""

# ---- 可以做什麼、花多少 ----
deny: []                        # 不准它做的事，例如 [分配素質點數, 分配技能點數]。方案裡也能寫，兩份都算
spending:
  max_per_purchase: 0           # 一次最多花多少。0＝不限制
  max_total: 0                  # 從開遊戲算起總共最多花多少。0＝不限制
  min_zeny_left: 10000          # 身上至少留多少
kill_steal: false               # true＝搶怪，見 §4.5

# ---- 每個方案都一樣的習慣 ----
build: 自動
items:
  each:
    蝴蝶翅膀: { min: 1, buy_to: 3 }

# ---- 方案 ----
plans:
  青蛇:
    character: { name: 小明 }
    route: pay_fild02
  存倉練功:
    character: { name: 小弓 }
    route: 自動
    build: ""                   # 這個方案不要自動配點，蓋過上面的
```

哪些東西寫哪裡：

| 寫在哪裡 | 對誰有效 | 適合放什麼 |
| --- | --- | --- |
| 最外層 | 全部的方案 | 遊戲位置、伺服器、帳號、花費上限、共用的買賣規則 |
| 某個方案裡 | 只有那個方案 | 角色、地圖、目標、這個方案自己的買賣規則 |

`start` 和 `plans` 只能寫在最外層，其他每一項兩邊都可以寫。

### 同一項寫了好幾次，聽誰的

由弱到強：

1. 程式的預設
2. 職業打法、地圖和城市帶來的（寫了 `route` 或 `home` 就會有）
3. `設定.yaml` 最外層
4. 方案裡自己寫的

所以你寫的一定贏過程式選的，方案裡寫的贏過最外層的。

疊上去的方式有兩種，要分清楚：

- 有名稱的一項一項疊。你在 `goal` 只寫 `max_minutes`，其他目標不受影響；`items.each` 只寫一樣東西，別的東西照舊。
- 清單整份換掉。你寫了 `recovery_items`，內建的喝水清單就全部不用，只看你的。只想改幾條時用 `auto_use`（§4.7）。`attack_skills` 和 `buffs` 也是。只有不打的怪 `ignore_list` 例外，會和內建的加在一起。

沒寫的就是用預設，不用怕漏。寫得越少，更新後越不會出問題。

## 4. 從三行開始，一樣一樣加

第一個方案可以用 `開始.cmd` 的「1 開始玩」建立。選「照職業建立」，再選職業和玩法，它會幫你寫進檔案；二十種四轉職業都有，怎麼選看[12j](12j-careers-and-one-map.md)。也可以選一個範本來改。自己寫的話，加在檔案最下面。

下面每一塊都是完整的 `plans`。檔案裡已經有 `plans:` 時，不要貼第一行，從方案名稱那一行開始貼到它底下。遊戲正在跑的時候，寫好後按 F5 換到新的方案。

### 4.1 三行就能練

```yaml
plans:
  我的方案:
    character: { name: 小明 }     # 角色名稱，要和遊戲裡一模一樣
    route: 自動                   # 照職業和等級選地圖，升級後自己換
```

打法、藥水、箭、翅膀、賣東西、換裝備都會自動處理。它不會幫你轉職，要自己寫出來。素質和技能看檔案最外層的 `build`：新的 `設定.yaml` 寫著 `自動`，會幫你點。這兩件事都不能反悔，寫法見[§4.11](#411-配點和轉職)。

### 4.2 指定地圖

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: pay_fild02             # 一直待在斐揚森林
```

地圖寫代號或中文名字都可以。代號在遊戲裡輸入 `/where` 看得到；`範本` 資料夾的 `練功路線.txt` 最下面有十六張寫好腳本的地圖、適合的等級，和它會打什麼、賣什麼。

`route` 會連要打的怪、巡邏的路和要賣的東西一起帶來。另一種寫法 `lock_map` 只指定地點，平常用不到，兩個也不能同時指定地圖。用 `lock_map` 時要自己加一行 `includes`，寫你職業的打法檔，不然會照弓箭手的方式打。

錢快花光、藥水兩次都在幾分鐘內喝完，或一小時內倒下三次，它會先到輕鬆的地圖賺錢，升一級或存到錢再回來。

不知道選哪張，就讓它挑：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 單地圖練功             # 現在經驗最多、又打得過的一張。想賺錢就寫 單地圖打寶
```

等級過了才會換下一張。真的一步都不想離開，就連目的一起寫：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: { map: pay_dun00, aim: 打寶 }    # aim 寫 練功 或 打寶
```

這樣寫幾級都不換，虧錢也只會提醒你。一小時內倒下三次才會停下來。

### 4.3 排好幾張地圖

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route:                                       # 由低到高
      - { map: pay_fild02, levels: [12, 20] }    # 第一張會從 1 級開始包
      - { map: pay_dun00, levels: [20, 75] }
      - { map: cmd_fild04, levels: [75, 200] }   # 最後一張沒有上限
```

- 真正決定換地圖的是每一張的第一個數字。到了下一張開始的等級，下次回城辦完事就換過去。
- 不想自己訂等級，寫 `route: [pay_fild02, pay_dun00]` 就好，會用建議的等級。
- 順序寫反會載入失敗，並告訴你怎麼換。
- 倒下一次會先退回前一張，升 1 級再回來。Base 滿級後改成過 4 小時再回來。

### 4.4 補給的城

寫了 `route` 就會在普隆德拉補給，那裡的免費傳送師到得了每一張地圖。想換一座城才要寫 `home`：

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: pay_fild02
    home: 斐揚                    # 倉庫、商店和修裝的位置會自動填好
```

存檔點不在這座城時，它會幫你改存過來。

### 4.5 打什麼、不打什麼

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: pay_dun00
    monsters:
      priority_order: [腐屍, "@others"]        # 先打腐屍，其他的排後面
      ignore_list: [波波利]                    # 永遠不打
      rules:
        邪骸戰士: { policy: retaliate }        # 牠先動手才還手
        吸血蝙蝠: { teleport: on_hit }         # 被牠打到就飛走
```

`policy` 有四種：`attack` 主動打、`retaliate` 被打才還手、`ignore` 不打、`aggressive_first` 優先清掉。`teleport` 有三種：`none` 不飛、`on_sight` 看到就飛、`on_hit` 被打到就飛。設了 `on_sight` 又飛不走時（沒有翅膀，也沒學瞬間移動），會用走的離開牠的視野。

`route` 已經選好該打的怪了，沒有特別想法就不用寫這一段。

要不要搶怪另外寫一行。寫在 `設定.yaml` 最外層，每個方案都算；寫在某個方案裡，只有那個方案算：

```yaml
kill_steal: true
```

| 寫法 | 別人正在打的怪 | 受了傷，沒看到是誰打的怪 |
| --- | --- | --- |
| `false`（預設） | 不打 | 不打，除非牠先打你 |
| `true` | 打 | 打 |

同隊的人打的不算別人的。自己打傷的怪，離開畫面或瞬移以後再遇到，也會變成「沒看到是誰打的」。一個人玩時寫 `true` 比較好；和不同隊的人在同一張地圖時，`true` 會搶到他們的怪。

### 4.6 攻擊方式和技能

已經轉職、想自己排技能的人才需要。`範本` 資料夾有每個職業完整的打法檔，可以整段抄過來改。

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: cmd_fild04
    combat:
      preferred_distance: 6        # 想和怪保持幾格。近戰寫 1
      max_distance: 9              # 怪在幾格內就開打。近戰寫 1 或 2
      kite_when_closer_than: 3     # 怪走到 3 格內就後退。近戰寫 0
    attack_skills:                 # 由上往下，用第一個符合條件的
      - { skill: 箭雨, use_learned_max: true, min_safe_hits: 3, sp_above: 30% }   # 打得到 3 隻才放
      - { skill: 二連矢, use_learned_max: true, sp_above: 20% }                   # 平常用這個
```

- 只寫 `preferred_distance: 6` 也可以。攻擊距離沒那麼遠的職業，會自動改用它打得到的最遠距離。
- `attack_skills` 會整份取代內建的，最後記得留一招沒有特別條件的。
- 還沒學會的技能會自動跳過，先寫著沒關係。
- 方案裡有寫轉職的話，不要寫這一段，轉職前後都會用到同一份。轉職後另外開一個方案再寫。

### 4.7 喝水、逃命、坐下

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    recovery_items:                                  # 由上往下，第一個符合又有貨的就用
      - { item: 白色藥水, hp_below: 35% }            # 危急時喝好的
      - { item: 黃色藥水, hp_below: 60% }
      - { item: 紅色藥水, hp_below: 60% }            # 黃色喝完才輪到它
      - { item: 藍色藥水, sp_below: 20%, cooldown_sec: 1 }
      - { item: 綠色藥水, when_status_active: [中毒, 沉默, 黑暗], cooldown_sec: 1 }
    teleport_auto: { hp_below: 20% }                 # 低於兩成就飛走
    sit_auto: { sp_enter: 0 }                        # SP 低也不坐，改用普通攻擊。法師不要這樣寫
    items:
      potions: { weight_pct: 35, zeny_pct: 50 }      # 補血藥水最多占負重 35%、花掉一半的錢
```

- 這份清單決定什麼時候喝什麼。整份會取代內建的，所以解狀態的綠色藥水也要自己寫進來。
- 帶幾瓶、買哪一種是另外算的：`potions` 會從清單裡挑划算的買。想自己決定數量，在 `each` 寫，例如 `白色藥水: { min: 10, buy_to: 60 }`，這時自動挑選就會關掉。紅色藥水沒寫的話會照預設買到 120 瓶，不要就寫 `紅色藥水: { min: 0, keep: 0, buy_to: 0 }`。
- 加速藥水自動買、自動喝，不想要就寫 `items` 底下的 `boosts: { enabled: false }`。

#### 什麼時候用什麼：auto_use

上面的 `recovery_items` 一寫就整份換掉。只想改幾條的話，用 `auto_use`：喝水、補狀態、解狀態、補血技能、瞬移和坐下都寫在同一份清單，一行一條，你沒寫到的照內建。

```yaml
plans:
  我的方案:
    character: { name: 小服 }
    route: 自動
    auto_use:                                              # 由上往下看
      - { hp_below: 80%, use: [肉, 蘋果, 紅色藥草] }       # HP 低於 80%，用背包裡有的第一種
      - { hp_below: 50%, cast: 治癒術 }                    # 放技能
      - { status: [中毒, 黑暗], use: 綠色藥水 }            # 有其中一種狀態
      - { missing: 加速術, cast: 加速術 }                  # 沒有這個狀態
      - { missing: 加速藥水, use: 加速藥水, only_when_fighting: true }   # 打怪時才喝
      - { hp_below: 20%, do: 瞬移 }                        # 被打，HP 又低於 20% 就飛走
      - { sp_below: 20%, until: 70%, do: 坐下 }            # 坐到 70% 才起來
      - { never_use: 白色藥水 }                            # 內建會喝，但你不要
```

- **做什麼**，一行選一種：`use` 用道具、`cast` 放技能、`do` 是 `瞬移` 或 `坐下`。不要內建的某一條，寫 `never_use`、`never_cast` 或 `never_do`。
- **什麼時候**，寫了幾個就要全部成立。常用的有 `hp_below`、`sp_below`、`status`（有這個狀態）、`missing`（沒有這個狀態）、`only_when_fighting`（正在打）、`min_aggressives`（至少幾隻怪在打你）、`cooldown_sec`（至少隔幾秒）、`keep_at_least`（留幾個不用）。
- 給隊友的：`{ friend_hp_below: 65%, cast: 治癒術 }`、`{ friend_missing: 天使之賜福, cast: 天使之賜福 }`。
- `use` 可以寫一整類：`"@食物"`、`"@藥草"`、`"@回復藥水"`，補得少的先用。`加速藥水` 是三種加速藥水，照職業和等級喝最快的。
- 你寫的排在內建的前面。同一樣東西、同樣用途的，內建那一條就不用了。
- 想全部自己來，加一行 `auto_use_defaults: false`，內建的喝水、補狀態、瞬移和坐下都不用。只留幾種就寫 `auto_use_defaults: [道具, 坐下]`，另外兩種是 `技能` 和 `瞬移`。
- 寫在 `use` 的東西不會被賣掉，但也不會因此去買。要買就在 `items` 的 `each` 寫數量。
- 攻擊技能不寫在這裡，寫在 `attack_skills`。

內建有哪些，看 `範本` 資料夾的 `自動使用清單.txt`。那裡每一行都是同樣的寫法，可以直接抄過來改。目前這個方案用了哪些，看 ro-agent 視窗的「設定」頁，第一組「自動使用」。

用了東西時，紀錄會寫原因和行號，例如 `決定蘋果 × 1：77% < 90%，沒有肉，剩 2 個（設定.yaml 第 21 行）`，照著行號去改就好。

少寫條件時會這樣說：

```yaml wrong
plans:
  我的方案:
    route: 自動
    auto_use:
      - { use: 紅色藥水 }
```

```text
設定.yaml 第 5 行第 9 欄：沒有寫什麼時候用，請加上 hp_below、sp_below、status（有這個狀態）、missing（沒有這個狀態） 其中一種
```

### 4.8 補給、撿、賣、存

一樣東西一行，都寫在 `items` 的 `each` 底下：

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: pay_fild02
    items:
      each:
        箭矢: { min: 200, buy_to: 1500 }                  # 補給：少於 200 就回城，買到 1500
        銀箭矢: { keep: 500 }                             # 從倉庫拿 500 帶著，不買
        蝴蝶翅膀: { min: 1, buy_to: 3 }
        蛇鱗: sell                                        # 全部賣掉
        草莓: { do: sell, keep: 20 }                      # 留 20 個，多的賣掉
        青蛇卡片: store                                   # 存倉
        空瓶: skip                                        # 不撿
        "@equipment": sell                                # 沒穿的裝備
        "@others": store                                  # 上面沒提到的
```

| 寫法 | 意思 |
| --- | --- |
| `sell` | 賣掉 |
| `store` | 存倉 |
| `keep` | 留在身上，會一直占負重 |
| `skip` | 不撿 |
| `min` | 身上少於幾個就回城補。沒寫就不會為了它回城 |
| `keep: 數字` | 出城時帶幾個，先從倉庫拿 |
| `buy_to` | 倉庫不夠時，買到幾個。沒寫就不花錢買 |
| `max_price` | 一個最多出多少。沒寫是城裡賣價再加兩成（`items` 的 `max_price_pct`），0 是不限制 |

`keep` 沒寫就和 `buy_to` 一樣，所以平常寫 `min` 和 `buy_to` 兩個就好。箭只有用弓的角色才寫，寫了就會買，近戰也一樣會買來放著。

什麼都不寫的時候是這樣：

| 東西 | 會怎樣 |
| --- | --- |
| 這張地圖的怪會掉的普通材料 | 賣掉 |
| 能補血的食物 | 先吃，吃不完的賣掉 |
| 寶石、藥草、卷軸、沒用但值錢的東西 | 賣掉 |
| 沒穿的一般裝備 | 鑑定後賣掉 |
| 精煉用的金屬、製作和任務的材料、有洞的好裝備、頭飾 | 存到夠用的數量，多的賣掉 |
| 卡片、其他東西 | 存倉 |
| 有精煉、插卡、附加能力的裝備 | 存倉 |
| 又重又便宜的東西 | 背包越滿越不撿 |

卡片寫 `sell` 也不會賣，要賣請自己動手。

整類的東西可以用群組寫，全部的群組和每樣留幾個在 `範本` 資料夾的 `存賣清單.txt`。單獨寫的一樣東西最優先，再來是群組，最後才是 `"@equipment"` 和 `"@others"`。群組只能寫 `sell`、`store`、`keep` 或 `skip`，不能寫數量：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: pay_fild02
    items:
      each:
        草莓: { do: sell, keep: 20 }     # 比 @食物 優先
        "@食物": sell
        "@精煉材料": store
        "@others": store
```

### 4.9 翅膀和回城的時機

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    teleport_search:
      after_sec: 10               # 10 秒沒看到怪才飛去別處找
      keep_wings: 20              # 留 20 個逃命用，不拿來找怪
    town_service:
      return_weight_pct: 69       # 負重到 69% 回城
      resume_weight_pct: 55       # 補給買到 55% 為止，剩下的留給戰利品
      max_fare: 0                 # 不搭要付錢的傳送
    items:
      each:
        蒼蠅翅膀: { min: 5, buy_to: 40 }
        蝴蝶翅膀: { min: 1, buy_to: 3 }
```

會讓它回城的有四件事：負重到了 `return_weight_pct`、某樣補給少於它的 `min`、補血藥水快喝完、裝備壞了。負重的預設是 69 和 60，因為負重 70% 以上 HP 和 SP 就不會自然回復。

### 4.10 花費上限、目標、倒下

```yaml
spending:                         # 寫在最外層，每個方案共用
  max_per_purchase: 50000         # 一次最多花 5 萬
  max_total: 300000               # 從開遊戲算起，最多花 30 萬。用完就不再買，繼續練
  min_zeny_left: 20000            # 身上至少留 2 萬

plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    goal:                         # 任何一項達到就停。0＝不限制
      base_level: 90
      max_minutes: 480            # 八小時
      zeny: 1000000               # 身上加銀行有一百萬
      stock: { 鋁: 20 }           # 背包、手推車和倉庫合起來有 20 個
      max_deaths: 5
      then: 練功                  # 達到後不停，改用這個方案
    safety: { on_death: respawn } # 倒下就回存檔點，補好再出發
  練功:
    character: { name: 小明 }
    route: 自動
```

- 停下來之前會先回城整理。只有 `max_deaths` 是倒下當下就停。
- `zeny` 是回城賣完、補完貨還有這麼多才算到。
- `stock` 裡的東西一定會撿、不會賣。倉庫要開過一次，才知道裡面原本有幾個。
- `on_death` 還可以寫 `pause`（暫停）和 `wait`（躺著等隊友復活）。
- `max_deaths` 寫 1 的話，第一次倒下就停，不會回存檔點。

### 4.11 配點和轉職

這兩件事做了不能反悔。方案和最外層都沒寫，就不會做。

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: 自動
    build: 獵鷹                   # 流派名稱看 範本 的「職業流派.txt」。寫 自動 會用第一個
    job_change: 獵人              # 最後想當的職業，中間的會自己補上
```

新的 `設定.yaml` 最外層已經有一行 `build: 自動`。不想讓它點，把那一行改成 `build: ""`。

想自己決定去哪些地圖、怎麼配點、幾級換什麼裝備，寫在 `styles`。最省事的做法是打開 `範本/職業` 裡你那個職業的檔案，把 `styles` 整章抄過來，只改想改的那幾行。沒改的行和沒寫的部分都照程式原本的選擇。

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: 自動
    build: 弓箭
    job_change: 獵人
    styles:
      弓箭:                       # 和 build 同名的這一章才會用到
        maps:                     # [40, 62] 是 40 級去，62 級換下一張
          獵人:
            - { levels: [40, 62], map: xmas_dun01, monsters: ["綠餅人 #1265", "甜餅人 #1246"], arrows: ["風靈箭矢 #1755"] }
        points:                   # 由上往下點，數字是點到多少
          獵人:
            stats: [{ dex: 40, agi: 30 }, { dex: 60, agi: 50 }]
        gear:                     # 60 級起武器要換成這一把
          - { level: 60, slot: 武器, item: "獵人之弓 #1718" }
```

換了 `map` 就要一起換 `monsters`，不然會提醒那張地圖沒有這種怪。`gear` 寫到的部位只看你寫的，沒寫的部位照原本的清單。每個欄位的說明在 `全部選項.yaml` 的 `styles`。

### 4.12 組隊

每個角色一個方案、一個帳號，`party` 寫在最外層大家共用：

```yaml
party:
  name: 我的小隊                  # 最多 7 個中文字，整個伺服器不能重複
  leader: 小劍                    # 隊長的角色名稱
  members: [小服]                 # 其他人，最多 11 個

plans:
  隊長:
    account: { user: "帳號一", password: "密碼一" }
    character: { name: 小劍 }
  隊員:
    account: { user: "帳號二", password: "密碼二" }
    character: { name: 小服 }
```

`開始.cmd` 要開兩次，一次選「隊長」，一次選「隊員」。一轉之前各練各的，之後會自己組隊、集合、一起出發。有人回城補給時，全隊會一起回去；只想讓那個人自己回去，在 `party` 裡加一行 `home_together: false`。

`party` 寫在最外層時每個方案都算。有哪個方案要自己練，就在那個方案裡寫 `party: null`。

## 5. 我想要……

每一塊都可以整塊複製，改角色名稱就能用。

### 5.1 決定什麼時候喝什麼

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    recovery_items:                          # 急的放上面
      - { item: 白色藥水, hp_below: 30% }
      - { item: 黃色藥水, hp_below: 55% }
      - { item: 紅色藥水, hp_below: 75% }
      - { item: 藍色藥水, sp_below: 20%, cooldown_sec: 1 }
    items:
      each:                                  # 自己決定帶幾瓶
        白色藥水: { keep: 20 }               # 只從倉庫拿，不買
        黃色藥水: { buy_to: 30 }
        紅色藥水: { min: 10, buy_to: 80 }    # 少於 10 瓶就回城
        藍色藥水: { keep: 10 }
```

HP 60% 時三條只有紅色符合，就喝紅色；50% 時黃色也符合，因為排在前面，先喝黃色。

不想管瓶數就拿掉整段 `items`，它會從你列的這幾種挑划算的買。

只想改其中幾種，用 `auto_use`，沒寫到的藥水照內建喝：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    auto_use:
      - { hp_below: 30%, use: 白色藥水 }
      - { hp_below: 75%, use: [肉, 紅色藥水] }   # 先吃肉，沒有肉才喝紅色藥水
      - { never_use: 黃色藥水 }
```

### 5.2 讓輔助狀態一直掛著

```yaml
plans:
  我的方案:
    character: { name: 小服 }
    route: cmd_fild04
    buffs:                                   # 由上往下檢查，少了就補
      - { skill: 加速術, use_learned_max: true, sp_above: 30%, when_status_missing: [加速術] }
      - { skill: 天使之賜福, use_learned_max: true, sp_above: 30%, when_status_missing: [天使之賜福] }
```

`when_status_missing` 是「身上沒有這個狀態才用」。內建的打法已經會補自己職業的狀態，你寫了 `buffs` 就整份換成你的，所以想留的也要一起寫。打法檔裡原本有哪些，看 `範本` 資料夾裡同職業的檔案。

加速藥水不用寫，會自己買、自己喝。

用 `auto_use` 寫就不用整份抄，內建的其他技能都還在：

```yaml
plans:
  我的方案:
    character: { name: 小服 }
    route: cmd_fild04
    includes: [jobs/acolyte_support.yaml]
    auto_use:
      - { missing: 加速術, cast: 加速術, sp_above: 50% }   # SP 夠才補
      - { missing: 加速藥水, use: 集中藥水, only_when_fighting: true }   # 只喝便宜的這種
      - { never_cast: 天使之賜福 }
```

道具也能補狀態。連用兩次都看不到效果，會停 30 分鐘不用，免得一直浪費。

### 5.3 中毒、沉默時自己解掉

```yaml
plans:
  我的方案:
    character: { name: 小服 }
    route: cmd_fild04
    status_cure_skills:                      # 用技能解
      - { skill: 治療術, use_learned_max: true, when_status_active: [黑暗, 混亂] }
    recovery_items:                          # 用道具解。沉默時不能放技能，只能靠它
      - { item: 白色藥水, hp_below: 40% }
      - { item: 紅色藥水, hp_below: 70% }
      - { item: 綠色藥水, when_status_active: [中毒, 沉默, 黑暗], cooldown_sec: 1 }
    items:
      each:
        綠色藥水: { keep: 15, buy_to: 15 }
```

可以寫的狀態有 石化、冰凍、昏迷、睡眠、中毒、詛咒、沉默、混亂、黑暗、出血。沒有自己寫 `recovery_items` 的人，內建就會用綠色藥水解中毒、沉默和黑暗。

用 `auto_use` 寫：

```yaml
plans:
  我的方案:
    character: { name: 小服 }
    route: cmd_fild04
    auto_use:
      - { status: [黑暗, 混亂], cast: 治療術 }
      - { status: [中毒, 沉默, 黑暗], use: 綠色藥水 }
```

### 撿到的食物

撿到的食物會先吃掉，吃完才喝買來的藥水，不用寫任何設定。補太少的，或賣掉比較划算的，回城時賣掉。不想吃某幾種，或整個關掉：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    items:
      potions:
        never_eat: [蜂膠, 草莓]     # 這幾種撿到也不吃
        sp_zeny: [10, 10]           # 補 1 SP 算值多少 Zeny：[靠法術的, 也會普攻的]。寫越大吃得越多
        # eat_found: false          # 拿掉前面的 #，就都不吃
```

### 5.4 在一張地圖打寶好幾個小時

```yaml
plans:
  打寶:
    character: { name: 小明 }
    route: 單地圖打寶             # 不轉職、不接任務，撿到的該留的存倉，其他賣掉
    goal: { max_minutes: 480 }    # 八小時後回城停下。不想停就拿掉這一行
```

想自己選地圖，把 `route` 換成 `{ map: cmd_fild04, aim: 打寶 }`。每張地圖實測一小時賺多少，看[12c 單地圖打寶、存錢、收集材料](12c-steady-farming.md)。

### 5.5 存到一筆錢就停

```yaml
plans:
  存錢:
    character: { name: 小明 }
    route: 單地圖打寶
    goal: { zeny: 1000000 }
```

畫面上「進度」會寫現在多少。錢是回城賣東西才進來的，幾十分鐘不動是正常的。

### 5.6 收集某樣東西

```yaml
plans:
  收集:
    character: { name: 小明 }
    route: ve_fild03                            # 會掉那樣東西的地圖
    exp_quests: false
    goal: { stock: { "燃燒的心臟 #7097": 100 } }  # 總共要有 100 個，倉庫裡的也算
```

想算「這一趟撿到幾個」，把 `stock` 換成 `collect_items`。它每次重開都從 0 算起。

### 5.7 某樣東西絕對不要賣

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    items:
      each:
        珍珠: store               # 存倉
        海獺的皮革: store
        "@equipment": store       # 裝備也不賣，全部存倉
```

想一直帶在身上就寫 `keep`。

### 5.8 某樣東西全部賣掉

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: pay_dun00
    items:
      each:
        白寶石: sell
        "藍寶石 #726": sell
        神之金屬原石: sell        # 平常會存倉的也可以賣
```

連沒提到的東西都要賣，加一行 `"@others": sell`；卡片、有精煉或插卡的裝備還是不會賣。

補給類的東西，例如蒼蠅翅膀，寫 `sell` 就會全部賣掉，也不再買。

倉庫裡原本就有的也會一起處理：回城時，要賣的東西整疊值 1,000 Zeny 以上就領出來賣，裝備和卡片不動。倉庫的東西想自己管，就關掉：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: pay_dun00
    items:
      clear_storage: false
      each:
        白寶石: sell
```

### 5.9 用自己準備的箭

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: cmd_fild04
    combat: { auto_ammo: [銀箭矢, 箭矢] }                 # 先用銀箭矢，沒有了用一般的
    items:
      each:
        銀箭矢: { keep: 2000 }                            # 從倉庫拿 2000，不買
        箭矢: { min: 200, buy_to: 1000 }                  # 備用的，少於 200 回城
        風靈箭矢: { min: 0, keep: 0, buy_to: 0 }          # 這張地圖原本會買的，不要買
```

先把自己的箭放進倉庫或背包。每張地圖預設買的箭不一樣，開始後看「物品」那一頁的補給就知道是哪一種，把最後一行換成它。

自己準備的箭不要寫 `min`，不然倉庫用完後會一直想回城補。

弓箭手、獵人這一系會學「製作箭矢」，用撿到的材料做箭，不夠的才買。這是預設，不用寫。不想要就關掉：

```yaml
plans:
  我的方案:
    character: { name: 小弓 }
    route: cmd_fild04
    items:
      craft_arrows: { enabled: false }
```

學技能要先到四張地圖收集材料，大約四十分鐘。`route: 自動` 會自己去；像上面這樣指定地圖時不會離開去收集，等背包和倉庫湊齊了才去學。

鍊金術師這一系學了「配藥」，會用撿到的藥草做藍色、白色藥水拿去賣。這也是預設。想把藥草留著自己吃就關掉：

```yaml
plans:
  我的方案:
    character: { name: 小鍊 }
    items:
      craft: { brew: false }
```

其他職業撿到的藍色藥草也不會賣掉。存夠做 10 瓶的份，程式會去艾爾貝塔請老藥劑師換成藍色藥水，一瓶賣 2,500 Zeny。不想讓它跑這一趟：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    items:
      craft: { old_pharmacist: false }
```

### 5.10 不要用蒼蠅翅膀

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    teleport_search: { enabled: false }                       # 找不到怪就用走的
    items:
      each:
        蒼蠅翅膀: sell                                        # 不買，撿到的賣掉
```

這樣危險時也沒有翅膀可以逃，有學瞬間移動的除外。只想省一點，留著逃命用的，寫成 `teleport_search: { use_wings: false }`，再把翅膀那行改成 `{ keep: 10, buy_to: 10 }`。

### 5.11 練到某個等級就停

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    goal: { base_level: 60 }      # Job 等級寫 job_level
```

### 5.12 少回城幾次

```yaml hint
plans:
  我的方案:
    character: { name: 小弓 }
    route: cmd_fild04
    town_service: { return_weight_pct: 85, resume_weight_pct: 50 }   # 滿一點才回，出門輕一點
    items:
      potions: { weight_pct: 25 }                      # 藥水少帶，空出來裝戰利品
      each:
        箭矢: { min: 100, buy_to: 2500 }               # 一次帶多一點
        粘稠液體: skip                                 # 賣不了多少的不撿
```

```text
負重 70% 以上 HP 和 SP 不會自然回復
```

這是提醒，不影響使用。打得很輕鬆、不靠自然回復的角色才適合。`return_weight_pct` 最多寫 89，90 就不能攻擊了。

剛出門就快一半重，是補給帶太多。第一趟本來就會少帶一點箭，還要再輕就改這幾行：

```yaml
items:
  light_bag: { fly_wings_pct: 3, other_arrows: 100 }   # 翅膀最多占負重 3%，別種箭各 100 支
  potions: { first_trip_hp_times: 8 }                  # 第一趟的藥水補得到最大 HP 的 8 倍，平常是 12
  route_supplies: { arrows: 800, fly_wings: 30 }       # 照路線練功時，箭帶 800 支、翅膀帶 30 個
  gear: { sell_eden_gear: true }                       # 伊甸園的裝備用完就賣掉，本來就是這樣
```

先看它是為了什麼回城。畫面上寫「找怪的蒼蠅翅膀用完了」的話，少帶東西沒有用，要把 `fly_wings_pct` 調高，預設是 10，可以試 15。

### 5.13 換更好的裝備

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: cmd_fild04
    items:
      gear: { enabled: true, zeny_pct: 80, per_trip: 2 }   # 多出來的錢拿八成買，一趟最多兩件
      each:
        "@equipment": store                                # 換下來的先存著，不要賣
```

它只會買城裡商店有的，撿到更好的也會換上。飾品要自己穿，你自己插了卡或有附加能力的不會被換掉。各等級該換什麼看[128](128-equipment.md)。

身上的武器和防具會自動精煉到安全值，撿到的便宜卡片也會插上去。要改就寫：

```yaml
plans:
  我的方案:
    items:
      refine: { weapon: safe, armour: 0 }                  # 武器精煉到安全值，防具不精煉
      cards: { prefer: [海葵卡片], never: [白蟻卡片] }      # 多插海葵，不要插白蟻
```

會插哪些卡片看 `範本/卡片清單.txt`，要花多少錢、怎麼衝過安全值看[12i](12i-refining-and-cards.md)。

### 5.14 找朋友一起組隊

隊長是真人，或只想跟著某個人走，用 `party_follow`：

```yaml
plans:
  跟隊長:
    character: { name: 小服 }
    includes: [jobs/acolyte_support.yaml]     # 服事、祭司的輔助打法
    party_follow:
      enabled: true
      leader_name: 朋友的角色                 # 要和遊戲裡一模一樣
      distance_range: [3, 6]
```

要先在遊戲裡組好隊。全部的角色都由 ro-agent 操作時，用[§6.8](#68-兩人以上自動組隊)的寫法比較省事。

### 5.15 太難就換地圖，沒錢就先去賺

程式本來就會這樣做，不寫也行。想讓它撐久一點，或早一點去賺錢時才改：

```yaml
leave_map:
  deaths: 2                       # 照路線練時，同一張地圖倒下兩次才退回前一張
  deaths_on_my_map: 5             # 自己指定的地圖，一小時內倒下五次才先去別的地方
  levels_before_return: 1         # 離開以後升一級就再去試
  most_deaths_an_hour: 4          # 估計一小時會死超過四次的圖才先不去
when_poor:
  below_zeny: 5000                # 錢加上要賣的東西不到 5,000，就先去好賺的地方
  until_zeny: 80000               # 存到 8 萬才回來

plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
```

裝備或 HP 還撐不住下一張圖時，它會先留在前一張，並說明原因；想直接去闖就寫 `most_deaths_an_hour: 0`。倒下幾次都不想換，兩個 `deaths` 都寫 0。藥水喝太快或一直虧錢還是會換，也不要的話，再加上 `potions_last_min: 0` 和 `money_lasts_min: 0`。

### 5.16 只接划算的討伐任務

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    exp_quests:
      better_by_pct: 30           # 經驗要比自己打怪多三成才接
      max_min: 45                 # 估計超過 45 分鐘打不完就放棄
```

全部都接或都不接，寫 `exp_quests: true` 或 `false` 就好。

伊甸園的裝備課程是另一個開關。只拿裝備，不解看板：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    eden_quests:
      enabled: true
      lessons: false              # 不做教學
      boards: off                 # 不解看板和每日任務
      never: [高階訓練 克魔島]     # 這一門不上
```

全部都做就寫 `eden_quests: true`。任務名稱從 `範本` 資料夾的 `伊甸園任務.txt` 抄。

各章的劇情也有一個開關。做完會打開高等級的地圖和每日任務：

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    exp_quests: true              # 劇情打開的每日討伐
    story_quests:
      chapters: [EP14.3 夢羅克]
      max_deaths: 2               # 同一段倒下兩次就先放著
```

全部照預設就寫 `story_quests: true`。只做某幾章寫 `chapters`，自己手動做過的章寫在 `done`，名稱從 `劇情任務.txt` 抄。

### 5.17 半夜休息，週末多睡一點

```yaml
break_schedule:
  - { start: "01:00", end: "07:00", days: [一, 二, 三, 四, 五] }
  - { start: "03:00", end: "10:00", days: [六, 日] }      # 沒寫 days 就是每天

plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
```

休息到隔天早上的，算開始的那一天。

### 5.18 倉庫滿了就停下來

```yaml
plans:
  我的方案:
    character: { name: 小明 }
    route: 自動
    safety: { on_storage_full: pause }    # 開著倉庫等你清。沒寫是帶著東西繼續練
```

## 6. 完整範本

整塊複製，改標著「←」的地方。`範本` 資料夾裡還有更多，每個職業都有一份。

### 6.1 近戰

給劍士、盜賊、商人、武道家、拳聖。Base 12 以上可以用。

```yaml
plans:
  近戰練功:
    character: { name: 小劍 }                   # ← 角色名稱
    route:                                      # 由低到高，等級到了換下一張
      - { map: pay_fild02, levels: [12, 20] }
      - { map: pay_dun00, levels: [20, 75] }
      - { map: cmd_fild04, levels: [75, 200] }  # 全身 +4 再來比較穩，裝備差就把 75 改大
      - { map: yuno_fild02, levels: [200, 999] }
    exp_quests: false
    goal: { max_minutes: 0, base_level: 0 }     # ← 想停的條件，0＝不停
    teleport_auto: { hp_below: 25% }            # 貼身打，早一點逃
    items:
      potions: { weight_pct: 35 }               # 補血藥水最多占負重 35%
      gear: { zeny_pct: 50 }                    # 多的錢拿一半買裝備
      each:
        蝴蝶翅膀: { min: 1, buy_to: 3 }
        土靈原石: sell                          # ← 想留著做武器就改成 store
        "@equipment": sell
        "@others": store
```

### 6.2 弓箭

給弓箭手、獵人、詩人、舞孃。

```yaml
plans:
  弓箭練功:
    character: { name: 小弓 }                   # ← 角色名稱
    route:
      - { map: pay_fild02, levels: [12, 20] }
      - { map: pay_dun00, levels: [20, 75] }
      - { map: cmd_fild04, levels: [75, 200] }
      - { map: yuno_fild02, levels: [200, 999] }
    exp_quests: false
    goal: { max_minutes: 0, base_level: 0 }     # ← 想停的條件，0＝不停
    combat:
      preferred_distance: 6                     # 和怪保持 6 格
      max_distance: 9                           # 9 格內就開打
      kite_when_closer_than: 3                  # 走到 3 格內就後退
    items:
      each:
        箭矢: { min: 200, buy_to: 1500 }        # 打哪種怪該用的屬性箭會另外買
        蝴蝶翅膀: { min: 1, buy_to: 3 }
        土靈原石: sell                          # ← 想留著就改成 store
        "@equipment": sell
        "@others": store
```

### 6.3 魔法

給魔法師、巫師、賢者。學會哪些攻擊法術就用哪些，不用自己排。

```yaml
plans:
  魔法練功:
    character: { name: 小法 }                   # ← 角色名稱
    route:
      - { map: pay_fild02, levels: [12, 20] }
      - { map: pay_dun00, levels: [20, 75] }
      - { map: cmd_fild04, levels: [75, 130] }
      - { map: yuno_fild06, levels: [130, 999] }
    exp_quests: false
    goal: { max_minutes: 0, base_level: 0 }     # ← 想停的條件，0＝不停
    sit_auto: { sp_enter: 20%, sp_exit: 60% }   # SP 低於兩成就坐，回到六成起來。想坐久一點就改大
    town_service: { return_weight_pct: 65 }     # 太重不會自然回 SP，早點回城
    items:
      boosts: { enabled: true }                 # 60 級起自動買藍色糖漿補 SP
      each:
        蝴蝶翅膀: { min: 1, buy_to: 3 }
        土靈原石: sell                          # ← 想留著就改成 store
        "@equipment": sell
        "@others": store
```

### 6.4 一直待在一張地圖

所有職業都能用。

```yaml
plans:
  守著一張地圖:
    character: { name: 小明 }         # ← 角色名稱
    route: { map: pay_dun00, aim: 打寶 }    # ← 地圖和目的。適合的等級看 範本 的「練功路線.txt」最下面
    goal:
      max_minutes: 0                  # ← 想練幾分鐘，0＝不停
      max_deaths: 0                   # ← 倒下幾次就停，0＝不停
    items:
      each:
        白寶石: sell                  # ← 這張地圖掉的寶石，要留就改成 store
        "@equipment": sell
```

### 6.5 一路換地圖衝等級

從初學者開始，自己配點、自己轉職。用不著一張一張排，交給 `自動`。

```yaml
plans:
  衝等級:
    character:
      name: 小弓                      # ← 角色名稱
      create_if_missing: true         # 帳號裡沒有這個角色就幫你建立
    route: 自動                       # ← 想自己排，換成 [pay_fild02, pay_dun00, mjolnir_08] 這種清單
    build: 自動                       # ← 流派，不能反悔。不要就寫 ""
    job_change: 獵人                  # ← 最後想當的職業，不能反悔
    exp_quests: true                  # 70 級起順路接討伐任務
    items:
      sell_others_below_zeny: 30000   # 錢少的時候普通材料也賣
      each:
        蝴蝶翅膀: { min: 1, buy_to: 3 }
        "@equipment": sell
        "@others": store              # 轉職任務要的材料會自己留著
```

### 6.6 存錢

```yaml
plans:
  存錢:
    character: { name: 小明 }                   # ← 角色名稱
    route: 單地圖打寶                           # ← 也可以換成 6.1 到 6.3 的清單，自己訂幾級換
    goal:
      zeny: 1285000                             # ← 存到多少。這是轉生要的錢
      then: ""                                  # ← 存到後接著用的方案。空白＝停下
    items:
      gear: { zeny_pct: 0 }                     # 只換撿到的裝備，不花錢買
      each:
        土靈原石: sell
        "@equipment": sell
```

### 6.7 收集材料

```yaml
plans:
  收集材料:
    character: { name: 小明 }                   # ← 角色名稱
    route: cmd_fild09                           # ← 會掉那樣東西的地圖
    exp_quests: false
    goal:
      stock: { 火靈礦石: 3 }                    # ← 要什麼、總共幾個。寫好幾樣就全部湊齊才停
      then: ""                                  # ← 湊齊後接著用的方案。空白＝停下
    items:
      gear: { goals: false }                    # 先不去拿裝備清單上的東西
      each:
        "@equipment": sell                      # 賣掉補貼藥水錢
        "@others": store
```

`stock` 裡的東西不用在 `each` 再寫一次，一定會撿、會存倉、不會賣。轉職常用的材料要去哪張地圖、打多久，`範本` 的 `收集材料.yaml` 開頭有一張表。[12c §5](12c-steady-farming.md#5-收集材料)寫得更詳細。

要藥草的話，用 `範本` 的 `採藥草.yaml`，只要改數量。平常不打草，`stock` 寫了哪種藥草，才會去打掉那種藥草的草：

```yaml
plans:
  採藥草:
    character: { name: 小鍊 }                   # ← 角色名稱
    route: treasure_n2                          # 依斯魯得島 遇難船 2樓
    exp_quests: false
    goal:
      stock: { 藍色藥草: 70, 白色藥草: 70 }     # ← 要幾個
      then: ""                                  # ← 湊齊後接著用的方案。空白＝停下
    monsters: { default_policy: retaliate }     # 別的怪被打才還手
    items: { gear: { goals: false } }           # 先不去拿裝備清單上的東西
```

遇難船隔成六間，房間之間沒有路，這個方案會自己用蒼蠅翅膀換房間。

### 6.8 兩人以上自動組隊

全部的角色都由 ro-agent 操作，在同一台電腦開好幾個。隊長用劍士系最合適。

```yaml
party:                                # 寫在最外層，每個角色看到的都一樣
  name: 我的小隊                      # ← 最多 7 個中文字
  leader: 小劍                        # ← 隊長
  members: [小服, 小弓]               # ← 其他人

build: 自動                           # 不能反悔。不要就寫 ""

plans:
  隊長:
    account: { user: "帳號一", password: "密碼一" }   # ← 每個角色要在不同的帳號
    character: { name: 小劍 }
    route: 自動                       # 組隊時的地圖由隊長選
  補師:
    account: { user: "帳號二", password: "密碼二" }   # ←
    character: { name: 小服 }
  輸出:
    account: { user: "帳號三", password: "密碼三" }   # ←
    character: { name: 小弓 }
```

等級差超過 15 級，伺服器就不平分經驗，差太多的人會先離隊自己練。幾個人最好、誰做什麼，`範本` 的 `自動組隊.yaml` 開頭有寫。[12b](12b-party.md)寫得更詳細。

## 7. 跟想的不一樣時

### 先看哪一頁

ro-agent 的視窗有五頁，按 1 到 5 切換：

| 頁 | 看什麼 |
| --- | --- |
| 總覽 | 正在做什麼、為什麼；接下來要練到哪裡、存多少錢；經驗、錢和補給 |
| 紀錄 | 發生過的事。平常只列重要的，按「全部」看每一步 |
| 物品 | 背包裡每樣東西下次回城會怎樣，還有原因 |
| 設定 | 正在用哪個方案、每一項的值寫在哪個檔案第幾行。喝水、放技能的規則寫成一句話，例如「HP 低於 55% → 用白色藥水」。改完按 F4 會列出改了什麼、哪裡寫錯 |
| 詳情 | 這一刻不做哪些事、為什麼不做。找問題用，平常不用看 |

「為什麼我寫的沒有作用」看設定頁最快。找到那一項，後面如果不是你寫的那一行，就是被別的地方蓋過去了，或者那一段貼錯位置。篩選選「你寫的」，沒有列出來的就是程式沒讀到。

### 物品頁怎麼看

每樣東西有數量、會怎樣、為什麼。「移走／全部」例如 `30／50`，是 50 個裡面移走 30 個。

| 為什麼 | 意思，和想改的話要寫什麼 |
| --- | --- |
| 設定為可以賣 | 你寫了 `sell`，或地圖的清單有它。不想賣就寫 `store` |
| 不在可賣清單 | 沒有人說要賣，所以存倉。要賣就寫 `sell` |
| 卡片一律不賣 | 寫 `sell` 也一樣，要賣請自己動手 |
| 有精煉、插卡、附加能力、綁定或租用，不賣 | 同上 |
| 補給和優先撿的東西，沒有寫要賣（sell）就不賣 | 要賣就在 `each` 寫 `sell` |
| 補血藥水留著喝 | 自動挑藥水時算進去了。不想帶就把它寫進 `each` |
| 任務要用，不賣 | 劇情或伊甸園任務還要交的，自動留著 |
| 轉職任務要用，不賣 | 之後的轉職會用到，自動留著 |
| 技能任務要用，不賣 | 之後要學的技能得先做任務，材料先留著 |
| 裝備清單要的東西用它做，不賣 | 裝備清單裡有一件要用它做、換或精煉。不要那件裝備，就從清單拿掉 |
| 要存到目標數量（stock）的，不賣 | 你在 `stock` 寫了它 |
| 比身上的好，要換上 | 下一輪就會穿上，見[§5.13](#513-換更好的裝備) |
| 沒穿的裝備設定為不賣 | 多的裝備存倉，要賣就寫 `sell` |
| 種類不明或未鑑定，不賣 | 鑑定後會重新判斷 |
| 超過要帶的 N 個 | 多出來的部分。N 是 `keep` 的數字 |
| 補給，要帶 N 個 | 正常的補給 |
| 設定裡會用到 | 喝水、換裝的規則提到它，留在身上 |
| 商店不收 | 試過了，改成存倉 |
| 綁定的東西，留在身上 | 綁定的東西不能賣也不能存 |
| 這趟被拒絕 | 後面寫著原因，下次回城再試一次 |
| 你鎖定的東西 | 在遊戲裡鎖定的，不會動 |
| 要存倉，但沒有開自動存倉 | 方案沒有 `route` 也沒有 `home`，補上其中一個 |

### 常見問題

| 狀況 | 怎麼辦 |
| --- | --- |
| 改了沒反應 | 看畫面上方有沒有「設定有誤，沿用舊版」。沒有的話，確定有存檔、改的是正在用的那個方案 |
| 檢查說正確，進遊戲卻說找不到物品 | 名字打錯。照它列出的相近名字改，見[§1](#不進遊戲先檢查) |
| 只有一張地圖卻跑去別的地方 | 錢快花光、藥水喝太快或一小時倒下三次，先去賺錢，之後會回來。換一張簡單的地圖，或先換裝備。條件可以改，見§5.15 |
| 一直回城 | 看總覽的補給，紅色的那一樣低於 `min` 又補不到。把 `min` 改小，或放一些到倉庫 |
| 不肯買東西 | 看 `spending` 的三個數字、身上的錢，還有這座城有沒有賣。太貴會跳過，見 `max_price` |
| 不肯賣某樣東西 | 看物品頁的「為什麼」 |
| 受傷的怪站在旁邊卻不打 | 不知道是誰打傷的，怕搶到別人的怪。寫 `kill_steal: true`，見§4.5 |
| 滿地東西不撿 | 背包越滿越挑，又重又便宜的會留著。每樣都要撿，在 `items` 寫 `pickup: { by_worth: false }`；只要某一樣，加進 `priority_items` |
| 不放技能，只用普攻 | SP 不夠、還沒學會，或你寫的 `attack_skills` 條件太嚴。先把整段拿掉試試 |
| 沒有自動配點 | 寫 `build: 自動`。`deny` 裡有沒有 `分配素質點數`、`分配技能點數` 也看一下 |
| 想讓它停手 | 按 F2 暫停、F3 停止。直接動滑鼠鍵盤也會讓開，30 秒沒動又會自己繼續 |
| 改壞了救不回來 | 那個方案整段刪掉，從 `範本` 重抄一份。帳號和其他方案不受影響 |

還是不懂時，把方案砍到只剩 `character` 和 `route` 兩行，確定能跑，再一次加回一段。

## 8. 全部的章節

`設定.yaml` 能寫的不只這些。每一項的意思和預設值列在 `範本` 資料夾的 `全部選項.yaml`，用記事本打開，按 Ctrl+F 找名稱，把要改的那幾行抄過來。說明開頭寫 `〔微調〕` 的平常不用看，最後一章「舊寫法」只是讓以前的檔案還能用。程式不會讀那個檔案，改它沒有用。給開發者看的完整規格是[265 設定檔規格](../../2-dev/26-agent/265-agent-control-files.md)。

| 章節（和全部選項.yaml 的標題一樣） | 裡面有什麼 | 這篇哪裡有教 |
| --- | --- | --- |
| 遊戲和帳號 | `start`、`client`、`server`、`game_args`、`auto_reload`、`account` | [§3](#3-設定yaml-長什麼樣子) |
| 可以做什麼、花多少 | `ask_in_game`、`deny`、`spending` | §3、§4.10 |
| 角色和目標 | `mode`、`character`、`goal`、`break_schedule`（休息時段）、`job_change`、`route`、`exp_quests`、`eden_quests`（伊甸園）、`story_quests`（各章劇情）、`job_quests`（轉職任務）、`build`、`growth_plan`、`styles`（流派的地圖、配點、裝備）、`quest_goals` | §4.1 到 §4.3、§4.10、§4.11、§5.16、§5.17 |
| 在哪裡打、打什麼 | `kill_steal`（搶怪）、`lock_map`、`fallback_areas`、`teleport_search`、`monsters`、`loot`、`leave_map` | §4.5、§4.9、§5.15 |
| 保命 | `auto_use`、`auto_use_defaults`、`recovery_items`、`sit_auto`、`teleport_auto`、`safety` | §4.7、§4.10、§5.1、§5.3、§5.18 |
| 回城、買賣和物品 | `home`、`town_service`、`when_poor`、`items` | §4.4、§4.8、§4.9、§5.15 |
| 職業打法 | `includes`、`combat`、`buffs`、`status_cure_skills`、`party_skills`、`combo_skills`、`attack_skills`、`equip_rules`、`mount_and_mech` | §4.6、§5.2 |
| 隊伍和夥伴 | `party`、`party_follow`、`companions`（寵物、生命體、傭兵） | §4.12、§5.14 |
| 首領戰 | `encounter`、`danger_casts`、`summon_rules` | 直接用 `範本` 的方案 |
| 其他 | `server_features`、`timeouts` | 平常不用改 |
| 舊寫法 | 以前的檔案裡會有的寫法，還能用 | 新的設定不用寫 |

[回 12 用 ro-agent 練功](README.md)
