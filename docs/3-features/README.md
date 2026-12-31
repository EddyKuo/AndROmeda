# 3 功能說明

`ro_client` 每個功能的做法、參考來源和實測紀錄。「主要程式」沒有寫開頭的資料夾都在 [`ro_client/src`](../../ro_client/src/README.md) 底下；完整的功能對照表也在那裡。

![主畫面](../images/hud.jpg)

## 31 畫面

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 311 | [HD-2D 畫面](31-render/311-hd2d.md) | 光暈、景深、調色、天氣與動態鏡頭 | [`render/`](../../ro_client/src/render/README.md) `post_process.cpp`、`graphics_option.cpp`；[`world/`](../../ro_client/src/world/README.md) `camera_rig.cpp` |
| 312 | [超取樣（SSAA）](31-render/312-supersampling.md) | 用較高解析度畫再縮回視窗 | [`render/`](../../ro_client/src/render/README.md) `supersample.cpp` |
| 313 | [HD 材質包](31-render/313-hd-texture-pack.md) | 怎麼產生、安裝和切換 | [`app/`](../../ro_client/src/app/README.md) `hd_pack.cpp`；[`tools/hd`](../../tools/hd/README.md) `build_hd_pack.py` |
| 316 | [環境音與貼圖捲動](31-render/316-ambient-uv.md) | 地圖音源、RSM2 貼圖捲動 | [`audio/`](../../ro_client/src/audio/README.md) `ambient_sound.cpp`；[`render/`](../../ro_client/src/render/README.md) `map_model_animation.cpp` |
| 317 | [天氣開關](31-render/317-weather-switch.md) | 設定視窗與啟動參數 | [`weather/`](../../ro_client/src/weather/README.md) `weather.cpp`、`weather_command.cpp` |
| 318 | [GR2 模型](31-render/318-gr2.md) | 公會旗、華麗金屬、守護者等 3D 模型 | [`ro_core/src`](../../ro_core/src/README.md) `gr2.cpp`、`gr2_pose.cpp`；[`render/`](../../ro_client/src/render/README.md) `map_unit_model.cpp` |
| 319 | [坐騎身體](31-render/319-mount-bodies.md) | 職業坐騎、通用坐騎與服裝，對照表在 [319-mount-bodies.tsv](31-render/319-mount-bodies.tsv)；跟著獵人的鷹、遊俠的狼 | [`world/`](../../ro_client/src/world/README.md) `mount_body.cpp`、`companion_follow.cpp` |

## 32 技能與特效

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 321 | [技能施放流程](32-skills/321-skill-flow.md) | 傷害數字、施法姿勢、狀態圖示 | [`skills/`](../../ro_client/src/skills/README.md) `skill_flow.cpp`、`status_icons.cpp`；[`net/`](../../ro_client/src/net/README.md) `online_skills.cpp` |
| 322 | [技能特效](32-skills/322-skill-fx.md) | 特效畫不出來的原因與全表掃描 | [`effects/`](../../ro_client/src/effects/README.md) `track_effects.cpp`；[`render/`](../../ro_client/src/render/README.md) `render_effects.cpp` |
| 323 | [FUNC／PRIM／TRAIL 特效](32-skills/323-fx-func.md) | 這三類特效列的實作 | [`effects/`](../../ro_client/src/effects/README.md) `func_effects.cpp`、`prim_effects.cpp` |
| 324 | [程式繪製的特效](32-skills/324-fx-procedural.md) | 沒有特效檔的技能怎麼畫 | [`effects/`](../../ro_client/src/effects/README.md) `fx_procedural.cpp`；[`effects/fx_prims`](../../ro_client/src/effects/fx_prims/README.md) `all.cpp` |
| 325 | [技能與攻擊動作](32-skills/325-skill-motion.md) | 停格、動作速度、受擊與死亡時間 | [`skills/`](../../ro_client/src/skills/README.md) `skill_action.cpp`；[`world/`](../../ro_client/src/world/README.md) `actor_motion.cpp` |
| 326 | [技能說明](32-skills/326-skill-description.md) | 還沒學的技能、快捷列上的技能，檢查結果在 [326-skill-tree-check.tsv](32-skills/326-skill-tree-check.tsv) | [`windows/`](../../ro_client/src/windows/README.md) `skill_window.cpp` |
| 327 | [冷卻扇形](32-skills/327-cooldown-fan.md) | 技能和物品圖示上的冷卻效果 | [`skills/`](../../ro_client/src/skills/README.md) `cooldowns.cpp` |
| 328 | [物品特效與血條](32-skills/328-item-use-effects.md) | 喝藥水的特效、打死魔物後的血條 | [`effects/`](../../ro_client/src/effects/README.md) `item_use_effects.hpp` |
| 329 | [傷害數字](32-skills/329-damage-numbers.md) | 普通攻擊、暴擊、連擊、Miss、補血的數字，照原版的圖和動作 | [`world/`](../../ro_client/src/world/README.md) `damage_number.*` |

## 33 介面

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 331 | [視窗外框](33-ui/331-window-chrome.md) | 關閉鈕、離開遊戲、技能樹與裝備視窗 | [`ui/`](../../ro_client/src/ui/README.md) `window_chrome.cpp`；[`app/`](../../ro_client/src/app/README.md) `client_chrome.cpp` |
| 332 | [視窗半透明](33-ui/332-window-alpha.md) | 不透明度設定 | [`ui/`](../../ro_client/src/ui/README.md) `ui.cpp` |
| 333 | [視窗圓角](33-ui/333-round-corners.md) | 照 twRO 貼圖的角切掉 | [`ui/`](../../ro_client/src/ui/README.md) `ui.cpp` |
| 334 | [捲軸拖曳](33-ui/334-scrollbar.md) | 背包、倉庫、商店等清單 | [`ui/`](../../ro_client/src/ui/README.md) `scroll_bar.cpp` |
| 335 | [小地圖標記](33-ui/335-minimap-markers.md) | MVP、小王、NPC、城鎮圖示 | [`ui/`](../../ro_client/src/ui/README.md) `minimap.cpp`、`minimap_marks.cpp`、`boss_radar.cpp` |
| 336 | [世界地圖的魔物與掉落物](33-ui/336-world-map-monsters.md) | 魔物、等級與建議等級，掉落物與機率，反查物品在哪裡掉 | [`windows/`](../../ro_client/src/windows/README.md) `world_map_window.cpp`、`map_monsters.cpp`、`mob_drops.cpp`、`drop_window.cpp` |
| 337 | [記憶迷宮視窗](33-ui/337-memorial.md) | 副本名稱、等候順序、限制時間 | [`windows/`](../../ro_client/src/windows/README.md) `memorial_window.cpp` |
| 338 | [表情泡泡的位置](33-ui/338-emotion-anchor.md) | 依角色高度放在頭上 | [`world/`](../../ro_client/src/world/README.md) `head_anchor.hpp` |
| 339 | [魔物頭上的屬性圖示](33-ui/339-mob-elements.md) | 10 種屬性和等級，Alt+F9 開關 | [`world/`](../../ro_client/src/world/README.md) `mob_elements.cpp` |

## 34 中文化

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 341 | [怪物、NPC 名稱與對話](34-text/341-twro-text.md) | － | [`locale/`](../../ro_client/src/locale/README.md) `twro_text.cpp`；[`tools/twro_text`](../../tools/twro_text/README.md) `build_twro_text.py` |
| 342 | [對話以外的文字](34-text/342-twro-text-all.md) | 廣播、系統訊息、頭上的話 | [`locale/`](../../ro_client/src/locale/README.md) `twro_text.cpp` |
| 343 | [對話裡的標籤](34-text/343-npc-markup.md) | 粗體、顏色與連結 | [`ui/`](../../ro_client/src/ui/README.md) `npc_markup.cpp` |
| 344 | [client 自己的文字](34-text/344-client-text.md) | 全中文、防止英文回來的檢查、用語表 | [`locale/`](../../ro_client/src/locale/README.md) `message_texts.inc`、`server_words.cpp`；[`tools/testing`](../../tools/testing/README.md) `client_text_scan.py` |
| 345 | [twRO 沒有中文的名稱與說明](34-text/345-own-names.md) | 物品、怪物、技能、狀態的自訂譯名，物品說明 | [`tools/twro_text`](../../tools/twro_text/README.md) `own_names.py`、`item_texts.py` |

## 35 移動與操作

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 351 | [GPS 自動尋路](35-movement/351-gps.md) | 跨地圖導航、自己走、找卡普拉、繞開走不過去的格子 | [`windows/`](../../ro_client/src/windows/README.md) `gps.cpp`、`gps_services.cpp`；[`app/`](../../ro_client/src/app/README.md) `client_gps.cpp` |
| 352 | [坐著轉向](35-movement/352-sit-turn.md) | 坐著或按住 Shift 點地面時轉身 | [`world/`](../../ro_client/src/world/README.md) `look_to.hpp` |
| 353 | [自動鎖定](35-movement/353-target-snap.md) | 技能瞄準與點擊靠近目標時自動吸附 | [`world/`](../../ro_client/src/world/README.md) `target_snap.cpp`；[`app/`](../../ro_client/src/app/README.md) `client_snap.cpp` |
| 354 | [快捷鍵對照表](35-movement/354-hotkeys.md) | 所有按鍵與自訂方式 | [`app/`](../../ro_client/src/app/README.md) `key_bindings.cpp`、`client_hotkeys.cpp` |

## 36 物品

| 編號 | 文件 | 內容 | 主要程式 |
| --- | --- | --- | --- |
| 361 | [物品說明框與物品資訊](36-items/361-item-hover.md) | 倉庫、手推車、交易、郵件等視窗的說明框，按右鍵看完整資訊 | [`app/`](../../ro_client/src/app/README.md) `client_items.cpp`；[`windows/`](../../ro_client/src/windows/README.md) `item_tooltip.cpp`、`item_source.hpp` |

## 外掛與自動遊玩

外掛視窗、同意框、緊急停止和自動遊玩程式 ro-agent 的說明放在開發文件：[262 外掛平台](../2-dev/26-agent/262-client-plugin-platform.md)、[263 自動遊玩](../2-dev/26-agent/263-client-agent.md)。玩家的使用說明在 [ro_agent/README](../../ro_agent/README.md)。

[回文件總索引](../README.md)
