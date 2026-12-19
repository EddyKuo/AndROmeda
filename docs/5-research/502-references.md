# 502 社群資源與參考網址

> 這裡收錄研究時用過，或之後查詢會用到的論壇、Discord、Wiki，以及具體的討論串、PR、issue。
>
> 每筆都註明**查證日期**和**存取方式**。有些論壇會擋自動抓取，要用瀏覽器開，或由使用者貼上內容。
>
> 查到新的資料時，新增到對應的分類，並標上日期。

## 1. 各專案的官方社群

| 專案 | 論壇 | Discord | Wiki／文件 | 其他 |
|---|---|---|---|---|
| rathena | [rathena.org/board](https://rathena.org/board) ⚠ | [rathena.org/discord](https://rathena.org/discord) | [GitHub Wiki](https://github.com/rathena/rathena/wiki)（各 OS 的安裝教學） | [FluxCP](https://github.com/rathena/FluxCP)（網頁控制台）、[Pull Request Q&A](https://rathena.org/board/topic/86913-pull-request-qa/)、[DeepWiki](https://deepwiki.com/rathena/rathena) |
| Hercules | [herc.ws](http://herc.ws) | [Hercules Emulator](https://discord.gg/rqCxS8p) | [GitHub Wiki](https://github.com/HerculesWS/Hercules/wiki)（[Building](https://github.com/HerculesWS/Hercules/wiki/Building)、[Supported Platforms](https://github.com/HerculesWS/Hercules/wiki/Supported-Platforms)） | [CHANGELOG](https://github.com/HerculesWS/Hercules/blob/stable/CHANGELOG.md)、[Releases](https://github.com/HerculesWS/Hercules/releases) |
| openkore | [forums.openkore.com](https://forums.openkore.com/) | [OpenKore](https://discord.com/invite/hdAhPM6) | [openkore.com/wiki](https://openkore.com/wiki/)（[Manual](https://openkore.com/wiki/Manual)、[control 設定](https://openkore.com/wiki/Category:control)） | [DeepWiki](https://deepwiki.com/OpenKore/openkore) |
| roBrowserLegacy | [GitHub Discussions](https://github.com/MrAntares/roBrowserLegacy/discussions) | [roBrowser](https://discord.gg/8JdHwM4Kqm)、[#robrowser-servers](https://discord.gg/MFtJj9n5Hr) | [docs/](https://github.com/MrAntares/roBrowserLegacy/blob/master/docs/README.md)、[DeepWiki](https://deepwiki.com/MrAntares/roBrowserLegacy) | 周邊 repo 見 §4 |
| WARP | — | [WARP](https://discord.gg/WGeB4wZZgS) | [GitHub Wiki](https://github.com/Neo-Mind/WARP/wiki)（本機沒有 clone wiki submodule） | [Issues](https://github.com/Neo-Mind/WARP/issues) |
| Ragnarok Research Lab | — | [RRL](https://discord.gg/7RFdMNrySy) | [ragnarokresearchlab.github.io](https://ragnarokresearchlab.github.io) | [GitHub org](https://github.com/RagnarokResearchLab)、[CommunityProjects](https://github.com/RagnarokResearchLab/CommunityProjects) |

⚠ **rathena.org 會擋自動抓取**：2026-12-03 用 WebFetch 讀取，所有頁面都回 HTTP 403。內文要用瀏覽器開，或請使用者貼上；搜尋引擎的結果標題還是看得到。

## 2. Client 版本相關的討論（2026-12-03 查證）

### rAthena 論壇（Client Releases 區）⚠ 只看到標題

| 主題 | 網址 |
|---|---|
| Client-side 版首頁：新 client 釋出都在這裡，查詢時看到最新一則標題是「Ragexe 10-21-26」 | https://rathena.org/board/forum/98-client-side/ |
| 2025-07-16 Ragexe：WARP0716 修補包，之後改名為 FORGE | https://rathena.org/board/topic/149119-warp0716-%E2%86%92-forge-%E2%80%94-ragexe-2025-07-16-patches-customjobs-reforged-newest-client/ |
| 2026-01-07 Ragexe：恢復讀取 ClientInfo，可搭配 WARP | https://rathena.org/board/topic/149414-2026-01-07-ragexe-clientinfo-warp/ |
| 2026-02-19 Ragexe | https://rathena.org/board/topic/149264-client-2026-02-19_ragexe/ |
| [Official] 2026-04-29Ragexe & Original Data Folder（Updated 19/05/2026）（2026-12-04 搜尋結果標題） | https://rathena.org/board/forum/99-client-releases/ |
| Ragexe 10-21-26 unpacked with native data.grf loader support（兩則，其一附載入器原始碼；2026-12-04 搜尋結果標題） | https://rathena.org/board/forum/99-client-releases/ |
| 2018-06-20eRagexeRE（PACKETVER 20180620，是 rathena CI 測試的版本之一） | https://rathena.org/board/topic/117168-packetver-20180620-client-release-2018-06-20eragexere/ |
| 「Most Stable Client for Renewal now?」：2021 年的討論 | https://rathena.org/board/topic/130303-most-stable-client-for-renewal-now/ |

### GitHub（已讀取內容）

| 主題 | 狀態 | 重點 | 網址 |
|---|---|---|---|
| rathena issue #9514：2025-06-04 client 的基本表情 | 開啟中 | 表情顯示成 "????"；2025-07-16 版的表情封包改成 `0x0be9` | https://github.com/rathena/rathena/issues/9514 |
| rathena PR #10105：表情擴充系統，適用 ≥ 20230705 | 開啟中，尚未合併 | 新增 `0x0be9`～`0x0bf6` 的封包處理 | https://github.com/rathena/rathena/pull/10105 |
| rathena PR #10200、#10067：處理 `CZ_REQ_EMOTION_EXPANSION` | 開啟中（內容沒有讀） | — | https://github.com/rathena/rathena/pulls |
| legacia-RO PR #61：fork 把預設改成 PACKETVER 20260107 | 已合併（fork） | 寫明「原始碼沒有比 2025-04-02 更新的封包定義」 | https://github.com/mjonrest/legacia-RO/pull/61 |
| aethera PR #2：2025-07-16 client 要關掉封包加密 | 已合併（fork） | login 會默默斷線；server 端 `#undef PACKET_OBFUSCATION`，client 端套 WARP 的 `NoEncrForLC` 和 `NoPacketEncr` | https://github.com/bastiends/aethera/pull/2 |
| rustnarok-client issue #1428：PACKETVER 20250122 的倉庫我的最愛分頁 | 開啟中 | 0x0C20、0x0C21 這兩個封包「比 rathena 還新」 | https://github.com/kindraywind/rustnarok-client/issues/1428 |
| rodecomp：Ragexe 2026-02-19（x86）的 matching decompilation，MSVC v142；附 rathena master＋PACKETVER 20260219 的 Docker 設定（2026-12-04 讀取，`AGENTS.md`、`scripts/rathena/Dockerfile`） | 進行中，2026-12-04 仍有 push | 有 Discord：https://discord.gg/5fDwn7tVNj | https://github.com/rodecomp/rodecomp |
| rust-athena issue #7：整理 PACKETVER 20260219 的 client 協定（2026-11-24） | 開啟中 | 以 rodecomp 的 `PacketId.h`、`PacketRegistrations.inc` 為來源，對照 rathena | https://github.com/hanar3/rust-athena/issues/7 |
| Ragnarok Offline Pre-Renewal 2025：社群打包，rathena 2025-06-05 版配 PACKETVER 20200401 | — | — | https://ragnarokoffline.github.io |

## 3. 逆向研究與遊戲資料來源（RRL 和 roBrowser 引用的）

| 來源 | 用途 | 網址 |
|---|---|---|
| Kokotewa 部落格和資料庫 | 怪物 AI、生怪、Aegis 行為；RRL 常引用 | https://blog.kokotewa.com/ 、https://cp.kokotewa.com/resources/database （2026-12-19 查，兩個網址都已失效） |
| flaviojs 的 eathena-devel | 早期的 client 檔案格式文件，例如 GND | https://github.com/flaviojs/eathena-devel-FlavioJS |
| opengr2 | GR2（Granny）格式文件 | https://github.com/arves100/opengr2/wiki/File-Format-documentation |
| Granny 官方 | GR2 的原始中介軟體 | http://www.radgametools.com/granny.html |
| ROenglishRE | 英文化的 client lua 檔 | https://github.com/llchrisll/ROenglishRE |
| neatocool 的舊地圖編輯器文件（web archive） | 早期的 RSW／GND 研究 | http://web.archive.org/web/20071015031008/http://www.neatocool.com/Projects/Ragnarok/Map_Editors_Text/ |
| irowiki | 遊戲機制資料；RRL 用來佐證 Fire Wall 的命中頻率 | https://irowiki.org/ |

## 4. 相關的 client、工具專案

完整清單見 [research/ragnarokresearchlab/community-projects.md](55-upstream/559-ragnarokresearchlab/community-projects.md)。下面是常用的幾個：

| 專案 | 類型 | 網址 |
|---|---|---|
| roBrowserLegacy-wsProxy | 瀏覽器 client 需要的 TCP 轉 WebSocket proxy | https://github.com/MrAntares/roBrowserLegacy-wsProxy |
| roBrowserLegacy-RemoteClient（PHP／JS／Rust） | 從 GRF 提供資源的服務 | https://github.com/MrAntares/roBrowserLegacy-RemoteClient-PHP 、https://github.com/FranciscoWallison/roBrowserLegacy-RemoteClient-JS 、https://github.com/Flux159/roBrowserLegacy-RemoteClient-Rust |
| roBrowserLegacy-plugins | roBrowser 的外掛 | https://github.com/MrAntares/roBrowserLegacy-plugins |
| BrowEdit／BrowEdit3 | 地圖編輯器 | https://github.com/Borf/browedit 、https://github.com/Borf/BrowEdit3 |
| RagnarokRebuild | 重寫的 client 和 server（Unity） | https://github.com/Doddler/RagnarokRebuild |
| unityro | Unity 版 client | https://github.com/guilhermelhr/unityro |
| midgarts | Go 版 client | https://github.com/drgomesp/midgarts |
| rustarok | Rust 專案 | https://github.com/bbodi/rustarok |
| rustnarok-client | Rust 版 client，有記錄新封包的研究（2026-12-06 起 clone 在 `upstream/rustnarok-client/`） | https://github.com/kindraywind/rustnarok-client |
| Korangar | Rust + wgpu 從零重寫的跨平台 client（2026-12-04 網路查證；2026-12-06 起 clone 在 `upstream/korangar/`） | https://github.com/vE5li/korangar |
| open-midgard | C++ + Qt 6 + Vulkan/D3D 重寫的經典版 client（2026-12-04 網路查證；2026-12-06 起 clone 在 `upstream/open-midgard/`） | https://github.com/Sziadan/open-midgard |
| GRFEditor | GRF／SPR／ACT／LUB 檢視與命令列解包工具 `GrfCL`（2026-12-04 網路查證） | https://github.com/Tokeiburu/GRFEditor |
| ActEditor | SPR／ACT／PAL 檢視、編輯與匯出工具（2026-12-04 網路查證） | https://github.com/Tokeiburu/ActEditor |
| ROPA | Go 跨平台 GRF 讀寫與 WebDAV 掛載 CLI 工具（2026-12-04 網路查證） | https://github.com/p2k/ropa |
| ZExtractor | C++ 跨平台 GRF／GPF／THOR 批次解包 CLI（2026-12-04 網路查證） | https://github.com/zhad3/zextractor |
| raglib / libgrf | C/C++ GRF 與資源檔解析函式庫（2026-12-04 網路查證） | https://github.com/L1nkZ/raglib 、https://github.com/MagicalTux/grf |
| rag / grf-loader / grf-reader / GRF | Go／JS／TS／C# 獨立 GRF 讀取套件（2026-12-04 網路查證） | https://github.com/t-kky/rag 、https://github.com/vthibault/grf-loader 、https://github.com/EmanuelJr/grf-reader 、https://github.com/arminherling/GRF |
| io_scene_rsw | Blender 匯入 RSW／GND／RSM 外掛，可轉出 glTF（2026-12-04 網路查證） | https://github.com/cmbasnett/io_scene_rsw |
| Casual-Ragnarok/ragnarok-clients | 歷年 kRO／英／繁中已展開客戶端索引，託管於 Hugging Face `datasets/EXPM02/*` 免跑安裝器即可直接下載 `data.grf`（2026-12-04 網路查證） | https://github.com/Casual-Ragnarok/ragnarok-clients 、https://huggingface.co/datasets/EXPM02/CasualRO_FullClient_20211103_cht 、https://huggingface.co/datasets/EXPM02/kRO_FullClient_20260519 |
| TwRO／iRO 官方主程式下載頁 | 台灣 GNJOY（繁中，第一層 RAR＋第二層 Inno Setup，可用 `unar` + `innoextract` 直接解出 `data.grf`）與國際服 WarpPortal（英文）公開下載（2026-12-04 查證） | https://ro.gnjoy.com.tw/Download/Default.aspx （2026-12-19 查，網址已失效）、https://renewal.playragnarok.com/Download/ClientDownload.aspx |
| luducat-innoextract | twRO Inno Setup 6.4.2 實測使用的 fork 與固定 commit（2026-12-04） | [GitHub commit 5844ad6](https://github.com/luducat/luducat-innoextract/commit/5844ad62030e020f9b97042023b8672032065bb8) · [本機建置與解包紀錄](51-foundations/518-grf-extraction-tools.md#5-twro-官方安裝包解包實測2026-12-04) |
| FluxCP | rathena 的網頁控制台 | https://github.com/rathena/FluxCP |
| rAthenaCN | rathena 的中文分支（GPL-3.0，最後 push 2022-06-09）。實際看 `npc/re/kafras/kafras.txt` 對話仍是英文，NPC 腳本沒有翻成中文（2026-12-07 用 GitHub API 查證） | https://github.com/rAthenaCN/rAthenaCN |
| rathena-intl | 把 rathena NPC 腳本文字抽成 XLIFF 再翻譯的工具（AGPL-3.0，最後 push 2022-02-12）。repo 裡只有抽取程式與測試檔，沒有任何語言的譯文（2026-12-07 用 GitHub API 看過檔案樹） | https://github.com/greatwizard/rathena-intl |
| rAthenaCN_Release | rAthenaCN 的 Windows 發布版（沒有宣告授權，最後 commit 2019-02-06）。616 個有 `mes` 的腳本、共 291,964 行 `mes`，含中文的只有 415 行（公會城堡），其餘仍是英文（2026-12-07 clone 後統計） | https://github.com/CairoLee/rAthenaCN_Release |
| flameblade-ro-translate | 搜尋結果描述為「台灣繁體中文的 rathena NPC 文字翻譯，瀏覽器外掛加約 22 萬句字典，GPL-3.0」，同一作者另有 flameblade-ro-mods。2026-12-07 兩個 repo 都回 404（已刪除或改為私人），拿不到內容 | https://github.com/hitoshic1982/flameblade-ro-translate |
| HadePanda | 以 brHades 為基底、移植 Pandas 功能的伺服器專案，repo 只有 README，不是翻譯（2026-12-07 用 GitHub API 查看） | https://github.com/forever5206526/HadePanda |
| Pandas（熊貓模擬器） | 基於 rathena 的中文模擬器（GPL-3.0）。`npc/cities/prontera.txt` 對話仍是英文（2026-12-07 用 GitHub API 查看） | https://github.com/PandasWS/Pandas |

### 4.1 自研 server 可參考的模擬器（2026-12-08 用 GitHub API 查證）

授權決定參考的方式：MIT 的程式碼可以移植，但要在註解寫出處；GPL-3.0 的只能看行為和設計，不能複製程式碼（跟 roBrowserLegacy、open-midgard 同一條規則）；不是開放原始碼授權的，只看想法。用在哪裡見 自研 server 計畫（未公開）。

| 專案 | 語言與定位 | 授權 | 最近 push | 可以參考什麼 | 網址 |
| --- | --- | --- | --- | --- | --- |
| rust-ro（nmeylan/rust-ro） | Rust，從頭實作。已有登入、建立角色、進入地圖和部分 NPC 腳本 | MIT | 2026-10-12 | 資料庫用 PostgreSQL，資料表沿用 rathena 的結構；`tools/packets` 從資料檔產生封包結構；`server/proxy` 放在 client 和 rathena 之間錄封包；`tools/stat-calc` 產生能力值和傷害的測試資料。只支援 PACKETVER 20120307，封包細節跟本專案的 20260219 不同（README） | https://github.com/nmeylan/rust-ro |
| pAthena／Athena.NET（PallasSoftware/pAthena） | C#／.NET，從頭實作，對象是官方未修改的 iRO client。README 寫已能登入、建立角色、進入地圖，也有 NPC、任務、基本戰鬥與掉落；移動、尋路和聊天還沒完成 | GPL-3.0 | 2026-11-11 | 只看設計。`docs/` 的架構文件主張「一張地圖只有一個權威執行環境，擴充時把整張地圖搬到別台 server」「先量測再優化」。資料庫用 SQL Server | https://github.com/PallasSoftware/pAthena |
| Hercules（HerculesWS/Hercules） | C／C++，成熟的模擬器，login／char／map 分成三支程式 | GPL-3.0 | 2026-12-07 | 封包與遊戲行為的對照。本機在 `upstream/Hercules/`，固定的 commit 見 [501-repos.md](501-repos.md) | https://github.com/HerculesWS/Hercules |
| Pandas（PandasWS/Pandas） | C++，基於 rathena 的中文模擬器 | GPL-3.0 | 2026-11-15 | 只看行為。11/15 有一筆資料庫編碼修正，設計字串欄位時可以對照；NPC 對話仍是英文（見上表） | https://github.com/PandasWS/Pandas |
| RagnarokRebuildTcp（Doddler/RagnarokRebuildTcp） | C# server＋Unity client，接續舊的 RagnarokRebuild | 自訂授權（`license.txt`）：不得用於商業用途，包括收費或接受贊助的 server。不是開放原始碼授權 | 2026-11-15 | 只看想法，不參考程式碼，以免影響之後公開發行。授權檔提到 lidgren、websocket 等網路套件，推論它用自己的通訊協定，不是 RO 的封包 | https://github.com/Doddler/RagnarokRebuildTcp |

## 5. 查詢小技巧

- **rathena 論壇**：不能直接抓取，用搜尋引擎找標題，例如 `site:rathena.org Ragexe 2025`，再請使用者用瀏覽器開。
- **新 client 的支援狀況**：GitHub 上的 rathena issue 和 PR 可以讀，搜尋 `PACKETVER 2025` 或 `PACKETVER_MAIN_NUM`。社群 fork 的 PR 常會寫出實際測試的結果。
- **上游 repo 的新 commit**：見 [501-repos.md](501-repos.md) §2。

## 6. 玩家文章（外觀與裝備參考）

| 主題 | 說明 | 網址 |
| --- | --- | --- |
| twRO 任務攻略（巴哈 RO 板、PTT、部落格、iRO Wiki、Divine Pride 等） | 2026-12-15 查證的完整清單、robots 與轉載規則另立一份，避免這裡重複 | [236-quest-sources.md](../2-dev/23-story/236-quest-sources.md) |
| 巴哈姆特小屋：物理樞機主教配裝 | 使用者提供的外觀參考。文中的服飾（跳鼠耳朵頭帶、哥德式髮圈、鈴鐺貓咪假髮、超大布偶貓、魅力眨眼、貓咪甜甜圈、快閃餐車）對照到的物品編號見 [105-test-shops.md](../1-guide/105-test-shops.md) §4。2026-12-08 用 WebFetch 可以直接讀到文字，圖片看不到 | https://home.gamer.com.tw/artwork.php?sn=6138827 |
