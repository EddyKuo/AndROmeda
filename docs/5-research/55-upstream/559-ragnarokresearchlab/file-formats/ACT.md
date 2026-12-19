# ACT（sprite 動畫）

來源：`docs/file-formats/ACT.md`；時序細節 `docs/rendering/animation-systems.md`

## 內容

ACT 存 2D sprite 的動畫資料，與 [SPR](SPR-PAL.md) 搭配使用（RO client 與 Arcturus 皆用）：

- 各狀態（通常是角色姿勢）的動畫片段（AnimationClip）
- 特殊「事件」標記：SFX 播放、觸發浮動傷害數字
- 每個 clip 的影格顯示時間

靜態圖（例如地上掉落物）通常只有一個 idle 姿勢。

## 功能

### Sprite Anchors（錨點）

新版格式支援錨點，讓一個 sprite 相對另一個 sprite 定位。遊戲大量使用：頭相對於身體，武器、盾、頭飾也是。**所有 sprite 都只錨到身體；其他錨點似乎被忽略。**

### Animation Events

每個 sprite layer（實際上是每個 frame 的 `AnimationEventID`）可指向檔尾的事件清單。已知事件：

- `atk`：開始顯示觸發「受擊硬直（flinch）」動畫那一擊的浮動傷害數字
- 任何 `.wav` 結尾的名稱：若有空的音訊聲道就播放該音效

Arcturus 或舊版 client 可能有其他事件，待研究。

## 結構（各版本）

共通外層：

```cpp
struct RagnarokACT {
    char     Signature[2];        // "AC"
    uint8_t  VersionMinor;        // 注意：minor 在前、major 在後（原因不明，與一般相反）
    uint8_t  VersionMajor;
    uint16_t AnimationClipCount;
    uint8_t  UnusedHeaderField[10];
    struct AnimationClip AnimationClips[AnimationClipCount];
    // v2.1+
    int32_t  AnimationEventCount;
    struct AnimationEvent AnimationEvents[AnimationEventCount]; // char Name[40]
    // v2.3+
    float    FrameTimes[AnimationClipCount];
};

struct AnimationClip {
    uint32_t AnimationFrameCount;
    struct AnimationFrame AnimationFrames[AnimationFrameCount];
};

struct AnimationFrame {
    uint8_t  UnusedMysteryBytes[32];
    uint32_t SpriteLayerCount;
    struct SpriteLayer SpriteLayers[SpriteLayerCount];
    int32_t  AnimationEventID;
    // v2.3+
    int32_t  SpriteAnchorCount;
    struct SpriteAnchor AnchorPoints[SpriteAnchorCount];
};
```

### SpriteLayer

| 欄位 | 型別 | 版本 | 說明 |
|---|---|---|---|
| `PositionU` | `int32` | 全部 | 位置 U |
| `PositionV` | `int32` | 全部 | 位置 V |
| `SpritesheetCellIndex` | `int32` | 全部 | SPR 內圖片索引 |
| `IsFlippedV` | `int32` | 全部 | 是否翻轉 |
| `ColorTintRed/Green/Blue/Alpha` | `uint8` ×4 | 全部 | 色調 RGBA |
| `Scale` | `float` | 2.0～2.3 | 單一縮放 |
| `ScaleU`, `ScaleV` | `float` ×2 | **2.4+**（取代 `Scale`） | 分軸縮放 |
| `RotationDegrees` | `int32` | 全部 | 旋轉角度（度） |
| `ImageTypeID` | `int32` | 全部 | 圖片類型（調色盤 / truecolor 區段） |
| `ImageWidth`, `ImageHeight` | `int32` ×2 | **2.5+** | 圖片寬高 |

### SpriteAnchor（v2.3+）

| 欄位 | 型別 | 說明 |
|---|---|---|
| `UnusedMysteryBytes` | `uint8[4]` | 未知 |
| `PositionU` | `int32` | 錨點 U |
| `PositionV` | `int32` | 錨點 V |
| `UnknownFlag` | `int32` | 未知 |

### AnimationEvent（v2.1+）

| 欄位 | 型別 | 說明 |
|---|---|---|
| `Name` | `char[40]` | 事件名稱（`atk` 或 `.wav` 檔名） |

### 版本差異整理

| 版本 | 變更 |
|---|---|
| 2.0 | 基本結構：clips → frames → layers + `AnimationEventID` |
| 2.1 | 檔尾新增 `AnimationEventCount` + `AnimationEvents[]`（`char[40]`） |
| 2.3 | frame 新增 `SpriteAnchorCount` + `AnchorPoints[]`；檔尾新增 `FrameTimes[AnimationClipCount]`（float） |
| 2.4 | layer 的 `Scale` 拆成 `ScaleU` / `ScaleV` |
| 2.5 | layer 新增 `ImageWidth` / `ImageHeight` |

（原站沒有列 2.2 的 tab。）

## FrameTimes 與時間單位

- 單位是「每顯示一格要經過幾個 tick（interval）」。
- **乘以 24 得到毫秒**。社群傳統用 ×25（最早來源是 actOR 工具的舊規格），RRL 實測推翻，結論是 24 ms，詳見 [../rendering.md#動畫時序](../rendering.md)。

## 參考實作（原站列出）

- roBrowserLegacy：`src/Loaders/Action.js`（GPL，JS）
- Korangar：`src/loaders/action/mod.rs`（MIT，Rust）
- RagLite：`Core/FileFormats/RagnarokACT.lua`（MPL，LuaJIT）
