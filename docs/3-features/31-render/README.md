# docs/3-features/31-render

`ro_client` 畫面相關功能的說明，編號 311～319：每份寫做法、參考來源和實測紀錄。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 311 | [HD-2D 畫面](311-hd2d.md) | 暗角、調色、光暈、景深、環境天氣與動態鏡頭 |
| 312 | [超取樣（SSAA）](312-supersampling.md) | 用較高解析度畫再縮回視窗 |
| 313 | [HD 材質包](313-hd-texture-pack.md) | 怎麼產生、安裝和切換 |
| 316 | [地圖環境音與 RSM2 貼圖捲動](316-ambient-uv.md) | 地圖音源、RSM2 貼圖捲動 |
| 317 | [天氣開關](317-weather-switch.md) | 設定視窗與啟動參數 |
| 318 | [Granny 2（.gr2）模型](318-gr2.md) | 公會旗、華麗金屬、守護者等 3D 模型的讀取、姿勢、動畫與繪製 |
| 319 | [坐騎身體](319-mount-bodies.md) | 職業坐騎、通用坐騎與服裝；跟著獵人的鷹、遊俠的狼 |

- `319-mount-bodies.tsv`：319 的檢查結果，每個職業和性別的坐騎身體找不找得到。

![HD-2D 畫面](../../images/hd2d_on.jpg)

## 從哪裡開始看

想調畫面效果看 311、312，想用高解析度材質看 313。

## 怎麼修改

功能改了就更新對應文件的做法和實測紀錄。這個小分類已經有 9 份，新文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [3 功能說明](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [253 ro_client 設計](../../2-dev/25-programs/253-ro-client-design.md)
- [tools/hd](../../../tools/hd/README.md)：HD 材質包的產生腳本
