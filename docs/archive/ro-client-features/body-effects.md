# 角色身體效果（body-effects）

分支 `feature/ro-client-body-effects`。接續 [func-effects.md](func-effects.md) §7 沒做的部分，補上 roBrowserLegacy `src/DB/Effects/EffectTable.js` 裡「改角色本身」的 FUNC 列、等級 99 光環的觸發與 Level99Bubble、CasterMarks 的加亮身體／發光分身／分身殘影，以及 WarlockSphere。

## 1. 盤點與歸類

`tools/datagen/build_appearance.py` 的 `func_rows` 新增三種輸出：

| func | 對象 | arg |
|---|---|---|
| `Body` | 函式內容出現 `animations.add(`、`_flashColor`、`_enableTrail`、`.xSize =`、`entity.direction =` 的 FUNC 列 | 效果鍵（例如 `366`）；函式作用在 `Params.Init.otherEntity` 時加 `\|other` |
| `Level99Bubble` | `new Level99Bubble(` | `貼圖\|flag1`（202 是 `whitelight.tga\|1`） |
| `WarlockSphere` | `new WarlockSphere(` | `thunder_center.bmp` |

重新產生的 `build/appearance_db.json` 與舊檔相比，只有下列 27 個效果多了這些列，其他效果完全相同（用暫存腳本比對，腳本不在 repo）。`Body` 共 26 列，每列的 JS 函式都不一樣，所以翻譯放在 `ro_client/src/effects/body_effects.cpp` 的 `BodyEffects::state`／`spawn`／`turn`，依效果鍵分支，數值照抄 JS。歸類如下（行號是 `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js`）：

| 類別 | 效果鍵 | JS 內容 | 共用參數 |
|---|---|---|---|
| 時間窗內固定色＋光暈 | 366（8440 行）、377（8669）、885（15625）、400（9116） | `_enableHalo` 與 `_flashColor` 只在某段時間開 | 起點／終點／結束時間／顏色：366 是 150～450 ms (1, 0.78, 0.78)，500 ms 後結束；377 是 50～350 ms (1, 0.39, 0.39)，400 ms 後結束；885 是 150～450 ms (0.5, 0.5, 1)，500 ms 後結束；400 只有光暈，150～500 ms，600 ms 後結束 |
| 吸取式變色 | 217 兩列（4654）、379（8773）、399（9025） | 200 ms 內某些色版從 (255 - (t + 50))/255 往下掉，再用 200 或 300 ms 從 5/255 拉回 1 | 217 第一列與 379 先等 500 ms，紅綠兩版，回復 200 ms，379 另開光暈；217 第二列（`otherEntity`）不等；399 只動藍版，回復 300 ms，全程光暈 |
| 隨機閃色 | 380（8829）、403（9233）、805（14592） | 每幀 `Math.random()` 決定顏色 | 380：500～1000 ms，alpha 0.6；403：0～1000 ms，alpha 不動；805：詠唱期間，alpha 0.5 + random/2 |
| 詠唱期間變色 | 339_beforecast（8212）、805 | `entity.cast.display` 為 false 就結束 | 339_beforecast：綠藍兩版 = sin(t/(6π))（負值在 `main.cpp` 夾到 0，所以看起來偏紅） |
| 透明度漸變 | 402（9191）、1111（17337） | 402：(1, 1, 0) alpha 0.1 維持 200 ms，600 ms 內藍版與 alpha 回到 1；1111：紅色，alpha = t/100，300 ms 後結束 | — |
| 奇偶毫秒閃爍 | ef_rush_windmill（17897）、ef_swing_dance（17998） | `tick % 2 == 0` 時換色，500 ms | ef_rush_windmill 白色 alpha 0.4；ef_swing_dance (1, 0.1, 0.5) alpha 0.4 |
| 轉向 | 122（3638）、501（10742）、775（14446）、ef_moonslasher（18524）、ef_windmill（19140） | 改 `entity.direction` | 122：+2；501：50 步、每步 10 ms，delta = 12、18、24、48 × 8/360，`Math.floor(direction + delta)` 只有最後 9 步（i = 41～49，410～490 ms）會 +1，結果是 +9（等於 +1）；其餘三個：8 步、每步 62.5 ms、每步 +1，轉一整圈回原方向 |
| 縮放 | 420、421、422、423（9451～9504） | 改 `xSize`／`ySize`（預設 5，`Renderer/Entity/Entity.js` 758 行） | 420／422：300 ms 內從目前大小變到 2.5／7.5；421／423：直接設成 2.5／7.5。畫的時候乘 xSize/5 |
| 殘影 | 166（4178） | `_enableTrail = true`、`_blurType = 1`，`Params.Init.duration`（沒有就 2000 ms）後關掉 | 畫法見下面 renderSecondBody |

另外兩個不是 `Body` 的：
- **CasterMarks**（502、934、2373）：顏色仍由 `func_effects.cpp` 處理，這次補上的標記由同一個 `spawn` 轉給 `BodyEffects::spawn_marks`。
- **Level99Bubble**（202）、**WarlockSphere**（temporary_warlock_sphere）：是自己會畫的效果，畫在 `func_effects.cpp` 的 `FuncEffects::draw`。

## 2. 實作位置

- `ro_client/src/effects/body_effects.hpp` / `.cpp`（新檔）：`BodyEffects` 類別。
  - `spawn`：`Body` 列開始時記一筆（顏色列、轉向、大小、殘影）；回傳這一列要多久，讓 `--effect-test` 能等它結束再重播。
  - `color(unit, casting, now)`：這一幀的 `_flashColor`（rgba）。同一個單位同時有幾筆就相乘（roBrowserLegacy 是同一個 `_flashColor` 後寫的蓋掉前面，見 §5）。
  - `turn(unit, direction, now)`：要加在面向上的方向數。
  - `size(unit, now)`：xSize/5。
  - `draw_before`：在身體之前畫光暈、殘影、發光分身、分身殘影；`draw_added`：CasterMarks 的加亮身體（加法混色畫身體，取代一般繪製）。這些複本用自己的小 shader 畫面向鏡頭的方塊，算法與 `MapRenderer::billboard` 相同（眼座標、往鏡頭拉 5 單位），不寫深度。
  - `track(units, aura)`：每幀依單位清單決定哪些單位要開始等級 99 光環或術士球，回傳要送出的效果；`tracked(unit, status)` 讓效果迴圈判斷這些無盡效果是否該停。
- `ro_client/src/effects/level99_bubble.hpp` / `.cpp`（新檔）：`Level99Bubble.js` 的模擬（柱、錨點、相位、重生），輸出這一幀要畫的方塊中心與 alpha。
- `ro_client/src/effects/func_effects.hpp` / `.cpp`：
  - `handles` 加入 `Body`、`Level99Bubble`、`WarlockSphere`；`FuncEffects` 擁有一個 `BodyEffects body_`（`body()` 取用）。
  - `spawn`：`Body` 交給 `body_.spawn`，回傳只等時間的播放；CasterMarks 另外呼叫 `body_.spawn_marks`；`Level99Bubble` 建立模擬。
  - `draw`：畫 Level99Bubble 與 WarlockSphere（面向鏡頭的方塊）。
  - `body_color` 改成回傳 rgba，並多一個 `casting` 參數，先取 `body_.color` 再乘上原本的 CasterStrobe／CasterMarks 顏色。
- `ro_client/src/app/main.cpp` 的接點：
  - 新選項 `--aura 0|1|2`（預設 1）與測試用的 `--effect-shot-ms MS`（§6），並加進 usage。
  - `draw_doll` 多一個 `unit` 參數：面向加上 `turn`，縮放乘上 `size`，套色前呼叫 `draw_before`，畫身體時先試 `draw_added`。
  - 角色繪製迴圈：`body_color` 傳入是否在詠唱、改成乘 4 個色版（夾在 0～1）、把單位 ID 傳給 `draw_doll`。
  - 效果事件處理前：組出自己與視野內單位的清單（等級、是否可見、非玩家是否死亡、身上 EFST_SUMMON1～5 的數量），交給 `track`，把回傳的效果以無盡事件送出（`status` 填 `BodyEffects::aura_status`／`sphere_status`）。
  - 無盡效果的停止條件：`status` 是這兩個值時改問 `tracked`。
- `ro_client/CMakeLists.txt`：加入四個新檔。
- `tools/datagen/build_appearance.py`：`func_rows` 多一個 `key` 參數（`read_effects` 記住目前的效果鍵傳進來），輸出上面三種列。

## 3. 對照與數值

單位換算同 func-effects.md §3：GL 位移 (x, y, z) 格 → 世界 (5x, -5y, 5z)。

### 3.1 光暈與殘影（`Renderer/Entity/EntityRender.js` renderSecondBody）

- 光暈：顏色改成 (1, 1, 1, 0.6)，每一層放大 1.15 倍，zIndex - 100（畫在身體後面），深度測試但不寫深度。本專案的身體是整張合成圖，所以改成整張圖以圖片中心放大 1.15 倍（推論：JS 每層以自己的中心放大，結果相近）。
- 殘影（blur type 1）：走路時每 80 ms 存一張快照，最多 5 張；每張 alpha = 0.4 × (1 - 經過時間/400)，超過 400 ms 或 alpha ≤ 0.05 不畫；顏色是身體當時的 effectColor；深度測試不寫深度。效果結束就不再畫。

### 3.2 CasterMarks 的標記（`Renderer/Effects/CasterMarks.js` SCHEDULES、`EntityRender.js` renderCasterMarks）

- 934：第 10～34 tick、每 4 tick 的前 2 tick：加亮身體＋發光分身。
- 2373：第 30 tick 以前加亮身體＋發光分身；全程分身殘影。
- 502：第 140 tick 以前發光分身；其中偶數 tick 加亮身體。
- 發光分身：身體顏色、加法混色，每邊大 1.5 sin(c) + 5 像素，c 是 60 次／秒的計數、超過 180 歸零。
- 分身殘影：四張白色複本，往右、左、下、上各移 age × 5% × 身高，alpha (30 - age) × 5 / 255。身高用合成圖腳底以上的高度（推論：JS 用身體那一層的高度 `bodyHeight`）。
- 加亮身體：JS 只把 `_additiveBody` 設起來，`EntityRender.js` 沒有讀它（在 roBrowserLegacy 裡 `grep _additiveBody` 只有 `CasterMarks.js` 一處）。這裡照 `CasterMarks.js` 開頭的說明（「the sprite is drawn adding light」）用加法混色畫身體（推論）。

### 3.3 等級 99 光環（`Renderer/Entity/EntityAura.js`）

- 條件：`entity.clevel >= 99`（`defaultLv`），偏好 `MapPreferences.aura > 0`（`Preferences/Map.js` 預設 1），單位可見（`EntityState.js` isVisible：沒有 hide、cloak、invisible、chase walk）。非玩家死亡時移除（`Engine/MapEngine/Entity.js` 的 `VT.DEAD`）。
- 偏好 1（預設）只播 EF_LEVEL99_3（202）；偏好 2 播 200、201、202（`normalEffects`）。本專案用 `--aura` 指定，沒有 `/aura` 指令。
- roBrowserLegacy 在單位進入視野、自己的 `CLEVEL` 變動（`Engine/MapEngine/Main.js`）、狀態變動時呼叫 `aura.load`；本專案每幀檢查一次，效果相同。
- 等級來源：其他單位是 `ro_core` 的 `UnitEntry::level`（`ro_core/include/ro/protocol.hpp`，ZC_NOTIFY_*ENTRY 的 clevel）；自己是角色表的 `sp_base_level`（升級時由 ZC_PAR_CHANGE 更新）。rathena `clif_setlevel`（`upstream/rathena/src/map/clif.cpp`）只有在 `client_limit_unit_lv` 有設時才改寫等級，預設 0（`upstream/rathena/conf/battle/client.conf`），所以等級 99 以上的魔物也會有光環，和 roBrowserLegacy 一樣。

### 3.4 Level99Bubble（`Renderer/Effects/Level99Bubble.js`）

- flag1 = 1（藍）：4 柱、每柱 4 個錨點，方塊半徑 2.4 × 0.22 × 0.6 = 0.3168 格，顏色 (80, 80, 255)，每個方塊畫兩次，加法混色，深度測試不寫深度。
- 錨點：起始高度 0～99（遊戲單位，1 單位 = 0.22 格，正值在地下）；每 25 ms 一步（一次最多算 250 ms）下降 0.15；離開地面（y < 0）後 x、z 依相位抖動 ±0.15·sin；低於 -30 時回到中心、重抽高度與相位。相位每步朝隨機目標轉 2～3 度。
- alpha = clamp(250 + 30 × (y + 20), 0, 250)/255；y > 0 不畫。底部離地 0.05 格。
- JS 依鏡頭角度轉每個方塊；這裡直接面向鏡頭（推論：視覺上相同）。除錯介面（`_ensureDebugUI`）沒做。

### 3.5 WarlockSphere（`Renderer/Effects/WarlockSphere.js`、`WarlockSphere.vs`）

- 觸發：`Engine/MapEngine/Entity.js` `updateWarlockSpheres`，只要 SUMMON1～5 任一個狀態在，就播 `temporary_warlock_sphere`；全部消失就移除。狀態編號 EFST_SUMMON1～5 = 363～367（`upstream/roBrowserLegacy/src/DB/Status/StatusConst.js` 376 行；`upstream/rathena/src/map/status.hpp` 的 `efst_type` 從 EFST_PROVOKE = 0 數到 EFST_SUMMON1 也是 363）。本專案已經有 `ZC_MSG_STATE_CHANGE2`／`ZC_EFST_SET_ENTER` 的狀態表（`main.cpp` `unit_statuses`），所以每幀數這 5 個狀態有幾個。
- 畫法：第 i 顆球（i = 數量…1）繞腳下 1 格、離地 2 格，角度 (i mod 5) × 72 度 - tick/64 度（tick 為毫秒）；5 顆以內每顆是半徑 0.25 格的藍 (0, 0, 1) 方塊加上 0.15 格的 (0.8, 0.8, 1) 方塊；alpha 每次繪製 +0.005（這裡用每 1/60 秒）；`thunder_center.bmp`、加法混色、不做深度測試。JS 的顏色不看球的屬性（val1），這裡也一樣。
- `--effect-test temporary_warlock_sphere` 沒有狀態可數，固定畫 5 顆、3 秒後結束（本專案自訂，只為了測試能看到）。

## 4. 怎麼測

```
cd <worktree>
MSYS_NO_PATHCONV=1 ./build/ro_client/Release/ro_client.exe --online --user tester3 --password tester --char Tester3 \
  --packet-lengths <repo>/upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js \
  --mute --no-bgm --effect-test 366 --distance 220 --screenshot out.bmp --screenshot-frame 400 --trace
```

- `--effect-test` 可用的鍵：§1 表中所有 `Body` 鍵，以及 202、temporary_warlock_sphere、502、934、2373。`--trace` 會印 `effect 366: Body 366`。
- 等級 99 光環：角色等級 ≥ 99 時自動出現，`--trace` 印 `body effect 202 on <AID>`；`--aura 2` 會多 200、201，`--aura 0` 關閉。
- `--effect-shot-ms MS`：在 `--effect-test` 第一次開始後 MS 毫秒截圖，取代 `--screenshot-frame`。
- 注意：`--effect-test` 只在沒有任何效果播放時重播；站在傳送點旁（無盡的 321 一直在播）只會播一次。

## 5. 和 roBrowserLegacy 的差異（含推論）

- `_flashColor` 在 roBrowserLegacy 是同一組數字，後寫的蓋掉前面；這裡把同一單位所有進行中的顏色相乘。
- 顏色套到身體時沿用本專案 `main.cpp` `apply_tint` 的對應（0.35 + 0.65 × 顏色），所以完全變黑或某色版為 0 時仍保留 35%。發光分身與殘影也用同樣的對應。
- 339_beforecast 的 sin 可能是負值，這裡夾到 0。
- 1111 的 alpha 是 t/100，超過 1 時夾到 1。
- ef_rush_windmill 的 JS 寫 `const entity = Params.Init;`，`Params.Init` 沒有 `animations`，在 roBrowserLegacy 會丟出錯誤、什麼都不做（推論）；這裡照它顯然要做的事（同 ef_swing_dance，白色 alpha 0.4）實作。
- 奇偶毫秒閃爍：JS 用 `Renderer.tick`（`Date.now()`，`Renderer/Renderer.js` 395 行）的毫秒差取 2 的餘數，幾乎是每幀隨機；這裡用效果開始後的毫秒數取餘數。
- 122 的延遲（`Params.Inst.startTick - Renderer.tick`）在一般情況是 0，這裡不另外延遲。
- 轉向：JS 直接改 `entity.direction`，之後伺服器或走路會再改掉它；這裡記下開始時的面向，面向一改就丟掉轉向紀錄，效果相同（推論）。
- 縮放：JS 的 xSize 在換職業時（`EntityView.js` 270 行）會重設為 5（寶寶 4）；這裡沒有跟著職業重設，寶寶職業也一律以 5 為基準。
- 光暈與發光分身以整張合成圖放大，不是每一層各自放大。複本沒有套地圖霧。
- 詠唱期間的列（339_beforecast、805）在 `--effect-test` 沒有詠唱時，2000 ms 後結束（本專案自訂）。
- WarlockSphere：JS 每次 SUMMON 狀態變動都 `spam` 一次，球數在建立時決定；這裡同一單位只保留一個效果，球數每幀重算。

## 6. 實測結果（2026-12-05，Tester3，普隆德拉 149,184 附近）

新增測試用選項 `--effect-shot-ms MS`：搭配 `--effect-test` 與 `--screenshot`，在效果第一次開始後 MS 毫秒截圖（`--screenshot-frame` 從程式啟動算，登入時間每次不同，抓不準幾百毫秒的時間窗）。

### 6.1 `--effect-test` 截圖

和不播效果的截圖並排比較，看得到的變化：

- 366（`--effect-shot-ms 200`）：角色偏淡紅，外圍多一圈淡白光暈。885：偏藍加光暈。377：偏紅加光暈。399：偏黃加光暈。379、217：偏藍紫，379 有光暈。
- 380：隨機顏色、半透明；403、805：每次截圖顏色不同。339_beforecast：偏紅（綠藍兩版的 sin 為負時夾到 0）。402：角色幾乎看不見（alpha 0.1），只剩影子。1111：整個變紅。ef_swing_dance：身體偶爾半透明。
- 421：角色縮成一半；423：放大 1.5 倍（之後一直維持，直到重新啟動 client）。
- 122：角色轉了 2 個方向；501：轉 1 個方向（兩者在效果結束後都維持，直到面向改變）。775：截圖時已轉回原方向。
- 166：`--walk-to 140,184` 走路時，角色身後有數個半透明殘影。
- 502：身體加法混色，整個發白發亮。934：用 `--screenshot-frame` 200～548 每 12 幀各截一張，只有一張身體發白（加亮身體＋發光分身，只在第 10～34 tick 的一半時間出現），其他與原圖相同。2373（`--effect-shot-ms 80` 與 `200`）：身體偏紅發亮，左右上下各有一個半透明分身，200 ms 時分得比 80 ms 時開。
- 202：腳邊有淡藍色亮點往上飄（在淺色石板上很淡，深色地面 140,184 比較明顯）。temporary_warlock_sphere：角色周圍 5 顆藍白色光球。

### 6.2 等級 99 光環與術士球（實際觸發）

暫時把 tester3 的 `login.group_id` 設 99：

- `--chat-test "@blvl 89" --aura 2`：trace 依序出現 `base level up`、`body effect 200 on 2000002`、`body effect 201 on 2000002`、`body effect 202 on 2000002` 與三個效果的 FUNC 行；截圖腳下有青白色光暈（201）與藍色漩渦（200）。
- 再登入（已是 99 級）`--aura 1`：只出現 `body effect 202 on 2000002`。
- `--chat-test "@useskill 2222 1 Tester3"`（WL_SUMMONFB，ID 見 `upstream/rathena/db/re/skill_db.yml`）：trace 出現 `casting 召喚火焰球 (1583 ms)`、`status 364 on 120000 ms`、`body effect temporary_warlock_sphere on 2000002`，截圖角色頭旁與身側有較大的藍白光球。（前一次截圖時還在詠唱，登出後詠唱仍完成，所以這次登入時已有 status 363。）

測完還原：`login.group_id` 0；`char` 的 class 5、base_level 10、base_exp 142、status_point 0、skill_point 0、hp/max_hp 118/118、sp/max_sp 37/40、zeny 0、prontera 154,191、body_direction 4；`sc_data` 刪掉測試產生的 type 337、338（術士球），剩 type 518 一筆；`skill`（1/9、36/5、39/10、41/1）、`inventory`（909×5、501×3）、`hotkey`（0 筆）與測試前相同。`last_login` 由伺服器更新，沒有改回。

### 6.3 建置與測試

`cmake --build` Release 無錯誤；`ctest` 12/12 通過。

## 7. 還沒做的部分

- 殘影只做了 blur type 1（`_blurType` 1）；3、4、5 型（分身術、幻影步、攻擊時殘影）由狀態觸發（`EntityRender.js` 的 `isBUNSIN` 等），這次不在範圍。
- `_enableHalo` 以外，ASSUMPTIO 狀態也會開光暈（`EntityRender.js` 842 行），沒接。
- 光環的 `babyLv`、`thirdLv` 等設定在 roBrowserLegacy 也還是 TODO，沒做。
