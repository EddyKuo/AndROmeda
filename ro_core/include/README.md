# ro_core/include

`ro_core` 的公開標頭根目錄。`CMakeLists.txt` 以 `target_include_directories(ro_core PUBLIC include)` 把這裡設為 include 路徑，所以連結 `ro_core` 的專案都寫 `#include "ro/xxx.hpp"`。

## 內容

- `ro/`：全部公開標頭，說明見 [ro/README.md](ro/README.md)。

## 怎麼修改

只在其他專案需要用到時才把宣告放進 `ro/`；只給函式庫自己用的標頭放在 `../src/`。

## 相關文件

- [252 ro_core 設計](../../docs/2-dev/25-programs/252-ro-core-design.md)
