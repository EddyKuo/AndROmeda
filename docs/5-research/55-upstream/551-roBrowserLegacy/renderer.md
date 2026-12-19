# Renderer：WebGL2、地圖、Entity、效果、GR2

目錄：`src/Renderer/`（含 `Map/`、`Entity/`、`Effects/`（112 個檔，含 `Shaders/`）、`GR2/`）。shader 檔為 `.vs`／`.fs`，皆 `#version 300 es`。

## 1. WebGL context 與 render loop

- `src/Utils/WebGL.js` `getContext()`：只嘗試 `webgl2`、`experimental-webgl2`，失敗即丟 `WebGL2 is required but not available.`。預設參數 `alpha:false, depth:true, stencil:false, antialias:true, premultipliedAlpha:false, preserveDrawingBuffer:true, powerPreference:'high-performance'`。
- `src/Renderer/Renderer.js`：
  - 垂直視角 `vFov = 15.0` 度（RO 經典的長焦、近似等角視角）。
  - `quality` 設定（百分比）會縮小實際 canvas 解析度。
  - `frameLimit` 取自 `Preferences/Graphics.js` 的 `fpslimit`；不在遊戲中時最多 60 fps；`FramePacer.js` 以「整數倍顯示器更新」做節流。
  - 處理 `webglcontextlost`／`restored`（重置 EntityComposer 合成貼圖）。
  - `PerfProbe.attach(gl)`：`perfProbe: true` 時量 frame time、draw call、載圖時間（遊戲內 `/perf` 查看）。

## 2. 每幀繪製順序（`MapRenderer.onRender`，`src/Renderer/MapRenderer.js` 第 313–429 行）

1. `Ground.render`（地表＋lightmap）
2. `GridSelector`（滑鼠所在格）
3. `Sky.render`（天空／雲）
4. `Models.render`、`AnimatedModels.render`（RSM）、`GR2ModelRenderer.render`
5. `ScreenEffectManager`、`EffectManager`（不透明階段）
6. `EntityManager.render`（不透明）
7. `Water.render`
8. `Models.renderFaded`／`AnimatedModels.renderFaded`（擋住角色而淡出的物件，`Map/OccluderFade.js`）
9. `EffectManager`、`EntityManager`（半透明階段）
10. `Damage.render`（傷害數字）、`SignboardManager`、`ScreenEffectManager`（後段）
11. `Sounds.render(玩家位置)`（3D 環境音）
12. `PostProcess.render`（`Effects/Shaders/`：Blind、Bloom、CAS、Cartoon、FXAA、GaussianBlur、Upsampling、VerticalFlip、Vibrance、RainOverlay、RainLightning）

## 3. 地圖

### 載入（`MapRenderer.setMap` + Worker `MapLoader`）

`LOAD_MAP` 在 Worker 解析 RSW → 同時要求 GND 及其貼圖、所有 RSM 模型 → GAT；分批以 `MAP_WORLD`、`MAP_GROUND`、`MAP_ALTITUDE`、`MAP_MODELS`、`MAP_ANIMATED_MODEL` 回主執行緒。換圖有 fade（`transitionDuration`，預設 500 ms）。

### 光照（`onWorldComplete`）

- RSW 的 `longitude`／`latitude` 轉光源方向：註解寫「官方 client 先繞 X 再繞 Y，但矩陣乘法順序相反，所以這裡先 Y 後 X」，對 `(0,1,0)` 轉換後取反。
- 環境色 `env = 1 - (1 - diffuse) * (1 - ambient)`（逐通道）。

### Ground shader（`Map/Ground.fs`）

```
color = texture × tileColor × clamp(NdotL·diffuse + ambient) × clamp(env)
若啟用 lightmap：color = color × lightmap.a + lightmap.rgb
可選 posterize（lightmap 量化成 16 階）或 gamma 1.1
霧：smoothstep(near, far, depth) 混霧色
```

- lightmap 的 alpha 是陰影強度、RGB 是加色光；`/lightmap` 指令可開關。
- 地表貼圖打成 atlas（每張 258 px，含 1 px 邊防滲色），lightmap 也打成 atlas（每 cell 8×8）。

### 水面（`Map/Water.vs`、`Water.js`）

- 頂點波浪：`height = sin(rad(offset + 0.5 × wavePitch × (x + z + diff))) × waveHeight`，`offset = (frame × waveSpeed) % 360 - 180`，frame 以 60 fps 計。
- 水面貼圖 32 張輪播：`texture[(frame / animSpeed) % 32]`；檔名 `data\texture\워터\water{type}{00..31}.jpg`（`Loaders/MapLoader.js` 第 398 行，以 CP949 位元組寫死）。

### 霧

`onMapComplete` 由 `DB.getMap(rsw)` 取 `fogparametertable.txt` 的 near／far（×240）、factor、color；霧可由 `/fog` 指令或偏好關閉。BGM 同樣由 `mp3nametable.txt` 決定，找不到用 `01.mp3`。

### 其他地圖層

`Map/Altitude.js`（GAT 高度查詢）、`Map/Models.js`／`AnimatedModels.js`（RSM、RSM2 動畫）、`Map/Effects.js`（RSW 內嵌效果）、`Map/Sounds.js`（RSW 環境音，range ×0.2、預設週期 7）、`Map/GridSelector.js`、`Map/OccluderFade.js`。

## 4. 攝影機（`src/Renderer/Camera.js`）

- 預設水平角 `range = 230`（註解保留原值 240）、縮放 `MIN_ZOOM 1`／`MAX_ZOOM 5`（`CameraMaxZoomOut` 可改）、`zoomStep 15`；室內圖（`indoorrswtable.txt`）用 `indoorRange 240`、旋轉 −60～−25、`MAX_ZOOM_INDOOR 2.5`。
- 雙擊重設角度與縮放為 125。
- 有震動（quake）效果。
- 非官方玩法：`ThirdPersonCamera`、`FirstPersonCamera`。

## 5. Entity（`src/Renderer/Entity/`）

### 組合式設計（不可改成繼承）

`Entity.js` 在建構時以 `.call(this)` 套用 17 個 mixin：`Controls/EntityControl.js` ＋ `EntityAction`、`EntityAnimations`、`EntityAttachments`、`EntityAura`、`EntityCast`、`EntityDialog`、`EntityDisplay`、`EntityDropEffect`、`EntityEmblem`、`EntityLife`、`EntityRender`、`EntityRoom`、`EntitySound`、`EntityState`、`EntityView`、`EntityWalk`。`Player.js` 是本地玩家。`Entity.prototype` 上明列資料欄位，`set(unit)` 只接受 prototype 上已存在的 key（白名單，防止伺服器封包任意寫屬性）。

### Sprite 繪製（`EntityRender.js`）

- 每個部位都是 SPR＋ACT（＋可選 PAL）。ACT action 索引 = `action × 8 + ((Camera.direction + entity.direction + 8) % 8)`。
- **PC／傭兵的圖層順序**（第 399–470 行）：面向背後時盾牌先畫 → 面向前方時先畫披風（robe）→ 身體 → 頭 → 中層頭飾 → 上層頭飾 → 下層頭飾 → 面向背後時才畫披風 → 武器 → 武器光效 → 武器殘影 → 面向前方時最後畫盾。註解說「盾牌在某些方向在後面，看起來是 client 寫死的」。
- 頭部等附件用 ACT 的 anchor（`animation.pos`）對齊身體。
- **站立／坐下時的頭部方向（doridori）**：身體與披風取 `headDir` 那一格；頭部動畫數除以 3，再加 `headDir` 偏移。
- **走路動畫依距離驅動**：註解引用官方公式 `floor(dist × 0.37 × 4 / motionSpeed) % motionCount`，roBrowser 以格為單位換算 `WALK_DIST_TO_MOTION = 4.6 × 0.37 × 4 × 25 ≈ 170.2`。
- Berserk／Marionette 狀態改用加法混色。
- 深度：PC 位置 z 加 0.2；同一 entity 內用 `SpriteRenderer.zIndex` 分層；`EntityComposer` 把多層 sprite 合成單張貼圖給 `SpriteBatch` 一次畫。

### Sprite shader（`SpriteRenderer.fs`）

- 索引色 SPR 以 `LUMINANCE` 貼圖＋256×1 調色盤 texture，在 shader 中查表；索引 0 視為透明；因為 NEAREST 取樣，自行做 4 點雙線性內插讓縮放平滑。
- RGBA SPR 直接取樣。
- 乘上地面陰影值 `uShadow`（來自 GND lightmap 的 shadowmap）與顏色、套霧。

### 其他

- 身體調色盤與坐騎規則見 `docs/reference/renderer/body-palette.md`（摘要在 client-facing-notes）。
- `EntityManager.js`：管理 entity、點選優先序、culling、`pendingTransformations`；移除 entity 時釋放合成貼圖。
- `ItemObject.js`：地上掉落物；`SignboardManager.js`：地圖招牌（`SignBoardList.lub`）。

## 6. 效果系統

- `EffectManager.js` 依 `DB/Effects/EffectTable.js`（640 個 effect ID，24,625 行）的 `type` 產生實例：`STR`（1053 筆）、`3D`（276）、`CYLINDER`（149）、`FUNC`（145，自訂函式）、`SPR`（70）、`RSM`（19）、`2D`（16）、`WATERFALL`（8）、`PRIM`（4）、`TRAIL`（2）、`AREA_SPAWN`（2）。
- API：`spam`、`spamEffect`、`spamSkill`、`spamSkillZone(End)`、`spamSkillSuccess`、`spamSkillDamage`、`spamSkillMotion`、`spamSkillHit`、`spamSkillRelease`、`spamSkillBeforeHit`、`spamSkillCast`、`removeCastLoops`、`spamItem`、`spamHatEffect`、`removeHatEffect`。
- 近期新增一批「移植官方效果」的純模擬模組（`*Sim.js`）：`EffectPrim`＋`EffectPrimSim`（官方 ring／sphere／flat square 基本圖元，60 tick 時脈）、`CasterStrobe`（effect 812）、`EndureSim`（effect 11）、`BoltRain`（Cold/Fire Bolt，effect 26/31）、`IceSpikes`（Frost Diver，27/28）、`SoulStrikeSim`（15）、`ArrowFlight`（箭矢：在弓攻擊的命中幀放出，飛行 8 幀×24 ms，距離 < 8 格更短）、`MagicTarget`＋`MagicTargetSim`（地面詠唱圈的 N×N 尺寸）、四轉詠唱外觀（`CastCircle`、`CastCone`、`CastRing`、`CastFunnel`、`RotateLine`、`CasterMarks`）。
- 天氣：`CloudWeatherEffect`、`PokJukWeatherEffect`（煙火）、`RainWeather`、`SakuraWeatherEffect`、`SnowWeather`、`Sky`。
- 其他：`GroundAura`、`SwirlingAura`、`SpiritSphere`、`WarlockSphere`、`Level99Bubble`、`QuadHorn`、`PropertyGround`、`LPEffect`、`SpiderWeb`、`Songs`、`Trail`、`WaterfallEffect`、`NavigationFootstep`。
- 新效果的生命週期：static `init(gl)`／`free(gl)`／`beforeRender`／`afterRender`，instance `init()`／`free()`／`render(gl, tick)`（`src/Renderer/AGENTS.md` playbook）。

## 7. GR2（Granny3D）

- 解碼交給 npm `granny-ro-js`（Oodle0 解壓、type tree、骨架、蒙皮、動畫，檔頭說「verified vs granny2.dll」），`Loaders/GR2Loader.js` 只做資料轉接；舊的手寫 `GrannyModel.js`（在解壓前就放棄）已移除。
- 使用處：`DB/Monsters/MonsterTable.js` 把部分怪物 ID 對到 `.gr2`，例如 722 `Guildflag90_1.gr2`、1181 `dragon_5.gr2`、1285–1288 守護者與 `Empelium90_0.gr2`、1324 `TREASUREBOX_2.gr2`。
- `Renderer/GR2/`：`GR2ModelRenderer.js`（地圖中）、`GR2ViewerRenderer.js`（viewer）、`actorAction.js`、`gr2Banks.js`、`gr2Math.js`、`gr2Pack.js`、`gr2World.js`。

## 8. 效能慣例

- render 路徑大量使用模組層級預配置 `Float32Array`／`mat4` 暫存，避免每幀 GC（REVIEW.md 明訂這不算全域狀態）。
- `SpriteBatch`＋`SpriteAtlas`：instanced 合批，`spriteBatching: false` 可關閉。
- 刪除 GL 資源前要先 flush 批次，或延到 `endFrame(gl)`。
