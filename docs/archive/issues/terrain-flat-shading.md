# GND 坡面沿三角形邊界出現明暗斷層

## 現象與原因

`ro_client` 的坡面在相鄰三角形之間出現突兀的亮暗變化。`build_terrain()` 將每個 GND 頂面切成兩個三角形，為每個三角形計算一條面法線，並把它存到該面的三個頂點。方向光使用 `max(dot(normal, light_dir), 0)`，因此即使兩個面的位置接得上，法線不同也會讓亮度在交界處跳變。roBrowserLegacy 的 `getSmoothNormal()` 則先算每個地格的法線，再把相鄰地格的貢獻平均到頂點。

- [本專案地形網格](../../../ro_core/src/terrain.cpp#L25)
- [本專案方向光 shader](../../../ro_client/src/render/map_renderer.cpp#L46)
- [roBrowserLegacy 平滑地面法線](../../../upstream/roBrowserLegacy/src/Loaders/Ground.js#L329)

## 建議修正

1. 在 `build_terrain()` 先計算每個可渲染頂面的代表法線。以現有兩個有效三角形的叉積相加，讓面積自然加權。跳過缺面、退化和非有限資料。
2. 為每個地格角點平均相鄰頂面的代表法線並正規化。只有共享角點、位置與高度相符，且經由連續頂面相接的地格才參與同一組平均。高差、缺面和有牆的邊應斷開，避免把平台或懸崖抹成圓角。單格內兩個三角形的共用角也應拿到同一條角點法線。
3. 把角點法線存入頂面各頂點。現有 shader 已會插值頂點法線並在算光照前正規化。側牆沿用面法線，並維持現有頂點位置、三角化、UV、lightmap 和 GAT 行走資料。

先只調整頂面法線，可以用同一組地形幾何做前後比對。非共面的四角地格仍會有實際折線。如果修正後仍看到幾何折線，再獨立評估與 roBrowserLegacy 對齊三角化方向的影響。

## 兩個 Rust 客戶端的做法

| 固定版本 | 地表光照 | 可借鏡處 |
| --- | --- | --- |
| rustnarok-client `a44ffce` | 仍取樣 GND lightmap。它先算頂面角點法線，將太陽光和環境光算入頂點色，再讓 fragment shader 用 lightmap 的 alpha 與 RGB 合成。 | 同座標同高度的頂面角點共用法線，側牆有獨立朝向。上游已有接坡與高差不互相平均的測試。兩個專案的頂面三角形都以角點 1–2 為對角線。 [地表 shader](../../../upstream/rustnarok-client/src/world.rs#L378) · [頂點光照](../../../upstream/rustnarok-client/src/world.rs#L2065) · [角點與牆面](../../../upstream/rustnarok-client/src/world.rs#L2108) · [接坡測試](../../../upstream/rustnarok-client/src/world.rs#L3477) |
| Korangar `639eaab` | 讀 GND 時跳過原本的地表 lightmap，使用即時光照。產生地形網格後另跑一遍平滑法線。 | 仍需要平滑法線來處理連續坡面。它用近似相同的位置合併法線，累計時排除被辨識為牆的頂點。套用結果時會按位置回寫，因此本專案宜直接依 GND 頂面連通性分組，並讓牆面沿用獨立法線。 [GND 格式](../../../upstream/korangar/ragnarok-formats/src/map.rs#L233) · [地形網格](../../../upstream/korangar/korangar/src/loaders/map/vertices.rs#L171) · [平滑法線](../../../upstream/korangar/korangar/src/loaders/smoothing.rs#L41) |

本專案先採角點法線。方向光可繼續用現有 shader 計算，與原有 GND lightmap 合成。Korangar 的即時光照適合另外研究動態光源及陰影，切換後會改變地圖原本烘焙的陰影與色調，實作範圍也較大。

## 用 MCP 拆開接縫的成因

同一地圖、座標、鏡頭、光源與解析度下，擷取三種畫面及接縫兩側的取樣。保留相同地圖資料，並在同一位置選一處側牆當對照。 [MCP-12 與 MCP-16](../../development/22-client-mcp-implementation-checklist.md)

| 診斷畫面 | 看什麼 |
| --- | --- |
| 法線／直射光，使用固定材質色並旁路 lightmap | 如果仍在格內對角線看到亮暗跳變，先查兩個三角形的共用角法線。 |
| 只顯示 lightmap，固定材質與方向光 | 若接縫只在此模式出現，查 lightmap 值、UV 取樣與圖集邊距，尤其是跨地格時。 |
| 深度／線框 | 若剩餘折線與深度或輪廓一致，再查四角高度、三角化或模型遮擋。 |

目前結論來自固定版本原始碼，待取得問題地圖的分層截圖後，可確認特定接縫是否還有材質或 lightmap 的貢獻。

## 驗收

- 用自製 GND 測試一個四角不共面的地格，以及兩個連續但坡度不同的地格。兩種情況的共用角點都應使用相同、有限且正規化的法線。
- 用有高差側牆、缺面的相鄰地格測試，確認法線不跨越斷面，側牆仍保有清楚的明暗邊界。
- 在實際出現問題的地圖，以相同座標、鏡頭、光源和解析度截圖比較。確認三角形交界的突變減少，並保留地形輪廓和原有陰影細節。補記地圖名、座標與前後截圖。

## 處理狀態（2026-12-07）

已照 roBrowserLegacy 改好，地面不再沿地格邊和對角線出現明暗斷層：

- 頂面法線：先算每格法線，再把角點周圍最多四格加總後正規化（`ro_core/src/terrain.cpp` `build_terrain`，對照 `upstream/roBrowserLegacy/src/Loaders/Ground.js` `getSmoothNormal`）。側牆仍用面法線。和 roBrowserLegacy 一樣，高差處不斷開。
- 地格顏色：改成一格一個 texel 的貼圖，用 LINEAR 從格中心取到格中心（`build_tile_colors`、`TerrainVertex::tile_uv`，對照 Ground.js `createTilesColorImage` 與 `src/Renderer/Map/Ground.fs`）。
- Lightmap：每格只取 8×8 裡面的 6×6，也就是 texel 邊 1 到 7（Ground.js `lightmap_atlas` 的 +0.125～+0.875），相鄰格的光影可以接上。
- 視窗開 4× MSAA（roBrowserLegacy `src/Utils/WebGL.js` `antialias: true`），驅動不支援時退回無 MSAA。

比對：prt_fild01 (227,167) 同一鏡頭前後截圖，地格邊、對角線和陰影的階梯狀都消失；mjolnir_02 (180,180) 的懸崖頂面與岩壁明暗正常。模型樹葉的透明邊（alpha test）不受 MSAA 影響，還會有毛邊，另案處理。

### 樹葉毛邊（同日）

- 原因：twRO 樹葉 BMP 在挖空處周圍有「接近洋紅」的像素，原本只把完全洋紅（≥254／≤3／≥254）當透明，剩下的變成灰粉色毛邊。模型又是 alpha 小於 0.1 就丟掉，邊緣是硬切的。
- 透明判定：改用 roBrowserLegacy `src/Utils/Texture.js` `removeMagenta` 的容許值（R > 230、G < 20、B > 230），`ro_core/src/texture.cpp` `read_bmp`。
- 模型邊緣：MSAA 下畫模型時改用 alpha to coverage、暫停 blending，並把 alpha 依螢幕導數銳化到邊緣約一個像素（`ro_client/src/render/map_renderer.cpp`）。葉片內部保持不透明，只有邊緣用 4 個取樣平滑。透明遮擋淡出（`--occluder-fade alpha`）開啟時不套用，避免淡出被算兩次。
- 試過但沒採用：把透明像素填成鄰近顏色。黑邊雖然消失，但葉片糊成一片、少了層次。roBrowserLegacy 也是把透明像素設成黑色，所以保留細黑邊。
- 比對圖：`assets/ground-aa/leaves_before_after.png`（上為修正前，下為修正後）。
