# ro_city/blender/prontera

普隆德拉（`prontera`）的手工模型，是一個 Python 套件。`towns.py` 載入這個資料夾的每個模組，模組在 import 時把自己的模型登記進 `__init__.py` 的 `MODELS` 或 `PLANTS`。其他城也借用這裡的模型和零件。

![普隆德拉](../../../docs/images/town_prontera.jpg)

左邊是原版，右邊是 3D 版：

![普隆德拉：原版與 3D 版](../../../docs/images/city_prontera.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC`，以及裝飾器 `stands_for(*names, symmetric=False, plant=False)` |
| `kit.py` | 西式城鎮的共用零件和材質：木構架、屋瓦、窗、線腳、城堡石材 |
| `castle.py` | 城堡正面 `프론테라성입구`、城牆 `성_성벽`、塔 `성_기둥`、城門 `성_앞문`、橋 `성_다리` |
| `church.py` | 大教堂 `대성당`、圖書館 `도서관`、商人公會 `상인협회01`、`상인협회02` 和墓碑 `무덤01`、`무덤03` |
| `guilds.py` | 劍士公會館 `검사협회`、酒館 `주점`、交易所 `교역소`、鐘樓門 `시계탑`、內城牆 `시계탑벽`、門柱 `후문기둥`、門邊崗哨 `입구초소` |
| `houses.py` | 民宅 `민가01`～`민가04`、倉庫 `창고`、旅館 `여관` |
| `shops.py` | 中央廣場周圍的武器店 `무기점`、道具店 `도구점`、職業介紹所 `직업소개소`、騎士團 `기사단` |
| `props.py` | 路燈、旗幟、門、噴水池 `분수대`、攤位 `상점01`～`상점05`、長椅、布告欄、指標、木桶、木箱、推車、柵欄、拱門等小物件 |
| `garden.py` | 街樹 `나무01`（四種變化）、樹穴 `나무받침`、噴水池周圍的花圃 `둥근꽃밭` 和路緣石 `바닥블럭` |

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)，材質和裁圖在共用的準備步驟裡就做好了。

```text
$blender --python build_city.py -- SRC/prontera_original.glb MADE OUT/prontera.glb
$blender --python check_city.py -- SRC/prontera_original.glb OUT/prontera.glb SRC/prontera.walk
python town_light.py SRC prontera OUT/prontera.glb OUT/prontera_lit.glb <town_light.txt 裡 prontera 那行的選項>
```

- 屋瓦和城堡石由 `../grade_west.py` 做，樹葉和花由 `../make_plants.py` 做，其餘照片由 `../grade_textures.py` 調色。
- 地面用 `../ground.py` 的 `paved_town()`；護城河岸的石頭由 `stony_bank()` 一顆顆保留。
- `../town_light.txt`：地面染色提亮四成多；紅瓦 `roof_clay` 調暗；護城河水幾乎去掉紅色、藍色乘 1.65；噴水池的水偏藍紫；白天的光乘 1.06。

## 從哪裡開始看

`__init__.py` 的 `stands_for` → `kit.py` → 任一個建築模組。單位和方向沿用 `../builder.py`：一格為單位、z 朝上、正面朝南。

## 怎麼修改

- 新模型寫成一個函式，用 `@stands_for("原版模型名")` 標出它取代哪個原版模型（檔名不含 `.rsm`）；左右對稱的加 `symmetric=True`，植物加 `plant=True`。
- 新模組直接放在這個資料夾，檔名不要以 `_` 開頭；開發時可用 `RO_TOWN_MODULES=houses,shops` 只載入部分模組。
- 改完用 `../preview.py` 看單一模型，再用 `../build_city.py` 組城、`../check_city.py` 檢查擋路。
- 改 `kit.py` 會影響借用它的其他城，也要重建那些城來看。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
