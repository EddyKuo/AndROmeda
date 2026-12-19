# IMF（sprite 繪製圖層）

來源：`docs/file-formats/IMF.md`

## 內容

決定 sprite 繪製順序的圖層，與 SPR、ACT 合用，畫世界中的 2D 物件或 UI。

- 用 IMF 畫的 sprite 已知會出錯（例如角色選擇畫面可觀察到）
- 看起來有些多餘、用處有限，**需要更多研究**
- Arcturus 似乎完全沒用 IMF

## 結構（v1.01，現代 client 唯一已知版本）

```cpp
struct AnimationFrameLayer {
    int32_t Index;
    int32_t OriginU;
    int32_t OriginV;
};

struct SpriteDrawLayer {
    int32_t AnimationFrameCount;
    struct AnimationFrameLayer FrameLayers[AnimationFrameCount];
};

struct RagnarokIMF {
    float   Version;          // ≈ 1.0099999904632569（即 float 的 1.01）
    int32_t Checksum;
    int32_t DrawLayerCount;
    struct SpriteDrawLayer DrawLayers[DrawLayerCount];
};
```

- `DrawLayers`：推測類似 CSS `z-index`，但實際 sprite 繪製方式不明。
- `Checksum`：原站沒說明用途。

參考實作：Dolori `src/Files/ImfRes.cpp`（GPL，C++）、RagLite `Core/FileFormats/RagnarokIMF.lua`（MPL）。原站說大概沒有其他實作，因為用處有限。
