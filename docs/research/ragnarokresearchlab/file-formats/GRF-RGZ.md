# GRF（封存檔）與 RGZ（patch）

來源：`docs/file-formats/GRF.md`、`docs/file-formats/RGZ.md`、`src/pages/tools.md`

## GRF 概念

類似 ZIP 的虛擬檔案系統容器：串流載入資產、選用壓縮／加密、節省磁碟空間。與 Arcturus 的 PAK 是同一概念的早期版本。

## Arcturus PAK

幾乎等同早期 GRF。

| 欄位 | 長度 | 型別 | 說明 |
|---|---|---|---|
| `StorageBytes` | 可變 | `blob` | 壓縮後的檔案內容 |
| `FileRecords` | 可變 | `array` | 檔案記錄清單 |
| `Footer` | （原文寫 4） | `ArchiveMetadata` | 在檔尾的「header」 |

### ArchiveMetadata（位於 `EOF - sizeof(ArchiveMetadata)`）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `StartOffset` | 0 | 4 | `uint` | 第一筆 record 的相對偏移 |
| `NumRecords` | 4 | 4 | `uint` | record 數 |
| `VersionTag` | 8 | 1 | `byte` | 永遠 `0x12`（18） |

### File Record

依序（原站 offset 欄全寫 0，實際為循序）：

| 欄位 | 長度 | 型別 | 說明 |
|---|---|---|---|
| `PathStringSize` | 1 | `byte` | 路徑長（不含 null） |
| `Type` | 1 | `byte` | `1` 檔案、`2` 目錄（?）——待研究 |
| `Offset` | 4 | `int` | 相對封存檔開頭 |
| `CompressedSize` | 4 | `int` | 壓縮後大小 |
| `DecompressedSize` | 4 | `int` | 解壓後大小 |
| `FilePath` | `PathStringSize + 1` | `string` | null 結尾 |

## GRF 1.2 / 1.3

- 1.2：至少 fRO client 用過
- 1.3：至少 2003 iRO Beta client 用過
- **兩者原站都是佔位，沒有結構**

## GRF 2.0

最新 kRO 與 2004 年以後的地區版 client 使用。

### Header

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `Signature` | 0 | 15 | `string` | `"Master of Magic"`（**無** null 結尾） |
| `EncryptionKey` | 15 | 15 | `string` | byte 陣列；不加密時全 0（預設） |
| `FileTableOffset` | 30 | 4 | `uint` | file table 位置（原站：相對檔頭） |
| `ScramblingSeed` | 34 | 4 | `uint` | 似乎用於混淆 |
| `ScrambledFileCount` | 38 | 4 | `uint` | 真實 `FileCount = ScrambledFileCount - ScramblingSeed - 7` |
| `Version` | 42 | 4 | `uint` | major.minor 各 2 bytes |

> 交叉比對（非 RRL 內容）：`upstream/roBrowserLegacy/src/Loaders/GameFile.js` 實際以 `file_table_offset + header.size`（header 46 bytes）定位 file table，entry 的 `offset` 也要加 46。原站寫「relative to the start of the file」容易誤讀。

### File Table

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `CompressedSize` | 0 | 4 | `uint` | file table 壓縮大小 |
| `DecompressedSize` | 4 | 4 | `uint` | 解壓後大小 |
| `CompressedRecordHeaders` | 8 | 可變 | `blob` | zlib `inflate` |

### File Entry（解壓後的每筆記錄）

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `CompressedSize` | 0 | 4 | `uint` | 壓縮大小（zlib 參數） |
| `ByteAlignedSize` | 4 | 4 | `uint` | 實際要讀的 bytes（補齊到 8-byte 邊界） |
| `DecompressedSize` | 8 | 4 | `uint` | 原始大小 |
| `Type` | 12 | 1 | `byte` | raw／壓縮／加密（?） |
| `Offset` | 13 | 4 | `uint` | 內容在封存檔中的位置 |

原站表格**沒有列出檔名欄位**（roBrowserLegacy `GameFile.js` 顯示每筆 entry 前有 null 結尾檔名）；檔名為 EUC-KR 編碼的 Windows 路徑，見 Tools 頁轉換方式（`src/pages/tools.md`）。

讀取：把 compressed/aligned buffer 丟給 zlib `inflate`。

參考：Tiera 寫的 GRF 2.0 說明（rathena 論壇 topic 57175）。

## RGZ（patch 檔）

gzip 壓縮的 patch，用於更新 GRF。解壓後是重複的 entry：

| 欄位 | Offset | 長度 | 型別 | 說明 |
|---|---|---|---|---|
| `EntryType` | 0 | 1 | `char` | `'d'` 目錄、`'e'` 結尾、`'f'` 檔案 |
| `FileNameLength` | 1 | 1 | `uint8` | 檔名長度 |
| `FileName` | 2 | 可變 | `string` | null 結尾、最多 `FileNameLength` bytes，**CP949** 編碼 |
| `FileSize` | 可變 | 4 | `uint32` | 僅檔案 entry |
| `FileContents` | 可變 | 可變 | `blob` | 僅檔案 entry |

重複直到遇到名稱為 `"end"` 的 `'e'` entry（必為最後一筆）。參考：rAthena wiki「RGZ」。
