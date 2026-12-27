# OpenKore 的設定、打怪循環與復原，和 ro-agent 的比較

2026-12-25 整理。起因是玩家回報 ro-agent 掛機會停住，設定也太分散，所以重新讀了一次 OpenKore 怎麼做。

- OpenKore 的路徑相對於 `upstream/openkore/`，版本是 `da7c87dfb`（[501](../../501-repos.md)）。OpenKore 是 GPL，這裡只記行為，沒有抄程式碼。
- ro-agent 與 client 的路徑相對於本 repo，行號是 commit `827672e7` 的。
- §4 是我們自己的錄製檔量出來的，錄製檔沒有放進 repo。
- 標「（推論）」的沒有直接證據。§5 的決定正在分支上實作，**還沒有實測**。

## 1. 設定

### 1.1 OpenKore 為什麼好上手

| 做法 | 位置 |
| --- | --- |
| 隨附的 `config.txt` 直接就會打怪、撿東西、隨機走路。存倉和賣東西預設關閉 | `control/config.txt:70`、`:205-212`、`:227`；`:765`、`:773` |
| 練功地圖只要填 `lockMap` 一個欄位，不寫座標就在整張地圖隨機走 | `src/Misc.pm:7265`、`src/AI/CoreLogic.pm:2513` |
| 執行中輸入 `conf 欄位 值` 就改一個設定並寫回檔案，註解保留；`reload` 重讀檔案 | `src/Commands.pm:2213`、`:5191`；`src/Misc.pm:509`；`src/FileParsers.pm:1849` |
| 物品表有 `all` 這一列當預設。查找順序是名稱、編號、`all` | `src/Misc.pm:3657-3660` |
| 缺帳號、密碼或角色時當場問，答案寫回設定檔 | `src/functions.pl:611-631`、`src/Misc.pm:1665` |
| 自己記住存檔點，也會依伺服器回報的射程把 `attackDistance` 調小 | `src/Network/Receive.pm:3679-3684`、`:10957-10959` |
| 技能、補品等區塊共用同一套條件，都能加 `_disabled` 暫時關掉 | `src/Misc.pm:5544-5547` |

### 1.2 不照做的部分

- 設定檔裡拼錯的欄位不會提醒（`src/FileParsers.pm:486-586`）。只有用 `conf` 指令改時才會說欄位不存在（`src/Commands.pm:2257`）。
- 物品表和怪物表是一排沒有名稱的數字，填錯一格就變成別的意思。
- 精煉過的裝備預設不會特別留下（`sellAuto_keepEnhanced 0`，`control/config.txt:766`）。
- 程式會自己改玩家的設定。例如找不到開倉庫的道具時，把 `storageAuto_useItem` 或 `storageAuto` 改成 0（`src/AI/CoreLogic.pm:1580-1583`）。
- 可以從遊戲聊天改設定（`src/ChatQueue.pm:134-151`），等於多一個外人碰得到的入口。

### 1.3 當時的 ro-agent

- 設定散在 `設定.yaml`、`方案/`、`帳號/` 三處，權限和花費上限則在遊戲的 `/plugin` 視窗。花錢的上限因此有兩個地方要填。
- 回城預設關閉。開啟時 NPC、路點和販賣清單都要自己寫。

第一點在 `827672e7` 已經改成一個 `設定.yaml`（[265 §2](../../../2-dev/26-agent/265-agent-control-files.md)）。

## 2. 打怪和撿東西

### 2.1 OpenKore 的流程

主迴圈每圈睡 10 ms（`src/Interface.pm:76`、`control/config.txt:416`），每圈跑一次 AI（`src/functions.pl:1061-1064`）。同一圈裡的順序在 `src/AI/CoreLogic.pm`：

1. 處理進行中的攻擊（107）、選目標（114）、走路線（117）、撿（127）、送出移動（128）。
2. 往 `lockMap` 走（`processLockMap`）、隨機走路（`processRandomWalk`）。
3. 再選一次目標（227），處理掉落物（230–232），最後才是瞬移（235）。

幾個讓它看起來連續的細節：

- 工作放在堆疊裡。路上遇到怪就把攻擊疊上去，打完接著走原本的路；離開路線超過 3 秒才重算（`src/Task/Route.pm:486`）。
- 每 0.5 秒選一次目標（`control/timeouts.txt:60`）。撿完後把這個計時歸零，下一圈就找新目標（`src/AI/CoreLogic.pm:3629`）。
- `itemsTakeAuto 2` 時，撿的期間不開新戰鬥（`src/AI/CoreLogic.pm:3414-3415`）。自己打過的怪一死，就排入撿東西的工作（`src/AI/Attack.pm:474-476`），只撿離屍體 4 格內的（`src/AI/CoreLogic.pm:3617`）。
- 移動 0.4 秒沒有回應就重送，1.2 秒放棄（`control/timeouts.txt:33-34`）。攻擊每 1 秒可以重送一次（`:44`、`src/AI/Attack.pm:1114`）。
- 開始靠近目標後，會等走到再攻擊（`attackWaitApproachFinish`，`src/AI/Attack.pm:902`）。

撿東西的計時：怪死後 0.3 秒開始，沒東西等到 0.6 秒，兩件之間隔 1 秒，撿不到重試 0.4 秒、3 秒放棄（`control/timeouts.txt:100-113`）。

### 2.2 ro-agent 的差別

| 項目 | ro-agent（`827672e7`） |
| --- | --- |
| 決策節奏 | 每 100 ms 一次，實測中位數 125 ms。接管、換圖、斷線這類事件會立刻喚醒；怪物死亡和操作有結果不會，要等下一次（`ro_agent/src/ro_agent/ipc/session.py:46`、`:502`） |
| 等掉落物 | 沒掉東西時約等 0.3 秒，比 OpenKore 短（`ro_agent/src/ro_agent/behavior/loot.py:44-50`） |
| 巡邏 | 每一步只走一小段直線（`STEP_SIZES`，`ro_agent/src/ro_agent/behavior/movement.py:68`） |
| 攻擊沒有回應 | 約 3 秒後才換做別的事，OpenKore 是 1 秒 |

## 3. 回城和復原

### 3.1 OpenKore 沒有「暫停」這個狀態

一件工作失敗時，印出錯誤、從佇列拿掉，下一圈重新判斷要做什麼（`src/AI/CoreLogic.pm:117-126`）。閒著就往練功地圖走（`:2399`）。所以大多數失敗不需要玩家處理。

| 情況 | 行為 | 位置 |
| --- | --- | --- |
| 什麼時候回城 | 負重到 48%、物品到 99 種，或領取、購買清單裡有東西不夠 | `src/AI.pm:659`、`:779`、`:811`；`control/config.txt:212-213` |
| 付不起倉庫手續費 | 不存倉（預設要有 50 Zeny） | `src/AI.pm:618`、`control/config.txt:790` |
| 回城的路 | 可以先傳回存檔點，超過 8 秒沒有換圖就改用走的 | `src/AI/CoreLogic.pm:1540-1562` |
| 倉庫 40 秒沒開 | 再和 NPC 說一次話，沒有次數上限 | `src/AI/CoreLogic.pm:1644-1652` |
| 有東西存不進去 | 跳過這一件，繼續下一件 | `src/AI/CoreLogic.pm:1692-1700` |
| 從倉庫領不到 | 最多試 3 次 | `src/AI/CoreLogic.pm:1813` |
| 商店 NPC 不回應 | 15 秒後放棄 | `control/timeouts.txt:210`、`:217` |
| 到練功地圖沒有路 | 隔 10 秒再算一次 | `src/AI/CoreLogic.pm:2414-2416` |
| 走不動 | 2 秒沒有移動就縮短每一步，最後回報卡住；可以設定瞬移脫困 | `src/Task/Route.pm:494-524`、`control/timeouts.txt:95` |
| 傳送 NPC 失敗 | 重試 5 次後略過它，重算路線 | `src/Task/MapRoute.pm:500-533` |
| 死亡 | 4 秒後回存檔點，沒有次數上限。`dcOnDeath` 可以改成斷線 | `src/AI/CoreLogic.pm:1264-1275`、`control/timeouts.txt:145` |
| 斷線 | 一直重連，等待時間從 30 秒加到 1800 秒 | `plugins/reconnect/`、`control/timeouts.txt:14-21` |
| 玩家在 XKore 模式自己攻擊或撿東西 | 暫停約 2 秒，再自己繼續 | `src/Network/ClientReceive.pm:81-119` |

它也有會停住的地方。倉庫滿了預設直接斷線並結束程式（`dcOnStorageFull 1`，`src/AI/CoreLogic.pm:1670-1677`）。NPC 對話的步驟用完，卻又出現一個選單時，會一直等人輸入（`src/Task/TalkNPC.pm:540-546`）。

### 3.2 ro-agent 停下來的原因

- 決策回傳 `Halt` 就進入暫停，並交回控制權（`ro_agent/src/ro_agent/engine/controller.py:451-455`）。會自己恢復的只有控制權逾時和隊長回來（`:717-720`）。
- 卡住、沒有路、NPC 不理人這類原因會重試，等 5、15、30、60、120 秒，之後每次 300 秒（`ro_agent/src/ro_agent/behavior/setbacks.py:13-30`）。隨附設定連續 20 次才暫停，加起來約 79 分鐘。
- 玩家接管、斷線、死亡（範本設定為暫停）、結果不明、不認得的對話、武器壞掉和任務類的原因，都要玩家按開始。
- 遊戲聊天框開著時，client 會一直當成玩家正在操作（`ro_client/src/app/client_hands.cpp:82`），沒有時間上限。

## 4. 量到的時間損失

測試角色是低等級弓箭手，在 `pay_fild08` 練功，附近沒有別的玩家。A 錄了 628 秒、打倒 168 隻，B 錄了 564 秒、打倒 128 隻。兩趟的設定和版本不同，不能拿來比快慢。

站著超過 1 秒、什麼都沒做的時間只有 4–5%。慢的部分分散在每一次擊殺裡。B 的時間分配：攻擊 28%、等掉落物 18%、巡邏 16%、載入地圖 6%。

| 原因 | 損失 | 位置 |
| --- | --- | --- |
| 剛出現的怪要等 1.5 秒，才能確定沒有別人在打。等待期間當成「無法確認是不是別人的怪」而不打，有時還直接瞬移離開 | A 12%、B 8%。76 次瞬移有 37 次是從這種怪旁邊飛走 | `ro_client/src/game_api/attack_evidence.hpp:34`、`ro_agent/src/ro_agent/behavior/monsters.py:122-124` |
| 瞬移後固定等約 1 秒才能動作，而且巡邏一律從同一個順序的路點走 | 和上一項重疊，用瞬移找怪的空檔合計 A 28%、B 17% | `ro_client/src/net/online_session.cpp:114`、`ro_agent/src/ro_agent/behavior/movement.py:292` |
| 怪的 HP 到 0 後，伺服器隔 250 ms 才送死亡，掉落物的歸屬要等那時才決定 | 每隻約 0.25 秒，A 6.3%、B 5.5% | `ro_server/src/RoServer.Core/Battle/Combat.cs:1138`、`ro_client/src/game_api/snapshot_reader.cpp:182-195` |
| 對已經打死的怪拉開距離，再走回來撿 | 97 次後退有 80 次發生在最後一擊之後。B 有 36 次又走回去，中位數 4 格 | `ro_agent/src/ro_agent/behavior/movement.py:196-259` |
| 沒有回應的攻擊擋住下一次攻擊 | 只發生一次，約 4 秒 | `ro_agent/src/ro_agent/engine/ticket_book.py:95-101` |

還沒撿完自己的掉落物就開新戰鬥，A 有 48 次（共 177 次），B 只有 1 次（共 140 次）。A 的 48 次裡有 45 次是負重超過 69%，那是測試時故意放的重物造成的。

回城一趟約 30 秒（用蝴蝶翅膀），其中走回獵場 18.5 秒。沒有翅膀時，光走出獵場就要 31–61 秒。

把等待新怪、等死亡通知和多餘的後退拿掉，遠程職業每隻怪大約可以省 0.5–0.7 秒（推論）。

## 5. 從這裡做的決定

以下正在分支上實作，還沒有實測。做完並合併後，以 [263](../../../2-dev/26-agent/263-client-agent.md) 和 [265](../../../2-dev/26-agent/265-agent-control-files.md) 為準。

| 部分 | 決定 |
| --- | --- |
| 打怪 | 視野裡沒有其他玩家時，新出現的怪馬上可以打；HP 到 0 就決定掉落物歸誰；怪物死亡和操作結果立刻喚醒決策；不對已經死的怪後退；攻擊沒有回應時早一點重送 |
| 找怪 | 從最近的路點開始走，每段走長一點；只寫地圖名稱時在整張地圖走動；旁邊有剛出現的怪時不瞬移 |
| 設定 | 存檔後自動重載；只寫城鎮名稱就能回城整補；物品設定合在一起；花錢的上限只留一處；可以暫時關掉一條規則；範本縮短 |
| 復原 | 參考 OpenKore「失敗就重新判斷」的做法，讓玩家接管、斷線、換圖和死亡之後能自己繼續；重試不設終點；買賣辦不成不影響打怪 |

沒有採用的：

- OpenKore 撿東西的計時。它比我們現在的慢。
- 欄位拼錯不提醒、預設賣掉精煉裝備、程式改寫玩家的設定。
- 付款結果不明時重送。ro-agent 仍然只送一次，看不出結果就不再買。

## 相關文件

- [ai-and-automation.md](ai-and-automation.md)：AI 佇列與 Task 框架
- [config-and-tables.md](config-and-tables.md)：設定檔與資料表的格式
- [284 實測結果](../../../2-dev/28-agent-testing/284-agent-live-results.md)：ro-agent 已經實測過的項目
