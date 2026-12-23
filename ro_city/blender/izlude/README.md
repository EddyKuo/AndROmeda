# ro_city/blender/izlude

依斯魯得島（`izlude`）的手工模型。整座城大多是普隆德拉和斐揚的模型，所以不走 `build_city.py`，而是：

```
blender --background --factory-startup --python build_town.py -- izlude_original.glb 圖片資料夾 精修圖資料夾 made資料夾 out.glb \
  --made izlude=izlude_source.json --made prontera=prontera_source.json --made payon=payon_source.json \
  --walk izlude.walk --hand
```

`izlude` 要放在第一個 `--made`，撞名時先用自己的。`--hand` 讓地面照手工城的方式重做（`ground.remake` 加上本套件的 `GROUND`），並依 `SCATTER`、`TUFT_DENSITY` 撒草叢。

| 檔案 | 內容 |
| --- | --- |
| `__init__.py` | `stands_for`、`MODELS`、`PICTURES` 等登記表；`SCATTER`、`TUFT_DENSITY` |
| `look.py` | `GROUND`：岩壁的起伏和顏色、石板調回原版的淺色、地面圖存 512 |
| `bridges.py` | `iz_bridge01`、`이즈루드다리` 兩種石橋 |
| `guild.py` | 劍士公會（`검사길드`） |
| `garden.py` | `리히타르젠/나무02`、`나무01` 兩種圓錐形街樹，借 `prontera/garden.py` 的枝葉卡片樹 |

兩種樹和普隆德拉、斐揚的植物撞短檔名，所以用完整 GRF 路徑登記（`build_city.maker_name` 先看路徑再看短檔名）。

`PICTURES` 列的圖（`iz_corbel`、`iz_guild_gate`、`iz_guild_front`）要先用 `take_pictures.py` 從使用者自己匯出的 `izlude_original.glb` 切到 made 資料夾。
