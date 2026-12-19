# File Formats 總覽

來源：`docs/file-formats/01-index.md`（路徑相對於 `upstream/ragnarokresearchlab.github.io/`）

這一類描述 RO client（以及部分 Arcturus）自訂檔案格式的二進位結構，目的是能把檔案解碼成記憶體中的表示。渲染（怎麼把解碼後資料畫出來）另見 [../rendering.md](../rendering.md)。

## 單位與資料型別約定

- 偏移與長度單位都是 byte（除非另註）
- 所有數字皆 **little-endian**
- boolean：0 為 `FALSE`，其他為 `TRUE`

| 型別 | 大小 | 說明 |
|---|---|---|
| `boolean` | 1 | 單一 byte，只存旗標 |
| `byte` | 1 | 8-bit 無號整數（數值用途，非字元） |
| `ushort` | 2 | 16-bit 無號 |
| `short` | 2 | 16-bit 有號（二補數） |
| `float` | 4 | IEEE 754 單精度 |
| `int` | 4 | 32-bit 有號 |
| `uint` | 4 | 32-bit 無號 |
| `char` | 1 | ASCII 定長字元 |
| `string` | 可變 | 定長、null 結尾或計數字串（依欄位說明） |
| `struct` | 可變 | 有自己 layout 的結構（另列表） |
| `blob` | 可變 | 不透明二進位（交給第三方函式庫處理，例如 zlib） |
| `array` | 可變 | 定長陣列，大小可能只是隱含的 |

原站提醒：**很多欄位的確切型別其實未知，只是依「野生」檔案推測。**

部分頁面（ACT、SPR、IMF、ADP）改用 C struct 形式描述，型別為 `int32_t`、`uint8_t` 等。

## 各格式完成度

| 格式 | 用途 | 原站狀態 | 本資料夾 |
|---|---|---|---|
| ACT | 2D sprite 動畫 | 完整（v2.0～2.5） | [ACT.md](ACT.md) |
| SPR | sprite 圖檔（調色盤 + truecolor） | 完整（v1.1、2.0、2.1） | [SPR-PAL.md](SPR-PAL.md) |
| PAL | 替換調色盤 | 完整（但透明規則待驗證） | [SPR-PAL.md](SPR-PAL.md) |
| GAT | 可走性／高度圖 | 1.2 完整；地形類型與 1.3 待研究 | [GAT.md](GAT.md) |
| GND | 地面網格、lightmap、水面 | 1.7～1.9 完整；1.6 無檔案 | [GND.md](GND.md) |
| RSW | 場景定義 | 2.1 完整；2.2～2.6 只列差異 | [RSW.md](RSW.md) |
| GRF | 封存檔 | PAK、2.0 完整；1.2/1.3 佔位 | [GRF-RGZ.md](GRF-RGZ.md) |
| RGZ | GRF patch | 完整 | [GRF-RGZ.md](GRF-RGZ.md) |
| GR2 | Granny3D 模型 | 指向外部文件；Oodle 細節待研究 | [GR2.md](GR2.md) |
| IMF | sprite 繪製圖層 | v1.01 結構；用途不明 | [IMF.md](IMF.md) |
| EBM | 公會徽章 | 完整（就是 zlib 壓的 BMP） | [misc.md](misc.md) |
| EZV、LUB、RSM、STR | — | **只有佔位頁，沒內容** | [misc.md](misc.md) |
| ADP、INI、RMA、RSA、RSX、SCR | Arcturus 格式 | ADP 有內容，其餘佔位 | [../arcturus.md](../arcturus.md) |

注意：**RSM（3D 模型）與 STR（特效動畫）在 RRL 完全沒有內容**，要研究得看 roBrowserLegacy 等實作（原站 RSW、座標系頁有提到 RSM 但沒寫結構）。
