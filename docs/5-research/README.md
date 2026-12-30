# 5 研究

查官方行為、檔案格式、封包，以及其他專案怎麼做。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 501 | [參考專案的版本](501-repos.md) | 九個 repo 的固定 commit 與更新方式 |
| 502 | [社群資源](502-references.md) | 論壇、工具、資料網站 |
| 503 | [從雙人遠征到可錄製的多人冒險](503-playable-expeditions.md) | Server、Client、Agent 八個發展方向與首關驗收 |
| 504 | [各職業的配點與技能](504-builds-by-job.md) | 94 個職業從初學者到四轉的素質、特性、技能與出處 |
| 505 | [RO 仙境傳說 3 的機制](505-ragnarok-3-mechanics.md) | 還沒上市的續作：賽季、職業、自動戰鬥、裝備、經濟、公會戰，和經典 RO 的差別 |
| 506 | [100 到 200 級穿什麼](506-gear-100-200.md) | 真人玩家的換裝順序、這個伺服器拿得到什麼、每一件值不值得、貴族裝備怎麼換 |
| 507 | [twRO 任務清單（伊甸園以外）](507-twro-quest-list.md) | 台服現在的每日任務、各 EP 主線、城鎮任務、副本，伺服器有沒有、ro-agent 會不會做；逐筆的表是 [TSV](507-twro-quest-list.tsv) |
| 508 | [RO Agent 共用任務、練功與打寶設定](508-agent-shared-policies.md) | 共用流程、職業差異、路線統計與資料化驗收 |

任務攻略的網站和版本年表在 [236](../2-dev/23-story/236-quest-sources.md)、[237](../2-dev/23-story/237-quest-history.md)。

<a id="早期研究與設計"></a>

## 51 早期研究與設計

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 511 | [rAthena 與 client 版本](51-foundations/511-rathena-client-support.md) | 版本支援、新封包怎麼追 |
| 512 | [rAthena 架構](51-foundations/512-rathena-architecture.md) | 架構觀察與開源生態 |
| 513 | [社群與資料來源](51-foundations/513-community-and-sources.md) | ROLab 和國外社群 |
| 514 | [素材與法律](51-foundations/514-new-game-assets-legal.md) | 用 RO 素材做新遊戲的可行性 |
| 515 | [引擎選型](51-foundations/515-engine-choice.md) | ImGui、SDL3、SFML 3、Godot |
| 516 | [用 Blender 做地圖](51-foundations/516-3d-maps-blender.md) | 3D 地圖製作 |
| 517 | [用 RO 素材自製引擎](51-foundations/517-rebuild-with-ro-assets.md) | 不用官方 client 的做法 |
| 518 | [GRF 解包工具](51-foundations/518-grf-extraction-tools.md) | 開源解包與讀取工具 |
| 519 | [C++ 路線圖](51-foundations/519-cpp-stack-and-roadmap.md) | 技術選擇與三個階段 |

## 52 Client 研究

總覽見 [52 README](52-client/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 521 | [Client 的版本](52-client/521-client-landscape.md) | 各專案支援範圍 |
| 522 | [協定](52-client/522-protocol.md) | 跨專案對照 |
| 523 | [檔案格式](52-client/523-file-formats.md) | 覆蓋範圍與矛盾 |
| 524 | [官方 client 內部行為](52-client/524-client-internals.md) | exe 層 |
| 525 | [渲染與時序](52-client/525-rendering-and-timing.md) | 逆向結果與實作對照 |
| 526 | [缺口與研究方向](52-client/526-gaps-and-research-directions.md) | 待驗證的事 |
| 527 | [在地化](52-client/527-localization.md) | kRO、iRO、tRO 的翻譯方式 |
| 528 | [紙娃娃系統](52-client/528-paper-doll.md) | 角色外觀怎麼組成 |

## 53 Server 研究

總覽見 [53 README](53-server/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 531 | [架構對照](53-server/531-architecture-comparison.md) | rAthena 與 Hercules |
| 532 | [模擬器與官方的差距](53-server/532-emulator-vs-aegis.md) | Aegis 行為 |
| 533 | [資料、設定與腳本](53-server/533-data-config-scripting.md) | 兩個模擬器的做法 |
| 534 | [缺口與研究方向](53-server/534-gaps-and-research-directions.md) | 不一致的地方 |
| 535 | [M1B 封包表](53-server/535-m1b-packets-20260219.md) | 登入到進地圖，PACKETVER 20260219 |
| 539 | [無限之塔試煉](53-server/539-tower-trial.md) | 三選一強化的玩法、數值和做法 |

## 55 參考專案筆記

每個專案一個資料夾，裡面的檔名不編號。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 551 | [roBrowserLegacy](55-upstream/551-roBrowserLegacy/README.md) | 瀏覽器版 client |
| 552 | [WARP](55-upstream/552-WARP/README.md) | 官方 client 修改工具 |
| 553 | [open-midgard](55-upstream/553-open-midgard/README.md) | C++ client |
| 554 | [rustnarok-client](55-upstream/554-rustnarok-client/README.md) | Rust client |
| 555 | [korangar](55-upstream/555-korangar/README.md) | Rust client |
| 556 | [rAthena](55-upstream/556-rathena/README.md) | 伺服器 |
| 557 | [Hercules](55-upstream/557-hercules/README.md) | 伺服器 |
| 558 | [OpenKore](55-upstream/558-openkore/README.md) | 自動化 client |
| 559 | [Ragnarok Research Lab](55-upstream/559-ragnarokresearchlab/README.md) | 檔案格式與官方行為 |

## 56 伊甸園的全部任務

總覽見 [56 README](56-eden-quests/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 561 | [看板 11–40 級](56-eden-quests/561-boards-11-40.md) | 討伐、收集、運送，24 個 |
| 562 | [看板 41–85 級](56-eden-quests/562-boards-41-85.md) | 45 個，和四個選不到的 |
| 563 | [看板 86–99 級](56-eden-quests/563-boards-86-99.md) | 30 個 |
| 564 | [入會、教學和設施](56-eden-quests/564-joining-tutorial-services.md) | 房間怎麼連、考題答案 |
| 565 | [裝備課程](56-eden-quests/565-gear-boya.md) | 12 級起，三個階段七門課 |
| 566 | [高階訓練](56-eden-quests/566-gear-ur.md) | 60 級起五門課、防具附魔、武器強化 |
| 567 | [每日任務 100–140 級](56-eden-quests/567-daily-100-140.md) | 61 個，和好運彩券 |
| 568 | [官方差別和玩家建議](56-eden-quests/568-web-sources.md) | 台、韓、日、iRO 的網頁整理 |

[上游原始碼位置](../../upstream/README.md) · [回文件總索引](../README.md)
