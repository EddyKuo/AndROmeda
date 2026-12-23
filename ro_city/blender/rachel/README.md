# ro_city/blender/rachel

拉赫（`rachel`）的手工模型，是一個 Python 套件：城牆、塔樓、市集圓頂、路燈、樹和地面規則。用 `build_town.py --hand` 組城，沒在這裡做的模型借普隆德拉、斐揚的手工版或交給自動精修。

![拉赫](../../../docs/images/town_rachel.jpg)

左邊是原版，右邊是 3D 版：

![拉赫：原版與 3D 版](../../../docs/images/compare_rachel.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`SCATTER = True`、`TUFT_DENSITY = 0.8` 決定撒草叢和密度。拉赫的檔名（`나무01`、`벤치`、`가로등`）跟別城撞名，所以用前綴 `R` 組成完整 GRF 路徑登記（`data/model/라헬/나무01.rsm`） |
| `look.py` | 地面規則 `GROUND`：圓石路、神殿石板、乾草地、岩壁，`ground.remake()` 會呼叫它 |
| `walls.py` | 下寬上窄、有圓頭垛口的城牆 `마을외벽04`，開了門洞的 `마을외벽06`，圓頂八角塔樓 `마을외벽02` |
| `domes.py` | 市集屋頂上的八角木板圓頂 `지붕01` |
| `props.py` | 路燈 `가로등02`，燈罩用普隆德拉的 `lattice_pron_lamp` |
| `garden.py` | 高地老樹 `나무01`（三種變化）和兩種枯樹 `나무02`、`나무03`（各兩種變化） |

`PICTURES` 有圓頂下的雕花帶 `rc_frieze` 和塔樓的藍三角飾帶 `rc_band`，`LEAVES` 有 `rc_twigs`，由 `take_pictures.py` 從原版貼圖裁出，不進 git。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_rachel.py MADE
$blender --python take_pictures.py -- SRC/rachel_original.glb MADE
$blender --python build_town.py -- SRC/rachel_original.glb PICTURES REFINED MADE OUT/rachel.glb --made rachel=SRC/rachel_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/rachel.walk --hand
$blender --python check_city.py -- SRC/rachel_original.glb OUT/rachel.glb SRC/rachel.walk
python town_light.py SRC rachel OUT/rachel.glb OUT/rachel_lit.glb <town_light.txt 裡 rachel 那行的選項>
```

- `rachel` 要放在第一個 `--made`。
- `../grade_rachel.py`：用 MADE 裡現有的照片，依原版平均色調出城牆 `rc_wall`、牆頂石 `rc_cap`、圓頂 `rc_dome`、木板 `rc_boards`，要先跑過 `../grade_west.py`。
- `../town_light.txt`：地面乘上原版每格的染色；水池的水調亮、偏藍紫；白天的光乘 0.8。

## 從哪裡開始看

`walls.py` 開頭的尺寸說明 → `wall_run()` 和 `wall_tower()`；地面看 `look.py` 的 `GROUND()`。

## 怎麼修改

- 尺寸照原版：用 `../originals.py` 的 `describe` 量，數字寫在各模組開頭。
- 改完用 `../preview.py --town rachel` 看單一模型，再組城並跑 `../check_city.py`。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
