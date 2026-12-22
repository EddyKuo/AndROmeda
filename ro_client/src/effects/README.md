# ro_client/src/effects

特效。各種來源最後都變成一筆 `EffectEvent`（效果 ID、單位或格子、時間）推進 `effect_events`，由 `../render/render_effects.cpp` 統一處理：外觀表有這個 ID 就逐列播放（音效、STR／SPR、FUNC、天氣、螢幕特效），沒有就交給程式繪製的 `fx_procedural`。

## 內容

- 特效表的各類列：`func_effects.*`（FUNC 列：施法圈、鎖定框、冰柱等）、`prim_effects.*`（用簡單幾何畫的列）、`track_effects.*`、`rsm_effects.*`（陷阱模型）、`effect_row_fields.*`（改變畫法的列欄位）。
- 順序與路徑：`effect_order.*`、`effect_order_draw.cpp`（前後順序、重播、同一效果不疊兩份）、`effect_path_fallback.hpp`（twRO 檔案位置和特效表不同時試替代路徑）。
- 程式繪製：`fx_procedural.*`、`fx_proc_types.hpp`、`body_glow.*`（重畫單位身體的效果），形狀在 [fx_prims/](fx_prims/README.md)。
- 單位與畫面：`body_effects.*`（效果對單位身體的影響）、`entity_fx.*`、`option_effects.hpp`（option 位元開著時的效果）、`level99_bubble.*`、`screen_effects.*`（主角的全螢幕狀態效果）、`map_effects.*`（RSW 裡的瀑布、煙等）。
- 其他：`item_use_effects.hpp` 與產生檔 `item_use_effects_table.inc`（用道具時的效果）、`rank_names.*`（排行榜名字）。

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
