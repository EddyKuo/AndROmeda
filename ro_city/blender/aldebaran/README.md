# ro_city/blender/aldebaran

艾爾帕蘭（`aldebaran`）的手工模型，是一個 Python 套件，用自己的 `_build.py` 組城。城牆、城門、運河欄杆、咖啡座和廣場的樹重做；鐘塔、民宅、商店保留原版的牆，只把屋頂換成魚鱗瓦。

![艾爾帕蘭](../../../docs/images/town_aldebaran.jpg)

左邊是原版，右邊是 3D 版：

![艾爾帕蘭：原版與 3D 版](../../../docs/images/compare_aldebaran.jpg)

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `__init__.py` | 登記表 `MODELS`、`PLANTS`、`PICTURES`、`LEAVES`、`SYMMETRIC` 和 `stands_for` |
| `_build.py` | 組城主程式：先放本套件的模型，再換屋頂，然後借別城的模型、精修其餘的，最後用 `paved()` 重做地面。`KEEP_MOVING` 讓城門 `알데바란입구` 保留原版會動的零件 |
| `kit.py` | 零件：魚鱗瓦坡面、屋脊石條、多角形塔身、線腳、尖頂、圓形石雕框、拱框。`ROOFS` 列出要換屋頂的 8 種建築（鐘塔、三種民宅、卡普拉總部、酒館、武器店、鍊金術士），`reroof()` 負責鋪瓦 |
| `walls.py` | 城牆 `알데바란입구담01`、六角塔 `알데바란입구담03`、轉角塔 `알데바란입구담02`，以及有拱道和城名石匾的城門 `알데바란입구` |
| `canal.py` | 運河的大理石欄杆 `알데바란난간`、`알데바란난간06`，路緣 `알데바란난간02`、`알데바란난간04`，欄杆柱 `알데바란난간기둥` 和繫船木樁 `나무기둥02` |
| `cafe.py` | 河邊咖啡座：條紋陽傘 `파라솔1`、`파라솔2`，鋪白桌巾的六角桌 `파라솔1_탁자`，條板椅 `파라솔1_의자` |
| `garden.py` | 廣場的樹 `알데바란나무`：細長圓錐形樹冠，葉子取自原版貼圖 |
| `roofs.py` | 只給 `../originals.py` 的 `compare` 預覽換過的屋頂；設了環境變數 `ALD_PREVIEW_ROOFS` 才會登記 |

`PICTURES` 有城門的城名 `board_ald_gate`，`LEAVES` 有 `ald_leaves`，由 `take_pictures.py` 從原版貼圖裁出。

## 建置

在 `ro_city/blender` 執行，資料夾代號和 `$blender` 的意思見 [../README.md](../README.md#手工城的建置)。

```text
python grade_aldebaran.py DOWNLOADS MADE [NAME ...]
$blender --python take_pictures.py -- SRC/aldebaran_original.glb MADE
$blender --python aldebaran/_build.py -- SRC/aldebaran_original.glb PICTURES REFINED MADE OUT/aldebaran.glb --made prontera=SRC/prontera_source.json --made payon=SRC/payon_source.json --walk SRC/aldebaran.walk
$blender --python check_city.py -- SRC/aldebaran_original.glb OUT/aldebaran.glb SRC/aldebaran.walk
python town_light.py SRC aldebaran OUT/aldebaran.glb OUT/aldebaran_lit.glb <town_light.txt 裡 aldebaran 那行的選項>
```

- `_build.py` 另外接受 `--blend FILE.blend`。本套件的模型一定會放，不必寫在 `--made`。地面圖先寫到系統暫存資料夾，同時建好幾座城時各設一個 `TEMP`、`TMP`。
- 地面圖縮成 512。`paved()` 保留原版冷灰石板的平均亮度，只加凹凸、石紋和磨損；綠色的地方改成會長草的地面。
- `../grade_aldebaran.py`：牆面 `ald_stone`、灰綠飾邊 `ald_trim`、大理石 `ald_marble`、橋面石板 `ald_flags`、漆木 `ald_planks` 由照片調色。魚鱗瓦 `ald_slate` 由程式畫出瓦形，石紋取自照片；陽傘和桌巾的布 `ald_cloth_*` 全由程式畫。
- `../town_light.txt`：地面乘上原版每格的染色；水調亮、偏藍（紅 1.6、綠 2.3、藍 3.5）；白天的光乘 0.85。

## 從哪裡開始看

`_build.py` 的 `main()` → `walls.py` 的 `gate()` → `kit.py` 的 `reroof()`。

## 怎麼修改

- 要多換一棟建築的屋頂，在 `kit.py` 的 `ROOFS` 加上模型名稱和判斷屋頂貼圖的函式。
- 檔名以 `_` 開頭的模組不會被 `towns.py` 載入，組城程式要維持 `_build.py` 這個名稱。
- 用 `../preview.py --town aldebaran` 看單一模型。

## 相關文件

- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
