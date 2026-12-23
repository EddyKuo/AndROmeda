# ro_client/src/effects

特效。各種來源最後都變成一筆 `EffectEvent`（效果 ID、單位或格子、時間）推進 `effect_events`，由 `../render/render_effects.cpp` 統一處理：外觀表有這個 ID 就逐列播放（音效、STR／SPR、FUNC、天氣、螢幕特效），沒有就交給程式繪製的 `fx_procedural`。

![技能特效](../../../docs/images/skills_effect.jpg)

## 內容

### 特效表的各類列

| 檔案 | 實作的功能 |
| --- | --- |
| `func_effects.*` | FUNC 列：施法圈、鎖定框、屬性地面、地面光環、漩渦光、Warlock 的元素球、畫面震動等 |
| `prim_effects.*` | PRIM、WATERFALL、TRAIL、AREA_SPAWN 四種用簡單幾何畫的列（瀑布、沿路冒出的錐刺、一片區域連發） |
| `track_effects.*` | Endure 的光條、Soul Strike 的靈魂飛行軌跡，以及冷笑話與尖叫技能的台詞 |
| `rsm_effects.*` | 用 RSM 模型做的列，例如陷阱 |
| `effect_row_fields.*` | 列裡會改變畫法的欄位：淡入淡出、大小脈動、隨機角度、跟著方向或鏡頭轉 |
| `effect_order.*`、`effect_order_draw.cpp` | 特效的前後順序、重播、施法中循環，同一效果不疊兩份 |
| `effect_path_fallback.hpp` | 特效檔不在特效表寫的位置時，改找 twRO 實際放的路徑 |

### 程式繪製的特效

| 檔案 | 實作的功能 |
| --- | --- |
| `fx_procedural.*` | 特效表沒有的效果：Soul Link 的字母圈、Memorize、Double Cast、Renovatio、Grand Darkness、元素爆發等，並分派給 [fx_prims/](fx_prims/README.md) |
| `fx_proc_types.hpp` | 各群組共用的形狀型別與 `Prim` 介面，一個 tick 16 ms |
| `body_glow.*` | 效果期間把單位身體再畫幾份：Soul Link 的藍色分身、閃光輪廓、向外滑動的分身 |

### 單位、畫面與地圖

| 檔案 | 實作的功能 |
| --- | --- |
| `body_effects.*` | 效果對單位身體的影響：變色、光暈、殘影、大小、方向 |
| `entity_fx.*` | 會改變單位的封包：帽子特效、任務圖示、MVP、快速移動、Blade Stop 的對峙、Sacrifice 的連線、道具發動的技能 |
| `option_effects.hpp` | Sight 和 Ruwach 開著時的特效 |
| `level99_bubble.*` | 99 級光環裡上升的泡泡 |
| `screen_effects.*` | 主角中毒的紫幕、黑暗時的視野圈、幻覺時畫面上下顛倒 |
| `map_effects.*` | 地圖檔裡的特效物件，例如瀑布、煙囪的煙；主角 25 格內才播 |

### 其他

| 檔案 | 實作的功能 |
| --- | --- |
| `item_use_effects.hpp`、`item_use_effects_table.inc` | 使用道具時的特效（紅色藥水、藍色藥水、食物、Awakening Potion 等）；後者是產生檔，物品編號對特效編號 |
| `rank_names.*` | `/blacksmith`、`/alchemist`、`/taekwon` 排行榜查玩家名字 |

## 從哪裡開始看

`../render/render_effects.cpp` → `func_effects.hpp` → `fx_procedural.hpp`。特效對照在建置產生的 `build/appearance_db.json`（`tools/datagen/build_appearance.py`）。

## 怎麼修改

- `item_use_effects_table.inc` 由 `tools/datagen/gen_item_use_effects.py` 產生，不要手改。
- 新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`。
- 先離線單獨看：`ro_client --effect-test ID`；整表檢查用 `--effect-sweep`。截圖要自己看過。
- 相關 CTest：`ro_body_effects_test`、`ro_effect_row_fields_test`、`ro_effect_path_fallback_test`、`ro_item_use_effect_test`、`ro_entity_fx_test`、`ro_option_effects_test`、`ro_fx_family_test`、`ro_fx_procedural_test`、`ro_render_gaps_test`（`effect_order`）。

```powershell
ctest --test-dir build -C Release -R "^ro_(body_effects|effect|item_use|entity_fx|option_effects|fx_)"
```

## 相關文件

- [322 技能特效畫不出來的根因與全表掃描](../../../docs/3-features/32-skills/322-skill-fx.md)
- [323 技能用到的 FUNC／PRIM／TRAIL 特效列](../../../docs/3-features/32-skills/323-fx-func.md)
- [324 程式繪製的技能效果](../../../docs/3-features/32-skills/324-fx-procedural.md)
- [328 喝藥水的特效與打死魔物後的血條](../../../docs/3-features/32-skills/328-item-use-effects.md)
- [253 ro_client 設計 §4.6](../../../docs/2-dev/25-programs/253-ro-client-design.md)
