# ro_city/blender/yuno

朱諾（`yuno`）的手工模型，是一個 Python 套件：浮島邊緣的岩壁、城牆和小塔、廣場的高架步道、新月路燈、秋色樹和灌木。用 `build_city.py --refine` 組城，民宅、商店和圖書館等其餘模型自動精修。

![朱諾](../../../docs/images/town_yuno.jpg)

左邊是原版，右邊是 3D 版：

![朱諾：原版與 3D 版](../../../docs/images/compare_yuno.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`SYMMETRIC` 和 `stands_for`；`PICTURES`、`LEAVES` 是空的，雕花改由 `../grade_yuno.py` 裁；`remake_ground()` 把地面交給 `floor.py` |
| `look.py` | 材質：石灰岩、花崗岩、黃銅、秋葉和各種線腳色調；`tower_glass()` 是小塔白天暗、夜裡亮的玻璃 |
| `parts.py` | 雕刻零件：依剖面拉出的線腳、尖拱窗格、照輪廓切出的浮雕板、圓頭瓦、圓環 |
| `walls.py` | 城牆 `유노_성벽3`（長）、`유노_성벽2`（短）、`유노_성벽1`（轉角），六角小塔 `유노_성탑`，路緣石 `유노_블럭` |
| `arcade.py` | 廣場周圍的高架步道 `유노_박물관기둥1` 和尾端 `유노_박물관기둥2`：有凹槽的五角墩柱、拱、雕花飾帶和石板走道 |
| `cliffs.py` | 浮島邊緣的岩壁 `유노_절벽3` 和轉角 `유노_절벽2`；上面可走的平面維持原版 |
| `lamps.py` | 新月路燈 `유노_가로등`：石墩、斜石桿、方形玻璃燈和黃銅新月 |
| `garden.py` | 棕葉樹 `유노_나무1`、紅楓 `유노_나무2`、黃楓 `유노_나무3`，三種灌木 `유노_덤블1`、`유노_덤블2`、`유노_덤불3` |
| `floor.py` | 地面：保留原圖的石板、紋章和顏色，依貼圖種類加上石材、泥土或岩石的紋理和凹凸 |

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_yuno.py PICTURES MADE MADE DOWNLOADS [DOWNLOADS ...] [--only NAME ...]
$blender --python build_city.py -- SRC/yuno_original.glb MADE OUT/yuno.glb --refine PICTURES REFINED --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/yuno.walk
$blender --python check_city.py -- SRC/yuno_original.glb OUT/yuno.glb SRC/yuno.walk
python town_light.py SRC yuno OUT/yuno.glb OUT/yuno_lit.glb <town_light.txt 裡 yuno 那行的選項>
```

- `../grade_yuno.py` 的參數依序是原版貼圖、有 `pron_tree_leaves` 的資料夾、輸出資料夾和一個以上的下載資料夾，前面指令的第二、三個參數用同一個。它做三類圖：照片調色的石材（`yuno_stone`、`yuno_ashlar`、`yuno_rock`、`yuno_slab`、`yuno_masonry`、`yuno_limestone`、`yuno_granite`、`yuno_scale`），從原版貼圖裁出的雕花（`yuno_crest`、`yuno_lily`、`yuno_tracery`、`lattice_yuno_tower`、`lattice_yuno_lamp` 等），以及秋色樹葉和灌木葉（`yuno_leaves_*`、`yuno_bush_*`）。
- `../town_light.txt`：只有地面乘上原版每格的染色，白天的光乘 0.85。

## 從哪裡開始看

`parts.py` 的 `run()` 和 `plate()` → `walls.py` 的 `wall()`、`turret()`。

## 怎麼修改

- 岩壁頂面和步道是角色會走的地方，高度不能動。城牆在人的高度不要突出原版牆面。
- 用 `../preview.py --town yuno` 看單一模型，再組城並跑 `../check_city.py`。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
