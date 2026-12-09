# 不使用官方 Client，以 RO 素材與機制自製引擎之實作研究

> 初稿：2023-12｜2026-12 註記改採直連 rAthena 主線。目前實作主線採自研 client 直連 rAthena。本文保留資源、渲染與工具選型的研究，交付範圍與驗收以 [PRD v1.1](../../project/10-implementation-prd.md) 為準。

目標：不使用官方 `Ragexe` 執行檔，也不綁定 rAthena／Hercules 封包協定，而是讀取 RO 的貼圖、2D 紙娃娃、3D 建模與地圖資料，用自己的程式重作一套系統。

> 著作權前提：若僅在本機開發研究可行；若要對外公開或散佈，程式不得打包 Gravity 的 `data.grf` 或解包素材，應採 BYOA（Bring Your Own Assets，由使用者自備 `data.grf`）或替換為原創／開源素材，詳見 [04-new-game-assets-legal.md](04-new-game-assets-legal.md)。

---

## 1. 開源重製先例對照

社群已有多個完全不依賴 `Ragexe`、從零解析 RO 2.5D 資源（3D 地圖＋2D 紙娃娃 Billboard）的專案：

| 專案 | 技術棧 | 資源載入策略 | 參考價值 |
| --- | --- | --- | --- |
| [RagnarokRebuild](https://github.com/Doddler/RagnarokRebuild) | Unity + C#（含自寫 Server） | 離線轉檔（Editor Importer 轉為 Unity Mesh、Sprite Sheet、Addressables） | 最貼近「只用 RO 素材與機制、連協定與遊戲邏輯都重寫」的架構範本 |
| [Korangar](https://github.com/vE5li/korangar) | Rust + wgpu | 執行期直讀 `data.grf` | 模組化拆成獨立 `ragnarok-*` crates（GRF/RSW/GND/RSM/SPR/ACT），支援跨平台與現代即時光影／陰影 |
| [roBrowserLegacy](../clients/roBrowserLegacy/README.md) | JS + WebGL2 | 執行期直讀（或經 RemoteClient HTTP） | 本機已收錄（`upstream/roBrowserLegacy/`）；格式覆蓋最齊（含 RSM2.2/2.3、STR、Lua 5.1 VM），且將官方 exe 硬編碼表整理為純文字表 |
| [BrowEdit3](https://github.com/Borf/BrowEdit3) | C++ + OpenGL | 執行期直讀／編輯 | RO 3D 地圖編輯器；RSM1/RSM2 節點階層動畫與 GPU Lightmap 最完整的 C++ 參考 |
| [open-midgard](https://github.com/Sziadan/open-midgard) | C++ + Qt 6 + Vulkan/D3D | 執行期直讀 | 經典 Pre-Renewal 時期 Client 的現代 C++ 重寫參考 |
| [rustnarok-client](https://github.com/kindraywind/rustnarok-client) | Rust + wgpu | 執行期直讀 `data.grf` | 跨平台原生 Client，適合對照 macOS／Metal 環境下的實作 |

離線轉檔輔助工具：
- [Tokeiburu/GRFEditor](https://github.com/Tokeiburu/GRFEditor)：附命令列工具 `GrfCL.exe` 與 C# `GRF.Core` 函式庫，可批次解包 GRF 與反編譯 `.lub`。
- [cmbasnett/io_scene_rsw](https://github.com/cmbasnett/io_scene_rsw)：Blender 外掛，可直接匯入 `.rsw`／`.gnd`／`.rsm`，再透過 Blender 內建匯出器轉為現代引擎通用的 **glTF 2.0 (`.glb`)**。

---

## 2. 核心架構路線選項：離線轉檔 vs 執行期直讀

實作前需先決定資源管線採哪一條路線（兩者並列，依專案目標取捨）：

| 面向 | 路線 A：離線轉檔管線（Offline Pipeline） | 路線 B：執行期直讀原檔（Runtime Native Loader） |
| --- | --- | --- |
| **做法** | 事先用腳本／Blender 把 `RSM/GND/RSW` 轉 `.glb`、`SPR/ACT/PAL` 轉 PNG Atlas + JSON、`.lub` 轉 JSON | 引擎內建虛擬檔案系統（VFS），啟動時直接掛載 `data.grf`，於記憶體解壓並建立 Mesh／Texture |
| **代表專案** | RagnarokRebuild | Korangar、roBrowserLegacy、rustnarok-client |
| **優點** | 執行期極度乾淨快速；不必在遊戲引擎內處理 RSM 版本分歧、DES 解密與韓文路徑編碼等歷史包袱；容易混用自製新素材 | 換一包 `data.grf` 即可切換資源版本；公開程式碼時可採 BYOA 模式（使用者自備 `data.grf`），不必散佈轉檔後的版權素材 |
| **缺點** | 需維護一套轉檔腳本；轉出後的 `.glb`／PNG 仍屬衍生重製物，不可隨專案公開散佈 | 必須完整實作所有二進位 Parser、各年代版本號分支與 CP949 路徑正規化 |

---

## 3. 四大核心子系統實作規格與避坑重點

完整二進位格式差異見 [client-research/03-file-formats.md](../client-research/03-file-formats.md) 與 [clients/roBrowserLegacy/loaders-and-file-formats.md](../clients/roBrowserLegacy/loaders-and-file-formats.md)。

### 3.1 虛擬檔案系統（GRF）與資料映射表（LUB）
- **GRF 解包**：讀取 46 bytes 檔頭定位檔表（0x200 版為 `file_table_offset + 46`，0x300 版為 64-bit offset），以 `zlib` 解壓檔案清單；單一檔案依 `type` 旗標處理混合或檔頭 DES 解密後再做 `zlib` 解壓（參照 `upstream/roBrowserLegacy/src/Loaders/GameFile.js`、`GameFileDecrypt.js`）。
- **韓文路徑編碼陷阱**：RO 內部路徑大量使用 **CP949（EUC-KR）** 韓文（如 `data\sprite\인간족\몸통\...`、`유저인터페이스`）且**不分大小寫**。建立索引時不可直接當 UTF-8 解碼（會產生 `` 導致查表失敗），應保留原始位元組或明確以 CP949 解碼，並統一將反斜線與大小寫正規化（參照 `upstream/roBrowserLegacy/docs/Encoding.md`）。
- **ID 轉檔名對照表**：紙娃娃並非直接以檔名指定裝備，需解析：
  1. `data/luafiles514/lua files/datainfo/` 下的 `.lub`（Lua 5.1 bytecode）：`jobname.lub`、`accessoryid.lub`＋`accname.lub`（頭飾）、`weapontable.lub`（武器）、`spriterobeid.lub`＋`spriterobename.lub`（披風）。可用 Lua 5.1 VM 載入後導出成 JSON（參照 `upstream/roBrowserLegacy/src/DB/Loaders/LuaRuntime.js`）。
  2. 官方寫死在 `Ragexe` 內部的職業身體路徑、武器動作與特效表：可直接取用 `upstream/roBrowserLegacy/src/DB/` 逆向整理好的純文字／JS 表格（見 [clients/roBrowserLegacy/data-and-db.md](../clients/roBrowserLegacy/data-and-db.md)）。

### 3.2 2D 紙娃娃系統（SPR + ACT + PAL + 錨點與圖層）

圖層組成、錨點對齊、繪製順序、方向與動作、調色盤和動畫時序，以及各來源說法不一致的地方，都整理在 [client-research/08-paper-doll.md](../client-research/08-paper-doll.md)，這裡不再重複。自己實作時另外要注意：

- **Shader**：索引圖上傳為單通道 `R8`／`LUMINANCE` 貼圖，取樣器必須設成 **`NEAREST`**，線性插值會破壞索引值。調色盤上傳為 `256×1 RGBA` 貼圖，在 fragment shader 查表，`index == 0` 就 `discard`（`upstream/roBrowserLegacy/src/Renderer/SpriteRenderer.fs`）。
- **時序常數**：ACT interval 有 24 ms 和 25 ms 兩種說法，做成可切換的常數方便驗證。
- **錨點**：哪些圖層要對齊身體錨點，RRL 和 roBrowser 說法不同；ro_core 目前照 roBrowser 只對齊頭和頭飾（`ro_core/src/paperdoll.cpp`）。

### 3.3 3D 地圖與建模系統（RSW + GND + RSM/RSM2 + GAT）
- **世界座標與比例換算**：
  - RO 的 3D 世界 **Y 軸上下顛倒（負值朝上）**，`1 GAT 格 = 5 world units`，`1 GND 地表方塊 = 2×2 GAT 格`；RSW 物件座標與高度換算時需除以 5（參照 `upstream/roBrowserLegacy/src/Loaders/World.js`、`Ground.js`）。
- **GND 地表與 Lightmap**：
  - 每格最多產生頂面、正面牆、側面牆 3 個面（`tile_up`、`tile_front`、`tile_right`）。
  - 地表貼圖建議合併為 Texture Atlas（每格周圍加 1 px 邊界防止取樣滲色）；BMP 貼圖中的洋紅色（`#FF00FF`，實務判定 `R>=254, G<=3, B>=254`）需轉為透明。
  - 光照計算結合方向光、環境光（screen blend）與 `8×8` Lightmap（Alpha 通道為陰影乘算、RGB 為加色光，公式見 `upstream/roBrowserLegacy/src/Renderer/Map/Ground.fs`）。
- **RSM1 與 RSM2 模型差異**：
  - `RSM 1.x` 使用父子節點相對矩陣與旋轉／縮放／位移 Keyframe。
  - `RSM ≥ 2.2` 改用絕對 3×4 世界矩陣、長度前綴字串與不同的面編碼，`2.3` 新增貼圖 UV 動畫。Loader 必須依版本分流（參照 `upstream/roBrowserLegacy/src/Loaders/Model.js` 的 `loadRsm2()`），否則新地圖建築會遺失面資料。有動畫的 RSM2 節點怎麼組合、放到地圖時要不要平移包圍盒中心、時間單位怎麼換算，roBrowser 和 BrowEdit3／Korangar 的做法不同，見 [client-research/03-file-formats.md](../client-research/03-file-formats.md) §2 第 12–14 項。
  - 少數特定物件（如城戰華麗金屬、寶箱、守護者）使用 Granny3D `.gr2` 格式（見 `upstream/roBrowserLegacy/src/Loaders/GR2Loader.js`），初期可先略過或以一般模型替代。
- **GAT 行走格**：每格含四角高度與 `type`（可走、障礙、水面、可遠攻穿過等，參照 `upstream/roBrowserLegacy/src/Loaders/Altitude.js`），供自製 A* 尋路與角色站立高度內插使用。

### 3.4 2.5D 混合渲染（3D 場景內擺放 2D 紙娃娃）
- **窄視角長焦攝影機**：RO 特有的斜俯視箱庭感來自**垂直視角 `vFov = 15°`** 搭配遠距離攝影機（230～400 world units，俯角約 `-25°`～`-65°`，見 `upstream/roBrowserLegacy/src/Renderer/Renderer.js`、`Camera.js`）。若使用一般 3D 預設的 `60°`～`75°` FOV，2D 紙娃娃與 3D 建築透視會嚴重失調。
- **防穿模（Billboard Depth Offset）與防閃爍（Z-Fighting）**：
  1. 同一角色的身體、頭、頭飾、武器在 3D 空間位於同一座標，若直接分開畫 3D Quad 會發生嚴重 Z-fighting。可仿照 `upstream/roBrowserLegacy/src/Renderer/Entity/EntityComposer.js` 先離屏合成為單張角色貼圖再畫進 3D 場景，或依圖層順序給予遞增的微小 Z-bias。
  2. 2D Billboard 站在斜坡或貼近牆面時容易切進 3D 幾何體，需在 Vertex／Projection 階段將整個角色 Billboard 往攝影機方向推近固定深度偏移（Depth Offset）。
- **建築遮擋淡出（Occluder Fade）**：當攝影機至玩家的視線穿過大型 RSM 模型時，將該模型降為半透明（參照 `upstream/roBrowserLegacy/src/Renderer/Map/OccluderFade.js`）。

---

## 4. 納入「3D 建模（RSM／GND）」後的引擎選型補充

先前 [05-engine-choice.md](05-engine-choice.md) 針對「純 2D 或預渲染背景」推薦 SFML 3，但 **SFML 3 無內建 3D 網格渲染管線**。若要直接使用 RO 的 `RSM` 建模與 `GND/RSW` 3D 地圖，候選技術棧調整如下：

| 方案 | 開發速度 | 掌控度 | 實作方式與取捨 |
| --- | --- | --- | --- |
| **Godot 4**（GDScript / C# / C++ GDExtension） | 最高 | 中高 | 內建完整 3D 管線、UI 與音效；地圖與 RSM 可用 `ArrayMesh` 動態生成或離線轉 `.glb` 匯入；紙娃娃用 `Sprite3D`（Billboard）配自訂 `.gdshader` 實作 `R8 + PAL` 調色盤查表與 Depth Offset |
| **C++ + SDL3（GPU API / OpenGL / bgfx）+ Dear ImGui** | 中低 | 最高 | 自寫 3D Mesh Batcher 與 2D Billboard Renderer，架構類似 BrowEdit3；ImGui 極適合做 GRF 瀏覽器、紙娃娃換裝測試台與地圖除錯面板 |
| **Rust + wgpu（或 Bevy）** | 中 | 最高 | 現代跨平台圖形層（macOS 原生走 Metal），可直接參考或重用 Korangar 的 `ragnarok-*` 格式解析設計 |
| **Unity（C#）** | 高 | 中 | 適合走離線 Importer 路線，可直接參考 RagnarokRebuild 的 C# 地圖與 Sprite 轉換實作 |

---

## 5. 建議分階段實作路線（5 個可獨立驗收的里程碑）

1. **階段 1：資源提取與對照表準備**
   - 打通 `GRF` 讀取（或用 `GrfCL` 離線解包），確認韓文 CP949 路徑索引無誤，並將 `datainfo/*.lub` 傾印為乾淨的 JSON 對照表。
2. **階段 2：獨立 2D 紙娃娃檢視器（Paper-doll Viewer）**
   - 解析 `SPR + ACT + PAL`，實作 GPU 調色盤換色 Shader、脖子錨點縫合、8 方向切換、動作播放與頭飾／武器換裝 UI。此階段即可完整驗證紙娃娃機制。
3. **階段 3：單一 RSM 模型與 GND 地表檢視器**
   - 實作 `RSM1/RSM2` 與 `GND` 網格載入（或驗證 Python／Blender 轉 `.glb` 流程），對齊 Y 軸翻轉、BMP 洋紅去背、Texture Atlas 與 Lightmap 混色。
4. **階段 4：RSW 場景組裝與 2.5D 角色進場**
   - 解析 `RSW` 擺放所有建築模型、光源與水面動畫，設定 `vFov = 15°` 長焦相機；放入階段 2 的紙娃娃 Billboard，接上 `GAT` 高度內插、A* 點擊尋路與 Billboard Depth Offset。
5. **階段 5：自訂遊戲邏輯與特效系統**
   - 脫離 RO 傳統協定，在渲染層之上實作自訂的角色狀態機、戰鬥規則、UI 與特效（可選擇解析 `STR` 關鍵影格動畫，或直接使用新引擎的現代粒子系統）。
