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

## 幻影和夢魘的怪為什麼半透明

遊戲的圖檔就是這樣畫的，不是繪圖錯誤。twRO 的 ACT 把身體那一層的透明度寫成 150（滿值 255，約 59%），旁邊飄的鬼火和血滴另成一層，多半是 255。

- 夢魘金字塔（`moc_prydn1`、`moc_prydn2`）的怪用 `n_*.act`，7 個全部是 150。
- 幻影地圖的怪用 `ill_*.act`，72 個裡有 63 個是 150；另外 9 個是實心的，例如 `ill_zombie`、`ill_ghoul`、`ill_dracula`。
- 一般版的 `munak.act`、`bon_gun.act`、`sohee.act` 是 255。

以上看的是每個 ACT 第一個動作第一格的身體層（`data0.grf`、`data.grf`，2026-12-31）。

同一天在測試伺服器用 GM 指令把一般怪、夢魘怪和幻影怪叫到普隆德拉，和前一版 client 並排比對：兩版都只有夢魘和幻影怪半透明。「憤恨的殭屍」帽子的顏色換算回來也是 59%，沒有重複套用。

兩張都是官方的地圖，不是這個專案自己做的（2026-12-31 查證）：

| 地圖 | twRO 檔案裡的名稱 | 正常的入口 |
| --- | --- | --- |
| `moc_prydn1` | 夢羅克金字塔地下1樓 夢魘 | 找「可疑的貓咪」付 5,000 Zeny（rAthena `npc/re/quests/quests_morocc.txt`；[巴哈姆特玩家紀錄](https://home.gamer.com.tw/artwork.php?sn=6063704)） |
| `pay_d03_i` | 月夜貓的惡夢 | Base 100 起，在斐揚接任務，再從斐揚洞穴 4 樓（`pay_dun03`）的傳點進去（rAthena `npc/re/quests/quests_illusion_dungeons.txt`；[PTT 2018 年台服攻略](https://www.ptt.cc/bbs/RO/M.1533649041.A.381.html)） |

地圖檔在 `data0.grf`，名稱在 `data.grf` 的 `mapnametable.txt`。我們的免費傳送師（`warper_tw.txt`）可以直接送到這兩張地圖，省掉任務和 5,000 Zeny，這一點和官方不同。

## 怎麼修改

功能改了就更新對應文件的做法和實測紀錄。這個小分類已經有 9 份，新文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [3 功能說明](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [253 ro_client 設計](../../2-dev/25-programs/253-ro-client-design.md)
- [tools/hd](../../../tools/hd/README.md)：HD 材質包的產生腳本
