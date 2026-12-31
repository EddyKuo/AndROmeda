# AndROmeda 仙女座：開源的仙境傳說（RO）客戶端與伺服器

AndROmeda（仙女座）是非官方的 Ragnarok Online 專案，包含：

- **`ro_client`**：C++20、SDL3、OpenGL 寫的遊戲客戶端，讀 twRO（台灣仙境傳說）的遊戲資源，介面和 NPC 對話都是繁體中文。
- **`ro_server`**：C#（.NET 10）寫的伺服器，資料存 PostgreSQL，還在開發中。
- **`ro_city`**：把城市、野外和迷宮換成 3D 模型的繪圖函式庫，附 Blender 建模腳本、匯出工具和檢視器。
- **`ro-agent`**：自動遊玩程式，會自己打怪撿物、回城買賣、換地圖和轉職，規則寫在一個 YAML 檔裡。
- **`ro_studio`**：遊戲資源瀏覽器，可以試穿紙娃娃、匯出 PNG。

client 也可以連自己架的 [rAthena](https://github.com/rathena/rathena)（PACKETVER 20260219）。除了原版的玩法，另外加了 GPS 自動尋路、HD-2D 畫面效果、AI 放大的 HD 材質，還有一套讓程式自動操作 client 的測試介面。名字取自仙女座：「仙女」呼應「仙境傳說」，英文名中間藏著 RO。

![在 3D 重製的普隆德拉裡玩](docs/images/play_prontera.jpg)

| 原版 2.5D 地圖 | 3D 重製地圖，晚上的吉芬 |
| --- | --- |
| ![遊戲主畫面](docs/images/hud.jpg) | ![晚上的吉芬](docs/images/play_geffen.jpg) |

> **這是愛好者專案，不是官方產品。** Ragnarok Online 是 Gravity Co., Ltd. 的商標，本專案和 Gravity、twRO 營運商都沒有關係。repo 裡沒有任何遊戲資源（GRF、圖片、音效），要自己從官方下載 twRO。本專案只連自己架的伺服器，**不能也不該拿去連官方伺服器**。截圖裡的遊戲畫面 © Gravity Co., Ltd. & Lee MyoungJin (studio DTDS)。

**想玩**：[最快的開始方式](#最快的開始方式) · [安裝與建置](#安裝與建置) · [使用方法](#使用方法) · [自動遊玩 ro-agent](#自動遊玩-ro-agent) · [畫面與特效](#畫面與特效的改進) · [3D 重製地圖](#3d-重製地圖)

**找文件**：[文件總索引](docs/README.md) · [從研究到執行檔](docs/2-dev/202-from-research-to-programs.md) · [建出全部執行檔](docs/2-dev/25-programs/251-programs-overview-and-build.md) · [命令列參數](docs/1-guide/108-command-line-reference.md) · [每支程式的設計](docs/2-dev/README.md#25-程式設計文件)

**想開發**：[程式碼對照：功能寫在哪裡](#程式碼對照功能寫在哪裡) · [開發文件](#開發) · [新增劇情](#新增劇情) · [劇情參考的網站](#劇情參考的網站) · [參考的專案](#參考的專案) · [參與翻譯](#參與翻譯) · [授權](#授權)

## 最快的開始方式

| 想做的事 | 需要 | 步驟 |
| --- | --- | --- |
| 只逛地圖、看資源 | twRO 資源 | [安裝](#安裝與建置) 1～3，執行 `dist/ro_client.exe --map prontera` |
| 看 3D 重製地圖 | 再加 Blender 5.3 | 安裝 1～3，再照 [3D 重製地圖](#3d-重製地圖) 自己建出來 |
| 在自己電腦上玩 | 再加 Docker Desktop | 安裝 1～5，用 rAthena |
| 試 C# 伺服器、自己寫劇情 | 再加 .NET SDK 10 | 安裝 1～3，再看 [自研伺服器](#自研伺服器-ro_server) |
| 讓角色自己練功、打寶 | 先能用 `ro_server` 玩 | 看 [自動遊玩 ro-agent](#自動遊玩-ro-agent) |

每次要玩時只要做兩件事：啟動伺服器、打開 client。用 ro-agent 時它會自己打開 client。

## 和原版 twRO 的差異

| 項目 | 本專案 | 原版 twRO |
| --- | --- | --- |
| 引擎 | C++20：`ro_core` 處理 GRF、SPR／ACT、RSW／GND／RSM、GR2 和封包；`ro_client` 用 SDL3＋OpenGL；`ro_studio` 用 Qt 6 | Gravity 的 Ragexe |
| 伺服器 | 自己架的 rAthena（repo 附 Docker Compose 設定），或本專案的 C# 伺服器 `ro_server`（開發中） | 官方伺服器 |
| 封包 | PACKETVER 20260219 Main，不做封包混淆，長度表從 rAthena 標頭產生（1,309 筆） | 跟著 exe 的版本 |
| 資料 | 讀你自己的 twRO GRF，再加上從裡面產生的資料表 | 安裝包內建 |
| 中文 | rAthena 送來的是英文，client 查表換成中文：怪物、NPC、地圖、物品、技能和對話都有，伺服器載入的 449 個 NPC 腳本都翻完了 | 伺服器直接送中文 |
| 平台 | Windows；Linux 可以建置 | Windows |

**原版沒有、本專案加的：**

| 功能 | 說明 |
| --- | --- |
| GPS 自動尋路 | 選好目的地，角色自己走過去，需要時找卡普拉付費傳送，也會坐船、找伊甸園傳送師和朱諾的飛空艇宣傳人員；迷宮裡會走同一張地圖的傳點，也知道地圖裡哪幾塊彼此走不到 |
| 指令按鈕 | 小地圖旁的「指令」按鈕，6 類、50 個 `/` 指令，點一下就送出或填進聊天框 |
| HD-2D 畫面 | 暗角、冷暖色調、多層光暈、景深、光塵、陽光束、平滑鏡頭、NPC 對話特寫，Alt+F11 一鍵切換 |
| HD 材質包 | 用 AI 把地圖材質放大 2～4 倍，在自己電腦上產生，遊戲中可以即時開關 |
| 3D 重製地圖 | 城市、野外、迷宮和室內換成 3D 模型，有日夜、天氣、影子和夜晚的燈光，`/city` 開關。地圖檔要在自己電腦上建，見 [3D 重製地圖](#3d-重製地圖) |
| 超取樣（SSAA） | 地圖、角色和特效用 1.5、2 或 3 倍解析度畫，再縮回視窗大小，邊緣比較平滑 |
| 視窗外觀 | 8 種彩色光框（也可以關掉）、統一的關閉鈕、可調不透明度、跟著 Windows 顯示縮放 |
| 冷卻扇形 | 技能冷卻、施放延遲、物品冷卻都畫在快捷列上 |
| 快捷列可以拖曳 | 位置會記住 |
| 人物平滑 | 角色、NPC、魔物的邊緣可以切換成平滑或原本的像素，Alt+F10 或 `/smooth` |
| 魔物屬性圖示 | 魔物名字旁邊標出屬性和屬性等級，Alt+F9 或 `/element` 開關。見[說明](docs/3-features/33-ui/339-mob-elements.md) |
| 小地圖標記 | 顯示 NPC 和傳送點，連 `ro_server` 時也標出同地圖的 MVP 和小王 |
| 查掉落物 | 大地圖列出每種魔物掉什麼、機率多少；打 `/drops 物品名稱` 反查哪裡的哪些魔物會掉。見[說明](docs/3-features/33-ui/336-world-map-monsters.md) |
| 離線看地圖 | `--map prontera` 不連伺服器也能逛任何一張地圖 |
| `ro_studio` | GRF 瀏覽、紙娃娃試穿、物品列表、匯出 PNG |
| 自動遊玩 | `ro-agent` 操作角色打怪、買賣、換地圖、轉職和組隊，遊戲裡有面板可以隨時暫停。見 [自動遊玩 ro-agent](#自動遊玩-ro-agent) |
| 自動測試介面 | `--control` 讓程式（或 AI 代理）讀狀態、送滑鼠鍵盤、截圖。79 個職業、1,137 個技能都用它自動施放並截圖驗證過 |

**和原版不一樣、還沒做完的：**

- 介面的行為參考 [roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy)，外觀是自己設計的，不是 twRO 的原版介面。
- 對照 roBrowserLegacy：介面元件做了 92／101 個（其餘 9 個不適用），收封包 393／563 種，送封包 263／276 種，剩下的都不適用（[覆蓋率](docs/4-status/42-coverage/421-client-coverage.md)）。
- 技能 1,137 個，實測完成 1,073 個，51 個被伺服器規則擋下（例如需要特定狀態），13 個還有問題要處理（技能測試總帳（未公開））。有些特效 twRO 本身就沒有資料。
- GPS 不會登上飛空艇、不會用分流移動器和緊急傳送，被攻擊也不會反擊。
- 環境音沒有左右聲道，地圖是同步載入，沒有錄影重播。
- client 用的 twRO 地圖和伺服器的地圖可走格不完全一樣，偶爾送出移動伺服器不理；GPS 會自己繞開，手動走的話換個點就好。
- 功能只對本機的 rAthena 和 `ro_server` 驗證過，沒有和官方 client 逐格比對。

## 自研伺服器 ro_server

`ro_server/` 是用 C#（.NET 10）寫的伺服器，login、char、map 跑在同一個程式裡，資料存在 PostgreSQL。遊戲規則以 rAthena Renewal 為準。遊戲資料和 NPC 腳本直接讀 `upstream/rathena`，協定同樣是 PACKETVER 20260219 Main，所以 `ro_client` 不用改就能連。打怪、轉職、組隊、公會、交易、商店、副本和戰場都能玩，還缺什麼見 ro_server 現況（未公開）。

目前進度（2026-12-31）：

- 一轉到四轉的技能都做了，其中一部分和 rAthena 同時開起來比對過；做不到的記成可接受的差異並寫明原因（[技能涵蓋](docs/4-status/42-coverage/423-server-skills-coverage.md)）。
- 普隆德拉、依斯魯得、吉芬、斐揚、夢羅克、艾爾貝塔六個城鎮的 NPC 腳本，自動爬行對話後語句涵蓋率 97.2%、分支 91.0%（2026-12-18 量的）。
- 和 rAthena 並排比對過封包，刻意不同的地方和還沒做的項目列在 [ro_server 和 rAthena 的差異](docs/4-status/42-coverage/426-rathena-diff.md)。
- 每個職業從初心者到四轉的流程都能自動走一遍，步驟和截圖在 [轉職總覽](docs/1-guide/11-job-change/111-job-change-basics.md)。多數四轉沒有劇情任務，找普隆德拉南門內的四轉轉職官直接轉；生命締造者的任務是本專案自己寫的。
- 商城有 2,304 件商品（服飾、租借箱、卷軸、消耗品、坐騎用韁繩），每件 1 點，清單可以自己改，見 [測試商店](docs/1-guide/105-test-shops.md) §6。
- 普隆德拉中央有 14 個免費服飾商店，twRO 的 2,181 件服飾都是 0 Zeny，見 [測試商店](docs/1-guide/105-test-shops.md) §2。
- 普隆德拉南門外有一位免費傳送師，用中文選單直接送到各城鎮、野外和迷宮，見 [使用說明](docs/1-guide/102-ro-server-quickstart.md) §10。
- 角色欄位數、起始道具、倉庫大小（最多 32,767 格）、經驗與掉寶倍率等都是設定值，不用改程式，見 [使用說明](docs/1-guide/102-ro-server-quickstart.md) §7。
- NPC 對話照 rAthena 處理：任何一步按 Esc 或關閉都會結束，死亡、重生和閒置太久也會結束，角色不會卡住不能動。
- 騎商城坐騎時不能用技能和普通攻擊，騎狼只能用狼的技能，跟 rAthena 相同。
- 商城、限量商店和輪盤任何一步失敗都整筆還原，不會只扣錢不給東西。
- 玩家做的藥水和刻過字的婚戒，名稱前面會有製作者或配偶的名字，client 的背包、交易視窗和撿到東西的提示都看得到（[哪些東西會帶名字](docs/5-research/53-server/53e-names-on-items.md)）。
- 離線擺攤和離線收購存在資料庫，伺服器重開後攤位自己開回來。
- 關機時先關掉連線，等玩家最後的動作和跨地圖交易存好，才做最後一次存檔；連接埠被占用時立刻停下並顯示原因。
- 自動測試 6,691 個，分在 7 個測試專案，都在本機跑。每個測試檔驗證什麼，見 [ro_server/tests](ro_server/tests/README.md)。

| 免費傳送師的選單 | 商城 |
| --- | --- |
| ![免費傳送師](docs/images/warper.jpg) | ![商城](docs/images/cash_shop.jpg) |

啟動方式（先做完[安裝與建置](#安裝與建置)的 1～3，另外要 .NET SDK 10.0.405 以上和 Docker Desktop）：

```powershell
cmd /c mklink /J ro_server\rathena upstream\rathena        # 只做一次
dotnet build ro_server/RoServer.slnx -c Release
docker compose -f ro_server/docker/compose.yml up -d       # PostgreSQL

$srv = 'build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe'
& $srv --migrate
& $srv --add-account myname mypass M 99                    # 帳號、密碼、性別、群組（99 是 GM）
& $srv                                                     # 啟動，Ctrl+C 存檔並結束
```

看到 `map listening on 127.0.0.1:7122` 後，另開一個視窗連線，角色在 client 裡建：

```powershell
dist/ro_client.exe --online --host 127.0.0.1 --port 7900
```

平常玩的話，把伺服器裝進 `dist/server/`，client、伺服器和 ro-agent 就都在同一個資料夾：

```powershell
python tools/package/install_server.py dist
```

更新時關掉伺服器再跑一次。你改過的設定檔，以及自己放進 `data/import/npc/`、`data/import/db/` 的檔案都會留著（[102 §11](docs/1-guide/102-ro-server-quickstart.md#111-裝進-distserver)）。

完整說明見 [ro_server 使用說明](docs/1-guide/102-ro-server-quickstart.md)，怎麼改見 [Server 開發指南](docs/2-dev/22-server/221-server-development.md)。

## 自動遊玩 ro-agent

`ro-agent` 是跟 client 分開執行的 Python 程式。它打開遊戲、登入，然後自己操作角色：打怪、撿東西、喝水、回城買賣、再出門。要去哪裡、賣什麼、留什麼、什麼時候喝藥水，都寫在一個 `設定.yaml`，存檔後一兩秒就生效。

![ro-agent 在克魔島海邊打寶，右邊是遊戲裡的面板](docs/images/agent_hunting.jpg)

> 只能用在自己架設、或明確允許自動遊玩的伺服器。

### 會做的事

| 功能 | 說明 |
| --- | --- |
| 打怪、撿物 | 照職業選打法，先打完手上這隻、撿完東西，才找下一隻。附近沒有怪時用蒼蠅翅膀找 |
| 回城整理 | 負重到門檻或補給快用完就回城：鑑定、存倉、賣、買，再傳送回練功地圖 |
| 選地圖 | 照職業和等級自己換；也可以只待一張地圖，或自己排一串 |
| 用補品和技能 | 血量多少喝什麼、少了什麼狀態就補、被圍時飛走。打到的食物先吃，水果和蜂蜜也拿來補 SP（[怎麼算](docs/1-guide/12-agent-leveling/12g-found-food.md)）。每一條都能改 |
| 存、賣、留、不撿 | 每樣東西各寫一行，也能整類一起寫，例如 `"@寶石": sell` |
| 配點 | 照流派點素質和技能，換上撿到的好裝備 |
| 精煉和裝備 | 照職業的清單買、打、換裝備，精煉和插卡；缺礦時自己去打（[說明](docs/1-guide/12-agent-leveling/12i-refining-and-cards.md)） |
| 算收入 | 每張地圖一小時大約多少經驗、多少 Zeny、有多危險，都先算好再挑（[數字和算法](docs/1-guide/15-agent-routes/152-map-yields.md)） |
| 轉職 | 自己跑一轉到四轉的任務：報名、收集材料、考試、轉職，再回去練功 |
| 討伐任務 | 順路接每天能重做的任務：朱諾怪物學會、幻影調查團、伊甸園。預設關著，在方案寫 `exp_quests: true` 打開（[說明](docs/1-guide/14-exp-quests/141-novice-and-exp-quests.md)） |
| 伊甸園裝備 | 自己加入伊甸園、上課、領不用錢的裝備並換上，也會做教學。預設關著，在方案寫 `eden_quests: true` 打開（[說明](ro_agent/README.md#做伊甸園的任務)） |
| 劇情任務 | 照等級一章一章做，打開高等級的地圖和每日任務，寫好的有 195 段。預設關著，在方案寫 `story_quests: true` 打開（[說明](ro_agent/README.md#做各章的劇情任務)） |
| 組隊 | 幾個角色自己集合、組隊、跟著隊長換圖，有坦克、輸出、補師、補助四種角色 |
| 目標 | 練到某個等級、存到一筆錢、收集夠材料，就停下或換另一個方案 |
| 倒下 | 回存檔點整補，先去較弱的地圖練，升級後再回來 |

### 開始使用

先確認自己能用 `ro_client` 登入伺服器，再做下面三步。從原始碼開始的人，要先打包一次，把 `ro-agent` 資料夾裝進 `dist/`，指令在 [打包與安裝](ro_agent/README.md#打包與安裝)；用現成資料夾玩的人不用裝 Python。

1. 點兩下 `dist/ro-agent/開始.cmd`，選「1 開始玩」。
2. 選「照職業建立」挑職業和玩法，或選一個範本，再輸入角色名稱、伺服器位址（`ro_server` 是 `127.0.0.1:7900`）和帳號密碼。
3. 遊戲會自己打開、登入、開始。之後再點兩下，選同一個方案就好。

![開始選單](docs/images/agent_menu.png)

想連選單都跳過，在 `設定.yaml` 的 `start` 寫上方案名稱。帳號密碼沒有加密，存在同一個檔案裡，檔案只有你的 Windows 帳號讀得到；要把資料夾給別人時記得清掉。

### 選哪個範本

| 範本 | 適合 |
| --- | --- |
| 照職業建立 | 二十種四轉職業都有寫好的腳本。可以從初學者一路練到四轉，也可以只在一張地圖練功或打寶（[怎麼選](docs/1-guide/12-agent-leveling/12j-careers-and-one-map.md)） |
| 單地圖打寶 | 掛著賺錢、存材料。會照你的打法挑地圖，等級到了換下一張。第一次用建議選這個 |
| 單地圖練功 | 同樣待在一張地圖，挑經驗多的 |
| 全自動 | 照等級換地圖，轉職也自己去 |
| 新手練功 | 新角色練到 Job 10，可以接著自動轉職 |
| 存錢、收集材料 | 湊到指定的 Zeny 或材料就停 |
| 採藥草 | 給要自己做藥水的鍊金術師系，存夠藍色、白色藥草就停 |
| 自動組隊 | 每個角色一個帳號，一起練功 |

`範本\職業` 資料夾裡有每種四轉職業的腳本，`範本` 裡另外有每種打法各一份完整的方案。

### 自己寫方案

最少寫方案名稱、角色和 `route` 三行就能跑，想改什麼再加什麼：

```yaml
plans:
  弓手打寶:
    character: { name: 你的角色名稱 }
    route:                                       # 等級到了就換下一張
      - { map: pay_dun00, levels: [20, 75] }     # 斐揚洞穴
      - { map: cmd_fild04, levels: [75, 200] }   # 克魔島海邊
    build: 自動                                  # 自動點素質和技能，點了不能復原
    auto_use:                                    # 由上往下看
      - { hp_below: 50%, use: [黃色藥水, 紅色藥水] }
      - { missing: 加速藥水, use: 加速藥水, only_when_fighting: true }
      - { hp_below: 20%, do: 瞬移 }
    items:
      each:
        "@寶石": sell                            # sell 賣掉、store 存倉、keep 留著、skip 不撿
        "@精煉材料": store
        "蒼蠅翅膀 #601": { min: 20, buy_to: 60 } # 少於 20 個就回城補到 60
```

寫錯時會說第幾行、哪裡錯、可以怎麼改。從頭教起的說明和可以照抄的範例在 [怎麼寫設定檔](docs/1-guide/12-agent-leveling/12f-how-to-write-yaml.md)，每個選項的意思和預設值在 `範本/全部選項.yaml`。想請 AI 助手幫忙寫，把 [給 AI 的指南](docs/1-guide/12-agent-leveling/12h-ai-guide.md) 給它看。

### 看它在做什麼

ro-agent 的視窗有五頁，用滑鼠點或按 1～5 切換：

![總覽：走到哪一步、正在做什麼、每小時經驗、補給夠不夠](docs/images/agent_overview.png)

| 紀錄：每個動作和原因 | 物品：背包裡的東西會賣、會存還是留著 |
| --- | --- |
| ![紀錄頁](docs/images/agent_log.png) | ![物品頁](docs/images/agent_items.png) |

「設定」頁列出每個生效的值寫在哪個檔案第幾行，「詳情」頁用來找問題。

| 按鍵 | 作用 |
| --- | --- |
| F1、F2、F3 | 開始、暫停、立刻停止 |
| F4、F5 | 重新讀設定、換方案 |
| F9 | 換深色或淺色 |
| Q | 離開 |

遊戲裡按小地圖旁的「Agent」會開關面板，同樣能開始、暫停、停止、換方案和打開設定檔。你自己走一步或放技能，它就先暫停，停手 30 秒後才接著做。不要它自己接回去，就在 `設定.yaml` 寫 `safety: { keep_going: false }`。**Ctrl+Shift+F12** 隨時能強制停止，打字時也有效。

### 測到哪裡

- 用 1 倍經驗、1 倍掉寶跑過長時間打寶：弓箭手在斐揚洞穴 237 分鐘打了 1,087 隻，一次都沒倒下，Zeny 從 50,000 變成 77,494；82 級的騎士和刺客各跑 147 分鐘，也沒倒下（[數字](docs/2-dev/28-agent-testing/results/farm-plans.md)）。
- 二十種職業都從 1 級初心者自己走到四轉，沒有用 GM 給等級、Zeny 或物品（[每隻花的時間和倒下次數](docs/2-dev/28-agent-testing/287-full-career-scripts.md)）。伺服器的經驗和掉寶倍率調高過，途中也邊測邊修；1 倍倍率要花多久是算出來的。每種職業只有預設的打法這樣走過。
- 單地圖的方案和 200 級以後的地圖，一條一條實際去打過，每條 5 到 20 分鐘，還沒有掛過一整晚（[結果](docs/2-dev/28-agent-testing/results/careers-final.md)）。
- 劇情任務是分段測的：等級、職業和要交的材料由 GM 先給，再讓角色自己從頭走到尾。每一章走過什麼、什麼還不行，見[實測結果的清單](docs/2-dev/28-agent-testing/README.md)。
- 只在本專案的 `ro_server` 上測過。打王的路線還沒實際打過，地圖的收入是用伺服器資料算的，拿調高倍率的錄影換算回 1 倍，實際的經驗和 Zeny 大約是算出來的八成。

更多說明：[各職業怎麼練](docs/1-guide/12-agent-leveling/README.md) · [打寶、存錢、收集材料](docs/1-guide/12-agent-leveling/12c-steady-farming.md) · [`ro_agent` 的完整說明](ro_agent/README.md) · [設計文件](docs/2-dev/26-agent/README.md)

## 畫面與特效的改進

### HD-2D 畫面

仿照 HD-2D 風格做的後處理和鏡頭，每一項都能單獨開關，預設全部關閉；全部關著時，畫面和原本逐像素相同。按 **Alt+F11** 或在聊天框打 `/graphics hd2d on` 一次全開。

| 原本 | HD-2D |
| --- | --- |
| ![原本的畫面](docs/images/hd2d_off.jpg) | ![HD-2D 開啟](docs/images/hd2d_on.jpg) |

| 效果 | 作用 |
| --- | --- |
| 暗角 | 畫面四個角柔和變暗 |
| 冷暖色調 | 暗部偏藍、亮部偏暖 |
| 色調映射 | 很亮的地方不會一片死白 |
| 多層光暈 | 五層光暈，法術和燈光周圍的光比較柔、範圍比較大，取代原本單層的 Bloom |
| 景深與移軸 | 角色所在的距離清楚，前後依距離模糊，畫面上下緣也稍微模糊，看起來像微縮模型 |
| HDR 場景 | 場景用浮點緩衝畫，特效疊加超過全白的部分交給光暈和色調映射處理 |
| 空氣光塵 | 角色周圍飄著小光點，白天暖白、夜晚黃綠；payon 一帶和室內地圖會自己出現 |
| 斜射陽光束 | 順著地圖的光線方向斜照的淡淡光束 |
| 平滑鏡頭 | 鏡頭柔和地跟著角色走，換地圖或傳送時直接跳過去 |
| NPC 對話特寫 | 對話時鏡頭拉近到你和 NPC 中間，會避開擋住視線的路燈和樹，擋在中間的建築變透明；對話結束回到原本的距離 |
| 受擊震動 | 被打中或打出爆擊時鏡頭輕晃 |
| 視角 | 15 度是原版，最大 30 度；調大時鏡頭自動靠近，角色大小不變，透視感變強 |

![NPC 對話特寫](docs/images/hd2d_closeup.jpg)

#### 景深

景深以角色站的位置為焦點：同一個距離的東西清楚，越往前或往後越模糊。畫面上下緣再多糊一點，模仿移軸鏡頭，整張地圖看起來像桌上的微縮模型。名字、血條和視窗最後才畫，不會跟著糊。

![拉遠：遠處的樹林和最前面的樹都糊掉，只有角色那一圈清楚](docs/images/hd2d_dof_far.jpg)

| 中距離 | 拉近 |
| --- | --- |
| ![中距離：角色身邊清楚，上方的樹和右下前景的樹糊掉](docs/images/hd2d_dof_mid.jpg) | ![拉近：角色清楚，上方的樹糊掉](docs/images/hd2d_dof_near.jpg) |

焦點跟著鏡頭走，滾輪拉遠拉近都對在角色身上；NPC 對話特寫時改對在你和 NPC 中間。在聊天框打 `/graphics dof on` 單獨打開，或按 Alt+F11 跟其他 HD-2D 效果一起開。`/graphics` 視窗的「HD-2D」分頁有三個滑桿可以調：

| 滑桿 | 指令 | 預設 | 作用 |
| --- | --- | --- | --- |
| 模糊強度 | `/graphics dofStrength 0~1` | 0.3 | 最糊的地方糊到什麼程度 |
| 光圈（景深淺） | `/graphics dofAperture 0~1` | 0.35 | 越大，清楚的範圍外越快變糊 |
| 移軸（上下） | `/graphics dofTilt 0~1` | 0.15 | 畫面上下緣額外模糊的量 |

景深開著時超取樣不作用（見[超取樣](docs/3-features/31-render/312-supersampling.md) §4）。

每個效果的參數、指令和實測數據見 [HD-2D 畫面](docs/3-features/31-render/311-hd2d.md)。

### 人物平滑

角色、NPC 和魔物的圖放大後會看到鋸齒。按 **Alt+F10** 或在聊天框打 `/smooth` 可以切換成平滑的邊緣，馬上生效；預設是原本的像素。

| 原本的像素（放大 3 倍） | 平滑 |
| --- | --- |
| ![原本的像素](docs/images/sprite_pixel.jpg) | ![平滑後](docs/images/sprite_smooth.jpg) |

### 技能特效與天氣

技能特效照原版的時間和圖層播放，打開 HD-2D 時會再加上多層光暈。雨、雪、櫻花等天氣可以在設定視窗個別開關。

| 技能特效（開 HD-2D） | 薑餅城下雪 |
| --- | --- |
| ![技能特效](docs/images/skills_effect.jpg) | ![薑餅城下雪](docs/images/snow.jpg) |

### HD 材質包

用 AI 模型（4x-PBRify_RPLKSRd_V3，CC0）把地圖的地面和建築材質放大 2～4 倍，另外打包成一個 GRF 放在 `assets/hd/`。client 讀材質時先找它，原本的 `data.grf` 不動。設定視窗（Alt+O）的「HD 材質」可以在遊戲中即時開關，不用重新連線。

| 原本（局部放大 2 倍） | HD 材質包（同一處） |
| --- | --- |
| ![原本的材質](docs/images/hd_pack_off.jpg) | ![HD 材質包](docs/images/hd_pack_on.jpg) |

全部 1,077 張地圖的包約 2 GB，用一張 GPU 大約 43 分鐘做完。**材質包是 Gravity 素材的衍生物，只能在自己電腦上產生，不能散佈。** 本 repo 只附產生工具（`tools/hd/build_hd_pack.py`），做法見 [HD 材質包](docs/3-features/31-render/313-hd-texture-pack.md)。

### 其他畫面和特效

- **技能特效**：STR、ACT 和程式繪製的特效都實作了，連同施法圓陣、彈道、地面單位、狀態光環。離線掃過整張特效表 1,922 個特效。做法見 [技能特效](docs/3-features/32-skills/322-skill-fx.md)。
- **地圖**：RSM／RSM2 模型動畫、水面波動、霧、光照貼圖、地形平滑法線、角色腳下陰影；擋住角色的建築會淡出。
- **天氣與畫面效果**：雨、雪、櫻花、落葉、煙火、八種雲，以及中毒、黑暗、幻覺的畫面效果。
- **99 級光環**：完整、簡化、關閉三種。
- **傷害數字**：用遊戲原本的數字圖和動作，暴擊有紅色的底，Miss、連擊和補血也各有樣子（[傷害數字](docs/3-features/32-skills/329-damage-numbers.md)）。
- **獵鷹和狼**：獵人的鷹跟在頭上，遊俠的狼跟在腳邊（[坐騎身體](docs/3-features/31-render/319-mount-bodies.md)）。
- **高解析度**：介面跟著 Windows 顯示縮放，文字用 TrueType 畫，高 DPI 螢幕也清楚。
- **多重取樣抗鋸齒**：模型和地形邊緣比較平滑，開後處理時也保留。

### 3D 重製地圖

client 可以把原版的 2.5D 地圖換成 3D 模型。14 座主城（斐揚、普隆德拉、依斯魯得、吉芬、夢羅克、艾爾貝塔、艾爾帕蘭、朱諾、艾音布羅克、里希塔樂鎮、拉赫、菲音斯、克魔島和汶巴拉）的主要建築、樹和地面是手工重做的，其他城鎮、野外、迷宮和室內由程式拿原版模型和貼圖加工：圓的地方變圓、牆面加上凹凸和細紋、樹多長葉子、牆角變暗，晚上窗戶和燈會亮。造型、顏色和招牌都照原版；52 座城鎮的亮度、飽和度和水色也逐座對著原版調過，原版有彩色光的城鎮（例如克魔島的紫色）白天也看得到。

換掉的只有畫面，走路、點擊、NPC 和傳點照原本的地圖，伺服器不用改，rAthena 和 ro_server 都能連。

#### 14 座主城

都是 client 裡的畫面，在不同時刻拍的。每座城用了哪些模型、怎麼建，見 [ro_city/blender](ro_city/blender/README.md) 底下各城的資料夾。

| 普隆德拉 `prontera` | 斐揚 `payon` |
| --- | --- |
| ![普隆德拉](docs/images/town_prontera.jpg) | ![斐揚](docs/images/town_payon.jpg) |
| **依斯魯得** `izlude` | **吉芬** `geffen` |
| ![依斯魯得](docs/images/town_izlude.jpg) | ![吉芬](docs/images/town_geffen.jpg) |
| **夢羅克** `morocc` | **艾爾貝塔** `alberta` |
| ![夢羅克](docs/images/town_morocc.jpg) | ![艾爾貝塔](docs/images/town_alberta.jpg) |
| **艾爾帕蘭** `aldebaran` | **朱諾** `yuno` |
| ![艾爾帕蘭](docs/images/town_aldebaran.jpg) | ![朱諾](docs/images/town_yuno.jpg) |
| **艾音布羅克** `einbroch` | **里希塔樂鎮** `lighthalzen` |
| ![艾音布羅克](docs/images/town_einbroch.jpg) | ![里希塔樂鎮](docs/images/town_lighthalzen.jpg) |
| **拉赫** `rachel` | **菲音斯** `veins` |
| ![拉赫](docs/images/town_rachel.jpg) | ![菲音斯](docs/images/town_veins.jpg) |
| **克魔島** `comodo` | **汶巴拉** `umbala` |
| ![克魔島](docs/images/town_comodo.jpg) | ![汶巴拉](docs/images/town_umbala.jpg) |

地圖換成 3D 之後照樣可以玩，NPC、怪物、技能特效和視窗都在上面：

| 艾爾貝塔，早上 9 點 | 克魔島 |
| --- | --- |
| ![在艾爾貝塔](docs/images/play_alberta.jpg) | ![在克魔島](docs/images/play_comodo.jpg) |
| **斐揚，下午 4 點** | **普隆德拉，下雨** |
| ![在斐揚](docs/images/play_payon.jpg) | ![普隆德拉下雨](docs/images/play_rain.jpg) |

#### 原版和 3D 版對照

每組圖左邊是原版，右邊是 3D 版，同一個位置、同一個時間，都在 client 裡截的：

斐揚（手工重做）：屋頂瓦片、石牆、樹和籬笆都換成立體模型，地面多了草和泥土的細節。

![斐揚：原版與 3D 版](docs/images/city_payon.jpg)

普隆德拉（手工重做）：噴水池、花圃和路燈重做，石板地面變得較舊、有凹凸。

![普隆德拉：原版與 3D 版](docs/images/city_prontera.jpg)

吉芬（手工重做）：屋瓦、石階和煙囪重做，保留原版的紫色調。

![吉芬：原版與 3D 版](docs/images/compare_geffen.jpg)

拉赫（手工重做）：市集、路燈和老樹重做，噴水池的水會流。

![拉赫：原版與 3D 版](docs/images/compare_rachel.jpg)

夢羅克（手工重做）：城堡、公會和民宅的牆面重做，畫在牆上的門窗變成立體的，沙地有沙紋。

![夢羅克：原版與 3D 版](docs/images/compare_morocc.jpg)

艾爾帕蘭（手工重做）：運河欄杆、河邊的咖啡座和樹重做，水面會動。

![艾爾帕蘭：原版與 3D 版](docs/images/compare_aldebaran.jpg)

克魔島（手工重做）：木棧道、海邊的樹和沙灘重做，紫色和粉紅色的光照原版地圖。

![克魔島：原版與 3D 版](docs/images/compare_comodo.jpg)

里希塔樂鎮（手工重做）：街樹、綠籬和石牆重做，地磚有凹凸。

![里希塔樂鎮：原版與 3D 版](docs/images/compare_lighthalzen.jpg)

艾爾貝塔（手工重做）：藍色屋瓦、石板路和棕櫚樹重做。

![艾爾貝塔：原版與 3D 版](docs/images/compare_alberta.jpg)

朱諾（手工重做）：廣場的高架步道、雕花飾帶和石板地重做。

![朱諾：原版與 3D 版](docs/images/compare_yuno.jpg)

野外 `prt_fild08`（自動加工）：樹冠變成一整團受光，草地和小路有細紋。

![普隆德拉野外：原版與 3D 版](docs/images/city_field.jpg)

迷宮 `pay_dun00`（自動加工）：岩壁和地面加上凹凸，照原版地圖的光源打光。

![斐揚迷宮：原版與 3D 版](docs/images/city_dungeon.jpg)

室內 `prt_church`（自動加工）：固定燈光、黑色天空，燭台在地上照出光。

![普隆德拉教堂：原版與 3D 版](docs/images/city_church.jpg)

日夜和天氣：左邊是斐揚晚上 9 點，右邊是下午 4 點下雨。

![斐揚的夜晚與雨天](docs/images/city_night_rain.jpg)

影片（64 秒）：女樞機主教走在普隆德拉大街，太陽從中午走到傍晚（用 `/sky fast` 加速），接著下雨、下雪，最後是斐揚的夜晚。

https://github.com/user-attachments/assets/1faed90e-70b5-433d-b477-cb96cd381d8d

#### 自己建 3D 地圖

**repo 裡沒有做好的地圖檔。** 地圖檔含有 twRO 原圖，不能發佈，要用自己的 twRO 資源建出來：

1. 建置時加 `-DRO_BUILD_CITY=ON`，會多出 `ro_city_export`（從 GRF 匯出原版地圖）和 `ro_city_viewer`（檢視器）。
2. 裝好 Blender 5.3，照 [3D 地圖的使用與建置](docs/2-dev/24-city/242-payon-city-build-and-use.md) §3 跑 `ro_city/blender/` 裡的腳本，輸出 `<地圖名>.glb`。14 座主城有手工模型；其他地圖用 `ro_city/blender/labels/` 的貼圖標記（材質種類和晚上會亮的窗、燈）自動加工，`extract_pictures.py` 會從你自己匯出的地圖取出對應的貼圖。城鎮建好後用 `town_light.py` 加上 `town_light.txt` 裡的設定。
3. 把 `.glb` 放進 `assets/city/`，或啟動 client 時加 `--city-dir <資料夾>`。

| 操作 | 作用 |
| --- | --- |
| `/city`、`/city on`、`/city off` | 切換 3D 版和原版；畫質視窗的「3D 重製城市」是同一個設定，會記住 |
| `/sky` | 時間和天氣：`/sky fast` 一天縮成 1 分鐘，`/sky 18:30` 停在傍晚，`/sky rain` 下雨。見 [日夜與天氣](docs/2-dev/24-city/243-sky-and-weather.md) |
| `ro_city_viewer <地圖>.glb --original <地圖>_original.glb` | 單獨看一張地圖，`Tab` 切換原版，`1` `2` `3` 換鏡頭 |

遊戲中一天是 30 分鐘，太陽東升西落，影子跟著轉。室內和迷宮照原版地圖檔的光源，用固定燈光和黑色天空。

## 安裝與建置

### 1. 準備 twRO 資源

到 GNJOY 官網下載 twRO 安裝包，裝好或解開後，把檔案放成這樣：

```text
assets/twro/
  data0.grf
  data.grf
  event.grf                  # 有才放
  System/
    iteminfo_new.lub
  BGM/                       # 選配，背景音樂
```

`assets/` 整個在 `.gitignore` 裡，不會被 commit。不用 Windows 安裝程式解開安裝包的方法見 [twRO 安裝包解包](docs/5-research/51-foundations/518-grf-extraction-tools.md) §5。

### 2. 從原始碼建置

需要：

- Visual Studio 2026（C++ 桌面開發）、CMake 4.2 以上、Python 3（還在用 VS 2022 的話，generator 換成 `"Visual Studio 17 2022"`，CMake 3.23 以上即可）；
- vcpkg 的 `zlib`、`nlohmann-json`（`x64-windows`）；
- 要建 `ro_studio` 再加 Qt 6.5 以上（Windows 上用 6.8.1 驗證過）。

```powershell
git clone --recurse-submodules https://github.com/EddyKuo/AndROmeda.git
Set-Location AndROmeda

cmake -S . -B build -G "Visual Studio 18 2026" -A x64 `
  -DCMAKE_TOOLCHAIN_FILE=<vcpkg>/scripts/buildsystems/vcpkg.cmake `
  -DRO_BUILD_CLIENT=ON -DRO_BUILD_STUDIO=ON -DRO_BUILD_LUB_TOOLS=ON `
  -DCMAKE_PREFIX_PATH=<Qt>/6.8.1/msvc2022_64
cmake --build build --config Release -j 16
ctest --test-dir build -C Release
cmake --install build --config Release --prefix dist
```

`<vcpkg>`、`<Qt>` 換成你的安裝位置。裝好後遊戲、DLL 和對照表都在 `dist/`，不用設定 `PATH`，裡面有什麼見 [110](docs/1-guide/110-dist-layout.md)。開發工具留在 `build/tools/Release/`。Linux 也能建置（GCC 13、Qt 6.5 以上）。每個選項和常見錯誤見 [建置指南](docs/1-guide/101-build-server-and-client.md)。上面的指令只建主要程式；連 3D 地圖檢視器、地圖普查工具和 C# 伺服器一起建，見 [建出全部執行檔](docs/2-dev/25-programs/251-programs-overview-and-build.md)。

`upstream/` 是九個參考專案的 Git submodule（rAthena、roBrowserLegacy 等），產生資料表和架伺服器時會用到，只讀不改。

### 3. 產生 client 用的資料表

職業、物品、技能、怪物、NPC 的名稱都從你的 twRO 資源取出，再對 rAthena 的資料庫補上 ID：

```powershell
python tools/datagen/build_appearance.py `
  --grf-tool build/tools/Release/ro_grf_tool.exe --lub-tool build/tools/Release/ro_lub_dump.exe `
  --tables assets/twro/data.grf --job 0:초보자 `
  --job-reference upstream/roBrowserLegacy/src/DB/Jobs --status-reference upstream/roBrowserLegacy/src/DB/Status `
  --effect-reference upstream/roBrowserLegacy/src/DB `
  --skill-effect-extra upstream/rustnarok-client/src/fx/effects.txt `
  --status-effect-extra upstream/rustnarok-client/src/fx/effects.txt `
  --item-info assets/twro/System/iteminfo_new.lub `
  --item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/Hercules/db/re/item_db.conf `
  assets/twro/data0.grf assets/twro/data.grf > build/appearance_db.json

python tools/twro_text/build_twro_text.py --lub-tool (Resolve-Path build/tools/Release/ro_lub_dump.exe) `
  --grf assets/twro/data.grf --grf assets/twro/data0.grf --rathena upstream/rathena `
  --out build/twro_text.tsv --report build/twro_text_missing.tsv
```

外觀表 `appearance_db.json` 一定要有。沒有 `twro_text.tsv` 時，怪物、NPC 和對話會照伺服器原文顯示英文。任務、寵物、附魔、世界地圖等其他表用 `tools/datagen/build_*.py` 產生，看你要用哪些功能，參數見 [工具手冊](docs/1-guide/103-tools-usage.md) §5–§7。

### 4. 啟動本機伺服器

`server/` 是 Docker Compose 設定：MariaDB，加上用 `upstream/rathena/` 編出來的 rAthena（login 6900、char 6121、map 5121）。

```powershell
docker compose -f server/docker-compose.yml build rathena   # 第一次或更新 rAthena 時
docker compose -f server/docker-compose.yml up -d
docker compose -f server/docker-compose.yml logs -f rathena # 出現 Map Server is now online. 就可以連
```

測試帳號是 `tester`／`tester`。可以先用無畫面的連線測試確認登入、選角、進地圖都通：

```powershell
build/tools/Release/ro_connect_test.exe --user tester --password tester --char Tester --stay 5
```

備份、重設資料庫和 GM 指令見 [建置指南](docs/1-guide/101-build-server-and-client.md) §2、[GM 測試指令](docs/1-guide/104-gm-commands.md)。

### 5. 啟動 client

```powershell
dist/ro_client.exe --map prontera     # 離線逛地圖，不連伺服器
dist/ro_client.exe                    # 連本機 rAthena，從登入畫面開始
```

client 會自己找 `assets/twro/*.grf`、外觀表和封包長度表，在 `dist/` 裡直接雙擊也能開。遊戲檔案放在別處時，寫在 `dist/ro_client.ini`（[110 §2](docs/1-guide/110-dist-layout.md#2-程式怎麼找檔案)）。連其他主機加 `--host`、`--port`，所有參數見 [工具手冊](docs/1-guide/103-tools-usage.md) §4。

## 使用方法

按鍵寫的是預設值，都能在快捷鍵設定（Alt+O →「快捷鍵設定…」）改。

### 登入與選角

![登入畫面](docs/images/login.jpg)

1. 輸入帳號密碼，Tab 換欄位，Enter 登入。勾「記住帳號」下次會自動填好。
2. 伺服器只有一台時會直接連過去，不顯示伺服器清單。
3. 選角畫面有 15 格角色欄位，雙擊角色進遊戲，雙擊空格建立角色。刪除角色要先預約，時間到再輸入生日確認。

![選角畫面](docs/images/char_select.jpg)

遊戲中沒開視窗時按 Esc，可以回角色選擇、開設定或離開遊戲。

### 主畫面

進入地圖後固定有四塊：

- **左上基本資訊**：名字、職業、等級、經驗、HP／SP、Zeny、負重；下面兩排是開視窗的按鈕。Alt+V 切成精簡版。
- **右上小地圖**：白點是自己，粉紅點是隊友，下面一行是地圖名和座標。左邊一欄按鈕是商城、輪盤、GPS、指令、NPC。Ctrl+Tab 開關。
- **左下聊天框**：Enter 開始打字、再按 Enter 送出，↑↓ 叫出之前的訊息，F10 切換高度。
- **下方快捷列**：F1～F9，從背包或技能視窗拖上來。F12 增加排數，最多 4 排。拖空格或外框可以移動整條快捷列。

視窗拖標題列移動，位置會記住。視窗的彩色光框有 8 種樣式，在設定視窗（Alt+O）的「視窗光框」切換或關掉：

![8 種視窗光框](docs/images/window_glow.jpg)

### 移動、鏡頭與點選

| 操作 | 作用 |
| --- | --- |
| 左鍵點地面 | 走過去；按住不放一直朝滑鼠方向走 |
| 左鍵點 NPC | 對話（要在 15 格內） |
| 左鍵點魔物 | 持續攻擊，目標頭上出現黃色 ▼ |
| 左鍵點地上的物品 | 走過去撿起來 |
| 右鍵拖曳 | 轉動鏡頭；右鍵雙擊轉回正北 |
| Shift＋右鍵拖曳、Shift＋滾輪 | 調整俯角 |
| 滾輪 | 拉近、拉遠 |
| Insert | 坐下／站起 |

| 滾輪拉遠 | 野外打怪 |
| --- | --- |
| ![拉遠看普隆德拉](docs/images/camera_far.jpg) | ![在普隆德拉原野打波利](docs/images/field.jpg) |

### 小地圖標記

小地圖會標出 NPC、傳送點、MVP 和小王，滑鼠停在標記上顯示名稱；按左邊的「NPC」可以關掉 NPC 和傳送點。MVP 是紅色、小王是橘色：連 `ro_server` 時整張地圖的都會標出來，連 rAthena 時只標視線內的。說明見 [小地圖標記](docs/3-features/33-ui/335-minimap-markers.md)。

| 城鎮：NPC 和傳送點 | 野外：MVP |
| --- | --- |
| ![小地圖的 NPC 和傳送點標記](docs/images/minimap.jpg) | ![小地圖的 MVP 標記](docs/images/minimap_boss.jpg) |

### GPS 自動尋路

![GPS 帶著角色走](docs/images/gps.jpg)

1. 打開導航視窗（基本資訊下的「導航」或 `/navi`），搜尋地圖、NPC 或魔物，選好目的地。
2. 按小地圖左邊的「GPS」，角色就自己走。需要跨城時會找卡普拉付費傳送，也會坐船或找伊甸園、飛空艇的傳送人員；迷宮裡會走同一張地圖的傳點。
3. 再按一次「GPS」停止。也可以直接打 `/gps 地圖 x y`。

![導航視窗：搜尋地圖、NPC 和魔物](docs/images/navigation.jpg)

世界地圖（Alt+0）切到「點擊：傳送」後，點地圖會送出 `@warp`，要有 GM 權限。細節見 [GPS](docs/3-features/35-movement/351-gps.md)。

### 指令按鈕

小地圖左邊的「指令」按鈕列出 50 個可以用的 `/` 指令，分成 6 類。不用參數的點一下就送出，要參數的（例如 `/w 名字`）會先填進聊天框讓你補完。

![指令視窗](docs/images/command_menu.jpg)

### 視窗

![背包](docs/images/inventory.jpg)

| 按鍵 | 視窗 | 按鍵 | 視窗 |
| --- | --- | --- | --- |
| Alt+E | 背包 | Alt+0 | 世界地圖 |
| Alt+Q | 裝備 | Alt+U | 任務 |
| Alt+A | 能力值 | Alt+K | 成就 |
| Alt+S | 技能 | Alt+M | 巨集（Alt+1～9 執行） |
| Alt+Z | 隊伍 | Alt+L | 表情 |
| Alt+H | 好友 | Alt+/ | 指令說明 |
| Alt+G | 公會 | Alt+O | 設定 |
| Alt+W | 手推車 | Alt+P | 截圖 |
| Alt+J、Alt+R、Ctrl+R | 寵物、生命體、傭兵 | Ctrl+B、Ctrl+G | 銀行、氏族 |
| Alt+F11 | HD-2D 一鍵開關 | | |

再按一次同一個鍵、按 X 或 Esc 就關掉。完整 84 項按鍵見 [快捷鍵對照表](docs/3-features/35-movement/354-hotkeys.md)。

**背包**：分道具、裝備、其他、最愛四頁。雙擊使用或穿上，拖到地上丟掉（一疊會先問數量），拖到快捷列放好，右鍵看物品資訊或比較裝備。滑鼠停在物品上會顯示名稱和物品說明，裝備視窗裡穿著的物品也一樣；說明太長時只列前面幾行，完整內容按右鍵看。說明框和右鍵的物品資訊都會列出這件裝備的卡片與附魔，連同各自的效果，隨機屬性也寫出名稱和數值；裝備視窗裡的裝備也能這樣看。

| 裝備（Alt+Q） | 能力值（Alt+A） |
| --- | --- |
| ![裝備視窗](docs/images/equipment.jpg) | ![能力值視窗](docs/images/status.jpg) |

**技能**：清單模式按「+」升級、雙擊使用；要選目標的技能點魔物或地面施放，Esc 取消。「技能樹」模式每個職業一個分頁，滑鼠停在技能上會標出前置技能。

| 清單 | 技能樹 |
| --- | --- |
| ![技能清單](docs/images/skill_list.jpg) | ![技能樹](docs/images/skill_tree.jpg) |

**世界地圖**：切換米德加爾特、東方王國、南方地區、異世界四張圖，滑鼠停在地區上會顯示地名、那裡的魔物（等級和數量）和建議等級，點一下開始導航。按「魔物」會在每張地圖標出建議等級，顏色依你的等級變化。

![世界地圖](docs/images/world_map.jpg)

**掉落物**：大地圖的說明框會列出每種魔物掉什麼、機率多少（已算上你的等級差）。在地圖上按右鍵打開完整清單，有圖示、機率、數量和重生時間。想找某樣東西時輸入 `/drops 藍色藥草`，會列出哪裡的哪些魔物會掉，包含地下城，大地圖上同時標成橘色。機率是伺服器 1 倍時的數字，說明見 [336 §7](docs/3-features/33-ui/336-world-map-monsters.md)。

![掉落物反查](docs/images/map_drops.jpg)

**隊伍、好友、公會**：主要用聊天指令，沒加入時視窗上就寫著要打什麼，例如 `/organize 隊名`、`/invite 名字`、`/friend 名字`、`/guild 公會名`。

![隊伍視窗](docs/images/party.jpg)

**成就、輪盤**：成就（Alt+K）列出每一類完成了多少；輪盤按小地圖左邊的「輪盤」打開。

| 成就 | 輪盤 |
| --- | --- |
| ![成就視窗](docs/images/achievement.jpg) | ![輪盤](docs/images/roulette.jpg) |

### NPC、商店、倉庫、交易

| 對話 | 選單 |
| --- | --- |
| ![NPC 對話](docs/images/npc_dialog.jpg) | ![NPC 選單](docs/images/npc_menu.jpg) |

- **對話**：點「下一步」或按 Enter 看下一頁；出現選單時點選項或用 ↑↓＋Enter；最後按「關閉」。對話裡換了顏色的地點或物品可以點，地點會打開導航。請照 NPC 給的按鈕把對話走完，中途按 Esc 關掉，伺服器的腳本不一定會跟著結束。
- **商店**：先選「購買」或「賣出」，點一列輸入數量放進購物車，最後一次送出。錢不夠時合計變紅。滑鼠停在商品上會顯示說明。
- **倉庫**：跟卡普拉職員選「使用倉庫」。倉庫開著時在背包雙擊就存入，在倉庫雙擊就取出。
- **交易**：站在對方 2 格內打 `/trade 名字`，雙方放好物品和 Zeny，都按「確定」再按「交易」才會交換。

| 商店 | 倉庫（右）和背包（左） |
| --- | --- |
| ![商店購買清單](docs/images/shop_buy.jpg) | ![倉庫和背包](docs/images/storage.jpg) |

### 聊天與表情

| 輸入 | 作用 |
| --- | --- |
| 直接打字 | 一般聊天 |
| `/w 名字 內容` | 密語 |
| `%內容`、`$內容` | 隊伍、公會頻道 |
| `/!`、`/?`、`/ho` 等 | 表情，完整列表在表情視窗（Alt+L） |
| `/chatroom 標題` | 開聊天室 |
| `/bgm`、`/sound`、`/fog`、`/aura` | 背景音樂、效果音、霧、光環開關 |
| `@` 開頭 | GM 指令（要有權限），見 [GM 測試指令](docs/1-guide/104-gm-commands.md) |

| 表情（Alt+L） | 指令說明（Alt+/） |
| --- | --- |
| ![表情視窗](docs/images/emotion.jpg) | ![指令說明視窗](docs/images/help.jpg) |

### 設定

| 設定（Alt+O） | 畫面設定（`/graphics`） |
| --- | --- |
| ![設定視窗](docs/images/settings.jpg) | ![畫面設定視窗](docs/images/graphics.jpg) |

設定視窗（Alt+O）可以調音量、霧、地面陰影、地圖特效、99 級光環、介面縮放（自動或 100～200%）、視窗不透明度（50～100%）、天氣（雨、雪、櫻花等的開關）、HD 材質、超取樣（關、1.5x、2x、3x；開景深時不作用）、生命體和傭兵的自動戰鬥、密語視窗。「快捷鍵設定…」可以改每個按鍵。

畫面設定在聊天框打 `/graphics` 打開，第三頁是 [HD-2D](#hd-2d-畫面) 的各項開關。

設定存在 `%APPDATA%\ro-research\ro_client\preferences.ini`。

### `ro_studio`：資源瀏覽、紙娃娃、物品列表

雙擊 `dist/studio/ro_studio.exe`，會自己找 `assets/twro/` 和外觀表。

- **資源瀏覽**：GRF 的目錄樹，預覽 SPR／ACT 動作、BMP／TGA、調色盤、GAT 可走範圍、RSM 模型資訊；右鍵「匯出原始檔…」。
- **紙娃娃**：選性別、職業、髮型、髮色、頭飾、武器、盾、披風，看 8 個方向的每個動作，匯出 PNG 或整組動作序列。
- **物品列表**：用 ID 或名稱搜尋，雙擊把物品穿到紙娃娃上。

![紙娃娃](docs/images/studio_doll.jpg)

| 資源瀏覽 | 物品列表 |
| --- | --- |
| ![資源瀏覽](docs/images/studio_browser.jpg) | ![物品列表](docs/images/studio_items.jpg) |

### 用 AI 操作（MCP）

client 和 `ro_server` 都有 MCP 介面，可以接 Claude Code 這類 AI 工具，預設關閉，只聽本機：

- **client MCP**：看遊戲狀態、按滑鼠鍵盤、等事件、截圖。連 rAthena 或 `ro_server` 都能用。
- **server MCP**：查玩家和地圖、給道具、生怪、下 GM 指令、追封包，共 39 個工具，權限分三級。

```powershell
# client：開遊戲時加 --control，再把轉接程式加進 Claude Code
dist/ro_client.exe --online --port 7900 --no-prefs --control build/ro_control.json
claude mcp add ro-client -- python tools/mcp/ro_client_mcp.py --control build/ro_control.json

# server：啟動時加 --mcp，網址和 token 寫在 build/ro_server_mcp.json
build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe --mcp
```

server 端怎麼加進 Claude Code、每一級能做什麼，見 [用 MCP 操作 client 與 server](docs/1-guide/107-mcp.md)。

### 讓角色自己玩

點兩下 `dist/ro-agent/開始.cmd`。怎麼設定、會做什麼，見 [自動遊玩 ro-agent](#自動遊玩-ro-agent)。

### 常見問題

| 狀況 | 處理方式 |
| --- | --- |
| 開啟時說找不到地圖或圖片 | 確認 `assets/twro/` 有 `data.grf` 和 `data0.grf` |
| 職業、物品沒有圖或名稱 | 外觀表 `build/appearance_db.json` 沒有產生，或是舊的。重做安裝步驟 3 |
| 對話和怪物名是英文 | 沒有 `build/twro_text.tsv`，重做安裝步驟 3 |
| 連不上 rAthena | `docker compose -f server/docker-compose.yml logs rathena`，要出現 `Map Server is now online.` |
| 連不上 `ro_server` | 有沒有加 `--port 7900`；PostgreSQL 有沒有啟動 |
| 建置時說檔案被占用 | 先關掉正在執行的 `ro_client.exe` 或 `ro_server.exe` |
| 有些怪是半透明的 | 夢魘和幻影地圖的怪本來就這樣，透明度寫在遊戲自己的圖檔裡（[說明](docs/3-features/31-render/README.md#幻影和夢魘的怪為什麼半透明)） |

## 程式碼對照：功能寫在哪裡

這一節從「看得到的功能」找到對應的程式。每個資料夾裡的 README.md 再列出底下每個檔案實作什麼。

```mermaid
flowchart LR
    GRF["你自己的 twRO GRF"] --> CORE["ro_core<br/>檔案格式、封包、連線"]
    CORE --> CLIENT["ro_client<br/>遊戲"]
    CORE --> STUDIO["ro_studio<br/>資源瀏覽"]
    CORE --> EXPORT["ro_city_export"]
    EXPORT --> BLENDER["ro_city/blender<br/>建模腳本"]
    BLENDER --> CITY["ro_city<br/>畫 3D 地圖"]
    CITY --> CLIENT
    YAML["protocol/packets.yaml"] --> CORE
    YAML --> SERVER["ro_server<br/>伺服器"]
    CLIENT <-->|"PACKETVER 20260219"| SERVER
    CLIENT <-->|"PACKETVER 20260219"| RATHENA["rAthena"]
    SERVER --> PG[("PostgreSQL")]
    AGENT["ro_agent<br/>自動遊玩"] <-->|"具名管道"| CLIENT
```

### 共用核心 ro_core

| 功能 | 程式 |
| --- | --- |
| 讀 GRF 打包檔、寫入和打包 | [`ro_core/src`](ro_core/src/README.md)：`grf.cpp`、`grf_writer.cpp` |
| 角色和魔物的圖與動作（SPR／ACT）、紙娃娃組合 | `sprite.cpp`、`appearance.cpp` |
| 地圖：可走格、地表、模型、場景（GAT、GND、RSM、RSW） | `gat.cpp`、`gnd.cpp`、`terrain.cpp`、`rsm.cpp`、`map_scene.cpp` |
| 登入、選角、連線、切封包 | `net.cpp`、`char_select.cpp`、`protocol.cpp` |
| 封包的結構、編碼和解碼 | 由 [`protocol/packets.yaml`](protocol/README.md) 產生：C++ 是 `packets_gen.hpp`，C# 是 [`RoServer.Protocol/Generated`](ro_server/src/RoServer.Protocol/Generated/README.md) |

格式和支援版本的完整對照見 [ro_core](ro_core/README.md)。

### 遊戲 client

程式都在 [`ro_client/src`](ro_client/src/README.md)，那裡有 60 多列的完整對照表。常查的：

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 登入、選伺服器、選角、創角 | [`login/`](ro_client/src/login/README.md) | `login_screen.cpp`、`char_manage_ui.cpp`、`pincode_pad.cpp` |
| 收到封包後更新遊戲狀態 | [`net/`](ro_client/src/net/README.md) | `online_dispatch.cpp`、`online_units.cpp`、`online_skills.cpp`、`online_npc.cpp` |
| 移動、鏡頭、快捷鍵、主迴圈 | [`app/`](ro_client/src/app/README.md) | `client_events.cpp`、`mouse_walk.cpp`、`client_camera.cpp`、`client_hotkeys.cpp` |
| GPS 自動尋路 | [`windows/`](ro_client/src/windows/README.md)、`app/` | `gps.cpp`、`gps_services.cpp`、`navigation.cpp`、`client_gps.cpp` |
| 角色、魔物、名字、表情、屬性圖示 | [`world/`](ro_client/src/world/README.md) | `world.cpp`、`actor_motion.cpp`、`mob_elements.cpp` |
| 技能施放、冷卻、狀態圖示 | [`skills/`](ro_client/src/skills/README.md) | `skill_action.cpp`、`cooldowns.cpp`、`status_icons.cpp` |
| 技能特效 | [`effects/`](ro_client/src/effects/README.md) | `func_effects.cpp`、`prim_effects.cpp`、`fx_procedural.cpp`、`fx_prims/` |
| 背包、裝備、技能、商店、公會等視窗 | [`windows/`](ro_client/src/windows/README.md) | 一個視窗一對檔案，例如 `inventory_window.cpp`、`guild_window.cpp` |
| 聊天框、快捷列、小地圖、NPC 對話、視窗光框 | [`ui/`](ro_client/src/ui/README.md) | `chat_box.cpp`、`hotkey_bar.cpp`、`minimap.cpp`、`npc_dialog.cpp`、`window_chrome.cpp` |
| 畫地圖、水、霧；HD-2D、景深、超取樣 | [`render/`](ro_client/src/render/README.md) | `map_renderer.cpp`、`map_water.cpp`、`post_process.cpp`、`supersample.cpp` |
| 把 3D 重製地圖接進遊戲 | `render/` | `map_city.cpp` |
| 雨、雪、櫻花；3D 地圖的時刻和天氣 | [`weather/`](ro_client/src/weather/README.md) | `weather.cpp`、`city_sky.cpp` |
| 音效、背景音樂 | [`audio/`](ro_client/src/audio/README.md) | `audio.cpp`、`bgm.cpp` |
| 把伺服器送來的英文換成中文 | [`locale/`](ro_client/src/locale/README.md) | `twro_text.cpp`；對照表在 [`tools/twro_text/tables`](tools/twro_text/tables/README.md) |
| 讓程式操作 client（MCP、自動測試） | [`control/`](ro_client/src/control/README.md)、[`sweep/`](ro_client/src/sweep/README.md) | `control_server.cpp`、`skill_sweep.cpp` |

### 3D 重製地圖 ro_city

| 功能 | 程式 |
| --- | --- |
| 從 GRF 匯出原版地圖給 Blender | [`ro_city/export/main.cpp`](ro_city/export/README.md) |
| 手工建模：每座主城一個資料夾 | [`ro_city/blender/`](ro_city/blender/README.md)，例如 [`prontera/`](ro_city/blender/prontera/README.md)、[`geffen/`](ro_city/blender/geffen/README.md)、[`comodo/`](ro_city/blender/comodo/README.md)；斐揚在 `buildings.py`、`props.py`、`plants.py` |
| 自動加工野外、迷宮、室內和其他城鎮 | `build_town.py`、`refine.py`、`refine_pictures.py`，配 [`labels/`](ro_city/blender/labels/README.md) 的貼圖標記 |
| 地面、草和小石頭 | `ground.py`、`scatter.py` |
| 照原版地圖調整光色 | `town_light.py`、`town_light.txt` |
| 檢查模型有沒有擋到路 | `check_city.py` |
| 畫出來：影子、日夜、夜燈、水和河流、雨雪 | [`ro_city/src/`](ro_city/src/README.md)：`renderer.cpp`、`sky.cpp`、`water.cpp`、`river.cpp`、`casters.cpp` |
| 獨立檢視器 | [`ro_city/viewer/main.cpp`](ro_city/viewer/README.md) |

### 自研伺服器

程式都在 [`ro_server/src`](ro_server/src/README.md)，那裡有每個功能的規則、封包、存檔和測試對照。常查的：

| 功能 | 規則 | 收送封包 |
| --- | --- | --- |
| 登入、選角 | [`RoServer.Bootstrap/Login`](ro_server/src/RoServer.Bootstrap/Login/README.md) | [`RoServer.Modules.Network/Login`](ro_server/src/RoServer.Modules.Network/Login/README.md)、[`Char`](ro_server/src/RoServer.Modules.Network/Char/README.md) |
| 地圖、移動、視野、執行緒模型 | [`RoServer.Core/World`](ro_server/src/RoServer.Core/World/README.md)：`MapActor.cs`、`MapInstance.cs`、`GameWorld.cs` | [`RoServer.Modules.Network`](ro_server/src/RoServer.Modules.Network/README.md) |
| 玩家、魔物 AI、寵物、生命體、傭兵 | [`RoServer.Core/Units`](ro_server/src/RoServer.Core/Units/README.md) | 同上 |
| 傷害計算 | [`RoServer.Core/Battle`](ro_server/src/RoServer.Core/Battle/README.md) | 同上 |
| 技能（初心者到四轉、魔物、傭兵） | [`RoServer.Core/Skills`](ro_server/src/RoServer.Core/Skills/README.md)，一個職業一個檔 | 同上 |
| 狀態異常 | [`RoServer.Core/Status`](ro_server/src/RoServer.Core/Status/README.md) | 同上 |
| 道具、裝備、精煉、附魔、交易、露天商店、郵件 | [`RoServer.Core/Items`](ro_server/src/RoServer.Core/Items/README.md) | 同上 |
| NPC 商店、商城、銀行、點數 | [`RoServer.Core/Economy`](ro_server/src/RoServer.Core/Economy/README.md) | 同上 |
| 隊伍、好友、公會、公會城 | [`RoServer.Core/Social`](ro_server/src/RoServer.Core/Social/README.md) | 同上 |
| 任務、成就、副本 | [`Quests`](ro_server/src/RoServer.Core/Quests/README.md)、[`Achievements`](ro_server/src/RoServer.Core/Achievements/README.md)、[`Instances`](ro_server/src/RoServer.Core/Instances/README.md) | 同上 |
| 讀 rAthena 的 `db/`、`conf/` | [`RoServer.Core/Data`](ro_server/src/RoServer.Core/Data/README.md) | — |
| 執行 rAthena 的 NPC 腳本 | [`RoServer.Scripting`](ro_server/src/RoServer.Scripting/README.md)：解析在 [`Rathena/`](ro_server/src/RoServer.Scripting/Rathena/README.md)，指令在 [`Commands/`](ro_server/src/RoServer.Scripting/Commands/README.md)（一個指令一個檔） | — |
| 用 C# 寫的 NPC 和劇情 | [`RoServer.Content`](ro_server/src/RoServer.Content/README.md) | — |
| GM 指令、server MCP | [`RoServer.Modules.Gm`](ro_server/src/RoServer.Modules.Gm/README.md)、[`RoServer.Modules.Mcp`](ro_server/src/RoServer.Modules.Mcp/README.md) | — |
| 存檔 | [`RoServer.Modules.Persistence`](ro_server/src/RoServer.Modules.Persistence/README.md)，資料表在 [`db/migrations`](ro_server/db/migrations/README.md) | — |

### 自動遊玩 ro-agent

程式在 [`ro_agent/src/ro_agent`](ro_agent/README.md)（Python），透過具名管道和 client 的外掛介面溝通，不讀記憶體，也不碰封包。

| 功能 | 程式 |
| --- | --- |
| 打怪、撿物、補血、逃命、組隊的判斷 | `behavior/`：`combat.py`、`loot.py`、`recovery.py`、`escape.py`、`party.py` |
| 回城：存倉、賣、買、鑑定、修理、傳送 | `behavior/town/` |
| 轉職、伊甸園和劇情任務 | `behavior/job_quest/`，步驟在 [`job_quests/`](ro_agent/job_quests/README.md)、[`eden_quests/`](ro_agent/eden_quests/README.md)、[`story_quests/`](ro_agent/story_quests/README.md) |
| 讀 `設定.yaml`、檢查欄位 | `config/` |
| 視窗的五個頁面 | `ui/` |
| client 端的外掛介面、權限和遊戲內面板 | [`ro_client/src/plugins`](ro_client/src/plugins/README.md)、[`ro_client/src/game_api`](ro_client/src/game_api/README.md) |

### 工具、資料與測試

| 用途 | 程式 |
| --- | --- |
| 列出、解出、打包、替換 GRF 裡的檔案 | [`tools/src/grf_tool.cpp`](tools/src/README.md) |
| 產生職業、物品、任務、世界地圖等資料表，以及封包程式碼 | [`tools/datagen`](tools/datagen/README.md) |
| NPC 對話和名稱的中文 | [`tools/twro_text`](tools/twro_text/README.md) |
| AI 放大的 HD 材質包 | [`tools/hd`](tools/hd/README.md) |
| 讓 AI 工具操作 client、實機情境測試 | [`tools/mcp`](tools/mcp/README.md)、[`tools/mcp/scenarios`](tools/mcp/scenarios/README.md) |
| 資源瀏覽器 | [`ro_studio/src`](ro_studio/src/README.md) |
| C++ 測試 | [`ro_client/tests`](ro_client/tests/README.md)、[`ro_core/tests`](ro_core/tests/README.md)、[`ro_city/tests`](ro_city/tests/README.md) |
| C# 測試 | [`ro_server/tests`](ro_server/tests/README.md) |
| 錄封包、和 rAthena 比對、大量假玩家 | [`ro_server/tools`](ro_server/tools/README.md) |
| 本機 rAthena 的 Docker 設定 | [`server`](server/README.md) |

每支執行檔的進入點、建置開關和設計文件見 [程式總覽](docs/2-dev/25-programs/251-programs-overview-and-build.md)。

## 開發

| 想做的事 | 文件 |
| --- | --- |
| 第一次架設開發環境 | [建置指南](docs/1-guide/101-build-server-and-client.md) |
| 改 client：畫面、視窗、特效 | [Client 開發指南](docs/2-dev/21-client/211-client-development.md) |
| 改 server：規則、技能、資料庫 | [Server 開發指南](docs/2-dev/22-server/221-server-development.md) |
| 兩邊一起改：新封包、同時測試 | [Client 與 Server 共同開發](docs/2-dev/201-client-server-co-development.md) |
| 加新的 NPC、任務、劇情 | [新增劇情流程](docs/2-dev/23-story/231-adding-story-quests.md) |
| 查每個職業怎麼轉職，有截圖 | [轉職總覽](docs/1-guide/11-job-change/111-job-change-basics.md) |
| 自動測試每個職業的轉職流程 | [轉職流程與測試](docs/2-dev/23-story/238-job-paths.md) |
| 加新物品、魔物、圖檔 | [內容製作指南](docs/2-dev/23-story/233-content-pipeline.md) |
| 送 PR | [CONTRIBUTING.md](CONTRIBUTING.md) |

一個功能從頭到尾是這樣走的：

```mermaid
flowchart LR
    A["查資料<br/>原始碼、網站、遊戲"] --> B["決定編號和封包"]
    B --> C["做 server<br/>寫測試"]
    C --> D["做 client<br/>看畫面"]
    D --> E["兩邊一起測"]
    E --> F["更新文件"]
```

**隔一段時間再回來開發**，照這個順序：

1. `git pull`，再 `git submodule update --init --recursive`。
2. 看還有什麼沒做：client 看 [功能索引](docs/3-features/README.md) 和 [覆蓋率](docs/4-status/42-coverage/421-client-coverage.md)，server 看 ro_server 現況（未公開） 和 [跟 rAthena 的差異](docs/4-status/42-coverage/426-rathena-diff.md)。
3. 兩邊都建置一次，跑 `ctest --test-dir build -C Release` 和 `dotnet test ro_server/RoServer.slnx -c Debug`。全部通過再開始改。
4. 改完再跑一次同樣的測試，並更新文件。GitHub 上的 workflow 只能手動觸發，測試都在自己電腦跑。

### 新增劇情

劇情是 C# 寫的 NPC，改完不用重開 server 就會生效。下面是 [教學](docs/2-dev/23-story/231-adding-story-quests.md) 裡的範例「失蹤的信差」：在普隆德拉接任務、到野外找人打怪、回城領獎。[程式和測試](docs/2-dev/23-story/examples/courier-story/)都附在 repo 裡，複製過去就能跑。

| 接任務 | 到野外找人 | 任務視窗 |
| --- | --- | --- |
| ![接任務的對話](docs/images/story_accept.jpg) | ![野外的 NPC](docs/images/story_field.jpg) | ![任務視窗](docs/images/story_quest.jpg) |

### 劇情參考的網站

查劇情流程、前置條件和 NPC 位置時參考這些網站。感謝整理攻略的玩家。

**台服（繁體中文）**

| 網站 | 內容 |
| --- | --- |
| [巴哈姆特 RO 哈啦板](https://forum.gamer.com.tw/B.php?bsn=4212) | 各 EP 主線、每日、新手任務，最完整。[新手到 EP14.3 統整](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439612)、[EP16.1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=410691)、[EP17.2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=429498)、[EP18](https://forum.gamer.com.tw/C.php?bsn=4212&snA=431256)、[EP19](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=16596)、[EP20](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436659)、[EP21](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438145) |
| [銀雪的 RO 筆記本](https://ro.ginyuki.com/) | 劇情任務、轉職、[版本年表](https://ro.ginyuki.com/ep) |
| [仙境全書](https://ro.ntome.com/) | 轉職攻略、伊甸園看板任務 |
| [卡哞哞任務筆記](https://s010381.blogspot.com/) | 經典任務的座標和步驟 |
| [天空公會任務資料站](https://sites.google.com/view/rosky/book/quest) | EP16.1 之後的任務與座標 |
| [巴哈攻略百科](https://acg.gamer.com.tw/wikimenu.php?s=4708) | 早期任務列表 |
| [PTT RO 板](https://www.ptt.cc/bbs/RO/) | 玩家整理與討論 |
| [GNJOY 官方公告](https://ro.gnjoy.com.tw/Notice/Notice_List?type=4) | 開放日、等級與前置條件 |
| [舊官方任務介紹（Wayback）](https://web.archive.org/web/20160607012721/http://ro.gnjoy.com.tw:80/guide/mission.aspx) | 33 個經典任務 |

**其他地區**：[iRO Wiki](https://irowiki.org/wiki/Episode) · [iRO 官方更新頁](https://renewal.playragnarok.com/news/) · [Divine Pride](https://www.divine-pride.net/database/quest) · [RateMyServer](https://ratemyserver.net/quest_db.php) · [Inven](https://www.inven.co.kr/board/ro/1951)（韓文） · [MuhRO Wiki](https://wiki.muhro.eu/) · [jRO 攻略 wiki](https://wikiwiki.jp/roquedata/)（日文） · [RO 小冊子](https://ro.dvg.cn/)（簡體中文）

repo 只放網址和自己寫的摘要，不放攻略的文字或截圖，多數網站也不允許轉載。哪一類任務先看哪個網站，見 [來源目錄](docs/2-dev/23-story/236-quest-sources.md)；EP1.0 到 CH1 的日期、主線順序和對應的腳本，見 [任務年表](docs/2-dev/23-story/237-quest-history.md)。

### 參考的專案

| 專案 | 參考的內容 |
| --- | --- |
| [rAthena](https://github.com/rathena/rathena) | 遊戲規則、封包、資料庫、NPC 腳本 |
| [Hercules](https://github.com/HerculesWS/Hercules) | 封包結構 |
| [roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy) | 介面行為、特效、檔案格式 |
| [rustnarok-client](https://github.com/kindraywind/rustnarok-client) | 特效、GR2 模型 |
| [korangar](https://github.com/vE5li/korangar) | 地圖繪製、光影 |
| [open-midgard](https://github.com/Sziadan/open-midgard) | client 行為 |
| [OpenKore](https://github.com/OpenKore/openkore) | 封包流程、尋路 |
| [WARP](https://github.com/Neo-Mind/WARP) | 各版本 client 的差異 |
| [Ragnarok Research Lab](https://ragnarokresearchlab.github.io/) | 檔案格式說明 |

固定的 commit 見 [上游版本](docs/5-research/501-repos.md)，比較筆記見 [研究索引](docs/5-research/README.md)。

## 參與翻譯

NPC 對話、NPC 名、怪物名和系統訊息的中文都在 `tools/twro_text/tables/*.tsv`，大部分是 AI 先翻、再人工抽查，一定還有不通順或譯錯的地方，**歡迎一起修**。每列是「類型、英文原文、中文」三欄，只要改中文那欄，改完跑一次檢查再送 PR。格式和規則見 [CONTRIBUTING.md](CONTRIBUTING.md#翻譯)。

程式的 PR 也歡迎，送之前請看 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 目錄

每個資料夾都有 README.md，說明底下每個檔案實作什麼、從哪裡開始看、改的時候要注意什麼。

| 目錄 | 用途 |
| --- | --- |
| [`ro_core/`](ro_core/README.md) | 共用核心：GRF、SPR／ACT、RSW／GND／RSM、GR2、封包編解碼、連線 |
| [`ro_client/`](ro_client/README.md) | SDL3＋OpenGL 遊戲 client |
| [`ro_city/`](ro_city/README.md) | 3D 地圖：讀檔與繪圖函式庫、匯出工具、檢視器、Blender 建模腳本 |
| [`ro_studio/`](ro_studio/README.md) | Qt 6 資源瀏覽、紙娃娃、物品列表 |
| [`ro_agent/`](ro_agent/README.md) | Python 自動遊玩程式：行為、設定格式、現成方案、視窗、打包 |
| [`tools/`](tools/README.md) | 命令列工具、資料產生器、翻譯表、測試腳本、自動控制介面 |
| [`protocol/`](protocol/README.md) | 封包定義與封包長度表 |
| [`server/`](server/README.md) | 本機 rAthena＋MariaDB 的 Docker Compose 設定 |
| [`ro_server/`](ro_server/README.md) | C# 自研伺服器（login／char／map、腳本相容層、Game API、測試與比對工具） |
| [`upstream/`](upstream/README.md) | 九個參考專案（Git submodule，唯讀） |
| [`docs/`](docs/README.md) | 使用手冊、開發文件、功能說明、研究筆記 |
| `CMakeLists.txt` | C++ 部分的建置入口，各程式的開關在這裡 |

## 授權

本專案以 [GNU GPL 第 3 版或更新版本](LICENSE)（GPL-3.0-or-later）授權。參考專案和第三方套件的授權與聲明見 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

遊戲資源和從它們產生的東西（包括 HD 材質包）不在本授權範圍內，著作權屬於 Gravity Co., Ltd.，請不要放進 repo 或散佈。

感謝[參考的專案](#參考的專案)公開的研究和程式碼。
