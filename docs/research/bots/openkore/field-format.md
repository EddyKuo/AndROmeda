# 地圖資料：.fld2 格式與從 client GAT 轉檔

## 1. 檔案位置與數量

- `fields/*.fld2.gz`：根目錄約 1,114 個；含子資料夾共約 1,310 個 `.fld2.gz`。
- 子資料夾：`fields/EP14.1`、`EP14.3`、`EP15.1`、`EP15.2`、`EP16.1`、`EP16.2`、`EP17.1`（依資料片新增的地圖，例：EP17.1 有 `1@cor`、`1@os_a`、`1@rgsr`、`sp_cor`…）、`fields/fRO`、`fields/rRO`（伺服器專屬地圖）、`fields/tools`（轉檔工具）。
- `fields/FieldpackVersion.txt`：`2.0.5`；`fields/News.txt`：舊版 field pack 更新紀錄（例：1.6.2 加入 Einbroch、Juperos、Lighthalzen；1.6.1 加入 Ayothaya、保留舊 Payon 為 `old_payon.fld`）。
- servers.txt 可用 `fields_folder`（或 `fieldsFolder`）指定伺服器專屬資料夾：laRO → `fields/laRO`、ROla → `fields/ROla`。**此 clone 中這兩個資料夾不存在**，會退回全域 `fields/`（見下方搜尋順序）。

## 2. .fld2 格式（以 `src/Field.pm::loadFile` 與轉檔工具為準）

```
offset 0: uint16 LE  width
offset 2: uint16 LE  height
offset 4: width*height 個 uint8，每格一個 tile 旗標
          index = y * width + x   （Field::getOffset）
```

可選擇 gzip 壓縮成 `.fld2.gz`（`Compress::Zlib::gzopen` 讀取）。

Tile 是**位元旗標**（`src/Field.pm` 常數）：

| 常數 | 值 | 意義 |
|---|---|---|
| `TILE_NOWALK` | 0 | 不可走 |
| `TILE_WALK` | 1 | 可走 |
| `TILE_SNIPE` | 2 | 可穿越射擊（遠程攻擊／LOS 可通過） |
| `TILE_WATER` | 4 | 水 |
| `TILE_CLIFF` | 8 | 懸崖 |

`isWalkable` / `isSnipable` / `isWater` / `isCliff` 都呼叫 XS 的 `PathFinding::checkTile(x, y, flag, width, height, \rawMap)`。`checkLOS` / `canAttack` 依是否遠程使用 `TILE_WALK|TILE_SNIPE` 或 `TILE_WALK`。

### 舊 .fld 格式（`fields/tools/gat_to_fld.pl`、`fld_to_fld2.pl`）

`.fld` 同樣是 `uint16 width, uint16 height` ＋ 每格 1 byte，但值是「列舉型」：0 可走、1 不可走、2 不可走水（不可射）、3 可走水、4 不可走水（可射）、5 懸崖（可射）、6 懸崖（不可射）、7 未知。`fld_to_fld2.pl` 用同一張 `@TILE_TYPE` 表轉成位元旗標。

## 3. 衍生檔：.weight / .dist

`loadFile` 會找同名的 `.weight`（尋路權重）；找不到或版本不符時找 `.dist`（距牆距離圖）；再不行就重算並寫回檔案：
- `Utils::makeDistMap` / `makeWeightMap`，實作在 C++（`src/auto/XSTools/misc/fastutils.xs`）。
- 檔頭：`'V#'` ＋ `uint16 version` ＋ `uint16 width` ＋ `uint16 height` ＋ 資料。`.dist` 目前版本 4（註解：v0 寬≠高有 bug、v1 沒把可走水當可走、v3 加強可走水、v4 改用 fld2）；`.weight` 版本 ≥ 1 視為有效。
- 用途：尋路的牆壁迴避（`config.txt` 的 `route_avoidWalls`）。

## 4. 地圖名稱 → 檔案（`Field::loadByName`）

1. `nameToBaseName`：先給 hook `field_nameToBaseName` 機會改寫；否則副本地圖 `^(\w{3})(\d@.*)` 拆成 instanceID 與 baseName（例：`0021@cata` → instance `002`、base `1@cata`）。
2. `sourceName`：依序查 servers.txt 的 `field_<name>`（例：twRO 設 `field_morocc morocc-old`，讓 twRO 的 `morocc` 讀舊版沙漠之都地形）→ `%mapAlias_lut`（`resnametable.txt`，多張地圖共用同一份地形，例如新手村 `new_1-1`…）→ 原名。
3. 搜尋順序：`<fields_folder>/custom/`（使用者自訂，註解說明 git 忽略）→ 伺服器專屬 `fields_folder` → 全域 `$Settings::fields_folder`；`.fld2` 與 `.fld2.gz` 都會找（`_resolveFieldFileFromFolders`，有資料夾索引快取）。

## 5. 從官方 client 的 GAT 轉出：`fields/tools/gat_to_fld2.pl`

用法：在含有 `*.gat`（及對應 `*.gnd`、`*.rsw`）的資料夾執行，逐一轉成 `*.fld2`，再用 `fld2_to_fld2gz.pl` 壓縮。

**GAT 讀法**（腳本實作）：
- 讀 14 bytes 檔頭，`width, height = unpack("V2", substr(header, 6, 8))`（offset 6 與 10 的 uint32）。
- 之後每格 20 bytes：4 個 `float`（四角高度）＋ 1 byte 類型（offset 16）＋ 3 bytes 未使用。
- 類型 0–6 依 `@TILE_TYPE` 對應：0 → WALK、1 → NOWALK、2 → WATER、3 → WALK|WATER、4 → WATER|SNIPE、5 → CLIFF|SNIPE、6 → CLIFF。超出範圍印警告並當不可走。

**水位判斷**（`readWaterLevel`，註解：「as the client does」）：
- 若 `<name>.gnd` 版本 ≥ 1.8：計算偏移跳過 textures、lightmaps、surfaces、cubes 等區塊後讀水面設定；若水分成多個 zone（`columns*rows != 1`）則不支援、整張圖不加水。
- 否則讀 `<name>.rsw`：版本（offset 4 的 big-endian `n`）≥ `0x0206` 代表水資訊在 GND（缺檔或 GND 太舊就不加水）；否則依版本在 offset 171（≥0x0205）、167（≥0x0202）或 166 讀 `float` 水位。
- 每格四角平均高度 `> waterLevel`（RO 座標 Y 軸朝下，所以「大於」代表在水面下，腳本註解特別說明）就加上 `TILE_WATER` 旗標。

舊工具 `fields/tools/gat_to_fld.pl` 只讀 RSW offset 166 的水位，輸出舊 `.fld` 列舉值。

`fields/tools/compareFields/compare.pl`：比較 field 檔差異。

## 6. 取得 client 檔案的其他工具（`tools/`）

- `tools/patch.pl`：預設針對 iRO（註解「Default options are for iRO」）從官方 patch 伺服器下載最近 40 個 patch（`.gpf`/`.grf`/`.rgz`），用外部 `grf_extract`（`https://github.com/OpenKore/grf`）與 `tools/rgz.pl` 抽出 `.txt|.lua|.lub|.gat|.gnd|.rsw`，修正 GRF 內 UCS-2/UTF-8 混雜編碼，並把 `iteminfo.lub` 透過外部 Lua 腳本拆成表格；目標資料夾預設 `~/git/openkore/tables/iRO/official`。servers.txt 的 iRO / idRO 也有 `patchserver`、`patchpath`。
- `tools/rgz.pl`：解 `.rgz`（gzip 後的簡單封存格式：每筆 `type(1 byte 'f'/'d'/'e') + name_len(1) + name + [size(uint32) + data]`）。
- `tools/lua32`：32 位元 Linux ELF 執行檔（`file` 判讀）；`patch.pl` 以 `system 'lua32', 'SeparateItemInfo.lua'` 呼叫它來執行 `iteminfo.lub` 拆解腳本。
