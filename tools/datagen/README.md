# tools/datagen

把 twRO 資源（GRF、`.lub`）、rAthena 的 YAML 與 NPC 腳本、參考專案的表轉成 client 和 server 能直接讀的檔案。每支 `build_*.py` 產生一張表，`gen_*.py` 產生原始碼。

## 內容

### 執行時讀的資料表

一次做完全部：`python tools/datagen/build_tables.py`，先加 `--check` 看缺什麼。

產物寫到 `build/`，client 從 `appearance_db.json` 所在的資料夾找其他 TSV。`warper_tw.txt` 例外，寫進 repo。

| 腳本 | 讀 | 產生 | 用在哪裡 |
| --- | --- | --- | --- |
| `build_appearance.py` | GRF 檔案清單、`accname.lub` 等資料表、`iteminfo_new.lub`、rAthena 物品資料庫、參考客戶端的職業與特效表 | `appearance_db.json` | 角色、裝備、魔物、技能、特效、音效的圖檔對照。`ro_client`、`ro_studio`、`ro_appearance_audit` 都會讀 |
| `build_quest_db.py` | `OngoingQuestInfoList_True.lub`，以及我們自己寫的 `own_quests.tsv`（[345 §5](../../docs/3-features/34-text/345-own-names.md)） | `quest_db.tsv` | 任務視窗的標題、說明、獎勵 |
| `build_twro_quest_list.py` | `OngoingQuestInfoList_True.lub`、rAthena 的 NPC 腳本和 `quest_db.yml`、`ro_agent/presets` | `docs/5-research/507-twro-quest-list.tsv` | 給人看的清單：伊甸園以外的每個 twRO 任務，伺服器有沒有腳本、給多少經驗、ro-agent 會不會做（[507](../../docs/5-research/507-twro-quest-list.md)） |
| `build_ui_partials.py` | `iteminfo_new.lub`、`mapInfo.lub`、`PrivateAirplane_True.lub`、`metalprocessitemlist.txt`；twRO 沒有的名稱和說明用 `tables/own_*.tsv` 和 rAthena 的物品腳本補（[345](../../docs/3-features/34-text/345-own-names.md)） | `ui_partials.tsv` | 物品說明、進入地圖時的名稱、私人飛空艇、製作材料 |
| `build_hat_effects.py` | `hateffectids.lub`、`hateffectinfo.lub` | `hat_effect_db.tsv` | 頭飾特效 |
| `build_pet_db.py` | `petinfo.lub`、`PetEvolutionCln.lub` | `pet_db.tsv` | 寵物進化、自動餵食、配件外觀 |
| `build_shop_enchant_db.py` | Laphine 合成與升級、物品改造、附魔資料表，rAthena 物品資料庫 | `shop_enchant_db.tsv` | 合成、升級、改造、附魔四種視窗 |
| `build_item_delays.py` | rAthena `item_db_*.yml` 的 `Delay` | `item_delay_db.tsv` | 快捷列的物品冷卻扇形 |
| `build_mob_elements.py` | rAthena `mob_db.yml` | `mob_element_db.tsv` | 魔物頭上的屬性圖示 |
| `build_world_info.py` | twRO 導航表、成就、出席、聲望、城鎮資料，roBrowserLegacy 的世界地圖位置，rAthena 傳點 | `world_info.tsv` | 世界地圖、導航與 GPS、成就、出席獎勵、聲望視窗 |
| `build_map_npcs.py` | 伺服器會載入的 NPC 腳本 | `map_npcs.tsv` | 小地圖上視野外的 NPC、傳點、首領。CMake 建置時自動執行 |
| `build_server_cells.py` | 遊戲檔的 `.gat`、rAthena 的 `map_cache.dat` | `server_cells.tsv` | client 走路用伺服器的可走格，不會因為走法被拒絕而停住（[351 §12](../../docs/3-features/35-movement/351-gps.md)） |
| `build_agent_catalog.py` | rAthena 的物品、魔物、技能、寵物、生命體資料表，以及 `--tables` 資料夾裡的 `appearance_db.json`、`skill_list.tsv`、`twro_text.tsv`、`ui_partials.tsv`、`world_info.tsv` | `agent_catalog.tsv` | 外掛查詢用的目錄：名稱對編號、魔物種族與體型、物品重量與價格、技能消耗、飼料。沒有這張表，外掛查不到任何名稱 |
| `build_mob_drops.py` | rAthena 的 `mob_db.yml`、`map_drops.yml`、`level_penalty.yml`，伺服器會載入的魔物腳本，`agent_catalog.tsv` 的名稱 | `mob_drops.tsv` | 大地圖說明框和 `/drops` 視窗的掉落物、機率、數量、重生時間（[336 §7](../../docs/3-features/33-ui/336-world-map-monsters.md)） |
| `build_agent_towns.py` | 伺服器會載入的 NPC 腳本（只取座標、編號和價格）、rAthena 物品資料庫的價格、`world_info.tsv` 的城鎮名稱 | `ro_agent/presets/towns.json` | ro-agent 的 `home: payon`：各城的倉庫、商店、修裝 NPC 在哪裡，商店賣什麼、賣多少。進 Git，不要手改 |
| `build_agent_gear.py` | rAthena 的 `item_db_equip.yml`、`skill_db.yml` 和職業編號、`ro_server` 的 `item_db.yml`、`build_agent_towns.py` 找到的商店、`agent_catalog.tsv` 的名稱 | `ro_agent/presets/gear.json`、`ro_agent/src/ro_agent/rules/tables/gear.json` | ro-agent 自動換裝和買裝：Base 99 以下的裝備誰能穿、值多少，各城賣哪些、多少錢。進 Git，不要手改 |
| `build_agent_cards.py` | `ro_agent/loot/cards.yaml`（手寫：每個部位插哪些卡片、誰用、為什麼），用 rAthena 的 `item_db_*.yml`、`mob_db.yml` 和 `agent_catalog.tsv` 核對 | `ro_agent/src/ro_agent/rules/tables/card.json`、`ro_agent/presets/card_list.txt` | ro-agent 自己插哪些卡片（[265 §5.29](../../docs/2-dev/26-agent/265-agent-control-files.md#529-itemscards自動插卡)），後者變成玩家的 `範本/卡片清單.txt`。名稱、部位不對，或只有王會掉的，都會停下來。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_refining.py` | rAthena 的 `db/re/refine.yml`、裝備資料、`ro_server` 的 `item_db.yml`、伺服器會載入的精煉師和礦石商人腳本（只取座標、選單順序和價格）、`npc/re/merchants/barters/refine.yml`、`world_info.tsv` | `ro_agent/src/ro_agent/rules/tables/refining.json` | 每一級精煉的成功率、手續費、材料和失敗的下場，哪些裝備不能精煉，各城的精煉師和礦石商人在哪裡（[265 §5.28](../../docs/2-dev/26-agent/265-agent-control-files.md)） |
| `build_agent_story_quests.py` | `ro_agent/story_quests/*.yaml`（手寫的各章劇情），其他來源和 `build_agent_jobs.py` 相同 | `ro_agent/presets/story_quests.json` | ro-agent 做劇情任務（[265 §5.35](../../docs/2-dev/26-agent/265-agent-control-files.md#535-story_quests做各章的劇情任務)、[格式](../../ro_agent/story_quests/README.md)）。`--only 檔名` 只檢查一個檔，不寫入。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_gear_goals.py` | `ro_agent/gear_goals/*.yaml`（手寫的裝備目標），其他來源和 `build_agent_jobs.py` 相同，另外讀 `builds.json`、`eden_quests.json`、`level_penalty.yml` | `ro_agent/presets/gear_goals.json` | ro-agent 想要哪些裝備、怎麼拿（[格式](../../ro_agent/gear_goals/README.md)）。檢查物品、職業、等級、位置、洞數、卡片、商店、地圖、掉落和任務。`--find` 列出某職業某個位置拿得到的裝備，`--show` 印一個檔案的價錢和平均要打多久。進 Git，不要手改 |
| `build_agent_routes.py` | `ro_agent/routes/*.yaml`（手寫的練功路線和 MVP 清單）、rAthena 的魔物出沒點與 `map_cache.dat`、`warper_tw.txt`、`towns.json`、`agent_catalog.tsv` | `ro_agent/presets/routes.json`、`ro_agent/src/ro_agent/rules/tables/one_way.json`、`ro_agent/src/ro_agent/rules/tables/wide_portals.json` | ro-agent 的 `route: 自動`（[265 §5.12](../../docs/2-dev/26-agent/265-agent-control-files.md#512-route練功路線)）。檢查怪、王、傳送師和城裡的貨，並算出巡邏路點，有錯就不寫檔。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_route_pages.py` | `ro_agent/presets/routes.json` | `docs/1-guide/15-agent-routes/151-solo-routes/151a-each-route.md` | 每條單人路線每段等級去哪張圖的說明頁，改了路線會跟著重做 |
| `build_agent_one_map.py` | `ro_agent/presets/` 的 `routes.json`、`maps.json`，和 `ro_agent/src/ro_agent/rules/grounds.py`、`tables/grounds.json` | `ro_agent/presets/one_map.json` | `單地圖練功`、`單地圖打寶` 每種打法、每個等級待哪一張地圖 |
| `build_agent_careers.py` | `ro_agent/presets/` 的 `builds.json`、`routes.json`、`maps.json`、`one_map.json`、`gear_goals.json`，和 `ro_agent/src/ro_agent/rules/job_tree.py` | `ro_agent/presets/careers/*.yaml` | 二十種四轉職業的腳本（[12j](../../docs/1-guide/12-agent-leveling/12j-careers-and-one-map.md)）：轉職順序、流派、每個等級的地圖、裝備目標，和三個方案。路線、流派或裝備目標一改就要重跑，`check_agent_data.py --fix` 會照順序做。進 Git，不要手改 |
| `build_agent_maps.py` | `ro_agent/maps/maps.yaml`（手寫的單張地圖腳本）、rAthena 的魔物、掉落、物品與技能資料、`map_cache.dat`、`warper_tw.txt`、`world_info.tsv`、`towns.json`、`agent_catalog.tsv` | `ro_agent/presets/maps.json`、`ro_agent/src/ro_agent/rules/tables/room.json` | ro-agent 的 `route: pay_fild02`，以及只寫 `lock_map` 的方案（[265 §5.18](../../docs/2-dev/26-agent/265-agent-control-files.md#518-route-寫地圖單張地圖練功和打寶)）。16 張有腳本，另外 303 張只有算出來的資料。`room.json` 是被牆隔成一間一間、伺服器又沒有傳點的地圖，每一間從哪裡到哪裡。檢查怪、掉落物、價錢和走得到的範圍，有錯就不寫檔。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_bows.py` | rAthena 的 `item_db_equip.yml` 和職業編號、ro_server 的 `item_db.yml`，以及 `--tables` 資料夾裡的 `agent_catalog.tsv` | `ro_agent/src/ro_agent/rules/tables/bow.json` | ro-agent 手上沒弓時裝哪一把、哪些弓不賣（[265 §5.16](../../docs/2-dev/26-agent/265-agent-control-files.md#516-弓手的弓和其他職業的武器)）。進 Git，不要手改 |
| `build_agent_weapons.py` | 同上 | `ro_agent/src/ro_agent/rules/tables/weapon.json` | ro-agent 右手空著時裝哪一把武器、哪一把不賣（弓以外的職業，[265 §5.16](../../docs/2-dev/26-agent/265-agent-control-files.md#516-弓手的弓和其他職業的武器)）。進 Git，不要手改 |
| `build_agent_needs.py` | rAthena 的 `skill_db.yml`、物品資料，以及 `ro_agent/presets/`、`ro_agent/builds/` 用到的技能 | `ro_agent/src/ro_agent/rules/tables/needs.json`、`ro_agent/tests/unit/config/skill_kinds.json` | 每招要什麼武器、彈藥、狀態和道具，缺了就先跳過（[265 §4.6](../../docs/2-dev/26-agent/265-agent-control-files.md#46-放不出來的技能會先跳過)）；第二個檔給測試查技能是不是攻擊。進 Git，不要手改 |
| `build_agent_unstorable.py` | rAthena 的 `item_db_*.yml` 和 ro_server 的 `item_db.yml` 裡的 `NoStorage` | `ro_agent/src/ro_agent/rules/tables/unstorable.json` | ro-agent 不再拿不能存倉的物品去存。伺服器拒絕時不會說，每件會白等 20 秒。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_keep.py` | `ro_agent/loot/groups.yaml`（人工整理的分組、理由、數量），用 rAthena 的 `item_db_*.yml`、`mob_db.yml`、商店腳本、ro_server 的 `item_db.yml` 和 `agent_catalog.tsv` 核對 | `ro_agent/src/ro_agent/rules/tables/keep.json`、`ro_agent/presets/keep_list.txt` | ro-agent 決定掉落物存倉還是賣掉，後者變成玩家的 `範本/存賣清單.txt`。物品名和編號對不上、列了卡片、同一件在兩組、沒有怪掉也沒有商店賣，都會停下來。說明見[12d](../../docs/1-guide/12-agent-leveling/12d-what-to-keep.md)。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_jobs.py` | `ro_agent/job_quests/*.yaml`（從轉職腳本整理的步驟）、rAthena 的轉職腳本、`quest_db.yml`、物品與魔物資料、出沒點、`map_cache.dat`，以及 `--tables` 資料夾裡的 `twro_text.tsv`、`agent_catalog.tsv` | `ro_agent/presets/job_quests.json` | ro-agent 自己跑二轉任務（[265 §5.8](../../docs/2-dev/26-agent/265-agent-control-files.md#58-job_change自動轉職)）。檢查任務編號、NPC 座標、選項文字、材料的掉落和出沒點，再從腳本算出試煉場的陷阱格。進 Git，不要手改 |
| `build_agent_exp_quests.py` | `ro_agent/exp_quests/*.yaml`，其他來源和上一列相同，另外讀 `level_penalty.yml` | `ro_agent/presets/exp_quests.json` | ro-agent 自己接每天能重做的討伐任務（[265 §5.21](../../docs/2-dev/26-agent/265-agent-control-files.md#521-exp_quests順路接經驗任務)）。檢查 NPC 座標、選項文字、等級、經驗、數量和冷卻任務，再算出那張圖上每隻怪給多少經驗。進 Git，不要手改 |
| `build_agent_skill_quests.py` | `ro_agent/skill_quests/*.yaml`，其他來源和 `build_agent_jobs.py` 相同 | `ro_agent/presets/skill_quests.json` | ro-agent 自己去學要做任務的技能（[265 §5.27](../../docs/2-dev/26-agent/265-agent-control-files.md#527-itemscraft_arrows用材料做箭)）。另外核對腳本教的技能、Job 等級和收走的材料。進 Git，不要手改 |
| `build_agent_plants.py` | rAthena 的 `mob_db.yml` 和 `item_db_*.yml`、`ro_server` 的 `item_db.yml`、`ro_agent/src/ro_agent/rules/one_a_blow.py`（一下只扣 1 HP 的有哪些） | `ro_agent/src/ro_agent/rules/tables/plant.json` | 草、香菇和礦石各掉什麼。`goal.stock` 要藥草時，ro-agent 用它決定打哪種草（[265 §5.3](../../docs/2-dev/26-agent/265-agent-control-files.md#53-controlmonstersyaml--怪物策略與優先順序取代-mon_controlpriority)）。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_arrows.py` | rAthena 的 `create_arrow_db.yml`、物品資料，以及 `ro_agent/presets/maps.json` | `ro_agent/src/ro_agent/rules/tables/arrow.json` | 哪些材料能做哪些箭、每種箭值多少、每張練功地圖用哪種箭最好（265 §5.27）。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `build_agent_worth.py` | rAthena 的 `item_db_*.yml`、`mob_db.yml`，和 ro_server 的 `item_db.yml` | `ro_agent/src/ro_agent/rules/tables/worth.json` | 怪物會掉的東西商店收多少錢、哪些少見。背包快滿時，便宜又重的不撿（265 §5.20） |
| `build_agent_food.py` | 同上，加上 `agent_catalog.tsv` 的名稱 | `ro_agent/src/ro_agent/rules/tables/food.json` | 怪物會掉、只補 HP 或 SP 的食物，撿到就吃（265 §5.25）。`--left-out` 列出沒收進來的 |
| `build_agent_effects.py` | rAthena 的 `item_db_usable.yml`、`skill_db.yml`、`status.yml`，和 ro_server 的 `item_db.yml` | `ro_agent/src/ro_agent/rules/tables/effect.json` | 每種物品給什麼狀態、補什麼，`auto_use` 用（265 §5.26） |
| `build_agent_boosts.py` | rAthena 的 `item_db_usable.yml`、狀態和職業編號，和 ro_server 的 `item_db.yml` | `ro_agent/src/ro_agent/rules/tables/boost.json` | 商店賣的加速藥水效果多少、哪些職業能喝（265 §5.13） |
| `build_agent_quivers.py` | rAthena 的 `item_db_*.yml` 和 ro_server 的 `item_db.yml` | `ro_agent/src/ro_agent/rules/tables/quiver.json` | 哪種箭筒裝哪種箭、幾支（265 §5.15） |
| `build_agent_map_names.py` | `agent_catalog.tsv`、rAthena 的 `maps_athena.conf`、`agent_map_names.tsv`（手寫，twRO 沒有名稱的地圖和城鎮） | `ro_agent/src/ro_agent/rules/tables/map_names.json` | 每張地圖的中文名稱。兩邊都沒有名稱的地圖會停下來 |
| `build_agent_grounds.py`（`ground_nature.py`、`ground_fighters.py`、`ground_careers.py`、`ground_measured.py`） | rAthena 的魔物、技能、掉落、經驗、等級懲罰和物品資料，`ro_agent/routes/*.yaml`，`routes.json`、`builds.json`、`gear.json`、`towns.json`，錄影統計 `agent_stays.jsonl`、實測數字 `agent_measured.yaml` | `ro_agent/src/ro_agent/rules/tables/grounds.json`、`ro_agent/presets/grounds.json`、`docs/1-guide/15-agent-routes/152-map-yields/` | 1 倍倍率下，每個流派每十級在每張圖一小時的經驗、收入、花費、死亡次數。公式在 `ro_agent/src/ro_agent/rules/grounds.py`，ro-agent 挑圖也用它（[152](../../docs/1-guide/15-agent-routes/152-map-yields.md)）。`--check` 只檢查是不是最新。進 Git，不要手改 |
| `fit_agent_grounds.py` | `tools/testing/agent_stays.py` 從錄影檔整理出的紀錄 | 只印到畫面；`--take` 寫 `agent_stays.jsonl` | 從錄影算出上一列那些公式該用的常數和各流派的傷害 |
| `rank_hunting_spots.py` | rAthena 的魔物、出沒點、等級懲罰、屬性表和 `map_cache.dat` | 只印到畫面（`--json` 可給程式用） | 依等級、每秒傷害、屬性、射程估算各地圖每小時的經驗和 Zeny，排出練功地點；ro-agent 的練功路線就是用它挑的。數字只適合互相比較 |
| `compare_agent_routes.py` | 同上，加上 `ro_agent/routes/*.yaml` | 只印到畫面 | 把每一段單人路線和其他去得了的地圖比較：每小時經驗、怪打人多痛。`--below 0.7` 只列比較差的段落。數字只能互相比較 |
| `rank_farm_maps.py` | 同 `rank_hunting_spots.py` | 只印到畫面 | 依近戰、弓箭、魔法和等級，估算每張地圖扣掉藥水後一小時賺多少 Zeny、撿到多重、哪些東西值錢；「穩定打寶」方案的地圖就是從這裡挑，再連線實測。`--item 7097 --need 100` 列出誰會掉、在哪裡、平均要打幾隻。沒有算回城的時間 |
| `rank_mage_grounds.py` | 同 `rank_hunting_spots.py` | 只印到畫面 | 替法師系估每張地圖一小時賺多少：一場一場照技能的詠唱、延遲、屬性和被打斷的規則算。`--who fire45`、`ice82`、`soul62` 等，`--map` 只看指定的圖，`--no-wall` 當成不會用火焰之壁。實測對照見[法師系：存錢和被貼身](../../docs/2-dev/28-agent-testing/results/mages.md) |
| `build_warper_npc.py` | `world_info.tsv`、rAthena 的地圖清單與格子、魔物腳本 | `ro_server/data/import/npc/warper_tw.txt` | `ro_server` 在普隆德拉南門外的免費傳送師。進 Git，不要手改 |

`build_agent_catalog.py` 要等它讀的幾張表完成後再跑，少一張就停下來，不會寫出缺中文名的目錄：

```sh
python tools/datagen/build_agent_catalog.py --rathena upstream/rathena --tables build > build/agent_catalog.tsv
```

`build/` 裡有這張表時，`cmake --install` 會一起安裝。

ro-agent 的產物（其他 `build_agent_*.py`）都進 Git。改了手寫的 `ro_agent/**/*.yaml`、產生腳本或 rAthena 版本以後，用這支看哪些要重做：

```sh
python tools/datagen/check_agent_data.py --quick   # 只比對記錄，不到一秒
python tools/datagen/check_agent_data.py --fix     # 照順序重做過期的
python tools/datagen/check_agent_data.py --fix --all   # 連 grounds（每張圖的收入估算，要幾分鐘）一起重做；發佈前跑一次
python tools/datagen/check_agent_data.py           # 全部重做一次再比對，要幾分鐘
```

每支腳本寫檔時，會把讀過的檔案和寫出的內容記在 `agent_stamps.json`，這個檔也要一起 commit。單元測試 `test_generated_data.py` 做的就是 `--quick`。`build/` 裡的表不在 Git，那些表變了，只有第三種指令看得出來。

這些腳本的物品資料都來自 `agent_items.py`：先讀 rAthena 的 `item_db_*.yml`，再套上 `ro_server/data/import/db/item_db.yml` 的改動。寫新腳本時也用它，不要自己讀 `item_db`，不然伺服器改了一瓶藥水，有的表會跟著變，有的不會。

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
| `check_agent_data.py` | 看 ro-agent 的產物哪些過期，`--fix` 照順序重做，用法見上面 |
| `agent_stamps.py` | 共用函式：各腳本寫檔時記下讀了什麼、寫了什麼（`agent_stamps.json`） |
| `quest_files.py` | 共用函式：任務檔可以寫的欄位清單。腳本學會新欄位時要加進去，沒列到的欄位會當成寫錯 |
| `agent_tables.py` | 共用函式：寫 `ro_agent/src/ro_agent/rules/tables/` 的 JSON，一行一筆，Git 才比得出差別 |
| `gear_crafts.py` | 共用函式：請 NPC 做的、自己打造的、用代幣換的裝備 |
| `listed_weapons.py`、`weapon_power.py` | 共用函式：照裝備清單練到某一級時手上是哪把武器；每種打法用那把武器打多痛 |
| `maze.py`、`prey_spots.py` | 共用函式：小樓層很多的迷宮怎麼走；任務的怪出在地圖的哪裡 |
| `weigh_weapons.py` | 列出一種打法在某一級拿得到的武器，和清單上那把比傷害，寫 `ro_agent/gear_goals` 時用 |
| `compare_agent_materials.py` | 比較轉職任務的材料在哪張地圖打最快 |
| `audit_mechanics.py` | 比對伺服器有的技能、物品、狀態、職業，client 有沒有名稱、圖示和特效。寫出 `summary.md` 和各項 TSV |
| `list_agent_numbers.py` | 列出 ro-agent 還寫在 `behavior/` 和 `rules/` 裡的數字，照不做成設定的原因分類（[265 §5.37](../../docs/2-dev/26-agent/265-agent-control-files.md#537-還寫在程式裡的數字)）。`--all` 連註解一起印 |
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
