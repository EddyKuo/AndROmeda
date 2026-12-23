# ro_core/tests

`ro_core` 的單元測試。每個 `*_test.cpp` 是一支執行檔，在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)` 區塊登記。測試自己造資料，不需要遊戲檔。

## 內容

| CTest 名稱 | 檔案 | 檢查什麼 |
| --- | --- | --- |
| `ro_grf` | `grf_test.cpp` | 0x200／0x300 讀取、CP949 檔名、多個 GRF 和資料夾的疊層順序、截斷的檔案表要被拒絕 |
| `ro_grf_cipher` | `grf_cipher_test.cpp` | 解密結果對上已知答案，讀 0x1xx 舊版 GRF |
| `ro_grf_writer` | `grf_writer_test.cpp` | 寫出再讀回、重複檔名、追加與復原、空的 GRF、超過 32 位元偏移和無法轉成 CP949 的檔名要拒絕 |
| `ro_sprite` | `sprite_test.cpp` | SPR 的 RLE、全彩圖上下方向、調色盤位置，ACT 各版本 |
| `ro_sprite_raster` | `sprite_raster_test.cpp` | 疊圖位置、鏡像、染色、縮放旋轉、透明混合、平滑取樣、過大的數值 |
| `ro_texture` | `texture_test.cpp` | BMP 各種位元數、列順序和遮罩，洋紅色透明，色盤太短的檔案，TGA 色盤與 RLE |
| `ro_texture_hd` | `texture_hd_test.cpp` | WebP 辨識與解碼、洋紅邊的處理、縮圖、mipmap 保留鏤空面積 |
| `ro_str` | `str_test.cpp` | STR 解析、關鍵影格內插、最後一個影格之後不顯示 |
| `ro_paperdoll` | `paperdoll_test.cpp` | 八方向的前後順序、錨點、頭部方向、走路步伐、武器位置 |
| `ro_appearance` | `appearance_test.cpp` | 外觀表的物品、技能、狀態、特效、技能樹、戰場查詢，裝備佔用部位，Doram 不會用到人類的頭，缺檔時略過部件 |
| `ro_rsw` | `rsw_test.cpp` | RSW 2.6 不同建置編號的模型欄位有沒有多一個位元組 |
| `ro_rsm_pose` | `rsm_pose_test.cpp` | RSM2 節點階層、旋轉與平移關鍵影格、RSM 2.3 的 UV 動畫 |
| `ro_map_scene` | `map_scene_test.cpp` | 用小型 GAT、GND、RSW 組一張地圖：地面高度、尋路、光照圖集、地磚顏色、水面、缺少的模型、模型擺放矩陣，另有 RSM 尾端資料 |
| `ro_gr2` | `gr2_test.cpp` | GR2 解析、Oodle0 解壓、貼圖解碼、動畫曲線、骨架姿勢，截斷或改壞的檔案不會當掉 |
| `ro_mp3_table` | `mp3_table_test.cpp` | 註解、重複地圖、檔名取出、查不到時的預設音樂 |
| `ro_protocol` | `protocol_test.cpp` | 登入、移動、戰鬥、狀態、技能、聊天、NPC、裝備、倉庫、組隊、公會、交易、擺攤、好友、PIN 的位元組配置，以及 `PacketReader` 切封包 |
| `ro_char_select` | `char_select_test.cpp` | 建角、刪角、角色清單分頁、拒絕原因、改名與換欄位，還沒連線就操作時丟出錯誤 |
| `ro_net` | `net_test.cpp` | 對本機 socket 收送、不等待的 `poll()`、連線逾時、取消、對方斷線 |
| `ro_packets_gen` | `packets_gen_test.cpp` | `protocol/vectors/` 每個封包解開再編回要得到相同位元組，`protocol.hpp` 的函式與長度表也要和 `packets.yaml` 一致 |

GAT、GND、地面網格和 `rsm.hpp` 沒有自己的測試檔，都在 `ro_map_scene` 檢查。

`../CMakeLists.txt` 另外登記三個 Python 檢查（需要 Python 3）：

- `ro_packets_gen_fresh`：產生檔和 `packets.yaml` 同步。
- `ro_packet_lengths`：長度表的格式，以及和 `packets.yaml` 的長度一致。
- `ro_packet_lengths_vs_robrowser`：和 roBrowserLegacy 長度表的差異都已登記，`upstream/` 沒有內容時略過。

手動程式（不進 CTest，開 `RO_BUILD_MAP_SURVEY=ON` 才建）：

- `manual_map_survey.cpp` → `ro_map_survey`：載入本機 GRF 的每張地圖，統計載入成功、缺模型、模型解析失敗、GAT 高度異常的數量。
- `manual_map_media_scan.cpp` → `ro_map_media_scan`：找出有環境音和 RSM 2.3 UV 動畫的地圖；加上地圖名稱時列出它們所在的格子。

這兩支需要使用者自己準備的資源（`assets/twro/`）。`ro_gr2` 也會在找得到 `assets/twro/` 或環境變數 `RO_TWRO_ASSETS` 時多檢查真實檔案，找不到就略過那一段。

## 怎麼修改

新增一個測試，照旁邊的區塊寫：

```cmake
add_executable(ro_xxx_test tests/xxx_test.cpp)
target_link_libraries(ro_xxx_test PRIVATE ro_core)
add_test(NAME ro_xxx COMMAND ro_xxx_test)
```

只跑這個資料夾的一部分：

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release -R "^ro_(grf|sprite)"
```

## 相關文件

- [252 ro_core 設計 §9](../../docs/2-dev/25-programs/252-ro-core-design.md)
- [213 封包表](../../docs/2-dev/21-client/213-packet-table.md)
