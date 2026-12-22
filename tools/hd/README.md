# tools/hd

`build_hd_pack.py` 把地圖材質用 AI 放大四倍，存成 WebP，再用 `ro_grf_tool pack` 打包成 GRF。client 從 `assets/hd/` 讀取，預設不使用。

流程：`ro_grf_tool map-textures` 解出材質 → 洋紅色轉透明並補色 → 四周補邊 → 放大 → 顏色校正 → 補暗邊 → 必要時縮成兩倍 → WebP → 打包。

## 怎麼使用與修改

- 需要 Python 3.12 的虛擬環境，套件 torch（CUDA）、spandrel、Pillow、numpy、scipy。只支援 CUDA。
- 必填 `--work DIR`、`--model FILE`，以及 `--map NAME`（可重複）或 `--all-maps`。完整參數和安裝步驟見 [103 §6.4](../../docs/1-guide/103-tools-usage.md)。
- 快取的鍵包含原圖內容、模型和設定，可以中斷後再跑。改了影像處理的程式時，要提高腳本裡的 `PIPELINE_VERSION`，否則會拿到舊的快取。
- 自我測試是 `tools/testing/test_build_hd_pack.py`（`ctest` 名稱 `ro_build_hd_pack_selftest`），缺 numpy 或 scipy 時略過。
- 產物含有遊戲原圖，只能留在自己的電腦，不要加進 Git。

## 相關文件

- [313 HD 材質包](../../docs/3-features/31-render/313-hd-texture-pack.md)
- [257 §5](../../docs/2-dev/25-programs/257-data-generators-design.md)
