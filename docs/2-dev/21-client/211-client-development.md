# 211 Client 開發指南

這份寫給要改 `ro_client` 的人：程式放在哪、改完怎麼建置、怎麼測、常見的幾種修改要動哪些檔。第一次建置環境先照 [101 建置指南](../../1-guide/101-build-server-and-client.md) 做完。

## 1. 組成

| 專案 | 內容 | 技術 |
| --- | --- | --- |
| `ro_core/` | 檔案格式（GRF、SPR／ACT、RSW／GND／RSM、GR2）、封包編解碼、連線。不碰畫面 | C++20 |
| `ro_client/` | 遊戲本體：畫面、視窗、輸入、音效 | SDL3、OpenGL |
| `ro_studio/` | 資源瀏覽、紙娃娃、物品列表 | Qt 6 |
| `tools/` | 命令列工具、資料表產生器、翻譯表、測試腳本 | C++、Python |

```mermaid
flowchart LR
    GRF["twRO GRF／lub"] --> Gen["tools/datagen<br/>tools/twro_text"] --> Tbl["build/ 資料表"]
    GRF --> Core["ro_core<br/>讀檔、封包"]
    Yaml["protocol/packets.yaml"] --> Core
    Core --> Client["ro_client"]
    Core --> Studio["ro_studio"]
    Tbl --> Client
    Client <-->|"TCP，PACKETVER 20260219"| Server["rAthena 或 ro_server"]
```

一格畫面的順序是：處理輸入 → 送出視窗點擊產生的指令 → 收封包、更新世界 → 畫地圖、單位、特效 → 畫視窗。**畫圖的程式不送封包**，`ro_client/src/render/` 底下只要出現送封包的呼叫，ctest `ro_render_no_send` 就會失敗。

`ro_client/src/` 依功能分資料夾，最常用的是這幾個：

| 資料夾 | 內容 |
| --- | --- |
| `app/` | 進入點、命令列選項、偏好設定、快捷鍵 |
| `net/` | 連線與各封包的處理（`online_*.cpp`） |
| `world/` | 角色、單位、動作 |
| `render/` | 地圖、文字、後處理 |
| `effects/`、`skills/` | 特效、技能流程 |
| `ui/`、`windows/` | 視窗框架、各個遊戲視窗 |
| `locale/` | 中文對照 |

全部資料夾的說明見 [程式碼目錄結構](212-source-layout.md)。新檔放進對應的資料夾，include 從 `src/` 起算，例如 `#include "net/online.hpp"`。

## 2. 改完怎麼建置和檢查

```powershell
cmake --build build --config Release -j 16
ctest --test-dir build -C Release
build/ro_client/Release/ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt
build/ro_client/Release/ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt
cmake --install build --config Release --prefix dist
```

- `ro_client.exe` 開著時會鎖住執行檔，連結會失敗。先關掉再建置。
- 後兩個 `--check` 比對模組和封包處理函式的清單。加了新的就更新對應的 `.txt`。
- 測試一項一個執行檔，放在 `ro_client/tests/*_test.cpp`，在 `ro_client/CMakeLists.txt` 登記。計時、幾何、解析這類邏輯寫在不碰 OpenGL 的檔案裡，才測得到。

## 3. 看畫面

不開伺服器也能檢查很多東西：

```powershell
dist/ro_client.exe --map prontera                                     # 逛地圖
dist/ro_client.exe --effect-test 60                                   # 單一特效
dist/ro_client.exe --map prontera --screenshot build/shot.bmp         # 截圖後結束
```

連線測試時加 `--trace`，會印出每個收送的封包。`--control 檔名` 會打開測試介面，讓程式讀遊戲狀態、送滑鼠鍵盤、截圖；`tools/mcp/scenarios/` 有現成的情境腳本可以照著改（[控制介面](214-mcp-control.md)）。

改到畫面時，截圖要自己看過才算完成。單元測試通過不代表畫得對。

## 4. 常見修改

### 4.1 處理一個新封包

1. 在 `protocol/packets.yaml` 加一筆，執行 `python tools/datagen/gen_packets.py`。細節見 [201 共同開發](../201-client-server-co-development.md) §2。
2. 在 `ro_client/src/net/online.hpp` 用 `RO_ONLINE_HANDLER(on_zc_...)` 宣告，函式寫在對應的 `online_*.cpp`。
3. 在該模組的 `register_*_handlers()` 登記，更新 `ro_client/tests/packet_handlers_expected.txt`。
4. 跑 `ctest -R ro_packets_gen`。位元組測試資料在步驟 1 就一起產生了（`protocol/vectors/`），C++ 和 C# 共用。

封包的欄位和長度以 rAthena 在 `PACKETVER 20260219` 的定義為準，不要用猜的。

### 4.2 加一個視窗

1. 在 `ro_client/src/windows/` 新增檔案。資料和畫圖分開寫，資料那半才能寫單元測試。
2. 伺服器打開、等你回覆的視窗（例如製作清單、露天商店），關掉時一定要送「取消」。沒送的話，伺服器會一直等，之後的技能都不會有反應。
3. 有快捷鍵的話加在 `ro_client/src/app/key_bindings.cpp`，並更新 使用手冊（未公開）。

### 4.3 修或加一個特效

特效的對照在外觀表 `build/appearance_db.json`，由 `tools/datagen/build_appearance.py` 產生。先用 `--effect-test 編號` 單獨看，再上線確認位置和時間。做法見 [技能特效](../../3-features/32-skills/322-skill-fx.md)。

### 4.4 改中文

NPC 對話、NPC 名、怪物名在 `tools/twro_text/tables/*.tsv`，格式見 [CONTRIBUTING](../../../CONTRIBUTING.md#翻譯)。介面上的字直接寫在各視窗的程式裡。

### 4.5 加資料表

從 GRF 或 lub 取資料的工作放在 `tools/datagen/`，輸出到 `build/`，client 啟動時讀。不要把產生的表放進 Git，裡面是遊戲素材的內容（[CONTRIBUTING](../../../CONTRIBUTING.md#不能放進-repo-的東西)）。

## 5. 寫程式的規則

- 時間、大小這些數字，註解要寫依據是什麼（檔案路徑或文件）。自己估的就寫 `inference`。
- 新功能放新檔案，只在大檔案裡加一小段呼叫，分支比較好合併。
- 參考其他專案時照 [CONTRIBUTING](../../../CONTRIBUTING.md#程式) 處理出處和授權。

## 6. 參考的專案

| 專案 | 查什麼 |
| --- | --- |
| [roBrowserLegacy](https://github.com/MrAntares/roBrowserLegacy) | 視窗行為、特效、檔案格式 |
| [rustnarok-client](https://github.com/kindraywind/rustnarok-client) | 特效、GR2 模型 |
| [korangar](https://github.com/vE5li/korangar) | 地圖繪製、光影 |
| open-midgard | 原版 client 的行為 |
| [Ragnarok Research Lab](https://ragnarokresearchlab.github.io/) | 檔案格式說明 |
| [rAthena](https://github.com/rathena/rathena)、[Hercules](https://github.com/HerculesWS/Hercules) | 封包結構 |
| [OpenKore](https://github.com/OpenKore/openkore) | 封包流程、尋路 |
| WARP | 不同版本 client 的差異 |

這九個專案都是 `upstream/` 底下的 Git submodule，固定的 commit 見 [上游版本](../../5-research/501-repos.md)，比較筆記見 [研究索引](../../5-research/README.md)。第三方授權與聲明見 [THIRD_PARTY_NOTICES.md](../../../THIRD_PARTY_NOTICES.md)。

## 7. 隔一段時間再回來

1. 看 [客戶端功能索引](../../3-features/README.md)：每個功能怎麼做、還缺什麼。
2. 看 [覆蓋率](../../4-status/42-coverage/421-client-coverage.md) 和 [審查與接手](../../4-status/README.md) 找沒做完的項目。
3. 照 §2 完整建置、跑一次測試，確認手上的環境是好的，再開始改。

[回操作手冊](../../1-guide/README.md)
