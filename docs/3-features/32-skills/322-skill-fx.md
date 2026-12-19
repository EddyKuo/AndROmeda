# 322 skill-fx：技能特效畫不出來的根因與全表掃描

分支 `feature/ro-client-skill-fx`。這份記錄三件事：`ef_cd_dilectio_heal` 等特效畫不出來（或周圍一塊深色方塊）的根因與修法、離線把整張 EffectTable 跑一遍的掃描工具、掃描前後的統計與剩下畫不出來的原因。

全部在離線模式測（`--map prontera --cell 156,191`，沒有伺服器帳號），沒有召喚怪物。要上線才看得到的部分列在 §6。

## 1. 根因：DST_ALPHA 混色拿到的不是 1

STR 的每個 key 帶兩個 D3DBLEND 值（來源、目的）。roBrowserLegacy `src/Renderer/Effects/StrEffect.js` 第 556–568 行把它們對到 WebGL 的混色係數，7 是 `DST_ALPHA`、8 是 `ONE_MINUS_DST_ALPHA`、11 是 `SRC_ALPHA_SATURATE`，再在第 525 行 `gl.blendFunc(...)`。

roBrowserLegacy 的 WebGL context 用 `alpha: false` 建立（`src/Utils/WebGL.js` 第 31 行），畫布沒有 alpha 通道，讀到的目的 alpha 一律是 1。所以在 roBrowserLegacy 裡：

- 7（`DST_ALPHA`）等於 `ONE`
- 8（`ONE_MINUS_DST_ALPHA`）等於 `ZERO`
- 11（`SRC_ALPHA_SATURATE` = min(As, 1−Ad)）等於 `ZERO`

我們的 GL framebuffer 有 alpha 通道，值取決於之前畫了什麼：清畫面時的天空色 alpha（`ro_client/src/render/render_world.cpp` 第 18 行）、地面、角色、半透明的水面都會改它。twRO 的特效大量用 7：掃了 1166 個 STR 檔，1111 個有 7／8／11，來源係數裡 7 出現 69434 次，僅次於 5（`SRC_ALPHA`）的 79459 次。結果是：

- **目的 alpha 是 0 的地方，整個特效消失。** 舊版在 prontera 156,191（主角那格）播放時，155 個特效一個像素都沒變，`ef_cd_dilectio_heal` 也在其中；同一批特效換到 156,188 播就畫得出來。為什麼主角那格的 alpha 會是 0、旁邊不是，沒有再追（推論：跟主角與地面那一帶寫進 framebuffer 的 alpha 有關）。
- **目的 alpha 介於 0 和 1 的地方，特效變暗。** skill-flow 在 prt_fild01 水邊看到的深色方塊（`ef_cd_mediale_votum`、`ef_cd_argutus_vita`、`ef_cd_arbitrium`、`ef_cd_presens_acies`、`ef_cd_reparatio`）就是這個：水面是半透明的，畫完後 alpha 小於 1，特效的貼圖方塊整塊被乘暗。

### 1.1 修法

`ro_client/src/render/map_renderer.cpp` 的 `d3d_blend()`（第 585 行起）照 roBrowserLegacy 的結果對應：7 → `GL_ONE`、8 → `GL_ZERO`、11 → `GL_ZERO`，並補上 14（`GL_CONSTANT_COLOR`）、15（`GL_ONE_MINUS_CONSTANT_ALPHA`）。同檔 `draw_effect_triangles` 的係數表一併改。commit `08c8338`。

改的是「把目的 alpha 當 1」，不是去改 framebuffer 的 alpha 值，地圖和角色的繪製不受影響。

### 1.2 `ef_cd_dilectio_heal` 的結論

任務原本的問題「`--effect-test ef_cd_dilectio_heal` 什麼都沒畫」就是上面第一種情形。修完後在主角格播放：0.1 秒 15975 像素、0.3 秒 17145 像素，翅膀和法杖畫在頭上（`assets/skill-test/skill-fx/scan_after/fx_ef_cd_dilectio_heal.png`）。

之前曾判斷「離線畫得出來、可能是上線流程的問題」，那次測的不是主角那格，結論有誤，以本節為準。

### 1.3 深色方塊修前修後

`assets/skill-test/skill-fx/dst_alpha_before_after.png`：prt_fild01 194,208，四個 ef_cd 特效，左舊右新。

掃描工具另外記一欄 `darker_px`：三個通道都比沒播特效時暗的像素數。這些特效只該加亮，變暗的像素越多越可疑。在 prt_fild01 194,208 跑 30 個 ef_cd 特效加隨機 60 個用到 7／8／11 的特效（`assets/skill-test/skill-fx/water_before/`、`water_after/`）：

| | 修前 | 修後 |
|---|---|---|
| 90 個特效的 `darker_px` 總和 | 4007352 | 1958593 |
| 中位數 | 26659.5 | 18803.5 |
| 超過 30000 的特效數 | 43 | 12 |
| `ef_cd_presens_acies` | 169216 | 9566 |
| `ef_cd_argutus_vita` | 160386 | 16248 |
| `ef_cd_arbitrium` | 104296 | 8650 |
| `ef_cd_mediale_votum` | 68215 | 23212 |

修後仍有變暗的像素，因為特效本身有用 `ONE_MINUS_SRC_ALPHA` 蓋掉背景的層（例如 5,6 的半透明底圖），這部分本來就會變暗。修後反而變多的有 4 個：`ef_cd_effligo_hit`、213、731、`wild_walk_cast`，沒有逐一確認。

## 2. 掃描工具

### 2.1 `--effect-sweep`（client 參數）

`ro_client/src/sweep/effect_sweep.hpp`、`effect_sweep.cpp`。離線時把清單裡的特效一個接一個播放，每個特效：

1. 等畫面上沒有特效在播（最多 `--effect-sweep-settle-ms`，到了就強制清掉）。
2. 重設天氣與畫面效果（中毒、黑暗），回到剛進地圖的樣子，拍一張沒有特效的畫面。
3. 播放特效，在 `--effect-sweep-ms` 列的每個時間點各拍一張，數每個像素任一通道差超過 24 的數量。
4. 在 `DIR/sweep.tsv` 寫一列：`ID`、各時間點變動像素數、最大值、最大值的時間、變動範圍（上到下的列）、截圖檔名、`darker_px`。變動最多那張截下變動範圍外加 40 像素，縮成一半存成 `DIR/fx_<ID>.png`。

```
ro_client.exe --appearance build/appearance_db.json --map prontera --cell 156,191 \
  --effect-sweep list.txt --effect-sweep-dir out --effect-sweep-ms 100,300,600,1000 \
  --effect-sweep-settle-ms 1500 --trace --mute --no-bgm --no-prefs --no-hud --no-map-effects
```

`--appearance` 要明確給。不給的話 client 會從 exe 旁邊與上層資料夾找第一個 `appearance_db.json`，可能拿到舊的、沒有特效表的那份，結果全部變成「沒畫」。

單元測試：`ro_client/tests/effect_sweep_test.cpp`（ctest `ro_effect_sweep_test`）。

### 2.2 `tools/testing/effect_scan.py`

```
python -I tools/testing/effect_scan.py --client build/ro_client/Release/ro_client.exe
python -I tools/testing/effect_scan.py --client ... --ids ef_cd_arbitrium,ef_cd_reparatio --out tmp/scan
python -I tools/testing/effect_scan.py --client ... --out <同一個資料夾> --keep   # 只重新分類，不重跑
```

- 預設跑 skill_effects 引用到的 ID 與 effects 表的全部 ID，每 250 個一批開一次 client。
- 主角格變動不到 40 像素的，換到 `--retry-cell`（156,188）、用較密的時間點（16 毫秒到 2.5 秒）再跑一次，取較大的結果。地面上的特效常被主角擋住，短的特效（一兩個畫格）也要靠密的時間點才拍得到。
- 從 `--trace` 的輸出抓「檔案找不到」「貼圖讀不到」「不支援」，掛到用到那個檔的特效上。貼圖掛在讀它之前最後載入的那個 STR 底下。
- 輸出 `DIR/effect_scan.tsv`：`effect_id types skills result reason changed_px best_ms screenshot darker_px`，並印出各結果、各列型別的數量。

`result` 的意思：

| result | 意思 |
|---|---|
| `drawn` | 畫得出來（≥ 40 像素） |
| `drawn_partly` | 畫得出來，但有檔案或貼圖找不到 |
| `sound_only` | 表裡只有 WAV 列 |
| `needs_unit` | 只有 Body、CasterMarks、CasterStrobe、Talk、LockOnTarget、IceSpikes 這類要有單位（或第二個單位）的 FUNC 列，離線沒有對象 |
| `weather` | 只有 Weather FUNC，要好幾秒才佈滿畫面 |
| `missing_file` | 沒畫出來，且有檔案找不到 |
| `faint` | 有變動但不到 40 像素 |
| `not_drawn` | 一個像素都沒變，也沒找到原因 |
| `empty` | 表裡沒有可畫的列 |
| `not_in_table` | skill_effects 引用了，但 effects 表沒有這個 ID |
| `crash` | client 在這個特效中途結束 |

只有鏡頭震動（Quake）的特效整個畫面都在動，算 `drawn`。

## 3. 掃描前後的統計

完整結果：`assets/skill-test/skill-fx/effect_scan.tsv`（修後）、`effect_scan_before.tsv`（修前），截圖在 `scan_after/`、`scan_before/`。總共 1922 個 ID，扣掉 `not_in_table` 91 個、`sound_only` 167 個、`empty` 3 個，實際播放 1661 個（不含 §3.2 的 `..` 修正）。

### 3.1 主角格（prontera 156,191）

| | 修前 | 修後 |
|---|---|---|
| 變動不到 40 像素 | 238 | 84 |
| 從 0 像素變成畫得出來 | | 155 |
| 從畫得出來變成不到 40 | | 1（`ef_canon1_projectile`，見下） |
| 整個畫面（> 2M 像素）都變 | 334、`ef_canon1_projectile`、`ef_ig_imperial_pressure_cast` | 334 |

這 155 個在修前換到 156,188 播，有 154 個畫得出來，所以最後的分類表裡修前修後差異不大。自己施放的特效多半畫在主角身上，主角格的數字比較接近實際玩的情況。

`ef_canon1_projectile` 修前整個畫面變黑（2303200 像素），修後只剩 2 像素：它的 sprite `../npc/canon_bullet_1` 在 twRO 沒有（§4）。334 是黑暗（Blind）畫面效果，本來就蓋住整個畫面。

### 3.2 `..` 路徑

effects 表有些 3D／SPR 列的 `spriteName` 是 `../npc/...`（roBrowserLegacy `src/DB/Effects/EffectTable.js` 第 22328 行等），`src/Renderer/Effects/ThreeDEffect.js` 第 530 行接成 `data/sprite/이팩트/../npc/xxx.spr`。GRF 索引沒有 `..` 這種路徑（`src/Loaders/GameFile.js` 的 `search()` 照字面查），所以一直找不到。改成在 `ro_client/src/render/render_effects.cpp` 先把 `..` 消掉再讀，commit `f8b3ca8`。`ef_hydra_attack`、`ef_mandragora_attack` 因此畫得出來，其餘 `../npc` 子彈在 twRO 都沒有。

推論：roBrowserLegacy 從 HTTP 拿檔案時，瀏覽器解析 URL 會把 `..` 處理掉，從 GRF 讀就跟我們之前一樣找不到。

### 3.3 修後分類（全部 1922 個 ID）

| result | 數量 |
|---|---|
| drawn | 1598（加上 §3.2 的 2 個是 1600） |
| sound_only | 167 |
| not_in_table | 91 |
| missing_file | 24（§3.2 之後 22） |
| needs_unit | 19 |
| faint | 11 |
| weather | 7 |
| empty | 3 |
| drawn_partly | 2 |

`not_drawn` 是 0。

## 4. 剩下畫不出來的原因

**上游表格寫錯，照實標記、不自己補：**

- 13（`effect/safetywall`）：路徑多了一層 `effect/`，實際檔案在 `data/texture/effect/safetywall.str`。待使用者決定要不要在我們這邊修正路徑。
- `ef_s_storm`：表寫 `S_STORM`，檔案在 `rl_storm/s_storm.str`。
- `ef_ag_storm_cannon_cast`：STR 裡的 `sto_circle_00.bmp` 等貼圖指向 `stormcannon_cast_bottom/`，twRO 只在 `stormcannon_bottom/` 有這些檔。
- 203：3D 列沒寫 `size`，roBrowserLegacy `ThreeDEffect.js` 預設是 1，在那邊也小到看不見。現在分在 `faint`。

**twRO 沒有的檔案（依 2026-12-06 決定，不列待辦）：**

- 145 的 `shockwave.spr`。
- `kunaiarea_00_start／loop／end`：twRO 只有 `_01`。
- `../npc/` 底下的子彈與攻擊 sprite：canon_bullet（4 個）、drosera、entweihen、ginseng、mavka、tha_odium_ef、parasite、peach_tree、ragged_zombie、stone_shooter、lady_tanee、wootan_shooter。
- 683 用到的一個韓文檔名 sprite（trace 印出來是亂碼）。

**要有單位才看得到（`needs_unit`，19 個）：** 122、166、27、295、296、339_beforecast、379、402、403、420、421、422、501、502、60、775、805、`ef_moonslasher`、`ef_windmill`。這些要上線對著角色或怪物施放才能驗（§6）。

**天氣（`weather`，7 個）：** 230、297、515、516、592、697、698。雲、煙火這類天氣在 70 格範圍內每 150 毫秒冒一點，2.5 秒內畫面上還很少。`ro_client/src/weather/weather.cpp` 已有實作（見 `screen-weather.md`），這裡只是掃描抓不到。

**很淡（`faint`，11 個）：** 1774、203、2373、`dancing_knife_skill_bottom_loop`、`dancing_knife_skill_loop`、`kunaikussetsu_bottom_end`、`new_cross_rain_cast_bottom`、`new_kagegissen_hit`、`new_rebound_shield_cast_bottom`、`rhythmshooting_cast_bottom`、`roseblossom_cast_bottom`。看過 `roseblossom_cast_bottom.str`：4 層、60 fps、40 格，都是 alpha 50～150 的半透明地面圖案，在 prontera 的淺色石板上本來就不明顯。其餘沒有逐一看。

## 5. 未決事項

- STR 的 pivot：roBrowserLegacy `StrEffect.js` 用 (320, 320)，EZ2 的列用 (320, 240)。目前照抄，是否所有 twRO 的 STR 都對，沒有逐一和官方 client 比對。待使用者決定要不要再查。
- 13 號 safetywall 的路徑要不要在我們這邊修正（§4）。
- 主角格目的 alpha 為 0 的原因沒有追（§1）。修法已經不依賴這個值，影響只剩其他會讀目的 alpha 的繪製。

## 6. 沒測到（要上線，交給 skill-flow／skill-sweep）

- `needs_unit` 的 19 個特效：要有施放者與目標。
- 投射物類（`toSrc`、`rotateToTarget` 的 3D 列）在有真正目標時的方向與落點。
- 修完 DST_ALPHA 之後，上線施放 ef_cd 系列（特別是在水邊）有沒有再出現深色方塊。
- `ef_cd_framen`：EffectTable 只有一列 WAV，本來就沒有畫面（coordinator 已確認）。

## 7. commit

| commit | 內容 |
|---|---|
| `e012a77` | `--effect-sweep`、`tools/testing/effect_scan.py` |
| `08c8338` | DST_ALPHA 當 1 的混色修正 |
| `cf5fa4c` | 掃描時每個特效前重設天氣 |
| `02adafa` | `darker_px` 欄位 |
| `5e41728` | 掃描工具的貼圖歸屬修正、Quake 分類 |
| `f8b3ca8` | 特效路徑的 `..` |
