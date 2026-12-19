# 3 功能說明

`ro_client` 每個功能的做法、參考來源和實測紀錄。目前總共有哪些功能見 [412](../4-status/41-progress/412-client-systems.md)。

## 31 畫面

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 311 | [HD-2D 畫面](31-render/311-hd2d.md) | 光暈、景深、調色、天氣與動態鏡頭 |
| 312 | [超取樣（SSAA）](31-render/312-supersampling.md) | 用較高解析度畫再縮回視窗 |
| 313 | [HD 材質包](31-render/313-hd-texture-pack.md) | 怎麼產生、安裝和切換 |
| 314 | － | 全部地圖的建置與抽查結果 |
| 315 | － | 連線轉鏡頭時的檢查 |
| 316 | [環境音與貼圖捲動](31-render/316-ambient-uv.md) | 地圖音源、RSM2 貼圖捲動 |
| 317 | [天氣開關](31-render/317-weather-switch.md) | 設定視窗與啟動參數 |
| 318 | [GR2 模型](31-render/318-gr2.md) | 公會旗、華麗金屬、守護者等 3D 模型 |
| 319 | [坐騎身體](31-render/319-mount-bodies.md) | 職業坐騎、通用坐騎與服裝，對照表在 [319-mount-bodies.tsv](31-render/319-mount-bodies.tsv) |

## 32 技能與特效

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 321 | [技能施放流程](32-skills/321-skill-flow.md) | 傷害數字、施法姿勢、狀態圖示 |
| 322 | [技能特效](32-skills/322-skill-fx.md) | 特效畫不出來的原因與全表掃描 |
| 323 | [FUNC／PRIM／TRAIL 特效](32-skills/323-fx-func.md) | 這三類特效列的實作 |
| 324 | [程式繪製的特效](32-skills/324-fx-procedural.md) | 沒有特效檔的技能怎麼畫 |
| 325 | [技能與攻擊動作](32-skills/325-skill-motion.md) | 停格、動作速度、受擊與死亡時間 |
| 326 | [技能說明](32-skills/326-skill-description.md) | 還沒學的技能、快捷列上的技能，檢查結果在 [326-skill-tree-check.tsv](32-skills/326-skill-tree-check.tsv) |
| 327 | [冷卻扇形](32-skills/327-cooldown-fan.md) | 技能和物品圖示上的冷卻效果 |
| 328 | [物品特效與血條](32-skills/328-item-use-effects.md) | 喝藥水的特效、打死魔物後的血條 |

## 33 介面

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 331 | [視窗外框](33-ui/331-window-chrome.md) | 關閉鈕、離開遊戲、技能樹與裝備視窗 |
| 332 | [視窗半透明](33-ui/332-window-alpha.md) | 不透明度設定 |
| 333 | [視窗圓角](33-ui/333-round-corners.md) | 照 twRO 貼圖的角切掉 |
| 334 | [捲軸拖曳](33-ui/334-scrollbar.md) | 背包、倉庫、商店等清單 |
| 335 | [小地圖標記](33-ui/335-minimap-markers.md) | MVP、小王、NPC、城鎮圖示 |
| 336 | [世界地圖的魔物](33-ui/336-world-map-monsters.md) | 魔物、等級與建議等級 |
| 337 | [記憶迷宮視窗](33-ui/337-memorial.md) | 副本名稱、等候順序、限制時間 |
| 338 | [表情泡泡的位置](33-ui/338-emotion-anchor.md) | 依角色高度放在頭上 |

## 34 中文化

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 341 | [怪物、NPC 名稱與對話](34-text/341-twro-text.md) | － |
| 342 | [對話以外的文字](34-text/342-twro-text-all.md) | 廣播、系統訊息、頭上的話 |
| 343 | [對話裡的標籤](34-text/343-npc-markup.md) | 粗體、顏色與連結 |

## 35 移動與操作

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 351 | [GPS 自動尋路](35-movement/351-gps.md) | 跨地圖導航、自己走、找卡普拉 |
| 352 | [坐著轉向](35-movement/352-sit-turn.md) | 坐著或按住 Shift 點地面時轉身 |
| 353 | [自動鎖定](35-movement/353-target-snap.md) | 技能瞄準與點擊靠近目標時自動吸附 |
| 354 | [快捷鍵對照表](35-movement/354-hotkeys.md) | 所有按鍵與自訂方式 |

[回文件總索引](../README.md)
