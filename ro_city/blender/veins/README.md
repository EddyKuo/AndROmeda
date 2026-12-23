# ro_city/blender/veins

菲音斯（`veins`）的手工模型，是一個 Python 套件：灰泥和砂岩方屋、圓頂屋、方形帳篷、仙人掌和綠洲的樹。用 `build_city.py --refine` 組城，神殿、旅館、飛空艇碼頭等其餘模型自動精修。

![菲音斯](../../../docs/images/town_veins.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`SPRINGS` 是空的，綠洲和小溪用原版的水層。仙人掌登記在 `MODELS`，不會隨風搖 |
| `look.py` | 材質：白灰泥、圓頂灰泥、黃砂岩、亞麻布、仙人掌皮、藍綠釉煙囪、天窗玻璃 |
| `houses.py` | 砂岩方屋 `민가박스01`、灰泥方屋 `민가박스02`、有圓窗和陶煙囪的圓頂屋 `민가돔`、圓頂接長拱廳的 `민가01`（附遮陽布和天窗）。原圖畫的窗改成真的開口 |
| `tents.py` | 方形帳篷 `텐트02`：三面半的亞麻布牆、下垂的屋頂、中央立柱和排煙口 |
| `cacti.py` | 兩臂的高仙人掌 `선인장`、圓桶仙人掌 `선인장02`、開花的 `선인장03`，有稜線和短刺 |
| `trees.py` | 綠洲的樹 `라헬/나무01`：彎曲分叉的樹幹和灰橄欖色樹葉。跟別城的樹撞檔名，用完整 GRF 路徑登記 |

`PICTURES`、`LEAVES` 沒有內容，這座城不必跑 `take_pictures.py`。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_veins.py DOWNLOADS MADE MADE
$blender --python build_city.py -- SRC/veins_original.glb MADE OUT/veins.glb --refine PICTURES REFINED --made veins=SRC/veins_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/veins.walk
$blender --python check_city.py -- SRC/veins_original.glb OUT/veins.glb SRC/veins.walk
python town_light.py SRC veins OUT/veins.glb OUT/veins_lit.glb <town_light.txt 裡 veins 那行的選項>
```

- `--made veins=…` 不能省：`라헬/나무01` 在原版屬於建築層，只有經過借用這一步才會換成 `trees.py` 的樹。
- 本套件沒有 `remake_ground()`，地面走 `ground.remake_town()`。
- `../grade_veins.py`：`ven_plaster`、`ven_dome` 用灰泥照片 `clay_plaster`，`ven_canvas` 用亞麻布 `moc_canvas`，`ven_sand`、`ven_cactus` 用 MADE 裡的 `cream_brick`、`bamboo_green` 調色；窗裡透出的房間 `lattice_ven_room` 由程式畫；樹葉 `ven_olive` 由 `pron_tree_leaves` 改色，要先跑過 `make_plants.py`。
- `../town_light.txt`：地面染色偏橘黃（1.15、0.9、0.75），像原版的沙塵色；白天的光乘 0.69，飽和度 1.1。

## 從哪裡開始看

`houses.py` 的 `wall()` 和 `box_body()`，圓頂從 `dome_shell()` 看。

## 怎麼修改

- 帳篷裡面可以走，布牆只能比原版往內縮一點點，改完跑 `../check_city.py`。
- 用 `../preview.py --town veins` 看單一模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
