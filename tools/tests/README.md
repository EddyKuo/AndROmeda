# tools/tests

`tools/src/` 裡 C++ 工具的單元測試，由 `tools/CMakeLists.txt` 在 `BUILD_TESTING` 開啟時登記到 `ctest`。

- `connect_timing_test.cpp`：`ctest` 名稱 `ro_connect_timing`，測 `connect_timing.hpp` 的接收期限（進地圖前不會空轉）和整數參數解析，不需要伺服器。
- `lub_dump_test.cpp`：`ctest` 名稱 `ro_lub_dump`，現場編譯 Lua 5.1 檔，再用建好的 `ro_lub_dump` 讀。檢查指令數上限、錯誤訊息、非 ASCII 的表名、`--record` 和 `--number` 參數。只在 `RO_BUILD_LUB_TOOLS=ON` 時登記，逾時 120 秒。

跑法：

```sh
ctest --test-dir build -C Release -R "ro_connect_timing|ro_lub_dump" --output-on-failure
```

新增測試檔時，在 `tools/CMakeLists.txt` 用 `add_executable` 和 `add_test` 登記。Python 腳本的自我測試在 `tools/testing/`。
