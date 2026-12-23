# ro_city/blender/rachel

拉赫的手工模型，是一個 Python 套件。拉赫用 `build_town.py --hand` 組：`--made rachel=…` 放第一個，沒在這裡做的模型借普隆德拉、斐揚的手工版或交給自動精修。

## 內容

- `__init__.py`：`MODELS`、`PLANTS`、`PICTURES`、`SYMMETRIC`、`stands_for`；`SCATTER`、`TUFT_DENSITY` 決定草地撒不撒草叢。key 一律用完整的 GRF 路徑（`data/model/라헬/나무01.rsm`），因為拉赫的檔名（`나무01`、`벤치`、`가로등`）跟別城的模型撞名。
- `look.py`：地面規則 `GROUND`（圓石路、神殿石板、乾草地、岩壁），`ground.remake` 會呼叫它。
- `walls.py`：城牆（`마을외벽04`、`06`）和圓頂塔樓（`마을외벽02`）。
- `domes.py`：市集屋頂上的八角木板圓頂（`지붕01`）。
- `props.py`：路燈（`가로등02`）。
- `garden.py`：高地老樹（`나무01`）和兩種枯樹（`나무02`、`나무03`）。

## 怎麼修改

- 尺寸照原版：`originals.py describe` 量出來的數字寫在各模組開頭。
- 原版畫上的花紋（塔樓的藍三角、圓頂下的雕花帶）用 `take_pictures.py` 從原版貼圖切出來，登記在 `PICTURES`，不進 git。
- 改完用 `../preview.py --town rachel` 看單一模型，再組城並跑 `../check_city.py`。

## 相關文件

- 245 其餘主城和村鎮的 3D 重建（未公開）
- 244 普隆德拉 3D 重建（未公開）
