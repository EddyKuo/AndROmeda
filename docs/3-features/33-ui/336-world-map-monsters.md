# 336 世界地圖的魔物與建議等級

2026-12-11，分支 `feature/ro-server/m0`。使用者想在世界地圖（Alt+0）上看每張地圖有哪些魔物，以及大概幾等適合去。

## 1. 看到什麼

| 操作 | 結果 |
| --- | --- |
| 滑鼠移到地圖方塊上 | 說明框寫地圖名、地圖 ID，下一行是「魔物 Lv最低-最高，建議 Lv甲-乙（推估）」。上線時再加一行「你現在 Lv98：偏簡單」。接著依等級列出魔物，每行「Lv61 綠腐屍 ×56」，最多 10 種，多的寫「……還有 N 種」；MVP 後面標「（MVP）」 |
| 標題列「魔物：開」 | 每張有魔物資料的地圖依建議等級上色，方塊夠大（30×12 px 以上）時寫上建議範圍，例如「53-68」 |
| 「魔物：關」（預設） | 方塊照舊只畫邊框，說明框照樣列魔物 |

上色規則（本專案自訂的顏色）：

| 情況 | 顏色 |
| --- | --- |
| 上線，角色等級在建議範圍內 | 綠 |
| 上線，角色等級低於範圍（地圖偏難） | 紅 |
| 上線，角色等級高於範圍（地圖偏簡單） | 灰藍 |
| 離線（不知道角色等級），範圍下限 < 40、< 80、< 120、其他 | 綠、黃、橘、紅 |

目前所在、導航目的地與路線經過的地圖，照舊在上面疊黃、紅、綠的標示。

## 2. 資料

魔物來自 twRO 的 `Navi_Mob`（`data/luafiles514/lua files/navigation/navi_mob_tw.lub`），由 `tools/datagen/build_world_info.py` 寫進 `world_info.tsv`，client 讀進 `WorldInfoDb::mobs`。等級就在這張表裡，不必另外帶 rAthena 的 `mob_db`。

每列的欄位順序依 rAthena 產生這張表的程式 `upstream/rathena/src/map/navi.cpp` `write_spawn`：

| 欄 | 內容 |
| --- | --- |
| 1 | 地圖 |
| 2 | 編號 |
| 3 | 種類：300，MVP 是 301（`mobinfo->mexp ? 301 : 300`） |
| 4 | `數量 << 16 \| 魔物編號`（PACKETVER 20140000 以後） |
| 5 | 名稱（twRO 中文，結尾多一個空白） |
| 6 | sprite 名稱 |
| 7 | 等級 |
| 8 | 屬性、體型、種族合在一起 |

roBrowserLegacy 也是這樣讀：`upstream/roBrowserLegacy/src/DB/Map/NavigationSystem.js` 用 `mob[3]` 算數量與魔物編號，`mob[6]` 是等級，`mob[7]` 是屬性資訊。

**順便修正**：`WorldInfoDb::load`（`ro_client/src/windows/world_info_db.cpp`）原本把第 4 欄和第 8 欄對調了，世界地圖說明框的「×數量」其實是屬性碼的高 16 位元。例如 abbey01 的綠腐屍原本顯示 ×49，正確是 ×56（`3671052 = 56 << 16 | 1036`）。`build_world_info.py` 開頭的欄位說明也一起改正。

同一種魔物在同一張圖可能有好幾列（rAthena 一條 spawn 一列）。這裡依魔物編號加名稱合併，數量相加；roBrowserLegacy 的 `getNavigationMapMonsters` 只留最大的那列。相加比較接近地圖上實際的隻數，這是本專案的選擇。

twRO 的 GRF 裡沒有 `worldviewdata_table.lub`（roBrowserLegacy `src/DB/Map/MapLoaders.js` 從這裡讀官方每張地圖的建議等級 `moblevel`），所以建議等級只能自己算。

## 3. 建議等級怎麼算（推論）

程式在 `ro_client/src/windows/map_monsters.{hpp,cpp}`，沒有 GL，可以單元測試。

1. 算等級時不計：MVP（種類 301）、藥草與蘑菇（魔物編號 1078–1085，`RED_PLANT` 到 `RED_MUSHROOM`，`upstream/rathena/db/re/mob_db.yml`），以及等級 0 的列。藥草在各種等級的地圖都有，全是 Lv1，算進去會把範圍拉低。它們仍會列在說明框裡。
2. 「魔物 Lv」顯示剩下魔物的最低與最高等級。roBrowserLegacy `WorldMapMonsterTooltip.js` 的 `createWorldMapMonsterLevelRange` 也是顯示最低到最高。
3. 用數量加權取中位數，當作這張圖「典型」的魔物等級 M：依等級排好，累計數量第一次達到總數一半的那個等級。
4. 建議範圍是 M − 10 到 M + 5，夾在 1 到 275 之間。

第 4 步的依據是 rAthena renewal 的經驗值等級差表 `upstream/rathena/db/re/level_penalty.yml`（Difference = 魔物等級 − 角色等級）：差 −5 到 +2 拿 100%，+3 到 +15 有加成，+10 最多 140%，+16 以上只剩 40%。角色比典型魔物低 10 級，打牠剛好拿最多經驗；高 5 級還是 100%。範圍沒有放到 M − 15，因為比自己高 15 級的魔物通常打不太動。這條規則是本專案自己訂的，沒有官方資料對照。

例子（`build/world_info.tsv`）：

| 地圖 | 魔物 Lv | 典型 | 建議 |
| --- | --- | --- | --- |
| prt_fild08 | 1-6 | 3（383 隻，波利 ×100、瘋兔 ×100） | 1-8 |
| pay_fild01 | 1-8 | 8（樹精 ×140 佔多數） | 1-13 |
| ra_fild01 | 14-103 | 103（沙漠之狼 ×130 佔多數） | 93-108 |
| prt_maze03（單元測試只取其中 3 種） | 57-70 | 63 | 53-68 |

## 4. 程式位置

| 檔案 | 內容 |
| --- | --- |
| `windows/map_monsters.{hpp,cpp}` | 合併、排序、等級範圍、建議等級、和角色等級比較（`fit`） |
| `windows/world_map_window.{hpp,cpp}` | 說明框、方塊上色與標籤；每張地圖的結果第一次用到時算好存起來 |
| `windows/world_info_db.{hpp,cpp}` | `Mob` 欄位改正，多了 `mob_class()`、`race()` |
| `windows/world_info_data.hpp`、`app/client_actions.cpp` | `WorldInfoData::base_level`，從角色狀態的 `sp_base_level` 每格更新 |

## 5. 驗證

- 單元測試 `ro_map_monsters_test`：用 twRO 表裡的真實列寫一個小 `world_info.tsv` 再讀回來，確認數量、魔物編號、屬性欄位沒對調；MVP 與藥草不算等級但會列出；同一種魔物兩列數量相加；沒有名稱的列略過；加權中位數、建議範圍上下限、`fit` 的三種結果。
- 本機建置：ctest 98 項全過（`ro_build_hd_pack_selftest` 照例略過），`--list-modules --check` 16 個模組 188 項，`--list-handlers --check` 180 個，0 失敗。
- 實機：`tools/mcp/scenarios/world_map_monsters_case.py`，本機 rAthena，SkillTest1（char 150008，Lv98）。只開視窗、移滑鼠，不改伺服器資料；結束後離線還原 18 張表，`restored_equal: true`。截圖在 `<work>\wm_monsters\`（測試機本地，沒進 git）。

| 截圖 | 內容 |
| --- | --- |
| `m1_field.png` | 滑鼠在普隆德拉原野 prt_fild08：「魔物 Lv1-6，建議 Lv1-8（推估）」「你現在 Lv98：偏簡單」，下面列出寶貝波利 ×30、波利 ×100、瘋兔 ×100 等 7 種 |
| `m2_high.png` | 滑鼠在拉赫 阿巫敦拉草原 ra_fild01：「魔物 Lv14-103，建議 Lv93-108（推估）」「你現在 Lv98：適合」，沙漠之狼 ×130 等 5 種 |
| `m3_levels.png` | 「魔物：開」：西北邊 90-105 左右的地圖是綠色，東北邊 108-133 和南方 122-137 是紅色，普隆德拉附近 1-20 是灰藍；滑鼠在斐揚森林 pay_fild01：「建議 Lv1-13」，樹精 ×140 |

## 6. 還沒做的

- 世界地圖上只有原野與城鎮的方塊，地下城沒有方塊，看不到地下城的魔物。地下城可以在導航視窗用魔物名稱搜尋。
- 建議範圍只看魔物等級，沒算魔物強弱（HP、屬性、主動攻擊）、隊伍或職業差異。
- 角色等級很高時，大部分地圖都是灰藍色，彼此看不出差別。
