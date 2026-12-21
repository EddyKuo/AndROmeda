# 202 從研究到執行檔：整個專案怎麼一步步做出來

這份給想從零重做一次的人。照順序說明每個階段在回答什麼問題、讀哪些資料、做出哪支程式，以及怎麼確認做對了。每支程式的設計細節在 [25 程式設計](README.md#25-程式設計文件)，建置指令在 [251](25-programs/251-programs-overview-and-build.md)。

## 1. 全貌

```mermaid
flowchart TB
    subgraph R["研究"]
        R1["參考專案<br/>固定 commit"] --> R2["檔案格式"]
        R1 --> R3["協定與 PACKETVER"]
        R1 --> R4["畫面與時序"]
        R1 --> R5["伺服器規則"]
    end
    subgraph T["工具"]
        T1["ro_grf_tool"] --> T2["ro_lub_dump"] --> T3["build_appearance.py<br/>等資料產生器"]
    end
    subgraph C["Client"]
        C1["ro_core"] --> C2["ro_studio"]
        C1 --> C3["ro_client"]
    end
    subgraph S["Server"]
        S0["rAthena（Docker）"] --> S1["ro_proxy<br/>錄封包"] --> S2["ro_server"] --> S3["ro_bot／ro_diff"]
    end
    subgraph M["3D 地圖"]
        M1["ro_city_export"] --> M2["Blender"] --> M3["city.grf"] --> M4["ro_city_viewer"]
    end
    R2 --> C1
    R2 --> T1
    R3 --> C1
    R3 --> S1
    R4 --> C3
    R5 --> S2
    T3 --> C2
    T3 --> C3
    S0 <-->|"ro_connect_test 先驗證"| C3
    M3 --> C3
```

順序不能亂換的原因有兩個：

- 畫面靠檔案格式，檔案格式沒讀對，後面看到的錯都分不出是誰的錯。所以先做讀檔，再做畫面。
- 自己的 server 要拿 rAthena 當標準答案。client 先連 rAthena 做到能玩，再換成自己的 server，兩邊出錯時才知道是哪一邊。

## 2. 研究怎麼做

### 2.1 先固定參考版本

九個參考專案用 Git submodule 放在 `upstream/`，每個都鎖在一個 commit。研究筆記寫「某檔案的某函式怎麼做」時，指的就是那個版本，日後上游改了也查得到。

| 專案 | 用來回答的問題 | 筆記 |
| --- | --- | --- |
| rAthena | 伺服器規則、封包結構、資料表、NPC 腳本 | [556](../5-research/55-upstream/556-rathena/README.md) |
| Hercules | 和 rAthena 對照，補物品資料 | [557](../5-research/55-upstream/557-hercules/README.md) |
| roBrowserLegacy | client 每個封包和視窗的行為、特效表 | [551](../5-research/55-upstream/551-roBrowserLegacy/README.md) |
| rustnarok-client | GR2 模型、程式繪製的特效 | [554](../5-research/55-upstream/554-rustnarok-client/README.md) |
| korangar、open-midgard | 其他 client 的做法，互相核對 | [555](../5-research/55-upstream/555-korangar/README.md)、[553](../5-research/55-upstream/553-open-midgard/README.md) |
| OpenKore | 封包收發的另一份實作 | [558](../5-research/55-upstream/558-openkore/README.md) |
| WARP | 官方 client 的內部行為 | [552](../5-research/55-upstream/552-WARP/README.md) |
| ragnarokresearchlab | 檔案格式、渲染與時序的逆向結果 | [559](../5-research/55-upstream/559-ragnarokresearchlab/README.md) |

固定的 commit 和更新方式在 [501](../5-research/501-repos.md)。

### 2.2 一個問題的查證順序

1. 在 `upstream/` 找至少兩份獨立實作，記下檔案和函式名稱。
2. 兩份說法不同時，把矛盾寫進研究文件，不要先選一邊。
3. 用手上的資源實測，例如掃過整個 GRF 的每個檔案，看哪一種解法全部成立。
4. 還是無法判定的，標成「推論」，寫清楚需要什麼證據才能確定。
5. 把結論寫成測試。測試資料自己造，不放遊戲原始檔，所以沒有遊戲資源的電腦也能跑。

RSM 1.5 版就是這樣查的：490 個檔案的 volume box 數量後面都多一個 int32，值全是 0。三份參考實作都沒讀這段，用途無法判定，所以程式只記下剩幾個位元組沒讀，不猜它的意思。

### 2.3 研究文件的入口

| 主題 | 文件 |
| --- | --- |
| 選技術和引擎 | [515](../5-research/51-foundations/515-engine-choice.md)、[519](../5-research/51-foundations/519-cpp-stack-and-roadmap.md) |
| 資源包與檔案格式 | [518](../5-research/51-foundations/518-grf-extraction-tools.md)、[523](../5-research/52-client/523-file-formats.md) |
| 協定與封包版本 | [522](../5-research/52-client/522-protocol.md)、[535](../5-research/53-server/535-m1b-packets-20260219.md) |
| 渲染、時序、紙娃娃 | [525](../5-research/52-client/525-rendering-and-timing.md)、[528](../5-research/52-client/528-paper-doll.md) |
| 伺服器架構 | [512](../5-research/51-foundations/512-rathena-architecture.md)、[531](../5-research/53-server/531-architecture-comparison.md)、[533](../5-research/53-server/533-data-config-scripting.md) |
| 用 Blender 做地圖 | [516](../5-research/51-foundations/516-3d-maps-blender.md) |

## 3. 先做的幾個決定

| 決定 | 理由 |
| --- | --- |
| C++20 靜態庫 `ro_core` 不碰畫面 | Qt 的 Studio、SDL 的 client 和命令列工具都要讀同一批檔案。讀檔和封包放在沒有畫面的函式庫，才能共用、也才容易測 |
| client 用 SDL3 和 OpenGL 3.3 | 需要 3D 地圖和自訂 shader。OpenGL 3.3 在一般電腦都能跑 |
| Studio 用 Qt 6 Widgets | 幾十萬筆檔案的樹狀清單、搜尋和中文輸入，Qt 都已經有了 |
| `PACKETVER` 固定 20260219（Main） | 只支援一版，封包表才不會變成一堆分支。理由見 [106](../1-guide/106-version-matrix.md) §7 |
| 封包只定義一次 | `protocol/packets.yaml` 同時產生 C++ 和 C#，兩邊不會各寫各的，見 [213](21-client/213-packet-table.md) |
| server 用 C#／.NET 10 和 PostgreSQL | 和 rAthena 的程式分開，行為用封包比對來核對，見 [258](25-programs/258-ro-server-design.md) |
| 遊戲資源不進 repo | 資源屬於遊戲公司。程式只讀使用者自己準備的檔案，產生的資料表也留在 `build/` |

## 4. 分階段實作

每一階段都有「做完的樣子」。沒有達到就不要往下走。

### 階段 1：讀資源包

- **做什麼**：`ro_core` 的 GRF 讀取（0x102、0x200、0x300）、DES 解碼、zlib、CP949 轉 UTF-8、多個封存檔疊加。
- **做出的程式**：`ro_grf_tool.exe`。
- **做完的樣子**：`ro_grf_tool verify` 能把整個 `data.grf` 每個檔案都解開，沒有失敗。
- **設計**：[252](25-programs/252-ro-core-design.md)、[256](25-programs/256-command-line-tools-design.md)。

### 階段 2：讀遊戲資料表

- **做什麼**：官方資料表是編譯過的 Lua 5.1（`.lub`），而且用 32 位元長度的字串格式，一般 64 位元的 Lua 讀不進來。建置時修補 Lua 的載入程式，再把表匯出成 JSON。
- **做出的程式**：`ro_lub_dump.exe`，接著是 `tools/datagen/build_appearance.py`。
- **做完的樣子**：產生的 `appearance_db.json` 是有效 JSON，職業、髮型、武器、頭飾都對得到圖檔。
- **設計**：[256](25-programs/256-command-line-tools-design.md)、[257](25-programs/257-data-generators-design.md)。

### 階段 3：紙娃娃

- **做什麼**：解析 SPR、ACT、PAL，依錨點把身體、頭、頭飾、武器、盾牌、披風疊起來，處理 8 個方向和前後順序。
- **做出的程式**：`ro_studio.exe` 和 `ro_appearance_audit.exe`。
- **做完的樣子**：Studio 能看任何職業的任何動作；稽核工具逐一檢查每個職業和每件物品，沒有畫不出來又說不出原因的項目。
- **設計**：[254](25-programs/254-ro-studio-design.md)、[256](25-programs/256-command-line-tools-design.md)。

### 階段 4：地圖

- **做什麼**：讀 RSW（擺設、光源、水面）、GND（地表、光照圖）、GAT（可走格）、RSM／RSM2（模型），做 A* 尋路。
- **做出的程式**：`ro_map_survey.exe`、`ro_map_media_scan.exe`，以及能離線逛地圖的 `ro_client.exe`。
- **做完的樣子**：普查工具掃過所有地圖，載不起來的都能說明原因；從正上方看，把不可走的格子疊在畫面上，和牆壁對得上，沒有鏡像。
- **設計**：[253](25-programs/253-ro-client-design.md)。

### 階段 5：連線

- **做什麼**：用 Docker 建一個固定版本的 rAthena，再實作登入、選角、進地圖三段連線。先做沒有畫面的版本，連線出錯時就不用懷疑畫面程式。
- **做出的程式**：`ro_connect_test.exe`，之後 `ro_client --online`。
- **做完的樣子**：`ro_connect_test` 能登入、列出角色、進入地圖並重新連線；client 能走路、看到 NPC 和魔物、換地圖。
- **怎麼做**：[101](../1-guide/101-build-server-and-client.md) §2、§5，封包見 [535](../5-research/53-server/535-m1b-packets-20260219.md)。

### 階段 6：把 client 做到能玩

- **做什麼**：戰鬥、物品、技能、特效、音效、各種視窗、中文對照、快捷鍵。每個功能一個資料模組、一個視窗模組、一個封包處理函式，互相不直接呼叫。
- **怎麼確認**：技能逐一自動施放並截圖（`--skill-sweep`），封包和介面對照清單在 [421](../4-status/42-coverage/421-client-coverage.md)。
- **接著做的**：GPS、HD-2D 畫面、HD 材質、天氣、MCP 控制介面，各有一份 [功能說明](../3-features/README.md)。

### 階段 7：自己的伺服器

- **做什麼**：`ro_server` 直接讀 rAthena 的資料檔和 NPC 腳本，自己實作規則、腳本引擎、持久化。
- **做出的程式**：`ro_server.exe`，加上三支驗證工具：`ro_proxy.exe`（夾在中間錄封包）、`ro_diff.exe`（同一組動作在兩邊各做一次再比封包）、`ro_bot.exe`（大量假玩家做負載測試）。
- **做完的樣子**：同樣的動作在 rAthena 和 `ro_server` 收到的封包一致，不一致的都寫進 [差異清單](../4-status/42-coverage/426-rathena-diff.md) 並說明是不是故意的。
- **設計**：[258](25-programs/258-ro-server-design.md)、[259](25-programs/259-server-test-tools-design.md)。

### 階段 8：3D 地圖

- **做什麼**：把原始地圖匯出成 glTF，在 Blender 重做建築和植物，再打包成一個 GRF 給 client 讀。走路用的還是原本的 GAT，所以伺服器完全不用改。
- **做出的程式**：`ro_city_export.exe`、`ro_city_viewer.exe`。
- **做完的樣子**：`/city` 切換前後，角色站的格子和高度一致；路上沒有擋路的東西。
- **設計**：[255](25-programs/255-ro-city-design.md)、[242](24-city/242-payon-city-build-and-use.md)。

## 5. 每次改動的固定流程

1. 先寫會失敗的測試，或先錄下目前錯誤的封包或截圖。
2. 查 `upstream/` 確認正確行為，把檔案和函式名稱寫進註解或文件。
3. 改程式，跑相關測試。
4. 跑完整測試：C++ 用 `ctest`，C# 用 `dotnet test`，指令見 [251](25-programs/251-programs-overview-and-build.md) §5。
5. 開程式實際看一次。離線畫面用 `--screenshot`，連線行為用測試帳號。
6. 更新功能說明和參數文件，執行 `python tools/docs/build_index.py --check`。

動手改 client 之前看 [211](21-client/211-client-development.md)，改 server 看 [221](22-server/221-server-development.md)，兩邊都要改看 [201](201-client-server-co-development.md)。

[回開發索引](README.md)
