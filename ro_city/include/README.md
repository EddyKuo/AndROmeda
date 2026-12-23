# ro_city/include

`ro_city` 函式庫的公開標頭根目錄。`CMakeLists.txt` 以 `target_include_directories(ro_city PUBLIC include)` 設定，使用端寫 `#include "ro_city/city.hpp"`。

## 內容

- `ro_city/`：全部公開標頭，見 [ro_city/README.md](ro_city/README.md)。

## 從哪裡開始看

先看 `ro_city/city.hpp`，再看 `ro_city/renderer.hpp`。

## 怎麼修改

只有 `ro_client`、檢視器或測試需要用到的宣告才放這裡；只給函式庫內部用的標頭放 `../src/`（例如 `scatter.hpp`、`survey.hpp`、`tufts.hpp`、`shader_parts.hpp`、`water_shaders.hpp`）。

## 相關文件

- [255 ro_city 設計](../../docs/2-dev/25-programs/255-ro-city-design.md)
