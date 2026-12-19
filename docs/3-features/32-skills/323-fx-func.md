# 323 fx-func：技能用到的 FUNC／PRIM／TRAIL 特效列

分支 `feature/ro-client-fx-func`。起點是一份清單：48 個技能會用到的特效 ID，表裡只有 FUNC、PRIM、TRAIL 這幾種列，原本以為 renderer 會整列跳過，施放時畫面上什麼都沒有。

查下來，這 18 種列在之前的分支都已經實作。其中 14 個 ID 要掛在單位身上才會動，離線的 `--effect-test`／`--effect-sweep` 不給單位，所以一直測不到。這個分支只補這一塊：離線時讓特效掛在主角身上。

## 1. 實際狀況：18 種列都已經有實作

| 種類 | 實作位置 | 依照的 roBrowserLegacy 檔案 | 最早的 commit |
|---|---|---|---|
| FUNC Body | `ro_client/src/effects/body_effects.cpp`（經 `func_effects.cpp` 轉交） | `src/DB/Effects/EffectTable.js` 各 ID 的 `func` | `82f1c27` |
| FUNC CastCone、CastRing、CastFunnel、CastCircle | `ro_client/src/render/render_effects.cpp`（`row.func == "CastCone"` 等） | `src/Renderer/Effects/CastConeSim.js`、`CastRingSim.js`、`CastFunnelSim.js`、`CastCircleSim.js` | `3b1a544` |
| FUNC Quake | `func_effects.cpp`、`client_update.cpp`（鏡頭） | `src/Renderer/Camera.js` setQuake | `ec048de` |
| FUNC PropertyGround、FlatTexture、FlatColorTile、HoveringTexture、RotateLine | `func_effects.cpp` | `PropertyGround.js`、`SpiderWeb.js`／`LPEffect.js`、`FlatColorTile.js`、`Songs.js`、`RotateLineSim.js` | `ec048de` |
| FUNC CasterStrobe、CasterMarks | `func_effects.cpp`、`body_effects.cpp` | `CasterStrobe.js`、`CasterMarks.js` | `ec048de`、`82f1c27` |
| FUNC Endure、SoulStrike、Talk | `ro_client/src/effects/track_effects.cpp` | `EndureSim.js`、`SoulStrikeSim.js`、`EffectTable.js` 295／296 | `d4dd06d` |
| PRIM（ring、sphere、quad）、TRAIL | `ro_client/src/effects/prim_effects.cpp` | `EffectPrimSim.js`、`Trail.js` | `45bcaff` |

`tools/datagen/build_appearance.py` 已經把 FUNC 的 `func`、`arg` 帶進 `appearance_db.json`，這次沒有改。

## 2. 這個分支改了什麼

commit `adef373`：

- `ro_client/src/app/offline_hero.hpp`（新檔）：離線時主角的替身單位 ID `0xfffffffe`，跟 `--lock-on-test`、`--status-test` 用的是同一個。另外有兩個小函式：`effect_test_unit`（測試播放要掛在哪個單位）、`is_hero_unit`（擁有者是不是主角）。
- `render_effects.cpp`：
  - 離線時 `unit_body` 遇到替身 ID 會回傳主角。
  - `--effect-test` 和 `--effect-sweep` 離線時掛在主角身上；指定了 `--effect-cell` 就不掛。
  - `--effect-sweep` 也會讀 `--effect-cast-ms`，讓 CastFunnel、CasterMarks 的 `cast` 參數有詠唱時間可用。
  - Talk 離線時把台詞印到 trace（`say: ...`）。
- `render_world.cpp`：離線時主角用替身 ID 去查身體顏色，CasterStrobe、CasterMarks 和 Body 的變色才會套上去。
- `ro_client/tests/effect_sweep_test.cpp`：補上 `effect_test_unit`、`is_hero_unit` 的測試。

上線時的行為完全沒變。

## 3. 48 個 ID 的驗證結果

在 prontera 156,191（主角那格）離線測，截圖時間點 100、300、600、1000 ms，加上 `--effect-cast-ms 2000`。

- 修前：`<repo>/assets/skill-test/fx-func/before/`
- 修後：`<repo>/assets/skill-test/fx-func/after/`
- 重構後再測一次掛單位的那幾個：`.../fx-func/recheck/`

每個資料夾都有 `sweep.tsv`（各時間點的變動像素數）、`trace.txt`，以及每個 ID 一張 `fx_<ID>.png`。

### 3.1 本來就畫得出來（34 個）

2367、830、986、840、17、812、911、845、2369、934、831、841、1938、11、15、142、123、239、240、241、242、512、387、394、404、537、674、843、2368、1565、1556、842、1449、1709。

修前修後的數字差不多。11（Endure）、15（SoulStrike）、17／812（PRIM）、123（TRAIL）、142／387／512／537（Quake，整個畫面都在晃）、Cast* 系列，截圖都看過，畫面正常。

### 3.2 這次才在離線測得到（13 個，166 見 §4）

| ID | 種類 | 技能 | 修前最多變動像素 | 修後 |
|---|---|---|---|---|
| 122 | Body（轉向） | AS_SONICBLOW | 20 | 5777 |
| 379 | Body（顏色＋光暈） | PF_HPCONVERSION | 10 | 6493 |
| 402 | Body（EF_PORTAL5，alpha 0.1 後回復） | CH_SOULCOLLECT | 7 | 5428 |
| 403 | Body | PF_MINDBREAKER | 7 | 5343 |
| 420 | Body（縮成 2.5） | SL_SWOO | 10 | 5374 |
| 501 | Body（轉向） | ST_CHASEWALK | 8 | 5111 |
| 775 | Body（轉向） | GC_ROLLINGCUTTER | 20 | 1434 |
| 805 | Body（詠唱期間） | WL_TETRAVORTEX | 7 | 1322 |
| 380 | Body＋Quake | HW_MAGICCRASHER | Quake 原本就有，Body 沒有對象 | Body 列有掛到主角（像素數被鏡頭晃動蓋過，沒有單獨量） |
| 502 | CasterMarks | HN_SPIRAL_PIERCE_MAX | 18 | 1957 |
| 2373 | CastFunnel `cast`＋CasterMarks | SS_SHINKIROU | 13 | 53340 |
| 295 | Talk | BA_FROSTJOKE | — | trace 印出台詞 |
| 296 | Talk | DC_SCREAM | — | trace 印出台詞 |

402 修後在 100 ms 那張主角幾乎看不見。roBrowserLegacy `src/DB/Effects/EffectTable.js` 402 的寫法就是前 200 ms alpha 0.1，接著 600 ms 慢慢回到 1，我們的畫面跟這個寫法一致。

## 4. 沒做完的部分

- **166（MO_BODYRELOCATION，EF_MAKEBLUR 殘影）**：離線還是幾乎沒有變化（9 像素）。殘影只在單位移動時才拍（`second_body.cpp` blur type 1 的規則），測試時主角站著不動。要等主角走路時才看得到，這次沒測。
- **Talk 的台詞**：離線只印到 trace，沒有放進聊天框。上線時照舊走 `online->say`。
- **`tools/testing/effect_scan.py`**：`needs_unit` 分類和 `--effect-cast-ms` 都沒動。現在多數 `needs_unit` 的 ID 離線已經畫得出來，會被分到 `drawn`。要不要讓掃描預設帶 `--effect-cast-ms`，會一併影響其他 castLoop 列，留給使用者決定。
- 跟原版 client 的逐格比對（時間、大小）沒有做。這次只確認畫得出來、看起來跟 roBrowserLegacy 的寫法一致。

## 5. 測試

- `ctest --test-dir build -C Release`：43 個全過。
- `ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt`：OK。
- `ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt`：OK。
- 重跑掃描的指令（工作目錄 `<repo>`）：

```
ro_client.exe --appearance <build>/appearance_db.json --map prontera --cell 156,191 \
  --effect-sweep <list.txt> --effect-sweep-dir <out> --effect-sweep-ms 100,300,600,1000 \
  --effect-sweep-settle-ms 1500 --effect-cast-ms 2000 --trace --mute --no-bgm --no-prefs --no-hud --no-map-effects
```
