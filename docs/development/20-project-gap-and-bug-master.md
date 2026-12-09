# 全專案盤點、技能測試管線除錯與剩餘實作總表（Claude 實作指引）

> 盤點日期：2026-12-07｜基準分支：`feature/ro-client-skill-complete`（已含 `main` 合併之 `feature/ro-client-skills`）
> 本文件整合全專案程式碼（`ro_core`、`ro_client`、`ro_studio`、`tools`、69.6k LOC C++20＋3.9k LOC Python）、全 `./docs`（審查／覆蓋率／功能文件）、`assets/skill-test/full/` 實測紀錄，以及 5 個上游開源參考 repo（`rustnarok-client`、`korangar`、`roBrowserLegacy`、`rathena`、`open-midgard`）。
> **定位**：這份文件專為 Claude 接手寫程式設計，分為 **(一) 技能測試管線 24 個具體 Bug 與修法**、**(二) Code Review 缺口（Critical／High 已修）**、**(三) 對比開源 Repo 尚未實作的功能清單**、**(四) 建議執行批次順序（Batch 1 → Batch 6）**。

---

## 一、`assets/skill-test/full/` 實測鑑識與技能管線 24 個具體錯誤＋修法

> Claude 目前跑出的 `assets/skill-test/full/` 紀錄（最後更新 `2026-12-07 00:02`）已揭露多個程式與工具 bug；**請先修完本節錯誤，再重跑全職業掃描**，否則會重複浪費時間並覆蓋結果。

### 1.1 為什麼 `full/` 的數據看起來殘缺？（現場還原）
1. **`results.tsv` 只剩 28 列（只有 Sorcerer `4067`）**：`client.log` 顯示 Run 1（`L2–L7644`）其實跑完了 73 個男／通用職業（934 技）；但 Run 2（`L7646–L7765`）單跑 `--sweep-jobs 4067` 時，`tools/testing/skill_sweep.py:198-226, 372` 的 `report()` 把整份 `results.tsv` 覆寫成只有 Sorcerer；接著 Run 3（`L7767–L9479`）跑 `--redo`，先用 `drop_rows()`（`skill_sweep.py:288-312`）**破壞性刪除**了 `raw.tsv` 內的重測列，又在 `Meister 4253`（`MT_AXE_STOMP`）中斷，導致 `report()` 沒跑到且 `4253..4308` 的紀錄被刪光。
2. **缺少的 8 個職業是哪 8 個**：
   - **6 個女性限定職業**（`20` Dancer、`4021` Gypsy、`4069` Wanderer、`4212` Oboro、`4264` Trouvere、`4305` Shiranui）：因為測試帳號 `skilltest2` 是男性，rAthena `pc_jobchange` 拒絕轉職（`tools/testing/skill_sweep_list.py:178`）。→ **解法**：需準備一個女性測試帳號另跑這 6 個職業。
   - **`23` SuperNovice**：所有技能皆已在初心者／一轉出現，`own()` 技能數為 0，屬正常。
   - **`4304` Shinkiro**：Run 1 全數 `noresponse`（無被動），Run 3 開跑前被 `drop_rows()` 刪掉又在 `4253` 中斷。
3. **74 筆 `noresponse` 與 129 筆 `rejected` 的真正元兇**：
   - **12 筆其實是伺服器拒絕**：收到非紅色的 `ZC_MSG`（如「該技能無法在此處使用」、「必須裝填聖屬性子彈」），但 `client_update.cpp:972` 只對紅字加 `!` 前綴，`skill_sweep.py:157` 忽略非 `!` 訊息。
   - **23 個 Summoner（`4218`）技能全鎖死**：施放 `SU_HIDE`（`5020`）進入 `SC_SUHIDE`，`skill_sweep.cpp:19, 212-215` 的 `hidden_options` 沒清 `SC_SUHIDE`，導致後續 23 招全被 rAthena 靜默丟棄。
   - **19 個限對其他玩家施放的 `Support` 技**（如 15 招靈魂師 `SL_*`、`CR_DEVOTION`、`CR_PROVIDENCE`、`CG_MARIONETTE`、`SR_POWERVELOCITY`）：`skill_sweep.cpp:333` 全對 `self` 放，被伺服器靜默忽略。
   - **4 個 Lord Knight 裝備武器失敗**：`LK_TENSIONRELAX`（`358`）讓角色坐下，`skill_sweep.cpp` 沒檢查 `hero.sitting` 站起來，後續換裝全被拒。
   - **8 個 Mechanic 魔導機甲技失敗（`cause 72`）**：`skill_sweep_list.py:242-260` 完全沒解析 `skill_db.yml` 的 `Requires.Equipment`。
   - **8 個 Soul Reaper（`4240`）技失敗（`cause 74`）**：`skill_sweep.cpp:243` 送 `@spiritball`，應改送 `@soulball`。
   - **3 個 Gunslinger 彈藥裝備失敗（`gear:Arrow:1750`）**：`skill_sweep_list.py:248-256` 沒依職業過濾 `Ammo` 順序，拿弓箭給神槍手裝。

---

### 1.2 具體錯誤與修改指引（24 項）

#### A. `skill_sweep` C++ 端（`ro_client/src/sweep/skill_sweep.cpp`、`client_update.cpp`）
| # | 位置 | 錯誤原因 | 修改方式 |
|---|---|---|---|
| **B1** | `skill_sweep.cpp:19, 211-215` | 未清 `SC_SUHIDE`、`SC_NEWMOON`、`SC_CLOAKINGEXCEED`、`SC_CAMOUFLAGE`、`SC_TRICKDEAD` 與坐下狀態（`hero.sitting`），導致 23 招喵族＋4 招騎士鎖死 | 每次施放前若 `frame.hero.sitting` 則站起；若持有上述阻擋行動的 EFST 則執行 `@die`+`@alive` 或清狀態並重套 `state_setup()`；另於 `begin_job()`（`:166`）重設 `silent_run_ = 0` |
| **B2** | `skill_sweep.cpp:243` | 固定送 `@spiritball N`，造成 Soul Reaper／Soul Ascetic（`4240`/`4303`）8 招 `cause 74` | `const char* cmd = (job_ == 4240 || job_ == 4303) ? "@soulball " : "@spiritball ";` |
| **B3** | `skill_sweep.cpp:324, 570` | 直接呼叫 `online.skills().at(row.skill_id)`，技能表若中途更新會丟 `std::out_of_range` 崩潰 | 改用 `find()` 檢查不存在時回傳等級 `0` |
| **B4** | `skill_sweep.cpp:553-560` | 靜默重試回到 `Phase::skill_prep` 時，未重設 `ammo_sent_`、`equip_deadline_`、`gear_note_` | 在 `if (silent && !rewarped_)` 內一併重設三者 |
| **B5** | `skill_sweep.cpp:550-552` | `silent` 判定漏掉 `seen_.target_status.empty()`，純上目標負面狀態的技能會被誤判無回應重放 | 補上 `&& seen_.target_status.empty()` |
| **B6** | `skill_sweep.cpp:418-423` | 若登入時不在 `config_.map`，`altitude.tile(config_.spot).walkable()` 永遠不會執行 | 改用 `bool spot_checked_ = false;`，在抵達 `config_.map` 且 `world.map` 就緒時檢查一次 |
| **B7** | `client_update.cpp:972`、`skill_sweep.py:157` | 只對紅字加 `!`。非紅字拒絕可能漏判，無關紅字也可被分類成拒絕。 | 保留事件類型、訊息代碼、來源與釋放時間。以同次施放的明確拒絕或已對照的訊息代碼判定，無法歸因的系統訊息保留供複查。測已知拒絕、無關紅字、一般公告及拒絕後又收到其他事件。 [重現和驗收](21-history-and-code-audit.md) |

#### B. `skill_sweep` Python 工具（`tools/testing/skill_sweep.py`、`tools/testing/skill_sweep_list.py`）
| # | 位置 | 錯誤原因 | 修改方式 |
|---|---|---|---|
| **B8** | `skill_sweep.py:198-226, 372` | 跑單職 `--jobs 4067` 時，`report()` 直接覆寫整份 `OUT/results.tsv` | `run()` 結尾一律對全部 `plan` 產出 `OUT/results.tsv`，只有顯式下 `report --jobs ... --out-tsv ...` 才過濾 |
| **B9** | `skill_sweep.py:288-312` | `--redo` 前直接呼叫 `drop_rows()` 刪 `raw.tsv`，中斷即永久遺失先前結果 | 改寫前備份 `raw.tsv.bak`，或改成 append-only＋傳 `--sweep-redo` 給 client（`report()` `:197` 本就取最後一筆） |
| **B10** | `skill_sweep_list.py:242-260` | 未解析 `Requires.Equipment`，8 招 Mechanic 魔導技全 `cause 72` | 解析 `req.get("Equipment")` 並加入 `items`（若為可裝備物亦加入 `weapons`） |
| **B11** | `skill_sweep_list.py:248-256` | `Ammo` 沒依職業過濾（神槍手拿到箭矢），且有 `Ammo` 無 `Weapon` 時沒自動配對應武器 | 依職業群組排序 `Ammo`（槍手→Bullet/Shell/Grenade、忍者系→Shuriken/Kunai、機匠→Cannonball、弓手→Arrow），並補配對應武器 |
| **B12** | `skill_sweep_list.py:203` | `representative()` 排序鍵是布林 `> 1`，當所有裝備等級都 > 1 時沒挑最低等 | 改為 `(int(r.get("EquipLevelMin","0")) > 1, int(r.get("EquipLevelMin","0")))` |
| **B13** | `skill_sweep_list.py:226, 258-259` | 全域只挑一個 `shield`，沒檢查 `wearable(r, tree["job"])` | 改為逐職業用 `wearable()` 挑該職業可裝備的盾牌 |

#### C. 技能流程與狀態圖示（`online_skills.cpp`、`skill_flow.cpp`、`status_icons.cpp`）
| # | 位置 | 錯誤原因 | 修改方式 |
|---|---|---|---|
| **B14** | `online_skills.cpp:57` | `find("ï¿½")` 是雙重編碼亂碼位元組，無法過濾真正的 UTF-8 U+FFFD | 改為 `find("\xEF\xBF\xBD")` |
| **B15** | `online_skills.cpp:50, 65` | 本地化訊息覆寫 `status_`，抹掉數字 `cause N`，讓掃描工具無法分類失敗碼 | `chat_lines` 顯示本地化文字，`status_`／trace 保留 `(cause N)` |
| **B16** | `skill_flow.cpp:36-40, 54-61`、`online_skills.cpp:284-286` | `color()` 忽略 `Number::blue`（藍連擊畫成黃色）；單段藍連擊用 `combo_final` 導致 `:286` 漏播擊中音效 | `color()` 增加 `bool blue` 參數；`Number` 加 `bool play_sound` 或於 `:286` 補上 `(!combo && number.blue)` |
| **B17** | `status_icons.cpp:26-32` | 持續時間剛好 60,000 ms 時 `(now - start) / (end - 60000 - start)` 產生 `0.0/0.0 = NaN` | 改 `end <= now_ms + 60000` 並保護 `denom <= 0` |

#### D. 特效繪製、掃描工具與音效（`render_effects.cpp`、`effect_sweep.cpp`、`effect_scan.py`、`audio.cpp`）
| # | 位置 | 錯誤原因 | 修改方式 |
|---|---|---|---|
| **B18** | `render_effects.cpp:1262-1264` | `value("red", 1) ? value("red", 1) : 1` 把明確指定的 `0` 轉成 `1.0`，彩色粒子全部漂白 | 直接用 `float(value("red", 1))`、`green`、`blue` |
| **B19** | `render_effects.cpp:1651, 1660-1664` | `has("angleRand[0]")` 檢查 `!= 0`，導致 `[0, 360]` 等起始為 0 的 2D 範圍被整個忽略 | 改為 `row.numbers.contains("angleRand[1]")`（與 `:1641` 一致） |
| **B20** | `render_effects.cpp:114-118` | `--effect-sweep` 的 `force_clear` 只清 `playing_effects`，沒清 `track_effects`，會污染下一個特效底圖 | 補 `track_effects.clear()` 並在 `if (force_clear)` 呼叫 |
| **B21** | `render_effects.cpp:163-166, 171-174` | `%d` 變體用 `SDL_GetTicks()` 取餘數，同毫秒產生的多個特效／音效永遠抽到同一個編號 | 改用 `std::uniform_int_distribution<int>(low, high)(effect_random)` |
| **B22** | `effect_sweep.cpp:158-159` | `best.changed == 0` 時寫出錯誤邊界 `0,height_-1,0,height_-1` | `best.changed ? (height_ - 1 - best.bottom) : 0`（`top` 同理） |
| **B23** | `tools/testing/effect_scan.py:65-66, 253` | 未捕捉 `subprocess.TimeoutExpired`（單一卡死就中斷全掃描）；`:253` `files.update()` 覆蓋巢狀字典 | `run_batch()` 捕捉 `TimeoutExpired` 回傳失敗記進 `crashed.txt`；合併巢狀 `textures` dict |
| **B24** | `ro_client/src/audio/audio.cpp:53-58, 64-74` | 在 `SDL_BindAudioStream` 之前就 Put+Flush；`stop()` 未重設 `clip.last_ms`，停掉後 100 ms 內重播會被節流吃掉 | 改先 `SDL_BindAudioStream` 再 Put+Flush；`stop()` 內重設 `clip->second.last_ms = -1e9`；並依 `korangar-audio` 改回傳分階段結果列舉 |

---

## 二、Code Review 缺口（2026-12-10 更新：Critical／High 已全部修完）

12/06 審查列出的 Critical 和 High，2026-12-08 都已經修好，每項都有 commit 和測試。逐項狀態見 [12/06 完整審查](issues/full-review-2026-12-06.md) §1 和 [修正清單](issues/ro-client-fix-list-2026-12-06.md)。這一節原本照 12/06 寫「未修」，2026-12-10 對照目前程式碼後更新。

### 2.1 `ro_core`（1 Critical＋11 High，已修）

| 項目 | 狀態 |
| --- | --- |
| Critical：`sprite_raster.cpp` .act 縮放溢位、畫布沒有上限 | 已修 `d92b400`：座標超出 ±8192 的圖層略過，畫布上限 4096×4096 |
| Critical：`map_scene.cpp` 先寫索引後 `push_back` | 已修 `ef596a5` |
| `HC_CHARLIST_NOTIFY` 頁數沒有上限 | 已修 `69fea0f`：夾在 1–96 |
| `CharSession` 斷線後沒檢查 `connection_` | 已修 `69fea0f`：`link()` 沒連線時丟 `NetError` |
| `decode_inventory_list` 的 `option_count` 越界 | 已修 `1c27d40`：夾在 0–5 |
| `encode_buy`／`encode_sell` 16-bit 長度截斷 | 已修 `1c27d40`：超過 32768 bytes 丟 `ProtocolError` |
| `sprite_texture` 寬×高溢位與越界讀 | 已修 `d92b400` |
| `palette_contexts` 沒填入、缺調色盤就丟掉整隻角色 | 已修 `d92b400` |
| `grf.cpp` CP949 轉換截斷與 `iconv` 沒檢查 | 已修 `ef596a5` |
| `rsw.cpp` v2.6 build 162–185 判斷失效 | 已修 `ef596a5` |
| `net.cpp` 阻塞式 `connect`、`recv`、`SIGPIPE`、`EINTR` | 已修 `69fea0f`：非阻塞、可取消，新增 `ro_net` 測試 |
| 登入時箭矢裝備狀態寫錯欄位（cr-1205 P2） | 已修 `1c27d40` |

Medium 中，`char_select.cpp` 沒等分頁收完（C2）已修 `69fea0f`。其餘幾項（過期 PIN 重試的 opcode、`rsm_mesh.cpp` 平滑群組 `0`、6 個變長解碼器防截斷）待逐項複核。

### 2.2 `ro_studio`（3 High＋5 Medium，已修）

`a51ec8c`（2026-12-08）：選「（無）」後重組紙娃娃、雙擊道具表先檢查索引並在 `menu.exec()` 前複製資料、Qt slot 接住例外；Medium #4–#9 一併修正。新增 ctest `ro_studio_logic`。

### 2.3 `tools`／`server`／`CMake`（High，已修）

`a51ec8c`、`c714b6c`（2026-12-08）：`connect_test` 忙等、`lub_dump` 沙盒與未定義行為、Python 產生器的編碼和無限迴圈、`refactor_baseline.py` 缺情境仍回 PASS、macOS `BUNDLE DESTINATION`、`server/start.sh` 轉送 `SIGTERM`。`refactor_baseline.py` 已改用 repo 根目錄的相對路徑。

### 2.4 `ro_client` 待拍板 5 項（2026-12-08 已定案並修正，`174cff2`，見 [ro-client-fix-list-2026-12-06.md](issues/ro-client-fix-list-2026-12-06.md) §2）
1. `map_renderer.cpp:80`：`alpha < 0.1` 裁切到反鋸齒文字（建議改獨立 uniform 給 HUD）。
2. `map_renderer.cpp:44`：非等比／鏡像縮放法線矩陣。
3. `client_update.cpp`：單幀 `ms` 上限裁切策略。
4. `client_layers.cpp`：`--no-labels` 隱藏 NPC 對話仍收 Enter／Esc。
5. `weather_sound.cpp`：雨聲即時音量隨設定更新。

---

## 三、對比開源 Repo 尚未實作的功能清單（依優先序分類）

> 基準盤點：`ro_core` 已支援 GRF `0x102`/`0x200`/`0x300`＋MixCrypt、RSM2 v2.2/v2.3、四轉特性素質、`roBrowserLegacy` 101 介面元件與 393/263 封包。以下列出**相對於 `rustnarok-client`、`korangar`、`roBrowserLegacy`、`rathena`、`open-midgard` 仍缺少的功能**：

| 代號 | 分類 | 缺少項目 | 具體參考來源 |
|---|---|---|---|
| **G1** | 技能特效與音效 | **本地特效／音效覆寫表＋高頻空白技補齊**（修 `13` `safetywall`、`734` `chainlight.wav`、`727` `crimson_r.wav`、`ef_s_storm`，並補齊 164 空白＋103 純音效＋91 缺漏 Effect ID） | `upstream/rustnarok-client/src/fx/effects.txt`（5,972 行）、`world_str.txt`（1,317 行） |
| **G2** | 技能與地面單位 | **19 個未進 `skill_units` 的 `groundEffectId`**（`online_skills.cpp:275`）與單位生命週期去重／清理 | `upstream/rustnarok-client/src/events.rs:3952`、`upstream/korangar/korangar/src/lib.rs:1723` |
| **G3** | 技能與音效診斷 | **分階段音效錯誤診斷＋536 WAV 離線全解碼掃描＋`--skill-sweep` 紀錄音效事件**（即使 `--mute` 也能驗找檔與解碼）（2026-12-08 核對：分階段診斷已完成，`Audio::play_result` 回傳 `PlayResult`，分成 played、missing、decode_failed、volume_zero、throttled_same、throttled_max、no_device、stream_failed 八種，`--trace` 會印出每次播放的結果（`ro_client/src/render/render_effects.cpp:574`），測試是 `ro_audio_result_test`。536 個 WAV 的離線全解碼掃描，以及 `tools/testing/skill_sweep.py` 記錄音效事件，這兩項還沒做） | `upstream/korangar/korangar-audio/src/lib.rs:682,839`、`upstream/rustnarok-client/src/control.rs:545` |
| **G4** | 渲染（地形） | **GND 坡面平滑法線＋角色地面 lightmap 陰影係數**（2026-12-07 `6154e0a` 完成：頂面改用周圍格子平均的角落法線，格子顏色改成每格一個 texel 線性取樣，lightmap 只取內側 6×6，照 `Ground.js` 的 getSmoothNormal） | `upstream/roBrowserLegacy/src/Loaders/Ground.js:329-333,394`、`EntityRender.js:341` |
| **G5** | 渲染（模型） | **RSM2 v2.3 UV 軌跡動畫實際上傳**（2026-12-08 `feature/ambient-uv` 完成：`ro::apply_uv_tracks()` 處理五種類型，上傳頂點前套用，只有 UV 軌道的模型也會重新取樣，見 [ambient-uv.md](ro-client-features/ambient-uv.md)；類型 4 的旋轉軸心還沒用實際模型對照） | `upstream/rustnarok-client/src/model.rs:623` |
| **G6** | 音效（環境） | **RSW Type-3 地圖環境音播放**（2026-12-08 `feature/ambient-uv` 完成：依範圍框距離算音量、照 `cycle` 重播、換地圖停掉舊音源，見 [ambient-uv.md](ro-client-features/ambient-uv.md)；還沒有左右聲道定位） | `upstream/rustnarok-client/src/tick.rs:59`、`korangar-audio/src/lib.rs:468-615`、`upstream/open-midgard/tools/tests/AmbientSoundTests.cpp` |
| **G7** | 玩法（副本） | **紀念迷宮／副本（Memorial Dungeon）介面與封包**（排隊、建立、閒置／限時倒數、銷毀）（2026-12-08 `feature/memorial` 完成：`0x02cb`–`0x02cf`，skilltest3、skilltest4 在無限之塔實測 26 項通過，見 [memorial.md](ro-client-features/memorial.md)） | `upstream/rathena/src/map/instance.cpp:411`、`upstream/rustnarok-client/src/events.rs:4583`、`ui/memorial.rs` |
| **G8** | 渲染（模型） | **Granny 2（`.gr2`）模型解析與繪製**（2026-12-08 `feature/gr2` 完成：86 個職業畫成有動畫的模型，見 [gr2.md](ro-client-features/gr2.md)；剩公會徽章、寶箱動畫與大小待對照官方畫面） | `upstream/rustnarok-client/src/gr2.rs`（含 `oodle0.rs`、`bink.rs`）、`upstream/open-midgard/tools/tests/check_gr2_monsters.py` |
| **G9** | 渲染（精靈） | **多層 Sprite 雙階段繪製＋`tilted_depth` 防 Z-fighting**（`alpha >= 159/255` 實心／`< 159/255` 半透明）＋overlay/billboard 貼圖快取 | `upstream/rustnarok-client/src/world.rs:476-495` |
| **G10** | 封包與獨立發行 | ~~**自產 `20260219` 封包長度表**（擺脫對 `upstream/roBrowserLegacy/packets2025_len_main.js` 依賴）~~（2026-12-08 完成，[封包表](packet-table.md) §7）＋核對 2023–2025 封包差異（`0x0BE9`/`0x0BEA`、`0x0BF5`、`0x0C22`、20250402 以物易物） | `upstream/rustnarok-client/tools/packet-lengths/run.sh`、`upstream/rustnarok-client/src/net.rs:23-55` |
| **G11** | 技能視覺（進階） | **原味程式化幾何特效（`CPrim`）與三／四轉 3D 世界特效**、傭兵 AI 放技能、技能動作切格調速 | `upstream/rustnarok-client/src/fx/prims/`（57 檔）、`world_fx/`（12 檔） |
| **G12** | 測試與架構 | **非同步地圖／資源背景載入**、**可控時鐘步進／錄影重播（RRF／Control Socket）**、**GitHub CI 納入 `ro_client`／`ro_studio` 跨平台建置**（2026-12-08 加上 `.github/workflows/ro-client.yml`：Windows 與 Linux 建置 ro_client、ro_studio，跑 ctest 和兩個 `--check`；還沒在 GitHub 上跑過） | `upstream/korangar/korangar/src/loaders/async/mod.rs`、`upstream/rustnarok-client/src/control.rs`、`upstream/roBrowserLegacy/src/Engine/Replay/ReplayPlayer.js` |

---

## 四、建議 Claude 執行順序（Batch 1 → Batch 6）

> **原則**：先修會讓測試失真的 bug，再補資料與高風險底層缺陷，最後再做新功能擴充。每一批做完都跑 `ctest --test-dir build -C Release --output-on-failure` 並確認 9 個唯讀上游子目錄乾淨。

1. **Batch 1 — 修完技能測試管線 24 個 Bug＋跑完完整 79 職（含女角 6 職）＋音效全診斷**
   - 修完 **B1–B24**（`skill_sweep.cpp`、`skill_sweep.py`、`skill_sweep_list.py`、`online_skills.cpp`、`skill_flow.cpp`、`status_icons.cpp`、`render_effects.cpp`、`effect_sweep.cpp`、`effect_scan.py`、`audio.cpp`）。
   - 完成 **G3**（分階段音效診斷＋536 WAV 離線解碼掃描＋`--skill-sweep` 記錄音效事件）。
   - 重跑完整 79 職（男角 73 職＋女角帳號 6 職）＋19 個 `needs_unit`＋水邊 `ef_cd`＋5 招實機有聲驗證，產出正確完整的 `docs/development/ro-client-features/skill-sweep-results.md`。
2. **Batch 2 — 補齊本地技能特效／音效覆寫表與地面單位（G1、G2）**
   - 建立 `tools/skill_effect_overrides.json` 修 `13`、`734`、`727`、`ef_s_storm` 與 Batch 1 WAV 掃描找出的根目錄路徑錯位。
   - 接上 19 個缺少的 `groundEffectId`，並對照 `upstream/rustnarok-client/src/fx/effects.txt` 補齊熱門職業空白／純音效技能。
3. **Batch 3 — 修完 `ro_core` Critical／High 審查缺陷（§2.1）**（2026-12-08 完成）
   - `sprite_raster.cpp`、`map_scene.cpp`、`char_select.cpp`、`protocol.cpp`、`appearance.cpp`、`grf.cpp`、`rsw.cpp`、`net.cpp`（非阻塞 `connect`/`recv`＋`SIGPIPE`），並補上 `ro_net_test` 與 `char_list_pages` 測試。
4. **Batch 4 — 補齊渲染與環境音缺口（G4、G5、G6）**
   - GND 平滑法線＋角色地面 lightmap 陰影、RSM2 v2.3 UV 軌跡上傳、RSW Type-3 環境音播放、`rsm_mesh.cpp` 平滑群組 `0` 修正。
5. **Batch 5 — 清理 `ro_studio` 與 `tools`/`server`/`CMake` 審查缺陷（§2.2、§2.3）**（2026-12-08 完成）
   - 修 `ro_studio` 3 High＋5 Medium、`connect_test.cpp`、`lub_dump.cpp`、Python DB 產生器、`refactor_baseline.py`、`CMakeLists.txt`、`server/start.sh`。
6. **Batch 6 — 獨立封包表、副本、GR2、Sprite 深度排序與 CI（G7–G12）**
   - 自 rAthena 標頭產出獨立 `20260219` 長度表並核對 2023–2025 封包差異、紀念迷宮 UI、`.gr2` 模型、Sprite `tilted_depth`、非同步資源載入與 CI 納入 GUI 建置。
