# GR2（Granny3D 模型）

來源：`docs/file-formats/GR2.md`

## 內容

由 RAD Game Tools 專有 **Granny3D** SDK 產生的二進位資料：

- WoE 守衛、Emperium、寶箱、公會旗的 3D mesh 與貼圖
- 上述模型的骨架與姿勢動畫（每個模型每個姿勢一個檔）
- 一些未完成的 3D Novice 玩家角色殘留資料

原站只討論 RO 使用的那個版本。

## Layout

原站不重寫，指向：

- OpenGR2 wiki（arves100/opengr2）「File-Format-documentation」——推薦
- 舊 RFF 的 `GR2.MD`（可能有錯）

**截至 2023 年，沒有任何第三方實作能完全不依賴 `granny2.dll`。**

## Oodle 壓縮（勘誤）

舊文說用 Huffman table；依 RAD 的 Fabian Giesen 部落格留言，**Oodle-0 實際是 LZ77 + （推測為適應性）算術編碼**。壓縮的 GR2 segment 似乎先經算術解碼器、再經 LZ 解壓，但算術編碼細節不明。

## Data Segments（RO 一律 6 個）

資料分析推測：

1. 第 1 段總是很大（常是最大），應為資料樹主體
2. 第 2～5 段可能是幾何資料（骨架檔中沒有）
3. 2 與 3 總是一起出現、4 與 5 也是；2 > 3、4 > 5 → 可能是 vertices / indices
4. 合理猜測是頂點位置、索引、法線等依統計特性拆分
5. 最後一段很大且**不壓縮**，大概是（已壓縮的）貼圖

其他遊戲據說段數更多（未驗證）。

### Data Tracks

Oodle-0 壓縮段由多條 data track 組成，由起訖 offset 與壓縮器設定定義。範圍（`from`/`to`）在 segment header；壓縮參數與算術解碼器輸入在每個壓縮段開頭。**這些參數需要更多研究。**
