# 252 ro_core 設計

`ro_core` 是整個專案的 C++20 靜態函式庫，負責兩件事：讀懂 RO 的資源檔，以及跟伺服器說同一種封包。它不開視窗、不碰 OpenGL，所以 [ro_studio](254-ro-studio-design.md)、[ro_client](253-ro-client-design.md)、[命令列工具](256-command-line-tools-design.md) 都能共用。

全部程式的建置總覽在 [251](251-programs-overview-and-build.md)，整個專案的先後順序在 [202](../202-from-research-to-programs.md)。

## 1. 用途與範圍

| 區塊 | 做什麼 | 主要檔案（`ro_core/include/ro/`） |
| --- | --- | --- |
| 資源包 | 讀寫 GRF，把多個 GRF 和資料夾疊成一個虛擬檔案系統 | `grf.hpp`、`grf_writer.hpp` |
| 圖檔與動畫 | SPR、PAL、ACT、BMP、TGA、WebP、STR，並能在 CPU 上畫成點陣圖 | `sprite.hpp`、`sprite_raster.hpp`、`texture.hpp`、`texture_hd.hpp`、`str.hpp` |
| 地圖 | GAT、GND、RSW、RSM／RSM2，組成一張完整場景 | `gat.hpp`、`gnd.hpp`、`terrain.hpp`、`rsw.hpp`、`rsm*.hpp`、`map_scene.hpp` |
| 3D 單位 | Granny 2（`.gr2`）模型、貼圖和骨架動畫 | `gr2.hpp` |
| 角色外觀 | 紙娃娃疊圖、外觀表查詢 | `paperdoll.hpp`、`appearance.hpp` |
| 封包 | 編解碼、長度表、切封包 | `packets_gen.hpp`、`protocol.hpp` |
| 連線 | login、char、map 三段連線，選角、建角、PIN | `net.hpp`、`char_select.hpp`、`char_manage.hpp`、`pincode.hpp` |
| 音樂對照 | 地圖名稱對 BGM 檔名 | `mp3_table.hpp` |

不在範圍內：視窗、OpenGL、播放聲音、Lua 執行環境、遊戲規則。`.lub` 資料表由 `ro_lub_dump` 先轉成 JSON，`ro_core` 只讀轉好的結果，做法見 [257](257-data-generators-design.md)。

## 2. 需求與限制

- **輸入檔不可信。** 使用者會放來源不同的 GRF，也有壞檔。每個計數、偏移和大小都要先檢查範圍才配置記憶體，壞檔要丟例外或記錄成略過，不能當掉。
- **路徑一律用 UTF-8。** GRF 裡的檔名是 CP949（韓文），讀進來就轉成 UTF-8、小寫、`/` 分隔。解不開的位元組用 `%XX` 保留，不會消失，也不會跟別的檔名撞在一起。
- **只支援一個封包版本。** `PACKETVER` 固定 20260219（Main），理由見 [106](../../1-guide/106-version-matrix.md)。
- **Windows 和 Linux 都要能編。** Windows 用 Win32 的檔案對應與 Winsock，其他平台用 `mmap`、BSD socket 和 Iconv。
- **不附遊戲檔。** 測試自己造資料；需要真實資源的檢查，找不到檔案時就略過。

## 3. 架構與資料流

```mermaid
flowchart LR
    subgraph IN["輸入"]
        GRF["data0.grf／data.grf<br/>HD 材質包／資料夾"]
        TAB["appearance_db.json"]
        YAML["protocol/packets.yaml"]
        LEN["packet_lengths_20260219.txt"]
        SRV["伺服器 TCP"]
    end
    GRF --> VFS["GrfArchive → Vfs<br/>路徑 → bytes"]
    VFS --> DEC["各格式解析器<br/>read_spr／read_act／read_gnd…"]
    DEC --> SCENE["MapScene<br/>load_map_scene"]
    DEC --> DOLL["compose_character<br/>→ DrawCommand"]
    TAB --> APP["AppearanceDb::resolve"]
    APP --> DOLL
    DOLL --> RAS["rasterize → RasterImage"]
    YAML -->|"gen_packets.py"| GEN["packets_gen.*"]
    GEN --> PROTO["protocol.hpp<br/>encode_*／decode_*"]
    LEN --> READ["PacketReader"]
    SRV <--> CONN["Connection"]
    CONN --> READ
    READ --> PROTO
    SCENE --> OUT["ro_client／ro_studio／工具"]
    RAS --> OUT
    PROTO --> OUT
```

資源那條線是純函式：吃 `std::span<const std::byte>`，吐出結構，不自己開檔。只有 `Vfs` 和 `load_map_scene` 知道檔案在哪裡。這樣測試可以直接餵一段位元組，工具也能換掉資料來源。

連線那條線從登入到進地圖：

```mermaid
sequenceDiagram
    participant C as ro_core
    participant L as login
    participant H as char
    participant M as map
    C->>L: CA_LOGIN（帳號、密碼）
    L-->>C: AC_ACCEPT_LOGIN（兩組 login id、char server 清單）
    C->>H: CH_ENTER
    H-->>C: 4 bytes account id（沒有封包 ID）、角色清單、PIN 狀態
    opt 伺服器要求 PIN
        C->>H: 依種子換過的 PIN
    end
    C->>H: CH_SELECT_CHAR
    H-->>C: HC_NOTIFY_ZONESVR（map server 位址）
    C->>M: CZ_ENTER2
    M-->>C: ZC_ACCEPT_ENTER、ZC_NPCACK_MAPMOVE
    C->>M: CZ_NOTIFY_ACTORINIT（地圖載入完成）
```

封包內容和出處見 [535](../../5-research/53-server/535-m1b-packets-20260219.md)。

## 4. 主要模組與關鍵資料結構

### 4.1 GRF 與虛擬檔案系統

`GrfArchive` 用唯讀記憶體對應開檔，不會把幾 GB 的檔案讀進記憶體。支援的版本：

| 項目 | 0x1xx | 0x200 | 0x300 |
| --- | --- | --- | --- |
| 偏移 | 32 位元 | 32 位元 | 64 位元 |
| 檔案表位置 | 表偏移 + 46 | 表偏移 + 46 | 表偏移 + 50 |
| 每筆固定欄位 | 17 bytes | 17 bytes | 21 bytes |
| 檔名 | 有加擾，要先解 | 明文 | 明文 |
| 大小欄位 | 要扣固定值還原 | 直接用 | 直接用 |

簽章收 `Master of Magic` 和 `Event Horizon` 兩種。標頭 46 bytes，表偏移在 30、種子在 34、檔案數在 38、版本在 42；0x300 以外，真正的檔案數是「檔案數 − 種子 − 7」。

加密只看每筆的旗標：1 是檔案，2 是整段混合加密，4 是只加密檔頭。解法是 GRF 自己的單回合 DES（`ro_core/src/grf_cipher.hpp`），金鑰全為 0。

讀檔上限：檔案表、單一檔案的壓縮資料和解開後的大小都是 256 MiB，另外檢查 zlib 解壓比例不超過 1032:1 加 64 bytes。格式不對的單筆會跳過並計入 `skipped_entries()`，不影響其他檔案。

`Vfs` 把來源依掛載順序疊起來，後掛的優先：

```cpp
ro::Vfs files;
files.mount(ro::GrfArchive{...});      // 先掛：底層
files.mount(ro::GrfArchive{...});      // 後掛：蓋過前面的同名檔
files.mount_directory("overrides");    // 資料夾也可以
auto bytes = files.read("data/prontera.gat"); // 找不到是 nullopt
```

資料夾來源會檢查解析後的路徑仍在資料夾內。大小寫不同但同名的檔案固定選相對路徑最小的那個，結果不會因機器而變。掛載要在開執行緒之前做完，之後多個執行緒可以同時 `read()`。

`GrfWriter` 寫 0x200 或 0x300（預設 0x300），zlib 等級預設 6，不加密。它先寫到 `輸出檔.partial`，`finish()` 成功才改名；中途失敗會刪掉暫存檔，已經存在的輸出檔不會被覆蓋。

### 4.2 圖檔、調色盤與動畫

| 格式 | 讀取函式 | 要點 |
| --- | --- | --- |
| SPR | `read_spr` | 支援 1.1、2.0、2.1。2.1 的索引色圖用「`00` 加長度」壓縮連續的透明像素。全彩圖存的是 ABGR，而且由下往上。檔尾 1024 bytes 是調色盤，索引 0 透明 |
| PAL | `read_pal` | 剛好 1024 bytes，256 色 × RGBA |
| ACT | `read_act` | 支援 2.0–2.5。2.1 起有音效名、2.2 起有每個動作的間隔、2.3 起有錨點、2.4 起縮放分成 x 與 y、2.5 起多了寬高 |
| BMP／TGA | `read_map_texture` | BMP 可把洋紅（R、B > 230，G < 20）當透明；TGA 支援 RLE、調色盤和灰階 |
| WebP | `read_webp` | 只給 HD 材質包用，解碼器來自 libwebp |
| STR | `read_str`、`str_pose` | 版本值要等於 `0x94`；特效檔，每層一串關鍵影格 |

ACT 的時間單位是 **24 ms**。沒有間隔表時，每格預設 150 ms。三份來源說法不同，為什麼選 24 見 [525](../../5-research/52-client/525-rendering-and-timing.md)。

解析後的動畫是這個樣子：

```text
Animation
  actions[]            動作 × 8 個方向
    interval           乘 24 就是每格毫秒數
    frames[]
      layers[]         位置、圖號、鏡像、顏色、縮放、角度
      anchors[]        對齊點（ACT 2.3 起）
      sound            sounds[] 的索引，-1 是沒有
  sounds[]
```

`rasterize()` 把一串 `DrawCommand` 在 CPU 上畫成一張 RGBA 圖。取樣可選最近點（像素風）或平滑。單層離原點不能超過 8192 像素，畫布不超過 4096²。

### 4.3 紙娃娃與外觀表

紙娃娃有 10 個位置（`DollSlot`）：身體、頭、中層頭飾、上層頭飾、下層頭飾、披風、盾、武器、武器光效、武器殘影。

`compose_character(layers, pose)` 做四件事：

1. 算動作編號：`基本動作 × 8 +（角色方向 + 鏡頭方向）% 8`。
2. 用身體的 ACT 決定現在是第幾格，其他圖層跟著身體走。走路時改用走過的距離算，每格 `4.6 × 0.37 × 4 × 24` ms 換算出來的步伐，腳步才不會滑。
3. 頭和頭飾用錨點對齊身體。其他圖層照自己的座標畫。
4. 依方向決定前後：方向 2–5 時盾最先畫，其餘方向盾最後畫；方向小於 3 或大於 5 時披風畫在身體後面。中間固定是身體、頭、中、上、下層頭飾、武器、光效、殘影。

同一件頭飾佔好幾個位置時，用 `accessory` 編號認出來，只畫一次。站立和坐下的三格是轉頭方向，不是動畫，所以另外處理。圖層來源和對齊方式的研究在 [528](../../5-research/52-client/528-paper-doll.md)。

`AppearanceDb` 讀 `appearance_db.json`（schema 1），把「職業 4060、頭飾 185」這種編號換成檔案路徑。`resolve()` 找不到身體會丟例外；其他部位找不到就列進 `skipped`，讓畫面照樣出來，呼叫端也知道少了什麼。同一份表還放了技能、特效列、狀態圖示、音效、地面技能和戰場資料。

### 4.4 地圖

一張地圖由四種檔案組成：

| 檔案 | 內容 | 支援版本 | 做出來的東西 |
| --- | --- | --- | --- |
| GAT | 每格四角高度和可不可走 | 1.2、1.3 | `GatMap`：高度內插、尋路 |
| GND | 地表貼圖、光照圖、頂點色、水面（1.8 起） | 1.7–1.9 | `Ground` → `build_terrain`、`build_ground_lightmap`、`build_tile_colors`、`build_water` |
| RSW | 擺了哪些模型、燈、聲音、特效，以及太陽方向 | 1.x、2.x，最高 2.7 | `Scene` |
| RSM | 模型的節點、面、貼圖、關鍵影格 | 1.0–1.6、2.0–2.3 | `RsmModel` → `sample_rsm` → `build_rsm_mesh` |

`load_map_scene()` 把四種湊成 `MapScene`。RSW、GND、GAT 缺一不可，缺了就丟出帶路徑的例外。模型缺檔或讀不懂只記在 `missing_models`、`failed_models`，地圖照樣能看。同一個模型擺一百次，模型資料只存一份。

座標全部換成同一套：Y 朝上，X 往東，Z 往北，原點在西南角，GAT 一格是 5 個單位。RSM 原始資料的 Y 是反的，由 `map_model_transform()` 統一翻轉；2.2 以前的模型還要以包圍盒中心當軸心，2.2 以後不用。

`find_path` 有兩套規則：八方向（直 10、斜 14，不限長度）給導航和 GPS 規劃路線；`rathena` 規則照伺服器的估價方式和鄰格順序，最多 32 步，用來預測伺服器會走哪條路。

### 4.5 封包

`protocol/packets.yaml` 是封包的唯一定義，目前有 636 個封包、82 個結構。`tools/datagen/gen_packets.py` 一次產生：

| 產物 | 給誰 |
| --- | --- |
| `ro_core/include/ro/packets_gen.hpp`、`ro_core/src/packets_gen.cpp` | C++ client 和工具 |
| `ro_server/src/RoServer.Protocol/Generated/Packets.g.cs` | C# server |
| `protocol/vectors/*.bin`、`*.json` | 兩邊的測試：同一份位元組，C++ 和 C# 都要解出一樣的值 |

欄位型別有整數、固定長度文字、IP、3 bytes 與 6 bytes 的座標、原始位元組、到結尾為止的文字和清單、由前面欄位指定長度的文字和清單、位元欄位、巢狀結構與固定長度陣列。完整語法寫在 `packets.yaml` 開頭的註解，用法見 [213](../21-client/213-packet-table.md)。

`protocol.hpp` 是手寫的外層，把產生的結構包成好用的函式，也放還沒整理進表裡的封包。

**切封包**由 `PacketReader` 負責：`feed()` 放進收到的位元組，`next()` 看下一個封包，`take()` 取走。固定長度的封包查 `PacketLengths`，變長的讀偏移 2 的 `uint16`。遇到表裡沒有的 ID 就丟 `ProtocolError` 中止連線，因為猜錯長度會讓後面每一個封包都解錯位置。

長度表 `protocol/packet_lengths_20260219.txt` 由 `gen_packet_lengths.py` 編譯 rAthena 的標頭後產生，載入後再用 `add_known_lengths()` 補上自訂封包（例如 [226](../22-server/226-custom-packets.md) 的 `0x7f00`）。

### 4.6 連線

`Connection` 是非阻塞的 TCP 連線：

- 連線逾時 10 秒，傳送逾時 10 秒；網域有多個位址時逐一嘗試（只用 IPv4）。
- 阻塞中的動作每 100 ms 檢查一次 `CancelFlag`，使用者關視窗時不用等逾時。
- 一次 `send()` 只送一個封包。進地圖的 `CZ_ENTER2` 不能跟別的封包黏在同一段。
- `poll()` 給遊戲主迴圈用，沒資料就立刻回來；`receive()` 給登入流程用，會等。
- 錯誤一律變成 `NetError`，伺服器拒絕則是 `RefusedError`，帶著原因代碼。

`login()` 處理第一段，`CharSession` 處理第二段：選角、建角、刪角、改名、換位置，答案從 `poll()` 以事件回來，所以選角畫面不會卡住，每 10 秒送一次保持連線。選好角色後用 `ticket()` 取得 map server 位址，交給 `connect_map()`。

PIN 碼是 4 位數。伺服器給一個種子，鍵盤的數字依種子打亂，送出的是照同一張對照表換過的數字，見 `ro_core/src/pincode.cpp`。

### 4.7 HD 材質與 GR2

HD 材質包是另一個 GRF，路徑和原檔相同，但內容是 WebP。`read_map_texture()` 先看檔頭是不是 WebP，是就走 HD 那條路。放大過的圖邊緣會殘留洋紅，`key_magenta_hd()` 先找出洋紅核心，再處理核心外 8 像素內的雜邊：混得多的切掉，混得少的把洋紅扣掉。`build_mipmaps()` 會保住每一層的透明覆蓋率，遠處的樹葉才不會越縮越稀。規則和實測見 [313](../../3-features/31-render/313-hd-texture-pack.md)。

`gr2.hpp` 讀 Granny 2 第 6 版、32 位元的檔案，包含 Oodle0 解壓、Bink 貼圖、骨架和 B-spline 動畫，細節在 [318](../../3-features/31-render/318-gr2.md)。

## 5. 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 函式庫不碰畫面 | Qt、SDL 和命令列都要用。沒有視窗的程式也容易測，在沒有顯示卡的機器上也能跑 |
| 解析器吃位元組，不吃路徑 | 測試可以直接造一段壞資料，資料來源也能換 |
| GRF 用記憶體對應 | 檔案有好幾 GB，一次讀進來既慢又佔記憶體 |
| 後掛的來源優先 | HD 包、個人修改、活動 GRF 都是「蓋上去」，不必改原檔 |
| 缺模型只記錄，缺地形才失敗 | 少一棵樹還看得懂畫面；少了地形就沒有地圖 |
| 封包只定義一次，兩種語言一起產生 | client 和 server 分開寫，差一個 byte 就會變成很難查的錯位 |
| 不認識的封包就中斷 | 猜長度會讓錯誤延後發生，並出現在不相干的地方 |
| CPU 疊好整個角色再上傳 | 一個角色最多 10 層，疊成一張圖再畫，深度和半透明都只要處理一次 |
| 解碼 WebP 可以關掉 | `RO_WITH_WEBP=OFF` 時不用下載 libwebp；只有 HD 包不能用，其他功能不受影響 |

## 6. 從零做出來的步驟順序

每一步都先寫測試、造小檔案，再拿真實資源跑一次。沒通過就不要往下，否則後面看到的錯會混在一起。

| 步驟 | 輸入 | 要做的模組 | 怎麼確認做對 | 參考 |
| --- | --- | --- | --- | --- |
| 1. 骨架 | 空的 repo | 根目錄 `CMakeLists.txt`、`ro_core` 靜態庫、一個空測試 | `ctest` 找得到並通過；MSVC 加 `/utf-8`，中文註解不會壞掉 | [101](../../1-guide/101-build-server-and-client.md) |
| 2. 讀 GRF 0x200 | 自己用 zlib 做的小 GRF | `mapped_file.hpp`、`grf.cpp`：標頭、檔案表、解壓 | 解出的位元組和放進去的相同；表偏移忘了加 46 會立刻失敗 | [518](../../5-research/51-foundations/518-grf-extraction-tools.md)、[523](../../5-research/52-client/523-file-formats.md) |
| 3. 檔名與疊層 | 含韓文檔名的 GRF、一個資料夾 | CP949 轉 UTF-8、`Vfs` | 兩個來源放同名檔，讀到後掛的；`..` 跳不出資料夾 | [523](../../5-research/52-client/523-file-formats.md) §3 |
| 4. 其餘 GRF 版本 | 0x102、0x300、加密檔 | `grf_cipher.hpp`、64 位元偏移、檔名解擾 | `ro_grf_tool verify` 把整個 `data.grf` 每個檔案都解開 | [518](../../5-research/51-foundations/518-grf-extraction-tools.md) |
| 5. SPR、PAL、ACT | 任一隻魔物的 `.spr` 和 `.act` | `sprite.cpp` | 掃過 GRF 裡所有 SPR 都能解析；全彩圖沒有上下顛倒 | [559 的 SPR／PAL](../../5-research/55-upstream/559-ragnarokresearchlab/README.md) |
| 6. CPU 疊圖 | 步驟 5 的結果 | `sprite_raster.cpp` | 畫出的魔物有正確的鏡像、縮放和半透明 | [528](../../5-research/52-client/528-paper-doll.md) |
| 7. 紙娃娃 | 身體、頭、頭飾各一份 | `paperdoll.cpp` | 8 個方向頭都接在脖子上；轉到背面時，盾牌被身體擋住，披風蓋在身體上 | [528](../../5-research/52-client/528-paper-doll.md) §2–§4 |
| 8. 外觀表 | `.lub` 轉出的 JSON | `appearance.cpp`、`build_appearance.py` | 每個職業都找得到身體，缺的部位列在 `skipped` | [257](257-data-generators-design.md) |
| 9. 貼圖 | 地圖用的 BMP、TGA | `texture.cpp` | 洋紅變透明，R、B 沒有對調 | [523](../../5-research/52-client/523-file-formats.md) |
| 10. GAT 與尋路 | `prontera.gat` | `gat.cpp` | 可走格畫成黑白圖和官方小地圖一致，沒有鏡像；路徑不穿牆角 | [517](../../5-research/51-foundations/517-rebuild-with-ro-assets.md) §3.3 |
| 11. GND | `prontera.gnd` | `gnd.cpp`、`terrain.cpp` | 地形高度和 GAT 內插的高度一致；光照圖格子之間沒有接縫 | [525](../../5-research/52-client/525-rendering-and-timing.md) |
| 12. RSW 與 RSM | `prontera.rsw` 和它用到的模型 | `rsw.cpp`、`rsm*.cpp`、`map_scene.cpp` | `ro_map_survey` 掃過所有地圖，載不起來的都說得出原因；模型擺在 GAT 不可走的格子上 | [523](../../5-research/52-client/523-file-formats.md) §2 |
| 13. 特效檔與音樂表 | `.str`、`mp3nametable.txt` | `str.cpp`、`mp3_table.cpp` | 關鍵影格之間的位置與顏色內插正確 | [322](../../3-features/32-skills/322-skill-fx.md) |
| 14. 封包產生器 | rAthena 的封包結構 | `packets.yaml`、`gen_packets.py` | 編碼再解碼會得到原值；測試向量兩種語言都過；`--check` 確認產物沒有過期 | [213](../21-client/213-packet-table.md)、[522](../../5-research/52-client/522-protocol.md) |
| 15. 切封包 | rAthena 標頭產生的長度表 | `PacketLengths`、`PacketReader` | 一次餵一個 byte 和一次全餵的結果相同；未知 ID 會丟例外 | [213](../21-client/213-packet-table.md) §7 |
| 16. 三段連線 | 本機 rAthena | `net.cpp`、`char_select.cpp`、`pincode.cpp` | `ro_connect_test` 登入、選角、進地圖、停留、重連都成功 | [535](../../5-research/53-server/535-m1b-packets-20260219.md) |
| 17. 寫 GRF 與 HD 材質 | 一個放滿 WebP 的資料夾 | `grf_writer.cpp`、`texture_hd.cpp` | 自己寫的 GRF 自己讀得回來；去背後沒有粉紅邊 | [313](../../3-features/31-render/313-hd-texture-pack.md) |
| 18. GR2 | `.gr2` 模型 | `gr2*.cpp` | 骨架姿勢和貼圖正確，動畫首尾相接 | [318](../../3-features/31-render/318-gr2.md) |

步驟 2–13 只要一個 GRF，不用伺服器。步驟 14–16 只要一台伺服器，不用 GRF。兩個人可以分頭做。

三個最容易走錯的地方：

- **位元組順序**：SPR 的版本是次版號在前，GRF 標頭的檔案數要扣種子再扣 7，兩個都是照文件表格寫會寫錯的欄位。
- **座標方向**：第一次把模型擺上地圖就檢查有沒有左右相反。先挑有文字招牌的地圖，字反了一眼就看得出來。
- **封包長度**：先用 `ro_connect_test --verbose` 看完整的收送紀錄，再去做畫面。

## 7. 建置

`ro_core` 一定會建，沒有開關。需要 CMake 3.23 以上和支援 C++20 的編譯器。

| 相依 | 來源 | 用途 |
| --- | --- | --- |
| zlib | 系統或 vcpkg | GRF 解壓與壓縮 |
| nlohmann_json | 系統或 vcpkg | 讀外觀表 |
| Iconv | 只有非 Windows | CP949 轉碼 |
| Winsock（`ws2_32`） | 只有 Windows | 連線 |
| libwebp 1.6.0 | 設定時自動下載，鎖定 commit | 解 HD 材質 |

| CMake 選項 | 預設 | 作用 |
| --- | --- | --- |
| `RO_WITH_WEBP` | `ON` | 關掉後不下載 libwebp，`read_webp()` 會丟例外 |
| `RO_BUILD_MAP_SURVEY` | `OFF` | 多建 `ro_map_survey` 和 `ro_map_media_scan` 兩支普查工具 |
| `BUILD_TESTING` | CTest 的標準選項 | 建測試程式 |

只建函式庫、小工具和測試：

```powershell
cmake -S . -B build -DCMAKE_TOOLCHAIN_FILE="$vcpkgRoot/scripts/buildsystems/vcpkg.cmake"
cmake --build build --config Release --parallel
ctest --test-dir build -C Release --output-on-failure
```

產物是 `build/ro_core/` 底下的靜態庫，會直接連進各執行檔，`dist/` 裡沒有它的檔案。改了 `packets.yaml` 之後要先執行 `python tools/datagen/gen_packets.py` 再建置。

## 8. 命令列參數

函式庫沒有命令列。要直接試它的功能，用這幾支工具，參數見 [103 工具使用說明](../../1-guide/103-tools-usage.md)：

| 工具 | 試哪一塊 |
| --- | --- |
| `ro_grf_tool` | `info`、`list`、`verify`、`extract`、`pack`、`map-textures`，見 [103 §6](../../1-guide/103-tools-usage.md#6-ro_grf_toolgrf-檢視解出與打包) |
| `ro_connect_test` | 三段連線和重連，見 [103 §11.2](../../1-guide/103-tools-usage.md#112-ro_connect_test) |
| `ro_map_survey` | 逐張載入地圖並統計問題，見 [103 §9](../../1-guide/103-tools-usage.md#9-ro_map_survey地圖普查) |
| `gen_packets.py --check` | 檢查封包產物有沒有過期 |

## 9. 怎麼驗證

| CTest 名稱 | 檢查什麼 |
| --- | --- |
| `ro_grf`、`ro_grf_writer`、`ro_grf_cipher` | 各版本讀寫、加密、壞檔、疊層順序 |
| `ro_sprite`、`ro_sprite_raster`、`ro_texture`、`ro_texture_hd`、`ro_str` | 圖檔解析、疊圖、去背、mipmap |
| `ro_paperdoll`、`ro_appearance` | 方向、錨點、前後順序、外觀查詢 |
| `ro_rsw`、`ro_rsm_pose`、`ro_map_scene`、`ro_gr2` | 地圖與模型 |
| `ro_mp3_table` | BGM 對照 |
| `ro_packets_gen` | 每個封包的編解碼對上 `protocol/vectors` |
| `ro_packets_gen_fresh` | 產生檔和 `packets.yaml` 一致 |
| `ro_packet_lengths`、`ro_packet_lengths_vs_robrowser` | 長度表沒有重複、和 `packets.yaml` 相符，和另一份獨立的表的差異都已列出 |
| `ro_protocol`、`ro_char_select`、`ro_net` | 切封包、選角流程、連線逾時與取消 |

兩個長度表測試和 `ro_packets_gen_fresh` 需要 Python 3。`upstream/` 沒有內容時，和 roBrowserLegacy 比對的那個會自動略過。部分測試會另外檢查真實資源，找不到 `assets/twro/` 或環境變數 `RO_TWRO_ASSETS` 指的資料夾時就跳過那一段。

單元測試之外還有兩道實測：`ro_grf_tool verify` 跑完整個 GRF，以及 `ro_connect_test` 對本機伺服器連一輪。

## 10. 已知限制

- 只支援 `PACKETVER` 20260219。換版本要重新產生長度表並核對 `packets.yaml` 每個結構。
- 沒有封包加密和官方 client 的保護機制，只適合連自己架的伺服器。
- 只走 IPv4。
- GND 只讀 1.7–1.9。更舊的格式沒有實作。
- `rathena` 尋路規則和伺服器在成本相同時，可能選到不同的路，角色位置以伺服器回覆為準。
- 武器和盾牌不跟身體錨點對齊。這是參考 roBrowserLegacy 的做法，另一份研究的說法不同，官方行為還沒有用實機比對確認（[528](../../5-research/52-client/528-paper-doll.md) §2）。
- RSM 部分版本的檔尾有用途不明的資料，程式只把剩下的長度記在 `unparsed_bytes`。
- GRF 寫出時不加密，也不會回收被同名檔取代的舊資料，要縮小檔案得重新打包。

[回開發索引](../README.md)
