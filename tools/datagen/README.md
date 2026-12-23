# tools/datagen

把 twRO 資源（GRF、`.lub`）、rAthena 的 YAML 與 NPC 腳本、參考專案的表轉成 client 和 server 能直接讀的檔案。每支 `build_*.py` 產生一張表，`gen_*.py` 產生原始碼。

## 內容

### 執行時讀的資料表

產物寫到 `build/`，client 從 `appearance_db.json` 所在的資料夾找其他 TSV。`warper_tw.txt` 例外，寫進 repo。

| 腳本 | 讀 | 產生 | 用在哪裡 |
| --- | --- | --- | --- |
| `build_appearance.py` | GRF 檔案清單、`accname.lub` 等資料表、`iteminfo_new.lub`、rAthena 物品資料庫、參考客戶端的職業與特效表 | `appearance_db.json` | 角色、裝備、魔物、技能、特效、音效的圖檔對照。`ro_client`、`ro_studio`、`ro_appearance_audit` 都會讀 |
| `build_quest_db.py` | `OngoingQuestInfoList_True.lub` | `quest_db.tsv` | 任務視窗的標題、說明、獎勵 |
| `build_ui_partials.py` | `iteminfo_new.lub`、`mapInfo.lub`、`PrivateAirplane_True.lub`、`metalprocessitemlist.txt` | `ui_partials.tsv` | 物品說明、進入地圖時的名稱、私人飛空艇、製作材料 |
| `build_hat_effects.py` | `hateffectids.lub`、`hateffectinfo.lub` | `hat_effect_db.tsv` | 頭飾特效 |
| `build_pet_db.py` | `petinfo.lub`、`PetEvolutionCln.lub` | `pet_db.tsv` | 寵物進化、自動餵食、配件外觀 |
| `build_shop_enchant_db.py` | Laphine 合成與升級、物品改造、附魔資料表，rAthena 物品資料庫 | `shop_enchant_db.tsv` | 合成、升級、改造、附魔四種視窗 |
| `build_item_delays.py` | rAthena `item_db_*.yml` 的 `Delay` | `item_delay_db.tsv` | 快捷列的物品冷卻扇形 |
| `build_mob_elements.py` | rAthena `mob_db.yml` | `mob_element_db.tsv` | 魔物頭上的屬性圖示 |
| `build_world_info.py` | twRO 導航表、成就、出席、聲望、城鎮資料，roBrowserLegacy 的世界地圖位置，rAthena 傳點 | `world_info.tsv` | 世界地圖、導航與 GPS、成就、出席獎勵、聲望視窗 |
| `build_map_npcs.py` | 伺服器會載入的 NPC 腳本 | `map_npcs.tsv` | 小地圖上視野外的 NPC、傳點、首領。CMake 建置時自動執行 |
| `build_warper_npc.py` | `world_info.tsv`、rAthena 的地圖清單與格子、魔物腳本 | `ro_server/data/import/npc/warper_tw.txt` | `ro_server` 在普隆德拉南門外的免費傳送師。進 Git，不要手改 |

### 編進程式的表與封包

| 腳本 | 讀 | 產生 |
| --- | --- | --- |
| `gen_skill_action.py` | roBrowserLegacy `SkillAction.js` | `ro_client/src/skills/skill_action_table.inc`：技能命中時角色做的動作 |
| `gen_weapon_action.py` | roBrowserLegacy `WeaponAction.js` | `ro_client/src/world/weapon_action_table.inc`：每種職業和武器的攻擊動作 |
| `gen_item_use_effects.py` | rustnarok-client `effects.txt` | `ro_client/src/effects/item_use_effects_table.inc`：使用藥水等物品的特效 |
| `gen_packets.py` | `protocol/packets.yaml` | C++ 的 `packets_gen.hpp`、`packets_gen.cpp`，C# 的 `Packets.g.cs`，以及 `protocol/vectors/` 的測試向量 |
| `gen_packet_lengths.py` | rAthena 的封包標頭，用 MSVC 編成小程式取得 `sizeof` | `protocol/packet_lengths_20260219.txt` |

### 檢查用與共用函式

| 腳本 | 用途 |
| --- | --- |
| `audit_mechanics.py` | 比對伺服器有的技能、物品、狀態、職業，client 有沒有名稱、圖示和特效。寫出 `summary.md` 和各項 TSV |
| `check_skill_tree.py` | 列出每個職業學得到、但技能視窗的技能樹沒有放的技能 |
| `effect_table_keys.py` | 列出 roBrowserLegacy 特效表的欄位，找出外觀表沒保留或 C++ 沒讀的 |
| `skill_effect_keys.py` | 同上，對象是技能特效表 |
| `lub_json.py` | 解碼 `ro_lub_dump` JSON 的共用函式（非 ASCII 字串和鍵），不能單獨執行 |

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
