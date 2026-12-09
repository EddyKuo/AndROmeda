# refactor 交接：`main.cpp` 重構第一階段（方案 A＋D）、第二階段（方案 B）與第三階段（方案 C）

> 2026-12-06，分支 `feature/ro-client-refactor`。

使用者核准把 `ro_client/src/app/main.cpp`（重構前 10,922 行）分四個階段重構：A 機械式拆檔、D 繪製階段、B 封包分派表、C 統一模組介面。第一輪做 A 和 D（§1–§9），第二輪做 B（§10），第三輪做 C（§11）。

原則是**行為完全不變**：只搬程式和抽函式，不改邏輯，也不順手修 bug（看到的問題記在 §7）。依據是 `docs/archive/15-codebase-refactor-review.md` 第 27 行（「程式入口與主迴圈」那列）和第 51–55 行（後續重構的切入點）。

重構後的 `main.cpp` 剩 57 行，只有 `main()`。

## 1. 做法

### 1.1 每一步的流程

每搬一塊就重新建置、跑 `ctest`、跑基準比對（§5），通過才 commit。commit 依序如下：

| commit | 內容 |
| --- | --- |
| `ad6db8f` | A1：`Options`、`usage`、`parse`、`discover` 搬到 `client_options`；加入 `tools/testing/refactor_baseline.py` |
| `899625d` | A2：`Character`、`Camera`、`Actor`、`World` 等型別和小函式搬到 `world`；`ActorSprites`、`ItemSprites` 各自一個標頭檔 |
| `568b644` | A3：`class Online` 搬到 `online.hpp/.cpp`（`handle()` 原樣搬過去，沒有拆 case） |
| `2862e33` | A4：`run()` 拆成 `client_run.cpp`（登入前的部分）和 `ClientApp` 類別（`init`、各更新階段、`render_frame`、`end_frame`、`finish`）；基準多了離線點地走路和線上按鍵兩個情境 |
| `85ad4fc` | D：`render_frame()`、`end_frame()` 拆成依序呼叫的繪製階段，分到 `render_world`、`render_effects`、`render_overlays`、`render_windows` 四個檔 |
| （之後）| 基準門檻調緊、本文件 |

A4 和 D 的檔案是用暫存腳本從 A3 的 `main.cpp` 切出來的：依原本的敘述順序切段，再把區域變數改成成員、lambda 改成成員函式。腳本沒有放進 repo。下一節列出所有不是純搬移的文字改動。

### 1.2 不是純搬移的改動（全部列出）

1. 原本 `main.cpp` 的匿名 namespace 改成 `namespace client`，因為型別要跨檔案共用。`world.hpp` 的常數（`cell_size` 等）改成 `inline constexpr`。
2. `Online::update/handle/apply_fx` 原本是 `template <typename MapChange>`，參數是 `run()` 裡的 lambda。現在改成 `using MapChange = std::function<void(const std::string&)>`（`ro_client/src/net/online.hpp`），呼叫端的 lambda 不變。
3. 原本的全域變數 `char_select_resume` 改成 `main()` 的區域變數，用參照傳進 `run(options, char_select_resume)`（`ro_client/src/app/main.cpp`、`client_app.hpp` 的 `ClientStartup`）。
4. `run()` 進遊戲後的區域變數改成 `ClientApp` 的成員，宣告順序和原本相同，所以解構順序也一樣。幾個 `auto` 宣告要寫出型別：`shop_db_path`（`std::filesystem::path`）、`monster_marker` 等三個（`ro::RasterImage`）。
   - `last`（第一幀的起算時間）和 `centre`（地圖中心，要等 `enter()` 讀完地圖）改成在 `init()` 原本的位置賦值，成員本身先放預設值。
   - `Audio audio(...)` 和 `hint_filter(...)` 改成大括號初始化，因為類別成員的預設初始值不能用小括號。
5. 進遊戲前宣告的 lambda 改成成員函式，宣告放在原本 lambda 的位置。少數沒有寫回傳型別的要補上（例如 `draw_doll` 回傳 `Drawn`、`make_particle` 回傳 `std::shared_ptr<const Particle>`）。沒有捕捉的 lambda（`tint_of`、`apply_tint`、`effect_frame`）改成 `static`。
   - `window_context()` 裡原本寫 `ctx.item_icon = icon_of;`（把 lambda 物件本身存起來），現在改成 `[this](std::uint32_t item_id) { return icon_of(item_id); }`（`ro_client/src/app/client_actions.cpp`）。
6. `constexpr hidden_options` 改成 `static constexpr` 成員。
7. 每幀迴圈裡的區域變數，如果後面的階段還會讀到，就改成成員，原本宣告的地方改成賦值：`width`、`height`、`pixel_w`、`pixel_h`、`quake`、`ms`（A4 起），以及 D 階段的 `billboards`、`hero_name`、`hero_hp`、`hero_max_hp`、`cart_draws`、`cart_owners`、`carts_drawn`、`heights`、`heads`。`white`、`npc_color`、`monster_color` 三個常數顏色改成 `const` 成員。`Billboard`、`CartDraw`、`CartOwner` 改成巢狀型別，`depth_of`、`draw_cart` 兩個 lambda 改成成員函式。
8. `handle_events()` 開頭重新綁定 `const auto& altitude = world.map->altitude;`。原本這個參照在事件處理之前綁定，中間 `world.map` 不會換掉（`enter()` 只在 `update_session`、`update_online` 呼叫），所以指向的是同一個物件。
9. 原本的 `if (text) { 頭上名字…; 視窗… }` 拆成 `render_labels()` 和 `render_windows()`，兩邊各自判斷一次 `if (text)`。兩次判斷之間 `text` 不會變。
10. **建構順序**：成員會在 `init()` 執行前全部建好；原本是和設定敘述交錯建構。有建構參數的成員都查過，建構時不輸出也不讀檔：
    - `Audio`（`ro_client/src/audio/audio.cpp:7-11`，只開音效裝置）
    - `Weather`（`weather.hpp:40`）
    - `RsmEffects`（`rsm_effects.hpp:22`）
    - `WeatherExtra`（`weather_extra_hooks.hpp:24`）

    唯一可察覺的差別是：音效裝置現在比 `enter()` 讀地圖更早開啟。trace 比對結果一致。

## 2. 新檔案結構

行數是 D 完成後的實際行數（`wc -l`）。

| 檔案 | 內容 | 行數 |
| --- | --- | ---: |
| `main.cpp` | `main()`：解析參數、找資源、選角後重跑 `run()` | 57 |
| `client_options.hpp/.cpp` | `Options`、`usage()`、`parse()`、`split()`、`point()`、`utf8()`、`lower()`、`discover()` | 130 / 255 |
| `world.hpp/.cpp` | 常數、`Character`、`Camera`、`Actor`、`FloorItem`、`EffectEvent`、`Popup`、`World`；`pick`、`save_screenshot`、`marker`、`enter`、`make_bgm`、`resolve_look`、`push_click` 等小函式 | 256 / 209 |
| `actor_sprites.hpp` | `ActorSprites`（NPC、魔物的紙娃娃快取） | 37 |
| `item_sprites.hpp` | `ItemSprites`（地上物品的圖快取） | 32 |
| `online.hpp` | `class Online`（宣告和小的成員函式） | 1,249 |
| `online.cpp` | `Online::update()`、`Online::handle()`（沒拆 case）、`Online::apply_fx()` | 2,089 |
| `client_app.hpp` | `ClientStartup`、`run()` 宣告、`class ClientApp`（session 狀態成員、frame 狀態成員、各階段宣告） | 541 |
| `client_run.cpp` | `run()`：掛 GRF、開視窗、登入畫面、外觀表、字型，最後建立 `ClientApp` | 246 |
| `client_app.cpp` | 建構子、`run()`、`init()`、`frame()`、`finish()`、`run_test_step()`、`present()`、`icon_of`、`skill_icon`、`save_prefs` | 379 |
| `client_actions.cpp` | `window_context`、`send_typed`、`shop_confirm`、`confirm_amount`、`npc_button`、`npc_cancel`、`start_skill`、`use_hotkey`、`walk_to_cursor`、`companion_order` | 737 |
| `client_update.cpp` | `update_session`、`update_online`、`begin_frame`、`advance`、`update_title`、`update_companions` | 1,217 |
| `client_events.cpp` | `handle_events()`（SDL 事件） | 975 |
| `render_world.cpp` | 繪製階段 1–5，加上 `tint_of`、`apply_tint`、`draw_doll`、`draw_marker`、`depth_of`、`draw_cart` | 418 |
| `render_effects.cpp` | 繪製階段 6（技能效果），加上 `make_particle`、`make_horn`、`effect_sprite`、`effect_frame` | 1,677 |
| `render_overlays.cpp` | 繪製階段 7、8、10–12，加上 `name_image`、`to_screen` | 444 |
| `render_windows.cpp` | 繪製階段 9（小地圖和所有視窗） | 559 |

每個新檔都在 2,500 行以下。`ro_client/CMakeLists.txt` 的 `add_executable(ro_client ...)` 加了這些檔案。

## 3. `ClientApp`：`run()` 拆成哪些部分

`client_run.cpp` 的 `run()` 先做原本 `run()` 前半段的事（掛資源、開視窗、登入、載外觀表與字型），然後：

```cpp
ClientApp app{{options, files, window, login_options, db, login_account, save_id, lengths, ticket, map_name,
               doll, text, hud_text, char_select_resume}};
result = app.run();   // init(); while (running) frame(); finish();
```

`ClientApp::frame()`（`client_app.cpp`）依序呼叫的階段，和原本 `while (running) { ... }` 迴圈內的順序完全相同：

| 順序 | 函式 | 檔案 | 原本做的事 |
| ---: | --- | --- | --- |
| 1 | `update_session` | `client_update.cpp` | 斷線重連、`--disconnect-test`、回選角／離開、設定與畫面選項變更、BGM |
| 2 | `update_online` | `client_update.cpp` | `online->update()` 收包，處理待解析外觀、背包、對話、聊天，以及各 `--*-test` 腳本（只在線上） |
| 3 | `begin_frame` | `client_update.cpp` | 視窗尺寸、DPI、鏡頭、`--walk-test` |
| 4 | `handle_events` | `client_events.cpp` | SDL 事件 |
| 5 | `advance` | `client_update.cpp` | 時間步進：主角、單位、跳字、對話泡泡、表情 |
| 6–15 | 繪製階段 1–10 | 見 §4 | |
| 16 | `update_title` | `client_update.cpp` | 幀數、視窗標題 |
| 17 | `update_companions` | `client_update.cpp` | 生命體、傭兵跟隨與生命體 AI |
| 18–19 | 繪製階段 11–12 | 見 §4 | |
| 20 | `run_test_step` | `client_app.cpp` | 下一個 `--ui-test` 步驟 |
| 21 | `present` | `client_app.cpp` | 截圖、`SDL_GL_SwapWindow`、FPS 上限 |

`init()` 是原本進遊戲到 `while` 之前的所有敘述，順序不變。`finish()` 是迴圈結束後的三件事：存設定、停 BGM、印 `Left ...` 那行。

## 4. 繪製階段順序（D）

順序照重構前的 `main.cpp`，沒有調整。

| 階段 | 函式 | 位置 | 畫什麼 |
| ---: | --- | --- | --- |
| 1 | `render_map` | `render_world.cpp:13` | `glViewport`、`post_process.begin`、天空色清畫面、地圖時間、霧、遮擋淡出、`weather_extra.before_draw`、地形與模型（`renderer->draw`）、游標下的格子、天空 |
| 2 | `collect_billboards` | `render_world.cpp:44` | 收集主角、單位、地上物品的看板，依深度由遠到近排序（只收集，不畫） |
| 3 | `collect_carts` | `render_world.cpp:91` | 手推車擁有者、手推車位置（`cart_follow`），由遠到近排序 |
| 4 | `render_units` | `render_world.cpp:176` | `effects_before_units.replay`（`renderBeforeEntities`），再由遠到近畫每個看板（狀態色、紙娃娃、陰影、點擊框），每畫一個看板前先畫比它更遠的手推車，最後畫剩下的手推車 |
| 5 | `render_water` | `render_world.cpp:285` | 水面，然後淡出中的遮擋物 |
| 6 | `render_effects` | `render_effects.cpp:13` | 技能效果（`if (db)`）：level 99 光環、術士球、地圖效果、`--effect-test`、效果事件、取消詠唱、地形變化、氣彈、音效、播放中的效果、Endure／Soul Strike 軌跡 |
| 7 | `render_weather` | `render_overlays.cpp:13` | 天氣、`post_process.finish()`（場景畫到視窗）、畫面效果（中毒、黑暗、幻覺）、閃電 |
| 8 | `render_labels` | `render_overlays.cpp:46` | 頭上名字與 HP、對話泡泡、表情、任務圖示、狀態圖示、詠唱條、跳字（需要 `text`） |
| 9 | `render_windows` | `render_windows.cpp:13` | 小地圖，以及所有視窗，最後畫 `game_windows`（需要 `text`） |
| 10 | `render_hud` | `render_overlays.cpp:340` | 左上角資訊、斷線橫幅 |
| 11 | `render_fps` | `render_overlays.cpp:371` | GraphicsOption 的 FPS 數字 |
| 12 | `render_cursor` | `render_overlays.cpp:380` | 判斷游標下是什麼，然後畫遊戲游標 |

階段 10 和 11 之間有兩個非繪製階段：`update_title` 和 `update_companions`（§3 第 16、17 步）。這也是原本的順序。

## 5. 基準腳本 `tools/testing/refactor_baseline.py`

### 5.1 用法

在 worktree 根目錄執行（client 會從工作目錄找 `assets/twro` 和 `build/*.tsv`）：

```
python tools/testing/refactor_baseline.py record OUT_DIR [--exe PATH] [--online] [--only NAME[,NAME]] [--packet-lengths FILE]
python tools/testing/refactor_baseline.py compare BASE_DIR NEW_DIR [--report FILE]
```

- `record` 依序執行各情境，每個情境存截圖、`stderr.txt`（原始輸出）和 `trace.txt`（過濾後）。所有情境都帶 `--mute --no-bgm --no-prefs --trace --appearance build/appearance_db.json`。要明確指定 `--appearance` 的原因是：`discover()` 會先在執行檔旁邊和上層資料夾找 `appearance_db.json`，把執行檔複製到別處當基準時，可能會讀到另一份表。
- `--online` 會多跑 tester4 情境。先等角色離線再執行：`select online from char where char_id=150003` 要是 0。
- `compare` 比對兩次 `record` 的結果。全部情境都在門檻內時回傳 0。需要 Pillow。

### 5.2 情境

| 名稱 | 參數重點 | 截圖 |
| --- | --- | --- |
| `prontera` | `--map prontera --cell 156,191 --map-time 0 --screenshot-frame 60` | 1 |
| `prt_fild08` | `--map prt_fild08 --cell 170,375`，同上 | 1 |
| `effect17`、`effect315` | 普隆德拉加 `--effect-test 17`（Magnum Break）、`315`（安全之壁），第 40 幀截圖 | 各 1 |
| `effect_cell` | prt_fild08 加 `--effect-test ef_trap_01 --effect-cell 172,375` | 1 |
| `xmas_snow` | `--map xmas`（`weather.cpp` 進 xmas 自動下雪），`--ui-test` 在 1.5 秒、2.5 秒各截一張後結束 | 2 |
| `walk` | `--walk-test "click 760,300"`（點地走路），`--ui-test` 在 5 秒時截圖 | 1 |
| `online_tester4` | tester4 登入，開啟 `--inventory --status --skills`；`--ui-test` 截圖，再開任務、設定、表情視窗並截圖，接著按 `Alt+E`、`Alt+A`、`/weather rain`，2.5 秒後截圖 | 3 |

離線畫面沒有視窗，因為視窗那一段需要標籤字型，而標籤字型只在 `--online` 時載入（`client_run.cpp` 的 `if (options.labels && options.online)`）。所以開視窗的步驟放在線上情境。`walk` 和兩個按鍵是 A4 才加的，用來跑到事件處理（滑鼠、鍵盤）。

線上情境不移動、不送會改資料庫的封包：`/weather rain` 由 client 自己處理（`weather_extra.command`），開視窗也只在 client 端。

### 5.3 trace 過濾規則

`filter_trace()` 會刪掉下列這幾種行。剩下的行還會把 `數字 ms`／`數字 s` 換成 `<t>`，輸出路徑換成 `<out>`：

- 含 `fps`、`FPS`、`ms`、`tick`、`time`、`clock`、`elapsed`、`random`、`seed` 的行：牽涉時間或亂數。
- 8 位以上的十六進位位址。
- 封包十六進位傾印。
- `weather:` 開頭的定期描述：雪花數量依時間而定。
- `audio `、`sound`、`.wav`：音效的播放時間點會隨幀率變動。
- `ui-test: wait`、`ui-test: move`。

線上有好幾條 socket（login、char、map），封包行的先後順序會因網路時序不同。所以如果兩份 trace 的**行完全相同、只是順序不同**，也算一致，報告會標成「same lines, order differs (timing)」。

### 5.4 截圖門檻與理由

一個像素只要任一色版差超過 24，就算「不同」。每張截圖允許的不同像素比例：

| 截圖 | 門檻 | 理由（實測雜訊：沒改過的 client 跑兩次） |
| --- | ---: | --- |
| 預設（離線固定場景、`walk`） | 0.1% | 實測都在 0.02% 以下（差最多的是 `effect315`，效果影格偶爾差一格） |
| `xmas_1`、`xmas_2` | 3% | 雪花位置隨機，實測 0.4–1.9% |
| `online_1`、`online_2` | 0.1% | 實測最多 0.005%；附近有其他玩家或魔物移動時會變多 |
| `online_3` | 0.3% | 雨滴隨機，實測 0.007–0.046% |

一開始的門檻比較鬆（預設 0.5%）。後來做了反向測試：把 `render_hud()` 拿掉，畫面上只少了左上角資訊，差異是 0.46%，舊門檻會漏掉。所以 D 之後把門檻調緊，改過後這種情況會判為 OVER。

另外試了兩種調換順序：`render_units`／`render_water`，以及 `render_effects`／`render_weather`。在這些場景裡截圖完全一樣，因為有深度測試，而且畫面後處理預設沒有開。所以截圖比對證明不了順序沒變。順序是靠「`frame()` 的呼叫清單是從原本的敘述順序產生的」來保證，§4 的表格也是照原始碼逐行對過。

## 6. 各階段比對結果

離線一欄是 6 張固定場景截圖中差異最大的一張。線上 1／2／3 是 `online_1`／`online_2`／`online_3`。所有步驟 `ctest` 都是 30 個測試全部通過，建置沒有警告。

| 步驟 | 離線最大 | `walk` | `xmas` 1／2 | 線上 1／2／3 | trace | 結果 |
| --- | ---: | ---: | ---: | ---: | --- | --- |
| 雜訊（原版跑兩次） | 0.014% | 0.000% | 0.50%／1.35% | 0.000%／0.000%／0.046% | 線上只有順序不同 | — |
| A1 options | 0.005% | （未加） | 0.37%／1.18% | 0.005%／0.000%／0.025% | 一致 | PASS |
| A2 world、sprites | 0.008% | （未加） | 0.35%／1.14% | 0.000%／0.000%／0.016% | 一致 | PASS |
| A3 Online | 0.014% | （未加） | 0.55%／1.01% | 0.003%／0.000%／0.007% | 一致 | PASS |
| A4 ClientApp | 0.005% | 0.000% | 0.45%／1.19% | 0.000%／0.000%／0.020% | 一致（線上只有順序不同） | PASS |
| D 繪製階段 | 0.016% | 0.000% | 0.42%／1.23% | 0.000%／0.004%／0.029% | 一致（線上只有順序不同） | PASS |

- A1–A3 比對的是第一版基準：線上腳本還沒有按鍵，門檻也是舊的。A4 起的基準是用原版執行檔（重構前建置的 `ro_client.exe`）重錄的新情境。新舊兩種門檻下，A1–A3 的數值都在範圍內。
- 資料庫：每次線上測試前後都比對 `select * from char where char_id=150003`。只有 `last_login` 變了（登入就會更新，沒辦法避免）。其餘欄位維持測試前的值：class 0、Lv 1/1、prontera 160,191、HP 42/42、SP 11/11、成就 14 筆，`login.group_id` 是 0，背包、熱鍵、`sc_data`、技能各 0 筆。

## 7. 發現但未修

以下問題都沒有修，留給後續處理。

1. **已修（`87c4e31`，見 [bugfix.md](bugfix.md) §2）。** **重疊視窗的點擊順序和畫的順序相反（推論，沒有實測）**：繪製時是手推車 → 倉庫 → 背包，背包畫在最上面（`render_windows.cpp:167`、`:171`、`:176`）。但左鍵判斷是手推車 → 倉庫 → 背包（`client_events.cpp:474`、`:500`、`:526`），會先給到下面那一個。手推車預設在 (330, 420)、倉庫在 (330, 140)（`client_app.cpp` 的 `init()`），使用者移動視窗後可能重疊。`docs/archive/15-codebase-refactor-review.md` 提過的「重疊視窗」問題應該就是這一類。
2. **地圖換失敗時 renderer 為空（`docs/15` P1，仍然存在）**：`enter()` 先 `renderer.reset()` 再載入（`world.cpp` 的 `enter`）。拆成階段後更容易看出來：只有 `render_fps`、`render_cursor` 檢查 `world.renderer`，`render_map` 等其他階段都直接解參考。
3. **繪製階段裡有消耗狀態、送封包的動作**：
   - `render_effects` 會清空 `effect_events`、`cell_changes`、`sound_events`，取出 `cast_cancels`（`render_effects.cpp:380`、`:404`、`:451`、`:384`），並且修改地形（`set_terrain`）。
   - `render_windows` 會呼叫 `send_typed`，可能送出封包（`render_windows.cpp:549-550`）。
   - 現在行為正確，但如果將來某一幀跳過繪製（例如視窗最小化時不畫），這些事件就會堆著不處理。詳見 §8.2。
4. `world.hpp` 裡「A damage number or "Miss" rising above a unit.」這行註解放在 `EffectEvent` 上面，其實是在說 `Popup`。這是從原本 `main.cpp` 帶過來的。
5. `present()` 的 `static Uint64 next_frame`（`client_app.cpp`）在回選角、重跑 `run()` 後還會留著舊值。程式碼會檢查 `next_frame - now_ns <= period`，所以不會等太久。目前沒有影響，只是記錄下來。

## 8. 給 B／C 階段的建議

### 8.1 `Online::handle()` 裡跨模組改狀態的 case（B）

`handle()` 是一個 `switch`，大約 180 個 `case` 標籤（`online.cpp:106` 起）。`switch` 之前會先讓五個模組看封包：`shop_enchant.observe`、`partials.observe`、`social.observe`、`pet_talk.observe`、`fx.observe`（`online.cpp:101-105`），順序有意義，拆的時候要保留。

`default:` 分支按固定順序把封包交給模組，第一個認領的就結束（`online.cpp:2011` 起）：

`shops_inv` → `ranks` → `fx`（認領後呼叫 `apply_fx()`，裡面會對改寫過的封包**再呼叫一次 `handle()`**）→ `extras` → `partials` → `social` → `family` → `world_info` → `mail_refine` → `equip_misc` → `shop_enchant` → `window_data`（認領後套用背包修改）→ 其餘交給 `companions`

分派表一定要允許這種重入。

下面是一次關鍵字掃描的結果，列出改到三類以上狀態的 case。分類是 hero、world/map、單位、背包、角色表／技能、效果、聊天、社交、視窗模組、送封包。這是推論，正式拆之前要逐一讀過：

| case | 位置 | 改到的狀態 |
| --- | --- | --- |
| `zc_npcack_mapmove` | `online.cpp:132` | 效果、hero、送封包、角色表、社交、單位、地圖（呼叫 `map_change`） |
| `zc_unit_walking` | `online.cpp:197` | 效果、送封包、單位、地圖 |
| `zc_notify_vanish` | `online.cpp:305` | 效果、hero、單位 |
| `zc_notify_act` | `online.cpp:341` | 效果、hero、送封包、單位 |
| `zc_attack_failure_for_distance` | `online.cpp:431` | hero、送封包、地圖（追擊尋路） |
| `zc_status_change` | `online.cpp:478` | 背包、hero、角色表 |
| `zc_deleteitem_from_mcstore2` | `online.cpp:844` | 聊天、單位、視窗模組 |
| `zc_spirits2` | `online.cpp:1145` | 效果、角色表、單位 |
| `zc_ack_add_exchange_item` | `online.cpp:1526` | 背包、聊天、社交（交易） |
| `zc_useskill_ack`、`zc_notify_skill` | `online.cpp:1807`、`:1861` | 效果、hero、單位 |
| `default` | `online.cpp:2011` | 背包、hero、社交、視窗模組、地圖（經由 `apply_fx`） |

建議先拆單純的 case（只改一個模組的），再處理上表；上表每個 case 改的時候都需要拿到 `hero`、`world` 和效果佇列。

### 8.2 outbox 與佇列的清空點（B、C）

目前「誰產生、誰在哪裡清空」散在四個地方：

1. **`Online::update()` 收完包之後**（`online.cpp:38-90`）：依序送出並清空這些模組的 `take_outbox()` 和 `take_notices()`：`window_data`、`mail_refine`、`shop_enchant`、`companions`、`equip_misc`（先 `tick`）、`world_info`、`partials`、`extras`（先 `tick`，再加 `take_dialogs`）、`shops_inv`（另有 `take_traces`）、`social`（先 `tick`，再加 `take_emotes`）、`family`（另有 `take_weddings` 轉成效果事件、`take_traces`）、`pet_talk`、`ranks`（先 `tick`）。最後更新小地圖標記。送出失敗時在最後 `drop_link`。
2. **`update_online`**（`client_update.cpp`）：`fx.take_autorun()`（:119）、`resolve_pending_`（:129-143）、`item_pending_`（:160）、`dialogs`（:877）、`chat_lines` 搬進聊天框（:931-932）。
3. **`advance`**（`client_update.cpp:1135-1145`）：`later.run_due`；表情、對話泡泡、詠唱、跳字依時間淘汰。
4. **繪製階段**：`render_effects` 清空 `effect_events`、`cast_cancels`、`cell_changes`、`sound_events`；`render_windows` 清掉換圖時的 `marks`，並處理 `social.take_commands()` 和 `game_windows.take_replay()`（都會呼叫 `send_typed`）。

時序上有個差別：`handle_events` 裡的 `send_typed` 會往 `online->chat_lines` 加訊息，但這幀的 `update_online` 已經跑過了，所以要到**下一幀**才會進聊天框。同一幀加進 `effect_events` 的效果，則會在這一幀的 `render_effects` 畫出來。統一模組介面（C）時，建議把第 4 點的消耗動作移到繪製之前的更新階段。移的時候要用基準確認畫面沒變，並把這個時序差別寫進文件。

### 8.3 事件分派順序（B、C）

`handle_events()`（`client_events.cpp:13`）的 `switch (event.type)`：`QUIT`（:21）、`TEXT_INPUT`（:22）、`KEY_DOWN`（:28）、`MOUSE_WHEEL`（:159）、`MOUSE_BUTTON_DOWN`（:180）、`MOUSE_BUTTON_UP`（:725）、`MOUSE_MOTION`（:933）。

左鍵按下的判斷順序，第一個接手的就 `break`：

1. `game_windows`（`online && text`，:269）
2. 聊天室視窗（:280）、聊天室和攤位看板（:284、:303）
3. 攤販框（:295）、收購框（:299）
4. 交易邀請框（:323）、交易視窗（:328）
5. 家族框（:349）、組隊邀請框（:355）、同盟框（:360）、公會邀請框（:365）
6. 公會視窗（:370）、好友框（:378）、好友視窗（:383）、隊伍視窗（:387）
7. 死亡通知（:392）
8. 數量輸入（:397）、商店（:406）、NPC 對話（:454）
9. 手推車（:474）、倉庫（:500）、背包（:526）
10. 聊天框（:594）、快捷列（:602）、裝備（:618）、能力值（:655）、BasicInfo（:663）
11. 地圖點擊（:669 起：單位、物品、地面，加上按住走路 :720）

右鍵先處理快捷列（:182）、選技能目標（:191）、Alt 指揮同伴（:195），然後是右鍵選單（:215 起），最後才是轉鏡頭（:265）。

這個順序和繪製順序（§4 階段 9 內）沒有一一對應，§7 第 1 點就是一個例子。C 階段如果要做「同一串視窗層級導出繪製和反向命中」（`docs/15` 第 49 行），建議先列出完整的繪製順序，和上面的列表並排對照，找出所有不一致的地方。

### 8.4 模組介面現況（C）

目前各模組大致都有以下幾種方法，但組合各不相同：

- `observe(packet)`：`shop_enchant`、`partials`、`social`、`pet_talk`、`fx`
- `handle(packet)`：大多數模組都有
- `tick(now)`：`equip_misc`、`extras`、`social`、`ranks`
- `take_outbox()`、`take_notices()`：§8.2 第 1 點列的模組
- `take_traces()`：`shops_inv`、`family`、`pet_talk`

C 階段可以把這些方法定成同一個介面，讓 `Online::update()` 用迴圈逐一處理，取代現在一行一行手寫。有兩件事要顧到：`window_data` 的 `apply_window_edits`、`family` 的 `take_weddings` 這類模組專屬的後續處理，要有地方放；呼叫順序要和現在一樣。

## 9. 沒做的部分

- B（封包分派表）在第二輪完成，見 §10。C（統一模組介面）在第三輪完成，見 §11；沒有改成模組的部分列在 §11.7。
- `ClientApp` 的成員全部是 `public`，沒有整理存取權限。成員也還是按原本區域變數的順序排，沒有依功能分組，因為移動順序會改變解構順序。
- `client_update.cpp` 的 `update_online`（約 940 行）和 `client_events.cpp` 的 `handle_events`（約 960 行）還是很長，沒有再細拆。這兩塊和 B、C 的改動高度相關，建議到時候一起拆。
- 截圖基準驗證不了「畫面上看不出差別」的順序調換（見 §5.4），也沒有涵蓋 NPC 對話、交易、商店等需要其他角色或伺服器設定的流程。

## 10. 第二階段 B：封包分派表

> 2026-12-06，同一分支。起點是整合分支 `12508b5`（含 A＋D）。

`Online::handle()` 原本是一個 `switch`，有 179 個 `case` 標籤（149 組）加上 `default:`。這一輪把每組 `case` 搬到各功能群自己的檔案，改成「封包 ID → 處理函式」的分派表。`online.cpp` 只留 `update()`、`handle()`（先讓模組 `observe`，再查表）、`handle_unclaimed()`（原本的 `default:`）和 `apply_fx()`，從 2,089 行降到 193 行。

原則和第一階段一樣：**行為完全不變**。程式碼只搬不改，唯一的文字改動是把「跳出 `switch` 的 `break`」改成 `return`（§10.2）。

### 10.1 設計

- **`PacketDispatcher<Args...>`**（`ro_client/src/net/packet_dispatcher.hpp`，只有標頭檔）：記錄「ID → 函式指標、常數名稱、登錄檔案」。`add()` 遇到已經登錄過的 ID 時，保留第一個、回傳 `false`，並把衝突寫進 `conflicts()`，不會悄悄蓋掉。`dispatch(id, args...)` 找不到 ID 時回傳 `false`。處理函式是函式指標（沒有捕捉的 lambda），所以不必連線就能建表、列表、測試。
- **`Online::Dispatcher`**（`online.hpp`）：`PacketDispatcher<Online&, const Bytes&, World&, Character&, const MapChange&>`。參數和原本的 `handle()` 一樣。
- **`Online::dispatcher()`**（`online_dispatch.cpp:16`）：函式內的 `static`，第一次呼叫時依序呼叫 13 個 `register_*_handlers()` 建表。有衝突就印 `packet dispatch: ...` 到 stderr。`Online` 建構子最後會呼叫一次，所以重複登錄在進地圖時就會看到（目前沒有衝突，所以不會輸出）。
- **處理函式**：每組 `case` 變成一個 `Online` 的成員函式 `on_<第一個標籤>`，例如 `on_zc_notify_act`、`on_0x0229`、`on_npc_media_zc_play_npc_bgm`。宣告和定義都用 `RO_ONLINE_HANDLER(name)` 巨集，簽名和原本的 `handle()` 一致；`RO_ONLINE_PACKET(table, id, method, file)` 負責登錄，`#id` 會變成列表裡的名稱。兩個巨集都定義在 `online.hpp`。多個標籤共用的 `case`（例如 `zc_unit_idle`／`zc_unit_spawn`／`zc_unit_walking`）只有一個處理函式，三個 ID 都登錄到它，函式裡照舊用 `packet_id(packet)` 分辨。
- **`handle()`**（`online.cpp:99`）：先跑五個 `observe`，順序和原本相同（`shop_enchant` → `partials` → `social` → `pet_talk` → `fx`）。接著 `dispatcher().dispatch(...)`，沒有登錄的 ID 才交給 `handle_unclaimed()`。
- **`handle_unclaimed()`**（`online.cpp:112`）：原本 `default:` 的內容，順序不變：`shops_inv` → `ranks` → `fx`（認領後呼叫 `apply_fx()`）→ `extras` → `partials` → `social` → `family` → `world_info` → `mail_refine` → `equip_misc` → `shop_enchant` → `window_data`（套用背包修改）→ 其餘交給 `companions`。
- **重入**：`apply_fx()` 對改寫過的封包照舊呼叫 `handle()`，會再跑一次 `observe` 和查表，和原本的 `switch` 一樣。表在第一次使用後就不再改動，重入時只是讀取。
- **跨模組改狀態的 case** 沒有拆開。§8.1 表格列的 case（`zc_npcack_mapmove`、`zc_notify_act`、`zc_status_change`、`zc_deleteitem_from_mcstore2`、`zc_ack_add_exchange_item`、`zc_useskill_ack` 等）各自整段搬成一個處理函式，裡面的敘述順序不變。

### 10.2 搬移方式與「不是純搬移」的改動

搬移用暫存腳本完成（沒有放進 repo）：先用 tokenizer 解析 `switch`，找出每組 `case` 的範圍和「跳出 `switch` 的 `break`」（不在巢狀迴圈、巢狀 `switch` 或 lambda 裡的那些）。解析結果：沒有 fall-through，每組都以 `break`、`return` 或 `throw` 結尾；巢狀的 `break` 一個都沒有。

每一群都用另一支腳本做 token 比對：去掉註解、外層大括號、`break;`／`return;` 之後，原本的 `case` 內容和新函式內容逐 token 相同，而且 `return` 的數量等於「跳出 `switch` 的 `break` 數減掉結尾那一個」。最後一次對 13 個檔案的 148 個處理函式全部重跑，結果是 `148 handlers compared, 0 problems`。每一步的 `git diff --numstat ro_client/src/net/online.cpp` 都只有刪除，沒有新增（最後一步改寫 `default:` 除外）。

不是純搬移的改動，全部列在下面：

1. `case` 內跳出 `switch` 的 `break;` 改成 `return;`；結尾的 `break;` 直接刪掉。
2. 每個處理函式開頭加 `using namespace ro::protocol;`。內容有用到 `self` 的，再加 `const auto self = ticket_.login.account_id;`，和原本 `handle()` 開頭那行相同。原本 `handle()` 是在 `observe` 之前取 `self`，但 `observe` 不會改 `ticket_`，所以取到的值一樣。
3. 寫在標籤那行的註解（例如 `case zc_aid: { // final-polish: ...`），移到函式內第一行。
4. 原本的 `switch` 變成 `handle_unclaimed()`。全部 `case` 搬完後只剩 `default:`，所以拿掉 `switch`，`default:` 內容提出來，`break` 改 `return`。
5. 模組長度表：`client_run.cpp` 原本逐行呼叫 12 個 `XxxData::add_lengths()`，現在改成呼叫 `add_module_lengths()`（`online_dispatch.cpp`），順序不變（`WindowData` 先、`SocialData` 最後），後面接著 `report_length_conflicts(std::cerr)`。只有長度不一致時才會輸出，目前沒有輸出（§10.5）。
6. `main()` 開頭多一個判斷：`argv[1]` 是 `--list-handlers` 時直接列表後結束，不開視窗、不讀資源。

### 10.3 各群檔案

行數是完成後 `wc -l` 的結果。

| 檔案 | 內容 | ID 數 | 處理函式數 | 行數 |
| --- | --- | ---: | ---: | ---: |
| `online_session.cpp` | 連線、進圖、換圖、被拒、被踢 | 6 | 6 | 92 |
| `online_units.cpp` | 移動、單位出現與消失、攻擊、狀態圖示、外觀、表情、單位效果 | 24 | 18 | 460 |
| `online_character.cpp` | 角色數值、熱鍵、回復 | 9 | 6 | 86 |
| `online_items.cpp` | 地上物品、撿取、背包清單、使用物品、穿脫裝備 | 14 | 11 | 202 |
| `online_storage.cpp` | 手推車、倉庫 | 9 | 9 | 101 |
| `online_vending.cpp` | 擺攤、收購攤、攤販搜尋 | 22 | 22 | 288 |
| `online_party.cpp` | 隊伍 | 9 | 9 | 108 |
| `online_guild.cpp` | 公會 | 24 | 23 | 327 |
| `online_friends.cpp` | 好友 | 5 | 5 | 71 |
| `online_chat.cpp` | 聊天、密語、系統訊息、聊天室 | 18 | 10 | 200 |
| `online_trade.cpp` | 交易 | 7 | 7 | 101 |
| `online_skills.cpp` | 技能清單、詠唱、技能結果、地面技能單位、地圖格子變化 | 15 | 13 | 317 |
| `online_npc.cpp` | NPC 對話、NPC 商店、NPC 音樂與音效、圖片、小地圖標記 | 17 | 9 | 106 |
| 合計 | | 179 | 148 | |

其他新檔：`packet_dispatcher.hpp`（73 行）、`online_dispatch.hpp/.cpp`（37／183 行：`dispatcher()`、`add_module_lengths()`、長度重疊檢查、`list_handlers()`）、`ro_client/tests/packet_dispatcher_test.cpp`（42 行）、`ro_client/tests/packet_handlers_expected.txt`。`online.hpp` 從 1,249 行增加到 1,439 行，多出來的主要是 148 行處理函式宣告。

分群依 `*_data` 模組和 roBrowserLegacy `Engine/MapEngine/*.js` 的大致分工，屬於判斷，不是唯一的分法。幾個邊界案例：`zc_ack_touseskill`（技能失敗）放技能群；`zc_update_mapinfo`（地圖格子變化）跟地面技能單位一起放技能群；NPC 商店（`zc_select_dealtype`、`zc_pc_purchase_itemlist` 等）放 NPC 群，不放擺攤群；`zc_compass`、`zc_show_image` 放 NPC 群；`zc_shortcut_key_list`（熱鍵）放角色群。

### 10.4 封包 ID → 處理檔案對照

由 `ro_client --list-handlers` 產生（依 ID 排序的完整清單和長度重疊也會一起印出）：

```
./build/ro_client/Release/ro_client.exe --list-handlers                 # 列表
./build/ro_client/Release/ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt
```

不在表裡的 ID 一律交給 `handle_unclaimed()`。下表依檔案分組，ID 是 PACKETVER 20260219 的值（`ro_core/include/ro/protocol.hpp` 和各模組標頭裡的常數）：

| 檔案 | ID 數 | ID 與常數名稱 |
| --- | ---: | --- |
| `online_session.cpp` | 6 | `0x006a` zc_refuse_enter、`0x007f` zc_notify_time、`0x0081` sc_notify_ban、`0x0091` zc_npcack_mapmove、`0x0283` zc_aid、`0x02eb` zc_accept_enter |
| `online_units.cpp` | 24 | `0x0080` zc_notify_vanish、`0x0087` zc_notify_playermove、`0x0088` zc_stopmove、`0x009c` zc_change_direction、`0x00c0` zc_emotion、`0x0139` zc_attack_failure_for_distance、`0x013a` zc_attack_range、`0x0148` zc_resurrection、`0x0196` zc_msg_state_change、`0x019b` zc_notify_effect、`0x01d0` zc_spirits、`0x01d7` zc_sprite_change、`0x01e1` zc_spirits2、`0x01f3` zc_notify_effect2、`0x0229` 0x0229、`0x08c8` zc_notify_act、`0x0977` zc_hp_info、`0x0983` zc_msg_state_change2、`0x0984` zc_efst_set_enter、`0x09fd` zc_unit_walking、`0x09fe` zc_unit_spawn、`0x09ff` zc_unit_idle、`0x0a30` zc_ack_reqnameall2、`0x0b69` zc_notify_effect3 |
| `online_character.cpp` | 9 | `0x00b0` zc_par_change、`0x00b1` zc_longpar_change、`0x00bc` zc_status_change_ack、`0x00bd` zc_status、`0x00be` zc_status_change、`0x0141` zc_couplestatus、`0x0a27` zc_recovery、`0x0acb` zc_longlongpar_change、`0x0b20` zc_shortcut_key_list |
| `online_items.cpp` | 14 | `0x009d` zc_item_entry、`0x00a1` zc_item_disappear、`0x00af` zc_item_throw_ack、`0x013c` zc_equip_arrow、`0x01c8` zc_use_item_ack、`0x07fa` zc_delete_item_from_body、`0x0999` zc_req_wear_equip_ack、`0x099a` zc_req_takeoff_equip_ack、`0x0add` zc_item_fall_entry、`0x0b08` zc_inventory_start、`0x0b09` zc_inventory_itemlist_normal、`0x0b0b` zc_inventory_end、`0x0b39` zc_inventory_itemlist_equip、`0x0b41` zc_item_pickup_ack |
| `online_storage.cpp` | 9 | `0x00f2` zc_notify_storeitem_countinfo、`0x00f6` zc_delete_item_from_store、`0x00f8` zc_close_store、`0x0121` zc_notify_cartitem_countinfo、`0x0125` zc_delete_item_from_cart、`0x012b` zc_cartoff、`0x012c` zc_ack_additem_to_cart、`0x0b44` zc_add_item_to_store、`0x0b45` zc_add_item_to_cart |
| `online_vending.cpp` | 22 | `0x012d` zc_openstore、`0x0131` zc_store_entry、`0x0132` zc_disappear_entry、`0x0135` zc_pc_purchase_result_frommc、`0x0810` zc_open_buying_store、`0x0812` zc_failed_open_buying_store、`0x0813` zc_myitemlist_buying_store、`0x0814` zc_buying_store_entry、`0x0816` zc_disappear_buying_store_entry、`0x0818` zc_ack_itemlist_buying_store、`0x081a` zc_failed_trade_buying_store_to_buyer、`0x081c` zc_item_delete_buying_store、`0x0824` zc_failed_trade_buying_store_to_seller、`0x0837` zc_search_store_info_failed、`0x083a` zc_open_search_store_info、`0x083d` zc_ssilist_item_click_ack、`0x09e5` zc_deleteitem_from_mcstore2、`0x09e6` zc_update_item_from_buying_store2、`0x0a28` zc_ack_openstore2、`0x0b3d` zc_pc_purchase_itemlist_frommc、`0x0b40` zc_pc_purchase_myitemlist、`0x0b64` zc_search_store_info_ack |
| `online_party.cpp` | 9 | `0x00fa` zc_ack_make_group、`0x0105` zc_delete_member_from_group、`0x0107` zc_notify_position_to_groupm、`0x0109` zc_notify_chat_party、`0x02c5` zc_party_join_req_ack、`0x02c6` zc_party_join_req、`0x080e` zc_notify_hp_to_groupm、`0x0ae4` zc_add_member_to_group、`0x0ae5` zc_group_list |
| `online_guild.cpp` | 24 | `0x014c` zc_myguild_basic_info、`0x0152` zc_guild_emblem_img、`0x0156` zc_ack_req_change_members、`0x015e` zc_ack_disorganize_guild_result、`0x0160` zc_position_info、`0x0162` zc_guild_skillinfo、`0x0166` zc_position_id_name_info、`0x0167` zc_result_make_guild、`0x0169` zc_ack_req_join_guild、`0x016a` zc_req_join_guild、`0x016f` zc_guild_notice、`0x0171` zc_req_ally_guild、`0x0173` zc_ack_req_ally_guild、`0x0174` zc_ack_change_guild_positioninfo、`0x017f` zc_guild_chat、`0x0181` zc_ack_req_hostile_guild、`0x0184` zc_delete_related_guild、`0x01f2` zc_update_charstat、`0x02f7` zc_update_gdid、`0x0a82` zc_ack_ban_guild、`0x0a83` zc_ack_leave_guild、`0x0b47` zc_change_guild、`0x0b7b` zc_guild_info、`0x0b7d` zc_membermgr_info |
| `online_friends.cpp` | 5 | `0x0201` zc_friends_list、`0x0206` zc_friends_state、`0x0207` zc_req_add_friends、`0x0209` zc_add_friends_list、`0x020a` zc_delete_friends |
| `online_chat.cpp` | 18 | `0x008d` zc_notify_chat、`0x008e` zc_notify_playerchat、`0x009a` zc_broadcast、`0x00d6` zc_ack_create_chatroom、`0x00d7` zc_room_newentry、`0x00d8` zc_destroy_room、`0x00da` zc_refuse_enter_room、`0x00db` zc_enter_room、`0x00dc` zc_member_newentry、`0x00dd` zc_member_exit、`0x00df` zc_change_chatroom、`0x00e1` zc_role_change、`0x01c3` zc_broadcast2、`0x0291` zc_msg、`0x02c1` zc_npc_chat、`0x09cd` zc_msg_color、`0x09de` zc_whisper、`0x09df` zc_ack_whisper |
| `online_trade.cpp` | 7 | `0x00ea` zc_ack_add_exchange_item、`0x00ec` zc_conclude_exchange_item、`0x00ee` zc_cancel_exchange_item、`0x00f0` zc_exec_exchange_item、`0x01f4` zc_req_exchange_item、`0x01f5` zc_ack_exchange_item、`0x0b42` zc_add_exchange_item |
| `online_skills.cpp` | 15 | `0x010e` zc_skillinfo_update、`0x010f` zc_skillinfo_list、`0x0110` zc_ack_touseskill、`0x0111` zc_add_skill、`0x0117` zc_notify_groundskill、`0x0120` zc_skill_disappear、`0x0192` zc_update_mapinfo、`0x01b9` zc_dispel、`0x01de` zc_notify_skill、`0x043d` zc_skill_postdelay、`0x0441` zc_skillinfo_delete、`0x07e1` zc_skillinfo_update2、`0x09ca` zc_skill_entry5、`0x09cb` zc_use_skill、`0x0b1a` zc_useskill_ack |
| `online_npc.cpp` | 17 | `0x00b4` zc_say_dialog、`0x00b5` zc_wait_dialog、`0x00b6` zc_close_dialog、`0x00b7` zc_menu_list、`0x00c4` zc_select_dealtype、`0x00c7` zc_pc_sell_itemlist、`0x00ca` zc_pc_purchase_result、`0x00cb` zc_pc_sell_result、`0x0142` zc_open_editdlg、`0x0144` zc_compass、`0x01b3` zc_show_image、`0x01d3` npc_media::zc_sound、`0x01d4` zc_open_editdlgstr、`0x07fe` npc_media::zc_play_npc_bgm_old、`0x08d6` zc_clear_dialog、`0x0b77` zc_pc_purchase_itemlist、`0x0b8c` npc_media::zc_play_npc_bgm |

### 10.5 重複檢查

- **分派表**：`PacketDispatcher::add()` 會擋重複的 ID，`dispatcher()` 啟動時把衝突印到 stderr。目前 179 個 ID 都只登錄一次，`--list-handlers` 沒有 `# DUPLICATE` 行。原本的 `switch` 在編譯期就保證標籤不重複，所以這是預期中的結果；這個檢查是給之後新增處理函式時用的。
- **原本處理的 ID 仍有處理者**：`ro_client/tests/packet_handlers_expected.txt` 列出舊 `switch` 的 179 個標籤（依檔案分段）。這份清單和從起點 `online.cpp` 解析出來的標籤清單比對過，完全相同。ctest `ro_packet_dispatch` 會執行 `ro_client --list-handlers --check <檔案>`，以下任一情況就失敗：清單上的名稱沒有登錄、登錄了清單上沒有的名稱、ID 重複、模組長度不一致且沒有列成 `length ID` 例外。
- **`PacketDispatcher` 本身**：ctest `ro_packet_dispatcher_test` 測查表、分派、重複 ID 被擋下後保留第一個，以及衝突訊息的格式。
- **長度表跨模組重複（`docs/archive/15-codebase-refactor-review.md` 第 23 行）**：`length_overlaps()` 把 ro_core 的 `add_known_lengths()` 和 12 個模組的 `add_lengths()` 各自套到空表，逐一比對 0x0000–0xFFFF。結果有 6 個 ID 被兩個來源設定，長度全部相同，所以 `report_length_conflicts()` 不會輸出，`length` 例外清單也是空的：

  | ID | 來源與長度 |
  | --- | --- |
  | `0x00b2` | ro_core=3、`EquipMiscData`=3（`cz_restart`） |
  | `0x00b3` | ro_core=3、`EquipMiscData`=3（`zc_restart_ack`） |
  | `0x02d8` | `EquipMiscData`=10、`CompanionData`=10（`cz_config`） |
  | `0x02d9` | `EquipMiscData`=10、`CompanionData`=10（`zc_config`，見 §10.7 第 1 點） |
  | `0x07d8` | ro_core=8、`SocialData`=8（`zc_req_groupinfo_change_v2`） |
  | `0x0ae2` | `ShopEnchantData`=7、`WorldInfoData`=7（`zc_ui_open`） |

  這個檢查有兩個盲點：一是看不到同一個模組的 `known[]` 裡自己重複的項目（後面的會蓋掉前面的），二是沒有和執行時載入的 `.js` 長度表比對，因為那些覆寫本來就是刻意的。

### 10.6 比對結果

每一群都依序做：token 比對 → 建置（0 個警告）→ `ctest` → `--list-handlers --check` → `refactor_baseline.py record --online` 與第一階段的原版執行檔比對（`compare`，門檻同 §5.4）。基準是這一輪開始時，用起點 `12508b5` 建置的執行檔重新錄的。

| 步驟 | commit | 離線最大 | `walk` | `xmas` 1／2 | 線上 1／2／3 | trace | 結果 |
| --- | --- | ---: | ---: | ---: | ---: | --- | --- |
| 分派表骨架 | `b84be19` | 0.020% | 0.001% | 0.74%／1.58% | 0.000%／0.000%／0.065% | 一致（線上只有順序不同） | PASS |
| session | `9cb0a93` | 0.010% | 0.001% | 0.72%／1.38% | 0.000%／0.000%／0.062% | 同上 | PASS |
| units | `b9adfd9` | 0.005% | 0.001% | 0.73%／1.47% | 0.004%／0.000%／0.065% | 同上 | PASS（第 2 次，見下） |
| character | `da3e00d` | 0.005% | 0.000% | 1.03%／1.61% | 0.000%／0.000%／0.090% | 同上 | PASS |
| items | `eb35912` | 0.014% | 0.000% | 0.90%／1.63% | 0.000%／0.000%／0.074% | 同上 | PASS（第 2 次） |
| storage | `7854d50` | 0.013% | 0.001% | 0.83%／1.65% | 0.000%／0.000%／0.080% | 同上 | PASS |
| vending | `1e82ce5` | 0.074% | 0.001% | 0.79%／1.74% | 0.000%／0.000%／0.062% | 同上 | PASS |
| party | `b05f5c2` | 0.067% | 0.001% | 0.77%／1.64% | 0.000%／0.000%／0.067% | 同上 | PASS |
| guild | `b2a4c0b` | 0.007% | 0.005% | 0.74%／1.57% | 0.003%／0.000%／0.062% | 同上 | PASS |
| friends | `d42971c` | 0.006% | 0.001% | 0.84%／1.43% | 0.000%／0.000%／0.077% | 同上 | PASS |
| chat | `cea75b8` | 0.052% | 0.001% | 0.71%／1.40% | 0.000%／0.000%／0.069% | 同上 | PASS |
| trade | `c2ecb94` | 0.069% | 0.001% | 0.83%／1.63% | 0.000%／0.000%／0.108% | 同上 | PASS |
| skills | `596b1d7` | 0.069% | 0.000% | 0.78%／1.59% | 0.000%／0.000%／0.079% | 同上 | PASS（第 2 次） |
| npc＋`default` | `9b0c340` | 0.063% | 0.000% | 0.69%／1.47% | 0.000%／0.000%／0.075% | 同上 | PASS |

- 每一步 `ctest` 都是 32 個測試全部通過（第一階段的 30 個，加上 `ro_packet_dispatch`、`ro_packet_dispatcher_test`），`--check` 的結果從 `OK 6 handlers` 逐步增加到 `OK 179 handlers expected, 179 registered, 0 failures`。
- units、items、skills 第一次比對失敗：units 是線上 1／2／3 為 0.71%／0.71%／0.79%，items、skills 是線上 3 為 0.81%、0.77%。差異全部集中在畫面右上方「商城／輪盤」兩個按鈕的位置，按鈕以外的區域只有 81 個像素不同（雨滴）。原因在 §10.7 第 2 點：按鈕位置要等到滑鼠在視窗上移動過才會更新，和程式改動無關。同一份執行檔重跑一次就通過。
- 離線情境完全不會經過 `Online`，離線最大值 0.074% 是效果影格雜訊（第一階段實測同一份執行檔也有 0.02% 左右），仍然在 0.1% 門檻內。
- 線上情境（tester4）的 trace 裡，map server 送來 30 種 ID。其中 17 種有登錄處理函式，分屬 7 群：`session`（`zc_aid`、`zc_accept_enter`、`zc_npcack_mapmove`、`zc_notify_time`）、`units`（`zc_unit_idle`、`zc_attack_range`、`zc_sprite_change`）、`character`（`zc_par_change`、`zc_longlongpar_change`、`zc_status`、`zc_status_change`、`zc_couplestatus`、`zc_shortcut_key_list`）、`items`（`zc_inventory_start`、`zc_inventory_end`）、`skills`（`zc_skillinfo_list`）、`chat`（`zc_notify_playerchat`）、`friends`（`zc_friends_list`）。其餘 13 種（如 `0x02d9`、`0x0a9b`、`0x0b8d`）走 `handle_unclaimed()`。擺攤、隊伍、公會、交易、倉庫、NPC 這幾群在這個情境收不到封包，只靠 token 比對和 `--check` 驗證，沒有實機跑到。
- 資料庫：每次線上測試後都查 `char_id=150003`，結果都是 class 0、Lv 1/1、prontera 160,191、HP 42/42、SP 11/11、zeny 0、base_exp／job_exp 0，`login.group_id` 0，成就 14 筆，背包、熱鍵、`sc_data`、技能各 0 筆。只有 `last_login` 會更新（最後一次是 2026-12-06 01:46:02）。

### 10.7 發現但未修

1. **已修（`daecb88`，見 [bugfix.md](bugfix.md) §1）。** **`ZC_CONFIG`（0x02d9）被 `equip_misc` 全部攔下，`companions` 收不到（讀程式碼的推論，沒有實測）**：`handle_unclaimed()` 的順序是 `equip_misc` 在 `companions` 前面。`EquipMiscData::handle` 的 `case zc_config:` 不管 type 是多少都 `return true`（`ro_client/src/windows/equip_misc_data.cpp:133-139`，它只處理 type 0 裝備公開）。所以 `CompanionData::handle` 的 `case zc_config:`（`ro_client/src/windows/companion_data.cpp:159` 起，type 2 寵物自動餵食、type 3 生命體自動餵食，訊息 2579／2580、3282／3283）永遠跑不到。長度表重疊檢查就是在這裡發現的。線上基準的 trace 裡確實收到了 `0x02d9`，但沒有記錄 type，所以不確定是哪一種設定。相對地，`zc_ui_open`（0x0ae2）不會有這個問題：`world_info` 遇到不是自己的 type 會 `return false`（`world_info_data.cpp:207-220`），之後還輪得到 `shop_enchant`（`shop_enchant_data.cpp:252-261`）。
2. **已修（`85b1563`，見 [bugfix.md](bugfix.md) §3；郵件按鈕也有同樣問題，一起修了）。** **「商城／輪盤」按鈕在滑鼠移動前位置不對**：`ShopIcons::refresh` 把按鈕放在 `screen_w - 260`（`ro_client/src/windows/cash_shop_window.cpp:405`），但傳進去的 `ShopEnchantWindows::screen_w_` 只有在 `mouse_move()` 裡更新（`ro_client/src/windows/shop_enchant_windows.cpp:168`，預設值 1024，見 `shop_enchant_windows.hpp:80`）。滑鼠沒在視窗上移動過的話，1920 寬的畫面上按鈕會停在 1024 寬時的位置。基準測試會不會失敗，取決於使用者的實體滑鼠有沒有剛好劃過測試視窗。基準工具也因此不夠穩定，建議 C 階段修這個問題，或在線上情境的 `--ui-test` 加一個滑鼠移動步驟。
3. `online.hpp` 的 `self()` 成員函式和處理函式裡的區域變數 `self` 同名（原本 `handle()` 就是這樣），所以處理函式裡的 `self` 指的是區域變數。這次沒有改名，只是記下來。

### 10.8 給 C 階段的建議

- **C 開工前要重新錄基準。** 整合分支在 B 進行期間多了 `88ca799`（`ro_client/src/render/text.cpp` 的 `raster()`：`origin_y` 從 `h` 改成 `h - pad`，所有文字往下移 2 個邏輯像素）。B 沒有同步這個提交，以免基準比對失效。合併以後，所有含文字的截圖都會和本節的基準不同，C 要用合併後的執行檔重新 `record`。
- **`observe` 和 `handle_unclaimed()` 的模組順序可以變成資料。** 兩邊都還是手寫的呼叫順序。C 統一模組介面時，可以把「`observe` 清單」和「認領順序清單」各做成一個陣列，順序照 §10.1。要注意的特例有三個：`shops_inv` 認領後的 `take_tab_moves()`、`fx` 認領後的 `apply_fx()`（會重入）、`window_data` 認領後的 `apply_window_edits()`。
- **模組自己的 `handle()` 還是 `switch`。** 分派表只收了 `Online` 自己處理的 179 個 ID。各模組在 `handle_unclaimed()` 裡認領的 ID 還沒有登錄，所以 `--list-handlers` 看不到它們，也檢查不到 §10.7 第 1 點那種「前面的模組吃掉後面模組的封包」。C 可以讓模組自己登錄 ID（或至少提供 `claims()` 清單），再用同一套 `PacketDispatcher` 做重複檢查。
- **處理函式的參數**：目前每個處理函式都拿到 `World&`、`Character&`、`MapChange`，但大多數只用到 `packet`。統一介面時，可以把「需要 `hero`／`world` 的處理函式」（主要在 `online_session.cpp`、`online_units.cpp`、`online_skills.cpp`）和只改 `Online` 自身狀態的分開。
- **長度表**：`add_module_lengths()` 現在是唯一的登錄入口。新增模組時加在 `online_dispatch.cpp` 的 `module_lengths[]`，`ro_packet_dispatch` 就會自動檢查重疊。
- **測試覆蓋**：線上基準只跑得到 7 群處理函式（§10.6）。如果之後有固定 bytes 的封包重播工具（`docs/15` 第 53 行的建議），可以直接對 `Online::dispatcher()` 的每個 ID 餵封包，再比對狀態。

## 11. 第三階段 C：統一模組介面

> 2026-12-06，同一分支。起點是整合分支 `b693c3e`（含 A＋D、B，以及 `88ca799` 文字下移 2 px 的修正）。

B 做完以後，`Online` 自己處理的封包已經查表分派，但功能模組（`*_data`、`*_windows`）還是一個一個手寫呼叫。`Online::update()` 逐一清空 13 個模組的 outbox、notices 和其他佇列，`Online::handle()` 逐一呼叫 5 個 `observe`，`handle_unclaimed()` 逐一問 13 個模組要不要這個封包；`GameWindows` 的按鍵、文字、滑鼠、滾輪、拖放、繪製、聊天指令，也各自把 8 個視窗模組寫成一長串 `if`。這一輪把它們統一成同一個介面 `ClientModule`，每個呼叫點改成走一份有序清單。

原則一樣是**行為完全不變**。每個階段的呼叫順序照舊，模組專屬的後續處理（`apply_fx`、`apply_window_edits`、背包分頁移動、婚禮效果、寵物說話等）原樣搬進各自的 adapter。

### 11.1 commit 與比對結果

基準用 `b693c3e` 建置的執行檔重新錄（第 0 步），門檻同 §5.4。

| 步驟 | commit | 離線最大 | `walk` | `xmas` 1／2 | 線上 1／2／3 | trace | 結果 |
| --- | --- | ---: | ---: | ---: | ---: | --- | --- |
| 第 0 步：重錄基準 | `d44390d` | — | — | — | — | — | — |
| 雜訊（原版跑兩次） | — | 0.020% | 0.000% | 0.71%／1.45% | 0.000%／0.000%／0.011% | 線上只有順序不同 | — |
| session 端（`Online`） | `f3a0c34` | 0.009% | 0.014% | 0.75%／1.41% | 0.035%／0.003%／0.051% | 一致 | PASS（說明見下） |
| 視窗端（`GameWindows`） | `67f3b9a` | 0.034% | 0.015% | 0.78%／1.81% | 0.038%／0.039%／0.049% | 一致 | PASS |
| `--list-modules`、ctest | `6be5bce` | 0.034% | 0.009% | 0.74%／1.26% | 0.039%／0.042%／0.076% | 一致 | PASS |

- **第 0 步**（`tools/testing/refactor_baseline.py`）：線上情境的 `--ui-test` 第一步加 `move 1100 700`，先送一次滑鼠移動，商城／輪盤按鈕就會依視窗寬度擺好（§10.7 第 2 點的不穩定）。錄雜訊時另外發現 `walk` 也受實體滑鼠影響：遊戲游標畫在滑鼠所在位置，原版跑兩次差 0.132%（超過 0.1%）。所以 `walk` 的第一步也加 `move 760 300`（點地的位置），之後原版兩次差 0.000%。
- **session 端第一次比對**：`effect17`、`effect315` 分別差 3.87%、0.38%。這兩個是離線情境，完全不經過 `Online`。原因是錄基準和錄新版時的幀率不同：基準 125 FPS，新版 242 FPS（截圖左上角），第 40 幀時效果播放的進度就不一樣。用原版執行檔當下重錄這兩個情境，再比一次，結果是 0.006%、0.009%。所以從視窗端那一步開始，每一批都用暫存腳本（沒有進 repo）先用原版執行檔重錄離線情境、再錄新版，線上情境則和第 0 步的基準比。
- 每一步建置都沒有警告。`ctest` 前兩步是 32 個測試全過，第三步加了 `ro_module_order`，33 個全過。`--list-handlers --check` 仍是 `OK 179 handlers expected, 179 registered, 0 failures`。
- 線上情境跑得到的模組階段：`drain`、`observe`、`claim`（map server 送來的 `0x02d9`、`0x0a9b` 等走 `handle_unclaimed()`）、`key`（`Alt+E`、`Alt+A` 先經過 `GameWindows::key`）、`mouse_move`（第 0 步加的滑鼠移動）、`typing`、`draw_under`、`draw`。`/weather rain` 在 `send_typed` 裡先被 `weather_extra` 接走，所以 `command` 階段沒有跑到；`mouse_down`、`mouse_up`、`wheel`、`text_input`、`contains`、`bag_drop` 也沒有跑到，這些只靠「清單等於原本順序」的檢查（§11.5）和逐行對照 adapter。
- 資料庫：每次線上測試後都把 `select * from char where char_id=150003` 和測試前的結果逐欄比對，只有 `last_login` 不同（最後一次是 2026-12-06 02:20:34）。class 0、Lv 1/1、prontera 160,191、HP 42/42、SP 11/11、zeny 0。`login.group_id` 是 0，成就 14 筆，背包、熱鍵、`sc_data`、技能各 0 筆（測試前查過；測試只登入、開視窗、按鍵，不送會改資料庫的封包）。

### 11.2 介面

`ClientModule`（`ro_client/src/app/client_module.hpp:45`）。方法都有預設的空實作，模組只覆寫用得到的部分。

| 方法 | 由誰呼叫（階段） | 用途 |
| --- | --- | --- |
| `name()` | — | 清單和列表用的名稱，和 `Online`／`GameWindows` 裡的成員名稱相同 |
| `register_packets(ModuleClaims&)` | `--list-modules` | 登錄 `handle()` 可能接手的封包 ID。`ModuleClaims` 就是 B 的 `PacketDispatcher<>`（不帶處理函式），用同一套重複檢查 |
| `observe(Online&, packet)` | `Online::handle()`（`observe`） | 每個封包在查表之前都先看一次 |
| `handle(Online&, packet, World&, Character&, MapChange)` | `Online::handle_unclaimed()`（`claim`） | 分派表沒有的 ID。回傳 `true` 表示接手，後面的模組就看不到；接手後原本緊接著做的事（例如 `apply_fx`）也在這裡 |
| `update(Online&, now_ms)` | `Online::update()`（`drain`） | 原本的 `tick`，緊接在同一個模組的 `drain_outbox` 前面 |
| `drain_outbox(Online&)` | `Online::update()`（`drain`） | 送出 outbox，把 notices 搬進聊天，traces 寫進 trace，其他佇列（對話、表情、婚禮效果、寵物說話、小地圖標記）搬到 `Online` |
| `command(GameWindows&, line, reply)` | `GameWindows::command()` | 聊天輸入的 `/指令` |
| `key(GameWindows&, key, mod, ctx)` | `GameWindows::key()` | 按鍵 |
| `typing(const GameWindows&)` | `GameWindows::typing()` | 有沒有欄位正在接收文字 |
| `text_input(GameWindows&, utf8)` | `GameWindows::text_input()` | 文字輸入，正在打字的模組接手 |
| `contains(const GameWindows&, x, y)` | `GameWindows::contains()` | 點是否在它的視窗上 |
| `mouse_down`、`mouse_up`、`mouse_move` | `GameWindows` 同名函式 | 左鍵和拖曳 |
| `wheel(GameWindows&, x, y, dy)` | `GameWindows::wheel()` | 滾輪；`social`、`mail_refine`、`shop_enchant` 只在自己的視窗上吞掉，不捲動 |
| `bag_drop(GameWindows&, index, x, y, ctx)` | `GameWindows::bag_drop()`（`ui_polish_windows.cpp`） | 背包物品放到它的視窗上 |
| `draw_under(GameWindows&, ctx, put)` | `GameWindows::draw_under()` | 畫在 `ClientApp` 自己的視窗下面 |
| `draw(GameWindows&, ctx, now_s, put)` | `GameWindows::draw()` | 畫在 `GameWindows` 自己的面板上面，越後面越上層 |

任務說明建議的 `on_event(event)` 沒有做成一個方法。`GameWindows` 收到的不是 SDL 事件，而是 `ClientApp::handle_events()` 已經換算過的按鍵、座標和點擊次數，所以照原本的入口拆成 `key`、`mouse_down` 等方法。`draw_world` 也沒有放進介面，因為目前沒有任何功能模組在世界繪製階段被逐一呼叫（見 §11.7 的 `weather_extra`）。

設計上的取捨：

- **adapter 不保存狀態**。每個模組只有一個 `static` 實例，呼叫時把 `Online&` 或 `GameWindows&` 當參數傳進去。斷線重連會重建 `Online`，adapter 完全不受影響，也不會留下指到舊物件的參照。
- **模組類別本身沒有改**。adapter 都寫在 `client_modules.cpp`，透過成員名稱呼叫既有的 `WindowData`、`SocialWindows` 等類別，所以和同時在改這些模組的分支比較不容易衝突。
- **私有成員**：adapter 需要的少數私有成員（`Online::send`、`link_->trace`、`inventory_`、`apply_fx`、`apply_window_edits`；`GameWindows::polish_after_click`、`last_ctx_`、`quest_.selected()`、開關其他視窗）都經過 `ModuleAccess`（`client_modules.cpp:25`）。`Online` 和 `GameWindows` 只各加一行 `friend struct ModuleAccess;`。原本寫在 `GameWindows::mouse_down` 裡、`social`／`equip_misc` 點擊後要開其他視窗的那兩段，搬成私有函式 `after_social_click`、`after_equip_misc_click`，內容沒變。
- **時間**：原本有些呼叫直接帶 `double(SDL_GetTicks())`。adapter 在同一個位置自己取時間；`drain` 迴圈則是每個模組取一次，傳給 `update()`。原本只有 4 個模組會 `tick`，現在每個模組都會多呼叫一次 `SDL_GetTicks()`，沒有其他差別。

### 11.3 模組清單與各階段順序

`client_modules()` 依序列出 15 個模組（`client_modules.cpp:822`）。順序只影響列表，真正的呼叫順序在 `phase_names()`（`client_modules.cpp:776`），一個階段一份名稱清單，啟動後第一次使用時轉成指標清單（`module_order()`）。清單裡寫錯名稱會在啟動時丟例外。

| 模組 | session 端（`Online` 成員） | 視窗端（`GameWindows` 成員） | 負責 |
| --- | --- | --- | --- |
| `window_data` | `WindowData` | （`GameWindows` 自己的面板） | 任務、寵物、生命體、傭兵、物品對話框 |
| `mail_refine` | `MailRefineData` | `MailRefineWindows` | RODEX 郵件、精煉 |
| `equip_misc` | `EquipMiscData` | `EquipMiscWindows` | Esc 選單、裝備檢視／切換、製作清單 |
| `shop_enchant` | `ShopEnchantData` | `ShopEnchantWindows` | 商城、輪盤、附魔、Laphine、手推車、擺攤報告、公會對話框 |
| `companions` | `CompanionData` | （`GameWindows` 自己的面板） | 生命體／傭兵技能與指令、捕捉、自動餵食、寵物進化 |
| `world_info` | `WorldInfoData` | `WorldInfoWindows` | 成就、銀行、家族、聲望、導航等 |
| `partials` | `PartialsData` | `PartialsWindows` | 公告、取得物品、密語框、私人飛空艇 |
| `extras` | `CoverageExtras` | — | 聊天指令、傳送清單、進度條、ping |
| `shops_inv` | `ShopsInvData` | `ShopsInvWindows` | 市場／以物易物／點數商店、背包擴充與分頁、材料清單 |
| `social` | `SocialData` | `SocialWindows` | 隊伍／公會選項、稱號、寵物動作、右鍵選單 |
| `family` | `FamilyData` | — | 結婚、領養（提議框屬於 `ClientApp`） |
| `pet_talk` | `PetTalk` | — | 寵物說話 |
| `fx` | `EntityFx` | — | 單位效果、物品技能、任務圖示、帽子效果 |
| `ranks` | `RankNames` | — | 排行榜名字 |
| `graphics` | — | `GraphicsOptionWindow` | 畫面設定視窗 |

各階段的順序就是原本的呼叫順序（`ro_client/tests/modules_expected.txt` 逐行列出，ctest 會比對）：

| 階段 | 順序 | 原本的位置 |
| --- | --- | --- |
| `observe` | shop_enchant → partials → social → pet_talk → fx | `Online::handle()` |
| `claim` | shops_inv → ranks → fx → extras → partials → social → family → world_info → mail_refine → equip_misc → shop_enchant → window_data → companions | `Online::handle_unclaimed()`（B 的 `default:`） |
| `drain` | window_data → mail_refine → shop_enchant → companions → equip_misc → world_info → partials → extras → shops_inv → social → family → pet_talk → ranks → fx | `Online::update()` 收包之後 |
| `command` | partials → social → mail_refine → equip_misc → shop_enchant → world_info → graphics | `GameWindows::command()` |
| `key` | partials → shops_inv → social → mail_refine → shop_enchant → world_info → equip_misc | `GameWindows::key()` |
| `typing` | （寵物、生命體名稱欄之後）mail_refine → shop_enchant → world_info → partials → social | `game_windows.hpp` 的 inline `typing()` |
| `text_input` | partials → social → mail_refine → shop_enchant → world_info | `GameWindows::text_input()` |
| `contains` | partials → shops_inv → social → mail_refine → equip_misc → shop_enchant → world_info → graphics | `GameWindows::contains()` |
| `mouse_down` | partials → social → mail_refine → shops_inv → equip_misc → shop_enchant → world_info → graphics | `GameWindows::mouse_down()` |
| `mouse_up`、`mouse_move` | partials → shops_inv → social → mail_refine → equip_misc → shop_enchant → world_info → graphics | 同名函式 |
| `wheel` | partials → shops_inv → social → mail_refine → equip_misc → shop_enchant → world_info | `GameWindows::wheel()` |
| `bag_drop` | partials → shop_enchant → equip_misc → mail_refine | `GameWindows::bag_drop()` |
| `draw_under` | partials → shop_enchant | `GameWindows::draw_under()` |
| `draw` | world_info → graphics → mail_refine → equip_misc → shop_enchant → shops_inv → social → partials | `GameWindows::draw()` |

> 這張表是第三階段完成時的順序。之後 bugfix（`87c4e31`）把 `contains`、`mouse_down`、`wheel` 改成 `draw` 的反向：partials → social → shops_inv → shop_enchant → equip_misc → mail_refine → graphics → world_info（`wheel` 沒有 graphics），見 [bugfix.md](bugfix.md) §2。

這些順序是用暫存腳本從 `b693c3e` 的 `online.cpp`、`game_windows.cpp`、`game_windows.hpp`、`ui_polish_windows.cpp` 依呼叫出現的先後抽出來的，和清單逐一比對過。只有一處寫法不同：原本的 `contains()` 在 `partials` 後面先問商城按鈕（`shop_enchant.icons_contain`），`shop_enchant.contains` 則在 `equip_misc` 後面。一個模組在一份清單裡只出現一次，所以 `shop_enchant` 的 `contains` adapter 寫成「視窗或按鈕」，放在 `equip_misc` 後面。`contains()` 只是純粹的「或」，沒有副作用，結果相同。

`mouse_down` 最後那步「商城按鈕，但被 `ClientApp` 視窗蓋住時不算」（`covered_by_main`）沒有放進清單，仍寫在 `GameWindows::mouse_down` 的結尾，因為它在 `GameWindows` 自己的面板和 BasicInfo 選單之後，和其他模組不在同一層。

### 11.4 主迴圈前後對照

`ClientApp::frame()` 的階段（§3）沒有變。改的是這些階段呼叫進去以後的那一層：

| 位置 | 之前 | 之後 |
| --- | --- | --- |
| `Online::update()`（`update_online` 呼叫） | 收包後約 60 行，逐一 `tick`、送 outbox、搬 notices 與其他佇列，最後更新小地圖標記 | `online.cpp:43`：`for (module : module_order().drain) { module->update(...); module->drain_outbox(*this); }`，之後仍是 `drop_link` 的判斷 |
| `Online::handle()` | 5 行 `xxx.observe(packet)` | `online.cpp:52`：一行迴圈 |
| `Online::handle_unclaimed()` | 13 個 `if (xxx.handle(packet))`，其中 3 個接手後還有處理 | `online.cpp:67`：迴圈，第一個回傳 `true` 的就結束 |
| `GameWindows::command`／`key`／`text_input`／`contains`／`mouse_down`／`mouse_up`／`mouse_move`／`wheel`／`draw_under`／`draw`，`bag_drop`、`typing()` | 各自一串手寫呼叫，`mouse_down` 裡還夾著 social／equip_misc 點擊後的處理 | 各自一個迴圈（`game_windows.cpp:68`、`:118`、`:194`、`:203`、`:214`、`:240`、`:324`、`:330`、`:340`、`:393`、`:400`，`ui_polish_windows.cpp:12`）；`GameWindows` 自己的面板（任務、寵物、設定等）照舊在迴圈前後處理 |

`online.cpp` 從 193 行降到 121 行。新增 `client_module.hpp`（121 行）、`client_modules.cpp`（865 行，大部分是 15 個 adapter 和 185 個封包 ID 的登錄）、`module_check.cpp`（273 行）。

### 11.5 測試：`ro_client --list-modules` 與 ctest `ro_module_order`

```
./build/ro_client/Release/ro_client.exe --list-modules
./build/ro_client/Release/ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt
```

和 `--list-handlers` 一樣不開視窗、不連線、不讀資源，約 0.3 秒跑完。輸出內容和檢查項目：

1. **模組清單與各階段順序**：列出 `module_order()` 實際走的清單（就是迴圈用的那份資料）。`--check` 時每個階段都要和檢查檔的 `order` 行完全相同，同一階段不能重複列同一個模組。
2. **封包登錄（`register_packets`）**：照 `claim` 順序，每個模組登錄自己的 ID。先把 `Online::dispatcher()` 的 179 個 ID 放進同一個 `PacketDispatcher<>`，再依序加入模組的 185 個 ID。
   - 模組登錄了 `Online` 分派表已經有的 ID：失敗，因為這個模組永遠收不到。目前沒有。
   - 兩個模組登錄同一個 ID：檢查檔裡要有對應的 `shared` 行，並寫明理由，否則失敗；列了但已經不再重複的也算失敗。目前有 5 個（§11.6）。
   - 有登錄 ID 卻不在 `claim` 清單裡，或在 `claim` 清單裡卻沒登錄任何 ID：失敗。
3. **探測**：每個模組各建一個沒有連線的 `Online`，對 0x0000–0xFFFF 每個 ID 各送一個 2,048 bytes 的全零封包（長度欄位填 2,048），只呼叫模組自己的 `handle()`，不經過 adapter，所以不會觸發 `apply_fx`。如果模組接手了沒登錄的 ID，就算失敗，代表登錄清單漏了。有登錄但全零封包不接手的 ID，列為 `conditional`（模組會看封包內容決定）：`0x02d9` companions、`0x0188` mail_refine、`0x0af7` ranks、`0x0ae2`／`0x0b9a` shop_enchant。反向測試：把 `family` 的 `zc_divorce` 登錄註解掉，輸出 `FAIL family takes 0x0205 but does not register it`。
4. **ZC_CONFIG 檢查**（§11.6 第 1 點；修好之後的檢查項目見 [bugfix.md](bugfix.md) §1）：把 `02d9 type=2 value=1` 照 `claim` 順序交給 adapter，記錄是誰接手、`companions` 有沒有收到；另外單獨交給一個新的 `CompanionData`。檢查檔的 `finding` 行寫的是目前的結果（`equip_misc` 接手、`companions` 沒收到、`CompanionData` 單獨時會接手）。之後修好時這幾行會不符，要連同文件一起更新。
5. 反向測試：把檢查檔的 `key` 順序調換兩個、刪掉一行 `shared`、把 `finding` 改成 `companions`，三項都報 `FAIL`。

這個 ctest 涵蓋任務要求的三件事：「模組清單順序」（第 1 點）、「沒有模組重複登錄封包」（第 2、3 點：和 `Online` 的表不重複，模組之間的重複都有列出理由），以及「事件分派順序和原本一致」（第 1 點的 `key`、`text_input`、`mouse_down` 等清單和原本的呼叫順序相同，而迴圈走的就是這份清單）。

### 11.6 發現但未修

1. **已修（`daecb88`，見 [bugfix.md](bugfix.md) §1）。** **`ZC_CONFIG`（0x02d9）type 2、3 到不了 `companions`（已用測試證明）**：`--list-modules` 的檢查實際把 `02d9 type=2 value=1` 照 `claim` 順序交出去，結果是 `equip_misc` 接手、`companions.pet_autofeed` 仍是空值；同一個封包單獨交給 `CompanionData` 時會接手，並設成開啟。原因如 §10.7 第 1 點所說：`EquipMiscData::handle` 的 `case zc_config:` 不管 type 都 `return true`（`ro_client/src/windows/equip_misc_data.cpp:133-139`）。
   - 查證：roBrowserLegacy 的 `onConfig`（`upstream/roBrowserLegacy/src/Engine/MapEngine.js:482-506`）用同一個函式依 `pkt.Config` 分派：0 裝備公開（訊息 1358／1359）、1 召喚（2978／2979）、2 寵物自動餵食（`PetInformations.setFeedConfig`，2579／2580）、3 生命體自動餵食（`HomunInformations.setFeedConfig`，3282／3283）、5 服裝。rathena 會在切換寵物自動餵食時送 type 2（`upstream/rathena/src/map/clif.cpp:8392`、`:8395`、`:8401` 的 `clif_configuration(sd, CONFIG_PET_AUTOFEED, ...)`）。所以實際玩的時候，寵物自動餵食的開關訊息和狀態都不會更新。
   - **建議修法（沒有改）**：`EquipMiscData::handle` 的 `case zc_config:` 改成只有 type 是 `config_open_equipment` 時才 `return true`，其他 type `return false`，這樣封包會繼續往下交給 `companions`。這和 `world_info` 處理 `zc_ui_open` 的做法一樣（`world_info_data.cpp:207-220`）。另一個做法是在 `claim` 清單把 `companions` 移到 `equip_misc` 前面，但 `companions` 是最後一個「其餘都給它」的模組，移動會影響其他 ID 的順序，比較不建議。修好之後，`modules_expected.txt` 的三行 `finding` 要改成 `companions`、`yes`、`takes`，`shared 0x02d9` 那行保留。type 1（召喚）和 5（服裝）兩邊都沒有處理，這是另一件事。
2. **已修（`b704d71`，見 [bugfix.md](bugfix.md) §4）。** **`extras` 的 `ZC_ACK_RANKING2`（0x0af6）case 跑不到**：`claim` 順序裡 `ranks` 在 `extras` 前面，`RankNames::handle` 只要封包 84 bytes 以上就接手（`ro_client/src/effects/rank_names.cpp:61`），而這個封包是 88 bytes（`coverage_extras.cpp` 的長度表 `{zc_ack_ranking2, 88}`）。所以 `CoverageExtras::handle` 的 `case zc_ack_ranking2:`（`coverage_extras.cpp:276` 起，直接印角色 ID 的舊版排行）是死碼。`docs/development/ro-client-features/coverage.md:511` 已註明這個封包改由 `rank_names.hpp` 處理，應該是有意取代、但沒有刪掉舊的 case。建議刪掉 `extras` 的 case 和 `RO_CLAIM(coverage, zc_ack_ranking2)`，並刪掉 `modules_expected.txt` 的 `shared 0x0af6` 那行。
3. **已修（`87c4e31`，見 [bugfix.md](bugfix.md) §2）：`contains`、`mouse_down`、`wheel` 改成 `draw` 的反向，`--list-modules` 會檢查。** **視窗模組的點擊順序和繪製順序不一致（推論，沒有實測）**：`draw` 由下到上是 world_info → graphics → mail_refine → equip_misc → shop_enchant → shops_inv → social → partials，反過來就是「上層先接點擊」：partials → social → shops_inv → shop_enchant → equip_misc → mail_refine → graphics → world_info。但 `mouse_down` 的順序是 partials → social → mail_refine → shops_inv → equip_misc → shop_enchant → world_info → graphics。所以如果郵件或精煉視窗和市場、裝備切換、商城視窗重疊，點在重疊的地方會給到畫在下面的郵件視窗；`world_info` 和 `graphics` 之間也一樣。這和 §7 第 1 點（`ClientApp` 的手推車／倉庫／背包）是同一類問題。現在兩份順序都已經是資料，要修的話，可以讓 `mouse_down`、`wheel`、`bag_drop` 直接用 `draw` 清單反過來走（`bag_drop` 現在就是照反向繪製順序），但這會改變行為，要另外決定。

除了上面三點，這一輪沒有發現其他問題。

### 11.7 沒有改成模組的部分

下列地方仍是手寫的逐一呼叫，這一輪沒有動，留給之後處理：

- **`weather_extra`（`weather_extra_hooks.hpp`）**：它的 hook 分散在四個繪製階段（`render_world.cpp:16`、`:32` 的 `enter_map`／`before_draw`，`render_effects.cpp:77` 的 `take_effects`，`render_overlays.cpp:39` 的 `after_weather`），還有 `send_typed` 的 `/weather`（`client_actions.cpp:380`）。參數都是 `ClientApp` 自己的成員（`renderer`、`weather`、`audio`），而且只有這一個模組。如果做成 `draw_world` 清單，清單裡只會有它一個，所以沒有加進介面。如果之後有第二個世界繪製 hook，再加 `before_draw_world`／`after_weather` 之類的階段。
- **`ClientApp` 裡的逐一呼叫**：`send_typed` 的順序是 `weather_extra` → `game_windows.command` → `extras.command`（`client_actions.cpp:378` 起）；背包雙擊是 mail_refine → equip_misc → shop_enchant → partials（`client_events.cpp:543-549`）；背包右鍵是 partials、equip_misc 兩個都呼叫（`client_events.cpp:257-259`）。這幾處每次呼叫前都重新呼叫 `window_context()`，而它本身會同步模組欄位（`client_actions.cpp:14` 起），所以改成一次取得 context 再走清單，不一定完全等價，這一輪沒有動。
- **繪製階段裡的消耗**（§8.2 第 4 點）：`render_windows` 的 `social.take_commands()`、`game_windows.take_replay()`、`world_info.set_hero`、`partials.set_map`（`render_windows.cpp:547-550`），以及 `render_effects` 清空 `effect_events` 等佇列，都還留在繪製階段。§8.2 建議移到繪製之前的更新階段，但這會改變時序（同一幀加進來的效果什麼時候畫），不符合「行為完全不變」，所以沒有做。
- **`--ui-test` 腳本**（`GameWindows::next_test_step`）：`open`、`click`、`type`、`enter`、`backspace`、`bag`、`rbag` 的分派仍然逐一問各模組。這是測試用的路徑，各模組的判斷條件也不一致（`knows()`、`typing()`、固定名稱），這一輪沒有統一。
- **長度表**：`add_module_lengths()` 的 `module_lengths[]`（`online_dispatch.cpp`，12 個）還是另一份清單，沒有併進 `ClientModule`。之後可以加 `register_lengths()`，讓 `ro_packet_dispatch` 和 `ro_module_order` 用同一份模組清單。
- `ClientApp` 自己的視窗（背包、倉庫、手推車、交易、隊伍等，§8.3）不是 `*_data`／`*_windows` 模組，沒有改。

### 11.8 鍵盤焦點順序（`docs/15` 第 13 行，P2）

這是已知行為，這一輪沒有改。現況是 `client_events.cpp:22-27` 的 `SDL_EVENT_TEXT_INPUT` 先問 `game_windows.typing()`，再問聊天框、數量輸入、NPC 對話；但 `:28` 起的 `SDL_EVENT_KEY_DOWN` 是聊天框優先（`:30`），然後才輪到 `game_windows.key()`（`:49`）。兩邊同時在打字時，文字和 Enter／Esc／Backspace 可能分別送到不同欄位。

`GameWindows` 內部的 `text_input` 和 `key` 清單，在會打字的模組之間相對順序一致（partials → social → mail_refine → shop_enchant → world_info），所以不一致發生在 `ClientApp` 這一層。統一介面後可以這樣修（建議，沒有做）：

1. 在 `ModuleOrder` 加一個 `focus` 清單，作為「誰擁有鍵盤焦點」的唯一順序，`typing`、`text_input`、`key` 裡和打字有關的部分都照這份清單走。
2. `ClientApp::handle_events()` 的 `TEXT_INPUT` 和 `KEY_DOWN` 先問同一個函式「現在焦點在誰身上」（聊天框、`game_windows` 的某個模組、數量輸入、NPC 對話），再把文字和按鍵都交給它。
3. 開啟有輸入欄的視窗時，明確把焦點移過去，關閉時還給前一個擁有者。驗收方式照 `docs/15` 第 13 行：先打開聊天，再點郵件、密語或數量欄位，輸入、刪除、送出都要落在同一個欄位。

### 11.9 之後怎麼加新功能

以一個假想的「foo」功能為例，它有封包資料 `FooData` 和視窗 `FooWindows`：

1. 照現有慣例寫 `foo_data.hpp/.cpp`（`handle(packet)`、`take_outbox()`、`take_notices()`）和 `foo_windows.hpp/.cpp`（`key`、`mouse_down`、`draw` 等）。
2. 在 `Online` 加成員 `FooData foo;`，在 `GameWindows` 加成員 `FooWindows foo;`。
3. 在 `client_modules.cpp` 加 `class FooModule final : public ClientModule`，只覆寫用得到的方法。例如：

   ```cpp
   class FooModule final : public ClientModule {
   public:
       std::string_view name() const override { return "foo"; }
       void register_packets(ModuleClaims& claims) const override {
           RO_CLAIM(foo, zc_foo_open); // foo_data.hpp 的 namespace foo
       }
       bool handle(Online& o, const Bytes& p, World&, Character&, const MapChange&) const override {
           return o.foo.handle(p);
       }
       void drain_outbox(Online& o) const override {
           send_outbox(o, o.foo);
           notices_to_chat(o, o.foo);
       }
       bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
           return w.foo.mouse_down(x, y, clicks, ctx);
       }
       void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
           w.foo.draw(ctx, put);
       }
   };
   ```

4. 加一個實例 `const FooModule foo_module;`，放進 `client_modules()`，再把 `"foo"` 插進 `phase_names()` 裡需要的階段。位置就是優先順序：`claim` 越前面越先拿到封包，`draw` 越後面畫在越上層，`mouse_down`、`wheel`、`contains` 必須是 `draw` 的反向（`--list-modules` 會檢查，見 [bugfix.md](bugfix.md) §2）。
5. 如果有新的封包長度，加到 `online_dispatch.cpp` 的 `module_lengths[]`。
6. 更新 `ro_client/tests/modules_expected.txt` 的 `order` 行。如果 ID 和其他模組重複，要加 `shared ID 前者 後者` 和理由；如果和 `Online` 的分派表重複，就要改成只由一邊處理。
7. 建置後跑 `ctest`，`ro_module_order` 會檢查順序、重複登錄，以及有沒有漏登錄的 ID（探測）。也可以直接跑 `ro_client --list-modules` 看完整列表。
