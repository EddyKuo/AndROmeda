# ro_city/blender/prontera

普隆德拉的手工模型，是一個 Python 套件。`towns.py` 載入這個資料夾的每個模組，模組在 import 時把自己的模型登記進 `__init__.py` 的 `MODELS` 或 `PLANTS`。

## 內容

- `__init__.py`：`MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC`，以及登記用的裝飾器 `stands_for(*names, symmetric=False, plant=False)`。
- `kit.py`：西式城鎮的共用零件（木構架、小屋瓦、城堡石材）和材質。
- `castle.py`：城堡、橋、城牆、塔和城門。
- `church.py`：大教堂、圖書館、商人公會和墓地。
- `guilds.py`：公會館、酒館、交易所、鐘樓門和內城牆。
- `houses.py`：民宅、倉庫和旅館。
- `shops.py`：中央廣場周圍的商店和會館。
- `props.py`：路燈、門、噴水池、攤位、招牌、木桶、拱門等小物件。
- `garden.py`：樹、樹穴、噴水池周圍的花圃和路緣。

## 從哪裡開始看

`__init__.py` 的 `stands_for` → `kit.py` → 任一個建築模組。單位和方向沿用 `../builder.py`：一格為單位、z 朝上、正面朝南。

## 怎麼修改

- 新模型寫成一個函式，用 `@stands_for("原版模型名")` 標出它取代哪個原版模型（檔名不含 `.rsm`）；左右對稱的加 `symmetric=True`，植物加 `plant=True`。
- 新模組直接放在這個資料夾，檔名不要以 `_` 開頭；開發時可用 `RO_TOWN_MODULES=houses,shops` 只載入部分模組。
- 改完用 `../preview.py` 看單一模型，再用 `../build_city.py` 組城、`../check_city.py` 檢查擋路。

## 相關文件

- 244 普隆德拉 3D 重建：做法、結果與驗證（未公開）
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
