# 518 RO 資源包（GRF／GPF／RGZ／THOR）開源解包與讀取工具整理

> 初稿：2022-05｜最近更新：2026-12-04（補記 2026-10-02 twRO 官方安裝包解包實測）

RO 的主資源封存格式為 `.grf`（Gravity Resource File），官方更新包另有 `.gpf` 與 `.rgz`，私服更新器常用 `.thor`。格式二進位規格見 [research/ragnarokresearchlab/file-formats/GRF-RGZ.md](../55-upstream/559-ragnarokresearchlab/file-formats/GRF-RGZ.md) 與 [clients/roBrowserLegacy/loaders-and-file-formats.md](../55-upstream/551-roBrowserLegacy/loaders-and-file-formats.md) §1。

以下依使用情境並列整理跨平台命令列（CLI）、圖形介面檢視器（GUI）與各語言程式庫。

---

## 1. 跨平台命令列與服務工具（macOS／Linux／Windows 原生可用）

適合不開虛擬機，直接在 macOS 終端機解包、掛載或按需讀取 `data.grf`：

| 工具 | 語言 | 開源位置 | 支援格式與特色 |
| --- | --- | --- | --- |
| [ROPA](https://github.com/p2k/ropa) | Go | `p2k/ropa` | 讀寫 GRF（含 zlib、DES／mixcrypt 解密）；原生支援韓文 `EUC-KR`（CP949）檔名轉換；內建 **WebDAV 伺服器模式**，可不將數十萬小檔解至硬碟，直接掛載成虛擬目錄瀏覽與複製 |
| [ZExtractor](https://github.com/zhad3/zextractor) | C++ | `zhad3/zextractor` | 批次解包 `.grf`、`.gpf`、`.thor`；支援以逗號指定多檔依優先序疊加解出（如 `rdata.grf,data.grf`）、清單過濾、大小寫與韓文／ASCII 路徑控制 |
| roBrowser RemoteClient | Rust / JS / PHP | [Rust 版](https://github.com/Flux159/roBrowserLegacy-RemoteClient-Rust)、[JS 版](https://github.com/FranciscoWallison/roBrowserLegacy-RemoteClient-JS)、[PHP 版](https://github.com/MrAntares/roBrowserLegacy-RemoteClient-PHP) | 將 `data.grf` 轉為本地 HTTP 檔案服務，透過路徑請求即時解壓單檔，適合邊查邊取或供給自製開發工具 |

---

## 2. 圖形介面檢視與轉檔工具（GUI）

適合瀏覽目錄結構、即時預覽影像與模型、匯出 PNG 或反編譯 `.lub`：

| 工具 | 語言／框架 | 開源位置 | 平台限制 | 核心功能 |
| --- | --- | --- | --- | --- |
| [GRF Editor](https://github.com/Tokeiburu/GRFEditor)（附 `GrfCL`） | C# / WPF | `Tokeiburu/GRFEditor` | Windows 原生（macOS 需經 Whisky／CrossOver／VM） | 支援 `.grf`（含 `0x200` 與 4GB+ 的 **`0x300` 64-bit**）、`.gpf`、`.thor` 打包與解包；內建 `SPR/ACT` 動畫、`RSM/GND/RSW` 3D 預覽與 **`.lub` 反編譯器**；附命令列工具 `GrfCL.exe` |
| [ActEditor](https://github.com/Tokeiburu/ActEditor) | C# / WPF | `Tokeiburu/ActEditor` | 同上 | 專職檢視與拆解紙娃娃 `SPR + ACT + PAL`；可查看每幀 Anchor 座標並將動作序列匯出為 PNG／GIF |
| [BrowEdit3](https://github.com/Borf/BrowEdit3) | C++ / OpenGL | `Borf/BrowEdit3` | Windows 為主 | 直接掛載 `data.grf` 檢視與編輯 `RSW／GND／RSM／RSM2` 3D 地圖 |
| [io_scene_rsw](https://github.com/cmbasnett/io_scene_rsw) | Python（Blender 外掛） | `cmbasnett/io_scene_rsw` | 跨平台（隨 Blender） | 將解出的 `.rsw`／`.gnd`／`.rsm` 匯入 Blender，再轉存為 `.glb`（glTF 2.0） |

---

## 3. 各語言開源函式庫與本機現成實作

適合不落地解壓大量小檔，直接在自製轉檔腳本或引擎虛擬檔案系統（VFS）中按需抽取：

### 3.1 本機 Submodule 已收錄的實作

| 語言 | 本機相對路徑 | 支援範圍與說明 |
| --- | --- | --- |
| JavaScript（含 WASM） | `upstream/roBrowserLegacy/src/Loaders/GameFile.js`、`GameFileDecrypt.js`、`wasm/gameFileDecrypt.wat` | 支援 GRF **`0x200` 與 `0x300`（64-bit offset）**、`"Master of Magic"` 與 `"Event Horizon"` 簽章、混合與檔頭 DES 解密 |
| C++ | `upstream/rathena/src/common/grfio.cpp`、`upstream/Hercules/src/common/grfio.cpp` | 伺服器端 `mapcache` 用來從 GRF 讀取地圖與水位資料的實作，僅支援 `0x1xx` 與 `0x2xx` |
| Perl | `upstream/openkore/tools/rgz.pl`、`upstream/openkore/tools/patch.pl` | 處理官方 `.rgz` 更新包與更新檔解包 |

### 3.2 外部獨立函式庫

| 語言 | 套件／專案 | 說明 |
| --- | --- | --- |
| Go | [t-kky/rag](https://github.com/t-kky/rag) | 將 GRF 封裝為 Go 標準庫 `io/fs.FS` 虛擬檔案系統介面 |
| C / C++ | [L1nkZ/raglib](https://github.com/L1nkZ/raglib)、[MagicalTux/grf](https://github.com/MagicalTux/grf) | `raglib` 為跨平台現代 C++ 資源解析庫（含 GRF/GPF/SPR/ACT/GND）；`MagicalTux/grf` 為早期經典 `libgrf` 與 `grfbuilder` |
| JS / TS | [vthibault/grf-loader](https://github.com/vthibault/grf-loader)、[EmanuelJr/grf-reader](https://github.com/EmanuelJr/grf-reader) | Node.js 與瀏覽器可用的獨立 GRF `0x200` 讀取套件 |
| C# / .NET | `GRF.Core`（內含於 [Tokeiburu/GRFEditor](https://github.com/Tokeiburu/GRFEditor)）、[arminherling/GRF](https://github.com/arminherling/GRF) | `GRF.Core` 的 `GrfHolder` API 功能最完整；`arminherling/GRF` 為輕量讀取庫 |
| Rust | [vE5li/korangar](https://github.com/vE5li/korangar)、[kindraywind/rustnarok-client](https://github.com/kindraywind/rustnarok-client) | 內建執行期直接掛載與解壓 GRF 的 Rust 模組 |

---

## 4. 解包實務注意事項

1. **4GB 以上新版 GRF（版本 `0x300`）相容性**：
   - 傳統 GRF `0x200` 使用 32-bit offset，單檔超過 4GB 的新版官方 `data.grf` 會改用 64-bit offset 的 **`0x300`** 格式。
   - 早期工具（如 `MagicalTux/grf`、伺服器端 `grfio.cpp`、`vthibault/grf-loader`）只支援至 `0x200`；若遇 `0x300` 檔案，需使用新版 `GRFEditor` 或參照 `upstream/roBrowserLegacy/src/Loaders/GameFile.js` 的 `0x300` 解析分支。
2. **macOS APFS 的韓文路徑編碼問題**：
   - GRF 檔表內的韓文路徑為 **CP949（EUC-KR）** 位元組（如 `data\sprite\인간족\...`），而 macOS APFS 要求合法 UTF-8 且採 NFD 正規化。
   - 若使用未做字元集轉換的舊工具直接解壓至磁碟，會產生亂碼檔名或寫檔失敗。在 macOS 上建議選用支援 `EUC-KR → UTF-8` 轉碼的工具（如 `ROPA`），或不解壓落地、直接於記憶體 VFS 中以原始位元組／正規化索引讀取。
3. **多包覆蓋優先序**：
   - 官方與私服常同時存在多個封存檔（如 `rdata.grf`、`data.grf`，順序定義於 `DATA.INI`）。批次解包時需注意優先序，避免舊檔覆蓋新檔（見 [client-research/04-client-internals.md](../52-client/524-client-internals.md)）。
4. **私服自訂加密限制**：
   - 官方原版 `data.grf`／`rdata.grf` 僅使用標準混合／檔頭 DES，上述開源工具皆可解開；若為私服自行修改金鑰或加殼加密的 GRF（在 `GameFile.js` 會觸發非標準加密警告），開源工具預設不提供破解支援。


## 5. twRO 官方安裝包解包實測（2026-12-04）

使用 GNJOY 官方 CDN 的 `RAGNAROK_261002.exe`。包名日期為 **2026-10-02**，CDN 回應的 `Last-Modified` 為 **2026-10-06 07:48:01 UTC**。2026-12-04 查詢時，CDN 的 `Content-Length` 為 **4,153,946,520 bytes**，與本機已下載檔案相同。本機檔案時間為 **2026-12-04 12:04:16 UTC+8**。這些是封裝和下載來源的時間，尚未辨識遊戲執行檔建置版本或對應的 `PACKETVER`。 [GNJOY 官方下載頁](https://ro.gnjoy.com.tw/Download) · [官方 CDN 安裝包](https://twcdn.gnjoy.com.tw/ragnarok/Client/RAGNAROK_261002.exe)

### 5.1 封裝與解包工具

外層是 Windows 自解壓 EXE，內嵌單卷 solid RAR。macOS arm64 上的 7-Zip `7zz 26.01` 能列出檔案，但解包時回報 `Unsupported Method`。改用 `unar 1.10.7` 成功取得 Inno Setup 主檔和三個同目錄的資料分片。

| 外層 RAR 內容 | 大小（bytes） | 解包後檔案時間（UTC+8） |
| --- | ---: | --- |
| `Ragnarok_Setup.exe` | 2,306,664 | 2026-10-02 12:07:14 |
| `Ragnarok_Setup-1.bin` | 2,097,703,680 | 2026-10-02 11:42:46 |
| `Ragnarok_Setup-2.bin` | 2,100,000,000 | 2026-10-02 11:43:08 |
| `Ragnarok_Setup-3.bin` | 561,128,948 | 2026-10-02 11:43:18 |

內層實際是 **Inno Setup 6.4.2（Unicode）**。本機 Homebrew `innoextract 1.9` 的 `--version` 顯示支援至 Inno Setup 6.0.5。對本包執行列檔時先報 `Unexpected setup data version: 6.4.2`，隨後在讀取 setup headers 時失敗。

實際從 GitHub clone 的是 [`luducat/luducat-innoextract` fork](https://github.com/luducat/luducat-innoextract)。原始碼固定於 [`5844ad62030e020f9b97042023b8672032065bb8`](https://github.com/luducat/luducat-innoextract/commit/5844ad62030e020f9b97042023b8672032065bb8)（2026-11-04，`Keep the stored wall clock for local file times`）。本次以 CMake 4.3.4、AppleClang 21.0.0、Homebrew 依賴，在暫存目錄編譯 Release 版。產物回報 `innoextract 5844ad6`，支援 Inno Setup 1.2.10 至 7.1.0。GitHub 的 [上游 PR #202](https://github.com/dscharrer/innoextract/pull/202) 是查詢 6.4.2 相容性的參考，本次直接編譯 fork 的固定 commit。

### 5.2 重跑指令（macOS arm64）

以下使用 macOS 內建的 `curl`、`shasum`、`git`，以及 `unar`、CMake、Homebrew Boost 和 xz。第一次執行可先確認工作目錄所在的磁碟有至少 14 GiB 可用空間，供下載檔、兩層解包產物和建置檔共存。按順序執行以下步驟。

#### 1. 從官方 CDN 下載並確認檔案

```sh
twro_dir=/tmp/twro_work
twro_url=https://twcdn.gnjoy.com.tw/ragnarok/Client/RAGNAROK_261002.exe
twro_archive="$twro_dir/RAGNAROK_261002.exe"
mkdir -p "$twro_dir"

curl -fLsSI "$twro_url"
curl -fL -C - -o "$twro_archive" "$twro_url"
stat -f '%z bytes' "$twro_archive"
shasum -a 256 "$twro_archive"
```

這個 CDN 網址來自 GNJOY 官方下載頁提供的下載資訊。`curl -C -` 依本機檔案長度續傳中斷的下載。已有完整檔案時，直接執行 `stat` 和 `shasum`。預期檔案大小為 `4153946520` bytes，SHA-256 應與 §5.3 的紀錄一致，核對後再進入解包步驟。 [GNJOY 官方下載頁](https://ro.gnjoy.com.tw/Download)

#### 2. 用 unar 解開外層 RAR

```sh
mkdir -p "$twro_dir/unrar-stage"
unar -D -o "$twro_dir/unrar-stage" "$twro_archive"
ls -lh "$twro_dir/unrar-stage"
```

輸出包含 `Ragnarok_Setup.exe` 和 `Ragnarok_Setup-1.bin` 至 `Ragnarok_Setup-3.bin`。這四個檔案要放在同一目錄並保留原名，內層工具會用主檔自動定位三個分片。

#### 3. 編譯支援 Inno Setup 6.4.2 的 innoextract

```sh
inno_commit=5844ad62030e020f9b97042023b8672032065bb8

git init "$twro_dir/innoextract-src"
git -C "$twro_dir/innoextract-src" fetch --depth 1 \
  https://github.com/luducat/luducat-innoextract.git "$inno_commit"
git -C "$twro_dir/innoextract-src" checkout --detach FETCH_HEAD

cmake -S "$twro_dir/innoextract-src" -B "$twro_dir/innoextract-build" \
  -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH=/opt/homebrew
cmake --build "$twro_dir/innoextract-build" -j 8

inno_bin="$twro_dir/innoextract-build/innoextract"
"$inno_bin" --version
```

版本應顯示 `innoextract 5844ad6`。後續用這個絕對路徑呼叫工具，避免 shell 從 `PATH` 找到 Homebrew 的 1.9 版。

#### 4. 列出內層索引並只解出資源

```sh
twro_setup="$twro_dir/unrar-stage/Ragnarok_Setup.exe"
"$inno_bin" -l -m -s "$twro_setup" > "$twro_dir/installer-files.txt"
rg -i '^app/(data\.grf$|data0\.grf$|event\.grf$|System/)' \
  "$twro_dir/installer-files.txt"
"$inno_bin" -e -m -d "$twro_dir/resources" \
  -I app/data.grf -I app/data0.grf -I app/event.grf -I app/System "$twro_setup"
```

#### 5. 取得資源根目錄並核對產物

```sh
twro_assets="$twro_dir/resources/app"
ls -lh "$twro_assets"/*.grf
find "$twro_assets/System" -type f -name '*.lub' | wc -l
shasum -a 256 "$twro_assets"/data.grf "$twro_assets"/data0.grf "$twro_assets"/event.grf
```

預期得到三個 GRF 和 32 個 `.lub`，GRF 雜湊列於 §5.3。`$twro_assets` 就是資源根目錄。VFS 測試直接使用其中的 GRF 路徑，資料表工具可讀同層的 `System/`。例如地圖的 `.rsw`、`.gnd`、`.gat` 和模型仍由 VFS 從 GRF 依路徑讀取。若要長期保留，將整個 `resources/app` 複製到本機資源目錄並保留目錄結構，因為 `/tmp` 可能被系統清理。

### 5.3 產出與校驗

解包時的輸出位置是 `/tmp/twro_work/resources/app`。最終資源已移到本專案的 `assets/twro/`，總計約 4.0 GiB，包含 3 個 GRF 和 32 個 `.lub`。根目錄 `.gitignore` 已排除 `/assets/twro/`。原始安裝包與 Setup 分片仍留在 `/tmp/twro_work/`。GRF 保留封存原檔供 VFS 測試，包內素材未逐檔展開。下列時間取自解包後檔案的本機顯示值，採 UTC+8，表示封裝保留的檔案時間。

| GRF | 檔案時間（UTC+8） | 大小（bytes） | 格式 | 索引驗證 |
| --- | --- | ---: | --- | --- |
| `data.grf` | 2026-10-02 19:39:30 | 2,172,616,301 | `0x300`，`Event Horizon` | 解壓索引並讀到 156,800 筆，含 RSW、GND、GAT、RSM／RSM2、BMP／TGA、SPR／ACT 和 LUB |
| `data0.grf` | 2025-03-10 20:30:24 | 2,123,919,641 | `0x102`，`Master of Magic` | 依 1.x 表格記錄長度掃到索引末端，共 92,065 筆 |
| `event.grf` | 2021-12-09 23:12:56 | 5,833,135 | `0x102`，`Master of Magic` | 依 1.x 表格記錄長度掃到索引末端，共 43 筆 |

`0x300` 也出現在約 2.0 GiB 的封存檔。載入器應使用檔頭版本判斷格式。要讀取本批三個 GRF，還要實作 `0x102` 的檔表及項目解碼。這次對兩個 `0x102` 封存檔的檢查範圍是檔頭和索引結構。 [GRF 1.x／2.0 檔表規格](https://z0q.neocities.org/ragnarok-online-formats/grf/)

```text
3d4202eb52b885b94b4e84b40ae5669b97d0c3649a8302f2246d0d1af0e1dc71  RAGNAROK_261002.exe
0565853edc5ad4b70e8ad705f5bc88c1af5624ee1b7a252fa81030d2ea813cc6  data.grf
913402ace1d3c67818b4f070650a07eb157a6d62df9e394d596d59b4c7e6678a  data0.grf
7fff4e0eececd10df9a9c4f83b70d78dc4dbb99c5ece64b117df7db8a2f85575  event.grf
```

### 5.4 System 檔案清單

`file` 確認以下 32 個 `.lub` 都是 **Lua 5.1 bytecode**。檔案時間與大小以實際解包產物為準。

| 路徑 | 檔案時間（UTC+8） | 大小（bytes） |
| --- | --- | ---: |
| `System/achievement_list.lub` | 2023-07-10 19:42:38 | 125,587 |
| `System/ChangeMaterial.lub` | 2024-09-19 20:10:50 | 17,204 |
| `System/CheckAttendance.lub` | 2026-10-02 19:38:58 | 2,105 |
| `System/iteminfo.lub` | 2022-12-07 23:38:40 | 5,823,514 |
| `System/iteminfo_f.lub` | 2022-12-07 23:38:42 | 2,833 |
| `System/iteminfo_new.lub` | 2026-10-02 19:39:28 | 9,037,706 |
| `System/LuaFiles514/MsgString.lub` | 2021-12-09 23:13:28 | 2,163 |
| `System/LuaFiles514/OptionInfo.lub` | 2021-12-09 23:13:28 | 1,957 |
| `System/mapInfo.lub` | 2026-10-02 19:38:14 | 147,026 |
| `System/monster_size_effect.lub` | 2021-12-09 23:13:28 | 101,902 |
| `System/monster_size_effect_new.lub` | 2026-10-02 19:38:14 | 171,985 |
| `System/OngoingQuestInfoList.lub` | 2021-12-09 23:13:28 | 1,047,827 |
| `System/OngoingQuestInfoList_Sakray.lub` | 2021-12-09 23:13:28 | 1,269,972 |
| `System/OngoingQuestInfoList_True.lub` | 2026-10-02 19:39:22 | 2,248,204 |
| `System/PetEvolutionCln.lub` | 2026-10-02 19:37:36 | 13,509 |
| `System/PrivateAirplane_True.lub` | 2026-04-10 00:11:52 | 12,449 |
| `System/QuestClassificationInfo.lub` | 2025-03-06 19:57:50 | 2,044 |
| `System/RecommendedQuestInfoList.lub` | 2021-12-09 23:13:28 | 957 |
| `System/RecommendedQuestInfoList_True.lub` | 2025-10-01 23:12:06 | 10,653 |
| `System/Rune/itemDecom.lub` | 2025-10-01 23:06:22 | 61,413 |
| `System/Rune/rune_desc.lub` | 2026-10-02 19:37:36 | 5,401 |
| `System/Rune/rune_info.lub` | 2026-10-02 19:37:36 | 5,529 |
| `System/Rune/runeset_desc.lub` | 2025-10-01 23:06:22 | 9,377 |
| `System/Rune/runeset_info.lub` | 2026-10-02 19:37:36 | 16,016 |
| `System/Rune/runeset_reward.lub` | 2026-10-02 19:37:36 | 4,205 |
| `System/Rune/runesystem_f.lub` | 2026-10-02 19:37:38 | 6,738 |
| `System/Rune/runeSystem_table.lub` | 2025-10-01 23:06:22 | 37,596 |
| `System/Rune/runesystemid.lub` | 2026-10-02 19:37:36 | 3,980 |
| `System/Rune/runesystemInfo.lub` | 2026-10-02 19:37:38 | 370 |
| `System/spopup.lub` | 2026-04-10 00:13:14 | 2,065 |
| `System/tipbox.lub` | 2026-10-02 19:39:06 | 1,240,050 |
| `System/Towninfo.lub` | 2026-04-10 00:12:50 | 18,869 |
