# ro_city/blender/geffen

吉芬（`geffen`）的手工模型，是一個 Python 套件：城中央的魔法塔、城牆、兩種民宅和香蕉樹。用 `build_city.py --refine` 組城，其餘建築借別城的手工版或自動精修。

![吉芬](../../../docs/images/town_geffen.jpg)

左邊是原版，右邊是 3D 版：

![吉芬：原版與 3D 版](../../../docs/images/compare_geffen.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`SPRINGS` 是空的，吉芬沒有水 |
| `look.py` | 材質：淡紫石、粉白塔石、紫灰石板瓦；`magic()` 是夜裡會發光的紫水晶，`aged()` 替牆面加風化，`within_original()` 把模型稍微縮小，突出物才不會擋路 |
| `tower.py` | 吉芬塔 `법사길드`：五層六角塔身、石緣、暗槽、玫瑰窗、嵌寶石的深門廊和扶壁；魔法學校旁的浮空水晶 `크리스탈` |
| `walls.py` | 有垛口的城牆 `성벽01`、平頂城牆 `성벽02`、六角望樓 `성벽망루`、崗哨 `성벽초소`、大台階 `계단` |
| `houses.py` | 附側屋的雙層民宅 `민가02`、四角有六角小塔的大屋 `민가01` |
| `trees.py` | 香蕉樹 `나무07`：環紋莖和會彎的闊葉，四種變化 |

`PICTURES` 有塔的玫瑰窗 `lattice_gef_rose` 和望樓地板 `gef_rose_floor`，`LEAVES` 有 `gef_leaf`、`gef_leaf_young`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_geffen.py MADE MADE
$blender --python take_pictures.py -- SRC/geffen_original.glb MADE
$blender --python build_city.py -- SRC/geffen_original.glb MADE OUT/geffen.glb --refine PICTURES REFINED --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/geffen.walk
$blender --python check_city.py -- SRC/geffen_original.glb OUT/geffen.glb SRC/geffen.walk
python town_light.py SRC geffen OUT/geffen.glb OUT/geffen_lit.glb <town_light.txt 裡 geffen 那行的選項>
```

- 本套件沒有 `remake_ground()`，地面走 `ground.remake_town()`：精修過的原圖，草地處會長草。
- `../grade_geffen.py`：沒有新下載，用 MADE 裡的 `roof_slate`、`blocks`、`castle_stone` 調出 `gef_slate`、`gef_lilac`、`gef_tower`。前後兩個參數可以是同一個資料夾。
- `../town_light.txt`：地面乘上原版染色再壓暗、偏紫（0.74、0.65、0.70），精修過的屋頂也調成淡紫色；白天的光乘 0.85，飽和度 1.1。

## 從哪裡開始看

`tower.py` 的 `Tier` 和 `tower()`，再看 `look.py` 的材質。

## 怎麼修改

- 台階是角色會走的地方，每一階維持原版高度。
- 用 `../preview.py --town geffen` 看單一模型，再組城並跑 `../check_city.py`。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
