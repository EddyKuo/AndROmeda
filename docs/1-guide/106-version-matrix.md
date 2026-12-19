# 106 Server／Client 版本對照表

> **核心規則**：RO 的 server 和 client 必須用**同一個 client 建置日期（PACKETVER）**，才能正常連線。
>
> 封包 ID、長度、欄位 offset、混淆 key、shuffle 都跟著這個日期變。差一天就可能連不上，或連上之後封包解析錯位。
>
> 本表依 [501-repos.md](../5-research/501-repos.md) 記錄的各 repo 基準版本整理。任何子專案 `git pull` 之後，都要重新核對這份表。

## 1. 各專案目前的版本設定

| 專案 | repo 版本 | 預設 client 版本 | client 類型 | 在哪裡設定 | 何時決定 |
|---|---|---|---|---|---|
| rathena | `1c33058`（2026-12-02） | **20211103** | RagexeRE，依日期自動判定（見 §3） | `src/custom/defines_pre.hpp` 加上 `#define PACKETVER YYYYMMDD`，或 `./configure --enable-packetver=YYYYMMDD`，或 CMake `-DPACKETVER=`。**不要直接改** `src/config/packets.hpp`，檔案註解寫「Do NOT edit this line!」 | 編譯期 |
| Hercules | `6af6070`（v2026.10+2） | **20190530** | Main（Ragexe）；RE、Zero 要手動指定 | CMake `-DPACKETVER=YYYYMMDD`，再加上 `-DENABLE_PACKETVER_RE=ON`、`_ZERO`、`_SAK` 或 `_AD`；預設值在 `src/common/mmo.h` | 編譯期 |
| roBrowserLegacy | `2f9a9d6`（2026-11-13） | 由設定檔決定 | 由 `renewal` 設定決定 | `ROConfig.servers[].packetver`：填數字，或填 `'executable'`（從拖進來的 exe 讀 PE 時間戳）；另外還有 `renewal`、`packetKeys` | 執行期 |
| openkore | `da7c87d`（2026-12-03） | 私服範本 `[Localhost]` 用 `kRO_RagexeRE_2009_11_04a` | 由類別名稱決定 | `tables/servers.txt` 的 `serverType`，例如 `kRO_RagexeRE_2021_11_03` | 啟動時 |
| 官方 exe（用 WARP 修補） | WARP `9b1173e` | exe 本身的建置日期 | exe 檔名，例如 `2021-11-03aRagexeRE` | WARP 會判斷 `Exe.BuildDate`；修補不會改變 exe 的版本 | 固定 |

## 2. 建議的對應組合

| 組合 | Server | Client | 說明 |
|---|---|---|---|
| **E. rathena 搭配新版 Ragexe（社群實際在用）** | rathena 設成 client 的日期，例如 `#define PACKETVER 20250716`；這個日期不在 RE 範圍內，所以會被當成 Main | 官方 `2025-06-04`、`2025-07-16`、`2026-01-07` Ragexe 等，用 WARP 修補 | 詳見 §2.1。原始碼只定義到 20250402，之後的 client 主要功能能動，但一些新封包沒有處理 |
| **A. rathena 預設（建議起點）** | rathena 用預設值，不用改 | 官方 `2021-11-03aRagexeRE`（用 WARP 修補）；roBrowser 設 `packetver: 20211103`；openkore 設 `serverType kRO_RagexeRE_2021_11_03` | 四個實作都支援這一版：Hercules 的 `packets_shuffle_main.h` 有 `PACKETVER == 20211103`，openkore 有 `RagexeRE_2021_11_03.pm`，roBrowser 出站封包表的最後一段也是 20211103 |
| B. Hercules 預設 | Hercules 用預設值（20190530 Main） | 官方 `2019-05-30aRagexe`；roBrowser 設 `packetver: 20190530` | **openkore 沒有 `Ragexe_2019_05_30` 類別**：kRO 類別的 Ragexe 線停在 `Ragexe_2018_11_14c`，RE 線直接跳到 `RagexeRE_2020_03_04a`。openkore 要用這組，得自己找相容的類別或新增 |
| C. Hercules 對齊 A | Hercules 設 `-DPACKETVER=20211103 -DENABLE_PACKETVER_RE=ON` | 同 A | Hercules 的 `packets_shuffle_re.h` 有 `20211103`；`ENABLE_PACKETVER_RE` 一定要開，否則會被當成 Main 版 |
| D. roBrowser 穩定性優先 | rathena 或 Hercules 設成 2015 年以前的日期 | roBrowser 設同一個日期 | roBrowser 專案自己建議用 2015 年以前的 client，因為新版 UI 和封包實作不完整（`docs/5-research/55-upstream/551-roBrowserLegacy/client-facing-notes.md` §G） |

> 上表是依照各 repo 的檔案推論出來的組合，**還沒有實際跑過連線**。實測之後請在 §6 記錄結果。

### 2.1 rathena 實際能用的新版 client（2026-12-03 查證）

rathena 的**預設值** 20211103 只是原始碼裡寫的預設，**不是它支援的上限**。查證方式有兩種：讀本機原始碼，以及看國外社群的資料。本機原始碼已確認和 GitHub master `e4bde2b` 一致；2026-12-04 更新到 `1c33058`，封包與 PACKETVER 相關檔案都沒變（見 [501-repos.md](../5-research/501-repos.md) §3）。rAthena 論壇（rathena.org）會擋自動抓取，所以論壇內文沒有讀到，只看了搜尋結果的標題；GitHub 上的 PR 和 issue 有實際讀過。

**原始碼裡最新的 client 條件**（全部都是 Main／Ragexe 線）：

| PACKETVER 條件 | 內容 | 位置 |
|---|---|---|
| `PACKETVER_MAIN_NUM >= 20230705` | 表情擴充封包 `0x0be9`，vanilla rathena 收到後直接忽略（`clif_parse_dull`） | `src/map/clif_packetdb.hpp` |
| `>= 20230830` | `CZ_REQ_REPORT_USER`，收到後忽略 | 同上 |
| `>= 20240502` | `CZ_GM_CHECKER`（巨集偵測） | 同上，加上 `src/map/clif.cpp` |
| `>= 20250122` | `CZ_MOVE_ITEM_TO_PERSONAL` 0x0C22（倉庫「我的最愛」分頁） | 同上 |
| `>= 20250402` | 擴充版以物易物商店的物品資訊結構 | `src/map/packets.hpp`、`clif.cpp` |

**社群實際用 rathena 跑的 client**：

| client | 社群的做法和已知問題 | 來源 |
|---|---|---|
| 2025-06-04 Ragexe | 用 `PACKETVER 20250604` 執行。已知問題：基本表情顯示成 "????"，Ctrl+數字的快捷鍵不能用。issue 還開著，尚未修正 | [rathena issue #9514](https://github.com/rathena/rathena/issues/9514) |
| 2025-07-16 Ragexe | 論壇上有 WARP0716 和 FORGE 修補包，只接受這一版 exe。<br>有私服 fork 回報 **login-server 會默默斷線**，因為「沒有這版 client 對應的加密 key」。<br>解法是兩邊都關掉加密：server 端在 `src/custom/defines_post.hpp` 加 `#undef PACKET_OBFUSCATION`，client 端套 WARP 的 `NoEncrForLC` 和 `NoPacketEncr`。<br>這個版本的表情封包已經改成 `0x0be9` | [論壇討論串（標題）](https://rathena.org/board/topic/149119-warp0716-%E2%86%92-forge-%E2%80%94-ragexe-2025-07-16-patches-customjobs-reforged-newest-client/)、[aethera PR #2](https://github.com/bastiends/aethera/pull/2)、issue #9514 的 2026-08-27 留言 |
| 2026-01-07 Ragexe | 論壇有恢復讀取 ClientInfo 的版本，可以搭配 WARP，但 WARP 沒有這版的「Customize Packet Key」patch。<br>一個 fork 把預設改成 `PACKETVER 20260107`，PR 寫明「原始碼沒有比 2025-04-02 更新的封包定義，upstream master 也一樣」。<br>如果這版 client 在 2025-04 以後改過某些封包，遊戲中會出現斷線或視窗壞掉 | [論壇討論串（標題）](https://rathena.org/board/topic/149414-2026-01-07-ragexe-clientinfo-warp/page/3/)、[legacia-RO PR #61](https://github.com/mjonrest/legacia-RO/pull/61) |
| 2026-02-19 Ragexe | 論壇有已修補的版本（只看到標題）。GitHub 上有兩個專案以這版為目標：[rodecomp](https://github.com/rodecomp/rodecomp) 是這版 x86 Ragexe 的 matching decompilation（`AGENTS.md`：「Ragnarok Online Ragexe 2026-02-19 (x86), using MSVC v142」），附的 rathena Docker 設定是 master＋`--enable-packetver=20260219`（`scripts/rathena/Dockerfile`）；[rust-athena issue #7](https://github.com/hanar3/rust-athena/issues/7)（2026-11-24）以 `PACKETVER=20260219` 整理協定，並對照 rathena 的 `src/common/packets.hpp`、`src/map/clif_packetdb.hpp` | [論壇討論串（標題）](https://rathena.org/board/topic/149264-client-2026-02-19_ragexe/)、rodecomp、rust-athena（2026-12-04 讀取） |
| 2026-04-29 Ragexe | 論壇 Client Releases 區有一則標題「[Official] 2026-04-29Ragexe & Original Data Folder (Updated 19/05/2026)」，內容沒有讀到 | [Client Releases 版（標題）](https://rathena.org/board/forum/99-client-releases/) |
| 「Ragexe 10-21-26」 | 論壇有兩則標題「Ragexe 10-21-26 unpacked with native data.grf loader support」，其中一則附載入器原始碼。推論日期是 2026-10-21（MM-DD-YY），內容沒有讀到，PACKETVER 能否用在 rathena 沒有查證 | 同上 |

**還沒合併進 upstream 的新版 client 修正**：
- [PR #10105](https://github.com/rathena/rathena/pull/10105)：表情擴充系統，適用 ≥ 20230705，2026-09 開啟，尚未合併。
- PR #10200、#10067：處理 `CZ_REQ_EMOTION_EXPANSION`。
- rustnarok-client 的 issue 指出，0x0C20、0x0C21 這兩個封包「比 rathena 還新」，rathena 從來不會送出（[issue #1428](https://github.com/kindraywind/rustnarok-client/issues/1428)）。

**結論**（依上述來源整理）：
- rathena 的 client 支援可以分三層：
  - **20211103 以前**：完整，CI 也有測。
  - **到 20250402**：原始碼有定義。
  - **2025-06 到 2026 年的 Ragexe**：社群實際在用，能玩，但部分新封包（表情、我的最愛倉庫等）沒處理。
  - **可公開查證的最新組合**是 2026-02-19 Ragexe＋rathena master＋`PACKETVER 20260219`（rodecomp 的 Docker 設定）。更新的 2026-04-29、2026-10-21 只在論壇標題出現過。
- 用 2025 年以後的 client，至少要記得：
  - 兩邊都要關掉封包加密。
  - 預期會有一些 UI 功能失效。
- 這和 [522-protocol.md](../5-research/52-client/522-protocol.md) §3 的分歧有關：WARP 推論新版 client 送往 login／char 的封包也會加密，aethera PR 的「login 默默斷線」正好是一個佐證。

## 3. 對應時容易出錯的地方

1. **日期必須精確對上。**
   - 混淆 key 表：rathena 的 `src/map/clif_obfuscation.hpp`、Hercules 的 `src/map/packets_keys_*.h`。
   - shuffle 表：rathena 的 `src/map/clif_shuffle.hpp`、Hercules 的 `packets_shuffle_*.h`。
   - 兩種表都用 `PACKETVER == 日期` 精確比對。rathena 在 key 表找不到日期時，會直接 `#error Unsupported packet version.`。
   - 同一天的 a、b、c 子版通常共用同一組設定。Hercules 的這些檔案在註解裡列出每組包含哪些 exe，例如 `2018-03-07bRagexe, 2018-03-07bRagexeRE, 2018-03-09aRagexe`。
2. **Main、RE、Zero 要選對。**
   - rathena 依日期自動判定：`(PACKETVER > 20151104 && < 20180704) || (>= 20200902 && <= 20211118)` 時視為 RE，其餘視為 Main。註解寫：「From November 2015 only RagexeRE are supported. After July 2018 only Ragexe are supported.」
   - rathena 的 Zero 版要自己定義 `PACKETVER_ZERO`，config 裡沒有現成的設定。
   - Hercules 一律要手動用 `ENABLE_PACKETVER_*` 指定類型。
3. **封包混淆（obfuscation）**：只套用在 client 送往 map-server 的封包。
   - 2011-08-17 到 2018-03 的 client 有混淆 key。
   - 2018-03 以後的 client，key 為 0 或不加密；例如 Hercules 的 20190530 對到的 key 是 `0,0,0`。
   - **Server 端設定**：
     - Hercules 在 `conf/map/battle/client.conf` 的 `packet_obfuscation`：0 關、1 可選、2 強制，預設是 2。
     - rathena 在編譯期由 `PACKET_OBFUSCATION` 決定，PACKETVER ≥ 20110817 時預設開啟。
   - **Client 端設定**：
     - roBrowser 用 `packetKeys` 設定；文件也建議 server 端直接關掉混淆。
     - 用 WARP 的 `NoPacketEncr` 修補 exe、拿掉混淆時，server 端也要一起關掉。
     - 用 WARP 自訂 key 時，server 端要用 rathena 的 `PACKET_OBFUSCATION_KEY1/2/3` 或 Hercules 的 `-DOBFUSCATIONKEY1/2/3` 設成同一組 key。
4. **login 封包的 `version` 欄位**：
   - Hercules 的 `check_client_version` 預設是 false；開啟後會要求等於 `client_version_to_connect`（預設 20）。設定在 `conf/login/login-server.conf`。
   - roBrowser 送出的值由設定裡的 `version` 決定，範本是 25。
   - openkore 送出的值由 `servers.txt` 的 `version` 決定。
5. **功能有最低 client 版本**：例如 attendance 要 2018-03-07bRagexeRE、barter 要 2019-01-16、roulette 要 2014-10-22b。完整列表見 `docs/5-research/55-upstream/556-rathena/client-facing-notes.md` §8 和 `docs/5-research/55-upstream/557-hercules/client-facing-notes.md` §6。
6. **client 資源也要和版本相符。** msgstringtable 行號、lub 檔名（例如 `_true` 或 `_sak` 後綴）、`System/iteminfo*.lub` 都跟 client 日期綁定。Server 用訊息 ID 要求 client 顯示訊息，所以資源版本不對的話，畫面上的文字會錯。
7. **Web API（PACKETVER ≥ 20170315）**：login 成功後送 0xAC4 和 token，client 再拿 token 呼叫 rathena 的 web-server（port 8888）或 Hercules 的 api-server（port 7121）。

## 4. 各專案支援的版本範圍（速查）

| 專案 | 最新可用 | 依據 |
|---|---|---|
| rathena | 預設 RE 20211103；CI 驗證過 20211103、20200902、20200401、20180620、20151104。**原始碼的封包定義到 Main 20250402**；社群實際在用 2025-06-04、2025-07-16、2026-01-07 的 Ragexe，部分功能缺漏（見 §2.1） | `.github/workflows/build_servers_packetversions.yml`、`src/map/packets.hpp`、§2.1 的來源 |
| Hercules | Main 20221019、RE 20211117、Zero 20221024 | `src/map/packets_shuffle_*.h`、`messages_*.h` |
| openkore | `RagexeRE_2021_11_03`（Ragexe 線停在 2018-11-14c） | `src/Network/{Receive,Send}/kRO/` |
| roBrowserLegacy | 出站封包表到 20211103；PacketCrypt key 表到 2018-03-14；長度表到 2025 | `src/Network/PacketVersions.js`、`PacketCrypt.js` |

跨專案的完整分析見 [client-research/01-client-landscape.md](../5-research/52-client/521-client-landscape.md)。

## 5. 改版本時的檢查清單

- [ ] Server 的 PACKETVER 和 client 類型（Main、RE、Zero）是否設定正確，改完有沒有**重新編譯**？
- [ ] Client 的 exe 日期，或 roBrowser 的 `packetver`、openkore 的 `serverType`，是否和 server 是同一個日期？
- [ ] 兩邊的混淆設定是否一致：都開且 key 相同，或都關？
- [ ] client 的 data、lub、msgstringtable 是否和這個日期相符？
- [ ] 如果要用 Web API：web-server 或 api-server 有沒有啟動，client 有沒有修補 API 位址？

## 6. 實測紀錄

| 日期 | Server（版本／PACKETVER） | Client（exe 或設定） | 結果 | 備註 |
|---|---|---|---|---|
| 2026-12-04 | rathena `1c33058`，`PACKETVER 20260219`（Main），CMake 建置，Docker（`server/`）；`pincode_enabled: no` | 自研 `ro_client` 的協定層，以 `ro_connect_test` 跑無畫面流程；長度表用 roBrowserLegacy `packets2025_len_main.js` | **成功**：登入 → 角色列表 → 選角 → 進入 prontera (156, 191)，停留 15 秒收到 29 種、約 100 個封包，沒有遇到長度表缺的 ID；等 15 秒後從頭重連一次也成功（2/2） | 沒有封包混淆；CZ_ENTER 用 0x0436（23 bytes）單獨送出；server log 無錯誤。pincode 開啟的流程與 PIN 加密沒有測 |
| 2026-12-04 | 同上 | `ro_client --online`（有畫面） | **成功**：進入 prontera，視野內 11 個 NPC（`0x09ff`）；點地走 (158, 188) → (160, 185)，伺服器回 `0x0087` 起訖格與畫面一致；prt_fild08 收到魔物 `0x09fd` 走動與 `0x0080` 離開；走進 (170, 378) 傳送點收到 `0x0091`，換到 prontera (156, 26) | 進場後立刻送的移動會被丟掉（rathena 等 `pc_loaded`），client 等 1 秒再送；超過 32 步的移動沒有回應（`MAX_WALKPATH`） |
| 2026-12-05 | 同上，但暫時改成 `pincode_enabled: yes`（測完改回 `no`） | `ro_client --online`，帳號 tester4，`--new-pincode`／`--pincode` | **成功**：還沒有 PIN 時設定新 PIN（`0x08ba`）、對的 PIN（`0x08b8`）都進入 prontera；錯的 PIN 收到 wrong PIN；不給 PIN 時跳出圖形鍵盤 | 細節見 ro-client-features/npc-bgm-pin.md（未公開） §2；測完清空 tester4 的 PIN |
| 2026-12-05 | 同上，暫時改成 `pincode_enabled: yes`、`pincode_changetime: 1`（測完改回） | `ro_client --online`，帳號 tester4，圖形鍵盤（`--login-script` 的 `pin:DIGITS`） | **成功**：鍵盤上設定新 PIN、輸錯後重輸、PIN 過期改 PIN（`0x08be`）都進入 prontera | 細節見 ro-client-features/npc-bgm-pin.md（未公開） §2；測完清空 tester4 的 PIN |
| 2026-12-05 | 同上（`pincode_enabled: no`） | `ro_client --online`，帳號 tester2，`@warp pvp_y_1-1` | **成功**：照 `data/resnametable.txt` 讀 prontera 的地圖檔，不再斷線 | 修正在 `ro_client/src/world/map_alias.cpp` |
| 2026-12-08 | 同上（rathena `1c33058`，`PACKETVER 20260219`） | 長度表改用自己產生的 `protocol/packet_lengths_20260219.txt`（1,309 筆）。`cmake --install` 到乾淨資料夾 `<worktree>`，搜尋範圍內沒有 roBrowserLegacy；`ro_connect_test` 與 `ro_client --online`，帳號 skilltest9 | **成功**：`ro_connect_test` 登入 → 選 SkillTest9 → 進 prt_fild10 (205, 128)，3 秒收到 37 種、115 個封包，沒有表裡缺的 ID；有畫面的 client 進 prontera，和兩個 NPC 對話、`@warp` 到 pay_arche，MCP 情境 23 項全過 | 產生方式與和 roBrowser 表的 874 筆差異見 [封包表](../2-dev/21-client/213-packet-table.md) §7；角色位置測完還原 |
| 2026-12-08 | 同上；`server/npc/ro_client_test.txt` 加「No Gemstone」NPC（所有角色登入時得到 `bonus bNoGemStone`），用 `@reloadnpcfile` 載入，沒有重啟 | `ro_client --online`，帳號 skilltest1，`tools/mcp/scenarios/no_gemstone_case.py` | **成功**：背包沒有魔力礦石時，暗之障壁改之前失敗（`cause 8`），重載後沒重登就能放，登出再登入也能放；隨機技能（Hocus Pocus）從要 2 顆黃色魔力礦石變成要 1 顆 | 細節見 [103-tools-usage.md](103-tools-usage.md) §11.1〈不用魔力礦石〉 |
| 2026-12-11 | rathena `1c33058`，`PACKETVER 20260219`，中間接自研錄製代理 `ro_server/tools/RoServer.Proxy` | 帳號 tester 的登入（commit 沒寫用的是哪個 client） | **成功**：錄到的 `ro_server/tests/golden/rathena-login-tester.jsonl` 裡，`protocol/packets.yaml` 認得的封包都能解碼再編碼回相同 bytes（`ro_server/tests/RoServer.Protocol.Tests/GoldenTraceTests.cs`） | 代理會改寫 `0x0ac4`／`0x0ac5` 裡的位址；commit `7e74645` |
| 2026-12-11 | 自研 **ro_server** `7e74645`（C#，`PACKETVER 20260219` Main 協定，PostgreSQL，login 7900／char 7121／map 7122） | `ro_connect_test`，以及兩個 `ro_client` | **成功（只有 commit 說明）**：登入、角色列表、進場、走路、區域聊天、密語 | 紀錄只在 `git show 7e74645` 的說明裡，repo 沒有 log 或截圖。之後加的戰鬥、NPC、物品、商店**還沒有**用 `ro_client` 連 ro_server 測過的紀錄 |
| 2026-12-11 | 自研 **ro_server** `fd9ec6c`，同上；PostgreSQL 用 Testcontainers 的 `postgres:17-alpine` | 整合測試的腳本 client `ro_server/tests/RoServer.Integration.Tests/TestClient.cs`，用 `protocol/packets.yaml` 產生的 C# 編解碼走真的 socket，**不是 `ro_client`** | **39 個全過**（`fd9ec6c` 說明）：帳密錯誤被拒、建角刪角選角、進場序列、兩人互看走路與聊天密語、GM `@warp` 後位置有存、回選角、重複登入踢掉前一個、普攻魔物、NPC 對話與 NPC 買賣、踩傳點、紅色藥水與蒼蠅翅膀、存檔後重開、server MCP | 測試在 `ro_server/tests/RoServer.Integration.Tests/`（`M1Tests.cs`、`CombatTests.cs`、`NpcTests.cs` 等）；本次整理沒有重跑。各項現況見 [411 ro_server 現況](../4-status/41-progress/411-ro-server-status.md) |
| 2026-12-11 | rathena `1c33058`，`PACKETVER 20260219`，中間接 `ro_server/tools/RoServer.Proxy`（`1390cd3` 改寫後的版本） | `ro_connect_test`，帳號 skilltest3 | **成功**：錄到 `ro_server/tests/golden/rathena-proxy-skilltest3.jsonl`，`ro_server/tests/RoServer.Proxy.Tests/ProxyTests.cs` 檢查每個封包的分幀與長度 | 代理先記 server 原始 bytes 再改寫位址；trace 裡的 `AC_ACCEPT_LOGIN` token 已列為秘密掃描例外（本地閘門（未公開）） |
| 2026-12-11 | 自研 **ro_server** `0e33e63`，同上；PostgreSQL 用 Testcontainers 的 `postgres:17-alpine` | 同上一列的腳本 client（**不是 `ro_client`**） | **89 個全過**（`0e33e63` 說明，同日閘門 G3 的 log 相同）：除了上一列，另有任務、倉庫、交易、手推車、露天商店、收購、郵件、商店搜尋、隊伍、好友、聊天室、公會與公會倉庫、寵物、生命體、傭兵、副本、成就、商城、銀行、氏族、附魔、改造、拉菲尼、輪盤、技能、C# 新內容、字串保真 | 測試清單見 [411 ro_server 現況](../4-status/41-progress/411-ro-server-status.md) §5。到 `0e33e63` 為止，仍然沒有用 `ro_client` 連 ro_server 測這些系統的紀錄 |
| 2026-12-11 | 自研 **ro_server** `1390cd3` 時的程式，Release 建置 | 負載 bot `ro_server/tools/RoServer.Bot`，200 個無畫面玩家 | **成功（只有 commit 說明）**：200 個 bot 在同一張地圖，地圖迴圈 p95 1.78 ms，PRD §8 的目標是 ≤ 50 ms | commit 沒寫地圖，bot 預設 `--warp prt_fild08`（推論是這張）；repo 沒有這次的報告檔。小規模版本在 `ro_server/tests/RoServer.Integration.Tests/BotTests.cs` |

## 7. 本專案的選擇：`PACKETVER 20260219`（2026-12-04 決定）

連線用的是本 repo 自己寫的 `ro_client`，協定由我們實作，不用官方 exe；twRO exe 有 WinLicense 殼的問題因此不影響連線。PACKETVER 在這裡決定兩件事：我們實作哪一版封包格式，以及 rathena 用什麼設定編譯。

**決定**：rathena `1c33058` 以 `PACKETVER 20260219` 編譯。這個日期不在 rathena 的 RE 範圍內，會當成 Main（Ragexe）線處理（§3 第 2 點）；2018-03-07 以後不做封包混淆，所以編譯得過（`upstream/rathena/src/map/clif_obfuscation.hpp` 第 421 行）。

**考慮過的選項**（依 2026-12-04 的原始碼整理）：

| 選項 | PACKETVER | 可對照的實作 | rathena 支援程度 | 和 twRO 2026 資料的距離 |
|---|---|---|---|---|
| A | 20211103 RE | rathena（CI 有測）、Hercules、openkore、roBrowserLegacy | 完整，原始碼預設 | 最遠，而且是 RE 線；資料是 Main 線（`System/*_True.lub`） |
| B | 20221019 Main | rathena、Hercules（Main 支援到此） | 有定義，CI 沒測 | 中等 |
| C | 20250402 Main | 只有 rathena（Hercules 的封包結構到 2022-10） | 原始碼最新的封包定義 | 較近 |
| **D（採用）** | 20260219 Main | rathena（行為等同 20250402），加上 [rodecomp](https://github.com/rodecomp/rodecomp)（這版官方 x86 Ragexe 的反編譯，Docker 設定為 rathena master＋`--enable-packetver=20260219`）與 rust-athena issue #7 的協定整理 | 2025-04 以後的新封包沒有處理（表情、倉庫「我的最愛」等，§2.1） | 近，約 8 個月 |
| E | 約 20260327（twRO exe 時間戳） | 沒有現成實作 | 同 D | 最近 |

**選 D 的理由**（使用者決定）：日期新、和 twRO 2026 的 Main 線資料較接近，又有 rodecomp 可以參考官方 client 這一版的實際行為。代價是可對照的伺服器實作只剩 rathena；Hercules 的 `packets_struct.h` 只能對照 2022-10 以前就沒變的封包。

M1B 需要的封包與格式整理在 [server-research/m1b-packets-20260219.md](../5-research/53-server/535-m1b-packets-20260219.md)。實際連線後把結果記到 §6。
