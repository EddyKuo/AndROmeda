# 521 Client 的版本與支援範圍

## 1. 官方 client 的幾條線

| 線 | exe 名稱慣例 | 判斷依據 | 來源 |
|---|---|---|---|
| Main | `YYYY-MM-DD[a-c]Ragexe` | — | 各伺服器的註解 |
| Renewal（RE） | `…RagexeRE` | exe 內有 `rdata.grf` 字串 | `upstream/WARP/Scripts/Init/Roc.mjs` |
| Zero | `…Ragexe_zero` | 有 `Software\Gravity Soft\RenewSetup Zero` 字串 | 同上 |
| Sakray（測試服） | `Sakexe` | `g_serverType` 由 `sakray` 字串決定 | `upstream/WARP/Scripts/Init/LangType.mjs` |
| AD | `RagexeAD`（2004–2008） | — | `upstream/Hercules/src/common/packets/` |

- 同一天常有 a、b、c 等子版，伺服器通常讓它們共用同一組設定。要查某支 exe 對應到哪一段設定，最直接的方法是看 `upstream/Hercules/src/map/packets_keys_main.h` 和 `packets_shuffle_*.h` 的註解，裡面會把同組的 exe 名稱全部列出。
- rathena 的 RE 判定條件是 `(>20151104 && <20180704) || (>=20200902 && <=20211118)`，原始碼註解寫：「From November 2015 only RagexeRE are supported. After July 2018 only Ragexe are supported.」（`upstream/rathena/src/config/packets.hpp`）。
- Hercules 的 `mmo.h` 開頭註解記了一些里程碑，例如 `20080827`＝第一支 RE client（`upstream/Hercules/src/common/mmo.h`）。

## 2. 各專案怎麼決定「現在是哪一版」

| 專案 | 機制 | 預設值 | 何時決定 |
|---|---|---|---|
| rathena | `#define PACKETVER`，再由它推出 `PACKETVER_RE_NUM`／`MAIN_NUM`；Zero 要自己定義 | 20211103（RE） | 編譯期 |
| Hercules | CMake `-DPACKETVER=` 加上 `ENABLE_PACKETVER_RE/ZERO/SAK/AD` | 20190530（Main） | 編譯期 |
| openkore | `servers.txt` 的 `serverType` 選定一個 Perl 類別，類別用繼承鏈累積各版的差異 | 依伺服器而定 | 啟動時 |
| roBrowserLegacy | `ROConfig.packetver`；如果提供官方 exe，就拿 PE 時間戳當近似值（`src/Utils/Executable.js`） | 由設定決定 | 執行期 |
| WARP | `Exe.BuildDate`，從 exe 內容判斷 | — | 載入 exe 時 |

**觀察**：伺服器一個 binary 只能對應一版 client；roBrowser 能在執行期切換版本，甚至換到不同時期的 UI。官方 exe 也是一支只對應一個日期。

## 3. 各專案支援到哪裡

| 專案 | 最舊 | 最新 | 依據 |
|---|---|---|---|
| rathena | 約 2004；obfuscation 最低要求 2011-08-17 | 預設 RE 20211103；CI 驗證過 20211103、20200902、20200401、20180620、20151104；原始碼的封包定義到 Main 20250402；社群實際用 2025-06 到 2026 年的 Ragexe（有部分缺漏，見 [version-matrix §2.1](../../1-guide/106-version-matrix.md)） | `docs/5-research/55-upstream/556-rathena/client-facing-notes.md` §1 |
| Hercules | Sak 2003、Main 2003 | Main 20221019、RE 20211117、Zero 20221024；最後一次新增 client 支援是 v2022.11.02 | `docs/5-research/55-upstream/557-hercules/client-facing-notes.md` §2 |
| openkore | `Sakexe_2004_07_05a` | `RagexeRE_2021_11_03`（Receive、Send 各 237 個類別）；laRO 繼承自它 | `docs/5-research/55-upstream/558-openkore/client-facing-notes.md` §3 |
| roBrowserLegacy | — | 出站封包版本表到 20211103，長度表到 2025，PacketCrypt key 表到 2018-03-14；專案自己建議用 2015 年以前的 client | `docs/5-research/55-upstream/551-roBrowserLegacy/client-facing-notes.md` §G |
| WARP | 很舊的 Sakexe 也有分支 | 2025–2026 的 exe 仍有 validate 條件 | `docs/5-research/55-upstream/552-WARP/client-facing-notes.md` §13 |

**交集**：四個能實際「說協定」的實作（rathena、Hercules、openkore、roBrowser）最新的共同點是 **2021-11-03 RagexeRE**。如果要選一個研究用的 client 版本，這是最不需要自己補洞的選擇。這是根據上表推出的結論，沒有實測。

**另一種選擇**：roBrowser 建議用 2015 年以前的 client，因為新版 UI 和封包它沒有實作完整。如果研究重點在 roBrowser，選 2015 年前後的版本比較穩。

## 4. 官方伺服器與 langtype

- openkore 的 `tables/servers.txt` 列出 aRO、bRO、cRO、euRO、idRO、iRO、jRO、kRO（Zero、Sara、Sakray）、laRO、ROla、rRO、twRO、tRO，各自有 serverType、IP、編碼和 charBlockSize。
  - twRO 用 Big5，帳號伺服器是 `twro-acc.gnjoy.com.tw:6900`。
- langtype 決定 client 的文字編碼和登入封包。
  - 編碼：0 是韓文 CP949，4 是台灣 Big5，14 是俄文 CP1251（`roBrowserLegacy` 註解）。
  - 登入封包：langtype 0／0x12 送 SSO 封包 0x825（更舊的版本是 0x2B0），其他送 0x64；langtype 4、7 會加密密碼（`upstream/WARP/Scripts/Patches/LoginMode.qjs`、`DisableEncr.qjs`）。
- 各官方服目前都有反外掛：EAC、nProtect、CheatDefender、Frost Security 或自製系統。openkore README 把所有官方服都標為 Not working。
