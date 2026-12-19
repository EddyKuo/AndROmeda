# 335 小地圖標記：MVP、小王、NPC、城鎮圖示與滑鼠提示

2026-12-19，分支 `feat/client-minimap-markers`。使用者在 twRO 資料（PACKETVER 20260219）上提出：「可以在小地圖上標記 MVP、大王、小王的位置嗎？另外所有 NPC 也應該出現在小地圖上，小地圖的點在滑鼠放上時也要有名字」。

同一天看完第一版後，使用者決定三件事，在分支 `feat/client-minimap-npc55` 完成：

1. 全圖的 NPC 改用伺服器實際載入的 NPC 腳本產生的清單，不再用 twRO 的 `Navi_Npc`（§4）。
2. 照官方客戶端與 roBrowserLegacy，在城鎮畫 `Towninfo.lub` 的圖示（§4.4）。
3. 凸面鏡的聊天訊息改用 twRO 的中文魔物名（§3）。

## 1. 看到什麼

| 標記 | 樣子 | 什麼時候有 | 滑鼠停上去顯示 |
| --- | --- | --- | --- |
| MVP（大王） | 紅色方塊 6 px，畫在自己上面 | 視野內、伺服器標成 MVP 的魔物 | 魔物名稱，例如「黃金蟲」 |
| 小王 | 橘色方塊 5 px，畫在自己上面 | 視野內、伺服器標成 Boss 階級的魔物 | 魔物名稱，例如「波利之王」 |
| 凸面鏡找到的 MVP | 紅十字 | 用凸面鏡（`Convex_Mirror`）後，伺服器每隔幾秒送一次位置 | 「MVP 巴風特」 |
| NPC | 綠色方塊 3 px | 視野內的 NPC，以及伺服器 NPC 腳本裡這張圖的全部 NPC（深一點的綠） | NPC 名稱，例如「卡普拉 職員」 |
| 傳送點 | 紫色方塊 4 px | 視野內的傳送點，以及 NPC 腳本裡這張圖的全部傳送點 | 「→ 普隆德拉 野外」這類目的地名稱 |
| 城鎮圖示 | twRO 的 12×12 小圖（道具店、武器店、防具店、打鐵場、解說員、旅館、卡普拉、造型店） | 城鎮地圖，`Towninfo.lub` 有列的位置 | 圖示名稱，例如「工具店」「便利服務」 |
| NPC 指示（`ZC_COMPASS`） | NPC 指定顏色的十字 | NPC 腳本要求時 | 送出標記的 NPC 名稱，看不到時寫「NPC 標記」 |
| 任務標記 | 黃色方塊 | `ZC_QUEST_NOTIFY_EFFECT` | 任務 NPC 名稱 |
| 隊友、公會成員 | 粉紅、淺藍方塊 4 px | 同地圖的成員位置封包 | 成員名稱 |
| 商店搜尋結果、導航目的地 | 黃、紅方塊 6 px | 照舊 | 「搜尋到的商店」「導航目的地」 |

- 名稱提示框和快捷列的提示同樣式，出現在滑鼠左邊（小地圖靠右邊）。小地圖被別的視窗蓋住的地方不顯示。
- 方塊小於 7 px 時，滑鼠只要在中心 3 px 內就算指到；兩個標記重疊時，顯示後畫的那個。
- 小地圖左邊的按鈕欄多一顆「NPC」，亮著代表顯示 NPC、傳送點標記與城鎮圖示，按一下關掉，再按一下打開。設定存在偏好設定 `MiniMap.npcShow`，預設開。MVP、小王、隊友等標記不受這顆按鈕影響。
- 城鎮圖示畫在 NPC 方塊上面，卡普拉的方塊和圖示在同一格時看得到圖示。圖示比較大，指到時以圖示的 12 px 計算。
- 導航路線的小點沒有名稱，不顯示提示。

## 2. MVP 和小王怎麼分

伺服器在 `ZC_NOTIFY_STANDENTRY`／`NEWENTRY`／`MOVEENTRY` 的 HP 後面多送一個位元組 `isBoss`。rAthena `clif_set_unit_idle`、`clif_spawn_unit`、`clif_set_unit_walking`（`upstream/rathena/src/map/clif.cpp:1174`、`1321`、`1429`）填的是 `get_bosstype()`（`src/map/mob.cpp:377-395`）：

| 值 | rAthena 名稱 | 條件 | 這裡畫成 |
| --- | --- | --- | --- |
| 0 | `BOSSTYPE_NONE` | 一般魔物 | 不畫 |
| 1 | `BOSSTYPE_MINIBOSS` | `Class: Boss` | 小王（橘） |
| 2 | `BOSSTYPE_MVP` | 有 `MD_MVP` 模式 | MVP（紅） |

位置：STANDENTRY 第 81 位元組、NEWENTRY 第 80、MOVEENTRY 第 87，和 `protocol/packets.yaml` 的 `is_boss` 一致。roBrowserLegacy `src/Engine/MapEngine/Entity.js:258` 也把它存成 `entity.mobtype`，用來載魔物徽章。原本手寫的 `decode_unit_entry`（`ro_core/src/protocol.cpp`）沒讀這個欄位，這次補上 `UnitEntry::is_boss`。

分類只看伺服器送來的值，不另外查魔物表。客戶端只知道視野內的魔物，所以 MVP 和小王的方塊只在看得到時出現。隱身、隱匿、透明（`option` 0x2、0x4、0x40）的單位不畫。

## 3. 凸面鏡（`ZC_BOSS_INFO`，`0x0293`）

凸面鏡的腳本是 `sc_start SC_BOSSMAPINFO,600000,0`（`upstream/rathena/db/re/item_db_usable.yml` Id 12214）。rAthena 的處理在 `src/map/status.cpp`：

- 開始時用 `map_getmob_boss` 找這張圖的 Boss（`src/map/map.cpp:2470`，只找 `boss_monster` 腳本生出來的那一隻），找不到就送類型 0（`status.cpp:11243`）。
- 找到時先送類型 2（`BOSS_INFO_ALIVE_WITHMSG`，`status.cpp:13279`），之後每個間隔送類型 1（`BOSS_INFO_ALIVE`，`status.cpp:14400`）更新位置；Boss 死了送類型 3（`BOSS_INFO_DEAD`），帶重生的小時與分鐘。
- 封包內容見 `clif_bossmapinfo`（`src/map/clif.cpp:17653-17698`）：類型 1、2 都有 x、y，名稱是 51 位元組的 `md->db->jname`。

這次的修正：

1. 原本只在類型 1 畫十字，第一次收到的類型 2 被丟掉，要等下一次更新才看得到。現在類型 1、2 都畫（roBrowserLegacy `Entity.js:2764` `onMarkMvp` 也只認類型 1，這裡照 rAthena 送的內容處理）。類型 0、3 移除十字。
2. 原本每收到一次類型 1 就在聊天框印一行座標，每隔幾秒就一行。現在照 twRO `msgstringtable.csv` 的三句：類型 0 印 1223 `MSI_NOTFIND_BOSSMON`「在此地區還沒有看到 Boss級魔物的痕跡」，類型 2 印 1225 `MSI_SHOW_POSITION_OF_BOSSMON`「Boss級魔物 '%s' 的位置會在小地圖上顯示」，類型 3 印 1224 `MSI_APPEARANCE_TIME_OF_BOSSMON`（帶小時、分鐘）。類型 1 不印。openkore `src/Network/Receive.pm` `boss_map_info` 也是這樣分四種類型。
3. 名稱：封包裡是 rAthena 的英文名。小地圖的提示改查這張圖在 twRO `Navi_Mob` 裡的 MVP 列（種類 301）：先找 sprite 名稱相同的（空白當底線，不分大小寫），找不到而這張圖只有一種 MVP 時用它，否則照封包顯示。prt_maze03 的 Baphomet 因此顯示「巴風特」。
4. 聊天框的 1225、1224 兩句（2026-12-19 第二輪）：封包的名稱是 `md->db->jname`，也就是 `mob_db.yml` 的 `JapaneseName`，沒有時是 `Name`（`upstream/rathena/src/map/mob.cpp` 讀 `JapaneseName` 那段）。rAthena 用 `map_getmob_boss` 找這張圖由 `boss_monster` 生出來的那一隻，所以 `map_npcs.tsv` 把每張圖的 `boss_monster` 列連同 `mob_db.yml` 的名稱寫成 `boss` 列。client 先找這張圖名稱相同的（不分大小寫），找不到而這張圖只有一種 Boss 時用它，得到魔物編號後查 `twro_text.tsv` 的中文魔物名（和視野內魔物頭上的名字同一張表，`Online::localize_name`）。查不到就照封包顯示。prt_maze03 的 Baphomet（1039）因此印「Boss級魔物 '巴風特' 的位置會在小地圖上顯示」。小地圖提示仍走上面第 3 點的 `Navi_Mob` 查法，沒有改（MVP 標記另有分支在改）。

## 4. 整張圖的 NPC 與傳送點

伺服器只會送視野內的單位（大約 14 格內）。要讓整張圖的 NPC 都出現，client 讀 `map_npcs.tsv`（放在 `appearance_db.json` 旁邊），內容是伺服器實際載入的 NPC 腳本裡每張圖的 NPC 與傳送點。沒有這個檔時，改用第一版的 twRO 導航表（`Navi_Npc`、`Navi_Link`，見 §4.3）。

### 4.1 清單怎麼產生

`tools/datagen/build_map_npcs.py` 照伺服器的順序讀檔：

1. ro_server 自己的 NPC 設定：`ro_server/data/import/npc/*.conf`，像 `scripts_main.conf` 一樣讀，路徑相對於 `ro_server/data/import`；接著是同資料夾裡還沒列到的 `*.txt`（`ro_server/src/RoServer.Scripting/Rathena/NpcFileList.cs` `AddImport`）。目前只有 `ro_client_test.conf`，指向 `server/npc/ro_client_test.txt`（Input Tester、14 個免費服飾商店）。docker 的 rAthena 也載入同一個檔（`server/conf/map_conf.txt` 的 `npc:` 行），見 [341-twro-text.md §8](../34-text/341-twro-text.md)。
2. rAthena 的 `npc/re/scripts_main.conf`，處理 `npc:`、`delnpc:`、`import:` 三種行（`upstream/rathena/src/map/map.cpp` `map_reloadnpc_sub`，`npc.cpp` `npc_addsrcfile`、`npc_delsrcfile`）。ro_server 的 `ScriptCheck.Load` 也是先讀 import 再讀這個檔。

每個檔案照 `npc_parsesrcfile` 的方式切成四欄，略過註解與腳本內容：

| 腳本行 | 寫成 | 依據 |
| --- | --- | --- |
| 地圖上的 `script`、`shop`、`cashshop`、`itemshop`、`pointshop`、`marketshop` | `npc` 列：地圖、座標、外觀編號、名稱 | 外觀是數字或常數（`4_F_KAFRA1` 這類），常數值照 `upstream/rathena/src/map/npc.hpp` `enum e_job_types` 算，腳本裡省略 `JT_`（`script_constants.hpp` `export_constant_npc`） |
| `duplicate(來源)` | 依來源種類寫成 `npc` 或 `warp` | `npc.cpp` `npc_parse_duplicate`：用來源的唯一名稱（`::` 後面的部分）找；複製的傳送點去來源去的地方 |
| `warp`、`warp2` | `warp` 列：地圖、座標、目的地圖與座標 | `npc_parse_warp`，外觀固定是 `JT_WARPNPC`（45） |
| 外觀 45（`WARPNPC`）的 `script` | `warp` 列，目的地取腳本裡第一個 `warp "地圖",x,y` | 例如 `lighthalzen,324,322,0 script #li_door WARPNPC,2,2` |
| `boss_monster` | `boss` 列：地圖、魔物編號、`mob_db.yml` 的名稱 | §3 第 4 點 |

不列入的：

- 浮動 NPC（地圖欄是 `-`）。複製到地圖上的那些照常列入。
- 看不見的外觀：-1（`JT_FAKENPC`）、111（`JT_HIDDEN_NPC`）、139（`JT_HIDDEN_WARP_NPC`）、2337、32767（`JT_INVISIBLE`）。2337 是 roBrowserLegacy `src/DB/Jobs/ActorResourcePaths.js` 的「Not visible sprite」清單，client 的 `world/invisible_units.hpp` 也不畫；視野內這類 NPC 這次也一起不畫。
- 在 `OnInit` 裡把自己藏起來的 NPC 和它的複製品：`OnInit:` 到第一個 `end;` 之間有 `disablenpc`、`hideonnpc`，對象是自己（不帶名稱、`strnpcinfo(0)`、`strnpcinfo(3)` 或自己的名稱）。複製品會跑同一段 `OnInit`，所以一起藏起來。這類有 450 個腳本 NPC，多半是戰場、副本和活動 NPC。推論：之後事件可能把它叫出來，清單不知道，這時要等走近，由伺服器送來的單位畫出來。

名稱照腳本的位元組寫出（Latin-1 讀寫，CP949、UTF-8 的名稱保持伺服器送出的樣子），`::` 後面的唯一名稱拿掉，`#` 後面保留。

2026-12-19 產生的結果（`upstream/rathena` 為目前子模組版本）：836 個檔案、11,416 個 NPC、4,897 個傳送點（4,418 個有目的地）、73 筆 `boss`。prontera 有 135 個 NPC、23 個傳送點。

### 4.2 client 怎麼用

- 換地圖時（`ClientApp::set_minimap_navi`）把這張圖的列換成小地圖的點（`minimap_npcs::list_spots`）。
- NPC 名稱用視野內 NPC 頭上同一套查法：`twro_text.tsv` 依地圖、座標、英文名查中文（`TwroText::npc`，`Online::localize_name`），查不到就顯示 `#` 前面的英文。用目前的 `twro_text.tsv` 粗算，10,043 個有名字的 NPC 中約 9,306 個會是中文，prontera 135 個中 121 個。
- 名稱以 `#` 開頭的 NPC 沒有可顯示的名字，照樣畫點，但沒有提示。
- 傳送點的名稱是「→ 」加目的地圖的 twRO 名稱（`WorldInfoDb::map_name`）。腳本找不到目的地的（`OnTouch` 裡沒有單純的 `warp` 呼叫）有 479 個，這時借用 2 格內 twRO `Navi_Link` 種類 200 的目的地；目前只有 2 個用得上，其餘多是副本與任務地圖，顯示「傳送點」。twRO 資料只在這裡用到。
- 視野內有同類單位站在 2 格內時，畫伺服器的單位，不畫清單那筆（`minimap_marks::drop_seen`），所以同一個 NPC 只畫一次。清單和伺服器讀的是同一批腳本，座標相同，通常是同一格。伺服器送來的傳送點名稱是腳本名，沿用被取代那筆的目的地名稱。

### 4.3 沒有 `map_npcs.tsv` 時

沿用第一版：`Navi_Npc` 每列畫成深綠方塊，`Navi_Link` 種類 200 畫成紫色方塊並用目的地名稱，201 到 205 是服務 NPC，`Navi_Npc` 已經有，不重畫（roBrowserLegacy `src/DB/Map/NavigationEra.js` 的 `Navi_Link` 說明）。`tools/datagen/build_world_info.py` 從 `navi_npc_tw.lub`、`navi_link_tw.lub` 寫進 `world_info.tsv`。

### 4.4 城鎮圖示（`Towninfo.lub`）

- 資料：twRO `System/Towninfo.lub` 的 `mapNPCInfoTable`，每張圖一串 `{name, X, Y, TYPE}`。`tools/datagen/build_world_info.py` 寫成 `world_info.tsv` 的 `town` 列（地圖、種類、座標、名稱），client 讀進 `WorldInfoDb::towns`。2026-12-19 的檔案有 50 張圖、283 個圖示。
- 圖：`data/texture/유저인터페이스/information/` 下的 BMP，洋紅色當透明。種類 0 到 6 照 roBrowserLegacy `src/UI/Components/MiniMap/MiniMapCommon.js` 的 `init` 與 `_render`：`store`、`weaponshop`、`armorshops`、`smithy`、`guide`、`inn`、`kafra`。twRO 的表另有種類 7「造型店」（5 個），roBrowserLegacy 沒有；GRF 裡有 `style.bmp`，用它（推論，依檔名）。
- 位置：圖的中心對準那一格，和 `MiniMapCommon.js` 先移到 `x + w/2`、再從 `-w` 畫起的結果相同。
- 名稱：滑鼠停上去顯示 `Towninfo.lub` 的名稱，例如 prontera 134,221 的「工具店」、146,89 的「便利服務」。roBrowserLegacy 沒有滑鼠提示；官方客戶端停在圖示上的樣子還沒有實機對照。
- 開關：跟著「NPC」按鈕，和 `MiniMapCommon.js` 的 `townInfoShow` 一樣預設開。
- GRF 裡還有 `over_store.bmp` 這類滑鼠停上去用的圖，這次沒有用。

roBrowserLegacy 的小地圖只畫城鎮圖示、NPC 指示十字、隊友方塊和公會三角形，沒有畫視野內的單位，也沒有滑鼠提示。這裡的 NPC 全圖標記、MVP／小王標記和提示是本專案依使用者需求加的，顏色和大小是自己訂的。「NPC」按鈕仿 `MiniMapCommon.js` 的 `.object` 按鈕（偏好 `townInfoShow`，預設開）。

## 5. 程式位置

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/ui/minimap_marks.{hpp,cpp}` | 分類（`classify`）、各種標記的顏色與大小（`look`）、導航表標記（`navi_spots`）、和視野內單位合併（`drop_seen`）、凸面鏡 MVP 名稱（`boss_name`）、格子到小地圖像素（`place`）、滑鼠指到哪個標記（`hit`）。沒有 GL，可單元測試 |
| `ro_client/src/ui/minimap_npcs.{hpp,cpp}` | 第二輪：讀 `map_npcs.tsv`（`MapNpcs`）、清單換成小地圖的點（`list_spots`）、凸面鏡聊天訊息的中文名（`boss_display`）、城鎮圖示（`town_icons`、`town_icon_file`）。沒有 GL，可單元測試 |
| `ro_client/src/app/client_minimap.cpp` | 每格收集所有標記（`ClientApp::minimap_dots`）、換地圖時重算全圖 NPC 標記與城鎮圖示、第一次用時讀圖示的 BMP、畫名稱提示 |
| `ro_client/src/windows/world_info_db.{hpp,cpp}` | `town` 列（`WorldInfoDb::towns`） |
| `tools/datagen/build_map_npcs.py` | 產生 `map_npcs.tsv`。根目錄 `CMakeLists.txt` 在 `upstream/rathena` 有內容時於建置時自動產生（目標 `ro_map_npcs`），並由 `cmake --install` 裝進 `dist/` |
| `tools/datagen/build_world_info.py` | 多寫 `Towninfo.lub` 的 `town` 列（`town_rows`） |
| `ro_client/src/ui/minimap.{hpp,cpp}` | 十字樣式、Boss 畫在自己上面、城鎮圖示（`Dot::icon`）、記下有名字的標記（`name_at`） |
| `ro_client/src/effects/entity_fx.cpp` | 凸面鏡類型 2 也畫十字、記下 Boss 名稱 |
| `ro_client/src/windows/coverage_extras.cpp` | 凸面鏡的聊天訊息；第二輪加 `CoverageExtras::boss_name`，由 `client_actions.cpp` 接到 `boss_display` |
| `ro_client/src/windows/world_info_windows.cpp`、`ui/game_windows.cpp` | 「NPC」按鈕 |
| `ro_core/src/protocol.cpp` | `UnitEntry::is_boss` |

`render_windows.cpp` 原本在畫面函式裡組標記，現在改成呼叫 `minimap_dots()`。

## 6. 測試

單元測試（全部先寫；`ro_minimap_marks_test` 與 `ro_protocol_test` 的新項目先確認編譯失敗才實作）：

- `ro_minimap_marks_test`：分類（一般魔物、MVP、小王、隱身、NPC、npc2、傳送點、隱藏職業、玩家）、顏色和大小的順序、導航表標記與傳送點名稱、和視野內單位合併、凸面鏡名稱對照、格子換算、滑鼠指到哪個標記。
- `ro_protocol_test`：三種單位封包的 `isBoss` 位置。
- `ro_entity_fx_test`：類型 2 也畫十字、記名稱，類型 3 移除。
- `ro_coverage_extras_test`：四種類型的聊天訊息，類型 1 不印。

建置與檢查（2026-12-19，`<work>/par/minimap54/build`）：ctest 109 項通過（`ro_packet_lengths_vs_robrowser` 因複本沒有 `upstream/` 內容、`ro_build_hd_pack_selftest` 缺 numpy／scipy 而略過），`--list-modules` 17 個模組 0 失敗，`--list-handlers` 184 個 0 失敗。

第二輪（2026-12-19，`feat/client-minimap-npc55`，全部先寫測試、確認失敗才實作）：

- `ro_minimap_npcs_test`（新）：讀 `map_npcs.tsv` 的三種列、清單的點與中文名、`#` 開頭的名字、傳送點的目的地名、`Navi_Link` 備援、凸面鏡名稱的各種情況（同名、只有一種 Boss、兩種 Boss、twRO 沒有的魔物、沒有 `twro_text.tsv`）、城鎮圖示的列與檔名。先放空的標頭檔，確認編譯失敗。
- `ro_minimap_marks_test`：多一項 2337 不畫，先確認失敗。
- `ro_coverage_extras_test`：類型 2、3 的句子用 `boss_name` 換成中文名，先確認編譯失敗。
- `ro_build_map_npcs_selftest`（新，Python）：用一個小的假 rathena 目錄測檔案順序（import 先讀、`delnpc:` 移除）、外觀常數、註解與腳本內容不算 NPC、浮動 NPC、複製品、隱藏外觀、`warp` 與複製的傳送點、外觀 45 的腳本傳送點、`OnInit` 藏起來的 NPC、商店、`boss_monster`。先在沒有產生器時確認失敗。
- `ro_datagen_parsers_selftest`：多一項 `town_rows`，先確認失敗。

建置與檢查（`<work>/par/npc55/build`）：ctest 113 項通過（`ro_packet_lengths_vs_robrowser`、`ro_build_hd_pack_selftest` 同樣略過），`--list-modules` 17 個模組 0 失敗，`--list-handlers` 184 個 0 失敗。`cmake --install` 到暫存的 `<work>/par/npc55/dist`，確認 `map_npcs.tsv` 和 `build_map_npcs.py` 有裝進去。

離線截圖：用一個不進 git 的小程式，以 client 的 `Minimap::image`、`list_spots`、`town_icons` 畫出 prontera 的小地圖（只有全圖的部分，沒有伺服器送的單位），存在 `<work>/par/npc55/minimap_prontera_towns.png`，右邊加上「工具店」提示的是 `minimap_prontera_towns_hover.png`。16 個城鎮圖示的位置都用 `name_at` 對過名稱。有幾組圖示靠得很近（例如 prontera 南門 151,29 的卡普拉和 160,29 的解說員），12 px 的圖會疊在一起，滑鼠指到的是後畫的那個。這一輪沒有連伺服器實測。

第一輪本機 rathena 實測：`tools/mcp/scenarios/minimap_marks_case.py`，SkillTest7，12 項全過，資料表還原後和快照相同。

| 檢查 | 結果 |
| --- | --- |
| prontera 有 206 個有名字的標記，包含視野外的卡普拉和「→ 」開頭的傳送點 | 通過 |
| 滑鼠停在卡普拉上顯示「卡普拉 職員」 | 通過（`m2_hover_npc.png`） |
| 按「NPC」後 NPC 與傳送點標記消失，再按恢復 | 通過（`m3_npcs_off.png`） |
| prt_fild07 召喚的波利之王（`is_boss` 1）和黃金蟲（`is_boss` 2）都有標記和名字 | 通過（`m4_bosses.png`、`m5_hover_mvp.png`） |
| prt_maze03 用凸面鏡：紅十字、提示「MVP 巴風特」、聊天框出現 1225 那句 | 通過（`m6_boss_info.png`、`m7_hover_boss_info.png`） |

截圖是 Gravity 的美術，不放進 git，留在 `<work>/par/minimap54/live4/`。

## 7. 待使用者決定與還沒做的

1. **整張圖的 MVP 與小王**：rAthena 只在凸面鏡生效時送 `ZC_BOSS_INFO`，而且一張圖只送一隻 `boss_monster` 生出來的 Boss；小王和其他魔物不在視野內時，伺服器什麼都不送。要讓所有 MVP、小王隨時出現在小地圖上，得改伺服器（例如另送位置封包），這是遊戲規則的改動，這次沒有動。使用者 2026-12-19 決定在 ro_server 做，見 §8。
2. ~~導航表的 NPC 是 twRO 的清單~~：2026-12-19 使用者決定改用伺服器 NPC 腳本產生的清單，見 §4。
3. ~~`Towninfo.lub` 的城鎮圖示~~：2026-12-19 加上，見 §4.4。
4. ~~凸面鏡聊天訊息的魔物名稱~~：2026-12-19 改成 twRO 中文名，見 §3 第 4 點。
5. **清單的限制**：腳本在執行中才叫出來或搬動的 NPC（`enablenpc`、`movenpc`、`duplicate` 指令產生的動態 NPC），清單不知道，要等走近由伺服器送來。`OnInit` 藏起來的 NPC 判斷是推論（§4.1）。
6. **還沒線上實測**：第二輪只有單元測試和離線截圖，還要連 rathena 或 ro_server 確認換地圖後清單、城鎮圖示、凸面鏡的中文句子都正確。
7. **小地圖提示的 MVP 名稱**：仍用 `Navi_Mob` 查（§3 第 3 點）；聊天訊息用的 `boss_display` 也可以給提示用，留給改 MVP 標記的分支決定。

## 8. ro_server 的整張圖 Boss 標記（boss55）

2026-12-19，分支 `feat/boss55-minimap-bosses`。使用者決定：連 ro_server 時，小地圖隨時顯示同地圖所有 MVP、大王、小王，不用凸面鏡。這是刻意跟 rAthena 不同的遊戲規則（`docs/4-status/42-coverage/426-rathena-diff.md` §7.2）。

伺服器送 ro_server 自己的封包 `ZC_ROSERVER_BOSS_MARKS`（`0x7f00`）：進圖時一份完整清單，Boss 出現、離開、藏起來、重新現身、變身時送變動，移動中的每 1000 毫秒更新。玩家在視野裡看不到的 Boss（隱匿、偽裝等）伺服器不送，client 不用另外判斷。格式和送的時機見 [ro_server 自己的封包](../../2-dev/22-server/226-custom-packets.md) §1。rAthena 不會送這個封包，連 rAthena 時小地圖跟 §1～§7 一樣。

client 的處理：

| 情況 | 做法 |
| --- | --- |
| 完整清單（full 1） | 換掉所有 Boss 標記；空清單就清光 |
| 變動（full 0） | 每筆新增、移動或更新一個標記（變身後的外觀與 Boss 種類）；boss_type 0 的那筆移除（死了、離開地圖、藏起來、變成一般魔物） |
| 換地圖（`ZC_NPCACK_MAPMOVE`） | 清掉，等新地圖讀完後伺服器送的清單 |
| 這隻 Boss 在視野內 | 不畫這份清單的標記，畫 §2 單位自己的標記（位置比較即時） |

- 顏色、大小和 §2 一樣：MVP 紅色 6 px，小王橘色 5 px，畫在 NPC 和隊友上面。
- 名稱：用 client 的魔物中文名表（`TwroText::monster`，`twro_text.tsv` 的 mob 列，跟視野內魔物的名字同一個來源）；表裡沒有的魔物照伺服器送的名字顯示。
- 「NPC」按鈕不影響這些標記。
- 畫的順序（2026-12-19 跟 npc55 合併後）：城鎮圖示、NPC 與傳送點、隊友與公會、視野內的 Boss，最後是這份清單的 Boss，所以 Boss 標記在最上面。
- 凸面鏡：ro_server 2026-12-19 起照 rAthena 送 `ZC_BOSS_INFO`（§3），跟這份清單同時存在；凸面鏡的紅十字是另一種標記，兩者都畫。

程式位置：

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/ui/boss_radar.{hpp,cpp}` | 收封包後的標記清單（`Radar::apply`）、換成小地圖標記並略過視野內的 Boss（`Radar::spots`）。沒有 GL，可單元測試 |
| `ro_client/src/net/online_units.cpp` | `on_zc_roserver_boss_marks` |
| `ro_client/src/net/online_session.cpp` | 換地圖時清掉 |
| `ro_client/src/app/client_minimap.cpp` | `minimap_dots()` 在視野內的 Boss 之後加上這些標記 |
| `protocol/packets.yaml` | 封包定義（`custom: ro_server`），產生 `ro::protocol::gen::ZcRoserverBossMarks` |

測試：`ro_boss_radar_test`（先寫，確認因為沒有 `ui/boss_radar.hpp` 編譯失敗後才實作）測完整清單、變動、移除、空清單、換地圖、視野內略過、中文名和沒有中文名時的退路。`ro_client/tests/packet_handlers_expected.txt` 多了 `handler zc_roserver_boss_marks` 和 `table 0x7f00`（這個號碼不在 rAthena 的長度表裡）；`tools/testing/check_packet_lengths.py`（ctest `ro_packet_lengths`）改成 `custom: ro_server` 的封包不比對長度，反過來檢查長度表裡沒有它的號碼。

建置與檢查（2026-12-19，`<work>/par/boss55/build`）：ctest 112 項通過（`ro_packet_lengths_vs_robrowser`、`ro_build_hd_pack_selftest` 照舊略過），`--list-modules` 17 個模組 0 失敗，`--list-handlers` 185 個 0 失敗。
