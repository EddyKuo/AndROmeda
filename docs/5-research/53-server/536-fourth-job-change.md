# 536 四轉怎麼轉：各國官方條件、直接轉職和 ro_server 的做法

2026-12-26 整理。rAthena 除了魂靈師以外沒有四轉的轉職腳本，拳皇和獵靈士也沒有。使用者決定在 ro_server 放一位直接轉職的 NPC。這份記錄官方規則，以及 NPC 照了哪些。所有網頁都在 2026-12-26 讀過。標「推論」的是從資料推出來的，官方沒有這樣寫。

每個職業的起始 NPC、座標、步驟和材料已經寫在 239 twRO 四轉任務清單（未公開），這裡不重抄。

## 1. 結論

| 項目 | 官方 | ro_server 的 NPC |
| --- | --- | --- |
| 等級 | Base 200、Job 70；召喚師 Job 60 | 相同 |
| 前一職業 | 13 個一般職業必須是轉生過的三轉 | 相同，沒轉生的不收 |
| 技能點 | 要用完 | 相同 |
| 坐騎 | 任務中要下龍、下魔導機甲 | 騎著任何東西都不能轉。手推車、獵鷹、狼可以留著 |
| 前置劇情 | 部分職業要先做完大型劇情 | 不用 |
| 任務、副本、材料 | 有，每個職業不同 | 不用 |
| 費用 | 任務不收費；iRO 的跳過服務收 100 個 Nyangvine | 不收費 |
| 獎勵 | 沙漏項鍊（490087） | 相同 |
| 轉職之後 | Job 回到 1，技能留著，得到 7 點特性素質點 | 相同，由伺服器的 `jobchange` 處理 |
| 拳皇、獵靈士 | Base 99、Job 50，沒有道具獎勵 | 相同 |

## 2. 官方條件

### 2.1 台服（twRO）

出處是銀雪 Ginyuki 的 19 篇轉職筆記，網址列在 239 §8（未公開）。台服官網的四轉介紹頁內文讀不到。

- 轉生過的三轉，Base 200、Job 70。召喚師是 Job 60。
- 技能點用完，下坐騎。手推車不用卸。
- 完成後每個職業都拿到沙漏項鍊。
- 沒轉生過的三轉，要先到普隆德拉市政廳找巴希莉補轉生。嬰兒職業要先獨立。

### 2.2 韓服（kRO）

官網和 namu.wiki 都擋自動讀取（HTTP 403），下面兩筆是 PTT 上的翻譯。

- 2020-05-27 開發筆記：BaseLv 200、JobLv 70 才能四轉，Base 上限 250，六種特性素質取代一般素質點。[PTT M.1590572339](https://www.ptt.cc/bbs/RO/M.1590572339.A.FCB.html)
- 2020-09-16 改版：只收轉生過的三轉，BaseLv 200、JobLv 70 以上。沒轉生的會被帶去市政廳辦理補轉生。[PTT M.1600173308](https://www.ptt.cc/bbs/RO/M.1600173308.A.D29.html)

### 2.3 日服（jRO）

- 官網列出 13 個職業，條件全部是「BaseLv200/JobLv70」。剛開放時上限是 BaseLv 220、JobLv 40。[4次職実装](https://ragnarokonline.gungho.jp/special/4th_classes/)
- 擴充職業的四轉在 2023-11-28 開放，Base 和 Job 都要到上限；開放後上限是 BaseLv 250、JobLv 50。[4Gamer](https://www.4gamer.net/games/001/G000183/20231128045/)
- 玩家筆記：技能點沒用完、帶著手推車或叫出生命體時不能轉，負重不必是 0。手推車這一點和台服、iRO 不同。[mm1re](https://mm1re.net/ro1-52/10338/)、[betoeki](https://betoeki.livedoor.blog/archives/17894968.html)、[pororis](https://pororis.hatenablog.com/entry/2023/02/02/174138)

### 2.4 iRO

- 各職業的任務說明（`https://irowiki.org/wiki/<職業>_Job_Change_Guide`）：Base 200；龍爵和十字影武寫 Job 70，其他多半寫 Job 60，並提醒「強烈建議 70，不然少掉的技能點拿不回來」。獎勵只有沙漏項鍊和轉職本身。
- [Classes](https://irowiki.org/wiki/Classes) 頁寫四轉是 200/70，轉職後 Job 從 1 開始，上限 260/55。
- 禁咒魔導士和元素支配者要先做完 Legacy of the Wise One（EP17.2）。
- 龍爵要先下龍，機甲神匠要先下魔導機甲，生命締造者不用卸手推車。
- 拳皇和獵靈士：Base 99、Job 50，前一職業是拳聖、悟靈士，任務只要打怪，沒有道具獎勵。

iRO 任務可以在 Job 60 開始，台服、韓服、日服都要 70。ro_server 跟台服，用 70。

## 3. 直接轉職：別人怎麼做

| 伺服器 | 誰來轉 | 條件和費用 | 給什麼 |
| --- | --- | --- | --- |
| iRO 官方 | 每個轉職 NPC 旁邊的 Valkyrie's Whisper | 四轉 100 個 Nyangvine；轉生過、技能點用完；不看前置劇情 | 不給沙漏項鍊 |
| GNJOY Asia 官方 | Valhyroe's Whisper，只到三轉 | 25 個 Nyangvine，只收轉生過的 | 不給青蘋果戒指和職業頭飾 |
| Freya（私服） | 普隆德拉噴水池 160,192 的 Job Master | 免費；四轉 200/70，只收轉生過的三轉；拳皇、獵靈士 99/50；召喚師 200/60 | 沒寫 |
| rAthena `npc/custom/jobmaster.txt` | 預設沒有載入的 Job Master | 四轉 200/70，召喚師 200/60；技能點用完，不能有坐騎、手推車、獵鷹 | 可以設定要不要給沙漏項鍊 |

出處：[iRO 跳過轉職任務](https://irowiki.org/wiki/Fourth_Class_Job_Change_Quest_Skip)、[GNJOY Asia 公告 95](https://ro.gnjoy.asia/news/detail.php?id=95)、[Freya wiki](https://freyawiki.ragnarevival.com/doku.php/jobs)、`upstream/rathena/npc/custom/jobmaster.txt`。

台服導航表裡的「巴希莉的悄悄話」和 iRO 的 Valkyrie's Whisper 站在一樣的位置，應該是同一個 NPC（推論）。

rAthena 的 [issue 8271](https://github.com/rathena/rathena/issues/8271) 也在問官方四轉任務，回覆是沒有人做好免費公開的版本。

## 4. 轉職之後

- **特性素質點**：轉職當下 7 點，之後每級 3 點，每 5 級多 4 點，Base 250 時共 197 點，每點素質花 1 點，上限 100。[iRO Wiki：Stats](https://irowiki.org/wiki/Stats)。rAthena 的 `trait_points_job_change: 7` 加上 `statpoint.yml` 的 190 點，一樣是 197；上限是 110（`max_trait_parameter`），和 iRO 不同。
- **AP**：每個四轉職業上限 200。[iRO Wiki：Activity Points](https://irowiki.org/wiki/Activity_Points)
- **等級上限**：rAthena `job_exp.yml` 是 275/60，比上面各服開放當時高。
- **沙漏項鍊**（490087，`4th_Q_Necklace`）：六種特性素質各 +6，Job 每 5 級少 1，重量 0，要 Base 200，不能交易。[Divine Pride](https://www.divine-pride.net/database/item/490087)
- **`jobchange`**：Job 變 1、Job 經驗歸零，學過的技能和素質都留著，穿不了的裝備會脫下來。rAthena 對沒轉生的角色另外補 52 點素質點，因為我們只收轉生過的，用不到。

## 5. ro_server 的 NPC

「四轉轉職官」站在普隆德拉南門內 `prontera` 160,38，腳本是 `ro_server/data/import/npc/fourth_job_tw.txt`，自己寫的，沒有抄 rAthena。

選這個位置的理由：

- 離南邊的儲存點（150,33）10 格，旁邊就是卡普拉，倉庫裡的東西隨手能拿。
- 離南門 12 格，出門就是免費傳送師，從別的城回來或轉完職出去練功都順路。
- 不擋正中央的路，附近也沒有別的 NPC 擠在一起。

流程只有一次對話。缺什麼會一次列完；都符合就說明轉職的影響，問一次「是，現在就轉職／我再想想」。按下去之前會再檢查一次，因為選單開著的時候狀態可能變了。

### 收哪些職業

| 前一職業 | 四轉 | 前一職業 | 四轉 |
| --- | --- | --- | --- |
| 盧恩騎士 | 盧恩龍爵 Dragon Knight | 十字斬首者 | 十字影武 Shadow Cross |
| 皇家禁衛隊 | 帝國聖衛軍 Imperial Guard | 魅影追蹤者 | 深淵追跡者 Abyss Chaser |
| 咒術士 | 禁咒魔導士 Arch Mage | 拳皇 | 天帝 Sky Emperor |
| 妖術師 | 元素支配者 Elemental Master | 獵靈士 | 契靈士 Soul Ascetic |
| 遊俠 | 風鷹狩獵者 Windhawk | 日影忍者（Kagerou） | 流浪忍者 Shinkiro |
| 宮廷樂師 | 天籟頌者 Troubadour | 月影忍者（Oboro） | 疾風忍者 Shiranui |
| 浪姬舞者 | 樂之舞靈 Trouvere | 叛亂者 | 夜行使 Night Watch |
| 大主教 | 樞機主教 Cardinal | 擴充型超級初學者 | 終極初學者 Hyper Novice |
| 修羅 | 聖裁者 Inquisitor | 召喚師 | 魂靈師 Spirit Handler |
| 機械工匠 | 機甲神匠 Meister | 拳聖 | 拳皇 Star Emperor（三轉） |
| 基因學者 | 生命締造者 Biolo | 悟靈士 | 獵靈士 Soul Reaper（三轉） |

四轉的中文名稱都在台服客戶端的文字表裡核對過。

生命締造者的完整任務（`RoServer.Content` 的 `BioloJobQuest`）和魂靈師的 rAthena 任務照樣可以做，不一定要找這位 NPC。

## 6. 實測

2026-12-26 在另外開的 ro_server 上，由 ro-agent 自己從城裡走過去轉職，角色的職業和等級事先寫進資料庫，沒有從頭練上來。

| 前一職業 | 轉成 | 結果 |
| --- | --- | --- |
| 盧恩騎士、大主教、十字斬首者、機械工匠、基因學者 | 盧恩龍爵、樞機主教、十字影武、機甲神匠、生命締造者 | 轉職成功，Job 1、7 點特性素質點、拿到項鍊 |
| 日影忍者、召喚師 | 流浪忍者、魂靈師 | 相同 |
| 悟靈士 | 獵靈士 | 轉職成功，沒有項鍊 |

盧恩龍爵再登入一次，把 7 點特性素質點配成 POW 4、CON 3，又學了雙向防禦 5 級。實測時發現兩個問題，都修好了：

- ro_server 登入時把特性素質的下一點花費送成 0，客戶端以為已經點滿，重新登入後一點都配不了。現在照 rAthena 的 `clif_initialstatus` 送實際花費。
- ro-agent 會把沙漏項鍊當成沒用的裝備賣掉。現在飾品欄有空位就戴上，也不會賣。

其他 14 種和騎著坐騎去找 NPC 的情況，當時只有單元測試（`FourthJobNpcTests.cs`，22 種都有）。同一天稍晚實測，14 種都轉成，騎龍的角色也會先下坐騎再轉（[四轉實測](../../2-dev/28-agent-testing/results/fourthlive.md)）。

## 7. 還沒有的

- 沒轉生的三轉不能補轉生。官方有市政廳的巴希莉，ro_server 沒有。
- 官方的 Lv 200 信件和導航卷軸沒有做。
- 其他 17 種四轉任務沒有做，清單在 239（未公開）。
