# Arcturus

來源：`docs/arcturus/`（`01-index.md`、`ADP.md`、`INI.md`、`RMA.md`、`RSA.md`、`RSX.md`、`SCR.md`）

《Arcturus: The Curse and Loss of Divinity》是 RO 的前身（同為 Gravity），很多 RO 格式源自這裡。總覽頁的 Objectives / Limitations / Prerequisites **全是佔位**。

## 與 RO 共用或相關的格式（散見各格式頁）

- **SPR 1.1**：只在 Arcturus 出現（`maria.spr` 殘留）
- **ACT**：Arcturus 也用；可能有其他動畫事件，待研究
- **GAT 1.2**：Arcturus 也用
- **GND 無版本格式**：Arcturus 與 iRO alpha
- **PAK** ≈ 早期 GRF（`VersionTag` 0x12）
- **RSW**：參照的其他檔案（GAT、GND 以外）只在 Arcturus 使用；`MapBoundaries` 可能是 Arcturus 用
- **IMF**：Arcturus 似乎完全沒用

## 日版 DVD 中出現的副檔名

```
act atk bmp coonmt01 dat db flc fnt gat gnd htm ico ini itm jp kr lnk mag
mariaspr mon pix rma rsa rsm rsp rsw rsx scr skl spr tga tmp txt wav zip
```

產生方式：`find . -type f -exec basename {} \; | sed 's/.*\.//' | sort | uniq > extensions.txt`

- `mariaspr` 其實是 `maria.spr`（SPR 1.1 殘留）
- `coonmt01` 是重複的 8-bit BMP

## ADP（背景音樂，`ADP.md`）

```cpp
struct ArcturusADP {
    uint32_t StartingOffset;              // header 長度，永遠 16
    uint32_t NumSamplesPerSecond;         // 永遠 22050
    uint32_t NumInterleavedAudioChannels; // 永遠 2（立體聲，左右交錯）
    uint32_t AudioStreamSizeInBytes;      // 每聲道解碼後 bytes（見下例）
    uint8_t* CompressedAudioStream;       // 4-bit ADPCM
};
```

- `NumSamplesPerSecond`：原文說 22050「對應 CD 的 44.1 kHz」；每個 `int16_t` 樣本 2 bytes
- 例 `002.adp`：`AudioStreamSizeInBytes` = 5,232,022（`96 D5 4F 00`）；檔案 2,616,027 bytes；ADPCM 串流 = 2,616,027 − 16 = 2,616,011 = 5,232,022 / 2；讀完應無剩餘 bytes
- 立體聲時**每 byte = 一組（LEFT, RIGHT）4-bit 樣本**

### 編碼：IMA ADPCM

- 依官方 IMA ADPCM 規格 6.2「4-bit ADPCM to 16-bit Linear Decompression」參考實作
- 初值 `index = 0`、`stepsize = 7`；`indexTable[16] = {-1,-1,-1,-1,2,4,6,8, -1,-1,-1,-1,2,4,6,8}`；`stepsizeTable[89]`（7 … 32767）
- 每個 sample：`difference` 依 bit 4/2/1 累加 `stepsize`、`stepsize>>1`、`stepsize>>2`，再加 `stepsize>>3`；bit 8 為符號；`newSample += difference` 並 clamp 到 int16；`index += indexTable[sample]` clamp 到 0～88；更新 `stepsize`
- 原理說明可參考 Dialogic/OKI ADPCM 規格
- ADPCM 誤差會累積，實作細節必須完全正確（除錯時注意保護聽力）
- 規格後面的範例不正確，原站已省略

### 未解問題（原站列出）

1. predictor 是否有種子值不清楚（測試中看不出差別）
2. 超出 16-bit 應 hard clip，但有時聽起來突兀
3. ADP 版音質普遍不如 MP3 版 OST
4. 遊戲播放前是否修改樣本，值得研究
5. 建議與遊戲內實際音訊（或錄影）逐首比對

輸出波形與官方 OST 很接近，但仍有差異（圖 `002.both.png`，第 2 首 "The Innocents"）；差異是否僅來自不同壓縮方式尚不確定。

## 佔位格式（無內容）

`INI`、`RMA`、`RSA`、`RSX`、`SCR`——原站各只有一個佔位頁（注意：slug 掛在 `/file-formats/ini` 等路徑下，但檔案放在 `docs/arcturus/`）。
