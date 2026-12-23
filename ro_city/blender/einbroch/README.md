# ro_city/blender/einbroch

艾音布羅克（`einbroch`）的手工模型，是一個 Python 套件：鉚釘鋼板的廠房和民宅、管線、煙囪、路燈、行道樹和鋼鐵地面。飛空艇、機場、旅館等地標保留原版造型，由 `refine.py` 精修。

![艾音布羅克](../../../docs/images/town_einbroch.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC`。`KEEP_MOVING` 記錄保留原版會動零件的模型，由 `stands_for(..., keep_moving=True)` 登記；`remake_ground()` 鋪地面後再縮圖 |
| `reskin.py` | 照原版模型的每個面重蓋建築：鋼板、接縫的壓條和鉚釘、浪板屋頂；原圖畫窗戶的地方裝上夜裡會亮的窗，畫黃黑條紋的地方做成警示帶 |
| `factories.py` | 登記用 `reskin.py` 重蓋的 24 種建築：廠房 `공장*`、民宅 `민가01`～`민가04`、增建 `증축건물01`～`증축건물06`、檢查哨 `검문소건물`。有風扇或齒輪的 7 種保留原版的轉動零件 |
| `kit.py` | 零件：鉚釘鋼板、管子和法蘭、窗、鋼門、百葉、爬梯、警示帶、工字梁、桁架 |
| `props.py` | 路燈 `가로등`、木箱 `박스02`～`박스04`、貨櫃 `박스01`、水管 `gl_파이프1`、`gl_파이프3`、`gl_파이프4`、風管 `굴뚝03`～`굴뚝05`、圓槽 `굴뚝01`、高煙囪 `굴뚝02`、鋼架 `철골구조물`、長椅 `벤치01` |
| `garden.py` | 種在鋼製花盆裡的行道樹 `나무01`，秋褐色的葉子分層伸展，三種變化 |
| `floor.py` | 地面：先跑 `ground.remake_town()`，再替石磚和鋼板地面做出凹凸、縫隙髒污和磨損 |
| `smaller.py` | 把精修過的原版貼圖縮成 512 以節省顯示記憶體，`LANDMARKS` 列的地標維持原尺寸 |

`PICTURES` 有路燈面板 `ein_lamp_panel`，`LEAVES` 有 `ein_leaves`、`ein_twigs`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_einbroch.py "DOWNLOADS[;DOWNLOADS...]" MADE
$blender --python take_pictures.py -- SRC/einbroch_original.glb MADE
$blender --python build_town.py -- SRC/einbroch_original.glb PICTURES REFINED MADE OUT/einbroch.glb --made einbroch=SRC/einbroch_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/einbroch.walk
$blender --python check_city.py -- SRC/einbroch_original.glb OUT/einbroch.glb SRC/einbroch.walk
python town_light.py SRC einbroch OUT/einbroch.glb OUT/einbroch_lit.glb <town_light.txt 裡 einbroch 那行的選項>
```

- `--made einbroch=…` 就會用到本套件的 `remake_ground()`，不必再加 `--ground`。
- `smaller.py` 用路徑裡的 `/refined/` 辨認精修圖，所以 REFINED 資料夾的名稱要取作 `refined`，否則不會縮圖。
- `../grade_einbroch.py`：鋼板 `ein_wall`、剝漆 `ein_peel`、鐵 `ein_iron`、管子 `ein_pipe`、鏽 `ein_rust`、浪板 `ein_corrugated`、防滑鋼板 `ein_tread`、木板 `ein_planks` 由照片調色；警示條紋 `ein_hazard`、窗 `lattice_ein_window`、`lattice_ein_wide` 和燈罩 `lattice_ein_lamp` 由程式畫。
- `../town_light.txt`：用 `--tint 1.2` 保留日夜，把原版偏紅的太陽光染上去；原版畫在地面的彩色光白天也看得到；水壓低紅色、藍色乘 2.2；白天的光乘 0.5。

## 從哪裡開始看

`reskin.py` 的 `Reskin` → `factories.py`。`kit.py` 開頭有座標和零件的說明。

## 怎麼修改

- 單獨預覽 `reskin.py` 的建築時，把環境變數 `RO_EIN_LIBRARY` 指到 `../originals.py` 的 `library` 存出的 `.blend`。
- 牆面突出不要超過 0.05 格，`../check_city.py` 才不會多出擋路的格子。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
