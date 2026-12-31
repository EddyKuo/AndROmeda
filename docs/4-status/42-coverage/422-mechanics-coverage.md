# 422 遊戲內容涵蓋度盤點（技能、物品、成長、狀態）

這份是 `421-client-coverage.md` 之外的第二份盤點。`421-client-coverage.md` 按封包和 UI 視窗逐項清點；這份換成遊戲內容的角度：拿 rathena 的資料庫當母體，逐筆檢查 ro_client 能不能把技能、物品、職業、狀態圖示正確顯示出來，再把缺口分成「已補」和「補不了」兩類，各附原因與出處。

所有數字都由 `tools/datagen/audit_mechanics.py` 產生，輸出在 `build/mechanics_audit/`（`summary.md` 加上每項缺漏一份 TSV）。重跑指令：

```
PYTHONIOENCODING=utf-8 python tools/datagen/audit_mechanics.py --appearance build/appearance_db.json \
  --partials build/ui_partials.tsv --skill-action ro_client/src/skills/skill_action_table.inc \
  --job-names ro_client/src/windows/status_window.cpp ro_client/src/locale/job_titles.cpp \
  --rathena ../ro-research/rathena --robrowser ../ro-research/roBrowserLegacy/src \
  --grf-tool ../ro-research/dist/ro_grf_tool.exe --out build/mechanics_audit \
  assets/twro/data0.grf assets/twro/data.grf assets/twro/event.grf
```

**2026-12-06 使用者決定：twRO 資料本身沒有的項目（kRO 才有的物品名稱與圖示、4050～4052 的身體圖、物品 6909 等）一律跳過，不列為待辦。** kRO 的資料通常比其他版本多很多，下面「補不了」各節保留數字只作紀錄。

client 端資料來自 `build/appearance_db.json`，由 `tools/datagen/build_appearance.py` 從 twRO GRF（skillinfolist、skilldescript、skilltreeview、iteminfo、stateiconinfo、msgstringtable、pcjobname）和 roBrowserLegacy 的 `src/DB/` 表產生。

## 1. 技能

### 1.1 母體

- rathena `db/re/skill_db.yml`：1635 個技能。twRO skillinfolist：1605 個；其中 137 個 rathena 沒有（多半是 kRO 尚未開放或已移除的技能）。
- 分組依技能 ID 與名稱前綴：玩家 1286、魔物 `NPC_` 173、生命體 8001+ 58、生命體 S 8400+ 57、傭兵 8201+ 41、公會 10000+ 20。

### 1.2 各檢查項（已有／適用數）

| 分組 | 母體 | 名稱 | 說明 | 技能樹 | 圖示 | 命中／施放效果 | 施放動作（明列） |
| :-- | --: | --: | --: | --: | --: | --: | --: |
| 玩家 | 1286 | 1233/1286 | 1185/1286 | 1137/1286 | 1191/1286 | 854/1125 | 201/1125 |
| 傭兵 8201+ | 41 | 41/41 | 41/41 | 0/41 | 41/41 | 28/41 | 0/41 |
| 公會 10000+ | 20 | 20/20 | 18/20 | 0/20 | 19/20 | 0/8 | 0/8 |
| 生命體 8001+ | 58 | 58/58 | 58/58 | 0/58 | 58/58 | 21/50 | 0/50 |
| 生命體 S 8400+ | 57 | 57/57 | 0/57 | 0/57 | 0/57 | 11/57 | 0/57 |
| 魔物 NPC_ | 173 | 59/173 | 0/173 | 0/173 | 0/173 | 65/171 | 1/171 |

檢查方式：

- 名稱、說明：skillinfolist／skilldescript 有沒有這個 ID。
- 技能樹：skilltreeview 有沒有放這個技能。傭兵、生命體、公會技能本來就不在角色技能樹，0 是正常的。
- 圖示：GRF 有沒有 `data/texture/유저인터페이스/item/<aegis 小寫>.bmp`（roBrowserLegacy `src/UI/Components/SkillList/SkillList.js` 也用這個路徑）。
- 命中／施放效果：只算主動技能（rathena `TargetType` 不是空的）。有 roBrowser `src/DB/Skills/SkillEffect.js` 的項目，或 rathena 有 `Unit` 區塊（效果靠 ZC_SKILL_ENTRY 的地面單位顯示）就算有。玩家技能裡有 34 個只靠地面單位。
- 施放動作：`ro_client/src/skills/skill_action_table.inc`（由 roBrowser `src/DB/Skills/SkillAction.js` 產生）有沒有明列。沒明列的走 DEFAULT／DEFAULT_MONK／DEFAULT_DORAM，和 roBrowser `src/Renderer/Entity/Entity.js` onEntityUseSkillToAttack 的做法一樣，所以 1250 筆「用預設動作」不算缺。

施放方式（rathena `TargetType`）：玩家技能 Attack 377、Ground 152、Self 491、Support 103、Trap 2、被動 161。有詠唱時間的玩家技能 647 個，其中 86 個有專屬詠唱效果（`beginCastEffectId` 或 `castAuraEffectId`），其餘用通用的詠唱圓圈。

### 1.3 這次補上的

| 項目 | 做法 | 出處 |
| :-- | :-- | :-- |
| 技能效果多收 47 個（879 → 926） | `tools/datagen/build_appearance.py` read_skill_effects 改為先去註解、把 `SkillEffect[1234]` 換成數字 ID、就地拆開 `A = B = {...}` 連鎖指定。補到 SL_* 魂系列 445–461、2519、2520、5306–5310、5385、5499–5507、6502–6521 | `upstream/roBrowserLegacy/src/DB/Skills/SkillEffect.js` |
| 拿掉兩筆錯收的效果 | 10 與 8224 在 JS 裡是註解掉的，原本的解析器照收 | 同上 |
| 效果 51 的命中音效 | read_effects 處理 `} /*` 開頭的註解列，51 多出 `_hit_fist%d` 音效 | `upstream/roBrowserLegacy/src/DB/Effects/EffectTable.js` |
| 施放動作多 2 筆（5435、5437） | `tools/datagen/gen_skill_action.py` 改成也抓縮排在 `if` 區塊裡的 `SkillAction[...]` | `upstream/roBrowserLegacy/src/DB/Skills/SkillAction.js` |
| KN_AUTOCOUNTER（61）的詠唱條與效果 | 收到 ZC_USESKILL_ACK 時固定給 1000 ms 詠唱條；自己身上的格擋狀態被取消（ZC_DISPEL）時播效果 131 | `upstream/roBrowserLegacy/src/Renderer/Entity/Entity.js`（硬寫 61 的兩段） |

現在 roBrowser SkillEffect.js 的 890 個技能全部都收進來了（`skill_effect_not_imported.tsv` 0 筆）。

### 1.4 還缺的與原因

- **玩家技能沒有名稱 53、沒有說明 101**（`skill_no_name.tsv`、`skill_no_description.tsv`）：大多是 rathena 內部用的子技能，例如 WL_TETRAVORTEX_FIRE（2218）、WL_SUMMON_ATK_*（2225–2228）、LG_OVERBRAND_BRANDISH（2519）、SR_CRESCENTELBOW_AUTOSPELL（2342），以及 CASH_*（689–691）、ITEM_ENCHANTARMS（492）。twRO skillinfolist 本來就沒有這些 ID，推論玩家也不會在技能表看到它們。RK_* 2011–2019 有名稱沒說明，是 twRO skilldescript 缺。這些都沒有資料可以補。
- **玩家技能不在技能樹 149 個**（`skill_not_in_tree.tsv`）：SA_* 291–303（Abracadabra 隨機出的技能）、WE_* 結婚／收養技能、WS_CREATECOIN 等，都是不透過技能樹學的技能，不算缺。
- **玩家技能沒圖示 95 個**（`skill_no_icon.tsv`）：和上面兩項大致重疊（SA_*、CASH_*、SL_DEATHKNIGHT 572–575 等），GRF 裡沒有對應 bmp。
- **主動技能沒效果 271 個（玩家）**（`skill_no_effect.tsv`）：例如 MG_SIGHT（10）、AL_TELEPORT（26）、TF_HIDING（51）、MC_VENDING（41）。roBrowser SkillEffect.js 也沒有這些技能，它們的畫面變化靠狀態（隱身、視野）、UI 或地圖切換，不是技能效果。
- **技能效果引用到效果表沒有的 ID：125 筆，91 種**（`skill_effect_dangling.tsv`）。這 91 種 roBrowser 的 `EffectTable.js` 也沒有（例如 172–180），兩邊都畫不出來。原本「roBrowser 有、ro_client 沒有」的 9 種（11、15、295、296、450、517、white_pulse、maximize_power_sounds、ef_arrow_shower_target）已經由 fx-family 補上，見 fx-family.md（未公開） §1。其中 450、517、white_pulse 在 roBrowser 也是空的，只是把 key 留著，畫面上不會有東西。
- **魔物 NPC_ 技能**：173 個只有 59 個有名稱，0 個有說明和圖示。推論：client 本來就不需要這些資料（魔物技能只顯示效果和頭上的技能名稱），twRO 也沒附。

## 2. 物品

### 2.1 母體

rathena `db/re/item_db_usable.yml`、`item_db_equip.yml`、`item_db_etc.yml` 共 29356 個物品。twRO iteminfo 認得其中 18929 個；剩下約 1.04 萬個（`item_unknown.tsv`，10427 筆）是 kRO 才有、twRO client 沒資料的物品，最多的是商城消耗 1900、消耗 1299、附魔石 1255、時裝 1060、頭飾 1017。反過來，iteminfo 有、rathena 沒有的物品有 1870 個。

### 2.2 各類別（已有／適用數）

| 類別 | 母體 | client 物品表 | 名稱 | 說明 | 圖示 | 外觀 |
| :-- | --: | --: | --: | --: | --: | --: |
| 回復 | 463 | 347/463 | 347/463 | 344/463 | 347/463 | — |
| 消耗 | 2800 | 1501/2800 | 1499/2800 | 1478/2800 | 1499/2800 | — |
| 延遲消耗 | 742 | 567/742 | 567/742 | 542/742 | 567/742 | — |
| 商城消耗 | 2410 | 510/2410 | 510/2410 | 502/2410 | 510/2410 | — |
| 其他 | 4243 | 3406/4243 | 3405/4243 | 3347/4243 | 3392/4243 | — |
| 卡片 | 1546 | 1287/1546 | 1287/1546 | 1287/1546 | 1287/1546 | — |
| 附魔石 | 4047 | 2792/4047 | 2792/4047 | 2791/4047 | 2792/4047 | — |
| 箭矢／子彈 | 123 | 123/123 | 123/123 | 120/123 | 123/123 | — |
| 寵物蛋 | 149 | 136/149 | 135/149 | 135/149 | 136/149 | — |
| 寵物裝備 | 45 | 45/45 | 44/45 | 44/45 | 45/45 | — |
| 武器 | 2806 | 1895/2806 | 1895/2806 | 1895/2806 | 1895/2806 | 1881/1881 |
| 頭飾 | 2465 | 1448/2465 | 1448/2465 | 1432/2465 | 1446/2465 | 2271/2447 |
| 鎧甲 | 751 | 463/751 | 463/751 | 461/751 | 460/751 | — |
| 盾 | 203 | 123/203 | 123/203 | 123/203 | 123/203 | 194/203 |
| 披肩 | 545 | 272/545 | 272/545 | 271/545 | 272/545 | 68/68 |
| 鞋子 | 568 | 276/568 | 276/568 | 274/568 | 276/568 | — |
| 飾品 | 1181 | 663/1181 | 663/1181 | 657/1181 | 663/1181 | — |
| 時裝 | 3241 | 2181/3241 | 2181/3241 | 2181/3241 | 2180/3241 | 2815/3150 |
| 影子裝備 | 1028 | 894/1028 | 894/1028 | 894/1028 | 894/1028 | — |
| 合計 | 29356 | 18929/29356 | 18924/29356 | 18778/29356 | 18907/29356 | 7229/7749 |

「外觀」只算 rathena 有 `View` 的裝備：武器看 weapon 表、頭飾與時裝看 accessory 表、盾看 shield 表、披肩看 robe 表，檢查 GRF 有沒有對應的精靈檔。

### 2.3 實機抽樣（tester4，2026-12-05）

每類各給一兩件，在背包、物品資訊和角色身上確認：

| 類別 | 物品 | 結果 |
| :-- | :-- | :-- |
| 回復 | 501 紅色藥水 ×5、12436 維他丸500 | 圖示與數量正常；使用 12436 後收到 ZC_MSG_STATE_CHANGE（EFST 483），狀態列出現圖示並倒數 |
| 延遲消耗 | 601 蒼蠅翅膀、585 德國香腸 | 在「道具」頁，圖示正常 |
| 卡片 | 4001 | 在「其他」頁 |
| 附魔石 | 4700 STR+1 | 在「其他」頁；物品資訊有大圖與說明 |
| 箭矢 | 1750 箭矢 ×10 | 裝上時伺服器回 msg 1691「需要裝備[弓]的狀態」，這是 rathena 的正常拒絕 |
| 寵物蛋 | 9001 波利寵物蛋 | 在「裝備」頁（rathena `clif.cpp` itemtype() 把寵物蛋當 IT_ARMOR 送，roBrowser `InventoryCommon.js` getItemTab 也放裝備頁） |
| 影子裝備 | 24000 影子Str鎧甲 | 裝上成功（位置 65536）；物品資訊有大圖、系列、位置、要求等級 |
| 時裝 | 5909 (服飾)巴基利羽翼髮箍 | 裝上後 look type 4 = 940，角色頭上出現羽翼髮箍 |
| 頭飾 | 2220 | 裝上後 look type 4 = 16，頭上有帽子 |
| 披肩 | 2573 永恆之翼 | 裝上後 look type 12 = 1，背後出現翅膀 |
| 武器 | 1201 | 在「裝備」頁 |

截圖（背包三頁計數、物品資訊、身上的髮箍與翅膀）存在任務暫存資料夾，沒有 commit。

### 2.4 還缺的與原因

- **約 1.04 萬個物品沒有名稱、說明、圖示**：twRO iteminfo 沒有這些物品，client 只能顯示 ID。要補只能換更新的 client 資料，或另外做 kRO 資料轉換，不在這次範圍。
- **外觀缺 520 筆**（`item_no_look.tsv`）：時裝 335、頭飾 176、盾 9。
  - 盾 9 筆全是 View 5 的書本類盾牌（2109 謊言紀錄本、2129 驅魔寶典、2176 黑暗之書等）。roBrowser `src/DB/Items/ShieldTable.js` 只定義 1–4，GRF 也沒有 View 5 的盾牌精靈。推論：官方 client 不畫書本盾牌，所以這不是缺漏。
  - 頭飾與時裝：rathena 給的 View（例如 5301 → 323、5308 → 330、5366 → 374）在 twRO accessory 表或 GRF 找不到精靈，推論多半是 twRO 沒有的物品。
- **View 不一致 214 筆**（`item_view_mismatch.tsv`）：rathena `View` 和 twRO iteminfo `ClassNum` 不同，例如盾 2158／2163–2165 rathena 寫 3、iteminfo 寫 0。client 畫外觀用的是伺服器在 ZC_SPRITE_CHANGE 送來的值（也就是 rathena 的 View），iteminfo 的 ClassNum 只用在預覽。**2026-12-06 使用者決定：預覽維持用 twRO iteminfo 的 ClassNum**，遊戲中的外觀照舊用伺服器送的值，程式不改；兩邊的值仍並列在 `item_view_mismatch.tsv`。

## 3. 等級與成長

### 3.1 經驗值與升級效果

- 經驗值表由伺服器管，client 只顯示 ZC_PAR_CHANGE／ZC_LONGPAR_CHANGE 送來的 exp 與 next exp，不需要本地表。
- 升級效果照 roBrowser `src/Engine/MapEngine/Skill.js` onSpecialEffect：Base 升級播 371 EF_ANGEL（音效 levelup），Job 升級播 158 EF_JOBLVUP（`joblvup.str`）。兩者都在效果表。
- 338 EF_ANGEL2（超級初心者／跆拳升級天使）與 582 EF_ANGEL3：roBrowser `EffectTable.js` 第 8210、11669 行都是註解掉的空項目，ro_client 也沒有，兩邊一樣。
- 實機：`@blvl 200` 與 `@jlvl 50` 後 trace 有「base level up」「job level up」，並播了 158。

### 3.2 能力值點數與特性能力值（4 轉）

這次新增 `ro_client/src/windows/trait_panel.cpp/.hpp`，畫在能力值視窗下方，和 roBrowser `src/UI/Components/WinStats/WinStatsCommon.js` 的 traits_component 一樣：

- POW／STA／WIS／SPL／CON／CRT 的數值、加成（不為 0 才顯示 `+N`）、下一點的花費。
- P.ATK、S.MATK、RES、MRES、H.PLUS、C.RATE，特性點數，AP 目前值／最大值。
- 按「+」送 CZ_ADVANCED_STATUS_CHANGE（0x0b24，`<type>.W <amount>.W`；rathena `src/map/clif.cpp` clif_parse_traitstatus_up，roBrowser `src/Network/PacketStructure.js` CZ.STATUS_CHANGE 對 219–224 用 0xb24）。
- 只有當伺服器送過任何特性參數（219–233）時才會顯示，1–3 轉角色看不到這塊。

封包對應（rathena `clif_updatestatus`，PACKETVER_MAIN_NUM ≥ 20200916）：219–224 用 ZC_COUPLESTATUS（基本值＋加成）；225–233 用 ZC_PAR_CHANGE；247–252（SP_UPOW..SP_UCRT，花費）用 ZC_STATUS_CHANGE。

實機：`@job 4252`（Dragon Knight）、`@blvl 200` 後，面板顯示 POW 1（+8）、特性點數 9、AP 0 / 200。用 `--stat-test 219` 按 POW 的「+」，trace 依序是 `[map] -> 0x0b24 (6)`、伺服器回 0x0141（ZC_COUPLESTATUS）與 0x00bc（ZC_STATUS_CHANGE_ACK），client 記錄 `stat 219 -> 1`。

### 3.3 技能點數

技能視窗左下顯示 SP_SKILLPOINT。實機轉職後顯示 50（`@jlvl 50` 給的）。技能升級（CZ_UPGRADE_SKILLLEVEL）在 `421-client-coverage.md` 已列為完成。

### 3.4 轉職：身體精靈與職業名稱

母體是 rathena `src/common/mmo.hpp` 的 e_job，共 194 個職業。

| 母體 | 有中文名稱 | 有名稱（中文或 pcjobname 英文） | 身體精靈（男） | 身體精靈（女） |
| :-- | --: | --: | --: | --: |
| 194 | 86 | 175 | 182 | 182 |

這次補上的：

- **中文職業名 86 個**：新增 `ro_client/src/locale/job_titles.cpp`，對照 twRO msgstringtable（ID 1629–1687 與 3019，每個都標了 ID）。轉生與騎乘版本沿用原職業名稱的部分標了「推論」。
- **英文名稱 fallback**：`tools/datagen/build_appearance.py` read_job_titles 讀 GRF 的 `jobinheritlist.lub` 與 `pcjobname.lub`（PCJobNameTable），寫進 appearance_db 每個職業的 `title`；`ro_core` JobInfo 多一個 `title` 欄位。能力值視窗依序用中文名稱、`title`，都沒有才顯示「Job N」。4 轉、擴充職業、Doram 都因此有名稱（例如 4252 Dragon Knight、4308 Spirit Handler）。
- **身體精靈多對上 15 個職業（299 → 314 個 job 對照）**：補上 28 한복、29 옥토버패스트、30 여름2 三種服裝職業的精靈名，以及 12 個共用精靈的別名（4336 → 4057、4045 → 23、4191 → 4190、4222 → 25、4223 → 4211、4224 → 4212、4225 → 4046、4226 → 4047、4227 → 4049、4228 → 24、4229 → 4215、4238 → 4048）。
- **養子縮小**：依 roBrowser `src/DB/Jobs/BabyTable.js` 判斷養子職業，畫的時候乘上 4/5（roBrowser `src/Renderer/Entity/EntityView.js` 養子 xSize 4、一般 5）。

實機截圖確認：4252 Dragon Knight（4 轉身體與名稱）、4222 養子忍者（較小，用 25 的精靈）、4308 Spirit Handler（Doram 擴充 4 轉）、4060 盧恩騎士（轉生 3 轉）。

還缺的：

- **身體精靈 12 個**（`job_no_body_male.tsv`、`job_no_body_female.tsv`）：
  - 9 個是性別限定職業的另一性別：舞孃系（20、4021、4043、4069、4076、4105、4264、4305、4344）沒有男版，詩人系（19、4020、4042、4068、4075、4104、4263、4304、4343）沒有女版。rathena 本來就不允許，不算缺。
  - 4050 JOB_GANGSI、4051 JOB_DEATH_KNIGHT、4052 JOB_DARK_COLLECTOR：GRF 沒有這三個職業的精靈，rathena 也沒有開放轉職，補不了。
- **沒有任何名稱 19 個**（`job_no_name.tsv`）：22 婚紗、26–30 服裝職業、養子 3 轉騎乘版（4036、4044、4109–4112）、4 轉騎乘版（4278–4281），以及上面的 4050–4052。pcjobname.lub 沒有這些 ID。服裝與騎乘版本實際上會用原職業名稱，這部分沒有另外處理。

### 3.5 收養與結婚

- 結婚：rathena 有 ZC_COUPLENAME（`clif_callpartner`）、`clif_wedding_effect`（ZC_CONGRATULATION）、`clif_divorced`（ZC_DIVORCE）。ZC_REQ_COUPLE 的 `clif_marriage_proposal` 整段註解掉，所以不會送。外觀上是婚紗職業 22（JOB_WEDDING），這個職業沒有名稱（見上）。
- 收養：rathena 有 ZC_REQ_BABY（0x1f6，`clif_Adopt_request`）、CZ_REQ_JOIN_BABY（`clif_parse_Adopt_request`）、CZ_JOIN_BABY 回覆（`clif_parse_Adopt_reply`）和 ZC_BABYMSG（`clif_Adopt_reply`）。收養後角色變成養子職業，縮小已經處理。
- fx-family 補上了這些封包（`ro_client/src/windows/family_data.cpp`）：求婚與收養邀請框、玩家選單的「邀請領養」、婚禮音效、離婚與收養失敗訊息。2026-12-06 用 tester／tester2 實機測過結婚、WE_CALLPARTNER、收養請求（收到 70 級限制訊息）和離婚。ZC_REQ_BABY 要三個角色才收得到，只做了單元測試。詳見 fx-family.md（未公開） §2–§3。
- 婚戒刻字：rathena 沒有 NPC，ro_server 照 twRO 的位置加了一位，client 會顯示「配偶名字＋婚戒名稱」（2026-12-30，[53e](../../5-research/53-server/53e-names-on-items.md)）。

## 4. 其他機制

### 4.1 狀態圖示（EFST）

| 母體 | 數量 | 有名稱 | 有說明 | 有圖示檔名 | 圖示檔在 GRF |
| :-- | --: | --: | --: | --: | --: |
| rathena `db/re/status.yml` 會送的 EFST | 895 | 595 | 584 | 612 | 610 |
| `src/map/status.hpp` EFST 列舉全部 | 1470 | 731 | 702 | 832 | 821 |

名稱、說明、圖示檔名來自 twRO stateiconinfo（以及 roBrowser `src/DB/Status/StatusInfo.js` 的對照）。

這次補上的：`tools/datagen/build_appearance.py` read_statuses 原本只收有名稱的狀態，現在連「只有圖示、沒有名稱」的也收（name 留空、視為有時間限制），client 的狀態數從 740 變成 853。這 113 個狀態現在會顯示圖示，滑鼠提示是空的。例如 60 EFST_DEVOTION（헌신.tga）、133 EFST_RUN、376 EFST_MAGNETICFIELD、483 EFST_VITATA_500。實機用 12436 維他丸500 確認 483 有圖示和倒數。

還缺的：

- **沒有圖示 283 個**（`status_no_icon.tsv`），另有 2 個有圖示檔名但 GRF 沒檔案（612 − 610）。這些 EFST 在 twRO stateiconinfo 沒有對應，多半是 twRO 還沒開放的內容（例如 1297 EFST_ABR_BATTLE_WARIOR 以後的 ABR 系列）。
- **沒有名稱 300 個、沒有說明 311 個**：同樣是 twRO client 資料沒有。

### 4.2 屬性與種族顯示

- 魔物的屬性與種族：一般的單位出現封包（ZC_NOTIFY_STANDENTRY 系列）沒有這些欄位，只有 WZ_ESTIMATION（93）等觸發的 ZC_MONSTER_INFO（0x018c，rathena `clif_estimation`）會送。ro_client 已經會解析（`ro_client/src/windows/world_info_data.cpp` 讀 race、element 與各屬性倍率），`421-client-coverage.md` 也列為已實作，這次沒有再改。
- 物品說明裡的屬性、種族文字直接來自 iteminfo 說明，前面物品說明的數字已涵蓋。

## 5. 測試帳號還原

測試前用 dump 記下 tester4 各相關資料表，測完照原樣還原，再逐表比對：

- `char`：class 0、Lv 1/1、exp 0、zeny 0、hp 42/42、sp 11/11、prontera 160,191、特性值與點數 0，其餘欄位與測試前相同。
- `inventory`、`sc_data`、`char_reg_num`：0 筆。
- `achievement`：14 筆（刪掉測試中取得的 7 筆）。
- 測試時給寵物蛋產生的 `pet` 9 號已刪除。
- `login.group_id` 回到 0。
- 只剩 log 類資料表（atcommandlog、picklog、charlog）和 login 的登入次數、最後登入時間不同，這些是紀錄，沒有還原。

## 6. 相關檔案

- 盤點工具：`tools/datagen/audit_mechanics.py`
- 資料產生：`tools/datagen/build_appearance.py`、`tools/datagen/gen_skill_action.py`
- client：`ro_client/src/windows/trait_panel.cpp/.hpp`、`ro_client/src/locale/job_titles.cpp/.hpp`、`ro_client/src/windows/status_window.cpp`、`ro_client/src/app/main.cpp`（只加掛點）
- 盤點結果：`build/mechanics_audit/`（不 commit，要看請重跑上面的指令）
