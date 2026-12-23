# ro_city/blender

建 3D 城市用的 Python 腳本：從 `ro_city_export` 匯出的原版 `.glb` 出發，在 Blender 裡組裝或加工模型，輸出新的 `.glb`，再檢查有沒有擋到路。這些腳本不在 CMake 建置裡。

## 內容

流程腳本（參數見 255 §4.6）：

| 腳本 | 執行環境 | 用途 |
| --- | --- | --- |
| `fetch_textures.py` | Python | 依 `textures.json` 下載 Poly Haven 的 CC0 照片並比對 SHA-256 |
| `grade_textures.py` | Python | 把照片調成遊戲的色調 |
| `grade_west.py` | Python | 普隆德拉的屋瓦和城堡石：把瓦片照片重排成「一列一排瓦」的貼圖，見 244 §5 |
| `grade_payon.py` | Python | 斐揚的建築材質：把 4K 照片調成原版的顏色並做舊（雨痕、斑駁、青苔），畫灰瓦，切茅草簷口的草尾，見 `payon_look.py` |
| `fetch_models.py` | Python | 依 `models.json` 下載樹葉和花的 CC0 照片並比對 SHA-256 |
| `make_plants.py` | Python＋Pillow | 用上面的照片拼出普隆德拉的樹葉、花圃葉片和花朵貼圖 |
| `make_textures.py` | Python＋Pillow | 畫瓦片、格子窗、木匾 |
| `take_pictures.py` | Blender | 從原版貼圖裁出招牌、花磚、帆布和樹葉 |
| `build_city.py` | Blender | 用手工模型組城（斐揚、普隆德拉）；`--refine` 讓沒手工重做的模型走 `build_town.py` 的借用和自動精修（吉芬、朱諾、菲音斯） |
| `extract_pictures.py` | Python | 依 `labels/` 從使用者自己匯出的地圖取出每張原版貼圖 |
| `refine_pictures.py` | Blender | 替原版貼圖加細紋、法線圖和夜光圖 |
| `build_town.py` | Blender | 自動加工沒有手工重做的地圖；`--made` 借別城的手工模型，`--hand` 照手工城的方式重做地面（依斯魯得、拉赫），`--ground NAME`（同 `--town`）用該城套件的 `remake_ground(terrain, water, pictures)` 鋪地面（夢羅克、克魔島、艾爾貝塔）；地圖自己的城列在 `--made` 又有 `remake_ground()` 時也會用它（艾音布羅克），套件的 `KEEP_MOVING` 保留原版會動的零件 |
| `town_light.py` | Python | 建完後把原版地圖的光加回去：`--own` 整天固定用 `.rsw` 的光（克魔島的紫色），`--tint` 保留日夜、只染上原版的光色（艾音布羅克），`--floor` 加上原版畫在地面的彩色光，`--tiles` 加上每格地面的染色，`--dim`、`--vivid` 調整白天的亮度和飽和度，`--color`、`--basin` 調材質、水和噴水池的顏色，`--afloat` 把水面下的荷葉移到水面。各城的設定在 `town_light.txt` |
| `check_city.py` | Blender | 比對新舊地圖的擋路和地板高度，超過 `--allow` 格回傳 1 |
| `preview.py`、`sheet.py`、`originals.py` | Blender | 單一模型預覽、模型一覽圖、原版模型庫與新舊比較 |

模組（被上面的腳本 import）：

- `builder.py`（依材質收集面、做成網格）、`roofs.py`、`walls.py`：共用零件。
- `buildings.py`、`props.py`、`plants.py`：斐揚的建築、小物件和植物。`payon_look.py` 決定斐揚用哪些照片材質、哪些材質倒角、牆腳髒污多深，只有斐揚會載入。
- `prontera/`：普隆德拉的模型，見 [prontera/README.md](prontera/README.md)。
- `izlude/`：依斯魯得島的石橋、劍士公會和街樹，其餘借普隆德拉、斐揚的模型走 `build_town.py --hand`，見 [izlude/README.md](izlude/README.md)。
- `scatter.py`：斐揚地上的小草叢和石子，草地和泥土交界最密（只有斐揚，`build_city.py` 在地面之後呼叫）。
- `ground.py`：地面貼圖；`refine.py`：自動加工；`towns.py`：每座城用哪些模組。
- `textures.json`：要下載的照片與檢查碼，每組可以有自己的 `size`（2k、4k）；`models.json`：樹葉和花的照片；`labels/`：原版貼圖的種類和發光標記，見 [labels/README.md](labels/README.md)。

## 從哪裡開始看

先看 255 §3 的流程圖，再看 `build_city.py` 和 `towns.py`；自動加工從 `build_town.py` 和 `refine.py` 看。

## 怎麼修改

- 標「Blender」的腳本用 `blender --background --factory-startup --python 腳本 -- 參數` 執行，其餘直接用 Python。路徑給絕對路徑，並設 `PYTHONUTF8=1`，原版模型的檔名是韓文。
- 新城市的手工模型放成新的套件資料夾（像 `prontera/`），`towns.py` 會載入資料夾裡不以 `_` 開頭的模組；設 `RO_TOWN_MODULES=模組1,模組2` 可以只載入其中幾個（斐揚不受影響）。
- 每次改模型後跑 `check_city.py`；戶外地圖建完要拿掉 `ro_sun`、`ro_lights`，步驟見 242；原版光色不是白色的城（克魔島、艾音布羅克）再跑 `town_light.py`。顏色一律跟原版地圖比。
- 遊戲原圖和成品不放進 repo，使用者用自己的資源建。

## 相關文件

- [255 ro_city 設計 §4.6](../../docs/2-dev/25-programs/255-ro-city-design.md)
- [242 3D 重製地圖：使用、建置與驗證](../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- 244 普隆德拉 3D 重建（未公開）
- 245 其餘主城和村鎮的 3D 重建（未公開）
