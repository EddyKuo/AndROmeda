# ro_core/include/ro

`ro_core` 的公開 API。每個標頭對應 `../../src/` 裡同名的 `.cpp`。

## 內容

| 區塊 | 標頭 |
| --- | --- |
| 資源包 | `grf.hpp`（`GrfArchive`、`Vfs`）、`grf_writer.hpp`（寫 GRF 0x200／0x300） |
| 圖檔與動畫 | `sprite.hpp`（SPR、PAL、ACT）、`sprite_raster.hpp`（CPU 疊圖）、`texture.hpp`（BMP、TGA）、`texture_hd.hpp`（HD 材質包的 WebP）、`str.hpp`（STR 特效檔） |
| 地圖 | `gat.hpp`、`gnd.hpp`、`terrain.hpp`、`rsw.hpp`、`rsm.hpp`、`rsm_pose.hpp`、`rsm_mesh.hpp`、`map_scene.hpp` |
| 3D 單位 | `gr2.hpp`（Granny 2 模型） |
| 角色外觀 | `paperdoll.hpp`（紙娃娃圖層與前後順序）、`appearance.hpp`（`AppearanceDb`，讀 `appearance_db.json`） |
| 封包 | `packets_gen.hpp`（產生檔）、`protocol.hpp`（手寫外層、`PacketReader`、長度表） |
| 連線 | `net.hpp`（`Connection`、登入）、`char_select.hpp`、`char_manage.hpp`、`pincode.hpp` |
| 音樂對照 | `mp3_table.hpp`（`mp3nametable.txt`） |

## 從哪裡開始看

`grf.hpp` → `sprite.hpp` → `paperdoll.hpp` → `map_scene.hpp` → `protocol.hpp`。地圖座標的約定寫在 `terrain.hpp` 開頭：Y 朝上、X 往東、Z 往北，原點在西南角。

## 怎麼修改

- `packets_gen.hpp` 開頭寫明由 `tools/datagen/gen_packets.py` 從 `protocol/packets.yaml` 產生，不要手改。
- 加新標頭時，對應的 `.cpp` 要加進 `ro_core/CMakeLists.txt` 的 `add_library(ro_core STATIC ...)`。
- 改了公開結構，`ro_client`、`ro_studio`、`ro_city` 和 `tools/` 都會重新編譯，改完跑完整的 `ctest --test-dir build -C Release`。

## 相關文件

- [252 ro_core 設計](../../../docs/2-dev/25-programs/252-ro-core-design.md)
- [213 封包表](../../../docs/2-dev/21-client/213-packet-table.md)
