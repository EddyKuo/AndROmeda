# 281 RO Agent 踩雷與測試紀錄

給所有參與的人和 AI agent。改外掛宿主（`ro_client/src/plugins/`、`ro_client/src/game_api/`）、`ro_agent/`，或做實測之前先看 §2，找到自己要做的事，再讀指到的那幾節。最後整理：2026-12-29。

| 文件 | 內容 |
| --- | --- |
| 281（本文） | 怎麼查、怎麼加；測試環境、操作 client、佈置場景、建置與合併 |
| [282](282-agent-lessons-combat.md) | 走路、GPS、瞬移、攻擊、技能、狀態、坐騎與機甲、隊伍、王、方案 |
| [283](283-agent-lessons-town-and-host.md) | 權限、控制權、票據、回城與花錢、NPC、介面、封包、打包、設定 |
| [289](289-story-quest-lessons.md) | 劇情任務、每日任務、副本：檔案寫法、實測方法、多組同時做、一個人做不到的任務 |
| [284](284-agent-live-results.md) | 哪些功能實測過、結果怎樣、還有什麼沒測 |

指令怎麼下見 ro-agent skill（未公開）。功能上的已知限制見 [263 §16.3](../26-agent/263-client-agent.md#163-已知限制)。

文中的 `live/` 是 `<work>/live/`（`<work>` 是放測試輸出的資料夾），放測試腳本和紀錄，不在 Git 裡。2026-12-26 起的實測另外用 `<work>/bin/` 的 `live.py`（建角色、排隊開 client、下 GM 指令）和 `land.sh`（合進主幹），也不在 Git 裡。

## 1. 怎麼加一筆

- 先用關鍵字查三份文件。已經有的就補在那一節，不要另開一筆。
- 寫四項：現象、原因、正確做法、狀態。原因附檔案、commit 或 log。
- 只寫證實過的事，推測標「推論」。後來發現寫錯，直接改成正確的說法，不要兩種都留著。
- 狀態寫「已修（commit）」「已知限制」或「測試方法」。修好的也留著，後面的人才知道不能改回去。
- 「單元測試通過」和「實測通過」要分開寫。
- 更新 §2。不寫權杖、密碼、PIN、聊天內容和個人資料。

## 2. 速查：你正要做什麼

| 正要做的事 | 先看 |
| --- | --- |
| **任何實測：等級和 Zeny 用 GM 給，不靠打怪練等，每項約 5 分鐘** | §5.6 |
| 開 client 或 agent 做實測 | §3.1～§3.4、§3.9、§3.10、§4.1 |
| 直接寫資料庫做測試角色 | §5.7 |
| 測轉職任務、試煉 | §5.8、[282 §10](282-agent-lessons-combat.md#10-寫和測轉職任務) |
| 寫或改 `job_quests/` 的任務檔 | [282 §10](282-agent-lessons-combat.md#10-寫和測轉職任務)、[格式說明](../../../ro_agent/job_quests/README.md) |
| 寫或測 `story_quests/`、`exp_quests/` 的任務（劇情、每日、副本） | [289](289-story-quest-lessons.md) |
| 在新的 worktree 跑測試 | §3.5、§6.1、§6.11 |
| 重新啟動測試 server，或改倍率、怪物數量 | §3.8（倍率會回到 1，§5.6） |
| 比較兩個版本的打怪速度，或抽測方案、地圖 | §5.3、§5.9 |
| 量影格時間和效能 | §6.6 |
| 從錄影統計死亡、收入、傷害，或拿帳本和實測比 | §4.8 |
| 看 ctest 或 pytest 的結果 | §6.9、§6.10 |
| 跑整套測試，或覺得測試停住了 | §6.18 |
| 檢查有沒有把 PIN、密碼寫出去 | §6.7 |
| 測試偶爾失敗一次 | §6.8 |
| 替修好的錯誤寫測試 | §6.13 |
| 整理程式，不改行為；搬函式、拆檔案 | §7 |
| 改 `tools/datagen/`、任務 yaml、路線、配點、裝備清單或傳送師的表 | §6.12 |
| 加一句玩家看得到的文字，或改翻譯 | §6.15、§6.16、[283 §6.13](283-agent-lessons-town-and-host.md) |
| 測試完還有 `conhost.exe` | §6.5、§6.17 |
| 用腳本點畫面、按「允許」 | §4.1～§4.3 |
| 看 log，找 agent 為什麼不動、不買、死掉 | §4.4～§4.7 |
| 用 GM 指令佈置場景 | §5 |
| 合併分支，或和別的 agent 同時工作 | §6.3～§6.5、§6.11、§6.12、§6.14 |
| 改走路、巡邏、GPS、導航 | [282 §1](282-agent-lessons-combat.md) |
| 改瞬移，或長路改用蒼蠅翅膀 | [282 §2](282-agent-lessons-combat.md) |
| 改逃跑、喝水、補血的先後，或加一個會等待的步驟 | [282 §2.4、§3.11、§3.17、§4.3、§8.5](282-agent-lessons-combat.md) |
| 改掛機循環、換地圖、停止條件、重試 | [283 §4.12、§4.24、§4.34～§4.36](283-agent-lessons-town-and-host.md)、[連續掛機](results/stay.md)、[263 §16.1](../26-agent/263-client-agent.md) |
| 角色座標和伺服器不同 | [282 §1.10](282-agent-lessons-combat.md) |
| 改攻擊、選怪，或角色站在怪旁邊不動 | [282 §3](282-agent-lessons-combat.md) |
| 改採藥草，或加一個「待在一張圖收集東西」的方案 | [282 §1.18～§1.19、§3.16、§9.19](282-agent-lessons-combat.md)、[採藥草實測](results/herbs.md) |
| 在記憶裡寫下「做過什麼」 | [282 §3.21、§3.22](282-agent-lessons-combat.md) |
| 改範圍技、放棄打不到的怪，或「學到的事」要記多久 | [282 §3.18～§3.23](282-agent-lessons-combat.md) |
| 還有翅膀和藥水卻死了，或加一個新的拒絕代碼 | [282 §2.6](282-agent-lessons-combat.md)、[283 §3.6](283-agent-lessons-town-and-host.md) |
| 改路線、太難的地圖、死亡怎麼算 | [282 §9.16、§9.17](282-agent-lessons-combat.md) |
| 排攻擊技能的順序 | [282 §4.8](282-agent-lessons-combat.md) |
| 替職業選練功地圖 | [282 §9.2、§9.12](282-agent-lessons-combat.md) |
| 改經驗任務的挑選 | [282 §9.14](282-agent-lessons-combat.md) |
| 技能放不出來、逾時、被打斷、一直重放 | [282 §4](282-agent-lessons-combat.md)；完全沒有回答看 §4.17 |
| 狀態判斷不對，或查不到技能範圍 | [282 §5](282-agent-lessons-combat.md) |
| 改坐騎、機甲、手推車 | [282 §6](282-agent-lessons-combat.md) |
| 改隊伍、生命體、傭兵 | [282 §7](282-agent-lessons-combat.md) |
| 改自動轉職，或用 GM 指令測轉職、轉生 | §5.2、[282 §9.8～§9.11](282-agent-lessons-combat.md)、[283 §4.27～§4.29、§6.8](283-agent-lessons-town-and-host.md)、[265 §5.8](../26-agent/265-agent-control-files.md) |
| 測第一次使用的流程 | §5.2（要用全新的角色） |
| 改打王 | [282 §8](282-agent-lessons-combat.md) |
| 寫或改方案、職業打法 | [282 §9](282-agent-lessons-combat.md) |
| 改權限、同意框、緊急停止、花費上限 | [283 §1、§2.16](283-agent-lessons-town-and-host.md) |
| 改死亡、復活 | [283 §2.6](283-agent-lessons-town-and-host.md) |
| 改控制權、自動恢復，或 agent 自己停下來 | [283 §2](283-agent-lessons-town-and-host.md) |
| 改回城理由、被拒絕的紀錄、手推車 | [283 §4.5、§4.84～§4.89、§4.94、§4.95](283-agent-lessons-town-and-host.md) |
| 改配點，或遊戲重開後的操作 | [283 §4.90](283-agent-lessons-town-and-host.md) |
| 改操作票據、等待、鎖，或處理一種新的「沒成功」 | [283 §3](283-agent-lessons-town-and-host.md)，先看 §3.6；交易等不到回覆看 §7.6 |
| 改存轉生費、轉職學費，或去哪張圖賺錢 | [283 §4.45、§4.63](283-agent-lessons-town-and-host.md) |
| 改銀行、會搬錢的步驟，或寫在磁碟上的角色資料 | [283 §4.77～§4.83](283-agent-lessons-town-and-host.md)，改完重跑 §4.81 後面那張表 |
| 改武器防具的挑選和購買 | [283 §4.43、§4.47、§4.74、§4.76](283-agent-lessons-town-and-host.md) |
| 改一趟補給先買什麼 | [283 §4.18、§4.102](283-agent-lessons-town-and-host.md) |
| 加一種「先拿材料再去找人」的差事 | [283 §4.97、§4.103、§4.104](283-agent-lessons-town-and-host.md) |
| 商店或倉庫沒有回應、整家跳過 | [283 §4.100、§4.101](283-agent-lessons-town-and-host.md) |
| 改要帶多少藥水、什麼時候回城 | [283 §4.48、§4.49、§4.61 到 §4.66](283-agent-lessons-town-and-host.md) |
| 改撿到的東西吃、賣還是存，或加一個會用掉東西的步驟 | [283 §4.52、§4.58～§4.60、§4.73、§4.75、§4.108](283-agent-lessons-town-and-host.md) |
| 改做箭，或接其他的製作清單 | [283 §4.53～§4.56](283-agent-lessons-town-and-host.md)、[做箭實測](results/arrows.md) |
| 改做藥水，或加新的進城差事 | [283 §4.97～§4.99、§4.111～§4.112](283-agent-lessons-town-and-host.md)、[做藥水實測](results/brewing.md) |
| 改 `@分類` 的預設值 | [283 §4.57](283-agent-lessons-town-and-host.md) |
| 改買賣、修理、存倉、整補 | [283 §4](283-agent-lessons-town-and-host.md)，改完重跑三種斷線 |
| 開了商店卻沒買，或看不出決策的原因 | [283 §4.18](283-agent-lessons-town-and-host.md)、[283 §4.20](283-agent-lessons-town-and-host.md) |
| 改精煉、插卡，或加一個會把裝備脫下來的步驟 | [283 §4.104、§4.109、§4.110](283-agent-lessons-town-and-host.md)、[265 §5.28、§5.29](../26-agent/265-agent-control-files.md) |
| 加任務資料，或改伊甸園任務 | [283 §4.67～§4.72](283-agent-lessons-town-and-host.md)、[282 §9.14、§9.15](282-agent-lessons-combat.md)、[伊甸園實測](results/eden.md) |
| 遇到 NPC 對話 | [283 §5](283-agent-lessons-town-and-host.md) |
| 改外掛視窗、面板或 Console | [283 §6、§4.93、§4.96](283-agent-lessons-town-and-host.md) |
| 加封包、IPC 欄位或拒絕代碼 | [283 §7](283-agent-lessons-town-and-host.md) |
| 打包、安裝、改啟動腳本 | [283 §8](283-agent-lessons-town-and-host.md) |
| 改喝水、補狀態、坐下的規則，或 `auto_use` | [265 §5.26](../26-agent/265-agent-control-files.md)、[自動使用](results/auto-use.md)、§5.10 |
| 改設定欄位、合併規則、範本 | [283 §9](283-agent-lessons-town-and-host.md)，改載入時看 §9.14 |
| 改 `deny`、`spending`，或加只屬於方案的設定 | [283 §9.10、§9.11](283-agent-lessons-town-and-host.md) |
| 改轉職等級的檢查，或重載設定 | [283 §9.12、§9.13](283-agent-lessons-town-and-host.md) |
| 決定玩家的檔案放哪裡、分成幾個檔案 | [283 §9.7](283-agent-lessons-town-and-host.md) |
| 角色站在城裡不動、設定換來換去，或改「挑哪一件任務」 | [283 §9.19](283-agent-lessons-town-and-host.md)，改完跑 `tools/testing/agent_errands.py` |
| 加一個會重試的步驟 | [282 §10.7](282-agent-lessons-combat.md)、[283 §4.113、§4.114、§9.20](283-agent-lessons-town-and-host.md) |

## 3. 開測試環境

### 3.1 改 `APPDATA` 移不走 client 的設定，會寫進使用者真正的設定

- 現象：用 `APPDATA=…` 開 `ro_client.exe`，使用者的 `preferences.ini` 被覆寫，記住的帳號也改掉了；`--attach` 還說找不到遊戲。
- 原因：SDL 的 `SDL_GetPrefPath` 直接問 Windows，不看環境變數；agent 端卻看 `APPDATA`，兩邊指到不同的地方。
- 正確做法：一律設 `RO_CLIENT_DATA_DIR`，client 和 agent 都認。測完確認 `%APPDATA%/ro-research/ro_client` 沒有變動。
- 從安裝好的 `ro-agent/開始.cmd` 開時，這個變數沒設就會自動指到 `ro-agent/紀錄`；已經設了就照設的。從原始碼執行時不會，要自己設。
- 新開的 shell 不會記得這個變數。讓開程式的那支腳本自己設，並檢查路徑在測試資料夾裡，不在就拒絕啟動（`live/script/con.py`）。明明建過方案，卻看到「第一次用這個方案」，就是用錯資料夾了，先關掉。
- 狀態：已修（`49630c06`）

### 3.2 用原始碼直接 `--launch`，交付前才打包

- 現象：很多 agent 同時跑的時候，打包一次要 4 分鐘以上。
- 正確做法：用 `ro_agent/.venv/Scripts/python.exe -m ro_agent --launch --headless --client <dist>/ro_client.exe --plugin-dir <dist>/ro-agent/program --config-dir <測試資料夾>/config …`，行為和 exe 相同。
- 改 YAML 也不必重開。存檔後在遊戲裡輸入 `/agent reload`、`/agent profile 方案`、`/agent pause` 或 `/agent start`。
- 狀態：測試方法

### 3.3 重開前先確定上一個 client 真的關了

- 現象：兩個 client 搶同一個帳號；`cp: … Device or resource busy`，新版其實沒有換上去；GM 指令全部回 NotFound，角色用舊職業測下去。
- 原因：啟動腳本只記得控制檔裡的 PID，上一個 client 還沒寫出控制檔就重開，之後就找不到它。剛關掉的 client 在 `list_sessions` 還會列一陣子。
- 正確做法：
  - 用命令列裡自己的控制檔路徑找出自己的 client 再關，不要動別人的。範例 `live/jobs/stop.ps1`。
  - 換版後核對 `dist/ro_client.exe` 的時間。打包、複製、啟動寫在同一支腳本，複製失敗就停；不要用舊的 `pack.log` 判斷打包好了沒。
  - 換掉 `dist/ro-agent/program/ro-agent` 之前，先關自己的 client。開著就刪會只刪到一半，後面測的是殘缺的檔案。複製後用 `diff -rq` 比對。
  - 連續三次 `get_player` 都有資料才算上線。換職業後比對 `class`，不對就重下指令，還是不對就停。任何一個 GM 指令回 NotFound，那一輪就不算數。
  - 一個帳號一次只跑一支腳本。後一支開頭會先關掉那個帳號的 client，前一支就顯示「連線中斷」，看起來像 server 斷線。`live/jobs/busy.py` 會替帳號上鎖，可以直接複製去用。
  - Git Bash 沒有 `pkill`，以為停掉的背景腳本可能還在跑。用 PowerShell 的 `Get-CimInstance Win32_Process` 查自己腳本的 PID 和啟動時間，只停自己開的。腳本用 `timeout` 包起來。用 Claude Code 的 `TaskStop` 停掉的迴圈也可能留著：有一支 `go.sh` 半小時後又用舊程式開了一隻角色。
  - 收工時除了 `live.py who`，也要看 `Get-Process ro_client,ro_agent`，因為 `live.py` 只認得自己開的。有一個測試 client 測完沒關，又跑了十二個小時。
  - `out.log` 每次啟動都重寫，要留的先複製出來。行首的時間是啟動後過了多久，不是幾點幾分；當成時鐘看，會以為紀錄慢了半小時。
- 狀態：測試方法

### 3.4 測試期間不要同時編譯

- 現象：agent 因「控制權逾時」暫停，票據變成結果不明，GM 指令找不到角色。
- 原因：控制權 1 秒要續一次，CPU 滿載時 agent 搶不到時間就過期（[283 §2.1](283-agent-lessons-town-and-host.md)）。
- 正確做法：編譯和實測錯開。看到這類停止，先看電腦是不是太忙，再懷疑程式。
- 狀態：已知限制

### 3.5 新 worktree 的測試會「通過」，其實是略過

- 現象：`ro_packet_lengths_vs_robrowser`、`ro_gr2` 的實檔檢查、`ro_game_api_query_test` 的真表檢查都沒跑到；Python 端有 14 個測試略過。
- 原因：新 worktree 的 `upstream/`、`assets/` 和 `build/*.tsv` 是空的，找不到資料的測試只印 skipped。
- 正確做法：
  - 設 `RO_UPSTREAM` 和 `RO_TWRO_ASSETS`，指到有資料的 checkout 的 `upstream` 和 `assets/twro`。
  - 把 `dist/data/tables/` 的 TSV 複製到自己的 `build/`。`ro_build_hd_pack_selftest` 要用裝了 numpy、scipy 的 Python。
  - Python 端設 `RO_PLUGIN_TEST_HOST=<build>/ro_client/Release/ro_plugin_test_host.exe` 和 `RO_AGENT_RELEASE=<dist>/ro-agent/program/ro-agent`。
- 狀態：測試方法

### 3.6 `agent_catalog.tsv` 不在 Git 裡，要自己產生

- 現象：client 回 `Unsupported: agent_catalog.tsv is not installed`；或合併後 `ro_game_api_query_test` 失敗「Storm Gust reaches as far as its ground unit」，單獨執行卻通過。
- 原因：這張表由 `tools/datagen/build_agent_catalog.py` 產生，merge 不會更新 `build/` 裡的舊檔，ctest 讀的就是那一份。
- 正確做法：產生腳本有改動就重做一次，輸出到 `build/agent_catalog.tsv`，再 `cmake --install`（`6e0a317d` 起會一起安裝，改過 CMakeLists 要先重新 configure）。指令見 [257 §2.3](../25-programs/257-data-generators-design.md)。
- `dist/data/tables/twro_text.tsv` 也不在 Git 裡。`tools/twro_text/tables/` 有改動時，合併後要重新產生（[341 §5](../../3-features/34-text/341-twro-text.md)），不然畫面還是舊名稱。
- 沒有這張表時，agent 查不到任何名稱，所有規則都會略過：面板寫「進行中」，角色卻站著挨打。`5bc0bde1` 起會在開始前說明原因並結束，只有 `--observe` 能繼續。
- 遊戲只在 `appearance_db.json` 旁邊找這張表，不看 `ro_client.exe` 旁邊。只把 exe 和 `agent_catalog.tsv` 複製到新資料夾時，遊戲會讀到別處的 `appearance_db.json`，一樣找不到表。實測要用完整的 `dist` 資料夾。
- 新的安裝資料夾要的產生表不只這一張。2026-12-25 用 `cmake --install --prefix` 裝到新資料夾，少了 12 張，agent 連登入都沒有開始。從現成的 `dist/data/tables` 把沒有的複製過去就好。
- 狀態：安裝規則已修，產生仍是手動

### 3.7 Windows 上的小陷阱

| 現象 | 正確做法 |
| --- | --- |
| Python 用 `subprocess` 叫 `bash`，叫到 WSL，路徑全部找不到 | 寫完整路徑 `C:/Program Files/Git/usr/bin/bash.exe` |
| 測試用的 proxy 綁不到 port，遊戲端只看到「連不上」 | 先 `netstat -ano \| grep LISTENING`。被占用就換一個 port，不要關掉別人的程式 |
| 同一個 build 資料夾出現 `RC1109: error creating ro_client_icon.res` | 兩個編譯同時在跑。背景指令直接寫 `cmake --build …`，不要再包 `( … ) &` |
| 空的 `python - <<'E'` 進了互動模式，卡滿 120 秒；另一次一直印錯誤，兩分鐘寫了 110 MB | heredoc 不要留空 |
| 用 `grep pytest` 之類的關鍵字找自己卡住的測試來停，停到別人的（2026-12-26 發生過） | 開的時候記下 PID（`$!`、`/proc/$!/winpid`），只停那一個 |
| `… \| xargs python x.py < /dev/null` 什麼都沒做，卻回報成功 | `< /dev/null` 會蓋掉管線的輸入，兩個不要一起用 |
| 使用者的畫面跳出「B:/ 系統找不到指定的磁碟機」或「Windows 找不到檔案或項目 `\\`」，指令也停住不動 | 在 Git Bash 裡寫了 `cmd /c start /belownormal /b /wait …`，`/b` 被換成 `B:/`。改在 PowerShell 先寫 `(Get-Process -Id $PID).PriorityClass='BelowNormal'`，之後開的程式都會跟著降低優先權 |
| 系統 Temp 裡幾百個 `ro-agent-*` 資料夾 | 舊版 `--launch` 留下的，已修（`aadeb977`、`60f09f76`）。用到 `LaunchedClient` 的測試要把 `tempfile.tempdir` 換成 `tmp_path` |

### 3.8 測試 server

| 現象 | 正確做法 |
| --- | --- |
| `dotnet publish -o` 到別的資料夾，啟動時找不到 `protocol\packet_lengths_20260219.txt` | server 從執行檔位置往上找 `../protocol/`。測試時用 `dotnet build ro_server/src/RoServer.Host -c Release`，從 `build/ro_server/bin/RoServer.Host/Release/net10.0/ro_server.exe` 執行。要發佈就照 [102 §11.2](../../1-guide/102-ro-server-quickstart.md) 把檔案帶齊 |
| 換了新版 server，修正卻沒有效果 | 停舊 server 之前，先用 `grep -a` 查新 DLL 裡有沒有這次修正的方法名稱，確定合併真的有進去 |
| 測試 server 是自己開的，數字卻和之前對不起來；開了 `@mapflag noexp`，角色還是一直升級 | 開之前先比兩個時間：`git log -1 --format=%cd -- ro_server/src` 和 `RoServer.Core.dll` 的日期。DLL 比較舊就先重編。2026-12-29 用了前一天的 DLL，一輪 14 隻的結果全部作廢 |
| server 重開後，GM 腳本全部失敗，或一直等不到玩家 | MCP 的位址變了。把 `<work>/agent-live/mcp.json` 重新複製到自己的資料夾，不要印出內容 |
| 想看 `ro_server.exe` 有哪些參數，打了 `--help`，結果直接用預設設定開服（7900，正式資料庫） | 2026-12-30 修好了：`--help` 只印說明，打錯的參數會報錯、不開服。更舊的執行檔（包括還沒更新的 `dist`）仍然會開，所以參數先查 [109](../../1-guide/109-server-command-line-reference.md)，執行時一定帶 `--config <測試設定>`。2026-12-25 和 2026-12-30 各發生過一次，開了一兩分鐘，沒有人連線，只有 `market`、`server_var` 這種每次開機都會重寫的列動過 |
| 測試資料庫是空的，沒有帳號可以登入 | `ro_server.exe --config <測試設定> --add-account 帳號 密碼 M`，加完就結束，不會開服 |
| 好幾個 client 同時跳 `map: receive failed` | 先對時間。51 份紀錄全部落在四個 server 重開的時刻，不是 client 或 server 的錯。agent 會自己連回去（88 秒後接著跑過一次） |
| 用 MCP 的 `quest_progress` 改任務進度，回 NotPermitted | control 身分沒有這個權限。任務進度存在 server，分幾段接著打就好 |
| `@exprate 5000` 被拒絕 | 上限是 1,000。測試 server 的 `ro_server.json` 加 `MaxRateCommand`，最高 100,000（[109 §3.5](../../1-guide/109-server-command-line-reference.md#35-新角色與上限)） |
| 用 `@setbattleflag` 改怪物數量沒有用 | 怪物在啟動時就排好了。寫在測試 server 自己的 `ro_server.json`：`"BattleConf": {"mob_count_rate": 300}`，再重開。不要寫進 `data/import/conf/battle_conf.txt`，正式的 server 也讀那一份 |

### 3.9 `ro_client.exe` 和資料表要一起換

- 現象：角色在普隆德拉的階梯、雕像旁和每個門口都停一秒；任務怪找不到；新的動作被拒絕。
- 原因：`ro_client.exe`、`data/tables/server_cells.tsv` 和 `world_info.tsv` 是同一組，`twro_text.tsv` 也跟著程式改。只換其中一個，畫面和伺服器就對不起來。
- 正確做法：
  - 自己建 client 之前先合併主幹，舊的建置不要蓋掉共用的那份。
  - 改了 `tools/twro_text/tables/`，要重新產生 `twro_text.tsv` 放進測試用的 `data/tables`（§3.6）。
  - 要新 client 的功能先看欄位有沒有值：舊 client 的 `self.falcon`、`self.warg`、`party_info.items` 是 null。
- 很多 client 同時在跑時，新開一個 CMake 建置目錄 45 分鐘還沒做完。大家共用一份建置，C++ 改完連同 ctest 交出去，由一個人增量編譯。
- 只從建置資料夾複製 `ro_client.exe` 開不了遊戲，旁邊還要有 `ro_client.ini` 和 `data`。
- 已經建好的測試角色，`設定.yaml` 裡寫著遊戲的路徑。後來才用環境變數指定新的 client，它還是開舊的那一份。
- 編譯的時候不要存 C++ 檔。編譯器讀到一半被改，`.obj` 的時間會比原始碼新，內容卻是舊的，下一次建置就跳過它。登入後馬上 0xC0000005，或畫面上的字和原始碼不同，先 `touch` 那幾個檔再建一次。
- 狀態：測試方法

### 3.10 實測跑程式的快照，不要直接跑工作樹

- 現象：跑到一半 client 重連失敗，或讀到新舊混雜的模組；啟動時出現 `JSONDecodeError line 2` 或 SyntaxError，client 停在選角色畫面，下一次啟動又接管到這個停住的 client。
- 原因：合併的那幾分鐘，檔案裡有 `<<<<<<<`。
- 正確做法：先把 `ro_agent/` 複製到別的資料夾，用 `live.py start --src 那個資料夾` 跑。啟動後先看 `live/角色/out.log`。
- 從 Git 取快照時，`git archive 版本 ro_agent` 會得到空的 tar，也不報錯，因為 `ro_agent/` 在 `.gitattributes` 設了 `export-ignore`。改用 `git archive --prefix=ro_agent/ 版本:ro_agent | tar -x -C 資料夾`。
- 狀態：測試方法

## 4. 操作 client 與看結果

### 4.1 `--control` 不能替玩家按「允許」

- 現象：腳本在 `/plugin` 視窗點「允許」、開權限或改花費上限都沒反應，視窗顯示「這一步要玩家自己按」。
- 原因：以前 `--control` 的點擊和玩家的一樣，任何能操作 client 的程式都能替外掛拿到權限和花錢額度（`ro_client/src/windows/plugin_ui_window.cpp` 的 `may_grant()`）。
- 正確做法：
  - 測試開 client 時加 `--control-may-grant`。拒絕、收回權限、停止和緊急停止不加也能點。
  - 詢問出現或內容改變後 0.5 秒內的「允許」不算，腳本要等一下再點。約 2 分鐘沒回答就作廢，要按 F1 再問一次。
  - 按鈕位置會變，先截圖再點。1280x800 目前在 (521,256)。
  - 登入畫面的同意框只收真正的滑鼠和鍵盤，加了這個參數也點不到，`input` 會回 `bad_request: no actions`。沿用以前允許過的測試資料夾，缺的權限等進遊戲後再到 `/plugin` 補。不要用假的滑鼠訊息繞過。
- 狀態：設計如此（`6bd8bfb5`）

### 4.2 模擬玩家自己按滑鼠

- 現象：用 PostMessage 送 `WM_MOUSEMOVE`、`WM_LBUTTONDOWN`、`WM_LBUTTONUP`，中間隔了 sleep 時遊戲沒反應。
- 原因：沒有查到底。推論是 SDL 每一輪用實體滑鼠的狀態校正，隔幾格按鈕就被放開。
- 正確做法：三個訊息連續送，中間不要停。範例 `live/attach/key2.py`，鍵盤用 `key.py`。這種點擊算玩家自己按的，不會移動真正的滑鼠游標。
- 「按住不放」不能這樣測，SDL 會馬上當成放開。改用 `--control` 的 `input`，`kind` 填 `down`、`move`、`up`。看走路順不順，每 20 ms 讀一次 `state` 的 `hero.world`；截圖一張約 0.4 秒，不能當錄影用（`live/script/feel.py`）。
- 狀態：測試方法

### 4.3 控制介面的輸入格式，以及 `/plugin` 是開關

- 現象：只送 `{"kind":"click",…}` 會回 `bad_request: no actions`；在登入或選角畫面用 click，會回 `the login screens take {"kind":"login",...}`。
- 正確做法：
  - 遊戲中用 `{"actions":[{"kind":"click","x":..,"y":..,"clicks":1}]}`。
  - 登入畫面用 `{"actions":[{"kind":"login","step":"click:create"}]}`，步驟還有 `type:名稱`、`click:make`；控制項編號看 `state` 的 `controls`。
  - `/plugin` 會切換視窗，視窗開著的狀態也會存起來。重開遊戲後再送一次，反而把它關掉，後面的點擊就變成點地板走路。點之前先截圖確認。
  - 剛開 client、角色還沒進地圖時，送什麼都回 `bad_request: no actions`，接著下的 GM 指令和「開始」也會跑在錯的時間。重試到回 `"accepted": true` 再往下做（`live/town/ready.sh`）。
  - 走完一段 NPC 對話用 `live/town/talk.py TAG "NPC 英文名" 答案…`，它會點 NPC、照順序選選單，再按到對話關閉。選單的 `selected` 從 1 算起，確認鍵叫 `return`，不是 `enter`。
  - `--control` 一次只服務一個連線。量測程式連著時，另一個 `ctl.py` 會一直等，看起來像當掉。
- 狀態：測試方法

### 4.4 打包後的 exe 輸出是 cp950

- 現象：log 裡明明有那一行，搜尋中文卻沒有結果。
- 原因：打包後的 `ro_agent.exe` 把輸出導到檔案時用 cp950，設 `PYTHONUTF8` 也沒用。
- 正確做法：`iconv -c -f cp950 -t utf-8 LOG | grep 關鍵字`，或 Python 用 `encoding="cp950", errors="replace"`。`logs/plugins/ro-agent.log` 和從原始碼執行（`PYTHONUTF8=1`）的輸出是 UTF-8。
- 狀態：測試方法

### 4.5 找原因時看哪裡

| 想知道 | 看哪裡 |
| --- | --- |
| agent 每一格的狀態、決策和略過的原因 | 啟動時加 `--record-live`，讀設定根目錄（`RO_CLIENT_DATA_DIR`，安裝好的是 `ro-agent/紀錄`）底下的 `plugins/ro-agent/state/replays/*.jsonl`。`units`、`bag` 這類清單只記差異 |
| 技能送出去沒有回答 | `live/jobs2/silent2.py 角色 AID`，從 server 的封包紀錄列出來，分成 dead already、cloaked 和「?」。「?」再看角色當時的狀態，常見是冰凍 |
| 票據「結果不明」是不是伺服器沒實作 | 用 `packet_stream` 看 c2s 有沒有 `name` 是 null 的封包。它會打開整台伺服器的封包紀錄，看完送 `{"stop":true}` 關掉 |
| 為什麼死掉 | 先看死前幾秒身上的狀態和決策的 `skipped`。有一隻大主教死前 4.7 秒什麼都沒做，看起來像瞬移卡住，其實是昏迷 |
| 哪些技能老是被打斷 | `cab/broken.py 角色`，列出每招放幾次、成功幾次、斷幾次（本機工具，在 `<work>/`） |
| 角色在哪裡站著不動 | [`agent_stalls.py`](../../../tools/testing/README.md) 讀錄影，照原因加總 |
| 方案的條件和伺服器的條件差在哪 | `python live/jobs/tools/cond.py 方案名`，列出 rathena 的條件 |
| 已經花了多少 | `/plugin` 的「花費上限」頁，有「已花費／還能花」 |
| 是不是真的開始了 | 要看到「進行中」，而且真的打到普通怪。只看到「進行中：開始」或面板的「進行中」還不算 |

### 4.6 看起來像缺陷，其實是電腦忙

- 現象：log 出現「資料不完整」「資料是 N 秒前的」「等不到回覆」、斷線，或控制權過期後 30 秒才接回來。
- 原因：好幾個 client 同時跑，CPU 滿載。二轉實測的兩次死亡（刺客、騎士）都發生在這種時候。
- 整台電腦也會一起停住。2026-12-26 的 08:18、08:32、09:12，十幾個 client 同時有 10～40 秒沒有新資料。看到「資料是 N 秒前的」，先比對其他角色在同一時間有沒有停（`<work>/ear/stall.py`）。
- 正確做法：先看電腦忙不忙，再決定要不要改程式。剛啟動 10 秒內讀錄影，讀到的可能是上一次的檔。
- 想知道某個技能為什麼沒放，用本機的 `<work>/research/why.py 角色 技能`；`tally.py 角色` 列出每張票據的結果。
- 狀態：測試方法

### 4.7 查「為什麼不買裝備」

- 正確做法：把那次的錄影拿來重播，外面包一層，印出 `to_spend`、`_next_round`、`_offers`。一分鐘左右就看得出錢是扣在補給、任務還是保留的底線。
- 狀態：測試方法

### 4.8 讀錄影做統計時，容易算錯的事

| 想算什麼 | 哪裡會錯 | 正確做法 |
| --- | --- | --- |
| 倒下幾次 | 倒下的角色 HP 是 1，或根本沒有值。數「HP 是 0 的影格」會算成沒死過，2026-12-29 有兩隻角色的「零死亡」就是這樣來的 | 數送出幾次復活 |
| 被誰打死 | `Death` 的 `by` 是 client 記得的最後一個打過他的（`snapshot_reader.cpp` 的 `last_hit_`），可能是很久以前的怪 | 看倒下前 5 秒的傷害事件 |
| 為什麼身上還有翅膀卻死了 | 決策的理由只寫「剛被拒絕」 | 在死前 30 秒找 601 的 `StaleRevision`（[282 §2.6](282-agent-lessons-combat.md)） |
| 一個階段賺了多少 | 轉生前錢會全部存進銀行，轉生後再領出來。照錢包的增減算，會多出幾百萬的「收入」 | 進出銀行的錢不算收入，也不算支出 |
| 一招打多少 | 只看怪物 HP 的變化，一下就倒的那幾次看不到，平均會低很多（艾斯帕實際 26,000 到 38,000，算出來是 5） | 把打倒的那一下也算進去 |
| 改了 5% 有沒有比較好 | 同一套裝備、同一張圖、三次各 11 分鐘，每小時擊殺數就差到 712 到 798 | 短測看不出 5% 的差別，這麼小的差別用算的，不要用跑的 |
| 掉多少 HP、喝多少藥水 | 沒有 `b55a0e073` 的 server，登入越久數字越高，因為「幾隻怪在打你」會多算（[283 §7.5](283-agent-lessons-town-and-host.md)） | 先看 server 有沒有這個修正，沒有就重新登入再量 |

- 把錄影切成一段一段停留，用 [`agent_stays.py`](../../../tools/testing/README.md)。它和帳本的比較見 [盜賊系 §5.1](results/career-thief.md)、[每張地圖的收入](results/map-yields.md)。
- 狀態：測試方法，都是 2026-12-29 實際算錯過的

## 5. 佈置場景

測試帳號只用在自己的測試 server。GM 指令以 `ro_server` 為準。

### 5.1 場地和木樁

| 要測的事 | 用什麼 |
| --- | --- |
| 安靜的場地 | `ordeal_1-1` 的 (150,150) 附近，半徑 9 格的圓廳沒有怪，可以瞬移。外圈的紫點是傳點。先把角色移過去再開 agent；`gon_test`、`sec_pri` 不能 warp |
| 打不死、不還手的目標 | 木樁 21064～21088，HP 20 億，每種體型、種族、屬性各一隻（21069 動物、21074 植物、21080 火、21086 不死） |
| 打很久、會換目標 | 紅草 1078，每下只扣 1。範本禁打，要寫 `ignore_remove` |
| 距離、範圍、禁區 | 蟲蛹 1008，不會走。範本禁打，同上 |
| 禁止瞬移的地圖 | `gef_dun03`，要用 GM 傳過去再開始，走路進不去 |
| 跨地圖走路 | `pay_dun01`、`gef_dun01`、`iz_dun01`。先查 `dist/data/tables/world_info.tsv` 的 `link` 有沒有兩個方向（[282 §1.7](282-agent-lessons-combat.md)） |
| 讀得久的首領技能 | G_S_NYDHOG（2146）的 NPC_HELLJUDGEMENT 讀 7 秒，每 25 秒一次。牠不主動攻擊，先打一下，再用 `/agent profile` 換成 `attack_mode: none`。巴風特（1039）的怒雷強擊只讀 0.5 秒，來不及走 |
| 會詠唱的怪 | `Ai: 04` 的怪（1377、1883、2071）被打之前不放 `mob_skill_db` 裡寫 `attack`、`chase` 的技能，rathena 也一樣。先打牠一下再等，20 秒內就會放 |
| 用 GM 生的怪 | 不會自己消失，留在原地的角色會被打死。召喚前先查角色在哪張圖，曾有人在普隆德拉城裡叫出 200 隻。`clear_monsters` 會清掉整張圖的怪，連原本的和別人的一起清。挑沒有人用的地圖，測完馬上打掉或移走角色 |
| 確認地圖上沒有別人生的怪 | 開練前用 `get_monsters` 看 `oneTime`，true 就是 GM 生的。1 級初心者曾在 prt_fild08 被別人留下的 24 級吸血蝙蝠打死。也可以改用 renewal 沒有怪的地圖自己生：`gef_fild12`、`moc_fild19`、`cmd_fild05` |
| 野外自己生出來的怪 | 有玩家進地圖才開始生，剛傳進去時很少 |
| 撿到一半被打斷 | 用法師在 8 格外打倒蟲蛹（1008），走去撿的途中生 3 隻沙漠之狼（1106），配 `max_hostiles: 1` 和視野內的 `retreat_point`。腳本 `live/cover2/o4.py` |
| 組隊和補師 | 地圖用 prt_fild08，隊友要是真的在隊伍裡的另一隻角色。`@party`、`@invite` 在測試 server 上是決鬥指令；用 `/organize 隊名`、`/invite 名字`，對方按「加入」。範本 `live/jobs2/t_party.py`。物品分配由隊長輸入 `/partysetting` 改，沒有 `@partyoption`；用滑鼠點視窗會讓 agent 暫停，改完再 `/agent start` |
| 補師倒下再走回來 | 用 `@die`，等對方真的換了地圖才算數。要測另一位補師用復活術救人，倒下的補師要設 `on_death: wait`；設 `respawn` 會立刻回存檔點 |
| 倉庫滿了 | 測試 server 的上限是 32767 格，塞不滿。用 `live/town/proxy.py` 只對自己的 client 改「目前／上限」封包：上限寫進 `stmax` 檔，client 連 7920。這樣測得到 agent 的判斷，測不到 server 拒絕存入 |

一般野外用 `warp` 換圖，agent 會因「地圖已重建」暫停，旁邊的怪也會打死角色。要傳送就先暫停 agent，傳完再開始。

### 5.2 角色狀態

| 要的狀態 | 做法和注意 |
| --- | --- |
| 固定的素質 | `@allstats` 會累加，跑十幾輪後各項到 1691，施法變瞬發。每輪先 `@allstats -9999` 再加。沒有 `@resetstat` |
| 固定的特性素質 | `@alltrait` 也會累加，GM 帳號沒有 100 的上限。先 `@alltrait -9999` 再 `@alltrait 100`。漏掉歸零時，測試角色累加到 3600，忍者一下 929 萬；歸零後同一招約 3.3 萬 |
| 加血 | 直接 `@heal +N`。先 `@heal` 再 `@heal -N` 會回滿一下，坐著的角色就站起來了 |
| 扣血 | `@heal -N` 算一次傷害，會觸發 `single_hit_damage`。測 `hp_below` 時把它寫成 `null` |
| 沒有 SP | 坐下回得很快，用 `live/party/drain.py 角色 秒數` 持續扣到 0 |
| 沉默 | 角色離線時寫進資料庫的 `sc_data`：`type` 6、`tick` 是剩下的毫秒、`val1` 1。登入後就有，不用找怪來放 |
| 沒有翅膀 | 601 和 12323（新手專用蒼蠅翅膀）都要刪。`@delitem` 數量大於持有數時會刪光。測「飛不走」時邊測邊看背包，路上撿到一個就會拿去飛 |
| 沒有彈藥 | `@itemreset` 不清裝備中的彈藥，也不脫裝備。另外刪，例如 `@delitem 13200 1000`，再確認紀錄出現「彈藥用完」 |
| 詛咒 | 道具 12112，一定中，LUK 要低。12237 和 679 在測試 server 上只給出血，沒有中毒。用完道具要再下 `/agent start`，因為滑鼠操作會讓 agent 暫停 |
| 武器損壞 | 兩隻角色在同一張野外圖，施法者（創造者，職業 4019）用 `@pvpon`、`@allskill`、`@item 7135 100`、`@item 7136 100`，再 `@useskill 490 10 對方名字`，每次約 10%。目標 AGI 先降低，結束一定要 `@pvpoff`。靠怪物（3628 的技能 343）打 700 多下都沒壞。另一個做法是先 `@useskill 343 10 自己`，再用任何物理技能打人（`live/town/brkw.py`）。備用武器換上後也會壞，只要壞一把就馬上停手 |
| 防具損壞 | 同上，改放技能 344（`live/town/brk.py`）。每次都補 `@heal`，不然會先打死 |
| 機甲過熱 | 要被打大約 600 下，12 隻 3628 約 50 秒 |
| 任務技能 | `@allskill` 不給任務技能。安息、呼叫生命體先 `@questskill 238` |
| 指定等級 | `@blvl` 是加減等級。要指定等級用 MCP 的 `set_level` |
| 給武器 | 先看 `item_db_equip.yml` 的 `Jobs`。詩人曾拿到深淵追跡者的弓 700056，裝不上就暫停，站著挨打三分鐘；詩人、舞孃的弓用 700064 |
| 給道具 | `@item` 會失敗時改用 MCP 的 `give_item`，`item` 要寫成字串，例如 `"1705"`，寫數字會被拒絕 |
| 測二轉任務 | `@job 3`、`@baselevel 65`、`@joblevel 49`、`@zeny 300000`，再 `@warp prontera 156 200`。材料先給到只差一個，幾分鐘就能測到考場。弓要另外給，GM 做出來的弓箭手手上沒有弓 |
| 存倉途中給道具 | 不要給正在存的那一種。client 靠數量變少來確認，補進來的會蓋掉減少的，變成「結果不明」。等存完再給，或給別種 |
| 四轉特性點數 | 沒有 `@traitpoint`、`@trpoint`。`@job 4060` 會清掉特性素質與點數，`@blvl` 降到 200 以下，再 `@job 4252` 就只剩轉職給的 7 點；升過 200 級會再拿到點數 |
| 復活後的樣子 | 先在城裡用 `@save` 設存檔點。存檔點剛好在獵場時，復活只剩一點 HP 又有怪，看到的是場地問題（[283 §2.6](283-agent-lessons-town-and-host.md)）。用一轉以上的職業，復活後 HP 是 2；初心者會拿到上限的一半加 1，看不出有沒有先回血。5 分鐘內要再死一次，先重開 client，不然會碰到「連續死亡」而停下來 |
| 第一次使用的玩家 | 用全新的角色：方案寫 `create_if_missing: true`，再換一個新名字，就會從 `iz_int`（船上）自己走到 `prt_fild08`，不用先傳送。舊角色跑「新手練功」一開始就達到 Job 10 停下，什麼都沒測到 |
| 長時間等待 | 用到兩個角色時，每次都看兩個的狀態。登出的角色如果站在野外，也會被別人生的怪打死 |
| 藥水的重量 | 先看負重再決定帶幾瓶。STR 1 的元素支配者帶 200 瓶白色藥水，負重到 82%，HP 不會自然回復，喝水數就偏高（[282 §9.4](282-agent-lessons-combat.md)） |
| 用 `@jobchange` 轉職 | 目標和現在的職業相同時回 `unable to change your job`，不是壞掉；性別不符也會被拒絕。它不會重設等級 |
| 從一轉的 NPC 轉職 | Job 10、基本技能 9、剩餘技能點 0 就會放行。`/navi 地圖 x y` 只設好路線，要再按小地圖旁的 GPS 才會走；導航視窗會擋住畫面中央，點 NPC 前先關掉。盜賊要找兩個人，先在 `moc_prydb1` (39,129) 報名，再找 (42,133)。六個公會的位置見 `ro_agent/src/ro_agent/rules/first_jobs.py` |
| 用 GM 升級測轉職 | Base 也要升：先 `@blevel 10`，再 `@jlevel 9`。只升 Job 的話角色還是 Base 1，server 回「無法裝備：等級不足」，看起來像 agent 沒換武器。公會送的武器最高要 Base 4，正常玩不會遇到 |
| 真正的轉生 | 找 NPC 轉生才會變回 1 級。條件是負重 0、Zeny 0、沒有剩下的技能點、Base 99、Job 50。用 GM 扣 Zeny 會被算成這一趟花掉的錢，agent 會因為花費上限停下來（`spending` 是 0 就不會）。Zeny 存進帳號的銀行，銀行滿了（2,147,483,647）會停在那一步，`@zeny -99999999` 可以扣到 0 |
| 四轉的 AP 和名稱 | AP 上限在 Base 200 才有（200 點），199 級是 0，屬於正常。client 目前把盧恩龍爵顯示成英文 Dragon Knight |
| 職業編號 | 開跑前用 `get_player` 核對 `class`，不符就停。男角下 `@job 4305`（疾風忍者）會被拒絕，曾經整輪跑的其實是流浪忍者。4218 是喵族召喚師，生命締造者是 4259。疾風忍者要用女角測，用 `--char-select` 開 client 後照 §4.3 的登入步驟建立 |

### 5.3 測到的是方案還是場地

- 現象：大法師對 5 隻 213 到 230 級的怪，100 秒就倒下；換成 3 隻 205 到 212 級的，67 次施法全部有結果，也沒有倒下。
- 正確做法：先看截圖和怪的等級再下結論。法師類一次放 2 到 3 隻。測打王或被圍毆要另外標明。
- 比較兩輪的擊殺數時，要用同一張圖、同一個站位。上限是 GM 放的怪加上地圖自己的怪，換了地圖就不能比：同一份方案在 moc_fild15 是 29 隻，在 moc_fild17 是 48 隻，看起來像退步。先看放出來的怪有沒有清完、有沒有死亡，再看擊殺數。
- 比傷害之前，先看錄影第一格的 `self.stats`。一般素質和六項特性素質（pow、sta、wis、spl、con、crt）都一樣才能比。忍者傷害少了幾百倍，曾被當成 server 退步，其實是特性 3600 和 100 的差別。
- CPU 滿載時 client 會停頓 0.7 到 3.5 秒，角色可能就這樣死掉。先看停頓紀錄，再判斷是不是方案的問題。
- 狀態：測試方法

### 5.4 製造「付款後斷線」

- 正確做法：用 `live/town/proxy.py` 加 `cut` 檔。`c800` 是買，`c900` 是賣，`6403` 是存倉；後面加 `drop` 表示不送到 server。先寫好 `cut` 再用 GM 指令改背包，不然 agent 會先買完。
- 要重跑的三種情況見 [283 §4.1](283-agent-lessons-town-and-host.md)。
- 狀態：測試方法

### 5.5 一定要包含「一個都沒有」和「兩個 client」

- 現象：補貨只測「補到目標數量」時，漏掉了身上一個都沒有就買不到第一個的錯誤（[283 §4.4](283-agent-lessons-town-and-host.md)）。
- 正確做法：改完商店或花費相關的程式，用一個都沒有的角色和兩個 client 各跑一次。
- 狀態：測試方法

### 5.6 等級和 Zeny 用 GM 給，每項約 5 分鐘

- **規則（使用者 2026-12-26）：測試不靠打怪練等。** Base、Job 和 Zeny 在測試 server 上用 GM 直接設，只測每個職業能不能一路轉職到四轉。原話是「從打怪升級這一段先取消，不然每隻要打好久」「只要可以轉職到4轉就可以」。
  - 照測的：轉職任務的對話、試煉和裡面的戰鬥、轉生、配點、買裝備、賣東西和存倉。
  - 不測的：每小時經驗、各流派的傷害比較。
  - 轉職後最多打怪一分鐘左右，確認會打就停。
  - ro-agent 自己練功的功能照舊，玩家正常玩還是會用到。
  - 結果要寫清楚哪些是 GM 設的（等級、Zeny、道具、任務進度）。
- 工具有兩支，都在本機的 `<work>/bin/`。裡面寫死了這台電腦的路徑，所以沒有放進 Git：

| 工具 | 做什麼 |
| --- | --- |
| `live.py` | 用資料庫建角色或改角色（`new`、`set`），從 worktree 的原始碼開 client（`start`），下 GM 指令（`gm`），看紀錄（`log`、`story`、`audit`），停止（`stop`、`stop-all`、`sweep`）。不帶參數執行會印出說明。改了 C++ 要用自己建的 client：每次 `new`、`set`、`start` 前先設環境變數 `LIVE_CLIENT` 指到那個 `ro_client.exe`，不然開的是共用的舊版，看不到新欄位 |
| `escort.py 前綴 [分鐘]` | 跟著名字以這個前綴開頭的角色，每 4 秒看一次線上清單。角色換了職業並站穩 45 秒後，把等級和 Zeny 補到下一次轉職要的數字。任務走到收集那一步時，也給只有怪會掉的材料，並把討伐數量補滿 |

- `escort.py` 不給的：店裡買得到的東西、裝備、藥水，NPC 對話和試煉也都由 agent 自己做。十字斬首者的三個影子（7164、7171、7175）和浪姬舞者限時 50 隻（2221）是試煉，討伐數量不補。
- 等級和 Zeny 給的數字如下。已經比較高的不會往下調，一個職業只給一次。初學者的特殊數字是照角色名認的（`waynw`、`waysk` 等），換別的名字會當成一般初學者：

| 現在的職業 | Base／Job | Zeny |
| --- | --- | ---: |
| 初學者、進階初學者 | 12／10 | 3,000 |
| 要轉槍手的初學者 | 30／10 | 6,000 |
| 要轉忍者的初學者 | 65／10 | 6,000 |
| 要轉跆拳少年的初學者 | 20／10 | 3,000 |
| 要當超級初學者的初學者 | 45／10 | 6,000 |
| 一轉、進階一轉 | 75／50 | 250,000 |
| 二轉（下一步是轉生） | 99／50 | 1,700,000 |
| 進階二轉、槍手、忍者 | 99／70 | 800,000 |
| 超級初學者 | 99／99 | 300,000 |
| 跆拳少年 | 80／50 | 250,000 |
| 拳聖、悟靈士 | 99／70 | 800,000 |
| 三轉和同級的擴充職業 | 200／70 | 1,000,000 |
| 召喚師 | 200／60 | 1,000,000 |

- 每次換職業和每次給東西都寫進 `live/角色/escort.log`，附秒數和所在地圖；同一個職業停了 15 分鐘會另外寫一行提醒。`escort.py show 前綴` 把紀錄印出來，寫結果時直接照抄哪些是 GM 給的。

**倍率**

- 使用者 2026-12-24 的要求仍然有效：要測撿寶、背包滿、賣東西和存倉時，先把倍率調高，不要用一小時的長跑去測幾分鐘就看得到的事。
- 正確做法：
  - `@exprate 100`、`@droprate 100`。不帶數字會顯示目前的倍率。兩個指令只有 `ro_server` 有，只在測試 server 上用。
  - 只有 server 的 Admin 身分能改，一般的 MCP control 身分會被拒絕。現成的腳本是 `live/rates.py`。
  - 倍率不會存檔，server 重開後回到 1。每次開始前先看一次。
  - 結果要註明倍率。這種結果的每小時經驗、Zeny 和掉落數，都不能當練功效率。
- 其他加快的做法（使用者 2026-12-24 說測試還是太慢）：
  - 用 GM 把角色直接放在要測的那一點前面，要測走路本身時才走。`ro_server` 沒有 `@speed`，會回「Unknown Command」。
  - 互不相關的項目同時測，一個帳號開一個 client。
  - 看到第一個證據就結束那一項。通過的不重測。
  - 修正後只跑改到的測試。完整檢查和打包留到最後做一次。
- 使用者 2026-12-25 又說測試太慢，那次量出來的結果：
  - 先用 `pytest --durations=40` 和 `cProfile` 看時間花在哪裡。單元測試要 188 秒，一半以上在重複解析同一批設定檔；讀過的檔案留在記憶體後（`config/yaml_reader.py`），降到 87 秒，測試一項都沒少。
  - ctest 用 `-j 10`，158 項只要 32 秒。
  - 已完成的分支先合成一個，只建置、打包、實測一次。各分支分開建置，同一份 client 會編譯好幾遍。
- 掉寶 100 倍時，一次只打倒 60 隻以內，等地上的東西消失（約一分鐘）再做下一輪，並挑沒有別人的地圖。卡住的原因 2026-12-27 已修（[283 §6.5](283-agent-lessons-town-and-host.md)），但地上幾千件時畫面還是會變慢，也很難看清楚。先用 `map_loop` 看 server 有沒有卡住。
- 要一路練到 200 級時，倍率要更高：110 到 200 要 162 億經驗，1,000 倍也要 17 小時。打倒一隻最多升一級，所以倍率再高也不會跳級。當時用的倍率和時段記在 [287 §7](287-full-career-scripts.md)，每個結果都要寫清楚是在哪個倍率下跑的。
- 怪物數量不要調高來加快。300% 時機械工匠在 `jupe_core2` 8 分鐘死 10 次，修羅任務的狼 10 分鐘一隻都沒打到；同樣的路在 100% 都走得過。轉職任務和「這張圖危不危險」只能在 100% 下看。
- 伺服器修好一個戰鬥的錯以後，之前量的傷害和收入都要重量。例子見 [287 §7](287-full-career-scripts.md)。
- 狀態：測試方法

### 5.7 直接寫資料庫做的角色

`live.py new`、`live.py set` 做的角色和自己練上來的不一樣。少給一樣，跑出來的就只是一直回城，看起來像方案或地圖有問題。

| 看到的 | 原因與正確做法 |
| --- | --- |
| 四轉的招一招都沒學，像方案壞掉 | 技能點給太少，四轉的招排在最後。Job 50 該有的點數：初心者一路到終極初學者、天帝 225，忍者和槍手系 196，轉生的四轉 236（Job 20 是 206） |
| 學不到四轉技能，或登入後技能不見 | 一轉、二轉的前置技能也要給，不然伺服器登入時會丟掉，紀錄裡也看不到。測新配點時容易誤會成規則沒作用 |
| 全程普攻，紀錄寫「技能都不適用」 | 自己拼的測試方案只有 `route`，沒有 `build`，給再多點數也不會配。直接抄 `範本/職業/` 裡的整段，不要自己拼。2026-12-29 起紀錄會提醒 |
| 初心者被公會拒絕 | 沒有基本技能，或多了用不掉的技能點。初心者用 `--points 0`；`--skills` 給別的技能時會自動補基本技能 9 級，自己再寫一次會重複而報錯 |
| `--skills` 之後原本的技能沒了 | `--skills` 是整組換掉，要給完整清單。`--items` 相反，是加上去的，跑幾次背包就滿了，用 `@itemreset` 清，或加 `--clean`（背包、倉庫、任務都清掉，技能留著） |
| 剛上線就回城，或 HP 很低 | 資料庫裡的 HP 是舊的，登入時只有幾十。要測「在野外才會做的事」，起始背包給 70 瓶左右的藥水，但負重不要超過 70% |
| 每到一張圖就回城 | 沒給武器、手推車，或路線那一段要的箭。五人隊曾經因為弓箭手沒有弓，45 秒後全隊回城 |
| 練功測試一半時間在買東西 | 從練功地圖開始。從普隆德拉出發時，150 秒有 110 秒在整補 |
| 設定被拒絕 | 舞孃、女忍者這類限女性的職業，`設定.yaml` 的 `character` 要寫 `sex: female` |
| 轉生過的角色，一轉公會不認 | 轉生紀錄是資料庫的 `advjob`（二轉編號 + 4001）、任務 1000 和技能 142、143。角色離線時才能改 |
| 四轉 NPC 不收 | 四轉只收轉生過的三轉。皇家禁衛隊用 4073、機械工匠用 4064，不是 4066、4058 |
| 角色一直站在普隆德拉 | 負重超過上限，走不動。獨頭彈一發重 120，給 200 發就超過九倍。給彈藥前先算重量 |
| 換地圖的方案一直寫「等待換成」 | 額外的 YAML 放錯段落，設定被拒絕。先用 `test_presets.py` 載入一次再上線 |
| 沒有起始裝備，也不在 `iz_int` | 要測新手流程，讓 ro-agent 自己創角（§5.2「第一次使用的玩家」） |
| 重設同一隻角色以後，素質全變成 1、技能不見 | 只改了等級或職業，沒有一起給素質和技能。每次重設都要給完整的一組 |
| 從別的資料庫抄一隻角色過來，每 5 秒存檔失敗，存倉一直沒有回應 | `char`、`item` 的 `account_id` 改成測試帳號了，`sc_data` 沒有改，存檔時主鍵重複（`23505`）。有 `account_id` 又跟著角色走的表都要一起改。先看伺服器紀錄有沒有 `autosave` 的錯誤，再怪 agent |
| 二轉的技能一個都沒送過來，只看到一轉的 | 一轉的技能點沒有用滿 49 點，伺服器就只送一轉的技能樹（[裝備清單 §3](results/gear-goals.md)） |

用 GM 給的藥水過關不算數。白色纖細藥水（547）商店沒有賣，拿它過的試煉看不出補給夠不夠。最後要有一次只靠自己買的補給跑完。

- 狀態：測試方法

### 5.8 測轉職任務

- 每次跑多久要看關卡。盧恩騎士最後一關有 480 秒，300 秒的測試會在打完兩把劍時被切掉。
- 登出時任務的計時照樣走。浪姬舞者 10 分鐘 50 隻，分兩次跑就來不及。
- 很多試煉房全伺服器一次只收一個人：遊俠考場、十字斬首者的宅邸、盧恩騎士的最後一關、咒術士的試煉。同一個任務不要同時測兩隻。在裡面被切斷，房間要等腳本的計時跑完才開放（宅邸 15 分鐘）。
- 不要在 NPC 對話中間停掉 agent，先看最後一個決策再停。有人在選了「現在前往測驗場」的那一刻停掉，盧恩騎士的考場就一直顯示有人，空等了 40 分鐘（[282 §10.6](282-agent-lessons-combat.md)）。
- 一張圖只有一隻的任務怪，共用伺服器上的測試角色會打到同一隻，傷害加在一起，證明就不算數。同一個任務錯開時間跑。
- 任務的等待時間可以在角色離線時改資料庫 `quest` 的 `time` 跳過；`@monster` 叫到身邊的任務怪也會計數。用過 `@monster`、`@heal`、`@str` 或改過進度，都要寫進結果。
- 只測一個任務的單元測試時加 `-p no:xdist`，12 秒就好；用 xdist 加測試編號會卡好幾分鐘。
- 狀態：測試方法

### 5.9 一個 client 試很多張地圖

- 執行中改 `設定.yaml` 的 `route:` 會立刻換地圖，不用重開。
- `ice_d03_i` 這類幻影地圖不能用 `@warp` 進去，要用 MCP 的 `warp`。
- 比較改前改後時，兩邊要用同一份路線。主幹的路線中途改過一次，同一隻遊俠前後跑的就不是同一張圖，那一組不能比。
- 組隊測試要同等級、同時進場。經驗 1000 倍時，早兩分鐘進去的人會高 19 級，超過分經驗的 15 級範圍。先確定五個位子都空著再一起開。
- 狀態：測試方法

### 5.10 上一次測試留下的狀態

- 現象：第二次測「缺加速術就補」，整場都沒有放，看起來像規則壞了。
- 原因：登出時伺服器會把還沒到期的狀態存進 `sc_data`，下次登入接著算。加速藥水有 30 分鐘。
- 做法：要測缺狀態的規則，先停掉角色，刪掉自己那隻角色在 `sc_data` 的資料再開。
- 狀態：測試方法

## 6. 建置、測試與合併

### 6.1 新測試要先看到它失敗

- 正確做法：先加測試，只建那個目標（`cmake --build build --config Release --target ro_plugin_host_test -j 4`），對舊程式跑出失敗，再改程式。12 個 agent 同時編譯時，整套要 5 到 15 分鐘，只建一個目標約 1 分鐘。
- 狀態：測試方法

### 6.2 假資料要照真的 client 寫

- 現象：單元測試全過，實機卻不動。發生過兩次：裝備的 `equipSlots`／`wearSlots` 意思讀反（`d410defa`），傭兵的假資料多寫了宿主不會送的 `alive=True`（`4700e757`）。第三次是死亡時的 HP：假資料寫 0，真的封包是 1，照假資料做的修正後來整個撤回（`b0de56ba`）。
- 正確做法：改 IPC 欄位前先用 `--record-live` 錄一段真的，照它寫假資料。協定改完一定要實機走一次，兩端的單元測試互相看不到對方。封包的先後用 `live/jobs/pk.py 角色 秒數` 看。看到奇怪的現象，先用實測確認原因再改程式，單元測試通過不能證明原因找對了。
- 狀態：測試方法

### 6.3 各分支的測試都過，合起來還是會壞

- 現象：2026-12-24 的第二輪合併後有 6 個測試失敗，包括同一個字典鍵寫了兩次、下狼後多打一刀、範本方案觸發自己的警告。
- 正確做法：常合併主線。合併後跑整套 `tests/unit tests/ui tests/ipc` 和 ctest，不能只跑自己改到的檔。兩邊改了同一件事時，先看各自的 commit 在解什麼問題，不要直接選一邊。
- 狀態：測試方法

### 6.4 測試還在跑的時候不要 merge

- 現象：pytest 跑到一半 merge，出現「檔案讀不到：presets/control/timeouts.yaml」這類假失敗。
- 正確做法：等測試結束再 merge。已經混到的那一輪不算，重跑。
- 狀態：測試方法

### 6.5 多個 agent 同時工作

- commit 用 `&&` 接在格式、ruff、mypy、pytest 後面。用 `;` 的話測試失敗也照樣 commit（`20248c74` 就是這樣）。重新產生設定的 JSON schema 要放在測試之前，否則 `test_schema.py` 會失敗。
- 新增封包 handler 時，`ro_client/tests/packet_handlers_expected.txt` 也要加一行，否則 `ro_packet_dispatch`、`ro_packet_lengths_builtin` 會失敗。
- 暫存腳本放自己的子資料夾。共用的 `ci.sh` 曾被同名檔案蓋掉，協調者以為 commit 了，其實沒有。commit 後看 `git log -1` 和 `git status`。
- 不要從別的測試資料夾 import 小工具，那個測試檔就不能單獨跑。不同資料夾的測試檔也不要同名：各自跑都過，一起跑就中斷（`test_names_of_tests.py` 會擋）。
- 新資料夾、新檔案要寫進該資料夾的 README。合併後跑 `python tools/docs/check_readmes.py` 和 `python tools/docs/build_index.py --check`，都要 0 problems。
- 動到 `ro_server` 的封包或路由，要跑完整的 Protocol、Core、Architecture、Integration 四個測試專案。路由表的每一列和總數寫死在 `ro_server/tests/RoServer.Integration.Tests/MapPacketRouterTests.cs`。worktree 沒有 `ro_server/rathena` 時，從有 submodule 的 checkout 複製 `db`、`npc`、`conf`、`src`、`sql-files`，跑完刪掉。`Packets.g.cs` 只用 `python tools/datagen/gen_packets.py` 產生。
- 長時間的工作用工具的 `run_in_background`，不要用 `&`、`( … &)` 或 `nohup` 丟到背景：指令結束後沒有人管得到它，忘了停也看不出來。
- 停掉測試的 `bash`，pytest 的 Python 子行程可能還在跑。停完列出 `/proc/*/cwd`，工作目錄在自己暫存資料夾裡的，用它的 `winpid` 停掉，再列一次。
- 測試結束後跑一次 `live.py sweep`，它會關掉沒人用的 `conhost.exe` 和空的 Windows Terminal 視窗，裡面還有程式在跑的不會動。2026-12-28 使用者的螢幕上多了 402 個最小化的空視窗，佔 578 MB，從 18:22 到 20:15 陸續出現，當時有八個 agent 同時跑測試。原因沒有找到：出現的那兩個時間，都有 agent 剛用 `( … &)` 開測試，但照同樣的方式重做兩次都沒有再出現。
- 狀態：測試方法

### 6.6 影格時間忽快忽慢，先看顯示卡用量

- 現象：同一個案例的影格時間有時 14 ms，有時 40 ms，不開外掛也一樣。整台電腦 CPU 較低時反而比較慢。
- 原因：逐段計時，變慢的只有畫名字和血條那一段，每格要上傳幾十張小貼圖。當時顯示卡被好幾個 client 用到 71% 到 100%。推論是驅動程式在那裡等。
- 正確做法：用 `--frame-log` 和 [measure.py](../../../ro_agent/tests/manual/README.md)，四個案例輪流跑（`--rounds 3`），看「不含等螢幕」的 p25，並記下顯示卡用量。電腦空下來再量一次才算數。
- 狀態：測試方法

### 6.7 檢查外洩時，四位數的假 PIN 會撞到隨機雜湊

- 現象：`test_live_run.py` 檢查寫出的檔案裡沒有假 PIN `0012`，偶爾失敗，其實沒有外洩。
- 原因：檔案裡有雜湊和執行編號，每次都不同，偶爾剛好含有那四位數。
- 正確做法：
  - 比對前先把雜湊（64 位和 16 位十六進位）與執行編號換掉。
  - 改完檢查後，故意讓程式外洩一次，確認檢查抓得到。外洩點要選真的會寫進檔案的欄位，否則檢查通過也不代表什麼。
- 狀態：已修（`1939e54f`）

### 6.8 測試偶爾失敗，先留下現場再重跑

- 現象：重跑一次就過了，失敗那次寫出的檔案也不見了，查不到原因。
- 原因：pytest 的暫存資料夾只保留最近幾次。
- 正確做法：失敗後先把那次的 basetemp 複製到別處，再重跑。自己指定 `--basetemp` 時，每次換一個資料夾，因為 pytest 開始時會先清空它。
- 原因可能在程式，不在測試。`test_an_error_of_ours_that_comes_with_the_crash_does_not_hide_it` 看起來像等得太短，讓它多等一下就過了。真正的錯是：按下開始、遊戲還沒答應時，遊戲剛好當掉，就沒有人把它開回來（`babf9cb3`）。先寫出「在哪兩步之間發生就會失敗」，確定那個空檔程式是對的，再改測試的等待。
- 測試裡用 `asyncio.sleep(0)` 一直轉，會占住 GIL，別條執行緒幾乎輪不到。`test_a_long_wait_says_how_long` 平常 3 秒，視窗多的時候每次都超過 10 秒。等待的迴圈用 `asyncio.sleep(0.01)`，和測試無關的系統呼叫換成假的。
- `tests/ipc` 一次紅好幾個，先看是不是 `TimeoutError`。CPU 98% 時，假的遊戲超過 10 秒才開起來，`test_ipc_run` 49 個錯 8 個；幾分鐘後同一份程式單獨跑，全部通過。紀錄檔不動也不一定是卡死，可能只是分不到 CPU（10 秒只用到 0.2 秒）。
- 放寬了等待時間還是失敗，先看外面是不是還有一層更短的。`test_each_replays_the_same` 把錄影的關檔上限調到 60 秒也沒用，因為 `engine/controller.py` 的 `RECORDER_CLOSE_SEC` 只給 4 秒。用一個故意慢的假檔案就能重現，不用等電腦忙。
- 狀態：測試方法

### 6.9 編譯失敗後，ctest 照樣會通過

- 現象：`cmake --build --target` 的名稱打錯，編譯失敗，接著跑的 ctest 卻全部通過。
- 原因：ctest 跑的是上次留下的舊執行檔。
- 正確做法：先看編譯的結束代碼，再看測試結果，兩個指令用 `&&` 接起來。測試目標的名稱都是 `ro_` 開頭。
- 狀態：測試方法

### 6.10 用結束碼判斷 pytest 有沒有通過

- 現象：在指令裡再加一個 `-q`，輸出就沒有「passed」，用 grep 找會以為沒通過。
- 原因：pytest 的設定已經有 `-q`，加兩次會連總結都省略。
- 正確做法：看結束碼。新測試第一次失敗時也要看訊息，確認失敗的原因就是要測的那件事。
- 背景執行時，指令最後接了 `echo "exit $?" >> 紀錄檔`，工作通知的結束碼就是 `echo` 的，永遠是 0。要看紀錄檔最後一行，再找 `FAILED`。
- 指令最後寫 `; true` 會把 pytest 的結束碼蓋掉。有一次檔名打錯，`exit 4`，一個測試都沒跑，看起來卻像通過。
- 等到紀錄檔最後一行是 `exit 0` 才 commit。有一次測試還在跑就先 commit，結果 15 個失敗，而別人已經合併。
- 不要用「這個改動碰不到那一份測試」當理由跳過。`b68d7d34` 改瞄準時略過了 `job_quest`，結果裡面有一個測試直接呼叫 `_best_cell`，而它的假技能沒有 `cast_ms`，下一次整套跑才發現。
- 狀態：測試方法

### 6.11 用 `land.sh` 合進主幹

- 現象：改到一半的檔案跟著上了主幹；主幹有一次少了別人已經合進去的兩批東西。
- 原因：
  - `land.sh` 執行時工作樹還在改，舊版會用 `commit -am` 全部收進去。
  - 合併因為別的理由失敗（例如有沒追蹤的檔案擋著），舊版沒發現，把主幹換成沒有合併到的版本。這一點是從 Git 紀錄推論的。
- 正確做法：
  - 等它印出 `landed` 再動檔案，不要只看背景工作的結束碼。
  - 後面接的測試路徑是相對於 `ro_agent/` 的，寫 `tests/unit/...`。
  - 只能在 `agent4/*` 分支的 worktree 裡跑。2026-12-26 有人在別的地方執行，本機的 `main` 被移動了三次，後來才移回來。現在不是 `agent4/*` 分支它就拒絕。
  - 主幹只由 `land.sh` 移動，不要自己 `update-ref`。懷疑東西掉了，用 `git merge-base --is-ancestor commit 主幹` 查。
  - 不要用 `git stash`，它是所有 worktree 共用的。
  - `presets/routes.json`、`builds.json`、`job_quests.json`、`rules/tables/*.json` 都是產生的。衝突時先解原始檔，再重跑產生器。
  - 測試讀的是當下的檔案。合併的檢查在跑時，不要改同一個 worktree，寫到一半的檔案會讓整輪 25 分鐘白跑。先 commit，再到另一個 worktree 合併和測試。
  - 用 `git commit-tree` 自己做合併時，第二個 parent 從 `MERGE_HEAD` 拿。寫分支名稱的話，測試期間分支又往前走了，別人剛合進去的東西就會無聲消失。
  - Git 說「檔案會被覆蓋」，`git diff` 卻是空的：產生器寫 LF，Git 取出來是 CRLF，大小不同就算改過。`git add` 那個檔就好，內容不會變。
  - `git add` 之前先搜尋 `<<<<<<<`。
- 狀態：`land.sh` 已改，合併後會檢查主幹還在裡面（2026-12-26）

### 6.12 合併後，先重新產生 `job_quests.json` 再測

- 現象：盧恩騎士的測試卡在同一步 10 分鐘。
- 原因：Git 把 `presets/job_quests.json` 當文字合併，沒有報衝突，內容卻和 `job_quests/*.yaml` 對不上。產生器新加的欄位也會這樣不見：`hp` 少了，要打的怪就變成沒有。
- 正確做法：合併主幹後先跑 `python tools/datagen/build_agent_jobs.py`，再跑測試。產生的檔不要手改。
- 不確定哪些表過期時，跑 `python tools/datagen/check_agent_data.py --quick`，不到一秒。過期的用 `--fix` 重做，要幾分鐘。`test_generated_data.py` 會檢查同一件事。它看不到 `build/` 裡的表變了：改過翻譯後，四支任務產生器要各跑一次 `--check`（[342 §10](../../3-features/34-text/342-twro-text-all.md#10-每一句都拿去查一次表2026-12-29)）。
- `--fix` 的最後一行要是 `up to date`。它曾經停在第一支就結束，後面四張表一直是過期的：它在程式碼裡找 `"--tables"` 猜要給什麼選項，四支產生器共用一個 `main` 之後就猜錯了。現在直接問那支程式的 `--help`（`9020f7b2`）。
- 路線、配點、裝備清單和職業腳本互相有關，改一個就可能要重做好幾份（`presets/careers/`、`routes.json`、`builds.json`、`gear_goals.json`）。這些檔衝突時隨便選一邊，再跑 `--fix`。`agent_stamps.json` 記的是每份從哪些來源做出來，要一起 commit；只留舊的那一份，合併後會有十幾張表顯示過期。
- 測試說裝備清單或小頭目的名單不對，先看是不是 `gear_goals.json` 比來源舊。三個分支各帶一份時發生過，重做就好，程式沒有錯。
- `grounds.json`（每張圖的收入）和 `one_map.json`（單地圖練功）是估算，舊一點不算錯，`--fix` 不會動它們，檢查也不會失敗。但路線改很多以後會開始亂指：一份舊的 `one_map.json` 把人派去一小時會倒下 80 次的地圖。發佈前，或大批合併後，跑一次 `--fix --all`。
- `--tables` 用預設的 `build`。指到 `dist/data/tables` 會停在 `build_agent_builds.py`，因為那裡沒有 `skill_list.tsv`。
- 狀態：開發規則

### 6.13 新測試要在舊程式上失敗過

- 現象：替船票那一項寫的測試，在舊程式上也通過，等於沒有測到。
- 原因：測試裡兩種東西的順序剛好讓舊程式先賣了對的那一種。
- 正確做法：把 main 的 `src`、`presets`、`schemas` 用 `git archive` 解到另一個資料夾，配上新的 `tests`，`PYTHONPATH` 指到那裡的 `src` 跑一次。每個新測試至少要有一種情況失敗，再拿去測新程式。用不存在的模組寫的測試會整個載入失敗，那不算數，要另外確認。
- 狀態：測試方法

### 6.14 十幾個 agent 同時改同一份程式

2026-12-29 有十幾個 agent 一起做職業腳本，下面每一項都有人白花過時間。

| 看到的 | 原因 | 正確做法 |
| --- | --- | --- |
| 魔物賽跑換聖水的步驟，兩個人各寫了一份；翅膀被鎖住 30 秒的修正也有兩份 | 都是動手寫完才說 | 開始寫之前，先在共用的筆記寫「我要做這個」。每個檔案只有一個負責人，別人要改就告訴他 |
| 13 個分支同時跑合併檢查，CPU 97%，每一輪都有逾時的假失敗 | 每個人各跑一整套 | 開發時只跑改到的檔案。編譯和測試排成一列，一次一個。要上主幹時先把所有分支合成一個，整套只跑一次，失敗的由改到那裡的人修 |
| 文件寫「負載到 85% 就等」，GPU 卻量到 100% | 工具裡的數字後來被調鬆，文件沒跟著改：開 client 是 96% 才等，等兩分鐘就照開 | 上限要會擋下來，不能等一下就放行。說「有遵守」之前先看工具的程式和記錄，不要只看文件。負載要全程記錄，事後補不回來。開始前看一次也不夠，大家一起跑起來還是會滿，所以總共能用幾條執行緒要寫死（[287 §6](287-full-career-scripts.md#6-倍率和測試)） |
| 改了排隊的上限，等著的工作沒有反應 | 正在等的程式只在開始時讀一次設定 | 停掉等待中的重新排，或讓它每次都重讀 |
| 電腦慢了一成，查出來是監看的腳本 | 每幾秒叫一次 PowerShell 或 WMI，一次就開好幾百個行程 | 看檔案或資料庫，一分鐘一次。不要用 PowerShell 或 WMI 輪詢 |
| 工作早就做完，監看的迴圈還在背景跑 | 只等「成功」那一種結果 | 迴圈要有結束條件：成功、失敗、行程不見、時間到。結束時連自己的 shell 一起關 |
| 想試好幾個分支合起來的樣子，又不想多開 worktree | — | `git merge-tree --write-tree A B` 會得到合併後的 tree，用 `git archive` 解到資料夾就能跑（§3.10 有 `ro_agent/` 的寫法）。有衝突時它會列出檔名 |
| 別人的行程看起來死了，想幫忙停掉 | 分不到 CPU 的 pytest 和真的卡死的，看起來一樣 | 只停自己開的。別人的問本人或協調者 |

- 筆記裡寫錯的，寫一條更正並註明改掉哪一條。這一輪有好幾條後來被推翻，只讀到前一條的人就會照錯的做。
- 狀態：測試方法

### 6.15 新增玩家看得到的文字，同一個 commit 就要補中文

- 現象：分支自己的測試都過，合併後 `ro_server_text` 或 `ro_client_text` 失敗。
- 原因：這兩個 ctest 掃整份原始碼，只跑自己的測試不會碰到。
- 正確做法：
  - `ro_server` 的句子加在 `tools/twro_text/tables/sys_ro_server.tsv`。client 的寫中文，真的要留英文才在 `tools/testing/client_text_ok.tsv` 加一列並寫理由（[344 §1](../../3-features/34-text/344-client-text.md)）。ro-agent 的見 [283 §6.13](283-agent-lessons-town-and-host.md)。
  - 兩個分支都改了翻譯表時，`twro_text.tsv` 要從合併後的來源再產生一次。拿任何一邊建好的來用，都會少掉另一邊的幾百列。
- 狀態：開發規則

### 6.16 「還有 0 句沒翻」要先問工具看不看得到

- 現象：查漏工具一直回報 0，使用者卻還看得到英文。2026-12-20 和 2026-12-29 各發生一次，第二次漏了 474 句。
- 原因：工具只檢查它認得的寫法。文字從函式回傳、先放進陣列、被另一列籠統的句型先配到，它都看不到，也不會說自己沒看。
- 正確做法：
  - 不要只問「這句英文有沒有列」，要拿每一句去跑玩家用的那段程式，看出來的是什麼。翻譯用 `twro_text_sweep.py`。
  - 剩下的要一行一行看過，再說「都不該翻」。
  - 報太多也不行。加上自己的中文腳本後一次報了 889 行，真的漏翻就混在裡面看不出來。先分出哪些是玩家看不到的（地圖代碼、道具效果碼），剩 497 行才看得完。放寬時只放過「另一類已經有中文」的，同一類被籠統句型蓋掉的照樣要報。
  - 工具裡的「略過清單」也要查。同一天補完之後進遊戲看，公布欄頭上還是「Wanted Notice」：111、139 號 NPC 被當成看不見而略過，有 219 個名稱沒翻。所以工具回報 0 之後，一定要進遊戲看一次。
  - 改了選項的中文之後，查同一個選單有沒有兩個選項變成一樣的字，以及一個中文答案有沒有對到兩個英文。兩種都發生過，`twro_text_sweep.py` 和 `twro_text_check.py` 會擋。
  - 標籤要和英文一樣，畫面上也不能看到標籤。對話框會處理，不代表任務視窗、聊天、提示框也會，每個地方各看一次。
  - 外來資料的編號相同，不代表是同一個東西。莫斯科的任務編號在 twRO 是別的任務，畫面上是通順的中文，但說的是另一件事。要拿腳本的標題和表裡的標題比。
- 狀態：已做，見 [342 §10](../../3-features/34-text/342-twro-text-all.md#10-每一句都拿去查一次表2026-12-29)

### 6.17 結束不了的 `conhost.exe`

- 現象：測試都關了，還有四個 `conhost.exe` 留著，父程序已經不在。`Get-Process` 和 `Stop-Process` 說找不到它們。
- 原因：那四個停在暫停狀態，一直沒有真的開始執行。
- 正確做法：從程序清單拿編號，用 `TerminateProcess` 結束。結束前確認父程序不在、而且是自己開的測試留下來的。Docker、MSBuild、使用者自己開的主控台也有 `conhost.exe`，不能看到就關。
- 減少來源：建置前設 `MSBUILDDISABLENODEREUSE=1`，`dotnet` 加 `-nodeReuse:false`，編譯程式才不會留在背景等下一次。
- 狀態：已做，測試後跑 `live.py sweep`

### 6.18 整套測試只剩一個程序在跑

- 現象：`pytest -n 14` 前十幾分鐘很快，之後 13 個程序閒著，剩下一個跑了 40 分鐘以上，看起來像當掉。
- 原因：`pytest-xdist` 預設先把測試切成大塊分出去，9,236 個測試配 14 個程序，一塊約 165 個。`test_every_quest.py` 的 121 個任務排在一起，幾乎全落在同一個程序上，每個又要跑十幾秒到一分鐘以上。
- 正確做法：加 `--dist worksteal`，閒著的程序會從別人的清單拿測試來做。要和 `-n` 一起用。
- 分辨是當掉還是還在跑：看那個程序的 CPU 時間有沒有增加，再看它手上是不是 `test_every_quest.py`。不要因為久就結束它，被結束的那個測試會算失敗。
- 狀態：已改用。2026-12-30 用 10 個程序、限在 8 條執行緒上，同時還有別的 agent 在編譯和測試，9,317 個測試花 26 分 43 秒。舊的跑法用 14 個程序、5～6 條執行緒，56 分鐘還沒跑完。最慢的單一測試 300 秒（`test_hunter_quest.py`），整套不會比它更快。

## 7. 整理程式，不改行為

2026-12-28 做 964（未公開） 時學到的。

### 7.1 用工具比對新舊兩版的決定

| 工具（在 `ro_agent/tests/manual/`） | 比什麼 | 什麼時候跑 |
| --- | --- | --- |
| `same_decisions.py --against <改之前的 commit>` | 28 個模擬世界裡的每一個決定和畫面，約 40 秒 | 每一步重構之後 |
| 同一支加 `--all` | 更多任務世界 | 動到 `job_quest/` |
| `same_bags.py --against <改之前的 commit>` | 約 5,000 個亂數背包、10 萬樣東西，每一樣賣掉、存倉或留著，還有理由，要 1 到 7 分鐘。兩個版本從同一份名單抽物品，改了價格表也比得出來（`b1207718`） | 動到賣東西、存倉的規則 |

結束碼 0 是相同，1 是有差別，2 是沒辦法證明。

### 7.2 工具說「完全相同」還不夠

- `job_quest/run.py` 拆小時寫了一行會當掉的程式，28 個世界仍然說相同。每個世界只走幾百步，走不到對話結束的地方。動到任務時，再跑 `test_whole_way.py`、`test_way.py`、`test_dialog.py`。
- 整理 `Controller` 時另外用亂數產生 900 個情境（斷線、換地圖、收回控制權、按鍵、改設定），新舊兩版逐步比對。之後故意改壞新版 20 處，還是有 5 處沒發現。整理完故意改壞幾個地方，沒有叫的那幾處，要說得出是哪個測試在管，或為什麼改了也沒差。
- `--all` 說 `job-sorcerer` 不同，差別只有物品名稱（「水靈礦石」變成「物品991」），是假的。同一個行程裡先跑到的世界會決定後面的名稱。單獨再跑那一個世界確認。差別不只是名稱的，照樣要查。

### 7.3 搬走函式之後，測試還在改舊的地方

- `purchases` 搬到 `buying.py` 之後，`monkeypatch.setattr(goods, "FLY_WING", …)` 不會報錯，只是沒有作用。搬函式時搜尋 `monkeypatch.setattr(<舊模組>`，每個常數都確認現在是誰在讀。
- `jobs.ripe` 搬到 `next_job.ripe` 也一樣，`monkeypatch.setattr(offers, "jobs", …)` 換掉的是沒人在用的東西。搬動會影響到的測試檔在 commit 前跑，不要等最後一次總跑。
- 把 `(s.me.map or "").casefold()` 換成 `s.here`，mypy、ruff 和 28 個世界都過，15 個測試卻壞掉，因為它們用 `SimpleNamespace` 做假的 `s`，沒有 `here`。`Situation` 加了新屬性時，把 `git grep -l "SimpleNamespace("` 列出的測試全部跑一次。

### 7.4 從匯入環拆出來的新檔案，很容易也進了環

- 現象：`counter.py`、`money.py` 從 `goods.py` 和 `errands.py` 拆出來，兩個都變成環的一部分，`test_layers.py` 失敗。
- 正確做法：新檔案只往一個方向引用。需要對方算的數字，由呼叫的人算好傳進去，例如 `goods.budget` 先算好替任務留的錢，再交給 `money.left`。環裡的模組會問到的函式留在原位。
- `test_layers.py` 的 `RING` 只能變短。少了一條路時，測試會要求把那一條刪掉。

### 7.5 動到步驟的順序，要另外跑慢的任務測試

- 現象：改完「等待」以後（§7.1 的工具說 28 個世界都相同），`test_ranger.py` 有一個測試壞了幾個小時沒人發現。沒有一個世界是「剛復活、武器還沒拿好、任務做到一半」。
- 正確做法：動到 `planner.plan`、`STEPS`、`URGENT` 時，至少加跑 `tests/unit/job_quest/test_ranger.py` 和 `test_hunter_quest.py`。
- 模擬世界一改嚴格，也要跑整個 `tests/unit/job_quest`。拒絕的文字換成真的 client 的 `MapChanged` 之後，才發現試煉失敗會學到假的傳點（[282 §10.4](282-agent-lessons-combat.md)）。

### 7.6 找出哪個 commit 弄壞測試

- 失敗的任務測試會跑滿 30,000 步，一次好幾分鐘，正常時 153 步就結束。先寫一支小程式，把步數上限改成正常值的兩三倍，一個 commit 幾秒就有答案。
- 用 `git worktree add --detach` 開一個只拿來檢查的目錄，自己的分支可以繼續改。在同一個目錄邊測邊改，那次的結果不能用。

### 7.7 合併兩邊都改過的模擬世界

- `mock_town.py` 一邊改成一張表，另一邊把每一種拒絕換了文字，衝突有兩百多行，只看差異很難確定一種都沒漏。
- 正確做法：用同一個亂數種子對兩個版本下同樣的操作，對的錯的都有，比對每次的答案和之後的整個狀態。那次跑了 3,000 個世界、75,000 次操作，完全一樣。
- `test_refusals.py` 靠函式名稱（`refuse`、`_why_…`）找拒絕的理由。改了名字，它不會失敗，只會少看一些。
