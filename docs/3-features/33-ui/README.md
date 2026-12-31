# docs/3-features/33-ui

`ro_client` 介面功能的說明，編號 331～339：視窗外觀、捲軸、小地圖、世界地圖和頭上的圖示。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 331 | [視窗外框](331-window-chrome.md) | 關閉鈕、離開遊戲、技能樹與裝備視窗 |
| 332 | [視窗半透明](332-window-alpha.md) | 不透明度設定 |
| 333 | [視窗圓角](333-round-corners.md) | 照 twRO 貼圖的角切掉 |
| 334 | [捲軸拖曳](334-scrollbar.md) | 背包、倉庫、商店等清單 |
| 335 | [小地圖標記](335-minimap-markers.md) | MVP、小王、NPC、城鎮圖示與滑鼠提示 |
| 336 | [世界地圖的魔物與掉落物](336-world-map-monsters.md) | 魔物、等級與建議等級，掉落物與機率，反查物品在哪裡掉 |
| 337 | [記憶迷宮視窗](337-memorial.md) | 副本名稱、等候順序、限制時間 |
| 338 | [表情泡泡的位置](338-emotion-anchor.md) | 依角色高度放在頭上 |
| 339 | [魔物頭上的屬性圖示](339-mob-elements.md) | 10 種屬性和等級，Alt+F9 開關 |

![世界地圖](../../images/world_map.jpg)

## 從哪裡開始看

依要改的視窗找對應的文件。視窗共用的外框和透明度在 331、332。

## 怎麼修改

功能改了就更新對應文件的做法和實測紀錄。這個小分類已經有 9 份，新文件要開新的小分類（見 [文件總索引](../../README.md) 的編號規則），並加進 [3 功能說明](../README.md)。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [253 ro_client 設計](../../2-dev/25-programs/253-ro-client-design.md)
- [354 快捷鍵對照表](../35-movement/354-hotkeys.md)
