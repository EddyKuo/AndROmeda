# 21 文件沿革、程式碼核對與實作驗收

2026-12-07。自研程式碼基準為 `feature/ro-client-skill-complete @ af21557`，與本機 `main @ 076f789` 的程式碼和上游固定版本相同。本輪用 Git 紀錄核對各階段文件、全體 Markdown 的相對路徑、各自研模組的入口與高影響問題，以及九個參考 repo 的相關實作。既有全專案審查保留其原始 commit 和狀態描述。上游未逐行稽核與建置。 [Git 時間軸](../history/00-ro-community-history-and-journey.md) · [首輪全專案審查](issues/full-review-2026-12-06.md)

## 文件沿革與現行入口

- `806e405` 開始保留設計與參考程式的可追溯紀錄。前期個人研究以回顧呈現，台服改版附同期資料，後續實作節點附 commit。要判斷哪篇文件反映目前行為，可先查 [時間軸](../history/00-ro-community-history-and-journey.md) 和 [主索引](../README.md)。
- `56e97d1` 將 40 份功能日誌、6 份分冊審查和編號 14、15 兩份文件原文搬入封存。這次按 Git 的搬移清單修了 1,306 個相對路徑，涵蓋檔案搬移前後的引用、GM 指令對 rAthena 的原始碼參考及舊 issue 引用。功能運作以現行覆蓋清單為入口，歷史測試情境仍能回查原文。 [功能索引](ro-client-features/README.md) · [歷史歸檔](../archive/README.md)
- AGY 的合併前盤點保留當時的數據和交付快照。四條技能分支均已合入本機 `main`，目前四個 worktree 仍登記。後續接手用現行分支資訊與本輪複核，原始承諾和測試計畫可回溯。 [分支狀態](../project/16-branch-status.md) · [AGY 盤點](../archive/18-skill-testing-and-docs-master.md) · [Claude 接手](19-claude-skill-handoff.md)

## 自研程式碼核對與驗收

| 範圍 | 證據及修改建議 | 可驗收結果 |
| --- | --- | --- |
| `ro_core` 資源與地圖 | 紙娃娃點陣化會把變換後邊界直接轉整數，再以尺寸配置陣列。加上邊界、面積及乘法檢查。地圖快取先寫索引再提交模型，改在插入成功後發佈索引。地形每三角形使用面法線，建議連續頂面採共享角點法線。 [紙娃娃](../../ro_core/src/sprite_raster.cpp#L94) · [模型索引](../../ro_core/src/map_scene.cpp#L107) · [地形](../../ro_core/src/terrain.cpp#L25) | 自製 ACT 大尺寸圖層回傳可診斷的錯誤。模型載入失敗後的 placement 保持無模型。固定鏡頭下連續坡面明暗平順，牆和擋土面保有硬邊。 |
| `ro_client` 登入、狀態、渲染與音效 | 換圖已先建立候選 renderer，郵件附件也已有物品快照。當前重點為技能事件歸因、音效播放階段、RSM2 UV 與 RSW 聲源接線，以及從乾淨安裝啟動所需的封包表。 [客戶端審查修正](issues/ro-client-fix-list-2026-12-06.md) · [跨客戶端差距與逐項驗收](../research/client-research/09-client-gap-review.md) | 按差距表驗收登入至換圖、失敗時保留舊畫面。獨立驗證按鍵、伺服器應答、效果排程、實際畫面、播放與換圖清理。 |
| `ro_studio` 素材瀏覽與預覽 | 視窗層同步掛載資源、重整檔案清單與讀預覽。先量測大型 GRF 的開啟與篩選。若搬移工作，保留 Qt 主執行緒的 model 更新和視窗生命週期，由載入工作傳回完成結果。 [掛載](../../ro_studio/src/studio_window.cpp#L103) · [篩選與預覽](../../ro_studio/src/studio_window.cpp#L275) · [Studio 詳細審查](../archive/issues/ro-studio-review.md) | 掛載大型資料後仍能取消或關窗，錯誤輸入能顯示原因。快速切換選項時不出現上一筆預覽。 |
| `tools` 技能掃描、資料產生與診斷 | `--redo` 先刪對應原始列，限定職業的報表會篩掉其他職業。掃描採保留嘗試紀錄和完成狀態，完整報表與單職結果用不同輸出，診斷保留封包及原因。其他工具缺口沿用既有審查逐項核對。 [技能報表](../../tools/testing/skill_sweep.py#L191) · [重測](../../tools/testing/skill_sweep.py#L288) · [工具詳細審查](../archive/issues/tools-server-build-review.md) | 單職掃描及中途終止後前次原始資料仍在，跑全量報表涵蓋計畫中的所有職業。 |
| `server` 測試環境 | 容器入口以固定等待啟動三程序，再 `wait -n`。先用健康檢查確認啟動完成，驗證停止訊號和剩餘程序關閉路徑。 [容器啟動](../../server/start.sh) · [本機伺服器](../../server/docker-compose.yml) · [既有連線基準](../research/server-research/m1b-packets-20260219.md) | 從乾淨容器登入、選角、進圖，測重啟與正常停止，確認其餘程序能退出及存檔。 |
| CMake、CI 與部署 | 現有 CI 執行核心與工具建置，GUI 選項預設關閉。兩個 GUI 各加一條可重現的建置或 smoke case，先定位乾淨安裝的 DLL、封包表及外部資料查找。 [建置選項](../../CMakeLists.txt#L22) · [CI](../../.github/workflows/ro-core.yml) | 發佈產物在乾淨目錄可啟動並輸出環境版本，原生平台測試結果獨立記錄。 |

## 九個固定版本的比對重點

| 上游 | 可借鏡的實作與本地對照 |
| --- | --- |
| rAthena | 本機 M1B 的伺服器權威。查版本、封包、資料庫與拒絕原因，選用同一份建置跑 GM、技能與副本驗收。 [封包設定](../../upstream/rathena/src/config/packets.hpp) · [本地支援](../research/foundations/01-rathena-client-support.md) |
| Hercules | 另一套 Athena 伺服器的封包分支、規則配置與外掛邊界。適合發現本地實作誤把 rAthena 特例寫成共同規則。 [封包設定](../../upstream/Hercules/src/common/mmo.h) · [Hercules 研究](../research/servers/hercules/README.md) |
| OpenKore | 逐服設置與無圖形版本資料可借鏡到本地 headless smoke 與可追溯封包表。 [版本配置](../../upstream/openkore/tables/servers.txt) · [研究](../research/bots/openkore/README.md) |
| roBrowserLegacy | 本地效果、網路與 UI 的主要對照。優先借鏡相鄰格平滑法線、單位光照和事件重播。 [地形載入](../../upstream/roBrowserLegacy/src/Loaders/Ground.js) · [研究](../research/clients/roBrowserLegacy/README.md) |
| WARP | 補官方客戶端版本及設定的對照來源，用於相容性文件。 [設定目錄](../../upstream/WARP/Patches.yml) · [研究](../research/clients/WARP/README.md) |
| Ragnarok Research Lab | 地表照明、lightmap 和格式的參考圖例，可作本地截圖驗收條件。 [場景照明](../../upstream/ragnarokresearchlab.github.io/docs/rendering/scene-lighting.md) · [研究](../research/ragnarokresearchlab/README.md) |
| open-midgard | 2008 Sakexe 的獨立版本目標。借鏡 GR2 與環境音範圍測試。 [環境音測試](../../upstream/open-midgard/tools/tests/AmbientSoundTests.cpp) · [研究](../research/clients/open-midgard/README.md) |
| rustnarok-client | 技能分事件選 cue、環境音、RSM2 UV 和副本顯示已有可讀執行路徑。用本機封包及 twRO 資源逐筆驗收。 [技能效果資料](../../upstream/rustnarok-client/src/fx/effects.txt) · [研究](../research/clients/rustnarok-client/README.md) |
| Korangar | 背景資源準備、空間音效與分階段載入可供架構對照。 [背景載入](../../upstream/korangar/korangar/src/loaders/async/mod.rs) · [研究](../research/clients/korangar/README.md) |

固定 commit 見 [研究版本](../research/repos.md)。以 `git submodule status` 核對九筆，九個上游的 `git status --porcelain` 皆為空。

## 本輪驗證和接手順序

1. **先讓技能報表可採信。** 以合成輸入直接叫 `classify()`，僅有詠唱得到 `noeffect`，僅有地面單位得到 `effect`，無關紅字得到 `rejected`，普通聊天得到 `noresponse`。把施法結果、效果、音效和無關通知保存在各自欄位。對本機資料讀取得 `raw.tsv` 869 筆、869 組不同職業／技能、涵蓋 71 職，`results.tsv` 只有 28 筆。全量報表和 79 職目標仍待完成。 [分類來源](../../tools/testing/skill_sweep.py#L122) · [技能測試盤點](20-project-gap-and-bug-master.md)
2. **補使用者看得見的缺口。** 音效先驗證冰箭術及有已知檔案路徑差異的技能，確認解碼、送入裝置、實際可聽。地形以固定光源和鏡頭比對平滑坡面及硬邊。再補地面單位、RSM2 UV 和環境音。 [客戶端逐項驗收](../research/client-research/09-client-gap-review.md) · [地形早期診斷](../archive/issues/terrain-flat-shading.md)
3. **補既有 Core／Studio／工具與交付問題。** 核心先做素材邊界與錯誤路徑，再驗證 Studio、容器停止、發佈及本機連線。這次在現有 Windows Release 建置執行 `ctest --test-dir build -C Release --output-on-failure`，40/40 通過。尚無本輪重新編譯、GUI 實機音效、完整線上技能掃描及跨平台安裝的新證據。 [優先項與既有問題](20-project-gap-and-bug-master.md) · [工具與操作](../guides/12-tools-usage.md)
