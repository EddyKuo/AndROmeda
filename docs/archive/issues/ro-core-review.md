# `ro_core` 程式碼審查紀錄

- 審查日期：2026-12-05（增量更新至 `1f5cb9b`）
- 涵蓋範圍：`ro_core/include/ro/*.hpp`、`ro_core/src/*`、`ro_core/CMakeLists.txt`、`ro_core/tests/*`
- 相關既有紀錄：[2026-12-05 程式碼審查](code-review-2026-12-05.md)（已記錄之 `SIGPIPE` 與阻塞式連線問題於下方補充延伸細節）、[GND 坡面明暗斷層](terrain-flat-shading.md)

---

## Critical

### 1. [大致已修] `load_map_scene` 在 `legacy_pivot()` 拋出例外時留下過期／越界索引
- **2026-12-05 增量追蹤（`1f5cb9b`）**：已抽出 `load_model_asset()`，將 `legacy_pivot(model)` 移到 `entry->second = result.model_assets.size()` 之前（[ro_core/src/map_scene.cpp](../../../ro_core/src/map_scene.cpp#L80-L112)）。僅剩極端 OOM 殘留：第 108 行仍在第 109 行 `push_back` 前一格先賦值，對調 108–109 行即可完全收尾。
- **位置**：[ro_core/src/map_scene.cpp](../../../ro_core/src/map_scene.cpp#L97-L115)（`ro::load_map_scene`）
- **現象與原因**：
  `entry->second = result.model_assets.size();`（第 102 行）發生在 `legacy_pivot(model)`（第 103 行）與 `result.model_assets.push_back(...)`（第 104 行）之前。若 `legacy_pivot(model)` 拋出例外（例如頂點含非有限值觸發 `"Invalid model bounds"`、節點循環觸發 `"Cycle in RSM node hierarchy"` 或 OOM），`catch` 區塊雖會寫入 `result.failed_models`，卻未清回 `entry->second`。第 114 行接著把該無效索引塞入 `result.placement_assets`，後續重複出現的同一模型路徑也會沿用被污染的快取項目：
  1. 若之後沒有再載入其他模型，`placement_assets` 指向 `>= model_assets.size()` 的**越界索引**。
  2. 若之後有載入其他正常模型，該索引會靜默指向**錯誤的模型資產**。
- **建議修正**：先完成 `legacy_pivot(model)` 與 `result.model_assets.push_back(...)`，最後再寫入 `entry->second = result.model_assets.size() - 1;`。

### 2. `rasterize` 浮點轉整數 UB、`-x0`/`-y0` 有號溢位與無上限記憶體配置
- **位置**：[ro_core/src/sprite_raster.cpp](../../../ro_core/src/sprite_raster.cpp#L66-L101)（`ro::rasterize`）
- **現象與原因**：
  1. `DrawCommand::x`/`y` 為 `std::int64_t`，而 `layer.scale_x`/`scale_y` 來自未受信任的 `.act` 檔案（最大可達 `3.4e38f`）。`left`/`top`/`right`/`bottom` 超出 `[INT32_MIN, INT32_MAX]` 時，`static_cast<std::int32_t>(std::floor(...))` 與 `static_cast<unsigned>(std::ceil(...) - x0)` 屬 C++ 未定義行為（UB）。
  2. 即使未超出 `int32_t` 範圍，當 `x0 == INT32_MIN`（`-2147483648`）時，第 100–101 行的 `result.origin_x = -x0` 與 `-y0` 為有號整數溢位（UB）。
  3. 畫布寬高與總像素數 `std::size_t(width) * height` 完全無上限。單一異常 `.act` 縮放值（如 `scale_x = 1e5f`）或相距甚遠的兩個圖層即可觸發數 GB 記憶體配置（OOM 當機或 32 位元 `size_t` 溢位）與極長時間的 CPU 迴圈。
- **建議修正**：以 `double` 檢查邊界皆有限、確保 `x0`/`y0` 嚴格大於 `INT32_MIN` 且不大於 `INT32_MAX`，並設定畫布最大邊長與像素預算上限（超出時拋出例外）後再進行轉型與配置。

---

## High

### 3. `sprite_texture` 未檢查 `SpriteImage::pixels` 長度，可能發生堆積越界讀取
- **位置**：[ro_core/src/sprite_raster.cpp](../../../ro_core/src/sprite_raster.cpp#L11-L35)（`ro::sprite_texture`）
- **現象與原因**：`Sprite` 與 `SpriteImage` 為公開結構（[ro_core/include/ro/sprite.hpp](../../../ro_core/include/ro/sprite.hpp#L15-L25)）。`sprite_texture` 僅檢查 `index < images.size()`，未檢查 `source.width * source.height` 是否溢位，也未檢查 `source.pixels.size() >= count * (true_color ? 4 : 1)`。若外部呼叫端建構或改動過的 `SpriteImage` 緩衝區不足，第 20–25 行將直接越界讀取。
- **建議修正**：以 `std::uint64_t` 檢查乘積上限並驗證 `source.pixels.size()` 至少達 `count * (true_color ? 4 : 1)`，否則拋出 `std::invalid_argument`。

### 4. `AppearanceDb::Index::palette_contexts` 從未被寫入，調色盤 context 隔離失效
- **位置**：[ro_core/src/appearance.cpp](../../../ro_core/src/appearance.cpp#L105)、[L124-L137](../../../ro_core/src/appearance.cpp#L124-L137)、[L264-L268](../../../ro_core/src/appearance.cpp#L264-L268)（`AppearanceDb::from_json`、`AppearanceDb::resolve`）
- **現象與原因**：`parts` 迴圈（第 118 行）會把含 `context` 的項目寫入 `index->part_contexts`，但 `palettes` 迴圈（第 126–136 行）僅寫入 `palette_jobs`，完全沒寫入 `palette_contexts`。導致 `resolve()` 傳入 `lookup()` 時 `index_->palette_contexts` 永遠為空、`context_only` 永遠為 `false`，有專屬 context 調色盤的身體／髮型在查無編號時仍會靜默退回通用調色盤而套錯顏色。
- **建議修正**：若設計意圖為比照 `parts` 限制回退，應於第 132 行旁補上 `if (const auto context = std::get<3>(key)) index->palette_contexts.insert({slot, *context});`；若刻意允許永遠退回通用調色盤，則移除無用的 `palette_contexts` 成員並註明行為。

### 5. `body_palette` / `hair_palette` 缺檔會導致整個人物失敗或頭部整個消失
- **位置**：[ro_core/src/appearance.cpp](../../../ro_core/src/appearance.cpp#L259-L275)（`AppearanceDb::resolve`）
- **現象與原因**：讀取選用調色盤（第 264–268 行）與讀取部件 SPR/ACT 共用同一個 `try/catch`：
  1. 當身體 SPR/ACT 正常但 `body_palette` 查無映射或缺檔（例如自訂染髮／染衣 ID）時，第 273 行 `if (slot == DollSlot::body) throw;` 會直接中止整個人物解析。
  2. 當頭部 SPR/ACT 正常但 `hair_palette` 查無映射或缺檔時，會跳過第 270–271 行，將**整個頭部丟進 `skipped`**，角色變成無頭狀態而非沿用內建調色盤。
- **建議修正**：將第 264–268 行包在內層 `try/catch (const std::runtime_error&)`，調色盤載入失敗時保留 `art.sprite` 原本內建調色盤並記錄警告，仍正常掛載已成功的身體／頭部。

### 6. CP949 路徑轉碼存在整數縮窄越界讀取與忽略 Win32 回傳值問題
- **位置**：[ro_core/src/grf.cpp](../../../ro_core/src/grf.cpp#L92-L123)（`PathDecoder::try_utf8`，可由公開 API `ro::decode_legacy_path` 觸發）
- **現象與原因**：
  1. Windows 路徑第 97 行直接 `static_cast<int>(source.size())` 而未檢查上限；若 `source.size() > INT_MAX`（例如轉為 `-1`），`MultiByteToWideChar` 會把輸入視為以 NUL 結尾的字串而越界讀取 `std::string_view`。
  2. 第 102 行第二次 `MultiByteToWideChar` 與第 107 行第二次 `WideCharToMultiByte` 未檢查回傳值。
  3. POSIX 路徑第 111 行 `source.size() * 4` 在 32 位元平台或極大輸入下可能溢位；第 117 行僅判斷 `== std::size_t(-1)`，未檢查 `!= 0 || remaining != 0`（部分 `iconv` 實作遇到不可逆替換時會回傳正數而非 `-1`）。
- **建議修正**：Windows 檢查 `source.size() <= INT_MAX` 並核對兩次實際寫入回傳值；POSIX 檢查 `source.size() <= SIZE_MAX / 4` 並檢查 `iconv(...) != 0 || remaining != 0`。

### 7. RSW v2.6（build 162–185）回退機制可能靜默回傳位移錯亂的場景
- **位置**：[ro_core/src/rsw.cpp](../../../ro_core/src/rsw.cpp#L140-L168)（`parse`、`ro::read_rsw`）
- **現象與原因**：`read_rsw` 先嘗試 `parse(bytes, 186)`，只在拋出 `std::runtime_error` 時才針對 build 162–185 回退 `parse(bytes, 162)`。但 `parse()` 第 144 行會靜默忽略任何長度不等於 `65520`（`tree_nodes * node_bytes`）的尾端剩餘位元組。若某份 build 162–185 的 RSW 實際含有 1 byte `editor_flag`，且該模型剛好是最後（或唯一）一個物件，則 `parse(bytes, 186)` 讀完該物件後欄位全部錯位 1 byte 卻不會拋錯，剩餘 1 或 65521 bytes 被靜默略過，永遠不會觸發 `parse(bytes, 162)` 回退。
- **建議修正**：針對 `162 <= build < 186` 且含模型的檔案，判斷解析結束後剩餘長度是否正好為 `0` 或 `tree_nodes * node_bytes`；若殘留異常尾端位元組亦應嘗試 `parse(bytes, 162)` 並選取能乾淨收尾的結果。

### 8. POSIX `Connection::send` 未抑制 `SIGPIPE`、未處理 `EINTR`，且未對送出長度做分段
- **位置**：[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L95-L104)（`Connection::send`）
- **現象與原因**：延續 [code-review-2026-12-05.md](code-review-2026-12-05.md) 已提及的 `SIGPIPE` 問題，此外 `::send()` 在 POSIX 上未重試 `EINTR`，`int(packet.size() - sent)` 未以 `INT_MAX` 分段；且第 103 行在 `trace` 開啟時呼叫 `packet_id(packet)`，若 `packet.size() < 2`，會在**送出封包之後**才拋出 `ProtocolError`。
- **建議修正**：Linux 使用 `MSG_NOSIGNAL`、macOS/BSD 建立 socket 時設定 `SO_NOSIGPIPE`；POSIX 遇 `EINTR` 重試；單次送出長度上限 `INT_MAX`；`trace` 前先檢查 `packet.size() >= 2`。

### 9. 阻塞式 socket 搭配 `poll`/`WSAPoll` 破壞 `Connection::poll()` 不阻塞保證與 `receive()` 逾時保證
- **位置**：[ro_core/include/ro/net.hpp](../../../ro_core/include/ro/net.hpp#L53-L57)、[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L106-L122)、[L145-L155](../../../ro_core/src/net.cpp#L145-L155)
- **現象與原因**：socket 連線後維持阻塞模式。POSIX `poll(2)` 與 Winsock 皆可能出現偽喚醒（spurious readability，例如核心檢查 checksum 失敗後丟棄封包），此時 `::recv()` 會直接阻塞，違反 `Connection::poll()` 的 `never blocks` 契約並使 `ro_client` 主迴圈卡死，也會讓 `receive()`/`receive_raw()` 超出 `deadline`。此外 `poll_fd.revents`（如 `POLLNVAL`）未檢查。
- **建議修正**：`connect()` 後將 socket 設為非阻塞（Windows `ioctlsocket(FIONBIO)`／POSIX `O_NONBLOCK`），`fill()` 遇 `EAGAIN`/`EWOULDBLOCK`/`WSAEWOULDBLOCK` 視為尚無資料（回傳 `false`），並檢查 `POLLNVAL`。

### 10. `encode_buy` 與 `encode_sell` 的 16-bit 封包長度溢位截斷，會破壞 TCP 封包邊界
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L980-L998)（`encode_buy`、`encode_sell`）
- **現象與原因**：兩個函式均未檢查 `orders.size()` 上限便計算 `size` 並強轉 `std::uint16_t(size)`。當 `orders.size() >= 10923`（`encode_buy`）或 `>= 16384`（`encode_sell`）時，封包頭部的 2-byte 長度會 mod 65536 繞回，而實際緩衝區仍保留完整位元組，送出後直接使整個 TCP 串流封包對齊錯亂（rAthena 在 `size > 32768` 亦會強制斷線）。
- **建議修正**：在乘法前檢查 `orders.size() > (max_packet_size - 4) / entry_size`（如上限 32768 或 65535），超出即拋出 `ProtocolError`。

---

## Medium

### 11. `load_map_scene` 中 `placement.file` 的 CP949 解碼位於 `try/catch` 之外
- **位置**：[ro_core/src/map_scene.cpp](../../../ro_core/src/map_scene.cpp#L93-L98)
- **現象與原因**：`prefix_path("data/model/", placement.file)`（第 94 行）在每模型 `try/catch` 之外執行。若單一擺設檔名含無效 CP949 位元組，會直接拋例外中止整張地圖載入，違反檔案註解與 `map_scene.hpp` 承諾的「單一模型損壞不影響整張地圖」。
- **建議修正**：將 `prefix_path` 移入每模型 `try/catch` 內，失敗時記錄至 `failed_models` 並推入 `std::nullopt`。

### 12. `rasterize` 對每個圖層掃描整個聯集畫布（`O(N * W_total * H_total)`）
- **位置**：[ro_core/src/sprite_raster.cpp](../../../ro_core/src/sprite_raster.cpp#L78-L124)
- **現象與原因**：第一階段已算出每個圖層變換後的四角座標卻未保存個別包圍盒，第二階段對每一圖層都走訪整張聯集畫布的每一個像素。當單一特效圖層（如武器殘影）把畫布撐大時，所有小部件都會浪費大量 CPU 運算在自身區域外的像素。
- **建議修正**：在 `Placed` 記錄各圖層的 `min_x/max_x/min_y/max_y`，於畫布座標裁切後僅掃描該圖層實際覆蓋範圍。

### 13. `inverse_linear` 以 32-bit `float` 與固定 `1e-12f` 門檻求逆矩陣，可能誤判奇異或溢位成 `Inf`/`NaN`
- **位置**：[ro_core/src/rsm_pose.cpp](../../../ro_core/src/rsm_pose.cpp#L52-L61)（`inverse_linear`）
- **現象與原因**：小比例縮放（例如 `5e-5f`，`det = 1.25e-13f`）會被固定門檻 `1e-12f` 誤判為奇異而替換成單位矩陣；相反地，病態大矩陣在 `|det| >= 1e-12f` 時仍可能在伴隨矩陣除法溢位為 `Inf`/`NaN`，污染整個子節點樹。
- **建議修正**：改用 `double` 計算行列式與餘因子，最後檢查輸出 9 個 `float` 皆為有限值，否則回退 `identity`。

### 14. `sample_rsm` 未驗證節點變換與關鍵影格有限性，`NaN`/`Inf` 會靜默傳播
- **位置**：[ro_core/src/rsm_pose.cpp](../../../ro_core/src/rsm_pose.cpp#L163-L250)（`ro::sample_rsm`）
- **現象與原因**：雖然開頭有檢查 `time` 有限，且四元數 `normalize()` 會過濾非有限旋轉，但 `node.basis`、`offset`、`position`、`scale`、位移／縮放／UV 關鍵影格均未檢查有限性，導致損壞 RSM 的 `NaN`/`Inf` 靜默進入 `poses[i].matrix` 與 `poses[i].uv`。
- **建議修正**：於輸出前檢查每個 `poses[i].matrix` 與 `uv[j].value` 是否皆為有限值（或於輸入階段即驗證），不符時拋出 `std::runtime_error`。

### 15. `build_rsm_mesh` 平滑法線累加會發生 `float` 溢位／下溢，且略過 smoothing group `0`
- **位置**：[ro_core/src/rsm_mesh.cpp](../../../ro_core/src/rsm_mesh.cpp#L22-L34)、[L40-L44](../../../ro_core/src/rsm_mesh.cpp#L40-L44)、[L55-L66](../../../ro_core/src/rsm_mesh.cpp#L55-L66)、[L82-L86](../../../ro_core/src/rsm_mesh.cpp#L82-L86)
- **現象與原因**：
  1. `cross()` 與 `normal_sums` 以 32-bit `float` 累加未正規化的面積加權法線，大三角形相加可能溢位成 `Inf` 而誤拋 `"Invalid RSM normal"`，極小三角形則可能下溢為 `0`。
  2. `smoothing_group()` 以 `0` 表示「無平滑群組資料」，第 62、83 行跳過 `group == 0`。但在 RO RSM 1.2+（見 `upstream/roBrowserLegacy/src/Loaders/Model.js:589-606`）群組編號從 `0` 開始，會導致所有屬於群組 0 的面失去平滑著色。若 `face.smoothing.size() == 2`，`smoothing[1]` 也會被靜默忽略。
- **建議修正**：法線外積與累加改用 `std::array<double, 3>`；`smoothing_group()` 改回傳 `std::optional<std::int32_t>` 區分缺欄位與群組 `0`。

### 16. `AppearanceDb::from_json` 允許 `parts` 含無法查到的 `job` 欄位、`max_level` 靜默繞回、未檢查重複 `jobs` ID
- **位置**：[ro_core/src/appearance.cpp](../../../ro_core/src/appearance.cpp#L116-L123)、[L160](../../../ro_core/src/appearance.cpp#L160)、[L169-L176](../../../ro_core/src/appearance.cpp#L169-L176)
- **現象與原因**：
  1. `parts` 接受帶 `"job"` 的條目，但 `has_part()` 與 `resolve()` 查詢 `parts` 時一律傳 `job = std::nullopt`，該條目永遠無法命中，卻會繞過重複檢查並影響 `highest_id()`。
  2. `entry.value("max_level", 0u)` 未經 `id_of()` 驗證，負數（如 `-1`）會靜默繞回成 `4294967295u`。
  3. `jobs` 陣列未檢查重複的 `id`（與 `items`、`skills`、`actors` 不一致）。
- **建議修正**：在 `parts` 迴圈拒絕 `std::get<4>(key).has_value()`；`max_level` 改用 `id_of()`；對 `jobs` 檢查重複 `id`。

### 17. BMP `BI_BITFIELDS` 通道展開在 25–32 bit 遮罩下發生 32-bit 無號溢位
- **位置**：[ro_core/src/texture.cpp](../../../ro_core/src/texture.cpp#L37-L43)（`channel`）
- **現象與原因**：`((value & mask) >> shift) * 255u / maximum` 以 32-bit `unsigned` 運算，當連續遮罩寬度達 25–32 bits（例如 `0xffffffffu` 或 `0x01ffffffu`）時，乘以 `255u` 會溢位繞回，將滿亮度像素錯算成 `0` 或 `127`。此外 `channel()` 在每像素內重複計算 `countr_zero` 與遮罩驗證 4 次。
- **建議修正**：在像素迴圈外預先驗證並快取 `{shift, maximum}`，展開運算改用 `std::uint64_t`。

### 18. `read_bmp` 對 `40 < header < 52` 的 `BI_BITFIELDS` 標頭遮罩邊界檢查不完整
- **位置**：[ro_core/src/texture.cpp](../../../ro_core/src/texture.cpp#L61)、[L79-L85](../../../ro_core/src/texture.cpp#L79-L85)
- **現象與原因**：當 `bitfields` 為真且 `40 < header < 52`（如 `header = 44, pixel_offset = 58`）時，`(header == 40 ? 12 : 0)` 為 `0`，檢查通過但第 80 行實際讀取 `[54, 66)`，誤把像素資料當作色版遮罩。
- **建議修正**：在讀取遮罩前明確檢查 `(header >= 56 ? 70u : 66u) <= pixel_offset`（或規定 `BI_BITFIELDS` 僅接受 `header == 40 || header >= 52`）。

### 19. `GatMap::find_path_rathena` 每次皆配置整張地圖陣列且無距離／邊界剪枝
- **位置**：[ro_core/src/gat.cpp](../../../ro_core/src/gat.cpp#L165-L229)、[ro_core/include/ro/gat.hpp](../../../ro_core/include/ro/gat.hpp#L48-L49)
- **現象與原因**：`find_path_rathena` 直到抵達終點後（第 203 行）才檢查 `path.size() > 32`。對於 Chebyshev 距離超過 32 格的目標仍會配置三個 `width_ * height_` 陣列（400×400 地圖約 2.7 MB）並跑完整張地圖 A* 後才丟棄；且因曼哈頓啟發式不可採納加上重新開啟已關閉節點（第 224 行），遇障礙時會擴張整個連通區域。另 `gat.hpp` 註解稱任一端點不可走回傳空，但 `rathena` 規則刻意不檢起點（僅於 `gat.cpp:162` 說明）。
- **建議修正**：入口先拒絕 `max(|dx|, |dy|) > 32`；狀態表與搜尋限制在起點周圍 `65×65` 區域內並剪枝 `cost > 32 * 14`；同步更新 `gat.hpp` 註解。

### 20. POSIX `decode_legacy_path` 每次呼叫皆 `iconv_open`/`iconv_close`
- **位置**：[ro_core/src/grf.cpp](../../../ro_core/src/grf.cpp#L68-L81)、[L127](../../../ro_core/src/grf.cpp#L127)、[L165-L168](../../../ro_core/src/grf.cpp#L165-L168)
- **現象與原因**：POSIX 建構 `PathDecoder` 時無條件呼叫 `iconv_open("UTF-8", "CP949")`，即使輸入是純 ASCII 且根本不會用到 `converter_`。載入整張地圖時數百上千個貼圖／模型路徑會反覆開關 iconv，且在缺少 CP949 gconv 模組的精簡 Linux 環境下連純 ASCII 路徑也會失敗。
- **建議修正**：於純 ASCII 快速路徑之後再延遲開啟 `iconv`，或在 `decode_legacy_path` 使用 `thread_local PathDecoder`。

### 21. `Vfs::Directory` 吞掉非缺檔的 `canonical()` 錯誤，且與 `mount_directory` 存在同時刪檔 TOCTOU
- **位置**：[ro_core/src/grf.cpp](../../../ro_core/src/grf.cpp#L328-L339)、[L359-L362](../../../ro_core/src/grf.cpp#L359-L362)
- **現象與原因**：
  1. `Directory::read()` 第 331 行將任何 `canonical()` 錯誤（含 `EACCES`、`ELOOP`、`EIO`）都當成缺檔而靜默退回低優先順序來源。
  2. 若檔案在 `canonical()` 與 `is_regular_file()` 之間被刪除，反而會丟出 `"outside mounted root or not a regular file"`。
  3. `mount_directory()` 傳入 `skip_permission_denied`，但第 361 行呼叫無 `error_code` 的 `file.symlink_status()`，遇到權限錯誤或同時移除仍會拋例外中斷掛載。
- **建議修正**：`Directory::read()` 僅在 `missing == std::errc::no_such_file_or_directory` 時回傳 `std::nullopt` 並改用 `is_regular_file(file, ec)`；`mount_directory()` 改用 `file.symlink_status(ec)`。

### 22. `Connection::fill` 在 POSIX 未處理 `EINTR`，且 `receive` / `receive_raw` 逾時計算有溢位與次毫秒截斷問題
- **位置**：[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L106-L122)、[L132-L133](../../../ro_core/src/net.cpp#L132-L133)、[L140-L141](../../../ro_core/src/net.cpp#L140-L141)
- **現象與原因**：
  1. POSIX 收到訊號使 `::poll()` 或 `::recv()` 回傳 `-1`/`EINTR` 時直接拋 `NetError` 中斷正常連線。
  2. `int(left)` 將 64-bit 毫秒數直接截斷成 `int`，若呼叫端傳入遠期 deadline（超過 `INT_MAX` ms，如 `time_point::max()`）會溢位成負數而被 `poll`/`WSAPoll` 視為**無限阻塞**。
  3. 剩餘時間介於 `(0, 1ms)` 時 `duration_cast<milliseconds>` 截成 `0`，直接逾時而未嘗試 `fill(0)`。
- **建議修正**：POSIX 針對 `EINTR` 重試（以剩餘 deadline 重算逾時）；使用 `std::chrono::ceil<milliseconds>` 並以 `INT_MAX` 夾限。

### 23. `select_character` 兩個等待迴圈未共用總 deadline，且帳號 ID 回音解碼假設主機端序
- **位置**：[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L177-L190)、[L205-L207](../../../ro_core/src/net.cpp#L205-L207)、[L252-L263](../../../ro_core/src/net.cpp#L252-L263)
- **現象與原因**：
  1. 登入回應（第 177–190 行）與分流回覆（第 252–263 行）每次迴圈皆重新呼叫 `in(10)`，若伺服器持續送出其他忽略封包則永不逾時。
  2. 第 206 行以 `std::memcpy(&echoed, echo->data(), 4)` 直接讀取主機端序 `uint32_t`，在大端序主機上必定比對失敗（與 `protocol.cpp` 明確以小端解碼的做法不一致）。
- **建議修正**：兩處迴圈皆將 `const auto deadline = in(10);` 提到迴圈外；回音改以明確的 little-endian 位元組組合解碼。

### 24. `Connection::Connection` 未嘗試 `ai_next` 備援位址、限死 IPv4 且未設 `TCP_NODELAY`
- **位置**：[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L64-L81)
- **現象與原因**：只嘗試 `getaddrinfo` 回傳的第一個節點、寫死 `AF_INET`（不支援 IPv6）、未設定 `TCP_NODELAY`（RO 小封包 2–23 bytes 易觸發 Nagle + delayed-ACK 的 40–200ms 延遲，且 `net.hpp:49-50` 特別提到封包合併問題），POSIX `::connect()` 亦未處理 `EINTR`。
- **建議修正**：改用 `AF_UNSPEC` 並走訪 `ai_next`；連線後設定 `TCP_NODELAY`。

### 25. `encode_whisper` 訊息上限 255 + NUL 會被 rAthena（`PACKETVER >= 20151001`）丟棄，且 UTF-8 截斷可能切破字元
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L709-L726)、[L1015-L1022](../../../ro_core/src/protocol.cpp#L1015-L1022)（`encode_chat`、`encode_whisper`、`encode_input_text`）
- **現象與原因**：rAthena 在 `PACKETVER >= 20151001`（`upstream/rathena/src/map/clif.cpp:10525-10538`）把聊天／密語視為不帶 NUL 的 payload，進函式後執行 `messageLength += 1` 並拒絕 `> 255`。`encode_whisper` 允許 255 bytes 內文再加 1 byte NUL，導致 254–255 bytes 的密語被 rAthena 靜默丟棄。另外直接 `substr(0, 255)` / `resize(255)` 可能切在多位元組 UTF-8 字元中間，送出非法 UTF-8。
- **建議修正**：配合 `PACKETVER >= 20151001` 省略尾端 NUL 或將內文上限縮至 253 bytes；截斷前退回 UTF-8 續接位元組 `(b & 0xc0) == 0x80`。

### 26. 多個變長封包解碼器靜默接受截斷封包，`decode_skill_list` 另有 `size_t` 下溢
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L212-L220)（`decode_login_accepted`）、[L242-L267](../../../ro_core/src/protocol.cpp#L242-L267)（`decode_character_list`）、[L619-L626](../../../ro_core/src/protocol.cpp#L619-L626)（`decode_skill_list`）、[L859-L876](../../../ro_core/src/protocol.cpp#L859-L876)（`decode_party_list`）、[L960-L978](../../../ro_core/src/protocol.cpp#L960-L978)（`decode_buy_list`/`decode_sell_list`）
- **現象與原因**：
  1. `decode_skill_list` 在 `u16(p, 2) < 4` 時，`length - 4` 發生無號整數下溢（僅因巧合不整除 37 才拋錯）。
  2. 上述六個函式皆以 `std::min<std::size_t>(u16(p, 2), p.size())` 靜默截短封包，當 `p.size() < u16(p, 2)` 或尾端有不完整條目時未拋出 `ProtocolError`（對比 `decode_inventory_list` 有完整檢查）。
- **建議修正**：統一比照 `decode_inventory_list`，檢查 `length >= header_size && length <= p.size() && (length - header_size) % entry_size == 0`。

### 27. `PacketLengths::load_text` 會解析註解行、`0x` 搜尋起點錯誤，且十進位累加有有號溢位 UB
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L70-L111)
- **現象與原因**：未先剝除 `//` 或 `/* ... */` 註解，註解掉的 `// length_list[0x0064] = 55;` 會被當作有效規則覆寫長度表；`line.find("0x")` 從行首搜起而非從關鍵字位置往後搜；`length = length * 10 + (line[at] - '0')` 遇到大數會觸發有號溢位 UB。
- **建議修正**：先去註解、從 `length_list[` / `packetLen(` 之後搜尋 `0x`/`0X`，並改用 `std::from_chars` 解析長度。

### 28. `valid_utf8` 未拒絕非法 UTF-8（overlong、surrogates、`> U+10FFFF`），影響 Big5/CP949 偵測
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L507-L532)（`valid_utf8`、`display_name`）
- **現象與原因**：僅檢查前導位元與續接位元前綴，未擋掉 `0xC0..0xC1`、`0xE0 0x80..0x9F`、`0xED 0xA0..0xBF`、`0xF0 0x80..0x8F`、`0xF4 0x90..` 等 RFC 3629 非法序列。許多 2-byte Big5/CP949 字元剛好落入 `0xC0..0xC1` 配 `0x80..0xBF`，會被誤判為合法 UTF-8 而原樣傳給 UI。
- **建議修正**：依 RFC 3629 完整驗證每個多位元組序列的位元組範圍。

### 29. 測試套件缺陷與覆蓋缺口（`net.cpp` 0% 覆蓋、多處未先檢查長度即索引、暫存檔清理與碰撞）
- **位置**：
  - [ro_core/CMakeLists.txt](../../../ro_core/CMakeLists.txt#L25-L66)（無 `ro_net` 測試目標）
  - [ro_core/tests/protocol_test.cpp](../../../ro_core/tests/protocol_test.cpp#L99-L104)（先讀 `chars[0]` 後才 `require(chars.size() == 1)`，且未測 `add_known_lengths` 與多數解碼錯誤路徑）
  - [ro_core/tests/sprite_raster_test.cpp](../../../ro_core/tests/sprite_raster_test.cpp#L11-L17)、[L36-L41](../../../ro_core/tests/sprite_raster_test.cpp#L36-L41)、[L60-L78](../../../ro_core/tests/sprite_raster_test.cpp#L60-L78)（非致命 `require()` 失敗後仍繼續越界索引 `pixels[]`）
  - [ro_core/tests/appearance_test.cpp](../../../ro_core/tests/appearance_test.cpp#L236-L244)、[ro_core/tests/grf_cipher_test.cpp](../../../ro_core/tests/grf_cipher_test.cpp#L194-L203)、[ro_core/tests/grf_test.cpp](../../../ro_core/tests/grf_test.cpp#L38-L40)、[ro_core/tests/map_scene_test.cpp](../../../ro_core/tests/map_scene_test.cpp#L42-L44)（`catch (...)` 內呼叫會拋例外的 `remove_all` 可能蓋掉真正失敗訊息；僅用 `steady_clock` 命名暫存目錄在 `ctest -j` 下可能碰撞）
- **建議修正**：新增本機 loopback mock server 的 `ro_net_test`；補齊 `protocol_test` 的 `add_known_lengths` 與截斷封包測試；所有測試在索引前先檢查容器大小並以 `std::error_code` 版本執行 RAII 暫存目錄清理（目錄名加 PID／亂數）。

---

## Low

### 30. `rsm.cpp` 未驗證 RSM 2.3 UV track 的 `material` 索引，且 `version < 16` 未檢查剩餘位元組即讀 `legacy_translations`
- **位置**：[ro_core/src/rsm.cpp](../../../ro_core/src/rsm.cpp#L133-L142)、[L180](../../../ro_core/src/rsm.cpp#L180)
- **建議修正**：驗證 `material` 非負且在有效材質索引範圍內；第 180 行改為 `if (version < 16 && reader.remaining() >= 4)`。

### 31. `Vfs::read` 透過 `GrfArchive::read` 查詢時對同一路徑重複正規化與配置字串
- **位置**：[ro_core/src/grf.cpp](../../../ro_core/src/grf.cpp#L297-L298)、[L391-L400](../../../ro_core/src/grf.cpp#L391-L400)
- **建議修正**：提供接受已正規化鍵值的內部方法（或透明雜湊 `std::string_view` 查詢）供 `Vfs::read` 呼叫。

### 32. `axis_angle` 在次正規軸向量下 `sin / length` 溢位成 `Inf`／`NaN`
- **位置**：[ro_core/src/rsm_pose.cpp](../../../ro_core/src/rsm_pose.cpp#L97-L102)
- **建議修正**：先確認 `std::isfinite(angle)`，並先計算 `axis[i] / length` 再乘以 `std::sin(angle * 0.5f)`。

### 33. `sibling_path` 無條件覆寫檔名最後 4 字元
- **位置**：[ro_core/src/map_scene.cpp](../../../ro_core/src/map_scene.cpp#L29-L34)
- **建議修正**：尋找最後一個路徑分隔符之後的 `.`，找到才取代副檔名，否則附加 `extension`。

### 34. `read_spr` 解碼預算在 32-bit `size_t` 下可能溢位
- **位置**：[ro_core/src/sprite.cpp](../../../ro_core/src/sprite.cpp#L87-L92)
- **建議修正**：改以 `std::uint64_t` 計算 `pixel_budget` 與 `decoded`。

### 35. `compose_character` 頭飾去重未判斷優先欄位是否真有可繪製影格
- **位置**：[ro_core/src/paperdoll.cpp](../../../ro_core/src/paperdoll.cpp#L29-L32)、[L104-L109](../../../ro_core/src/paperdoll.cpp#L104-L109)
- **建議修正**：`accessory()` 在 `!action_at(at(layers, slot), index)` 時回傳 `0`，避免空白欄位把有效頭飾隱藏掉。

### 36. `connect_map` 未處理 `CHARACTER_INFO::sex == 99`，且 `load_packet_lengths` 未檢查 POSIX 讀取目錄失敗
- **位置**：[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L271-L272)、[L285-L295](../../../ro_core/src/net.cpp#L285-L295)
- **建議修正**：`sex > 1` 時改用 `ticket.login.sex`；`load_packet_lengths` 讀檔後檢查 `file.bad()` 或先確認 `is_regular_file`。

### 37. `decode_table_message` 未驗證 `packet_id(p) == zc_msg`、`PacketReader` 等介面允許綁定暫時右值 `PacketLengths`
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L750-L757)、[ro_core/include/ro/protocol.hpp](../../../ro_core/include/ro/protocol.hpp#L210)、[ro_core/include/ro/net.hpp](../../../ro_core/include/ro/net.hpp#L44)
- **建議修正**：非 `zc_msg_color` 分支明確檢查 `packet_id(p) == zc_msg`；為 `PacketReader` / `Connection` / `connect_map` 加上 `const PacketLengths&& = delete` 防止懸空指標。

### 38. 部分測試檔 `main()` 未包 `try/catch` 且直接索引空向量
- **位置**：[ro_core/tests/paperdoll_test.cpp](../../../ro_core/tests/paperdoll_test.cpp#L10)、[ro_core/tests/rsm_pose_test.cpp](../../../ro_core/tests/rsm_pose_test.cpp#L42-L86)、[ro_core/tests/sprite_test.cpp](../../../ro_core/tests/sprite_test.cpp#L97)
- **建議修正**：以 `try/catch` 印出錯誤並回傳 `1`，索引前先驗證容器大小與 `optional::has_value()`。

---

## 2026-12-05 增量審查（`fe392b3` → `1f5cb9b`）

針對 `fe392b3` 之後新增的 `char_manage`、`char_select`、`mp3_table`、`pincode` 及 `appearance`、`map_scene`、`net`、`protocol`、`tests` 異動審查結果如下。

### 既有項目狀態更新
- **#1（`map_scene.cpp`）**：**大致已修**（見上方註記）。
- **#23（`select_character` deadline 與端序）**：**部分已修**——[ro_core/src/net.cpp](../../../ro_core/src/net.cpp#L187-L204) 的選角等待迴圈已改為共用單一 `deadline`；但移至 `ro::net::login()`（[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L159-L165)）的登入迴圈仍每輪重設 `in(10)`，且移至 `CharSession::enter()`（[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L228-L230)）的帳號 ID 回音仍使用主機端序 `std::memcpy`。
- **其餘既有項目**（#4、#5、#8–#11、#16、#22、#24–#29、#33、#36、#37）：**尚未修復**；另 [ro_core/tests/protocol_test.cpp](../../../ro_core/tests/protocol_test.cpp#L417-L419) 新增了一處先讀 `gear.items[0]` 後才檢查 `gear.items.size() == 1` 的索引順序問題。

### 新增 High

#### 39. `decode_inventory_list` 未將 `option_count` 夾限至 `InventoryItem::options` 大小（5），有越界讀取風險
- **位置**：[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L488-L498)（`read_options`）、[L565](../../../ro_core/src/protocol.cpp#L565)（`decode_inventory_list`）
- **現象與原因**：`InventoryItem::options` 為固定 5 格的 `std::array<Option, 5>`（[ro_core/include/ro/protocol.hpp](../../../ro_core/include/ro/protocol.hpp#L1540)）。`decode_inventory_list` 直接把網路封包中的 `p[at + 39]`（0–255）傳入 `read_options()` 並原樣寫入 `item.option_count`，未夾限於 `item.options.size()`，任何依 `0 .. option_count - 1` 遍歷的呼叫端都會越界讀取。
- **建議修正**：在 `read_options()` 夾限為 `std::min<int>(count, int(item.options.size()))`。

#### 40. `CharSession` 所有操作方法在斷線或未呼叫 `enter()` 時會空指標解參考當機
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L336-L360)（`make_char`、`reserve_delete`、`delete_now`、`cancel_delete`、`select`、`rename`、`move_slot`）
- **現象與原因**：`connection_` 預設為 `nullptr`，且 `CharSession::poll()` 遇 `NetError` 時會重置為 `nullptr`（第 464 行）。`poll()` 有檢查 `if (!connection_)`，但上述 7 個請求方法皆無條件解參考 `connection_->send(...)`。
- **建議修正**：新增 `require_connection()` 檢查 `if (!connection_) throw NetError("char: not connected");` 並套用於全部 7 個方法。

### 新增 Medium

#### 41. `encode_make_char`、`encode_delete_now`、`encode_rename` 對空 `std::string_view` 呼叫 `std::memcpy(dst, nullptr, 0)`（UB）
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L84)、[L100](../../../ro_core/src/char_select.cpp#L100)、[ro_core/src/char_manage.cpp](../../../ro_core/src/char_manage.cpp#L50)
- **現象與原因**：尤其 `encode_delete_now` 明確允許傳入空的 `birthdate`（預設建構 `std::string_view{}` 的 `data() == nullptr`），對 `std::memcpy` 傳入 `nullptr` 即使長度為 0 在 C/C++ 仍屬 UB。
- **建議修正**：加上 `if (!s.empty())` 防護或改用 `std::copy`。

#### 42. `CharSession::enter` 的 PIN 過期重試狀態機送錯封包，且取消時會重複跳出兩次輸入提示
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L273-L305)
- **現象與原因**：
  1. 收到 `PincodeStep::expired`（3）後送出 `CH_EDIT_SECOND_PASSWD` 並覆寫 `pin = new_pin`。若舊 PIN 打錯伺服器回 `wrong`（8），下一輪卻改送 `encode_pincode_check`（`0x08b8`）而非重送 `encode_pincode_change`（`0x08be`）；若新 PIN 不合規回 `illegal`（5），則改送 `encode_pincode_set`（`0x08ba`）。
  2. 第 292 行使用者取消第一次輸入回傳空字串後，第 293 行仍會再呼叫一次 `want_pin` 問新 PIN 才在第 295 行中止。
- **建議修正**：以 `bool changing_pin` 追蹤過期改密流程，重試 `wrong`/`illegal` 時續用 `encode_pincode_change`；第 292 行取得空字串即提前中止。

#### 43. `ProtocolError` 逃逸出 `login()`、`CharSession::enter()` 與 `CharSession::poll()`，且 `enter()` 失敗會遺留半開連線
- **位置**：[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L157-L182)、[L221-L325](../../../ro_core/src/char_select.cpp#L221-L325)、[L463-L468](../../../ro_core/src/char_select.cpp#L463-L468)
- **現象與原因**：`ProtocolError` 非 `NetError` 子類；`login()` 的 `send()` 在 `try` 外且只攔 `NetError`；`enter()` 失敗拋例外前未 `connection_.reset()`；`poll()` 只攔 `NetError`，遇 `ProtocolError` 不會斷開 `connection_` 導致下次 `poll()` 持續重拋。
- **建議修正**：統一捕捉 `ProtocolError` 與 `NetError`，在 `enter()` 失敗與 `poll()` 錯誤時呼叫 `connection_.reset()`。

### 新增 Low

#### 44. `CharSession` 建構子允許綁定暫時右值 `PacketLengths`、`decode_delete_answer` 截斷 `0x0828` 未報錯、新封包未登錄 `add_known_lengths()`
- **位置**：[ro_core/include/ro/char_select.hpp](../../../ro_core/include/ro/char_select.hpp#L129-L130)、[ro_core/src/char_select.cpp](../../../ro_core/src/char_select.cpp#L112-L117)、[ro_core/src/protocol.cpp](../../../ro_core/src/protocol.cpp#L120-L200)
- **建議修正**：為 `CharSession` 刪除右值 `PacketLengths&&` 重載；`hc_delete_char3_reserved` 強制檢查長度 14；將 `0x0a39`、`0x0b6f`、`0x006e`、`0x0827`–`0x082c`、`0x0b72`、`0x09a1`、`0x08fc`、`0x08fd`、`0x08d4`、`0x0b70`、`0x08b8`、`0x08ba`、`0x08be`、`0x08c5` 補入 `add_known_lengths()`。
