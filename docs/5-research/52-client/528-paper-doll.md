# 528 紙娃娃系統：角色外觀怎麼由多層 sprite 組成

> 初稿：2023-10｜2026-12-04 依 roBrowserLegacy 原始碼重核 §2 錨點與 §4 走路時序。

RO 的玩家角色不是一張完整的圖。身體、頭、頭飾、武器、盾、披風各自是一組 SPR＋ACT，畫面上再依方向疊起來，顏色則靠換調色盤。這份文件把散在各專案筆記裡的資料集中在一起。

§2 的錨點和 §4 的走路時序已對照 roBrowserLegacy 原始碼核對（2026-12-04）；其餘原始碼路徑仍轉引自既有的 docs 筆記，還沒逐行確認。

## 1. 組成：一個角色有哪些圖層

| 圖層 | 資料來源 | 說明 | 出處 |
|---|---|---|---|
| 身體 | 職業 sprite | 路徑前綴、imf 前綴、調色盤前綴都寫死在 exe 的職業表裡，依性別分開 | [clients/WARP/client-facing-notes.md](../55-upstream/552-WARP/client-facing-notes.md) §9.1（`upstream/WARP/Scripts/Patches/CustomJobs.qjs`） |
| 頭（髮型） | `\머리통\%s\%s` | 머리통＝頭；髮型編號經過一張寫死的對照表 | 同上 §9.3（`IncrHairs.qjs`） |
| 上、中、下頭飾 | 頭飾 ViewID | ViewID 對到 `accessoryid.lub`／`accname.lub`；部分中層頭飾的 sprite 會跟著髮型編號變 | 同上 §9.3；[clients/roBrowserLegacy/data-and-db.md](../55-upstream/551-roBrowserLegacy/data-and-db.md) |
| 武器 | 手部路徑 | 「手部（武器）路徑前綴」也在職業表裡，例如弓箭手是 `궁수\궁수` | 同上 §9.1 |
| 盾 | 盾牌類型 | sprite 後綴寫死，例如 `_가드`、`_버클러`；WARP 的 `CustomShields` 改讀 `ShieldTable` | 同上 §9.2 |
| 披風（robe） | `spriterobeid.lub`＋`spriterobename.lub` | 2011-01-11 之後角色資料才多出 robe 欄位 | [clients/roBrowserLegacy/data-and-db.md](../55-upstream/551-roBrowserLegacy/data-and-db.md)；[clients/roBrowserLegacy/network.md](../55-upstream/551-roBrowserLegacy/network.md) |

伺服器端只送編號（職業、髮型、髮色、衣服顏色、各部位 ViewID），client 自己查表組圖。rathena 預設的合法範圍是 `max_hair_style: 42`、`max_hair_color: 8`、`max_cloth_color: 7`（`upstream/rathena/conf/battle/client.conf`，見 [servers/rathena/client-facing-notes.md](../55-upstream/556-rathena/client-facing-notes.md)）。

## 2. 對齊：ACT 錨點

- ACT 2.3 起，每個 frame 多了 `SpriteAnchorCount` 和 `AnchorPoints[]`，每個錨點是 `PositionU`、`PositionV`，前後各有 4 bytes 用途不明（[research/ragnarokresearchlab/file-formats/ACT.md](../55-upstream/559-ragnarokresearchlab/file-formats/ACT.md)；roBrowser 讀法見 [clients/roBrowserLegacy/loaders-and-file-formats.md](../55-upstream/551-roBrowserLegacy/loaders-and-file-formats.md)）。
- RRL 的說法：頭、武器、盾、頭飾都只錨在身體上，其他錨點看起來被忽略。
- roBrowser 的做法和 RRL 不同。`_renderElement` 只在 `is_main` 為 false 時套用 `position - animation.pos[0]`（`upstream/roBrowserLegacy/src/Renderer/Entity/EntityRender.js` 第 817–819 行），身體則以 `is_main = true` 畫，並把自己的 `animation.pos[0]` 存成基準（第 877–879 行）。頭和頭飾傳 false，會對齊身體；盾、披風、武器傳 true，只照自己 layer 的座標畫。見 [clients/roBrowserLegacy/renderer.md](../55-upstream/551-roBrowserLegacy/renderer.md) §5。
- ro_core 目前照 roBrowser 實作（`ro_core/src/paperdoll.cpp` 的 `is_head`），`paperdoll_test` 有測武器不跟錨點移動。哪一種符合官方 client，要等實機截圖比對。
- 平移量：配件位置 = 身體錨點 − 配件那一格的錨點（同上第 817–819、877–879 行）。

## 3. 繪製順序

roBrowser 對 PC 和傭兵的順序（`EntityRender.js` 第 399–470 行，見 [clients/roBrowserLegacy/renderer.md](../55-upstream/551-roBrowserLegacy/renderer.md) §5）：

1. 面向背後時：盾
2. 面向前方時：披風
3. 身體
4. 頭
5. 中層頭飾 → 上層頭飾 → 下層頭飾
6. 面向背後時：披風
7. 武器 → 武器光效 → 武器殘影
8. 面向前方時：盾

程式註解說，盾牌在某些方向畫在後面「看起來是 client 寫死的」。官方 client 的順序目前沒有逆向資料。

另外有一種 IMF 檔，RRL 推測它的 `DrawLayers` 類似 CSS 的 `z-index`，但實際怎麼用不清楚，原站也說已知會畫錯（[research/ragnarokresearchlab/file-formats/IMF.md](../55-upstream/559-ragnarokresearchlab/file-formats/IMF.md)）。

## 4. 方向與動作

- 每個動作有 8 個方向。ACT 的 action 索引是 `action × 8 + ((Camera.direction + entity.direction + 8) % 8)`，動作數不夠時取模（[clients/roBrowserLegacy/renderer.md](../55-upstream/551-roBrowserLegacy/renderer.md) §5）。
- 站著或坐著時，頭可以轉向跟身體不同的方向（doridori）。身體和披風取 `headDir` 那一格；頭部的動畫數除以 3，再加上 `headDir` 偏移。
- 走路動畫跟移動距離同步，roBrowser 註解引用的官方公式是 `floor(dist × 0.37 × 4 / motionSpeed) % motionCount`。
- roBrowser 的實作以格為單位，常數是 `WALK_DIST_TO_MOTION = 4.6 × 0.37 × 4 × 25`（4.6 是 `WALK_STEP_SIZE`），再除以 ACT delay；delay 在 `src/Loaders/Action.js` 第 60 行已乘 25 換成毫秒。`EntityRender.js` 第 984 行的註解寫 `× 24`，和程式不一致。
- ro_core 的 ACT interval 用 24 ms（理由見 [525-rendering-and-timing.md](525-rendering-and-timing.md)），走路常數也配成 `× 24`（`ro_core/src/paperdoll.cpp`）。兩邊的換算係數互相抵銷，走路影格和 roBrowser 相同。依時間播放的動畫（例如站立）就不同了：ro_core 每個 interval 單位是 24 ms，roBrowser 是 25 ms。

## 5. 換色：調色盤

- SPR 的索引色圖最多 256 色，預設調色盤放在檔尾 1024 bytes（256 × RGBA）。PAL 檔格式和它完全一樣，載入後整組替換（[research/ragnarokresearchlab/file-formats/SPR-PAL.md](../55-upstream/559-ragnarokresearchlab/file-formats/SPR-PAL.md)）。
- 所以髮色、衣服顏色不用重畫圖，換一個 PAL 就好。
- 官方檔名格式：
  - 頭：`머리\머리%s_%s_%d.pal`，VC6 和早期 VC9 是 `머리\머리%s%s_%d.pal`（[clients/WARP/client-facing-notes.md](../55-upstream/552-WARP/client-facing-notes.md) §9.3）
  - 身體：`몸\%s_%s_%d.pal`，ver12 是 `몸\%s%s_%d.pal`（roBrowser 的 `docs/reference/renderer/body-palette.md`，摘要在 [clients/roBrowserLegacy/client-facing-notes.md](../55-upstream/551-roBrowserLegacy/client-facing-notes.md) §E）
  - WARP `SharedPal` 產生的共用格式：`body_%s_%d.pal`、`body_%d.pal`、`head_%s_%d.pal`、`head_%d.pal`
- 騎乘時：傳統坐騎（例如騎士 7→13）用坐騎自己的調色盤；找不到調色盤檔時官方 client 會跳「CPaletteRes :: Cannot find File」錯誤框，沒有 fallback；調色盤 0 保留內建色（同上 §E）。
- roBrowser 在 GPU 上把索引色圖存成單通道貼圖，再配一張 256×1 的調色盤貼圖，在 shader 裡查表，所以換色不必重建貼圖（`SpriteRenderer.fs`，見 [clients/roBrowserLegacy/renderer.md](../55-upstream/551-roBrowserLegacy/renderer.md) §5）。

## 6. 動畫時序

ACT 每格的顯示時間以 interval 為單位。RRL 錄影實測 1 interval = 24 ms，roBrowser 用 × 25，rathena `doc/mob_db.txt` 也寫「Act Editor 的 25ms 實際為 24ms」。詳見 [525-rendering-and-timing.md](525-rendering-and-timing.md)。

## 7. 說法不一致的地方

| 主題 | 說法 A | 說法 B |
|---|---|---|
| ACT 的 delay 從哪一版開始是 float | RRL：2.3 起檔尾有 `FrameTimes[]`（[ACT.md](../55-upstream/559-ragnarokresearchlab/file-formats/ACT.md)） | roBrowser 筆記：2.2 起 delay 為 float（[client-facing-notes.md](../55-upstream/551-roBrowserLegacy/client-facing-notes.md) §B 第 3 點） |
| SPR 的透明色 | RRL 和 roBrowser renderer 筆記：索引 0 是透明 | roBrowser client-facing-notes §B 第 2 點另寫「洋紅 `#FF00FF` 視為透明」；[05](525-rendering-and-timing.md) 的表格把洋紅歸給 BMP |
| ACT interval | 24 ms（RRL） | 25 ms（roBrowser、社群工具） |
| 配件錨點 | RRL：頭、武器、盾、頭飾都錨在身體 | roBrowser：只有頭和頭飾對齊身體（`EntityRender.js` 第 817–819 行） |

## 8. 還不知道的部分

- 錨點結構裡兩個 4 bytes 未知欄位（`UnusedMysteryBytes`、`UnknownFlag`）的用途。
- IMF 實際怎麼影響繪製順序。
- 官方 client 的圖層順序，現在只有 roBrowser 依外觀調出來的版本。
- Doram 的 sprite 縮小是 exe 內寫死的大小檢查，WARP 改成呼叫 lua 的 `GetSprScale`（[clients/WARP/client-facing-notes.md](../55-upstream/552-WARP/client-facing-notes.md) §9.1），縮放比例沒有記錄。

## 9. 想拿這套做法做新遊戲時

這一節是整理者的判斷，不是法律意見。

- 可以沿用的是**做法**：分層 sprite、錨點對齊、依方向調整繪製順序、換調色盤改顏色。
- 不能沿用的是**素材**：GRF 裡的 sprite、調色盤、頭飾和武器的圖，版權屬於 Gravity。
- 檔案格式（SPR、ACT、PAL）可以拿來裝自己的圖。RRL 列出的參考實作有 roBrowserLegacy（GPL）、Korangar（MIT）、RagLite（MPL），授權不同，要直接拿程式碼時先看授權。
