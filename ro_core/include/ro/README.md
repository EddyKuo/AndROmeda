# ro_core/include/ro

`ro_core` 的公開 API。標頭大多對應 `../../src/` 裡同名的 `.cpp`；`gr2.hpp` 分成四個 `.cpp`，`char_select.hpp` 分成兩個，見 [../../src/README.md](../../src/README.md)。每種檔案格式的支援版本和測試見 [../../README.md](../../README.md)。

## 內容

| 標頭 | 實作的功能 |
| --- | --- |
| `grf.hpp` | `GrfArchive` 讀一個 GRF（0x1xx、0x200、0x300），壞的項目略過並計數。`Vfs` 把多個 GRF 和資料夾疊起來，後掛載的優先。`decode_legacy_path()` 把 CP949 檔名轉成 UTF-8 |
| `grf_writer.hpp` | `GrfWriter` 建立 GRF，或只把幾個檔案追加進既有的 GRF。`undo_grf_append()` 收回最後一次追加 |
| `sprite.hpp` | `read_spr()`、`read_pal()`、`read_act()`，以及圖層、影格、動作的結構。`compose_paperdoll()` 依身體的錨點擺放部件 |
| `sprite_raster.hpp` | 在 CPU 上把 SPR 圖和疊圖指令畫成 RGBA 圖（縮放、旋轉、染色、透明混合）。`bleed_transparent()` 把邊緣顏色擴到透明像素，避免線性取樣出現黑邊 |
| `texture.hpp` | 讀 BMP（可把洋紅色當透明）和 TGA。`read_map_texture()` 依內容和副檔名選解碼器。`TextureDetail` 是高 DPI 用的放大版 |
| `texture_hd.hpp` | HD 材質包：讀 WebP、去除洋紅邊、縮到顯示卡上限、產生保留鏤空面積的 mipmap |
| `str.hpp` | STR 特效檔的圖層與關鍵影格。`str_pose()` 算出某一刻的貼圖、位置、角度和顏色 |
| `gat.hpp` | `GatMap`：每格的四角高度與地形、取地面高度、尋路。`PathRules::rathena` 照伺服器的規則預測角色會走的格子 |
| `gnd.hpp` | 地面檔的貼圖名、光照圖、表面、每格高度和水面設定 |
| `terrain.hpp` | 由 GND 做出地面三角形、光照圖集、地磚顏色圖、依水面分區的水面網格 |
| `rsw.hpp` | 場景檔：模型、光源、環境音、特效的擺放位置，以及日光、水面設定 |
| `rsm.hpp` | RSM／RSM2 模型檔的節點、頂點、面、動畫關鍵影格和 UV 軌 |
| `rsm_pose.hpp` | `sample_rsm()` 算出某一刻每個節點的矩陣和 UV 值，`rsm_time_from_ms()` 換算時間單位 |
| `rsm_mesh.hpp` | 用算好的矩陣做出模型三角形，`apply_uv_tracks()` 套用 RSM 2.3 的貼圖移動、縮放、旋轉 |
| `map_scene.hpp` | `load_map_scene()` 由 RSW 找齊 GND、GAT、RSM 組成一張地圖，缺的和壞的模型列在結果裡。`load_model_asset()` 只載入一個模型 |
| `gr2.hpp` | Granny 2 模型（公會城守護者、公會旗等 3D 單位）：解壓、網格、貼圖、骨架、動畫取樣和蒙皮 |
| `paperdoll.hpp` | 紙娃娃的部位、方向和播放狀態。`compose_character()` 決定身體、頭、頭飾、披肩、盾、武器的影格與前後順序 |
| `appearance.hpp` | `AppearanceDb` 讀 `appearance_db.json`：職業、髮型、裝備、物品、NPC 與魔物各用哪個圖檔，另有技能、技能樹、狀態圖示、特效、音效、戰場清單 |
| `packets_gen.hpp` | 產生檔：`protocol/packets.yaml` 每個封包的結構、`encode()`、`decode()` |
| `protocol.hpp` | client 用的封包函式（移動、戰鬥、聊天、裝備、組隊、公會、交易、擺攤等），`PacketLengths` 長度表和 `PacketReader` |
| `net.hpp` | `Connection`（連線、逾時、取消）、`select_character()` 一次走完登入到選角、`connect_map()` 進地圖伺服器、讀長度表 |
| `data_files.hpp` | 裝好的 `dist/` 和 repo 裡的檔案各在哪個資料夾：`find_table()`、`log_file()`、`ro_client.ini` |
| `char_select.hpp` | 一步一步登入和選角：`login()`、`CharSession` 的建角、刪角、取消刪除、選角與事件 |
| `char_manage.hpp` | 角色改名、換欄位的封包，以及角色資料裡剩餘次數的欄位 |
| `pincode.hpp` | 選角前的 4 位數 PIN：打亂的數字鍵盤、加密、設定與變更 |
| `mp3_table.hpp` | 讀 `mp3nametable.txt`，由地圖名查背景音樂檔，查不到用 `01.mp3` |

## 從哪裡開始看

`grf.hpp` → `sprite.hpp` → `paperdoll.hpp` → `map_scene.hpp` → `protocol.hpp`。地圖座標的約定寫在 `terrain.hpp` 的 `build_terrain()` 註解：Y 朝上、X 往東、Z 往北，原點在西南角。

## 怎麼修改

- `packets_gen.hpp` 開頭寫明由 `tools/datagen/gen_packets.py` 從 `protocol/packets.yaml` 產生，不要手改。
- 加新標頭時，對應的 `.cpp` 要加進 `ro_core/CMakeLists.txt` 的 `add_library(ro_core STATIC ...)`。
- 改了公開結構，`ro_client`、`ro_studio`、`ro_city` 和 `tools/` 都會重新編譯，改完跑完整的 `ctest --test-dir build -C Release`。

## 相關文件

- [252 ro_core 設計](../../../docs/2-dev/25-programs/252-ro-core-design.md)
- [213 封包表](../../../docs/2-dev/21-client/213-packet-table.md)
