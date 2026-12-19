# 316 地圖環境音與 RSM2 貼圖捲動

分支 `feature/ambient-uv`，2026-12-08。補上兩個原本缺少的功能：RSW 的環境音物件，以及 RSM 2.3 模型的 UV 軌道動畫（瀑布、熔岩、噴泉這類會流動的貼圖）。

## 1. 地圖環境音

### 1.1 原本的狀況

`ro_core/src/rsw.cpp`（約 126 行）已經讀出 RSW 第 3 類物件 `ro::SceneSound`：檔名、位置、音量、範圍框的寬高、可聽距離、循環秒數（RSW 2.0 以後才有循環）。但 `ro_client` 沒有任何地方播放 `scene.sounds`，所以地圖一直沒有環境音。

### 1.2 做法

純邏輯放在 `ro_client/src/audio/ambient_sound.{hpp,cpp}`（`AmbientSounds`），不依賴 GL 和 SDL，可以直接寫單元測試。規則移植自 rustnarok-client `src/ambient.rs` 及其呼叫端 `src/tick.rs`（約 59 行），授權為 MIT OR Apache-2.0，程式中有註明出處：

| 項目 | 規則 |
| --- | --- |
| 位置 | RSW 的 x、z 加上半張地圖的寬高（世界單位），跟 `map_effects.cpp` 擺放 RSW 特效物件的方式一樣 |
| 距離 | 從主角到音源範圍框（寬 × 高）上最近的一點；主角在框內時距離為 0 |
| 音量 | 距離在 `trunc(range / 6)` 以內為 1；超過時為 `trunc(range / 6) / 距離`；達到 `range` 以後為 0。最後再乘上音源本身的音量 |
| 不播的情況 | 框寬為 0 的音源不播；距離超過 `range + 75` 的音源不播，計時也停住 |
| 靜音播放 | 距離在 `range` 到 `range + 75` 之間時算一次「靜音播放」，只重新開始計時，不送到音效裝置 |
| 循環 | 第一次立刻播，之後每次要距離上次超過 `cycle` 秒才播；RSW 2.0 以前沒有循環欄位，用 4 秒（rustnarok `src/map.rs` 讀檔處） |
| 換地圖 | 場景或地圖名稱改變時，丟掉所有音源，並對舊地圖播過的檔案呼叫 `Audio::stop` |
| 檔名 | RSW 存的是 CP949，用 `ro::decode_legacy_path` 轉成 UTF-8，再交給 `Audio` 讀 `data/wav/{檔名}` |

接進每格畫面更新的程式只有一小段，在 `ro_client/src/render/render_effects.cpp` 播放其他音效之後、`audio.update()` 之前。播放走 `Audio::play_result`，所以設定視窗的音效開關與音量都會套用：音效關閉時主音量為 0，`play_result` 回傳 `volume_zero`。主角位置用 `hero.x`、`hero.z`。

對照參考實作的差異：

- roBrowserLegacy `src/Renderer/Map/Sounds.js`（GPL，只參考行為）把音源當成一個點，在 `range` 內就播，沒有隨距離變小。這裡照 rustnarok 的範圍框與衰減。
- korangar `korangar-audio/src/lib.rs`（約 468–615 行）用空間音效軌道（最小距離 5、線性衰減），離開範圍就移除軌道；換地圖時 `clear_ambient_sound` 全部清掉。這裡換地圖的處理跟它一樣，但不做立體聲定位。

### 1.3 `--trace` 紀錄

每次開始播放（包括靜音播放）都會印一行：

```
ambient sounds: 25 on prontera
ambient se_prtchbell_03.wav source 0 distance 7.12102 cells volume 0.308944 at 3430 ms [played]
```

`source` 是 `scene.sounds` 的索引，`distance` 以格為單位（5 世界單位一格），`volume` 是乘上主音量之前的值，方括號內是 `Audio::name(PlayResult)`；靜音播放會顯示 `volume_zero`。

## 2. RSM2 貼圖捲動（UV 軌道）

### 2.1 原本的狀況

`ro_core/src/rsm_pose.cpp`（約 217 行）會依時間取樣 UV 關鍵格，放進 `pose.uv`，`ro_core/src/rsm_mesh.cpp`（約 69 行）也把它留在 `ModelNodeMesh::uv`。可是 `ro_client/src/render/map_model_animation.cpp` 上傳頂點時用的是原始 UV，所以瀑布、熔岩這類模型的貼圖不會動。另外，地圖只把有旋轉、位移、縮放關鍵格的模型列為動畫模型，只有 UV 軌道的模型根本不會重新取樣。

### 2.2 做法

- `ro::ModelTriangle` 新增 `material`，記錄這個面在節點內的材質編號（`RsmFace::material`）。UV 軌道是用這個編號指定材質，不是用全域貼圖編號。
- 新函式 `ro::apply_uv_tracks(texcoord, material, uv)`（`ro_core/include/ro/rsm_mesh.hpp`）照檔案順序套用同一材質的每條軌道。移植自 rustnarok-client `src/model.rs` 的 `moved_uv` 與 `collect`（約 623 行）：

| 類型 | 作用 |
| --- | --- |
| 0 | u 加上數值 |
| 1 | v 加上數值（最常見，往下流） |
| 2 | u 乘上數值 |
| 3 | v 乘上數值 |
| 4 | 以貼圖中心 (0.5, 0.5) 為軸旋轉，數值是弧度 |
| 其他 | 不變 |

- `map_model_animation.cpp` 的 `build_model` 把每個三角形和所屬節點一起排序，上傳頂點時套用該節點的取樣值。地圖剛載入時在時間 0 建一次網格，也走同一段程式。
- `map_renderer.cpp` 判斷動畫模型時，有 `uv_tracks` 的節點也算（rustnarok `Tracks::moves` 的 `|| !self.uv.is_empty()`），所以這些模型會按 `1000 / (fps / 1.14)` 毫秒重新取樣。
- 模型貼圖本來就是 `GL_REPEAT`（`map_renderer.cpp` 的 `upload_texture`），捲出 0..1 之外會自動重複。

推論：旋轉的軸心目前沒有文件可以確認。korangar `ragnarok-formats/src/model.rs` 的 `TextureOperation` 註解寫的是繞 (0, 0) 旋轉，rustnarok 則繞中心旋轉，這裡照 rustnarok。twRO 資料裡用到類型 4 的模型還沒有逐一比對。

## 3. 找測試地圖

新增手動工具 `ro_core/tests/manual_map_media_scan.cpp`（`ro_map_media_scan`，跟 `ro_map_survey` 一樣，要設定 `-DRO_BUILD_MAP_SURVEY=ON` 才會建置，不列入 CTest）：

```sh
ro_map_media_scan assets/twro           # 列出有環境音和有 UV 軌道模型的地圖
ro_map_media_scan assets/twro prontera  # 列出這張地圖的音源與 UV 模型所在的格子
```

在 twRO 的 GRF 裡掃到：533 張地圖有環境音，70 張地圖擺了有 UV 軌道的 RSM2 模型，例如 `ba_go`（`ilusion/waterfall_s_01.rsm2`、`waterfall_s_02.rsm2`）、`ba_bath`（溫泉，17 種模型）、`1@f_lake` 與 `bl_lava`（`graywolf/lava_s_*.rsm2`）。prontera 有 25 個音源，第一個是教堂鐘聲 `se_prtchbell_03.wav`，位在 250,330，範圍框 50 × 45，可聽距離 70。

## 4. 測試

- `ro_ambient_sound_test`（`ro_client/tests/ambient_sound_test.cpp`）：範圍框最近點（框內、旁邊、角落外）、音量衰減的各個邊界（1/6 範圍、`range` 剛好為 0）、放置位置與沒有循環時的 4 秒、第一次立刻播、循環剛好等於 `cycle` 時不播、超過才播、`range + 75` 剛好還算（靜音）、超過就不播且停住計時、靜音播放會重新計時、框內音量全開、換地圖時回傳要停止的檔案、新地圖立刻播、同一個場景換名稱也重來、空地圖。數值沿用 rustnarok 測試裡的鐘聲例子。
- `ro_rsm_pose_test`（`ro_core/tests/rsm_pose_test.cpp`）新增 `uv_only()`：只有 UV 軌道、兩個材質的模型。材質 0 在第 0 格和第 2.5 格的 v 分別是 1 和 1.25；材質 1 兩個時間都保持原本的 UV；三角形的材質與貼圖編號正確；網格本身仍保留原始 UV。另外逐一檢查五種類型、未知類型與頂點顏色不變。
- 完整建置後 ctest 66/66 通過，`--list-modules --check` 與 `--list-handlers --check` 都通過。

## 5. 離線驗證

都在 `<repo>` 目錄下執行（才找得到 `assets/twro`），截圖與紀錄放在 worktree 的 `shots/`，沒有加進 git。

### 5.1 環境音

```sh
ro_client.exe --map prontera --cell 250,318 --walk-to 250,250 --trace --no-bgm --screenshot ... --screenshot-frame 3000
```

主角從教堂前往南走（`shots/prt_trace.txt`）：

```
ambient se_prtchbell_03.wav source 0 distance 7.1644 cells volume 0.307074 at 24870 ms [played]
ambient se_prtbird_01.wav source 21 distance 19.9261 cells volume 0.112415 at 24870 ms [played]
ambient se_prtbird_01.wav source 24 distance 27.5592 cells volume 0 at 24870 ms [volume_zero]
ambient se_prtbird_01.wav source 21 distance 15.3692 cells volume 0.145746 at 28901 ms [played]
ambient se_prtbird_01.wav source 24 distance 18.7842 cells volume 0.119249 at 28901 ms [throttled_same]
ambient se_prtbird_01.wav source 24 distance 32.6392 cells volume 0 at 33126 ms [volume_zero]
```

鐘聲在 24870 ms 播了一次；4 秒後主角已經離開 70 + 75 單位（29 格）以外，鐘聲就不再播。音源 24 一開始在範圍外，只算靜音播放（`volume_zero`）；走近後進入範圍，音量 0.12；走遠後又變回靜音。

反方向從 250,280 走到 250,318（`shots/prt_trace_in.txt`）：鐘聲在 5426 ms 時距離 29.0 格，算靜音播放；9434 ms 進入範圍，音量 0.31。之後每約 4.0 秒播一次（9434、13461、17481、21486……ms）。

同一個檔案的兩個音源在同一格畫面到期時，第二個會被 `Audio` 的「同一音效 100 ms 內只播一次」擋下，顯示 `throttled_same`。

### 5.2 貼圖捲動

```sh
ro_client.exe --map ba_go --cell 63,84 --map-time 0|1500 --no-hud --no-labels --no-bgm --mute --screenshot ...
```

用 main 的 exe（改之前）和本分支的 exe（改之後），各在地圖時間 0 和 1500 ms 拍一張：`shots/ba_go_before_{0,1500}.png`、`shots/ba_go_after_{0,1500}.png`。`shots/ba_go_waterfall_compare.png` 是瀑布區域（x 380–1100、y 0–400）的四格對照，上排是改之前，下排是改之後。

- 改之前，兩個時間的瀑布水流完全一樣；畫面差異只來自底下地面的水面動畫（差異超過 40 的像素有 4,124 個）。
- 改之後，三道水流的白色紋路在兩個時間明顯不同（21,203 個像素），貼圖沒有破圖或錯位。

## 6. 還沒做的

- 環境音沒有左右聲道定位，也沒有像 korangar 那樣，離開範圍時切斷正在播的聲音；目前只有換地圖時才停止。
- 同一個檔案的多個音源同時到期時，只有第一個會播（受 `Audio` 的節流限制）。原版 client 怎麼處理還沒查證。
- 音源跟著主角位置計算，不跟著鏡頭位置。
- 旋轉類型（4）的軸心見 2.2 的推論，還沒有用實際模型確認。
- 只做了離線檢查，還沒有連線實測。
