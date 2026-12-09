# RSW（場景定義）

來源：`docs/file-formats/RSW.md`；光照用法見 `docs/rendering/scene-lighting.md`

## 內容

- 參照其他檔案（主要是 GAT、GND；其他參照只在 Arcturus 使用）
- 全場景光源設定、場景中裝飾物件（模型、光源、音源、粒子）
- 舊版包含水面定義（後來移到 GND）
- 物件階層的 bounding box 樹（quad tree），用於相交查詢／剔除

新版可能有第三個版本段：`Major.Minor.BuildNumber`。

## 版本差異總覽

| 版本 | 變更 |
|---|---|
| 1.9 | 幾乎等於 2.1，但**沒有 `QuadTree`**，音源**沒有 `CycleInterval`** |
| 2.1 | 原版 RO 大多數地圖使用（下方完整表） |
| 2.2 | header 在 `MinorVersion` 後加 `BuildNumber`（`uint8`） |
| 2.3 | 表面上無 layout 變化（待研究） |
| 2.4 | 表面上無 layout 變化（待研究） |
| 2.5 | `BuildNumber` 改為 `uint32`，其後再多一個 `uint8`，暫稱 `UnknownRenderFlag` |
| 2.6 | 水面設定移到 GND；`BuildNumber` ≤ 161 時無其他變化 |
| 2.6.162+ | `BuildNumber` ≥ 162：模型物件在 `CollisionFlags` 後多一個未知 `uint8`（可能是 boolean） |

## Version 2.1

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Signature` | 0 | 4 | `string` | `"GRSW"` |
| `MajorVersion` | 4 | 1 | `uint8` | |
| `MinorVersion` | 5 | 1 | `uint8` | |
| `WaterConfiguration` | 6 | 24 | `WaterPlane` | 主水面（只有一個） |
| `LightingParameters` | 30 | 36 | `LightParams` | 全域光源 |
| `MapBoundaries` | 66 | 16 | `BoundingBox` | 據稱是整個場景的邊界（存疑） |
| `SceneObjectsCount` | 82 | 4 | `int` | `(ObjectTypeID, SceneObject)` 組數 |
| `SceneObjects` | 86 | 可變 | `array` | 各類型物件 |
| `QuadTree` | 可變 | 「64k」 | `QuadTreeRange` | 場景圖，剔除不可見物件 |

> 注意：原站表格省略了檔案參照字串，offset 6 直接接水面，但原站內文明說 RSW「參照 GAT、GND 等檔」。交叉比對 `upstream/roBrowserLegacy/src/Loaders/World.js`（非 RRL 內容）：header 之後依序是 `ini`、`gnd`、`gat` 各 `char[40]`，版本 ≥ 1.4 再加 `src`（`char[40]`），之後才是水面設定。因此表格中水面以後的 offset 實際要往後推 160 bytes（2.1 版）。

### WaterPlane（24 bytes）

與 [GND 1.8 水面設定](GND.md) 完全相同（`WaterLevel`、`WaterType`、`WaveHeight`、`WaveSpeed`、`WavePitch`、`TextureCyclingInterval`）。此版只支援一個水面。

### LightingParameters（36 bytes）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Longitude` | 0 | 4 | `uint32` | 方向光球座標經度（度） |
| `Latitude` | 4 | 4 | `uint32` | 方向光球座標緯度（度） |
| `DiffuseRed/Green/Blue` | 8/12/16 | 4 each | `float` | 方向光 diffuse 色 |
| `AmbientRed/Green/Blue` | 20/24/28 | 4 each | `float` | 環境光色 |
| `ShadowmapAlpha` | 32 | 4 | `float` | shadowmap 不透明度（烘焙 GND lightmap 用） |

### BoundingBox（16 bytes）

`Top`、`Bottom`、`Left`、`Right` 皆 `uint32`，**用途不明、似乎沒用到**；可能給內部工具或 Arcturus 用。

### Scene Objects

每筆：`ObjectTypeID`（`int`）+ 依類型而定的 struct。

```cpp
enum ObjectTypeID {
    SCENE_OBJECT_TYPE_ANIMATED_PROP = 1,
    SCENE_OBJECT_TYPE_DYNAMIC_LIGHT_SOURCE = 2,
    SCENE_OBJECT_TYPE_SPATIAL_AUDIO_SOURCE = 3,
    SCENE_OBJECT_TYPE_PARTICLE_EFFECT_EMITTER = 4,
}
```

#### 1 = 3D 模型（Animated Prop，RSM 實例）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Name` | 0 | 40 | `string` | 實例名稱 |
| `AnimationTypeID` | 40 | 4 | `int32` | 動畫迴圈行為（0 = NONE，2 = LOOPING；只觀察到這兩種） |
| `AnimationSpeed` | 44 | 4 | `float` | 動畫速度倍率（百分比） |
| `CollisionFlags` | 48 | 4 | `int32` | 0 表示 solid（受碰撞判定？） |
| （2.6.162+ 未知 `uint8`） | 52 | 1 | `uint8` | 之後欄位整體 +1 |
| `ModelFile` | 52 | 80 | `string` | RSM 檔名 |
| `NodeName` | 132 | 80 | `string` | 要渲染的 RSM root node 名稱（?） |
| `PositionX/Y/Z` | 212/216/220 | 4 each | `float` | 世界座標位置 |
| `RotationX/Y/Z` | 224/228/232 | 4 each | `float` | 旋轉 |
| `ScaleX/Y/Z` | 236/240/244 | 4 each | `float` | 縮放 |

#### 2 = 動態光源

**client 不即時渲染**，效果已烘進 GND lightmap。

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Name` | 0 | 80 | `string` | null 結尾 |
| `PositionX/Y/Z` | 80/84/88 | 4 each | `float` | 位置 |
| `DiffuseRed/Green/Blue` | 92/96/100 | 4 each | `float` | 顏色 |
| `Range` | 104 | 4 | `float` | 強度（衰減範圍，world units） |

#### 3 = 空間化 3D 音源

環境音（青蛙、流水等）。

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Name` | 0 | 80 | `string` | |
| `SoundFile` | 80 | 80 | `string` | |
| `PositionX/Y/Z` | 160/164/168 | 4 each | `float` | |
| `VolumeGain` | 172 | 4 | `float` | 音量 0～1 |
| `Width` | 176 | 4 | `uint` | 發聲區寬（衰減用？） |
| `Height` | 180 | 4 | `uint` | 發聲區高（衰減用？） |
| `Range` | 184 | 4 | `float` | 可聽距離（world units） |
| `CycleInterval` | 188 | 4 | `float` | 循環播放週期（秒）；舊版沒有，**預設 4 秒** |

#### 4 = 粒子特效發射器

蝙蝠、煙、雲等預設特效。

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Name` | 0 | 80 | `string` | |
| `PositionX/Y/Z` | 80/84/88 | 4 each | `float` | |
| `PresetEffectID` | 92 | 4 | `uint` | 預設特效 ID（對照 Hercules `doc/effect_list.md`） |
| `EmissionDelay` | 96 | 4 | `float` | 粒子生成間隔（frame；60 = 1 秒） |
| `LaunchParameterA～D` | 100～112 | 4 each | `float` | 依特效而定，需逐一研究 |

### QuadTree

固定 5 層的 quad tree，每層 4 個子範圍：

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `BottomLeftQuadrant` | 0 | 48 | `QuadTreeRange` | 上一層中心的西南 |
| `BottomRightQuadrant` | 48 | 48 | `QuadTreeRange` | 東南 |
| `TopLeftQuadrant` | 96 | 48 | `QuadTreeRange` | 西北 |
| `TopRightQuadrant` | 144 | 48 | `QuadTreeRange` | 東北 |

上層一定有四個象限；第 5 層（葉）為 `NULL`。

#### QuadTreeRange（48 bytes，AABB）

`BottomX/Y/Z`（最低高度角）、`TopX/Y/Z`（最高高度角）、`DiameterX/Y/Z`（寬／高／深）、`CenterX/Y/Z`（中心），全部 `float`。
