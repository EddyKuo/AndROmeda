# ro_city/blender/labels

原版地圖貼圖的標記檔。標記只記貼圖在遊戲 GRF 裡的路徑和種類，不含圖片；`extract_pictures.py` 用它們從使用者自己匯出的地圖取出圖片，`refine_pictures.py` 和 `build_town.py`（經 `refine.py`）再依標記加工。

## 內容

- `index.json`：每張貼圖一筆，共 9,964 筆，欄位有 `id`、`name`（GRF 路徑）、`ground`（是否地面）、`town`（先到哪張地圖找）。
- `marks.json`：`{id: {"k": 種類}}`，每張貼圖一筆，共 23 種，例如 `water`、`stone`、`wood`、`leaf`、`roof`、`grass`。種類決定加哪種細紋、地面怎麼重做，見 `../refine_pictures.py` 的 `KINDS`。
- `glow.json`：`{id: [[x0, y0, x1, y1, "window|lamp|fire|magic"], ...]}`，1,645 張貼圖上晚上會亮的區域，座標是從左上角起算的百分比。

## 從哪裡開始看

先看 `index.json` 的一筆資料，再看 `../refine.py` 的 `Pictures`，它把三個檔案合起來查。

## 怎麼修改

- 三個檔案以 `id` 對應，新增貼圖時三個一起看：`index.json` 加一筆，`marks.json` 給種類，會發光的才加進 `glow.json`。
- 不要把圖片放進這個資料夾。
- 改完重跑 `extract_pictures.py`、`refine_pictures.py`，再建一次地圖檢查結果。

## 相關文件

- [255 ro_city 設計](../../../docs/2-dev/25-programs/255-ro-city-design.md)
- [242 3D 重製地圖：使用、建置與驗證](../../../docs/2-dev/24-city/242-payon-city-build-and-use.md)
