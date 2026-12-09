# SPR（sprite 圖檔）與 PAL（調色盤）

來源：`docs/file-formats/SPR.md`、`docs/file-formats/PAL.md`

## SPR 內容

- 遊戲中（世界內或 UI）的 sprite、icon 等圖片
- **BMP segment**：索引色圖片 + 調色盤
- **TGA segment**：truecolor 圖片，每像素有 alpha

本質是 spritesheet，搭配 [ACT](ACT.md) 做動畫。

### 調色盤

- BMP segment 每 byte 是調色盤索引（最多 256 色）
- **索引 0 永遠是（透明）背景色，不管它的 alpha 值**
- 其他 alpha 值不支援，應忽略
- SPR 內附的是預設調色盤，可載入 PAL 檔換色

### RLE（v2.1+）

只壓縮「0（背景）」的連續 run：

- `00 05` = 輸出 5 個 0
- 非 0 的 byte 原樣輸出（`65 66 67` → `65 66 67`）
- 單一個 0 也要寫成 `00 01`；**`00 00` 不合法**

> 與 roBrowserLegacy 的差異：RRL 說 `00 00` 不合法（`upstream/ragnarokresearchlab.github.io/docs/file-formats/SPR.md`），roBrowserLegacy `src/Loaders/Sprite.js` 的 `readIndexedImageRLE` 則把 `00 00` 解成兩個 0、`00 n` 解成 n 個 0，不檢查長度。ro_core 採 roBrowserLegacy 的寬鬆讀法，資料不夠補 0、超出就截掉。

TGA segment 不用 RLE（像素是 ABGR，重複少）。

### 透明

- BMP 調色盤 alpha 一律忽略；RGBA 為原值、非 premultiplied
- 索引 0 是背景色，**載入時要手動清成透明**

## SPR 結構

```cpp
struct RagnarokSPR {
    char     Signature[2];          // "SP"
    uint8_t  VersionMajor;          // RRL：major 在前（與 ACT 相反）；roBrowser 讀法相反，見下方說明
    uint8_t  VersionMinor;
    uint16_t BitmapImageCount;
    uint16_t TrueColorImageCount;   // v2.0+
    // v1.1/2.0: BitmapSprite[]；v2.1: CompressedBitmapSprite[]
    ...  BitmapSprites[BitmapImageCount];
    struct TrueColorSprite TrueColorSprites[TrueColorImageCount]; // v2.0+
    struct PaletteColor BitmapColors[256];
};

struct BitmapSprite {               // v1.1, v2.0
    uint16_t ImageWidth;
    uint16_t ImageHeight;
    uint8_t  PaletteIndices[ImageWidth * ImageHeight];
};

struct CompressedBitmapSprite {     // v2.1
    uint16_t ImageWidth;
    uint16_t ImageHeight;
    uint16_t CompressedBufferSize;
    uint8_t  CompressedPaletteIndices[CompressedBufferSize]; // RLE
};

struct TrueColorPixel  { uint8_t Alpha, Blue, Green, Red; };  // ABGR
struct TrueColorSprite { uint16_t ImageWidth, ImageHeight; TrueColorPixel PixelBuffer[W*H]; };
struct PaletteColor    { uint8_t Red, Green, Blue, Alpha; };   // RGBA
```

> 版本位元組順序兩方說法不同：RRL 結構寫 `VersionMajor` 在前（`upstream/ragnarokresearchlab.github.io/docs/file-formats/SPR.md`）；roBrowserLegacy `src/Loaders/Sprite.js` 以 `readUByte() / 10 + readUByte()` 計算版本，也就是 minor 在前。ro_core 照 minor 在前讀，2026-10-02 twRO 的 40,171 個 SPR 都能正確解析（見 [docs/project/11-ro-core-progress.md](../../../project/11-ro-core-progress.md)）。

### 版本差異

| 版本 | 變更 | 使用處 |
|---|---|---|
| 1.1 | 只有 BMP segment + 調色盤 | **只在 Arcturus**，任何已知 RO client 都沒用 |
| 2.0 | 新增 `TrueColorImageCount` 與 TGA segment | RO |
| 2.1 | BMP segment 改為 RLE 壓縮（多 `CompressedBufferSize`） | RO |

### 欄位備註

- `Signature`：必為 `"SP"`
- `BitmapSprites`：尺寸 `(-1, -1)` 表示無效圖片（單一空白像素），可丟棄
- `BitmapColors`：等同 PAL 檔內容；alpha 可丟
- `TrueColorSprites`：ABGR 原始像素，**會使用 alpha**

參考實作：roBrowserLegacy `src/Loaders/Sprite.js`、Korangar `src/loaders/sprite/mod.rs`、RagLite `Core/FileFormats/RagnarokSPR.lua`。

## PAL

- 256 個 8-bit RGBA 顏色，與 SPR 檔尾的預設調色盤**格式完全相同**；結構見上方 `ColorPalette` / `BitmapColors`
- client 可把 PAL 換進來取代預設調色盤（特定調色盤對應特定 sprite）
- 「SPR 1.1 以上都附預設調色盤」——即全部 SPR 都有

### Alpha 規則（部分未驗證）

- 索引 0 的顏色視為透明背景色（常見為紅、綠或洋紅）
- 「接近」透明色的顏色**可能**也被當透明（原站明確標為未驗證）
- 調色盤中的 alpha 值似乎被忽略
- 原站引用舊 RFF 的 PAL.MD 作為可能作法，但提醒可能不正確
