# Loaders 與檔案格式

目錄：`src/Loaders/`。所有 RO 二進位格式皆 little-endian，由 `Utils/BinaryReader.js` 讀取。解析主要在 Web Worker 內進行（`Core/FileManager.js` `load()` 依副檔名分派），結果再傳回主執行緒做 GPU 上傳。測試在 `tests/loaders/`（全用記憶體合成 fixture）。

> 版本號讀法注意：SPR／ACT 是「先 minor 再 major」（`readUByte()/10 + readUByte()`）；GND／GAT／RSW／RSM 是「先 major 再 minor」。

## 1. GRF（`GameFile.js`、`GameFileDecrypt.js`）

- 檔頭 46 bytes：`signature[15]`、`key[15]`、`file_table_offset`、`skip`、`filecount`、`version`。
- 簽章接受 `"Master of Magic"` 與 `"Event Horizon"`。
- **版本：只收 0x200 與 0x300**。
  - 0x200：`filecount = filecount - skip - 7`；檔表位於 `file_table_offset + 46`。
  - 0x300：從 offset 30 改讀 64-bit `file_table_offset`＋`filecount`；檔表前多一個 int32。entry 的 offset 是 64-bit。
- 檔表：`pack_size`、`real_size` 後是 zlib 壓縮的清單；每筆 `filename\0`＋`pack_size`、`length_aligned`、`real_size`、`type(1)`、`offset`。檔名以 UTF-8（失敗退回）解碼後**轉小寫建索引**（註解：官方 client 不分大小寫）。
- `type` 旗標：`0x01` 檔案；`0x02` 混合加密（header DES＋週期 DES／shuffle）；`0x04` 只加密 header。`.gnd/.gat/.act/.str` 即使是混合模式也只解 header（`SKIP_EXTENSIONS`）。DES 解密有 WASM 版（`wasm/gameFileDecrypt.wat`）與 JS 版。
- 解密後若開頭不是 0 或 zlib header（`78 9c/01/da/5e`）→ 警告「using a new encryption method which is not supported」並放棄。其他 type 值視為需要自訂 key、不支援。
- 搜尋時路徑一律轉成反斜線、小寫；GRF 路徑查找使用 `windows-1252`（見 `docs/Encoding.md`）。
- GRF 載入順序：`DATA.INI` 中 `數字=檔名` 依數字排序；或 `grfList` 陣列；或 regex（此時依檔案大小排序）（`FileManager.init`）。

## 2. SPR（`Sprite.js` + `wasm/paletteConvert`、`wasm/spriteCompile`）

- 檔頭 `"SP"`＋版本；`indexed_count`（uint16）；版本 > 1.1 才有 `rgba_count`。
- 版本 < 2.1：索引色影像不壓縮；≥ 2.1：RLE，**只壓縮值為 0 的像素**。遇到 0 後讀一個 count：`00 n` 輸出 n 個 0，`00 00` 輸出兩個 0（`src/Loaders/Sprite.js` 的 `readIndexedImageRLE`）。RRL 說 `00 00` 不合法，見 [SPR-PAL.md](../559-ragnarokresearchlab/file-formats/SPR-PAL.md)。
- RGBA 影像（版本 > 1.1 才有 `rgba_count`）：每張 `int16 w, int16 h` + `w*h*4` bytes，像素存成 ABGR，載入時要翻轉通道。
- 調色盤：版本 > 1.0 時取**檔案最後 1024 bytes**（256 × RGBA）。
- 透明：索引 0；轉 RGBA 時洋紅 `#FF00FF` 也視為透明。
- `compile()`：每張補成 2 的冪次大小並置中（`start_x/start_y`），索引色保留單通道給 shader 查調色盤；`switchToRGBA()`（`args.to_rgba`）直接轉 RGBA。
- 讀不到時產生 30×30 紅色 X 的錯誤圖。

## 3. ACT（`Action.js`）

- 檔頭 `"AC"`；`action_count`（uint16）後跳過 10 bytes 未知資料。
- 每個 action：`anim_count`（uint32），每個 animation 先跳過 32 bytes 未知，再讀 layers：`pos(x,y)`、`sprite index`、`is_mirror`；版本 ≥ 2.0 加 `RGBA 顏色`、`scale`（≤ 2.3 只有一個值，之後 x/y 分開）、`angle`、`spr_type`（0 索引色／1 RGBA）；≥ 2.5 加 `width/height`。
- 每個 animation 後：≥ 2.0 有 `sound index`（−1 無）；≥ 2.3 有 anchor 點清單（前後各 4 bytes 未知）。
- 檔尾：≥ 2.1 有音效名稱表（每個 40 bytes）；≥ 2.2 有每個 action 的 `delay`（float），程式**乘以 25** 換成毫秒（預設 150 ms）。
- 動作方向：8 方向 × N 動作，索引 = `action × 8 + dir`（見 renderer.md）。

## 4. STR（`Str.js`）

- 檔頭註解：「基本上就是編譯成二進位的 `.ezv`（ezv 版本 0x95，str 為 0x94）」。
- 檔頭 `"STRM"`，**版本只接受 0x94**，否則丟錯。
- 檔頭後：`fps`、`maxKey`、`layernum`，再跳過 16 bytes（註解猜是 display/group/type）。
- 每層：`texcnt` 張貼圖名稱（各 128 bytes，前綴 `data\texture\effect\` + 可選子路徑）＋ `anikeynum` 個 keyframe。keyframe 欄位：`frame`、`type`、`pos[2]`、`uv[8]`、`xy[8]`、`aniframe`、`anitype`、`delay`、`angle`（原值 ÷ (1024/360)，即 1024 等分一圈）、`color[4]`（÷255）、`srcalpha`、`destalpha`（混色來源／目的參數）、`mtpreset`。
- 主執行緒載入後逐層 `WebGL.texture` 上傳貼圖（`Core/Client.js` `onFileLoaded` 的 `str` 分支）。

## 5. GND（`Ground.js`）

- 檔頭 `"GRGN"`；`width`、`height`、`zoom`（float）；貼圖表（count、每筆長度、名稱，重複名稱去重）。
- lightmap：`count`、`per_cell_x`、`per_cell_y`、`size_cell`，每個 lightmap 先 `per_cell` bytes 陰影（alpha）再 `per_cell×3` bytes RGB；實作假設 8×8。
- tile：`u1..u4`、`v1..v4`、`texture(uint16)`、`light(uint16)`、`color`（**BGRA**，轉成 RGBA 上傳）。
- surface（每格）：4 角高度（÷5）、`tile_up`、`tile_front`、`tile_right`（−1 表示無）。
- 版本 ≥ 1.8：檔尾有水面參數；≥ 1.9：再依 `splitWidth × splitHeight` 有分區水面。
- 產物：地表網格、水面網格（只在比地面高處加水）、lightmap atlas、tile 顏色圖、給 entity 用的 shadowmap（無地面時陰影 = 255）、平滑法線。
- 程式沒有針對 1.7 以前更舊 GND 版面的分支。

## 6. GAT（`Altitude.js`）

- 檔頭 `"GRAT"`＋版本；`width`、`height`；每格 4 角高度（float ×0.2）＋`type`（uint32）。
- type 對照表 `TYPE_TABLE`：0 可走、1 不可走、2/4/6 可走（標記 `???`）、3 可走＋水、5 不可走但可射擊（snipable）；另處理 `-1` 與 `0x80000000`～`0x80000009` 等「奇怪」值。
- 為了 postMessage 效率，全部打包成 `Float32Array(width*height*5)`。

## 7. RSW（`World.js`）

- 檔頭 `"GRSW"`＋版本。≥ 2.5：`buildnumber`（int32）；≥ 2.2：多 1 byte。
- 子檔名：`ini`、`gnd`、`gat`（各 40 bytes），≥ 1.4 有 `src`。
- 水面（版本 < 2.6 才在 RSW 內；2.6 之後移到 GND）：`level`（÷5）、≥ 1.8 `type/waveHeight/waveSpeed/wavePitch`、≥ 1.9 `animSpeed`。
- 光源：≥ 1.5 `longitude`、`latitude`、`diffuse`、`ambient`；≥ 1.7 `opacity`。
- 地面邊界：≥ 1.6 `top/bottom/left/right`。
- ≥ 2.7 且 `buildnumber ≥ 221`：多一段 `count` + `4×count` bytes（註解說明舊的 2.7 檔沒有這段，無條件讀會整段錯位）。
- 物件：1 模型（≥ 1.3 有 name/animType/animSpeed/blockType；≥ 2.6 且 build ≥ 186 多 1 byte；≥ 2.7 多 int32；filename 80、nodename 80、位置/旋轉/縮放，位置與縮放 ÷5）、2 光源、3 音效（≥ 2.0 有 cycle）、4 效果（`id`、`delay×10`、4 個參數）。
- quadtree 不讀（「not used」）。

## 8. RSM／RSM2（`Model.js`）

- 檔頭 `"GRSM"` 或 `"GRSX"`。
- **2.2 以上走 `loadRsm2()`**：每個 node 存絕對 3×4 世界矩陣、字串改長度前綴、2.2／2.3 face 編碼不同；註解說舊實作用 RSM1 reader 讀 RSM2 會在真實 2.2/2.3 檔遺失所有 face。2.1 仍用舊版面。
- RSM1：`animLen`、`shadeType`、≥ 1.4 `alpha`；貼圖表；node（name/parent 40 bytes、貼圖索引、矩陣、頂點、texcoord（≥ 1.2 帶顏色）、face（≥ 1.2 有 smooth group））；≥ 1.6 scale keyframe；rotation keyframe；< 1.6 時 position keyframe 位置不同。
- RSM2.3 另有每張貼圖的 texture keyframe（UV 動畫）。
- `shadeType`：NONE／FLAT／SMOOTH 三種法線算法。
- `compileAtFrame()` 做 keyframe 動畫（AnimatedModels）。

## 9. TGA（`Targa.js` + `wasm/targa`）

支援未壓縮與 RLE（索引色、RGB、灰階）；索引色限 colormap ≤ 256 且 24-bit；依 origin 旗標翻轉；RLE 溢出會丟 `RangeError`。用於 UI 與效果貼圖。

## 10. GR2

見 renderer.md §7。`Loaders/GR2Loader.js` 是 `granny-ro-js` 的轉接層，讀 `InitialPlacement`（position／orientation／scale-shear 旗標）並打包頂點屬性。

## 11. BMP／JPG／PNG／GIF、音效

- 圖片在 Worker 轉 Blob URL；BMP 在主執行緒經 `Utils/Texture.js` 把洋紅色去背後轉 data URL。
- `.wav/.mp3/.ogg`：從 GRF 讀到的轉 Blob URL；Remote Client 的直接給 URL。

## 12. 地圖載入協調（`MapLoader.js`）

- 一次發出所有需要的請求（world → 同時 ground、ground 貼圖、所有模型 → altitude），以共用請求表去重（避免地表與模型共用貼圖時重複下載），註解提到 Node 版 Remote Client 搭配 HTTP/2 可並行 12+ 個。
- 進度估計：`ground.textures.length + models.length × 3`。
- 同貼圖的模型合併以減少 draw call。

## 13. WASM 熱路徑（`src/Loaders/wasm/`）

`paletteConvert`、`spriteCompile`、`targa`、`gameFileDecrypt` 各有 `.wat` 原始碼與嵌入 base64 的 `.js`，皆有逐位元一致的 JS fallback；`npm run wasm:build` 重新產生；禁用未驗證的 SIMD（REVIEW.md）。

## 14. Lua／LUB

- `.lua`／`.lub` 在 Worker 只回 `Uint8Array`，由 `DB/Loaders/LuaRuntime.js` 建立的 Wasmoon Lua 5.1 VM 執行（共 5 個 VM：DB 用 1 個、Homun AI、Mercenary AI 及兩者預設版各 1 個）。
- `.lub` 是 Lua 5.1 bytecode（`\x1bLuaQ`），直接以 raw bytes 掛進 Emscripten MEMFS 編譯；`.lua` 去除 UTF-8 BOM、保留 EUC-KR/CP1252 原始位元組。
- `require` 解析順序（`docs/LuaModuleResolution.md`）：`package.loaded` → `package.preload` → VFS 搜尋器（MEMFS → 共用 buffer 快取 → MemoryManager → 非同步 `Client.loadFile` 或 `fetch`）→ 自訂搜尋器；支援 RO 慣用的反斜線路徑如 `require("AI\\Const.lua")`。
