# ro_core/src

`ro_core` 的實作。大多數 `.cpp` 對應 `../include/ro/` 的同名標頭，另有幾個只在函式庫內部使用的標頭。

## 內容

- 資源包：`grf.cpp`、`grf_writer.cpp`；內部標頭 `grf_cipher.hpp`（GRF 的單回合 DES）、`mapped_file.hpp`（唯讀記憶體對應）。
- 圖檔：`sprite.cpp`、`sprite_raster.cpp`、`texture.cpp`、`texture_hd.cpp`、`str.cpp`。
- 地圖：`gat.cpp`、`gnd.cpp`、`terrain.cpp`、`rsw.cpp`、`rsm.cpp`、`rsm_pose.cpp`、`rsm_mesh.cpp`、`map_scene.cpp`。
- GR2 模型：`gr2.cpp`、`gr2_pose.cpp`、`gr2_oodle0.cpp`、`gr2_bink.cpp`；內部標頭 `gr2_coder.hpp`。
- 角色外觀：`paperdoll.cpp`、`appearance.cpp`。
- 封包與連線：`protocol.cpp`、`packets_gen.cpp`（產生檔）、`packets_gen_io.hpp`（產生的編解碼用的讀寫函式）、`net.cpp`、`char_select.cpp`、`char_list_pages.cpp`、`char_manage.cpp`、`pincode.cpp`。
- 其他：`mp3_table.cpp`。

## 從哪裡開始看

先看 `grf.cpp`（標頭、檔案表、解壓、`Vfs` 疊層），再看 `map_scene.cpp` 怎麼呼叫各格式的解析器組出地圖。封包從 `protocol.cpp` 的 `PacketReader` 看起。

## 怎麼修改

- `packets_gen.cpp` 是 `tools/datagen/gen_packets.py` 的產物，改 `protocol/packets.yaml` 後重新產生，不要手改。
- 新 `.cpp` 要加進 `../CMakeLists.txt` 的 `add_library(ro_core STATIC ...)`。
- Windows 和其他平台的程式都在這裡（Win32 檔案對應／Winsock，或 `mmap`／BSD socket／Iconv），改到檔案或連線時兩邊都要顧到。
- 對應的測試在 `../tests/`，見 [../tests/README.md](../tests/README.md)。

## 相關文件

- [252 ro_core 設計](../../docs/2-dev/25-programs/252-ro-core-design.md)
- [318 GR2 模型](../../docs/3-features/31-render/318-gr2.md)
- [313 HD 材質包](../../docs/3-features/31-render/313-hd-texture-pack.md)
