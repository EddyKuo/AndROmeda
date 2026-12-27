# OpenKore 原始碼 Review（索引＋總覽）

> 研究期間：2022-12 起閱讀封包與外掛架構｜最近同步：`upstream/openkore/`（唯讀 clone；review 時 HEAD 為 `c8f81e8`，2026-12-03 `fix(teleport): skip automatic teleports while dead (#4608)`）。
> 本資料夾所有文件中的路徑，除非特別註明，皆為**相對於 openkore repo 根目錄**的路徑。
> 只寫有在檔案裡看到的內容；推論處會標「（推論）」。

## 一句話定位

OpenKore 是用 Perl 寫的 Ragnarok Online（RO）**自訂 client ＋自動化機器人**，跨平台（Windows / Linux / macOS），GPLv2。它自己實作 RO 的 TCP 協定（login → char → map 三段式），不需要官方 client 就能連線；也能用 X-Kore 模式掛在官方 client 旁邊（DLL 注入或 proxy）。

（`README.md`、`openkore.pl`、`src/Network/*`）

## 文件索引

| 檔案 | 內容 |
|---|---|
| [architecture.md](architecture.md) | 進入點（`openkore.pl` / `start.pl`）、主迴圈狀態機、模組分層、全域變數、Interface、Bus |
| [network-protocol.md](network-protocol.md) | **重點**：PacketParser／Receive／Send 封包表、serverType 繼承樹、recvpackets.txt、MessageTokenizer、Message ID 加密、sync_ex / shuffle、padded packets、登入流程、Poseidon（GameGuard）、XKore 1/2/3、NetRedirect.dll |
| [client-facing-notes.md](client-facing-notes.md) | 專門整理「跟官方 client／官方伺服器協定」相關的事實：支援伺服器清單、各服差異實作、client 版本日期、注入方式、obfuscation、GAT→fld2 |
| [config-and-tables.md](config-and-tables.md) | `control/`（config.txt、sys.txt、timeouts.txt…）與 `tables/`（servers.txt、packetlist.txt、recvpackets、sync/shuffle、各語系資料表） |
| [ai-and-automation.md](ai-and-automation.md) | AI 狀態（OFF/MANUAL/AUTO）、`@ai_seq`、`AI::CoreLogic::iterate` 處理順序、Task 框架與 TaskManager、Actor 模型、Slave（生命體／傭兵） |
| [settings-and-hunting-loop.md](settings-and-hunting-loop.md) | 設定方式、打怪與撿東西、回城循環、失敗後怎麼復原，以及和 ro-agent 的比較與實測時間（版本 `da7c87dfb`） |
| [field-format.md](field-format.md) | `.fld2` / `.fld2.gz` 格式、tile 位元旗標、`.weight` / `.dist`、`fields/tools/gat_to_fld2.pl` 從 client GAT/GND/RSW 轉檔 |
| [plugins.md](plugins.md) | 外掛系統（`Plugins.pm` hook 機制）、`plugins/` 內建外掛一覽（含 LatamChecksum、OTP、eventMacro、macro） |
| [build-and-test.md](build-and-test.md) | Makefile → SCons、XSTools（C/C++ XS 模組）、NetRedirect.dll 建置、單元測試、GitHub Actions CI、發佈腳本 |

## Repo 頂層結構

| 路徑 | 說明 |
|---|---|
| `openkore.pl` | 主程式進入點（`__start()`） |
| `start.pl` | Win32 PerlApp 打包用的 launcher 腳本（編譯成 `start.exe` / `wxstart.exe` 等） |
| `start.exe`, `wxstart.exe`, `tkstart.exe`, `vxstart.exe`, `winguistart.exe`, `start-poseidon.exe` | 預編譯的 Windows launcher |
| `XSTools.dll`, `NetRedirect.dll` | 預編譯的 Windows 原生模組；後者是 XKore 1 注入官方 client 用的 DLL |
| `src/` | 全部 Perl 模組與 C/C++ 原始碼（`src/auto/XSTools/`） |
| `control/` | 使用者設定檔（config.txt 等） |
| `tables/` | 遊戲資料表與協定表（servers.txt、recvpackets、items…），依伺服器分子資料夾 |
| `fields/` | 地圖可走性資料（`.fld2.gz`，共約 1,310 個，含子資料夾） |
| `plugins/` | 內建外掛；`plugins/needs-review/` 為未維護的舊外掛 |
| `tools/` | 輔助腳本（`rgz.pl`、`patch.pl`、`console.pl`、`lua32`） |
| `mapview.pl` | 地圖檢視工具 |
| `script-launcher/` | Windows launcher 的 C++ 原始碼與產生器 |
| `Makefile`, `SConstruct`, `makedist.sh` | 建置與打包 |
| `.github/workflows/build_XSTools.yml` | CI |

## 規模速覽（以 `wc -l` 等實測）

- `src/Network/Receive.pm` 13,251 行（所有接收封包 handler 的共用實作）
- `src/Network/Send.pm` 3,684 行
- `src/Network/Receive/ServerType0.pm` 1,646 行、約 674 筆封包定義
- `src/Network/Receive/kRO/` 與 `src/Network/Send/kRO/` 各 237 個依 client 日期命名的類別（Sakexe 74、RagexeRE 148、Ragexe 15）
- `src/AI/CoreLogic.pm` 4,331 行、`src/Commands.pm` 9,177 行、`src/Misc.pm` 7,302 行
- `tables/packetlist.txt` 3,108 行（2004 年以來封包歷史，對照 Aegis 名稱與 Hercules 函式）
- `tables/servers.txt` 29 個伺服器區段（17 個可用、12 個標記 dead）

## 最重要的觀察（摘要）

1. **協定實作 = 「封包表 + handler 名稱」分離**：每個 serverType 類別只覆寫 `packet_list`（switch → [handler, unpack 格式, 欄位名]）與 `packet_lut`（handler → 送出用的 switch），真正邏輯都在 `Network::Receive` / `Network::Send`。詳見 [network-protocol.md](network-protocol.md)。
2. **兩棵繼承樹**：`ServerType0` 樹（數字型 serverType 與多數官方國別如 twRO、tRO、bRO、ROla、Zero）與 `kRO` 依 client 日期的長鏈（`Sakexe_0 → … → RagexeRE_2021_11_03 → laRO`）。
3. **封包長度不寫死在程式**：由 `tables/<server>/recvpackets.txt` 提供，由外部「Packet Extractor」從 client 抽出（檔頭註記）；repo 內只有從 eAthena `packet_db.txt` 轉換的腳本 `tables/eA/packet_db2recvpackets`。
4. **反外掛對策**：Message ID 加密（LCG XOR）、sync_ex 對照表、shuffle 表、padded packets（C++ 16 種雜湊演算法）、Poseidon 轉送 GameGuard 查詢給真 client、LatamChecksum 外掛（CRC8 附加位元組）。
5. **小落差**：servers.txt 的 `[European - euRO: Revo Classic]` 設 `serverType euRO`，但 `src/Network/Receive/`、`Send/` 沒有 `euRO.pm`（只有 `tables/euRO/`）；`control/config.txt` 註解寫 XKore「proxy = true proxy」，程式實際判斷字串 `"3"`。
6. **官方服現況**：`README.md` 的表格把 aRO、bRO、cRO、euRO、iRO、idRO、jRO、kRO、laRO、ROla、ruRO、tRO、twRO 全部列為 **Not working**，各自標示保護機制（EAC、nProtect、CheatDefender、Frost Security、Custom）。程式碼也有偵測 EAC 封包 `0A7B` 後直接結束的邏輯。
