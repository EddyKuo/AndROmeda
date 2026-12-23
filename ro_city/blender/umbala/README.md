# ro_city/blender/umbala

汶巴拉（`umbala`）的手工模型，是一個 Python 套件，用自己的 `_build.py` 組城：樹上的木板走道、環樹平台、吊橋、繩欄和蓋住樹屋的長春藤。巨樹樹幹和茅草屋由 `refine.py` 精修。

![汶巴拉](../../../docs/images/town_umbala.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for` |
| `_build.py` | 組城主程式：放本套件的模型、借別城的模型、精修其餘的，再用 `jungle()` 重做地面；`KEEP_MOVING` 目前是空的 |
| `kit.py` | 零件：一片片鋪的木板地、圓木柱、繩索、繩結和纏繞的綁繩 |
| `walks.py` | 短走道 `움발라-짧은바닥`、方形平台 `움발라-바닥2`、環樹平台 `움발라-바닥`、吊橋 `움발라-나무다리1`、`움발라-나무다리2`、橋柱 `움발라-나무다리3`、欄杆柱 `움발라-바닥기둥`、繩欄 `움발라-바닥로프` |
| `garden.py` | 長春藤葉團：圓形 `움발라-나뭇잎1`、`움발라-나뭇잎3`，長形 `움발라-나뭇잎`、`움발라-나뭇잎2`，兩種形狀各有一個綠色、一個藍綠色的版本 |

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_umbala.py DOWNLOADS PICTURES MADE [NAME ...]
$blender --python umbala/_build.py -- SRC/umbala_original.glb PICTURES REFINED MADE OUT/umbala.glb --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/umbala.walk
$blender --python check_city.py -- SRC/umbala_original.glb OUT/umbala.glb SRC/umbala.walk
python town_light.py SRC umbala OUT/umbala.glb OUT/umbala_lit.glb <town_light.txt 裡 umbala 那行的選項>
```

- `_build.py` 另外接受 `--blend FILE.blend`。地面圖先寫到系統暫存資料夾，同時建好幾座城時各設一個 `TEMP`、`TMP`。
- `jungle()` 把原圖的綠色換成會長草的地面、淺灰崖壁換成岩石、褐色小徑換成泥土，地面圖縮成 512。
- `../grade_umbala.py`：木板 `um_planks`、`um_boards`、木柱 `um_pole`、`um_post`、樹皮 `um_bark`、茅草 `um_thatch` 由照片調色，繩子 `um_rope` 由程式畫，葉子 `um_ivy`、`um_ivy_blue` 取自 PICTURES 裡的原版貼圖。它會覆寫共用的 `grass_ground`、`cliff`、`earth_ground`、`path_ground`，MADE 一定要用汶巴拉專用的複本。
- `../town_light.txt`：水偏青並稍微透明；棧板 `um_planks` 和崖壁 `mossy_rock` 壓暗、偏綠；編號 3128 的葉子貼圖調成深青綠；`--afloat 개구리밥` 把沉在水面下的浮葉移到水面；白天的光乘 0.63，飽和度 1.17。

## 從哪裡開始看

`_build.py` 的 `main()` → `walks.py` 開頭的原版尺寸表 → `kit.py` 的 `boards()`。

## 怎麼修改

- 走道和橋是角色站的地板，頂面和外緣要跟原版完全一樣，多伸出一點就會擋路。改完跑 `../check_city.py`。
- 用 `../preview.py --town umbala` 看單一模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
