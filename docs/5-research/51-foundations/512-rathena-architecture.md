# 512 rAthena 架構觀察與開源生態

> 研究期間：2023-04 起閱讀原始碼｜最近同步：2026-12（rathena master @ `e4bde2b`）

map-server 是單執行緒的 timer + socket 事件迴圈，正在從手刻封包與巨型 switch 往 struct 與「一技能一類別」重構。

## 架構重點（rathena master @ e4bde2b）

- **活躍度**：2025-01-01 起 720 個 commit、58 位作者；2026-06 後 51 個。C++17、GPLv3。
- **核心迴圈**：`src/common/core.cpp:388`
  `while(RUNNING){ next = do_timer(); handle_main(next) → do_sockets(next) }`
  - timer：binary heap（`timer.cpp:47` `BHEAP`）
  - socket：預設 `select`；epoll 需 `ENABLE_EXTRA_SOCKET_POLL`（`CMakeLists.txt:328`）
  - 全專案只有 `src/web/web.cpp` 開 `std::thread`（內建 httplib web-server）
- **封包層**：`PacketDatabase<T>`（`src/common/packets.hpp:665`）以 `unordered_map` 註冊 handler，區分固定／動態長度；舊的 `WFIFOW` 手刻封包陸續轉 `struct`（如 2025-11 `Converted most char-serv packets to struct`）。
- **Skill 拆檔**：`src/map/skills/<職業>/<技能>.cpp` 共 1,244 個 cpp，加 `skill_factory` / `skill_impl`，拆解 `skill.cpp` 巨型 switch。
- **空間索引**：`src/map/map.cpp:120` `#define BLOCK_SIZE 8`，8×8 格 block 做 AOI 廣播。
- **德魯伊**：主線 `src/` 尚無此職業，僅社群套件（如 WARPGATE）有。

| 檔案 | 行數 |
| --- | --- |
| `src/map/script.cpp` | 28,660 |
| `src/map/clif.cpp` | 25,898 |
| `src/map/status.cpp` | 16,511 |
| `src/map/skill.cpp` | 16,344 |
| `src/map/pc.cpp` | 16,173 |
| `src/map/battle.cpp` | 9,230 |

## 建議閱讀路徑（玩家點地板移動）

1. `clif_parse_WalkToXY` — `src/map/clif.cpp:11378`
2. `unit_walktoxy` — `src/map/unit.cpp:841`
3. `unit_walktoxy_timer` — `src/map/unit.cpp:542`
4. `clif_move` — `src/map/clif.cpp:2065`

## 各 repo 定位

| Repo | 授權 | 最後更新 | 研究價值 |
| --- | --- | --- | --- |
| [rAthena](https://github.com/rathena/rathena) | GPLv3 | 2026-12-01 | Server 主線，新 client 支援到 `20250402` |
| [roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy) | GPLv3 | 2026-11-13 | 開源 Web client；`src/Network/Packets/` 封包長度表最新到 `20220406`；與 `clif.cpp` 對照最清楚 |
| [WARP](https://github.com/Neo-Mind/WARP) | GPLv3 | 2026-05-07（patch 邏輯停在 2024） | `Patches/*.yml`（9 類）看 exe patch 改了什麼 |
| [Ragnarok Research Lab](https://ragnarokresearchlab.github.io/) | — | 2025-08-01 | `docs/file-formats/` 16 種格式（GRF/GND/RSW/SPR/ACT/LUB…） |
| [OpenKore](https://github.com/OpenKore/openkore) | GPL | 2026-12-03 | `src/Network/Receive/` 各國服封包差異 |
| [Hercules](https://github.com/HerculesWS/Hercules) | GPL | 2026-11-12 | 分支演化對照；新 client 支援落後（最新 `20221024`） |
| [rustnarok-client](https://github.com/kindraywind/rustnarok-client) | — | 未 clone | Rust 原生跨平台 client，附 macOS 架設指南；需關閉封包混淆、設定 PACKETVER |

## roBrowserLegacy 補充

- 開源的是 client 程式（JS + WebGL：UI、渲染、封包、GRF 解析）；遊戲素材仍是 Gravity IP，需自備 `data.grf`。
- 架構：瀏覽器 → wsProxy（WebSocket↔TCP）→ rAthena login/char/map；素材由 Remote Client 從 GRF 抽出經 HTTP 提供。
- repo 內有 `Dockerfile`、`docker-compose.AIO.yaml`。
- 封包表最新 `20220406` → 搭配時 server PACKETVER 需設 `20220406` 以下。
