# ro_city/blender/alberta

艾爾貝塔（`alberta`）的手工模型，是一個 Python 套件：白灰牆藍瓦的民宅和商店、碼頭設施、棕櫚和地面。帆船、別墅、酒館和小物件沒有手工版，建城時借普隆德拉、斐揚的模型，借不到的交給 `refine.py` 自動精修。

![艾爾貝塔](../../../docs/images/town_alberta.jpg)

左邊是原版，右邊是 3D 版：

![艾爾貝塔：原版與 3D 版](../../../docs/images/compare_alberta.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和裝飾器 `stands_for`；`remake_ground()` 把地面交給 `paving.py` |
| `look.py` | 全城共用的材質和零件：開窗的白灰牆、窗框、石頭牆腳、牆角石、山牆、六角塔身、線腳、屋頂小窗 |
| `houses.py` | 民宅四種：折腰屋頂的 `민가2`、六角塔屋 `민가3`、筒形屋頂的 `민가4`、兩翼夾一座六角塔的 `민가1` |
| `shops.py` | 道具店 `도구점`、武器店 `무기점`、旅館 `여관`、商人協會 `상인협회` |
| `harbor.py` | 碼頭：岸邊的路緣石 `블럭`、繫船柱 `항구기둥`、藍色柵欄 `울타리`、藍門 `파란문` 和棕門 `벌건문`、起重機 `크레인`、燈塔 `등대` |
| `garden.py` | 棕櫚 `나무07`：八片長葉、八片短葉，三種變化 |
| `paving.py` | 地面：石板和卵石路依原圖的明暗做出凹凸和磨損，`숲속바닥` 草地換成會長草的地面，碼頭牆面用精修過的原圖 |

`PICTURES` 有 `al_door_blue`、`al_door_brown`、`al_sign_tool`（道具店招牌）和樹皮 `al_palm_bark`，`LEAVES` 有棕櫚葉 `al_palm_leaf`，都由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_alberta.py MADE DOWNLOADS [DOWNLOADS ...]
$blender --python take_pictures.py -- SRC/alberta_original.glb MADE
$blender --python build_town.py -- SRC/alberta_original.glb PICTURES REFINED MADE OUT/alberta.glb --made alberta=SRC/alberta_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/alberta.walk --ground alberta
$blender --python check_city.py -- SRC/alberta_original.glb OUT/alberta.glb SRC/alberta.walk
python town_light.py SRC alberta OUT/alberta.glb OUT/alberta_lit.glb <town_light.txt 裡 alberta 那行的選項>
```

- `../grade_alberta.py`：把 Poly Haven 照片調成原版的顏色，再加上海邊的斑駁和雨痕，做出白灰牆 `al_wall`、灰石 `al_stone`、碼頭石 `al_quay`、藍漆木 `al_blue_wood`、起重機鋼材 `al_crane` 等材質。屋瓦 `al_roof`、`al_roof_dark` 由 MADE 裡的 `roof_slate` 調色，所以要先跑過 `../grade_west.py`。
- `../town_light.txt`：地面乘上原版每格的染色；水壓低紅色、藍色乘 2.6；屋瓦 `al_roof` 調深、調藍；白天的光乘 0.85，飽和度 1.1。

## 從哪裡開始看

`look.py` 的 `wall()` 和 `hex_tower()` → `houses.py` 的 `house_gambrel()`。

## 怎麼修改

- 新模型用 `@stands_for("原版檔名")` 登記，寫法見 [../prontera/README.md](../prontera/README.md)。
- 用 `../preview.py --town alberta` 看單一模型，用 `../originals.py` 的 `compare` 跟原版並排比。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
