# ro_city/tests

`ro_city` 函式庫的單元測試。

## 內容

- `city_test.cpp`：執行檔 `ro_city_test`，CTest 名稱 `ro_city`。在建置資料夾裡自己造小型 `.glb` 和 `.walk`，不需要遊戲檔，也不開視窗。

| 測試函式 | 檢查的內容 |
| --- | --- |
| `test_city`、`test_motion` | 讀 `.glb` 時的座標轉換、各種動作的方向 |
| `test_lamps`、`test_lamp_light`、`test_lamp_kinds` | 燈分配到區塊、隨距離減弱和往下照的範圍、紙窗、炭火、蠟燭等種類 |
| `test_painted_light` | `town_light.py` 寫入的光色欄位：太陽光色、地面彩色光、每格染色、白天亮度和飽和度、水盆顏色 |
| `test_walk` | 可走格和高度 |
| `test_camera` | 鏡頭算法（`viewer/viewer_math.hpp`） |
| `test_sky` | 時刻、天氣，以及日月交換時沒有影子 |
| `test_casters` | 人物輪廓圖 |
| `test_water` | 水盆和溢水的位置、水花和漣漪的循環、倒影矩陣 |
| `test_river` | 流向、窄處較快、流速上限、池塘不流動，以及瀑布往低處流並加速 |

## 從哪裡開始看

`city_test.cpp` 最後的 `main()` 依序呼叫上面的測試函式。

## 怎麼修改

- 登記在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)`：`add_executable(ro_city_test tests/city_test.cpp viewer/viewer_math.hpp)` 加上 `add_test(NAME ro_city COMMAND ro_city_test ${CMAKE_CURRENT_BINARY_DIR})`。
- 新的檢查直接加在 `city_test.cpp`；要另開執行檔時照同樣的 `add_executable` + `add_test` 寫法。

```powershell
cmake --build build --config Release --target ro_city_test
ctest --test-dir build -C Release -R "^ro_city$"
```

自動測試看不出好不好看，每張地圖的人工檢查步驟見 255 §9。

## 相關文件

- [255 ro_city 設計 §9](../../docs/2-dev/25-programs/255-ro-city-design.md)
