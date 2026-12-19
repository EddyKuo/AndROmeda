# 5 研究

查官方行為、檔案格式、封包，以及其他專案怎麼做。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 501 | [參考專案的版本](501-repos.md) | 九個 repo 的固定 commit 與更新方式 |
| 502 | [社群資源](502-references.md) | 論壇、工具、資料網站 |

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
| 529 | [跨客戶端差距](52-client/529-client-gap-review.md) | 各專案做了什麼、我們缺什麼 |

## 53 Server 研究

總覽見 [53 README](53-server/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 531 | [架構對照](53-server/531-architecture-comparison.md) | rAthena 與 Hercules |
| 532 | [模擬器與官方的差距](53-server/532-emulator-vs-aegis.md) | Aegis 行為 |
| 533 | [資料、設定與腳本](53-server/533-data-config-scripting.md) | 兩個模擬器的做法 |
| 534 | [缺口與研究方向](53-server/534-gaps-and-research-directions.md) | 不一致的地方 |
| 535 | [M1B 封包表](53-server/535-m1b-packets-20260219.md) | 登入到進地圖，PACKETVER 20260219 |

## 54 C# 伺服器研究

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 541 | － | 工作量拆解 |
| 542 | － | 由 client 反推要做哪些封包 |
| 543 | － | 相近的專案 |
| 544 | － | 資料表與遷移 |
| 545 | － | 方案比較 |
| 546 | － | 測試方案與 MCP |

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

[上游原始碼位置](../../upstream/README.md) · [回文件總索引](../README.md)
