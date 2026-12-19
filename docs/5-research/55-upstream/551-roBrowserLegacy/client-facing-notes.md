# roBrowserLegacy 揭露的「官方 RO client 運作知識」

這份筆記從「研究官方 client」的角度整理 roBrowserLegacy：它為了重寫 client，必須先搞懂官方 client 的檔案、渲染、封包與 UI 行為。以下每點都附來源檔；標「（程式註解）」者代表是專案作者在原始碼裡留下的觀察，不是本文推論。

---

## A. 要讓 client 跑起來，需要哪些官方資源

| 資源 | 用途 | 證據 |
|---|---|---|
| `data.grf`、`rdata.grf`…（GRF 0x200／0x300） | 幾乎所有資產 | `src/Loaders/GameFile.js`、DOCKER.md「What assets are needed」 |
| `DATA.INI` | GRF 載入順序（`數字=檔名`，數字小者優先） | `src/Core/FileManager.js` `init` |
| `BGM/*.mp3` | 背景音樂（選用，沒有就無聲） | `src/Audio/BGM.js`、DOCKER.md |
| `data/clientinfo.xml` | 伺服器清單（若 `servers` 不是陣列）；支援自訂 `<renewal>` | `src/Engine/GameEngine.js` `loadClientInfo` |
| 官方 `.exe`（選用） | 讀 PE 時間戳當 PACKETVER | `src/Utils/Executable.js` |
| `System/*.lub`、`data/luafiles514/lua files/**` | itemInfo、技能、職業名、導航、地圖資訊、簽到、成就…（`loadLua` 時） | `src/DB/Bootstrap/DBLoadPlan.js` |
| `data/*.txt`、`*.csv`、`*.xml`、`*.bson` | 訊息字串、地圖名／BGM、物品、卡片、霧、室內圖、寵物台詞、聲望等 | 同上；清單見 [data-and-db.md](data-and-db.md) §3 |
| `AI/AI.lua`、`AI/USER_AI/AI.lua` | 生命體／傭兵 AI（Wasmoon Lua 5.1 執行） | `src/Core/AIDriver.js` |
| `System/Font/` | client 字型 | `src/DB/Loaders/ClientFont.js` |
| `data/texture/유저인터페이스/**` | 全部 UI 視窗、按鈕 BMP | `DB.INTERFACE_PATH`（`src/DB/DBManager.js` 第 50 行） |
| `data/texture/워터/water{type}{00-31}.jpg` | 水面 32 幀 | `src/Loaders/MapLoader.js` 第 398 行 |
| `data/wav/*.wav` | 音效 | `src/Audio/SoundManager.js` 第 80 行 |
| `bgi_temp.bmp`、登入背景 | 載入畫面 | `GameEngine.js`、`UI/Background.js` |

**韓文路徑**：官方資產路徑大量使用 CP949 韓文（유저인터페이스、워터、몸、버튼소리.wav）。roBrowser 一律以 `windows-1252` 處理 GRF 路徑，把 CP949 位元組當成 Latin-1 字元原樣保存（例如原始碼寫 `'\xB9\xF6\xC6\xB0\xBC\xD2\xB8\xAE.wav'`＝버튼소리.wav）；這也是官方檔名在網頁環境不會亂掉的關鍵（`docs/Encoding.md`）。GRF 查找不分大小寫（程式註解：「case insensitive in official client」），但 Remote Client／Linux 檔案系統分大小寫，需注意。

**伺服器端**：rAthena／Hercules，需關閉 `packet_obfuscation`（或設定對的 `packetKeys`）；部分功能依賴 rAthena web-server（`/emblem/*`、`/userconfig/*`）。

---

## B. 檔案格式：roBrowser 實作所揭露的細節

（完整欄位見 [loaders-and-file-formats.md](loaders-and-file-formats.md)）

1. **GRF**：簽章可為「Master of Magic」或「Event Horizon」；0x200 的實際檔數 = `filecount - skip - 7`；0x300 改 64-bit offset 並在檔表前多 4 bytes；entry 旗標 0x02（header DES + 週期 DES/shuffle）與 0x04（只 header DES）；`.gnd/.gat/.act/.str` 在混合模式下只解 header。
2. **SPR**：版本位元組是 minor 在前；RLE 只壓縮索引 0；調色盤固定在檔尾 1024 bytes；RGBA 圖存成 ABGR；洋紅 `#FF00FF` 視為透明。
3. **ACT**：8 方向 × 動作；layer 有鏡像、顏色、縮放（2.4 起 x/y 分開）、角度、sprite 類型；2.3 起有 anchor 點（頭飾、頭部對齊身體用）；2.1 起有音效表；2.2 起 delay 為 float，**乘以 25 才是毫秒**（官方以 25 ms tick 計）。
4. **STR**：就是 `.ezv` 的二進位版（ezv 0x95、str 0x94）；角度以 1024 等分一圈；每 keyframe 有 src/dest alpha 混色參數。
5. **GND**：tile 顏色是 BGRA；lightmap 每格 8×8，先 64 bytes 陰影（alpha）再 192 bytes RGB；1.8 起水面參數從 RSW 移入 GND，1.9 起水面可分區。
6. **GAT**：每格 4 角高度（×0.2）＋ type；type 0–6 與一些 `0x8000000x` 奇怪值的可走／可射擊／水 對照（`Altitude.js` `TYPE_TABLE`，部分標 `???`）。
7. **RSW**：高度、座標、縮放一律 ÷5（RO 世界座標比例）；2.6 以後水面不在 RSW；2.7 且 build ≥ 221 才多一段資料（註解指出舊 2.7 檔沒有，無條件讀會錯位）；quadtree 不需要。
8. **RSM／RSM2**：RSM2（2.2+）每個 node 存絕對 3×4 矩陣、字串改長度前綴、2.2／2.3 face 編碼不同；2.1 仍是舊版面；RSM2.3 有 UV 貼圖動畫 keyframe；`shadeType` NONE／FLAT／SMOOTH。
9. **GR2**：交給 `granny-ro-js`（Oodle0 解壓、骨架、蒙皮、動畫，自稱「verified vs granny2.dll」）；用於公會旗、守護者、Emperium、部分寶箱與龍等少數怪物。
10. **官方回放 `.rrf`**：100 bytes 字串前綴＋版本＋簽章＋錄製時間；24 個 container；資料以錄製日期時間導出兩把 key 做逐 4 bytes XOR（`imul(k1 + i + 1, k2)`）。規格來源是 `adsonpleal/rrfparser`，僅支援 version 5（`src/Engine/Replay/ReplayParser.js`）。

---

## C. 渲染：roBrowser 如何重現官方畫面

1. **攝影機**：垂直 FOV 15°（`Renderer.vFov`），預設水平角 230（註解保留官方 240），縮放 1–5；室內地圖（`indoorrswtable.txt`）有不同的角度範圍與最大縮放 2.5（`src/Renderer/Camera.js`）。
2. **光源方向**（程式註解）：「官方 client 先繞 X 再繞 Y，但矩陣相乘順序相反，所以要先 Y 後 X」；環境色 `1-(1-diffuse)(1-ambient)`（`MapRenderer.onWorldComplete`）。
3. **地表著色**：`貼圖 × tile 色 × (NdotL·diffuse + ambient) × env`，再 `× lightmap.a + lightmap.rgb`；可選把 lightmap 量化成 16 階（posterize）模擬原版的色階感（`src/Renderer/Map/Ground.fs`）。
4. **水面**：正弦波頂點位移（`waveHeight/waveSpeed/wavePitch`），貼圖 32 幀以 `animSpeed` 輪播，以 60 fps 為時間基準（`Water.vs`、`Water.js`）。
5. **霧**：`fogparametertable.txt` 的 near/far 乘 240 後用 `smoothstep` 混色。
6. **Sprite 圖層順序**（PC）：背向時先盾 → 前向時披風 → 身體 → 頭 → 中/上/下頭飾 → 背向時披風 → 武器 → 武器光效／殘影 → 前向時盾；程式註解說盾牌在某些方向畫在後面「看起來是 client 寫死的」（`EntityRender.js` 第 399–470 行）。
7. **ACT 索引** = `action × 8 + (攝影機方向 + 角色方向) % 8`；動作數不足時取模。
8. **站立時頭部方向（doridori）**：身體直接取 `headDir` 幀；頭部動畫數 ÷3 再偏移 `headDir`（站／坐時）。
9. **走路動畫與距離同步**（程式註解引用官方公式）：`floor(dist × 0.37 × 4 / motionSpeed) % motionCount`，roBrowser 以每格 ≈ 4.6 內部單位換算成 `≈170.2 / delay(ms)`。
10. **索引色 sprite**：GPU 上以單通道貼圖＋256×1 調色盤在 shader 查表，索引 0 透明，並自行雙線性內插（`SpriteRenderer.fs`）。
11. **角色陰影亮度**取自 GND lightmap 的陰影通道（shadowmap），沒有地面處 = 255。
12. **特效**：官方 client 有大量寫死在 exe 的 effect ID 表現，roBrowser 以 640 筆手工資料表（`DB/Effects/EffectTable.js`）重建，類型含 STR、3D、CYLINDER、SPR、RSM、自訂函式等；近期開始以「逐一移植官方效果」的純模擬模組重現原版時序，例如：官方 ring／sphere／flat square 基本圖元以 60-tick 時脈推進（`EffectPrimSim`）、箭矢在弓攻擊命中幀射出並飛 8 幀×24 ms（距離 < 8 格更短，`ArrowFlight`）、地面詠唱圈依技能為 N×N 大小（`MagicTargetSim`）、四轉詠唱光環、Endure（effect 11）、Soul Strike（15）、Cold/Fire Bolt（26/31）、Frost Diver（27/28）、effect 812 的黑白閃爍。四轉技能特效改讀官方 `ez2streffect.bson`（≥ 20211103）。

---

## D. 封包流程（client 視角）

1. **Login**：`CA.LOGIN`（帳號、密碼、`version`、`clienttype=langtype`）；可先送 `CA.EXE_HASHCHECK`；另有 Rijndael 加密的 `CA.LOGIN_HAN`。成功回 `AC.ACCEPT_LOGIN`（≥ 20170315 為 `ACCEPT_LOGIN3`，帶 web auth token）。每 10 秒送 `CA.CONNECT_INFO_CHANGED` 保活。
2. **Char**：連到封包給的 IP（`forceUseAddress` 可覆寫）→ `CH.ENTER` → **伺服器先回 4 bytes 不帶 header 的 AID** → 角色清單（區塊大小隨日期變化，見 network.md §7）→ PIN code → `CH.SELECT_CHAR` → `HC.NOTIFY_ZONESVR(2)`。char 階段用 `CZ.PING` 保活。
3. **Map**：`CZ.ENTER`／`CZ.ENTER2`（≥ 20180307）→ PACKETVER < 20070521 時伺服器同樣先送 4 bytes 原始 AID（程式註解：必須處理 TCP 合併的情況，否則整條串流錯位）→ `ZC.ACCEPT_ENTER(2/3)` → client 載完地圖後送 `CZ.NOTIFY_ACTORINIT`（即官方的 LoadEndAck）→ 伺服器開始送周遭單位。保活用 `CZ.REQUEST_TIME(2)`，可選 `CZ.HBT`。
4. **opcode 會隨 client 日期被「打亂」**：同一動作在不同日期有不同 opcode／長度／欄位 offset（200 個日期區段），來源是 Hercules `packets.h`（`PacketVersions.js`）。
5. **封包 header 混淆**（PacketCrypt）：只加密 client 送出的 opcode，`key0 = key0·key1 + key2`，opcode XOR `(key0 >> 16) & 0x7fff`；只在 map server 連線生效；key 依 client 日期（表內 2010-11-23～2018-03-14）。
6. **長度表**：opcode→長度（`-1` 變長，第 2–3 byte 為長度），依年份與日期細分，衍生自 Hercules。
7. **座標打包**：3 bytes `x10|y10|dir4`；移動封包 6 bytes 起點＋終點＋子格位置（`BinaryReader.readPos/readPos2`）。
8. **單位出現封包**有 11 代（`NOTIFY_STANDENTRY/NEWENTRY/MOVEENTRY` 1～11），由 `src/Engine/MapEngine/Entity.js` 全部處理。
9. **`ZC.UI_OPEN` 類型**：0 BANK、1 STYLIST、2 CAPTCHA、3 MACRO、4 UNUSED、5 TIPBOX、6 RENEWQUEST、7 ATTENDANCE、8 ENCHANTGRADE、9 CHANGE_MATERIAL、10 ENCHANT（`UIOpen.js` 註解）。
10. **文字編碼**：`langtype` 決定 codepage（0 韓 CP949、4 台灣 Big5、14 俄 CP1251…），註解致謝 hercules.ws Clientinfo.xml wiki 與 siriuswhite 的 codepage 文件。

---

## E. 官方 UI／行為的逆向筆記（`docs/reference/`）

這批筆記是對**三個官方 client build** 做觀察與反組譯得到的結論：`ver12`（2008 pre-Renewal）、`2022`（2022-03-30）、`mars26`（2026）。文中的 `fcn.00xxxxxx`、`this+0xa0` 是逆向分析的位址標記，僅供追溯。每份筆記都分「原版 client 怎麼做」與「本移植的偏離（Deviations）」。

- **聊天文字**（`docs/reference/chat/text-parsing.md`）：一行的顏色永遠由封包 handler 決定，不由文字內容決定；`^RRGGBB` 在 ver12 原樣顯示、在 2022／mars26 被刪掉但**從不套色**；`<ITEML>`／`<NAVIL>` 只在新版解析；ver12 在 94 bytes 處於最後一個空白斷行。
- **聊天分頁**（`chat/tabs.md`）：ver12 只有兩個固定分頁；新版可雙擊改名（Enter/Escape 規則詳列）、`+` 新增的分頁預設所有過濾器關閉、最多 10 個分頁（含拆出成獨立視窗者）、首次執行的兩個分頁來自 client Lua 資料而非 exe。
- **寵物說話的名字**（`pet/talk-name.md`）：20131223 前出生封包不帶寵物名，別人的寵物要靠 `CZ_REQNAME` 查（ver12 同一 GID 每 2.5 秒最多查一次）；名字未知時那句話**直接丟棄**，不會用替代字串顯示。
- **騎乘時的身體調色盤**（`renderer/body-palette.md`）：調色盤檔名格式 `몸\%s_%s_%d.pal`（ver12 為 `몸\%s%s_%d.pal`），名稱由職業 ID 查表（ID > 3950 時減 3950）；傳統坐騎（如騎士 7→13、`페코페코_기사`）用坐騎自己的調色盤；韁繩型坐騎（`EFST_ALL_RIDING` 613）在 2022 與 2025-12 build 行為不同；找不到檔時官方會跳「CPaletteRes :: Cannot find File」錯誤框，**沒有 fallback**；調色盤 0 保留內建色。
- **公會**（`docs/reference/guild/`，11 份）：職位變更只送差異、成員清單排序、成員頭像 30×30 裁切、登入通知與 `/li`、`ZC_ACK_REQ_JOIN_GUILD`、資訊分頁的傾向圖與稅點、徽章 24×24 規則、名牌上的徽章是原生 24×24 搭 12 px 字型（約兩倍字高）並置中於名牌、建立／解散對話框、`CZ_REQ_OPEN_MEMBER_INFO`（0x157）在 rAthena 上**永遠不會收到** 0x158 回覆。

---

## F. 與原版的差異（刻意或技術限制）

- **執行環境**：瀏覽器無 TCP，必須經 wsProxy；Electron 版可直連。
- **沒有固定 client 版本**：同一份程式依 PACKETVER＋`renewal` 切換封包與 UI，可「時光旅行」到任一時期的 UI；但官方是每個 exe 一個版本。
- **非官方附加功能**：第一／第三人稱攝影機、後處理濾鏡（FXAA、Bloom、CAS、Cartoon、Vibrance…）、`quality` 解析度縮放、FPS 限制、行動裝置搖桿 UI、外掛系統、`SystemEN/*.lub` 翻譯檔、自訂 langtype（160–164、240–242）、`clientinfo.xml` 自訂 `<renewal>` 標籤。
- **聊天換行**：官方把 `\n` 拆成多筆聊天項目，roBrowser 保留在同一筆內以 `pre-line` 顯示（`docs/reference/chat/text-parsing.md`「This port」）。
- **公會成員資訊**：保留選單項目，沒有回覆時在聊天室說明原因（`member-info-request.md`）。

---

## G. 還缺什麼／不完整的地方（研究時要小心）

1. **新日期 client 的功能覆蓋差**（官方建議 2015 年以前）；`PacketVersions.js` 最後一個出站區段是 `20211103`，長度表到 2025。
2. **UI_OPEN** 只接 7、8、10；char server 的 captcha／改名／換欄位未做；多個出站封包的 64-bit 欄位仍寫 0。
3. **資料表**：`skillnametable.txt`、`skilltreeview.txt`、`leveluseskillspamount.txt`、`tipoftheday.txt`、`GuildTip.txt`、`RecommendedQuests.lub` 未載入；技能 SP 等仍靠內建 `SkillInfo.js`；`StatusInfo.js` 缺多個狀態圖示；`EffectTable.js` 自述「清單未完成、缺音效資訊」。
4. **格式限制**：GRF 僅 0x200／0x300 與標準 DES；STR 僅 0x94；GND 沒有 1.7 以前舊版面的分支；GAT type 2/4/6 意義未確定（標 `???`）；ACT／SPR 有多段「Unknown bytes」直接跳過。
5. **渲染**：`Damage.js`、`Sky.js` 仍是舊式粒子管理；名稱顏色表不完整；其他光環等級（`EntityAura`）、dropEffectMode 0（應從 Lua 取 EffectID）未完成；走路／ASPD 的 delay 機制註明「待研究」。
6. **PACKETVER 自動偵測**只看 exe 副檔名與 3–7 MB 大小，且用 PE 時間戳近似 client 日期。
7. **PacketCrypt key 表**只到 2018-03-14；文件仍說不支援 obfuscation。
8. **文件落差**：WebGL2 實際必要、`.rrf` vs `.rrec`、Service Worker 不存在等（見 [known-issues-and-review.md](known-issues-and-review.md) §3）。
