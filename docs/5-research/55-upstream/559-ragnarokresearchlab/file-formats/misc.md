# 其他格式：EBM，以及佔位頁 EZV / LUB / RSM / STR

## EBM（公會徽章）

來源：`docs/file-formats/EBM.md`、`src/pages/tools.md`

- 專用於公會徽章
- 就是用標準 zlib DEFLATE 壓縮的 **BMP** 檔，二進位 layout 不重要
- 解法：`zlib.inflateSync(buffer)` → 寫成 `.bmp`（Tools 頁有 Node.js 範例）

## 佔位頁（原站沒有任何內容）

下列頁面在原站只有「This section is a placeholder」：

| 格式 | 原始檔 | 備註 |
|---|---|---|
| EZV | `docs/file-formats/EZV.md` | 無內容 |
| LUB | `docs/file-formats/LUB.md` | 無內容（一般認知是編譯過的 Lua bytecode，但原站沒寫） |
| RSM | `docs/file-formats/RSM.md` | 無內容。其他頁提到：RSW 用 RSM 模型實例（`ModelFile`、`NodeName`）；RSM 座標系 Y/Z 軸互換；也提到 RSM2 存在 |
| STR | `docs/file-formats/STR.md` | 無內容 |

要研究 RSM / STR，需改看 roBrowserLegacy（`src/Loaders/`）、Korangar、BrowEdit 等實作。
