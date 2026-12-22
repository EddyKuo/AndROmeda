# tools/datagen

把 twRO 資源（GRF、`.lub`）、rAthena 的 YAML 與 NPC 腳本、參考專案的表轉成 client 和 server 能直接讀的檔案。一支腳本只產生一個表。

## 內容

- 外觀表：`build_appearance.py` 產生 `appearance_db.json`，`ro_client`、`ro_studio`、`ro_appearance_audit` 都會用。
- 視窗用的 TSV：`build_quest_db.py`、`build_ui_partials.py`、`build_hat_effects.py`、`build_pet_db.py`、`build_shop_enchant_db.py`、`build_item_delays.py`、`build_mob_elements.py`。
- 世界地圖與導航：`build_world_info.py` 產生 `world_info.tsv`。
- 傳送 NPC：`build_warper_npc.py` 產生 `ro_server/data/import/npc/warper_tw.txt`（進 Git，不要手改）。
- 小地圖的 NPC：`build_map_npcs.py` 產生 `map_npcs.tsv`，CMake 建置時會自動執行。
- 編進 client 的表：`gen_skill_action.py`、`gen_weapon_action.py`、`gen_item_use_effects.py` 產生 `ro_client/src/` 底下的 `.inc`。
- 協定：`gen_packets.py` 讀 `protocol/packets.yaml` 產生 C++ 和 C# 的封包程式碼與 `protocol/vectors/`；`gen_packet_lengths.py` 用 MSVC 編譯 rAthena 標頭取得封包長度。
- 檢查用：`audit_mechanics.py`、`check_skill_tree.py`、`effect_table_keys.py`、`skill_effect_keys.py`。
- `lub_json.py`：解碼 `ro_lub_dump` JSON 的共用函式，不能單獨執行。

## 從哪裡開始看

[257 §2](../../docs/2-dev/25-programs/257-data-generators-design.md) 的相依圖和執行順序，再看 §3 每支腳本讀什麼、產生什麼、參數。外觀表的完整指令在 [103 §5](../../docs/1-guide/103-tools-usage.md)。

## 怎麼修改

- 多數腳本需要先建好 `ro_grf_tool` 和 `ro_lub_dump`，並用 `--grf-tool`、`--lub-tool` 指定。產物寫到 `build/`，從遊戲資源產生的表不進 Git。
- 進 Git 的產物改完來源要重跑並檢查：

  ```sh
  python tools/datagen/gen_packets.py --check
  python tools/datagen/gen_item_use_effects.py --check
  python tools/datagen/build_warper_npc.py --world-info build/world_info.tsv --check
  ```

  `gen_skill_action.py` 和 `gen_weapon_action.py` 沒有 `--check`，重新產生後用 `git diff` 看。
- 改了解析函式，跑 `ctest --test-dir build -C Release -R selftest --output-on-failure`（`tools/testing/test_datagen_parsers.py`、`test_build_map_npcs.py`）。
- 缺資料時列在 stderr，不補假值。更新資源後筆數突然變少，多半是檔名或欄位改了。
- 什麼變動要重跑哪幾支，見 257 §2.4。

## 相關文件

- [257 資料產生器與輔助腳本設計](../../docs/2-dev/25-programs/257-data-generators-design.md)
- [213 封包表與產生的編解碼](../../docs/2-dev/21-client/213-packet-table.md)
- [351 GPS 自動尋路](../../docs/3-features/35-movement/351-gps.md)
- [335 小地圖標記](../../docs/3-features/33-ui/335-minimap-markers.md)
