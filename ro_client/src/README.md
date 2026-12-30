# ro_client/src

`ro_client` 的原始碼，依「做什麼」分資料夾，同一功能的 `.cpp`、`.hpp`、`.inc` 放在一起。`CMakeLists.txt` 把這個資料夾設為所有目標（含測試）的 include 目錄，所以一律寫 `#include "資料夾/檔名.hpp"`。

## 內容

| 資料夾 | 內容 |
| --- | --- |
| [app/](app/README.md) | `main.cpp`、`ClientApp`（`client_*.cpp`）、命令列選項、偏好設定、按鍵設定、滑鼠走路、模組介面 |
| [net/](net/README.md) | `Online`、封包處理 `online_*.cpp`、封包分派表、伺服器時間 |
| [world/](world/README.md) | `World`、`Character`、`Camera`、動作時間軸、坐騎、武器外觀、地圖別名 |
| [render/](render/README.md) | OpenGL 載入、地圖繪製（`map_*`）、`render_*.cpp`、文字、後處理、超取樣 |
| [effects/](effects/README.md) | 特效表各類型（STR、FUNC、PRIM、RSM）、身體效果、效果排序；[fx_prims/](effects/fx_prims/README.md) 是程式繪製的特效 |
| [weather/](weather/README.md) | 天氣、雨與閃電、天空、夜晚、3D 城市的日夜、`/weather` |
| [audio/](audio/README.md) | 音效、BGM、地圖環境音 |
| [skills/](skills/README.md) | 技能動作表、技能流程、命中效果、取消詠唱、冷卻、狀態圖示、生命體 AI |
| [sweep/](sweep/README.md) | `--skill-sweep`、`--effect-sweep` 自動測試 |
| [plugins/](plugins/README.md) | 外掛宿主：`plugin.json`、啟動外掛程式、權限、本機連線、花費上限、面板 |
| [game_api/](game_api/README.md) | 外掛讀到的遊戲狀態，以及它能做的操作 |
| [control/](control/README.md) | 測試用控制 socket、事件紀錄、JSON |
| [login/](login/README.md) | 登入畫面、伺服器列表、選角、創角、PIN 鍵盤 |
| [locale/](locale/README.md) | twRO 中文對照、職業名 |
| [ui/](ui/README.md) | 視窗框架：外框、圖層、堆疊順序、游標、聊天框、快捷列、小地圖、NPC 對話 |
| [windows/](windows/README.md) | 各個遊戲視窗和它們的資料模組 |

## 功能對照表

從玩家看得到的功能找程式。路徑從 `src/` 起算，`*.*` 是一對 `.hpp`／`.cpp`。每個檔案的說明見各資料夾的 README。

### 登入與連線

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 登入、選伺服器、選角、創角、刪角 | `login/` | `login_screen.*`、`login_ui.*`、`char_manage_ui.*` |
| PIN 碼鍵盤 | `login/`、`net/` | `pincode_pad.*`、`login_channel.hpp` |
| 進地圖、換地圖、斷線重連 | `net/`、`app/` | `online_session.cpp`、`reconnect.*` |
| 離線逛地圖（`--map`） | `app/`、`world/` | `client_options.*`、`offline_hero.hpp`、`world.*` |

### 移動與鏡頭

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 點擊或按住滑鼠走路、游標所在格的方框 | `app/` | `mouse_walk.*`、`grid_selector.*`、`grid_selector_draw.cpp` |
| 坐下時轉向 | `world/` | `look_to.hpp` |
| GPS 自動尋路（卡普拉、船、飛空艇） | `windows/`、`app/` | `gps.*`、`gps_services.*`、`navigation.*`、`client_gps.cpp` |
| 鏡頭旋轉、縮放、俯角 | `app/`、`world/` | `client_events.cpp`、`camera_tilt.hpp`、`world.*` |
| 點擊與瞄準自動鎖定（`/snap`、`/itemsnap`） | `world/`、`app/` | `target_snap.*`、`client_snap.cpp` |
| 騎乘與坐騎；跟著走的手推車、鷹、狼 | `world/` | `mount_body.*`、`cart_follow.*`、`companion_follow.*` |

### 戰鬥、技能與特效

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 普通攻擊、受擊、倒地動作 | `net/`、`world/` | `online_units.cpp`、`online_motion.cpp`、`actor_motion.*` |
| 攻擊目標腳下的箭頭 | `app/` | `lock_on.*` |
| 傷害、治療數字與技能失敗訊息 | `skills/`、`world/` | `skill_flow.*`、`damage_number.*`、`hit_timing.hpp`、`head_anchor.hpp`；畫圖在 `render/render_numbers.cpp` |
| 施放技能：走進射程、詠唱、中斷 | `skills/`、`net/` | `skill_reach.hpp`、`cast_cancel.*`、`online_skills.cpp` |
| 技能的角色動作與命中時機 | `skills/` | `skill_action.*`、`skill_hit_effects.*` |
| 冷卻扇形、狀態圖示 | `skills/` | `cooldowns.*`、`status_icons.*` |
| 技能特效（特效表） | `effects/`、`render/` | `func_effects.*`、`prim_effects.*`、`track_effects.*`、`rsm_effects.*`、`render_effects.cpp` |
| 技能特效（程式繪製） | `effects/`、`effects/fx_prims/` | `fx_procedural.*`、`body_glow.*`、`all.*` 與 `group_*` |
| 喝藥水與道具特效 | `effects/` | `item_use_effects.hpp` |
| 光環、殘影、帽子特效 | `effects/`、`world/` | `level99_bubble.*`、`body_effects.*`、`entity_fx.*`、`second_body.*` |
| 中毒、黑暗、幻覺的畫面 | `effects/` | `screen_effects.*` |
| 魔物屬性圖示（Alt+F9） | `world/` | `mob_elements.*` |

### 視窗

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 能力值與特性點、技能樹 | `windows/` | `status_window.*`、`trait_panel.*`、`skill_window.*` |
| 背包、裝備、物品說明框 | `windows/` | `inventory_window.*`、`equip_window.*`、`item_tooltip.*`、`misc_windows.*` |
| 倉庫、手推車 | `net/`、`windows/` | `online_storage.cpp`、`inventory_window.*`、`cart_windows.*` |
| NPC 商店、市場、以物易物、點數商店 | `windows/` | `shop_window.*`、`shops_inv_windows.*` |
| 商城、輪盤 | `windows/` | `cash_shop_window.*` |
| 露天商店、收購商店、攤販搜尋 | `net/`、`windows/` | `online_vending.cpp`、`shop_window.*` |
| 精煉、附魔、升階、改造、拉菲內 | `windows/` | `refine_window.*`、`enchant_window.*`、`laphine_window.*` |
| 鑑定、插卡、孵蛋、修理、製作 | `windows/` | `item_pick_window.*`、`misc_windows.*`、`partials_ui.*` |
| 郵件 | `windows/` | `mail_window.*` |
| 隊伍、公會、好友、交易、右鍵選單 | `windows/` | `party_window.*`、`guild_window.*`、`friend_window.*`、`trade_window.*`、`social_windows.*` |
| 寵物、生命體、傭兵 | `windows/`、`skills/` | `pet_window.*`、`homun_window.*`、`companion_windows.*`、`homun_ai.*` |
| 任務、成就、銀行、簽到、代理公會、聲望 | `windows/` | `quest_window.*`、`achievement_window.*`、`info_windows.*` |
| 副本、戰場排隊 | `windows/` | `memorial_window.*`、`bg_queue_window.*` |
| NPC 對話、選單、輸入框 | `ui/`、`net/` | `npc_dialog.*`、`npc_markup.*`、`npc_media.*`、`online_npc.cpp` |
| 設定視窗 | `windows/`、`app/` | `settings_window.*`、`preferences.*` |

### 聊天、快捷鍵與地圖

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 聊天框、分頁、密語、聊天室 | `ui/`、`windows/`、`net/` | `chat_box.*`、`chat_tabs.*`、`partials_ui.*`、`online_chat.cpp` |
| `/` 指令與「指令」選單 | `windows/`、`app/` | `command_table.*`、`command_menu.*`、`coverage_extras.*`、`client_actions.cpp` |
| 表情（Alt+L） | `windows/`、`world/` | `settings_window.*`、`emotions.hpp` |
| 快捷列、自訂快捷鍵、巨集、截圖 | `ui/`、`app/` | `hotkey_bar.*`、`hotkeys.*`、`shortcut_window.*`、`key_bindings.*`、`client_hotkeys.cpp` |
| 小地圖與 NPC、傳點、BOSS 標記 | `ui/`、`app/` | `minimap.*`、`minimap_marks.*`、`minimap_npcs.*`、`boss_radar.*`、`client_minimap.cpp` |
| 世界地圖、魔物清單、導航 | `windows/` | `world_map_window.*`、`map_monsters.*`、`navigation.*` |

### 畫面與聲音

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 地圖、水面、霧、模型動畫 | `render/` | `map_renderer.*`、`map_water.*`、`map_fog.*`、`map_model_animation.cpp` |
| 雨、雪、櫻花等天氣（`/weather`） | `weather/` | `weather.*`、`weather_command.*`、`rain_lightning.*`、`rain_puddles.*` |
| 3D 重製地圖（`/city`、`--city-dir`） | `render/` | `map_city.*` |
| 3D 重製地圖的日夜與天氣（`/sky`） | `weather/` | `city_sky.*` |
| HD-2D 畫面（Alt+F11） | `render/`、`world/`、`app/` | `post_process.*`、`graphics_option.*`、`camera_rig.*`、`client_camera.cpp` |
| 超取樣（`--render-scale`） | `render/` | `supersample.*`、`supersample_plan.hpp` |
| HD 材質包（`--hd-pack`） | `app/` | `hd_pack.*` |
| 人物平滑（Alt+F10、`/smooth`） | `render/` | `sprite_filter.hpp`、`sprite_filter_gl.hpp` |
| 視窗外觀：半透明、切角、關閉鈕、霓虹光框 | `ui/`、`app/` | `ui.*`、`window_chrome.*`、`client_chrome.cpp` |
| 高 DPI 介面縮放、遊戲游標 | `ui/` | `ui_scale.*`、`game_cursor.*` |
| 音效、背景音樂、環境音 | `audio/` | `audio.*`、`bgm.*`、`ambient_sound.*` |
| 中文化：NPC、怪物、對話、職業名 | `locale/` | `twro_text.*`、`job_titles.*` |

### 外掛

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 找外掛、啟動與結束外掛程式 | `plugins/`、`app/` | `make_plugin_host.*`、`plugin_manifest.*`、`plugin_process.*`、`plugin_session.*` |
| 外掛視窗（`/plugin`；有 `--plugin-policy` 時只有外掛的面板）、面板、登入畫面的同意框 | `windows/`、`login/` | `plugin_ui_window.*`、`plugin_consent_box.*` |
| 緊急停止（Ctrl+Shift+F12） | `plugins/` | `plugin_keys.*` |
| 外掛的操作：檢查、送出、等結果 | `game_api/`、`app/` | `action_runner.*`、`action_plans.cpp`、`client_hands.*` |

### 測試與自動化

| 功能 | 資料夾 | 主要檔案 |
| --- | --- | --- |
| 控制介面，供 MCP 操作（`--control`） | `control/`、`app/` | `control_server.*`、`control_events.*`、`mouse_plan.hpp`、`client_control.cpp` |
| 技能掃測（`--skill-sweep`） | `sweep/`、`app/` | `skill_sweep.*`、`skill_sweep_plan.*`、`skill_sweep_combo.*`、`client_skill_sweep.cpp` |
| 特效掃測（`--effect-sweep`） | `sweep/` | `effect_sweep.*` |
| 封包與模組登記檢查（`--list-handlers`、`--list-modules`） | `net/`、`app/` | `online_dispatch.*`、`module_check.cpp` |

## 從哪裡開始看

`app/main.cpp` → `app/client_run.cpp` → `app/client_app.hpp`（`ClientApp`）→ `net/online.hpp`（`Online`）。功能模組怎麼接到主程式看 `app/client_module.hpp` 和 `app/client_modules.cpp`。

## 怎麼修改

- 不要在這一層直接放新檔。放進對應的資料夾；沒有合適的再開新資料夾，並更新 212。
- 新檔要在 `../CMakeLists.txt` 用 `target_sources(ro_client PRIVATE ...)` 加進 `ro_client`；有單元測試的，也要加進那支測試的 `add_executable`。
- `render/` 底下的程式不送封包（CTest `ro_render_no_send`）。視窗點擊產生的指令在 `ClientApp::send_window_commands()` 送出。
- 時間、大小等數字，在註解寫出依據；自己估的標 `inference`。

## 相關文件

- [212 程式碼目錄結構](../../docs/2-dev/21-client/212-source-layout.md)
- [253 ro_client 設計](../../docs/2-dev/25-programs/253-ro-client-design.md)
- [211 Client 開發指南](../../docs/2-dev/21-client/211-client-development.md)
