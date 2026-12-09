# 05. 渲染與時序：RRL 逆向和 roBrowser 實作對照

| 主題 | RRL 的逆向結果（`research/ragnarokresearchlab/rendering.md`） | roBrowserLegacy 的實作（`clients/roBrowserLegacy/renderer.md`） | WARP 能從 exe 看到的 |
|---|---|---|---|
| 圖形 API | Direct3D 固定管線 | WebGL2 加自寫 shader | — |
| 世界單位 | 1 tile = 5 world units；1 GND cube = 2×2 tile；Y 軸為負（世界上下顛倒）；RSM 的 Y 和 Z 互換 | RSW 的高度、座標、縮放一律除以 5；GAT 高度乘 0.2 | — |
| 地表著色 | vertex color → 環境光與方向光（用 screen blend）→ 乘 diffuse → 乘 shadowmap（AO）→ 加 colormap → 線性 vertex fog → alpha blend | `貼圖 × tile 色 × (NdotL·diffuse + ambient) × env`，再 `× lightmap.a + lightmap.rgb`（`Map/Ground.fs`） | — |
| 環境光 | lightmap 關閉時乘 1.5 | `1-(1-diffuse)(1-ambient)`，也就是 screen blend（`MapRenderer.onWorldComplete`） | — |
| 光源方向 | 由 RSW 的 longitude、latitude 決定 | 註解寫：官方先繞 X 再繞 Y，但矩陣相乘順序相反 | — |
| lightmap | 8×8 slice、1 px 緩衝邊、量化成 16 階（posterize）；貼圖降為 16 bpp | 可選擇開啟 16 階 posterize | — |
| 透明 | 洋紅色：`r≥254, g≤3, b≥254` | SPR 用索引 0，BMP 用洋紅色 | — |
| 霧 | `fogParameterTable.txt`，只做線性霧；near 10、far 約 1500 | 同一份表，near／far 乘 240 後用 `smoothstep` | — |
| 相機 FOV | 垂直 15°（引用 curiosity 的說法，未驗證） | `Renderer.vFov = 15` | — |
| 相機距離 | zoom 步距約 25 world units，最近約 225；classic 最遠約 norm 80，Renewal 約 150（不確定） | zoom 1 到 5，室內最大 2.5 | `NEAR_DIST` 230.0、`FAR_DIST` 400.0、室內 300.0；有 `/zoom` 的版本另有 480.0 |
| 相機角度 | 垂直每格滾輪 5°；`viewpointtable`、`indoorRswTable` 控制各地圖限制 | 預設水平角 230，註解保留官方的 240；讀 `indoorrswtable.txt` | 角度常數 -25、-65 |
| ACT 時序 | **1 interval = 24 ms** | **delay × 25**（`src/Loaders/Action.js:60`） | — |
| 效果時序 | 粒子以 60 FPS 為單位 | 新的「官方效果移植」模組用 60 tick 時脈；箭矢飛行 8 幀 × **24 ms**（`ArrowFlight`） | — |
| 走路動畫 | Aegis 的移動是先瞬間到達目標格，再播動畫 | `floor(dist × 0.37 × 4 / motionSpeed) % motionCount`，註解說是官方公式 | 點擊走路延遲預設 600 ms |
| sprite 圖層順序 | — | 背向時：盾 → 身體 → 頭 → 頭飾 → 披風 → 武器；註解說盾牌在某些方向畫在後面「看起來是 client 寫死的」（`EntityRender.js` 第 399–470 行） | — |

## 重點觀察

1. **roBrowser 內部的時序不一致。** ACT 用 25 ms，新移植的箭矢效果卻用 24 ms。rathena 的 `doc/mob_db.txt` 也明寫「Act Editor 的 25ms 實際為 24ms」。三方證據都指向 24 ms，這是很明確可以修正和驗證的點。
2. **相機的數字三方說法不同。** RRL 用 normalized 距離，WARP 從 exe 讀到 230／400，roBrowser 用 1 到 5 的倍率，彼此還沒有換算對齊。可以用 WARP 抓到的常數加上 RRL 的單位換算來驗證 roBrowser 的設定。
3. **只有地表管線有逆向資料。** 模型（RSM）、sprite、UI 的管線，RRL 也只是推測；roBrowser 這部分是依外觀調出來的。
4. **lightmap 和 posterize 兩邊一致。** roBrowser 的 posterize 選項就是對應 RRL 的發現。
