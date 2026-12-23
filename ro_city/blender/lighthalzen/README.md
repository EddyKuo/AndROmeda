# ro_city/blender/lighthalzen

里希塔樂鎮（`lighthalzen`）的手工模型，是一個 Python 套件，用自己的 `_build.py` 組城：圍牆、企業總部的欄杆和石台、街上的鑄鐵設施、行道樹、綠籬、貧民區房屋和地面。銀行、飯店、商店等地標由 `refine.py` 精修。

![里希塔樂鎮](../../../docs/images/town_lighthalzen.jpg)

左邊是原版，右邊是 3D 版：

![里希塔樂鎮：原版與 3D 版](../../../docs/images/compare_lighthalzen.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC`。`FOLDERS` 記錄模型所屬的原版資料夾，因為城裡有兩種同名的 `나무01`，由 `stands_for(..., folder=...)` 登記 |
| `_build.py` | 組城主程式：`own()` 放本套件的模型，接著借別城的模型、精修其餘的、鋪地面、拿掉 `ro_sun` 和 `ro_lights`，最後由 `cap()` 縮小貼圖 |
| `kit.py` | 零件：一圈圈往上疊的牆體 `stack()`、線腳、立縫金屬屋頂、拱窗牆面，以及各種石材、金屬的色調 |
| `walls.py` | 城牆 `마을외벽01`、轉角 `마을외벽02`、插旗的八角牆柱 `마을외벽기둥`；總部的鐵欄杆 `모체01`、`모체02`、石台 `모체03`、圓柱 `모체04`、方柱 `모체05`；石緣 `난간01`、`난간02`、路緣石 `유노_블럭`、樹穴 `나무받침01`、`나무받침02`。`hq_wall()`、`hq_pillar()` 沒有登記，建城時不會用到 |
| `props.py` | 路燈 `가로등01`～`가로등05`（單臂、頂燈、雙臂）、消防栓 `소화전`、郵筒 `우체통`、紅綠燈 `신호등` |
| `garden.py` | 圓冠行道樹 `나무01`、`나무02`，修剪過的轉角綠籬 `풀02`、`풀05` 和六角柱綠籬 `풀03` |
| `slum.py` | 貧民區房屋 `빈민민가02`，以及靠石柱撐在坡邊、有長木梯的 `빈민민가01`；屋頂是紅、綠、棕、褐色拼補的半圓陶瓦 |
| `houses.py` | 拱窗和藍色曼薩爾屋頂的透天住宅 `town_house()`。還沒登記，城裡的 `민가01` 目前由 `refine.py` 精修 |
| `paving.py` | 地面：街道和廣場的石磚做出凹凸和磨損，草地會長草，修剪過的草坪較暗、草較少，貧民區保留淡紫灰的岩石 |

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_lighthalzen.py MADE DOWNLOADS [DOWNLOADS ...]
$blender --python lighthalzen/_build.py -- SRC/lighthalzen_original.glb PICTURES REFINED MADE OUT/lighthalzen.glb --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/lighthalzen.walk
$blender --python check_city.py -- SRC/lighthalzen_original.glb OUT/lighthalzen.glb SRC/lighthalzen.walk
python town_light.py SRC lighthalzen OUT/lighthalzen.glb OUT/lighthalzen_lit.glb <town_light.txt 裡 lighthalzen 那行的選項>
```

| `_build.py` 的選項 | 作用 |
| --- | --- |
| `--blend FILE.blend` | 另存 Blender 檔 |
| `--keep-ground` | 地面改用 `ground.remake_town()`，不跑 `paving.py` |
| `--cap N` | 精修貼圖的最大邊長，預設 512；法線圖減半，照片材質可到兩倍 |
| `--only NAME ...` | 只放列出的手工模型，其餘照自動精修 |

- `../grade_lighthalzen.py`：石牆 `lhz_stone`、飾邊 `lhz_trim`、屋頂鋅板 `lhz_zinc`、貧民區灰泥 `lhz_plaster`、舊木板 `lhz_planks`、陶瓦 `lhz_tile` 由照片調色。路燈玻璃 `lattice_lhz_lamp` 由普隆德拉的 `lattice_pron_lamp` 改成黃色，MADE 裡要先有普隆德拉的貼圖；行道樹和綠籬用 `make_plants.py` 做的 `pron_tree_leaves`。
- `../town_light.txt`：地面染色再提亮兩成；漆件略暗，陶瓦和樹葉偏黃綠並提亮；編號 4089 的地面圖壓暗到 0.76；水偏青藍（紅 0.67、綠 3.7、藍 4.7）；白天的光乘 0.6。

## 從哪裡開始看

`_build.py` 的 `main()` → `kit.py` 的 `stack()` → `walls.py`。

## 怎麼修改

- 檔名跟別的資料夾撞名的模型，用 `@stands_for("檔名", folder="리히타르젠")` 指定資料夾。
- `houses.py` 要啟用時，替 `town_house()` 加上 `@stands_for("민가01")`，先用 `../originals.py` 的 `compare` 比過外觀。
- 用 `../preview.py --town lighthalzen` 看單一模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
