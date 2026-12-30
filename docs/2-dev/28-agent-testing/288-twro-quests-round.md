# 288 twRO 任務：分工、檔案格式、完成標準

2026-12-29 開始。使用者要的是「開啟多 agent 來完成所有任務」。[507](../../5-research/507-twro-quest-list.md) 列出 twRO 伊甸園以外的任務，這一輪把**伺服器有腳本的**寫成 ro-agent 會做的任務。伺服器沒有腳本的（EP19 以後）不在這一輪。

## 1. 兩種任務，兩個資料夾

| 種類 | 寫在哪裡 | 格式 | 玩家的設定 |
| --- | --- | --- | --- |
| 可以重做，打怪拿經驗 | `ro_agent/exp_quests/*.yaml` | [exp_quests/README](../../../ro_agent/exp_quests/README.md) | `exp_quests` |
| 只做一次，或是一串對話、收集、跑腿 | `ro_agent/story_quests/*.yaml` | 同 [eden_quests/README](../../../ro_agent/eden_quests/README.md)，步驟同 [job_quests/README](../../../ro_agent/job_quests/README.md) | `story_quests`（新的） |

`story_quests` 一個檔是一段：做完會留下任務或變數、下一段接得上，大約 5 到 30 個步驟。檔名是 `<章>_<兩位數>_<英文短名>.yaml`，例如 `ep14_3_01_rift.yaml`、`rockridge_02_mine.yaml`，照檔名順序做。最外層除了 eden_quests 的欄位，另外寫：

| 欄位 | 內容 |
| --- | --- |
| `chapter` | 哪一章，給玩家看的中文，例如 `EP14.3 夢羅克`。同一章每個檔都一樣 |
| `after` | 要先做完哪一段，寫它的 `name` |
| `opens` | 做完以後打得開什麼：地圖、副本或每日任務，中文。只給人看，會列在「範本」的清單裡 |

每日的打怪任務要先做完某一章才接得到時，在 `exp_quests` 的檔案最外層寫 `after: <story 的 name>`。

`story_quests` 設定（`設定.yaml` 和方案都能寫，預設關）：

```yaml
story_quests: true                     # 依等級一章一章做
story_quests: { chapters: [EP14.3 夢羅克, EP15.1], never: [], max_min: 120, max_deaths: 3, from_zeny: 50000 }
```

## 2. 完成標準

一段任務要這樣才算「完成」：

1. 產生器檢查通過：NPC、任務編號、選項的中英文、物品、數量都對得上腳本。
2. 測試伺服器上，角色從第一句話走到最後一句，中間沒有人幫忙。**開始前**可以用 GM 給等級、職業、裝備、Zeny 和任務要交的材料，也可以把前面幾段的任務和變數設成做完；開始後不行。
3. 要打 10 隻以上的，看到角色到了地圖、打死第一隻而且計數有動，就可以在資料庫把隻數補滿，再讓角色自己回去交。
4. 寫進 `results/quests-<代號>.md`：測了哪幾段、幾分鐘、開始前設了什麼、沒測到什麼。

單人過不了的（要組隊的副本、要別的玩家幫忙的），寫明原因就好，不要硬做。

## 3. 分工

| 代號 | 範圍 | 腳本 |
| --- | --- | --- |
| `story` | `story_quests` 的設定、引擎、產生器、清單；第一章 EP14.3 和它的每日任務 | `quests_14_3.txt`、`quests_14_3_bis.txt` |
| `illus` | 幻影地圖自己的劇情和每日任務；幻影調查團還沒走通的五張圖 | `quests_illusion_dungeons.txt`、`illusion_investigation.txt` |
| `epth` | EP13.1、13.2、13.3，貓咪島，德瓦他 | `quests_13_1.txt`、`quests_13_2.txt`、`quests_dicastes.txt`、`quests_malangdo.txt`、`quests_dewata.txt` |
| `epfo` | 穆拉村、馬來港、埃克拉珠、石溪鎮 | `quests_mora.txt`、`quests_malaya.txt`、`quests_eclage.txt`、`quests_rockridge.txt` |
| `epfi` | EP15.1、15.2 | `quests_15_1.txt`、`quests_15_2.txt` |
| `epfo` | 洛克理奇、馬來港、埃克拉珠、穆拉：進城和打開每日任務的劇情、每日任務、討伐任務。見[結果](results/quests-epfo.md) | `story_quests/rockridge_*`、`malaya_*`、`eclage_*`、`mora_*`，`exp_quests/rockridge.yaml`、`malaya.yaml`、`eclage.yaml` 等 | 還沒測完的、做不到的和沒寫的，原因見[結果 §3](results/quests-epfo.md#3-沒做完和做不到的) |
| `epsi` | EP16.1、16.2 | `quests_16_1.txt`、`quests_16_2.txt` |
| `epse` | EP17.1、17.2 | `quests_17_1.txt`、`quests_17_2.txt` |
| `epei` | EP18，時間庭園，Base 200 以上還沒做的 | `quests_18.txt`、`garden_of_time.txt`、`quests_dungeons_200.txt` |

第二批，前面有人做完再開：

| 代號 | 範圍 |
| --- | --- |
| `towns` | 城鎮的老任務，先做會開地圖的：無名島、毀葛、拉赫、菲音斯、莫斯科比亞、里希塔樂鎮 |
| `inst` | 副本：建房間、進場、照順序打王，先做低等的 |

先做每日任務經驗多的、會開地圖的；同一章裡給的東西沒用又很長的支線放最後。時間不夠時，寫清楚還差哪幾段。

## 4. 結果

各組做完一段就改這張表。

| 代號 | 完成 | 檔案 | 還沒做 |
| --- | --- | --- | --- |
| `epth` | EP13.1 到異界、三族的語言和戒指，EP13.2 兩段劇情和收集龍蛋，EP13.3 進艾爾迪卡斯特、督察的密令、公告任務 31 個；綿綿島 1 段加每日；德瓦他 2 段。見[結果](results/quests-epth.md) | `story_quests/ep13_*`、`malangdo_*`、`dewata_*`，`exp_quests/dicastes_*` | 給得少或一個人要好幾個小時的支線，原因見[結果 §5](results/quests-epth.md#5-沒有寫的) |
| `epfi` | EP15.1、15.2 主線走到底，支線兩段（電梯、失蹤記者）、查理斯頓的危機，每日任務 4 個，打怪任務 6 個 | `story_quests/ep15_1_*.yaml`、`ep15_2_*.yaml`，`exp_quests/verus.yaml`、`verus_core.yaml`、`brigan.yaml`。實測見 [quests-epfi](results/quests-epfi.md) | 中央實驗室、最後的房間（副本）、地下碉堡第 1–4 天、綠洲保安隊的委託，原因見 [quests-epfi §4](results/quests-epfi.md#4-沒有寫的和原因) |
| `story` | 劇情任務的產生器、設定 `story_quests`、引擎。EP14.3 五段劇情，和它打開的每日任務 7579、7581，[實測](results/quests-story.md) | `ro_agent/story_quests/ep14_3_01_rift` 到 `ep14_3_05_specimens`、`ro_agent/exp_quests/ep14_3.yaml`、`tools/datagen/build_agent_story_quests.py` | 7581 只用素質拉高的角色測過。7583 要 EP14.2 的劇情。7593 到 7600 是魔神殿副本，要隊伍 |
| `towns` | 巴西三段劇情，加上一天一次的找小狗；里希塔樂、拉赫、莫斯科、夢羅克、毀葛各一段，艾音布羅克三段；夢羅克金字塔夢魘的兩個每日打怪。見[結果](results/quests-towns.md) | `ro_agent/story_quests/` 的 `brasilis_*`、`lighthalzen_*`、`rachel_*`、`moscovia_*`、`morocc_*`、`einbroch_*`、`hugel_*`，`ro_agent/exp_quests/nightmare.yaml` | 里希塔樂的企業任務、毀葛的艾倫和生物研究者沒有寫，材料多、經驗少。拉赫神殿、菲音斯兄妹、索爾火山基地、無名島的劇情要伺服器先累積五億 Zeny 捐款，做不了 |
| `epsi` | EP16.1 主線四段、支線六段、每日任務八個；EP16.2 主線四段、支線兩段、每日任務八個；打怪的每日任務三組，[實測](results/quests-epsi.md) | `ro_agent/story_quests/ep16_1_*`、`ep16_2_*`、`ro_agent/exp_quests/prison.yaml`、`richard.yaml`、`werner.yaml` | 理查家的十種族只寫了動物和昆蟲。米洛的點心、槍械回收、軍事基地和寵兒的每日任務不做，理由寫在實測紀錄。Base 180 以下只測了 EP16.1 主線的前三段 |
| `epse` | EP17.1 主線九段、每日任務兩個、打怪的每日任務兩個；EP17.2 主線六段、支線五段、水上花園的每日任務、大宅打怪的每日任務 11 筆，[實測](results/quests-epse.md) | `ro_agent/story_quests/ep17_1_*.yaml`、`ep17_2_*.yaml`，`ro_agent/exp_quests/cor.yaml`、`maison.yaml` | 有些要再進記憶迷宮的每日任務沒寫：柯爾的 16361、斯威蒂的 18022 和 18024、困難的水上花園 16433、飼養場的 8588、`OsOccupation` 的 12454。原因在結果文件 §7 |
| `epei` | EP18 主線八段從頭到尾、十件支線、另外三段、每日任務七個和灰狼村四個打怪任務；時間庭園一段、塞爾彭斯的每日委託和八個打怪任務；魯杜斯、尼芙菲姆、廢棄研究所四個每日任務，[實測](results/quests-epei.md) | `ro_agent/story_quests/ep18_*.yaml`、`garden_*.yaml`、`dun200_*.yaml`，`ro_agent/exp_quests/wolfvill.yaml`、`garden.yaml` | 欺瞞的別墅要兩個人；聖域淨化的後半要輸入守衛在頭上說的安全碼，前半做得到（[實測](results/quests-more-purify.md)，`ep18_98_purification`）。塞爾彭斯的 12643 要自己收。只用素質拉高的 Base 255 角色測過 |
| `epfo` | 洛克理奇、馬來港、埃克拉珠、穆拉四個城進城的劇情、每日任務和討伐任務，[實測](results/quests-epfo.md) | `ro_agent/story_quests/` 的 `rockridge_*`、`malaya_*`、`eclage_*`、`mora_*`，`ro_agent/exp_quests/` 對應的檔案 | 凱特倫的果汁粉、小白和朋友：官方腳本有錯，做不完。其他見結果 §3 |
| `illus` | 五張圖的幻影調查；月夜貓、極凍幻影、第250頁、深淵海底洞穴、泰迪熊、死寂良龜村、螞蟻地獄七章劇情和每日任務；盧安達的四張委託 | [quests-illus](results/quests-illus.md) | 幻影石的兩個、一千萬滴血的頭目、盧安達自己的劇情，原因見結果 §6 |
| `inst` | 波利村（Base 55 到 60）、莎拉的記憶（Base 120 到 146），都是每天一次；全部副本的清單和不做的原因，見[結果](results/quests-inst.md) | `ro_agent/story_quests/instance_01_poring_village.yaml`、`instance_02_sara.yaml` | 莎拉的記憶沒有不中斷跑完過一次，一個小時很緊。幽靈皇宮測過以後拿掉。其他的要隊伍、頭目太硬，或只有週末開 |
| `lhz` | 里希塔樂的提供武器、潛入活體研究所、秘密之翼、總統，[實測](results/quests-more-lhz.md) | `story_quests/lighthalzen_02_*` 到 `lighthalzen_05_*` | 「提供武器」是分段接起來的。`:8516` 那 200,000 Base 要毀葛的叛軍任務 |
| `thana` | 達納托斯塔「布魯德的委託」，[實測](results/quests-more-thana.md) | `story_quests/thanatos_01_seals.yaml` | 塔頂的頭目沒有任務經驗，要先湊四個碎片，沒寫 |
| `purify` | 聖域淨化前半，每天一次，[實測](results/quests-more-purify.md) | `story_quests/ep18_98_purification.yaml` | 後半的安全碼是守衛在頭上說的，讀不到 |

## 5. 交付前的檢查

2026-12-30，十組都併進來以後跑的，全部沒有失敗：

| 檢查 | 結果 |
| --- | --- |
| ro-agent 整套（含真的 C++ 外掛主機） | 9,212 個通過，48 分鐘 |
| 打包後的檢查 `tests/release` | 28 個通過 |
| `ro_server` 整套 | 6,677 個通過 |
| C++ 客戶端 `ctest` | 178 個通過，1 個略過（`ro_build_hd_pack_selftest`） |
| 客戶端模組表、封包處理表 | 18 個、187 個，和預期相同 |

交付時共有 189 段劇情任務（`story_quests/`）和 308 個經驗任務（`exp_quests/`）。實測的角色大多把素質調高，一般角色打不打得過，各組的結果檔寫了哪些沒有測。

同一天再加上 `lhz`、`thana`、`purify` 三組以後，ro-agent 整套重跑一次：9,236 個通過，34 分鐘。工作資料夾裡沒有 rAthena 而略過的 3 個，另外在主資料夾跑過，也通過。這時有 195 段劇情任務，經驗任務還是 308 個。`ro_server` 和客戶端沒有改，沒有重跑。
