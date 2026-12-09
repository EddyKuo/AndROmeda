# ro_core 開發進度與接手紀錄

本頁彙整 2026-12-04 起的實作、整合與實測紀錄。2024 年底規格初稿及較早的研究回顧見 [台服與自研時間軸](../history/00-ro-community-history-and-journey.md)。repo 根目錄的 CMake 專案包含 C++20 靜態庫 `ro_core`、GRF 命令列工具、選用的 Lua 5.1 資料匯出工具，以及共用 `ro_core` 的 Qt 6 `ro_studio` 與 SDL3 `ro_client`。

[工具操作](../guides/12-tools-usage.md) · [客戶端功能與驗證](../development/ro-client-features/README.md) · [分支與文件狀態](16-branch-status.md) · [問題與審查](../development/issues/README.md)

## 已實作

| 模組 | 目前可用的功能 |
| --- | --- |
| VFS | GRF `0x102`、`0x200`、`0x300`，記憶體映射、DES 項目解碼、zlib、CP949 路徑轉碼。本機資料夾和多個 GRF 可混合掛載，最後掛載的來源優先。 |
| 紙娃娃 | SPR、ACT、PAL 解析。依角色與鏡頭方向選幀，處理站立與行走時序、錨點、盾牌與披風排序和多欄位頭飾去重。輸出與繪圖 API 無關的 `DrawCommand`。 |
| 外觀映射 | `AppearanceDb` 依角色與外觀 ID 載入 SPR／ACT／PAL。離線工具可從 LUB 表和 GRF 檔表生成 JSON，並以職業或部件編號區分共用與專屬資源。JSON 另含職業清單（ID、roBrowserLegacy 常數名、身體檔名）和每件物品的裝備部位；`items()`、`jobs()` 列出全部，`equip_id()` 依 roBrowserLegacy 規則換算物品要畫的外觀 ID（盾牌先找物品 ID 的專屬圖，再退回 `ClassNum`）。 |
| 地圖 | RSW、GND、GAT 解析與整圖載入。輸出地面與高差牆面、lightmap 圖集、分區水面、A* 路徑和格內高度插值。 |
| 模型與貼圖 | RSM／RSM2 解析、動畫取樣、節點矩陣、模型網格和 RSW 擺放矩陣。BMP 提供洋紅色去背，TGA 保留 alpha。 |
| 紙娃娃點陣化 | `rasterize()` 在 CPU 上把 `DrawCommand` 依序畫成一張 RGBA 圖，保留腳底原點（`ro_core/include/ro/sprite_raster.hpp`）。兩個 GUI 都用它，畫出來的像素一致。 |
| `ro_studio` | Qt 6 Widgets，三個分頁：<br>**資源瀏覽**：依資料夾分層的樹狀檢視，過濾時，有檔案符合的資料夾會保留下來。可預覽 SPR／ACT、BMP／TGA、PAL、GAT 可走格，RSM 顯示版本與節點，右鍵匯出原始檔。<br>**紙娃娃**：職業可從下拉清單選（顯示 ID、常數名和韓文檔名），也可直接輸入 ID。可切換性別、髮型、兩種調色盤、動作、8 方向、鏡頭方向與頭部轉向，上、中、下頭飾和武器、盾、披風各有一個物品選單（可打字搜尋），只列出依伺服器資料庫畫在那一格的物品；旁邊唯讀的欄位顯示換算後的外觀 ID。角色方向用轉盤選，往下是 0（南，面向畫面），順時針依序是西南、西、西北、北、東北、東、東南，旁邊會寫出方位（方位名依 roBrowserLegacy `src/Renderer/Entity/Entity.js`）。站立（動作 0）和坐下（動作 2）的三個影格是頭部轉向（正面、右、左），不是動畫，所以這兩個動作只有 1 格，頭往哪轉由「頭部轉向」決定，`ro_client` 站著時也一樣（同 roBrowserLegacy `EntityRender.js` 的 `calcAnimation`）。佔多格的頭飾（例如太陽神頭盔是上＋中）只畫在最高那一格，其他格顯示「被某物品佔用」；穿上新物品時，和它搶同一格的物品會一起脫掉，跟遊戲裡一樣（規則見 `upstream/rathena/src/map/pc.cpp` 的 `pc_set_costume_view` 前段）。另有播放、逐格、錨點十字線、放大、平移、匯出單張 PNG，以及匯出整個動作序列（目前方向或 8 方向，所有 PNG 同尺寸、腳底對齊）。<br>**物品列表**：列出外觀表裡的全部物品（twRO 20,799 件），名稱前面畫出物品圖示（iteminfo 的 `identifiedResourceName` 對到 `data/texture/유저인터페이스/item/{名稱}.bmp`，20,755 件找得到圖），可依 ID、`ClassNum`、名稱和部位過濾（部位以實際畫出的那一格為準），並標出目前職業與性別畫不畫得出來。伺服器資料庫查不到部位的物品標成「部位未知」，雙擊時跳出選單讓你自己選要穿在哪一格。雙擊就穿到紙娃娃上；目前動作沒有這件的圖層時，自動切到第一個有圖的動作。 |
| `ro_client` | SDL3＋OpenGL 3.3。載入整張地圖，畫 GND 地表（含 lightmap 與 RSW 光源）、時間 0 的 RSM 模型和平面半透明水面。角色以面向鏡頭的 billboard 顯示，左鍵點地走 A* 路徑，右鍵拖曳旋轉鏡頭，滾輪縮放。加 `--online` 會連 rathena：登入、選角、進入角色所在地圖，點地改成送移動請求，照伺服器回覆走；視野內的玩家畫紙娃娃，NPC 和魔物畫身體圖（外觀表的 `actors`，來自 jobname.lub）；走進傳送點會換地圖（用法見 [12-tools-usage.md](../guides/12-tools-usage.md) §4.1）。 |
| 工具 | `ro_grf_tool` 可查封存版本、列檔、驗證或擷取單檔。`ro_lub_dump` 可讀 Lua 5.1 原始位元碼和 GRF 內的 LUB。`build_appearance.py` 核對資源配對並產生本機外觀清單。`ro_appearance_audit` 逐一檢查外觀清單裡每個職業與每件物品能不能畫出來，並輸出 TSV 報表。 |

## 已驗證

2026-12-04 在 Windows 11（Visual Studio 2022 17.14、x64、vcpkg）以 Release 建置，當時八項 CTest 全數通過，涵蓋 GRF／VFS、GRF DES 與 `0x1xx` 封存、外觀映射、紙娃娃、場景載入、SPR／ACT、貼圖與 RSM。測試只用自製資料，沒有 twRO 安裝包的機器也能跑。同一天也在 Linux（Ubuntu 24.04 Docker 容器、GCC 13.3、CMake 3.28）建置，連同 `-DRO_BUILD_LUB_TOOLS=ON` 與地圖掃描都沒有編譯警告，八項 CTest 全數通過；Linux 的地圖掃描結果和 Windows 完全一致。先前 macOS Release 跑過當時的七項。之後加了 `ro_sprite_raster`，Windows 和 Linux 容器重跑九項都通過。加入物品清單後重跑，Linux 的 `ro_sprite_raster` 失敗：`TextureImage` 的寬高沒有初始值，空白結果在 GCC 下是任意數字（MSVC Release 剛好是 0）。現在欄位預設為 0，兩個平台九項都通過。

- `ro_grf_cipher` 的 DES 已知答案取自 roBrowserLegacy `src/Loaders/GameFileDecrypt.js` 的純 JS 路徑（`decodeFullJS`、`decodeHeaderJS`），兩邊對同一份輸入逐 byte 一致。
- 本機 twRO 的 `data0.grf`、`event.grf` 和 `data.grf` 已分別驗證 89,769、37 和 155,370 個檔案能完整解碼。逐檔解析另涵蓋 115,278 個 ACT、40,171 個 SPR 和 4,484 個 PAL。
- 本機 `data.grf` 已檢查 47 個 RSW、42 個 GND 和 308 個 RSM／RSM2。Prontera 的 1,304 筆場景配置可對應到 63 份模型，地形產生 56,996 個三角形及 5,235 張 lightmap 切片。
- 外觀工具的 `--job-reference` 會讀取本機 roBrowserLegacy 的職業、髮型及武器繼承表。已配對 307 個參考職業中的 299 個，產生 175,295 筆部件映射和 4,705 筆調色盤（2026-12-04 第二次重跑；第一次為 58,683 筆，增加的幾乎都是共用 SPR 的披風，見下方「外觀資料缺口」）。另以 `--item-info` 匯入 20,799 筆物品 ID、`ClassNum` 與顯示名稱，以 `--item-db upstream/rathena/db/re/item_db_equip.yml --item-db upstream/Hercules/db/re/item_db.conf` 補上 8,409 件的裝備部位（rathena 優先，Hercules 只補 rathena 沒有的物品，且只採用武器與防具類型）。還有 247 件有 `ClassNum` 但兩邊都查不到部位；三種頭飾共用同一張 sprite 表，光看 `ClassNum` 分不出是上、中還是下。新手與 Doram 都已做站立、走路各八方向的影格索引檢查。
- `ro_appearance_audit` 對 twRO 兩個 GRF 的檢查結果（2026-12-04）：
  - 外觀表引用的 81,697 組 SPR／ACT 和 2,789 個 PAL 全部能解析。另有 416 個動作沒有影格、8,055 個圖層指向不存在的影像編號，繪製時都會略過。
  - 299 個職業的男女共 568 種組合，裝上頭之後，站立和走路的 8 個方向都畫得出非空白的圖。
  - 物品（每件只檢查實際畫出的那一格）：5,599 件正常；45 件的官方 ACT 每個圖層都是 −1，本來就不畫（40 件拳套 `ClassNum` 12，以及頭飾 1230、1309）；5 件服飾披風改用頭飾表才畫得出來（推論，見下方）；23 件在 twRO 資料裡找不到 sprite；505 件有部位但 `ClassNum` 是 0，沒有外觀。查不到部位的物品，稽核先假設畫在上頭飾。
- 將 `data0.grf` 和 `data.grf` 一起掛載，掃描 1,081 個 RSW。修正前 932 張完整載入、149 張失敗；修正後 1,077 張載入，剩下 4 張是封存檔裡本來就沒有對應的 GND（例如 `data/bat_c02.gnd`、`data/p_track02.gnd`）。沒有模型解析失敗；1 張地圖的 GAT 含非有限高度，現在也能載入。掃描程式是 [manual_map_survey.cpp](../../ro_core/tests/manual_map_survey.cpp)，用本機 twRO 大型資源，只供手動驗證。
- 兩個 GRF 合計 9,027 個 RSM：1.4 版 6,583、1.5 版 490、2.2 版 392、2.3 版 1,562。1.5 版的 490 個全部在 volume box 數量後面多一個 int32，和節點數無關，490 個的值都是 0（前面的關鍵影格數和 volume box 數也都是 0）。roBrowserLegacy、BrowEdit3、Korangar 都沒讀到檔尾這段，RRL 沒有 RSM 頁面，所以用途無法判定（推論：檔案層級的計數或保留欄位）。`RsmModel::unparsed_bytes` 會留下這個數字，不影響解析。
- GUI（Windows，Qt 6.8.1 MSVC 2022、SDL 3.4.22）：
  - `ro_studio` 以 twRO 資料畫出劍士（職業 1）站立與戰鬥姿勢的正面和背面，頭和頭飾跟著脖子錨點。武器與盾只在有圖的動作出現（站立、坐下的 ACT 圖層編號是 −1），背面時盾畫在身體後面。
  - `ro_client` 載入 Prontera：1,304 筆配置、63 份模型、56,996 個地表三角形、8,811 個模型三角形，貼圖沒有缺檔。用接近正上方的鏡頭把 GAT 不可走格疊到畫面上，建築、圍牆都對得上，確認東西南北方向沒有鏡像。
  - `ro_studio` 物品列表：以「天使」過濾出 203 件；在騎士領主（4008）身上穿天使髮圈（2254）、武器 1163、墮天使之翼（2589）都正確顯示；8 方向序列匯出 48 張 PNG，尺寸一致。
  - 兩者都有 `--screenshot` 參數，啟動後不用操作就會自動存圖並結束，方便重跑比對。

資料來源與精確版本見 [twRO 解包實測](../research/foundations/08-grf-extraction-tools.md#5-twro-官方安裝包解包實測2026-12-04)。程式分工與完整驗收規格見 [PRD](10-implementation-prd.md)。

## 待完成與交接順序

1. **和官方 client 對照畫面**。工具已經能畫，但畫得對不對，要有官方 client 的截圖才能判斷：配件錨點（RRL 說武器、盾也錨在身體，roBrowser 和 ro_core 只讓頭和頭飾對齊身體錨點，見 [08-paper-doll.md](../research/client-research/08-paper-doll.md) §2）、圖層順序、ACT 24／25 ms，以及 RSM2 動畫的兩種算法（[03-file-formats.md](../research/client-research/03-file-formats.md) §2 第 12–14 項）。需要使用者提供同一角色、同一動作的官方截圖。
2. **rAthena 連線（PRD M1B）**：2026-12-04 完成無畫面驗證。`PACKETVER` 定為 20260219（Main，理由見 [version-matrix.md](version-matrix.md) §7）；rathena 用 `server/` 的 Docker 設定建置執行，`ro_connect_test` 能登入、列角色、選角、進入地圖並重連（實測見 version-matrix.md §6）。封包編解碼在 `ro_core` 的 `ro/protocol.hpp`，有離線單元測試 `ro_protocol`。連線已接進 `ro_client` 畫面（2026-12-04，見下方第 3 點）。PIN 碼加密與登入流程在 2026-12-05 補上（`ro_core` 的 `ro/pincode.hpp`，只有離線單元測試，見 [ro-client-features/session-hud.md](../archive/ro-client-features/session-hud.md) §3）；SP、物品、技能等狀態封包也已在 `ro_client` 接上（見下方第 3 點）。
3. **`ro_client` 線上模式**：2026-12-04 對本機 rathena 實測可登入、進 Prontera、點地走路（伺服器回覆的終點和畫面一致）、看到視野內 11 個 NPC，在 prt_fild08 看到魔物走動與離開視野，走進傳送點換到 Prontera (156, 26)。連線程式在 `ro_core` 的 `ro/net.hpp`（`ro_connect_test` 也改用它），移動與單位封包的欄位位置是在 rathena 容器裡用 g++ 以 `PACKETVER=20260219` 編譯 `packets_struct.hpp` 後算出來的（idle 108、spawn 107、walking 114 bytes），解碼有單元測試。還沒做：
   - 公會旗（job 722）等 `.gr2` 3D 模型的單位，2026-12-08 起畫成會動的模型（[gr2.md](../development/ro-client-features/gr2.md)），之前是色柱。NPC、魔物的圖在 2026-12-04 補上：Prontera 的 NPC 和 prt_fild08 的 Poring、Fabre 都畫得出來。
   - 2026-12-04 補上頭上的名字和 HP（自己的 HP 數字和血條、受傷魔物的血條，文字用 `stb_truetype` 加系統字型），以及攻擊：點魔物持續攻擊、太遠時走近再打、攻擊與受傷動作、傷害數字、死亡與回儲存點（[12-tools-usage.md](../guides/12-tools-usage.md) §4.1）。2026-12-05 補上的有：坐下和站起來（Insert 鍵）；背包視窗（Alt+E，三個分頁、圖示、數量、重量、雙擊使用）；撿東西，包括地上物品的圖和名稱、點物品走過去撿（`ro_core` 新增 `AppearanceDb::resolve_item`）；基本資訊框（等級、經驗值、HP、SP、Zeny）和能力值視窗（Alt+A，加能力點、升級提示）；技能視窗（Alt+S，加技能點、雙擊使用、選目標、走近再放、詠唱條）；以及聊天（一般聊天、密語、公告、NPC 說話、頭上文字）、NPC 對話視窗（說話、下一步、選單、數字／文字輸入、關閉）、穿脫裝備與裝備視窗、丟棄物品、外觀變更封包 `0x01d7`、死亡視窗與被復活、快捷列（F1～F9）、NPC 商店（買、賣）、表情（`/ho` 等指令與頭上動畫）、倉庫（存入、取出、關閉）、隊伍（建立、邀請與回應、離開、隊伍聊天、隊伍視窗）、交易（請求與回應、放物品與 Zeny、確定、交易、取消）、NPC 立繪、小地圖（地圖圖片、自己、隊友、NPC 標記）、聊天室（建立、進入、離開、房主設定、密碼、換房主、踢人）、好友名單、手推車（放入、取出）、露天商店（開店、購買）、收購商店（開店、賣給別人的收購店、收齊自動關閉）、商店搜尋（檢索卡、`/search`、價格範圍、卡片條件、結果分頁、點結果看位置或直接開店）、公會（建立、邀請、聊天、離開、解散、開除、公告、頭上的公會名、職位名稱／權限／稅率、成員換職位、公會技能與點技能、同盟與敵對、徽章上傳與顯示）、倉庫和手推車之間直接搬物品、角色背後的手推車圖（自己和別人）、自己身上的狀態列表（含圖示與說明）、石化／冰凍／中毒／隱匿等身體狀態的外觀（含睡眠、暈眩頭上的圖，石化、冰凍停住動畫）。同一天補上的特效有：技能特效的 STR、SPR、CYLINDER、3D 粒子和 QuadHorn 冰錐（攻擊、輔助、地面技能、地上的技能物件 `0x09ca`／`0x0120`，以及伺服器指定的效果 `0x01f3`／`0x0b69`），`ro_core` 新增 `ro/str.hpp`；另有冰牆改地圖格子（`0x0192`）、技能視窗的技能樹檢視（`skilltreeview.lub`，`ro_lub_dump` 新增 `--stub`）、狀態特效（`StatusEffectTable.js` 加 client 的 `ez2streffect.bson`）、玩家進出場和傳送點的特效、用精靈圖的 3D 特效（`spriteName`）、2D 特效（一般攻擊命中的光芒等）、FUNC 裡冰箭術／火箭術的 BoltRain、冰凍術的 IceSpikes、詠唱鎖定圈 LockOnTarget、詠唱光環（依屬性或技能指定）與 CastCircle 魔法陣、武僧氣彈（SpiritSphere）、CastRing、CastCone、CastFunnel。音效（技能特效、動作、受擊；SDL3）也是 2026-12-05 補上。
   - 2026-12-05 由五條分支平行開發後合併（說明見 [ro-client-features/](../development/ro-client-features/README.md)，選項見 [12-tools-usage.md](../guides/12-tools-usage.md) §4.2）：背景音樂、斷線自動重連、PIN 碼、畫面 HUD、PRIM／WATERFALL／TRAIL／AREA_SPAWN 效果列、大部分 FUNC 效果（MagicTarget、PropertyGround、MagicRing、歌舞地板、Quake 等）。
   - 同一天第二輪又合併四條分支：RSM 效果列 19 列（陷阱模型）、地圖 RSW 上的效果物件（瀑布、煙等，效果改成離線也會播）、角色身體效果 26 列、等級 99 光環與 Level99Bubble、CasterMarks 的加亮身體與發光分身、WarlockSphere、畫面效果（中毒、黑暗、幻覺）、天氣、NPC 指定的音樂與音效、視窗內登入與 PIN 數字鍵盤。
   - 第三輪再合併四條分支：登入、伺服器選擇、選角、建立與刪除角色畫面；火把等 `absoluteSpriteName` 效果、殘影 blur 類型 3／4／5、ASSUMPTIO 光暈、QuadHorn 淡出、AREA_SPAWN 縮放、陷阱技能實機施放；天空、夜晚、雨的閃電與水窪、天氣音效、`/weather`；任務、寵物、生命體、傭兵、鑑定／插卡／精煉／修理、設定、表情選單、指令說明視窗。陷阱 RSM 動畫依使用者決定（2026-12-05）改用地圖模型的毫秒讀法。
   - 第四輪再合併四條分支：郵件（RODEX）與新式精煉介面；生命體與傭兵的技能清單和指令、寵物捕捉、自動餵食、進化；喵族建立、改名、換欄位、設定與快捷鍵存檔、快捷鍵設定視窗、斷線時可選回登入畫面；殘影 blur 類型 5 線上確認、soulStrike／drain 動態、箭的飛行時間、效果表欄位盤點。
   - 第五輪再合併四條分支：Esc 選單、看裝備、裝備切換、比較與預覽、技能說明、聊天框分頁與過濾、表情圖示、製作與讀書視窗；世界地圖、導航、任務小幫手、成就、銀行、簽到、公會聯盟、聲望、Sense、PvP、防外掛驗證；現金商城、輪盤、附魔、等級強化、改造、拉菲因、手推車外觀、擺攤紀錄、公會建立解散；技能命中效果、弓的普通攻擊、物品封包的精煉與卡片等欄位、效果表剩下的大部分欄位。合併後另外修了別名地圖（`pvp_y_1-1` 等）傳送就斷線的問題，並實機測完 PIN 鍵盤。
   - 第六輪再合併兩條分支：廣播、獲得物品提示、地名橫幅、物品詳細資訊、獨立密語視窗、私人飛行船、鍛造第二步、寵物捕捉拉霸機；武器外觀（拿弓看得到弓）與攻擊動作、手推車、效果表的繪製順序、詠唱循環、重複播放、SPR 不疊加。
   - 第七輪再合併兩條分支：生命體自動戰鬥（`/homai`，預設關閉）、取消詠唱時移除循環效果、3D 列的 `renderBeforeEntities`、技能命中動作、弓的揮動音效；物品資訊預覽、密語提示音與開視窗設定、拖放、快捷列 4 排、記住視窗開關與帳號、BasicInfo 選單、精煉動畫與音效。
   - 還沒做（各分支說明的「還沒做」一節有完整清單）：
     - 介面：[ro-client-features/ui-windows.md](../archive/ro-client-features/ui-windows.md) §1 已沒有「未做」或「部分」的列。roBrowserLegacy 也沒有的：物品資訊的比較按鈕、視窗調整大小。其餘細項（卡片插圖、精煉等待動畫、齊格飛之證復活、選角畫面的地圖名稱、書本螢光筆）見 [ro-client-features/ui-polish.md](../archive/ro-client-features/ui-polish.md) §7。
     - 技能：傭兵的自動戰鬥與 AI 使用技能；技能動作的影格切片、速度、多段連擊。
     - 實機補測（[ro-client-features/live-verify.md](../archive/ro-client-features/live-verify.md)）已測過看別人的裝備、擺攤購買與紀錄、防外掛答題、水球／火球、拉霸機成功動畫與各種拖放，並修了收攤後商店殘留、買家名字、轉職後職業名稱。簽到領獎在合併後也實測過（暫時在 container 的 `db/import/attendance.yml` 加期間，見 live-verify.md §4.1）。第二次補測（live-verify.md §7）再測了戰鬥中回角色選擇／離開遊戲被拒、傭兵與元素的技能動作、生命體地面技能、效果 216／217／451、隨機選項、附魔完美與升級、等級強化失敗與祝福、輪盤加碼、聲望，並修了回角色選擇後當掉、被拒訊息文字、魔物外觀 NPC 點不到、地面技能落地效果。第三次補測（live-verify.md §10）在 container 裡暫時改資料檔並用 GM 重新載入（沒有重啟，測完寫回並比對相同），測了寵物技能動作、商城特賣頁籤、輪盤加倍入帳、等級強化降級、天氣音效檔名、聲望即時變動，並修了成功率 0 時仍可按「開始強化」而卡住的問題。仍沒有實機測過的只剩 live-verify.md §5：換欄位失敗 reason 1、貓草果實（twRO 沒有 6909）、PCGoldTimer（rathena 不送 `0x0a15`）、雨聲和雷聲的實際聽感。
   - 第八輪先做窮舉盤點（[ro-client-features/coverage.md](../development/ro-client-features/coverage.md)），再分三條分支補上缺口：NPC 市場／以物易物／點數商店、擴充背包、道具清單選擇；隊伍設定、公會邀請與徽章、稱號、右鍵選單、建立聊天室；頭頂文字、頭飾特效、任務圖示等角色表現、畫面設定。盤點結果：介面元件 101 個中 92 個已實作、9 個不適用；收到的封包 563 種中 389 已實作、4 部分、170 不適用；送出的封包 276 種中 262 已實作、1 部分、13 不適用，沒有「未做」。
   - 第九輪（[ro-client-features/final-polish.md](../archive/ro-client-features/final-polish.md)）收掉第八輪留下的項目：地名橫幅改畫在視窗下面、小地圖先畫且背包預設位置照 roBrowser 放在 (0, 172)、寵物表演補齊攻擊／技能／危險／死亡／升級觸發並讀 `data/pettalktable.xml` 顯示台詞、角色清單分頁（HC_CHARLIST_NOTIFY）、ZC_AID、ZC_NOTIFY_TIME 的伺服器時間。盤點統計變成：介面元件 92 已實作、9 不適用；收到的封包 393 已實作、170 不適用；送出的封包 263 已實作、13 不適用，沒有「部分」或「未做」。
   - 第十輪（[ro-client-features/mechanics-coverage.md](../development/ro-client-features/mechanics-coverage.md)）從遊戲內容再盤點一次，工具是 `tools/datagen/audit_mechanics.py`（輸出 `build/mechanics_audit/`）：技能 1635 個（玩家技能 1286，有名稱 1233、說明 1185、技能樹 1137、圖示 1191、效果 854／1125）、物品 29356 種（twRO iteminfo 認得 18929，外觀 7229／7749）、狀態圖示 895 種（名稱 595、說明 584、圖示 612）。補了技能效果 879 → 926、3 轉特性能力值視窗（POW..CRT，`0x0b24`）、86 個職業中文名與 `pcjobname.lub` 後備、職業外觀對照 299 → 314、養子縮小、只有圖示的狀態也顯示（多 113 個）。剩下的缺口多半是 twRO client 本身沒有資料（約 1.04 萬個 kRO 物品、4050–4052 的身體圖），或要移植 roBrowser 自訂 renderer 的 9 種效果，以及要兩個帳號的結婚／收養邀請封包；完整清單與出處見該文件。
   - 第十一輪（[ro-client-features/fx-family.md](../archive/ro-client-features/fx-family.md)）補上 mechanics-coverage 列的 9 種技能效果（450、517、white_pulse 在 roBrowser 也是空的，所以不畫）與結婚／收養的 12 個封包；`@marry`、`@divorce`、叫配偶、收養選單都實機測過。收到收養邀請要 3 個角色（已婚且 70 級以上的父母加小孩），2026-12-06 經使用者同意用 tester、tester2、tester4 實測同意與拒絕，測完逐表還原；ZC_REQ_COUPLE 在 rathena 已註解掉，不會送。雷聲在使用者聽不到合成音後，改播使用者選的 `effect/ef_thunderstorm.wav`（見 weather-extra.md）。
   - 2026-12-06 使用者實際試玩後回報的問題：走路畫面跳動、地面格子框、按住左鍵連續走（[ro-client-features/mouse-walk.md](../archive/ro-client-features/mouse-walk.md)），以及 4K 螢幕字太小（[ro-client-features/dpi-scale.md](../archive/ro-client-features/dpi-scale.md)，依系統 DPI 放大視窗、介面與字型）。兩者都已合併。之後補上遊戲游標（[ro-client-features/cursor.md](../archive/ro-client-features/cursor.md)，含「不能走」游標），ctest 30 項全過。接著依使用者選擇完成 `main.cpp` 重構 A＋B＋C＋D（[ro-client-features/refactor.md](../archive/ro-client-features/refactor.md)）：`main.cpp` 10,922 → 64 行、`online.cpp` 只剩分派；每一步都和行為基準比對一致。之後修掉重構時記下的 4 個 bug（[ro-client-features/bugfix.md](../archive/ro-client-features/bugfix.md)），ctest 34 項全過。
   - 2026-12-06 使用者決定商城第 9 個分頁照 rathena `CASHSHOP_TAB_SALE` 叫「特賣」，並確認聽得到背景音樂與雨聲。client 端做不到的：PCGoldTimer（rathena 不送 `0x0a15`）、貓草果實（twRO 沒有 6909）。換欄位失敗 reason 1 已用 `rawmove` 登入腳本步驟實測（見 char-manage.md）。
4. **`ro_client` 第一版沒做的部分**：RSM 動畫、水面波動與水紋貼圖、霧、遮擋淡出、角色腳下陰影、畫面文字 HUD 都在 2026-12-05 補上（[ro-client-features/map-render.md](../archive/ro-client-features/map-render.md)、[session-hud.md](../archive/ro-client-features/session-hud.md)）。還沒做：RSM2 貼圖 UV 動畫、依地面光照圖讓單位變暗（`getShadowFactor`）、手推車的陰影、霧對天空顏色的影響；RSM2 地圖的動畫時間換算沒有實測。
5. **和 PRD 不同的實作選擇**（可再調整）：
   - `ro_studio` 用 `QPainter` 畫 CPU 點陣化的結果，不是 PRD 寫的 `QRhiWidget`＋shader。換色在 CPU 做；目前一次只畫一個角色，效能還沒量測。
   - `ro_client` 用 SDL3 開 OpenGL 3.3 core context，不是 SDL_GPU。SDL_GPU 需要先把 shader 編成 DXIL／SPIR-V／MSL，本機沒有 `SDL_shadercross` 或 DXC；OpenGL 由驅動程式在執行時編譯 GLSL，三個平台都支援 OpenGL 3.3（目前只在 Windows 實測；macOS 的 OpenGL 已標示淘汰）。
6. **GUI 只在 Windows 建置過**。Linux、macOS 還沒試；`ro_client` 在 Linux 需要 SDL3 的 X11／Wayland 開發套件。

## 2026-12-04 外觀資料缺口

- **沒有配對到的 8 個職業**（4351 druid、4353 karnos、4355 alitea、4356 werewolf、4357 wereraptor、4358–4360 三種騎乘）：名稱取自 roBrowserLegacy `src/DB/Jobs/JobNameTable.js`。twRO 2026-10-02 的兩個 GRF 裡，這些名稱只出現在服裝披風（例如 `data/sprite/로브/c_big_lollipop/남/druid_남.spr`），身體目錄 `data/sprite/인간족/몸통/` 沒有對應檔案，韓文名稱也搜不到。推論：twRO 這版資料還沒開放 Druid 系列，缺的是資源本身，不是對照表的問題。等資料有了，重跑產生器就會配對。
- **盾牌**：
  - 同一個盾牌 ID 常有兩個檔，例如 `검사_남_2189.spr` 和 `검사_남_2189_방패.spr`，共 170 組。roBrowserLegacy `src/DB/Items/EquipmentRules.js` 的 `getShieldPath` 對 ID 大於 2000 的盾牌找帶 `_방패` 的檔名，產生器改成優先用這個。
  - 補上 4 種通用盾牌外觀：1 가드、2 버클러、3 쉴드、4 미러쉴드（`src/DB/Items/ShieldTable.js`），物品沒有專屬圖時由 `ClassNum` 選用，共 604 筆。
- **武器**：`weapontable.lub` 的 101 個具名外觀原本缺 1 個（view 47，檔名後綴 `_13428`）。這把武器只放在 biolo、dragon_knight 等職業自己的資料夾，不在它們繼承的武器資料夾。產生器改成找不到時再查職業自己的資料夾，現在 101 個都有對應。
- **披風**：舊式披風的 SPR 只有一份，各職業各性別只換 ACT，例如 `data/sprite/로브/천사날개/천사날개.spr` 搭 `data/sprite/로브/천사날개/남/검사_남.act`。roBrowserLegacy `src/Renderer/Entity/EntityView.js` 找不到職業專屬 SPR 時，改用 `getRobePathNoSex` 的共用 SPR，ACT 仍用職業路徑（`src/DB/Jobs/ActorResourcePaths.js`）；Doram 用 `{名稱}_doram.spr`。產生器照這個規則補上 116,906 筆共用 SPR 的映射，披風映射現在共 136,229 筆。
- **盾牌 view 6**：rathena `db/re/item_db_equip.yml` 的 Mad_Bunny（2189）是 View 6，GRF 裡各職業都有 `<職業>_<性別>_매드바니.spr`，和其他通用盾牌放在一起。roBrowserLegacy `ShieldTable.js` 只列 1–4，所以 6 = 매드바니 是推論，已加進產生器（268 筆）。
- **書本盾牌（`ClassNum` 5）**：謊言紀錄本（2109）等 7 件。`data/sprite/방패/` 底下沒有書本類的通用圖，也沒有這些物品 ID 的專屬圖，目前畫不出來。
- **服飾披風用頭飾編號**：慶典攤位（420234，`ClassNum` 2412）、日式被爐、波利泳池、資深媒體人、瘋兔雪屋共 5 件，rathena 標成 `Costume_Garment`，伺服器會把 View 直接當披風 ID 送出（`upstream/rathena/src/map/pc.cpp` 設定 `sd->status.robe = id->look`）。但 twRO 的披風表最大只到 307，2412 這類編號只出現在頭飾表（`_C_Festival_Stalls`），`data/sprite/악세사리/` 也有對應的 SPR／ACT。推論：官方 client 對超出披風表的編號改查頭飾表。`ro_studio` 和稽核工具都先照這個方式畫，並標示「推論」；實際行為要有官方 client 才能確認。慶典攤位只在坐下動作有圖層，畫出來是一座把角色圍住的攤位，和物品名稱相符。
- **頭飾與披風沒有圖**：15 件頭飾畫不出來。其中 `ClassNum` 881、883、1074 不在 `accname.lub`；其餘（例如 323、1176–1187、1891）表裡有名稱，但 GRF 沒有頭飾用的 `data/sprite/악세사리/` 圖，有些只有掉落物用的 `data/sprite/아이템/` 圖。披風則有 1 件：餅乾派對（20540，`ClassNum` 41 = `SnackParty`），`data/sprite/로브/` 底下沒有這個資料夾。
- **物品名稱**：twRO 2026 的 `iteminfo_new.lub` 字串是 UTF-8，不是舊版的 Big5。產生器先試 UTF-8，失敗才用 cp950。
- 產生器在 Windows 上的兩個小問題一併修正：診斷訊息的韓文會因主控台字碼頁（cp950）變成 `\uXXXX`，現在改成輸出 UTF-8；用 `/` 寫的相對工具路徑會啟動失敗，現在先轉成絕對路徑。輸出的 JSON 仍以 `\uXXXX` 跳脫非 ASCII 字元，內容是 Unicode，`AppearanceDb::from_json` 會還原。

## 2026-12-04 review 修正

以下各項都對照 roBrowserLegacy 或 rAthena 原始碼修正，並在 CTest 補了對應測試。

| 範圍 | 修正 |
| --- | --- |
| SPR | RLE 的 `00 00` 展開成兩個 0；資料不夠補 0、超出就截掉；全彩影格上下翻轉；調色盤一律取檔尾 1,024 bytes（`upstream/roBrowserLegacy/src/Loaders/Sprite.js`）。 |
| ACT | 事件名稱截到第一個 NUL。 |
| 紙娃娃 | 動作索引超出範圍時取餘數；只有頭和頭飾對齊身體錨點，武器、盾牌、披風照自己的位置畫；暫停時身體與披風維持頭部方向；行走步長改為 4.6（`upstream/roBrowserLegacy/src/Renderer/Entity/EntityRender.js`）。 |
| 外觀 | 調色盤 0 保留內建色；裝備 ID 0 視為空；找不到的部件記進 `skipped`，只有身體缺少時才丟例外；身體或職業有專屬項目時不退回通用項目（Doram）；JSON 錯誤一律轉成 `std::runtime_error`。 |
| GRF | `.gnd`／`.gat`／`.act`／`.str` 只加密檔頭的規則只套用在 `0x1xx`（`upstream/rathena/src/common/grfio.cpp`；roBrowserLegacy `src/Loaders/GameFile.js` 則不分版本套用，兩邊說法不同）；壞掉的舊版項目略過並計數；非 CP949 檔名以 `%XX` 保留；限制解壓後大小。 |
| 地圖 | RSM volume box 改成寬鬆解析；單一模型壞掉只記進 `failed_models`，不拖垮整張地圖；GAT 非有限高度可以載入；新增 `PathRules::rathena`（成本 10／14、上限 32 步）；RSW 版本 ≥ 1.3 才讀水面。 |
| 貼圖 | BMP 支援 BI_BITFIELDS 與 16-bit；洋紅色去背輸出透明黑；帶色盤的全彩 TGA 可讀。 |
| 工具 | Windows 命令列參數改用 UTF-8；`ro_lub_dump` 把 Lua 記憶體限制在 1 GiB，含非 ASCII 的字串輸出成 `bytes_hex`；`ro_grf_tool info` 會顯示略過和 escape 的項目數。 |

另外遇到一個編譯器現象：BMP 原本用 `bit_cast<int32_t>` 後比 `< 0` 判斷 top-down，同一份原始碼在 MSVC 17.14 Release 會把 top-down 圖當成 bottom-up 讀，Debug 則正確。原因還沒查清，現在改成直接判斷無號欄位，`texture_test` 兩種列序都有測。

## 重跑核心驗證

需要支援 C++20 的編譯器、CMake 3.23 以上、zlib、nlohmann-json，POSIX 平台另需 iconv。以下指令適用於單組態建置。Windows 的 Visual Studio 多組態建置另加 `--config Release`，CTest 使用 `-C Release`。

```sh
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --parallel
ctest --test-dir build --output-on-failure
```

需要 LUB 工具時，設定時加 `-DRO_BUILD_LUB_TOOLS=ON`，CMake 會使用固定版本 Lua 5.1.5。外觀清單產生指令見 [PRD 資料映射章節](10-implementation-prd.md)。

手動地圖掃描改用 CMake 選項建置，各平台通用。參數是資源資料夾，預設為 `assets/twro`。

```sh
cmake -S . -B build -DRO_BUILD_MAP_SURVEY=ON
cmake --build build --target ro_map_survey --config Release
build/ro_core/Release/ro_map_survey assets/twro   # 單組態建置的路徑是 build/ro_core/ro_map_survey
```

GUI 預設不建置。`ro_studio` 需要 Qt 6.5 以上，`ro_client` 用 `FetchContent` 下載並靜態連結 SDL 3.4.22（也可加 `-DRO_SDL3_FROM_SYSTEM=ON` 改用已安裝的 SDL3）。Windows 範例：

```sh
cmake -S . -B build -DRO_BUILD_STUDIO=ON -DRO_BUILD_CLIENT=ON -DCMAKE_PREFIX_PATH=C:/Qt/6.8.1/msvc2022_64
cmake --build build --config Release --target ro_studio ro_client
build/ro_studio/Release/ro_studio --appearance build/appearance_db.json assets/twro/data0.grf assets/twro/data.grf
build/ro_client/Release/ro_client --map prontera --appearance build/appearance_db.json --doll 1,5,2,0,0,2,1,0 assets/twro/data0.grf assets/twro/data.grf
```

`ro_studio` 在 Windows 建置後會自動執行 `windeployqt`，把 Qt DLL 複製到執行檔旁邊。

不帶任何資源參數啟動時，`ro_studio` 會自動載入：先用上次掛載過的 GRF 和外觀表（記在 Qt 的 `QSettings`，Windows 是登錄檔 `HKCU\Software\ro-research\ro_studio`）；沒有記錄或檔案已不存在時，就從執行檔所在資料夾、往上三層和目前工作目錄找 `assets/twro/*.grf` 與 `appearance_db.json`（或 `build/appearance_db.json`）。找到的 GRF 依 `data0.grf`、其他（如 `event.grf`）、`data.grf` 的順序掛載，後掛的優先；本機沒有 `DATA.INI` 可以對照官方順序。所以在 repo 裡直接開 `dist/ro_studio.exe` 就會看到人物。`ro_client` 用同樣的規則找 GRF 和外觀表（不記上次的路徑），不帶參數就載入 Prontera；找不到 GRF 時會跳出錯誤視窗。命令列有給 GRF 或 `--appearance` 時不做自動搜尋，也不會蓋掉記住的路徑；加 `--no-auto-load` 可完全關掉自動載入；「檔案」選單也能清除記住的路徑。

`--doll` 的欄位依序是職業、髮型、上／中／下頭飾、武器、盾、披風、動作、方向，可再加 `female`。其他命令列參數：`--equip 2254,1163` 依物品 ID 穿裝備，`--tab 2` 開物品列表，`--item-filter 天使` 預先過濾，`--head-direction 0～2` 設定頭部轉向，`--export-sequence 資料夾` 匯出 8 方向序列後結束。

外觀稽核工具也預設不建置：

```sh
cmake -S . -B build -DRO_BUILD_APPEARANCE_AUDIT=ON
cmake --build build --config Release --target ro_appearance_audit
build/tools/Release/ro_appearance_audit build/appearance_db.json build/appearance_audit.tsv assets/twro/data0.grf assets/twro/data.grf
```

報表每列是一件物品的一個部位，`status` 欄的值：`ok`、`blank_in_data`（官方圖層全是 −1）、`drawn_as_hat_top` 等（改用其他部位才畫得出來）、`no_sprite`、`class_num_0`、`not_composed`（有圖層但組合器沒畫，代表程式有問題）。只有 `not_composed`、解析失敗或有職業畫不出來時，結束碼才是 1。`appearance_db.json` 由 `tools/datagen/build_appearance.py` 產生（見 [PRD 資料映射章節](10-implementation-prd.md)）。

### 收集到 `dist/`

每個工具的參數與範例見 [12-tools-usage.md](../guides/12-tools-usage.md)；安裝時會複製一份成 `dist/README-tools.md`。

建置完成後執行下面這行，所有程式（`ro_grf_tool`、`ro_lub_dump`、`ro_appearance_audit`、`ro_map_survey`、`ro_studio`、`ro_client`，視建置選項而定）、需要的 DLL 和 `build_appearance.py` 都會複製到 repo 根目錄的 `dist/`，不分子資料夾：

```sh
cmake --install build --config Release --prefix dist
```

新建的 build 資料夾預設就裝到 `dist/`，可以省略 `--prefix`。Windows 上會連同 vcpkg 的 `zlib1.dll` 一起複製，`ro_studio` 另外跑一次 `windeployqt` 把 Qt DLL 和外掛資料夾放進去，所以 PATH 不用加 vcpkg 或 Qt 也能執行。`dist/` 已加進 `.gitignore`。

本機測試資源放在 `assets/twro/`，GRF、LUB、解包素材和產生的本機清單均留在開發機。Git 追蹤程式、測試與文件。
