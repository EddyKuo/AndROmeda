# Granny 2（`.gr2`）模型：讀取、姿勢、動畫與繪製

2026-12-08，分支 `feature/gr2`。公會旗、華麗金屬、守護者和寶箱這幾種單位的圖是 `.gr2` 3D 模型，不是 SPR／ACT，以前一律畫成色柱。現在 `ro_core` 能讀 `.gr2`：解壓、拆型別樹、解貼圖，也能算骨架姿勢和蒙皮。`ro_client` 會把這些單位畫成有貼圖、有光照、會動的模型，方向照單位朝向。檔案缺少或解析失敗時，照舊畫色柱。

## 1. 程式位置與移植來源

| 部分 | 檔案 | 來源 |
| --- | --- | --- |
| 檔頭、區段表、重定位、型別樹、網格、貼圖、骨架、動畫曲線 | `ro_core/include/ro/gr2.hpp`、`ro_core/src/gr2.cpp` | 移植自 `upstream/rustnarok-client/src/gr2.rs`（MIT OR Apache-2.0），程式註解逐段標行號，例如 `Gr2::parse` 第 133–180 行、`read_mesh` 第 482–520 行 |
| 壓縮型別 1（Oodle0） | `ro_core/src/gr2_oodle0.cpp`、`ro_core/src/gr2_coder.hpp` | 移植自 `upstream/rustnarok-client/src/gr2/oodle0.rs`，註解標行號（例如 `Model::find` 第 87–108 行、`Coder::symbol` 第 269–290 行） |
| 貼圖編碼 3（小波） | `ro_core/src/gr2_bink.cpp` | 移植自 `upstream/rustnarok-client/src/gr2/bink.rs`，註解標行號（例如 `decode` 第 375–412 行）。Rust release 版會溢位繞回的整數運算，這裡改用 `uint32_t` 做 |
| 曲線求值、骨架姿勢、蒙皮 | `ro_core/src/gr2_pose.cpp` | 自己寫的：B-spline 用教科書的 de Boor 演算法；組合順序是平移 × 旋轉 × 縮放，再乘父骨骼的世界矩陣，最後乘骨骼的 `InverseWorldTransform`。結果和 SDK 的參考姿勢比對過（§4） |
| 單位模型：軸向、轉向、依貼圖分組、動作選擇 | `ro_client/src/world/unit_model.hpp/.cpp`、`ro_client/src/world/unit_models.hpp` | 參考 `upstream/rustnarok-client/src/props.rs` 的 `to_world`、`turn`、`SCALE` |
| 繪製 | `ro_client/src/render/map_unit_model.cpp`、`ro_client/src/render/render_world.cpp`（`ClientApp::draw_unit_model`） | 用地圖 shader 的 `u_lit` 路徑（和 RSM 模型同一套光照、霧與深度） |
| 外觀表 `actor_models` | `tools/datagen/build_appearance.py`、`ro_core/src/appearance.cpp`（`AppearanceDb::actor_model`） | — |

`upstream/open-midgard`（GPL-3.0）和 `upstream/roBrowserLegacy`（GPL-3.0）只拿來看行為、找測試資料，沒有抄程式。有用到的兩份是：

- `tools/tests/check_gr2_monsters.py` 第 55–62 行的貼圖 SHA-256
- `tools/tests/gr2_pose_reference.json` 的 SDK 姿勢矩陣

測試會在執行時從 `upstream/` 讀這兩份，repo 裡不另存副本。

曲線用「knot 陣列平移一格」的對法，空曲線當單位值。這兩點是先看 `upstream/open-midgard/src/res/Gr2Pose.cpp` 的 `Evaluate`、`SampleTrack` 知道做法，再用 SDK 參考值確認（§4）。程式是照 de Boor 演算法自己寫的。

## 2. twRO 的檔案和職業

`assets/twro/data0.grf` 裡的 `.gr2`（`data.grf`、`event.grf` 沒有）：

| 資料夾 | 檔案 |
| --- | --- |
| `data/model/3dmob/` | `aguardian90_8`、`empelium90_0`、`guildflag90_1`、`kguardian90_7`、`sguardian90_9`、`treasurebox_2`（6 個模型） |
| `data/model/3dmob_bone/` | `1_attack`、`2_damage`、`2_dead`、`7_attack`、`7_damage`、`7_dead`、`7_move`、`8_attack`、`8_damage`、`8_dead`、`8_move`、`9_attack`、`9_damage`、`9_dead`、`9_move`（15 個動作庫，只有動畫、沒有網格） |

`jobname.lub` 的 `JobNameTable` 有 88 個項目指向 `.gr2`。其中 86 個找得到檔案，寫進外觀表的 `actor_models`：

| 模型 | 職業 ID |
| --- | --- |
| `guildflag90_1` | 722 |
| `aguardian90_8` | 1285、1830、1900、1950 |
| `kguardian90_7` | 1286、1829、1899、1949 |
| `sguardian90_9` | 1287 |
| `empelium90_0` | 1288、1846、3308 |
| `treasurebox_2` | 73 個寶箱：1324–1363、1732、1798、1845、1902、1903、1938–1946、1955、2288、2335、2452–2462、3075、3291、20284、20325、20326 |

另外 2 個檔案不在 GRF：1284 `Hugeling90_6.gr2`、1181 `dragon_5.gr2`，照舊畫色柱。

各模型的內容（`ro_gr2_test` 印出）：

- 6 個區段，其中 5 個是 Oodle0。
- 網格數：華麗金屬 1、aguardian 6、kguardian 5、sguardian 4、公會旗 2、寶箱 1。
- 貼圖全部內嵌：多數是 256×256，另有一張 64×128（kguardian）和一張 16×16（公會旗）。
- 骨骼數：18、43、35、31、41、22。
- 每個模型都帶一段自己的待機動畫。
- 匯出資訊：3ds Max，右 +x、上 +z、後 −y，`UnitsPerMeter` 39.37。

## 3. 畫法

- **軸向**：模型的 −y 是正面。對到世界座標時，−y 轉成南（−z），+z 轉成上（+y），也就是 `[x, z, y]`。rustnarok `props.rs` 的 `to_world` 是 `[-x, z, -y]`，照那樣畫，守護者的臉和公會旗的徽章板會在方向 4（北）才看得到。所以這裡轉了半圈（推論，根據 `--gr2-preview` 截圖）。
- **方向**：單位方向 0 南、2 西、4 北、6 東。轉角 `facing_degrees = ((8 − dir) % 8) × 45`，0 是南、90 是東（推論，依 `props.rs` 的「0 south, 90 east」）。
- **大小**：一個模型單位畫成 0.7 個世界單位。這是 `props.rs` 的 `SCALE`，rustnarok 自己也註明是猜的，資料裡沒有能對照的尺寸（推論）。
- **姿勢**：先依骨架蒙皮，再放上地面。kguardian 的 `InverseWorldTransform` 帶了 +y 7.25 的位移，蒙皮後網格才會在原點附近。寶箱的骨架整體轉了 90°。兩者都要蒙皮才會擺對，所以不能直接畫原始頂點。
- **落地**：照第一段動畫開頭的姿勢，最低點如果高於腳底，就整個往下移到腳底（`Prepared::lift`）。寶箱靠這一步才不會浮在半空（推論：它應該站在地上）。
- **動畫**：每畫一格，就在 CPU 上重新蒙皮一次（最多的 aguardian 也只有 1,034 個三角形）。動作的選法：
  - 一般情況播模型自己的待機動畫，用 client 時鐘循環播放。
  - 走路時播 `<數字>_move`。
  - 魔物攻擊（`Character::Act` 第一步的 `other_action` 是 2）、受擊（3）時，從動作開始的時間播 `_attack`、`_damage`，播完一次就回到待機或走路。
  - 死亡播 `_dead`，停在最後一格。
  - 動作庫的檔名取模型名稱最後一個數字，例如 `aguardian90_8` 用 `8_move`。沒有對應動作庫時，播模型自己的動畫。
- **光照**：用地圖的光（`u_lit`：Ground.fs 的 diffuse·N·L 加 ambient，再乘環境色），有深度測試和霧。

## 4. 驗證

`ro_core/tests/gr2_test.cpp`（ctest `ro_gr2`）：

- **自己組的檔案**：照 `rustnarok-client/src/gr2/tests.rs` 組出一個正方形模型，檢查檔頭和網格。
- **Oodle0 來回**：移植 `oodle0.rs` 測試裡的編碼器，三種輸入（`literal_stream`、全字母、短串流）先編碼再解碼，結果要一樣。
- **貼圖**：單色圖、256 像素以下的原始 RGBA、太短的輸入要丟例外。
- **曲線**：0、1、2 次曲線的值；空曲線沒有值；四元數混合後要正規化。
- **twRO 實檔**（找得到 `assets/twro` 才跑）：
  - 網格數、貼圖都在檔內、骨架不是空的。
  - 貼圖像素的 FNV-1a 雜湊。這 6 組像素換成 BGRA 後，和 `upstream/open-midgard/tools/tests/check_gr2_monsters.py` 第 55–62 行的 SHA-256 全部相同（獨立解碼器，只拿數值比對）。
  - 綁定姿勢：同一個模型的每根骨骼蒙皮矩陣都一樣（整體一起動，不會變形）。四個模型是單位矩陣，kguardian 是 +y 7.25，寶箱是繞 x 轉 90°。
  - 自己的動畫在 0 和一半時間的頂點都是有限值。
  - 動作庫 `7_move`、`8_attack`、`9_dead`、`1_attack`、`2_damage` 都讀得到。
- **SDK 參考姿勢**：`upstream/open-midgard/tools/tests/gr2_pose_reference.json` 有 17 組，是 Granny SDK 算出的蒙皮矩陣（守護者的 idle／move／attack／dead／damage，公會旗的 idle／attack），取動畫 0、25、50、90% 時的根、中間、最後一根骨骼（公會旗是全部骨骼）。我們算出的值和它比，最大差 1.7e-5，門檻用 `check_gr2_monsters.py` 第 72 行的 0.001。
  - 第一版有一組對不上：公會旗 idle 差 0.0196。原因是 Spine 的旋轉曲線沒有任何 key，我們當成保留靜止值，SDK 則當成單位值。改成「有軌道的骨骼從單位變換開始」後，17 組都對上。
- **壞檔不當機**：截斷和隨機改位元組（mt19937 種子 20261208），自己組的檔案試 2,000 次，最小的 twRO 模型試 400 次。每一次都只能解析成功或丟 `runtime_error`；解析成功的還要能算姿勢和蒙皮。

`ro_client/tests/unit_model_test.cpp`（ctest `ro_unit_model_test`）測這幾項：

- 軸向、轉向、方向角度；
- 依貼圖分組、外框、法線、落地；
- `bank_path`；
- 動作選擇：待機循環、攻擊播一次後回待機或走路、死亡停在最後、沒有受擊動作庫時播自己的動畫、走路。

離線畫面檢查是用 `--gr2-preview`（§5）在 Prontera 截圖，我逐張看過：

- `<worktree>/prontera_dir0.png`、`prontera_dir2.png`、`prontera_dir4.png`、`prontera_dir6.png`、`dirs_compare.png`：六種模型在方向 0、2、4、6。方向 0 看到正面，包括公會旗徽章板和守護者的臉；其他方向是側面和背面。
- `anim_compare.png`：同一畫面在 0、0.7、1.4 秒，守護者擺著姿勢，旗子和華麗金屬在動。
- `tb_compare.png`：寶箱 0–2.5 秒。

截圖放在 worktree 外面，沒有加進 repo。

## 5. 用法

```bash
# 在 <repo> 執行；外觀表要是新產生、含 actor_models 的版本
ro_client.exe --no-prefs --map prontera --cell 156,124 --appearance build/appearance_db.json \
  --gr2-preview 722,1288,1285,1286,1287,1324 --gr2-preview-dir 0 --no-bgm --mute \
  --ui-test "wait 1000;shot shot.bmp;quit"
```

- `--gr2-preview JOB[,JOB...]`：離線模式下，在主角南邊 3 格放一排單位，每隔 4 格一個，畫該職業的模型。
- `--gr2-preview-dir N`：這些單位的方向（0–7）。

線上模式不用加參數：視野內職業 ID 在 `actor_models` 裡的單位會自動畫成模型。

**合併後要做**：

1. 外觀表多了 `actor_models`，要用 `tools/datagen/build_appearance.py` 重新產生 `appearance_db.json`（[工具使用說明](../../guides/12-tools-usage.md) §5）。2026-12-08 的結果是 5,649 個 actor 圖、86 個 actor 模型、136 個 jobname 項目沒有 SPR／ACT 也沒有模型檔。
2. 舊的外觀表沒有這張表，這些單位會照舊畫色柱。
3. 依 `dist` 的流程重新安裝。

## 6. 還沒做的事和原因

- **寶箱的待機動畫沒有對照**：SDK 參考資料沒有寶箱和華麗金屬。寶箱的動畫會在原地轉圈、離地浮著，對不對要有官方 client 的畫面才能判斷。
- **大小沒有對照**：0.7 是 rustnarok 猜的值。要官方截圖才能定。
- **公會旗沒畫公會徽章**：徽章板（16×16 那張貼圖）照檔案內容畫。要換成公會徽章，得先知道換哪一張貼圖、用什麼 UV。open-midgard 有做這部分，這輪沒有做。
- **動作庫只在單元測試和 SDK 數值上驗證過**：守護者的走路、攻擊、受擊、死亡，在畫面上只能等線上遇到攻城戰單位時再看。
- **沒有線上實測**：任務規定線上測試要在 prontera 以外的地方，用 skilltest3／tester（char 150011），測完要清掉召喚的單位，而且以離線檢查為優先，所以這輪沒有做。
- **另外發現的既有問題（沒有修）**：`ro_client/src/render/map_effect_model.cpp` 第 15 行 `stride = 14`，但共用的 VAO（`map_renderer.cpp` 第 25 行）步距是 16。RSM 效果模型的頂點會錯位，畫面可能是亂的（推論，沒有截圖確認）。
