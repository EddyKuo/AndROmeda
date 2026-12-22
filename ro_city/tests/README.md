# ro_city/tests

`ro_city` 函式庫的單元測試。

## 內容

- `city_test.cpp`：執行檔 `ro_city_test`，CTest 名稱 `ro_city`。在建置資料夾裡自己造小型 `.glb` 和 `.walk`，檢查座標轉換、各種動作的方向、燈的分配、可走格、鏡頭（`viewer/viewer_math.hpp`）、人物輪廓、時刻與天氣，以及日月交換時沒有影子。不需要遊戲檔，也不開視窗。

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
