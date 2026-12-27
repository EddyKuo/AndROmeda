# 254 ro_studio 設計

`ro_studio.exe` 是用 Qt 6 寫的資源瀏覽器和紙娃娃工具。這份說明它為什麼這樣設計、程式怎麼分，以及從零做出來的順序。操作方法寫在 [工具使用說明 §3](../../1-guide/103-tools-usage.md#3-ro_studio資源瀏覽紙娃娃物品列表)，這裡不重複。

## 1. 用途與範圍

做這支程式有兩個目的：

1. 看懂資源檔。twRO 的資源包有約 25 萬個路徑，檔名多半是韓文，需要一個能搜尋、能立刻看到內容的工具。
2. 在寫遊戲畫面之前，先確認 `ro_core` 解析和合成角色的結果正確。角色由身體、頭、三層頭飾、武器、盾和披風疊成，錨點、圖層順序或調色盤有一項錯，人物就會散掉。在工具裡一格一格檢查，比在會動的遊戲畫面裡找錯容易。

三個分頁對應三種工作：

| 分頁 | 做什麼 |
| --- | --- |
| 資源瀏覽 | 樹狀目錄、過濾、預覽 SPR／ACT／BMP／TGA／PAL／GAT／RSM，匯出原始檔 |
| 紙娃娃 | 選職業、髮型、裝備、動作和方向，播放動畫，匯出 PNG |
| 物品列表 | 列出外觀表的全部物品，標出目前角色畫不畫得出來，雙擊就穿上 |

這支程式只讀資源，不改 GRF、不連伺服器，也不畫 3D 模型。RSM 只顯示版本、節點、貼圖和面數。

## 2. 需求與限制

| 需求 | 影響 |
| --- | --- |
| 25 萬個路徑要能搜尋 | 路徑樹只在掛載全部來源後建一次；過濾延遲 300 ms 再執行；符合數量在 3,000 以內才自動展開 |
| 兩萬多件物品要能捲動 | 用 `QAbstractTableModel`，圖示捲到才讀，讀過就留在快取 |
| 結果要和遊戲相同 | 合成和換圖規則全部用 `ro_core`，Studio 不另外寫一份 |
| 能放進腳本 | 命令列可以指定造型、存截圖、匯出整組動作後自動結束 |
| 沒有遊戲資源的電腦也要能測 | 不碰 Qt 的判斷抽成 `ro_studio_logic`，測試資料自己造 |
| 壞檔不能讓視窗消失 | 例外不可以從 Qt 的 slot 跑出去，否則程式會直接終止。每個入口都接住例外，寫進狀態列或資訊欄 |

外觀表 `appearance_db.json` 是必要的。沒有它時，資源瀏覽照樣能用，紙娃娃和物品列表沒有資料。產生方式見 [257](257-data-generators-design.md#31-外觀表build_appearancepy)。

## 3. 架構與資料流

```mermaid
flowchart LR
    GRF["GRF 或資料夾<br/>後掛的優先"] --> VFS["ro::Vfs"]
    DB["appearance_db.json"] --> ADB["ro::AppearanceDb"]
    VFS --> TREE["資源瀏覽<br/>路徑樹＋過濾"]
    TREE --> PRE["preview()<br/>依副檔名解碼"]
    ADB --> ITEMS["ItemTableModel<br/>＋ItemFilterProxy"]
    ITEMS -->|"雙擊"| WEAR["equip_item()<br/>六個裝備格"]
    WEAR --> RES["AppearanceDb::resolve<br/>→ ResolvedAppearance"]
    ADB --> RES
    VFS --> RES
    RES --> COMP["compose(DollPose)<br/>＋ro::rasterize"]
    COMP --> CANVAS["SpriteCanvas"]
    PRE --> CANVAS
    COMP --> PNG["PNG 序列"]
```

畫紙娃娃一格的順序：

1. 使用者改職業、髮型、外觀 ID 或調色盤，呼叫 `resolve_doll()`。它從外觀表找出每個部件的 SPR、ACT、PAL，經 `files_` 讀出並解析，結果放在 `doll_`。
2. 改動作、方向、頭部轉向或影格，只呼叫 `render_doll()`。檔案已經在記憶體裡，所以播放動畫時不會讀檔。
3. `compose()` 依錨點和圖層順序排出要畫的圖，`ro::rasterize` 疊成一張 RGBA，交給 `SpriteCanvas` 顯示。

把「讀檔」和「擺姿勢」分成兩步，播放時才不會每格都解壓一次。

## 4. 主要模組與關鍵資料結構

| 檔案 | 內容 |
| --- | --- |
| `ro_studio/src/main.cpp` | 命令列、啟動順序、截圖和批次匯出後結束 |
| `ro_studio/src/studio_window.hpp`、`studio_window.cpp` | 主視窗、三個分頁、掛載、預覽、穿脫裝備、匯出 |
| `ro_studio/src/sprite_canvas.hpp`、`sprite_canvas.cpp` | 顯示一張圖的畫布：棋盤底、縮放、平移、錨點十字 |
| `ro_studio/src/item_model.hpp`、`item_model.cpp` | 物品表格、過濾、圖示快取、可顯示狀態 |
| `ro_studio/src/studio_logic.hpp`、`studio_logic.cpp` | 沒有 Qt 的判斷：影格間隔、SPR 圖片順序、脫裝備、列號檢查 |
| `ro_studio/tests/studio_logic_test.cpp` | 上面那一組的測試 |

`StudioWindow` 的狀態：

| 欄位 | 內容 |
| --- | --- |
| `ro::Vfs files_` | 所有來源。查同名檔時，最後掛的那份優先 |
| `std::optional<ro::AppearanceDb> appearance_` | 外觀表；沒載入時是空的 |
| `std::optional<ro::ResolvedAppearance> doll_` | 目前造型的全部部件，已經解析好 |
| `std::array<std::optional<std::uint32_t>, 6> owners_` | 上、中、下頭飾、武器、盾、披風各由哪件物品佔用 |
| `sources_`、`appearance_path_` | 已載入的路徑，要寫進設定時用 |
| `remember_` | 路徑要不要記到下次。命令列啟動時是 `false` |

`owners_` 記物品 ID，畫面用的是外觀 ID，兩者分開存。一件「上＋中」的頭飾會讓兩格都記同一個物品，圖只畫在最高的那一格。換職業或性別時，`reapply_outfit()` 用物品 ID 重算外觀 ID，新角色畫不出來的就脫掉。

`SpriteCanvas` 的規則：

- 背景是 24×24 像素的棋盤圖樣，看得出哪裡透明。
- 縮放只用 1～16 的整數倍，預設 3，用最近鄰取樣，像素不會糊掉。
- 藍色十字是腳底原點，紅色十字是脖子錨點。

物品有五種狀態：

| 狀態 | 意思 |
| --- | --- |
| `drawable` | 目前職業和性別有對應的圖 |
| `inferred` | 畫得出來，但靠推論，例如披風的 `ClassNum` 超出披風表，改查頭飾表 |
| `no_sprite` | 資源裡沒有對應的 SPR |
| `no_view` | `ClassNum` 是 0，物品本來就沒有外觀 |
| `unknown_slot` | 伺服器資料庫沒有記裝備部位，要使用者自己選 |

## 5. 重要設計決定與理由

| 決定 | 理由 |
| --- | --- |
| 用 Qt 6 Widgets | 這支程式大半是樹、表格、選單和分頁，Qt 有現成的 model／view。遊戲畫面才需要 GPU，所以 client 用 SDL3，兩邊只共用 `ro_core` |
| 不碰 Qt 的規則放進獨立函式庫 | 測試不必開視窗，也不必安裝 Qt 平台外掛 |
| 每次掛載一批來源只重建一次樹 | 25 萬個路徑逐一重建會很慢，所以 `mount_all()` 先全部掛好再建 |
| 播放間隔用 ACT 的值 × 24 ms | 這是 ACT 的時間單位。值不合理（NaN、無限大、零或負數）時用 150 ms，上限 60,000 ms，避免計時器變成 1 ms 一次 |
| 站立和坐下只算 1 格 | 這兩個動作的多格資料用來表示頭部轉向，由「頭部轉向」控制，不能拿來播放 |
| 穿上武器後可能自動換動作 | 官方 ACT 在站立、坐下時常常沒有武器圖。看不到時自動跳到第一個畫得出來的動作，並寫在狀態列 |
| 命令列給的路徑不記住 | 腳本跑一次不應該改掉使用者平常的設定 |
| 匯出序列先算完全部影格再存檔 | 要先知道全部影格的範圍，才能讓所有 PNG 用同一個畫布大小、腳底落在同一點 |

`auto_load()` 的搜尋順序：先用上次記住的路徑，但必須每個檔案都還在。否則從執行檔所在資料夾、往上三層和目前工作目錄找 `assets/twro/` 的 GRF 或 GPF，以及 `appearance_db.json`（或 `build/appearance_db.json`）。GRF 的順序固定是 `data0.grf` 最先、`data.grf` 最後，其他夾在中間，和 `ro_client` 一致。只要命令列給了來源、`--appearance` 或 `--no-auto-load`，就不做自動搜尋。

設定存在 `QSettings`，組織名 `ro-research`、程式名 `ro_studio`，鍵只有 `sources` 和 `appearance` 兩個。

## 6. 從零做出來的步驟順序

1. 先完成 `ro_core` 的 GRF、SPR、ACT、PAL、BMP、TGA 解析，每種格式都有測試（[252](252-ro-core-design.md)）。
2. 開一個 Qt 視窗，掛載一個 GRF，把 `Vfs` 的路徑列成樹。做過濾，確認 25 萬筆時不會卡住。
3. 寫 `SpriteCanvas`，先顯示一張 BMP，再顯示 SPR 的一張圖。
4. 加 ACT 預覽。下方數字是「動作 × 8 ＋方向」，拿身體 SPR 檢查八個方向。
5. 用 `build_appearance.py` 產生外觀表，載入後先只畫身體和頭。這一步檢查脖子錨點，兩個十字就是為此加的。
6. 加頭飾、武器、盾和披風，對照不同方向的前後順序。
7. 加播放。影格間隔抽到 `studio_logic` 並寫測試。
8. 做物品列表和六個裝備格，處理佔多格的頭飾、換職業後重算、沒有部位資料的物品。
9. 加匯出 PNG 和動作序列，確認全部檔案同尺寸、腳底對齊。
10. 加命令列參數、自動搜尋和記住路徑，最後處理 Windows 的 Qt DLL 部署。

第 5 步完成時，`ro_core` 的紙娃娃合成就算驗證過，可以接著做 `ro_client`。

## 7. 建置

| 項目 | 值 |
| --- | --- |
| CMake 選項 | `RO_BUILD_STUDIO`，預設 `OFF` |
| 相依 | Qt 6.5 以上的 Widgets、`ro_core` 及它的 zlib 等相依 |
| 目標 | `ro_studio_logic`（靜態函式庫）、`ro_studio`、`ro_studio_logic_test` |
| 產物 | `build/ro_studio/Release/ro_studio.exe`，安裝後在 `dist/studio/ro_studio.exe` |

```powershell
cmake -S . -B build -DRO_BUILD_STUDIO=ON -DCMAKE_PREFIX_PATH=<Qt 的安裝路徑>
cmake --build build --config Release --target ro_studio ro_studio_logic_test
cmake --install build --config Release --prefix dist
```

其他共用設定（vcpkg、Qt 版本、Linux 字型）見 [101](../../1-guide/101-build-server-and-client.md) 和 [251](251-programs-overview-and-build.md)。

幾個容易卡住的地方：

- Windows 建置後會自動執行 `windeployqt`，把 Qt DLL 和平台外掛放到執行檔旁，安裝時對 `dist/studio/` 再做一次。`windeployqt` 從 `qmake` 的同一個資料夾找，找不到就略過這一步，這時要自己複製 Qt DLL。
- 原始碼有繁體中文字串，MSVC 要加 `/utf-8`，CMake 已經設好。
- 執行檔是視窗程式（`WIN32_EXECUTABLE`），命令列的錯誤訊息在一般主控台不一定看得到。寫腳本時請檢查回傳值。
- macOS 上是 app bundle，安裝規則有對應的 `BUNDLE DESTINATION`。

## 8. 命令列參數

完整參數表在 [108 命令列參考](../../1-guide/108-command-line-reference.md)，例子在 [工具使用說明 §3.5](../../1-guide/103-tools-usage.md#35-命令列參數)。這裡只列和設計有關的行為：

- 位置參數是來源，先寫的優先順序低。
- `--screenshot` 在視窗顯示 500 ms 後擷取，然後結束；存檔失敗時回傳 1。
- `--export-sequence` 至少寫出一個檔案時回傳 0，否則回傳 1。
- `--doll` 填外觀 ID，`--equip` 填物品 ID。後者走的規則和在選單裡穿裝備相同。

## 9. 怎麼驗證

```powershell
ctest --test-dir build -C Release -R ro_studio_logic --output-on-failure
```

自動測試檢查：

| 項目 | 內容 |
| --- | --- |
| 影格間隔 | 一般值、NaN、無限大、零、負數，以及上限 |
| SPR 圖片順序 | 先調色盤圖、再真彩圖，超出範圍時沒有結果 |
| 裝備 | 佔多格的物品脫掉時，每一格都清空 |
| 列號 | 過濾後的列號無效或超出範圍時不會取到別的列 |

視窗本身沒有自動測試，手動檢查用命令列比較快：

```powershell
dist/studio/ro_studio.exe --tab 1 --doll 4008,5,0,0,0,0,0,0,0,0 --equip 2254,1163 --screenshot doll.png
dist/studio/ro_studio.exe --doll 1,5,0,0,0,0,0,0,2,0 --export-sequence frames
```

第一行看身體、頭、頭飾和武器有沒有對齊；第二行檢查輸出的 PNG 是否同尺寸。整份外觀表的檢查交給 `ro_appearance_audit`（[256 §6](256-command-line-tools-design.md#6-ro_appearance_audit外觀稽核)），它會跑過每個職業和每件物品。

## 10. 已知限制

- RSM 只顯示文字資訊。要看 3D 模型，用 `ro_client` 開地圖，或用 [255](255-ro-city-design.md) 的匯出程式轉成 `.glb`。
- 不能編輯或回寫 GRF，打包用 `ro_grf_tool pack`。
- 自動搜尋時的 GRF 順序是推論。本機資源沒有 `DATA.INI` 可以對照官方順序。
- 外觀 ID 和物品 ID 的對應取決於外觀表，更新資源後要重新產生。
- 視窗互動沒有自動化測試。
