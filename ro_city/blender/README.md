# ro_city/blender

建 3D 城市用的 Python 腳本：從 `ro_city_export` 匯出的原版 `.glb` 出發，在 Blender 裡組裝或加工模型，輸出新的 `.glb`，再檢查有沒有擋到路。這些腳本不在 CMake 建置裡。

斐揚的模型直接放在這個資料夾，其他 13 座主城各有自己的資料夾：

![斐揚](../../docs/images/town_payon.jpg)

## 內容

流程腳本：

| 檔案 | 執行環境 | 實作的功能 |
| --- | --- | --- |
| `fetch_textures.py` | Python | 依 `textures.json` 下載 Poly Haven 的 CC0 照片並比對 SHA-256 |
| `fetch_models.py` | Python | 依 `models.json` 下載樹葉和花的 CC0 照片並比對 SHA-256 |
| `make_plants.py` | Python＋Pillow | 用上面的照片拼出普隆德拉的樹葉、花圃葉片和花朵貼圖 |
| `make_textures.py` | Python＋Pillow | 畫瓦片、格子窗、木匾 |
| `take_pictures.py` | Blender | 依各城的 `PICTURES`、`LEAVES`，從原版貼圖裁出招牌、花磚、帆布和樹葉 |
| `extract_pictures.py` | Python | 依 `labels/` 從使用者自己匯出的地圖取出每張原版貼圖 |
| `refine_pictures.py` | Blender | 替原版貼圖加細紋、法線圖和夜光圖 |
| `build_city.py` | Blender | 用手工模型組城（斐揚、普隆德拉）。`--refine` 讓沒手工重做的模型走 `build_town.py` 的借用和自動精修（吉芬、朱諾、菲音斯），地面用該城的 `remake_ground()`，沒有就用 `ground.remake_town()` |
| `build_town.py` | Blender | 借用加自動精修整張地圖。`--made` 借某座城的手工模型；`--hand` 照手工城的方式重做地面（依斯魯得島、拉赫）；`--ground NAME`（同 `--town`）用該城套件的 `remake_ground()` 鋪地面（夢羅克、克魔島、艾爾貝塔）。地圖自己的城列在 `--made` 又有 `remake_ground()` 時會自動用它（艾音布羅克）。套件的 `KEEP_MOVING` 保留原版會動的零件 |
| `town_light.py` | Python | 建完後把原版地圖的光色加回去，並拿掉匯出檔裡的 `ro_sun`、`ro_lights`；選項見下表 |
| `check_city.py` | Blender | 比對新舊地圖的擋路和地板高度，超過 `--allow` 格回傳 1 |
| `preview.py` | Blender | 把指定的手工模型排在一起算圖，`--town` 選城 |
| `sheet.py` | Blender | 把一張地圖的模型排成一覽圖 |
| `originals.py` | Blender | `library` 把原版模型存成 `.blend`，`describe` 量尺寸，`compare` 把新舊模型並排算圖 |

艾爾帕蘭、里希塔樂鎮、汶巴拉用各自套件裡的 `_build.py` 組城。

調色腳本都只用 Python 和 Pillow，把照片調成原版的顏色並做舊：

| 檔案 | 實作的功能 |
| --- | --- |
| `grade_textures.py` | 各城共用的石、木、草、土、岩等照片 |
| `grade_west.py` | 普隆德拉的紅瓦 `roof_clay`、石板瓦 `roof_slate`（把瓦片照片重排成一列一排瓦）和城堡石 `castle_stone`；`clouds()`、`colour()` 給其他調色腳本共用 |
| `grade_payon.py` | 斐揚的建築材質：雨痕、斑駁、青苔，畫灰瓦，切出茅草簷口的草尾 |
| `grade_alberta.py` | 艾爾貝塔：白灰牆、碼頭石、藍漆木、起重機鋼材、藍瓦 |
| `grade_aldebaran.py` | 艾爾帕蘭：城牆石、灰綠飾邊、大理石、橋面石板、魚鱗瓦、陽傘布 |
| `grade_comodo.py` | 克魔島：棧板、木樁、沙、洞穴岩石、乾草 |
| `grade_einbroch.py` | 艾音布羅克：鋼板、剝漆、鏽、浪板、管線，畫警示條紋和窗 |
| `grade_geffen.py` | 吉芬：紫灰石板瓦、淡紫牆石、塔石 |
| `grade_lighthalzen.py` | 里希塔樂鎮：石牆、鋅板、貧民區灰泥和陶瓦、黃色燈玻璃 |
| `grade_morocc.py` | 夢羅克：砂岩、灰泥、帆布、沙，畫窗格和木門，複製精修過的原版牆面 |
| `grade_rachel.py` | 拉赫：城牆石、牆頂石、圓頂、木板 |
| `grade_umbala.py` | 汶巴拉：木板、木柱、樹皮、茅草、繩、長春藤；會覆寫共用的地面照片，輸出資料夾要用複本 |
| `grade_veins.py` | 菲音斯：灰泥、砂岩、帆布、仙人掌皮、窗內的房間、橄欖色樹葉 |
| `grade_yuno.py` | 朱諾：石灰岩、花崗岩和岩壁，從原版貼圖裁出雕花，做秋色樹葉 |

模組（被上面的腳本 import）：

| 檔案 | 實作的功能 |
| --- | --- |
| `builder.py` | 依材質收集面、做成網格；放材質表、倒角和牆腳髒污的設定 |
| `roofs.py`、`walls.py` | 斐揚的屋頂、柱、台基和圍牆零件 |
| `buildings.py`、`props.py`、`plants.py` | 斐揚的建築、小物件和植物；`plants.py` 的葉片零件各城共用 |
| `payon_look.py` | 斐揚用哪些照片材質、哪些材質倒角、牆腳髒污多深 |
| `ground.py` | 地面貼圖，見下方說明 |
| `scatter.py` | 在地上撒小草叢和石子，草地和泥土交界最密。用於斐揚，以及 `--hand` 建置且套件設了 `SCATTER = True` 的城（依斯魯得島、拉赫），密度由 `TUFT_DENSITY` 決定 |
| `refine.py` | 自動加工原版模型：變圓、補葉子、牆角變暗、放夜裡的燈，套用精修過的貼圖 |
| `towns.py` | 每座城用哪些模組，並載入城市套件 |

資料檔：

- `textures.json`：要下載的照片與檢查碼，每組可以有自己的 `size`（2k、4k）。
- `models.json`：樹葉和花的照片。
- `town_light.txt`：各地圖跑 `town_light.py` 時的選項，一行一張地圖。
- `labels/`：原版貼圖的種類和發光標記，見 [labels/README.md](labels/README.md)。

城市套件：

| 資料夾 | 城 | 組城方式 |
| --- | --- | --- |
| [prontera/](prontera/README.md) | 普隆德拉 | `build_city.py` |
| [geffen/](geffen/README.md)、[yuno/](yuno/README.md)、[veins/](veins/README.md) | 吉芬、朱諾、菲音斯 | `build_city.py --refine` |
| [izlude/](izlude/README.md)、[rachel/](rachel/README.md) | 依斯魯得島、拉赫 | `build_town.py --hand` |
| [alberta/](alberta/README.md)、[comodo/](comodo/README.md)、[morocc/](morocc/README.md) | 艾爾貝塔、克魔島、夢羅克 | `build_town.py --ground` |
| [einbroch/](einbroch/README.md) | 艾音布羅克 | `build_town.py` |
| [aldebaran/](aldebaran/README.md)、[lighthalzen/](lighthalzen/README.md)、[umbala/](umbala/README.md) | 艾爾帕蘭、里希塔樂鎮、汶巴拉 | 套件裡的 `_build.py` |

### ground.py 的地面做法

- `remake()`：手工城用。每張地面圖換成新的顏色和凹凸，再依權重混合草、土、岩三種照片。規則取套件的 `GROUND`，普隆德拉用 `paved_town()`。
- `remake_town()`：自動加工的城用。保留精修過的原圖，草地處長草。
- `stony_bank()`：草地圖裡混著石頭時，把畫出來的石頭一顆顆留在深色草地上，加凹凸和岩石照片的紋理。普隆德拉護城河岸和依斯魯得島的小島邊緣用它，近看才分得出石頭。
- `ragged_edge()`：把斐揚草地和泥土的交界打散。
- `shade()`：建築旁邊的地面壓暗。

### town_light.py 的選項

| 選項 | 作用 |
| --- | --- |
| `--own [DIM]` | 整天固定用原版地圖的光（克魔島） |
| `--tint [K]` | 保留日夜，只染上原版的光色（艾音布羅克） |
| `--floor [K]` | 加上原版畫在地面的彩色光，資料來自 `<地圖>_floor.txt` |
| `--tiles [R,G,B]` | 乘上原版每格地面的染色，可再乘一個顏色 |
| `--color NAME=R,G,B[,A]` | 調某些材質的顏色，`NAME` 是正規表示式。`^water$` 是水色，第四個數字小於 1 時水比較透明 |
| `--basin R,G,B` | 噴水池和水盆的水色 |
| `--glow K` | 用 `--own` 時燈的亮度 |
| `--dim K`、`--vivid K` | 白天的亮度和飽和度 |
| `--afloat NAME` | 把沉在水面下的模型移到水面 |

## 手工城的建置

各城 README 的指令都在 `ro_city/blender` 執行，並用這些代號：

| 代號 | 內容 |
| --- | --- |
| `$blender` | `blender --background --factory-startup` |
| `SRC` | `ro_city_export` 的輸出：`<地圖>_original.glb`、`<地圖>.walk`、`<地圖>_source.json`、`<地圖>_floor.txt` |
| `DOWNLOADS`、`MODELS` | `fetch_textures.py`、`fetch_models.py` 下載的照片 |
| `MADE` | 調好色的材質和裁好的圖；每座城用一份自己的複本，才不會互相蓋掉 |
| `PICTURES`、`REFINED` | `extract_pictures.py` 取出的原版貼圖、`refine_pictures.py` 精修後的貼圖 |
| `OUT` | 成品 |

各城共用的準備，做一次就好：

```text
python fetch_textures.py DOWNLOADS
python fetch_models.py MODELS
python grade_textures.py DOWNLOADS MADE
python grade_west.py DOWNLOADS MADE
python make_textures.py MADE
python grade_payon.py DOWNLOADS MADE MADE
$blender --python take_pictures.py -- SRC/prontera_original.glb MADE
$blender --python take_pictures.py -- SRC/payon_original.glb MADE
python make_plants.py MODELS MADE
python extract_pictures.py SRC PICTURES
$blender --python refine_pictures.py -- PICTURES MADE REFINED
```

接著照各城的 README 跑調色腳本、組城、`check_city.py`，最後用 `town_light.txt` 裡那座城的設定跑 `town_light.py`。

## 從哪裡開始看

先看 255 §3 的流程圖，再看 `build_city.py` 和 `towns.py`；自動加工從 `build_town.py` 和 `refine.py` 看。

## 怎麼修改

- 標「Blender」的腳本用 `blender --background --factory-startup --python 腳本 -- 參數` 執行，其餘直接用 Python。路徑給絕對路徑，並設 `PYTHONUTF8=1`，原版模型的檔名是韓文。
- 新城市的手工模型放成新的套件資料夾（像 `prontera/`），`towns.py` 會載入資料夾裡不以 `_` 開頭的模組；設 `RO_TOWN_MODULES=模組1,模組2` 可以只載入其中幾個（斐揚不受影響）。
- 每次改模型後跑 `check_city.py`。顏色一律跟原版地圖比，調整 `town_light.txt` 後要從沒加過光的成品重跑 `town_light.py`。
- 沒有跑 `town_light.py` 的戶外地圖，要照 242 的步驟拿掉 `ro_sun`、`ro_lights`，才會有日夜。
- 遊戲原圖和成品不放進 repo，使用者用自己的資源建。

## 相關文件

- [255 ro_city 設計](../../docs/2-dev/25-programs/255-ro-city-design.md)
- [242 3D 重製地圖：使用、建置與驗證](../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
