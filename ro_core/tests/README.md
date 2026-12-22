# ro_core/tests

`ro_core` 的單元測試。每個 `*_test.cpp` 是一支執行檔，在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)` 區塊登記。測試自己造資料，不需要遊戲檔。

## 內容

| CTest 名稱 | 檔案 | 檢查什麼 |
| --- | --- | --- |
| `ro_grf`、`ro_grf_writer`、`ro_grf_cipher` | `grf_test.cpp`、`grf_writer_test.cpp`、`grf_cipher_test.cpp` | GRF 各版本讀寫、加密、壞檔、疊層順序 |
| `ro_sprite`、`ro_sprite_raster`、`ro_texture`、`ro_texture_hd`、`ro_str` | 同名 `*_test.cpp` | 圖檔解析、疊圖、去背、mipmap |
| `ro_paperdoll`、`ro_appearance` | 同名 `*_test.cpp` | 紙娃娃方向、錨點、前後順序、外觀查詢 |
| `ro_rsw`、`ro_rsm_pose`、`ro_map_scene`、`ro_gr2` | 同名 `*_test.cpp` | 地圖與模型 |
| `ro_mp3_table` | `mp3_table_test.cpp` | BGM 對照表 |
| `ro_protocol`、`ro_char_select`、`ro_net` | 同名 `*_test.cpp` | 切封包、選角流程、連線逾時與取消 |
| `ro_packets_gen` | `packets_gen_test.cpp` | 產生的編解碼對上 `protocol/vectors/` 的位元組 |

`../CMakeLists.txt` 另外登記三個 Python 檢查（需要 Python 3）：`ro_packets_gen_fresh`（產生檔沒過期）、`ro_packet_lengths`、`ro_packet_lengths_vs_robrowser`（後者在 `upstream/` 沒有內容時略過）。

手動程式（不進 CTest，開 `RO_BUILD_MAP_SURVEY=ON` 才建）：

- `manual_map_survey.cpp` → `ro_map_survey`：逐張載入本機 GRF 的地圖並統計問題。
- `manual_map_media_scan.cpp` → `ro_map_media_scan`：找出有環境音和 RSM 2.3 UV 動畫的地圖。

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
