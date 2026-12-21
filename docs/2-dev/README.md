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

[回文件總索引](../README.md)
