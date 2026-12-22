# ro_core

C++20 靜態函式庫，負責讀 RO 的資源檔（GRF、SPR／ACT、地圖、模型、STR、HD 材質）和跟伺服器收送封包。它不開視窗、不碰 OpenGL，`ro_client`、`ro_studio`、`ro_city` 和 `tools/` 的命令列工具都連結它。

## 內容

- `include/ro/`：公開標頭，其他專案用 `#include "ro/grf.hpp"` 這種寫法引用。
- `src/`：實作，以及只在函式庫內部用的標頭（GRF 解密、檔案對應、GR2 解碼）。
- `tests/`：單元測試，每個 `*_test.cpp` 一支執行檔；另有兩支不進 CTest 的手動普查程式。
- `CMakeLists.txt`：`ro_core` 靜態庫、libwebp 下載、測試登記。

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
