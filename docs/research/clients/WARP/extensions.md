# WARP Extensions

> 定義：`upstream/WARP/Extensions.yml`；實作：`upstream/WARP/Scripts/Extensions/*.qjs`。
> Extension 和 patch 不同：它**不修改 exe**，而是讀取已載入的 client 並輸出檔案（預設放 `OUTDIR` = `upstream/WARP/Outputs/`）。函式名稱 = `Extensions.yml` 的 key。
> `Extensions.yml` 末尾有一個被註解掉的 `Trial` extension（「Just intended for some trials with Exe & Warp」）。

| Extension ID | 標題 | 作者 | 實作 | 輸出 |
|---|---|---|---|---|
| `GetPacketKeys` | Get Packet Keys | Neo-Mind | `Scripts/Extensions/GetPacketKeys.qjs` | `Outputs/PacketKeys_<client 檔名>.txt` |
| `ExtractTxtNames` | Extract txt file names | （未填） | `Scripts/Extensions/ExtractTxtNames.qjs` | `Outputs/loaded_Txt_files_<client>.txt` |
| `ExtractMsgStrings` | Extract msgstringtable | Neo-Mind | `Scripts/Extensions/ExtractMsgStrings.qjs` | `Outputs/msgStringTable_<client>.txt` |
| `DumpImportTable` | Dump Import Table | Neo-Mind | `Scripts/Extensions/DumpImportTable.qjs` | `Outputs/importTable_Dump_<client>.txt` |
| `GenMapEffectPlugin` | Generate MapEffect Plugin [Expt.] | Neo-Mind | `Scripts/Extensions/GenMapEffectPlugin.qjs` | `rdll2_<client>.asi` ＋ `Outputs/client_<client>.h` |

另外，CHANGELOG 2021-08-19 提到工具有一個「inbuilt extension for converting NEMO profiles to WARP session files」——內建在工具本體，不在 `Scripts/Extensions/`。

---

## 1. GetPacketKeys — 取出封包混淆 key

- 呼叫 `PACKET.load()`（`upstream/WARP/Scripts/Init/Packet.mjs`）取得 client 的三把 key。
- 若 key setter 是「Virtual」型（被虛擬化保護），且 `Assigner` 處已被改成 `JMP`（表示是被 WARP patch 過的 client），就跟著 JMP 找到三個 `mov [reg+disp], imm32` 直接讀新 key——所以**對已 patch 的 client 也能取 key**（CHANGELOG 2021-06-03）。
- 輸出格式：

```
Extracted with WARP
===================
Client: <路徑>
BuildDate: <日期>
Packet Keys : (0x..., 0x..., 0x...)
```

用途：私服 server 端（如 rAthena／Hercules 的 packet key 設定）要跟 client 的 key 一致。

## 2. ExtractTxtNames — 列出 client 內嵌的 .txt 檔名

- `Exe.FindTextN(".txt", CASE_INSENSITIVE, PHYSICAL, false)` 找到所有 `.txt` 結尾，再往前找 `00`（NULL）或 `40`（`@`）當字串起點，擷取完整檔名寫出。
- 用途：了解這個 client 版本會讀哪些 txt 資料表（如 `msgStringTable.txt`、`questID2display.txt`、`mp3NameTable.txt`…）。

## 3. ExtractMsgStrings — 匯出內嵌的 msgstringtable

- 找 `msgStringTable.txt` 字串 → 找到它被 PUSH 的地方 → 在附近（依 VC6／VC9–11／VC14.16／2022+ 不同 pattern）找出**訊息字串查找表（LUT）**的位址。
- 表格結構（由迴圈寫法得知）：每筆 8 bytes = `{ int32 index, char* string }`，index 從 0 遞增，讀到 index 不連續就停。
- 可選擇套用翻譯對照檔（預設 `Inputs/MsgStrMap_EN.yml`，13109 行，`find` 為 CP949 位元組、`replace` 為英文），否則把換行轉義成 `\n`、`\r`。
- 每行以 `#` 結尾寫出（即 msgstringtable.txt 的格式）。
- 搭配 patch `MsgStrings`（強制 client 讀外部 `msgstringtable.txt`）使用。

## 4. DumpImportTable — 匯出 Import Table

- 走訪 PE 的 `IMAGE_IMPORT_DESCRIPTOR` 與 `IMAGE_THUNK_DATA`：值為 0 表結尾；正值指向 Hint+函式名；負值（最高位元 1）表以序號匯入。
- 2022-10-05 修正：某些 client 的 LUT 位址為 0 的情況（CHANGELOG）。
- 用途：看 client 匯入了哪些 DLL（例如 `aossdk.dll` HackShield、`CDClient.dll` Cheat Defender、`ws2_32.dll`）。

## 5. GenMapEffectPlugin — 產生 Curiosity 的 MapEffect 外掛 [實驗性]

- 以 `Inputs/rdll2.asi`（8192 bytes 的範本 DLL，二進位，未讀內容）為模板，把目前 client 的位址填進去，輸出 `rdll2_<client>.asi`（放進 client 目錄由 ASI loader 載入）。
- 擷取的 client 內部位址（同時寫成 C 標頭 `client_<client>.h` 供參考）：
  - `G_WEATHER`（`g_Weather`）、`G_RENDERER`（`g_renderer`）、`G_USEEFFECT`（`g_useEffect`）
  - `CWeather::LaunchCloud / LaunchSnow / LaunchMaple / LaunchSakura / LaunchPokJuk / LaunchNight` 函式位址
  - `CGameMode::Initialize` 與 `CGameMode::OnInit` 的進入／離開點、clear color 位移
- 找法：以硬編碼的地圖名稱當錨點——`xmas_fild01.rsw`、`gef_fild07.rsw`、`yuno.rsw`（見下方 client 行為說明）。
- 可選擇把 `Inputs/mapeffecttable.txt` 複製到 `data/`。該表格式：`MAP_NAME [TAB] CLEAR_COLOR(0xAARRGGBB) [TAB] WEATHER_EFFECT [TAB] PARAM`，效果有 `sky`、`snow`、`maple`、`sakura`、`pokjuk`（煙火）、`night`、`none`；`sky` 的 PARAM 支援 0–5、7–9（白雲、紅霧、黑雲、粉紅雲、星光等）。

→ 從這個 extension 可以推得：**官方 client 的地圖天氣效果是硬編碼在 `CGameMode::Initialize` 裡、依地圖名稱比對決定的**（詳見 [client-facing-notes.md](client-facing-notes.md)）。
