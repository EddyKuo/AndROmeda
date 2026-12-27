# ro_core/src

`ro_core` 的實作。大多數 `.cpp` 對應 `../include/ro/` 的同名標頭，另有幾個只在函式庫內部使用的標頭。

## 內容

| 檔案 | 實作的功能 |
| --- | --- |
| `grf.cpp` | 讀 GRF 標頭、檔案表和內容（zlib 解壓、解密），檔名由 CP949 轉 UTF-8；`Vfs` 的疊層與資料夾掛載 |
| `grf_cipher.hpp` | GRF 內容和舊版檔名用的單回合 DES 與位元組重排 |
| `mapped_file.hpp` | 唯讀記憶體對應：Windows 用 `MapViewOfFile`，其他平台用 `mmap` |
| `grf_writer.cpp` | 寫出 0x200／0x300 的 GRF、追加檔案、復原最後一次追加、UTF-8 轉 CP949 |
| `sprite.cpp` | SPR（含 RLE、全彩圖）、PAL、ACT 解析，依錨點擺放部件 |
| `sprite_raster.cpp` | CPU 疊圖：最近點或平滑取樣、縮放、旋轉、染色 |
| `texture.cpp` | BMP、TGA 解碼，洋紅色轉透明 |
| `texture_hd.cpp` | WebP 解碼、洋紅邊處理、縮圖與 mipmap |
| `str.cpp` | STR 特效檔解析與關鍵影格內插 |
| `gat.cpp` | GAT 解析、地面高度、兩種規則的尋路 |
| `gnd.cpp` | GND 1.7～1.9 解析 |
| `terrain.cpp` | 地面與牆面三角形、光照圖集、地磚顏色圖、水面網格 |
| `rsw.cpp` | RSW 解析，包含依建置編號判斷 2.6 以後多出的欄位 |
| `rsm.cpp` | RSM 1.x 與 RSM2 解析 |
| `rsm_pose.cpp` | 模型動畫取樣：平移、旋轉、縮放和 UV 軌 |
| `rsm_mesh.cpp` | 模型三角形、法線，套用 UV 動畫 |
| `map_scene.cpp` | 依 RSW 載入整張地圖，計算模型擺放矩陣 |
| `gr2.cpp` | GR2 容器、型別樹、網格與材質、骨架、動畫讀取 |
| `gr2_oodle0.cpp` | GR2 區段的 Oodle0 解壓 |
| `gr2_bink.cpp` | GR2 內嵌貼圖的小波解碼 |
| `gr2_coder.hpp` | 上面兩支共用的算術編碼器和自適應模型 |
| `gr2_pose.cpp` | GR2 動畫曲線（B-spline）、骨架姿勢、蒙皮 |
| `paperdoll.cpp` | 紙娃娃的影格選擇、頭部方向、圖層前後順序 |
| `appearance.cpp` | 讀 `appearance_db.json`，把外觀 ID 換成圖檔與調色盤，載入失敗的部件略過並列出 |
| `packets_gen.cpp` | 產生檔：全部封包的編解碼 |
| `packets_gen_io.hpp` | 產生的編解碼用的讀寫函式：小端整數、固定長度文字、IP、座標壓縮 |
| `protocol.cpp` | client 用的封包函式、長度表讀取（文字表、roBrowserLegacy 或 Hercules 的格式）、`PacketReader` |
| `net.cpp` | Winsock／BSD socket 連線、登入到進地圖的流程、尋找並載入長度表 |
| `data_files.cpp` | 找對照表、讀 `ro_client.ini`；版面見 [110](../../docs/1-guide/110-dist-layout.md) |
| `char_select.cpp` | 登入步驟、角色伺服器連線、建角與刪角的封包和回應 |
| `char_list_pages.cpp` | 分頁送來的角色清單：要求幾頁、把每頁轉成一般清單 |
| `char_manage.cpp` | 角色改名、換欄位 |
| `pincode.cpp` | PIN 打亂、加密與各種 PIN 封包 |
| `mp3_table.cpp` | 地圖與背景音樂對照表 |

## 從哪裡開始看

先看 `grf.cpp`（檔頭、檔案表、解壓、`Vfs` 疊層），再看 `map_scene.cpp` 怎麼呼叫各格式的解析器組出地圖。封包從 `protocol.cpp` 的 `PacketReader` 看起。

## 怎麼修改

- `packets_gen.cpp` 是 `tools/datagen/gen_packets.py` 的產物，改 `protocol/packets.yaml` 後重新產生，不要手改。
- 新 `.cpp` 要加進 `../CMakeLists.txt` 的 `add_library(ro_core STATIC ...)`。
- Windows 和其他平台的程式都在這裡（Win32 檔案對應／Winsock，或 `mmap`／BSD socket／Iconv），改到檔案或連線時兩邊都要顧到。
- 對應的測試在 `../tests/`，見 [../tests/README.md](../tests/README.md)。

## 相關文件

- [252 ro_core 設計](../../docs/2-dev/25-programs/252-ro-core-design.md)
- [318 GR2 模型](../../docs/3-features/31-render/318-gr2.md)
- [313 HD 材質包](../../docs/3-features/31-render/313-hd-texture-pack.md)
