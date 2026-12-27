# 手動量測

這裡的程式要開真的遊戲、連測試 server，所以 pytest 不會跑到。一次約 15 分鐘，跑的時候不要動它開的遊戲視窗。

| 檔案 | 用途 |
| --- | --- |
| `measure.py` | 量 [266 §12](../../../docs/2-dev/26-agent/266-plugin-ipc-protocol.md) 的效能目標：IPC 來回、快照成本、影格時間、CPU 與記憶體 |
| `measured_agent.py` | `measure.py` 用的 ro-agent：多記每次 IPC 來回花多久，每 0.1 秒另外問一次 `profile.status` |

## 一個指令重跑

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
