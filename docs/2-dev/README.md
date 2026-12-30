# 2 開發

要改程式或加內容時看這裡。兩邊都會動到的功能，先看 [201](201-client-server-co-development.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 201 | [Client 與 Server 共同開發](201-client-server-co-development.md) | 加新封包、兩邊一起啟動、判斷問題在哪一邊 |
| 202 | [從研究到執行檔](202-from-research-to-programs.md) | 整個專案從無到有的順序：研究、決定、每個階段做出哪支程式 |

## 21 Client

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 211 | [Client 開發指南](21-client/211-client-development.md) | 從這裡開始：程式位置、建置、測試、常見修改 |
| 212 | [程式碼目錄結構](21-client/212-source-layout.md) | 每個資料夾放什麼 |
| 213 | [封包表與產生的編解碼](21-client/213-packet-table.md) | `protocol/packets.yaml` 怎麼寫、怎麼產生程式 |
| 214 | [控制介面與 MCP](21-client/214-mcp-control.md) | client MCP 的工具、欄位、事件和限制 |
| 216 | [Client 的負載與記憶體](21-client/216-load-and-memory.md) | 什麼時候畫、快取的上限、怎麼量、換地圖的停頓 |

## 22 Server

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 221 | [Server 開發指南](22-server/221-server-development.md) | 從這裡開始：架構概要、規則、測試、查問題的工具 |
| 222 | [系統架構](22-server/222-architecture.md) | 專案分層、啟動流程、地圖執行緒、資料庫 |
| 223 | [API 設計](22-server/223-api-design.md) | Game API、封包層、server MCP、GM 指令 |
| 224 | [Script 設計](22-server/224-script-design.md) | rAthena 腳本怎麼編譯和執行 |
| 225 | [擴充操作手冊](22-server/225-how-to-extend.md) | 加封包、腳本指令、GM 指令、技能、資料庫遷移的步驟 |
| 226 | [ro_server 自己的封包](22-server/226-custom-packets.md) | rAthena 沒有、只有 ro_server 會送的封包 |

## 23 劇情與內容

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 231 | [新增劇情流程](23-story/231-adding-story-quests.md) | 從這裡開始：參考網站、寫 NPC、任務視窗、測試，附範例 |
| 232 | [C# NPC 操作參考](23-story/232-content-npc-howto.md) | `Talk` 的所有操作、變數、事件、熱重載 |
| 233 | [內容製作指南](23-story/233-content-pipeline.md) | 新任務、物品、魔物、技能、特效和圖檔打包 |
| 234 | [從腳本反推任務流程](23-story/234-deriving-quest-flow.md) | 找不到攻略時，從 rAthena 腳本看出流程 |
| 235 | [NPC 任務走查測試](23-story/235-npc-quest-walkthrough-tests.md) | 自動走完任務，量腳本涵蓋率 |
| 236 | [任務攻略的線上來源](23-story/236-quest-sources.md) | 每個網站有什麼、哪類任務先看哪裡 |
| 237 | [版本與任務年表](23-story/237-quest-history.md) | EP1.0 到 CH1 的日期、主線順序和對應腳本 |
| 238 | [每個職業從初心者到四轉](23-story/238-job-paths.md) | 20 條轉職路線、條件、怎麼自動測試 |

## 24 城市 3D 重建

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 242 | [3D 重製地圖：使用、建置與驗證](24-city/242-payon-city-build-and-use.md) | `/city`、檢視器按鍵、自己建出地圖檔的指令、測試結果 |
| 243 | [3D 城市的日夜、天氣、水面和反鋸齒](24-city/243-sky-and-weather.md) | `/sky` 指令、一天 30 分鐘、效能 |

## 25 程式設計文件

每支執行檔的設計：需求、架構、流程、錯誤處理、測試，以及從零重做的步驟。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 251 | [全部執行檔：總覽與從零建置](25-programs/251-programs-overview-and-build.md) | 從這裡開始：17 支執行檔的一覽表和建出全部的指令 |
| 252 | [ro_core](25-programs/252-ro-core-design.md) | 讀檔、封包、連線的共用函式庫 |
| 253 | [ro_client](25-programs/253-ro-client-design.md) | 遊戲 client |
| 254 | [ro_studio](25-programs/254-ro-studio-design.md) | 資源檢視器與紙娃娃 |
| 255 | [ro_city_viewer、ro_city_export](25-programs/255-ro-city-design.md) | 3D 地圖的匯出、繪製和打包 |
| 256 | [命令列工具](25-programs/256-command-line-tools-design.md) | GRF、LUB、外觀稽核、連線測試、地圖普查等小工具 |
| 257 | [資料產生器](25-programs/257-data-generators-design.md) | `tools/datagen` 等 Python 腳本 |
| 258 | [ro_server](25-programs/258-ro-server-design.md) | C# 遊戲伺服器 |
| 259 | [ro_bot、ro_diff、ro_proxy](25-programs/259-server-test-tools-design.md) | 伺服器的驗證工具 |

## 26 Agent 與 Client 外掛

`ro_client` 的本機 IPC 外掛平台、外部獨立自動遊玩程序與 YAML 可修改設定檔設計（[分類索引](26-agent/README.md)），搭配 [21 Client](21-client/README.md) 一次性薄宿主插槽。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 261 | [Client Game API 設計與實作契約](26-agent/261-client-game-api.md) | 本機 NDJSON IPC、增量快照、操作票據、輸入仲裁與名稱／尋路查詢 |
| 262 | [Client 外掛平台與生命週期設計](26-agent/262-client-plugin-platform.md) | 獨立外部子程序外掛、權限與控制租約、代繪面板與交付順序 |
| 263 | [RO Client 自動遊玩外掛設計與實作規格](26-agent/263-client-agent.md) | 外部 `ro-agent` 程序：練功、打王、補給、技能、手動接管及驗收 |
| 264 | [職業成長打法與可設定戰鬥策略](26-agent/264-agent-job-profiles.md) | 20 條職業路線、技能選擇、`jobs/*.yaml` 流派與規則追蹤 |
| 265 | [Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本](26-agent/265-agent-control-files.md) | 參考 OpenKore 分檔模型的 YAML 設定檔、JSON Schema 防呆與熱重載 |
| 266 | [Client 外掛 IPC 協定與驗收案例](26-agent/266-plugin-ipc-protocol.md) | 版本、快照同步、票據防重與驗收 |
| 267 | [RO Agent 第一版 Python 實作與 Console 設計](26-agent/267-python-agent-implementation.md) | Textual、Mock、Replay、IPC 串接與打包驗收 |
| 268 | [RO Agent 第二階段：多 Client 與隊伍指揮](26-agent/268-multi-agent-director.md) | 多視窗配對、協作協定、接管與 S2 里程碑 |
| 269 | [RO Agent 第二階段：隊伍 AI、隊形與協作](26-agent/269-party-ai-formation.md) | 坦補打分工、跟隨、集火、救援及 MVP |

## 28 外掛與 Agent 的測試

改外掛宿主、`ro_agent/` 或做實測之前先讀（[分類索引](28-agent-testing/README.md)）。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 281 | [RO Agent 踩雷與測試紀錄](28-agent-testing/281-agent-lessons.md) | 速查表、測試環境、佈置場景、建置與合併 |
| 282 | [RO Agent 踩雷：走路、戰鬥與技能](28-agent-testing/282-agent-lessons-combat.md) | GPS、瞬移、技能沒有回應、狀態、坐騎、隊伍、王、方案 |
| 283 | [RO Agent 踩雷：權限、回城、介面與協定](28-agent-testing/283-agent-lessons-town-and-host.md) | 權限、控制權、票據、花錢、NPC、介面、封包、打包 |
| 284 | [RO Agent 實測結果](28-agent-testing/284-agent-live-results.md) | 各職業與功能的實測數字，還沒實測的項目 |
| 285 | [RO Agent 1.0.0 完成總結](28-agent-testing/285-agent-1-0-summary.md) | 已完成功能、測試結果與後續工作 |
| 286 | [RO Agent 1.0.0 改動清單](28-agent-testing/286-agent-1-0-changes.md) | client、server、agent 各加了什麼、改了什麼、程式在哪裡 |
| 287 | [全職業腳本：從初心者到四轉](28-agent-testing/287-full-career-scripts.md) | 這一輪的目標、完成標準和結果 |
| 288 | [twRO 任務：分工、檔案格式、完成標準](28-agent-testing/288-twro-quests-round.md) | 伊甸園以外的任務誰做哪些、做到哪裡 |
| 289 | [寫和測劇情任務的經驗](28-agent-testing/289-story-quest-lessons.md) | 任務檔怎麼寫、怎麼測才算數、多組怎麼合併 |

[回文件總索引](../README.md)
