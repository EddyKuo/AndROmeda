# 從 Ragnarok Online 到 twRO，再到 C++20 自研客戶端

2026-12-07 核對。這份紀錄涵蓋台服營運與玩法改版、開源社群的技術演進，以及作者從玩 RO 到自研工具和客戶端的過程。台服時間以發行商公告與同期資料為準。個人早期經歷沿用既有文件的回顧，實作日期從可查的 Git 紀錄起算。

## 台灣《RO 仙境傳說》的營運與版本演進

| 時間 | 台服里程碑 | 研究時對應的資料 |
| --- | --- | --- |
| 2002 | Gravity 在韓國推出 PC 版 Ragnarok Online。5 月簽訂台港授權，6 月已有遊戲新幹線代理的同期報導，Gravity 年報將台港商業上線列為 10 月。 | 授權、公開報導與商業上線是各自有日期的事件。 [Gravity 年報](https://www.sec.gov/Archives/edgar/data/1313310/000114554907001173/h01298e20vf.htm) · [iThome 同期報導](https://www.ithome.com.tw/news/17369) |
| 2000 年代至 2010-09 | 代理時期歷經二轉、轉生與多次 EP 更新。2010 年 9 月切入《新仙境傳說》Renewal，開放三轉與伊甸園。同期公告列出 9/28–9/29 維護與版本升級安排。 | 職業樹、經驗與戰鬥規則屬玩法版本。研究經典與 Renewal 時要記錄伺服器規則及資料庫。 [台服版本整理](https://forum.gamer.com.tw/G2.php?bsn=4212&sn=4312) · [2010 公告備份](https://ronews.ginyuki.com/2010/09/22/post_2770.html) |
| 2016-05 至 2016-06 | 遊戲新幹線結束台服代理。Gravity 向 SEC 報告，自 6/15 起直接營運台灣 RO。 | 代理結束與直營服務開始分別記錄。 [Gravity 2016 年報](https://companiesmarketcap.com/gravity/sec-reports-20f/0001193125-17-145523/) · [Gravity 6-K](https://www.sec.gov/Archives/edgar/data/1313310/000119312516750528/d280433d6k.htm) |
| 2018–2020 | 主線 RO 與《起源》曾在同一 GNJOY 平台並行，官方在 2019 年公布《起源》調整版本設定並合併進愛麗絲伺服器。 | 同一平台帳號可以涵蓋不同遊戲版本，記錄資料時要保留版本及伺服器名稱。 [2018 帳號公告](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=1646) · [起源合併公告](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=3369) |
| 2021 | 台服主線的 EP17.2「賢者遺跡」加入地圖、副本及任務，部分進入條件依賴 EP17.1 的進度。 | 對照內容版本時，客戶端地圖、任務前置及伺服器腳本要各自確認。 [GNJOY EP17.2 更新內容](https://roland.gnjoy.com.tw/Event/ACT_20210526_newUpdate/update) |
| 2022-03-22 | 台服開放首批 13 個四轉職業，等級上限提升至 250，追加六項特性素質。 | 客戶端研究涉及職業 ID、外觀映射、技能介面與新素質。 [GNJOY 四轉專頁](https://event.gnjoy.com.tw/Ro/ACT_20220208_FourthJobOpen) · [四轉改版報導](https://app.mycard520.com.tw/newsro%E7%B6%93%E5%85%B8pc%E7%89%88%E8%BF%8E%E6%8E%A5%E9%87%8D%E5%A4%A7%E6%94%B9%E7%89%88-%E3%80%8Aro-%E4%BB%99%E5%A2%83%E5%82%B3%E8%AA%AA-online%E3%80%8B%E8%BD%89%E8%81%B7%E7%B3%BB%E7%B5%B1%E9%96%8B/) |
| 2023-10-17 | 台服開放擴充次上位職業，同期調整全職業技能，公告另列 AP 恢復相關修正。 | 測試四轉與擴充職業時要記錄職業分類、技能資料、消耗條件與技能調整所屬版本。 [GNJOY 維護公告](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=216303) |
| 2024–2026 | 官方公告可追到 2024 四轉與次上位裝備更新、2025 年 1 月 EP20、12 月 EP21，以及 2026 年職業等級擴充至 275。 | EP 更新涉及地圖、副本、任務與物品。這些公告用於定位台服資料年代。 [2024 維護](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217091) · [EP20](https://ro.gnjoy.com.tw/notice/notice_view.aspx?id=217222) · [EP21](https://ro.gnjoy.com.tw/notice/Notice_View?id=218076) · [GNJOY 公告索引](https://ro.gnjoy.com.tw/Notice/Notice_List?type=4) |

本專案分別記錄地域版本（twRO、kRO、iRO）、玩法規則（經典與 Renewal）、遊戲內容版本（EP）、安裝包及資源格式版本，以及封包相容設定。2026 年實測的 twRO 安裝包是 `RAGNAROK_261002.exe`，其中有 GRF `0x300` 資源。本機連線另採 rAthena 的 `PACKETVER 20260219`。兩項驗證可各自重做。 [twRO 資源實測](../research/foundations/08-grf-extraction-tools.md) · [版本矩陣](../project/version-matrix.md) · [M1B 封包表](../research/server-research/m1b-packets-20260219.md)

## 開源社群如何把 RO 變成可以研究的系統

| 時期 | 技術演進與目前可查的資料 |
| --- | --- |
| 2000 年代 | Athena／jAthena 到 eAthena 一脈累積了伺服器協定、資料與腳本的公開實作。Kore／OpenKore 的研究路徑集中在 headless client、登入至地圖服的連線、伺服器類型和封包長度表。GRF 與地圖工具則讓素材、地圖和圖層逐漸能獨立於官方執行檔檢視。 [Athena 社群史](https://www.eathena.org/history.html) · [OpenKore 筆記](../research/bots/openkore/README.md) · [GRF 工具](../research/foundations/08-grf-extraction-tools.md) |
| 2011–2016 | rAthena 與 Hercules 延續 eAthena 系譜，形成可比對的資料庫、腳本與伺服器實作。roBrowser 將檔案載入、2.5D 場景、ACT 圖層和協定搬進瀏覽器。 [Athena 社群史](https://www.eathena.org/history.html) · [Server 研究](../research/server-research/README.md) · [roBrowserLegacy 沿革](../research/clients/roBrowserLegacy/README.md) |
| 後續至 2026 | roBrowserLegacy 可對照特效、音效、動畫和實際 UI。WARP 整理官方 exe 的版本與可設定行為。Ragnarok Research Lab 的格式文件提供可交叉比對的欄位與樣本測試方式。 [roBrowserLegacy](../research/clients/roBrowserLegacy/README.md) · [WARP](../research/clients/WARP/README.md) · [Ragnarok Research Lab](../research/ragnarokresearchlab/README.md) |
| 本專案於 2026 固定的第二批參考 | open-midgard 提供經典相容性與 C++ 渲染對照。rustnarok-client 提供 Renewal 客戶端及資料驅動技能效果。Korangar 提供 Rust 的封包型別、資源載入、渲染與空間音效。 [open-midgard](../research/clients/open-midgard/README.md) · [rustnarok-client](../research/clients/rustnarok-client/README.md) · [Korangar](../research/clients/korangar/README.md) · [九個 repo 的 commit](../research/repos.md) |

## 個人研究從資源、封包走到線上客戶端

既有筆記把這段研究回溯到 2022 年。作者從小喜歡 RO，也寫 C++，於是從可直接觀察的資源開始，逐步研究遊戲如何呈現和運作。以下依研究先後整理。2022–2025 個別工作沒有原始提交可對照，文件的初稿日期沿用作者記錄。

1. **從可見的素材理解遊戲。** 解包 `data.grf`，處理韓文路徑、區域編碼及 `System/*.lub`，再研究 SPR、ACT、PAL 紙娃娃和 GND、GAT、RSW、RSM 地圖。這條線演進為 VFS、資源解析和紙娃娃合成。 [檔案格式](../research/client-research/03-file-formats.md) · [在地化](../research/client-research/07-localization.md) · [紙娃娃](../research/client-research/08-paper-doll.md)
2. **從網路封包理解遊戲狀態。** 看 OpenKore 如何處理 login → char → map，對照本地協定版本、資料路徑及封包長度。讀 rAthena／Hercules、海外論壇和社群研究，比較伺服器權威、腳本與資料表如何和客戶端分工。 [協定](../research/client-research/02-protocol.md) · [rAthena 對照](../research/foundations/01-rathena-client-support.md) · [伺服器架構](../research/foundations/02-rathena-architecture.md) · [社群脈絡](../research/foundations/03-community-and-sources.md)
3. **設計自己的工具，再把研究接到遊戲迴圈。** 將 Blender 地圖實驗、紙娃娃、引擎選型和素材使用研究收斂成無 GUI 依賴的 C++20 `ro_core`、Qt 6 `ro_studio` 與 SDL3 `ro_client`。PRD 以使用者自行供應素材為前提。 [素材研究](../research/foundations/04-new-game-assets-legal.md) · [引擎選型](../research/foundations/05-engine-choice.md) · [Blender 地圖](../research/foundations/06-3d-maps-blender.md) · [資源重建](../research/foundations/07-rebuild-with-ro-assets.md) · [C++ 路線圖](../research/foundations/09-cpp-stack-and-roadmap.md) · [PRD](../project/10-implementation-prd.md)

文件自記的設計節點包括 2024-06 的 C++20 路線圖初稿，以及 2024-10 的 PRD v1.0。2026-12-04 的 v1.1 把後來選定的上游與實測基準寫回規格。 [路線圖](../research/foundations/09-cpp-stack-and-roadmap.md) · [PRD 版本](../project/10-implementation-prd.md)

## Git 可追溯的交付紀錄

| 日期與 commit | 做到哪一步 | 當時與現行紀錄 |
| --- | --- | --- |
| 12/03 `806e405` | 首次匯入研究文件，固定首批 6 個 submodule。 | [研究版本](../research/repos.md) · [參考來源](../research/references.md) |
| 12/04 `dc7d13f` → `7d606fd` → `db1d6b2` | 提交 `ro_core` 核心與測試，完成第一版 Studio 和離線客戶端，補外觀映射。 | [開發進度](../project/11-ro-core-progress.md) · [工具使用](../guides/12-tools-usage.md) |
| 12/04 `4e7da93` → `a109430` → `2e4f588` | 固定 `20260219`，加入本機 rAthena 測試服與 headless 連線，再接到圖形客戶端。 | [版本矩陣](../project/version-matrix.md) · [本機 GM 測試](../guides/13-gm-test-command-list.md) |
| 12/04–12/05 `64a8fdc` → `c356a46` | 地圖顯示 NPC 與怪物，加入戰鬥、坐下與站起、拾取物品。 | [最初線上審查](../archive/issues/code-review-2026-12-05.md) |
| 12/06 `868e283` → `34d022e` → `09910db` → `b78711c` | 合併線上系統，建立全專案程式碼審查，納入 3 個新參考 repo，再合併客戶端修正。 | [系統表](../project/17-client-systems.md) · [程式碼審查](../development/issues/README.md) · [早期重構評估](../archive/15-codebase-refactor-review.md) |
| 12/06–12/07 `137514c` → `076f789` | 技能流程、特效和掃描三線整合後合併至本機 `main`。全技能與音效實機驗證仍待完成。 | [功能索引](../development/ro-client-features/README.md) · [測試紀錄](../archive/18-skill-testing-and-docs-master.md) · [分支狀態](../project/16-branch-status.md) |
| 12/07 `56e97d1` → `af21557` | AGY 將 48 份過程文件封存，補客戶端比較與接手資料，之後建立缺口總表。 | [歸檔索引](../archive/README.md) · [接手手冊](../development/19-claude-skill-handoff.md) · [缺口總表](../development/20-project-gap-and-bug-master.md) |

目前測試證據、各模組審查範圍與可驗收的下一步見 [21 文件與程式碼核對](../development/21-history-and-code-audit.md)。
