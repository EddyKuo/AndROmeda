# GAT（地圖可走性／高度）

來源：`docs/file-formats/GAT.md`；座標系見 `docs/rendering/02-coordinate-systems.md`

## 內容

- 每個 tile 的高度（4 個角的 height vector）
- 每個 tile 的地形類型旗標

可視為 2D 導航圖（概念類似 navmesh）。伺服器需要 GAT、不需要 GND；client 用 GAT 決定單位站立高度。

## Version 1.2

絕大多數地圖使用，alpha client 與 Arcturus 也是。舊版檔案前面多一個 0 byte 讓 layout 位移，其餘仍是 1.2。

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Header` | 0 | 4 | `string` | `"GRAT"` |
| `MajorVersion` | 4 | 1 | `byte` | |
| `MinorVersion` | 5 | 1 | `byte` | |
| `Width` | 6 | 4 | `int` | 地圖寬（tile） |
| `Height` | 10 | 4 | `int` | 地圖高（tile） |
| `Tiles` | 14+ | 20 each | `array` | `Width * Height` 個 tile |

### Tile

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `SouthWestAltitude` | 0 | 4 | `float` | 左下角 (0,0) |
| `SouthEastAltitude` | 4 | 4 | `float` | 右下角 (1,0) |
| `NorthWestAltitude` | 8 | 4 | `float` | 左上角 (0,1) |
| `NorthEastAltitude` | 12 | 4 | `float` | 右上角 (1,1) |
| `TerrainType` | 16 | 4 | `uint` | 地形類型 |

注意：高度值是「反向」的（世界 Y 軸為負，見 [../rendering.md](../rendering.md)）。

### 地形類型（原站標「需要更多研究」）

| 值 | 可走 | 意義 |
|---|---|---|
| 0 | 是 | 一般可走地形 |
| 1 | 否 | 阻擋 |
| 5 | 否 | 不可走但可被遠程攻擊穿越（"cliff"，snipeable） |

其他類型見 openkore wiki「Field file format」，但不確定是否影響 client 端碰撞判定。

## Version 1.3（原站標「需要更多研究」）

layout 不變，但 `TerrainType` 內嵌了水面旗標：

- 1.2 中阻擋的水 tile 存為 `0x01000000`（原站寫法，值為 1）
- 1.3 中同一值存為 `0x01000080`（LE int，值 `-2147483647`）
- 用遮罩取出 `0x08`（`0000 1000`）元件即為 `IsWaterTile`（原站原文如此；照位元組順序看實際是最高位 byte 的 `0x80`，原文描述略有歧義，實作時請以檔案驗證）

所有 1.3 的水 tile 都有這個旗標，但**拿它做什麼還不清楚**。
