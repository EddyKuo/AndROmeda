# ro_client/src/effects/fx_prims

程式繪製的特效形狀：特效表沒有對應列、要用程式畫出來的效果，以 16 ms 為一個 tick。做法參考 rustnarok-client（MIT OR Apache-2.0），每段在 `.cpp` 註解裡寫出參考的檔案與行號。

## 內容

- `all.hpp`／`.cpp`：彙整全部群組，查某個效果 ID 有沒有群組會畫。
- `group_a`：武僧系和跆拳系踢技的形狀。
- `group_b`：護罩圓頂、條紋爆發、圓圈、雷達、磁場等。
- `group_c`：魂光、Baby 緞帶、各種管狀連線等。
- `group_d`：格子、地面、牆、噴灑、輪、球、迴力鏢、石頭、元素等形狀。
- `group_e`：世界特效的精靈卡片和狀態身體光（例如傀儡的粉紅光）。
- `group_f`：狀態外觀（星帝姿勢紋章、霧、鮪魚等）。
- `group_g`：Cold Slower 擲出的雪花。
- `group_h`：Reverberation 的音符與光環。
- `group_i`：Sprinkle Sand、Shadow Trampling、Swirling Petal 等。

每個群組的效果 ID 清單在各自的 `.cpp`。共用型別在上一層的 `fx_proc_types.hpp`，呼叫端是 `../fx_procedural.*` 和 `../../render/render_effects_procedural.cpp`。

## 怎麼修改

- 這些檔案列在 `../../../CMakeLists.txt` 的 `RO_FX_PRIMS` 變數裡，`ro_client` 和各 `ro_fx_*` 測試都用它；新群組的 `.cpp`／`.hpp` 加進這個清單，並在 `all.cpp` 接上。
- 一個群組一支測試：照 `ro_fx_prims_group_a_test` 的區塊加 `tests/fx_prims_group_x_test.cpp`、`add_executable` 和 `add_test`。`group_e` 沒有自己的測試檔，它的檢查寫在 `fx_procedural_test.cpp`。
- 參考別的專案時，在註解寫出來源檔案和行號；沒有依據的數字標 `inference`。
- 單獨看一個效果：`ro_client --effect-test ID`，截圖要自己看過。

```powershell
ctest --test-dir build -C Release -R "^ro_fx_(procedural|prims_group_.)_test$"
```

## 相關文件

- [324 程式繪製的技能效果（fx-proc）](../../../../docs/3-features/32-skills/324-fx-procedural.md)
- [253 ro_client 設計 §4.6](../../../../docs/2-dev/25-programs/253-ro-client-design.md)
