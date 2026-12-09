# HD 材質包：全部地圖建置與抽查報告

> 2026-12-09，分支 `feat/grf-pack`（這份報告寫完時共 15 個 commit，尚未合併、未 push、未跑 CI；之後的修正見 [§11](#11-修正紀錄)；2026-12-09 又處理細線描邊和地面水彩感，包重做一次，見 [§11.6](#116-第-7-項細線和樹葉描邊)–[§11.8](#118-重做材質包與檢查)）。給使用者判斷兩件事：要不要先把分支的 build 和材質包裝進 `dist/`，以及要不要合併進 `main`。

## 1. 目的

第三步只做了普隆德拉。這次把 1077 張地圖用到的材質全部放大，打成一個包，再挑高低差最大的幾張地圖逐張比對開／關，看看坡面、懸崖、洞窟、鏤空物件在 HD 下有沒有新問題，並量載入時間和記憶體。

## 2. 用了什麼

工具、模型和授權都沿用第三步，選擇理由見 [HD 材質包 §第三步](hd-texture-pack.md#第三步普隆德拉試做完成)：

- 放大：spandrel 0.4.2（MIT）＋ PyTorch 2.11.0+cu128，模型 `4x-PBRify_RPLKSRd_V3`（CC0-1.0）。
- WebP 解碼：libwebp v1.6.0（BSD-3-Clause），`ro_core/CMakeLists.txt` 以 FetchContent 抓取。
- 管線：`tools/hd/build_hd_pack.py`，預設 `--max-side 2048 --budget-mb 1024`，WebP quality 90。
- 包和放大後的圖都是 Gravity 素材的衍生物，只放本機，不進 Git、不放進 `dist/` 的發布包、不分享（[授權與檔案去向](hd-texture-pack.md#授權與檔案去向)）。

## 3. 建置

```sh
<hd-tools>/venv/Scripts/python.exe -I tools/hd/build_hd_pack.py --all-maps --work <hd-work> \
  --model <hd-tools>/models/4x-PBRify_RPLKSRd_V3.pth --assets <repo>/assets/twro \
  --out <repo>/assets/hd/hd-all.grf --stats …/all.json
```

外面再包一層 `<hd-tools>/run_all.sh`：每 5 秒記一次 `nvidia-smi` 和磁碟剩餘空間，低於 5 GB 就砍掉建置。

### 3.1 工作資料夾搬到另一顆磁碟

第一次試跑到 1,710／10,942 張時，快取已經 511 MB，照這個速度推算，快取會到 2.7–3.4 GB，再加上同樣大小的包，repo 所在的磁碟會降到 5 GB 以下。所以先停掉，把 `work/`（原圖＋快取）搬到另一顆磁碟的 `<hd-work>/`，包照樣寫進 repo 的 `assets/hd/`。

### 3.2 數字

| 項目 | 數值 |
| --- | --- |
| 地圖 | 1077 張（另 4 張缺 GND：`bat_c02`、`bat_c03`、`p_track02`、`schg_que01`） |
| 材質 | 10,942 張（另 3 張在 GRF 裡找不到：`ad/01.bik`、兩張 `유저인터페이스/map/*.bmp`） |
| 4 倍／2 倍／不放大 | 8,944／1,983／15 |
| 原圖像素 → 放大後 | 1,084.9M → 10,866.2M |
| 包 `assets/hd/hd-all.grf` | 2,194,808,615 B（2.04 GiB），10,927 個檔案，0x300，level 0 |
| 總時間 | 2,595 秒（約 43 分鐘）：試跑 572 秒＋正式跑 2,023 秒（後者含列出與解出 26 秒、打包 12.5 秒）。第三步推算約 1.2 小時 |
| GPU 放大累計 | 1,773 秒（正式跑放大 9,066 張；單張最久 4.4 秒，是 1024² 分塊） |
| 顏色校正＋WebP 編碼 | 3,542＋27,808 執行緒秒，22 條執行緒並行 |
| 顯示卡記憶體 | PyTorch 最高配置 1,405 MB；`nvidia-smi` 整張卡從閒置 1,455 MiB 升到最高 5,653 MiB |
| 主記憶體 | Python 行程峰值 working set 4,078 MB |
| 失敗 | 0 張（正式跑回報 10 張，原因和修正見下一節） |
| `ro_grf_tool verify` | `10927 verified, 0 failed` |
| 包的排序 | `assets/hd/` 只剩 `hd-all.grf`。普隆德拉試做包 `prontera-hd.grf` 已刪除（跟 `<hd-tools>/packs/G_final/prontera-hd.grf` 逐位元組相同，還留著） |

每張地圖估計的顯示卡記憶體（寬 × 高 × 倍數² × 4 B × 4/3，推論值）：中位數 268 MB、第 90 百分位 729 MB、最大 1,023 MB，超過 512 MB 的有 211 張。最重的是 `clb_kuma`、`lighthalzen`、`einbroch`（1,023 MB）。

### 3.3 這次找到並修正的問題

| commit | 問題 | 修正 |
| --- | --- | --- |
| `1800f11` | 任一張材質出錯，整個建置就停掉，前面一小時的成果得重跑（工作資料夾不存在時 `map-textures` 也會失敗） | 出錯的那張不放進包、印出 `FAILED`、記在 stats 的 `failed`，其他照做 |
| `13719a7` | ①內容相同的兩個路徑（兩種水面共用影格）快取鍵相同，兩條編碼執行緒同時寫同一個 `.part`，改名時失敗。正式跑的 10 張「失敗」都是這個，包裡其實有它們（另一份寫成功了），但檔案有可能被兩邊同時寫壞，所以刪掉重做。②`plan_scales` 只照大小排序一個 set，同尺寸的材質降級順序取決於 Python 每個行程不同的字串雜湊：同一份資料跑三次，4 倍分別是 8,973、8,958、8,973 張，每次重跑都要重做幾百張 | ①同一輪裡同一個快取檔只做一次（stats `same_as_other`）。②同尺寸再依路徑排序，換三種 `PYTHONHASHSEED` 結果相同。修正後重跑：395 張重做，130 秒 |
| `ff0775e`（已用 `4b85912` 撤回，改由 `8a94162` 重新提交，見 [§11](#11-修正紀錄) 第 5 項） | 25 張 twRO 材質（`desert_weapon02.bmp`、`prt_box.bmp`、`cursed_gate04.bmp` 等）只存 255 個調色盤顏色，卻用到第 255 號。`read_bmp` 直接丟例外，整張材質畫成白色。這是 `main` 原本就有的問題，跟 HD 無關，`veins` 關掉 HD 時就有 `4 textures missing` | 超出調色盤的像素當成不透明黑色，跟 Pillow 讀這些檔的結果一樣（推論：Gravity 原版怎麼讀查不到）。`ro_core/tests/texture_test.cpp` 加了測試，ctest 85／85 通過 |

上面第 3.2 節的「4 倍／2 倍／不放大」和包的大小，都是第三次（修正後）的結果；時間、記憶體是正式跑（第一次完整跑）量的。[HD 材質包 §3](hd-texture-pack.md#3-每張地圖的顯示卡記憶體) 寫的 8,954／1,974／14 是修正前某一次排序的結果。

## 4. 硬碟用量

| 東西 | 位置 | 大小 | 能不能刪 |
| --- | --- | --- | --- |
| 材質包 | `<repo>/assets/hd/hd-all.grf` | 2.19 GB（2026-12-09 換成重做的版本，2.16 GB；舊的搬到 `<hd-work>/hd-all-v1.grf`，見 [§11.8](#118-重做材質包與檢查)） | 要用 HD 就得留。刪掉就回到原本畫面 |
| 快取 | `<hd-work>/cache/` | 2.41 GB（12,231 個檔，包只用到 10,927 個，其餘是排序問題修正前留下的） | 可以刪。包已經含全部內容；刪了以後要改設定重做時，得從頭跑約 43 分鐘 |
| 原圖 | `<hd-work>/orig/` | 1.30 GB | 可以刪。`map-textures --extract` 約 26 秒就能重新解出 |
| 試做包 | `<hd-tools>/packs/` | 319 MB | 可以刪（第三步 A/B 用的） |
| waifu2x A/B | `<hd-tools>/torch_home/` | 610 MB | 可以刪，管線用不到 |
| Python 環境、模型 | `<hd-tools>/venv/`、`models/` | 4.78 GB、306 MB | 還要重建包就留著 |
| 這份報告的圖 | `<hd-tools>/report/` | 312 MB | 看完可以刪 |


## 5. 執行成本

離線（`--map MAP --cell X,Y --no-prefs --map-time 1000 --no-hud --screenshot`，工作目錄 `<repo>`）各跑 3 次，腳本 `<hd-tools>/report/measure_map.ps1`。這時 client 還是 `ff0775e` 之前的版本，所以 `veins` 關掉時有 4 張材質沒畫：

| 地圖 | 啟動到截圖結束（關） | （開） | 行程私有記憶體（關） | （開） | 從包讀的材質 |
| --- | --- | --- | --- | --- | --- |
| `veins` | 2.91–3.10 s | 3.35–3.57 s | 577–580 MB | 1,310–1,322 MB | 194 |
| `louyang` | 2.93–3.07 s | 3.24–3.40 s | 579–586 MB | 1,159–1,171 MB | 193 |

- 載入多 0.3–0.5 秒，跟第三步修正後的普隆德拉相同。
- 行程記憶體多 0.6–0.75 GB。原本推論是 CPU 端還留著解好的圖，量過之後不是：多出來的是 GL 驅動提交（commit）的記憶體，大小跟材質本身差不多，實際常駐的 working set 只多約 40 MB。見 [§11](#11-修正紀錄) 第 4 項。
- 顯示卡記憶體：OpenGL 行程沒辦法單獨量，改量整張卡。`veins` 關掉時比閒置多 162 MiB，開時多 946 MiB；`plan_scales` 對 `veins` 的估計是 917 MB，兩者相近。
- 包有 2.2 GB，但 client 只讀當張地圖用到的檔案，不會整包讀進記憶體。

## 6. 測試地圖

### 6.1 高低差怎麼量

腳本 `<hd-tools>/report/gat_metrics.py`：依 client 的掛載順序（`data0.grf` → `event.grf` → `data.grf`，後者優先）用 `ro_grf_tool extract` 取出每張地圖的 GAT，讀每格四角高度的平均（格式見 `upstream/ragnarokresearchlab.github.io/docs/file-formats/GAT.md`；高度往下為正，這裡反過來），算：

- 高差：可走格高度的第 99 百分位減第 1 百分位。
- 平均落差：相鄰兩格（至少一格可走）高度差的平均。
- 陡坡比例：上述相鄰落差 > 20 的比例（一格寬 5 單位，> 20 約等於 76° 以上的面）。
- 最大落差：全圖相鄰兩格的最大差。

1073 張地圖有算到（可走格少於 100 的略過），全表在 `<hd-tools>/report/gat_metrics.tsv`。`data0.grf` 和 `event.grf` 是 0x102 版（檔名加密），所以沒有在 Python 裡直接讀 GRF。

### 6.2 候選與選擇

| 地圖 | 類型 | 高差 | 平均落差 | 陡坡 % | 最大落差 | 選用 |
| --- | --- | --- | --- | --- | --- | --- |
| `mjolnir_04_1` | 野外（任務版） | 770.6 | 4.09 | 1.34 | 505.6 | 跟 `mjolnir_04` 同一張圖 |
| `mjolnir_04` | 妙勒尼山脈野外 | 571.1 | 3.00 | 0.65 | 485.0 | ✓ 懸崖 |
| `gefenia01` | 地城 | 506.0 | 0.54 | 0.21 | 556.0 | 只有少數大斷崖 |
| `manuk` | 城鎮 | 465.6 | 0.61 | 0.09 | 697.3 | |
| `thor_v02` | 托爾火山 | 447.0 | 1.84 | 0.43 | 497.5 | ✓ 火山 |
| `veins` | 城鎮（峽谷） | 231.6 | 1.15 | 1.00 | 410.0 | ✓ 坡上城鎮 |
| `louyang` | 城鎮 | 183.6 | 0.71 | 1.09 | 427.0 | ✓ 坡上城鎮 |
| `umbala` | 城鎮（樹上） | 177.6 | 1.78 | 1.64 | 199.0 | ✓ 坡上城鎮、繩橋 |
| `payon` | 城鎮 | 159.6 | 0.41 | 0.10 | 160.0 | 坡度小 |
| `lhz_d_n2` | 小房間 | 30.0 | 6.79 | 18.20 | 108.0 | 陡坡比例第一，但可走格只有 392 |
| `1@def03` | 副本 | 76.9 | 10.10 | 8.62 | 155.0 | 可走格太少 |
| `ayo_dun01` | 阿育塔雅地城 | 63.0 | 4.45 | 10.76 | 67.0 | ✓ 階梯落差多的地城 |
| `c_tower3` | 時計塔 | 70.0 | 3.57 | 8.46 | 77.8 | |
| `mjo_dun02` | 妙勒尼礦坑 | 24.2 | 3.55 | 7.79 | 80.0 | ✓ 洞窟、鐵絲網 |
| `cave` | 洞窟 | 61.3 | 3.58 | 7.74 | 80.0 | |
| `eclage` | 城鎮（葉片高台） | 45.9 | 6.70 | 5.93 | 171.7 | ✓ 平均落差最大的城鎮 |
| `hugel`／`alberta`／`ayothaya` | 城鎮 | 84.4／60.0／59.1 | 0.66／0.87／0.55 | 0.29／1.20／0.54 | 190.9／90.0／59.0 | 坡度不夠 |
| `prontera`（對照） | 城鎮 | 1.0 | 0.02 | 0.00 | 34.6 | 第三步已測 |

每張圖的鏡頭位置用 `<hd-tools>/report/steep_spots.py` 挑：可走、周圍至少四成可走、離邊界 20 格以上，21×21 範圍內高差最大的格子。

| 地圖 | 格子 | 21×21 內高差 | 材質（4 倍／2 倍） | 顯示卡記憶體估計（原圖 → HD） |
| --- | --- | --- | --- | --- |
| `mjolnir_04` | 96,267 | 89 | 78（45／33） | 15 → 210 MB |
| `thor_v02` | 158,63 | 126 | 42（8／34） | 6 → 51 MB |
| `ayo_dun01` | 20,28 | 93 | 63（63／0） | 10 → 158 MB |
| `mjo_dun02` | 56,182 | 84 | 98（64／34） | 13 → 166 MB |
| `umbala` | 130,212 | 170 | 177（172／5） | 36 → 566 MB |
| `louyang` | 109,243 | 253 | 225（190／35） | 48 → 729 MB |
| `veins` | 257,219 | 211 | 226（205／21） | 63 → 917 MB |
| `eclage` | 222,244 | 125 | 111（74／37） | 29 → 407 MB |

材質數包含 32 張水面影格（用到時才讀）。顯示卡記憶體沒超標的地圖也有 2 倍材質，因為同一張材質被別張超標的地圖用到時，取最低倍數（[HD 材質包 §3 第 3 點](hd-texture-pack.md#3-每張地圖的顯示卡記憶體)）。

## 7. 每張地圖的結果

每張地圖拍三個鏡頭，開、關各一次：`def`（預設：距離 400、俯角 50°）、`near`（距離 150）、`low`（距離 250、俯角 25°、轉 90°，從低角度看坡面和牆）。

圖都在 repo 外：

- 原始截圖：`<hd-tools>/report/shots/{地圖}_{def,near,low}_{off,on}.bmp`，旁邊的 `.log` 是 client 的 stderr
- 左關右開的並排圖（縮成一半）：`<hd-tools>/report/sbs/{地圖}_{鏡頭}_sbs.png`
- 局部放大：`<hd-tools>/report/crops/*.png`（左關右開）
- 數字：`<hd-tools>/report/compare.tsv`（平均 RGB、平均差、洋紅與偏綠像素數）

| 地圖 | 結果 | 看什麼圖 |
| --- | --- | --- |
| `mjolnir_04` | 好。懸崖岩面在 HD 下紋路清楚、鋸齒少；陡面本來就有的材質拉伸（GND 坡面 UV 拉長）開關兩邊一樣，沒有變糟。地塊之間的接縫兩邊都有，位置相同 | `crops/mjolnir_04_low_cliff.png`、`crops/mjolnir_04_near_c.png`、`sbs/mjolnir_04_low_sbs.png` |
| `thor_v02` | 差別小。34／42 張材質是 2 倍，岩面稍清楚，顏色不變 | `crops/thor_v02_low_face.png`、`sbs/thor_v02_near_sbs.png` |
| `ayo_dun01` | 好。石板和牆的磨損細節比較清楚，火焰（特效，不在包內）不變，階梯邊緣沒有接縫 | `sbs/ayo_dun01_near_sbs.png`、`sbs/ayo_dun01_low_sbs.png` |
| `mjo_dun02` | 好。鐵絲網鏤空完整，網線比原圖細、邊緣乾淨，沒有破洞或洋紅邊；岩壁、木軌清楚 | `crops/mjo_dun02_low_grate.png`、`sbs/mjo_dun02_near_sbs.png` |
| `umbala` | 好。木板紋路、釘子清楚；藤蔓和繩子比原圖細一點；樹葉原圖的黑色描邊在 HD 變淡 | `crops/umbala_near_rope.png`、`crops/umbala_def_rope.png`、`sbs/umbala_near_sbs.png` |
| `louyang` | 好。屋瓦、柳樹清楚，柳葉鏤空正常；從低角度看懸崖岩壁明顯變清楚 | `crops/louyang_def_roof.png`、`crops/louyang_def_willow.png`、`sbs/louyang_low_sbs.png` |
| `veins` | 進步最多。近看峽谷岩壁，原圖糊成一片，HD 看得到岩塊；地面岩紋的對比也比原圖強，畫風稍有改變 | `sbs/veins_near_sbs.png`、`sbs/veins_low_sbs.png`、`sbs/veins_def_sbs.png` |
| `eclage` | 好。葉片地面葉脈清楚，藤蔓欄杆鏤空正常 | `crops/eclage_near_rail.png`、`sbs/eclage_near_sbs.png` |

8 張地圖共通的結果：

- 顏色：24 組畫面的平均 RGB，開關差距都在 1 以內（`compare.tsv`），沒有偏色。
- 洋紅、綠邊：每張圖的洋紅像素都是 0。`mjolnir_04`、`umbala` 的偏綠像素是樹葉本身，開 HD 後反而少一點（葉子比原圖淡一些）。
- 鏤空（樹、欄杆、鐵絲網、繩子）：沒有破洞、沒有變淡到看不見。細線在 HD 下比原圖細一點，原因跟第三步一樣：原圖是低解析度雙線性取樣，把黑邊糊寬了。
- 陡坡和牆面：原圖在陡面上的材質拉伸，HD 沒有變糟，近看反而比較不糊。沒看到第三步那種新的細暗線接縫。
- 缺圖：開 HD 時 8 張地圖都是 `0 textures missing`。關掉時 `veins` 有 4 張，原因是上面 `ff0775e` 修的調色盤問題；修正後重拍關掉的版本，也是 0。
- 閃爍：這次只有靜態截圖和連線走動的截圖，沒有另外量動態。第三步的離線量測沒有看到閃爍。

## 8. 連線走動

rathena 有在跑（`docker compose -f server/docker-compose.yml ps`：`db`、`rathena` 都是 Up）。腳本 `<hd-tools>/report/live_walk.py`，用 `skilltest1`／SkillTest1（char 150008）登入，HD 開（偏好設定不讀，當時預設開，自動找到 `assets/hd/hd-all.grf`）：

| 地圖 | `@warp` 到載入完成 | `state.hd_textures` | 走動 |
| --- | --- | --- | --- |
| `umbala` 130,212 | 1.71 s | `map_uses_pack: true`、`packs: ["hd-all.grf"]`、`textures_from_pack: 145` | 點三次走動，滾輪拉近 6 格再走一次，停在 133,217 |
| `mjolnir_04` 96,267 | 1.41 s | `textures_from_pack: 46` | 同上，停在 104,271 |

截圖在 `<hd-tools>/report/live/`（每張地圖 6 張），四格拼圖是 `crops/live_umbala_grid.png`、`crops/live_mjolnir_04_grid.png`。走動和拉近的畫面沒有缺圖、接縫或鏤空問題。沒有召喚魔物（`mjolnir_04` 的野生魔物照常出現）。

資料庫：開始前角色離線時做快照（`tools/mcp/scenarios/manual_shots_case.py` 的 `snapshot`，包含 `char`、`inventory`、`skill`、`sc_data` 等 18 張表），另外記 `login` 的 `lastlogin`、`logincount`、`last_ip`。登出後角色位置被存成 `mjolnir_04 104 271`，用 `put_back` 還原，再快照一次比對：`restored_equal: true`、`login_restored_equal: true`，角色位置回到 `prontera 156 191`（`live/report.json`）。

## 9. 問題（依嚴重度）

| 等級 | 問題 | 狀態 |
| --- | --- | --- |
| 中 | 管線同尺寸材質的降級順序每次不同，重跑會重做幾百張、包也不一樣 | 已修（`13719a7`） |
| 中 | 管線遇到一張壞圖就整個停掉；共用影格同時寫入，改名失敗 | 已修（`1800f11`、`13719a7`） |
| 中 | `main` 本來就有：25 張調色盤不足的 BMP 整張畫成白色 | 已修（`8a94162`，取代 `ff0775e`）。黑色跟參考 client 用的解碼器一致；Gravity 原版怎麼讀仍查不到 |
| 低 | 鏤空細線（繩子、藤蔓、鐵絲網）在 HD 下比原圖細；樹葉的黑色描邊變淡 | 已處理（`--rim 0.5`）。原因不是 alpha 變細，是原圖邊緣混到黑色的那圈暗邊只剩四分之一寬，見 [§11.6](#116-第-7-項細線和樹葉描邊)。沒有 MSAA 時描邊仍比原圖細 |
| 低 | 地面、岩面的對比和畫風有些改變（`veins` 岩紋更強，第三步看到的石板水彩感也還在） | 地面已處理（改用 DAT2 V1 模型，`--model-ground`），見 [§11.7](#117-第-8-項地面的水彩感)。模型材質（岩壁、建築）維持原本的模型，`veins` 的岩壁跟之前一樣 |
| 低 | 行程記憶體每張地圖多 0.6–0.75 GB，顯示卡最多約 1 GB | 原因查清楚了（GL 驅動的提交記憶體），換地圖時兩張地圖疊在一起的尖峰已修（`ffbf1f3`），見 [§11](#11-修正紀錄)。單張地圖的量是規則如此（`--budget-mb 1024`），顯示卡小的機器要改小預算重做 |
| 低 | 包 2.2 GB，比第三步推算的 1.8 GB 大 | 推算用的是普隆德拉的壓縮率，其他地圖的材質比較難壓 |
| 資訊 | 設定視窗那一列「HD 材質」還沒截圖確認；連線時也沒有轉鏡頭（只有走動和拉近） | 未做 |

## 10. 建議

抽查的 8 張地圖沒有會擋住使用的畫面問題。代價是記憶體和畫風改變，兩者都能用開關或預算調整。下面三個選項由使用者決定：

> 2026-12-09 更新：(b) 裡的細線描邊和地面水彩感已經處理，`assets/hd/hd-all.grf` 換成重做的包（[§11.6](#116-第-7-項細線和樹葉描邊)–[§11.8](#118-重做材質包與檢查)）。舊包留在 `<hd-work>/hd-all-v1.grf`（2.19 GB），要不要刪由使用者決定。分支已 push，CI 結果這次沒有等。(b) 剩下設定視窗截圖和連線轉鏡頭。下面的 (a)、(c) 原文保留，數字是寫報告當時的。

**(a) 現在就把分支的 build 裝進 `dist/`，包留在 `assets/hd/`**

- 好處：馬上能玩到 HD。包已經在 `<repo>/assets/hd/`，`dist/ro_client.exe` 往上一層就找得到，不必搬。
- 風險：（2026-12-09 已改成預設關，`055fff7`，下面這段是改之前的情況）`Client.hdTextures` 預設是開。之後用 `dist/` 跑的技能測試、MCP 截圖、自動化，都會自動套用 HD：每張地圖載入多約 0.4 秒、記憶體多 0.6–0.75 GB，截圖也跟以前的基準不同。要關可以用 `--hd-pack off`、偏好設定 `Client.hdTextures=false`，或把 `hd-all.grf` 移出 `assets/hd/`。`dist/` 會變成「還沒合併的分支」的 build，跟 `main` 不一致。分支還沒跑 CI。

**(b) 先處理第 9 節的低等級問題再決定**

- 可以做的：~~細線膨脹、地面換顏色校正半徑或模型~~（2026-12-09 做完，見 [§11.6](#116-第-7-項細線和樹葉描邊)–[§11.8](#118-重做材質包與檢查)）、設定視窗截圖、連線轉鏡頭。每改一次管線設定就要重跑：快取鍵變了，大約 43 分鐘，硬碟另外需要約 2.4 GB（快取在 C:）。
- 風險：只會延後安裝和合併，這幾項都不影響正確性。

**(c) 合併進 `main`**

- 會帶進 `main` 的東西：`ro_core` 的 GRF 寫入、WebP 解碼、HD 材質層、client 的載入與開關、`ro_grf_tool pack`／`map-textures`、`tools/hd/build_hd_pack.py`，以及上面三個修正（含 `main` 本來就有的調色盤問題）。共 15 個 commit、37 個檔案。
- 風險：
  - `ro_core` 多了 libwebp 的 FetchContent（GitHub，釘在 v1.6.0 commit）。每個新的 build 資料夾在 configure 時都要連網下載，CI 三個系統也一樣。不想要的話可以用 `-DRO_WITH_WEBP=OFF`。
  - 這個分支還沒跑過 CI（`.github/workflows/ro-core.yml`、`ro-client.yml`），本機只有 Windows MSVC：ctest 85／85、`--list-modules --check`、`--list-handlers --check` 都通過。
  - 沒有材質包時行為跟 `main` 相同（第三步逐像素比過），所以合併本身不會改變沒有 `assets/hd/` 的人看到的畫面。唯一例外是 `8a94162`（原 `ff0775e`）：那 25 張原本是白色的材質會變成正常顯示。
  - 包本身不會進 Git，也不能進。合併後 repo 只有工具和程式碼；包是 Gravity 素材的衍生物，每台機器要自己跑 `build_hd_pack.py`，需要 NVIDIA GPU、Python 環境和模型（[工具使用說明 §6.4](../guides/12-tools-usage.md#64-toolshdbuild_hd_packpy用-ai-放大做-hd-材質包)）。

合併前建議依 `ro-review` 的規則再審一次分支，並 push 跑一次 CI。

## 11. 修正紀錄

2026-12-09 使用者看完這份報告後，同意先修下面四項，照 1、4、5、6 的順序各做一個 commit。圖和量測腳本放在 repo 外的 `<hd-tools>/report/fix2/`（下面簡寫成 `…/fix2/`）。離線截圖都用 `--no-prefs --map-time 1000 --no-hud`，工作目錄 `<repo>`，材質包是 `assets/hd/hd-all.grf`。

| 項目 | 狀態 | commit |
| --- | --- | --- |
| 1. 材質包預設關 | 完成 | `055fff7` |
| 4. 開材質包後的行程記憶體 | 完成（原因查清楚，換地圖的尖峰已修） | `ffbf1f3` |
| 5. 調色盤不足的 BMP（白色材質） | 完成，可以單獨 cherry-pick 到 `main` | `4b85912`（撤回 `ff0775e`）、`8a94162` |
| 6. 沒有 MSAA 時的 mipmap 門檻 | 完成 | `71fa154` |
| 7. 細線和樹葉描邊（2026-12-09 第二批） | 完成，`--rim 0.5` | `5f2ec68` |
| 8. 地面水彩感（同上） | 完成，地面改用 DAT2 V1 | `5f2ec68` |

### 11.1 第 1 項：材質包預設關

- 修改：`Client.hdTextures` 預設改成 `false`（`ro_client/src/app/hd_pack.cpp` 的 `Layer::on`、`client_run.cpp` 先讀偏好設定時的預設值、`ClientSettings::hd_textures`）。只有在設定視窗把「HD 材質」切成開，或啟動時加 `--hd-pack on`，才會用材質包。
- 測試：`ro_client/tests/preferences_test.cpp` 改成檢查預設關、檔案寫 `true` 會開、寫 `false` 會關、給了 `--hd-pack` 時不寫回。
- 文件：`hd-texture-pack.md` 開關表、`docs/guides/30-user-manual.md` 設定表、`docs/guides/12-tools-usage.md` §6.2、`ro-client-features/mcp-control.md` 的 `hd_textures.enabled`。
- 驗證：`assets/hd/` 裡有 `hd-all.grf`，不加 `--hd-pack`，用 `--no-prefs` 拍 `prontera` 和 `veins` 預設鏡頭，跟 `main` 的 `<repo>/build/ro_client/Release/ro_client.exe` 逐像素比對，兩張都是 0 個像素不同。加 `--hd-pack on` 時才有 `218 from the HD pack`（`prontera`）、`194`（`veins`）。對照圖 `…/fix2/prontera_main_branch_on.png`，左到右是 `main`、分支預設、分支 `--hd-pack on`。最後一個 commit 做完後又比了一次，結果相同。

### 11.2 第 4 項：行程記憶體

**原因**：不是 CPU 端留著解好的圖。暫時在 `MapRenderer` 建構時印出 `GetProcessMemoryInfo` 的私有記憶體和 `HeapSummary` 的 CRT heap 用量（量完已拿掉），`veins` 開材質包：

| 時間點 | 私有記憶體 | heap 已配置 | 上傳的材質 |
| --- | --- | --- | --- |
| 預載 HD 材質前 | 264 MB | 139 MB | 0 |
| 預載後 | 1,227 MB | 139 MB | 874 MiB |
| 地圖建完 | 1,319 MB | 163 MB | 877 MiB |

heap 前後一樣，多出來的 960 MB 都在 heap 以外，大小跟上傳的材質差不多。為了確認這個量法抓得到 CPU 端的記憶體，另外暫時配置一個 200 MB 的 vector，heap 已配置就跟著多 200 MB。推論：這是 GL 驅動（本機 NVIDIA）替每張材質提交（commit）的系統記憶體。這塊記憶體大多沒有常駐：working set 只多約 40 MB（見下表）。試過三種上傳方式，私有記憶體都沒有變少：每 8 張 `glFinish` 一次（預載後 1,229 MB）、`glTexStorage2D`＋`glTexSubImage2D`（1,218 MB）、經 PBO 上傳（1,274 MB）。所以 CPU 端沒有可以再釋放的副本，`shrink_to_fit` 也用不上：`hd_pack::Prepared` 在上傳後就離開作用域了。

原圖路線也檢查過：關掉材質包時 heap 也是建圖前後只差 24 MB，`MapRenderer::texture()` 解出來的圖上傳後就釋放，沒有留副本，所以沒改。

**真正多疊一份的地方**：換地圖時 `enter()`（`ro_client/src/world/world.cpp`）先建好新的 `MapRenderer`，再釋放舊的（review client#1：新地圖載入失敗時還能畫舊地圖）。開材質包時，兩張地圖的材質和驅動的提交記憶體會疊在一起。

**修正**（`ffbf1f3`）：

- 舊地圖是用材質包載入的，就先釋放舊的 renderer 再建新的。新地圖載入失敗時，用還留著的舊 `MapScene` 重建舊 renderer 再丟出例外，review client#1 的保證不變。沒有材質包時順序跟原本一樣。
- 審查補強（2026-12-09）：重建舊 renderer 本身也可能失敗，原因多半跟新地圖失敗相同（記憶體、GL 驅動）。原本沒接住，失敗時 `world.renderer` 會變成空的，下一格畫面就會解參考空指標。現在交換流程改由 `renderer_swap::build`（`ro_client/src/world/renderer_swap.hpp`）處理：先帶材質包重建，失敗就關掉材質包再建一次，往外丟的仍是新地圖的錯誤。單元測試是 `ro_client/tests/renderer_swap_test.cpp`。
- 載入地圖時多印一行 `HD pack: N MiB of map textures (RGBA8 with mipmaps)`（`hd_pack::rgba_bytes`，單元測試在 `ro_client/tests/hd_pack_test.cpp` 的 `bytes()`），之後量記憶體時可以直接對照。

**連線換地圖**（`skilltest3`／SkillTest3，char 150011，在城鎮之間 `@warp`：`veins` → `prontera` → `veins` → `prontera`，沒有召喚魔物；腳本 `…/fix2/warp_mem.py`，每 50 ms 取樣一次）：

| | 第 1 次（`veins`） | 第 2 次（`prontera`） | 第 3 次（`veins`） | 第 4 次（`prontera`） |
| --- | --- | --- | --- | --- |
| 修正前，載入時最高 | 1,668 MB | 2,314 MB | 2,502 MB | 2,311 MB |
| 修正前，載入後 | 1,450 MB | 2,011 MB | 1,981 MB | 1,995 MB |
| 修正後，載入時最高 | 1,456 MB | 1,675 MB | 1,639 MB | 1,701 MB |
| 修正後，載入後 | 1,428 MB | 1,468 MB | 1,589 MB | 1,491 MB |
| 修正後、材質包關，載入時最高 | 667 MB | 732 MB | 721 MB | 712 MB |

單位都是私有記憶體。載入後的值比只開一張地圖時高，推論是驅動把釋放的記憶體留著重用。三次連線前後都在角色離線時對 18 張表做快照，結束後還原再比對：`restored_equal: true`、`login_restored_equal: true`，角色位置回到 `prt_fild02 240 101`（`…/fix2/warp_*/report.json`）。

**離線單張地圖**（修正後的 build，各跑三次，`…/fix2/measure.ps1`：「最高」是整段最大的私有記憶體，「穩定」是結束前 1.5～0.4 秒的中位數）：

| 地圖 | 材質包 | 最高 | 穩定 | working set | 材質 |
| --- | --- | --- | --- | --- | --- |
| `veins` | 關 | 572、579、578 MB | 458、460、464 MB | 315–321 MB | — |
| `veins` | 開 | 1,328、1,330、1,334 MB | 1,232–1,300 MB | 354–362 MB | 874 MiB |
| `prontera` | 關 | 578、583、580 MB | 414–420 MB | 299–312 MB | — |
| `prontera` | 開 | 1,188、1,197、1,192 MB | 1,158–1,175 MB | 325–326 MB | 708 MiB |

單張地圖的數字跟修正前一樣（修正前 `veins` 開 1,311 MB、關 580 MB），這次的修正只影響換地圖。要再降，只能讓材質本身變小：調低 `--budget-mb`，或改用顯示卡壓縮格式（這次不做）。

### 11.3 第 5 項：調色盤不足的 BMP

**25 張是哪些**：掃過 `<hd-work>/orig/data/texture/` 全部 8-bit BMP（`…/fix2/bmpscan.py`、`bmpscan.tsv`），用到的索引超出調色盤的正好 25 張，全部是 `biClrUsed` 255、像素資料從第 1074 位元組開始（54 ＋ 255 × 4，檔案裡沒有第 256 個顏色的位置），而且都用到 255 號。例如 `desert_weapon02.bmp` 65,536 個像素裡有 82 個、`prt_box.bmp` 16,384 個裡有 1,928 個、`cursed_gate04.bmp` 65,536 個裡有 4,704 個。這些像素都落在材質邊緣本來就是黑色的空白區（`…/fix2/short_palette_textures.png`，每組左邊是解出來的圖，右邊把這些像素標成青色）。推論：做圖工具存檔時把最後一個顏色（黑色）截掉了。

**各家怎麼處理**：

| 來源 | 超出調色盤的索引 | 依據 |
| --- | --- | --- |
| roBrowserLegacy | 交給瀏覽器解碼（BMP 轉成 Blob URL，再用 `Image` 載入），所以看瀏覽器 | `upstream/roBrowserLegacy/src/Core/FileManager.js`（`case 'bmp'`）、`src/Utils/Texture.js` `Texture.load` |
| Chromium | 不透明黑色（RGBA 0, 0, 0, 255），註解寫「Some images specify color values past the end of the color table; set these pixels to black」 | `third_party/blink/renderer/platform/image-decoders/bmp/bmp_image_reader.cc` `ProcessNonRLEData`、`ProcessRLEData`（2026-12-09 讀 chromium.googlesource.com main） |
| Firefox | 調色盤一律配置 256 格並清成 0，alpha 0xFF，也就是不透明黑色 | `image/decoders/nsBMPDecoder.cpp`（2026-12-09 讀 GitHub `mozilla/gecko-dev` master） |
| korangar、rustnarok-client | 都用 `image` crate 0.25.10（`Cargo.lock`）解 BMP：`read_palette` 補到 256 格，補的是 0，所以是黑色 | `upstream/korangar/korangar/src/loaders/texture/mod.rs`、`upstream/rustnarok-client/src/render.rs` `decode_image`；`image` 的 `src/codecs/bmp/decoder.rs`（2026-12-09 讀 GitHub `image-rs/image` tag v0.25.10） |
| open-midgard | `u32 palette[256]{}` 只填 `biClrUsed` 格，其他是 0；BMP 不用 alpha（`m_isAlpha = 0`），所以是黑色 | `upstream/open-midgard/src/res/Bitmap.cpp` `LoadStandardBmp` |
| Windows GDI／D3DX、Gravity 原版 client | 查不到。Microsoft 的 `BITMAPINFOHEADER` 文件只說調色盤有 `biClrUsed` 格，沒寫超出時怎麼辦 | <https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-bitmapinfoheader> |

五個能查到的解碼器都是黑色，也都只讀 `biClrUsed` 格，不會去讀調色盤後面剛好還在檔案裡的位元組。`ff0775e` 原本的做法（不透明黑色）跟它們一致，只是當時只拿 Pillow 對照、標成推論。

**修正**：為了讓這個修正能單獨套到 `main`，先用 `4b85912` 撤回 `ff0775e`，再用 `8a94162` 重新提交。`8a94162` 改 `ro_core/src/texture.cpp` `read_bmp`（超出調色盤的索引給不透明黑色，註解列出上表的來源）和 `ro_core/tests/texture_test.cpp`：

- 8-bit，宣告 1 色、第二個像素用 1 號：不管有沒有洋紅色鍵都是不透明黑色，檔案裡跟在調色盤後面的綠色不會被讀到。
- 4-bit，宣告 2 色，像素 0、1、2、15：紅、綠、黑、黑。

**cherry-pick 檢查**：從 `main`（`dc54cf0`）開暫時的 worktree `<worktree>`，`git cherry-pick 8a94162` 自動合併成功（`95bc5fa`），在那裡重新 configure、完整 build（0 個 error）、ctest 82／82 通過。用那份 client 開 `veins` 是 `0 textures missing`，`main` 自己是 `4 textures missing`。檢查完已刪掉 worktree 和分支 `scratch/bmp-pick`，`assets/twro` 還在。

### 11.4 第 6 項：沒有 MSAA 時的 mipmap 門檻

**原因**：HD 材質有透明時，mipmap 用 0.5 當門檻保持覆蓋率，這是 alpha-to-coverage 的中心（`map_renderer.cpp` `fragment_body`）。沒有 MSAA 時 alpha-to-coverage 沒作用，畫模型時又關掉了混色（`MapRenderer::draw`，「Blending off meanwhile」那段），所以 alpha 高於著色器門檻 `u_alpha_cut`（`scene_alpha_cut` = 0.1）的像素都畫成實心，實際門檻是 0.1。MSAA 只在啟動時決定（`client_run.cpp` `open_window`：要 4x，驅動不給就退回沒有）。另外開了後處理（bloom、FXAA 等）時，場景畫在單一取樣的緩衝區（`post_process.cpp`），也等於沒有 MSAA。

**修正**（`71fa154`）：

- `hd_pack::coverage_cutoff(samples, alpha_cut)`：取樣數大於 1 用 0.5，否則用著色器的門檻 0.1。`ClientApp::render_map` 每格在 `post_process.begin` 之後讀一次 `GL_SAMPLES`（畫場景的緩衝區），存進 `hd_pack::set_scene_samples`；`MapRenderer` 建立時用它算門檻，第一張地圖還沒畫過任何一格，就讀視窗的 `GL_SAMPLES`。一張地圖用它載入時的門檻，中途切換後處理要等下一次載入地圖才會跟著變（2026-12-09 起，HD 開關在地圖顯示中切到開時也會重算一次，見 [設定視窗即時切換](hd-texture-pack.md#設定視窗即時切換2026-12-09)）。載入時 stderr 會印 `HD pack: N samples, mipmap coverage cutoff X`。
- 加 `--no-msaa`：視窗一開始就不要多重取樣（等於驅動不給 MSAA 時的退路），用來檢查這個情況。寫在 `docs/guides/12-tools-usage.md` §6.2。
- 單元測試 `ro_client/tests/hd_pack_test.cpp` 的 `cutoff()`：取樣 4、2 用 0.5，1、0 用 0.1；128 × 128 的假樹葉圖，各自的門檻下第 1～4 層覆蓋率都不低於第 0 層減 0.03；用 0.5 做的 mipmap 在 0.1 門檻下，至少有一層比用 0.1 做的粗，而且沒有任何一層比較細。

這張測試圖在 0.1 門檻下，單純 2×2 平均的覆蓋率是一路變高（0.44、0.71、0.96、1.0），`build_mipmaps` 只在覆蓋率掉下去時才調整，所以用 0.1 時其實不會調。差別只出在用 0.5 時被放大過 alpha 的那幾層。

**截圖**（`prontera`，預設鏡頭和 `--cell 100,240` 的樹）：

| 畫面 | 花圃方框內亮度 < 80 的像素（左／右） |
| --- | --- |
| MSAA，材質包關 | 3,483／3,881 |
| MSAA，材質包開 | 3,141／3,473 |
| 沒有 MSAA，材質包關 | 11,151／11,625 |
| 沒有 MSAA，材質包開（門檻 0.1，修正後） | 8,237／8,742 |
| 沒有 MSAA，材質包開（門檻 0.5，修正前） | 8,246／8,749 |

- `…/fix2/def_compare.png`（花圃欄杆，上到下是上表五種）：沒有 MSAA 時，開關材質包的欄杆一樣黑、一樣實心。關掉材質包時暗像素比較多，是因為原圖的花和葉子邊緣多了一圈黑邊（透明處是黑色，過了 0.1 門檻就畫出來），欄杆本身沒有變細。
- `…/fix2/tree_zoom.png`（樹，左到右：MSAA 關包、MSAA 開包、沒有 MSAA 關包、沒有 MSAA 開包、沒有 MSAA 開包但門檻 0.5）：樹的輪廓五張都一樣實，沒有破洞。沒有 MSAA 關包時葉子有黑色描邊，開包時比較淡。
- 修正前後（門檻 0.5 對 0.1，都沒有 MSAA）逐像素比：預設鏡頭只差 30 個像素，樹那張差 9,533 個像素（平均差 0.22／255）。肉眼看不出差別。所以這項修正讓門檻跟實際畫法一致，但在普隆德拉看不出變化，原因就是上面說的：0.1 門檻下 mipmap 的覆蓋率本來就會變高。

### 11.5 最後的檢查

- 完整 build、ctest 85／85、`--list-modules --check`（16 個模組）、`--list-handlers --check`（180 個封包處理）都通過。
- 沒有材質包設定（預設關）時，`prontera`、`veins` 預設鏡頭的截圖跟 `main` 逐像素相同。
- 這幾個 commit 沒有 push、沒有合併、沒有裝進 `dist/`。

### 11.6 第 7 項：細線和樹葉描邊

使用者在 2026-12-09 同意處理第 9 節的兩個「低」：細線（繩子、藤蔓、鐵絲網）在 HD 下看起來比較細，以及樹葉的黑色描邊變淡。圖和腳本放在 repo 外的 `<hd-tools>/report/quality/`（下面簡寫成 `…/quality/`），實驗用的材質包疊在舊包上面（`--hd-pack-dir` 指到放了舊包硬連結和實驗包的資料夾，實驗包檔名排在後面所以優先，見 [HD 材質包「放哪裡、怎麼掛」](hd-texture-pack.md#放哪裡怎麼掛)）。

**原因：不是 alpha 變細，是原圖邊緣那圈暗邊不見了。**

先量 alpha。`…/quality/measure7.py` 拿 `umbala`、`mjo_dun02`、`louyang`、`prontera` 用到的 192 張 4 倍鏤空材質，比原圖和舊包的 HD 圖：

| 量法 | 原圖 | HD | HD ÷ 原圖 |
| --- | --- | --- | --- |
| 放大到 4 倍後 alpha ≥ 0.5 的比例（原圖用雙線性放大，跟 GPU 取樣一樣；有 MSAA 時的實際門檻） | 平均 0.6976 | 0.6991 | 中位數 1.000，第 10 百分位 0.999 |
| 同上，門檻 0.1（沒有 MSAA 時的門檻） | 0.7167 | 0.7064 | 中位數 0.990，第 10 百分位 0.941 |
| HD 縮回原尺寸（4×4 平均）後 alpha ≥ 0.5 的比例 | 0.6973 | 0.6976 | — |
| alpha 總和（HD 縮回原尺寸 ÷ 原圖） | — | — | 中位數 1.0015，最小 0.980，最大 1.058 |

細線材質的 alpha 總和反而多一點：藤蔓 `mo-v-1.bmp` 1.051、網子 `net.bmp` 1.058、鐵絲網 `pron-line.bmp` 1.037、柳樹 `ch_jotree01.bmp` 1.026、曬衣繩 `mo0-line.bmp` 1.006。所以模型沒有把 alpha 吃掉，WebP 的 alpha（`alpha_quality=100`）也沒有，mipmap 覆蓋率在第三步就修過了。只有沒有 MSAA 時，原圖在 0.1 門檻下比較寬（`mo-v-1` 0.331 對 0.289，`pron-line` 0.422 對 0.381），因為原圖的雙線性 alpha 有一個原圖像素寬的斜坡，HD 的只有四分之一寬。

差別在顏色。原圖色鍵的像素是 (0, 0, 0, 0)（`ro_core/src/texture.cpp` `read_bmp`），GPU 用雙線性取樣（`map_renderer.cpp` 的 `GL_LINEAR`），所以每個鏤空邊緣的顏色都混到黑色：alpha 0.5 的邊上只剩一半亮度，往內半個原圖像素才回到原色。這圈暗邊在畫面上就是樹葉、藤蔓、繩子的深色描邊，細線本身只有一兩個像素寬，整條都被壓暗，看起來就比較粗、比較黑。HD 圖一樣把透明像素清成黑色（`clear_transparent`），但混色的範圍只有原本的四分之一，描邊幾乎看不到。這是推論，用下面的實驗驗證：把暗邊加回去，描邊就回來；改 alpha 則沒有用。

**試過的做法**（`…/quality/run7.py`，都用同一次模型輸出，只改後處理）：

| 名稱 | 做法 |
| --- | --- |
| `rim50`、`rim100` | 顏色乘上 0.5 + 0.5 × d ÷（寬度 × 4），最多 1。d 是 HD 像素到透明處的距離（從放大後的 alpha 算距離轉換，減半個像素），寬度 0.5 或 1.0 個原圖像素。0.5 正好是原圖雙線性取樣的暗邊寬度 |
| `dil1` | alpha 做 3×3 最大值膨脹（每邊多 1 個 HD 像素，約 0.25 個原圖像素） |
| `abil` | alpha 改用原圖 alpha 的雙線性放大，也就是原圖的輪廓 |
| `abilrim` | `abil` 加上依 alpha 壓暗顏色（完全模擬原圖） |
| `x2` | 鏤空材質只做 2 倍 |

**畫面上的暗像素**（MSAA 開，預設鏡頭；數框內亮度 < 40 或 < 60 的像素比例，`…/quality/exp7/screen_metrics.txt`）：

| 地方 | 關 | 舊包 | `rim50` | `rim100` | `dil1` | `abil` | `x2` |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `prontera` 的樹（`--cell 100,240`），< 60 | 2.6% | 1.3% | 2.2% | 3.1% | 1.1% | 1.2% | 1.1% |
| `louyang` 柳樹，< 40 | 12.4% | 11.2% | 13.5% | 15.0% | 11.4% | 10.4% | 10.5% |
| `mjo_dun02` 鐵絲網（低角度），< 25 | 60.8% | 60.7% | 61.1% | 61.2% | — | — | — |

沒有 MSAA（`--no-msaa`）時 `prontera` 的樹，亮度 < 40／< 60：關 3.6%／7.7%，舊包 0.3%／2.8%，`rim50` 1.4%／6.7%，`rim100` 1.8%／8.0%。

改 alpha 的三種（`dil1`、`abil`、`x2`）暗像素都沒有回來，跟上面「alpha 沒變細」的量測一致。加暗邊的兩種都回來了：`rim50` 最接近原圖，`rim100` 比原圖更黑，樹葉的線條變得像卡通描邊。

**看圖**（`…/quality/exp7/`，左到右都是 關、舊包、`rim50`、`rim100`，`_alpha` 那幾張是 關、`dil1`、`abil`、`x2`／`abilrim`）：

- `prontera_def_tree.png`：原圖樹葉一叢一叢之間有細黑線；舊包幾乎沒有，`rim50` 回來了，粗細跟原圖差不多；`rim100` 偏粗偏黑。
- `louyang_def_willow.png`：柳葉在 `rim50` 有跟原圖一樣的深色邊。
- `umbala_near_vines_rim.png`：距離 150 的藤蔓，原圖有黑色描邊，舊包是一條較細的綠線，`rim50` 回到有描邊的樣子。木板鏤空處（透出水面的地方）的黑邊也回來了。
- `umbala_def_rope_rim.png`、`mjo_dun02_low_grate.png`：繩子和鐵絲網本身是深色的，預設距離下四種差別很小。
- `prontera_def_tree_nomsaa.png`：沒有 MSAA 時原圖的描邊更粗（0.1 門檻把斜坡外側也畫出來），`rim50` 比舊包接近，但還是比原圖細。這個差別要改 alpha 才補得到，會讓有 MSAA 時變粗，所以沒做；MSAA 是預設。

**採用**：`--rim 0.5`，預設開（`tools/hd/build_hd_pack.py` `rim_darken`）。

- 只對有洋紅色鍵的 BMP（`rim_width`）。TGA 的透明處保留自己的顏色（`read_tga` 不清成黑色），原圖沒有暗邊，所以不加。
- 距離用放大後的 alpha 算，暗邊跟著模型畫出的圓滑輪廓走，不會把原圖的鋸齒帶回來。做 2 倍的材質先在 4 倍加暗邊再縮。
- 快取鍵：只有被改到的材質（`rim > 0`）鍵裡多 `|rim0.5`，不透明的材質鍵不變，舊快取照用（`cache_settings`）。
- 測試：`tools/testing/test_build_hd_pack.py`（ctest `ro_build_hd_pack_selftest`）：直邊旁邊的值（0.625、0.875、1）、兩側對稱、寬度 1.0 伸到 4 個 HD 像素、關掉／沒有 alpha／全透明／全不透明時原封不動、縮成 2 倍後暗邊還在、TGA 和不透明圖不加、鍵的變化。要 numpy 和 scipy，沒裝時回傳 77，ctest 記成略過；CI 的 `pip install` 加了這兩個。

### 11.7 第 8 項：地面的水彩感

第三步就看到：地面放大後清楚，但表面被抹成一塊塊平滑的色塊，邊緣又很銳利，像水彩或筆刷。這次用固定的一組材質比三類做法：(a) 把原圖細節加回去，(b) 換別的模型，(c) 地面和模型材質分開選。

**樣本**（`…/quality/list8.txt`）：普隆德拉石板 `prt_도시01`、`prt_도시02`，草地 `prt_초원01`，草坡 `prt_언덕01`，`veins` 岩地 `사막도시_01`、`사막도시_05`，地城地面 `동굴던전01`（`pay_dun00`）、`폐광던전-02`（`mjo_dun02`）。模型材質另外看 `des_inn02`（`veins` 建築）、`fr_ch01`（`umbala` 木板）、`ch_k002`（`louyang` 屋頂）、`myo-tree1`（樹皮）。

**(a) 把原圖細節加回去**（`…/quality/run8.py`，都在現在的顏色校正之後）：

| 名稱 | 做法 |
| --- | --- |
| `bp50`、`bp100` | 原圖減「HD 縮回原尺寸」的殘差，雙三次放大後乘 0.5／1.0 加回去（等於把顏色校正的模糊半徑縮到 0） |
| `hp50` | 原圖雙三次放大後的高頻（減掉 4 個 HD 像素的高斯模糊）乘 0.5 加回 RGB |
| `hpl50`、`hpl100` | 同上，只加亮度 |

結果（`…/quality/exp8/textures_detail_a.png`、`_b.png`，左到右：原圖最近鄰、雙三次、現在、各做法）：五種都只是在色塊上多一層顆粒或加強對比，色塊的形狀和硬邊沒變，水彩感還在。遊戲裡 `hpl100` 讓草地對比變得太強（下表標準差 31.7，原圖 16.3）。這類做法不採用。

**(b) 換模型**：2026-12-09 從 OpenModelDB（`OpenModelDB/open-model-database` commit `5a35f802`，`data/models/*.json`）篩出 4 倍、標籤含 `game-textures` 的 38 個模型，去掉不可商用（CC-BY-NC*）、GPL、沒寫授權，以及只放在 Google Drive 的（下載規則同第三步），剩下這幾個。SHA-256 都跟 OpenModelDB 記錄的一致。

| 模型 | 作者 | 架構 | 授權 | 日期 | SHA-256（前 12 碼） | 272² 一張 | 顯示卡 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `4x-PBRify_RPLKSRd_V3`（現在） | Kim2091 | RealPLKSR | CC0-1.0 | 2024-09-23 | `1325a08842eb` | 0.083 s | 345 MB |
| `4x-PBRify_UpscalerDAT2_V1` | Kim2091 | DAT2 | CC0-1.0 | 2024-06-05 | `ff133c357079` | 1.40 s | 1,425 MB |
| `4x-PBRify_UpscalerSPANV4` | Kim2091 | SPAN | CC0-1.0 | 2024-04-11 | `d1f1fa1af7a5` | 0.022 s | 297 MB |
| `4x-PBRify_UpscalerV4`（第三步已有） | Kim2091 | DAT2 | CC0-1.0 | 2025-05-19 | 第三步已核對 | 1.40 s | 1,424 MB |
| `4xTextureDAT2_otf` | Phhofm | DAT2 | CC-BY-4.0 | 2023-12-13 | `5851f91a4c95`（safetensors） | — | — |
| `4xTextures_GTAV_rgt-s` | Phhofm | RGT-S | CC-BY-4.0 | 2024-05-04 | `11ae0fdafe0c`（safetensors） | 1.24 s | 1,418 MB |
| `4xTextures_GTAV_rgt-s_dither`（第三步已有） | Phhofm | RGT-S | CC-BY-4.0 | 2024-05-08 | 第三步已核對 | 1.27 s | 1,418 MB |

`4x-PBRify_UpscalerSIR-M_V2`（CC0）作者說明已被 DAT2 V1 取代，沒有測。速度是 RTX 3090、fp32、隨機圖連跑三次的平均（`…/quality/` 裡的一次性量測，沒有另存腳本）。

結果（`…/quality/exp8/textures_models_a.png`、`_b.png`、`textures_pick.png`，左到右：原圖最近鄰、雙三次、現在、各模型）：

- 現在的 RPLKSRd V3：草地、草坡、地城地面都變成邊緣很硬的平面色塊，這就是水彩感的來源。
- DAT2 V1：色塊裡留著細的顆粒，跟原圖的雜訊比較像；石板、岩紋一樣清楚，顏色經過顏色校正後跟原圖一致。
- GTAV rgt-s／dither：也有顆粒，但更粗、更雜，草地的明暗對比變弱，石板多出原圖沒有的細裂紋（`ingame_prontera_close.png`）。
- SPAN V4：快，但地城地面糊成一團雜點。
- TextureDAT2_otf、V4：色塊比現在還大、還平。

**遊戲內**（`--map … --no-prefs --map-time 1000 --no-hud`，只換地面材質，其他用舊包；`…/quality/exp8/ingame_*.png`，左到右：關、舊包、`hpl100`、DAT2 V1、GTAV rgt-s）。量框內亮度的標準差和梯度的峰度（`…/quality/m8screen.py`、`exp8/screen_metrics.txt`；「一塊塊平面加硬邊」會讓梯度大多很小、少數很大，峰度變高）：

| 畫面 | 量 | 關 | 舊包 | `hpl100` | DAT2 V1 | GTAV rgt-s |
| --- | --- | --- | --- | --- | --- | --- |
| `prt_fild08` 草地，距離 100 | 標準差 | 16.3 | 21.8 | 31.7 | 18.5 | 16.2 |
| 同上 | 梯度峰度 | 2.8 | 4.2 | 3.7 | 2.4 | 3.8 |
| `pay_dun00` 地面，距離 100 | 梯度峰度 | 2.3 | 6.0 | 5.4 | 3.3 | 4.1 |
| `prontera` 石板，距離 100 | 梯度峰度 | 17.6 | 10.0 | 8.1 | 11.3 | 10.1 |

三組裡 DAT2 V1 的峰度都最接近原圖；草地的對比也比舊包接近（GTAV 的標準差最接近，但看圖是靠雜訊撐起來的）。預設距離（`prontera` 石板，`ingame_prontera_def.png`）四種差別小，DAT2 的石板表面有原圖那種斑點，舊包比較光滑。

**(c) 模型材質**（`textures_rsm_models.png`，左到右：原圖最近鄰、雙三次、現在、DAT2 V1、GTAV rgt-s）：木紋、屋瓦、樹皮在現在的模型和 DAT2 之間差不多，現在的木紋還稍微清楚一點；GTAV 偏雜。模型材質換掉看不出好處，卻要慢 17 倍。

**採用**：地面（GND）材質改用 `4x-PBRify_UpscalerDAT2_V1`，RSM 模型和水面維持 RPLKSRd V3（`--model-ground`）。理由：

- 看圖和量測，DAT2 V1 在地面最接近原圖的質感，又保留了放大的清晰度。
- 授權 CC0-1.0，跟現在的模型同一個作者、同一個 PBRify 系列，訓練資料同樣是 CC0 材質庫（[PBRify_Remix](https://github.com/Kim2091/PBRify_Remix)）。spandrel 0.4.2 讀得懂（DAT 架構）。
- 只換地面：地面材質 2,678 張，原圖約 172.8M 像素（全部的 16%），DAT2 多花的 GPU 時間大約一小時；全部換成 DAT2 要再多好幾個小時，模型材質又看不出差別。
- 水面沒換：水面是動畫影格，這次沒比，維持原狀。

### 11.8 重做材質包與檢查

用 `--rim 0.5`（預設）加 `--model-ground <hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth` 重做全部地圖。包先寫在 `<hd-work>`（`<hd-tools>/run_all_v2.sh`，任一顆磁碟低於 5 GB 就停），做完才換進 `assets/hd/`。

| 項目 | 數值 |
| --- | --- |
| 總時間 | 5,146 秒（約 86 分鐘）；上一次 43 分鐘 |
| 重做 | 5,687 張：有色鍵的模型材質 3,023 張（RPLKSRd V3，GPU 1,096 秒）、地面 2,664 張（DAT2，GPU 3,908 秒；另 12 張是先前用普隆德拉試跑時做好的） |
| 命中舊快取 | 5,239 張（沒有透明的模型材質、水面，鍵沒變） |
| GPU 放大累計 | 5,004 秒；顏色校正＋暗邊 3,053 執行緒秒，WebP 編碼 29,124 執行緒秒 |
| 列出與解出、打包 | 37.8 秒、6.6 秒 |
| 4 倍／2 倍／不放大 | 8,944／1,983／15（跟上一次相同） |
| 失敗 | 0 |
| 包 | 2,158,084,405 B（2.01 GiB），10,927 個檔案；上一次 2,194,808,615 B |
| `ro_grf_tool verify` | `10927 verified, 0 failed`（`<hd-work>` 上和換進 `assets/hd/` 後各一次） |
| 顯示卡記憶體 | PyTorch 最高配置 4,562 MB（上一次 1,405 MB，DAT2 分塊比較吃記憶體） |
| 主記憶體 | Python 行程峰值 working set 5,239 MB |

統計在 `<hd-tools>/report/build_v2/all.json`（每張材質用了哪個模型、GPU 時間都有），log 是同資料夾的 `all.log`。

**換包**：舊包搬到 `<hd-work>/hd-all-v1.grf`（搬移，不是複製），新包搬進 `<repo>/assets/hd/hd-all.grf`。`assets/hd/` 只有這一個包。舊包要不要刪由使用者決定；要換回舊包，把兩個檔案對調即可。

**前後比對**（`…/quality/final_shots.sh`：`prontera`（預設、距離 150、`--cell 100,240` 的樹）、`umbala`、`mjo_dun02`（含低角度的鐵絲網）、`louyang`、`veins`、`mjolnir_04` 的預設和距離 150，MSAA 開／關，每組拍 關、舊包、新包，共 78 張，都是 `0 textures missing`）。整張並排在 `…/quality/final_cmp/`（26 張，左到右 關、舊包、新包），局部放大在 `…/quality/final_crops/`。26 組都看過：鏤空沒有破洞、沒有洋紅或綠邊、沒有新的接縫；模型材質（建築、岩壁、屋瓦）新舊包相同，差別只在鏤空邊緣和地面。

| 畫面 | 量 | 關 | 舊包 | 新包 |
| --- | --- | --- | --- | --- |
| `prontera` 的樹，預設，MSAA | 亮度 < 60 | 2.6% | 1.3% | 2.2% |
| 同上，沒有 MSAA | 亮度 < 40／< 60 | 3.6%／7.7% | 0.3%／2.8% | 1.4%／6.7% |
| `louyang` 柳樹，預設，MSAA | 亮度 < 40 | 12.4% | 11.2% | 13.5% |
| 同上，沒有 MSAA | 亮度 < 40 | 22.7% | 20.1% | 23.6% |
| `mjo_dun02` 鐵絲網，低角度 | 亮度 < 40 | 86.0% | 86.4% | 86.5% |
| `mjolnir_04` 草地，距離 150 | 標準差／梯度峰度 | 18.0／2.3 | 21.6／2.6 | 20.0／1.8 |
| `prontera` 石板，距離 150 | 標準差／梯度峰度 | 30.9／4.3 | 32.4／6.5 | 29.5／6.4 |

數字由 `…/quality/final_metrics.py` 算（`final_metrics.txt`）。平均亮度三者差距都在 0.3 以內。

最值得看的四張：

- `final_crops/prontera_tree_def.png`：樹葉一叢叢之間的細黑線，舊包幾乎沒有，新包回來了。
- `final_crops/umbala_near_vines.png`：藤蔓和木板鏤空處的深色描邊。
- `final_crops/mjolnir_04_near_grass.png`：草地，舊包是邊緣很硬的淺色色塊，新包色塊變小、顆粒多，比較接近原圖的雜點。
- `final_crops/prontera_near_stones.png`：石板，舊包表面光滑，新包有原圖那種斑點。

另外 `final_crops/prontera_tree_def_nomsaa.png`、`louyang_def_willow.png`、`mjo_dun02_low_grate.png`、`umbala_def_rope.png` 也可以看。沒有 MSAA 時新包的描邊仍比原圖細（原因見 §11.6）。

**載入時間和記憶體**（`…/quality/measure.ps1`，跟 §11.2 同一套量法，各跑三次；舊包用 `--hd-pack-dir <hd-work>`）：

| 地圖 | 材質包 | 啟動到截圖結束 | 最高私有記憶體 | 穩定 | working set | 材質 |
| --- | --- | --- | --- | --- | --- | --- |
| `veins` | 關 | 3.32–3.49 s | 573–584 MB | 462–469 MB | 323–324 MB | — |
| `veins` | 舊包 | 3.86–3.99 s | 1,317–1,328 MB | 1,229–1,285 MB | 343–346 MB | 874 MiB |
| `veins` | 新包 | 3.83–3.92 s | 1,319–1,322 MB | 1,241–1,286 MB | 345–346 MB | 874 MiB |
| `louyang` | 關 | 3.24–3.36 s | 570–581 MB | 431–432 MB | 311 MB | — |
| `louyang` | 舊包 | 3.61–3.74 s | 1,169–1,179 MB | 1,082–1,100 MB | 326–327 MB | 718 MiB |
| `louyang` | 新包 | 3.56–3.61 s | 1,168–1,187 MB | 1,063–1,104 MB | 321–333 MB | 718 MiB |

新舊包的載入時間和記憶體一樣：材質尺寸沒變，只有內容不同。

**硬碟**：快取 `<hd-work>/cache/` 現在 3.5 GB、17,998 個檔（新包用到 10,927 個，其餘是舊設定的鏤空和地面，可以刪）。新模型 `<hd-tools>/models/4x-PBRify_UpscalerDAT2_V1.pth`（140 MB）；試過的另外三個模型在 `<hd-work>/models/`（406 MB，可以刪）。這次的圖和腳本在 `<hd-tools>/report/quality/`（418 MB，看完可以刪）。

**程式檢查**：完整 build、ctest 87 個通過、1 個略過（`ro_build_hd_pack_selftest`，因為本機 CMake 找到的 Python 沒有 numpy；直接用 `<hd-tools>/venv` 的 Python 跑是 `ok`），`--list-modules --check`（16 個模組）、`--list-handlers --check`（180 個封包處理）都通過。

[回開發與驗證索引](README.md)
