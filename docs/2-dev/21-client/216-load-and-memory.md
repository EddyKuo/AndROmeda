# 216 Client 的負載與記憶體

這份說明 client 什麼時候畫、哪些東西會留在記憶體、上限是多少，以及怎麼量。加新的快取或逐格畫圖的功能前先看 §2 和 §3。數字是 2026-12-25 在 RTX 3090、2560×1600、介面縮放 200%、HD-2D 加景深、重製城市開啟時量的，當時電腦上還有其他程式在跑。

## 1. 結論

- OpenGL 物件沒有越積越多。五張地圖繞三圈，材質、緩衝、framebuffer、shader program 的數量每圈都回到同樣的值，改之前也是這樣。
- 真正留住記憶體的是「重製城市還沒讀完就離開」：改之前會多留幾百 MB，現在離開後會放掉（§4.3）。
- 電腦變慢主要是持續負載。改之前，視窗縮到最小還是照樣畫滿，主執行緒有 39%～67% 的時間在把沒變過的圖重送顯示卡（`glTexImage2D`）。

## 2. 什麼時候畫

規則在 `ro_client/src/app/frame_pace.hpp`，不碰 SDL 和 OpenGL。`app/window_view.cpp` 每秒看兩次視窗狀態。

| 視窗狀態 | 遊戲進行（網路、外掛、走路） | 畫圖 |
| --- | --- | --- |
| 有鍵盤焦點 | 依 `fpslimit` | 依 `fpslimit` |
| 看得到，但焦點在別的視窗 | 每秒最多 60 次 | 依 `backgroundfps`，預設每秒最多 60 張 |
| 最小化、被完全蓋住、螢幕鎖定 | 每秒最多 60 次 | 每秒最多 20 張 |

- 看不到時仍然要畫。`ClientApp::render_effects()` 同時負責取走封包留下的效果、音效和單位變化，完全不畫會讓這些佇列一直變長。
- 外掛和 ro_agent 跟著「遊戲進行」走，不跟畫圖走。最小化時實測每秒回應 59 次控制指令、畫 20 張圖。
- 螢幕同步沒有作用時（有些驅動程式設定會關掉），`SyncWatch` 會發現，改由 client 自己等。
- `--screenshot`、`--effect-test`、`--ui-test` 這類自動測試一律當成有焦點，不受限制。

`fpslimit` 是 `-1` 時跟著螢幕更新率。每張圖變便宜以後，120 Hz 的螢幕會畫到更多張，所以**玩的時候 CPU 還是可能用到接近一個核心**。要讓電腦輕鬆一點，用 `/graphics fpslimit 60`：普隆德拉從 0.90 個核心降到 0.54。

## 3. 留在記憶體的東西和上限

| 內容 | 位置 | 什麼時候放掉 |
| --- | --- | --- |
| 視窗、名字、角色、發光的材質 | `render/image_textures.hpp` | 合計 96 MiB，最久沒畫的先放；`MapRenderer` 結束時全部清掉 |
| 怪、NPC、掉落物合成好的圖 | `render/doll_pictures.hpp` | 32 MiB，最久沒畫的先放；自己的角色不用（只有一個，沒有人共用） |
| 名字和傷害數字的圖 | `ClientApp::name_images` | 24 MiB，最久沒用的先放 |
| 角色圖檔、效果圖檔、音效 | `world/map_cache.hpp` | 沒人在用，而且最近 3 張地圖都沒用到 |
| 單位的身體音效、殘影、光暈、死亡紀錄、手推車 | `ClientApp::forget_units()`、`net/online_session.cpp` | 換地圖時；單位消失後 10 秒內 |
| 裝備視窗紙娃娃的合成圖 | `app/client_actions.cpp` 的 `render_doll` | 超過 64 張時 |
| 視窗堆疊每格的複本 | `ui/window_stack.cpp` | 只留上一格的記憶體，沒再用到的在該格結束時放掉 |
| 後製的 framebuffer | `render/post_process.cpp` | 對應的選項關掉時 |
| 超取樣的大圖 | `render/supersample_plan.hpp` | 倍率回到 1 時。總像素最多 3,318 萬（7680×4320），超過就降一級 |
| 重製城市 | `render/background_reader.hpp` | 離開地圖時。讀到一半的在背景執行緒讀完後直接丟掉 |

幾個容易做錯的地方：

- `image_textures().bind()` 用像素內容算出來的值（`render/image_key.hpp`）辨認圖，不看位址。圖改了一個像素就會重送，呼叫的人不用通知它。
- 淡出請用 `draw_overlay_now` 的 `alpha` 或 `draw_billboard` 的 `opacity` 參數，不要每格產生一張透明度不同的圖，不然每格都是新材質。倒下的怪以前就是這樣，60 隻每格要 120 ms 以上（[283 §6.5](../28-agent-testing/283-agent-lessons-town-and-host.md)）。
- 要量文字寬度時用 `TextRenderer::measure`，不要畫出來再看尺寸。聊天框折行改用量的以後，測試裡同一批文字從 147.1 ms 降到 1.98 ms。
- 會重複播放的 SPR 效果如果沒有人負責結束，20 秒後會自己停（`effects/effect_order.hpp` 的 `unended_repeat_ms`）。

## 4. 量到的結果

改之前是 `440c4351`，兩邊都在本機測試伺服器上，用同一個角色和同樣的設定。

### 4.1 每張圖用掉的 CPU 時間

| 場景 | 改之前 | 改之後 |
| --- | --- | --- |
| 普隆德拉 | 15.3 ms | 9.2 ms |
| 普隆德拉，開六個視窗 | 28.8 ms | 16.0 ms |
| 野外 | 13.5 ms | 7.6 ms |
| 野外，60 隻魔物 | 21.5 ms | 11.2 ms |

每次的數字會隨電腦上的其他工作差到兩成以上，比較時要把兩個版本接著跑。

### 4.2 沒有在看的視窗

| 狀態 | 改之前 | 改之後 |
| --- | --- | --- |
| 被蓋住 | 每秒 63 張，0.98 個核心，GPU 30% | 每秒 21 張，0.26 個核心，GPU 7% |
| 最小化 | 每秒 69 張，0.98 個核心，GPU 30% | 每秒 20 張，0.28 個核心，GPU 7% |

### 4.3 城市還沒讀完就離開

先站在斐揚洞穴，再進出普隆德拉和斐揚各兩次，每次停 0.9 秒。表裡是行程的私有記憶體和工作集。

| | 一開始 | 進出四次之後 |
| --- | --- | --- |
| 改之前 | 1,779 MB／509 MB | 2,233～2,514 MB／1,247～1,482 MB |
| 改之後 | 1,947 MB／524 MB | 1,936～2,039 MB／539～653 MB |

代價是一次只讀一座城市。剛離開斐揚時，下一座城市要等斐揚讀完才開始，這次最久等了 5.7 秒。等的時候畫的是原版地圖。

### 4.4 換地圖的停頓

一座城市的停頓分兩段：

- **地圖自己的材質**（`world/world.cpp` 的 log 有寫秒數）：改成多執行緒解碼，少 8%～28%，例如斐揚從 0.48 秒降到 0.36 秒。五張地圖截圖比對，只有普隆德拉會動的地方不同。
- **重製城市送進顯示卡**：普隆德拉、吉芬、斐揚各約 1.1～1.2 秒，是最長的一段。這段在 `ro_city/` 裡，還沒處理，見 §6。

## 5. 怎麼量

| 工具 | 用途 |
| --- | --- |
| `--resource-log FILE` | 每 10 秒寫一行 JSON：行程記憶體、OpenGL 物件的數量和大小、各快取的大小 |
| 控制指令 `resources` | 馬上拿到同一份內容 |
| `--frame-log FILE` | 每張圖一行，`work_ms` 是扣掉等待的時間 |
| `--trace` | 視窗狀態改變時印出 `window: hidden, 60 passes and 20 pictures a second` |

- 找洩漏時看 OpenGL 物件的數量和大小，走同樣的地圖繞幾圈再比。行程的私有記憶體包含驅動程式自己留的部分，同一個 client 也會差好幾百 MB，不能單獨當證據。
- 要比較背景視窗每張圖的成本，先把 `backgroundfps` 設成 `0`。
- 兩個 client 不要用同一個帳號同時登入，後登入的會把前一個踢掉，量到的數字就沒有意義。

## 6. 要改 `ro_city/` 才能做的事

| 位置 | 現況 | 建議 |
| --- | --- | --- |
| `ro_city/src/renderer.cpp` `Impl::init()` | 一次送完所有材質和網格，畫面停 0.5～1.2 秒 | 分批送：建構子只建 shader，另外提供一個有時間上限、可以一直呼叫到做完的函式。沒做完前 `MapCity::prepare()` 回傳 `false`，繼續畫原版地圖 |
| 同上，`for (const auto& image : city.images)` | 參數是 `const City&`，全部送完以前，解開的圖（普隆德拉 861 MiB）都還在記憶體裡 | 改收 `City&&`，每張送完就釋放 `image` 的像素 |
| `ro_city/src/city.cpp` `load_city()` | 不能中途停止，離開的城市要讀到完 | 多收一個「還要不要」的函式，`decode_images()` 每張圖之前問一次。`render/map_city.cpp` 的 `wanted` 已經準備好可以傳進去 |
| 同上 | `cgltf` 的指標指向整份 glb，所以最大約 180 MB 的原始內容要留到圖全部解完 | 圖解完、網格也讀完後馬上放掉。要再早，得先複製出網格資料 |
| `ro_city/src/renderer.cpp` `link()` | 編譯或連結失敗時直接丟例外，已建立的 shader 和 program 沒有刪除 | 丟例外之前先刪掉。每次失敗漏幾個小物件，不影響正常遊玩 |

## 7. 測試

`ro_frame_pace_test`、`ro_background_reader_test`、`ro_recent_cache_test`、`ro_doll_pictures_test`、`ro_map_cache_test`、`ro_chat_wrap_test`、`ro_supersample_test`、`ro_render_gaps_test`、`ro_ui_finish_test`、`ro_resource_usage_test`。
