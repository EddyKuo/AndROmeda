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
