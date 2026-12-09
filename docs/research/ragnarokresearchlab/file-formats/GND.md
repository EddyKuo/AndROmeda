# GND（地面網格）

來源：`docs/file-formats/GND.md`；幾何重建與 lightmap 用法見 `docs/rendering/03-ground-mesh.md`、[../rendering.md](../rendering.md)

## 內容

- 地圖全部地表幾何（靜態地形）
- diffuse 貼圖清單與 UV
- vertex color 與預先烘焙的 lightmap（含 ambient occlusion / "shadowmap"）
- 新版（1.8+）也包含水面設定（原本在 RSW）

不含 3D 模型、sprite 等裝飾。

## 版本總覽

| 版本 | 使用處 | 重點 |
|---|---|---|
| 無版本 | Arcturus、iRO alpha | 無 header；cube 直接存貼圖 ID，沒有 surface 間接層 |
| 1.5 | iRO alpha 部分地圖 | 同 1.7，但 lightmap 格式（PixelFormat/Width/Height）是**全域**一份 |
| 1.6 | **沒有已知檔案** | 只有 FlavioJS 的未驗證資料 |
| 1.7 | 現代 client 大多數地圖 | 基準版本 |
| 1.8 | | 1.7 + 檔尾附水面設定（實際上只有一個水面） |
| 1.9 | 例：episode 19 的 `icecastle.gnd` | 1.7 + 水面設定；多水面 `u*v` 個完整結構 |

## 無版本（Arcturus & iRO Alpha）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `TextureCount` | 0 | 4 | `int` | diffuse 貼圖數 |
| `Width` | 4 | 4 | `int` | cube grid 寬 |
| `Height` | 8 | 4 | `int` | cube grid 高 |
| `TexturePaths` | 12 | 80 each | `array` | `TextureCount` 個 null 結尾字串 |
| `GroundMeshCubes` | 可變 | （原文寫 28） | `array` | `Width*Height` 個 |

### Cube（無版本）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `UpwardsFacingTexture` | 0 | 4 | `int` | 上方 `GROUND` 貼圖 ID |
| `NorthernWallTexture` | 4 | 4 | `int` | 北牆貼圖 ID |
| `EasternWallTexture` | 8 | 4 | `int` | 東牆貼圖 ID |
| `BottomLeftHeight` | 12 | 4 | `float` | 左下高度 |
| `BottomRightHeight` | 16 | 4 | `float` | 右下高度 |
| `TopLeftHeight` | 20 | 4 | `float` | 左上高度 |
| `TopRightHeight` | 24 | 4 | `float` | 右上高度 |
| `VertexColor` | 28 | 4 | `int` | ARGB（存成 BGRA），左下頂點 |
| TBD | 32 | 4 | `int` | 用途不明，似乎總是 `1` |
| `TextureCoordinates` | 36 | 32 | `float` | UV，格式同 1.7 |

> 備註：依欄位計算每個 cube 是 68 bytes，與上表 `GroundMeshCubes` 標示的 28 不一致（原站表格疑似沿用 1.7 數字）。實作時以欄位為準並用檔案驗證。

## Version 1.7

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Header` | 0 | 4 | `string` | `"GRGN"` |
| `MajorVersion` | 4 | 1 | `byte` | |
| `MinorVersion` | 5 | 1 | `byte` | |
| `Width` | 6 | 4 | `int` | cube grid 寬 |
| `Height` | 10 | 4 | `int` | cube grid 高 |
| `Scale` | 14 | 4 | `float` | 幾何縮放（**永遠 `10`**） |
| `TextureCount` | 16（原文） | 4 | `int` | 貼圖數 |
| `TexturePathLength` | 20（原文） | 4 | `int` | 每條路徑長度（**永遠 `80`**） |
| `TexturePaths` | 24+（原文） | 80 each | `string` | null 結尾，丟棄後面垃圾 byte |
| `LightmapSliceCount` | 可變 | 4 | `int` | lightmap slice 數 |
| `LightmapSlices` | 可變 | 268 each | `struct` | AO + lightmap 點陣 |
| `SurfaceCount` | 可變 | 4 | `int` | textured surface 數 |
| `SurfaceDefinitions` | 可變 | 56（原文） | `array` | surface 藍本 |
| `GroundMeshCubes` | 可變 | 28 each | `array` | `Width*Height` 個 |

> 備註：`Scale` 在 offset 14、長 4，下一欄應在 18；原站寫 16/20/24 疑似筆誤。依序讀取即可，不要依賴原文 offset。

### Lightmap Slice（1.7，每個 268 bytes）

| 欄位 | 長度 | 型別 | 說明 |
|---|---|---|---|
| `PixelFormat` | 4 | `int` | 通常 `1`；**似乎被忽略**，實際總是 8-bit RGBA（存成 ARGB） |
| `Width` | 4 | `int` | 永遠 `8` |
| `Height` | 4 | `int` | 永遠 `8` |
| `ShadowmapPixels` | 64 | `array` | `8*8` AO 強度值（1 byte/像素） |
| `LightmapPixels` | 192 | `array` | `8*8` lightmap 顏色（3 bytes/像素，原文稱 specularity values） |

（4+4+4+64+192 = 268。原站 offset 欄位寫 4/8/12/16/16，不精確，依序讀即可。）

1.5 版：`PixelFormat`、`Width`、`Height` 只出現一次，放在 `LightmapSliceCount` 之後；每個 slice 只含像素資料。

### Textured Surface

| 欄位 | Offset（原文） | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `TextureCoordinates` | 0 | 32 | `float[8]` | UV（順序見下） |
| `Texture` | 32 | 2 | `short` | diffuse 貼圖 ID（`-1` = 無） |
| `LightmapSlice` | 36 | 2 | `ushort` | lightmap slice ID |
| `VertexColor` | 40 | 16（原文） | `array` | BGRA `byte` 色，surface 左下頂點 |

> 備註：原站 offset/長度與 `SurfaceDefinitions` 56 bytes 自相矛盾。交叉比對 `upstream/roBrowserLegacy/src/Loaders/Ground.js`（非 RRL 內容）：8 個 float UV + `texture`（ushort）+ `light`（ushort）+ 4 個 `uint8` 色（B,G,R,A）= **40 bytes**。

### UV 順序

`bottomLeftU, bottomRightU, topLeftU, topRightU, bottomLeftV, bottomRightV, topLeftV, topRightV`
方向相對於所屬 cube：bottomLeft = 西南、topRight = 東北。

### Cube（1.7）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `BottomLeftHeight` | 0 | 4 | `float` | 左下高度（world units） |
| `BottomRightHeight` | 4 | 4 | `float` | |
| `TopLeftHeight` | 8 | 4 | `float` | |
| `TopRightHeight` | 12 | 4 | `float` | |
| `UpwardsFacingSurface` | 16 | 4 | `int` | 上方 surface ID |
| `NorthernWallSurface` | 20 | 4 | `int` | 北牆 surface ID |
| `EasternWallSurface` | 24 | 4 | `int` | 東牆 surface ID |

## Version 1.8：水面設定附加於檔尾

1.7 全部內容不變，後面加：

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `WaterLevel` | 0 | 4 | `float` | 預設水面高度（至少一個） |
| `WaterType` | 4 | 4 | `int` | 水面貼圖 ID（tiled） |
| `WaveHeight` | 8 | 4 | `float` | 波動振幅 |
| `WaveSpeed` | 12 | 4 | `float` | 波動相位（速度） |
| `WavePitch` | 16 | 4 | `float` | 曲面彎曲度（度），曲線原點 |
| `TextureCyclingInterval` | 20 | 4 | `int` | 每幾個 frame 換下一張貼圖 |

這 24 bytes 與 RSW（2.6 以前）的水面設定相同。接著：

1. `NumWaterPlanesU`（`int`，永遠 1）
2. `NumWaterPlanesV`（`int`，永遠 1）
3. 一個 `float` `WaterLevel`（與上面相同）

若有多個值推測是各平面的 `WaterLevel`，但實際沒出現過。

## Version 1.9

1.7 + 基本水面設定，然後：

1. `NumWaterPlanesU`（**不一定是 1**）
2. `NumWaterPlanesV`（**不一定是 1**）
3. 上表完整水面結構重複 `u * v` 次

原本那份基本設定的用途不明，作者猜是 `(u, v)` 都為 0 時的 fallback（待研究）。
