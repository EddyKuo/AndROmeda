# Rendering（渲染）

來源：`docs/rendering/`（`01-index.md`、`02-coordinate-systems.md`、`03-ground-mesh.md`、`scene-lighting.md`、`camera-controls.md`、`animation-systems.md`）

原站定位：高階概念描述，底層實作依圖形 API 而異，**可能有錯誤與不精確**。原版 client 使用 Direct3D 固定管線（原站提到 DirectX7 render states / blending stages）。

---

## 1. 座標系（`02-coordinate-systems.md`）

| 名稱 | 維度 | 使用者 | 原點 |
|---|---|---|---|
| World Coordinates | 3D | 渲染器（Direct3D?） | 零向量 |
| Map Coordinates（= GAT 座標） | 2D | `/where`、GAT | 地圖西南角（不是世界原點） |
| GND Coordinates | 2D | GND | 地圖西南角（與 GAT 同構） |
| RSM Coordinates | 3D | RSM、RSM2 | 建模軟體的原點，需轉到世界空間 |
| GR2 Coordinates | 3D | GR2 | 同上 |

### 世界單位

- **1 個 GAT tile = 5 world units**
- **1 個 GND surface（cube）= 2×2 tile = 10 world units**
- 這比例由 GND `Scale` 控制，但實務上不會變（永遠 10）
- 貼圖／sprite 對 tile 的比例約 **32 px / tile**（見 `data/textures/grid.tga`）
- **Y 軸（高度）為負，世界是「上下顛倒」的**；地形高度與水位在檔案中也是反向

### 其他

- Map 座標：2D 格網以世界原點為中心，地圖左下角位於原點西南方的象限（原文）
- GND 座標：只在想水面時有用；水（非岩漿）通常用 128px 方形貼圖直接對應地面
- RSM 座標：**Z 與 Y 軸互換**
- GR2 座標：與 RSM 相似（或相同），但縮放不同

### Normalizing Scale Factor（`03-ground-mesh.md`）

```
normalizingScaleFactor = (GND.mapDimensions / GAT.mapDimensions) * GND.geometryScaleFactor
                       = 1/2 * 10   （原文如此，結論為 1/5）
```

套用 `1/5` 可把 GND 高度轉成「1 tile = 1 單位」的正規化座標。原站許多數值會同時給「world units」與「normalized」（÷5）。

---

## 2. 地面網格（`03-ground-mesh.md`）

### GAT 與 GND 的關係

兩張高度圖：GAT 是不可見的碰撞圖（地形類型、可走旗標），GND 是可見的繪製用網格。伺服器只要 GAT；client 用 GAT 決定單位高度、用 GND 畫地形。這也讓「隱形牆／平台」（如船、碼頭）能延伸到 GND 之外。

### Tiles、Cubes、Surfaces

- 每個 cube 只定義三面：`TOP`（`GROUND`，平或斜）、`NORTH`（`WALL`）、`EAST`（`WALL`）
- `BOTTOM`、`SOUTH`、`WEST` 由相鄰 cube 的 `TOP`、`NORTH`、`EAST` 提供
- 牆 = 本 cube 的 GROUND 邊與鄰 cube GROUND 邊之間的高度差所形成的四邊形
- 所有 surface 都是四個頂點
- 每個 surface 佔 2×2 GAT tile；貼圖 ID `-1` 不渲染，也不能接牆
- 已知錯誤資料：`c_tower4`、`juperos_01` 的地圖邊界 surface 被指定了 EAST/NORTH 牆，但邊界外沒有頂點可接，要略過
- 重建順序：從左下到右上，逐列（像 bitmap 像素），可單趟完成
- 牆面可能跨越較大範圍，貼圖沒調整時會拉伸（例：`schg_dun01`）
- 改變四角高度即可做斜坡
- **每個 textured surface 的三角形要從右下連到左上**（bottom-right → top-left），反過來部分斜坡會變形
- 貼圖 slice 通常 64 px 寬；surface 之間不完全密合，特定角度可見縫隙

### Lightmaps

RSW 的動態光源不即時計算，而是預先烘焙進 GND：

- **colormap**（lightmap，RGB）：彩色光照
- **shadowmap**（AO，灰階／alpha）：陰影

查表順序：`GND cube -> GND surface -> lightmap slice -> pixel data (RGBA)`。

- AO 白色 = 無陰影；lightmap 本身無透明
- shadowmap 要在光照計算**之後**套用，否則陰影會被洗淡
- **緩衝邊**：每個 slice 外圍 1 px 不直接使用，用來減少線性過濾時的 texture bleeding
- **Posterization**：client 載入 lightmap 時刻意降色：`c = floor(c / 16) * 16`（LEVEL_COUNT = 16，來源 greenboxal）

### Vertex Colors

> 每個 tile 有一個 diffuse 色，但只套在左下頂點以及共用同座標的所有頂點（Shinryo）

`WALL` 提供的 vertex color 似乎被忽略，用同 `(u,v)` 的 `GROUND` 顏色。

---

## 3. 光照管線（`scene-lighting.md`）

### 輸入

- 幾何的 vertex color 與 vertex normal
- 一個全域 ambient light
- 一個 directional light（「太陽」）——必定存在
- diffuse 貼圖
- 預烘焙 lightmap（代表動態光源）
- 選用的 vertex fog（range-based）

### 各物件啟用的固定管線階段

| 物件 | Lighting | Diffuse | Lightmap | Vertex Fog | Alpha Blend |
|---|---|---|---|---|---|
| Ground | 是 | 是 | 是 | 是 | 否 |
| Water | 否 | 是 | 否 | 是 | 是 |

未驗證的推測：

- Models：diffuse、lighting、fog、alpha blend 開；lightmap 待定
- Sprites：diffuse、fog、alpha blend 可能開；lightmap 待定
- UI：diffuse、alpha blend 可能開，其餘關

### 每個 fragment 的運算順序

1. 基底色 = vertex color 內插（預設黑 `rgb(0,0,0)`）
2. ambient 與 directional 光色與基底色做 **screen blend**（增加鮮豔度）
3. 用光源設定與 normal 算總光照
4. diffuse 貼圖相乘（modulate），大概忽略 alpha
5. lightmap 的 alpha（shadowmap）相乘
6. lightmap 的 RGB（colormap）相加（可能 clamp）
7. vertex fog 依頂點到相機距離線性內插
8. 依 blend mode 做 alpha compositing

### Lighting Stage

1. 由方向光設定算太陽貢獻
2. 加 ambient
3. clamp 到 [0,1]
4. 用 Screen blend 算對比修正色
5. 與上一步結果相乘

**無 specular。**

太陽方向（RagLite 實作，基於 Borf、FlavioJS 的研究）：

```lua
local sunRayDirection = Vector3D(0, -1, 0)
rotX = CreateAxisRotationX(-latitudeInDegrees) -- 因 Y 軸反向
rotY = CreateAxisRotationY(longitudeInDegrees)
sunRayDirection:Transform(rotX); sunRayDirection:Transform(rotY)
```

- **lightmap 關閉時，ambient 乘以 1.5**（亮度補償，只在載入時 lightmap 關閉才發生）
- 動態光源不即時渲染；用法可參考 Doddler 的 YouTube 說明
- **Object Lighting**：client 有 `mapobjlighttable.txt` 疑似控制 RSM 物件額外受光，但機制似乎壞掉或未使用（例：表中 `orcsdun01`、`orcsdun02` 啟用，`gef_dun0` 停用）——待研究

### 色彩空間

client 直接使用 sRGB 貼圖、不做 gamma 解碼／編碼，導致曝光不足；開發者用 screen blend 當 tone mapping 補償。**重製時不需要 gamma correction。**

### Texture Blending

- **Diffuse 透明**：不用 alpha 通道，洋紅色當透明：`r >= 254/255 && g <= 3/255 && b >= 254/255` 即丟棄（curiosity 提出）。因此幾乎所有貼圖都能用 256 色 BMP
- **貼圖色深降為 16 bpp**，造成 color banding（lightmap 的 posterization 也因此而來）
- **Lightmap 只直接影響地形**；alpha = AO 百分比，RGB = 動態光源貢獻；因 alpha 再降到 **每通道 4 bits**，banding 明顯；每 slice 有 1 px 緩衝邊

### Vertex Fog

GRF 內 `fogParameterTable.txt`，每張有霧的地圖一筆，以 `#` 分隔：

```
map_id#
nearLimitPercentage#
farLimitPercentage#
fogColorARGB#
unusedDensityPercentage#
```

例：`pay_dun00.rsw# 0.1# 0.9# 0xff04009A# 0.3#`
→ 顏色 `rgb(4,0,154)`（alpha 忽略）；霧球大小 = far − near = 1500 − 10 = **1490**；最淡於 1490×0.1 = 149（norm 29.8），最濃於 1490×0.9 = 1341（norm 268.2）。
**只用 linear fog**，density（exponential 用）完全忽略。

### Alpha Composition

目前只確定水面（標準 A over B）：

| 物件 | 元件 | Src Factor | Dst Factor | Op |
|---|---|---|---|---|
| Water Plane | Color | `SrcAlpha` | `OneMinusSrcAlpha` | `Add` |
| Water Plane | Alpha | `One` | `OneMinusSrcAlpha` | `Add` |

其他 2D 特效、sprite 等的 blend 需大量研究。

參考：RagLite 地形 WGSL shader（`Core/NativeClient/WebGPU/Shaders/TerrainGeometryShader.wgsl`）。

---

## 4. 相機（`camera-controls.md`）

### 軌道相機 + 透視投影

- 以半徑（world units）表示到目標距離；水平、垂直兩個角度可調
- 水平範圍只能探索一半（技術與風格因素）
- **垂直 FOV 15°**（curiosity 的說法），非常窄，直接影響霧的效果
- **near plane = 10**（norm 2，一個 GND surface）
- **far plane ≈ 1500**（norm 300），剛好在霧球外

### 固定視角資料表

- `data/indoorRswTable.txt`：列出的地圖**完全禁止**相機旋轉
- `data/viewpointtable.txt`：每張地圖允許的相機範圍（無資料 = 預設），欄位以 `#` 與任意空白分隔

| Index | 欄位 | 型別 | 意義 |
|---|---|---|---|
| 0 | `mapID` | `string` | RSW 檔名（含副檔名） |
| 1 | `range` | `int` | 最小距離（world units） |
| 2 | `scope` | `int` | 在 `range` 之上可再拉遠的量 |
| 3 | `range_IN` | `int` | 初始距離 |
| 4 | `rotationFrom` | `int` | 方位角最小值（度） |
| 5 | `rotationTo` | `int` | 方位角最大值 |
| 6 | `rotation_IN` | `int` | 初始方位角 |
| 7 | `altitudeFrom` | `int` | 極角最小值（度） |
| 8 | `altitudeTo` | `int` | 極角最大值 |
| 9 | `altitude_IN` | `int` | 初始極角 |

例：`ex_map02.rsw# 250# 250# 500# 0# 90# 45# -40# -65# -65#` → 距離 250～500（初始 500）、方位 0～90°、極角 40～65°（負值因世界顛倒）、初始 `(45, 65)`。

### 旋轉規則

- 球座標 `(0,0)` 對應世界座標 `(0,0,-1)`（看向 +Z）
- 太陽光從 `(0,1,0)`（未反轉系統）出發，旋轉方式類似
- 緯度增加 = 繞 X 軸順時針（RO 世界座標）；因 Y 反向，角度恆為負
- 經度增加 = 繞 Y 軸順時針
- **水平旋轉約每像素 1°**（可能依螢幕尺寸正規化？）
- **垂直旋轉每次滾輪事件 5°**
- 例外：`abbey01` 方位 0～70°、極角 -50～-70，但實際可調步數比預期少（4 vs 5 步）；高垂直角或固定視角地圖的 clamp 規則**待研究**

### Zoom

- 2004 client：約 7 段 + 第 8 段（幾乎不動）
- 2021 Renewal client：約 24 段 + 第 25 段
- 最後一段步距明顯較小
- 近似值：步距約 **5 normalized units（25 world units）**；最近距離 norm 40～50（作者取 45 = 225 world units）；最遠 classic 約 norm 80、Renewal 約 150（不確定），外推上限約 800～825

| Zoom | Distance | Normalized |
|---|---|---|
| 0 | 225 | 45 |
| 1 | 250 | 50 |
| 2 | 275 | 55 |
| 3 | 300 | 60 |
| 4 | 325 | 65 |
| 5 | 350 | 70 |
| 6 | 375 | 75 |
| 7 | 400 | 80 |

---

## 5. 動畫系統與時序（`animation-systems.md`）

### 多套動畫系統並存

sprite（ACT/SPR）、Granny3D 模型、水面、粒子、RSM(2) 模型各用不同的時間單位，顯示 client 內有多套獨立動畫系統（GR2 也是很晚才加入）。部分系統（如粒子）有自計時機制。

### ACT frame time = **24 ms / interval**

- 社群傳統：`FrameDisplayTimeInMilliseconds = FrameTimeInIntervals * 25`，最早出自 actOR 工具的舊 ACT 規格
- 推測 sprite 動畫由固定時脈的計時器驅動狀態機，所以用「interval」為單位
- 驗證方法：在不同 interval 數下錄影、數實際 frame（60 FPS），與預測比對；誤差會隨 interval 數累積
- 結果：
  - Poring idle 在正常速度下看起來 25 ms 也對——巧合，因為落在同一個 16.667 ms frame 內
  - interval 數 40 時，可能範圍已縮到 `(23.75, 24.165)`
  - interval 數 128 時差異顯著，只有 **24 ms** 與觀察完全吻合
- 重現資料放在 valkyrie-realm.net（原站連結）

### 其他時間單位（散見各頁）

- RSW 粒子 `EmissionDelay`：frame，60 = 1 秒
- GND 水面 `TextureCyclingInterval`：每幾 frame 換貼圖
- RSW 音源 `CycleInterval`：秒（舊版預設 4 秒）
