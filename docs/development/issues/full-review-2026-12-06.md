# 第一輪實作完成後全專案程式碼審查（`main @ 868e283`）

- **審查日期**：2026-12-06
- **審查基準**：`main` 分支 `868e283`（`Merge branch 'feature/ro-client-systems'`，涵蓋 `ro_core`、`ro_client` 完整模組化重構與全部系統、`ro_studio`、`tools`、`server`、CMake 與測試套件）
- **定位**：本報告彙整兩部分：（1）複核先前 4 份模組審查（[ro-core-review.md](../../archive/issues/ro-core-review.md)、[ro-client-review.md](../../archive/issues/ro-client-review.md)、[ro-studio-review.md](../../archive/issues/ro-studio-review.md)、[tools-server-build-review.md](../../archive/issues/tools-server-build-review.md)）所有 Critical／High 項目的目前修復狀態；（2）針對 `1f5cb9b → 868e283` 期間所有重構與新增程式碼的完整審查發現。

---

## 一、先前 Critical／High 項目複核總表（`868e283` 現況）

| 模組 | 編號 | 嚴重度 | 狀態 | `868e283` 對應位置與說明 |
| --- | --- | --- | --- | --- |
| `ro_core` | #1 | Critical | **已修**（`ef596a5`，2026-12-08） | [ro_core/src/map_scene.cpp](../../../ro_core/src/map_scene.cpp) `load_map_scene` 改成先 `push_back` 成功再寫 `entry->second`。OOM 情境沒有單元測試。 |
| `ro_core` | #2 | Critical | **已修**（`d92b400`） | [ro_core/src/sprite_raster.cpp](../../../ro_core/src/sprite_raster.cpp) `rasterize`：角落座標非有限或離原點超過 8192 px 的圖層略過，合併畫布超過 4096×4096 px 回傳 0×0，轉 `int32_t` 前範圍已確定；每個圖層只掃自己的範圍（順帶處理 Medium #12）。上限是本專案自訂（推論：最大的天氣與特效圖約一個螢幕大）。測試：`ro_sprite_raster` `hostile_checks`。 |
| `ro_core` | #3 | High | **已修**（`d92b400`） | 同檔 `sprite_texture` 先以 `uint64_t` 算 `width × height × (true_color ? 4 : 1)`，緩衝區不足丟 `std::invalid_argument`。測試：`ro_sprite_raster` `hostile_checks`。 |
| `ro_core` | #4 | High | **已修**（`d92b400`） | [ro_core/src/appearance.cpp](../../../ro_core/src/appearance.cpp) `from_json` 的 `palettes` 迴圈比照 `parts` 寫入 `palette_contexts`。目前 `build/appearance_db.json` 的 5653 筆調色盤都有 `context`，實際資料行為不變。測試：`ro_appearance`（有自己調色盤的頭不借用無 context 的調色盤）。 |
| `ro_core` | #5 | High | **已修**（`d92b400`） | 同檔 `resolve`：調色盤讀取另包一層 `try`，失敗時保留 SPR 內建調色盤，記到新欄位 `ResolvedAppearance::skipped_palettes`，不再丟掉頭部或整個角色。依據：`upstream/roBrowserLegacy/docs/reference/renderer/body-palette.md`「Rules」（缺檔時身體保留內建顏色）。`ro_client/src/world/world.cpp` 會印出這些項目。測試：`ro_appearance`。 |
| `ro_core` | #6 | High | **已修**（`ef596a5`） | [ro_core/src/grf.cpp](../../../ro_core/src/grf.cpp) `PathDecoder::try_utf8`：Windows 長度超過 `INT_MAX` 回傳失敗並核對兩次轉換的回傳值；POSIX 檢查 `SIZE_MAX / 4`，`iconv` 回傳非 0 或有剩餘輸入都算失敗。測試：`ro_grf`（正常轉換與無效 CP949）；超過 `INT_MAX` 的輸入沒有測。 |
| `ro_core` | #7 | High | **已修**（`ef596a5`） | [ro_core/src/rsw.cpp](../../../ro_core/src/rsw.cpp) `read_rsw`：2.6 版 build 162–185 先照 186 解析，物件後面剩下的位元組不是 0 也不是一棵四元樹時，改照 162 再解析，取收尾乾淨的結果。測試：新增 `ro_rsw`（`ro_core/tests/rsw_test.cpp`）。 |
| `ro_core` | #8, #9 | High | **已修**（`69fea0f`） | [ro_core/src/net.cpp](../../../ro_core/src/net.cpp)：非阻塞 `connect`（逾時 10 秒，逐一嘗試 `getaddrinfo` 的位址），socket 保持非阻塞；`recv` 遇 `EWOULDBLOCK` 視為沒資料，`poll()` 不再阻塞；檢查 `POLLNVAL`、POSIX 重試 `EINTR`；`send` 用 `MSG_NOSIGNAL`／`SO_NOSIGPIPE`、每次最多 `INT_MAX` 位元組、緩衝區滿時最多等 10 秒、送出前先檢查封包至少 2 bytes。新增 `CancelFlag`（`ro_core/include/ro/net.hpp`），設下後連線、等待、傳送在約 100 ms 內丟 `NetError`。順帶處理 Medium #22（`EINTR`、遠期 deadline 溢位）與 #24 的備援位址。測試：新增 `ro_net`（`ro_core/tests/net_test.cpp`）。 |
| `ro_core` | #10 | High | **已修**（`1c27d40`） | [ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp) `require_fits`：`encode_buy`、`encode_sell` 以及露天商店、收購商店、公會職位的變長封包超過 32768 bytes（rathena `clif.cpp` `clif_parse` 的上限）就丟 `ProtocolError`。測試：`ro_protocol`（5460／5461 筆購買、8191／16384 筆販賣）。 |
| `ro_core` | #39 | High | **已修**（`1c27d40`） | 同檔 `read_options` 把 `option_count` 夾在 0–5。測試：`ro_protocol`（`option_count` 200 讀成 5）。 |
| `ro_core` | #40 | High | **已修**（`69fea0f`） | [ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp) 新增 `CharSession::link()`，沒有連線時丟 `NetError`（`char: not connected`），7 個請求方法都改用它；`select()` 送出成功後才記下選擇的角色。測試：`ro_char_select` `test_session_without_connection`。 |
| `ro_client` | #1 | Critical | **已修**（`e5630ef`，2026-12-08 複核） | [ro_client/src/world/world.cpp](../../../ro_client/src/world/world.cpp#L120-L135) 先建好新地圖與 renderer，兩者都成功才換上；載入失敗時舊地圖照畫，重連路徑另外結束遊戲（[client_update.cpp](../../../ro_client/src/app/client_update.cpp#L22-L34)）。審查時（`868e283`）仍是先 `reset()` 再載圖。 |
| `ro_client` | #19 | Critical | **已修**（`b78711c`，見 [ro-client-fix-list-2026-12-06.md](ro-client-fix-list-2026-12-06.md) client#19） | 修正前：[ro_client/src/login/login_screen.cpp](../../../ro_client/src/login/login_screen.cpp#L195-L199)、[L604-L616](../../../ro_client/src/login/login_screen.cpp#L604-L616)、[L1704-L1726](../../../ro_client/src/login/login_screen.cpp#L1704-L1726)：PIN 交握期間關窗死鎖。 |
| `ro_client` | #20 | Critical | **已修**（`b78711c`，見 [ro-client-fix-list-2026-12-06.md](ro-client-fix-list-2026-12-06.md) client#20） | 修正前：[ro_client/src/net/online_units.cpp](../../../ro_client/src/net/online_units.cpp#L292)：弓箭延遲回呼斷線後空指標存取 `link_->trace`。 |
| `ro_client` | #27 | High | **已修** | [ro_client/src/windows/equip_misc_data.cpp](../../../ro_client/src/windows/equip_misc_data.cpp#L133-L157) 已改為 `switch` 僅處理 0/1/5，其餘回傳 `false` 交給 `CompanionData`。 |
| `ro_client` | #31 | High | **已修** | `GameWindows` 的 `mouse_down`/`contains`/`wheel` 已改由 `layers_top_first()`／`ui_stack` 反序對齊 `draw`（但見下方新發現 M5 的 `GraphicsOption` 與 `order_` 缺口）。 |
| `ro_client` | #5 | High | **已修**（`b78711c`，見 [ro-client-fix-list-2026-12-06.md](ro-client-fix-list-2026-12-06.md) client#5） | 修正前：`client_update.cpp:1065-1066` 透過 `ui_scale::logical` 將邏輯尺寸夾為 `>= 1`，但 `world.cpp:41-74`（`pick`/`save_screenshot`）仍未防 `0x0`／非有限值。 |
| `ro_client` | #2–#4, #6, #7, #21–#26, #28–#30, #32 | High（15 項） | **已修**（`b78711c`，逐項見 [ro-client-fix-list-2026-12-06.md](ro-client-fix-list-2026-12-06.md)） | 修正前涉及：`map_renderer.cpp`、`text.cpp`、`render_overlays.cpp`、`client_update.cpp`、`login_screen.cpp`、`client_events.cpp`、`preferences.cpp`、`body_effects.hpp`、`func_effects.hpp`、`rain_puddles.cpp`、`achievement_window.cpp`、`world_info_ui.cpp`、`world_info_data.cpp`、`misc_windows.cpp`。 |
| `ro_studio` | #1–#3 | High（3 項） | **已修**（`a51ec8c`，2026-12-08） | #1 選「（無）」後直接重組紙娃娃並重填選單；#2 雙擊先檢查索引，`menu.exec()` 前先複製物品 ID 與狀態；#3 `preview_action()`、`export_sequence()`、`preview()`、`export_selected()` 與圖示載入都接住例外。可單獨測的邏輯抽到 `ro_studio/src/studio_logic.cpp`，ctest `ro_studio_logic`。Medium #4–#9 見下方〈E2〉。 |
| `tools` / `server` / `CMake` | #1–#6, #23, #24 | High（8 項） | **已修**（`a51ec8c`，2026-12-08） | 逐項說明與測試見下方〈E2〉。`server/start.sh` 只做 `bash -n` 檢查，沒有重啟執行中的 rathena 容器。 |

---

## 二、新發現問題（`1f5cb9b` → `868e283`）

### A. `ro_core`

#### [High] C1. `HC_CHARLIST_NOTIFY` 未限制迴圈次數，可觸發 42 億次 `CH_CHARLIST_REQ` 傳送（DoS／凍結）
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L271-L275)（`CharSession::enter`）、[L401-L405](../../../ro_core/src/char_select.cpp#L401-L405)（`CharSession::poll`）、[ro_core/src/char_list_pages.cpp](../../../ro_core/src/char_list_pages.cpp#L18-L21)
- **現象與原因**：`decode_charlist_notify()` 直接回傳封包中的未驗證 `uint32_t`，呼叫端迴圈 `std::max<uint32_t>(..., 1)` 次送出 `CH_CHARLIST_REQ`。若封包帶入 `0xFFFFFFFF`，會在阻塞式 socket 上送出 ~8.6 GB 封包，徹底凍結 `enter()` 並違反 `poll()` 不阻塞契約。
- **建議修正**：將頁數夾限在合理上限（例如 `std::clamp<std::uint32_t>(..., 1, 64)`）。
- **狀態**：已修（`69fea0f`，2026-12-08）。[ro_core/src/char_list_pages.cpp](../../../ro_core/src/char_list_pages.cpp) 新增 `charlist_page_requests()`，夾在 1–96。依據：rathena `char_clif.cpp` `chclif_charlist_notify` 送 `max(char_slots / 3, 1)`，`common/mmo.hpp` 的 `MAX_CHARS` 註解寫「Max value tested was 265」，最多 88 頁。測試：`ro_char_select` `test_pages`。

#### [Medium] C2. `CharSession::enter()` 未等待已請求的 `HC_ACK_CHARINFO_PER_PAGE` 分頁即返回，破壞 `select_character()`
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L249-L287)、[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L177-L185)
- **現象與原因**：收到 `HC_ACCEPT_ENTER` 與 `HC_SECOND_PASSWD_LOGIN` 後 `have_list && have_pincode` 即為真，`enter()` 立刻結束而未等 `hc_charlist_notify` 所請求的 `HC_ACK_CHARINFO_PER_PAGE` 回傳。呼叫端 `select_character()` 在 `enter()` 返回後立即查 `session.characters()`，會因角色清單不完整而失敗。
- **建議修正**：在 `enter()` 追蹤 `pending_pages`（收到 `hc_charlist_notify` 時加上頁數、收到 `hc_ack_charinfo_per_page` 時遞減），等 `pending_pages == 0` 或逾時再返回。
- **狀態**：已修（`69fea0f`）。[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp) `enter()` 照建議記 `pages_pending`；逾時仍照舊結束，晚到的分頁由 `poll()` 收。沒有單元測試（需要模擬伺服器）；本機 rathena 以 `skilltest1` 登入、選角、進圖正常。

#### [Low] C3. `char_list_pages.cpp` 靜默忽略截斷封包且缺乏單元測試
- **位置**：[ro_core/src/char_list_pages.cpp](../../../ro_core/src/char_list_pages.cpp#L18-L37)、[ro_core/tests/char_select_test.cpp](../../../ro_core/tests/char_select_test.cpp)
- **建議修正**：`decode_charlist_notify` 驗證 `p.size() >= 6`；`charinfo_page_as_list` 驗證 `declared >= 4 && declared <= p.size() && (declared - 4) % 175 == 0` 否則拋 `ProtocolError`，並補上單元測試。
- **狀態**：已修（`69fea0f`）。照建議丟 `ProtocolError`；`CharSession::enter()` 把它轉成 `RefusedError`，`poll()` 當成連線中斷（也處理了 [ro-core-review.md](../../archive/issues/ro-core-review.md) #43 在角色伺服器的部分）。測試：`ro_char_select` `test_pages`。

---

### B. `ro_client` — 應用程式架構、事件與連線

#### [High] A1. `ClientApp::render_fps()` 在無字型或離線／`--no-labels` 模式下空 `optional` 解參考當機
- **位置**：[ro_client/src/render/render_overlays.cpp](../../../ro_client/src/render/render_overlays.cpp#L371-L378)、[L429-L434](../../../ro_client/src/render/render_overlays.cpp#L429-L434)、[ro_client/src/app/client_run.cpp](../../../ro_client/src/app/client_run.cpp#L198-L213)
- **現象與原因**：`render_fps()` 只檢查 `if (world.renderer)` 就呼叫 `name_image()`（直接 `text->render(...)`），但 `text` 僅在 `options.labels && options.online` 且找到系統字型時才初始化；而 `preferences.ini` 的 `Graphics.fps=true` 在離線與 `--no-labels` 也會載入，啟動第一幀即當機。
- **建議修正**：改為 `if (text && world.renderer)`（或於 `!text && hud_text` 時改用 `hud_text`）。

#### [High] A2. 重連（`ClientApp::update_session`）遺漏載入訊息表、未清 cutin／商店／聊天室／同伴狀態與幀計時器
- **位置**：[ro_client/src/app/client_update.cpp](../../../ro_client/src/app/client_update.cpp#L17-L51)（對照 [client_app.cpp](../../../ro_client/src/app/client_app.cpp#L135-L142)）
- **現象與原因**：重連重建 `online` 後只回填 `online->db`，漏掉載入 `data/msgstringtable.csv` 並接線 `extras/social/family.messages`；未清空 `cutin_image`（導致舊 NPC 立繪卡在畫面上）；未關閉／重置 `vend_box`、`buystore_box`、`room_window`、`vend_role`、`search_hits`、`own_pet_hit`、`own_companion_hit`；未重設 `last = SDL_GetTicksNS()`。
- **建議修正**：抽出 `init_online_session()` 供初次登入與重連共用，並於重連完成後重置上述 UI 狀態與 `last`。

#### [High] A3. NPC 文字／數字輸入對話框被快捷列按鍵（`1..9`、`Q..O`、`A..L`、`F1..F9`）與 `GameWindows` 快捷鍵劫持
- **位置**：[ro_client/src/app/client_events.cpp](../../../ro_client/src/app/client_events.cpp#L57-L66)、[L98-L144](../../../ro_client/src/app/client_events.cpp#L98-L144)
- **現象與原因**：`if (npc_window.place.visible)` 排在第 136 行，晚於 `game_windows.key()`（第 59 行）與 `hotkey_index_of_key()`／`use_hotkey()`（第 98–101 行）。玩家在 NPC 對話框輸入數字或文字時，每次按 `1..9` 或字母都會同時觸發快捷列吃藥／放技能，按 `Esc` 也會先關掉其他視窗而非取消對話。
- **建議修正**：將 `npc_window.place.visible` 移至 `amount_prompt.visible` 旁（`game_windows.key()` 與 `use_hotkey()` 之前），且輸入文字／數字時不以空白鍵送出。

#### [Medium] A4. 露天搜尋分頁按鈕（「下一頁」）永遠無法運作
- **位置**：[ro_client/src/app/client_update.cpp](../../../ro_client/src/app/client_update.cpp#L595-L612)、[ro_client/src/app/client_actions.cpp](../../../ro_client/src/app/client_actions.cpp#L267-L275)
- **現象與原因**：`update_online` 設完 `shop.ok_label = "下一頁"` 後立刻呼叫 `online->store_search_result.reset()`；點「下一頁」時 `shop_confirm()` 檢查 `online->store_search_result && online->store_search_result->more` 永遠為 `false`，直接關閉搜尋。
- **建議修正**：在 `ClientApp` 保存 `bool store_search_more = false;` 供 `shop_confirm()` 判斷。

#### [Medium] A5. 換圖（`on_zc_npcack_mapmove`）殘留跨圖狀態
- **位置**：[ro_client/src/net/online_session.cpp](../../../ro_client/src/net/online_session.cpp#L50-L79)
- **現象與原因**：未清除 `marks`、`store_search_mark`、`vend_signs`、`buystore_signs`、`room_signs`、`later`（舊圖延遲弓箭／技能回呼）、`casts`、`speech`、`emotes`、`awaiting_move_`、`chase_pending_`、`chase_tries_`。
- **建議修正**：於 `on_zc_npcack_mapmove` 一併清空。

#### [Medium] A6. `GameWindows::wheel()` 漏掉 `GraphicsOption` 且未依 `order_` 層級排序
- **位置**：[ro_client/src/app/client_modules.cpp](../../../ro_client/src/app/client_modules.cpp#L728-L749)、[L809](../../../ro_client/src/app/client_modules.cpp#L809)、[ro_client/src/ui/game_windows.cpp](../../../ro_client/src/ui/game_windows.cpp#L439-L455)
- **現象與原因**：`"graphics"` 不在 `module_order().wheel` 中，捲動滑鼠會穿透 `GraphicsOption` 到下層視窗；`game_windows` 內部也固定先測 `quest_` 再測 `help_`，未依 `order_` 反序判定。
- **建議修正**：讓 `GraphicsModule` 覆寫 `wheel()` 並加入 `phase_names()["wheel"]`；`game_windows` 分支改依 `order_` 反序找最上層命中視窗。

#### [Medium] A7. `ui_scale` 在 `pixel_density > 1`（macOS／Wayland HiDPI）重複除以 `density` 導致視窗縮小一半
- **位置**：[ro_client/src/ui/ui_scale.cpp](../../../ro_client/src/ui/ui_scale.cpp#L86-L135)
- **現象與原因**：`SDL_GetDisplayUsableBounds` 回傳視窗座標，但 `window_size()` 把它當實體像素夾限，之後 `set_pixel_size()` 又再除以 `density` 一次。
- **建議修正**：夾限前先將 `usable` 乘以 `density`，或全程以視窗座標計算。

#### [Medium] A8. 全域單例 `ui_stack::stack()`／`recorder()` 跨回選角殘留狀態，且繪圖例外會永久卡死 `on_`
- **位置**：[ro_client/src/ui/window_stack.cpp](../../../ro_client/src/ui/window_stack.cpp#L27-L77)、[ro_client/src/app/client_stack.cpp](../../../ro_client/src/app/client_stack.cpp#L21-L31)、[ro_client/src/render/render_windows.cpp](../../../ro_client/src/render/render_windows.cpp#L88-L600)
- **建議修正**：每次 `ClientApp::init_window_stack()` 無條件重置 `stack()` 與 `recorder()`，並以 RAII scope guard 保護 `begin()`／`flush()`。

#### [Low] A9. `ClientApp::present()` 限幀計算在開機初期可能無號下溢；`--web-server` 埠號每幀重複 `std::stoi` 且未捕捉例外
- **位置**：[ro_client/src/app/client_app.cpp](../../../ro_client/src/app/client_app.cpp#L325-L330)、[ro_client/src/app/client_actions.cpp](../../../ro_client/src/app/client_actions.cpp#L152-L155)
- **建議修正**：將 `next_frame` 改為成員並防護 `SDL_GetTicksNS() < period`；在 `client_options.cpp` 啟動時一次解析並驗證 `--web-server`。

---

### C. `ro_client` — 渲染、後處理、圖形設定與特效

#### [High] R1. `PostProcess` CAS Shader 除以零並呼叫 `inversesqrt(0.0)`（GLSL UB／`NaN` 污染畫面）
- **位置**：[ro_client/src/render/post_process.cpp](../../../ro_client/src/render/post_process.cpp#L100-L108)
- **現象與原因**：純黑 3×3 區域使 `1.0 / mxRGB` 為 `+inf`、`0.0 * inf = NaN`；任一通道 `mnRGB == 0.0` 時 `ampRGB == 0.0` 呼叫 `inversesqrt(0.0)` 屬 GLSL 3.30 未定義行為，會產生 `NaN` 黑塊並擴散到後續 Cartoon／Vibrance pass。
- **建議修正**：分母以 `max(mxRGB, vec3(1e-6))` 保護，並改用 FidelityFX CAS 的 `sqrt(ampRGB)` 形式避免 `inversesqrt(0.0)`。

#### [High] R2. `graphics_option::apply_command()` 的 `std::stof()` 寫在 `try/catch` 之外，且 `snap()` 放行 `NaN`
- **位置**：[ro_client/src/render/graphics_option.cpp](../../../ro_client/src/render/graphics_option.cpp#L48-L59)、[ro_client/src/render/graphics_option_tables.hpp](../../../ro_client/src/render/graphics_option_tables.hpp#L62-L65)
- **現象與原因**：聊天輸入 `/graphics bloomIntensity abc` 會於第 49 行拋出未捕捉 `std::invalid_argument` 直接結束客戶端；輸入 `nan` 或設定檔含 `nan` 會通過 `std::clamp(NaN, min, max)` 污染後處理與遮擋淡出 shader uniform。
- **建議修正**：將 slider `std::stof` 移入 `try/catch`，並在 `snap()` 開頭檢查 `if (!std::isfinite(v)) return s.min;`。

#### [Medium] R3. `PostProcess` 初始化部分失敗時洩漏 shader／program，FBO resize 失敗後狀態錯亂
- **位置**：[ro_client/src/render/post_process.cpp](../../../ro_client/src/render/post_process.cpp#L241-L258)、[L265-L343](../../../ro_client/src/render/post_process.cpp#L265-L343)
- **現象與原因**：`program()` 一方編譯失敗未刪另一方；`init()` 中途失敗使 `ready_ == false`，`~PostProcess()` 直接早退導致已建 program 全數洩漏；`resize()` 失敗設 `failed_ = true` 卻未清 `t` 與 `ready_`，後續視窗恢復正常尺寸也無法復原後處理。
- **建議修正**：補齊失敗釋放、移除 `~PostProcess()` 的 `if (!ready_) return;` 早退，並分離暫時性 `resize()` 失敗與永久 `init()` 失敗。

#### [Medium] R4. `EntityFx` 頭飾特效 token 位元打包遇負數 `int16_t` hat ID 會溢位進位
- **位置**：[ro_client/src/effects/entity_fx.cpp](../../../ro_client/src/effects/entity_fx.cpp#L118-L124)、[L139](../../../ro_client/src/effects/entity_fx.cpp#L139)、[L269](../../../ro_client/src/effects/entity_fx.cpp#L269)
- **建議修正**：於 `zc_hat_effect` 忽略 `id <= 0`，並於打包時做 `std::uint32_t(id) & 0xffffu`。

#### [Low] R5. `track_effects.cpp` `from_big5` 缺 `n <= 0` 檢查、`PostProcess::resize` 遺留 GL 綁定狀態、`apply_command` 未檢 `fpslimit` 白名單
- **位置**：[ro_client/src/effects/track_effects.cpp](../../../ro_client/src/effects/track_effects.cpp#L149-L160)、[ro_client/src/render/post_process.cpp](../../../ro_client/src/render/post_process.cpp#L324-L338)、[ro_client/src/render/graphics_option.cpp](../../../ro_client/src/render/graphics_option.cpp#L55)

---

### D. `ro_client` — 玩法系統與 UI 視窗

#### [High] U1. `HomunAi` 主動模式在 21–31 格每 200ms 重送攻擊（繞過 500ms 節流並取消技能），且目標死亡後卡死在打屍體／不跟隨
- **位置**：[ro_client/src/skills/homun_ai.hpp](../../../ro_client/src/skills/homun_ai.hpp#L46-L47)、[ro_client/src/skills/homun_ai.cpp](../../../ro_client/src/skills/homun_ai.cpp#L50-L55)、[L83-L96](../../../ro_client/src/skills/homun_ai.cpp#L83-L96)、[ro_client/src/windows/companion_data.cpp](../../../ro_client/src/windows/companion_data.cpp#L267-L272)、[L373-L401](../../../ro_client/src/windows/companion_data.cpp#L373-L401)
- **現象與原因**：
  1. 維持目標用 `sight_cells`（20），主動索敵用 `aggressive_reach`（32），導致 21–31 格內的目標每 200ms 被重新選中，反覆呼叫 `companions.attack()` 重置 `next_attack_ = 0` 與 `pending_.reset()`。
  2. 怪物死亡但尚未 `ZC_NOTIFY_VANISH` 前，`HomunAi` 忽略死怪卻沒清除 `attacking_[who]`，`CompanionData::update` 持續每 500ms 攻擊屍體並阻擋跟隨。
- **建議修正**：主動模式維持距離改用 `aggressive_reach`；`CompanionData::attack` 對同目標提早返回；目標死亡時清除 `attacking_[who]`。

#### [High] U2. `GameWindows::key()` 先派發模組快捷鍵，再處理快捷鍵錄製與 `MacroWindow`/`Pet`/`Homun` 輸入狀態
- **位置**：[ro_client/src/ui/game_windows.cpp](../../../ro_client/src/ui/game_windows.cpp#L127-L159)
- **現象與原因**：錄製快捷鍵或在上述視窗打字時，按 `Alt+C`、`Ctrl+B`、`Esc` 會先被其他模組攔截，無法錄製或退出輸入。
- **建議修正**：先處理 `shortcuts_.capturing()`、再處理正在輸入文字的視窗／模組，最後才派發一般模組快捷鍵。

#### [High] U3. `HomunAi::hits_` 在預設 `Mode::off` 或無同伴時無限成長（記憶體洩漏）
- **位置**：[ro_client/src/skills/homun_ai.cpp](../../../ro_client/src/skills/homun_ai.cpp#L17-L30)、[ro_client/src/net/online_skills.cpp](../../../ro_client/src/net/online_skills.cpp#L213-L214)、[ro_client/src/net/online_units.cpp](../../../ro_client/src/net/online_units.cpp#L259-L260)
- **現象與原因**：每次戰鬥命中都會寫入 `hits_`，但 `Mode::off` 或無同伴時 `update()` 提早返回而跳過 `std::erase_if(hits_, ...)`。
- **建議修正**：在 `update()` 提早返回處呼叫 `hits_.clear()`（或在 `Mode::off` 時不呼叫 `on_hit`）。

#### [Medium] U4. `EquipMiscWindows::emotion_icon` 與 `SlotMachine::frame` 將多圖層 ACT 壓在 `(0, 0)`
- **位置**：[ro_client/src/windows/equip_misc_windows.cpp](../../../ro_client/src/windows/equip_misc_windows.cpp#L328)、[ro_client/src/windows/partials_hud.cpp](../../../ro_client/src/windows/partials_hud.cpp#L227)
- **建議修正**：比照 `lock_on.cpp:29` 傳入 `layer.position.x, layer.position.y`。

#### [Medium] U5. `PartialsWindows` 重連後鍛造 hook 失效（`hook_installed_` 過期）且 `airship_pay` 捕獲原始指標 `PartialsData*`
- **位置**：[ro_client/src/windows/partials_windows.cpp](../../../ro_client/src/windows/partials_windows.cpp#L216-L232)、[L495-L510](../../../ro_client/src/windows/partials_windows.cpp#L495-L510)
- **建議修正**：改檢 `if (!ctx.equip_misc->produce_step)`；`airship_pay` 改從 `last_ctx_->partials` 讀取並在重連時關閉 `prompt_`。

#### [Medium] U6. `SocialWindows::refresh_mini` 每幀重繪所有獨立隊友血條框
- **位置**：[ro_client/src/windows/social_windows.cpp](../../../ro_client/src/windows/social_windows.cpp#L488-L519)
- **建議修正**：依 `party->version` 與 DPI 寬度做快取早退。

#### [Low] U7. `BasicInfoMenu` 按鈕在快捷鍵清空為 `N/A` 時失效、`ShopsInvData::add` 先驗 Zeny 後夾限庫存、`pet_talk::from_big5` 缺 `n <= 0` 檢查、`upload_emblem` 先全讀再檢 50 KB
- **位置**：[ro_client/src/ui/ui_polish_windows.cpp](../../../ro_client/src/ui/ui_polish_windows.cpp#L42-L45)、[ro_client/src/windows/shops_inv_data.cpp](../../../ro_client/src/windows/shops_inv_data.cpp#L427-L444)、[ro_client/src/windows/shops_inv_windows.cpp](../../../ro_client/src/windows/shops_inv_windows.cpp#L375-L386)、[ro_client/src/windows/pet_talk.cpp](../../../ro_client/src/windows/pet_talk.cpp#L37-L40)、[ro_client/src/windows/social_data.cpp](../../../ro_client/src/windows/social_data.cpp#L479-L487)

---

### E. `tools` 與測試套件

#### [High] T1. `tools/datagen/build_hat_effects.py` 非 ASCII Lua 鍵當機、編碼誤用 `cp950`、Windows stdout 亂碼與 TSV 未淨化
- **位置**：[tools/datagen/build_hat_effects.py](../../../tools/datagen/build_hat_effects.py#L28-L32)、[L51-L61](../../../tools/datagen/build_hat_effects.py#L51-L61)
- **現象與原因**：`info = {name: value for name, value in fields}` 遇 `{"bytes_hex": ...}` 會拋 `TypeError: unhashable type: 'dict'`；GRF 路徑應為 `cp949` 卻用 `cp950`；Windows 重導 `stdout` 未設 UTF-8；輸出未清理 `\t`/`\r`/`\n`。
- **建議修正**：先解碼鍵名、`resource` 改用 `cp949`、強制 UTF-8 + LF 輸出並淨化 TSV 欄位。
- **狀態（2026-12-08）**：已修，`a51ec8c`。鍵名改由新的 `tools/datagen/lub_json.py` 解碼，`resourceFileName` 用 CP949，stdout 固定 UTF-8 + LF，欄位去掉 Tab 和換行。重新產生的 `hat_effect_db.tsv` 287 列內容和 main 的 `build/hat_effect_db.tsv` 相同（全是 ASCII），只有行尾從 CRLF 變成 LF。

#### [High] T2. `tools/testing/refactor_baseline.py` 缺少情境時仍回報 `PASS`，`record()` 忽略崩潰／逾時與無效 `--only`
- **狀態（2026-12-08）**：已修，`c714b6c`。`compare()` 對照兩邊的 `summary.json`，缺情境、跑失敗或基準為空都判 FAIL；`record()` 遇到不存在的 `--only` 或沒給 `--online` 的線上情境回 2，有情境失敗回 1。自測 `tools/testing/test_refactor_baseline.py`（ctest `ro_refactor_baseline_selftest`）9 項，舊版會錯 5 項。`44246eb` 另外讓同一支 exe 錄兩次能比對通過（視窗霓虹框固定相位、排除跟時序有關的封包行）。
- **位置**：[tools/testing/refactor_baseline.py](../../../tools/testing/refactor_baseline.py#L114-L141)、[L160-L197](../../../tools/testing/refactor_baseline.py#L160-L197)
- **現象與原因**：`compare()` 跳過缺失情境且不檢 `summary.json` 的退出碼，比對 0 個情境仍回 `PASS` 與退出碼 0；`record()` 遇非零退出、逾時或拼錯 `--only` 仍回 0。
- **建議修正**：缺失基準情境、0 情境比對或非零退出碼一律標記失敗並回傳非零；驗證 `--only` 名稱。

#### [Medium] T3. `refactor_baseline.py` 硬編碼本機絕對路徑 與 PIL 檔柄洩漏；`build_appearance.py`／`gen_skill_action.py`／`audit_mechanics.py` 解析邊界缺陷
- **位置**：
  - [tools/testing/refactor_baseline.py](../../../tools/testing/refactor_baseline.py#L31)、[L144-L146](../../../tools/testing/refactor_baseline.py#L144-L146)、[L166-L167](../../../tools/testing/refactor_baseline.py#L166-L167)
  - [tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L481-L487)、[L523-L532](../../../tools/datagen/build_appearance.py#L523-L532)、[L780-L794](../../../tools/datagen/build_appearance.py#L780-L794)（註解剝除遇 `'`、`*/` 同行程式碼被丟棄、行尾註解混入字串）
  - [tools/datagen/gen_skill_action.py](../../../tools/datagen/gen_skill_action.py#L22-L27)、[L49](../../../tools/datagen/gen_skill_action.py#L49)、[L90](../../../tools/datagen/gen_skill_action.py#L90)、[L113](../../../tools/datagen/gen_skill_action.py#L113)
  - [tools/datagen/audit_mechanics.py](../../../tools/datagen/audit_mechanics.py#L70-L72)、[L302-L303](../../../tools/datagen/audit_mechanics.py#L302-L303)、[L340-L341](../../../tools/datagen/audit_mechanics.py#L340-L341)、[L365-L371](../../../tools/datagen/audit_mechanics.py#L365-L371)（忽略 `Locations: false` 與未映射分類列遺漏）

- **狀態（2026-12-08）**：
  - `refactor_baseline.py` 部分在本次修正前已經修好：`ROOT` 由腳本位置推得（[L30](../../../tools/testing/refactor_baseline.py#L30)），比對截圖用 `with Image.open(...)` 關檔（[L175](../../../tools/testing/refactor_baseline.py#L175)）。
  - 其餘已修，`a51ec8c`：`build_appearance.py` 新增會略過字串的 `strip_js_comments()`，用在 `SkillEffect.js`、`ArrowShowerEffects.js` 欄位與 3D `fileList`；`*/` 同一行後面的程式碼不再丟掉。`gen_skill_action.py` 改用同一個去註解函式，`braced()` 略過字串裡的括號，缺 `action` 時報清楚的錯誤。`audit_mechanics.py` 不把 `Locations` 裡寫成 `false` 的部位算進去，`order` 沒列到的類別也會出現在表裡。
  - 產出比對：`skill_action_table.inc`、`weapon_action_table.inc`、`audit_mechanics.py` 的輸出都和舊版相同；`appearance_db.json` 只有 `ef_firebolt` 的 `fileList` 從 8 張變 6 張（roBrowserLegacy `EffectTable.js` 第 7327–7328 行那兩張是註解掉的「Not used officially」）。

#### [Low] T4. `audit_mechanics.py` TSV／路徑／UTF-8、`build_appearance.py` `read_job_titles` 嚴格 `cp949`、`shops_inv_test.cpp` 未檢空容器即索引 `items[0]`
- **位置**：[tools/datagen/audit_mechanics.py](../../../tools/datagen/audit_mechanics.py#L166-L171)、[L400](../../../tools/datagen/audit_mechanics.py#L400)、[L468](../../../tools/datagen/audit_mechanics.py#L468)；[tools/datagen/build_appearance.py](../../../tools/datagen/build_appearance.py#L84-L89)；[ro_client/tests/shops_inv_test.cpp](../../../ro_client/tests/shops_inv_test.cpp#L102)、[L139](../../../ro_client/tests/shops_inv_test.cpp#L139)、[L162-L163](../../../ro_client/tests/shops_inv_test.cpp#L162-L163)

---

### E2. `ro_studio`、`tools`、`server`、CMake 修正紀錄（2026-12-08，`a51ec8c`）

編號對應 [ro-studio-review.md](../../archive/issues/ro-studio-review.md) 和 [tools-server-build-review.md](../../archive/issues/tools-server-build-review.md)。測試：ctest 新增 `ro_studio_logic`、`ro_connect_timing`、`ro_lub_dump`、`ro_datagen_parsers_selftest`。產生器的輸出都在工作樹重新產生，再跟 `<repo>/build/` 比對。

**`ro_studio`**

| 編號 | 狀態 | 說明 |
| --- | --- | --- |
| #1 | 已修 | 選「（無）」時，`take_off()` 之後直接呼叫 `resolve_doll()`、`fill_pickers()`，不再靠 `valueChanged`。 |
| #2 | 已修 | `studio::checked_row()` 擋掉無效索引；`menu.exec()` 前先複製 `id`、`state`。 |
| #3 | 已修 | 從 Qt slot 進入、可能拋例外的路徑都接住；`export_sequence()` 在選資料夾後重新檢查 `doll_`，實際輸出移到 `write_sequence()`。 |
| #4 | 已修 | `mount_all()` 掛載後清掉圖示快取（`ItemTableModel::clear_icons()`）並重組紙娃娃；換職業或性別時 `reapply_outfit()` 重算穿著物品的外觀 ID，沒有圖的就脫下。 |
| #5 | 已修 | 單格姿勢（站、坐）與無法播放時停掉計時器；間隔非有限或小於等於 0 改用 150 ms（`studio::frame_interval_ms`，同 `ro_core/src/paperdoll.cpp` `duration`）；紅十字改用 `ResolvedAppearance::body_frame()` 實際畫的那一格。 |
| #6 | 已修 | 沒有 ACT 的 SPR 預覽包含全彩影格（`studio::sprite_image_at`）。 |
| #7 | 已修 | 一次掛多個 GRF 只重建一次樹；棋盤格改用快取的 24×24 筆刷；匯出用 `QPainter` 一次貼上；`equip_item()` 只重組一次；`refresh_items()` 不再多呼叫一次 `invalidateFilter()`（`set_body()` 的 `dataChanged` 已經會重新過濾）。 |
| #8 | 已修 | `windeployqt` 的搜尋目錄改用 `cmake_path(GET ... PARENT_PATH)`。 |
| #9 | 已修 | 水平滾輪不縮放、非左鍵不改拖曳起點、`--screenshot` 存檔失敗回傳 1、匯出前 `mkpath`。實測：`--export-sequence` 指到不存在的兩層資料夾，寫出 48 張 PNG；`--screenshot Z:/nope/x.png` 回傳 1。 |

**`tools`、`server`、CMake**

| 編號 | 狀態 | 說明 |
| --- | --- | --- |
| #1 | 已修 | 純邏輯移到 `tools/src/connect_timing.hpp`：收到 `ZC_ACCEPT_ENTER` 但還沒收到 `ZC_NPCACK_MAPMOVE` 時，等待期限是停留結束時間，不再用已過期的 `next_tick`。ctest `ro_connect_timing`。 |
| #2 | 已修 | 指令額度用完後，hook 改成每個指令都觸發，`pcall`／`xpcall` 接住錯誤後下一個指令又會出錯。沒有移除 `pcall`，避免拿掉資料檔可能用到的函式。ctest `ro_lub_dump` 測兩種無窮迴圈都會在指令上限停下。 |
| #3 | 已修 | `string_value()` 遇到轉不成字串的值回傳 `<non-string Lua value: 型別>`。 |
| #4 | 已修 | 主程式區塊改用 `lua_pcall(..., 1, ...)`，走訪全域表前先 `lua_checkstack`。 |
| #5 | 已修 | `install(TARGETS ... BUNDLE DESTINATION .)`。 |
| #6 | 已修 | `server/start.sh`：`set -euo pipefail`、`trap` 轉送 `SIGTERM`、等埠號開好再啟動下一個伺服器、任一個結束時先停掉其他兩個。只做 `bash -n`，沒有重啟容器。`docker-compose.yml` 沒有設 `stop_grace_period`，`docker stop` 預設 10 秒後仍會強制結束。 |
| #7 | 已修 | 非 ASCII 的全域表名輸出成 `bytes_hex:<hex>` 鍵。 |
| #8 | 已修 | 開函式庫改用 `lua_pcall`（`open_library()`）。 |
| #9 | 已修 | 整數參數用 `from_chars` 嚴格解析並檢查範圍；`stay_until` 從收到 `ZC_ACCEPT_ENTER` 開始算 `--stay` 秒；接受期限固定 10 秒。 |
| #10 | 已修 | 參數改用 `ro_tools::utf8_arguments`，Windows 連結 `shell32`。 |
| #11 | 已修 | `extract` 用 `fopen(..., "wbx")` 排他建立，寫入失敗會刪掉半截檔案。 |
| #12 | 已修 | 兩次 `WideCharToMultiByte` 都加 `WC_ERR_INVALID_CHARS` 並檢查第二次的回傳值；POSIX 分支防 `argc <= 0`。 |
| #13 | 已修 | 報表開檔與寫入失敗會報錯；檢查是否畫出時走訪該動作每一格。 |
| #14 | 大致已修 | 技能說明依索引排序、型別防禦；rathena YAML 只有 Weapon／Armor 有部位；Hercules 支援十六進位 `Loc`、多行陣列、區塊註解；武器名稱衝突時 `_검광` 掛在保留下來的那張武器圖。第 5 點（`iteminfo_new.lub` 先試 UTF-8）**不改**：twRO 2026 的這個檔是 UTF-8，連資源名稱也是，改成只用 CP949 會讓 17036 筆物品的資源名稱變亂碼（2026-12-08 實測）。 |
| #15 | 已修 | `install(DIRECTORY ...)` 加 `PATTERN "CMakeFiles" EXCLUDE`。 |
| #16 | 部分修 | `set -e`、`cp --update=none`、`"-DPACKETVER=${PACKETVER}"` 加引號。multi-stage、非 root、映像內建 `/start.sh` 沒做：要重建並重啟執行中的伺服器才能驗證。 |
| #17 | 已修 | `verify` 印出並計入 `skipped_entries()`。 |
| #18 | 已修 | `utf8_path` 改成複製位元組到 `std::u8string`；`appearance_audit.cpp` 共用它。 |
| #19 | 已修 | 輸入檔開檔與讀取錯誤會報錯，TSV 欄位去掉 Tab 和換行。 |
| #20、#21、#31 | 未修 | Low，這次沒處理。 |
| #22、#25 | 部分修 | Unix 為 `ro_lua51` 連結 `m`。`enable_language(C)` 仍在 `tools/CMakeLists.txt`；CI 的 action 釘選 SHA 沒做。 |
| #23 | 已修 | `record_call` 包在 `try/catch` 裡，C++ 物件都解構後才呼叫 `luaL_error`；記錄總數上限 4,000,000。 |
| #24 | 已修 | `build_shop_enchant_db.py`、`build_world_info.py` 的鍵名先解碼（`lub_json.py`）。重新產生的 `shop_enchant_db.tsv`（63410 列）、`world_info.tsv`（18458 列）和 main 的檔案相同。 |
| #26 | 已修 | 記錄時布林值照存、非有限數字報錯；`--number` 要整串都是有限數字。 |
| #27 | 部分修 | `build_quest_db.py` 依索引排序說明行、直接用 CP950 解碼（twRO 任務表沒有任何字串是合法 UTF-8，輸出不變）。`clean()` **不跳脫反斜線**：任務 18243–18251 的文字裡有字面的 `\n`，放在 `<TIPBOX>` 前面，看起來是要換行（推論），跳脫後畫面會出現 `\n`。`build_ui_partials.py` 的 `iteminfo_new.lub` 先試 UTF-8 是對的（同 #14 第 5 點），只整理了解碼函式。 |
| #28 | 已修 | `load_aegis()` 去掉引號與行尾 `#` 註解；`item()` 用解碼後、未跳脫的名稱查表。 |
| #29 | 已修 | `js_to_json()` 遇到未閉合的 `/*` 或字串會報錯，字串跳脫照 JavaScript 規則還原；`navigation`、`achievements`、`attendance` 排序改用 `lub_json.sort_key`。 |
| #30 | 已修 | `read_func_tables` 找不到結尾就略過該項；`read_effects` 多行陣列先去註解；`gen_weapon_action.py` 先去註解（`weapon_action_table.inc` 不變）；`effect_table_keys.py` 只算該列型別、比對完整引號；`skill_effect_keys.py` 保留第 0 欄的 `};`。 |

## 三、建議修復優先順序（下一輪除錯清單）

1. **P0 — 立即會當機／死鎖／越界（建議第一批先清）**：
   - `ro_client`：`world.cpp` 換圖失敗空指標（#1）、`login_screen.cpp` 關窗死鎖（#19）、`online_units.cpp:292` 弓箭斷線空指標（#20）、`render_overlays.cpp:375` `render_fps()` 無字型當機（A1）、`graphics_option.cpp:49` `/graphics` 數值未捕捉例外（R2）、`achievement_window.cpp:240` 與 `world_info_data.cpp:350` 越界讀取（#28, #30）、`wi::inflate` 無上限解壓（#29）。
   - `ro_core`：`sprite_raster.cpp` 浮點轉整數／無上限配置與越界讀（#2, #3）、`protocol.cpp:497` `option_count` 未夾限（#39）、`char_select.cpp` 斷線空指標（#40）與 `HC_CHARLIST_NOTIFY` 無上限送包（C1）。
2. **P1 — 明顯功能失效與資源洩漏（第二批）**：
   - `ro_client`：重連狀態遺漏與 `enter()` 未捕捉例外（A2, #21, #22）、NPC 輸入與 `GameWindows::key()` 快捷鍵劫持（A3, U2, #23）、`HomunAi` 主動 200ms 迴圈／打屍體／`hits_` 洩漏（U1, U3）、`PostProcess` CAS `inversesqrt(0)` 與 `RainPuddles` `pow(負數)`（R1, #26）、`MapRenderer`/`BodyEffects`/`FuncEffects`/`PostProcess` GPU 資源洩漏（#2–#4, #25, R3）。
   - `ro_core`：socket non-blocking + `SIGPIPE`（#8, #9）、`encode_buy`/`encode_sell` 長度溢位（#10）、`appearance.cpp` 調色盤容錯與 `palette_contexts`（#4, #5）。
   - `ro_studio`：選「（無）」不更新、雙擊 UAF、Qt slot 未捕捉例外（`ro-studio-review.md` #1–#3）。
   - `tools`：`lub_dump.cpp` 沙盒與例外安全（#2–#4, #23）、`connect_test.cpp` 忙迴圈（#1）、`build_hat_effects.py`／`build_shop_enchant_db.py`／`build_world_info.py` 非 ASCII 鍵崩潰（T1, #24）、`refactor_baseline.py` 假 PASS（T2）。
