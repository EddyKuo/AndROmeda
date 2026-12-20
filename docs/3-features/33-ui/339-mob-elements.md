# 339 魔物頭上的屬性圖示（2026-12-20）

魔物名字左邊有一個圓形圖示，表示牠的屬性；圖示下面的小點是屬性等級，1 到 4 點。這是本專案自己加的功能，原版 client 沒有。

![魔物名字左邊的屬性圖示](../../images/mob_elements.jpg)

## 1. 圖示

| 屬性 | 圖案 | 底色 |
| --- | --- | --- |
| 無 | 圓環 | 灰 |
| 水 | 水滴 | 藍 |
| 地 | 山 | 棕 |
| 火 | 火焰 | 紅 |
| 風 | 閃電 | 綠 |
| 毒 | 泡泡 | 紫 |
| 聖 | 十字 | 金 |
| 暗 | 彎月 | 深紫 |
| 念 | 幽靈 | 青 |
| 不死 | 骷髏 | 橄欖綠 |

twRO 的 GRF 裡沒有屬性圖示，所以圖案是程式畫的，放大螢幕比例時也不會糊。

## 2. 開關

預設開啟。下面三種方式效果一樣，設定會存起來：

- 按 **Alt+F9**（可以在 Alt+O 改鍵）
- 聊天框輸入 `/element`，或 `/element on`、`/element off`
- `/graphics` 的「進階」分頁，「魔物屬性圖示」

## 3. 資料

伺服器平常不會告訴 client 魔物的屬性，所以 client 自己讀一張表：

```
python tools/datagen/build_mob_elements.py --rathena upstream/rathena > build/mob_element_db.tsv
```

來源是 rAthena 的 `db/re/mob_db.yml`，共 2,675 種魔物，召喚和副本的魔物也在裡面。檔案要放在 `appearance_db.json` 旁邊；`cmake --install` 不會複製它，要自己放進 `dist/`。沒有這個檔案時不畫圖示，其他功能照常。

跟 twRO 自己的導航表（`Navi_Mob`）比對過：2,532 列相同；三種魔物不同，其中兩種在 twRO 的表裡沒有名字、屬性是 0，剩下的食人蜘蛛 twRO 是暗 3、rAthena 是地 3，以伺服器用的 rAthena 為準。

## 4. 限制

- 顯示的是魔物原本的屬性。魔物用技能改變自己的屬性時，伺服器不會通知，圖示不會跟著變。
- 表裡沒有的魔物不顯示圖示。

## 5. 程式與測試

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/world/mob_elements.{hpp,cpp}` | 讀表、畫圖示（不依賴 GL） |
| `ro_client/src/render/render_overlays.cpp` | 畫在名字左邊 |
| `tools/datagen/build_mob_elements.py` | 產生資料表 |

單元測試是 `ro_mob_elements_test`，開關和快捷鍵在 `ro_entity_fx_test`。實機用測試帳號在 `prt_fild08` 叫出魔物，10 種屬性的圖示都看過，`/element` 的開和關也試過。
