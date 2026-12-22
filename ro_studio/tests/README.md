# ro_studio/tests

`ro_studio_logic` 的單元測試，不需要 Qt 視窗，也不需要遊戲檔。

## 內容

- `studio_logic_test.cpp`：執行檔 `ro_studio_logic_test`，CTest 名稱 `ro_studio_logic`。檢查影格間隔（NaN、無限大、零、負數、上限）、SPR 圖片順序、佔多格的裝備脫掉時每格清空、過濾後的列號範圍。

視窗本身沒有自動測試，手動檢查方式見 254 §9。

## 怎麼修改

測試寫在 `studio_logic_test.cpp`；要另開一支時，在 `../CMakeLists.txt` 的 `if(BUILD_TESTING)` 加 `add_executable` 和 `add_test`，連結 `ro_studio_logic`。

```powershell
cmake --build build --config Release --target ro_studio_logic_test
ctest --test-dir build -C Release -R ro_studio_logic
```

## 相關文件

- [254 ro_studio 設計](../../docs/2-dev/25-programs/254-ro-studio-design.md)
