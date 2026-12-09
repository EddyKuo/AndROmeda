# HD 材質包：連線轉鏡頭檢查

2026-12-09。補 [HD 材質包全部地圖報告](hd-texture-pack-report.md) 列為未做的「連線時也還沒試轉鏡頭」。

## 1. 做法

- 先讓 MCP 控制介面能按右鍵和修飾鍵（[MCP 控制介面 §3.1](ro-client-features/mcp-control.md#31-滑鼠按鍵與鏡頭)）。轉鏡頭走的是跟真滑鼠一樣的 `handle_events()`：右鍵拖曳轉向、Shift＋右鍵拖曳調傾角、滾輪縮放、右鍵雙擊復原。
- 腳本：`tools/mcp/scenarios/camera_hd_case.py`。用這個分支的 build（`build/ro_client/Release/ro_client.exe`），工作目錄 `<repo>`，HD 包是原位的 `assets/hd/hd-all.grf`。每次都帶 `--no-prefs`，`--hd-pack on` 跟 `--hd-pack off` 各跑一輪，旗標都明寫，不靠預設值。
- 帳號只用 `skilltest1`／SkillTest1（char 150008），用 GM `@warp` 換圖，沒有召喚魔物。rathena 沒有重開，`server/conf` 沒動。
- 每張地圖的步驟：
  - 轉向：每次右鍵拖 112.5 像素（45 度，每像素 0.4 度），共 8 張。
  - 傾角：Shift＋右鍵拖到 30 度、75 度各拍一張。
  - 縮放：滾輪拉遠 6 格（距離約 709）、再拉近 12 格（約 200）各拍一張。
  - 慢轉：俯角 40、距離 262，先轉 30 度到側面，接著連拍 16 格，每格轉 1.2 度（拖 3 像素）。另外跑一次每格 0.4 度（拖 1 像素）的細轉（`--parts slow --slow-px 1`）。
- 每一步都從 `state.canvas.camera` 讀實際的 `yaw`、`pitch`、`distance`，跟預期值比對。截圖前先把游標移到畫面右緣，按右鍵的位置會避開所有單位和視窗（見 §3 第 1 點）。

## 2. 結果

`state.hd_textures`：開的時候三張圖都是 `map_uses_pack: true`，從包裡讀的材質數是 prontera 218、veins 194、umbala 145；關的時候都是 `map_uses_pack: false`、0 張。

| 地圖（格子） | 鏡頭檢查 | 開、關對照 | 慢轉閃爍 |
| --- | --- | --- | --- |
| `prontera` 156,191 | 轉向、傾角、縮放全部到位 | 開的地磚、花圃、柵欄比較銳利，位置與輪廓跟關一致。旋轉時沒有缺圖、接縫或洋紅色 | 看不出閃爍。柵欄細線與地磚縫在相鄰兩格之間形狀不變 |
| `veins` 257,219 | 同上 | 差最多：關的岩壁很糊，開的看得到裂紋和碎石紋理。拉遠到 709 時兩邊都被霧蓋滿，看起來一樣 | 看不出閃爍。鏡頭離坡面很近，畫面大半是岩壁，開、關都一樣 |
| `umbala` 130,212 | 同上 | 木棧道、樹幹、藤蔓開關差異小，開的稍微清楚。水面、樹葉一致 | 看不出閃爍。欄杆繩網在相鄰格之間穩定 |

三張圖、兩種模式的 84 項鏡頭檢查全部通過，細轉另外 12 項也全過。腳本改成避開單位之後，用最終版從頭再跑一次（`<hd-tools>/report/camera/rerun/`），84 項一樣全過；上面的觀察是看第一次主輪和細轉的圖。

閃爍另外算了一個粗略數字（`shimmer()`，結果在 `shimmer.json`）：中央 640×360 的細節量（像素減掉 3×3 平均後取絕對值的平均），以及相鄰兩格之間細節變了多少，比值 `change / detail`。細轉（每格 0.4 度）的結果：

| 地圖 | 關：detail／比值 | 開：detail／比值 |
| --- | --- | --- |
| `prontera` | 9.58／0.855 | 8.52／0.830 |
| `veins` | 0.41／1.262 | 1.59／1.012 |
| `umbala` | 6.12／0.804 | 5.46／0.786 |

三張圖都是開的比值不高於關。不過鏡頭一轉每個像素都在動，這個數字大部分反映的是移動本身，只能說「沒有看到 HD 讓細節變化變多」，不能當成閃爍的量測（推論）。截圖是單格靜態畫面，沒有錄影；60 fps 下的動態閃爍要靠人眼另外看。

## 3. 過程中發現的事

1. 第一次跑細轉時，開的那輪鏡頭完全沒轉。原因是另一個測試在跑的 SkillTest3 剛好站在同一格，右鍵按到他身上，跳出玩家選單（`client_events.cpp` 右鍵點玩家的分支），這是正確行為。腳本後來改成每次按右鍵前先讀 `state.units` 和 `window_frames`，挑一個沒有單位、沒有視窗的點，重跑後通過。
2. `prontera` 轉到 270、315 度時，開和關的畫面右下角有一片東西不一樣大。那是會轉的風車葉片，兩輪拍到的轉動時間點不同，不是材質問題。
3. `veins` 那一格在坡面下方，好幾個角度角色會被岩壁擋住，開、關都一樣（地形本身）。

## 4. 圖的位置

圖都在 repo 外（Gravity 的美術，不進 git）：

- 原始截圖：`<hd-tools>/report/camera/{on,off}/{地圖}_{yaw000..yaw315,pitch30,pitch75,zoom_far,zoom_near,slow00..slow15}.png`
- 左關右開的並排圖（縮成一半）：`<hd-tools>/report/camera/sbs/{地圖}_{步驟}_sbs.png`，共 36 張
- 慢轉長條（上排關、下排開，每隔一格取一張的中央裁切）：`<hd-tools>/report/camera/strips/{地圖}_slow_strip.png`；相鄰兩格原尺寸對照：`strips/{地圖}_slow06_07_{on,off}.png`
- 細轉（每格 0.4 度）：`<hd-tools>/report/camera/fine/`，資料夾結構相同
- 數字：`<hd-tools>/report/camera/report.json`（每一步的鏡頭值與檢查結果）、`shimmer.json`

## 5. 資料庫還原

腳本開始前用 `manual_shots_case.py` 的 `snapshot()` 存下 SkillTest1 的角色、物品、技能、快捷鍵、變數、倉庫等 18 個表的列（`snapshot.json`），結束後角色離線再用 `put_back()` 寫回，重新讀一次比對。主輪、細轉、重跑三次執行的 `report.json` 都是 `"restored_equal": true`。
