# ro_city/blender/izlude

依斯魯得島（`izlude`）的手工模型，是一個 Python 套件：石橋、劍士公會、街樹和地面規則。城裡其餘建築大多借普隆德拉和斐揚的模型，用 `build_town.py --hand` 組城。

![依斯魯得](../../../docs/images/town_izlude.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`SCATTER = True`、`TUFT_DENSITY = 1.0` 決定撒草叢和密度 |
| `look.py` | 地面規則 `GROUND`：`프론절벽` 岩壁有自己的起伏和顏色，其餘用 `ground.paved_town()`，石板再乘 `PALE` 調回原版的淺色；地面圖存 512 |
| `bridges.py` | `iz_bridge01`、`이즈루드다리` 兩種石橋：橋墩、橋面和欄杆 |
| `guild.py` | 劍士公會 `검사길드`：木構架大廳、兩側半八角形的翼樓、掛騎士圖的門廊和木板屋頂。`sword()` 做兩把斜倚在翼樓上的彎刀大劍，有金色護手和暗紅木握把 |
| `garden.py` | `리히타르젠/나무02`、`나무01` 兩種圓錐形街樹，各三種變化，借 `prontera/garden.py` 的枝葉卡片樹 |

`guild.py` 的 `slab()` 把 (x, z) 平面上的輪廓拉成一塊有厚度的板，正反面的邊緣依 `edge` 倒角並磨亮。劍的護手、鉚釘和握把都用它做。

兩種樹和普隆德拉、斐揚的植物撞短檔名，所以用完整 GRF 路徑登記（`build_city.maker_name` 先看路徑再看短檔名）。

`PICTURES` 有 `iz_corbel`、`iz_guild_gate`、`iz_guild_front`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
$blender --python take_pictures.py -- SRC/izlude_original.glb MADE
$blender --python build_town.py -- SRC/izlude_original.glb PICTURES REFINED MADE OUT/izlude.glb --made izlude=SRC/izlude_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/izlude.walk --hand
$blender --python check_city.py -- SRC/izlude_original.glb OUT/izlude.glb SRC/izlude.walk
python town_light.py SRC izlude OUT/izlude.glb OUT/izlude_lit.glb <town_light.txt 裡 izlude 那行的選項>
```

- `izlude` 要放在第一個 `--made`，撞名時先用自己的。
- `--hand` 讓地面照手工城的方式重做（`ground.remake()` 加上本套件的 `GROUND`），再撒草叢。小島邊緣的石頭由 `ground.py` 的 `stony_bank()` 一顆顆保留。
- 依斯魯得島沒有自己的調色腳本，用的是普隆德拉那組材質（`../grade_textures.py`、`../grade_west.py`、`../make_plants.py`）。
- `../town_light.txt`：地面染色提亮一成左右；水壓低紅色、藍色乘 3；紅瓦 `roof_clay` 調暗，灌木 `bush` 調亮；白天的光乘 0.75。

## 從哪裡開始看

`guild.py` 的 `slab()` → `sword()`；地面看 `look.py` 的 `GROUND()`。

## 怎麼修改

- 新模型用 `@stands_for("原版檔名")` 登記，寫法見 [../prontera/README.md](../prontera/README.md)。
- 橋面是角色站的地方，高度要跟原版一樣。用 `../preview.py --town izlude` 看單一模型，再組城並跑 `../check_city.py`。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
