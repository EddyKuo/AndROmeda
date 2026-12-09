# HD 材質包

> 2026-12-09 開始，分支 `feat/grf-pack`。之後又修了四項（材質包預設關、換地圖時的記憶體、調色盤不足的 BMP、沒有 MSAA 時的 mipmap 門檻），再處理細線變細和地面水彩感兩項（鏤空邊緣補暗邊 `--rim`、地面改用 DAT2 模型 `--model-ground`，包重做一次），見 [報告的修正紀錄](hd-texture-pack-report.md#11-修正紀錄)。三個步驟都做完了：GRF 寫入、client 載入、普隆德拉 AI 放大試做。第三步找到的四個問題（欄杆變淡、載入時間、每張地圖的顯示卡記憶體、移動時閃爍）也處理了，見 [第三步的修正](#第三步的修正)。之後做了全部地圖的包（10,942 張材質，2.19 GB，約 43 分鐘）並抽查 8 張高低差大的地圖，見 [全部地圖建置與抽查報告](hd-texture-pack-report.md)。
>
> 2026-12-09 再補：設定視窗的「HD 材質」開關改成馬上套用到目前的地圖，不用等換地圖（分支 `feat/hd-toggle`），見 [設定視窗即時切換](#設定視窗即時切換2026-12-09)。

把 twRO 的材質用 AI 放大後，另外打包成 GRF 放進 `assets/hd/`，讓 client 讀地圖材質時先找它，原本的 `data.grf` 不動。分三步做。

## 授權與檔案去向

`hd.grf` 和放大後的圖都是從 Gravity 的素材（`assets/twro/*.grf`）衍生出來的，只能放在本機：

- 不進 Git，不放進 `dist/` 的發布包，不上傳、不分享。
- 工作資料夾放在 repo 外，或放在 Git 已忽略的 `assets/` 底下（`git check-ignore -v assets/hd/x.grf` 回報 `.gitignore:2:/assets/`）。
- 進 Git 的只有工具、程式碼和這份說明。

## 三個步驟

| 步驟 | 內容 | 狀態 |
| --- | --- | --- |
| 1 | `ro_core` 加 GRF 寫入，`ro_grf_tool` 加 `pack` | 完成（2026-12-09） |
| 2 | client 載入順序、開關、WebP 解碼 | 完成（2026-12-09） |
| 3 | 先拿普隆德拉試做：放大地面與建築材質，打包、進遊戲比對 | 完成（2026-12-09） |

### 第一步：GRF 寫入（完成）

- `ro_core/include/ro/grf_writer.hpp`、`ro_core/src/grf_writer.cpp`：`ro::GrfWriter` 寫出 0x200 或 0x300（預設）的 GRF。每個檔案都是一般 zlib 串流（旗標 1，不加 DES），邊讀邊寫進磁碟，記憶體裡只留檔案表。
- `tools/src/grf_tool.cpp`：新增 `pack` 子命令，用法見 [工具使用說明 §6.1](../guides/12-tools-usage.md#61-pack打包成-grf)。
- 既有的讀取程式（`ro_core/src/grf.cpp`）沒有改。

格式怎麼定的，依據如下。各欄位的詳細出處寫在 `ro_core/src/grf_writer.cpp` 開頭的註解。

| 項目 | 寫法 | 依據 |
| --- | --- | --- |
| 0x300 標頭開頭 | `Event Horizon\0c\0` | twRO 的 `assets/twro/data.grf`（0x300）開頭就是這 16 個位元組；`upstream/rustnarok-client/src/grf.rs` 測試用的 0x300 檔也這樣寫。`ro_core/src/grf.cpp` 兩種開頭都接受 |
| 0x200 標頭開頭 | `Master of Magic\0` | `upstream/rathena/src/common/grfio.cpp`、`upstream/korangar/ragnarok-formats/src/archive.rs` |
| key（第 16–29 位元組） | `01 02 … 0E` | `assets/twro/` 的 `data.grf`、`data0.grf`、`event.grf` 都是這組 |
| 檔案數 | 0x200：檔案數＋7，seed 寫 0；0x300：檔案數本身 | `grfio.cpp` 對 0x200 用「count − 7」；`grf.cpp` 對 0x200 減 seed＋7、0x300 不減；`data.grf` 的欄位是 156800，表內正好 156800 筆 |
| 0x300 檔案表 | 表前先放一個 0 的 u32，再放壓縮後大小、原始大小 | `grf.cpp` 讀表時位移加 50（46＋4）；`rustnarok-client/src/grf.rs` 的 `table_pad`；`data.grf` 那 4 個位元組是 0 |
| 每筆紀錄 | 檔名＋NUL、壓縮大小、對齊大小、原始大小、旗標、位移（0x200 為 u32，0x300 為 u64） | `upstream/ragnarokresearchlab.github.io/docs/file-formats/GRF.md`（0x200）；`grf.cpp`（0x300 每筆 21 位元組） |
| 對齊大小 | 等於壓縮大小 | `data.grf` 裡旗標為 1 的 40448 筆全是如此 |
| 檔名編碼 | CP949 位元組，分隔字元 `\` | `grf.cpp` 用 CP949 解碼；`data.grf` 的檔名都用 `\` |

另外兩個決定：

- 檔名大小寫照原樣存。`data.grf` 的檔名其實全是小寫，但 `grf.cpp` 查檔前會轉小寫，所以存哪種都查得到。從 `extract` 解出來的資料夾檔名本來就是小寫。
- 0x200 的位移是 32 位元，資料超過 4 GiB 時寫入會停下並要求改用 0x300。判斷寫在 `ro::grf_offsets_fit()`，單元測試直接測這個函式，不必真的寫 4 GB。

驗證：

| 項目 | 結果 |
| --- | --- |
| 單元測試 `ro_core/tests/grf_writer_test.cpp`（ctest `ro_grf_writer`） | 通過。0x200／0x300 × level 0、6、9：空檔、二進位、300 個小檔、3 MiB 檔、韓文路徑，讀回後清單、大小、位元組都一致；另測重複路徑、空 GRF、輸出已存在、沒呼叫 `finish()`、CP949 無法表示的字，以及 0x200 的位移上限 |
| 全部 ctest | 83／83 通過 |
| `--list-modules --check`、`--list-handlers --check` | 16 個模組、180 個封包處理都通過，沒有變動 |

實際資料來回測試：從 `assets/twro/data.grf` 隨機挑 200 個檔案（150 個在 `data/texture/` 底下，199 個路徑含韓文），用 `extract` 解出，再 `pack`、`info`、`list`、`verify`，逐一解出後跟原檔比對。

| 版本 | level | 檔案 | 原始位元組 | GRF 大小 | 打包時間 | 位元組一致 |
| --- | --- | --- | --- | --- | --- | --- |
| 0x300 | 6 | 200 | 14,196,964 | 4,014,894 | 0.55 s | 200／200 |
| 0x200 | 0 | 200 | 14,196,964 | 14,204,569 | 0.11 s | 200／200 |
| 0x300 | 9 | 200 | 14,196,964 | 3,984,668 | 0.77 s | 200／200 |

另外直接解析檔案表比對：打包後 200 個檔名的 CP949 位元組，在 `data.grf` 的表裡都找得到一模一樣的。

client 也試過：用一支暫存的 Python 腳本（沒進 repo）產生普隆德拉 GND 用到的 12 張地面材質（全綠的 256×256 BMP，路徑是 `data/texture/필드바닥/…` 這類韓文路徑），打包成 0x300 GRF，執行 `ro_client --map prontera --screenshot … data0.grf event.grf data.grf hd.grf` 把它掛在最後。截圖裡地面全部變綠，代表 client 讀得到這個 GRF，而且它會蓋過 `data.grf`。沒有改 client。測試用的 GRF 和截圖都留在暫存資料夾，沒有進 repo。

### 第二步：client 載入（完成）

#### 放哪裡、怎麼掛

材質包放在 `assets/hd/*.grf`，和 `assets/twro/` 並排。client 跟找 `assets/twro` 一樣，依序在程式所在資料夾、往上三層和工作目錄找，取第一個裡面有 `*.grf` 的 `assets/hd/`（`ro_client/src/app/client_options.cpp` `discover()`）。`--hd-pack-dir DIR` 可以改指定別的資料夾。

沒有沿用「把 `hd*.grf` 丟進 `assets/twro/`」的做法，原因有三個：

- `assets/twro/` 只放官方檔案，HD 包是本機自己做的衍生物，分開放比較不會混在一起或被當成官方資料複製出去。
- 舊版 client 和其他工具（`ro_studio` 也掃 `assets/twro`）不認得 WebP。分開放就不會被它們誤掛。
- 要關掉材質包，不必搬檔案或改檔名。

打不開的包（複製到一半、根本不是 GRF）會略過，stderr 印 `HD pack X skipped: …`，其他包照常掛上；client 不會因為它而開不起來（2026-12-09 審查修正，`hd_pack::mount`）。包裡某個檔案的 zlib 資料壞掉時，那張改讀原圖，跟解不開的 WebP 一樣處理。預載是在工作執行緒上做的，每個執行緒都自己接住例外，不會讓整個程式結束（`hd_pack::read_texture`、`prepare_textures`，單元測試在 `ro_client/tests/hd_pack_test.cpp` 的 `damaged()`）。

同一個資料夾有多個包時，依檔名（不分大小寫）排序，排在後面的覆蓋前面的，例如 `hd_prontera_fix.grf` 會蓋過 `hd_prontera.grf`（`hd_pack::order_packs`）。

材質包不是跟 `data.grf` 掛進同一個 `ro::Vfs`，而是另外掛成一層（`ro_client/src/app/hd_pack.hpp`）。只有地圖材質的讀取會先查這一層：`MapRenderer::texture()`（地面、RSM 模型，以及經由它讀圖的特效、天空、天氣）和 `MapWater::texture()`（水面）。查得到就用 HD 版，查不到或解不開就讀原本的檔案，解不開的路徑會在 stderr 印一次 `HD pack: … (original used)`。效果等同「掛在 `data.grf` 之後、最後掛的贏」，但有兩點不同：

- 介面圖、精靈、小地圖這些讀取路線只認得 BMP，不會碰到包裡的 WebP。
- 開關不用重新掛載。

原本 `assets/twro` 的排序規則（`data0.grf` 最先、`data.grf` 最後）搬進 `hd_pack::order_base_grfs()`，行為沒變，改成純函式方便測試。

#### 開關

| 地方 | 寫法 |
| --- | --- |
| 命令列 | `--hd-pack on\|off`；`--hd-pack-dir DIR` |
| 偏好設定 | `Client.hdTextures=true\|false`，預設關（2026-12-09 使用者要求改成預設關，見 [報告的修正紀錄](hd-texture-pack-report.md#11-修正紀錄)）。給了 `--hd-pack` 時，命令列優先，也不會寫回檔案（跟 `--no-fog` 等選項一樣，`ro_client/src/app/preferences.cpp`） |
| 設定視窗（Alt+O）「畫面」區 | 「HD 材質」開／關，預設關，切換後目前的地圖馬上換圖；找不到材質包時那一列變灰，按鈕顯示「沒有材質包」（`ro_client/src/windows/settings_window.cpp`）。2026-12-09 以前列名是「HD 材質（換地圖生效）」 |
| 控制指令 `settings` | `{"cmd":"settings","hd_textures":true}`，效果等於按設定視窗那一列，給測試用（設定視窗只有連線模式才有）；只在 `--control-mode input` 下可用，見 [MCP 控制介面](ro-client-features/mcp-control.md) §3.2 |
| MCP `state` | 欄位 `hd_textures`：`enabled`（目前設定）、`packs`（掛上的檔名）、`map_uses_pack`（目前這張地圖是否讀材質包，切換後馬上跟著變）、`textures_from_pack`（這張地圖目前有幾張材質來自包裡） |

載入地圖時，`MapRenderer` 和 `MapWater` 會記下當時的那一層（`hd_files_ = hd_pack::active()`）。地圖顯示中切換開關，會照下一節的做法把整張地圖的材質換成另一邊。第一張地圖在偏好設定完整載入前就建好了，所以 `client_run.cpp` 先讀一次 `Client.hdTextures`，跟 `ui_scale` 的做法相同。載入地圖時 stderr 會多印 `…, N from the HD pack`。

設定視窗那一列只在連線模式看得到（離線看地圖時沒有遊戲視窗）。偏好設定的讀寫有單元測試（`ro_client/tests/preferences_test.cpp`），連線截圖見下一節。

#### 設定視窗即時切換（2026-12-09）

使用者要求：在設定視窗切換「HD 材質」要馬上套用到目前的地圖，不必等換地圖。做法是只重讀這張地圖的材質，不重新載入地圖，所以角色、特效、鏡頭、霧都不受影響，也不必重新連線。

**怎麼換**（`MapRenderer::switch_hd_layer`，`ro_client/src/render/map_renderer.cpp`）：

1. `ClientApp::update_session()`（`client_update.cpp`）套用設定時，如果 `hd_pack::active()` 跟地圖目前用的那一層不同，就呼叫 `switch_hd_layer`。沒有材質包時 `active()` 一直是空的，所以只改設定，不做任何事。
2. `MapRenderer` 替每張從檔案讀進來的材質記下來源和大小（`loaded_`，型別 `hd_pack::Loaded`）。切到開，要重讀的是目前來自原檔的那些；切到關，是目前來自材質包的那些（`hd_pack::switch_paths`）。程式在記憶體裡做的材質（特效影格、Granny 模型）不在清單內，不會動。
3. 切到開時，沿用載入地圖的預載路線：`hd_pack::prepare_textures` 在工作執行緒上解 WebP、做 mipmap。切到關時，`hd_pack::run_parallel` 在工作執行緒上用 `hd_pack::read_original` 讀原檔。兩條都在主執行緒（GL）上傳，每上傳一張就立刻刪掉被換掉的那張，所以新舊兩整套不會同時留著。等著上傳的結果最多 2 × 執行緒數張，跟載入時一樣。
4. 地面和模型的繪製批次記的是 GL 材質編號，最後一次把舊編號換成新編號（`hd_pack::remap_textures`）。舊編號刪掉後，`glGenTextures` 可能把同一個編號發給下一張新材質，所以只換一輪，換過的不會再查一次（單元測試有這個情況）。會動的模型之後重擺姿勢時，查的是已經換好的 `textures_`。
5. 水面材質是畫的時候才逐張讀的，切換時全部刪掉（`MapWater::set_hd_layer`），之後照載入時的方式從新來源重讀。
6. 切到開時，mipmap 的透明門檻會依目前畫面重算一次（`set_hd_cutoff`，跟載入時一樣）。

**失敗時**：新來源讀不到或解不開的路徑，就保留原本那張材質（切到開時是原圖，切到關時原檔讀不到就留著 HD 那張），地圖上不會出現沒有材質的地方。工作執行緒上的例外都在 `run_parallel` 裡接住，算成「這張沒有結果」，不會讓程式結束（審查修正的做法）。主執行緒上傳時如果丟出例外，已經換好的照樣換編號，其餘維持原樣。

切換時 stderr 印一行，例如 `HD pack: veins switched on, 194 of 194 textures read again, 194 from the pack, 874 MiB, 698 ms`。最後的毫秒數就是這次切換卡住畫面的時間：切換在一格之內做完，這一格會停這麼久。

**量測**（2026-12-09，本機 RTX 3090、24 執行緒，`tools/mcp/scenarios/hd_toggle_case.py`；私有記憶體用 psutil 讀 `private`，切換後等 1.5 秒再讀；「最高」是切換期間每 20 ms 取樣的最大值）：

| 地圖 | 模式 | 重讀張數 | 開：停頓 | 關：停頓 | 切換前（關） | 開之後 | 關之後 | 切換中最高 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `veins` | 離線，切 23 次 | 194 | 674–741 ms | 72–99 ms | 490–495 MB | 1,409–1,650 MB | 1,357–1,475 MB | 1,709 MB |
| `prontera` | 連線，切 9 次 | 218 | 523–539 ms | 70–81 ms | 512 MB | 1,330–1,360 MB | 1,306–1,343 MB | 1,426 MB |
| `veins` | 連線（接在 `prontera` 後），切 9 次 | 194（開時另有 2 張包裡沒有，保留原圖） | 680–706 ms | 78–97 ms | 897 MB | 1,564–1,710 MB | 1,561–1,598 MB | 1,813 MB |

- 切到開比載入整張地圖快：`veins` 用材質包載入要 3.35–3.57 s（[報告 §5](hd-texture-pack-report.md#5-執行成本)），切換只要 0.7 s。切到關不到 0.1 s。
- `MapRenderer` 自己算的材質大小每次都一樣（`veins` 開 874 MiB、關 59 MiB），GL 材質都有刪掉。
- 私有記憶體在第一次切到開之後就停在 1.4–1.7 GB 之間，切到關也不會回到 0.5 GB。離線連切 23 次，開之後的值在第 4 次以後就停在 1,590–1,650 MB，沒有一直往上長。推論原因跟換地圖時一樣（[報告 §11.2](hd-texture-pack-report.md#112-第-4-項行程記憶體)）：GL 驅動把釋放的記憶體留著重用，working set 只在 340–470 MB 之間。比剛用材質包載入的 `veins`（1,232–1,300 MB）多約 300 MB，切換中最高的 1.7–1.8 GB 跟修正後換地圖的最高值（1,639–1,701 MB）差不多。

**畫面**：

- 離線 `veins`（`--no-map-effects`，避免煙霧每次不同）：關 → 開 → 關 → 開，第 0 張和第 2 張（都是關）、第 1 張和第 3 張（都是開）只差左上角的 FPS 數字。另外用 `--hd-pack on` 直接載入拍一張，跟切換後的開也只差 FPS 數字。所以切換後的畫面跟直接用那個設定載入的一樣。
- 連線（`skilltest1`／SkillTest1，char 150008，`@warp` 到 `prontera` 156,191 和 `veins` 257,219，城鎮裡沒有召喚魔物）：Alt+O 開設定視窗，點「HD 材質」那一列 開 → 關 → 開，每次都截圖。截圖裡按鈕文字依序是關、開、關、開，石板路和牆面跟著在原圖和 HD 之間換。`state.hd_textures` 的 `map_uses_pack` 跟著切換，`textures_from_pack` 在 0 和 218（`prontera`）、0 和 194（`veins`）之間變。
- 測試前在角色離線時對資料表做快照（`manual_shots_case.snapshot`），結束後還原再比對：`restored_equal: true`。
- 沒有材質包（`--hd-pack-dir` 指到空資料夾）：`settings` 改成開以後，`enabled` 是 `true`，`map_uses_pack` 是 `false`、`textures_from_pack` 是 0，stderr 沒有切換訊息。

截圖和報告在暫存資料夾 `<tmp>/hdtoggle/`（`offline/`、`offline20/`、`offline_nofx/`、`online/`，各有 `report.json`），圖是 Gravity 的素材，不進 Git，重開機或清理後可能就不見了。

單元測試在 `ro_client/tests/hd_pack_test.cpp` 的 `switching()`：`switch_paths` 的選擇和排序、編號被重用時只換一輪、`run_parallel` 在 1 條和 4 條執行緒下接住 `std::exception` 和其他例外、`read_original` 讀得到、壞掉和不存在三種情況。`ro_client/tests/control_test.cpp` 確認 `observe` 模式不接受 `settings`。

#### WebP 解碼

- 依檔案開頭判斷，不看副檔名：開頭是 `RIFF`、第 8–11 位元組是 `WEBP` 就當 WebP（`ro::is_webp`，RFC 9649 §2.4）。HD 檔沿用原本的 `.bmp`／`.tga` 檔名。
- `ro::read_map_texture()`（`ro_core/src/texture.cpp`）一開頭多一行：是 WebP 就交給 `ro::read_hd_texture()`（`ro_core/src/texture_hd.cpp`），否則照舊讀 BMP／TGA。BMP、TGA 的位元組不可能以 `RIFF` 開頭，所以原本的行為不變。
- 函式庫是 libwebp（BSD-3-Clause），在 `ro_core/CMakeLists.txt` 用 FetchContent 抓 GitHub 鏡像 `webmproject/libwebp`，釘在 v1.6.0 的 commit `4fa21912338357f89e4fd51cf2368325b59e9bd9`，作法跟 `ro_client/CMakeLists.txt` 抓 SDL3 一樣。只連結解碼器 `webpdecoder`。用 `add_subdirectory(... EXCLUDE_FROM_ALL)` 加入，其他 target 不會被建置，它的 install 規則也不會把 `lib/`、`include/` 裝進 `dist/`（另外用一個小專案驗證過：install 結果只有自己的 exe）。
- 沒有選 vcpkg 套件：本機的 `C:/vcpkg/installed/x64-windows` 沒有 libwebp，CI 三個系統的相依安裝方式又各不相同（`.github/workflows/ro-core.yml`、`ro-client.yml`）。FetchContent 不必改任何 workflow。
- CMake 選項 `RO_WITH_WEBP`，預設 `ON`。設成 `OFF` 就不會下載，`ro::read_webp()` 會丟出「WebP support is not built in」，地圖改讀原檔。用 `-DRO_WITH_WEBP=OFF` 另外建了一次 ro_core，`ro_texture_hd`、`ro_texture` 都通過，建置資料夾裡也沒有 `_deps/`。
- 不支援動畫 WebP。尺寸上限跟 BMP／TGA 一樣是 16M 像素（4096²）。
- PNG 沒有加。要加就得在 ro_core 再抓一份 stb_image，多一種格式也要多一套透明規則；無損 WebP 一樣能存 PNG 那種圖，檔案通常還更小。

#### 透明的規則

原本 BMP 的透明是洋紅色色鍵：`read_bmp` 把 R > 230、G < 20、B > 230 的像素設成全透明（容許範圍取自 roBrowserLegacy `src/Utils/Texture.js` `removeMagenta`）。放大後，洋紅色會被內插進鄰近像素，用同一條規則就會留下粉紅色的邊。HD 圖的處理分兩種（`ro_core/include/ro/texture_hd.hpp`）：

| WebP 種類 | 做法 |
| --- | --- |
| 有 alpha | alpha 照用，不做洋紅色鍵。alpha 為 0 的像素 RGB 清成黑色（`clear_transparent`），跟原圖 `read_bmp` 一樣。第二步原本是換成最近的可見像素顏色（`bleed_transparent`），第三步修正時改掉，原因見 [問題 1](#1-欄杆變淡) |
| 沒有 alpha | `key_magenta_hd`：整張圖要先有一格符合原本 `read_bmp` 的色鍵（R > 230、G < 20、B > 230）才處理，否則原圖本來就不透明，整張不動，免得紫色的布或屋頂被挖洞（2026-12-09 審查修正）。有的話，R、B ≥ 192，G ≤ 72，\|R − B\| ≤ 64 算核心色鍵，設成透明。核心旁 8 格內、min(R, B) − G ≥ 24 的偏粉紅像素算鑲邊，用最近的實色 X 估計洋紅成分 t（c − X 投影到洋紅 − X 上）。t ≥ 0.5 設成透明，t < 0.5 保留，把洋紅成分換成 X（c + t·(X − 洋紅)）。最後透明像素一樣清成黑色 |

這些門檻是本專案自己訂的，用普隆德拉的試做結果調整過（推論：其他地圖可能還要微調）。一開始「保留」的像素用 (c − t·洋紅) / (1 − t) 還原，結果把有損壓縮的雜訊放大成綠邊，後來改成上表的寫法。函式沒有用到 GL，單元測試在 `ro_core/tests/texture_hd_test.cpp`。

#### 尺寸檢查

| 用到材質的地方 | 結果 |
| --- | --- |
| 地面（GND） | 每張材質各自一個 GL 材質，UV 是 GND 表面給的 0～1 值（`ro_core/src/terrain.cpp`），跟圖的像素大小無關 |
| 地面光照圖 | 由 GND 的 lightmap 拼成圖集（`build_ground_lightmap`），跟地面材質無關，不受影響 |
| RSM 模型 | UV 是 0～1 的模型座標（`ro_core/src/rsm_mesh.cpp`） |
| 水面 | `MapWater::texture()` 用解出來的寬高上傳，UV 由水面格子算出（`ro_core/src/terrain.cpp` `WaterVertex`） |
| 特效、天空、天氣經 `MapRenderer::texture()` 讀的圖 | 只拿到 GL 材質編號，拿不到像素大小，大小變了也不影響 |
| 固定尺寸的圖集 | 地圖材質沒有圖集，每張各自上傳 |
| mipmap | 不透明的 HD 材質用 `glGenerateMipmap`，任何大小都行（OpenGL 3.3）。有透明的改在 CPU 上做整串 mipmap 再逐層上傳（`ro::build_mipmaps`，[問題 1](#1-欄杆變淡)） |
| `GL_MAX_TEXTURE_SIZE` | 本機是 32768。HD 圖超過時用 2×2 平均一路減半到放得下（`ro::fit_texture`），原圖不走這條路 |
| 解碼上限 | 16M 像素：256² 放大 16 倍、1024² 放大 4 倍都還在範圍內；超過就丟例外，改讀原圖 |
| 其他讀圖路線（介面、精靈、`grid.tga`） | 不經過材質包，不受影響 |

#### 普隆德拉管線試做（不進 Git）

這次只是驗證管線，**沒有用 AI**：用 Pillow 的 LANCZOS 放大 4 倍代替。真正的 AI 放大留到第三步。

做法：從 `assets/twro/*.grf` 取出 `prontera.gnd` 的 12 張地面材質，以及腳本從 RSW 掃到的 RSM 模型（client 載入時是 63 個模型）所用的材質，用 `ro_grf_tool extract` 解出共 90 張不重複的圖（另外 31 個名稱是腳本掃描字串時的誤判，GRF 裡沒有）。放大 4 倍後存成 WebP（quality 90），用 `ro_grf_tool pack --list … --level 0` 打成三個包：

| 包 | 內容 | 大小 |
| --- | --- | --- |
| `naive` | 洋紅色一起放大，WebP 不含 alpha，靠 client 的鑲邊規則處理 | 8,220,716 B |
| `alpha` | 先用 BMP 規則把洋紅色轉成 alpha，透明處補上鄰近顏色，再放大，WebP 含 alpha | 8,883,173 B |
| `bmpkey`（對照組） | 洋紅色一起放大，再只用原本 BMP 的嚴格規則轉成 alpha（無損 WebP），模擬「只換格式、不改規則」 | 18,890,067 B |

原圖 90 張合計 3,910,346 B、3,815,344 像素，放大後是 61,045,504 像素。Python 單執行緒放大加編碼，三個版本合計 45 秒。

腳本、包和截圖都放在暫存資料夾 `<tmp>/hd/`，不進 repo，重開機或清理後可能就不見了：

- `collect.py`、`upscale.py`：解出與放大；`packs/{naive,alpha,bmpkey}/hd_pipeline_test.grf`
- `shots/fence_cmp_0_240_260_380.png`：遊戲內花圃欄杆，左到右是關、`bmpkey`、`naive`、`alpha`
- `shots/fence_cmp_40_600_200_800.png`、`shots/fence_cmp_600_680_900_790.png`：地面接縫，關和 `alpha` 對照
- `shots/bed2_*.bmp`、`shots/fence_*.bmp`：完整截圖
- `texcheck/*_sheet.png`、`texcheck/newtree_02_zoom.png`、`texcheck/pron-flo-bloc_zoom.png`、`texcheck/flo_raw_vs_rule.png`：用 `ro::read_map_texture` 解出的材質本身，鋪在灰底上，左到右是原圖（最近鄰放大 4 倍）、`bmpkey`、`naive`、`alpha`

截圖都用 `ro_client --map prontera --no-prefs --map-time 1000 --no-hud --screenshot …`，工作目錄是 `<repo>`。

**結果：**

| 項目 | 結果 |
| --- | --- |
| 關掉或沒有材質包 | 跟 main 的 `ro_client` 截圖逐像素相同（`--hd-pack off` 和完全沒有包兩種都比過，差異範圍為空） |
| 讀進來的數量 | 90／90，`0 textures missing, 90 from the HD pack` |
| `assets/hd/` 自動尋找 | 暫時把 `alpha` 包複製到 `<repo>/assets/hd/`，不加 `--hd-pack-dir` 也掛得上；測完已刪除，`git status` 乾淨 |
| MCP `state` | `{"enabled": true, "map_uses_pack": true, "packs": ["hd_pipeline_test.grf"], "textures_from_pack": 90}` |
| 粉紅鑲邊（材質本身，統計「可見且鄰近透明的像素」中偏洋紅的數量） | `bmpkey` 幾乎整圈都是：`newtree_02` 23,343 個邊緣像素有 22,638 個、欄杆 `pron-flo-bloc` 5,591 有 5,439。`naive`、`alpha` 在 7 張有洋紅色的材質裡都是 0，只有 `pron-floshp2` 例外（`naive` 52、`alpha` 941，原圖本身 92，這張是粉紅花朵，推論多半是花的本色） |
| 遊戲內欄杆 | `bmpkey` 的欄杆有明顯洋紅色外框；`naive`、`alpha` 沒有 |
| `naive` 的副作用 | 細欄杆內側帶綠色。對照解碼後、套規則前的原始 WebP，綠色在 LANCZOS 放大時就已經出現（洋紅的補色振鈴），client 端的規則去不掉。`alpha` 路線沒有這個問題 |
| 地面接縫 | 原圖本來就有不連續的地方（相鄰地塊的花紋對不上）。開了 HD 之後接縫更銳利、更明顯，`alpha` 對照圖還看得到一條細暗線。推論：放大後的圖比較清楚，原本被雙線性取樣糊掉的接縫露了出來，另外 LANCZOS 也可能把同一張圖裡相鄰子圖塊的顏色帶過界 |
| 記憶體 | 行程私有記憶體：關 552–571 MB，開 757–787 MB（約多 200 MB）。顯示卡記憶體沒有直接量；推算 61M 像素 × 4 B ≈ 244 MB，加 mipmap 約 325 MB（推論） |
| 時間 | 從啟動到截圖結束：關 2.6–3.3 秒，開 4.2–5.1 秒，多出的 1.2–2 秒主要是 90 張 WebP 解碼加上傳（推論，沒有分段計時） |

#### 第二步的結論

- 建議第三步採用 `alpha` 路線：先把洋紅色轉成 alpha，再交給放大工具，輸出含 alpha 的 WebP。`naive` 路線雖然沒有粉紅邊，但細線會有綠色振鈴。
- client 端的鑲邊規則保留，給來不及預先去背的圖當備案。

### 第三步：普隆德拉試做（完成）

2026-12-09 做完。工具是 spandrel（MIT）加 PyTorch CUDA，模型是 `4x-PBRify_RPLKSRd_V3`（CC0），流程寫成 `tools/hd/build_hd_pack.py`。普隆德拉 250 張材質在 RTX 3090 上從頭做完 37 秒，包 25.2 MB。拉近看明顯變清楚；預設鏡頭距離下差別不大，細欄杆還會變淡。細節如下。

#### 工具和模型怎麼選

條件：工具本身授權寬鬆、最近半年內還有人維護、能在 Windows＋NVIDIA 上批次跑、模型針對遊戲材質（不是只做照片或動畫）。日期都是 2026-12-09 用 `gh api repos/OWNER/REPO`（`pushed_at`、最新 release）查的，模型資料來自 OpenModelDB 的 `data/models/*.json`（<https://github.com/OpenModelDB/open-model-database>）。

**工具**

| 工具 | 授權 | 最後 push／最新 release | Windows＋NVIDIA、批次 | 備註 |
| --- | --- | --- | --- | --- |
| spandrel <https://github.com/chaiNNer-org/spandrel> | MIT | 2026-04-12／0.4.2（PyPI，2026-02-21） | PyTorch CUDA；Python 函式庫，自己寫批次 | 讀得懂 ESRGAN、DAT、RGT、PLKSR 等數十種架構。chaiNNer 和 ComfyUI（`requirements.txt` 列了 `spandrel`，2026-12-08 仍有 push）都靠它載模型。本身最後 commit 是 8 個月前，略超過半年 |
| chaiNNer <https://github.com/chaiNNer-org/chaiNNer> | GPL-3.0 | 2026-11-13／v0.26.1（2026-10-27） | 有 Windows 安裝檔；節點式 GUI，批次要在 GUI 裡接節點 | 內部就是用 spandrel。要寫進 repo 的管線用不上 GUI |
| Upscayl <https://github.com/upscayl/upscayl> | AGPL-3.0 | 2026-12-08／v2.15.0（2024-12-25） | Vulkan；GUI 為主 | 後端 upscayl-ncnn 也是 AGPL-3.0（release 20251207，2025-12-07） |
| Real-ESRGAN <https://github.com/xinntao/Real-ESRGAN> | BSD-3-Clause | 2024-08-06／v0.3.0（2022-09-20） | PyTorch CUDA；有 CLI | 兩年多沒更新 |
| Real-ESRGAN-ncnn-vulkan <https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan> | MIT（`LICENSE` 檔；GitHub 顯示 NOASSERTION） | 2024-05-10／v0.2.0（2022-04-24） | Vulkan；CLI | 沒在維護 |
| nunif（waifu2x）<https://github.com/nagadomi/nunif> | MIT | 2026-12-04／無正式 release（模型放在 `0.0.0` tag） | PyTorch CUDA；CLI 與 `torch.hub` API | 有在維護，但模型是動畫風和照片用 |
| waifu2x-ncnn-vulkan <https://github.com/nihui/waifu2x-ncnn-vulkan> | MIT | 2026-04-13／20250915 | Vulkan；CLI | 只有 waifu2x 系列模型 |
| Real-CUGAN <https://github.com/bilibili/ailab> | GitHub 查不到授權 | 2023-08-02 | — | ncnn 版 <https://github.com/nihui/realcugan-ncnn-vulkan> 是 MIT，最後 push 2023-03-12 |
| video2x <https://github.com/k4yt3x/video2x> | AGPL-3.0 | 2026-03-07／6.4.0（2025-01-24） | 包 ncnn 後端 | 以影片為主 |

最新又授權寬鬆的只有 nunif，可惜它的模型不是做遊戲材質的。spandrel 雖然 8 個月沒 commit，但它是 chaiNNer、ComfyUI 這兩個還很活躍的專案共用的載入層，也能直接載社群的遊戲材質模型，所以選它。這點跟「半年內有維護」的條件稍有出入，記在這裡。

**模型**（工具授權和模型授權分開看）

| 模型 | 架構 | 授權 | 日期 | 用途標籤 |
| --- | --- | --- | --- | --- |
| `4x-PBRify_RPLKSRd_V3`（Kim2091）<https://github.com/Kim2091/Kim2091-Models/releases/tag/4x-PBRify_RPLKSRd_V3> | RealPLKSR dysample | CC0-1.0 | 2024-09-23 | game-textures、dedither、debanding |
| `4x-PBRify_UpscalerV4`（Kim2091）<https://github.com/Kim2091/Kim2091-Models/releases/tag/4x-PBRify_UpscalerV4> | DAT2 | CC0-1.0 | 2025-05-19 | game-textures |
| `4xTextures_GTAV_rgt-s_dither`（Phhofm）<https://github.com/Phhofm/models/releases/tag/4xTextures_GTAV_rgt-s_dither> | RGT-S | CC-BY-4.0 | 2024-05-08 | game-textures、dedither |
| `4x-UltraSharpV2`（Kim2091） | DAT2 | CC-BY-NC-SA-4.0 | 2025-05-23 | 泛用，含 game-textures。不可商用、衍生物要同授權；本機自用屬於非商業用途，條款上可以用，但這次沒有測 |
| `4x-GameAI-2-0`、`4x-PixelPerfectV4` | ESRGAN | WTFPL | 2022、2020 | 只放在 Google Drive，不是正式 release 頁，依下載規則不用 |
| `RealESRGAN_x4plus` | ESRGAN | BSD-3-Clause | 2021-07-22 | 照片泛用 |
| waifu2x `art_scan`（nunif） | — | repo 是 MIT，模型 zip 沒有另外寫授權（推論：同 MIT） | — | 掃描的動畫圖 |

PBRify 系列是為了把 2000 年代遊戲的材質放大給 RTX Remix 用而訓練的（`PBRify_Remix` 專案說明，<https://github.com/Kim2091/PBRify_Remix>，CC0，2026-02-19 仍有 push），資料來源是 ambientCG、Poly Haven 這類 CC0 材質庫。

**A/B（5 張材質）**：地面 `prt_도시01`、草地 `prt_초원01`、牆 `ho-wall-1`、欄杆 `pron-flo-bloc`、樹 `newtree_02`，同樣先把洋紅色轉成透明並補色，四周 reflect 補 8 像素。RTX 3090、fp32，5 張合計：

| 方式 | 時間 | 看起來 |
| --- | --- | --- |
| LANCZOS | — | 糊，色塊邊緣軟 |
| waifu2x `art_scan` | 0.7 s | 石塊邊緣多出黑色描邊，草地出現雜點 |
| PBRify V4 | 4.8–5.3 s | 乾淨，但草地抹平成水彩色塊，綠色變淡 |
| PBRify RPLKSRd V3 | 0.38–0.39 s | 最銳利，草地顆粒留得住，欄杆、窗格線條乾淨 |
| GTAV rgt-s dither | 4.3–4.8 s | 偏軟，石塊亮部有點過曝 |

選 RPLKSRd V3：畫面是這五種裡最好的，速度又是 V4 的 12 倍。對照圖在暫存資料夾 `…/scratchpad/hd3/ab2/ab_0.png`～`ab_4.png`（`ab/` 是沒先去背的版本，可看到 V4 在洋紅邊緣的暈染）。

#### 安裝（repo 外）

全部放在 `<hd-tools>/`，不進 Git：

- `venv/`：Python 3.12.10（`%LOCALAPPDATA%/Programs/Python/Python312`；3.14 先不用，PyTorch CUDA wheel 以 3.12 最穩，推論），`torch 2.11.0+cu128`（<https://download.pytorch.org/whl/cu128>）、`spandrel 0.4.2`、Pillow、numpy、scipy，都從 PyPI 和 PyTorch 官方 index 裝。
- `models/`：三個模型檔都從作者的 GitHub release 下載。release 頁沒有附 checksum，改用 OpenModelDB 記錄的 SHA-256 比對，三個都一致（RPLKSRd V3：`1325a088…a22daf1`）。
- A/B 時用 `torch.hub` 從 `nagadomi/nunif` 抓了 waifu2x 程式和模型（官方 release `0.0.0`），放在 `torch_home/`，管線用不到。

步驟見 [工具使用說明 §6.4](../guides/12-tools-usage.md#64-toolshdbuild_hd_packpy用-ai-放大做-hd-材質包)。

#### 管線

`tools/hd/build_hd_pack.py`，每張材質：

1. **列出與解出**：`ro_grf_tool map-textures`（這次新增，[§6.3](../guides/12-tools-usage.md#63-map-textures列出並解出地圖材質)）用 `ro::load_map_scene` 列出 client 實際會讀的材質。普隆德拉是 250 張：地面 12、模型 206、水面 32。第二步用正規式掃字串只找到 90 張，漏掉的多半是模型材質。
2. **洋紅色轉 alpha**：BMP 照 `read_bmp` 的規則（R > 230、G < 20、B > 230）設成透明，透明處換成最近實色（scipy `distance_transform_edt`）。TGA 用自己的 alpha，JPG 沒有 alpha。
3. **補邊後放大**：四周補 8 個原圖像素再放大，放大後裁掉。地面、水面用 `wrap`（材質在地圖上會接著自己），模型用 `reflect`。大於 512 的圖分塊（重疊 16 像素）；拿 1024² 的 `ver_h_17` 比對分塊和整張，平均差 1.08／255，差異不在分塊邊界上。
4. **alpha**：灰階 alpha 也交給模型放大（`--alpha model`）。比較過 LANCZOS：LANCZOS 的邊緣是 4 像素寬的漸層，欄杆周圍會透出一圈補色的亮邊；交給模型的邊緣俐落，樹葉的鏤空也變成圓滑的形狀（`…/hd3/cmp/fence.png`、`tree.png`）。代價是有透明的材質要跑兩次模型，普隆德拉整體多花約 20% GPU 時間。2026-12-09 起，顏色校正之後再給有色鍵的 BMP 補一圈暗邊（`--rim 0.5`），原因見 [報告 §11.6](hd-texture-pack-report.md#116-第-7-項細線和樹葉描邊)。
5. **顏色校正**：PBRify 會把顏色調亮、偏粉紅。`prt_도시01` 的平均 RGB 從 219.0, 212.1, 204.0 變成 225.9, 216.4, 211.4，遊戲裡石板路明顯偏粉。現在把「原圖模糊」減「放大結果縮回原尺寸再模糊」的差（半徑 2 個原圖像素）放大後加回去，平均色回到 218.9, 212.1, 203.8，細節不受影響（`--color-fix`）。地面材質 2026-12-09 起改用 `4x-PBRify_UpscalerDAT2_V1`（`--model-ground`，[報告 §11.7](hd-texture-pack-report.md#117-第-8-項地面的水彩感)），模型和水面仍用 RPLKSRd V3。
6. **WebP**：quality 90，`alpha_quality=100`。無損版 143.7 MB，quality 90 是 24.4 MB（約 1/6）。樹和欄杆的 alpha 邊緣放大看分不出差別（`…/hd3/cmp/tree.png`、`fence.png`），所以用 quality 90。
7. **打包**：`ro_grf_tool pack --list … --level 0`，GRF 內路徑沿用原本的 `.bmp`／`.tga`／`.jpg`。先寫 `.part` 再改名。

快取鍵是原圖內容、模型檔和各項設定的 SHA-1，中斷後重跑只做沒做完的。邊長放大後超過 4096 的材質不做（client 解碼上限 16M 像素），全部地圖裡只有 `ilus_h_37.bmp`（2048²）一張。修正時這條改成 `--max-side 2048` 加每圖預算，見 [問題 3](#3-每張地圖的顯示卡記憶體)。

試過但沒採用：bfloat16 autocast 在 3090 上比 fp32 慢（GPU 34.9 s 對 27.5 s），拿掉了。

#### 普隆德拉的數字

`build_hd_pack.py --map prontera`，快取清空後從頭跑（RTX 3090、24 執行緒 CPU、WebP 編碼 22 執行緒）：

| 項目 | 數值 |
| --- | --- |
| 材質 | 250 張，原圖 9,578,972 像素，放大後 153,263,552 像素 |
| 總時間 | 37.0 s，平均每張 0.15 s |
| 其中 | 列出＋解出 0.34 s；GPU 放大累計 27.5 s（含 alpha，每張約 0.11 s）；顏色校正 43.7 執行緒秒、WebP 編碼 549.5 執行緒秒（並行）；打包 0.38 s |
| 包大小 | 25,158,767 B（quality 90）；無損版 143,750,807 B |
| 顯示卡記憶體 | PyTorch 最高配置 633 MB；`nvidia-smi` 整張卡從閒置 1,439 MiB 升到最高 2,762 MiB |
| 主記憶體 | 行程峰值 working set 2,015 MB |
| 全部命中快取時重跑 | 0.69 s |

client 載入（`--map prontera --no-prefs --map-time 1000 --no-hud --screenshot`，各跑三次；包放在 `assets/hd/`，不加 `--hd-pack-dir` 也自動找到）：

| | 關 | 開 |
| --- | --- | --- |
| 從啟動到截圖結束 | 3.0–3.3 s | 7.6–7.7 s |
| 行程私有記憶體 | 549–560 MB | 1,209–1,231 MB |
| 從包讀進的材質 | — | 218（另 32 張水面影格用到才讀） |

顯示卡記憶體沒辦法分行程量（`nvidia-smi --query-compute-apps` 查不到 OpenGL 行程）。推算約 145M 像素 × 4 B × 4/3（mipmap）≈ 770 MB（推論）。多出來的 4.6 秒推論主要是單執行緒解 WebP 加上傳。

#### 遊戲內比對

截圖在 `<tmp>/hd3/`，不進 repo，重開機或清理後可能不見：

- `final/1_default_full.png`～`final/9_top_seam.png`：左關右開（`9_top_seam` 是關、不補邊、wrap、最終版四欄）
- `final/10_texture_prt_city01_colorfix.png`：材質本身，顏色校正前後
- `shots/*.bmp`：完整截圖；`ab2/`、`cmp/`：模型 A/B 和各種設定的比較

鏡頭：預設（距離 400）、`--distance 150`、`--distance 100`、`--cell 100,240 --distance 250 --pitch 85`（往下看磚地和樹）。

| 看什麼 | 結果 |
| --- | --- |
| 地面（石板、磚） | 拉近後差很多：原圖的鋸齒和雜點不見了，石塊邊緣乾淨。但表面也被抹平，磚面原本的斑點變成一塊塊平滑色塊，有點水彩感 |
| 牆、屋頂、噴水池浮雕 | 拉近後清楚很多，屋瓦、浮雕線條銳利，沒有怪紋路 |
| 花圃 | 花變得比較大朵、邊緣清楚，草地顆粒保留得住 |
| 欄杆 | 距離 100–150 時比原圖清楚；預設距離 400 時，花圃欄杆反而比原圖細、比原圖淡。推論：4 倍大的圖在遠處用較小的 mipmap，細欄杆的 alpha 被平均掉，又被 alpha 門檻切掉 |
| 洋紅色鑲邊、綠色振鈴 | 沒看到 |
| 顏色 | 沒有顏色校正時石板路明顯偏粉紅（`final/3_default_ground.png` 用的已是校正版）；校正後跟原圖色調一致 |
| 接縫 | 原圖本來就有的花紋錯位還在，而且因為變清楚更顯眼（`9_top_seam.png` 的直線）。不補邊的版本在接縫上多一條細暗線，wrap 補邊後沒有。量化：地面材質「自己左右／上下邊的落差 ÷ 相鄰像素平均落差」原圖是 2.63，不補邊 7.95，reflect 7.85，wrap 4.01 |
| 閃爍 | 只拍了靜態截圖，沒有在移動中檢查。mipmap 開著（`glGenerateMipmap`），推論影響不大，還要實際走動確認 |

**結論**：拉近看（距離 100–150）是真的變好看，石板、磚牆、屋瓦、噴水池都清楚很多。預設距離下差別不大，細欄杆還變淡，地面有點水彩感，載入多 4.6 秒、記憶體多約 660 MB。值得繼續做，但要先處理欄杆變淡和載入時間。接縫是原圖花紋本身對不上，client 端混色也補不了花紋錯位（推論），所以沒有改 client。

#### 推算全部地圖

`map-textures --all-maps --extract` 實際列出並解出（約 50 秒）：1077 張地圖（另 4 張缺 GND）、10,942 張材質（3 張缺檔）。原圖合計 1,297.0 MB、1,103.73M 像素（模型 922.05M、地面 172.77M、水面 8.91M），其中 3,153 張 BMP 有洋紅色，355 張是 1024 邊長（放大後 4096²）。第二步取樣估的是約 11,647 張。

用普隆德拉的實測比例推算（推論）：

| 項目 | 推算 |
| --- | --- |
| 放大後像素 | 1,103.73M × 16 ≈ 17,660M |
| 時間 | 37.0 s ÷ 9.58M 原圖像素 = 3.87 s／M → 約 4,270 s，約 1.2 小時。1024² 的大圖單獨量過：分塊放大 1.65 s（GPU 1,399 MB），GPU 每像素的時間比普隆德拉的平均短，WebP 編碼則大致跟像素數成正比 |
| quality 90 | 每個放大後像素 0.164 B → 約 2.9 GB |
| 無損 | 0.938 B → 約 16.6 GB |
| 硬碟合計 | 原圖 1.3 GB＋快取 2.9 GB＋包 2.9 GB ≈ 7.1 GB |

第二步估的「PNG 約 33 GB、WebP 約 4.5 GB」是用比較少的取樣算的，這次用實際材質清單和實測壓縮率算，quality 90 約 2.9 GB。上表是全部放大 4 倍；改用 [問題 3](#3-每張地圖的顯示卡記憶體) 的規則後，放大後像素降到 10,927M，包約 1.8 GB（推論）。

#### 接下來

第 1、2、3 項和第 5 項的閃爍已經處理，見下一節 [第三步的修正](#第三步的修正)。

1. ~~欄杆變淡~~（已修正）
2. ~~載入時間~~（已修正）
3. ~~每張地圖的顯示記憶體~~（已訂規則）
4. ~~地面水彩感~~（2026-12-09 地面改用 DAT2 V1 模型，[報告 §11.7](hd-texture-pack-report.md#117-第-8-項地面的水彩感)）
5. ~~移動中檢查閃爍~~（離線檢查過）；第二步沒截到的設定視窗那一列還沒截。
6. ~~都處理好再跑 `--all-maps`~~（2026-12-09 跑完，[報告](hd-texture-pack-report.md)）。

試做用的包留在 `<repo>/assets/hd/prontera-hd.grf`（Git 已忽略，`git check-ignore -v` 回報 `.gitignore:2:/assets/`），各種設定的包在 `<hd-tools>/packs/*/prontera-hd.grf`。不要時刪掉 `assets/hd/prontera-hd.grf` 就回到原本的畫面。

### 第三步的修正

2026-12-09 做完，處理第三步結論列的四個問題。圖都在暫存資料夾 `<tmp>/hd3/fix/`（下面簡寫成 `…/fix/`），不進 repo，重開機或清理後可能不見。截圖指令跟第三步一樣（`--map prontera --no-prefs --map-time 1000 --no-hud --screenshot`，工作目錄 `<repo>`），包還是 `assets/hd/prontera-hd.grf`。

#### 1. 欄杆變淡

**原因**：第三步推論是「mipmap 把 alpha 平均掉，再被門檻切掉」，量過之後主因不是這個。

- 覆蓋率（alpha 過 0.5 的像素比例）在同樣解析度下幾乎一樣。欄杆 `pron-flo-bloc` 原圖 128×64，一路縮小的覆蓋率是 0.51、0.567、0.617；HD 圖縮到同樣大小時是 0.513、0.559、0.609。普隆德拉 68 張有透明的 BMP 全部比過，HD 最多少 5 個百分點（`pron-bench1`：0.773 對 0.723），沒有哪一張在遠處消失。原圖覆蓋率反而越縮越高，因為 2×2 平均把一半透明的格子算成 128／255，剛好過 0.5。
- 真正的差別在透明像素的顏色。原圖洋紅色鍵把像素設成 (0, 0, 0, 0)（`ro_core/src/texture.cpp` `read_bmp`；roBrowserLegacy `src/Utils/Texture.js` `removeMagenta` 也是四個通道都設 0），線性取樣和 mipmap 會把黑色混進欄杆邊緣，看起來又黑又粗。HD 圖在第二步改成「透明處換成最近的可見顏色」，邊緣沒有混到黑色，欄杆就顯得細、顏色偏灰。原版 Gravity client 的做法沒查到，推論也是黑色。

用預設鏡頭的截圖，數兩個花圃方框內亮度 < 80 的像素（左 `260,230–560,460`／右 `700,230–1000,460`）做比較。這個數字也包含花叢的暗處，只能看相對變化：

| 版本 | 亮度 < 80 | 亮度 < 50 |
| --- | --- | --- |
| 關 | 3483／3881 | 1511／1622 |
| HD 修正前 | 2819／3195 | 1443／1600 |
| 只做覆蓋率（每層都調到第 0 層，可調低） | 2710／3090 | 1370／1547 |
| 只做覆蓋率（只調高、不調低） | 2864／3226 | 1472／1664 |
| 只把透明像素清成黑色 | 3080／3433 | 1530／1651 |
| 黑色＋只調高的覆蓋率（採用） | 3141／3473 | 1582／1724 |

「每層都調到第 0 層」反而更淡，因為原圖的 mipmap 本來就越縮越粗，把 HD 的覆蓋率壓回第 0 層等於比原圖細。

**修正**：

- `ro::read_hd_texture()` 讀完後把 alpha 為 0 的像素 RGB 清成黑色（`ro::clear_transparent`，`ro_core/src/texture_hd.cpp`），跟 `read_bmp` 相同。`bleed_transparent` 拿掉了。放大管線（`tools/hd/build_hd_pack.py`）放大前仍然補色，模型不會看到洋紅色，這點沒變。
- 有透明的 HD 材質改在 CPU 上做整串 mipmap（`ro::build_mipmaps`）。每層從上一層「未調整的版本」用 2×2 平均縮小（`ro::half_texture`，`fit_texture` 也改用它），覆蓋率掉到第 0 層以下的層才把 alpha 乘上一個倍數拉回來；覆蓋率持平或變高的層不動。做法參考 Ignacio Castaño〈Computing Alpha Mipmaps〉（2010，<http://the-witness.net/news/2010/09/computing-alpha-mipmaps/>）和 NVIDIA Texture Tools 的 `FloatImage::scaleAlphaToCoverage`（`src/nvimage/FloatImage.cpp`，2026-12-09 讀過 GitHub `castano/nvidia-texture-tools` master 版：倍數在 0～4 之間二分搜尋 10 次，覆蓋率用每格 4×4 個雙線性子取樣估）。程式是自己寫的：覆蓋率直接數像素，倍數由 alpha 直方圖算出來（取 C ÷ (v − 0.5)，C 是門檻 × 255，正好讓 alpha ≥ v 的像素通過），上限一樣是 4。
- 門檻用 0.5：地圖著色器開 alpha-to-coverage 時把 alpha 以 0.5 為中心銳化（`ro_client/src/render/map_renderer.cpp` `fragment_body`，`(a − 0.5) / fwidth(a) + 0.5`），定在 `hd_pack::coverage_centre`。沒有 MSAA 時，alpha-to-coverage 沒作用，實際門檻是原本的 0.1。2026-12-09 起 `hd_pack::coverage_cutoff` 依當時畫場景的緩衝區有幾個取樣來選 0.5 或 0.1，見 [報告的修正紀錄](hd-texture-pack-report.md#11-修正紀錄) 第 6 項。
- 單元測試：`ro_core/tests/texture_hd_test.cpp` 的 `mipmaps()`（尺寸規則、直方圖選倍數、超過 4 倍不調、1／5 機率散布的「樹葉」圖：不調整時第 3 層覆蓋率 < 0.05，調整後第 1～4 層都在 ±0.03 內），`decode()` 改成檢查透明像素是黑色。

**結果**（`…/fix/final/`）：

- `2_default_fence_rail.png`：花圃下緣欄杆放大 4 倍，上到下是關、修正前、修正後。修正前欄杆是細細的灰線，修正後跟原圖一樣黑、一樣粗。
- `3_default_fence_right.png`：右邊花圃，左到右關、修正前、修正後。上方弧形欄杆修正前明顯變細變淡，修正後跟原圖差不多。
- `8_default_tree.png`（預設距離，`--cell 100,240`）、`7_top_tree_roof.png`（`--cell 100,240 --distance 250 --pitch 85`）：樹的輪廓和原圖一樣實，沒有破洞。HD 的樹葉比較平滑，一叢一叢的明暗對比比原圖弱。這是放大模型的畫風，不是 mipmap 的問題。
- 拉近到 150（`5_near150_fence_flowers.png`）時，HD 欄杆的線條比原圖細、邊緣比較銳利。原圖是放大後的雙線性取樣把黑邊糊寬，HD 圖本身解析度夠，不會糊寬。

#### 2. 載入時間

**原因**：218 張 HD 材質在 GL 執行緒上一張一張解 WebP、處理透明，再上傳。

**修正**：`MapRenderer` 建立時先把這張地圖的地面和模型材質從 HD 包讀進來（`MapRenderer::preload_hd_textures`）：

- `hd_pack::prepare_textures()` 開最多 8 條工作執行緒（`std::jthread`），每條讀檔、解 WebP、清透明、算 mipmap。做好一張就交回 GL 執行緒上傳，所以上傳和解碼是重疊的。最多同時等 2 × 執行緒數張，記憶體不會整批堆著。`ro::Vfs` 掛載完以後可以多執行緒同時讀（`ro_core/include/ro/grf.hpp` 的註解）。
- GL 呼叫只留在原本的執行緒；`GL_MAX_TEXTURE_SIZE` 也在開執行緒前先問好。
- 不透明的材質還是一層上傳，再用 `glGenerateMipmap`（GPU 做）。有透明的 68 張得在 CPU 算 mipmap 才能調 alpha，交給工作執行緒做。
- 儲存格式維持 `GL_RGBA8`。壓縮格式（BC7 等）可以把顯示卡記憶體降到 1／4，但要在打包時先編好，client 也要多一條讀取路線，這次沒做。
- 讀不到或解不開的路徑記在 `hd_skip_`，之後 `texture()` 直接讀原圖，不會再試一次。包關掉或沒有包時完全不走這條路。
- 單元測試：`ro_client/tests/hd_pack_test.cpp` 的 `prepare()`：24 張圖（其中 8 張壞檔）加一個不存在的路徑，1 條和 8 條執行緒的結果逐像素相同，每個路徑都回報一次；有透明的才建整串 mipmap；`ready` 丟例外時工作執行緒會停、例外會傳回呼叫端。

**數字**（從啟動到截圖結束，各跑三次，`<hd-tools>/measure.ps1`）：

| | 關 | 開 |
| --- | --- | --- |
| 修正前 | 3.3、3.0、3.0 s | 7.5、7.7、7.5 s |
| 修正後 | 3.1、2.8、3.0 s | 3.5、3.5、3.5 s |
| 行程私有記憶體（修正後） | 549–552 MB | 1,208–1,219 MB（修正前 1,200–1,220 MB） |

執行緒數的影響（用暫時的環境變數切換，量完已拿掉；當時透明處理還是舊的補色版，比現在慢一點）：1 條 7.9–8.6 s（CPU 多做 mipmap，比修正前還慢）、2 條 5.1–5.3 s、4 條 4.1–4.2 s、8 條 3.7 s、16 條和 24 條都是 3.6 s。所以上限訂 8（`hd_pack::worker_threads`）。

#### 3. 每張地圖的顯示卡記憶體

`ro_grf_tool map-textures --all-maps` 加了 `--per-map FILE`，輸出每張地圖自己用到的材質（同一張材質出現在幾張地圖就列幾次，[工具使用說明 §6.3](../guides/12-tools-usage.md#63-map-textures列出並解出地圖材質)）。用第三步解出來的原圖讀尺寸（10,942 張，3 張缺檔），每張地圖估：原圖寬 × 高 × 放大倍數² × 4 B × 4/3（mipmap），水面 32 張影格都算。這是推論值，沒有實際在顯示卡上量。

| 規則 | 中位數 | 第 90 百分位 | 最大 | > 512 MB | > 1 GB | > 2 GB |
| --- | --- | --- | --- | --- | --- | --- |
| 原圖 | 20 MB | 88 MB | 299 MB | 0 | 0 | 0 |
| 全部 4 倍 | 328 MB | 1,409 MB | 4,785 MB | 340 | 164 | 55 |
| 邊長上限 2048（> 512 的原圖改 2 倍） | 315 MB | 970 MB | 3,216 MB | 281 | 98 | 16 |
| 上限 2048＋每圖 1 GB（採用） | 250 MB | 702 MB | 1,023 MB | 197 | 0 | 0 |

全部 4 倍時最重的 10 張地圖，以及套用規則後：

| 地圖 | 材質 | 原圖 | 全部 4 倍 | 採用的規則 | 4 倍／2 倍／不放大 |
| --- | --- | --- | --- | --- | --- |
| `1@herbs` | 337 | 299 MB | 4,785 MB | 1,020 MB | 0／326／11 |
| `ba_2whs02` | 341 | 289 MB | 4,624 MB | 1,012 MB | 0／332／9 |
| `1@os_a` | 264 | 243 MB | 3,894 MB | 995 MB | 43／218／3 |
| `sp_os` | 264 | 243 MB | 3,894 MB | 995 MB | 43／218／3 |
| `ba_2whs01` | 288 | 243 MB | 3,892 MB | 932 MB | 27／253／8 |
| `jor_base` | 173 | 227 MB | 3,627 MB | 997 MB | 33／137／3 |
| `ra_temple` | 263 | 224 MB | 3,578 MB | 1,022 MB | 89／170／4 |
| `clb_kuma` | 225 | 220 MB | 3,517 MB | 1,023 MB | 100／122／3 |
| `1@os_b` | 233 | 219 MB | 3,505 MB | 893 MB | 42／188／3 |
| `1@wtgs` | 167 | 218 MB | 3,486 MB | 986 MB | 56／108／3 |

幾張常去的地圖（全部 4 倍 → 採用的規則）：`prontera` 780 → 660 MB、`payon` 1,133 → 992 MB、`izlude` 989 → 792 MB、`aldebaran` 760 → 676 MB、`geffen` 630 → 542 MB、`verus01` 2,297 → 1,009 MB、`lighthalzen` 1,867 → 1,023 MB。普隆德拉本身不到 1 GB，會變少是因為有些材質也給其他超標的地圖用（見下面第三點）。

**採用的規則**（`tools/hd/build_hd_pack.py` `plan_scales`）：

1. `--max-side 2048`（預設，原本是 4096）：放大 4 倍後寬或高超過 2048 的材質改做 2 倍，2 倍還超過就不放大（client 讀原圖）。全部地圖裡是 355 張 512／1024 邊長的圖改 2 倍，`ilus_h_37.bmp`（2048²）不放大。
2. `--budget-mb 1024`（預設，`0` 關掉）：每張地圖估出來超過 1 GB 時，從最大的材質開始一張張由 4 倍改 2 倍；全部都是 2 倍還超過，再從最大的開始改成不放大，直到不超過。
3. 同一張材質給好幾張地圖用時，取其中最低的倍數。所以預算只對這次要做的地圖算：`--map prontera` 單做時普隆德拉是 780 MB，全部 4 倍；`--all-maps` 時會降到 660 MB。
4. 2 倍的做法是把 4 倍結果（顏色校正後）用 2×2 平均縮一半，跟 client 的 mipmap 濾波相同，細欄杆的覆蓋率不會掉。快取鍵多一個 `|x2`，4 倍的快取照樣能用。

套用後全部地圖：4 倍 8,954 張、2 倍 1,974 張、不放大 14 張，放大後共 10,927M 像素（全部 4 倍是 17,660M）。用第三步 quality 90 的實測比例（每像素 0.164 B）推算，包約 1.8 GB（推論）。

為什麼選 1 GB：這次需求裡舉的例子就是 1 GB，套用後沒有地圖超過，常去的城鎮也大多還是 4 倍（上表）。另外算過更小的預算：768 MB 時 4 倍 7,846 張、2 倍 3,044 張、不放大 52 張；512 MB 時 6,108／4,546／288 張，中位數 187 MB。預設值寫在 `build_hd_pack.py`，顯示卡小的使用者可以自己改小。

client 端沒有另外加上限：只要包是用預設值做的，每張地圖就不會超過 1 GB；`ro::fit_texture` 照舊只在超過 `GL_MAX_TEXTURE_SIZE` 時減半。

驗證：`--max-side 512 --limit 6` 跑普隆德拉前 6 張，5 張 256 邊長的圖做成 2 倍（512），128×512 那張因為 2 倍也超過 512 而略過，包內 5 個檔案。普隆德拉用預設值重做，250 張全部命中快取（0.73 秒），包跟第三步的逐位元組相同（25,158,767 B），已放回 `assets/hd/prontera-hd.grf`。

#### 4. 移動時閃爍

本機的 rathena 這次沒有在跑（`docker ps` 只看到別的專案），沒辦法連線走動，改成離線讓鏡頭動：每種模式拍 8 張，鏡頭每張轉一點或拉近一點，比較相鄰影格。

- `syaw`：`--yaw 0, 0.05, …, 0.35`（每張 0.05°，畫面大多移動不到 1 像素）
- `szoom`：`--distance 400, 399.75, …`（每張 0.25）
- `yaw`、`zoom`：每張 0.3° 和 1.5（大一點的移動）
- `nyaw`：距離 150，每張轉 0.05°

指標：d1 是相鄰影格的平均絕對差，d2 是二階差 |f(t−1) − 2f(t) + f(t+1)| 的平均。平順的移動 d2 小；閃爍或鋸齒會讓 d2 變大。另外算每張圖的 Laplacian 平均值（lap，代表畫面有多少細節）。腳本是 `…/fix/shimmer.py`，影格在 `…/fix/motion/`。

| 序列 | 區域 | 關 d1／d2 | 開 d1／d2 | d2 ÷ lap（關／開） |
| --- | --- | --- | --- | --- |
| syaw | 地面 | 5.06／3.73 | 3.77／2.34 | 0.140／0.128 |
| syaw | 花圃＋欄杆 | 3.57／3.03 | 3.07／2.62 | 0.074／0.074 |
| syaw | 噴水池 | 2.85／2.80 | 2.63／2.52 | 0.122／0.118 |
| szoom | 地面 | 3.72／2.21 | 2.76／1.43 | 0.083／0.078 |
| szoom | 花圃＋欄杆 | 2.61／2.31 | 2.22／2.03 | 0.056／0.057 |
| nyaw（距離 150） | 地面 | 2.43／1.39 | 2.28／1.50 | 0.164／0.139 |
| nyaw（距離 150） | 花圃＋欄杆 | 2.26／1.94 | 2.00／1.68 | 0.080／0.070 |

開 HD 後，每一組的影格間變化都比原圖小或差不多，沒有看到閃爍。推論：HD 圖在遠處用的是小 4 倍的 mipmap 層（解析度跟原圖相當），近處則是放大後比原圖平滑，兩邊都不會比原圖更容易閃。所以沒有加 mip bias 或各向異性過濾。各向異性過濾會讓斜看的地面更清楚，但也可能更容易閃，要做的話開關兩邊都要一起測。連線時真的走動和轉鏡頭還沒測。

#### 關掉時跟 main 一樣

用 main 的 `<repo>/build/ro_client/Release/ro_client.exe` 和這個分支的 client（`--hd-pack off`，以及 `--hd-pack-dir` 指到空資料夾）比對截圖：

- 預設、距離 150、距離 100：逐像素相同（距離 150 有一次在角色腳邊差了 6 個像素，再跑三次都是 0，推論是角色動畫的時間差）。
- `--cell 100,240`（有煙囪的煙）和 `--cell 100,240 --distance 250 --pitch 85`：只有煙和左下角一小塊不同，而 main 自己連跑兩次也在同樣的位置不同，所以是畫面本身每次不一樣，不是這次的改動。

#### 比對圖（`…/fix/final/`）

| 檔名 | 內容 |
| --- | --- |
| `1_default_full.png` | 預設鏡頭整張，左到右：關、修正前、修正後（縮成一半） |
| `2_default_fence_rail.png` | 花圃下緣欄杆，上到下：關、修正前、修正後（放大 4 倍） |
| `3_default_fence_right.png` | 右邊花圃和欄杆，關、修正前、修正後 |
| `4_default_ground.png` | 預設距離的石板路，關、修正前、修正後（不透明的材質，修正前後相同） |
| `5_near150_fence_flowers.png` | 距離 150 的花圃角落，關、修正後 |
| `6_d100_ground.png` | 距離 100 的石板路，關、修正前、修正後 |
| `7_top_tree_roof.png` | 往下看磚地和樹，關、修正前、修正後 |
| `8_default_tree.png` | 預設距離的樹，關、修正後 |

「修正前」是第三步的同一個包、同一個鏡頭、修正前的 client 拍的（`hd3/shots/pre_on_1.bmp`、`d100_G.bmp`、`top_G.bmp`）。距離 150 和預設距離看樹這兩組，第三步沒拍過，所以只有關和修正後。

#### 看圖的結論

- 欄杆：預設距離下修正後跟原圖一樣黑、一樣實，這是這次最明顯的改善。拉近時 HD 的欄杆比原圖細而銳利。
- 樹：輪廓跟原圖一樣，沒有破洞；樹葉比原圖平滑、對比弱一點。
- 地面、牆、屋頂：這次沒有動到不透明材質，跟第三步一樣。拉近（距離 100–150）清楚很多，預設距離差別不大，石板有點水彩感。
- 載入只比關掉多 0.5 秒左右。行程記憶體多約 660 MB，顯示卡記憶體估 780 MB，都跟第三步一樣。

[回開發與驗證索引](README.md)
