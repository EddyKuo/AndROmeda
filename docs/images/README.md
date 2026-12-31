# docs/images

文件用的遊戲截圖。根目錄的 `README.md`、各資料夾的 README 和部分文件會引用這裡的圖。圖裡的遊戲畫面 © Gravity Co., Ltd. & Lee MyoungJin (studio DTDS)。

## 內容

**整個畫面**

| 圖片 | 內容 |
| --- | --- |
| `hud.jpg` | 主畫面，原版地圖 |
| `camera_far.jpg` | 滾輪拉遠 |
| `field.jpg` | 野外打怪 |
| `login.jpg` | 登入 |
| `char_select.jpg` | 選角 |
| `gps.jpg` | GPS 帶著角色走 |
| `npc_dialog.jpg` | NPC 對話 |
| `npc_menu.jpg` | NPC 選單 |
| `snow.jpg` | 薑餅城下雪 |
| `weather_sky.jpg` | 天氣的雲 |
| `skills_effect.jpg` | 技能特效 |

**視窗**

| 圖片 | 內容 |
| --- | --- |
| `inventory.jpg` | 背包 |
| `equipment.jpg` | 裝備 |
| `status.jpg` | 能力值 |
| `skill_list.jpg` | 技能清單 |
| `skill_tree.jpg` | 技能樹 |
| `storage.jpg` | 倉庫和背包 |
| `shop_buy.jpg` | 商店 |
| `cash_shop.jpg` | 商城 |
| `roulette.jpg` | 輪盤 |
| `achievement.jpg` | 成就 |
| `party.jpg` | 隊伍 |
| `navigation.jpg` | 導航 |
| `world_map.jpg` | 世界地圖 |
| `map_drops.jpg` | 反查藍色藥草在哪裡掉，大地圖標成橘色 |
| `minimap.jpg` | 小地圖的 NPC 和傳點 |
| `minimap_boss.jpg` | 小地圖的 MVP |
| `command_menu.jpg` | 指令視窗 |
| `emotion.jpg` | 表情 |
| `help.jpg` | 指令說明 |
| `settings.jpg` | 設定 |
| `graphics.jpg` | 畫面設定 |
| `window_glow.jpg` | 8 種視窗光框 |
| `warper.jpg` | 免費傳送師的選單 |
| `mob_elements.jpg` | 魔物的屬性圖示 |
| `damage_numbers.jpg` | 傷害數字：普攻、暴擊、二刀連擊、連擊暴擊、打在自己身上 |
| `item_hover.jpg` | 倉庫的物品說明框和物品資訊 |

**畫質**

| 圖片 | 內容 |
| --- | --- |
| `hd2d_off.jpg` | HD-2D 關 |
| `hd2d_on.jpg` | HD-2D 開 |
| `hd2d_closeup.jpg` | NPC 對話特寫 |
| `hd2d_dof_far.jpg` | 景深，拉遠 |
| `hd2d_dof_mid.jpg` | 景深，中距離 |
| `hd2d_dof_near.jpg` | 景深，拉近 |
| `sprite_pixel.jpg` | 人物原本的像素 |
| `sprite_smooth.jpg` | 人物平滑 |
| `hd_pack_off.jpg` | 原本的材質 |
| `hd_pack_on.jpg` | HD 材質包 |
| `falcon_warg.jpg` | 獵人的鷹、遊俠的貓頭鷹和狼 |

**3D 重製地圖**

| 圖片 | 內容 |
| --- | --- |
| `town_*.jpg` | 14 座主城，檔名是地圖代號 |
| `compare_*.jpg` | 8 座主城的對照，左邊原版、右邊 3D 版 |
| `city_*.jpg` | 斐揚、普隆德拉、野外、迷宮、教堂的對照，以及斐揚的夜晚與雨天 |
| `play_*.jpg` | 在 3D 地圖裡玩：普隆德拉、吉芬、斐揚、艾爾貝塔、克魔島和下雨 |

**其他程式與範例**

| 圖片 | 內容 |
| --- | --- |
| `studio_browser.jpg` | ro_studio 資源瀏覽 |
| `studio_doll.jpg` | ro_studio 紙娃娃 |
| `studio_items.jpg` | ro_studio 物品列表 |
| `story_accept.jpg` | 範例劇情：接任務 |
| `story_field.jpg` | 範例劇情：野外的 NPC |
| `story_quest.jpg` | 範例劇情：任務視窗 |

**ro-agent**

| 圖片 | 內容 |
| --- | --- |
| `agent_hunting.jpg` | 在克魔島海邊打寶，開著遊戲裡的面板 |
| `agent_menu.png` | 開始選單 |
| `agent_overview.png` | 總覽頁 |
| `agent_log.png` | 紀錄頁 |
| `agent_items.png` | 物品頁 |
| `agent_settings.png` | 設定頁 |
| `agent_panel.png` | 遊戲裡的面板，2026-12-29 在測試伺服器截的：神官正要轉職，出門前先買裝備 |

`jobs/` 是轉職圖文指南的截圖，由程式產生，見 [jobs/README.md](jobs/README.md)。

## 怎麼重拍或新增

- 「整個畫面」「視窗」「畫質」的圖大多用 `tools/mcp/scenarios/readme_shots_case.py` 重拍。它會建一個暫用的 `ro_server` 資料庫和角色，PNG 先存到 `--out`，看過之後加 `--publish` 才轉成 JPEG 寫進這裡。畫面上只能出現這支腳本建的角色。為了看得清楚，視窗不透明度用 90%（預設 70%）。
- `play_*.jpg` 是同一支腳本的 `city` 步驟，要加 `--city-dir` 指到自己建好的 3D 地圖。
- `town_*.jpg` 和 `compare_*.jpg` 用 client 的離線截圖拍：`ro_client --map geffen --cell 119,110 --sky "18:00;clear" --distance 800 --pitch 35 --no-fog --no-labels --city-dir <資料夾> --screenshot out.bmp`。
- `weather_sky.jpg`、`mob_elements.jpg`、`item_hover.jpg`、HD 材質包、Studio 和範例劇情的圖要另外拍。
- `agent_*` 用測試伺服器和測試角色拍。遊戲畫面從 `--control` 截圖。視窗各頁由 Textual 的 `export_screenshot()` 存成 SVG，再用 Edge 的 headless 模式轉成 PNG；要先把 SVG 裡中文字的 `textLength` 改成一字兩格，不然字會擠在一起。遊戲視窗縮到最小時截圖是全黑的，要放在其他視窗後面。
- 新增圖片用 JPEG，ro-agent 視窗這種全是文字的用 PNG，檔名照現有的寫法（小寫英文和底線），並加進上面的表。只放 client 和 ro-agent 的畫面截圖，不要放解出來的遊戲原始素材。
