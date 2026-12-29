# 504 各職業的配點與技能

2026-12-26 整理。94 個職業、293 套配點，從初學者到四轉，每套都附來源。ro-agent 的 `build: 自動`（[265 §5.11](../2-dev/26-agent/265-agent-control-files.md)）照這裡的資料點素質、特性和技能。

正本是 `ro_agent/builds/*.yaml`，§5 的表由 `tools/datagen/build_agent_builds.py` 產生，要改請改正本。

## 1. 資料怎麼來

| 來源 | 用在哪裡 | 可信到什麼程度 |
| --- | --- | --- |
| [iRO Wiki](https://irowiki.org/wiki/Main_Page) 與它的 classic 區 | 一轉到三轉的配點，439 處引用 | 復興後的頁面寫得完整。classic 區是復興前的規則，只拿來對照舊流派 |
| [MuhRO Wiki](https://wiki.muhro.eu/)、[Freya Wiki](https://freyawiki.ragnarevival.com/) | 四轉的特性點與技能 | 私服，裝備和倍率跟官方不同；配點的順序可以參考 |
| [巴哈姆特 RO 哈啦板](https://forum.gamer.com.tw/B.php?bsn=4212) | twRO 玩家的四轉配點，2021 到 2026 年 | 最接近台灣版本。舊文寫的是 250 級上限，總點數比現在少 |
| [idRO Wiki](https://idrowiki.org/)、[PTT RO 板](https://www.ptt.cc/bbs/RO/index.html)、[菲律賓指南](https://ragnarok-guide-phillippines.blogspot.com/) | 補足前面沒有的流派 | 零散，多半只有一篇講到 |

配點沒有參考韓文、日文、葡萄牙文和泰文的站，YouTube 影片也沒有看。韓文站後來補讀過，只用在 §6 的放招順序。網頁都在 2026-12-26 讀取。§5 標「推論」的，表示沒有現成攻略寫出那組數字，是照來源提到的主力技能和本機規則推出來的。

## 2. 這台伺服器給多少點

| 階段 | 等級上限 | 技能點 | 素質上限 | 特性點 |
| --- | --- | --- | --- | --- |
| 初學者、一轉 | 99／50 | 9、49 | 99 | — |
| 二轉 | 99／50 | 49 | 99 | — |
| 進階二轉 | 99／70 | 69 | 99 | — |
| 三轉 | 200／70 | 69 | 130 | — |
| 四轉 | 275／60 | 59 | 130 | 每項上限 110，275 級時共 292 點（表列 285，轉職送 7） |

全部的人都要到 Job 50 才能二轉，所以一轉的 49 點一定花得完。技能表照這個前提排。劇情任務教的技能不花點數，表裡不列。

`ro_agent/tests/unit/config/test_build_careers.py` 會把每套配點從初學者走到最高轉，逐級檢查：前置技能齊了才學、點數沒有剩、素質和特性不超過上限、特性點全部用完、任務技能沒有拿點數去學，以及每次轉職後 Job 15 以前至少學到一招新職業的技能。

## 3. 四轉的特性點

六項特性都是一點換一點，差別只在先後：

| 流派 | 先點 | 再點 | 剩下的 |
| --- | --- | --- | --- |
| 物理，主力技能會爆擊 | POW | CRT | CON |
| 物理，主力技能不會爆擊 | POW | CON | CRT 或 STA |
| 魔法 | SPL | CON | STA 或 WIS |
| 輔助、坦 | STA | WIS 或 CON | 看副手技能 |

技能會不會爆擊，看 rAthena `db/re/skill_db.yml` 的 `DamageFlags: Critical`。CRT 加的是爆擊傷害，主力技能不會爆擊時幾乎沒有用。

### 3.1 巴哈姆特的說法

| 職業 | 配法 | 文章 |
| --- | --- | --- |
| 盧恩龍爵，風暴斬擊與橫揮斬 | POW 110、CRT 110、CON 72 | [435916](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435916)（2026-07-29） |
| 盧恩龍爵 | POW 優先，斬擊系點 CRT，天龍氣息與狂暴粉碎點 CON | [440017](https://forum.gamer.com.tw/C.php?bsn=4212&snA=440017)（2026-05-27） |
| 盧恩龍爵，99 到 240 級逐段的素質 | 99 級 STR 95、AGI 40、VIT 70、DEX 60；200 級 STR 120、AGI 100、VIT 100、DEX 90、LUK 125 | [435991](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435991)（2025-11-21） |
| 盧恩龍爵，天龍氣息 | CON 先到 75 或 90，再點 POW | [435461](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435461)（2025-01-13） |
| 機甲神匠 | POW 100，再點 CRT 97 或 CON 97 | [435506](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435506)（2023-10-27）、[414556](https://forum.gamer.com.tw/C.php?bsn=4212&snA=414556)（2026-04-25） |
| 禁咒魔導士 | SPL 100 再點 CON；INT 和 DEX 都過 120，AGI 100 到 120 | [435034](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435034)（2023-08-07） |
| 元素支配者 | SPL、CON，最後 STA 或 WIS | [440418](https://forum.gamer.com.tw/C.php?bsn=4212&snA=440418)（2026-10-12） |
| 元素支配者，大地墳場 | INT 和 DEX 130；SPL 之後點 CON 或 STA | [432456](https://forum.gamer.com.tw/C.php?bsn=4212&snA=432456)（2022-04-30） |
| 十字影武 | POW 100、CRT 97；主打致命影爪改 CRT 100、POW 97 | [434443](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434443)（2023-03-24）、[436359](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436359)（2024-03-05） |
| 樞機主教，魔法 | SPL 110、CON 110、STA 72 | [439876](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439876)（2026-04-19） |
| 樞機主教，輔助 | STA 100、WIS 97 | [432654](https://forum.gamer.com.tw/C.php?bsn=4212&snA=432654)（2024-06-08） |
| 樞機主教，近戰 | POW 為主，再點 CON 或 CRT；LUK 至少 90 | [434344](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434344)（2024-10-29） |
| 詩人與舞孃四轉 | 物理 POW、CON 各 110；魔法 SPL 優先 | [436125](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125)（2026-03-14）、[439643](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439643)（2026-02-12） |
| 深淵追跡者，匕首 | POW 100、CON 97 | [436327](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436327)（2024-02-21） |
| 終極初學者，魔法 | SPL 再點 CON | [438424](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438424)（2025-06-01） |
| 夜行使，爆擊 | POW、CRT，LUK 要高 | [436306](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436306)（2024-11-24）、[430446](https://forum.gamer.com.tw/C.php?bsn=4212&snA=430446)（2024-06-15） |
| 魂靈師，物理 | POW 100、CON 90、CRT 45；STR、AGI、VIT、LUK | [436312](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436312)（2024-12-20） |
| 流浪忍者、疾風忍者 | 物理先點 POW | [434878](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434878)（2024-06-26） |

### 3.2 讀完後改掉的配點

| 流派 | 原本 | 改成 | 原因 |
| --- | --- | --- | --- |
| 深淵追跡者，匕首 | POW 110、CRT 90、CON 92 | POW 110、CON 110、CRT 72 | 靈巧刺擊和深淵匕首都不會爆擊 |
| 夜行使，手槍 | LUK 70、STR 120；POW 110、CON 100、STA 82 | LUK 110、STR 90；POW 110、CRT 110、CON 72 | 獨一槍彈和梅格競直擊會爆擊，兩篇文章都把 CRT 點滿 |
| 魂靈師，物理 | 最後是 STA 72 | 最後是 CRT 72 | 虎系的招會爆擊，436312 把剩下的點數都給 CRT |

## 4. 說法不一的地方

- **弓箭系的 A+D+I**。神射手 AGI 90、DEX 99、INT 45 是復興前的主流。復興後的 iRO Wiki 沒有這一套，普攻流改點 LUK。ro-agent 仍拿它當單人預設：二連矢吃 DEX，INT 讓 SP 撐得久。要照復興後的點法，選「獵鷹」流派，它把 LUK 點到 52 以上。
- **冷豔舞姬的 I+D+V+A**。iRO Wiki 復興後的纏箭投擲流是 INT 90、DEX 90、VIT 50、AGI 1。ro-agent 改成 INT 77、DEX 90、VIT 50、AGI 50，單人時少挨打。這組數字是推論。
- **樞機主教魔法流的第三項特性**。MuhRO 的 Choi 點 WIS 50 到 82，巴哈 439876 點 STA 72。兩邊都同意先 SPL 再 CON，這裡留 WIS。
- **機甲神匠的第二項特性**。近戰斧和火箭流各有人點 CRT 或 CON，依主力技能會不會爆擊決定。
- **總點數**。2025 年以前的文章以 250 級、197 點為準，所以常見「POW 100、CRT 97」。現在到 275 級有 292 點，兩項都能點到 110，還剩 72 點給第三項。

## 5. 每套配點

「素質的終點」是該職業最高等級時的數字，中途的順序在正本裡。「依據」裡的數字是連結，有「推論」的見 §1。

<!-- 以下由 build_agent_builds.py 產生 -->

### 劍士、商人

| 職業 | 流派 | 素質的終點 | 特性點的順序 | 主力技能 | 依據 |
| --- | --- | --- | --- | --- | --- |
| 劍士 | 雙手劍（預設） | STR 80、AGI 80、DEX 41、INT 40、VIT 40 | — | 狂擊、怒爆 | [1](https://irowiki.org/wiki/Swordman) [2](https://irowiki.org/wiki/Knight) |
| 劍士 | 長矛 | STR 85、VIT 60、AGI 50、INT 50、DEX 41、LUK 2 | — | 狂擊、怒爆 | 推論 [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/wiki/Crusader) |
| 劍士 | 怪物互擊 | STR 90、VIT 80、DEX 40、AGI 40、INT 18 | — | 怒爆、狂擊 | [1](https://irowiki.org/wiki/Swordman) [2](https://irowiki.org/wiki/Knight) |
| 劍士 | 龍息 | VIT 80、DEX 64、STR 60、INT 50、AGI 31 | — | 怒爆、狂擊 | 推論 [1](https://irowiki.org/wiki/Swordman) [2](https://www.irowiki.org/wiki/RK) |
| 劍士 | 聖十字 | INT 80、VIT 70、STR 60、DEX 50、LUK 18、AGI 2 | — | 怒爆、狂擊 | [1](https://irowiki.org/wiki/Swordman) [2](https://irowiki.org/wiki/Crusader) |
| 劍士 | 盾牌 | STR 85、VIT 80、DEX 50、AGI 30、INT 20、LUK 16 | — | 狂擊、怒爆 | [1](https://irowiki.org/wiki/Swordman) [2](https://irowiki.org/wiki/Crusader) |
| 騎士 | 雙手劍（預設） | STR 80、AGI 80、DEX 41、INT 40、VIT 40 | — | 雙手劍攻擊速度增加、怪物互擊、狂擊 | [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/classic/Knight) [3](https://openpscalc.com/guides/knight-hybrid.html) |
| 騎士 | 長矛 | STR 90、VIT 66、DEX 60、AGI 40、INT 15、LUK 2 | — | 連刺攻擊、騎乘攻擊、長矛刺擊 | 推論 [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/classic/Knight) |
| 騎士 | 怪物互擊 | STR 90、VIT 80、DEX 40、AGI 40、INT 18 | — | 怪物互擊、雙手劍攻擊速度增加、怒爆 | [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/classic/Knight) |
| 騎士 | 龍息 | VIT 80、DEX 64、STR 60、INT 50、AGI 31 | — | 連刺攻擊、騎乘攻擊 | 推論 [1](https://irowiki.org/wiki/Knight) [2](https://www.irowiki.org/wiki/RK) |
| 騎士領主 | 雙手劍（預設） | STR 85、AGI 81、DEX 40、INT 40、VIT 40 | — | 雙手劍攻擊速度增加、靈氣劍、集中攻擊、雙劍挌擋、怪物互擊、狂擊 | [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/classic/Lord_Knight) [3](https://myrolife.blogspot.com/2016/05/hybrid-lord-knight-guide-version-13.html) |
| 騎士領主 | 長矛 | STR 90、VIT 71、DEX 62、AGI 40、INT 15 | — | 螺旋擊刺、騎乘攻擊、連刺攻擊、集中攻擊、靈氣劍 | 推論 [1](https://myrolife.blogspot.com/2016/05/hybrid-lord-knight-guide-version-13.html) [2](https://irowiki.org/classic/Lord_Knight) [3](https://irowiki.org/wiki/Knight) |
| 騎士領主 | 怪物互擊 | STR 90、VIT 80、DEX 50、AGI 40、INT 16 | — | 怪物互擊、靈氣劍、集中攻擊、雙手劍攻擊速度增加、怒爆 | [1](https://irowiki.org/wiki/Knight) [2](https://irowiki.org/classic/Lord_Knight) [3](https://myrolife.blogspot.com/2016/05/hybrid-lord-knight-guide-version-13.html) |
| 騎士領主 | 龍息 | VIT 80、DEX 66、STR 61、INT 55、AGI 30 | — | 螺旋擊刺、騎乘攻擊、連刺攻擊、集中攻擊 | 推論 [1](https://myrolife.blogspot.com/2016/05/hybrid-lord-knight-guide-version-13.html) [2](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士 | 雙手劍（預設） | STR 120、INT 110、LUK 110、AGI 100、VIT 97、DEX 40 | — | 致命爆裂、風壓飛刃、音速衝擊波、魔力劍、雙手劍攻擊速度增加 | [1](https://www.irowiki.org/wiki/RK) [2](https://myntsu.github.io/ragnarok/leinarth.html) |
| 盧恩騎士 | 長矛 | STR 125、DEX 125、VIT 100、AGI 98、INT 60、LUK 33 | — | 百矛穿刺、風壓飛刃、魔力劍 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士 | 怪物互擊 | STR 125、VIT 110、DEX 110、AGI 100、LUK 67、INT 60 | — | 風壓飛刃、致命爆裂、怪物互擊、魔力劍 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士 | 龍息 | VIT 120、INT 120、STR 100、DEX 100、AGI 100、LUK 12 | — | 龍之氣息、龍之氣息-水 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士（進階轉的） | 雙手劍（預設） | STR 122、INT 110、LUK 110、AGI 100、VIT 96、DEX 40 | — | 致命爆裂、風壓飛刃、音速衝擊波、魔力劍、雙手劍攻擊速度增加 | [1](https://www.irowiki.org/wiki/RK) [2](https://myntsu.github.io/ragnarok/leinarth.html) |
| 盧恩騎士（進階轉的） | 長矛 | STR 125、DEX 125、VIT 100、AGI 98、INT 60、LUK 43 | — | 百矛穿刺、風壓飛刃、魔力劍 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士（進階轉的） | 怪物互擊 | STR 125、VIT 110、DEX 110、AGI 100、LUK 73、INT 60 | — | 風壓飛刃、致命爆裂、怪物互擊、魔力劍 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩騎士（進階轉的） | 龍息 | VIT 120、INT 120、STR 100、DEX 100、AGI 100、LUK 27 | — | 龍之氣息、龍之氣息-水 | [1](https://www.irowiki.org/wiki/RK) |
| 盧恩龍爵 | 雙手劍（預設） | STR 122、INT 110、LUK 110、AGI 100、VIT 96、DEX 40 | POW 50 → CRT 30 → POW 80 → CRT 70 → POW 110 → CRT 110 → CON 72 | 橫揮斬、風暴斬擊、死侍武器、活力之源、雙手劍攻擊速度增加 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435916) [2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435991) [3](https://irowiki.org/wiki/Dragon_Knight) [4](https://freyawiki.ragnarevival.com/jobs/muhro/cheverlotte_s_guide_to_becoming_a_daring_dragon_knight) [5](https://wiki.muhro.eu/Hybrid_Dragon_Knight_Luxury_Sub-Guide_by_Sophie/Joan) |
| 盧恩龍爵 | 長矛 | STR 125、DEX 125、VIT 100、AGI 98、INT 60、LUK 43 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 狂暴粉碎、神龍貫刺、橫揮斬、百矛穿刺、蓄力刺擊、死侍武器 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435916) [2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435991) [3](https://irowiki.org/wiki/Dragon_Knight) [4](https://www.irowiki.org/wiki/RK) [5](https://freyawiki.ragnarevival.com/jobs/muhro/cheverlotte_s_guide_to_becoming_a_daring_dragon_knight) |
| 盧恩龍爵 | 怪物互擊 | STR 125、VIT 110、DEX 110、AGI 100、LUK 73、INT 60 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 狂暴粉碎、橫揮斬、死侍武器、活力之源 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435916) [2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435991) [3](https://freyawiki.ragnarevival.com/jobs/muhro/cheverlotte_s_guide_to_becoming_a_daring_dragon_knight) [4](https://irowiki.org/wiki/Dragon_Knight) [5](https://www.irowiki.org/wiki/RK) |
| 盧恩龍爵 | 龍息 | VIT 120、INT 120、STR 100、DEX 100、AGI 100、LUK 27 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 天龍氣息、天龍光環、龍之氣息、龍之氣息-水 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435916) [2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435991) [3](https://irowiki.org/wiki/Dragon_Knight) [4](https://freyawiki.ragnarevival.com/jobs/muhro/cheverlotte_s_guide_to_becoming_a_daring_dragon_knight) [5](https://wiki.muhro.eu/Hybrid_Dragon_Knight_Luxury_Sub-Guide_by_Sophie/Joan) |
| 十字軍 | 長矛（預設） | STR 78、VIT 60、INT 60、AGI 50、DEX 41 | — | 長矛加速術、聖十字攻擊、狂擊 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/classic/Crusader) |
| 十字軍 | 聖十字 | INT 80、VIT 70、STR 60、DEX 50、LUK 18、AGI 2 | — | 聖十字審判、聖十字攻擊、治癒術 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/classic/Crusader) [3](https://openpscalc.com/guides/crusader-grand-cross.html) |
| 十字軍 | 盾牌 | STR 85、VIT 80、DEX 50、AGI 30、INT 20、LUK 16 | — | 迴旋盾擊、盾擊、自動防禦、反射盾 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/classic/Crusader) |
| 聖殿十字軍 | 長矛（預設） | STR 76、AGI 60、VIT 60、INT 60、DEX 41 | — | 長矛加速術、聖十字攻擊、自動防禦、狂擊 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/wiki/RG) |
| 聖殿十字軍 | 聖十字 | INT 80、VIT 70、STR 60、DEX 60、LUK 13 | — | 聖十字審判、聖十字攻擊、治癒術、自動防禦 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/classic/Paladin) [3](https://irowiki.org/wiki/RG) |
| 聖殿十字軍 | 盾牌 | STR 90、VIT 80、DEX 50、AGI 30、INT 20、LUK 16 | — | 連續盾擊、迴旋盾擊、自動防禦、反射盾 | [1](https://irowiki.org/wiki/Crusader) [2](https://irowiki.org/classic/Paladin) [3](https://irowiki.org/wiki/Rapid_Smiting) |
| 皇家禁衛隊 | 長矛（預設） | STR 126、INT 120、AGI 91、LUK 91、VIT 90、DEX 40 | — | 加農砲攻擊、支配烙印、放逐攻擊、長矛加速術 | [1](https://irowiki.org/wiki/RG) [2](https://ragnarok-guide-phillippines.blogspot.com/p/royal-guard-guide.html) [3](https://www.ptt.cc/bbs/RO/M.1467605097.A.B49.html) |
| 皇家禁衛隊 | 聖十字 | INT 130、DEX 120、VIT 100、AGI 90、STR 60、LUK 45 | — | 放逐攻擊、創世之光、聖十字審判、威信 | [1](https://irowiki.org/wiki/RG) [2](https://wiki.muhro.eu/Lxna%27s_Here_Comes_the_(Cross)_Rain_Again_Guide) |
| 皇家禁衛隊 | 盾牌 | STR 120、VIT 120、DEX 110、AGI 90、INT 70、LUK 58 | — | 大地毀滅、重壓盾擊、迴旋盾擊、威信 | 推論 [1](https://ragnarok-guide-phillippines.blogspot.com/p/royal-guard-guide.html) [2](https://irowiki.org/wiki/RG) |
| 皇家禁衛隊（進階轉的） | 長矛（預設） | STR 128、INT 120、AGI 90、VIT 90、LUK 90、DEX 40 | — | 加農砲攻擊、支配烙印、放逐攻擊、長矛加速術 | [1](https://irowiki.org/wiki/RG) [2](https://ragnarok-guide-phillippines.blogspot.com/p/royal-guard-guide.html) [3](https://www.ptt.cc/bbs/RO/M.1467605097.A.B49.html) |
| 皇家禁衛隊（進階轉的） | 聖十字 | INT 130、DEX 120、VIT 100、AGI 90、STR 60、LUK 54 | — | 放逐攻擊、創世之光、聖十字審判、威信 | [1](https://irowiki.org/wiki/RG) [2](https://wiki.muhro.eu/Lxna%27s_Here_Comes_the_(Cross)_Rain_Again_Guide) |
| 皇家禁衛隊（進階轉的） | 盾牌 | STR 120、VIT 120、DEX 110、AGI 90、INT 70、LUK 65 | — | 大地毀滅、重壓盾擊、迴旋盾擊、威信 | 推論 [1](https://ragnarok-guide-phillippines.blogspot.com/p/royal-guard-guide.html) [2](https://irowiki.org/wiki/RG) |
| 帝國聖衛軍 | 長矛（預設） | STR 128、INT 120、AGI 90、VIT 90、LUK 90、DEX 40 | POW 50 → CRT 30 → POW 80 → CRT 70 → POW 110 → CRT 110 → CON 72 | 光輝刺擊、加農砲攻擊、瞬間斬擊、末日審判、攻擊架式、長矛加速術 | [1](https://irowiki.org/wiki/RG) [2](https://irowiki.org/wiki/Imperial_Guard) |
| 帝國聖衛軍 | 聖十字 | INT 130、DEX 120、VIT 100、AGI 90、STR 60、LUK 54 | SPL 50 → CON 30 → SPL 80 → CON 70 → SPL 110 → CON 110 → STA 72 | 聖十字雨、霸權震域、交錯審判、抗性聖盾、創世之光 | [1](https://wiki.muhro.eu/Lxna%27s_Here_Comes_the_(Cross)_Rain_Again_Guide) [2](https://irowiki.org/wiki/RG) [3](https://irowiki.org/wiki/Imperial_Guard) |
| 帝國聖衛軍 | 盾牌 | STR 120、VIT 120、DEX 110、AGI 90、INT 70、LUK 65 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 盾牌投擲、瞬間斬擊、大地毀滅、攻擊架式 | 推論 [1](https://irowiki.org/wiki/Imperial_Guard) [2](https://ragnarok-guide-phillippines.blogspot.com/p/royal-guard-guide.html) |
| 商人 | 斧頭（預設） | AGI 85、STR 70、VIT 60、DEX 41、LUK 20 | — | 金錢攻擊 | [1](https://irowiki.org/wiki/Merchant) [2](https://irowiki.org/wiki/Blacksmith) |
| 商人 | 手推車 | STR 90、VIT 70、DEX 50、AGI 40、LUK 26、INT 2 | — | 金錢攻擊、手推車攻擊 | [1](https://irowiki.org/wiki/Merchant) [2](https://irowiki.org/wiki/Blacksmith) [3](https://irowiki.org/wiki/Alchemist) |
| 商人 | 機甲 | AGI 85、STR 70、VIT 60、DEX 41、LUK 20 | — | 金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Merchant) [2](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) |
| 商人 | 加農砲 | AGI 80、STR 75、DEX 53、VIT 50、LUK 20 | — | 金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Merchant) [2](https://irowiki.org/wiki/Geneticist) |
| 商人 | 強酸瓶 | STR 80、VIT 60、INT 55、DEX 50、AGI 30、LUK 26 | — | 金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Merchant) [2](https://irowiki.org/wiki/Alchemist) |
| 鐵匠 | 斧頭（預設） | AGI 85、STR 70、VIT 60、DEX 41、LUK 20 | — | 速度激發、凶砍、金錢攻擊 | [1](https://irowiki.org/wiki/Blacksmith) [2](https://irowiki.org/classic/Blacksmith) [3](https://openpscalc.com/guides/blacksmith-battle-smith.html) |
| 鐵匠 | 手推車 | STR 90、VIT 70、DEX 50、AGI 40、LUK 26、INT 2 | — | 手推車攻擊、金錢攻擊、凶砍、速度激發 | [1](https://irowiki.org/wiki/Blacksmith) |
| 鐵匠 | 機甲 | AGI 85、STR 70、VIT 60、DEX 41、LUK 20 | — | 速度激發、凶砍、金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Blacksmith) [2](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) |
| 鐵匠 | 鍛造 | DEX 99、LUK 99、STR 9 | — | 武器研究、神之金屬研究 | [1](https://irowiki.org/wiki/Blacksmith) [2](https://irowiki.org/classic/Blacksmith) |
| 神工匠 | 斧頭（預設） | AGI 85、STR 78、VIT 54、DEX 45、LUK 20 | — | 速度激發、凶砍、野蠻凶砍、凶砍最大值、金錢攻擊 | [1](https://irowiki.org/wiki/Blacksmith) [2](https://irowiki.org/classic/Mastersmith) |
| 神工匠 | 手推車 | STR 90、VIT 70、AGI 50、DEX 50、LUK 24、INT 2 | — | 手推車終結技、手推車加速、速度激發、凶砍、手推車攻擊 | [1](https://irowiki.org/classic/Mastersmith) [2](https://irowiki.org/wiki/Blacksmith) |
| 神工匠 | 機甲 | AGI 80、STR 77、DEX 60、VIT 54、LUK 4 | — | 速度激發、凶砍、野蠻凶砍、金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Blacksmith) [2](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) |
| 神工匠 | 鍛造 | DEX 99、LUK 99、STR 16、VIT 10、INT 9 | — | 武器研究、神之金屬研究、武器精練 | [1](https://irowiki.org/wiki/Blacksmith) [2](https://irowiki.org/classic/Blacksmith) |
| 機械工匠 | 斧頭（預設） | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 62 | — | 戰斧颶風、迴旋斧、速度激發、凶砍 | 推論 [1](https://irowiki.org/wiki/Mechanic) |
| 機械工匠 | 手推車 | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 62 | — | 戰斧颶風、金錢攻擊、速度激發 | 推論 [1](https://irowiki.org/wiki/Mechanic) |
| 機械工匠 | 機甲 | DEX 130、INT 120、STR 100、VIT 90、AGI 80 | — | 加農砲、火神砲、噴射飛拳、緊急冷卻 | [1](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) [2](https://irowiki.org/wiki/Mechanic) |
| 機械工匠（進階轉的） | 斧頭（預設） | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 69 | — | 戰斧颶風、迴旋斧、速度激發、凶砍 | 推論 [1](https://irowiki.org/wiki/Mechanic) |
| 機械工匠（進階轉的） | 手推車 | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 69 | — | 戰斧颶風、手推車終結技、速度激發 | 推論 [1](https://irowiki.org/wiki/Mechanic) |
| 機械工匠（進階轉的） | 機甲 | DEX 130、INT 121、STR 101、VIT 90、AGI 80、LUK 3 | — | 加農砲、火神砲、噴射飛拳、緊急冷卻 | [1](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) [2](https://irowiki.org/wiki/Mechanic) |
| 機甲神匠 | 斧頭（預設） | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 69 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 強力粉碎、戰斧踏滅、戰斧颶風、衝擊撼動、速度激發 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435506) [2](https://irowiki.org/wiki/Meister) [3](https://irowiki.org/wiki/Mighty_Smash) [4](https://irowiki.org/wiki/Mechanic) |
| 機甲神匠 | 手推車 | STR 120、VIT 110、AGI 100、DEX 100、LUK 100、INT 69 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 強力粉碎、戰斧踏滅、戰斧颶風、手推車終結技 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435506) [2](https://irowiki.org/wiki/Meister) [3](https://irowiki.org/wiki/Mechanic) |
| 機甲神匠 | 機甲 | DEX 130、INT 121、STR 101、VIT 90、AGI 80、LUK 3 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → CRT 72 | 閃光衝擊波、三連雷射、加農砲、緊急冷卻 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435506) [2](https://freyawiki.ragnarevival.com/guides/muhro/cannon_meat_s_arm_cannon_triple_laser_guide) [3](https://irowiki.org/wiki/Meister) |
| 鍊金術師 | 手推車（預設） | AGI 80、STR 75、DEX 53、VIT 50、LUK 20 | — | 金錢攻擊、火煙瓶投擲 | [1](https://irowiki.org/wiki/Alchemist) [2](https://irowiki.org/classic/Alchemist) |
| 鍊金術師 | 加農砲 | AGI 80、STR 75、DEX 53、VIT 50、LUK 20 | — | 金錢攻擊、強酸攻擊、火煙瓶投擲 | 推論 [1](https://irowiki.org/wiki/Alchemist) [2](https://irowiki.org/wiki/Geneticist) |
| 鍊金術師 | 強酸瓶 | STR 80、VIT 60、INT 55、DEX 50、AGI 30、LUK 26 | — | 強酸攻擊、火煙瓶投擲、金錢攻擊 | 推論 [1](https://irowiki.org/wiki/Alchemist) [2](https://openpscalc.com/guides/alchemist-acid-demonstration.html) |
| 鍊金術師 | 製藥 | LUK 94、DEX 90、INT 46 | — | 配藥 | [1](https://irowiki.org/wiki/Alchemist) [2](https://irowiki.org/classic/Alchemist) |
| 創造者 | 手推車（預設） | AGI 80、STR 78、DEX 55、VIT 50、LUK 23 | — | 金錢攻擊、強酸火煙瓶投擲 | [1](https://irowiki.org/wiki/Alchemist) [2](https://irowiki.org/wiki/Creator) |
| 創造者 | 加農砲 | AGI 80、STR 78、DEX 60、VIT 50、LUK 12 | — | 金錢攻擊、強酸火煙瓶投擲 | 推論 [1](https://irowiki.org/wiki/Creator) [2](https://irowiki.org/wiki/Geneticist) |
| 創造者 | 強酸瓶 | STR 80、VIT 60、INT 60、DEX 55、AGI 30、LUK 22 | — | 強酸火煙瓶投擲、強酸攻擊、火煙瓶投擲 | 推論 [1](https://irowiki.org/wiki/Creator) [2](https://irowiki.org/wiki/Alchemist) [3](https://irowiki.org/classic/Biochemist) |
| 創造者 | 製藥 | LUK 94、DEX 90、INT 46、STR 21、VIT 2 | — | 配藥、纖細藥水投擲 | [1](https://irowiki.org/wiki/Alchemist) [2](https://irowiki.org/wiki/Geneticist) |
| 基因學者 | 手推車（預設） | STR 125、LUK 120、DEX 100、AGI 90、VIT 84、INT 41 | — | 手推車龍捲風、手推車加速、地獄植物 | 推論 [1](https://irowiki.org/wiki/Geneticist) [2](https://irowiki.org/wiki/Biolo) |
| 基因學者 | 加農砲 | STR 122、INT 120、DEX 110、VIT 91、AGI 80、LUK 30 | — | 手推車加農砲、手推車加速、手推車龍捲風、地獄植物 | [1](https://irowiki.org/wiki/Geneticist) |
| 基因學者 | 強酸瓶 | STR 120、INT 120、DEX 110、VIT 96、AGI 70、LUK 48 | — | 瘋狂野草、強酸攻擊、地獄植物 | 推論 [1](https://irowiki.org/wiki/Geneticist) |
| 基因學者 | 製藥 | LUK 130、DEX 124、INT 104、VIT 87、STR 60、AGI 4 | — | 專門配藥、調配料理、素材變化、配藥 | [1](https://irowiki.org/wiki/Geneticist) |
| 基因學者（進階轉的） | 手推車（預設） | STR 125、LUK 120、DEX 100、AGI 90、VIT 89、INT 41 | — | 手推車龍捲風、手推車加速、地獄植物 | 推論 [1](https://irowiki.org/wiki/Geneticist) [2](https://irowiki.org/wiki/Biolo) |
| 基因學者（進階轉的） | 加農砲 | STR 122、INT 120、DEX 110、VIT 91、AGI 80、LUK 40 | — | 手推車加農砲、手推車加速、手推車龍捲風、地獄植物 | [1](https://irowiki.org/wiki/Geneticist) |
| 基因學者（進階轉的） | 強酸瓶 | STR 120、INT 120、DEX 110、VIT 96、AGI 70、LUK 56 | — | 強酸火煙瓶投擲、瘋狂野草、地獄植物、火焰擴散 | [1](https://irowiki.org/wiki/Geneticist) |
| 基因學者（進階轉的） | 製藥 | LUK 130、DEX 124、INT 104、VIT 92、STR 60、AGI 5 | — | 專門配藥、調配料理、素材變化、配藥 | [1](https://irowiki.org/wiki/Geneticist) |
| 生命締造者 | 手推車（預設） | STR 125、LUK 120、DEX 100、AGI 90、VIT 89、INT 41 | POW 50 → CRT 30 → POW 80 → CRT 70 → POW 110 → CRT 110 → CON 72 | 混亂的荊棘、手推車龍捲風、召喚神木戰士、研究報告、手推車加速 | [1](https://irowiki.org/wiki/Biolo) |
| 生命締造者 | 加農砲 | STR 122、INT 120、DEX 110、VIT 91、AGI 80、LUK 40 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 混亂的荊棘、手推車加農砲、強酸禁地(火)、研究報告 | [1](https://irowiki.org/wiki/Geneticist) [2](https://irowiki.org/wiki/Biolo) |
| 生命締造者 | 強酸瓶 | STR 120、INT 120、DEX 110、VIT 96、AGI 70、LUK 56 | POW 50 → CON 30 → POW 80 → CON 70 → POW 110 → CON 110 → STA 72 | 強酸禁地(火)、強酸禁地(水)、強酸禁地(地)、強酸禁地(風)、研究報告 | 推論 [1](https://irowiki.org/wiki/Biolo) [2](https://irowiki.org/wiki/Geneticist) |

### 魔法師、服事

| 職業 | 流派 | 素質的終點 | 特性點的順序 | 主力技能 | 依據 |
| --- | --- | --- | --- | --- | --- |
| 魔法師 | 火（預設） | INT 99、DEX 80、VIT 53 | — | 火球術、火箭術 | [1](https://irowiki.org/wiki/Mage) [2](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) [3](https://irowiki.org/wiki/Wizard) |
| 進階魔法師 | 火（預設） | INT 99、DEX 86、VIT 52 | — | 聖靈召喚、火球術、火箭術 | 推論 [1](https://irowiki.org/wiki/Mage) [2](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) [3](https://irowiki.org/wiki/Wizard) |
| 魔法師 | 冰雷 | INT 90、DEX 90、VIT 52、AGI 4 | — | 冰凍術、雷擊術、冰箭術、雷爆術 | [1](https://irowiki.org/wiki/Mage) [2](https://irowiki.org/classic/Wizard) |
| 魔法師 | 念力 | INT 99、DEX 80、VIT 53 | — | 聖靈召喚、心靈爆破 | 推論 [1](https://irowiki.org/wiki/Mage) [2](https://wiki.muhro.eu/Choi%27s_SVS_Arch_Mage_Guide) |
| 魔法師 | 元素 | INT 99、DEX 74、VIT 60、AGI 3 | — | 火球術、火箭術、冰箭術 | [1](https://irowiki.org/wiki/Mage) [2](https://irowiki.org/wiki/Sage) [3](https://irowiki.org/w/images/0/0f/EMSkillTree.png) |
| 魔法師 | 魔拳 | INT 80、AGI 80、VIT 50、DEX 40、STR 29 | — | 火箭術、雷擊術、冰箭術、火球術 | [1](https://irowiki.org/wiki/Sage) [2](https://irowiki.org/~himeyasha/skill4/sag.html?10GK1IxeAcBakGAgFaf3Jy) |
| 魔法師 | 輔助 | INT 80、DEX 80、VIT 75、LUK 10、AGI 4 | — | 火球術、火箭術、暗之障壁 | 推論 [1](https://irowiki.org/wiki/Sorcerer) [2](https://irowiki.org/classic/Scholar) |
| 巫師 | 火（預設） | INT 99、DEX 80、VIT 53 | — | 隕石術、崩裂術、火球術、火箭術、暴風雪、雷鳴術 | [1](https://irowiki.org/wiki/Wizard) [2](https://irowiki.org/wiki/Warlock) [3](https://irowiki.org/~himeyasha/skill4/wlk.html?10rEeKoXfbdqcBeBebhXcAacdBeBaFqSaSeBdorAIn1) |
| 巫師 | 冰雷 | INT 90、DEX 90、VIT 52、AGI 4 | — | 暴風雪、怒雷強擊、雷鳴術、崩裂術 | 推論 [1](https://irowiki.org/classic/Wizard) [2](https://irowiki.org/wiki/Wizard) [3](https://openpscalc.com/guides/wizard-pve-dex.html) |
| 巫師 | 念力 | INT 99、DEX 80、VIT 53 | — | 聖靈召喚、雷鳴術、崩裂術、暴風雪 | 推論 [1](https://irowiki.org/wiki/Wizard) [2](https://irowiki.org/wiki/Warlock) |
| 超魔導師 | 火（預設） | INT 99、DEX 86、VIT 52 | — | 念力連擊、隕石術、暗之障壁、崩裂術、雷鳴術、吸魂術、魔力增幅 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/wiki/Wizard) [3](https://irowiki.org/classic/High_Wizard) [4](https://irowiki.org/w/images/8/8b/CometSkillBuild.png) |
| 超魔導師 | 冰雷 | INT 94、DEX 91、VIT 52、AGI 3 | — | 魔力增幅、暴風雪、怒雷強擊、雷鳴術、崩裂術 | 推論 [1](https://irowiki.org/classic/High_Wizard) [2](https://irowiki.org/wiki/Warlock) |
| 超魔導師 | 念力 | INT 99、DEX 86、VIT 52 | — | 魔力增幅、念力連擊、聖靈召喚、雷鳴術、崩裂術、暴風雪 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/w/images/8/8b/CometSkillBuild.png) |
| 咒術士 | 火（預設） | INT 130、DEX 126、VIT 90、AGI 90、LUK 70、STR 2 | — | 碧血隕石、靈魂爆炸、毀滅慧星、地獄火焰、魔法省悟 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/w/images/8/8b/CometSkillBuild.png) |
| 咒術士 | 冰雷 | INT 130、DEX 130、AGI 100、VIT 90、LUK 31、STR 2 | — | 寒冰濃霧、凍僵術、連鎖電擊、靈魂爆炸、召喚水球、召喚雷電球、召喚火焰球、召喚石塊、屬性漩渦、魔法省悟 | 推論 [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/~himeyasha/skill4/wlk.html?10rEeKoXfbdqcBeBebhXcAacdBeFaFqSrbeBdobnIn1) |
| 咒術士 | 念力 | INT 130、DEX 120、VIT 100、AGI 90、LUK 80 | — | 靈魂爆炸、終極念力、吸星大法、毀滅慧星、碧血隕石、魔法省悟 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/~himeyasha/skill4/wlk.html?10rEeKoXfbdqcBeBebhXcAacdBeBaFqSaSeBdorAIn1) [3](https://wiki.muhro.eu/Choi%27s_SVS_Arch_Mage_Guide) |
| 咒術士（進階轉的） | 火（預設） | INT 130、DEX 127、VIT 91、AGI 90、LUK 71 | — | 魔力增幅、碧血隕石、靈魂爆炸、毀滅慧星、地獄火焰、魔法省悟 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/w/images/8/8b/CometSkillBuild.png) |
| 咒術士（進階轉的） | 冰雷 | INT 130、DEX 130、AGI 103、VIT 91、LUK 30 | — | 魔力增幅、寒冰濃霧、凍僵術、連鎖電擊、靈魂爆炸、召喚水球、召喚雷電球、召喚火焰球、召喚石塊、屬性漩渦、魔法省悟 | 推論 [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/~himeyasha/skill4/wlk.html?10rEeKoXfbdqcBeBebhXcAacdBeFaFqSrbeBdobnIn1) |
| 咒術士（進階轉的） | 念力 | INT 130、DEX 121、VIT 101、AGI 90、LUK 80、STR 3 | — | 魔力增幅、靈魂爆炸、終極念力、吸星大法、毀滅慧星、碧血隕石、魔法省悟 | [1](https://irowiki.org/wiki/Warlock) [2](https://irowiki.org/~himeyasha/skill4/wlk.html?10rEeKoXfbdqcBeBebhXcAacdBeBaFqSaSeBdorAIn1) [3](https://wiki.muhro.eu/Choi%27s_SVS_Arch_Mage_Guide) |
| 禁咒魔導士 | 火（預設） | INT 130、DEX 127、VIT 91、AGI 90、LUK 71 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 魔力增幅、靈魂連擊、豔紅魔矢、焰火之徑、萬紫千紅、魔力巔峰、毀滅慧星、魔法省悟 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435034) [2](https://wiki.muhro.eu/Choi%27s_SVS_Arch_Mage_Guide) [3](https://wiki.muhro.eu/Mega_Fire_Arch_Mage_Luxury_Sub-Guide_by_Sophie/Joan) [4](https://irowiki.org/wiki/Warlock) |
| 禁咒魔導士 | 冰雷 | INT 130、DEX 130、AGI 103、VIT 91、LUK 30 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 魔力增幅、冰刃斬擊、暴風加農砲、冰晶飛瀑、龍捲風暴、水晶波爆、毀滅颶風、魔力巔峰、魔法省悟 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435034) [2](https://wiki.muhro.eu/Choi%27s_Guide_To_Magic) [3](https://irowiki.org/wiki/Arch_Mage) |
| 禁咒魔導士 | 念力 | INT 130、DEX 121、VIT 101、AGI 90、LUK 80、STR 3 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 魔力增幅、終極念力、靈魂連擊、神秘幻滅、毀滅慧星、吸星大法、星際突襲、魔力巔峰、魔法省悟 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=435034) [2](https://wiki.muhro.eu/Choi%27s_SVS_Arch_Mage_Guide) |
| 賢者 | 元素（預設） | INT 99、DEX 74、VIT 60、AGI 3 | — | 崩裂術、火球術、火箭術、冰箭術、雷擊術 | [1](https://irowiki.org/wiki/Sage) [2](https://irowiki.org/~himeyasha/skill4/sag.html?10eKaknadxIOagbsrF3eAJy) [3](https://irowiki.org/w/images/0/0f/EMSkillTree.png) |
| 賢者 | 魔拳 | INT 80、AGI 80、VIT 50、DEX 40、STR 29 | — | 自動念咒、火箭術、雷擊術、冰箭術 | [1](https://irowiki.org/wiki/Sage) [2](https://irowiki.org/~himeyasha/skill4/sag.html?10GK1IxeAcBakGAgFaf3Jy) |
| 賢者 | 輔助 | INT 80、DEX 80、VIT 75、LUK 10、AGI 4 | — | 崩裂術、火球術、魔法效果解除、地元素領域、火屬性附加、水屬性附加 | 推論 [1](https://irowiki.org/classic/Sage) [2](https://irowiki.org/wiki/Sage) |
| 智者 | 元素（預設） | INT 99、DEX 75、VIT 66 | — | 雙倍投擲、崩裂術、火箭術、冰箭術、雷擊術、HP轉換 | [1](https://irowiki.org/wiki/Sage) [2](https://irowiki.org/wiki/Scholar) [3](https://irowiki.org/classic/Scholar) [4](https://irowiki.org/w/images/0/0f/EMSkillTree.png) |
| 智者 | 魔拳 | AGI 85、INT 80、VIT 51、DEX 40、STR 28 | — | 自動念咒、雙倍投擲、火箭術、雷擊術、冰箭術 | [1](https://irowiki.org/wiki/Sage) [2](https://irowiki.org/classic/Scholar) [3](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) |
| 智者 | 輔助 | INT 81、DEX 80、VIT 80、LUK 10、AGI 3 | — | 崩裂術、火球術、HP轉換、心神互換、魔法效果解除、地元素領域、易燃之網 | 推論 [1](https://irowiki.org/classic/Scholar) [2](https://irowiki.org/wiki/Sorcerer) |
| 妖術師 | 元素（預設） | INT 130、DEX 130、VIT 100、AGI 90、LUK 31、STR 2 | — | 魔力拳、超自然波、鑽石星塵、聖槍刺擊、大地墳場、召喚風精靈梵圖斯 | [1](https://irowiki.org/wiki/Sorcerer) [2](https://wiki.muhro.eu/Apple_EM_Guide_for_Dummies) [3](https://irowiki.org/w/images/0/0f/EMSkillTree.png) |
| 妖術師 | 魔拳 | INT 125、DEX 120、AGI 110、VIT 98、LUK 60、STR 29 | — | 魔力拳、火箭術、雷擊術、冰箭術、打擊強化、召喚風精靈梵圖斯、風之紋章 | [1](https://irowiki.org/wiki/Sorcerer) [2](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) |
| 妖術師 | 輔助 | DEX 120、VIT 120、INT 90、LUK 90、AGI 90、STR 71 | — | 超自然波、鑽石星塵、打擊強化、加熱術、搖籃曲、極限空虛、魔法效果解除、地元素領域 | [1](https://irowiki.org/wiki/Sorcerer) |
| 妖術師（進階轉的） | 元素（預設） | INT 130、DEX 130、VIT 103、AGI 91、LUK 30 | — | 魔力拳、超自然波、鑽石星塵、聖槍刺擊、大地墳場、召喚風精靈梵圖斯 | [1](https://irowiki.org/wiki/Sorcerer) [2](https://wiki.muhro.eu/Apple_EM_Guide_for_Dummies) [3](https://irowiki.org/w/images/0/0f/EMSkillTree.png) |
| 妖術師（進階轉的） | 魔拳 | INT 126、DEX 120、AGI 111、VIT 97、LUK 61、STR 28 | — | 雙倍投擲、魔力拳、火箭術、雷擊術、冰箭術、打擊強化、召喚風精靈梵圖斯、風之紋章 | [1](https://irowiki.org/wiki/Sorcerer) [2](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) |
| 妖術師（進階轉的） | 輔助 | DEX 121、VIT 120、INT 92、LUK 90、AGI 90、STR 71 | — | 超自然波、鑽石星塵、打擊強化、加熱術、搖籃曲、極限空虛、魔法效果解除、地元素領域 | [1](https://irowiki.org/wiki/Sorcerer) |
| 元素支配者 | 元素（預設） | INT 130、DEX 130、VIT 103、AGI 91、LUK 30 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 鑽石風暴、大地驅動、雷霆陣地、灼熱岩漿、毒液沼澤、心靈波流、咒力賦予、召喚元素:迪盧比奧、超自然波 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=440418) [2](https://wiki.muhro.eu/Lxna's_Elemental_Master_of_Puppets_Build_Guide) [3](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) [4](https://irowiki.org/wiki/Sorcerer) |
| 元素支配者 | 魔拳 | INT 126、DEX 120、AGI 111、VIT 97、LUK 61、STR 28 | SPL 60 → CON 40 → SPL 110 → CON 110 → STA 72 | 魔力拳、雙倍投擲、火箭術、雷擊術、冰箭術、咒力賦予、召喚元素:普羅賽拉、雷霆陣地 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=440418) [2](https://irowiki.org/wiki/Sorcerer) [3](https://wiki.muhro.eu/The_Complete_Elemental_Master_Guide_by_Goldie) [4](https://wiki.muhro.eu/Elemental_Master) |
| 元素支配者 | 輔助 | DEX 121、VIT 120、INT 92、LUK 90、AGI 90、STR 71 | WIS 50 → SPL 50 → STA 72 → WIS 110 → SPL 110 | 鑽石風暴、灼熱岩漿、咒力賦予、能量轉換、能量燃燼、打擊強化、地元素領域、心靈波流 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=440418) [2](https://irowiki.org/wiki/Sorcerer) [3](https://wiki.muhro.eu/Lxna's_Elemental_Master_of_Puppets_Build_Guide) |
| 服事 | 驅魔 | INT 99、DEX 70、VIT 60、LUK 17、AGI 2 | — | 神聖之光、治癒術、天使之賜福、加速術 | [1](https://irowiki.org/wiki/Acolyte) [2](https://irowiki.org/wiki/Priest) [3](https://irowiki.org/w/images/d/db/Ado_SkillBuild.png) |
| 服事 | 輔助 | INT 99、VIT 85、DEX 40、LUK 14 | — | 治癒術、神聖之光、天使之賜福、加速術、天使之障壁 | [1](https://irowiki.org/wiki/Acolyte) [2](https://irowiki.org/wiki/Priest) [3](https://irowiki.org/w/images/d/db/Ado_SkillBuild.png) |
| 服事 | 戰牧（預設） | AGI 80、STR 70、VIT 50、DEX 40、INT 40、LUK 16 | — | 治癒術、天使之賜福、加速術 | [1](https://irowiki.org/wiki/Acolyte) [2](https://irowiki.org/wiki/Priest) |
| 服事 | 連技 | STR 90、AGI 80、VIT 42、DEX 40、INT 14、LUK 2 | — | 治癒術、天使之賜福、加速術 | [1](https://irowiki.org/wiki/Acolyte) [2](https://irowiki.org/wiki/Monk) |
| 服事 | 阿修羅 | STR 90、INT 80、DEX 60、VIT 20、AGI 2 | — | 治癒術、天使之賜福、加速術 | 推論 [1](https://irowiki.org/wiki/Acolyte) [2](https://irowiki.org/classic/Monk) [3](https://lokagamers.gitbook.io/rowiki/guide/class-guide/monk) |
| 祭司 | 驅魔 | INT 99、DEX 70、VIT 60、LUK 17、AGI 2 | — | 十字驅魔攻擊、轉生術、神聖之光、治癒術、聖母之頌歌、霸邪之陣、天使之怒 | [1](https://irowiki.org/wiki/Priest) [2](https://irowiki.org/classic/Priest) [3](https://lokagamers.gitbook.io/rowiki/guide/class-guide/priest) [4](https://irowiki.org/wiki/Arch_Bishop) |
| 祭司 | 輔助 | INT 99、VIT 85、DEX 40、LUK 14 | — | 治癒術、霸邪之陣、聖母之頌歌、幸運之頌歌、神威祈福、犧牲祈福、光耀之堂、天使之賜福、加速術、天使之怒、轉生術 | [1](https://irowiki.org/wiki/Priest) [2](https://irowiki.org/classic/Priest) |
| 祭司 | 戰牧（預設） | AGI 80、STR 70、VIT 50、DEX 40、INT 40、LUK 16 | — | 暗之障壁、神威祈福、聖母之頌歌、天使之賜福、加速術、治癒術、轉生術 | [1](https://irowiki.org/wiki/Priest) |
| 神官 | 驅魔 | INT 99、DEX 76、VIT 60、LUK 17 | — | 十字驅魔攻擊、轉生術、聖母之祈福、神聖殿堂、聖母之頌歌、治癒術、天使之怒 | [1](https://irowiki.org/wiki/Priest) [2](https://irowiki.org/wiki/Arch_Bishop) [3](https://irowiki.org/w/images/d/db/Ado_SkillBuild.png) |
| 神官 | 輔助 | INT 99、VIT 85、DEX 49、LUK 14 | — | 治癒術、聖母之祈福、霸邪之陣、聖母之頌歌、幸運之頌歌、神威祈福、犧牲祈福、光耀之堂、天使之賜福、加速術、天使之怒 | [1](https://irowiki.org/wiki/Priest) [2](https://irowiki.org/wiki/High_Priest) |
| 神官 | 戰牧（預設） | AGI 81、STR 75、VIT 50、DEX 40、INT 40、LUK 16 | — | 暗之障壁、神威祈福、聖母之祈福、聖母之頌歌、天使之賜福、加速術、治癒術、轉生術 | [1](https://irowiki.org/wiki/Priest) [2](https://irowiki.org/wiki/High_Priest) |
| 大主教 | 驅魔 | INT 130、DEX 122、VIT 100、AGI 90、LUK 73 | — | 謳歌、審判、十字驅魔攻擊、祈禱文、慈悲術、純白百合花、高階治癒術、天使之怒 | [1](https://irowiki.org/wiki/Arch_Bishop) [2](https://irowiki.org/w/images/d/db/Ado_SkillBuild.png) |
| 大主教 | 輔助 | INT 120、DEX 120、VIT 110、AGI 90、LUK 80、STR 44 | — | 燦爛聖光、高階治癒術、慈悲術、純白百合花、感恩歌、聖典、淨化、解除、羔羊歌頌、折枝讚頌、審判、聖母之頌歌 | [1](https://irowiki.org/wiki/Arch_Bishop) |
| 大主教 | 戰牧（預設） | STR 120、AGI 110、LUK 101、VIT 95、DEX 90、INT 80 | — | 二道聖光、贖罪、慈悲術、純白百合花、神威祈福、暗之障壁、治癒術、轉生術 | [1](https://irowiki.org/wiki/Arch_Bishop) |
| 大主教（進階轉的） | 驅魔 | INT 130、DEX 123、VIT 101、AGI 91、LUK 72、STR 2 | — | 謳歌、審判、十字驅魔攻擊、祈禱文、聖母之祈福、慈悲術、純白百合花、高階治癒術、天使之怒 | [1](https://irowiki.org/wiki/Arch_Bishop) [2](https://irowiki.org/w/images/d/db/Ado_SkillBuild.png) |
| 大主教（進階轉的） | 輔助 | INT 121、DEX 120、VIT 110、AGI 92、LUK 80、STR 44 | — | 燦爛聖光、高階治癒術、慈悲術、純白百合花、感恩歌、聖典、淨化、聖母之祈福、解除、羔羊歌頌、折枝讚頌、審判、聖母之頌歌 | [1](https://irowiki.org/wiki/Arch_Bishop) |
| 大主教（進階轉的） | 戰牧（預設） | STR 122、AGI 110、LUK 100、VIT 95、DEX 90、INT 80 | — | 二道聖光、贖罪、慈悲術、純白百合花、聖母之祈福、神威祈福、暗之障壁、治癒術、轉生術 | [1](https://irowiki.org/wiki/Arch_Bishop) |
| 樞機主教 | 驅魔 | INT 130、DEX 123、VIT 101、AGI 91、LUK 72、STR 2 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 制裁謳歌、神聖花雨、聖靈鎮魂、驅魔風暴、祈禱文、全心奉獻、光耀天命、聖母之祈福、博愛治癒 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=439876) [2](https://wiki.muhro.eu/Choi's_Magic_and_Support_Cardinal_Guide) [3](https://irowiki.org/wiki/Arch_Bishop) |
| 樞機主教 | 輔助 | INT 121、DEX 120、VIT 110、AGI 92、LUK 80、STR 44 | WIS 72 → STA 72 → WIS 110 → STA 110 → CRT 72 | 治癒誓言、博愛治癒、聖光治癒、全心奉獻、祝福讚歌、光耀天命、神聖防護、爆裂聖光、神聖權能、慈悲術、純白百合花、感恩歌、聖靈鎮魂 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=432654) [2](https://wiki.muhro.eu/Choi's_Magic_and_Support_Cardinal_Guide) |
| 樞機主教 | 戰牧（預設） | STR 122、AGI 110、LUK 100、VIT 95、DEX 90、INT 80 | POW 60 → CON 40 → POW 110 → CON 110 → CRT 72 | 聖光打擊、破壞擊、二道聖光、祝福讚歌、神聖防護、爆裂聖光、聖母之祈福、慈悲術、純白百合花、博愛治癒 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434344) [2](https://irowiki.org/wiki/Cardinal) [3](https://irowiki.org/wiki/Arch_Bishop) |
| 武道家 | 連技（預設） | STR 90、AGI 80、VIT 42、DEX 40、INT 14、LUK 2 | — | 彈指神通、六合拳、連環全身掌、猛龍誇強、蓄氣、爆氣 | [1](https://irowiki.org/wiki/Monk) [2](https://irowiki.org/classic/Monk) [3](https://lokagamers.gitbook.io/rowiki/guide/class-guide/monk) |
| 武道家 | 阿修羅 | STR 90、INT 80、DEX 60、VIT 20、AGI 2 | — | 蓄氣、浸透勁、彈指神通、爆氣、阿修羅霸凰拳 | [1](https://openpscalc.com/guides/monk-asura.html) [2](https://irowiki.org/classic/Monk) [3](https://lokagamers.gitbook.io/rowiki/guide/class-guide/monk) |
| 武術宗師 | 連技（預設） | STR 90、AGI 80、VIT 50、DEX 41、INT 14 | — | 六合拳、連環全身掌、猛龍誇強、伏虎拳、氣絕崩擊、彈指神通、爆氣、狂蓄氣 | [1](https://irowiki.org/wiki/Monk) [2](https://irowiki.org/wiki/Champion) [3](https://irowiki.org/classic/Champion) |
| 武術宗師 | 阿修羅 | STR 95、INT 80、DEX 60、VIT 20 | — | 狂蓄氣、猛虎硬爬山、浸透勁、彈指神通、爆氣、阿修羅霸凰拳 | 推論 [1](https://irowiki.org/classic/Champion) [2](https://openpscalc.com/guides/monk-asura.html) |
| 修羅 | 連技（預設） | STR 125、VIT 110、DEX 105、AGI 101、INT 90、LUK 40 | — | 雙龍腳、天羅地網、虎砲、爆氣散彈、閃光連擊、潛龍昇天、吸氣攻、點穴-活 | [1](https://irowiki.org/wiki/Sura) |
| 修羅 | 阿修羅 | STR 120、VIT 120、INT 110、DEX 96、AGI 81、LUK 30 | — | 羅剎破凰擊、爆氣散彈、修羅身彈、虎砲、潛龍昇天、吸氣攻、阿修羅霸凰拳 | [1](https://irowiki.org/wiki/Sura) |
| 修羅（進階轉的） | 連技（預設） | STR 126、VIT 111、DEX 105、AGI 100、INT 91、LUK 40 | — | 雙龍腳、天羅地網、虎砲、爆氣散彈、閃光連擊、潛龍昇天、吸氣攻、點穴-活 | [1](https://irowiki.org/wiki/Sura) |
| 修羅（進階轉的） | 阿修羅 | STR 121、VIT 120、INT 111、DEX 96、AGI 80、LUK 31 | — | 羅剎破凰擊、爆氣散彈、修羅身彈、虎砲、潛龍昇天、吸氣攻、阿修羅霸凰拳 | [1](https://irowiki.org/wiki/Sura) |
| 聖裁者 | 連技（預設） | STR 126、VIT 111、DEX 105、AGI 100、INT 91、LUK 40 | POW 60 → CRT 40 → POW 110 → CRT 110 → CON 72 | 爆破衝擊、烈焰爆彈、焰魔散彈、聖油洗禮、堅毅信念、第二擊:信念、第三擊:懲治、潛龍昇天、狂蓄氣 | [1](https://wiki.muhro.eu/Flame_of_Annihilation_-_An_Inquisitor_Guide_by_Cruro) [2](https://irowiki.org/wiki/Inquisitor) |
| 聖裁者 | 阿修羅 | STR 121、VIT 120、INT 111、DEX 96、AGI 80、LUK 31 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 首章:信仰之力、次章:審判者、最終章:驅魔火焰、第二擊:火焰滅絕、第三擊:火焰彈、堅毅信念、羅剎破凰擊、潛龍昇天 | [1](https://wiki.muhro.eu/Flame_of_Annihilation_-_An_Inquisitor_Guide_by_Cruro) |

### 弓箭手、盜賊

| 職業 | 流派 | 素質的終點 | 特性點的順序 | 主力技能 | 依據 |
| --- | --- | --- | --- | --- | --- |
| 弓箭手 | 弓箭（預設） | DEX 99、AGI 90、INT 36 | — | 二連矢、心神凝聚 | [1](https://irowiki.org/wiki/Archer) [2](https://irowiki.org/wiki/Hunter) [3](https://openpscalc.com/guides/hunter-double-strafe.html) |
| 弓箭手 | 箭雨 | DEX 90、VIT 90、INT 52、AGI 4 | — | 箭雨、心神凝聚 | [1](https://irowiki.org/wiki/Archer) [2](https://irowiki.org/wiki/Hunter) |
| 獵人 | 弓箭（預設） | DEX 99、AGI 90、INT 36 | — | 二連矢、心神凝聚 | [1](https://openpscalc.com/guides/hunter-double-strafe.html) [2](https://lokagamers.gitbook.io/rowiki/guide/class-guide/hunter) [3](https://irowiki.org/classic/Hunter) [4](https://irowiki.org/wiki/Hunter) |
| 獵人 | 獵鷹 | DEX 90、AGI 90、LUK 52、VIT 4 | — | 閃電衝擊、心神凝聚 | [1](https://irowiki.org/wiki/Hunter) [2](https://irowiki.org/classic/Hunter) |
| 獵人 | 箭雨 | DEX 90、VIT 90、INT 52、AGI 4 | — | 箭雨、心神凝聚 | [1](https://irowiki.org/wiki/Hunter) |
| 獵人 | 陷阱 | DEX 90、INT 90、VIT 52、AGI 4 | — | 爆散陷阱、定時爆炸陷阱、霜凍陷阱、地雷陷阱、定位陷阱 | [1](https://irowiki.org/wiki/Hunter) |
| 神射手 | 弓箭（預設） | DEX 99、AGI 90、INT 45、VIT 2 | — | 二連矢、心神凝聚、銳利射擊、狙殺瞄準、風之步 | [1](https://openpscalc.com/guides/hunter-double-strafe.html) [2](https://lokagamers.gitbook.io/rowiki/guide/class-guide/hunter) [3](https://irowiki.org/classic/Sniper) [4](https://irowiki.org/wiki/Sniper) |
| 神射手 | 獵鷹 | DEX 90、AGI 90、LUK 60、VIT 2 | — | 獵鷹突擊、閃電衝擊、心神凝聚、狙殺瞄準、風之步 | [1](https://irowiki.org/wiki/Sniper) [2](https://irowiki.org/classic/Hunter) |
| 神射手 | 箭雨 | DEX 90、VIT 90、INT 60、AGI 2 | — | 箭雨、心神凝聚、銳利射擊、狙殺瞄準 | [1](https://irowiki.org/wiki/Sniper) |
| 神射手 | 陷阱 | DEX 90、INT 90、VIT 60、AGI 2 | — | 爆散陷阱、定時爆炸陷阱、霜凍陷阱、地雷陷阱、定位陷阱 | [1](https://irowiki.org/wiki/Sniper) |
| 遊俠 | 弓箭（預設） | DEX 130、LUK 120、AGI 100、VIT 90、INT 80 | — | 箭雨風暴、瞄準標靶、菁英狙擊、微風恐懼 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠 | 獵鷹 | DEX 120、AGI 120、LUK 120、VIT 80、INT 80 | — | 狼突擊、微風恐懼、菁英狙擊、閃電衝擊、心神凝聚 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠 | 箭雨 | DEX 130、INT 120、LUK 91、VIT 90、AGI 90 | — | 箭雨風暴、菁英狙擊、偽裝戰術 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠 | 陷阱 | DEX 120、INT 120、VIT 110、AGI 89、LUK 77、STR 50 | — | 榴霰彈、燃燒陷阱、冰封陷阱、雷管 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠（進階轉的） | 弓箭（預設） | DEX 130、LUK 120、AGI 103、VIT 90、INT 80、STR 3 | — | 銳利射擊、狙殺瞄準、風之步、箭雨風暴、瞄準標靶、菁英狙擊、微風恐懼 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠（進階轉的） | 獵鷹 | AGI 121、DEX 120、LUK 120、VIT 82、INT 80 | — | 狼突擊、微風恐懼、菁英狙擊、獵鷹突擊、狙殺瞄準、風之步 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠（進階轉的） | 箭雨 | DEX 130、INT 121、VIT 92、LUK 91、AGI 90 | — | 箭雨風暴、菁英狙擊、偽裝戰術 | [1](https://irowiki.org/wiki/Ranger) |
| 遊俠（進階轉的） | 陷阱 | DEX 121、INT 120、VIT 111、AGI 89、LUK 77、STR 50 | — | 榴霰彈、燃燒陷阱、冰封陷阱、雷管 | [1](https://irowiki.org/wiki/Ranger) |
| 風鷹狩獵者 | 弓箭（預設） | DEX 130、LUK 120、AGI 103、VIT 90、INT 80、STR 3 | POW 40 → CRT 40 → POW 80 → CRT 80 → CON 35 → POW 110 → CRT 110 → CON 72 | 漸進狙擊、毀滅風暴、八風標記、憤怒暴風、銳利射擊、狙殺瞄準、風之步、箭雨風暴、瞄準標靶、菁英狙擊、微風恐懼 | [1](https://irowiki.org/wiki/Ranger) [2](https://irowiki.org/wiki/Windhawk) [3](https://wiki.muhro.eu/Wind_Hawk_Guide_by_Hurt_Locker) |
| 風鷹狩獵者 | 獵鷹 | AGI 121、DEX 120、LUK 120、VIT 82、INT 80 | CON 50 → POW 50 → CON 100 → POW 100 → CRT 35 → CON 110 → POW 110 → CRT 72 | 獵鷹奇襲、獵鷹狙擊、微風恐懼、菁英狙擊、獵鷹突擊、狙殺瞄準、風之步 | [1](https://irowiki.org/wiki/Ranger) [2](https://irowiki.org/wiki/Windhawk) [3](https://wiki.muhro.eu/Wind_Hawk_Guide_by_Hurt_Locker) |
| 風鷹狩獵者 | 箭雨 | DEX 130、INT 121、VIT 92、LUK 91、AGI 90 | POW 50 → CON 50 → POW 100 → CON 100 → CRT 35 → POW 110 → CON 110 → CRT 72 | 毀滅風暴、憤怒暴風、八風標記、箭雨風暴、菁英狙擊、偽裝戰術 | 推論 [1](https://irowiki.org/wiki/Ranger) [2](https://irowiki.org/wiki/Windhawk) [3](https://wiki.muhro.eu/Wind_Hawk_Guide_by_Hurt_Locker) |
| 風鷹狩獵者 | 陷阱 | DEX 121、INT 120、VIT 111、AGI 89、LUK 77、STR 50 | CON 50 → POW 50 → CON 100 → POW 100 → CRT 35 → CON 110 → POW 110 → CRT 72 | 深盲陷阱、磐石陷阱、急速陷阱、火焰陷阱、榴霰彈、燃燒陷阱、冰封陷阱、雷管 | 推論 [1](https://irowiki.org/wiki/Ranger) [2](https://irowiki.org/wiki/Windhawk) [3](https://wiki.muhro.eu/Wind_Hawk_Guide_by_Hurt_Locker) |
| 吟遊詩人 | 戰鬥（預設） | DEX 90、INT 71、AGI 50、VIT 50、LUK 3 | — | 樂器攻擊、二連矢、布萊奇之詩 | 推論 [1](https://irowiki.org/wiki/Bard) [2](https://irowiki.org/classic/Bard) |
| 吟遊詩人 | 箭雨 | DEX 90、VIT 90、INT 52、AGI 4 | — | 箭雨、心神凝聚 | [1](https://irowiki.org/wiki/Bard) |
| 吟遊詩人 | 輔助 | DEX 80、INT 80、VIT 77、AGI 4 | — | 布萊奇之詩、刺客的黃昏、伊登的蘋果、安可、箭雨 | [1](https://irowiki.org/wiki/Minstrel) [2](https://irowiki.org/wiki/Bard) |
| 搞笑藝人 | 戰鬥（預設） | DEX 90、INT 77、AGI 50、VIT 50、LUK 2 | — | 奧義箭亂舞、樂器攻擊、二連矢、布萊奇之詩 | 推論 [1](https://irowiki.org/wiki/Bard) [2](https://irowiki.org/classic/Bard) [3](https://irowiki.org/classic/Gypsy) [4](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 搞笑藝人 | 箭雨 | DEX 90、VIT 90、INT 60、AGI 2 | — | 箭雨、心神凝聚、奧義箭亂舞 | [1](https://irowiki.org/wiki/Bard) |
| 搞笑藝人 | 輔助 | VIT 83、DEX 80、INT 80、AGI 2 | — | 布萊奇之詩、刺客的黃昏、伊登的蘋果、安可、箭雨 | [1](https://irowiki.org/wiki/Minstrel) [2](https://irowiki.org/wiki/Bard) |
| 宮廷樂師 | 戰鬥（預設） | DEX 120、AGI 120、INT 120、VIT 87、LUK 72、STR 2 | — | 大暴雨、樂器攻擊、朝風車突擊 | [1](https://irowiki.org/wiki/Maestro) |
| 宮廷樂師 | 音波 | INT 125、AGI 120、DEX 117、VIT 79、LUK 72、STR 3 | — | 殘響、重金屬音樂、無限哼唱聲 | [1](https://irowiki.org/wiki/Maestro) |
| 宮廷樂師 | 輔助 | INT 120、VIT 120、AGI 113、DEX 100、LUK 77、STR 4 | — | 布萊奇之詩、豐年頌、朝風車突擊、回音之歌、和聲演奏、殘響 | [1](https://irowiki.org/wiki/Wanderer) |
| 宮廷樂師（進階轉的） | 戰鬥（預設） | DEX 121、AGI 120、INT 120、VIT 89、LUK 72、STR 2 | — | 大暴雨、樂器攻擊、朝風車突擊 | [1](https://irowiki.org/wiki/Maestro) |
| 宮廷樂師（進階轉的） | 音波 | INT 126、AGI 120、DEX 117、VIT 81、LUK 72、STR 2 | — | 殘響、重金屬音樂、無限哼唱聲 | [1](https://irowiki.org/wiki/Maestro) |
| 宮廷樂師（進階轉的） | 輔助 | VIT 121、INT 120、AGI 113、DEX 101、LUK 78、STR 2 | — | 布萊奇之詩、豐年頌、朝風車突擊、回音之歌、和聲演奏、殘響 | [1](https://irowiki.org/wiki/Wanderer) |
| 天籟頌者 | 戰鬥（預設） | DEX 121、AGI 120、INT 120、VIT 89、LUK 72、STR 2 | CON 50 → POW 50 → CON 100 → POW 100 → CON 110 → POW 110 → WIS 44 → STA 28 | 玫瑰箭矢、節奏射擊、混聲烙印、大暴雨、樂器攻擊、朝風車突擊 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Maestro) [3](https://wiki.muhro.eu/XoSofiya%27s_(Let%27s_Get)_Physical_Performer_Guide) [4](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 天籟頌者 | 音波 | INT 126、AGI 120、DEX 117、VIT 81、LUK 72、STR 2 | SPL 50 → CON 50 → SPL 100 → CON 100 → SPL 110 → CON 110 → WIS 44 → STA 28 | 金屬狂怒、混聲烙印、節奏戰波、殘響、重金屬音樂、無限哼唱聲 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Maestro) [3](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 天籟頌者 | 輔助 | VIT 121、INT 120、AGI 113、DEX 101、LUK 78、STR 2 | STA 40 → WIS 40 → CON 40 → STA 80 → WIS 80 → CON 90 → SPL 25 → STA 97 | 布萊奇之詩、豐年頌、朝風車突擊、回音之歌、和聲演奏、殘響、音樂劇插曲、暮色小夜曲、普隆德拉進行曲 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Wanderer) |
| 舞孃 | 戰鬥（預設） | DEX 90、INT 71、AGI 50、VIT 50、LUK 3 | — | 纏箭投擲、二連矢、為您服務 | 推論 [1](https://irowiki.org/wiki/Dancer) [2](https://irowiki.org/classic/Dancer) |
| 舞孃 | 箭雨 | DEX 90、VIT 90、INT 52、AGI 4 | — | 箭雨、心神凝聚 | [1](https://irowiki.org/wiki/Dancer) |
| 舞孃 | 輔助 | DEX 80、INT 80、VIT 77、AGI 4 | — | 為您服務、女神之吻、哼唱之音、安可、箭雨 | 推論 [1](https://irowiki.org/wiki/Minstrel) [2](https://irowiki.org/wiki/Dancer) |
| 冷豔舞姬 | 戰鬥（預設） | DEX 90、INT 77、AGI 50、VIT 50、LUK 2 | — | 奧義箭亂舞、纏箭投擲、二連矢、為您服務 | 推論 [1](https://irowiki.org/wiki/Dancer) [2](https://irowiki.org/classic/Dancer) [3](https://irowiki.org/classic/Gypsy) [4](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 冷豔舞姬 | 箭雨 | DEX 90、VIT 90、INT 60、AGI 2 | — | 箭雨、心神凝聚、奧義箭亂舞 | [1](https://irowiki.org/wiki/Dancer) |
| 冷豔舞姬 | 輔助 | VIT 83、DEX 80、INT 80、AGI 2 | — | 為您服務、女神之吻、哼唱之音、安可、箭雨 | 推論 [1](https://irowiki.org/wiki/Minstrel) [2](https://irowiki.org/wiki/Dancer) [3](https://irowiki.org/classic/Gypsy) |
| 浪姬舞者 | 戰鬥（預設） | DEX 120、AGI 120、INT 120、VIT 87、LUK 72、STR 2 | — | 大暴雨、纏箭投擲、搖擺舞 | [1](https://irowiki.org/wiki/Wanderer) |
| 浪姬舞者 | 音波 | INT 125、AGI 120、DEX 117、VIT 79、LUK 72、STR 3 | — | 殘響、重金屬音樂、無限哼唱聲 | [1](https://irowiki.org/wiki/Wanderer) |
| 浪姬舞者 | 輔助 | INT 120、VIT 120、AGI 113、DEX 100、LUK 77、STR 4 | — | 為您服務、豐年頌、搖擺舞、戀人交響樂、月光小夜曲、殘響 | [1](https://irowiki.org/wiki/Wanderer) |
| 浪姬舞者（進階轉的） | 戰鬥（預設） | DEX 121、AGI 120、INT 120、VIT 89、LUK 72、STR 2 | — | 大暴雨、纏箭投擲、搖擺舞 | [1](https://irowiki.org/wiki/Wanderer) |
| 浪姬舞者（進階轉的） | 音波 | INT 126、AGI 120、DEX 117、VIT 81、LUK 72、STR 2 | — | 殘響、重金屬音樂、無限哼唱聲 | [1](https://irowiki.org/wiki/Wanderer) |
| 浪姬舞者（進階轉的） | 輔助 | VIT 121、INT 120、AGI 113、DEX 101、LUK 78、STR 2 | — | 為您服務、豐年頌、搖擺舞、戀人交響樂、月光小夜曲、殘響 | [1](https://irowiki.org/wiki/Wanderer) |
| 樂之舞靈 | 戰鬥（預設） | DEX 121、AGI 120、INT 120、VIT 89、LUK 72、STR 2 | CON 50 → POW 50 → CON 100 → POW 100 → CON 110 → POW 110 → WIS 44 → STA 28 | 玫瑰箭矢、節奏射擊、混聲烙印、大暴雨、纏箭投擲、搖擺舞 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Wanderer) [3](https://wiki.muhro.eu/XoSofiya%27s_(Let%27s_Get)_Physical_Performer_Guide) [4](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 樂之舞靈 | 音波 | INT 126、AGI 120、DEX 117、VIT 81、LUK 72、STR 2 | SPL 50 → CON 50 → SPL 100 → CON 100 → SPL 110 → CON 110 → WIS 44 → STA 28 | 金屬狂怒、混聲烙印、節奏戰波、殘響、重金屬音樂、無限哼唱聲 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Wanderer) [3](https://wiki.muhro.eu/The_Performer's_Life_By_Conga_Lyne) |
| 樂之舞靈 | 輔助 | VIT 121、INT 120、AGI 113、DEX 101、LUK 78、STR 2 | STA 40 → WIS 40 → CON 40 → STA 80 → WIS 80 → CON 90 → SPL 25 → STA 97 | 為您服務、豐年頌、搖擺舞、戀人交響樂、月光小夜曲、殘響、音樂劇插曲、暮色小夜曲、普隆德拉進行曲 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436125) [2](https://irowiki.org/wiki/Wanderer) |
| 盜賊 | 匕首（預設） | AGI 80、STR 80、VIT 51、DEX 45、LUK 20 | — | 施毒 | [1](https://irowiki.org/wiki/Thief) |
| 盜賊 | 弓箭 | DEX 90、AGI 80、VIT 50、INT 36、LUK 2 | — |  | [1](https://irowiki.org/wiki/Thief) |
| 刺客 | 拳刃（預設） | AGI 80、STR 80、VIT 41、DEX 40、LUK 40 | — | 音速投擲、塗毒 | 推論 [1](https://irowiki.org/wiki/Assassin) [2](https://irowiki.org/classic/Assassin) |
| 刺客 | 雙刀 | STR 85、AGI 80、DEX 50、VIT 37、LUK 20 | — | 塗毒 | 推論 [1](https://irowiki.org/wiki/Assassin) [2](https://irowiki.org/classic/Assassin) |
| 刺客 | 爆發 | STR 90、AGI 70、VIT 52、DEX 50 | — | 音速投擲、無影之牙 | 推論 [1](https://irowiki.org/classic/Assassin_Cross) [2](https://irowiki.org/classic/Assassin) |
| 十字刺客 | 拳刃（預設） | AGI 80、STR 80、VIT 49、DEX 41、LUK 40 | — | 音速投擲、塗毒、致命塗毒 | 推論 [1](https://irowiki.org/wiki/Assassin) [2](https://irowiki.org/classic/Assassin_Cross) |
| 十字刺客 | 雙刀 | STR 85、AGI 80、DEX 50、VIT 46、LUK 21 | — | 塗毒、致命塗毒 | 推論 [1](https://irowiki.org/wiki/Assassin) [2](https://irowiki.org/classic/Assassin) |
| 十字刺客 | 爆發 | STR 90、AGI 70、VIT 59、DEX 50、LUK 2 | — | 音速投擲、黑暗瞬間、致命塗毒 | 推論 [1](https://irowiki.org/classic/Assassin_Cross) [2](https://irowiki.org/classic/Assassin) |
| 十字刺客 | 心靈震波 | INT 85、STR 80、AGI 45、VIT 45、DEX 30 | — | 心靈震波、致命塗毒、黑暗瞬間 | 推論 [1](https://irowiki.org/classic/Assassin_Cross) |
| 十字斬首者 | 拳刃（預設） | STR 120、LUK 120、AGI 110、DEX 95、VIT 90、INT 5 | — | 迴旋刀刃、迴旋十字斬、塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) [2](https://www.idrowiki.org/klasik/Guillotine_Cross) |
| 十字斬首者 | 雙刀 | AGI 120、STR 120、LUK 120、DEX 80、VIT 80 | — | 致命爪痕、幻影步、十字斬、塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) [2](https://www.idrowiki.org/klasik/Guillotine_Cross) |
| 十字斬首者 | 爆發 | STR 125、LUK 125、DEX 92、AGI 91、VIT 90 | — | 十字斬、致命爪痕、塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) |
| 十字斬首者（進階轉的） | 拳刃（預設） | LUK 121、STR 120、AGI 111、DEX 95、VIT 90、INT 3 | — | 迴旋刀刃、迴旋十字斬、致命塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) [2](https://www.idrowiki.org/klasik/Guillotine_Cross) |
| 十字斬首者（進階轉的） | 雙刀 | LUK 121、AGI 120、STR 120、DEX 82、VIT 80 | — | 致命爪痕、幻影步、十字斬、致命塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) [2](https://www.idrowiki.org/klasik/Guillotine_Cross) |
| 十字斬首者（進階轉的） | 爆發 | STR 126、LUK 125、AGI 92、DEX 92、VIT 90、INT 3 | — | 十字斬、致命爪痕、致命塗毒 | [1](https://irowiki.org/wiki/Guillotine_Cross) |
| 十字斬首者（進階轉的） | 心靈震波 | STR 121、INT 120、DEX 101、VIT 91、AGI 80、LUK 69 | — | 心靈震波、致命爪痕、致命塗毒 | 推論 [1](https://irowiki.org/wiki/Guillotine_Cross) [2](https://irowiki.org/classic/Assassin_Cross) |
| 十字影武 | 拳刃（預設） | LUK 121、STR 120、AGI 111、DEX 95、VIT 90、INT 3 | POW 50 → CRT 40 → POW 100 → CRT 100 → CON 35 → POW 110 → CRT 110 → CON 72 | 野蠻衝擊、神力撞擊、魅影強化、迷惑魅影、迴旋刀刃、迴旋十字斬、致命塗毒 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434443) [2](https://irowiki.org/wiki/Guillotine_Cross) [3](https://www.idrowiki.org/klasik/Guillotine_Cross) [4](https://irowiki.org/wiki/SX) [5](https://freyawiki.ragnarevival.com/guides/muhro/niru_s_guide_to_becoming_a_semi-pro_sx) |
| 十字影武 | 雙刀 | LUK 121、AGI 120、STR 120、DEX 82、VIT 80 | POW 50 → CRT 40 → POW 100 → CRT 100 → CON 35 → POW 110 → CRT 110 → CON 72 | 永恆斬擊、暗影刺擊、十字斬擊、魅影強化、致命爪痕、幻影步、十字斬、致命塗毒 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434443) [2](https://irowiki.org/wiki/Guillotine_Cross) [3](https://www.idrowiki.org/klasik/Guillotine_Cross) [4](https://irowiki.org/wiki/SX) |
| 十字影武 | 爆發 | STR 126、LUK 125、AGI 92、DEX 92、VIT 90、INT 3 | POW 50 → CRT 40 → POW 100 → CRT 100 → CON 35 → POW 110 → CRT 110 → CON 72 | 致命影爪、野蠻衝擊、魅影強化、十字斬、致命爪痕、致命塗毒 | [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=434443) [2](https://irowiki.org/wiki/Guillotine_Cross) [3](https://irowiki.org/wiki/SX) [4](https://freyawiki.ragnarevival.com/guides/muhro/niru_s_guide_to_becoming_a_semi-pro_sx) |
| 流氓 | 匕首（預設） | AGI 80、STR 80、VIT 51、DEX 45、LUK 20 | — | 背刺、潛擊 | [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/classic/Rogue) |
| 流氓 | 弓箭 | DEX 90、AGI 80、VIT 50、INT 36、LUK 2 | — | 二連矢 | [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/classic/Rogue) |
| 流氓 | 魔法 | AGI 80、INT 80、DEX 70、VIT 25、LUK 2 | — | 二連矢 | 推論 [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/wiki/Shadow_Chaser) |
| 神行太保 | 匕首（預設） | AGI 80、STR 80、VIT 58、DEX 45、LUK 21 | — | 背刺、潛擊 | [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/classic/Rogue) [3](https://irowiki.org/classic/Stalker) |
| 神行太保 | 弓箭 | DEX 90、AGI 80、VIT 50、INT 46 | — | 二連矢 | [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/classic/Rogue) [3](https://irowiki.org/classic/Stalker) |
| 神行太保 | 魔法 | AGI 80、INT 80、DEX 70、VIT 37 | — | 二連矢 | 推論 [1](https://irowiki.org/wiki/Rogue) [2](https://irowiki.org/wiki/Shadow_Chaser) |
| 魅影追蹤者 | 匕首（預設） | AGI 120、STR 120、DEX 100、LUK 89、VIT 81、INT 70 | — | 致命威脅 | [1](https://irowiki.org/wiki/Shadow_Chaser) |
| 魅影追蹤者 | 弓箭 | DEX 130、AGI 110、INT 103、LUK 100、VIT 90、STR 3 | — | 三角射擊、二連矢 | 推論 [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) |
| 魅影追蹤者 | 魔法 | DEX 121、INT 120、AGI 110、VIT 101、LUK 80、STR 3 | — | 自動魅影念咒、繁殖 | 推論 [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) |
| 魅影追蹤者（進階轉的） | 匕首（預設） | STR 121、AGI 120、DEX 101、LUK 89、VIT 81、INT 70 | — | 致命威脅 | [1](https://irowiki.org/wiki/Shadow_Chaser) |
| 魅影追蹤者（進階轉的） | 弓箭 | DEX 130、AGI 112、INT 103、LUK 100、VIT 90、STR 5 | — | 三角射擊、二連矢 | 推論 [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) |
| 魅影追蹤者（進階轉的） | 魔法 | DEX 121、INT 121、AGI 111、VIT 101、LUK 80 | — | 自動魅影念咒、繁殖 | 推論 [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) |
| 深淵追跡者 | 匕首（預設） | STR 121、AGI 120、DEX 101、LUK 89、VIT 81、INT 70 | POW 60 → CON 40 → POW 110 → CON 110 → CRT 72 | 靈巧刺擊、深淵匕首、追擊突斷、深淵殺手、致命威脅 | [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://wiki.muhro.eu/Melee_Abyss_Chaser_Guide_by_Satsujinhan) [3](https://irowiki.org/wiki/Abyss_Slayer) [4](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436327) |
| 深淵追跡者 | 弓箭 | DEX 130、AGI 112、INT 103、LUK 100、VIT 90、STR 5 | CON 60 → POW 50 → CON 110 → POW 110 → CRT 72 | 狂暴射擊、追襲射擊、突擊滑行、連鎖射擊、深淵殺手、三角射擊、二連矢 | [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) [3](https://wiki.muhro.eu/Frenzied_Guide_to_Ranged_AC) |
| 深淵追跡者 | 魔法 | DEX 121、INT 121、AGI 111、VIT 101、LUK 80 | SPL 60 → CON 50 → SPL 110 → CON 110 → WIS 44 → STA 28 | 深淵墳場、深淵之焰、萬丈深淵、深淵殺手、自動魅影念咒、繁殖 | 推論 [1](https://irowiki.org/wiki/Shadow_Chaser) [2](https://idrowiki.org/klasik/Shadow_Chaser) [3](https://wiki.muhro.eu/General_Magic_and_Auto_Attack_Abyss_Chaser_Luxury_Sub-Guide_by_Sophie/Joan) |

### 擴充職業

| 職業 | 流派 | 素質的終點 | 特性點的順序 | 主力技能 | 依據 |
| --- | --- | --- | --- | --- | --- |
| 初學者 | 通用（預設） | DEX 15 | — |  | 推論 [1](https://irowiki.org/wiki/Novice) |
| 初學者 | 近戰 | AGI 50、STR 25、DEX 20 | — |  | [1](https://irowiki.org/wiki/Novice) |
| 初學者 | 魔法 | DEX 40、INT 40、VIT 30、STR 20 | — |  | 推論 [1](https://irowiki.org/wiki/Novice) [2](https://irowiki.org/wiki/Super_Novice) |
| 超級初學者 | 魔法 | DEX 90、INT 90、VIT 45、STR 20、AGI 2 | — | 火箭術、冰箭術、雷擊術、雷爆術 | [1](https://irowiki.org/wiki/Super_Novice) [2](https://www.ptt.cc/bbs/RO/M.1589251269.A.904.html) |
| 擴充型超級初學者 | 魔法 | INT 130、DEX 121、VIT 101、LUK 80、AGI 70、STR 41 | — | 暴風雪、雷鳴術、怒雷強擊、隕石術 | 推論 [1](https://irowiki.org/wiki/Super_Novice) [2](https://irowiki.org/wiki/Expanded_Super_Novice) [3](https://www.ptt.cc/bbs/RO/M.1589251269.A.904.html) |
| 終極初學者 | 魔法 | INT 130、DEX 121、VIT 101、LUK 80、AGI 70、STR 41 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 念力連擊攻擊、地獄毀滅、雷鳴術風暴 | 推論 [1](https://forum.gamer.com.tw/C.php?bsn=4212&snA=438424) [2](https://irowiki.org/wiki/Hyper_Novice) [3](https://wiki.muhro.eu/Hyper_Novice) [4](https://www.scribd.com/document/954780993/Guide-Hyper-Novice) |
| 超級初學者 | 近戰（預設） | STR 90、AGI 90、DEX 50、INT 10 | — | 二刀連擊、狂擊、怒爆 | [1](https://irowiki.org/wiki/Super_Novice) |
| 擴充型超級初學者 | 近戰（預設） | STR 120、AGI 110、VIT 101、DEX 100、LUK 100、INT 60 | — | 背刺、狂擊、怒爆 | 推論 [1](https://irowiki.org/wiki/Super_Novice) [2](https://irowiki.org/wiki/Expanded_Super_Novice) |
| 終極初學者 | 近戰（預設） | STR 120、AGI 110、VIT 101、DEX 100、LUK 100、INT 60 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 雙重怪物互擊、巨型音速投擲、連續盾擊衝撞 | 推論 [1](https://irowiki.org/wiki/Hyper_Novice) [2](https://wiki.muhro.eu/Hyper_Novice) |
| 跆拳少年少女 | 月光 | STR 99、DEX 64、VIT 60、INT 25、AGI 11、LUK 2 | — | 迴旋準備、迴旋踢、溫暖的風 | 推論 [1](https://irowiki.org/wiki/TaeKwon_Kid) [2](https://irowiki.org/wiki/Star_Gladiator) |
| 拳聖 | 月光 | STR 99、DEX 64、VIT 60、INT 25、AGI 11、LUK 2 | — | 還擊踢、迴旋踢、太陽和月亮和星星的憎惡、太陽的憤怒、月亮的憤怒、星星的憤怒 | 推論 [1](https://irowiki.org/wiki/Star_Gladiator) [2](https://irowiki.org/wiki/TaeKwon_Kid) |
| 拳皇 | 月光 | LUK 125、STR 120、DEX 107、VIT 100、INT 72、AGI 12 | — | 月亮英姿、朔月腳、滿月腳、月亮光輝 | 推論 [1](https://irowiki.org/wiki/Star_Emperor) [2](https://irowiki.org/wiki/Sky_Emperor) [3](https://www.ptt.cc/bbs/RO/M.1605382393.A.A7B.html) |
| 天帝 | 月光 | LUK 125、STR 120、DEX 107、VIT 100、INT 72、AGI 12 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 天晨一月、天月、天晨一陽 | [1](https://irowiki.org/wiki/Sky_Emperor) [2](https://wiki.muhro.eu/Sky_Emperor) |
| 跆拳少年少女 | 太陽（預設） | STR 99、DEX 64、VIT 60、INT 25、AGI 11、LUK 2 | — | 還擊準備、還擊踢、踢準備、轉身踢 | 推論 [1](https://irowiki.org/wiki/TaeKwon_Kid) [2](https://irowiki.org/wiki/Star_Gladiator) [3](https://www.inven.co.kr/board/ro/1957/1678) [4](https://www.inven.co.kr/board/ro/1957/2229) |
| 拳聖 | 太陽（預設） | STR 99、DEX 64、VIT 60、INT 25、AGI 11、LUK 2 | — | 還擊踢、轉身踢、太陽和月亮和星星的憎惡、太陽的憤怒、月亮的憤怒、星星的憤怒 | 推論 [1](https://irowiki.org/wiki/Star_Gladiator) [2](https://www.inven.co.kr/board/ro/1957/1678) |
| 拳皇 | 太陽（預設） | LUK 125、STR 120、DEX 107、VIT 100、INT 72、AGI 12 | — | 太陽英姿、紅焰腳、太陽爆炸、太陽光輝 | 推論 [1](https://irowiki.org/wiki/Star_Emperor) [2](https://www.inven.co.kr/board/ro/1957/1678) [3](https://www.ptt.cc/bbs/RO/M.1605382393.A.A7B.html) |
| 天帝 | 太陽（預設） | LUK 125、STR 120、DEX 107、VIT 100、INT 72、AGI 12 | POW 60 → CON 40 → POW 110 → CRT 72 → CON 110 | 天晨一陽、天陽、天氣神陽 | 推論 [1](https://irowiki.org/wiki/Sky_Emperor) [2](https://wiki.muhro.eu/Sky_Emperor) |
| 跆拳少年少女 | 魔法 | INT 99、DEX 80、VIT 38、STR 30、AGI 2 | — | 迴旋準備、迴旋踢 | 推論 [1](https://irowiki.org/wiki/TaeKwon_Kid) [2](https://irowiki.org/wiki/Soul_Linker) |
| 跆拳少年少女 | 靈擊 | INT 99、AGI 72、DEX 51、STR 30 | — | 迴旋準備、迴旋踢 | 推論 [1](https://irowiki.org/wiki/TaeKwon_Kid) [2](https://irowiki.org/wiki/Soul_Linker) |
| 跆拳少年少女 | 輔助 | INT 90、VIT 80、DEX 60、STR 20、AGI 2 | — | 迴旋準備、迴旋踢 | 推論 [1](https://irowiki.org/wiki/TaeKwon_Kid) [2](https://irowiki.org/wiki/Soul_Linker) |
| 悟靈士 | 魔法（預設） | INT 99、DEX 80、VIT 38、STR 30、AGI 2 | — | 艾斯敦、艾斯麻、凱阿希、溫暖的風 | [1](https://irowiki.org/wiki/Soul_Linker) |
| 悟靈士 | 靈擊 | INT 99、AGI 72、DEX 51、STR 30 | — | 艾斯敦、艾斯麻、凱阿希、溫暖的風 | [1](https://irowiki.org/wiki/Soul_Linker) |
| 悟靈士 | 輔助 | INT 90、VIT 80、DEX 60、STR 20、AGI 2 | — | 凱阿希、凱易哲、凱誣僕、凱易特、艾斯敦 | [1](https://irowiki.org/wiki/Soul_Linker) |
| 獵靈士 | 魔法（預設） | INT 130、DEX 120、AGI 100、VIT 81、LUK 80、STR 31 | — | 艾斯帕、邪靈爆炸、邪惡靈魂詛咒、靈魂收割 | [1](https://irowiki.org/wiki/Soul_Reaper) |
| 獵靈士 | 靈擊 | INT 130、DEX 120、AGI 100、VIT 81、LUK 80、STR 31 | — | 艾斯帕、艾斯核、艾斯哈、溫暖的風 | [1](https://irowiki.org/wiki/Soul_Reaper) |
| 獵靈士 | 輔助 | INT 121、DEX 120、VIT 120、LUK 80、AGI 71、STR 20 | — | 靈魂集結、精靈靈魂、隼鷹靈魂、巨人靈魂、凱渥特 | 推論 [1](https://irowiki.org/wiki/Soul_Reaper) |
| 契靈士 | 魔法（預設） | INT 130、DEX 120、AGI 100、VIT 81、LUK 80、STR 31 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 青龍符、白虎符、朱雀符、玄武符 | [1](https://irowiki.org/wiki/Soul_Ascetic) [2](https://www.ptt.cc/bbs/RO/M.1705929166.A.FAD.html) |
| 契靈士 | 靈擊 | INT 130、DEX 120、AGI 100、VIT 81、LUK 80、STR 31 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 死靈淨化、邪惡靈魂詛咒、竊魂平安符、靈魂聚集 | 推論 [1](https://irowiki.org/wiki/Soul_Ascetic) |
| 契靈士 | 輔助 | INT 121、DEX 120、VIT 120、LUK 80、AGI 71、STR 20 | SPL 40 → WIS 60 → STA 40 → SPL 110 → WIS 100 → STA 82 | 武士符、法師符、護身符、城隍廟 | 推論 [1](https://irowiki.org/wiki/Soul_Ascetic) |
| 忍者 | 投擲（預設） | STR 90、AGI 70、DEX 40、VIT 40、INT 39 | — | 投擲飛刀、投擲飛鏢、金蟬脫殼、念 | [1](https://irowiki.org/wiki/Ninja) |
| 忍者 | 忍術 | INT 91、DEX 90、VIT 51、AGI 2 | — | 火炎陣、爆炎龍、火炎花、冰閃槍、金蟬脫殼 | [1](https://irowiki.org/wiki/Ninja) [2](https://irowiki.org/classic/Ninja) |
| 忍者 | 近戰 | STR 90、AGI 80、DEX 50、LUK 30、INT 15 | — | 霧裡砍劈、隱身攻擊、金蟬脫殼 | [1](https://irowiki.org/wiki/Ninja) |
| 日影忍者 | 投擲（預設） | STR 121、DEX 111、AGI 100、VIT 100、INT 80、LUK 80 | — | 投擲飛刀、八方飛刀、風魔飛鏢之飛舞 | [1](https://irowiki.org/wiki/Oboro) [2](https://www.ptt.cc/bbs/RO/M.1547420894.A.CE5.html) |
| 日影忍者 | 忍術 | DEX 120、INT 120、AGI 110、VIT 100、LUK 70、STR 41 | — | 十六夜、爆炎龍、火炎陣、火炎花、火符:炎天 | [1](https://irowiki.org/wiki/Oboro) |
| 日影忍者 | 近戰 | STR 124、AGI 110、DEX 100、VIT 100、LUK 90、INT 60 | — | 幽冥十字斬、暗雲、十六夜 | 推論 [1](https://irowiki.org/wiki/Oboro) [2](https://divine-pride.net/database/skill/3004) |
| 流浪忍者 | 投擲（預設） | STR 121、DEX 111、AGI 100、VIT 100、INT 80、LUK 80 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 飛刀–扭曲、飛刀 - 旋轉、飛刀 - 噩夢、詭影狩獵 | [1](https://wiki.muhro.eu/Ranged_Shinkiro_Guide_by_Hurt_Locker) [2](https://wiki.muhro.eu/Shinkiro) [3](https://irowiki.org/wiki/Shinkiro) |
| 流浪忍者 | 忍術 | DEX 120、INT 120、AGI 110、VIT 100、LUK 70、STR 41 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 暗戰砲、火焰砲、暗黑龍 - 噩夢、十六夜 | [1](https://wiki.muhro.eu/Dark_Flame_Master_Shiranui_Luxury_Sub-Guide_by_Sophie/Joan) [2](https://wiki.muhro.eu/Shinkiro) [3](https://irowiki.org/wiki/Shinkiro) |
| 流浪忍者 | 近戰 | STR 124、AGI 110、DEX 100、VIT 100、LUK 90、INT 60 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 詭影狩獵、詭影舞動、詭影閃光、詭影 - 噩夢 | 推論 [1](https://wiki.muhro.eu/Shinkiro) [2](https://irowiki.org/wiki/Shinkiro) |
| 月影忍者 | 投擲（預設） | STR 121、DEX 111、AGI 100、VIT 100、INT 80、LUK 80 | — | 投擲飛刀、八方飛刀、風魔飛鏢之飛舞 | [1](https://irowiki.org/wiki/Oboro) [2](https://www.ptt.cc/bbs/RO/M.1547420894.A.CE5.html) |
| 月影忍者 | 忍術 | DEX 120、INT 120、AGI 110、VIT 100、LUK 70、STR 41 | — | 十六夜、爆炎龍、火炎陣、火炎花、火符:炎天 | [1](https://irowiki.org/wiki/Oboro) |
| 月影忍者 | 近戰 | STR 124、AGI 110、DEX 100、VIT 100、LUK 90、INT 60 | — | 幽冥十字斬、暗雲、十六夜 | 推論 [1](https://irowiki.org/wiki/Oboro) [2](https://divine-pride.net/database/skill/3004) |
| 疾風忍者 | 投擲（預設） | STR 121、DEX 111、AGI 100、VIT 100、INT 80、LUK 80 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 飛刀–扭曲、飛刀 - 旋轉、飛刀 - 噩夢、詭影狩獵 | [1](https://wiki.muhro.eu/Ranged_Shinkiro_Guide_by_Hurt_Locker) [2](https://wiki.muhro.eu/Shinkiro) [3](https://irowiki.org/wiki/Shiranui) |
| 疾風忍者 | 忍術 | DEX 120、INT 120、AGI 110、VIT 100、LUK 70、STR 41 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 暗戰砲、火焰砲、暗黑龍 - 噩夢、十六夜 | [1](https://wiki.muhro.eu/Dark_Flame_Master_Shiranui_Luxury_Sub-Guide_by_Sophie/Joan) [2](https://wiki.muhro.eu/Shinkiro) [3](https://irowiki.org/wiki/Shiranui) |
| 疾風忍者 | 近戰 | STR 124、AGI 110、DEX 100、VIT 100、LUK 90、INT 60 | POW 60 → CON 40 → POW 110 → CON 110 → STA 72 | 詭影狩獵、詭影舞動、詭影閃光、詭影 - 噩夢 | 推論 [1](https://wiki.muhro.eu/Shinkiro) [2](https://irowiki.org/wiki/Shiranui) |
| 神槍手 | 格林 | DEX 92、AGI 91、INT 40、VIT 20 | — | 格林狂熱、命中率遞增、三連攻擊 | 推論 [1](https://irowiki.org/wiki/Gunslinger) [2](https://irowiki.org/classic/Gunslinger) |
| 神槍手 | 手槍（預設） | DEX 92、AGI 91、INT 40、VIT 20 | — | 連鎖衝擊、五連擊、亡命之徒、命中率遞增 | 推論 [1](https://irowiki.org/wiki/Gunslinger) [2](https://irowiki.org/classic/Gunslinger) |
| 神槍手 | 霰彈 | DEX 91、VIT 90、INT 51、AGI 2 | — | 火力全開、全面破壞、命中率遞增 | [1](https://irowiki.org/wiki/Gunslinger) |
| 叛亂者 | 格林 | DEX 120、STR 120、AGI 110、VIT 100、LUK 70、INT 41 | — | 圓桌舞蹈、火焰暴雨、格林狂熱、無限連鎖 | [1](https://irowiki.org/wiki/Rebellion) [2](https://irowiki.org/wiki/Night_Watch) |
| 叛亂者 | 手槍（預設） | DEX 120、STR 120、AGI 110、VIT 100、LUK 70、INT 41 | — | 殺戮暗舞、亡命之徒、五連擊、無限連鎖 | [1](https://irowiki.org/wiki/Rebellion) [2](https://irowiki.org/wiki/Night_Watch) |
| 叛亂者 | 霰彈 | DEX 121、VIT 100、INT 100、AGI 100、STR 100、LUK 80 | — | 強制驅逐、根源破壞、粉碎風暴、火力全開 | [1](https://irowiki.org/wiki/Rebellion) |
| 夜行使 | 格林 | DEX 120、STR 120、AGI 110、VIT 100、LUK 70、INT 41 | CON 40 → POW 60 → CON 100 → POW 110 → STA 82 | 夜裡的警惕、梅格競直擊、午夜殞落 | [1](https://irowiki.org/wiki/Night_Watch) |
| 夜行使 | 手槍（預設） | DEX 122、AGI 110、LUK 110、VIT 100、STR 91、INT 40 | POW 50 → CRT 40 → POW 100 → CRT 100 → CON 35 → POW 110 → CRT 110 → CON 72 | 獨一槍彈、梅格競直擊、狂野射擊 | [1](https://irowiki.org/wiki/Night_Watch) [2](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436306) [3](https://forum.gamer.com.tw/C.php?bsn=4212&snA=430446) |
| 夜行使 | 霰彈 | DEX 121、VIT 100、INT 100、AGI 100、STR 100、LUK 80 | CON 40 → POW 60 → CON 100 → POW 110 → STA 82 | 曠野之火、夜裡的警惕、午夜殞落 | 推論 [1](https://irowiki.org/wiki/Night_Watch) |
| 召喚師 | 物理 | STR 130、DEX 100、VIT 100、LUK 100、INT 80、AGI 68 | — | 小雞啄擊、瘋兔胡蘿蔔重擊、白鼠創傷 | 推論 [1](https://irowiki.org/wiki/Summoner) [2](https://irowiki.org/wiki/Spirit_Handler) |
| 召喚師 | 魔法（預設） | INT 130、DEX 121、VIT 100、LUK 100、AGI 51、STR 31 | — | 貓薄荷隕石、小雞啄擊、獼猴桃梗槍 | 推論 [1](https://irowiki.org/wiki/Summoner) [2](https://irowiki.org/wiki/Spirit_Handler) [3](https://www.inven.co.kr/board/ro/4544/357) |
| 召喚師 | 輔助 | INT 120、DEX 120、VIT 120、LUK 80、AGI 70、STR 30 | — | 鮪魚派對、鮪魚肚肉、活蝦、蝦群 | [1](https://irowiki.org/wiki/Summoner) |
| 魂靈師 | 物理 | STR 130、DEX 100、VIT 100、LUK 100、INT 80、AGI 68 | POW 60 → CON 40 → POW 110 → CON 110 → CRT 72 | 鐵虎空心爪、鐵虎咆哮、虎高空亂打、小雞啄擊 | [1](https://irowiki.org/wiki/Spirit_Handler) [2](https://irowiki.org/wiki/Summoner) [3](https://forum.gamer.com.tw/C.php?bsn=4212&snA=436312) |
| 魂靈師 | 魔法（預設） | INT 130、DEX 121、VIT 100、LUK 100、AGI 51、STR 31 | SPL 60 → CON 40 → SPL 110 → CON 110 → WIS 72 | 玄鹿砲、玄鹿葉風、玄鹿五色角 | [1](https://irowiki.org/wiki/Summoner) [2](https://irowiki.org/wiki/Spirit_Handler) [3](https://www.inven.co.kr/board/ro/4544/357) |
| 魂靈師 | 輔助 | INT 120、DEX 120、VIT 120、LUK 80、AGI 70、STR 30 | SPL 40 → WIS 60 → STA 40 → SPL 110 → WIS 100 → STA 82 | 神龜海洋慶典、神龜沙雕節、靈物祝福、鮪魚派對 | 推論 [1](https://irowiki.org/wiki/Spirit_Handler) [2](https://irowiki.org/wiki/Summoner) |

<!-- 產生的部分到此為止 -->

## 6. 練等時放哪些技能

2026-12-26 補查，看韓國玩家練等時實際用哪幾招，再對照 ro-agent 內建方案。韓服（kRO）的技能倍率改版比 `ro_server` 用的 rAthena 資料新，所以這裡只參考「用哪幾招、先學哪一招」，倍率以本機資料為準。

| 職業 | 韓國玩家的打法 | 內建方案 | 來源 |
| --- | --- | --- | --- |
| 盧恩龍爵 | 200 到 210 用致命爆裂，210 以後改用橫揮斬 | 雙手劍相同；龍息和長矛是另外的流派 | [27343](https://www.inven.co.kr/board/ro/1939/27343)（2023-06-21） |
| 風鷹狩獵者 | 100 到 200 主打銳利射擊，200 起銳利射擊加漸進狙擊，毀滅風暴搭配憤怒暴風，不再用箭雨風暴 | 相同。箭雨風暴留給還沒學會毀滅風暴的人 | [18402](https://www.inven.co.kr/board/ro/1941/18402)（2026-12-23） |
| 天籟頌者、樂之舞靈，魔法 | 先用不必詠唱的金屬狂怒，公共延遲降到六成後換成節奏戰波 | 沒有魔法流派，不適用 | [2218](https://www.inven.co.kr/board/ro/1957/2218)（2026-04-24） |
| 禁咒魔導士 | 冰刃斬擊和神秘幻滅累積 AP，AP 滿了開魔力巔峰，再放萬紫千紅和焰火之徑；靈魂連擊補位 | 火系、冰雷系、念系各拿其中幾招 | [14194](https://www.inven.co.kr/board/ro/1943/14194)（2022-06-12）、[5410](https://www.inven.co.kr/board/ro/1951/5410)（2022-12-19） |
| 元素支配者 | 大地驅動和鑽石風暴每 0.5 秒交替；或灼熱岩漿、雷霆陣地配毒液沼澤 | 大地驅動、鑽石風暴、灼熱岩漿、雷霆陣地都用，沒有毒液沼澤 | [2211](https://www.inven.co.kr/board/ro/1957/2211)（2026-01-13）、[5410](https://www.inven.co.kr/board/ro/1951/5410) |
| 樞機主教 | 神聖花雨和制裁謳歌交替，改版前中間再插聖靈鎮魂 | 三招都用 | [2215](https://www.inven.co.kr/board/ro/1957/2215)（2026-02-19） |
| 聖裁者 | 1 到 99 用連技，100 到 200 用虎砲，200 以後用爆破衝擊 | 連技流三招都用，先試爆破衝擊，再接連技 | [1930](https://www.inven.co.kr/board/ro/1957/1930)（2022-06-29） |
| 機甲神匠 | 先放閃光衝擊波，接能量轟炸，200 到 250 都用這兩招；近戰是戰斧踏滅接強力粉碎，AP 滿了放衝擊撼動 | 機甲流和斧頭流分別相同 | [2228](https://www.inven.co.kr/board/ro/1957/2228)（2026-06-26）、[5410](https://www.inven.co.kr/board/ro/1951/5410) |
| 生命締造者 | 三轉用手推車加農砲，四轉主打混亂的荊棘，Job 33 學研究報告 | 相同 | [2234](https://www.inven.co.kr/board/ro/1957/2234)（2026-08-30） |
| 十字影武 | 200 級以前用迴旋刀刃；十字斬流要裝備好才划算 | 拳刃流兩招都用，看身邊有幾隻怪 | [1927](https://www.inven.co.kr/board/ro/1957/1927)（2022-06-27） |
| 深淵追跡者，匕首 | 三轉用致命威脅；四轉追擊突斷和靈巧刺擊交替，突擊滑行一直開著 | 相同 | [2192](https://www.inven.co.kr/board/ro/1957/2192)（2025-09-08）、[2207](https://www.inven.co.kr/board/ro/1957/2207)（2025-12-06） |
| 天帝 | 先放天地一陽進入「日出」，再放太陽線的範圍技；230 級左右加入月亮線，天氣地神開著時不必重放第一招 | 太陽、月亮各一套，照順序接 | [2223](https://www.inven.co.kr/board/ro/1957/2223)（2026-05-22） |
| 契靈士 | 青龍、白虎、朱雀、玄武四張符依序放，接四方五行陣。升等快的人只交替放朱雀和白虎 | 照四張符的順序接，再放四方神符 | [2232](https://www.inven.co.kr/board/ro/1957/2232)（2026-07-14）、[MuhRO](https://wiki.muhro.eu/Mango%27s_guide_to_leveling_and_farming_with_SA) |
| 流浪忍者、疾風忍者，投擲 | 先學飛刀–旋轉 5 級、飛刀–扭曲 10 級，海市蜃樓 1 級，風魔飛鏢最後 | 改成先學飛刀。風魔飛鏢沒有 NPC 賣，不排 | [5601](https://www.inven.co.kr/board/ro/1950/5601)（2026-11-06） |
| 夜行使 | 練等依序推薦格林機關槍、霰彈槍、榴彈，來福槍最差 | 手槍排第一，格林機關槍和霰彈槍可以自己選。兩種槍的實測見[戰鬥實測](../2-dev/28-agent-testing/results/fights.md) | [1896](https://www.inven.co.kr/board/ro/1957/1896)（2021-11-21） |
| 靈獸使，近戰 | 先點滿鐵虎亂舞；虎高空亂打只打得到中了鐵虎咆哮的怪 | 相同，咆哮接亂打 | [2236](https://www.inven.co.kr/board/ro/1957/2236)（2026-09-06） |

### 6.1 練得慢的角色

換哪張地圖都慢的有這幾種，2026-12-26 再查一次玩家怎麼單人練。

| 流派 | 玩家的打法 | 內建方案怎麼改 |
| --- | --- | --- |
| 皇家禁衛隊，聖十字 | iRO 的創世之光型要 INT 120–130、DEX 90 或 125，另帶聖十字攻擊（[iRO Wiki](https://irowiki.org/wiki/RG)，頁面 2026-01-15 更新）。沒有找到講它怎麼練等的文章 | 四轉以前拿雙手長矛，先學滿放逐攻擊打單隻；創世之光和聖十字審判留給兩隻以上。**推論**，依本機技能資料：放逐攻擊不用詠唱，38 SP；聖十字審判要 100 SP 又扣 HP |
| 悟靈士 | 2026 年的攻略到 99 級都用暖風加屬性，再普攻，開 1–2 級凱阿希。90 級起可以選艾斯麻，凱伊那讓它省一半 SP（[2229](https://www.inven.co.kr/board/ro/1957/2229)，2026-07-10） | 艾斯敦接艾斯麻。`ro_server` 以前漏了這個接法，已補上 |
| 獵靈士 | 先學滿艾斯帕，韓服不到 10 級要等 50 秒又吃靈魂；再學艾斯核打範圍；130–140 級學凱渥特補 SP。怪一多就用蒼蠅翅膀走，凱阿希費 SP（[2230](https://www.inven.co.kr/board/ro/1957/2230)，2026-07-11） | 魔法和輔助都先學滿艾斯帕。怪靠近時先用艾斯敦打昏 1.5 秒，這一步是**推論**，實測有效 |
| 妖術師 | 魔力拳型 AGI 100–120、VIT 90–100、INT 和 DEX 120–125，單體用（[iRO Wiki](https://irowiki.org/wiki/Sorcerer)，2026-12-26 讀）；韓國 2015 年的高 AGI 型靠迴避，不用魔力拳（[1347](https://www.inven.co.kr/board/ro/1957/1347)，2015-08-23）。沒有找到講 100 到 150 級怎麼練的文章 | 元素和魔拳都先學滿魔力拳，唱箭術時接上去再普攻。元素流派也這樣打是**推論**，實測有效 |
| 流浪忍者、疾風忍者，忍術 | 火焰砲和雷電砲輪流放最痛，暗戰砲不用詠唱；多帶火符（[5448](https://www.inven.co.kr/board/ro/1950/5448)，2023-10-26）。火炎陣鋪好後連放三種範圍砲（[5496](https://www.inven.co.kr/board/ro/1950/5496)，2024-09-13） | 會自動買五種符。火焰砲對水屬性的怪也用，火的符文球滿 10 個就不再放 |

改之前和改之後的實測見[戰鬥實測](../2-dev/28-agent-testing/results/fights.md)。

### 6.2 其他語言

- **葡萄牙文**：[bROWiki](https://browiki.org/wiki/Guias_de_Classe) 的職業頁只列技能，攻略都連到個人的 Google 文件，沒有逐份讀。拉丁美洲伺服器 2026 年才開四轉，網路上找到的都是新聞。
- **日文、泰文**：各搜尋一次，沒有找到講四轉練等打法的頁面。不能說沒有，只能說沒找到。
- 帝國聖衛軍只找到 2020 年的舊文，沒有拿來用。
- 上表的中文技能名是照技能代號對回來的，原文是韓文。

ro-agent 每個流派用了哪幾招、沒用的為什麼沒用，由 `ro_agent/tests/unit/config/test_fights.py` 檢查。

## 7. 相關文件

- 設定檔怎麼寫：[265 §5.11](../2-dev/26-agent/265-agent-control-files.md)
- 練功地點和打法：[12 用 ro-agent 練功](../1-guide/12-agent-leveling/README.md)
