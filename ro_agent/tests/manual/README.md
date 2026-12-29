# 手動執行的測試工具

pytest 不會跑這裡的程式。`same_decisions.py`、`same_bags.py` 和 `ui_gallery.py` 只用假資料，隨時可以跑。`measure.py` 要開真的遊戲、連測試 server，一次約 15 分鐘，跑的時候不要動它開的遊戲視窗。

| 檔案 | 用途 |
| --- | --- |
| `same_decisions.py` | 重構時用：舊版和新版玩同一批假世界，印出第一個不同的決定 |
| `same_bags.py` | 改到「賣、存、留」時用：舊版和新版看同一批假背包，印出去處或說明不同的東西 |
| `ui_gallery.py` | 改到畫面時用：把主控台每一頁、開始選單和遊戲內面板存成圖片 |
| `measure.py` | 量 [266 §12](../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md) 的效能目標：IPC 來回、快照成本、影格時間、CPU 與記憶體 |
| `measured_agent.py` | `measure.py` 用的 ro-agent：多記每次 IPC 來回花多久，每 0.1 秒另外問一次 `profile.status` |

## 改完之後，決定還是一樣嗎

在自己的 worktree 的 `ro_agent/` 裡執行：

```bash
python tests/manual/same_decisions.py --against HEAD~1
```

- 舊版是 `--against` 指定的 commit，不寫就是 `HEAD`，也就是比還沒 commit 的修改。新版是執行指令的那個 worktree 現在的檔案。
- 平常跑 28 個快的世界，約一分鐘。`--all` 加上所有轉職任務，每個世界也玩比較久。只想看幾個就把名稱寫在後面，例如 `same_decisions.py band job-knight`。
- 比的是每一輪的理由、操作、參數、略過的項目、停下的原因、送出後的結果，還有主控台「這一趟」的內容。
- 結束代碼 0 是全部相同；1 是有差別，會印出第一個不同的那一輪、舊版和新版各寫了什麼，不同的欄位前面有 `≠`；2 是有世界沒比到。
- 找到差別就停。要看完其他世界加 `--go-on`。
- 自己改了假世界（`sources/mock*.py` 或測試的輔助程式）時，加 `--worlds-from-here`，讓舊版也用新的假世界。
- 舊版解在暫存資料夾（環境變數 `S`，沒有就用系統的），結束時刪掉，不會動到倉庫。好幾個人可以同時跑。

它只看得到這些世界剛好走到的地方，所以原本的測試也要過。比對的結果不存進倉庫，不然每次刻意改行為都要更新一次。

## 改完之後，賣的還是同樣的東西嗎

東西賣錯了拿不回來，`same_decisions.py` 又只看得到假世界裡剛好撿到的幾種東西。改到 `behavior/town/goods.py`、`storing.py` 或 `items` 的設定時，再跑這個：

```bash
python tests/manual/same_bags.py --against HEAD~1
```

- 背包用抽的：隨附的方案、二十幾種玩家可能寫的 `items`、每一個轉職任務各抽 20 包，一共約 5,000 個背包、10 萬樣東西，要六、七分鐘。電腦忙的時候先用 `--rounds 3`。
- 抽的內容包括各種裝備和道具，精煉、插卡、綁定、鎖定、損壞、沒鑑定的狀態，職業、等級、Zeny、負重，倉庫裡有什麼，這一趟做到哪裡，以及轉職、技能和伊甸園任務做到哪一步。
- 比的是每樣東西賣幾個、存幾個、畫面上寫的去處和理由，還有會從倉庫領出什麼來賣。去處不同和只有理由不同會分開印。
- 結束代碼 0 是完全相同，1 是有差別，2 是沒有比到。
- `--seed 2` 換一批背包，`--most 50` 多印幾處。

## 畫面變成什麼樣子

```bash
python tests/manual/ui_gallery.py 輸出資料夾 --size 140x46
```

- 每個畫面存成一個 SVG。電腦有 Edge 或 Chrome 時再轉一張 PNG。
- 內容是假的，不會連遊戲。包括設定寫錯、要你處理、暫停、等你允許這些平常不容易碰到的狀況。
- `--size 78x30` 看窄的視窗，`--only 總覽` 只做名稱裡有「總覽」的。
- `docs/images/agent_*.png` 就是用它做的。畫面大改之後，挑對應的幾張換掉。
- 加上 `--replay 錄製檔 --steps 1500`，就拿實機跑過的錄製檔放進主控台，存下第 1500 步時的五頁。假資料的長度和用詞都太整齊，斷行、空白列、沒有名字的東西要用錄製檔才看得到。改過說明文字之後，舊錄製檔會寫「重播不一致」，不影響看畫面。

## 量效能：一個指令重跑

先建置 `ro_client` 並打包外掛（`dist/` 裡要有 `ro_client.exe` 和 `plugins/ro-agent`），測試 server 要開著。以下在 `ro_agent/` 裡用 Git Bash 執行：

```bash
RO_MEASURE_PASSWORD=測試帳號的密碼 uv run --with psutil python tests/manual/measure.py \
  --server-info 測試server的mcp.json --user 測試帳號 --character 角色名稱 \
  --work-dir 有assets的資料夾 --out 輸出資料夾
```

電腦空下來的時候跑，數字才有代表性。開始前的 CPU 和顯示卡用量，以及當時有幾個 client、編譯器在跑，都會寫進結果。

- 不想碰遊戲，只量連線本身：加 `--bare-only`，幾秒就好。
- 別的程式也在跑時：用 `--rounds 3 --seconds 60`，讓四個案例輪流跑，比較不會剛好只有一個案例碰上尖峰。
- 只跑一部分：`--cases off observe`。

程式會用 server 的 MCP 把角色傳送到 `ordeal_1-2`，再召喚 40 隻不會動、不會還手的木人。量完木人會留在那張地圖上，下次直接沿用。請用測試 server 和測試帳號。設定存在 `--out` 底下，不會動到你自己的遊戲設定。

## 四個案例

| 案例 | 外掛 | 角色 |
| --- | --- | --- |
| `off` | `--no-plugins` | 站著 |
| `off-fight` | `--no-plugins` | 打木人 |
| `observe` | 連著，只觀察 | 站著 |
| `active` | 自動操作 | 打木人 |

加 `--cases off observe observe-closed` 可以多量一種：`observe-closed` 和 `observe` 一樣，但關掉遊戲裡的 RO Agent 視窗，用來分開「外掛本身」和「多畫一個視窗」。

外掛的成本要看 `observe` 減 `off`，以及 `active` 減 `off-fight`。

## 看結果

`result.md` 是表格，`result.json` 是全部數字，`案例-輪次.png` 是量完時的畫面。先看圖，確認四個案例的視角和怪物數量一樣，再比數字。

- 「不含等螢幕」是這一格真正在算的時間。畫面有垂直同步時，影格時間會剛好等於螢幕更新的間隔，所以要看這一欄才知道還剩多少餘裕。
- 「同左 p25」是比較不受干擾的那四分之一影格。別的程式也在用顯示卡時，上傳貼圖會卡住，影格時間會從十幾 ms 跳到四十 ms，這時比較各案例要看這一欄。
- 「外掛宿主」是遊戲為了外掛多做的事，包含回答快照。
- 「來回（probe）」含等下一格的時間：遊戲每格只回答一次外掛，所以大約是一格。連線本身的時間看最後一行。

每格的原始資料在 `案例-輪次-frames.csv`，欄位見 [108](../../../docs/1-guide/108-command-line-reference.md) 的 `--frame-log`。
