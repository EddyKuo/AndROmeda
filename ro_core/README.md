# ro_core

C++20 靜態函式庫，負責讀 RO 的資源檔（GRF、SPR／ACT、地圖、模型、STR、HD 材質）和跟伺服器收送封包。它不開視窗、不碰 OpenGL，`ro_client`、`ro_studio`、`ro_city` 和 `tools/` 的命令列工具都連結它。

## 內容

- `include/ro/`：公開標頭，其他專案用 `#include "ro/grf.hpp"` 這種寫法引用。
- `src/`：實作，以及只在函式庫內部用的標頭（GRF 解密、檔案對應、GR2 解碼）。
- `tests/`：單元測試，每個 `*_test.cpp` 一支執行檔；另有兩支不進 CTest 的手動普查程式。
- `CMakeLists.txt`：`ro_core` 靜態庫、libwebp 下載、測試登記。

### 檔案格式對照

標頭在 `include/ro/`，實作在 `src/`，測試在 `tests/`。

| 格式 | 支援的版本 | 標頭與入口 | 實作 | 測試（CTest） |
| --- | --- | --- | --- | --- |
| GRF 讀取 | 0x1xx、0x200、0x300 | `grf.hpp`：`GrfArchive`、`Vfs` | `grf.cpp`、`grf_cipher.hpp`、`mapped_file.hpp` | `ro_grf`、`ro_grf_cipher` |
| GRF 寫入、追加、復原 | 0x200、0x300 | `grf_writer.hpp`：`GrfWriter`、`undo_grf_append()` | `grf_writer.cpp` | `ro_grf_writer` |
| SPR、PAL | SPR 1.1、2.0、2.1 | `sprite.hpp`：`read_spr()`、`read_pal()` | `sprite.cpp` | `ro_sprite` |
| ACT | 2.0～2.5 | `sprite.hpp`：`read_act()` | `sprite.cpp` | `ro_sprite` |
| BMP、TGA | BMP 1／4／8／16／24／32 位元；TGA 色盤、全彩、灰階，含 RLE | `texture.hpp`：`read_bmp()`、`read_tga()`、`read_map_texture()` | `texture.cpp` | `ro_texture` |
| WebP（HD 材質） | 靜態圖，不支援動畫 | `texture_hd.hpp`：`read_webp()`、`read_hd_texture()` | `texture_hd.cpp` | `ro_texture_hd` |
| STR 特效 | 0x94 | `str.hpp`：`read_str()`、`str_pose()` | `str.cpp` | `ro_str` |
| GAT 地形格 | 1.2、1.3 | `gat.hpp`：`GatMap`（高度、可走格、尋路） | `gat.cpp` | `ro_map_scene` |
| GND 地面 | 1.7～1.9 | `gnd.hpp`：`read_gnd()`；`terrain.hpp`：地面網格、光照圖、水面 | `gnd.cpp`、`terrain.cpp` | `ro_map_scene` |
| RSW 場景 | 1.x、2.0～2.7 | `rsw.hpp`：`read_rsw()` | `rsw.cpp` | `ro_rsw`、`ro_map_scene` |
| RSM／RSM2 模型 | 1.0～1.6、2.0～2.3 | `rsm.hpp`：`read_rsm()`；`rsm_pose.hpp`、`rsm_mesh.hpp` | `rsm.cpp`、`rsm_pose.cpp`、`rsm_mesh.cpp` | `ro_rsm_pose`、`ro_map_scene` |
| GR2（Granny 2） | 檔案格式第 6 版，32 位元 | `gr2.hpp`：`read_model()`、`pose()`、`skin()` | `gr2.cpp`、`gr2_oodle0.cpp`、`gr2_bink.cpp`、`gr2_pose.cpp`、`gr2_coder.hpp` | `ro_gr2` |
| `appearance_db.json` | `version` 1 | `appearance.hpp`：`AppearanceDb` | `appearance.cpp` | `ro_appearance` |
| `mp3nametable.txt` | － | `mp3_table.hpp`：`parse_mp3_name_table()`、`map_bgm_file()` | `mp3_table.cpp` | `ro_mp3_table` |

### 封包與連線對照

| 功能 | 標頭 | 實作 | 測試（CTest） |
| --- | --- | --- | --- |
| 由 `protocol/packets.yaml` 產生的結構與 `encode()`／`decode()` | `packets_gen.hpp` | `packets_gen.cpp`、`packets_gen_io.hpp` | `ro_packets_gen`、`ro_packets_gen_fresh` |
| 給 client 用的 `encode_*`／`decode_*`，以及把 TCP 資料切成封包的 `PacketReader` | `protocol.hpp` | `protocol.cpp` | `ro_protocol`、`ro_packets_gen` |
| 封包長度表 `packet_lengths_20260219.txt` | `protocol.hpp`：`PacketLengths`；`net.hpp`：`load_packet_lengths()` | `protocol.cpp`、`net.cpp` | `ro_packet_lengths`、`ro_packet_lengths_vs_robrowser` |
| 對照表和設定檔的位置 | `data_files.hpp`：`find_table()`、`find_places()` | `data_files.cpp` | `ro_data_files` |
| TCP 連線、逾時、取消 | `net.hpp`：`Connection` | `net.cpp` | `ro_net` |
| 登入、角色清單、建角、刪角 | `char_select.hpp`：`login()`、`CharSession` | `char_select.cpp`、`char_list_pages.cpp` | `ro_char_select` |
| 角色改名、換欄位 | `char_manage.hpp` | `char_manage.cpp` | `ro_char_select` |
| PIN 碼與數字鍵盤打亂 | `pincode.hpp` | `pincode.cpp` | `ro_protocol` |

## 從哪裡開始看

1. `include/ro/grf.hpp` 的 `GrfArchive` 和 `Vfs`：所有資源都從這裡讀。
2. `include/ro/sprite.hpp`、`include/ro/paperdoll.hpp`：角色圖怎麼解析、怎麼疊。
3. `include/ro/map_scene.hpp`：`load_map_scene()` 把 GAT、GND、RSW、RSM 組成一張地圖。
4. `include/ro/protocol.hpp`、`include/ro/net.hpp`：切封包、三段連線。

## 怎麼修改

- `ro_core` 一定會建，沒有開關。新增 `.cpp` 要加進 `CMakeLists.txt` 裡 `add_library(ro_core STATIC ...)` 的清單。
- `include/ro/packets_gen.hpp` 和 `src/packets_gen.cpp` 是產生檔，不要手改。改 `protocol/packets.yaml` 後執行 `python tools/datagen/gen_packets.py`，CTest `ro_packets_gen_fresh` 會檢查產生檔是否過期。
- 解析器接收位元組，不自己開檔；輸入檔要當成不可信，計數和偏移先檢查範圍再配置記憶體。
- `RO_WITH_WEBP`（預設 `ON`）關掉時不下載 libwebp，`read_webp()` 會丟例外。`RO_BUILD_MAP_SURVEY`（預設 `OFF`）會多建 `ro_map_survey`、`ro_map_media_scan`。

建置與測試：

```powershell
cmake --build build --config Release
ctest --test-dir build -C Release
```

這個資料夾的 CTest 名稱都是 `ro_` 開頭、沒有 `_test` 後綴，例如 `ro_grf`、`ro_sprite`、`ro_protocol`，清單見 [tests/README.md](tests/README.md)。

## 相關文件

- [252 ro_core 設計](../docs/2-dev/25-programs/252-ro-core-design.md)
- [251 全部執行檔：總覽與建置](../docs/2-dev/25-programs/251-programs-overview-and-build.md)
- [213 封包表](../docs/2-dev/21-client/213-packet-table.md)
- [106 版本矩陣](../docs/1-guide/106-version-matrix.md)
