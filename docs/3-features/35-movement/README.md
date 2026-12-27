# docs/3-features/35-movement

`ro_client` 移動與操作的說明，編號 351～354：自動尋路、轉向、自動鎖定和快捷鍵。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 351 | [GPS 自動尋路](351-gps.md) | 跨地圖導航、自己走、找卡普拉；繞開伺服器不讓走的格子和 NPC（§11） |
| 352 | [坐著轉向](352-sit-turn.md) | 坐著或按住 Shift 點地面時轉身 |
| 353 | [自動鎖定](353-target-snap.md) | 技能瞄準與點擊靠近目標時自動吸附（`/snap`、`/itemsnap`） |
| 354 | [快捷鍵對照表](354-hotkeys.md) | 所有按鍵與自訂方式 |

![GPS 帶著角色走](../../images/gps.jpg)

## 從哪裡開始看

想知道有哪些按鍵看 354。GPS 用到的地圖連線資料由 `tools/datagen/build_world_info.py` 產生，說明在 351。

## 怎麼修改

功能改了就更新對應文件的做法和實測紀錄。新文件用這個小分類的下一個編號，標題以編號開頭，並加進 [3 功能說明](../README.md) 的表格和這份清單。改完執行 `python tools/docs/build_index.py`。

## 相關文件

- [257 §3.3](../../2-dev/25-programs/257-data-generators-design.md)：世界地圖與導航資料
