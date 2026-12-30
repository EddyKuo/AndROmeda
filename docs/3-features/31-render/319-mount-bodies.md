# 319 坐騎身體：職業坐騎、通用坐騎與服裝，還有鷹與狼

2026-12-07 補上。之前 `ro_client` 騎上任何坐騎，畫面都不會變；現在職業坐騎（大嘴鳥、龍、狼、魔導機甲、獅鷲）、商城的通用坐騎（坐騎韁繩），以及婚紗、聖誕裝等服裝，都會換成對應的身體。檢查結果：twRO 資源裡所有 150 個玩家職業都有通用坐騎身體，284 組「職業 × 性別」的坐騎身體共 344 個，全部找得到（[319-mount-bodies.tsv](319-mount-bodies.tsv)）。

## 1. 伺服器怎麼通知

伺服器不會因為坐騎改職業編號。client 得看兩個訊號，自己換身體：

| 坐騎 | 伺服器送的 | 出處 |
| --- | --- | --- |
| 職業坐騎、服裝 | 封包 `ZC_STATE_CHANGE` 的 option 位元：`OPTION_RIDING` 0x20、`OPTION_DRAGON1..5`、`OPTION_WUGRIDER` 0x200000、`OPTION_MADOGEAR` 0x400000、`OPTION_WEDDING` 0x1000、`OPTION_XMAS`、`OPTION_SUMMER`、`OPTION_HANBOK`、`OPTION_OKTOBERFEST`、`OPTION_SUMMER2` | `upstream/rathena/src/map/status.hpp` `e_option`；`upstream/rathena/src/map/pc.cpp` `pc_setoption` 呼叫 `clif_changeoption` |
| 通用坐騎（坐騎韁繩 `Boarding_Halter` 12622、`@mount2`） | 狀態圖示 `EFST_ALL_RIDING`（613）開／關 | `upstream/rathena/db/re/item_db_usable.yml` `setmounting()`；`upstream/rathena/src/map/script.cpp:22890` `sc_start(SC_ALL_RIDING)`；`upstream/rathena/src/map/clif.cpp:10925` `clif_status_load(EFST_ALL_RIDING)`；`upstream/roBrowserLegacy/src/DB/Status/StatusConst.js` `ALL_RIDING: 613` |
| 星帝融合 | 伺服器直接把外觀換成 `JOB_STAR_GLADIATOR2` | `upstream/rathena/src/map/pc.cpp` `pc_setoption`（`new_look = JOB_STAR_GLADIATOR2`） |

## 2. 參考做法

兩個參考 client 的做法一樣：收到 option 或 613 狀態，就用對照表把職業換成騎乘身體的職業編號，再照那個編號載入身體圖。

| 專案 | 做法 | 出處 |
| --- | --- | --- |
| rustnarok-client（MIT OR Apache-2.0） | `sprite_job(job, option)`：先看服裝，再看職業坐騎或融合，最後套通用坐騎表 `ALL_RIDING_BODIES`（157 組）。613 狀態存成外觀上的自訂旗標 `0x80000000`。騎通用坐騎時不畫武器 | `upstream/rustnarok-client/src/actor.rs:176-466`、`:1006-1008`；`upstream/rustnarok-client/src/events.rs:4134-4150` |
| roBrowserLegacy（GPL-3.0，只參考行為） | 613 存成 `allRidingState`，換身體時查 `AllMountTable` 或 `MountTable` | `upstream/roBrowserLegacy/src/Engine/MapEngine/Entity.js:2453`；`upstream/roBrowserLegacy/src/Renderer/Entity/EntityState.js:378-534`；`upstream/roBrowserLegacy/src/Renderer/Entity/EntityView.js:565` |

本專案移植 rustnarok-client 的對照表與判斷順序，並註明出處。roBrowserLegacy 的程式碼沒有複製。

兩邊有一點不同：rustnarok-client 把召喚師 4218 對到 4219（`cart_summoner`），roBrowserLegacy 的 `AllMountTable.js` 沒有召喚師這一列。本專案照 rustnarok-client 做，twRO 資源裡也有 `도람족/몸통/*/cart_summoner_*` 這組圖。

## 3. 實作

| 檔案 | 內容 |
| --- | --- |
| `ro_client/src/mount_body.{hpp,cpp}` | `drawn_job(job, option, all_riding)`：決定要畫哪個職業的身體。`shows_weapon()`：服裝與通用坐騎不畫武器 |
| `ro_client/src/world/all_riding_bodies.inc` | 通用坐騎表 157 組，取自 `upstream/rustnarok-client/src/actor.rs` `ALL_RIDING_BODIES` |
| `ro_client/src/world/world.cpp` `resolve_look` | 身體改用 `drawn_job`，武器照騎乘身體挑（有的坐騎身體有自己的武器圖） |
| `ro_client/src/net/online_units.cpp` | option 裡跟身體有關的位元變了，或 613 狀態開關時，重建該單位的紙娃娃；自己的角色則增加 `hero_look_version` |
| `ro_client/src/app/client_update.cpp` | 重建時傳入 option 與 `all_riding` |
| `ro_client/src/app/client_control.cpp` | 控制介面的 `state.hero.body`、`state.units[].body` 回報實際畫的職業編號（[214-mcp-control.md](../../2-dev/21-client/214-mcp-control.md)） |
| `tools/datagen/build_appearance.py` | 補上 `JobNameTable.js` 沒有的騎乘身體：4219／4221 `cart_summoner`、4245–4248 `해태성제`／`해태소울리퍼`、4309–4315 四轉擴充職業的 `*_riding`，以及盧恩騎士其他顏色的龍 4088–4095 `룬나이트쁘띠2..5`（武器沿用 4080／4081）。名稱參考 `upstream/rustnarok-client/src/job_sprites.txt` |

改完 `build_appearance.py` 後，要照 [103-tools-usage.md](../../1-guide/103-tools-usage.md) §5 重新產生 `build/appearance_db.json`。

## 4. 驗證

### 4.1 全職業資源檢查（`--mount-check`）

```sh
build/ro_client/Release/ro_client.exe --appearance build/appearance_db.json --mount-check OUT.tsv \
  assets/twro/data0.grf assets/twro/data.grf assets/twro/event.grf
```

這個指令不開視窗。外觀表裡的每個玩家職業、每個有身體的性別，都要能解出通用坐騎身體；有職業坐騎的職業，每種坐騎也要解得出來。結果：284 組職業身體，344 個坐騎身體全部找到，沒有職業缺通用坐騎（結束碼 0）。完整結果在 [319-mount-bodies.tsv](319-mount-bodies.tsv)。

不算玩家職業、所以不檢查的有：
- 坐騎與服裝身體本身，例如 13、4080、22、26–30
- 只給 NPC 用的 4050–4052
- 第二套外觀 4331–4350（`JOB_SECOND_JOB_START`，屬於 `LOOK_BODY2`）

rathena 有 4351–4357（德魯伊等新職業）和它們的騎乘身體 4358–4360，但 twRO 資源裡沒有這些身體圖，產生外觀表時會出現「No body SPR/ACT pair」，也就不在外觀表裡。依 2026-12-06 的決定，twRO 沒有的資源不列待辦。

### 4.2 離線截圖

逐一用 `--doll <騎乘身體>,1` 把 150 個職業的通用坐騎畫出來，人工看過總覽圖，每個職業都騎著坐騎。坐騎種類例如：
- 初心者、超級初心者、跆拳道、星帝、忍者：波利
- 騎士系、盧恩騎士：獅子
- 弓手系、詩人、舞孃：鳥
- 槍手系、反叛者、夜行者：機車

杜蘭族的兩組比較小：召喚師是推車，靈魂操控者是小型坐騎。這兩組就是 twRO 資源裡的原圖。

### 4.3 線上實測（`tools/mcp/scenarios/mount_case.py`）

2026-12-07，在本機 rathena 的 prt_fild01 226,167 測試。騎乘的是 `skilltest1`，旁觀的是 `skillally`，兩個 client 都開 `--no-models`。每一步都比對雙方 `state` 回報的 `body`，並各截一張圖：

| 職業 | 步行 | `@mount2`（通用坐騎） | `@mount`（職業坐騎） |
| --- | --- | --- | --- |
| 樞機主教 4256 | 4256 | 4269 | — |
| 盧恩騎士 4054 | 4054 | 4202 | 4080（龍） |
| 騎士 7 | 7 | 4199 | 13（大嘴鳥） |
| 機匠 4058 | 4058 | 4197 | 4086（魔導機甲） |
| 遊俠 4056 | 4056 | 4198 | 4084（狼） |
| 召喚師 4218 | 4218 | 4219 | — |

自己和旁觀者看到的身體編號都一樣，截圖也一致。腳本開始前把兩個角色移到測試格，結束後還原地圖、座標，以及 `skilltest1` 的職業 4046。`@mount` 需要職業的騎乘技能，所以腳本會先下 `@allskill`。

```sh
python tools/mcp/scenarios/mount_case.py --client build/ro_client/Release/ro_client.exe \
    --cwd <repo> --out OUT --rider skilltest1 --rider-char-id 150008 \
    --watcher skillally --watcher-char-id 150010 --map prt_fild01 --cell 226,167 --jobs 4256,4054,7,4058,4056,4218
```

單元測試是 `ro_client/tests/mount_body_test.cpp`，已放進 ctest。

## 5. 還沒做

- 染色角色騎上坐騎時，本專案用坐騎身體自己的調色盤檔，也就是 `build_appearance.py` 照騎乘身體收錄的 `.pal`。如果沒有那個編號的檔案，就不套調色盤，改畫坐騎圖本身的顏色，至少坐騎畫得出來（`ro_client/src/world/world.cpp` `resolve_look`）。官方 client 的規則因版本而異：2022 版的通用坐騎多半用騎乘者的調色盤，2025-12 版改用坐騎自己的（`upstream/roBrowserLegacy/docs/reference/renderer/body-palette.md`「Halter-lead mounts」）。「改用騎乘者調色盤」這條還沒做。
- 第二套外觀（`LOOK_BODY2`，4331–4350）本來就還沒支援，騎乘時的第二套外觀也一樣。roBrowserLegacy 用 `cashMountCostume` 處理（`EntityView.js:565-575`）。
- 頭上特效有一條「騎通用坐騎時頭的位置」規則，rustnarok-client 在 `world_str::Body` 裡用到 `rides`（`upstream/rustnarok-client/src/draw.rs:27-30`），本專案還沒有。
- 推車跟隨距離仍只看 option 的坐騎位元（`ro_client/src/world/cart_follow.cpp:46`），騎通用坐騎時沒有拉遠。roBrowserLegacy 會一起看 `allRidingState`（`upstream/roBrowserLegacy/src/Renderer/Entity/EntityWalk.js:856`）。

## 6. 頭上的鷹與腳邊的狼

2026-12-29 補上。之前伺服器有送「帶著鷹」的狀態，client 卻沒有畫鷹的程式，獵人領了鷹也看不到；遊俠的狼也一樣，只有騎上去才看得到。

![左：獵人的鷹和遊俠的貓頭鷹；右：遊俠的狼](../../images/falcon_warg.jpg)

| 項目 | 內容 | 出處 |
| --- | --- | --- |
| 什麼時候畫 | 玩家的 option 有 `OPTION_FALCON` 0x10 就畫鷹，有 `OPTION_WUG` 0x100000 就畫狼。騎著狼（`OPTION_WUGRIDER` 0x200000）時，狼是角色的身體，不另外畫 | `upstream/rathena/src/map/status.hpp:3030`、`:3046` |
| 圖檔 | 獵人 `이팩트/매`、神射手 `이팩트/매2`、遊俠 `이팩트/owl`、風鷹狩獵者 `이팩트/windhawk_hawk`；狼是 `몬스터/워그`，風鷹狩獵者是 `이팩트/windhawk_wolf`。小獵人、小遊俠共用大人的圖，換成比較小的 ACT | `upstream/rustnarok-client/src/actor.rs` `companion_sprites`；`upstream/roBrowserLegacy/src/DB/Jobs/ActorResourcePaths.js` |
| 鷹怎麼飛 | 離地 25 個世界單位（5 格），從主人背後 2 格飛進來；離 12 以上每 1/60 秒飛 1 單位，12 到 3 之間每次補上距離的 1/20，3 以內停住拍翅 | 同上 `falcon_step` |
| 狼怎麼跟 | 主人走到 15 單位（3 格）外才動，每 1/60 秒跑 0.7 單位；主人倒地時狼也趴下 | 同上 `warg_step` |
| 閃電衝擊（技能 129） | 收到傷害封包時，鷹朝目標腳下俯衝，每 16 ms 走全程的 1/10，飛過頭之後再回到主人頭上 | 同上 `Companion::dive`、`tick` |

程式在 `ro_client/src/world/companion_follow.*`（移植 rustnarok-client，MIT OR Apache-2.0），畫面由 `render_world.cpp` 的 `collect_companions()` 跟手推車一起排序、一起畫。測試是 `ro_client/tests/companion_follow_test.cpp`。

跟參考 client 不一樣的地方：

- **鷹飛得比較高**：本專案的名字和血量畫在頭上（原版在腳下），鷹照原本的高度會被字蓋住。現在會量出名字和血條的高度，讓鷹停在最上面那行字的上方；不顯示名字時就是原本的 25 單位。
- **俯衝的結尾**：rustnarok-client 在第 25 個 tick 之後讓鷹上下甩動，每次乘 −1.9，算出來會鑽到地下上千單位。本專案到第 25 個 tick 就直接飛回主人身邊。
- 主人在同一張地圖瞬移超過 150 單位（30 格）時，鷹和狼直接出現在主人背後，不會橫越整張地圖飛過來。
- 狼的圖比手推車低很多，前腳會被地面切掉，所以畫的時候往鏡頭方向拉近一點。

2026-12-29 在測試伺服器（port 7910）看過的畫面：獵人與遊俠的鷹（自己的和別人的）、走路跟隨、閃電衝擊俯衝、遊俠的狼站著和跟著走。神射手、風鷹狩獵者和小職業只驗證過會挑哪個圖檔，沒有實際登入看。狼的主人受擊時狼會縮一下的動作還沒做。
