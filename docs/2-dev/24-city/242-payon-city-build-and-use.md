# 242 3D 重製地圖：使用、建置與驗證

日期：2026-12-21。

client 可以把原版的 2.5D 地圖換成 3D 重製版。城市、野外、迷宮和室內都有，造型、顏色和招牌照原版，只是做得更細，也加了光影。斐揚（`payon`）和普隆德拉（`prontera`）是逐一手工重做的，其他地圖由程式拿原版模型和貼圖自動加工。日夜、天氣、水面和反鋸齒寫在 [243](243-sky-and-weather.md)。

**repo 裡沒有做好的 3D 地圖。** 地圖檔（`.glb`）含有 twRO 原圖，也是用原圖加工出來的，所以不發佈。要用的話，得拿自己的 twRO 資源照 §3 建出來。

## 1. 在 client 裡使用

client 進地圖時會找 `assets/city/<地圖名>.glb`，或是 `--city-dir` 指定的資料夾。有檔案就畫 3D 版，沒有就畫原版。讀檔時先顯示原版，讀完自動換過去。檔案壞掉的話，主控台會印出原因，繼續用原版。

```powershell
dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --city-dir <輸出資料夾>
```

944 個地圖檔可以打包成一個 `.grf`，`--city-dir` 直接指向這個檔案就行，不用解開。`assets/city/` 的自動尋找只認 `.glb`，打包檔一定要用 `--city-dir` 指定：

```powershell
ro_grf_tool pack city.grf <輸出資料夾> --version 0x300 --level 6
dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --city-dir city.grf
```

檢視器也能直接開打包檔裡的地圖，路徑寫成 `city.grf/payon.glb`。`.glb` 要放在 `.grf` 的最上層，檔名就是地圖名。裡面的貼圖本來就壓縮過，打包只會小一點：本專案的 944 張地圖從 44.0 GB 變成 37.1 GB，打包花了 24 分鐘。單一地圖不能超過 256 MB，目前最大的 `comodo` 是 218 MB。

| 操作 | 作用 |
| --- | --- |
| `/city` | 切換 3D 版和原版 |
| `/city on`、`/city off` | 指定開或關 |
| 畫質視窗的「3D 重製城市」 | 同一個設定，會記住 |
| `/sky` | 時間和天氣，見 [243](243-sky-and-weather.md) |

換掉的只有畫面。走路、點擊、NPC、傳點都還是照原本的 `.gat`，伺服器不用改，rAthena 和 ro_server 都能連。

室內和迷宮會照原版地圖檔裡的光源設定，用固定的燈光和黑色天空，不跟著日夜變化。

## 2. 檢視器 `ro_city_viewer`

建置時加 `-DRO_BUILD_CITY=ON`。可以單獨開一張 3D 地圖，跟原版對照。

```powershell
ro_city_viewer <輸出資料夾>\payon.glb --original <來源資料夾>\payon_original.glb --walk <來源資料夾>\payon.walk
```

| 按鍵 | 作用 |
| --- | --- |
| `1` `2` `3` | 遊戲鏡頭、正上方、自由飛行 |
| `Tab` | 切換 3D 版和原版 |
| `W` `A` `S` `D` 或方向鍵 | 移動，按住左 `Shift` 加速 |
| `Q` `E` | 自由飛行時下降、上升 |
| `G` | 顯示可走和不可走的格子 |
| `F12` | 截圖 |
| `Esc` | 離開 |

`.glb` 重新匯出後，檢視器會自己重新載入。

不開視窗，直接輸出圖片或測每幀時間：

```text
ro_city_viewer <輸出資料夾>\payon.glb --cell 155,180 --shot plaza.png
ro_city_viewer <輸出資料夾>\payon.glb --cell 155,180 --bench 600
```

## 3. 自己建出來

需要 Blender 5.3、Python 加 Pillow，以及 `assets/twro` 裡的 twRO 資源。下面的 `$blender` 是 Blender 執行檔，`<來源資料夾>`、`<貼圖資料夾>`、`<輸出資料夾>` 換成自己的位置，路徑一律用絕對路徑。

`PYTHONUTF8` 一定要設，原版模型的檔名是韓文。

```powershell
# 1. 編譯（ro_city_export、ro_city_viewer 和 client）
cmake -S . -B build -DRO_BUILD_CLIENT=ON -DRO_BUILD_CITY=ON
cmake --build build --config Release

# 2. 從 GRF 匯出原版地圖和可走格，最後一個參數可以省略，是 HD 材質包
#    ro_city_export 不會安裝到 dist，要從建置資料夾執行
build/ro_city/Release/ro_city_export.exe assets/twro payon <來源資料夾> [HD 材質包.grf]

# 3. 照片貼圖：下載 CC0 照片、調色、畫出網路上找不到的
$env:PYTHONUTF8 = 1
$blender = "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe"
Set-Location ro_city/blender
python fetch_textures.py <貼圖資料夾>
python grade_textures.py <貼圖資料夾> <貼圖資料夾>/made
python make_textures.py <貼圖資料夾>/made
# 招牌、花磚、帆布、樹葉取自原版
& $blender --background --factory-startup --python take_pictures.py -- <來源資料夾>/payon_original.glb <貼圖資料夾>/made

# 4. 組裝和輸出
& $blender --background --factory-startup --python build_city.py -- <來源資料夾>/payon_original.glb <貼圖資料夾>/made <輸出資料夾>/payon.glb

# 5. 檢查有沒有擋到路
& $blender --background --factory-startup --python check_city.py -- <來源資料夾>/payon_original.glb <輸出資料夾>/payon.glb <來源資料夾>/payon.walk --allow 120
```

普隆德拉的步驟相同，把 `payon` 換成 `prontera`。`check_city.py` 比對每個可走的格子，角色高度內碰到新模型或地面高度不同，就算一格；超過 `--allow` 的格數就失敗。

### 其他地圖

其他地圖用 `build_town.py` 自動加工，要先準備一個放原版貼圖的資料夾 `PICTURES`。下面的指令在 `ro_city/blender` 裡執行，`<repo>` 是專案根目錄的絕對路徑，`$blender ...` 代表 `& $blender --background --factory-startup`：

```text
<repo>/build/ro_city/Release/ro_city_export.exe <repo>/assets/twro geffen <來源資料夾>
python extract_pictures.py <來源資料夾> PICTURES
$blender ... --python refine_pictures.py -- PICTURES <貼圖資料夾>/made REFINED 0 10
$blender ... --python build_town.py -- <來源資料夾>\geffen_original.glb PICTURES REFINED <貼圖資料夾>/made <輸出資料夾>\geffen.glb --made prontera=<來源資料夾>\prontera_source.json --made payon=<來源資料夾>\payon_source.json --walk <來源資料夾>\geffen.walk
$blender ... --python check_city.py -- <來源資料夾>\geffen_original.glb <輸出資料夾>\geffen.glb <來源資料夾>\geffen.walk
```

`ro_city/blender/labels/` 是公開的貼圖標記，共 9,964 張：

| 檔案 | 內容 |
| --- | --- |
| `index.json` | 每張貼圖的編號、在 GRF 裡的路徑、是不是地面，以及從哪張地圖取出 |
| `marks.json` | 材質種類：`stone`、`brick`、`plaster`、`roof`、`wood`、`metal`、`leaf`、`grass`、`water` 等 23 種 |
| `glow.json` | 晚上會亮的框：左、上、右、下（貼圖寬高的百分比）和種類 `window`、`lamp`、`fire`、`magic`，1,645 張有框 |

材質和窗戶的位置沒辦法靠程式可靠地判斷，這些標記是逐張看圖標出來的。標記裡只有路徑和種類，沒有圖片本身；`extract_pictures.py` 會從你自己匯出的 `<地圖>_original.glb` 取出每張圖，存成 `編號.png`，並把三個標記檔複製過去。所以要先用 `ro_city_export` 匯出要做的地圖，缺哪些地圖它會列出來。匯出時加了 HD 材質包，取出的圖會比較大，框是百分比，所以照樣對得上。拿本專案自己的 945 個匯出檔驗證過：9,964 張全部取得到，其中 9,884 張跟標記時用的圖逐位元組相同，另外 80 張是同一張圖、只差在有沒有用 HD 材質包。

`refine_pictures.py` 最後兩個數字是「第幾份、共幾份」，可以同時開好幾個程序分攤。`--made` 讓這張地圖借用斐揚和普隆德拉手工做好的模型，例如路燈和長椅。

### 戶外地圖：拿掉室內光源

`ro_city_export` 會把每張地圖的 RSW 光源寫進 `.glb`（場景的 `ro_sun`、`ro_lights`），Blender 腳本照樣帶到成品。client 看到 `ro_sun` 就把地圖當成室內：固定燈光、黑色天空、沒有日夜和天氣。目前沒有參數可以關掉，所以斐揚、普隆德拉、野外這類戶外地圖做好後，要再移除這兩個欄位；室內和迷宮則保留。

把下面存成 `strip_sun.py`：

```python
import json, struct, sys

source, target = sys.argv[1:3]
data = open(source, "rb").read()
size = struct.unpack_from("<I", data, 12)[0]
doc = json.loads(data[20:20 + size])
for scene in doc["scenes"]:
    for name in ("ro_sun", "ro_lights"):
        scene.get("extras", {}).pop(name, None)
text = json.dumps(doc, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
text += b" " * (-len(text) % 4)
rest = data[20 + size:]
with open(target, "wb") as out:
    out.write(data[:8] + struct.pack("<II", 20 + len(text) + len(rest), len(text)) + b"JSON" + text + rest)
```

```powershell
python strip_sun.py <輸出資料夾>/payon.glb <完成資料夾>/payon.glb
```

輸入和輸出要用不同的檔名。用 `/sky 22:00` 確認：畫面變暗、路燈亮起，就是戶外地圖；完全沒變代表還留著 `ro_sun`。這支腳本只用自己造的小型 `.glb` 測過。

### 改一個模型

| 檔案（`ro_city/blender/`） | 內容 |
| --- | --- |
| `builder.py`、`roofs.py`、`walls.py` | 零件：柱、台基、屋頂、圍牆 |
| `buildings.py`、`props.py`、`plants.py` | 斐揚的建築、小物件、植物 |
| `prontera/` | 普隆德拉的模型 |
| `ground.py` | 地面、山壁、水 |
| `refine.py`、`refine_pictures.py` | 自動加工：變圓、補葉子、牆角變暗、貼圖加細紋和夜光 |

每個模型用原版模型的檔名登記。只看一個模型，不用整座城重建：

```powershell
& $blender --background --factory-startup --python preview.py -- <貼圖資料夾>/made one.png <原版模型名，不含 .rsm>
```

## 4. 結果

斐揚：

| 項目 | 結果 |
| --- | --- |
| 換掉的模型 | 建築和物件 121 種 490 個、植物 24 種 566 個，加上地面。原版模型一個都不剩 |
| 檔案 | `payon.glb` 98 MB，1,502,757 個三角形，貼圖佔顯示記憶體 465 MiB |
| 載入 | 讀檔約 1.1 秒，在背景進行。上傳到顯示卡要 0.30～0.79 秒，這段畫面會停住 |

每幀時間是在 RTX 3090、1920×1200 下用檢視器量 600 幀，數字是加入日夜、天氣和 2 倍反鋸齒之前的。現在的數字見 [243](243-sky-and-weather.md#4-結果)。

| 位置 | 每幀 | 繪製指令 |
| --- | --- | --- |
| (155,180) 城門前 | 1.72 ms | 174 |
| (207,122) 村子 | 1.65 ms | 152 |

全部地圖建完後共 944 個地圖檔，每張都在 client 裡載入看過。

### 行走檢查

斐揚可走的 39,507 格裡，有 120 格跟原版不同：94 格在角色高度內碰到新模型，26 格的地面高度不同，多半在房子邊緣、門邊、籬笆和台階。伺服器照樣讓角色走上去，畫面上角色會稍微陷進模型。

### 招牌

斐揚的招牌逐塊跟原版貼圖核對過。有兩個例外：

- 道具店門上的木匾，原版寫成「度毆店」，是原圖的錯字，重刻成「道具店」。
- 南門匾額在原版就是認不出來的草書，照原圖使用。

### 還沒做或還沒驗證

- 只在一台電腦、一張顯示卡上跑過，顯示卡較弱的電腦還沒量過。
- 小地圖仍然是原版圖片。
- 上傳到顯示卡時會停頓，之後可以改成分幾幀做。
- twRO 資源檔裡沒有的地圖做不出來。

## 5. 素材和授權

- 照片貼圖全部來自 [Poly Haven](https://polyhaven.com)，授權 CC0。編號和檢查碼在 `ro_city/blender/textures.json`。
- 瓦片、格子窗和道具店木匾由 `make_textures.py` 畫出來。
- 招牌、花磚、帆布、樹葉和大部分地圖的貼圖取自 twRO 原圖，地面高低和擺放位置來自 twRO 的地圖檔。所以做好的 `.glb`、`<來源資料夾>` 和 `<貼圖資料夾>` 都只能在自己電腦上用，不要放進 git，也不要發佈。

## 6. 第二輪精修（2026-12-22）

照普隆德拉第二輪的做法（244（未公開） §5）再修一次斐揚：造型、位置和顏色照原版，換成真實材質，燈和水做得更自然。分成建築、植物、燈光、水四塊同時做，最後合在分支 `payon/integrate`。

### 建築

- **茅草頂**：貼圖換成 Poly Haven 4K 的 `thatch_roof_angled`，草稈順著坡往下，調成灰褐色。每層簷口下加一圈長短不齊的草尾（`thatch_fringe`），土牆頂和稻草倉也加了。頂點色加上大片舊草和青苔，青苔多在下層。層形還是照原版一層層的台階。
- **灰瓦**：`Roof.slope()` 把坡面切成每道 0.62 格的瓦列，每道下緣抬高約 0.075 格，瓦列之間有段差和陰影。每片瓦顏色各差一點，再分成新瓦、舊瓦和長地衣的三種區塊。Poly Haven 沒有韓式灰瓦，瓦片貼圖 `pay_tile` 由 `grade_payon.py` 用程式畫，表面細紋取自 `rock_boulder_dry`。
- **牆、柱、木**：土牆、白牆、石牆、石磚、暗紅柱、原木、木板、格子門和城門換成 Poly Haven 照片，調回原本貼圖的平均色，再加雨痕和斑駁：紅柱有掉漆，石縫有青苔，土牆裡有碎稻草。4K 只用在土牆、石牆和茅草的顏色貼圖。
- **倒角和牆腳**：`builder.BEVEL` 石材 0.05～0.06 格，木構 0.03 格，地板木板不倒角。新的 `builder.GRIME` 讓直立面離地 1.6 格內越低越暗、偏土色。
- 設定都在 `payon_look.py`，只有 `buildings.py` 會 import，普隆德拉重建後逐位元組相同。窗和門的材質改名為 `lattice_pay_*`，`paper_lattice()` 兩種名稱都認。
- 招牌、花磚、帆布、彩繪樑和椽頭沒動。

### 植物和地面

- **松樹**：49 棵 `소나무` 原本是一根光樹幹掛幾片葉盤。新的 `conifer()`／`whorl()` 用原版的松枝貼圖彎成邊緣下垂的淺錐，一層層疊上去，外緣再掛幾團，高約 15.7、寬約 13，每棵 2,378 個三角形，4 種長法。`나무`（老松）和 `묘르닐_침엽수` 也用同一套，各 3 種長法。
- **變化**：`나무02`、`나무03` 和四種灌木各有 3 種長法，每個位置再轉角度、大小乘 0.92～1.07，每次建出來都一樣。
- **地面**：`ground.py` 的 `ragged_edge()` 只在草地和泥土交界兩側約一格內加雜訊，草伸進土裡，土裡留小塊草地。`scatter.py` 撒約 9,000 叢立體小草（交界處最密）和約 350 顆小石子，放在 foliage 圖層、用 instancing 畫，不放在屋簷下、平台上、水底和牆邊 0.6 格內。
- 草叢、石子和交界只在建斐揚時才有。用 `build_town.py --made payon=...` 借斐揚植物的城會拿到新松樹。

### 燈光

- 原版 `payon.rsw` 的 1,122 個物件裡沒有光源也沒有特效，光只來自模型：城門火盆 2 個、銅火爐 1 個、灶 2 個、蠟燭 5 根、石燈籠 2 座，以及房子的窗和格子門。這次沒有加原版沒有的燈。
- 原本沒有玻璃罩的火一律當成 1900K 的大明火，五根蠟燭跟一個火盆一樣亮。窗光只有普隆德拉玻璃窗那一種，照不到茅草屋深簷下的地面。
- 新增四種燈（`lamp_light.hpp`）：
  - 紙窗：約 2300K，範圍 60，只照窗前的地面和牆。
  - 燈籠：約 2100K，輕微晃動。
  - 炭火：約 1400K，偏弱，慢慢明暗呼吸。
  - 蠟燭：小幅顫動，相距 10 單位內的合成一盞。
- 辨識方式：格子材質是紙窗。火看發光面的總面積和朝向，很小的 `flame` 是蠟燭，四面開口的 `ember` 是燈籠，面積小於 40 的 `ember` 是炭火，大火盆維持明火。檢視器開檔時印出燈種統計，斐揚應該是 `2 open fires … 553 windows of paper, 2 lanterns, 3 beds of coals, 1 candles`。
- 蠟燭和炭火不分配燈的陰影圖。每種燈有自己的光暈大小和顏色。

### 水

- **河會流**（`river.hpp`、`river.cpp`）：流向和流速在讀地圖時從河床形狀算出來，用依水深加權的勢流（Manning，水深的 5/3 次方），淺處慢、窄處快，會繞過橋墩。進出口看水層出圖處周圍的地面高度，斐揚由北往南流。河道流速中位數 5 單位/秒，最快 18。著色器用雙相位 flow map，波紋、泡沫和碎浪沿河道漂。沒有出口的水是靜水，所以普隆德拉的護城河不變。
- **白沫**：快水碰到岸、橋墩或石頭、淺處、瀑布落點，順著流向往下游帶開。
- **瀑布**：石獅 `폭포석상`（格 137,264）面對的山溝從 (140,302) 往下落差約 125 單位，原版是一道乾溝。這裡推測原本是瀑布的位置，加上一道瀑布。源頭寫在 `buildings.py` 的 `SPRINGS = "140 302 2.4"`，`build_city.py` 寫進水層的 `ro_springs`，路線由程式沿地面最低處往下找。落點有水花、水霧、擴散的環和碎浪。
- 夜裡水面沿用 `RO_WATER_LAMPS`，下雨時有雨滴漣漪。

### 驗證

| 項目 | 結果 |
| --- | --- |
| 檔案 | `payon.glb` 170 MB（原本 98 MB） |
| 三角形 | 約 2,434,275 加上 instancing 的小草和石子（原本 1,502,757） |
| 貼圖 | 約 975 MiB 顯示記憶體（原本 465 MiB） |
| 行走檢查 | 可走 39,507 格，多擋 93 格、地面高度不同 26 格，合計 119 格（原本 120 格） |
| 普隆德拉 | Blender 重建逐位元組相同；渲染器改後 4 個角度逐像素比對，最大差 1/255 |
| ctest | 120 項，118 通過，2 項跳過，0 失敗 |

每幀時間，檢視器在 RTX 3090、1920×1080、`--bench 200`，新舊交替各跑 3 次取最小值：

| 位置 | 10:00 舊 | 10:00 新 | 21:00 舊 | 21:00 新 |
| --- | --- | --- | --- | --- |
| (155,180) 城門 | 4.38 ms | 4.61 ms | 4.79 ms | 5.19 ms |
| (207,122) 村子 | 4.31 ms | 4.46 ms | 4.73 ms | 4.87 ms |
| (155,235) 宮殿 | 4.36 ms | 4.56 ms | 4.81 ms | 5.07 ms |
| (60,150) 河 | 4.62 ms | 4.98 ms | 4.73 ms | 5.08 ms |

### 重做

在 `ro_city/blender` 執行。`<共用貼圖>` 是各城共用的貼圖（[準備步驟](../../../ro_city/blender/README.md#手工城的建置)），`<貼圖資料夾>` 先放一份它的複本，`<匯出>` 是 `ro_city_export` 的輸出：

```powershell
$env:PYTHONUTF8 = 1
python fetch_textures.py <下載資料夾>
python grade_payon.py <下載資料夾> <共用貼圖> <貼圖資料夾>
& $blender --background --factory-startup --python build_city.py -- <匯出>/payon_original.glb <貼圖資料夾> <輸出>/payon.glb --blend <輸出>/payon.blend
& $blender --background --factory-startup --python check_city.py -- <匯出>/payon_original.glb <輸出>/payon.glb <匯出>/payon.walk --allow 120
```

組好後照 §3 拿掉 `ro_sun`、`ro_lights` 再打包。

### 還沒做

- 茅草還是一層層台階的造型，綁草的繩子沒改。脊瓦、鴟尾、瓦當是平色，灰瓦沒有視差貼圖。
- 牆腳髒污照模型原點的高度算，蓋在台基上的建築，柱腳髒污會偏高。
- 石燈籠的發光面跟火盆一起閃，燈光本身已經分開。酒館、道具店敞開的店面沒有室內光。
- 瀑布源頭是人工標的座標。宮殿北側的支流很寬，幾乎是靜水。
- 落葉、針葉鋪地、石縫長草沒做。立體小草的顏色固定，沒跟地面的乾濕斑駁同步。
- 雨夜時地面積水反光的淡色斑塊會把落在裡面的立體小草照亮，有時比周圍的地面還亮。普隆德拉的雨夜也有同樣的斑塊，是既有的積水效果，沒有改。
