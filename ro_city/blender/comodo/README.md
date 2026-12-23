# ro_city/blender/comodo

克魔島（`comodo`）的手工模型，是一個 Python 套件：海蝕洞裡的木棧道、水中木樁、闊葉樹和地面。賭場、舞臺、民宅等其餘模型借別城的手工版或自動精修。

![克魔島](../../../docs/images/town_comodo.jpg)

左邊是原版，右邊是 3D 版：

![克魔島：原版與 3D 版](../../../docs/images/compare_comodo.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`remake_ground()` 先把倒放的棧道翻正，再呼叫 `floor.py` |
| `boardwalk.py` | 木棧道 `해변가_나무판1`（8×8 格）和切角平台 `해변가_나무판2`：木板一片一片鋪，有縫隙、釘頭和側邊封板；漂流木樁 `해변가_나무기둥1`；`right_way_up()` 處理原版上下顛倒擺放的階梯棧道 |
| `trees.py` | 三種海邊的樹 `해변마을 나무01`、`해변마을 나무02`、`해변마을 나무03` 和香蕉樹 `나무07`，葉片沿葉脈摺起、往下垂，各三種變化 |
| `floor.py` | 地面：依原圖顏色分出淺色沙灘、山坡乾草和洞穴岩壁，各自換上照片的紋理，乾草處會長草 |

`PICTURES` 有各種樹皮 `cmd_bark_*` 和果串 `cmd_pod`，樹葉登記在 `LEAVES`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_comodo.py DOWNLOADS MADE
$blender --python take_pictures.py -- SRC/comodo_original.glb MADE
$blender --python build_town.py -- SRC/comodo_original.glb PICTURES REFINED MADE OUT/comodo.glb --made comodo=SRC/comodo_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/comodo.walk --ground comodo
$blender --python check_city.py -- SRC/comodo_original.glb OUT/comodo.glb SRC/comodo.walk
python town_light.py SRC comodo OUT/comodo.glb OUT/comodo_lit.glb <town_light.txt 裡 comodo 那行的選項>
```

- `../grade_comodo.py`：五組材質 `cmd_planks`（棧板）、`cmd_pile`（木樁）、`cmd_sand`、`cmd_rock`、`cmd_grass`，照片調成原版的平均色，再加日曬褪色和水痕。
- `../town_light.txt`：克魔島用 `--own`，整天固定用原版地圖的紫藍色光（亮度乘 0.58），沒有日夜和天氣，燈的亮度是 0.15。原版畫在地面的彩色光疊回地面，每格染色偏藍（0.85、1.0、1.2）。水的顏色大幅調亮、偏綠，並且比較透明（透明度乘 0.6）。飽和度 1.1。

## 從哪裡開始看

`boardwalk.py` 的 `deck()`、`trees.py` 的 `leaf()`、`floor.py` 的 `_parts()`。

## 怎麼修改

- 棧道是角色站的地板，板面要維持原版高度，改完一定要跑 `../check_city.py`。
- 用 `../preview.py --town comodo` 看單一模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
