# 背景音樂（BGM）交接

分支 `feature/ro-client-bgm`。ro_client 進地圖時會播該地圖的背景音樂並循環，換地圖時換曲，同一首不會重播。

## 做了什麼

- `ro_core/include/ro/mp3_table.hpp`、`ro_core/src/mp3_table.cpp`：解析 `data/mp3nametable.txt`，並把表裡的值轉成要播的檔名。
- `ro_client/src/audio/bgm.hpp`、`ro_client/src/audio/bgm.cpp`：`Bgm` 類別。dr_mp3 在背景執行緒解碼，把 PCM 放進 SDL audio stream，綁在音效模組已經開好的裝置上（`Audio::device()`）。
- `ro_client/src/audio/audio.hpp`：只加了 `device()` 這個存取函式，效果音的行為沒動。
- `ro_client/src/app/main.cpp` 的接點：`make_bgm()`（找 BGM 資料夾、從 GRF 讀對應表）、兩個新選項、主迴圈每格呼叫 `bgm->enter_map(world.name)` 和 `bgm->update()`，迴圈結束後馬上 `bgm.reset()`。
- `ro_client/CMakeLists.txt`：用 FetchContent 抓 dr_libs，固定在 `aec2dd20667f54acfdb66031217df6d240f56c52`（tag `mp3-0.7.4`）。另外加了手動測試程式 `ro_bgm_probe`（只在 `BUILD_TESTING` 時建，不進 CTest）。
- `ro_core/tests/mp3_table_test.cpp`：對應表解析的單元測試，CTest 名稱 `ro_mp3_table`。

## 對照 roBrowserLegacy

| 行為 | 出處 | 這裡的做法 |
| :-- | :-- | :-- |
| 讀表 | `upstream/roBrowserLegacy/src/DB/Bootstrap/DBLoadPlan.js` 用 `loadTable('data/mp3nametable.txt', '#', 2, ...)` | 同樣的切法 |
| 表格切法 | `upstream/roBrowserLegacy/src/DB/Loaders/TableLoader.js`：`('\n' + data).replace(/\n(\/\/[^\n]+)/g, '')` 去掉註解行，整份以 `#` 切開，兩個一組，各自 trim；一組要等下一組開始才會送出，所以最後一組若沒有結尾 `#` 會被丟掉 | `ro::parse_mp3_name_table` 照做，連「最後一組被丟掉」也照做 |
| 重複的 key | `upstream/roBrowserLegacy/src/DB/Map/MapDatabase.js` `setLegacyMapMusic`：後寫的蓋掉先寫的 | 同 |
| 選曲 | `upstream/roBrowserLegacy/src/Renderer/MapRenderer.js` `onMapComplete`：`BGM.play((mapInfo && mapInfo.mp3) \|\| '01.mp3')`，key 是 `地圖名.rsw` | `ro::map_bgm_file`；沒有對應或值是空字串時播 `01.mp3` |
| 檔名 | `upstream/roBrowserLegacy/src/Audio/BGM.js` `play`：值裡有 `bgm`（不分大小寫）就取第一個 `\w+\.mp3`（`bgm\\08.mp3` → `08.mp3`），沒有符合的就不播 | `ro::bgm_file_name` |
| 同一首不重播 | `BGM.js` `play`：檔名相同且沒暫停就直接 return | `Bgm::play` |
| 循環 | `BGM.js` `init`：`audio.loop = true` | 解碼到檔尾就 `drmp3_seek_to_pcm_frame(0)` |
| 續播位置 | `BGM.js` `cache`：換曲前記下舊曲與時間，載入時若檔名與 cache 相同就從那個時間開始 | 以 PCM frame 記錄。照 JS 的邏輯，A→B→A 不會續播（第二次 play 時 cache 已經換成 B），只有 stop 之後再 play 同一首才會續播 |
| 音量 | `upstream/roBrowserLegacy/src/Preferences/Audio.js`：`BGM.volume` 預設 0.5 | stream gain 0.5 |

`NPC.js` 的 `onBGM`（`ZC_PLAY_NPC_BGM`，NPC 指定的背景音樂）屬於連線部分，這次沒接。`Bgm::play(檔名)` 已經可以直接拿來用。

## 選項

- `--bgm-dir DIR`：放 `NN.mp3` 的資料夾。沒給時，若 `C:/Program Files (x86)/Gravity/RagnarokOnline/BGM` 存在就用它；兩者都沒有就只在 trace 印出要播什麼。
- `--no-bgm`：完全不建立 BGM。
- `--mute`（原有）：沒有音效裝置，BGM 也不出聲，但 trace 照樣印出選到的檔案，結尾標 `(no device)`。
- `--trace` 會印出這幾行：
  - `bgm table: N maps, folder ...`
  - `bgm map MAP -> NN.mp3`
  - `bgm play 完整路徑`
  - 解碼開始時的 `bgm NN.mp3: 22050 Hz, 2 channels, N bytes`
  - 結束時的 `bgm stopped, N decoder threads joined`
  - 找不到檔案時的 `bgm NN.mp3 missing: 路徑`

MP3 不複製進 repo，直接讀安裝目錄。

## 執行緒與結束流程

- 每首曲子一條工作執行緒：讀檔、`drmp3_init_memory`、建立並綁定 stream，然後讓 stream 保持約 1 秒的資料，滿了就 `SDL_Delay(20)`。換地圖時主執行緒只設停止旗標，把舊的 track 移到 `retiring_`，不等它，所以切地圖不會卡畫面。`update()` 每格回收已經結束的執行緒。
- 工作執行緒看到停止旗標後最多約 20 ms 就會 `SDL_DestroyAudioStream`（同時解除綁定、聲音停止），然後 return。沒有 detach 任何執行緒。
- 結束順序：主迴圈結束（關視窗的 `SDL_EVENT_QUIT`、Escape、`--screenshot-frame`）→ `bgm.reset()` 設停止旗標並 join 所有解碼執行緒 → 區塊結束時 `Audio` 解構，銷毀效果音 stream、`SDL_CloseAudioDevice` → `SDL_Quit` → `main` return。`bgm` 宣告在 `audio` 之後，例外造成的 stack unwinding 也是先拆 BGM、再關裝置。

## 怎麼測

```
ctest --test-dir build -C Release                       # 含 ro_mp3_table
./build/ro_client/Release/ro_client.exe --map prontera --trace --screenshot x.bmp --screenshot-frame 300
./build/ro_client/Release/ro_bgm_probe.exe assets/twro/data.grf "C:/Program Files (x86)/Gravity/RagnarokOnline/BGM" prontera:2 prt_in:2 prt_fild08:2 prt_fild01:2 prontera:1 nosuchmap:1
```

`ro_bgm_probe` 不開視窗，依序「進入」各地圖，印出 trace 和播放進度（frame），可以看到選曲、換曲、同曲不重播與循環。

## 實測結果（2026-12-05）

- 建置成功，`ctest` 12/12 通過（含新的 `ro_mp3_table`）。
- 對應表：GRF 讀到 1244 張地圖。用 `ro_grf_tool extract assets/twro/data.grf data/mp3nametable.txt` 取出原檔對照：`prontera.rsw#bgm\\08.mp3#`、`prt_fild08.rsw#bgm\\12.mp3#`、`geffen.rsw#bgm\\13.mp3#`、`prt_in.rsw#bgm\\08.mp3#`、`prt_fild01.rsw#bgm\\12.mp3#`。
- ro_client 離線 trace：
  - `--map prontera`：`audio device open`、`bgm map prontera -> 08.mp3`、`bgm 08.mp3: 22050 Hz, 2 channels, 2740224 bytes`
  - `--map prt_fild08`：`-> 12.mp3`
  - `--map geffen`：`-> 13.mp3`
  - 三張都和原檔一致。
- `ro_bgm_probe` 換曲測試：

  ```
  bgm map prontera -> 08.mp3 / bgm play .../08.mp3 / enter prontera took 1 ms / after 2 s: 08.mp3 at frame 43880
  bgm map prt_in -> 08.mp3 / enter prt_in took 0 ms / after 2 s: 08.mp3 at frame 87980      ← 同一首，沒重播，位置繼續往前
  bgm map prt_fild08 -> 12.mp3 / bgm play .../12.mp3 / after 2 s: 12.mp3 at frame 43659
  bgm map prt_fild01 -> 12.mp3 / after 2 s: 12.mp3 at frame 88200                            ← 同上
  bgm map nosuchmap -> 01.mp3 / bgm play .../01.mp3                                          ← 表裡沒有，播 01.mp3
  ```

  `enter_map` 每次在 0–1 ms 內返回，解碼都在背景執行緒。
- 循環：`nosuchmap:110` 播 110 秒後位置是 frame 788553（約 35.8 秒），代表 01.mp3（約 74 秒）播完後從頭再播了一次。
- 選項：
  - `--mute`：`audio no device` 與 `bgm play .../08.mp3 (no device)`
  - `--no-bgm`：沒有任何 bgm 行
  - `--bgm-dir 不存在的資料夾`：`bgm 08.mp3 missing: .../08.mp3`
- 結束時音樂停止、行程結束（PowerShell 腳本用 `Start-Process` 啟動，再輪詢 log 與 `Get-Process`）：
  - `--screenshot-frame 300`（prontera）：出現 `bgm stopped, 1 decoder threads joined` 之後約 0.16 秒行程結束，exit code 0；1 秒後 `Get-Process -Id` 已找不到。
  - 關視窗（prt_fild08，音樂開始 3 秒後 `taskkill /PID`，不加 `/F`，送 WM_CLOSE → `SDL_EVENT_QUIT`）：送出後 0.24 秒內出現 `bgm stopped`，0.42 秒時行程結束，exit code 0；1 秒後已找不到。
- 效果音模組只加了 `device()`，其餘沒動。離線模式不會觸發效果音，這次沒有用連線重測效果音。

## 還沒做

- `ZC_PLAY_NPC_BGM`（NPC 指定 BGM，`upstream/roBrowserLegacy/src/Engine/MapEngine/NPC.js` `onBGM`）沒接，屬於連線範圍。
- 登入／選角畫面的 `01.mp3`（`LoginEngine.js`、`CharEngine.js`）沒做，ro_client 目前沒有這些畫面。
- 沒有遊戲內的 BGM 開關或音量設定（`/bgm` 指令、`Preferences`）。
- 合併時注意：共同建置指令用 `FETCHCONTENT_FULLY_DISCONNECTED=ON`，主 checkout 第一次 configure 要加 `-DFETCHCONTENT_FULLY_DISCONNECTED=OFF` 讓它下載 dr_libs 一次，或加 `-DFETCHCONTENT_SOURCE_DIR_DR_LIBS=<worktree>/build/_deps/dr_libs-src`。
