# weather-extra：閃電、水窪、天空、夜晚、/weather 與天氣音效

分支 `feature/ro-client-weather-extra`。補上 `screen-weather.md` §7 列為「還沒做」的項目：

1. 雨的**閃電圖**與**水窪波紋／倒影**。
2. **天空顏色與雲**（`Sky.js`），以及 roBrowserLegacy 的**夜晚**效果。
3. client 端的 **`/weather` 指令**。
4. **雨聲、雷聲、煙火聲**。

## 1. 對照的 roBrowserLegacy 檔案

| 項目 | 檔案（`upstream/roBrowserLegacy/` 底下） | 重點 |
|---|---|---|
| 閃電圖 | `src/Renderer/Effects/RainWeather.js` `ensureLightningTexture`（第 244 行起）、`src/Renderer/Effects/Shaders/RainLightning.js`、`Shaders/GLSL/RainLightning.fs` | 每次打雷重畫一張 1024×512 畫布（第 861 行 `ensureLightningTexture(gl, true)`），PostProcess 疊加 `scene + bolt.rgb * bolt.a * 閃光 alpha` |
| 閃光強度 | `RainWeather.js` 第 853～916 行 | 上一輪已做色層；這次把同一個 `flashAlpha` 交給閃電（第 912 行 `RainLightning.setLightning`） |
| 水窪 | `RainWeather.js` `renderPuddles`（第 1058 行起）、`src/Renderer/Effects/RainWeather.vs`、`RainWeather.fs` | 自己的 shader：漣漪扭曲貼圖、菲涅耳、天空反光、波峰高光、霧 |
| PostProcess 順序 | `src/Renderer/MapRenderer.js` 第 587～590 行 | VerticalFlip → RainOverlay → RainLightning → Blind |
| 天空 | `src/Renderer/Effects/Sky.js`、`src/DB/Effects/WeatherEffect.js` 第 17～31 行（`Weather.sky`） | 呼叫點：`MapRenderer.js` 第 627 行 `Sky.init`、第 643 行 `Sky.setUpCloudData`、第 376 行 `Sky.render`（地面之後、模型之前） |
| 夜晚 | `src/Renderer/ScreenEffectManager.js` 第 240 行起 `setNight`；呼叫點 `src/Engine/MapEngine/Entity.js` 第 2133～2134 行 | 自己的 `EFST_SOULLINK`（149）或 `EFST_SKE`（160）開關時呼叫 |
| `/weather` | `src/Controls/ProcessCommand.js` 第 932～1037 行 | 只在 `Configs.get('development')` 時註冊 |
| 雨聲、雷聲 | `RainWeather.js` `initRainSound`（第 530 行）、`triggerRainDropSound`（第 613 行）、`triggerThunderSound`（第 664 行） | **不是 WAV 檔**：用 Web Audio API 即時合成 |
| 煙火聲 | `src/Renderer/Effects/PokJukWeatherEffect.js` 第 166 行 | `Sound.play('effect/폭죽.wav')`（原始碼寫成 CP949 位元組），每支煙火 `process` 走到 1 時播一次 |

### 1.1 夜晚：roBrowserLegacy 有什麼、沒有什麼

- roBrowserLegacy 搜尋 `night`／`Night` 後，和畫面有關的只有 `ScreenEffectManager.setNight`。`src/DB/Effects/EffectTable.js` 第 11119 行的 EF_NIGHT（511）是註解掉的空列；第 12752 行的 EF_CLOUD7 註解寫「Night Clouds」，但那只是雲的顏色。它沒有依時間自動切換的日夜循環。
- `setNight` 每 8 ms 讓 `MapRenderer.diffuse`（地圖 diffuse 光的複本）的紅、綠各往 0.5 走 0.005（夜）或走回地圖原值（日），再算 `light.env = 1 - (1 - diffuse) * (1 - ambient)`。藍色不動，所以畫面偏藍。`light.env` 只有 `Ground.fs`、`Models.fs`、`AnimatedModels.fs` 會乘（`src/Renderer/Map/Ground.fs` 第 46 行等），角色精靈不受影響。
- rathena 端：日夜系統由 `night_flag` 和地圖旗標 `MF_NIGHTENABLED` 決定，晚上送 `EFST_SKE`（`upstream/rathena/src/map/pc.cpp` 第 13045～13048 行、`upstream/rathena/src/map/clif.cpp` `clif_parse_LoadEndAck` 內第 10944～10947 行與第 11055～11068 行）。本機伺服器的 `upstream/rathena/conf/battle/misc.conf` 第 70、75 行 `day_duration`、`night_duration` 都是 0，等於關閉，所以實測改用帶 `EFST_SOULLINK` 圖示的狀態。
- `SC_SKE`（222）在 `upstream/rathena/db/re/status.yml` 第 2425 行起沒有 `Icon`，不會送 `EFST_SKE`。`SC_SPIRIT`（184，Icon `EFST_SOULLINK`）需要 val2 帶技能 ID，`@scstart 184` 會讓伺服器印出「Unknown skill id 0 for SC_SPIRIT」（`upstream/rathena/src/map/status.cpp` 第 10641 行）。`SC_MIRACLE`（227，第 2472 行起，Icon `EFST_SOULLINK`）可以直接開，實測用它。

## 2. 實作位置

新檔（都在 `ro_client/src/`）：

- `rain_lightning.hpp/.cpp`：`RainLightning`。`rasterize` 照 `ensureLightningTexture` 的中點位移遞迴產生線段（起點在上方 5～15%、左右 20～80%；2～4 條主幹，每條 3～5 段；位移小於 4 時畫線；位移大於 12 時 28% 機率分岔），在 CPU 上畫成 1024×512 的預乘 RGBA：白色線條依距離反鋸齒，加上 `#80bfff` 光暈（`shadowBlur` 18，換成 σ 9 的高斯模糊，用三次 box blur 近似）。`draw` 是全畫面加法混色，`texture.rgb * alpha`，維持畫面的 alpha。
- `rain_puddles.hpp/.cpp`：`RainPuddles`，逐行移植 `RainWeather.vs/.fs`（波紋 `sin(dist*20 - t*2.2)`、`sin(dist*12 + t*1.4 + x*0.5)`，UV 扭曲 0.035，天空色 (0.88, 0.92, 1.0)，`reflectFactor = (wave^2.5 * 0.45 + fresnel * 0.5) * 0.8`，高光 `wave^8 * 0.55 + fresnel * 0.1`，霧用既有的 `fog_glsl`），深度測試、不寫深度、clip z 減 0.01。
- `sky.hpp/.cpp`：`Sky`。12 張地圖的天空色與雲色照 `Weather.sky`；表上的地圖畫 150 朵雲（`cloud1`～`cloud7.tga`，500 像素，離地 -10 格，角色 35 格內，每 25 ms 漂移 ±0.01 格，淡入 1 秒、活 6 秒、淡出 2 秒，第一輪死亡時間隨機 0～8 秒、出生往前 2 秒，依貼圖排序），深度測試、不寫深度；不在表上的地圖清成黑色、沒有雲。
- `night.hpp/.cpp`：`Night`，照 `setNight` 的 8 ms／0.005 步進與 `light.env` 公式。
- `weather_sound.hpp/.cpp`：`WeatherSound`，把 Web Audio 的節點換成 C++ 合成，推進一條 44100 Hz 單聲道 float 的 SDL audio stream（綁在 `Audio::device()`，保持約 100 ms 的佇列）：
  - 雨聲：4 秒粉紅雜訊（Paul Kellet 濾波係數照抄，×0.11，前 0.1 秒和尾端交叉淡化）循環 → peaking 2800 Hz、Q 1.2、+6 dB → lowpass 2200 Hz、Q 1，頻率被 0.18 Hz、±350 Hz 的 LFO 推動 → 增益 0.5 秒內從 0 線性升到 `RAIN_VOLUME` 0.03 × 音量 0.5。
  - 雨滴：20 ms 白雜訊，bandpass 1200～1800 Hz、Q 6，增益從 min(0.15, 0.03×2.5)×0.5 在 18 ms 內指數降到 0.0001。水花產生時 25% 機率播一次。
  - 雷聲：在閃光後延遲 `clamp(距離 × 35, 50, 4000)` ms（距離 15～55 格），3 秒雜訊 × `exp(-t/0.8 s)`，lowpass `max(80, 350 - 3×距離)` Hz、Q 1（節點預設值），增益 `0.9 × max(0.15, 1 - 距離/70) × 0.5` 在 2.5 秒內指數降到 0.005×0.5。
  - **2026-12-06 改成播遊戲音檔**：上面的合成雷聲是 185～305 Hz 的低頻雜訊，約 -36～-48 dBFS，使用者用一般喇叭聽不到。使用者試聽 4 個 twRO 音檔後選了 `data/wav/effect/ef_thunderstorm.wav`（roBrowserLegacy `EffectTable.js` 第 12264 行是技能雷暴的音效）。現在保留 roBrowser 的時序（延遲 `clamp(距離 × 35, 50, 4000)` ms）和距離係數 `max(0.15, 1 - 距離/70)` 當音量，用 `Audio::play` 播這個檔（`ro_client/src/weather/weather_extra_hooks.cpp` `after_weather`、`weather_sound.cpp` `take_thunders`），和 roBrowser 不同。trace：`weather sound effect/ef_thunderstorm.wav volume 0.42`。
  - 雨的 instance 結束時（`free()` 關掉 AudioContext），雨聲、尚未播完的雨滴與還在等待的雷聲一起停。
- `weather_command.hpp/.cpp`：`parse_weather_command`，照 ProcessCommand.js 的模式與回覆字串（`snow`／`on` 162、`rain` 161、`sakura` 163、`leaves` 333、`fireworks` 297、`cloud` 229、`cloud2` 230、`off`／`stop`／`clear`、`help`、不認得的模式）。
- `weather_extra_hooks.hpp/.cpp`：`WeatherExtra`，把上面幾項包成 main.cpp 要呼叫的幾個函式。
- `ro_client/tests/weather_extra_test.cpp`：CTest `ro_weather_extra_test`，檢查 `/weather` 解析，以及閃電畫布的尺寸、預乘色、下方 40 像素沒有東西（主幹不會低於半高）。給一個檔名參數時會輸出一張 PPM。

既有檔案的改動：

- `weather.hpp/.cpp`：`Frame` 多一個 `fog`；打雷時呼叫 `RainLightning::strike`、送出雷聲事件；`lightning_alpha()` 和 `draw_lightning()`；雨開始／結束、雨滴、煙火發射時記錄聲音事件，main 用 `take_sounds()` 取走；`draw_ground` 改用 `RainPuddles`（水窪的蒸發計算不變）；`describe()` 多印 `strikes N` 和閃光中的 `flash α (N segments)`。
- `screen_effects.hpp/.cpp`：`draw` 多一個 `after_overlay` 回呼，在雨的色層之後、Blind 之前執行，用來畫閃電。
- `map_renderer.hpp`：加 `light_diffuse()`、`light_ambient()`、`set_light_env()` 三個 inline 函式（夜晚用），`map_renderer.cpp` 沒改。
- `main.cpp`（約 30 行接點）：include 與宣告 `WeatherExtra weather_extra{audio.device()}`；`send_typed` 開頭處理 `/weather`（回覆加進聊天框，不送伺服器）；`/weather` 要求的效果 ID 放進 `effect_events`，以自己為 owner，等同 `EffectManager.spam`；`glClearColor` 改用 `Sky` 的顏色；地形繪製前呼叫 `before_draw`（夜晚），地形之後畫天空雲；天氣 `Frame` 傳入霧；`screen_effects.draw` 傳入閃電回呼；之後呼叫 `after_weather` 播聲音；`--trace` 的 `weather:` 行多印天空雲數、夜晚 diffuse、雨滴與雷聲次數。
- `ro_client/CMakeLists.txt`：用另一行 `target_sources` 加新檔，另加測試目標。

沒有新增命令列選項。

## 3. 和 roBrowserLegacy 的差異（含推論）

- **閃電光暈**：canvas 是每一筆線各自帶陰影再疊上去；這裡把所有線條的覆蓋率合起來模糊一次。`shadowBlur` 換算成 σ = shadowBlur / 2 是依 HTML canvas 規格（推論：這次沒能上網確認，見 §7）。線端用圓頭，canvas 預設是平頭（butt）。產生一張約 50 ms（20 張 1 秒），每次打雷會有一次小停頓；JS 也是每次打雷重畫 canvas。
- **水窪的 `uCameraPos`**：JS 傳的是 `Camera.position`，也就是跟隨對象的格座標 x、y 取負，加上高度（`src/Renderer/Camera.js` 第 280～282 行），不是眼睛位置。所以 `dot(viewDir, (0,1,0))` 幾乎是 0、菲涅耳接近 1，水窪顏色被拉向淡淡的天空色。這裡照抄這個算法。雨滴座標已經含 JS 的 +0.5 格（由角色的世界座標換算），所以 shader 不再加 0.5。
- **天空雲的繪製順序**：JS 在地面之後、模型之前畫；這裡在 `MapRenderer::draw`（地面加模型）之後畫，以免改動 `map_renderer.cpp`。雲不寫深度又做深度測試，所以只在模型的半透明部分可能有差。
- **清除顏色**：以前遊戲畫面固定清成天藍色 (0.45, 0.6, 0.8)；現在照 Sky.js，不在表上的地圖清成黑色。登入、選角畫面沒動。
- **夜晚與換地圖**：JS 換地圖時 `MapRenderer.diffuse` 重設為日光，直到狀態再變才會呼叫 `setNight`；這裡相同。JS 裡上一次 `setNight` 的 interval 若還沒跑完，會繼續推新地圖的複本，這點沒有移植。rathena 的日夜系統在換地圖後仍是夜晚時不再送 `EFST_SKE`（`clif.cpp` 第 11055～11068 行），所以兩邊換地圖後都會顯示成白天。
- **雨聲**：JS 換地圖時直接把 `_instance` 設成 `null`，沒有呼叫 `free()`（`RainWeather.js` `startOrRestart`、`renderAll`），AudioContext 不會關，雨聲會一直響。這裡換地圖時一律停掉雨聲，是本專案的決定。
- **聲音取樣率**：Web Audio 用 AudioContext 的取樣率；這裡固定 44100 Hz。BiquadFilter 係數照 Web Audio 規格的 Audio EQ Cookbook 公式：lowpass 的 Q 以 dB 計，bandpass、peaking 的 Q 是線性值（推論：依規格的記憶寫成，這次沒能上網確認，見 §7）。LFO 每 32 個取樣重算一次濾波係數，Web Audio 是每個取樣都隨 AudioParam 變。
- **`/weather`**：JS 只在 development 設定下註冊；這裡一律可用，而且只在自己的 client 生效，不送伺服器。`off` 照各類別的 `stop()` 淡出（雲 2 秒、其他 25 秒，煙火立刻停）。

## 4. 怎麼測

```
cd <worktree>
# 天空（離線）
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --map airplane --mute --no-bgm --screenshot out.bmp --screenshot-frame 400 --trace
# 雨、閃電、水窪、雷聲（離線）
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --map prt_fild01 --cell 100,100 --effect-test 161 --mute --no-bgm --trace
# /weather 與煙火聲（線上，不需 GM）
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester2 --password tester --char Tester2 \
  --mute --no-bgm --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --chat-test "/weather fireworks||/weather rain||/weather help||/weather off||/weather hail" --trace
# 夜晚（線上，GM 99；SC_MIRACLE 帶 EFST_SOULLINK 圖示）
...同上... --chat-test "@scstart 227 60000" --screenshot night.bmp --screenshot-frame 2500 --trace
# 單元測試（可加檔名輸出一張閃電 PPM）
./build/ro_client/Release/ro_weather_extra_test.exe bolt.ppm
```

`--trace` 會印：`/weather: Rain started.`、`weather sound rain loop on (synthesized: ...)`、`weather sound thunder distance 29 cells, in 1027 ms (...)`、`weather sound effect/폭죽.wav`、`night on`、`night tint done: diffuse 0.495,0.495,1 (map 1,1,1)`，以及每 120 幀一次的 `weather: rain 447/7/20 strikes 2 flash 0.28 (252 segments) sounds drops 5 thunders 2`、`weather: sky clouds 150`。

閃電每 6～25 秒才打一次，截圖不容易剛好遇到。實測時暫時把間隔改成 500～600 ms 並重建，測完已改回原值再重建（`grep TEMPTEST` 為 0）。

## 5. 實測結果（2026-12-05，Tester2）

截圖都是 1280×800，結果由人工看圖確認，圖放在暫存資料夾 `<tmp>/weather-extra/`，沒有放進 repo。

- **天空**（離線）：`airplane` 截圖（`airplane.png`）船外是藍色 (0.4, 0.6, 0.8) 的天空，下方有白色雲團；trace `weather: sky clouds 150`。`yuno` 也有 150 朵，但在城裡被地面擋住看不到（雲在地面下 10 格，符合 JS）。`c_tower1`（不在表上）周圍是黑色。
- **閃電**（線上普隆德拉、離線 prt_fild01，暫時縮短間隔）：`rain_flash.png`、`field_puddle2.png` 上方都有一道白色、帶淡藍光暈的分岔閃電橫過畫面上半部，同時整個畫面偏白（色層）。trace 每次打雷印線段數（104～416 段）與雷聲延遲（距離 15～54 格、558～1914 ms）。`ro_weather_extra_test` 輸出的 `bolt.png` 是黑底上一道橫向分岔的閃電，只在上半部。
- **水窪**（離線 prt_fild01，暫時把雨的範圍從 70 格縮到 6 格，讓水窪落在畫面內，測完已改回）：雨滴都打在同一區，長成一個大水窪（trace 水窪數 1）；`field_puddle.png` 在角色腳下到畫面右下有一塊明顯較淡的區域，邊緣被四邊形切成直線（JS 的形狀變形最多 +28%，會超出四邊形，JS 也一樣）。淺色石板上幾乎看不出來（顏色被拉向淡天空色）。
- **`/weather`**（線上，未用 GM）：依序印 `/weather: Fireworks are launched.`、`effect 297: Weather PokJuk`、`/weather: Rain started.`、`effect 161: Weather Rain`、`weather sound rain loop on`、`Usage: ...`、`/weather: Weather stopping.`、`Unknown weather. ...`。`off` 之後雨滴數從 466 降到 0，水窪 9→3→1→0 慢慢蒸發，最後 `weather sound rain loop off`；煙火立刻消失。
- **煙火聲**：第一次 trace 是 `(skipped)`，原因是程式裡的檔名被寫成錯誤的位元組；改成 UTF-8 字面 `effect/폭죽.wav` 後，約 55 秒內印了 8 次 `weather sound effect/폭죽.wav`（每支煙火每輪發射一次）。檔案在 `data0.grf` 的 `data/wav/effect/폭죽.wav`，是 22050 Hz 16-bit PCM 單聲道。`--mute` 下 `Audio::play` 只解碼不播放，沒有 `(skipped)` 代表解碼成功。
- **雨聲、雷聲**：`--mute` 下沒有裝置，只計數（例：`sounds drops 216 thunders 1`）。有裝置時的實際聲音沒有聽過，沒驗證。
- **夜晚**（暫時 group 99）：`@scstart 227 60000` → `status 149 on 60000 ms`、`night on`，約 0.8 秒後 `night tint done: diffuse 0.495,0.495,1 (map 1,1,1)`。`night.png` 的地面、花圃、建築都偏藍紫，角色、NPC 精靈保持原色。狀態結束時印 `status 149 off`、`night off`，之後 `diffuse 1,1,1`。另一次測試中，`SC_MIRACLE` 在 60 秒到之前就收到 off（當時 Tester4 在旁邊施法，原因沒查）。
- **資料庫還原**：`SC_MIRACLE` 沒有 `NoSave`，登出後 `sc_data` 留下一列（type 227），已刪除；`login.group_id` 改回 0。查詢結果：`char` class 0、prontera 158,191、hp 42、sp 11、base_level 1、base_exp 0、zeny 0、option 0、online 0；inventory、skill、hotkey、sc_data 都是 0 列。沒有用 GM 天氣指令，所以不需要 `@clearweather`。
- `ctest`：13/13 通過（多了 `ro_weather_extra_test`）。

沒有跟 roBrowserLegacy 實際執行的畫面或聲音比對過。

## 6. 還沒做的部分

- 2026-12-06 拿掉 `--mute` 用 tester3 跑：log 有 `audio device open`、`bgm play .../08.mp3`、`weather sound rain loop on`，使用者回報「有聲音了」，背景音樂與雨聲的播放已由人耳確認。那次 8 秒內沒有打雷；之後 60 秒的測試中使用者沒聽到雷聲，因此改播遊戲音檔（見上方「2026-12-06 改成播遊戲音檔」）；改完後使用者回報「聲音是正常的」，雷聲也已由人耳確認。伺服器天氣（`@fireworks`、`@snow` 等）時播的音效檔名已用 trace 和 roBrowserLegacy 對照過（見 live-verify.md §10.5）：只有煙火播 `effect/폭죽.wav`，雨聲、雷聲是合成的，沒有檔案。
- 夜晚沒有移植「換地圖時上一個 interval 仍在跑」的行為（§3）。
- 有效的伺服器日夜系統（`night_flag`、`MF_NIGHTENABLED`）在本機伺服器是關閉的，沒有用它實測，只用 `SC_MIRACLE` 的 `EFST_SOULLINK` 測。
- `--effect-test 297` 登入後位置不對的問題（`screen-weather.md` §7）沒有處理。

## 7. 查證來源

本機（唯讀）：上面各節列的 roBrowserLegacy、rathena 檔案與行號。

這次無法上網（工具額度用完），以下兩點依記憶中的規格寫成並標為推論，請之後開網頁確認：

- HTML canvas `shadowBlur` 與高斯 σ 的換算（σ = shadowBlur / 2）：https://html.spec.whatwg.org/multipage/canvas.html#shadows
- Web Audio `BiquadFilterNode` 係數（lowpass 的 Q 以 dB 計、bandpass／peaking 的 Q 為線性值、Q 預設 1）：https://www.w3.org/TR/webaudio/#filters-characteristics
