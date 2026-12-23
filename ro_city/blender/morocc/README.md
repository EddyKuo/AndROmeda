# ro_city/blender/morocc

夢羅克（`morocc`）的手工模型，是一個 Python 套件：城堡、民宅、公會、椰棗樹和沙地。建築沿用原版的牆面位置，再替畫在牆上的門窗和牆腳加上立體的石作。

![夢羅克](../../../docs/images/town_morocc.jpg)

左邊是原版，右邊是 3D 版：

![夢羅克：原版與 3D 版](../../../docs/images/compare_morocc.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for`；`remake_ground()` 把地面交給 `floor.py` |
| `kit.py` | `remake()` 讀原版模型，把每一面重做一次：牆面沿用精修過的原圖（`moc_pic<編號>`），畫上去的窗加石窗臺、夜裡發光，並依位置合併成窗戶的燈；門改成有石框的木板門，再加上石腳和線腳，屋頂鋪石板瓦。哪張圖要加什麼由 `DOORS`、`LEDGES`、`PLINTH`、`SLATE` 決定；`PHOTO` 可以指定整面牆改用照片，目前是空的 |
| `buildings.py` | 登記用 `kit.remake()` 重做的 17 種建築：民宅 `민가01a`～`민가01c`、`민가02a`、`민가02b`、`민가03`，城堡 `성_벽`、`성_다리`、`성_기둥`、`성_홀`、`성_중앙`、`성_후문`、`성_입구`，以及旅館 `여관`、武器店 `무기점`、傭兵公會 `용병길드`、詩人公會 `바드길드` |
| `palms.py` | 椰棗樹 `야자수01`（高，樹冠下掛著枯葉）和 `야자수02`（矮，葉色較綠），各三種變化 |
| `floor.py` | 地面：依顏色分出沙地和石板，沙地換成照片的沙紋，石板保留原圖並做出凹凸 |

酒館 `술집`、地毯帳篷 `카펫상점` 和其他小物件由 `refine.py` 精修。`PICTURES` 有兩種樹皮 `moc_bark_ring`、`moc_bark_scale`，`LEAVES` 有 `moc_frond`、`moc_frond_dry`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_morocc.py DOWNLOADS MADE SRC/morocc_original.glb REFINED
$blender --python take_pictures.py -- SRC/morocc_original.glb MADE
$blender --python build_town.py -- SRC/morocc_original.glb PICTURES REFINED MADE OUT/morocc.glb --made morocc=SRC/morocc_source.json --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/morocc.walk --ground morocc
$blender --python check_city.py -- SRC/morocc_original.glb OUT/morocc.glb SRC/morocc.walk
python town_light.py SRC morocc OUT/morocc.glb OUT/morocc_lit.glb <town_light.txt 裡 morocc 那行的選項>
```

- `../grade_morocc.py` 的後兩個參數要一起給或一起省略。給了才會把精修過的原版貼圖複製成 `moc_pic<編號>`，`kit.py` 的牆面都用這些圖，所以要先跑完 `refine_pictures.py`。
- 它也把照片調成 `moc_sandstone`、`moc_plaster`、`moc_plaster_dark`、`moc_canvas`、`moc_cracks`、`moc_sand`，用程式畫窗格 `lattice_moc_window` 和木門 `moc_door`，再把 MADE 裡的 `roof_slate` 調成暖灰的 `moc_slate`。
- `../town_light.txt`：地面染色偏橘（1.0、0.8、0.62），所有 `moc_` 開頭的材質也偏暖；水調亮、偏綠；白天的光乘 0.8。

## 從哪裡開始看

`kit.py` 的 `remake()` → `buildings.py` 的登記清單。

## 怎麼修改

- 要多重做一棟建築，把原版檔名加進 `buildings.py` 的清單；牆上的窗戶位置來自 `../labels/glow.json`。
- 只預覽模型、沒有載入整張地圖時，設環境變數 `RO_ORIGINAL=<morocc_original.glb 的路徑>`，`kit.py` 才找得到原版模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
