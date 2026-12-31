# 文件總索引

先找分類，再看編號。

| 分類 | 適合誰看 |
| --- | --- |
| [1 使用說明](1-guide/README.md) | 想安裝、啟動、遊玩，或用 MCP 操作 |
| [2 開發](2-dev/README.md) | 想改 client、server，或加新劇情 |
| [3 功能說明](3-features/README.md) | 想知道某個功能怎麼做的 |
| [4 現況與測試](4-status/README.md) | 想接手，看做到哪裡、還缺什麼 |
| [5 研究](5-research/README.md) | 想查檔案格式、封包、其他專案 |

## 最常用的文件

| 想做的事 | 文件 |
| --- | --- |
| 看整個專案怎麼從無到有做出來 | [202](2-dev/202-from-research-to-programs.md) |
| 建出全部執行檔 | [251](2-dev/25-programs/251-programs-overview-and-build.md) |
| 第一次建置並連線遊玩 | [101](1-guide/101-build-server-and-client.md) |
| 啟動 ro_server 來玩 | [102](1-guide/102-ro-server-quickstart.md) |
| 查命令列參數 | [108 C++ 程式](1-guide/108-command-line-reference.md)、[109 C# 程式](1-guide/109-server-command-line-reference.md) |
| 看每支程式的設計 | [252～259](2-dev/README.md#25-程式設計文件) |
| 看工具的操作說明 | [103](1-guide/103-tools-usage.md) |
| 用 MCP 讓 AI 操作 | [107](1-guide/107-mcp.md) |
| 兩邊一起開發 | [201](2-dev/201-client-server-co-development.md) |
| 改 client | [211](2-dev/21-client/211-client-development.md) |
| 改 server | [221](2-dev/22-server/221-server-development.md) |
| 新增劇情 | [231](2-dev/23-story/231-adding-story-quests.md) |
| 劇情參考的網站 | [236](2-dev/23-story/236-quest-sources.md) |
| 查 Agent 測試與版本進度 | [28 外掛與 Agent 的測試](2-dev/28-agent-testing/README.md) |
| 看還有什麼沒做 | [421](4-status/42-coverage/421-client-coverage.md) |

## 編號規則

- 第一碼是分類，第二碼是小分類，第三碼是文件。例如 `231` 在 `2-dev/23-story/`。`201` 這種第二碼是 0 且沒有專屬小分類的，直接放在分類底下。
- 編號不重複，檔名和標題都用同一個編號。文件換分類時要換編號，舊編號留著不用。
- 新文件用該小分類的下一個號碼，並加進那個分類的 README。一個小分類滿 9 份時，開新的小分類。
- 做完或過期的文件移到 9，其餘分類放現行的文件。
- `55-upstream/` 和 `94-client-features/` 裡面的檔案不編號，只編資料夾。
- 改完執行 `python tools/docs/build_index.py`，會更新下面的清單，並檢查編號、檔案連結和標題錨點。`python tools/docs/check_urls.py` 檢查外部網址還能不能開。

## 全部文件

<!-- index:begin (tools/docs/build_index.py) -->

### 1 使用說明

| 編號 | 文件 |
| --- | --- |
| 101 | [從零建置本機 RO Server 與 C++ Client](1-guide/101-build-server-and-client.md) |
| 102 | [自研伺服器 ro_server 使用說明](1-guide/102-ro-server-quickstart.md) |
| 103 | [工具使用說明](1-guide/103-tools-usage.md) |
| 104 | [RO GM 指令與測試功能清單](1-guide/104-gm-commands.md) |
| 105 | [本機伺服器的免費服飾商店與商城](1-guide/105-test-shops.md) |
| 106 | [Server／Client 版本對照表](1-guide/106-version-matrix.md) |
| 107 | [用 MCP 操作 client 與 server](1-guide/107-mcp.md) |
| 108 | [命令列參考](1-guide/108-command-line-reference.md) |
| 109 | [伺服器與測試工具命令列參考](1-guide/109-server-command-line-reference.md) |
| 110 | [發佈資料夾 `dist/`](1-guide/110-dist-layout.md) |
| 160 | [開伺服器給朋友玩：放哪裡](1-guide/160-hosting-for-friends.md) |

**11 job-change**

| 編號 | 文件 |
| --- | --- |
| 111 | [轉職總覽、新手與轉生](1-guide/11-job-change/111-job-change-basics.md) |
| 112 | [劍士系的轉職流程](1-guide/11-job-change/112-swordman.md) |
| 113 | [魔法師系的轉職流程](1-guide/11-job-change/113-mage.md) |
| 114 | [弓箭手系的轉職流程](1-guide/11-job-change/114-archer.md) |
| 115 | [服事系的轉職流程](1-guide/11-job-change/115-acolyte.md) |
| 116 | [商人系的轉職流程](1-guide/11-job-change/116-merchant.md) |
| 117 | [盜賊系的轉職流程](1-guide/11-job-change/117-thief.md) |
| 118 | [跆拳系的轉職流程](1-guide/11-job-change/118-taekwon.md) |
| 119 | [其他擴充職業的轉職流程](1-guide/11-job-change/119-expanded.md) |

**12 agent-leveling**

| 編號 | 文件 |
| --- | --- |
| 121 | [從初心者到二轉前：整體流程與這次做的事](1-guide/12-agent-leveling/121-overview.md) |
| 122 | [初學者與一轉：從 Base 1 到 Job 50](1-guide/12-agent-leveling/122-novice-and-job-change.md) |
| 123 | [劍士與商人：從一轉練到 Job 50](1-guide/12-agent-leveling/123-swordman-merchant.md) |
| 124 | [魔法師與服事：從一轉練到 Job 50](1-guide/12-agent-leveling/124-mage-acolyte.md) |
| 125 | [弓箭手和盜賊：從轉職練到 Job 50](1-guide/12-agent-leveling/125-archer-thief.md) |
| 126 | [擴充職業：跆拳、忍者、槍手、超級初學者、召喚師](1-guide/12-agent-leveling/126-expanded-jobs.md) |
| 127 | [撿、賣、存、鑑定、買](1-guide/12-agent-leveling/127-loot-sell-store-buy.md) |
| 128 | [該換的裝備：初心者到 Job 50](1-guide/12-agent-leveling/128-equipment.md) |
| 129 | [怎麼寫 ro-agent 腳本：從一行到 Job 50](1-guide/12-agent-leveling/129-writing-scripts.md) |

**13 training-maps**

| 編號 | 文件 |
| --- | --- |
| 131 | [劍士系單人練功地圖：10 級到 275 級](1-guide/13-training-maps/131-swordman.md) |
| 132 | [商人系單人練功地圖：10 級到 275 級](1-guide/13-training-maps/132-merchant.md) |
| 133 | [盜賊系單人練功地圖：10 級到 275 級](1-guide/13-training-maps/133-thief.md) |
| 134 | [魔法師系單人練功地圖，10 到 275 級](1-guide/13-training-maps/134-mage-line.md) |
| 135 | [服事系單人練功地圖，10 到 275 級](1-guide/13-training-maps/135-acolyte-line.md) |
| 136 | [弓箭手系單人練功地圖，10 到 275 級](1-guide/13-training-maps/136-archer-line.md) |
| 137 | [擴充職業單人練功地圖，1 到 275 級](1-guide/13-training-maps/137-expanded-jobs.md) |
| 138 | [組隊練功地圖](1-guide/13-training-maps/138-party-training-maps.md) |
| 139 | [組隊練功的證據、副本與來源](1-guide/13-training-maps/139-party-evidence-and-instances.md) |

**14 exp-quests**

| 編號 | 文件 |
| --- | --- |
| 141 | [初學者練功，以及可以重複拿經驗的任務](1-guide/14-exp-quests/141-novice-and-exp-quests.md) |

**15 agent-routes**

| 編號 | 文件 |
| --- | --- |
| 151 | [單人路線，Base 1 到 275](1-guide/15-agent-routes/151-solo-routes.md) |
| 152 | [每張圖一小時賺多少、有多危險](1-guide/15-agent-routes/152-map-yields.md) |

### 2 開發

| 編號 | 文件 |
| --- | --- |
| 201 | [Client 與 Server 共同開發](2-dev/201-client-server-co-development.md) |
| 202 | [從研究到執行檔：整個專案怎麼一步步做出來](2-dev/202-from-research-to-programs.md) |

**21 client**

| 編號 | 文件 |
| --- | --- |
| 211 | [Client 開發指南](2-dev/21-client/211-client-development.md) |
| 212 | [程式碼目錄結構](2-dev/21-client/212-source-layout.md) |
| 213 | [封包表與產生的編解碼](2-dev/21-client/213-packet-table.md) |
| 214 | [客戶端控制介面與 MCP（首版）](2-dev/21-client/214-mcp-control.md) |
| 216 | [Client 的負載與記憶體](2-dev/21-client/216-load-and-memory.md) |

**22 server**

| 編號 | 文件 |
| --- | --- |
| 221 | [Server 開發指南](2-dev/22-server/221-server-development.md) |
| 222 | [ro_server 系統架構](2-dev/22-server/222-architecture.md) |
| 223 | [ro_server API 設計](2-dev/22-server/223-api-design.md) |
| 224 | [Script 設計](2-dev/22-server/224-script-design.md) |
| 225 | [ro_server 擴充操作手冊（如何新增）](2-dev/22-server/225-how-to-extend.md) |
| 226 | [ro_server 自己的封包](2-dev/22-server/226-custom-packets.md) |

**23 story**

| 編號 | 文件 |
| --- | --- |
| 231 | [新增劇情流程](2-dev/23-story/231-adding-story-quests.md) |
| 232 | [C# NPC 操作參考（RoServer.Content）](2-dev/23-story/232-content-npc-howto.md) |
| 233 | [全端操作與內容製作指南（`ro_server` ＋ `ro_client` ＋ 圖檔／特效管線）](2-dev/23-story/233-content-pipeline.md) |
| 234 | [從 NPC 腳本反推任務流程](2-dev/23-story/234-deriving-quest-flow.md) |
| 235 | [NPC 任務走查測試](2-dev/23-story/235-npc-quest-walkthrough-tests.md) |
| 236 | [twRO 任務攻略的線上來源](2-dev/23-story/236-quest-sources.md) |
| 237 | [twRO 版本與任務年表](2-dev/23-story/237-quest-history.md) |
| 238 | [每個職業從初心者到四轉的流程與測試](2-dev/23-story/238-job-paths.md) |

**24 city**

| 編號 | 文件 |
| --- | --- |
| 242 | [3D 重製地圖：使用、建置與驗證](2-dev/24-city/242-payon-city-build-and-use.md) |
| 243 | [3D 城市的日夜、天氣、水面和反鋸齒](2-dev/24-city/243-sky-and-weather.md) |

**25 programs**

| 編號 | 文件 |
| --- | --- |
| 251 | [全部執行檔：總覽與從零建置](2-dev/25-programs/251-programs-overview-and-build.md) |
| 252 | [ro_core 設計](2-dev/25-programs/252-ro-core-design.md) |
| 253 | [ro_client 設計](2-dev/25-programs/253-ro-client-design.md) |
| 254 | [ro_studio 設計](2-dev/25-programs/254-ro-studio-design.md) |
| 255 | [ro_city 設計：3D 重製地圖](2-dev/25-programs/255-ro-city-design.md) |
| 256 | [命令列工具設計](2-dev/25-programs/256-command-line-tools-design.md) |
| 257 | [資料產生器與輔助腳本設計](2-dev/25-programs/257-data-generators-design.md) |
| 258 | [ro_server 設計](2-dev/25-programs/258-ro-server-design.md) |
| 259 | [伺服器測試工具設計：ro_proxy、ro_diff、ro_bot 與閘門](2-dev/25-programs/259-server-test-tools-design.md) |

**26 agent**

| 編號 | 文件 |
| --- | --- |
| 261 | [Client Game API 設計與實作契約](2-dev/26-agent/261-client-game-api.md) |
| 262 | [Client 外掛平台與生命週期設計](2-dev/26-agent/262-client-plugin-platform.md) |
| 263 | [RO Client 自動遊玩外掛設計與實作規格](2-dev/26-agent/263-client-agent.md) |
| 264 | [職業成長打法與可設定戰鬥策略](2-dev/26-agent/264-agent-job-profiles.md) |
| 265 | [Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本](2-dev/26-agent/265-agent-control-files.md) |
| 266 | [Client 外掛 IPC 協定與驗收案例](2-dev/26-agent/266-plugin-ipc-protocol.md) |
| 267 | [RO Agent 第一版 Python 實作與 Console 設計](2-dev/26-agent/267-python-agent-implementation.md) |
| 268 | [RO Agent 第二階段：多 Client 與隊伍指揮](2-dev/26-agent/268-multi-agent-director.md) |
| 269 | [RO Agent 第二階段：隊伍 AI、隊形與協作](2-dev/26-agent/269-party-ai-formation.md) |

**28 agent-testing**

| 編號 | 文件 |
| --- | --- |
| 281 | [RO Agent 踩雷與測試紀錄](2-dev/28-agent-testing/281-agent-lessons.md) |
| 282 | [RO Agent 踩雷：走路、戰鬥與技能](2-dev/28-agent-testing/282-agent-lessons-combat.md) |
| 283 | [RO Agent 踩雷：權限、回城、介面與協定](2-dev/28-agent-testing/283-agent-lessons-town-and-host.md) |
| 284 | [RO Agent 實測結果](2-dev/28-agent-testing/284-agent-live-results.md) |
| 285 | [RO Agent 1.0.0 完成總結](2-dev/28-agent-testing/285-agent-1-0-summary.md) |
| 286 | [RO Agent 1.0.0 改動清單：client、server、agent](2-dev/28-agent-testing/286-agent-1-0-changes.md) |
| 287 | [全職業腳本：從初心者到四轉](2-dev/28-agent-testing/287-full-career-scripts.md) |
| 288 | [twRO 任務：分工、檔案格式、完成標準](2-dev/28-agent-testing/288-twro-quests-round.md) |
| 289 | [寫和測劇情任務的經驗](2-dev/28-agent-testing/289-story-quest-lessons.md) |

### 3 功能說明

**31 render**

| 編號 | 文件 |
| --- | --- |
| 311 | [HD-2D 畫面：暗角、調色、光暈、景深、環境天氣與動態鏡頭](3-features/31-render/311-hd2d.md) |
| 312 | [超取樣（SSAA）](3-features/31-render/312-supersampling.md) |
| 313 | [HD 材質包](3-features/31-render/313-hd-texture-pack.md) |
| 316 | [地圖環境音與 RSM2 貼圖捲動](3-features/31-render/316-ambient-uv.md) |
| 317 | [天氣開關（設定視窗）](3-features/31-render/317-weather-switch.md) |
| 318 | [Granny 2（`.gr2`）模型：讀取、姿勢、動畫與繪製](3-features/31-render/318-gr2.md) |
| 319 | [坐騎身體：職業坐騎、通用坐騎與服裝，還有鷹與狼](3-features/31-render/319-mount-bodies.md) |

**32 skills**

| 編號 | 文件 |
| --- | --- |
| 321 | [skill-flow：技能施放流程、傷害數字與狀態圖示位置](3-features/32-skills/321-skill-flow.md) |
| 322 | [skill-fx：技能特效畫不出來的根因與全表掃描](3-features/32-skills/322-skill-fx.md) |
| 323 | [fx-func：技能用到的 FUNC／PRIM／TRAIL 特效列](3-features/32-skills/323-fx-func.md) |
| 324 | [程式繪製的技能效果（fx-proc）](3-features/32-skills/324-fx-procedural.md) |
| 325 | [技能與攻擊的角色動作（skill-motion）](3-features/32-skills/325-skill-motion.md) |
| 326 | [技能說明：還沒學的技能與快捷列上的技能](3-features/32-skills/326-skill-description.md) |
| 327 | [冷卻扇形：技能與物品圖示上的冷卻效果](3-features/32-skills/327-cooldown-fan.md) |
| 328 | [喝藥水的特效與打死魔物後的血條](3-features/32-skills/328-item-use-effects.md) |
| 329 | [傷害數字](3-features/32-skills/329-damage-numbers.md) |

**33 ui**

| 編號 | 文件 |
| --- | --- |
| 331 | [視窗外框、關閉鈕、離開遊戲、技能樹與裝備視窗](3-features/33-ui/331-window-chrome.md) |
| 332 | [視窗半透明](3-features/33-ui/332-window-alpha.md) |
| 333 | [視窗圓角（2026-12-08）](3-features/33-ui/333-round-corners.md) |
| 334 | [捲軸拖曳](3-features/33-ui/334-scrollbar.md) |
| 335 | [小地圖標記：MVP、小王、NPC、城鎮圖示與滑鼠提示](3-features/33-ui/335-minimap-markers.md) |
| 336 | [世界地圖的魔物、建議等級與掉落物](3-features/33-ui/336-world-map-monsters.md) |
| 337 | [記憶迷宮（副本）視窗](3-features/33-ui/337-memorial.md) |
| 338 | [表情泡泡的位置（2026-12-08）](3-features/33-ui/338-emotion-anchor.md) |
| 339 | [魔物頭上的屬性圖示（2026-12-20）](3-features/33-ui/339-mob-elements.md) |

**34 text**

| 編號 | 文件 |
| --- | --- |
| 341 | [怪物、NPC 名稱與 NPC 對話改成 twRO 中文（2026-12-07）](3-features/34-text/341-twro-text.md) |
| 342 | [twRO 中文：對話視窗以外的文字](3-features/34-text/342-twro-text-all.md) |
| 343 | [NPC 對話裡的 `<b>`、`<i>`、`<font>` 與連結標籤](3-features/34-text/343-npc-markup.md) |
| 344 | [client 自己的文字：全中文，和防止英文回來的檢查](3-features/34-text/344-client-text.md) |
| 345 | [twRO 沒有中文的物品、怪物、技能與狀態](3-features/34-text/345-own-names.md) |

**35 movement**

| 編號 | 文件 |
| --- | --- |
| 351 | [GPS 自動尋路](3-features/35-movement/351-gps.md) |
| 352 | [坐著點地面改成轉向](3-features/35-movement/352-sit-turn.md) |
| 353 | [技能瞄準與點擊的自動鎖定（/snap、/itemsnap）](3-features/35-movement/353-target-snap.md) |
| 354 | [快捷鍵補齊（hotkeys）](3-features/35-movement/354-hotkeys.md) |

**36 items**

| 編號 | 文件 |
| --- | --- |
| 361 | [物品說明框與物品資訊（2026-12-25）](3-features/36-items/361-item-hover.md) |

### 4 現況與測試

**42 coverage**

| 編號 | 文件 |
| --- | --- |
| 421 | [ro_client 對 roBrowserLegacy 的涵蓋盤點（coverage）](4-status/42-coverage/421-client-coverage.md) |
| 422 | [遊戲內容涵蓋度盤點（技能、物品、成長、狀態）](4-status/42-coverage/422-mechanics-coverage.md) |
| 423 | [ro_server 技能移植範圍](4-status/42-coverage/423-server-skills-coverage.md) |
| 424 | [ro_server 技能單元涵蓋表](4-status/42-coverage/424-server-skill-units-coverage.md) |
| 425 | [ro_server 物品加成（bonus）涵蓋表](4-status/42-coverage/425-server-item-bonus-coverage.md) |
| 426 | [ro_server 與上游 rAthena 差異分析](4-status/42-coverage/426-rathena-diff.md) |

### 5 研究

| 編號 | 文件 |
| --- | --- |
| 501 | [研究過的 Repo 與版本紀錄](5-research/501-repos.md) |
| 502 | [社群資源與參考網址](5-research/502-references.md) |
| 503 | [從雙人遠征到可錄製的多人冒險](5-research/503-playable-expeditions.md) |
| 504 | [各職業的配點與技能](5-research/504-builds-by-job.md) |
| 505 | [RO 仙境傳說 3（Ragnarok 3）的遊戲機制](5-research/505-ragnarok-3-mechanics.md) |
| 506 | [100 到 200 級穿什麼](5-research/506-gear-100-200.md) |
| 507 | [twRO 任務清單（伊甸園以外）](5-research/507-twro-quest-list.md) |
| 508 | [RO Agent 共用任務、練功與打寶設定](5-research/508-agent-shared-policies.md) |

**51 foundations**

| 編號 | 文件 |
| --- | --- |
| 511 | [rAthena client 版本支援與新封包追蹤](5-research/51-foundations/511-rathena-client-support.md) |
| 512 | [rAthena 架構觀察與開源生態](5-research/51-foundations/512-rathena-architecture.md) |
| 513 | [社群比較：ROLab vs 國外](5-research/51-foundations/513-community-and-sources.md) |
| 514 | [用 RO 素材／紙娃娃系統做新遊戲：可行性](5-research/51-foundations/514-new-game-assets-legal.md) |
| 515 | [引擎選型：ImGui、SDL3、SFML 3、Godot](5-research/51-foundations/515-engine-choice.md) |
| 516 | [Claude + Blender 做 3D 地圖](5-research/51-foundations/516-3d-maps-blender.md) |
| 517 | [不使用官方 Client，以 RO 素材與機制自製引擎之實作研究](5-research/51-foundations/517-rebuild-with-ro-assets.md) |
| 518 | [RO 資源包（GRF／GPF／RGZ／THOR）開源解包與讀取工具整理](5-research/51-foundations/518-grf-extraction-tools.md) |
| 519 | [純 C++20 技術棧拍板與三階段實作規劃（無 ImGui、無 HTML／JS）](5-research/51-foundations/519-cpp-stack-and-roadmap.md) |

**52 client**

| 編號 | 文件 |
| --- | --- |
| 521 | [Client 的版本與支援範圍](5-research/52-client/521-client-landscape.md) |
| 522 | [協定：跨專案對照](5-research/52-client/522-protocol.md) |
| 523 | [檔案格式：跨專案覆蓋與矛盾](5-research/52-client/523-file-formats.md) |
| 524 | [官方 client 內部行為（exe 層）](5-research/52-client/524-client-internals.md) |
| 525 | [渲染與時序：RRL 逆向和 roBrowser 實作對照](5-research/52-client/525-rendering-and-timing.md) |
| 526 | [缺口、待驗證事項與可能的研究方向](5-research/52-client/526-gaps-and-research-directions.md) |
| 527 | [在地化：kRO、iRO、tRO 的翻譯方式](5-research/52-client/527-localization.md) |
| 528 | [紙娃娃系統：角色外觀怎麼由多層 sprite 組成](5-research/52-client/528-paper-doll.md) |

**53 server**

| 編號 | 文件 |
| --- | --- |
| 531 | [架構對照：rathena 與 Hercules](5-research/53-server/531-architecture-comparison.md) |
| 532 | [模擬器與官方 Aegis 的差距](5-research/53-server/532-emulator-vs-aegis.md) |
| 533 | [資料、設定與腳本](5-research/53-server/533-data-config-scripting.md) |
| 534 | [缺口、不一致之處與可能的研究方向](5-research/53-server/534-gaps-and-research-directions.md) |
| 535 | [M1B 封包表：login → char → map（rathena `1c33058`，`PACKETVER 20260219` Main）](5-research/53-server/535-m1b-packets-20260219.md) |
| 536 | [四轉怎麼轉：各國官方條件、直接轉職和 ro_server 的做法](5-research/53-server/536-fourth-job-change.md) |
| 537 | [幻影圖和 150 級以上練功圖的入口、怪和等級懲罰](5-research/53-server/537-illusion-maps-and-gates.md) |
| 538 | [咒術士任務的伺服器規則](5-research/53-server/538-warlock-trial-rathena.md) |
| 539 | [無限之塔試煉：三選一強化的玩法和做法](5-research/53-server/539-tower-trial.md) |

**55 upstream**

| 編號 | 文件 |
| --- | --- |
| 551 | [roBrowserLegacy](5-research/55-upstream/551-roBrowserLegacy/README.md) |
| 552 | [WARP](5-research/55-upstream/552-WARP/README.md) |
| 553 | [open-midgard](5-research/55-upstream/553-open-midgard/README.md) |
| 554 | [rustnarok-client](5-research/55-upstream/554-rustnarok-client/README.md) |
| 555 | [korangar](5-research/55-upstream/555-korangar/README.md) |
| 556 | [rathena](5-research/55-upstream/556-rathena/README.md) |
| 557 | [hercules](5-research/55-upstream/557-hercules/README.md) |
| 558 | [openkore](5-research/55-upstream/558-openkore/README.md) |
| 559 | [ragnarokresearchlab](5-research/55-upstream/559-ragnarokresearchlab/README.md) |

**56 eden-quests**

| 編號 | 文件 |
| --- | --- |
| 561 | [伊甸園看板：Base 11–25 和 26–40](5-research/56-eden-quests/561-boards-11-40.md) |
| 562 | [伊甸園看板：Base 41–55、56–70、71–85](5-research/56-eden-quests/562-boards-41-85.md) |
| 563 | [伊甸園看板：Base 86–90 和 91–99](5-research/56-eden-quests/563-boards-86-99.md) |
| 564 | [伊甸園：入會、教學任務和其他設施](5-research/56-eden-quests/564-joining-tutorial-services.md) |
| 565 | [伊甸園裝備：保亞的訓練課程](5-research/56-eden-quests/565-gear-boya.md) |
| 566 | [伊甸園高階訓練：晤勒的五門課、米賀爾的裝備和皮凱伊的武器強化](5-research/56-eden-quests/566-gear-ur.md) |
| 567 | [伊甸園每日任務：Base 100–140](5-research/56-eden-quests/567-daily-100-140.md) |
| 568 | [伊甸園任務：各國官方伺服器和玩家建議](5-research/56-eden-quests/568-web-sources.md) |

<!-- index:end -->
