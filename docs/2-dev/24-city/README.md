# docs/2-dev/24-city

3D 重製地圖的文件，編號 241～249：用 Blender 重做 RO 地圖、怎麼建出地圖檔、怎麼在 client 裡使用，以及各類地圖的檢查結果。程式本身的設計在 [255](../25-programs/255-ro-city-design.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 242 | [3D 重製地圖：使用、建置與驗證](242-payon-city-build-and-use.md) | `/city`、檢視器按鍵、自己建出地圖檔的指令、測試結果 |
| 243 | [3D 城市的日夜、天氣、水面和反鋸齒](243-sky-and-weather.md) | `/sky` 指令、一天 30 分鐘、效能 |

![3D 重製的吉芬](../../images/town_geffen.jpg)

## 從哪裡開始看

只想使用 3D 地圖，看 242。想了解做法或加一張新地圖，依序看 241、244、245。

## 怎麼修改

新文件用 24 開頭的下一個編號，標題以編號開頭，並加進 [2 開發](../README.md) 的 24 表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [255 ro_city 設計](../25-programs/255-ro-city-design.md)
- [516 用 Blender 做地圖](../../5-research/51-foundations/516-3d-maps-blender.md)
