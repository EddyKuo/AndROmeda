# ro_client/src/windows

各個遊戲視窗和它們的資料模組。一個功能通常分兩半：`*_data` 放在 `Online`，處理封包和待送請求；`*_windows`／`*_window` 處理輸入和繪製。資料那半不碰 OpenGL，可以單獨測試。

## 內容

- 角色與物品：`status_window.*`、`trait_panel.*`、`skill_window.*`、`inventory_window.*`、`equip_window.*`、`item_tooltip.*`、`item_source.hpp`、`item_pick_window.*`、`equip_misc_data.*`、`equip_misc_windows.*`、`misc_windows.*`。
- 商店與強化：`shop_window.*`、`shops_inv_data.*`、`shops_inv_windows.*`、`cash_shop_window.*`、`shop_enchant_db.*`、`shop_enchant_data.*`、`shop_enchant_windows.*`、`shop_ui_common.hpp`、`enchant_window.*`、`laphine_window.*`、`refine_window.*`、`cart_windows.*`。
- 郵件：`mail_window.*`、`mail_refine_data.*`、`mail_refine_windows.*`。
- 社交：`party_window.*`、`guild_window.*`、`friend_window.*`、`trade_window.*`、`social_data.*`、`social_windows.*`（右鍵選單等）、`family_data.*`。
- 同伴：`pet_window.*`、`pet_talk.*`、`homun_window.*`、`companion_data.*`、`companion_windows.*`。
- 世界資訊：`world_info_db.*`、`world_info_data.*`、`world_info_ui.*`、`world_info_windows.*`、`world_map_window.*`、`map_monsters.*`、`navigation.*`、`gps.*`、`gps_services.*`、`achievement_window.*`、`achievement_date.hpp`、`info_windows.*`、`quest_window.*`。
- 副本與戰場：`memorial_data.*`、`memorial_window.*`、`bg_queue_data.*`、`bg_queue_window.*`。
- 公告與小視窗：`partials_db.*`、`partials_data.*`、`partials_hud.*`、`partials_ui.*`、`partials_windows.*`。
- 指令與設定：`command_table.*`、`command_menu.*`、`coverage_extras.*`、`settings_window.*`、`standing_resurrection.hpp`。

## 從哪裡開始看

挑一組 `*_data` 和 `*_windows` 對照著看，例如 `memorial_data.hpp` 和 `memorial_window.hpp`。它們怎麼接到主程式，看 `../app/client_module.hpp` 和 `../app/client_modules.cpp`。GPS 的狀態機在 `gps.hpp`：每格收一份 `View`，回傳 `Command`，不碰 SDL、OpenGL 和封包。

## 怎麼修改

- 新視窗的資料和畫圖分開寫，新檔加進 `../../CMakeLists.txt` 的 `target_sources(ro_client PRIVATE ...)`，再接成一個 `ClientModule` 並更新 `../../tests/modules_expected.txt`。
- 伺服器打開、等待回覆的視窗（製作清單、露天商店等），關閉時一定要送取消。
- 有快捷鍵就加在 `../app/key_bindings.cpp`。
- 部分視窗讀建置時產生的表（`world_info.tsv`、`ui_partials.tsv` 等，由 `tools/datagen/` 的 `build_*.py` 產生）；這些表不進 Git。
- 相關 CTest：`ro_gps_test`、`ro_map_monsters_test`、`ro_command_table_test`、`ro_item_tooltip_test`、`ro_shop_hover_test`、`ro_shops_inv_test`、`ro_social_test`、`ro_memorial_test`、`ro_bg_queue_test`、`ro_coverage_extras_test`、`ro_skill_desc_test`、`ro_achievement_date_test`、`ro_final_polish_test`、`ro_gameplay_fix_test`、`ro_fx_family_test`、`ro_guild_skill_test`、`ro_unit_counters_test`。

```powershell
ctest --test-dir build -C Release -R "^ro_(gps|map_monsters|command_table|item_tooltip|shop|social|memorial|bg_queue)"
```

## 相關文件

- [211 Client 開發指南 §4.2](../../../docs/2-dev/21-client/211-client-development.md)
- [253 ro_client 設計 §4.3、§4.10](../../../docs/2-dev/25-programs/253-ro-client-design.md)
- [351 GPS 自動尋路](../../../docs/3-features/35-movement/351-gps.md)
- [336 世界地圖的魔物與建議等級](../../../docs/3-features/33-ui/336-world-map-monsters.md)
- [337 記憶迷宮（副本）視窗](../../../docs/3-features/33-ui/337-memorial.md)
- [421 ro_client 涵蓋盤點](../../../docs/4-status/42-coverage/421-client-coverage.md)
