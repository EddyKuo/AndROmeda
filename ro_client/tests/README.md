# ro_client/tests

`ro_client` 的單元測試和登記表檢查。資料夾維持平放：每個 `*_test.cpp` 是一支測試執行檔，只連它需要的幾個 `src/` 檔案，不開視窗。全部登記在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)` 區塊，CTest 名稱和執行檔同名（`ro_xxx_test`）。

## 內容

共 105 支 `*_test.cpp`，加上 3 個直接執行 `ro_client` 的登記表檢查，合計 108 個 CTest。CTest 名稱是檔名前面加 `ro_`，例如 `gps_test.cpp` 對應 `ro_gps_test`。

### 移動、選取與鏡頭

| 檔案 | 驗證的功能 |
| --- | --- |
| `mouse_walk_test.cpp` | 按住滑鼠走路的間隔、目標格、鏡頭跟隨、滑鼠所在格的方框 |
| `gps_test.cpp` | GPS 狀態機：卡普拉傳送、傳點、選單、錢不夠、取消、找不到 NPC |
| `look_to_test.cpp` | 坐著或按 Shift 點地面只轉向 |
| `target_snap_test.cpp` | 點擊與技能瞄準會鎖定哪個單位，`/snap`、`/itemsnap` |
| `pvp_target_test.cpp` | 哪些地圖規則下，點玩家算攻擊 |
| `camera_tilt_test.cpp` | Shift+拖曳、Shift+滾輪調整俯角，範圍 5～89 度 |
| `camera_rig_test.cpp` | HD-2D 鏡頭：平滑程度和 FPS 無關、換地圖直接到位、對話近景、震動、視角 |
| `line_of_sight_test.cpp` | 鏡頭與角色之間有沒有模型擋住 |

### 單位的外觀與標示

| 檔案 | 驗證的功能 |
| --- | --- |
| `mount_body_test.cpp` | 騎乘、換裝、全職業坐騎時用哪個身體 |
| `doll_look_test.cpp` | 以物品編號送來的盾牌外觀；缺少的部位只記一次 log |
| `companion_follow_test.cpp` | 鷹與狼：依職業挑圖、跟隨、停在名字上方、閃電衝擊的俯衝 |
| `damage_number_test.cpp` | 傷害數字：動作、透明度、方向，普攻、暴擊、連擊、左手各跳哪些數字 |
| `render_gaps_test.cpp` | 武器外觀、手推車跟隨、特效列的前後順序與重播 |
| `invisible_units_test.cpp` | 傳點、隱藏 NPC 不畫身體 |
| `unit_model_test.cpp` | GR2 模型的座標軸、轉向、依貼圖分組 |
| `mob_elements_test.cpp` | 魔物頭上的屬性圖示與對照表 |
| `emotion_anchor_test.cpp` | 表情泡泡的高度會隨鏡頭縮放 |
| `head_anchor_test.cpp` | 倒地時名字與傷害數字維持高度，數字和死亡等到打中才出現 |
| `unit_counters_test.cpp` | 召喚物血條、影痕，以及死亡選單何時出現「原地復活」 |

### 技能與戰鬥

| 檔案 | 驗證的功能 |
| --- | --- |
| `skill_reach_test.cpp` | 技能超出射程時先走到哪一格 |
| `skill_flow_test.cpp` | 狀態圖示排列與倒數扇形、傷害與治療數字、失敗訊息 |
| `skill_hit_effects_test.cpp` | 技能特效相對傷害封包的時間、弓的攻擊時機 |
| `skill_motion_test.cpp` | 動作時間軸和技能動作的串接 |
| `skill_polish_test.cpp` | 技能命中動作、取消詠唱、生命體 AI |
| `three_d_motion_test.cpp` | Soul Strike、吸取粒子的路線和箭的飛行時間 |
| `cooldowns_test.cpp` | 技能與物品冷卻的記錄 |
| `guild_skill_test.cpp` | 主動公會技能可從公會視窗或快捷列使用，被動和沒學的不行 |
| `skill_desc_test.cpp` | 未學技能的清單列與點擊、快捷列的技能說明 |

### 特效

| 檔案 | 驗證的功能 |
| --- | --- |
| `body_effects_test.cpp` | `/aura` 切換時，99 級光環跟著換 |
| `effect_row_fields_test.cpp` | 特效列的淡入淡出、脈動、隨機角度、跟著方向轉 |
| `effect_path_fallback_test.cpp` | 特效檔改找 twRO 的替代路徑 |
| `str_layout_test.cpp` | STR 特效圖在單位或格子上的位置 |
| `option_effects_test.cpp` | Sight、Ruwach 開關時的特效 |
| `entity_fx_test.cpp` | 改變單位外觀與移動的封包、排行榜查名字 |
| `item_use_effect_test.cpp` | 喝藥水的特效、死亡魔物的血條消失 |
| `fx_family_test.cpp` | Endure 與 Soul Strike 軌跡、冷笑話台詞表、結婚與領養封包 |
| `fx_procedural_test.cpp` | 程式繪製的效果、身體光，以及 `group_e` 的卡片、球體、光帶 |
| `fx_prims_group_a_test.cpp` | 武僧與跆拳系的打擊線、踢技 |
| `fx_prims_group_b_test.cpp` | 護罩圓頂、圓圈、雷達、磁場 |
| `fx_prims_group_c_test.cpp` | 靈魂光、緞帶、樂器與歌唱類 |
| `fx_prims_group_d_test.cpp` | 格子、牆、噴灑、投擲、石頭類 |
| `fx_prims_group_f_test.cpp` | 跟著狀態顯示的外觀 |
| `fx_prims_group_g_test.cpp` | Cold Slower 的雪花 |
| `fx_prims_group_h_test.cpp` | Reverberation 的光環與音符 |
| `fx_prims_group_i_test.cpp` | Sprinkle Sand、Ki Explosion、Shadow Trampling、Swirling Petal，以及 `group_e` 的部分效果 |
| `effect_sweep_test.cpp` | `--effect-sweep` 的像素計數與截圖順序 |
| `skill_sweep_test.cpp` | `--skill-sweep` 的計畫 TSV、續跑檔、連技步驟 |

### 視窗與介面

| 檔案 | 驗證的功能 |
| --- | --- |
| `window_layers_test.cpp` | 重疊視窗由最上面的收到點擊；順序和 `render_windows.cpp` 一致 |
| `ui_finish_test.cpp` | 全部視窗共用的前後順序、攻擊目標箭頭的動畫 |
| `window_chrome_test.cpp` | 關閉鈕位置、霓虹光框 |
| `round_corners_test.cpp` | 視窗切角 |
| `window_alpha_test.cpp` | 視窗背景透明度，文字和外框保持不透明 |
| `dpi_scale_test.cpp` | 介面縮放、滑鼠座標換算 |
| `scroll_bar_test.cpp` | 捲軸滑塊大小、拖曳、點軌道翻頁 |
| `hotkeys_test.cpp` | 聊天歷史、聊天框高度、巨集、截圖檔名、快捷鍵比對、文字輸入焦點 |
| `ui_polish_test.cpp` | 快捷列拖放、標題提示、密語視窗規則、精煉動畫時間 |
| `game_cursor_test.cpp` | 游標圖案、熱點、動畫、何時換圖 |
| `item_tooltip_test.cpp` | 物品說明框的文字 |
| `item_hover_test.cpp` | 倉庫、手推車、交易和一般視窗中，滑鼠下是哪個物品（分頁、捲動） |
| `shop_hover_test.cpp` | 各種商店清單中，滑鼠下是哪個物品 |
| `command_table_test.cpp` | 指令選單的表：不重複、點了是執行還是填進聊天列 |
| `npc_dialog_rules_test.cpp` | NPC 對話每一步按 Esc 的結果、不會開出空視窗 |
| `npc_markup_test.cpp` | 顏色碼、`<b>`、`<i>`、`<font>`、連結標籤 |
| `npc_menu_scroll_test.cpp` | 長選單只顯示十列並可捲動 |

### 小地圖與世界地圖

| 檔案 | 驗證的功能 |
| --- | --- |
| `minimap_marks_test.cpp` | 哪些單位要標、和導航表的位置合併、滑鼠下的標記 |
| `minimap_npcs_test.cpp` | 全圖 NPC 與傳點清單、中文名稱、城鎮圖示、BOSS 名稱 |
| `boss_radar_test.cpp` | `ro_server` 的全圖 BOSS 標記新增、移動、移除 |
| `map_monsters_test.cpp` | 每張地圖的魔物清單與建議等級，有伺服器出怪資料時以它為準 |
| `mob_drops_test.cpp` | 掉落率、等級差、反查物品出處；`build/` 有 `mob_drops.tsv` 時多檢查整張表 |

### 視窗的資料與封包

| 檔案 | 驗證的功能 |
| --- | --- |
| `social_test.cpp` | 隊伍、公會、稱號、寵物等封包 |
| `shops_inv_test.cpp` | 市場、以物易物、點數商店、背包擴充、常用分頁、材料清單 |
| `coverage_extras_test.cpp` | 聊天指令的解析和送出的封包 |
| `memorial_test.cpp` | 副本封包、倒數文字、關閉副本前先詢問 |
| `bg_queue_test.cpp` | 戰場排隊封包、結果訊息、申請與進場詢問 |
| `achievement_date_test.cpp` | 成就完成日期換成本地日期 |
| `final_polish_test.cpp` | 寵物說話、伺服器時間、角色清單分頁 |
| `gameplay_fix_test.cpp` | 同伴 AI 的命令、`pet_db.tsv`、驗證碼圖的大小上限、世界地圖區塊 |

### 繪圖、天氣與聲音

| 檔案 | 驗證的功能 |
| --- | --- |
| `render_map_test.cpp` | 霧的參數表、地圖別名、壞字型的處理、法線矩陣 |
| `renderer_swap_test.cpp` | 換地圖載入失敗時，不會留下空的 renderer |
| `dof_math_test.cpp` | 景深的計算 |
| `supersample_test.cpp` | 超取樣倍率、緩衝大小、濾鏡權重 |
| `hd_pack_test.cpp` | HD 材質包的掛載順序、尋找、開關、讀不到時退回原圖 |
| `ambient_test.cpp` | 光塵與斜射陽光 |
| `weather_extra_test.cpp` | `/weather` 指令解析、閃電圖 |
| `ambient_sound_test.cpp` | 地圖環境音的範圍、音量、循環、換地圖 |
| `audio_result_test.cpp` | 音效播不出來時回報停在哪一步（不需要音效裝置） |

### 設定、登入、文字與控制介面

| 檔案 | 驗證的功能 |
| --- | --- |
| `preferences_test.cpp` | 偏好設定的讀寫、自訂快捷鍵 |
| `session_test.cpp` | 登入時的 PIN 傳遞、命令列參數檢查、卡頓後的時間步長 |
| `twro_text_test.cpp` | 伺服器英文名稱與對話換成 twRO 中文 |
| `client_text_test.cpp` | client 自己的中文：msgstringtable 補翻的列、斷線原因、職業名、伺服器給視窗的字 |
| `packet_dispatcher_test.cpp` | 封包分派表的查詢與重複登記 |
| `control_test.cpp` | 控制介面的 JSON、事件等待、token、模式與上限 |
| `mouse_plan_test.cpp` | 控制介面的滑鼠步驟：按鍵、相對移動、雙擊、按住 Shift |

### 外掛

這一組不需要伺服器。`ro_client_game_api_test` 和 `ro_snapshot_reader_test` 連結整個 client 的物件檔，其他只連需要的幾個檔案。

| 檔案 | 驗證的功能 |
| --- | --- |
| `plugin_logic_test.cpp` | 操作參數、票據、差異更新、分頁、事件編號、文字清理 |
| `plugin_host_test.cpp` | 宿主核心：握手、權限、控制權、票據、花費上限、程式的啟動與結束。時間是數字，不必等待 |
| `plugin_ipc_test.cpp` | 真的 socket：行與大小的限制、佇列、慢速連線 |
| `plugin_shell_test.cpp` | `plugin.json` 的檢查（含惡意路徑）、啟動與結束程式、私人檔案、保存的權限 |
| `plugin_ui_test.cpp` | 外掛視窗與面板、登入畫面的同意框、緊急停止鍵、沒有外掛時不建立宿主。第一個參數給資料夾時，另外把視窗存成 BMP |
| `plugin_whole_test.cpp` | 除了遊戲以外都是真的：宿主、socket、啟動程式、同意、連線檔 |
| `client_game_api_test.cpp` | 外掛的操作實際送出哪些封包，玩家的哪些輸入會讓它停下 |
| `snapshot_reader_test.cpp` | 由真的封包產生外掛讀到的快照與事件 |
| `action_runner_test.cpp` | 每種操作送出前的拒絕，以及送出後的結果 |
| `login_steps_test.cpp` | 外掛在登入與選角畫面能做的步驟 |
| `player_input_test.cpp` | 玩家的哪些點擊和按鍵算是接手 |
| `game_api_items_test.cpp` | 物品紀錄、物品的識別值、數字換成文字 |
| `game_api_events_test.cpp` | 比較前後狀態得到的事件、誰在打誰 |
| `game_api_query_test.cpp` | 尋路、視線、商店試算、名稱查詢；`build/` 有 `agent_catalog.tsv` 時多檢查整張表 |

| 共用檔案 | 用途 |
| --- | --- |
| `action_fake_hands.hpp`、`fake_plugin_host.hpp`、`plugin_fakes.hpp` | 假的遊戲、宿主、啟動器和連線 |
| `plugin_child.cpp` | 被測試當成外掛啟動的小程式 `ro_plugin_child` |

### 登記表檢查與手動程式

| 檔案 | 用途 |
| --- | --- |
| `modules_expected.txt` | CTest `ro_module_order`：和 `ro_client --list-modules` 列出的模組各階段順序比對 |
| `packet_handlers_expected.txt` | CTest `ro_packet_dispatch`：每個封包都有處理函式、沒有重複登記。另一個 CTest `ro_packet_lengths_builtin` 檢查內建長度和 `protocol/packet_lengths_20260219.txt` 一致 |
| `bgm_probe.cpp` | 手動程式 `ro_bgm_probe`：試播 BGM，需要音效裝置和 BGM 資料夾，不進 CTest |
| `twro_text_replay.cpp` | 手動程式 `ro_twro_text_replay`：把錄下的 NPC 對話跑過中文對照表，列出還是英文的句子，不進 CTest |
| `plugin_test_host.cpp` | 手動程式 `ro_plugin_test_host`：真的外掛宿主加上假的遊戲內容，用來測外掛程式，不進 CTest 也不安裝。改了外掛協定，兩邊的測試都要跑 |

`ro_gps_test` 帶 `--reach`、`--route`、`--walk` 時是手動查路線的工具，用法見 [108 §10.3](../../docs/1-guide/108-command-line-reference.md#103-ro_gps_test)。

外掛程式那一邊的跨程序測試在 [ro_agent/tests/ipc/](../../ro_agent/README.md)，要設環境變數 `RO_PLUGIN_TEST_HOST` 指到 `ro_plugin_test_host` 才會真的跑，沒設就略過。

`ro_mob_elements_test` 和 `ro_npc_markup_test` 會讀建置資料夾裡產生的 `mob_element_db.tsv`、`twro_text.tsv`，有檔案時多做一段整表檢查。

## 怎麼修改

新增一支測試，照附近的區塊在 `../CMakeLists.txt` 加：

```cmake
add_executable(ro_xxx_test tests/xxx_test.cpp src/area/xxx.cpp)
target_compile_features(ro_xxx_test PRIVATE cxx_std_20)
target_include_directories(ro_xxx_test PRIVATE src)
if(MSVC)
    target_compile_options(ro_xxx_test PRIVATE /utf-8)
endif()
add_test(NAME ro_xxx_test COMMAND ro_xxx_test)
```

用到 `ro::` 的再加 `target_link_libraries(ro_xxx_test PRIVATE ro_core)`。要測的邏輯放在不碰 OpenGL 的檔案裡，才能這樣單獨連結。

加了封包處理函式或模組，要同步更新 `packet_handlers_expected.txt` 或 `modules_expected.txt`。

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release -R "^ro_(skill|fx)"
```

## 相關文件

- [253 ro_client 設計 §9](../../docs/2-dev/25-programs/253-ro-client-design.md)
- [211 Client 開發指南 §2](../../docs/2-dev/21-client/211-client-development.md)
