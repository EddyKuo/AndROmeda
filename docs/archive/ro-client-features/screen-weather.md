# screen-weather：畫面後製效果與天氣

分支 `feature/ro-client-screen-weather`。這次把 roBrowserLegacy `src/Renderer/ScreenEffectManager.js` 管的兩類東西搬進 `ro_client`：

- **畫面效果**：中毒（畫面蒙一層紫）、黑暗（只看得到畫面中央一圈）、幻覺（畫面上下顛倒）。
- **天氣**：雨、雪、櫻花、落葉、煙火、雲（八種雲）。

## 1. 對照的 roBrowserLegacy 檔案

| 效果 | 檔案 | 觸發 |
|---|---|---|
| 中毒 | `src/Renderer/Effects/PoisonEffect.js` | 狀態 `EFST_HEALTHSTATE_POISON`（883）、EffectTable 335 |
| 黑暗 | `src/Renderer/Effects/Shaders/Blind.js`、`Shaders/GLSL/Blind.fs` | 狀態 `EFST_HEALTHSTATE_BLIND`（887）、EffectTable 334 |
| 幻覺 | `src/Renderer/Effects/Shaders/VerticalFlip.js`、`GLSL/VerticalFlip.fs` | 狀態 `EFST_ILLUSION`（34） |
| 雨 | `src/Renderer/Effects/RainWeather.js`、`Shaders/RainOverlay.js`、`GLSL/RainOverlay.fs` | EffectTable 161（EF_RAIN） |
| 雪 | `src/Renderer/Effects/SnowWeather.js` | EffectTable 162（EF_SNOW） |
| 櫻花、落葉 | `src/Renderer/Effects/SakuraWeatherEffect.js` | EffectTable 163（EF_SAKURA）、333（EF_MAPLE） |
| 煙火 | `src/Renderer/Effects/PokJukWeatherEffect.js` | EffectTable 297（EF_POKJUK） |
| 雲 | `src/Renderer/Effects/CloudWeatherEffect.js` | EffectTable 229、230、233、515、516、592、697、698（EF_CLOUD～EF_CLOUD8） |
| 地圖自帶的天氣 | `src/DB/Effects/WeatherEffect.js` 的 `Weather.effects` | 進入 xmas（雪）、comodo（煙火）、einbroch（雲 233）時 |

EffectTable 列都在 `src/DB/Effects/EffectTable.js`：161 在第 4134 行、162 在 4144、163 在 4155、229 在 5373、230 在 5384、233 在 5422、297 在 6442、333 在 8094、334 在 8105、335 在 8119、515 在 11156、516 在 11167、592 在 11746、697 在 12750、698 在 12761。

roBrowserLegacy 的觸發路徑：

- 狀態：`src/UI/Components/StatusIcons/StatusIcons.js` 顯示狀態圖示時呼叫 `ScreenEffectManager.parseStatus`（第 153 行），拿掉圖示時呼叫 `cleanStatusEffect`（第 244 行）。只看自己的狀態。
- 天氣：伺服器送 `ZC_NOTIFY_EFFECT2`（`0x01f3`）特效編號，EffectTable 的 FUNC 列呼叫各天氣類別的 `startOrRestart`。
- 地圖自帶的天氣：`src/Renderer/MapRenderer.js` 載入地圖時呼叫 `ScreenEffectManager.init`（第 630 行）與 `startMapflagEffect`（第 644 行）。

### 1.1 伺服器端（rathena）

- GM 天氣指令 `@snow`、`@clouds`、`@clouds2`、`@fog`、`@fireworks`、`@sakura`、`@leaves` 只切換地圖旗標，再呼叫 `clif_weather`（`upstream/rathena/src/map/atcommand.cpp` 第 7249 行起）。`clif_weather` 對地圖上每個玩家呼叫 `clif_weather_check`，依旗標送特效：雪 EF_SNOW、clouds EF_CLOUD3、clouds2 EF_CLOUD5、fog EF_CLOUD4、fireworks 送 EF_POKJUK、EF_THROWITEM2、EF_POKJUK_SOUND 三個、sakura EF_SAKURA、leaves EF_MAPLE（`upstream/rathena/src/map/clif.cpp` 第 1587～1634 行）。玩家進入地圖時也會呼叫 `clif_weather_check`。
- 關掉天氣時伺服器不送任何東西。`@clearweather` 的訊息就寫「Weather effects will dispell on warp/refresh」（`atcommand.cpp` 第 7380 行起），所以畫面上的天氣要換地圖後才會消失。
- `@rain` 在 rathena 被註解掉了（`atcommand.cpp` 第 7231～7244 行），雨只能用 `--effect-test 161` 看。
- EF_THROWITEM2（299）與 EF_POKJUK_SOUND（301）在 roBrowserLegacy 的 EffectTable 是註解掉的空列（第 6475、6484 行），所以不播。
- rathena 的 `SC_POISON`（4）、`SC_BLIND`（8）沒有狀態圖示，只會設 opt2 的 Poison／Blind 位元，透過 `ZC_STATE_CHANGE` 的 health state 送出（`upstream/rathena/db/re/status.yml` 第 170、240 行；`upstream/rathena/src/map/status.hpp` 的 `OPT2_POISON` 0x1、`OPT2_BLIND` 0x10）。`upstream/rathena/src/map/clif.cpp` 也沒有地方送 `EFST_HEALTHSTATE_*`。所以只照 roBrowserLegacy 看狀態圖示的話，連 rathena 時中毒和黑暗永遠不會出現。本專案另外加上「自己的 health state 有 0x1 就中毒、有 0x10 就黑暗」，這是本專案的決定，不是照 roBrowserLegacy。幻覺 `SC_HALLUCINATION`（52）有圖示 `EFST_ILLUSION`（`status.yml` 第 674 行），所以照狀態圖示即可。

## 2. 實作位置

- `ro_client/src/effects/screen_effects.hpp`／`.cpp`（新檔）：`ScreenEffects`。
  - 三個效果都在場景畫完、介面畫上去之前補一層全畫面的四邊形。`Blind.fs` 和 `RainOverlay.fs` 做的都是 `mix(畫面, 顏色, alpha)`，跟用 alpha 混一張單色四邊形結果相同，所以不需要像 `PostProcess.js` 那樣把場景先畫進另一個 framebuffer。幻覺用 `glCopyTexSubImage2D` 把目前畫面複製成貼圖，再上下顛倒畫回去。
  - 順序照 `MapRenderer.js` 第 587～590 行註冊 PostProcess 的順序：先中毒（中毒是在 3D 場景裡畫的），再幻覺、雨的色層、黑暗。
  - FUNC 334／335 打開的效果會一直保留，直到對應的狀態結束或換地圖（`StatusIcons.js` 拿掉圖示時呼叫 `cleanStatusEffect`）。換地圖就清掉是推論，對應 `StatusIcons.clean` 呼叫 `ScreenEffectManager.clean`。
- `ro_client/src/weather/weather.hpp`／`.cpp`（新檔）：`Weather`。
  - 每種天氣同時只有一個，`start` 對應 `startOrRestart`：已經在下的天氣不會重來，正在淡出的會恢復。櫻花和落葉共用一個，換種類才重建。雲也只有一個，已經有雲時再收到別種雲不會換（照 JS）。
  - 換地圖（地圖名稱改變）時清掉全部天氣，對應各類別的 `_mapName` 檢查；再依 `WeatherEffect.js` 的表啟動 xmas、comodo、einbroch 的天氣。
  - 粒子在 CPU 算好眼睛座標，用自己的小 shader 依貼圖分批畫。精靈圖（雪、櫻花、落葉）用 `ro::rasterize` 把 ACT 第 0 個動作的每一格畫成一張圖，用 `MapRenderer::add_texture` 交給地圖繪製器管理。雨滴、水花、水窪、煙火火花的貼圖照 JS 在程式裡產生。
- `ro_client/src/app/main.cpp` 的接點（約 45 行）：
  - include 兩個標頭，宣告 `Weather weather{files}` 與 `ScreenEffects screen_effects`。
  - 效果事件處理：`row.func` 是 `Weather` 就呼叫 `weather.start(row.func_arg, 效果 ID, now)`；是 `Blind`／`Poison` 就呼叫 `screen_effects.start`。處理事件前先呼叫兩者的 `enter_map(world.name)`，免得新地圖剛送來的天氣被換地圖的清除動作清掉。
  - 效果畫完、名字與血條之前的一段：畫天氣（水窪再畫其他）；用 `online->statuses`（883、887、34）和 `online->self_state.health_state`（0x1、0x10）更新畫面效果；最後 `screen_effects.draw`。`--trace` 時每 120 幀印一行 `weather: ...`（各天氣的粒子數，煙火印 wait／rise／burst 與火花數）。
- `tools/datagen/build_appearance.py` 的 `func_rows`：`XxxWeather(Effect).startOrRestart(` 寫成 `{type: "FUNC", func: "Weather", arg: "Rain|Snow|Sakura|PokJuk|Cloud"}`；`Blind.setActive(true)`／`Poison.setActive(true)` 寫成 `{func: "Blind"}`／`{func: "Poison"}`。重新產生的 `build/appearance_db.json` 中，上面 15 個效果都有這些列，334 另外保留原本的 `_blind` 音效列。
- `ro_client/CMakeLists.txt`：加入四個新檔。

## 3. 數值

單位換算：roBrowserLegacy 的天氣以格為單位（x、地圖 y、高度往上），本專案是世界座標（一格 5 單位，Y 往上，Z 往北）。`SpriteRenderer.js` 的大小是精靈像素，`xSize` 5 時一像素是 1/35 格（第 96～99 行）。roBrowserLegacy 的鏡頭距離是 `zoom / 2` 格（`src/Renderer/Camera.js` 第 538 行 `translateZ((altitudeFrom - zoom) / 2)`，`altitudeFrom` 是 0），所以本專案用 `camera.distance / 2.5` 當作 `Camera.zoomFinal`（推論）。時間用 ms（`SDL_GetTicks`）。

- **中毒**：顏色 (0.5, 0, 0.5)、alpha 0.15。JS 是在角色位置畫一張 4000 像素（114 格）、關掉深度測試的看板，正常鏡頭下會蓋滿畫面，這裡直接畫全畫面。
- **黑暗**：`uv = (畫面座標 - 0.5) × (寬/高, 1)`，`mask = smoothstep(r, r + f, |uv|)`，r = 0.2 + (63 - zoom)/1000，f = 0.5 + (63 - zoom)/1000，畫面變成 `mix(原色, 黑, mask)`；mask ≤ 0.01 不改。圓心是畫面中央，不是角色。
- **幻覺**：整張畫面上下顛倒。
- **雪**（`SnowWeather.js`）：每 25 ms 一個 tick，每 tick 在角色 60 格內隨機產生 2 片，高度離地 18～22 格，每 tick 落 0.1 格，活 320 tick；前 10 tick 淡入，最後 1/5 淡出；大小 ×(0.5～0.8)；圖是 `data/sprite/이팩트/ef_snow` 的第 0 動作，依動作間隔換格。不做深度測試，所以雪片會畫在所有東西前面。
- **雨**（`RainWeather.js`）：每 tick 10 滴，最多 1100 滴，角色 70 格內，高度 22～42 格。三層：權重 0.55／0.30／0.15，速度每 tick 0.35～0.55／0.55～0.85／0.85～1.25 格，寬 1.0～1.8／1.6～2.6／2.3～3.4 像素，長 22～36／36～55／55～78 像素，alpha 0.12／0.22／0.35，亮度 0.45～0.65／0.65～0.85／0.8～1.0；顏色 (0.6, 0.72, 1.0) × 亮度。風照 `computeGlobalWind`，以畫面右方和畫面深處為基準換成地圖方向，雨滴在上風處產生。雨滴沿畫面上的移動方向傾斜（`computeDropTilt`，另加 ±2 度）。落地時有 alpha × 0.6 的機率產生水花（220 ms，10～18 像素，從 0.6 倍長到 1.4 倍，顏色 (0.75, 0.8, 0.9)、alpha 0.8 遞減，最多 300 個），也會長出或擴大水窪（`updatePuddle`：最多 20 個，初始 20 像素、alpha 0.12，每滴 +1.5 像素、alpha +0.02（上限 0.45），一段時間沒雨就變淡縮小）。畫面色層 (0.35, 0.37, 0.9)、alpha 0.15。每 6～25 秒閃電一次（40% 機率連閃兩次），色層在 40 ms 內變成 alpha 0.6 的白色，350 ms 內退回。
- **櫻花、落葉**（`SakuraWeatherEffect.js`）：每 150 ms 一片，角色 70 格內，高度 32～42 格，活 600 tick（15 秒），前 20 tick 淡入，最後 1/5 淡出。落速：櫻花每 tick (0.2～0.4) × 0.5 格，落葉 (0.06～0.18) × 0.5 格。左右擺動照 `updateSwayAngle`（每幀角度 +3 或 -2，到目標後換新目標），位移 = 係數 × sin(角度) × 0.1 × (經過時間 / 25 ms)，係數櫻花 (0.24, 0.3)、落葉 (0.12, 0.15)。圖是 `sakura01`、`단풍`。櫻花的 alpha 只有淡入淡出時乘 0.5，中間是 1（照 JS）。
- **煙火**（`PokJukWeatherEffect.js`）：開始時在角色 ±10 格內放 1～3 支，每 16 ms 走一步。每支先等 600～1000 步（第 n 支再多等 100n 步），再以每步 0.04 格往上，從高度進度 30% 起往左或右彎；比起點高 8 格時爆開：先 30 顆火藥，之後 1 秒內每 50 ms 一波 15 顆彩色加 60 顆火藥。火花速度：火藥 0.02～0.06、彩色 0.08～0.15 格／步，每步重力 -0.003，alpha 每步減 6（火藥）或 3（彩色）。顏色：藍 (100, 160, 255)、紅 (255, 100, 100)、綠 (100, 255, 100)、黃 (255, 255, 130)、粉紅 (255, 130, 255)，火藥白色。每顆 6 像素，用程式產生的 6×6 放射漸層，加法混色，不做深度測試。火花全滅且超過 1 秒後，這支重新開始（又要等 600～1000 步）。
- **雲**（`CloudWeatherEffect.js` 的 `PROFILE_MAP`）：

  | 效果 | 數量 | 疊在最上層 | 速度 | 範圍（格） | zIndex | 顏色 (r, g, b, a) |
  |---|---|---|---|---|---|---|
  | 229 EF_CLOUD | 40 | 是 | 0.05 | 35 | -125 | (1, 1, 1, 0.18) |
  | 230 EF_CLOUD2 | 60 | 否 | 0.05 | 35 | 40 | (1, 1, 1, 0.58) |
  | 233 EF_CLOUD3 | 40 | 是 | 0.015 | 45 | 1 | (0.47, 0.43, 0.39, 0.78) |
  | 515 EF_CLOUD4 | 80 | 否 | 0.05 | 35 | -125 | (1, 1, 1, 0.58) |
  | 516 EF_CLOUD5 | 80 | 否 | 0.2 | 50 | 40 | (0.88, 0.83, 0.76, 0.7) |
  | 592 EF_CLOUD6 | 80 | 否 | 0.035 | 35 | 40 | (1, 1, 1, 0.58) |
  | 697 EF_CLOUD7 | 80 | 否 | 0.05 | 35 | 40 | (0.2, 0.31, 0.63, 0.55) |
  | 698 EF_CLOUD8 | 80 | 否 | 0.05 | 35 | 40 | (1, 0.55, 0.2, 0.62) |

  每朵 1000 像素（約 28.6 格），高度固定 -10 格（地面底下），每 25 ms 沿隨機方向移動速度 × (±1)；1 秒淡入、活 6 秒（第一輪隨機 0～8 秒）、2 秒淡出後在角色附近重生。233 用 `data/texture/effect/fog1～3.tga`，其他用 `cloud4`、`cloud1`、`cloud2`；JS 用 `(random × (3 - 1)) | 0` 挑圖，所以只會用到前兩張（照抄）。「疊在最上層」的不做深度測試（像一層霧）；其他的做深度測試，所以只有地圖底下沒有地面的地方（例如飛空艇地圖）看得到。zIndex 照 SpriteRenderer 換成 clip 空間深度偏移 zIndex × 0.01 / zoom。

## 4. 怎麼測

畫面效果和天氣都可以用 `--effect-test` 只在自己的 client 上看，不影響伺服器：

```
cd <worktree>   # 這個分支的 worktree；合併後在主 checkout
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester2 --password tester --char Tester2 \
  --mute --no-bgm --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --effect-test 162 --screenshot out.bmp --screenshot-frame 900 --trace
```

`--trace` 會印 `effect 162: Weather Snow`，之後定期印 `weather: snow 570` 之類的粒子數。可用的 ID：161 雨、162 雪、163 櫻花、333 落葉、297 煙火、229／230／233／515／516／592／697／698 雲、334 黑暗、335 中毒。

用狀態測（GM 99）：`--chat-test "@scstart 8 15000"`（SC_BLIND）、`"@scstart 4 15000"`（SC_POISON）、`"@scstart 52 15000"`（SC_HALLUCINATION）。

用伺服器的天氣指令測（GM 99，會影響整張地圖，要到沒有其他測試角色的地圖）：`--chat-test "@warp prt_fild01 100 100||@snow"`，之後再登入同一張地圖時伺服器會在進場時再送一次天氣。測完 `@clearweather`，再 `@warp prontera 158 191`。

注意：`--screenshot-frame` 是幀數，這台機器的幀率在 120 到 500 多 FPS 之間變動，所以同樣的幀數對應的秒數不固定。煙火每支要先等 10～16 秒才發射，截圖常常剛好錯過。

## 5. 實測結果（2026-12-05，Tester2）

截圖都是 1280×800，結果由人工看圖確認。

- `--effect-test`（普隆德拉 158,191，不用 GM）：
  - 162：整個畫面都有白色雪片，trace `snow 192`（在 prt_fild01 用 `@snow` 時，trace 從 170、368 增加到 570）。
  - 161：畫面整體偏藍；雨滴很細（1～3 像素寬、alpha 0.12～0.35），在淺色石板上幾乎看不見。和沒有效果的截圖相減再放大 6 倍，看得到斜斜的細線。trace `rain 582/9/20`（雨滴／水花／水窪）。
  - 163：白色花瓣；333：橘色楓葉。
  - 229：整個畫面蒙上一層白霧；233：一層淡淡的棕色；516：看不出差異（雲在地面底下，被地面擋住，符合預期）。
  - 335：畫面整體偏紫。334：畫面中央一圈看得到，往外漸漸全黑；名字、血條和介面不受影響（它們在畫面效果之後才畫）。
  - 297：在淺色石板上只看到一個上升中的小白點。
- 狀態（暫時把 group 設成 99）：
  - `@scstart 8 15000`：收到 `state 2000001 ... health 16`，截圖和 334 一樣中央以外全黑。
  - `@scstart 4 15000`：health 17（上一輪的黑暗剛好還沒結束），截圖時已經只剩中毒，畫面偏紫，角色本身也變紫（既有的 `tint_of`）。
  - `@scstart 52 15000`：收到 `status 34 on 15000 ms`，截圖整張上下顛倒（噴水池跑到下面），名字和介面維持正向。
- 天氣指令（prt_fild01 100,100，當時其他測試角色都在 prontera）：
  - `@warp prt_fild01 100 100||@snow`：收到 `0x01f3` 效果 162，聊天框出現「It has started to snow.」，草地上滿滿的雪片。
  - 下一次登入：進場時收到效果 162（伺服器的 `clif_weather_check`），雪又開始下；接著 `@snow` 關掉、`@leaves` 打開：雪繼續下（伺服器關天氣時不送任何東西），另外多了楓葉。
  - `@leaves||@fireworks`：收到 297、299、301，只有 297 有效果列，trace `fireworks 1`。
  - `@fireworks||@clouds`：收到 233，截圖上整片草地蒙上棕色的霧。`@clouds||@sakura`：櫻花加上前一輪留下的霧。
  - `@sakura||@clouds2||@fog`：收到 516、515。雲已經存在（516），所以 515 不會換掉它（照 JS 的單一實例）。
  - 煙火的實際畫面：為了不用等 10～16 秒，暫時把等待步數改成 30、重新建置（測完已改回原值並重建），再用伺服器的 `@fireworks` 觸發。trace 依序出現 `wait`、`rise`、`burst(525)`，截圖上角色右下方有一團白色和黃綠色的火花。另外發現：`--effect-test 297` 在剛登入、角色位置還沒設定時就觸發，煙火出現在 197,203 格附近（角色在 100,100），所以 `--effect-test` 看不到煙火；原因是角色位置還沒設定，這點是推論。伺服器送的就沒有這個問題。
  - 收尾：`@clearweather`、`@warp prontera 158 191`。之後在 prt_fild01 登入沒有收到任何天氣效果。
- 資料庫還原：`login.group_id` 0；`char` 的 class 0、prontera 158,191、hp 42（中毒時掉到 12）、sp 11、base_level 1、base_exp 0、zeny 0、option 0；`sc_data` 刪掉 `@scstart` 留下的列，現在 0 列；inventory、skill、hotkey 仍是 0 列。
- `ctest`：12/12 通過。

沒有跟官方 client 或 roBrowserLegacy 的實際畫面比對過大小和顏色。

## 6. 和 roBrowserLegacy 的差異（含推論）

- PostProcess：JS 先把整個場景畫進 framebuffer 再做後製；這裡直接在畫面上混色，數學上相同。JS 的 `Blind` 和 `VerticalFlip` 也會作用在 3D 場景裡的所有東西，本專案的名字、血條是在畫面效果之後才畫，所以幻覺時文字不會倒過來、黑暗時名字仍看得到（roBrowserLegacy 的名字是 HTML，同樣不受影響，推論）。
- 中毒的 4000 像素看板改成全畫面四邊形。
- 黑暗的鏡頭 zoom：`camera.distance / 2.5` 是由 `Camera.js` 換算的推論。
- 水花的角度：JS 寫 `angle: drop.angle * 0.2`，但雨滴沒有 `angle` 欄位，結果是 NaN；`SpriteRenderer` 的 `if (_angle)` 把 NaN 當成 0，所以實際不旋轉。這裡直接用 0。
- 雨滴的傾斜：照 JS 的意圖讓雨滴沿畫面上的移動方向傾斜。雨滴貼圖哪一端在上，JS 依 WebGL 貼圖座標決定，這裡讓透明的一端朝上，看起來像拖尾（推論）。
- 水窪：JS 用自己的 shader 做漣漪、菲涅耳反光和霧；這裡只畫貼圖 × alpha，並做深度測試。
- 櫻花、落葉的擺動角度照 JS 每「幀」更新，所以擺動速度會隨幀率改變（JS 也一樣）。
- 雲的 zIndex 深度偏移照抄 clip 空間的數字；兩邊的投影近遠平面不同，偏移的實際效果不一定相同。
- 天氣的 tick 用 `SDL_GetTicks` 的 ms 計算。卡頓後補產生粒子時設了上限：雪只補一個粒子壽命內的 tick，雨最多補 80 tick，免得一次產生太多。超出上限的粒子就算照 JS 產生，也會因為壽命到了或已經落地馬上被移除，所以結果相同。

## 7. 還沒做的部分

- **Sky.js**：`WeatherEffect.js` 的 `Weather.sky`（airplane、yuno 等地圖的天空底色與雲）。要改地圖的清除顏色，屬於地圖繪製，這次不做。
- **閃電圖**：`RainLightning.js` 在畫布上畫分岔閃電再疊上畫面。這次只做閃電時色層變白，沒有畫閃電本身。
- **雨聲、雷聲、煙火聲**：`RainWeather.js` 用 Web Audio 即時合成雨聲和雷聲；煙火發射時播 `effect/폭죽.wav`。音效不在這次範圍。
- **`/weather` 指令**：`src/Controls/ProcessCommand.js` 有 client 端的 `/weather snow|rain|...|off`，沒做。`Weather::stop` 已寫好（照各類別的 `stop`），但目前沒有呼叫的地方。
- **夜晚**：`ScreenEffectManager.setNight` 改地圖光源，不在這次範圍。
- **`--effect-test 297`**：上面提到，登入後馬上觸發時位置不對；要改 `--effect-test` 等角色就位後再觸發，這次沒動既有的測試選項。
