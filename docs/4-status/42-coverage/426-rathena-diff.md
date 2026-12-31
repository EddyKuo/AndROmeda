# 426 ro_server 與上游 rAthena 差異分析

- **分析日期**：2026-12-16
- **基準 commit**：`feature/ro-server/m0` @ `9ad16e0`（`git rev-parse --short HEAD`）
- **上游 rAthena commit**：`upstream/rathena` @ `1c33058`（`git -C upstream/rathena rev-parse --short HEAD`，對應 `baseline.json` 之 `1c3305835`）
- **資料標註原則**：
  - **實測**：本次（2026-12-16）在工作區執行統計指令或檢查腳本直接算出的數字（本次環境為 macOS，未安裝 `.NET SDK`，故靜態碼量、資料筆數、`bonus_coverage.py --check`、`unit_coverage.py --check` 為本次實測）。
  - **既有紀錄**：引用 `ro_server/tools/gate/baseline.json`、`docs/2-dev/22-server/227-csharp-server-prd.md`、`docs/4-status/42-coverage/427-script-disassembly.md`、`docs/4-status/43-testing/438-ro-server-acceptance.md`、`docs/4-status/43-testing/439-ro-server-local-gates.md` 等既有執行期紀錄，均標明出處與日期，並已核對現行程式碼。
  - **推論**：基於程式碼結構或既有資料所做的判斷。

---

## 1. 規模對比

### 1.1 rAthena（C++，`upstream/rathena/src/`）

僅統計 `.cpp`、`.hpp`、`.c`、`.h`；排除 `upstream/rathena/3rdparty/`（第三方 vendor 程式碼，實測 271 檔、104,984 行）。

| 目錄 | 檔案數（實測） | 程式碼行數（實測） | 說明 |
| --- | --: | --: | --- |
| `src/map`（不含 `skills/`） | 89 | 236,923 | 地圖核心、戰鬥、狀態、物品、魔物、腳本、封包（`clif.cpp`） |
| `src/map/skills` | 2,488 | 59,052 | 工廠化各職業技能實作（`skill_factory_*.cpp` 與個別技能檔） |
| `src/map`（小計） | 2,577 | 295,975 | map-server 全部原始碼 |
| `src/char` | 36 | 16,469 | char-server（角色、公會、隊伍、倉庫、郵件、拍賣等持久層） |
| `src/login` | 14 | 4,516 | login-server（帳號驗證、連線管理） |
| `src/common` | 47 | 19,814 | 網路、計時器、SQL、YAML、跨服務共用函式庫 |
| `src/config` | 6 | 510 | 編譯期常數與 Renewal / PACKETVER 設定 |
| `src/web` | 20 | 2,307 | web-server（HTTP API：公會徽章、角色設定、玩家設定） |
| `src/tool` | 7 | 8,402 | `mapcache`、`csv2yaml` 等離線工具 |
| `src/custom` | 2 | 28 | 自訂掛鉤範本 |
| **rAthena `src/` 合計** | **2,709** | **348,021** | 不含 `3rdparty/`（271 檔、104,984 行） |

### 1.2 ro_server（C# .NET 10，`ro_server/`）

僅統計 `.cs`（以及遷移 `.sql`、工具 `.py`/`.ps1`）；排除 `bin/`、`obj/` 與 NuGet 套件。生成碼 `RoServer.Protocol/Generated/` 單獨列出。

| 專案 / 目錄 | 檔案數（實測） | 程式碼行數（實測） | 說明 |
| --- | --: | --: | --- |
| `src/RoServer.Core` | 376 | 98,009 | 遊戲系統（世界、地圖 actor、戰鬥、技能、狀態、魔物、物品、社交、副本、49 個資料載入器） |
| `src/RoServer.Scripting` | 339 | 22,457 | 移植的 rAthena 解析器／執行器（`Rathena/`）、297 個指令轉接檔（`Commands/`）、C# 內容宿主（`ContentHost/`） |
| `src/RoServer.Host` | 73 | 8,757 | 啟動入口、三埠網路層（login/char/map）、PostgreSQL 持久層、GM 指令、33 個 Server MCP 工具 |
| `src/RoServer.GameApi` | 31 | 2,790 | `IGameApi` 的 32 個群組屬性（0.45 起 `Social`、`Economy` 取代 `Party`、`Friend`、`CashShop`、`Bank`，舊名留一版過時別名）、權限表、腳本相容常數、可序列化訊息與事件，0.46 起加上 L2 外掛契約（`ApiVersion 0.50`） |
| `src/RoServer.Protocol`（手寫） | 3 | 272 | `PacketIo.cs`、`PacketJson.cs`、`PacketLengths.cs` |
| `src/RoServer.Content` | 3 | 204 | C# 新內容專案（範例 NPC 與 authoring helper，支援熱重載） |
| **手寫 `src/` 合計** | **823** | **132,142** | 約為 rAthena `src/`（348,021 行）的 **38.0%** |
| `src/RoServer.Protocol/Generated`（生成碼） | 1 | 22,374 | 由 `protocol/packets.yaml` 與 `tools/datagen/gen_packets.py` 產生的 `Packets.g.cs` |
| **含生成碼 `src/` 合計** | **824** | **154,516** | 約為 rAthena `src/` 的 **44.4%** |
| `tests/`（7 個測試專案 `.cs`） | 279 | 50,048 | 共 2,146 個 `[Fact]`/`[Theory]` 測試方法（見 §5） |
| `tools/`（C#：`Proxy`/`Diff`/`Bot`） | 19 | 3,675 | 錄製代理、無畫面差異測試 client、負載測試 bot |
| `ro_server/tools/gate/`（`.py` / `.ps1`） | 19 | 6,317 | 閘門自動化、bonus／unit／NPC 涵蓋率、壓測與當機腳本 |
| `db/migrations/`（`.sql`） | 20 | 746 | PostgreSQL 遷移檔 `0001`～`0020`（建立 43 張資料表） |

**可重跑統計指令（實測來源）**：

```bash
# rAthena 各目錄檔案數與行數（排除 3rdparty）
for d in map char login common config web tool custom; do
  printf "src/%-8s " "$d"
  find upstream/rathena/src/$d -type f \( -name '*.cpp' -o -name '*.hpp' -o -name '*.c' -o -name '*.h' \) -print0 \
    | xargs -0 wc -l | tail -n 1
done

# ro_server/src 各專案檔案數與行數（排除 bin/obj，Protocol 分離 Generated）
for p in RoServer.Core RoServer.Host RoServer.Scripting RoServer.GameApi RoServer.Content; do
  printf "%-20s " "$p"
  find ro_server/src/$p -type f -name '*.cs' ! -path '*/obj/*' ! -path '*/bin/*' -print0 \
    | xargs -0 wc -l | tail -n 1
done
wc -l ro_server/src/RoServer.Protocol/*.cs
wc -l ro_server/src/RoServer.Protocol/Generated/*.cs
```

---

## 2. 功能面向覆蓋表

下表依系統面向比較 `upstream/rathena`（`1c33058`，Renewal）與 `ro_server`（`9ad16e0`）。

| 功能面向 | rAthena 有 | ro_server 有 | 覆蓋比例 | 備註（實測 / 出處） |
| --- | --- | --- | --: | --- |
| **login / char / map 服務** | 3 支獨立 C++ 行程（另含 `web-server`） | 單一 C# 行程監聽 3 埠（預設 7900 / 7121 / 7122）；無 `web-server` | 3 / 3 核心服務（100%） | 實測：`RoServer.Host/GameServer.cs`、`ServerConfig.cs`。單行程免 `intif`/`chrif` |
| **協定封包（PACKETVER 20260219）** | map c2s 413 處理函式（R2 §2）；client 實際用到 227 c2s、386 s2c | `protocol/packets.yaml` 定義 **594** 個封包（213 c2s：login 1 / char 8 / map 204；381 s2c：login 2 / char 15 / map 364），對應 **594** 組 `.bin` 測試向量 | 涵蓋 `ro_client` 實際使用封包（≈94%～99%） | 實測：`protocol/packets.yaml`、`protocol/vectors/*.bin`。上限定義由 `ro_client` 決定（PRD §1） |
| **資料庫 Schema** | 70 張 MySQL/MariaDB 表（`main.sql` 56 + `logs.sql` 10 + `web.sql` 4；本機 Docker 載入 66 張） | **43** 張 PostgreSQL 表（`db/migrations/0001`～`0020`） | 43 / 56 主表概念（結構正規化；刻意無 `logs`/`web` 表） | 實測：`CREATE TABLE` 統計。物品統一為 `item` + `item_card` + `item_option`（取代 8 份複製欄位） |
| **帳號與角色** | 登入驗證、選角、創角、刪角計時、pincode、改名、快捷列、記憶點、`groups.yml` | 登入（PBKDF2）、選角、創角、刪角預約、快捷列（`0x0b21`/`0x0b22`）、記憶點（`0011`）、`PlayerGroupDb` | 核心流程完整（≈90%，推論） | 實測：`Host/Login/`、`Host/Char/`、`Core/Units/HotkeyOps.cs`；GM 指令照 `groups.yml` 逐指令名單判斷（聊天框從 `f123f7d` 起；`@loadnpc` 這類指令內部的檢查、登入時的 `@hide`、`@trade` 距離和密語的管理員旗標在 perm48 補上） |
| **物品資料庫（`item_db`）** | Renewal `item_db_*.yml` **29,356** 筆（usable 6,415 / equip 12,982 / etc 9,959）+ `item_combos.yml` **5,114** 筆 | 啟動時直接從 `upstream/rathena/db/re/` 全量載入（`ItemDb.cs`、`ItemComboDb.cs`、`ItemGroupDb.cs`、`RandomOptionDb.cs`） | 29,356 / 29,356（100%） | 實測：`db/re/item_db_*.yml` 與 `Core/Data/ItemDb.cs`。另支援 `data/import/` 覆寫 |
| **物品加成（`bonus`）** | `pc_bonus`～`pc_bonus5` 共 **264** 種加成 | `BonusPort.cs` + `ItemAutoEffects.cs` + `AutoBonus.cs` + `BonusScripts.cs`：**264** 種全部為 `read`（`partial 0`、`unread 0`、`missing 0`） | **264 / 264（100.0%）**；全量使用次數 51,523 / 51,523（100.0%） | **本次實測**：`python3 ro_server/tools/gate/bonus_coverage.py --check`（無 `dist/appearance_db.json` 時為全量 51,523；既有 `baseline.json` twRO 子集為 25,459 / 25,459 = 100.0%） |
| **技能（`skill_db`）** | `db/re/skill_db.yml` 共 **1,635** 個技能；`skill_factory_*.cpp` 註冊 **1,434** 個 case（其中 1,433 個在 `skill_db.yml`） | `SkillImpls` 靜態解析註冊 **1,382** 個技能 ID（涵蓋初心者、一轉、二轉、轉生二轉、三轉、18 個四轉、擴充職、生命體 S、傭兵、公會、結婚、NPC／魔物技能） | **84.5%**（1,382 / 1,635 DB）；**96.4%**（1,382 / 1,433 factory） | 實測：`Core/Skills/SkillImpl.cs` 與各職業檔靜態解析。其餘 202 個 `skill_db` 條目多為純被動或 rAthena 未實作項（如 `LK_FURY`、`WS_CREATECOIN`） |
| **技能單元（`UNT_*`）** | `enum e_skill_unit_id` 共 **184** 種（不含 `UNT_MAX`） | `handled` **57** + `placed` **87** = **144** 種；`missing` **40** 種（該 40 種在 Renewal `skill_db.yml` 皆無技能放置） | **78.3%**（144 / 184 總數）；**100.0%**（144 / 144 Renewal 實際使用） | **本次實測**：`python3 ro_server/tools/gate/unit_coverage.py --check` |
| **狀態（`status.yml`）** | `db/re/status.yml` 共 **1,018** 個狀態；支援 `sc_data` 跨登出保存 | `StatusDb.cs` 全量載入 **1,018** 個狀態定義（Icon、States、Flags）；`ScData.cs`（`0013_sc_data.sql`）支援跨登出保存；`Sc` 常數 67 個（本機第 37 批加了 `SC_WEIGHT50`／`SC_WEIGHT90`，`Core/Status/WeightStatus.cs`；實機第 44 批加了 manner 系統的 `SC_NOCHAT`，`Core/Status/Manner.cs`） + 各職專屬狀態邏輯與 `StatusChangeCalc.cs` | 資料載入 100%（1,018 / 1,018）；行為邏輯涵蓋主要戰鬥／一至四轉技能（推論） | 實測：`db/re/status.yml`、`Core/Status/StatusDb.cs`、`ScData.cs`。`status_disabled.txt` 依地圖禁用狀態自 rules47a（`adc447c`）起載入並套用（`Core/Status/StatusDisabled.cs`） |
| **怪物（`mob_db` / `mob_skill_db`）** | `db/re/mob_db.yml` **2,675** 隻；`db/re/mob_skill_db.txt` **14,514** 列；`mob_avail.yml`、`mob_chat_db.yml` | `MobDb.cs`、`MobSkillDb.cs`、`MobAvailDb.cs` 全量載入；`MobSkills.cs` 實作全部 `MSC_*`/`MST_*`、小弟召喚、變身、撿物、`clone` | 資料 100%；AI／技能核心完整（MVP 墓碑 2026-12-21 補上；`dynamic_mobs` 在 perf48 補上） | 實測：`Core/Data/Mob*Db.cs`、`Core/Units/MobSkills.cs`、`MobAi.cs` |
| **NPC 腳本指令** | `script.cpp` 定義 **672** 筆 `BUILDIN_DEF*`（671 唯一名、605 `BUILDIN_FUNC`）；Renewal 836 檔實際用到 **361** 個 | `RoServer.Scripting/Commands/` 共 **297** 檔、註冊 **455** 個指令名；Renewal 用到的 **361** 個指令全部已轉接 | **67.8%**（455 / 671 全量）；**100.0%**（361 / 361 Renewal 實際使用） | 實測：`Scripting/Commands/*.cs` 靜態解析；361/361 來自 `baseline.json`（2026-12-12） |
| **NPC 載入與解析** | Renewal 836 檔（含測試 NPC）；map-server `Done loading`：**24,186** NPC（4,149 warps / 374 shops / 19,663 scripts / 3,889 spawnSets）；9,358 個 `script`/`function` 定義 | `--script-check` 解析 **836 / 836** 檔、錯誤 **0**、停用 **0**；`Done loading` 五項數字與 rAthena 完全相同；V2 反組譯 **9,358 / 9,358** 雜湊零差異 | **100.0%**（836 / 836 檔；24,186 / 24,186 NPC；9,358 / 9,358 反組譯） | 既有紀錄：`baseline.json`（2026-12-12）、`docs/4-status/42-coverage/427-script-disassembly.md`（2026-12-11） |
| **GM 指令（`@` / `#`）** | `atcommand_base[]` 共 **313** 筆 `ACMD_DEF*`（未註解） | `Host/Gm/GmCommands*.cs` 共 **83** 個 `case` 分支、**131** 個指令名稱與別名，支援 `#` 角色指令與 `map_msg.conf` 訊息 | **41.9%**（131 / 313 含別名） | 實測：`atcommand.cpp` 與 `Host/Gm/GmCommands*.cs`。涵蓋所有測試與日常維運常用指令 |
| **公會（Guild）** | 公會建立、階級、徽章、同盟／敵對、公會經驗、公會技能、公會倉庫、城堡 | `GuildService*.cs`、`GuildStorage.cs`、`GuildActiveSkills.cs`（含徽章、同盟、公會經驗、公會倉庫、4 種公會光環與緊急呼叫、城堡與守護者） | 核心完整（≈90%，推論） | 實測：`Core/Social/Guild*.cs`、`0003_guilds.sql`、`0012_guild_storage_and_castles.sql`。公會倉庫不可與手推車互搬。解散公會（`guild_break`）2026-12-17 起補上 guildlock 地圖旗標、公會副本（`instance_block_leave`）與公會綁定道具刪除。同日（本機第 29 批）邀請、退出、開除、建立公會封包、同盟／敵對請求也照 rAthena 檢查 guildlock；退出或被開除時公會綁定道具移進公會倉庫（離線成員也做）。本機第 30 批補上交易中有公會綁定道具時，退出或被開除會取消交易（`guild_trade_bound_cancel`、`isBoundTrading`）；邀請、回覆邀請、退出、開除、換會長的 `instance_block_*` 檢查；退出時站在公會副本地圖會回儲存點；`@noask`（公會、隊伍、交易、同盟、敵對、好友請求）；氏族成員不能被邀請，也不能用封包建立公會；`@changegm`（含 guildlock 和攻城圖判斷）；攻城中換會長被擋（`guild_leaderchange_woe`）。本機第 31 批移植 `@mapinfo`（含 guildlock、partylock 那幾行，Game API 0.43 `World.MapReportAsync`），`@breakguild` 也開放給 `groups.yml` 1 號群組的等級 0 玩家（Game API 0.43 放寬 `Guild.Break`）。本機第 33 批把退出和被開除時收公會綁定道具的封包（`ZC_DELETE_ITEM_FROM_BODY` 原因 4、`ZC_CLOSE_STORE`）移到離開公會的封包之前，跟 `guild_member_withdraw` 一樣；開除別張地圖的成員時，整個退出流程排到那張地圖的佇列上做，開除者收到 `ZC_ACK_BAN_GUILD` 會晚一點。差異：公會倉庫還沒載入時，ro_server 會先讀進來再放，rAthena 會建一個容量 0 的空倉庫，道具因此消失。這是刻意的差異，使用者 2026-12-17 決定保留。實機第 42 批（`instance_block_*` 用 `@setbattleflag` 關掉）補上：加入公會和公會資訊更新時的 `instance_reqinfo`（新成員收不到加入那次）、在公會副本裡退出或被開除時先換圖再送名稱和徽章（也送給儲存點附近的人）、有副本時 `@breakguild` 先刪副本再解散、刪副本時閒置計時器的狀態、`clif_instance_info` 改在 `CZ_BLOCKING_PLAY_CANCEL` 時送。實機第 43 批補上剩下的這一項：加入公會時，`ZC_MEMORIALDUNGEON_INFO` 照 `guild_recv_info` 夾在每個成員的公會封包之間送（`guild.cpp:870-906`），`InstanceManager` 的副本表改成不用鎖就能讀。 |
| **隊伍（Party）** | 組隊、邀請、經驗平分、分配撿物、隊員 HP／小地圖座標、轉移隊長 | `PartyService.cs`、`PartyRewards.cs`（建隊、邀請、經驗平分、分配撿物、隊員 HP 條、聊天） | 核心完整（≈90%，推論） | 實測：`Core/Social/Party*.cs`、`0007_parties_and_friends.sql`；閒置判定 2026-12-18 feat46 起照 `pc_isidle_party` 看閒置秒數（`Core/Units/PlayerIdle.cs`）。本機第 31 批補上隊伍綁定道具（`BOUND_PARTY`）：退出、被開除、被腳本移出時，交易中有隊伍綁定道具就取消交易（`party_trade_bound_cancel`，開除時取消的是隊長的交易，照 rAthena），離隊時刪掉隊伍綁定道具，登入時沒有隊伍也刪；`partylock` 地圖旗標擋建立、邀請、退出、開除、換隊長；邀請的檢查順序改成跟 `party_invite` 一樣（先看隊長，再看 partylock、副本），並補上 `invite_request_check` 和已斷線對象的檢查 |
| **寵物（Pet）** | `pet_db.yml` **107** 隻；孵化、餵食、親密度、演藝、寵物裝備、進化、自動餵食 | `PetDb.cs`（107 隻）、`Pet.cs`、`PetPort.cs`、`PetStore.cs`（孵化、餵食、親密度、版本防回滾） | 資料 100%；核心完整（≈85%，推論） | 實測：`Core/Units/Pet*.cs`、`0006_pets.sql`、`0010_pet_version.sql` |
| **生命體／傭兵／精靈** | `homunculus_db` **13**、`mercenary_db` **20**、`elemental_db` **17**；生命體 S、傭兵 41 技與冷卻、四轉精靈 | `HomunculusPort.cs` + `HomunBasicSkills.cs` + `HomunSSkills.cs`；`MercenaryPort.cs` + `MercenarySkills.cs`（41 技、`0019` 冷卻存檔）；`ElementalPort.cs` + `ElementalMasterSpirits.cs`（`0018` 存檔） | 資料 100%；技能與存檔完整（≈95%，推論） | 實測：`Core/Units/*Port.cs`、`Core/Skills/Homun*.cs`、`MercenarySkills.cs`、`Elemental*.cs`。另有額外 `CompanionServerAi` |
| **商店／交易／市集** | NPC 商店、cashshop、marketshop、barter／extended barter、玩家交易、手推車、露天商店、收購商店、商店搜尋、`@autotrade`、銀行、精煉 | 全部皆已實作：NPC 商店、`NpcBarter`（114 家以物易物含 22 家擴充版，`0020`）、`Trade`、`Cart`、`Vending`、`BuyingStore`、`SearchStore`、`Autotrade`（`0014`/`0015`）、`CashShop`、`Bank`、`Refine` | **≈95%**（功能面向全覆蓋；少數邊界檢查如跨圖遠端開搜尋店刻意拒絕） | 實測：`Core/Items/`、`Core/Economy/`、`MapServer.Autotrade.cs`。經濟變更皆為單筆 DB 交易原子寫入。本機第 31 批補上對方正在寫信（RODEX）時，交易請求回 `TRADE_ACK_BUSY`（`clif.cpp:12508-12513`）。實機第 38 批補上 `invite_request_check` 關掉時，對方有還沒回覆的公會、隊伍或收養邀請就回 `TRADE_ACK_FAILED`（`trade.cpp:50-55`），以及沒有 `NV_BASIC`（或 `SU_BASIC_SKILL`）時交易請求回技能失敗（`basic_skill_check`，`clif.cpp:12516-12519`） |
| **物品強化介面** | 附魔（`item_enchant` 138）、附魔等級（`enchantgrade`）、改造（`item_reform`）、拉菲尼合成（2,670）／升級（3,947）、輪盤、隨機選項、造型師、物品合併 | `Core/Items/` 與 `Host/Network/ItemUiPackets*.cs` 全數實作（Enchant、EnchantGrade、Reform、Laphine、Roulette、RandomOption、Stylist、Merge） | **≈95%**（推論） | 實測：`GameApi/ItemUi*.cs`、`Host/Network/ItemUiPackets*.cs`、`Core/Data/*Db.cs` |
| **任務（Quest）** | `quest_db.yml` **4,867** 筆；討伐、計時、`questinfo` 泡泡 | `QuestDb`（4,867 筆）、`QuestPort.cs`、`QuestInfo.cs`、`0005_quests.sql`；支援討伐計數、`@setquest`/`@erasequest`/`@completequest`/`@checkquest` | 資料 100%；核心完整（≈90%，推論） | 實測：`Core/Quests/`、`Host/Gm/GmCommands.Quest.cs`。任務變更隨一般存檔寫入（無即時 `CHARSAVE_QUEST`） |
| **成就（Achievement）** | `achievement_db.yml` **511** 筆；等級、稱號、獎勵郵件 | `AchievementDb`（511 筆）、`AchievementPort.cs`、`AchievementScripts.cs`、`0008_achievements_and_clans.sql` | 資料 100%；核心完整（≈95%，推論） | 實測：`Core/Achievements/`。獎勵郵件與領獎日期在同一筆 DB 交易寫入 |
| **副本（Instance）** | `instance_db.yml` **78** 筆；紀念迷宮佇列、複製地圖與 NPC、保留／閒置計時 | `InstanceDb`（78 筆）、`InstanceManager.cs`、`Host/InstanceSetup.cs`（每張副本地圖獨立 `MapActor`） | 資料 100%；核心完整（≈90%，推論） | 實測：`Core/Instances/`。複製地圖不含頻道／技能傷害調整複本。實機第 38 批起，`instance_destroy` 的 `ZC_MEMORIALDUNGEON_NOTIFY` 對副本裡的成員排在送回儲存點的 `ZC_NPCACK_MAPMOVE` 之後，副本外的成員立刻收到（`instance.cpp:993-1024`）。實機第 43 批：進副本時旁人看到的消失類型改成 0（`CLR_OUTSIGHT`，`instance.cpp:1134`），`ZC_MEMORIALDUNGEON_NOTIFY` 排在消失之前（`pc.cpp:6967-6978`）；加入有副本的隊伍時，副本資訊緊接在隊伍資訊後面（`party.cpp:364-365`） |
| **攻城戰（WoE / GvG）** | `castle_db.yml` **44** 座城堡；agit 開關、華麗金屬、守護者、GvG 傷害規則、城堡投資與傳送 | `CastleDb.cs`（44 座）、`WoeBattle.cs`、`GuildCastle.cs`、`GuildService.Castles.cs`、`GuildService.Guardians.cs`、`GuildService.CastlePackets.cs` | 核心已實作（≈85%，推論） | 實測：`Core/Battle/WoeBattle.cs`、`Core/Social/GuildService.*.cs`（較 PRD §14.2 舊紀錄已大幅補齊） |
| **戰場（Battleground）** | 隊伍、排隊預約、計分板、戰場魔物與傷害規則、腳本指令 `bg_*` | `BattlegroundDb.cs`、`Battlegrounds.cs`、`BattlegroundQueue.cs`、`BattlegroundPackets.cs`、`Commands/Bg_*.cs` | 核心已實作（≈85%，推論） | 實測：`Core/Battle/Battleground*.cs`、`Host/Network/BattlegroundPackets.cs`。實機第 44 批：`bg_join` 在指令裡直接傳送，換圖封包排在 `end` 的關閉對話框之前（`instance_enter` 同樣）；`MAPTYPE_BATTLEFIELD` 和分數只在換圖時、`ZC_REPUTE_INFO` 之後送（`clif.cpp:11041`、11070-11075）；補上 `bg_flee_penalty`／`gvg_flee_penalty`（`status.cpp:7614-7621`），進出戰場時在 `ZC_REPUTE_INFO` 後送新的 FLEE（`clif.cpp:11049-11054`） |
| **PvP / PK 與名聲排行** | PvP 地圖屬性與即時排名、決鬥、鐵匠／鍊金／跆拳道前 10 名名聲排行 | `Pvp.cs`、決鬥（`GameApi/PvpBattle.cs`）、`FameLists.cs` + `Fame.cs` + `FamePackets.cs` + `@addfame` | 核心完整（≈90%，推論） | 實測：`Core/Battle/Pvp.cs`、`Core/Social/Fame*.cs`。未做 `nick_db` 快取與 `char_athena.conf` 名單長度設定 |
| **郵件（RODEX）** | 收發信、Zeny 與物品附件、手續費、每日寄信數限制、退信／過期 | `Mail.cs`、`0009_mail_and_cart.sql`、收發／附件／手續費／每日寄信數（`SC_DAILYSENDMAILCNT` 隨 `sc_data` 保存） | 核心完整（≈95%，推論） | 實測：`Core/Items/Mail.cs`、`Host/Network/MarketPackets.cs`。寄信與扣款在同一筆 DB 交易完成 |
| **社交其他（好友／聊天室／氏族／家族）** | 好友、聊天室、氏族（Clan）、結婚與收養（Family） | `FriendService.cs`、`ChatRooms.cs`、`ClanService.cs`、`Family.cs`、`WeddingSkills.cs`、`WeddingRingSkills.cs` | 核心完整（≈90%，推論） | 實測：`Core/Social/`、`0007`、`0008`。`family` 尚未做雙人連線 `ro_client` 並排驗收。實機第 43 批補上氏族副本的 `instance_block_invite`／`_leave`（`clan.cpp:169-171`、191-193）、`getcharid(5)` 回氏族 id，登出時先離開氏族再處理副本（`map.cpp:2259-2260`、2313-2314） |
| **拍賣（Auction）** | `src/char/int_auction.cpp`、`auction` 表 | **未實作**（刻意不做） | **0%** | 實測：`rg -i auction ro_server/src/` 為 0 筆。PRD §1 明確排除（`ro_client` 亦未實作拍賣） |

**可重跑資料量統計指令（實測來源）**：

```bash
# 統計 Renewal YAML 筆數與 rAthena / ro_server 關鍵指標（詳細腳本可放 build/ 執行）
python3 ro_server/tools/gate/bonus_coverage.py --check
python3 ro_server/tools/gate/unit_coverage.py --check
grep -cE '^\s*-\s+Id:' upstream/rathena/db/re/item_db_usable.yml upstream/rathena/db/re/item_db_equip.yml upstream/rathena/db/re/item_db_etc.yml upstream/rathena/db/re/skill_db.yml upstream/rathena/db/re/mob_db.yml upstream/rathena/db/re/quest_db.yml upstream/rathena/db/re/achievement_db.yml upstream/rathena/db/re/instance_db.yml upstream/rathena/db/re/castle_db.yml
grep -cE '^\s*-\s+Status:' upstream/rathena/db/re/status.yml
grep -cE '^\s*-\s+name:' protocol/packets.yaml
ls ro_server/src/RoServer.Scripting/Commands/*.cs | wc -l
```

---

## 3. 刻意不同的設計

以下設計差異皆為專案刻意取捨（出處：`docs/2-dev/22-server/227-csharp-server-prd.md` §3～§6、§14.2，並核對 `9ad16e0` 程式碼）：

| 面向 | rAthena | ro_server | 刻意不同的理由 |
| --- | --- | --- | --- |
| **開發語言與執行期** | C++（原生編譯，手動記憶體與指標管理） | C# / .NET 10（JIT，不採 Native AOT） | 型別安全、無野指標崩潰、開發與重構效率高；棄用 AOT 以支援 `AssemblyLoadContext` 熱重載（PRD §3.2 #29） |
| **資料庫引擎與 Schema** | MariaDB / MySQL（63 張 MyISAM 無交易、3 張 InnoDB、1 條外鍵；物品欄位複製 8 份） | PostgreSQL 17 + Npgsql + Dapper + DbUp 遷移（43 張表、全 ACID 交易、外鍵約束、`item`/`item_card`/`item_option` 正規化） | 消除經濟類複製／遺失風險，以 SQL-first 遷移管理 schema（PRD §3.2 #6, #9, §4.3） |
| **行程與並發模型** | 三支獨立行程（login / char / map）透過 `intif`/`chrif` TCP 溝通；map-server 單執行緒全域迴圈 | 單一行程監聽 3 埠；每張地圖一個 `MapActor`（`System.Threading.Channels` 單一消費者 + 獨立計時器堆積），外加專用 NPC 事件 actor。魔物 AI 計時器也是每張地圖一組（rAthena 是全域一組 `mob_ai_hard`／`mob_ai_lazy`，`mob.cpp:7363-7364`）。2026-12-18 order46 起，每個 actor 的計時器堆積照 rAthena 的 `BHEAP_PUSH`／`BHEAP_POPINDEX` 和只比 tick 的比較式（`db.hpp:1487-1498`、1556-1589，`timer.cpp:38-47`、357-412），取消的計時器留在堆積裡到期才拿掉（`timer.cpp:302-319`）；同一 tick 到期的計時器照同樣規則決定先後，但 rAthena 整台伺服器只有一個堆積（所有地圖、所有玩家、全域 AI 與技能單元計時器），這裡每張地圖各一個、裡面的計時器也不同，所以實際先後只有在兩邊堆積形狀相同時才一致（推論：一般不同）；2026-12-18 perf2 起，沒有玩家（含正在載入的）的地圖會停掉自己的 100 ms hard 計時器，有人進來時接回原本那組 100 ms 時間點，所以跟 rAthena 一樣空地圖不跑 hard AI、魔物思考的 tick 不變（`Units/MobAi.cs`）。實機第 46 批：rAthena 有些 GM 指令在送出 `intif` 要求的當下就回訊息，ro_server 是同一個呼叫裡做完才回，所以訊息落在結果封包後面，例如 `@guildlvup` 的「Guild level changed.」（`atcommand.cpp:3190-3193`）排在 `ZC_GUILD_INFO`、`ZC_GUILD_SKILLINFO` 後面；`@blvl` 的「Base level raised.」在 rAthena 夾在成就更新和 `SP_STATUSPOINT` 之間（`atcommand.cpp:1690-1732`），這裡在最後。這兩個沒有改 | 省去 6,103 行 `intif`/`chrif` 序列化與跨行程同步，且多地圖天然平行，單一地圖內仍無鎖（PRD §3.2 #10, §4.1） |
| **地圖區塊與搜尋順序** | `map_data.block`／`block_mob`：每 8×8 格一個串列，新加入的放在串列開頭（`map.cpp:407-512`）；技能單元（`BL_SKILL`）在一般串列裡（`skill.cpp:11728`、11831）；範圍搜尋先走非魔物、再走魔物，各照區塊列走訪（`map.cpp:719-911`）；走路的 `map_foreachinmovearea` 每個區塊先非魔物後魔物（`map.cpp:1077-1199`）；搜尋結果先放進全域的 `bl_list`，用 `bl_list_count` 當起點，巢狀搜尋疊在後面（`map.cpp:125-127`、724、781-788） | 2026-12-18 blockorder 起同樣的區塊串列（`World/MapInstance.Blocks.cs`），`InSight`、`Units`、`Players`、`UnitsInRange`、`SendArea`、走路的視野更新都照 rAthena 的順序，NPC 照載入順序進區塊。2026-12-18 blockorder2 起技能單元也在一般串列裡：進地圖（`clif_getareachar`）、玩家走路的消失與出現、`BL_CHAR\|BL_SKILL` 的濺射都跟其他單位交錯；每張地圖一份 `bl_list` 緩衝區，同樣用起點位移處理巢狀搜尋。地圖還沒載入時被 `movenpc` 換區塊的 NPC，地圖載入時排到新區塊開頭。剩下的差異：停用的 NPC 留在區塊但搜尋不回傳（rAthena 回傳後由各個 callback 略過，推論結果相同）。2026-12-18 order46 起，公會光環的格子在會長的 `map_moveblock` 當下跟著移動（`map.cpp:618-627`），移動時送出 `clif_outsight` 的 `ZC_SKILL_DISAPPEAR`，新格子上的公會成員立刻拿到狀態；技能單元也會被擊退（`unit.cpp:1300-1360`、`skill.cpp:12630-12653`），`UF_NOKNOCKBACK` 的單元不動。2026-12-18 實機第 45 批起，Claymore／Firing／Icebound 陷阱的濺射（被踩、被引爆、被 Trample 拆掉）對角色和技能單元改成同一次區塊順序的搜尋（`skill.cpp:7088-7111`、11157-11160），RA_DETONATOR 和 Kunai Refraction 也照區塊順序走訪陷阱（`detonator.cpp:14`、`kunairefraction.cpp:27`）；同一 tick 到期的計時器見上一列。實機第 46 批起照做 `official_cell_stack_limit`：走到站著的單位超過上限的格子，走完再走到旁邊的空格（`unit.cpp:765-779`，`map_nearby_freecell` 兩種方向順序隨機挑一種），往西走一格到有人的格子不理（`clif.cpp:11401-11404`）；方向是隨機的，所以實機兩邊停的格子可能不同 | 順序本身跟 rAthena 一樣；區塊也是範圍搜尋的索引，不再掃整張圖。地圖延後載入是 ro_server 的設計，`movenpc` 的區塊位置在載入時補回。order46 起，NPC 登記和地圖未載入時的換區塊共用一個序號，載入時照進區塊的先後放，所以 `movenpc` 之後才載入的同地圖 NPC 也排在移動過的 NPC 前面，跟 rAthena 一樣 |
| **存檔與經濟交易邊界** | 先改記憶體，每 300 秒或過圖／登出再各自 `chrif_save`；公會倉庫關窗才存 | **混合策略**：交易、倉庫、NPC 買賣、手推車、露天商店、收購商店、RODEX、精煉、商城、公會倉庫與成就領獎皆在同一筆 PostgreSQL 交易寫完才回 client（`EconomyCommit.cs`）；其餘每 60 秒 write-behind 批次存檔 | 當機或寫入失敗不複製也不遺失物品（由 G7 當機測試與 `fault_inject(db_fail)` 驗證）；一般資料最大遺失視窗由 300 秒縮短至 60 秒（PRD §3.2 #8） |
| **`@autotrade` 關機行為** | `map_quit` 關閉所有商店並刪除資料列，僅在異常當機後才會在重啟時復原 | 正常關機（`GameServer.SaveAllAsync`）保留離線掛店資料列，重啟自動恢復 | 符合離線擺攤的實際預期（`Core/Items/Autotrade.cs` 檔頭） |
| **設定檔與資料來源** | 數十個 `.conf` 檔，資料放在自身 `db/`、`npc/` | 單一 `ro_server/conf/ro_server.json`；啟動時透過 `ro_server/rathena` 連結直接唯讀載入 `upstream/rathena` 原始 YAML/TXT，覆寫放 `ro_server/data/import/` | 不複製上游檔案（F10 閘門把關）、不產生中間 JSON，與 rAthena 共享單一事實來源（PRD §3.2 #23, #30） |
| **腳本架構與新內容** | 單一專有腳本語言，核心與腳本深度耦合（直接操作 `map_session_data*`） | 核心只暴露 **Game API**（`RoServer.GameApi`，`ApiVersion 0.54`，32 個群組屬性）；rAthena 腳本透過可抽離的 `RoServer.Scripting` 相容層轉接；新內容以 C# 寫在 `RoServer.Content`，開發時可用 `AssemblyLoadContext` 熱重載（`--content-reload`）；0.46 起另有 `plugins/<id>/` 的 L2 外掛（自訂 `@` 指令、道具與技能 Hook，見 `docs/9-archive/91-plans/917-plugin-platform-architecture.md` §10） | 既能 100% 跑 rAthena 836 個 Renewal NPC，又能用強型別 C# 寫新內容且免重啟（PRD §3.1 #1, §3.2 #22, #31） |
| **密碼雜湊與登入安全** | 明文或 MD5（視設定） | .NET 內建 PBKDF2-HMAC-SHA256、600,000 次迭代、16 bytes 隨機 salt（`AccountStore.cs`）；`online` 狀態僅放記憶體 | 符合現代密碼儲存基準，無需額外第三方加密套件（PRD §3.2 #16） |
| **Server MCP 介面** | 無（僅聊天 `@` 指令與 console） | 內建 HTTP MCP 端點（`--mcp`，僅綁 `127.0.0.1`），提供 **33** 個工具、三級 Bearer token 權限（`observe`/`control`/`admin`），支援封包追蹤、封包注入、DB 快照比對、故障注入、時鐘控制 | 讓 AI 代理與自動化測試能精準觀測與控制伺服器狀態（`Host/Mcp/McpToolSet.cs`） |
| **副本刪除時還在讀取副本地圖的玩家** | `map_delinstancemap` 用 `map_foreachinmap` 只找已經放上地圖的玩家送回儲存點（`map.cpp:2950-2951`）；還在換圖的玩家不在地圖上，換圖期間除了 LoadEnd 以外的封包都被丟掉（`clif.cpp:25791-25792`）。之後的 LoadEnd 先送背包、重量等，再 `map_addblock`，那張地圖已經釋放（`cell` 是空的），回傳失敗（`map.cpp:431-432`「Player warped to a freed map. Stop them!」），`clif_parse_LoadEndAck` 就此結束（`clif.cpp:10814-10815`）：玩家一直不在任何地圖上，到斷線為止 | `KickOut` 也送走 `PendingMap` 是這張副本地圖、還在讀取的玩家 | 本機第 39 批查過，保留差異。rAthena 的結果是玩家卡住到斷線，不會自己回到儲存點（第 38 批「等 LoadEnd 才回儲存點」的推論不對）。這跟地圖延後載入無關：ro_server 的每個玩家都由所在（或正要去的）地圖的 actor 處理，副本地圖刪掉時它的 actor 迴圈就停了（`GameWorld.RemoveInstanceMap`），還留在那張地圖上的玩家，登出和存檔要排到停掉的 actor（`MapServer.LeaveAsync`），永遠不會做完。要照搬就得為了讓玩家卡住而留著已刪地圖的 actor，所以沒改 |
| **負重狀態的細節** | 沒有交易還原 | 經濟交易寫入失敗、還原背包後多呼叫一次 `WeightStatus.Resync`（`EconomyCommit`、`GuildStorage`） | 本機第 39 批查過，必須保留：交易過程中已經照新重量跑過 `pc_updateweightstatus`，開始或結束的狀態圖示已經送給附近的人（只有本人的封包會被扣住），不重算的話狀態會停在不對的重量上。狀態沒變時 `Update` 在「No change」就返回，不送任何東西（`Core:WeightStatusTests.ARolledBackChangeEndsTheStatusItStarted`，拿掉呼叫會失敗）。同一批對齊了另外兩項：`SC_TENSIONRELAX` 改在 `status_calc_regen_rate` 的時機決定（`status.cpp:5429-5436`、`13810-13812`）；收購商店、Knuckle Arrow、物品附魔改用 `WeightStatus.Percent`（`pc_getpercentweight`）。推論：rAthena 的伺服器沒有擋 90% 時的新攻擊請求（`unit.cpp`、`battle.cpp`、`clif_parse_ActionRequest_sub` 都沒檢查 `SC_WEIGHT90`），ro_server 也沒擋，只在狀態開始時停掉進行中的攻擊（`status.yml` 的 `StopAttacking`） |
| **戰場逃兵狀態的圖示送給誰** | `@warp` 出戰場時，`bg_team_leave` 裡的 `pc_setpos` 已把位置改成進場位置，`sc_start` 的圖示送給玩家自己和進場地圖附近的人（`pc.cpp:6980-6981`，`clif.cpp:516-524`） | 逃兵狀態在原本地圖的 actor 上立刻開始，圖示送給自己，以及原本地圖上目的地座標附近的人（`Battlegrounds.MapChanged`） | 實機第 41 批改成先換圖到進場位置、LoadEnd 後再換到目的地（rewarp），順序已跟 rAthena 相同。進場地圖屬於另一個 actor，要在那裡送圖示得跨 actor 開始狀態，所以只留這一點不同；重跑 `bg1` 沒看到差別 |
| **進圖前與換圖途中的封包** | `clif_parse` 在 `sd->prev == nullptr` 時只執行 `clif_parse_LoadEndAck`，其他封包在讀到的當下就丟掉；`clif_parse_LoadEndAck` 一次做完，下一個封包一定看到玩家已在地圖上（`clif.cpp:25788-25795`） | 2026-12-18 router2 起，除了 `CZ_NOTIFY_ACTORINIT` 以外的路由都有 `RouteGate.OnMap`（`Modules.Network/MapServer.Routes.cs`，boot52 前在 `Bootstrap/Network/`）。`CZ_NOTIFY_ACTORINIT` 之後、LoadEnd 工作還在地圖佇列時（`Session.LoadEndPending`），封包照樣放行，排在 LoadEnd 後面執行；排到地圖佇列的工作開始前會再查一次 `p.OnMap`（`JobGuard.OnMap`）。實機第 46 批起，進地圖時 `map_addblock`、`clif_spawn`、`clif_getareachar` 移到地圖屬性之後、技能清單和能力值之前（`clif.cpp:10807-10847`），周圍單位的 `ZC_NOTIFY_STANDENTRY` 跟 rAthena 一樣排在 `ZC_MAPPROPERTY_R2` 後面 | LoadEnd 在地圖 actor 上執行，連線同時繼續讀封包，不放行的話緊接在 `CZ_NOTIFY_ACTORINIT` 後的封包會被丟掉（`Integration:EnterRaceTests`）。工作層的 `p.OnMap` 對應「封包執行當下玩家在地圖上」：rAthena 讀到就執行，這裡晚一步執行，中間玩家可能已經換圖。2026-12-18 router3 起各系統的 32 條路由（道具視窗關閉、輪盤、造型、合併、成就、商城、銀行、收養、離開或踢出隊伍）也是 `JobGuard.OnMap`：逐條對過 `clif_parse_*`，都沒有自己的死亡或狀態守門，只靠 `clif_parse` 的 `sd->prev`（`Integration:MapPacketRouterTests`）。實機第 44 批 `rt` 確認：讀圖中送的 `CZ_REQUEST_TIME2`、`CZ_PING_LIVE`、`CZ_BLOCKING_PLAY_CANCEL`、表情、商城、銀行、停止攻擊、NPC 下一步、離開隊伍兩邊都沒有回應，讀完圖後的回應逐行相同 |
| **`ZC_PING_LIVE` 計時器的時間基準** | `clif_ping_timer_sub` 比的是 `wdata_tick + ping_time < gettick()`（`clif.cpp:22506`）：`wdata_tick` 是 `time(nullptr)` 的秒數（`socket.cpp:438`、`952`），`gettick()` 是開機起算的毫秒（`timer.cpp:147-166`），`ping_time` 直接加上去。主機開機不到約 20.5 天時永遠不成立，超過以後每 30 秒對所有人都成立 | 2026-12-18 router3 照原式移植（`MapServer.PingTimerAsync`、`PingIdle`、`PingDue`），但 tick 是伺服器啟動起算（`Core/Time.cs` `SystemClock`），所以要伺服器連續開約 20.5 天才會開始送 | 照抄算式，不修 rAthena 的單位錯誤；只有 tick 的起點不同。本機 docker rAthena（WSL2 VM 開機起算）一般也不會送，實機比對兩邊都看不到 `ZC_PING_LIVE` 才對。實機第 44 批確認：整批 trace 兩邊都沒有 `ZC_PING_LIVE` |
| **夥伴後備 AI（`CompanionServerAi`）** | 無（生命體／傭兵 AI 完全依賴 client 端 Lua AI） | 預設關閉（與 rAthena 一致）；開啟 `CompanionServerAi: true` 時由 server 端 `CompanionAi.cs` 接管跟隨與攻擊 | 讓尚未實作 Lua AI 的自研或無畫面 client 也能使用生命體與傭兵（`Host/ServerConfig.cs`） |

---

## 4. 已知缺口與 rAthena 沒有的功能

### 4.1 已知缺口（截至 `9ad16e0`）

| 類別 | 缺口項目 | 說明與出處 |
| --- | --- | --- |
| **刻意不做** | 拍賣系統（Auction） | `ro_client` 亦未實作（PRD §1） |
| **刻意不做** | 紀錄資料表（`logs.sql` 10 張表）與 `web-server`（`web.sql` 4 張表） | 本機單機／測試服不在營運紀錄與外部 Web API 範圍（PRD §1、§4.3） |
| **刻意不做** | 伺服器端生命體 S 主動施法 AI | rAthena 本身亦由 client AI 發送技能請求（PRD §14.6） |
| **待補功能 / 細節** | 部分地圖旗標 | `status_disabled.txt`（依地圖禁用特定狀態）在 2026-12-18 rules47a 做了（`adc447c`，`Core/Status/StatusDisabled.cs`）：開不起來、換圖時結束，`bNoWalkDelay` 的 Endure 在這些地圖也不算。還沒做：一張地圖只記一個 `restricted` zone（rAthena 可以疊好幾個，`map.cpp:4875-4890`），`bNoWalkDelay` 的 `EFST_ENDURE` 圖示（`MapFlags.cs`、`StatusCalcPort.cs`） |
| **待補功能 / 細節** | 跨地圖 actor 同步 `Ask` 靜態清查 | `MapActor.CheckCrossActorAsk` 在 Debug 丟例外、Release 寫 log，測試路徑全過但尚未靜態證明零殘留（PRD §14.2）。實機第 43 批找到一處：腳本在別張地圖的 actor 上 `getcharid(0,"名字")` 會等玩家所在地圖，現在 `Player.Get` 從別的 actor 讀取時直接取快照，跟 rAthena 全域查詢的 `map_nick2sd`／`map_charid2sd` 一樣；讀圖中的玩家 `sc_start`／`sc_end` 也從要去的地圖找得到。實機第 44 批再找到一處：對話裡 `warpchar` 另一張地圖上的玩家，`Movement.Warp` 會等那張地圖；現在從別的 actor 呼叫時改把傳送排到玩家的地圖（`GameWorld.WarpPost`） |
| **待補功能 / 細節** | 少數 GM 與商店細項 | `@reloadbarterdb`、`@disguise` 在 2026-12-18 gm48 做了（`@monstersmall`/`@monsterbig` 早就有）；GM 權限在 2026-12-18 perm48 全部改成照 `groups.yml` 的指令名稱判斷（見 §7.4）；開著商店視窗時未擋 NPC 點擊（PRD §14.6）。實機第 43 批起 `NpcClick.CantAct2` 補上擺攤、收購、交易、倉庫、商店、以物易物和各種道具視窗（`pc.hpp:1156-1164`）；2026-12-18 feat46 補上 `opt1`、精煉、造型和背包擴充視窗，背包擴充（`0x0b14`～`0x0b19`，`clif.cpp:23017-23194`）也一起做了。`pc_cant_act`／`pc_cant_act2` 用在 NPC 點擊、走路、攻擊、撿東西、丟東西、穿脫裝備和背包擴充；2026-12-18 rules47a（`a49147f`）補上 `clif.cpp` 剩下的 8 處：交易請求（12498）、手推車放取（12590、12609）、對目標技能（12915，連同前面 NPC 對話中回 `MSI_BUSY` 的檢查）、地面技能兩種（13107、13136）、傳送選單回覆（13168）和全部卸下（22820，`CZ_REQ_TAKEOFF_EQUIP_ALL` 這個封包也是這次才做） |
| **待補功能 / 細節** | 閒置時間只做了玩家本人 | 2026-12-18 feat46 加上 `sd->idletime`（`Core/Units/PlayerIdle.cs`）：照 `idletime_option`（預設 `0x7C1F`）在走路、技能、用道具、穿脫裝備、攻擊、聊天、坐站、表情、丟東西、指令和 NPC 對話回覆時更新；`idle_no_share` 改成照 `pc_isidle_party`（`pc.hpp:1152`）看閒置秒數，`checkidle` 也做了（Game API 0.47 `Player.IdleSeconds`）。生命體／傭兵的 `idletime_hom`／`idletime_mer`（預設關）在 perm48 補上（`checkidlehom`／`checkidlemer`、生命體單獨打死魔物時閒置主人拿不到經驗）。`idle_no_autoloot` 和生命體／傭兵打死魔物時的自動撿物在 gm48 跟 `@autoloot` 一起做了（`Core/Items/AutoLoot.cs`） |
| **待補功能 / 細節** | GM 禁言的其他入口 | 2026-12-18 feat46 做了 `@mute`、`@unmute`、`@mutearea`（`@stfu`），以及 `MANNER_NOROOM` 擋聊天室、擺攤、收購（`clif.cpp:12375-12377`、`14238-14239`，`buyingstore.cpp:76-79`、`143-146`）。client 右鍵禁言的 `CZ_REQ_GIVE_MANNER_POINT`（`clif_parse_GMReqNoChat`，`clif.cpp:15034-15060`）在 rules47a（`a49147f`）做了，照 rAthena 組成 `@mute <值> <名字>` 走聊天指令的路 |
| ~~待補驗證~~ | ~~NPC bytecode 分支涵蓋率尚未達 80%~~ | 2026-12-18 第十輪到語句 97.2%、分支 91.0%，已過門檻（439（未公開））。2026-12-16 是語句 84.8%、分支 73.2%（310 個六城鎮 NPC）；當時的差額主要在 6 人以上隊伍、公會／結婚條件與 crawler 進不了聊天室 |
| ~~待補驗證~~ | ~~M6-3 技能單元觸發次數與傷害並排比對、M5 `family` 雙人並排驗收~~ | 已經比過：`family` 在實機第 18 批、觸發次數與傷害在第 19 批（`docs/4-status/43-testing/438-ro-server-acceptance.md`），這一列是舊的，實機第 47 批對過紀錄後標掉 |

> **註（文件現況校正）**：`docs/2-dev/22-server/227-csharp-server-prd.md` §14.2 撰寫於 `0e33e63`（2026-12-11），當時列出的多項大型缺口在 `9ad16e0` **皆已補齊**：包括 `sc_data` 狀態存檔（`0013_sc_data.sql`）、`@autotrade` 離線掛店（`0014`/`0015`）、`bonus_script`（`0016`）、以物易物商店（`0020`）、二轉至四轉及生命體 S／傭兵／魔物技能（1,382 個技能 ID）、攻城戰（`WoeBattle.cs` + 守護者）與戰場（`Battlegrounds.cs`）。

### 4.2 rAthena 沒有的功能（`ro_server` 獨有）

1. **Game API 邊界與版本控制**：`RoServer.GameApi`（`ApiVersion 0.54`，32 個群組屬性）搭配 `RoServer.Architecture.Tests` 在編譯與測試期強制隔離腳本與遊戲核心，支援未來將腳本宿主拆成獨立行程（PRD §5）。
2. **C# 新內容專案與開發期熱重載**：`RoServer.Content` 透過可卸載 `AssemblyLoadContext` 在不重啟伺服器、不斷線的情況下熱重載 C# NPC（`--content-reload`，`Scripting/ContentHost/`）。
3. **34 個內建 Server MCP 工具**：涵蓋觀測（`server_info`、`map_loop`、`gc_heap`、`packet_stream`、`log_tail`）、差異錄製（`trace_mark`、`trace_export`）、操控（`inject_packet`、`gm_command`、`warp`、`quest_progress`、`clock`、`rand_next`）與資料庫快照／故障注入（`db_snapshot`/`db_restore`/`db_diff`、`vars_snapshot`/`vars_restore`、`fault_inject`）（`Host/Mcp/McpToolSet.cs`）。
4. **雙端共用協定單一事實來源**：`protocol/packets.yaml` 透過 `tools/datagen/gen_packets.py` 同時產生 C++（`ro_core`）與 C#（`RoServer.Protocol`）編解碼器，並以 594 組跨語言 `.bin` 向量逐 byte 驗證。
5. **經濟交易原子寫入與當機驗證（G7）**：結合 PostgreSQL 單一交易提交與 `fault_inject(db_fail)`／硬殺程序當機測試（`ro_server/tools/gate/crash_test.py`）。
6. **`CompanionServerAi`**：提供伺服器端後備生命體／傭兵 AI，預設關閉（`Host/ServerConfig.cs`）。
7. **內建驗證工具鏈**：`RoServer.Proxy`（JSONL 錄製代理）、`RoServer.Diff`（無畫面差異對照與 NPC 爬行器）、`RoServer.Bot`（500 人壓測與混沌測試 bot）與自動化閘門 `ro_server/tools/gate/gate.ps1`。

---

## 5. 驗證方式與數字

| 驗證項目 | 方式與工具 | 數字 | 來源與實測狀態 |
| --- | --- | --- | --- |
| **單元與整合測試（靜態方法數）** | 7 個 xUnit 測試專案：`Architecture` 7、`Core` 1,559、`GameApi` 174、`Integration` 148、`Protocol` 9、`Proxy` 11、`Scripting` 238 | **2,146** 個測試方法（2,057 `[Fact]` + 89 `[Theory]`） | **本次實測**（2026-12-16 靜態掃描 `ro_server/tests/**/*.cs`） |
| **物品 bonus 覆蓋（G-S4）** | `python3 ro_server/tools/gate/bonus_coverage.py --check` | **264 / 264 read（100.0%）**；全量使用次數 51,523 / 51,523（100.0%）；twRO 子集 25,459 / 25,459（100.0%） | **本次實測**（2026-12-16）；twRO 子集見 `baseline.json`（2026-12-14） |
| **技能單元覆蓋（G-S4）** | `python3 ro_server/tools/gate/unit_coverage.py --check` | **184** 種單元：`handled 57`、`placed 87`、`missing 40`（Renewal 有用 144 種 100%） | **本次實測**（2026-12-16），與 `baseline.json`（2026-12-12）一致 |
| **V1 靜態腳本檢查（G-S1）** | `RoServer.Host --script-check --script-mode strict` | 836 / 836 檔解析、錯誤 0、停用 0 / 19,663、指令轉接 361 / 361；`Done loading`（24,186 / 4,149 / 374 / 19,663 / 3,889）與 rAthena 一致 | 既有紀錄：`baseline.json`（2026-12-12，rAthena `1c3305835`） |
| **V2 腳本反組譯比對（G-S2）** | `RathenaDisassemblyTests` 對照開啟 `DEBUG_DISASM` 的 rAthena map-server | **9,358 / 9,358** 個 `script`/`function` 定義雜湊完全一致，差異 **0** | 既有紀錄：`docs/4-status/42-coverage/427-script-disassembly.md`（2026-12-11，fixture `rathena-disasm-digest.txt`） |
| **V3 腳本行為一致（G-S3）** | `ro_server/tests/script_conformance/`（實測 16 個 `.txt` 檔）經 `conformance.py` 與 Docker rAthena 對跑 | **21 / 21** 次執行結果完全相同 | 檔案數**本次實測**；執行結果為既有紀錄（PRD §14.1 M3-7、`438-ro-server-acceptance.md` 第 15 批，2026-12-15） |
| **V4 腳本與 NPC 涵蓋率（G-S4）** | `gs4_coverage.py`、`branch_coverage.py`、`npc_coverage.py` | 指令測試涵蓋（加權）**98.0%**（295/361 指令有測試）；C# 分支涵蓋：直譯器 **74.1%** / 指令轉接 **87.8%** / Core API **76.0%**；六城鎮 310 個 NPC bytecode：語句 **97.2%** / 分支 **91.0%** | 既有紀錄：`baseline.json`（`scriptCoverage` 2026-12-12；`branchCoverage`、`npcCoverage` **2026-12-18**） |
| **Live Compare（G5 / M4-3 / 技能全測）** | `ro_diff`（6 情境）、`m43_side_by_side.py`、`skill_case`、`npc_placement_diff.py` | G5 L1 **0 差異**；M4-3 並排 **34 / 34** 通過；技能全測 **964 / 975 PASS**（2026-12-15 重跑 141 案例與 rAthena 0 差異）；六城鎮 NPC 爬行 **295 / 308** 相同；9 件裝備能力值 **86 / 87** 相同（僅差自然回復 HP 時間點） | 既有紀錄：PRD §14.1、§14.6、`docs/4-status/43-testing/438-ro-server-acceptance.md` 第 12、15、16 批（2026-12-12～15） |
| **負載與混沌測試（G6）** | `g6_load.py` + `RoServer.Bot`（50 / 200 / 500 人，120 秒負載 + 90 秒混沌斷線重登） | 50 人 load p95 **1.093 ms**；200 人 load p95 **4.605 ms**（enter p95 201.82 ms，live heap +1.8%）；500 人 load p95 **16.595 ms**（chaos p95 22.634 ms，live heap +2.3%，全低於 50 ms 門檻） | 既有紀錄：`baseline.json`（2026-12-12） |
| **當機原子性測試（G7）** | `ro_server/tools/gate/crash_test.py`（交易、存倉、走路途中硬殺程序 3 次） | 3 次硬殺後藥水總數皆為 **200 / 200**，零複製零遺失 | 既有紀錄：PRD §14.6、`docs/4-status/43-testing/439-ro-server-local-gates.md`（2026-12-12） |

---

## 6. 覆蓋比例視覺化

下圖彙整各主要量化維度的覆蓋百分比（來源：§2 與 §5 實測及 `baseline.json`）：

```mermaid
xychart-beta
    title "ro_server 對照 rAthena 各維度覆蓋比例 (%)"
    x-axis ["物品DB", "物品Bonus", "Renewal指令", "V2反組譯", "NPC語句V4", "技能Factory", "NPC分支V4", "技能DB", "技能單元", "全BUILDIN", "GM指令"]
    y-axis "覆蓋比例 (%)" 0 --> 100
    bar [100.0, 100.0, 100.0, 100.0, 97.2, 96.4, 91.0, 84.5, 78.3, 71.5, 41.9]
```

> 說明：`技能單元` 78.3% 為 `144 / 184`（含全部 `enum e_skill_unit_id`）；若僅計 Renewal `skill_db.yml` 實際放置的 144 種單元則為 **100.0%**。`全BUILDIN` 71.5%（480 / 671，2026-12-31 的 `--script-check`）含 pre-Renewal 與未使用的冷門指令；Renewal 836 個 NPC 檔實際用到的 361 個指令已達 **100.0%**。

---

## 7. 差異處理原則與剩餘項目分類（2026-12-18）

使用者 2026-12-18 定下的原則：ro_server 不是 rAthena 的一比一複刻，目標是做得比它好。我們的機制比 rAthena 好的地方，不用修成跟它一樣。

| 差異落在哪裡 | 做法 | 原因 |
| --- | --- | --- |
| 伺服器內部：執行緒、佇列、資料結構、效能、存檔方式 | 照我們的，不用跟 rAthena 一樣 | 玩家和 client 看不出差別；每張地圖一個處理單元、不用鎖的設計本來就比較快 |
| client 看得到的協定：封包格式、哪些封包要送、必要的先後順序 | 要跟 rAthena 一樣 | 官方 client 和 roBrowser 都照這個協定寫，不一樣就會出錯或顯示異常 |
| 遊戲規則：傷害公式、經驗和掉寶、技能效果 | 預設跟 rAthena 一樣；使用者決定要改的，當成「設計變更」記錄 | 攸關遊戲平衡，跟原版不同必須是有意識的選擇，不是做錯 |
| rAthena 自己的 bug 或怪行為 | 可以不照做，但要記成「刻意不同」 | 免得之後的比對又把它當成差異挖出來 |

以下是 2026-12-18 還沒處理的項目，照這個原則分成三類。

### 7.1 要做

2026-12-18 全部做完，移到 §7.4。

### 7.2 刻意不同

| 項目 | 理由 |
| --- | --- |
| 創角不送急救箱 23484（rAthena `conf/char_athena.conf:124` 會送） | 使用者 2026-12-19 決定照 twRO 的新手流程。twRO 的物品表沒有 23484，也沒有它開出來的 11518、11614；新手裝備和藥水由學院櫃台發（`Network/Char/CharServer.cs`） |
| 同一 tick 到期的計時器取出順序 | 內部實作。rAthena 整台伺服器共用一個二元堆積；我們每張地圖一個 actor、各自一個堆積（order46 已改用同樣的堆積演算法），要完全一樣得放棄每張地圖一個 actor 的設計 |
| 登入時生命體、傭兵、元素的封包和 `LoadEndDirection` 排在 `ChangeMapConfig` 之後 | 只是先後順序，client 不受影響（推論）；除非實測發現畫面有問題才改（handoff〈2026-12-18 order46〉） |
| 每張地圖一個 actor、跨 actor 用訊息溝通 | 內部實作，見 §3「行程與並發模型」 |
| 有幾個單位以某人為目標（`unit_counttargeted`，第三個起每個扣 10% 迴避、5% 防禦），每次現算：問這張地圖上有誰的目標是牠（`World/MapInstance.cs` 的 `TargetedCount`） | rAthena 存一個數字，換目標時加減（`unit.cpp:2782-2800`），舊目標用 `map_id2bl` 全伺服器找；ro_server 的地圖只找得到自己身上的單位，存數字會越加越多。遊戲規則一樣，只差換地圖那一刻：rAthena 要等留在原地的魔物下一次出手才扣掉，ro_server 到新地圖就是 0 |
| 造型視窗沒開時拒絕購買（rAthena 不查 `stylist_open`） | 擋掉沒開視窗就直接送購買封包的作法，比 rAthena 嚴。屬於檢查封包來源，不改遊戲規則（`Core/Items/Stylist.cs` 檔頭） |
| 效能寫法：`bl_list` 共用緩衝區、撿物搜尋只走範圍、魔物 AI 在空地圖休眠 | 內部實作，搜尋結果和順序不變 |
| Shadow Form 的距離檢查只在同一張地圖找另一方，找不到就當成不在（rAthena 的 `map_id2bl` 是全伺服器找，另一方在別張地圖時會拿兩張地圖的座標直接比） | 跨地圖拿座標比是 rAthena 的怪行為；ro_server 每張地圖一個 actor，也不能直接讀別張地圖的單位。玩家實際碰到的是換圖，換圖時傷害轉移本來就會失效（`skill_check_shadowform` 看到不同地圖就結束，`skill.cpp:11547-11581`） |
| 成就檢查照成就編號的順序走（rAthena 照 `std::unordered_map` 的雜湊順序，`database.hpp:86`、`achievement.cpp:1109-1110`） | 實機第 46 批 `@blvl 175`：兩邊完成的成就和最後點數（350）都一樣，只有中間幾個 `ZC_ACH_UPDATE` 的先後和當下點數不同（rAthena 150、270，ro_server 280、290）。雜湊順序是 rAthena 選用 `unordered_map` 的副作用，不是遊戲規則；照編號走比較好懂，也不會因為編譯器的實作而變。`c6abeac` 加測試固定這個順序 |
| RA_DETONATOR 引爆的陷阱打到陷阱之後才出生的魔物時，rAthena 送 `DMG_SPLASH_ENDURE`（14），ro_server 送 5 | rAthena 的 `skill_detonator` 拿陷阱放下時的 `group->tick` 當傷害時間（`skill.cpp:11160`），`status_isendure`（`status.cpp:9325`）拿它跟魔物出生時設的 `ud->endure_tick`（`unit.cpp:3491`）比，比較晚出生的魔物就被當成還在出生無敵中。這是用了過期時間的副作用，傷害本身相同，只差受擊動作。ro_server 沒有 `endure_tick`（實機第 47 批 `cl`） |
| `status_disabled.txt` 的 zone 位元：開狀態和 Endure 的檢查也看地圖真的 zone（`Core/Status/StatusDisabled.cs`） | rAthena 的 `status_change_isDisabledOnMap` 巨集（`status.cpp:127`）把 `(m->zone << 3) != 0` 這個 bool 當 zone 傳，開狀態時從不看 zone 位元、有 zone 的地圖反而去看第 1 位（一般地圖），換圖清除時卻看真的 zone，推論是 rAthena 的 bug。rAthena 內附的檔案只用到 16 和 28，兩邊結果相同；只有自訂 zone 位元時才不同。屬於遊戲規則，要不要改回 rAthena 的寫法由使用者決定（rules47a） | 使用者 2026-12-18 同意記成刻意不同。
| `@aloottype` 先比對種類名稱，再比對數字（`Modules.Gm/GmCommands.Autoloot.cs`） | rAthena 逐一檢查 `strncmp(名稱) == 0 \|\| atoi(message) == 編號`，第一個是 healing（0），所以任何不是數字的字（`+card`、`+armor`）都因為 `atoi == 0` 被當成 healing（`atcommand.cpp:7153-7175`），名稱永遠用不到，推論是 rAthena 的 bug。數字和 `0` 的結果兩邊相同；只是 GM 工具，不影響玩家（gm48） |
| 腳本把 `monster` 的分身（`clone`）放到別張地圖時，排到那張地圖的佇列上做，id 先配好再回傳；那張地圖生不出來時，這個 id 就不用了（rAthena 回 0） | 內部實作。不能在別張地圖的 actor 上等回答（perf48 的跨 actor 清查），只有生成失敗時腳本拿到的值不同（gm49） |
| `@disguiseall`、`@disguiseguild` 照在線角色的順序一個一個偽裝；rAthena 走 `mapit_getallusers` 或公會成員欄位（`atcommand.cpp:5778-5925`） | 只有玩家之間的先後不同，每個人收到的封包一樣（推論，gm49） |
| 巨集偵測答錯時，作答時限從答錯那一刻重新算；rAthena 用 `addtick_timer(sd->macro_detect.timer, gettick() + macro_detection_timeout)`（`pc.cpp:15778`），而 `addtick_timer` 是把值加到原本的到期時間上（`timer.cpp:323-326`），答錯一次時限就多出一整段開機時間，實際上永遠不會逾時 | rAthena 的 bug：程式的意思是重設時限，`addtick` 誤用成相加。照 rAthena 做，答錯一次之後就能一直拖著不答（macro50，`Core/Units/MacroDetector.cs` 的 `Answer`） |
| 沒有先送 `CZ_REQ_UPLOAD_MACRO_DETECTOR` 就送驗證碼圖片片段時，ro_server 直接丟掉；rAthena 的 `pc_macro_detector_upload` 會去讀空的 `sd->captcha_upload.cd`（`pc.cpp:16019-16035`） | 照 rAthena 會讀到空指標，地圖伺服器當掉。只有改過的 client 才送得出這種封包（macro50） |
| 地圖從來沒用過 `@macrochecker` 時，第一次一定放行；rAthena 的 `last_macrocheck` 從 0 開始，跟 `gettick()`（開機後的毫秒數）比，開機不到 `macrochecker_delay`（10 分鐘）時第一次會回冷卻中（`atcommand.cpp:11459-11463`） | 結果取決於主機開了多久，不是遊戲規則（推論，macro50） |
| 跨地圖交易成交時，發起方（後按交易的人）的背包、重量、金錢在兩次訊息之間變了（自動撿取、計時器），整筆交易對兩邊都取消；rAthena 在同一個函式裡做完，不會有這個空檔 | 兩張地圖各一個 actor，成交要分三步走（`Core/Items/Trade.Remote.cs` 檔頭）。照舊往下做可能讓一邊拿到、另一邊沒給，取消比較安全。同一張地圖的交易不受影響（trade50） 使用者 2026-12-18 決定維持取消。 |
| 跨地圖交易放物品時，對方的群組等級、角色編號、公會編號在自己這張地圖讀（`trade.cpp:384-406` 的檢查） | 只讀幾個整數，換公會或換群組剛好碰在同一瞬間時，判斷可能用到前一刻的值（推論，trade50） |
| 跨地圖交易時，一個玩家在等對方地圖回答期間送來的交易封包，排到回答之後照順序做 | rAthena 一個執行緒依序處理，所以每個人自己的封包本來就一個接一個。兩個 client 各自收到的封包和順序跟同一張地圖時一樣，只有兩人之間的先後可能不同，client 看不出來（trade50） |
| （照 rAthena，非差異）巨集偵測中的玩家仍可交易：`PCBLOCK_ALL` 沒有交易位元，交易封包只看 `pc_cant_act`（`pc.cpp:15966`、`clif.cpp:12498-12499`、`pc.hpp:1156-1168`） | 使用者 2026-12-18 決定照 rAthena；`CrossMapTradeTests.APlayerUnderAMacroCheckMayStillTrade` 固定這個行為 |
| GM 指令紀錄一律寫進資料庫的 `atcommandlog` 表，不看 `log_athena.conf` 的 `sql_logs`；時間用伺服器的 `WallClock` 當地時間，rAthena 用資料庫的 `NOW()`；寫入排在地圖 actor 之外依序做，rAthena 當場送 SQL | 內部實作。ro_server 的紀錄只有資料庫一種出口，地圖 actor 不等資料庫（tail51，`Core/World/AtCommandLog.cs`） |
| 腳本沒附掛玩家時的 GM 指令紀錄，NPC 所在地圖一律記地圖名稱；rAthena 的 `dummy_sd` 只在 `bl->m > 0` 時才取地圖（`script.cpp:15751-15755`），放在地圖編號 0（`maps_athena.conf` 的第一張地圖）的 NPC 會記成空字串 | 地圖編號 0 是載入順序的副作用，不是規則（推論，tail51） |
| `@refreshall` 照帳號編號的順序一個一個處理，各自在自己的地圖 actor 上做；rAthena 走 `mapit_getallusers`（`atcommand.cpp:7964-7966`） | 只有玩家之間的先後不同，每個人收到的封包一樣（推論，tail51） |
| 外掛資料夾的 GM 指令 `@plugins`、`@loadplugin`、`@reloadplugin`、`@unloadplugin` 和 MCP `plugin_*` 工具，rAthena 沒有（它沒有外掛）。四個名稱當成存在的指令，`groups.yml` 可以授權，`@commands` 不列出 | ro_server 自己的功能，不影響 rAthena 既有指令與封包（boot52，Game API 0.55） |
| 腳本 `sprintf` 用 `%e`、`%g` 這類浮點格式印整數時，ro_server 把整數當成數字照格式印（`5.e+00`）；rAthena 把整數直接交給 `StringBuf_Printf`（`script.cpp:17497-17508`），C 的可變參數拿整數當 `double` 讀，印出 `6.e-320` 這類亂值 | 未定義行為，結果看平台和堆疊內容，不是遊戲規則。實機第 48 批 `se`：rAthena 印出 `6.e-320\|6.E-320\|…`、`5.70893e-320`，ro_server 印出 `5.e+00\|5.E+00\|5.\|1.e+06`（cov49） |
| 帳號群組沒有 `@hide` 權限、存檔時又帶著隱身（`option` 0x40）登入時，ro_server 把隱身拿掉；rAthena 想做同一件事，但 `pc_isinvisible` 看的是 `sd->sc.option`（`pc.hpp:1188`），檢查放在 `sd->sc.option = sd->status.option` 之前（`pc.cpp:2180-2184`），永遠是假，0x40 就留在角色身上 | rAthena 的 bug：程式的意思是拿掉沒權限的隱身。實機第 48 批 `pg`：群組 0 的 b 登入後，rAthena 給 a 的 `ZC_NOTIFY_NEWENTRY` 帶 `effect_state` 64，ro_server 是 0（perm48） |
| 小地圖隨時顯示同地圖所有 MVP、大王、小王，不用凸面鏡。ro_server 用自己的封包 `ZC_ROSERVER_BOSS_MARKS`（0x7f00）送整張地圖的 Boss 位置：進圖送完整清單，Boss 出現、離開、變身時送變動，移動中的每 1000 毫秒更新一次；玩家看不到的 Boss（隱匿、偽裝、`OPTION_INVISIBLE` 等，`status.cpp:2319-2341`、`clif.cpp:4084-4086`）不列入（`Core/World/MapInstance.BossMarks.cs`，[自己的封包](../../2-dev/22-server/226-custom-packets.md)）。rAthena 只在凸面鏡生效時送 `ZC_BOSS_INFO`，而且只有 `boss_monster` 生出來的那一隻（`status.cpp:11234-11250`、14384-14406，`clif.cpp:17653-17698`） | 遊戲規則的改動。設定 `MinimapBossMarks`（預設 `true`）設成 `false` 就回到 rAthena 的行為，也不送這個封包；跟 rAthena 比對的工具一律關掉（boss55）。凸面鏡照 rAthena 做，設定開關都一樣（`Core/Status/BossMapInfo.cs`）。使用者 2026-12-19 決定。 |
| 復活術的 `resurrection_exp` 職業經驗乘的是職業等級差 `jlv`。rAthena 判斷用 `jlv`，乘的卻是基本等級差 `lv`（`skills/acolyte/resurrection.cpp:63-68`）（`Core/Skills/AcolyteSkills.cs` 的 `Revive`） | rAthena 的 bug（推論是打錯字）。預設 `resurrection_exp: 0` 時兩邊都不給經驗，碰不到。使用者 2026-12-19 決定；測試 `OneTwoJobWrapUpTests.ResurrectionExpUsesTheJobLevelGapForJobExp`（heal57 發現） |
| 腳本 `atcommand`／`charcommand` 跑完之前，腳本就繼續往下：client 可能先看到下一句對話，才看到指令的回覆（例如「Base level raised.」）。rAthena 在同一個執行緒裡跑完指令才回到腳本（`script.cpp` 的 `BUILDIN_FUNC(atcommand)` 直接呼叫 `is_atcommand`） | 指令本身的封包順序和結果兩邊相同，只差玩家看到訊息的先後。要一樣得讓腳本暫停等地圖 actor 跑完指令，會動到腳本引擎和執行緒規則。實機第 48 批發現，使用者 2026-12-18 決定記成刻意不同 |
| 死亡或按復活點離開時，伺服器除了清掉 `npc_shopid`，也把 marketshop 設的 `trading` 和 Barter 的兩個開啟旗標一起清掉。rAthena 的 `pc_close_npc` 只清 `npc_shopid`（`pc.cpp:9746`），Barter 旗標要等換圖（`pc_setpos`）或 client 送關閉封包才清 | 照 rAthena 的話，開著這兩種視窗死掉、又在原地復活的人，client 沒送關閉封包就點不了 NPC。玩家之間的交易不受影響（`NpcShops.CloseWindows`，962 R8-4b） |
| 腳本正在執行時被要求關閉，500 ms 後只關當時那個腳本。rAthena 的計時器只記角色 id，到期時角色正在跑哪個腳本就關哪個（`pc.cpp:9710-9718`、9737-9740） | rAthena 的作法會誤關這 500 ms 內才開始的新腳本（`NpcRuntime.Close`，962 R8-4c） |
| 開機時要重開的離線擺攤和離線收購，資料列留到攤位重開後才換掉；新攤位的編號接在已儲存的最大編號後面。rAthena 讀完就清空兩張表，等 `feature.autotrade_open_delay`（預設 5 秒）攤位重開才寫回去（`vending.cpp:696-698`、`buyingstore.cpp:762-763`），編號每次開機從 1 開始 | 照 rAthena 的話，這 5 秒內關機或當機，全部離線攤位都會消失。編號對 client 只是識別碼。開不了的攤位照樣刪掉，`feature.autotrade` 關著時也照樣清空兩張表，這兩點跟 rAthena 一樣（`Core/Items/Autotrade.cs` 檔頭，962 R9-3） |
| 倉庫清單（START 到 END）整份當成一個回答送出，可以超過連線的 1 MiB 待送上限；同一條連線同時只能有一份，第二份超過上限就斷線。其他封包的上限不變 | 帳號倉庫開到 32767 格，20,000 件裝備的清單約 1.4 MB，rAthena 預設 600 格不會遇到。封包內容和順序不變（`PacketConnection.SendBulk`，962 R8-1a） |
| 存檔時只寫有變動的倉庫列；rAthena 也只寫有變動的列，但每列一句 SQL，ro_server 一次批次寫完 | 內部實作，存進資料庫的內容一樣（`PlayerStore.SaveItemsAsync`，962 R8-1b） |
| `db/import/item_db.yml` 改了一個物品、但沒寫 `Buy` 也沒寫 `Sell` 時，ro_server 保留原本的買價和賣價。rAthena 只看最後一筆有沒有寫價錢（`itemdb.cpp` 的 `hasPriceValue`，238、1184-1188），原本只寫 `Buy` 的物品賣價會變成 0 | rAthena 的怪行為（只讀了程式，沒有在 rAthena 上試）。其餘照 rAthena：只寫一個價錢時由它推出另一個，靠折扣和高價販賣會賺錢的，賣價改成 1（`ItemDb.Prices`）。現在的資料沒有這種物品 |
| 地圖掉落（`db/re/map_drops.yml`，例如幻影地圖的幻影石 25271）會跟著 `@droprate` 變多：ro_server 自己的設定 `map_drop_rate`，預設 100。rAthena 沒有這個倍率，`item_rate_*` 都不影響地圖掉落（`mob.cpp` 的 `mob_dead`） | 預設值就是 rAthena 的行為；只有 GM 打 `@droprate` 才會改。全服倍率是我們自己的指令，管理員調高掉寶時會預期所有掉落都變多 |
| 身上裝備另外加的掉落（`bAddMonsterDropItem`、`bAddMonsterIdDropItem`、`bAddClassDropItem` 和物品群組的版本，例如咒術士轉職戒指掉的 6151、6152）也會跟著 `@droprate` 變多，最高 100%：ro_server 自己的設定 `bonus_drop_rate`，預設 100 | 理由同上一列，2026-12-29 加。rAthena 直接用腳本寫的機率（`mob.cpp:3273-3312`），`item_rate_*` 不影響它，ro_server 也一樣；沒打指令或打 `@droprate 1` 時和 rAthena 相同 |

§3 原有的刻意差異維持不變。其中會影響遊戲規則的是「`@autotrade` 關機行為」（正常關機保留離線掛店）：使用者 2026-12-18 決定維持現狀，視為設計變更。

### 7.3 等需要再做

| 項目 | 為什麼先不做 |
| --- | --- |
| 隱身的 NPC 走近時自己現身（`OnInit: cloakonnpc()` 加上同一個 NPC 的 `OnTouch: cloakoffnpcself()`） | 2026-12-30 實測洛克理奇的果汁粉任務（16078）時查到。`ro_server` 和 rAthena 一樣，不執行隱身 NPC 的 `OnTouch`（`npc.cpp:1902`、`:1781`），所以這種寫法在兩邊都沒有作用，任務湊不齊東西。整個 `npc/` 有 7 個 NPC 這樣寫：`quests_rockridge.txt` 6 個、`quests_illusion_dungeons.txt` 的 `Wizard#ilgf02`。要修就得讓這種 NPC 的 `OnTouch` 照樣執行，是和 rAthena 不同的規則，先不改 |
| 造型顯示開關（`CZ_CONFIG` 的 `CONFIG_DISABLE_SHOWCOSTUMES`，`pc_set_costume_view` 的 `disable_showcostumes`，`pc.cpp:15498-15500`） | 2026-12-19 look59 做造型外觀時查到：ro_server 進圖時送「開著」（`EnterSequence.cs`），但收到切換不處理、也沒有存這個欄位。使用者沒有用到，等要做 `CZ_CONFIG` 其他項目時一起做 |
| 地圖禁止穿戴或使用的道具（`db/re/item_noequip.txt`，`itemdb_isNoEquip`，`pc.cpp:12256`、`status.cpp:3918`） | 還沒移植，`Items/EquipScripts.cs` 和 `StatusCalcPort` 的效果腳本每張圖都執行。2026-12-29 看過檔案：多半是攻城戰和 WoE:TE 的裝備、藥水，其餘是 `turbo_*`、`force_*`、`sec_pri` 等地圖禁用蒼蠅翅膀，練功路線都碰不到 |
| 料理和煉製的失敗效果：`MT_M_MACHINE` 失敗時的處理、料理熟練度 `cook_mastery` | 2026-12-29 server 對照 `skill_produce_mix` 時查到。鍛造、製藥的機率已經一樣，這兩項沒有職業路線用到。`AM_TWILIGHT1`～`3` 原本也列在這裡，其實早就做了；2026-12-30 補上第 2、3 招的隊友條件（`ClassicGapSkills.cs`、`TwilightAlchemyTests.cs`） |
| 沒有讀的資料檔：`item_packages.yml`、`job_outfits.yml`、`reputation_group.yml`、`attendance.yml` | 同日。套裝商品、職業造型、聲望分組、簽到，練功路線用不到 |
| 技能旗標 `IgnoreGtb`、`IgnoreWugBite`、`DisableNearNpc`、`IncreaseDanceWithWugDamage`，以及狀態旗標 `StopCasting` | 同日。`DisableNearNpc` 實際只擋 `SC_MANHOLE` 和 `SC_DIMENSIONDOOR` 放在傳送點上（第三個帶旗標的陷阱沒有寫 NPC 種類，rAthena 自己也不擋）；其餘只影響金色蟲卡片、狼咬和共舞的傷害 |
| 公會主動技能 `GD_BATTLEORDER`、`GD_REGENERATION`、`GD_RESTORE`；攻城專用狀態 `SC_GVG_*`；超級初學者的天使在攻城地圖救起來以後，過一會送回存檔點（pc.cpp:9789-9790，`DeathRevive.cs:54`）。一般倒下在攻城地圖會回存檔點（`Pvp.cs:528`） | 同日。沒有人在練公會戰 |
| `SC_THORNSTRAP` 被火屬性打到時解除、`SC_ENCHANTARMS` 蓋過箭的屬性、`SC_EARTHSCROLL` 的 `val2`、`SC_KILLING_AURA`（rAthena 自己也不會啟動它） | 同日，比對狀態時留下來的，都只影響一個技能 |
| 使用物品的等待時間：登出後不保留，客戶端也收不到剩餘秒數（`ZC_MSG_VALUE` 0x07e2） | 同日。等待時間有算，但重新登入就歸零 |
| Giant Fly Wing 的組隊檢查、`MF_NOPETCAPTURE`、超級初心者配偶的治癒加倍、`CZ_CHOPOKGI`（0x01ed）、物品群組的 `adj_rate` | 同日，讀程式時查到的，目前沒有人用到 |
| 腳本寫入 `StatusPoint`、`TraitPoint`、`Hp`、`CharMoves`、`CharRename`（`pc_setparam`；`PlayerParams.Write` 只收 `Zeny` 和輪盤點數） | 同日，比對 835 個 NPC 檔和道具腳本時查到：寫不進去時腳本停在那一行，所以 12 種降低能力值的藥水（`F_CashReduceStat`、`F_CashReduceTraitStat`）喝掉了但沒有效果，改名和換欄位的道具也一樣；`WaterGarden.txt` 還有一行 `Hp = 1`。職業路線不用這些 |
| 帶著 `AL_TELEPORT` 選單換地圖時倉庫不會關 | 同日。rAthena 在 `pc_setpos` 會關，影響只到下一次開倉庫 |
| 三轉技能的零散差異：`MO_ABSORBSPIRITS` 不算符咒、`RK_WINDCUTTER` 沒打到人時不送施放者自己的傷害封包、`RA_SENSITIVEKEEN` 不會結束 Shadow Form、`WL_WHITEIMPRISON` 沒查 `status_isimmune`、`SC_GRAVITYCONTROL` 結束時沒有落地傷害（`status.cpp:13904`）、`SC_MAGNETICFIELD` 不會被地屬性傷害打掉（`battle.cpp:676`） | 同日，逐一讀技能時記下的；重力控制只能在 PvP 地圖用 |

### 7.4 已完成（從 §7.1、§7.3 移出）

| 項目 | commit |
| --- | --- |
| **在副本裡離線後登不回來**（2026-12-30 劇情任務實測）：`last_map` 存的是副本內部名稱（例如 `1076#000002`），角色清單和 `HC_NOTIFY_ZONESVR` 直接送給客戶端，客戶端沒有這張地圖，登入後馬上結束，之後每次都一樣。現在送來源地圖的名稱；副本已經關閉就送存檔點（`pc.cpp:1412-1421`、`2024-2029`） | `9b366b531` |
| **腳本一開始就該隱藏的 NPC**（同日）：`script(DISABLED)`、`script(HIDDEN)`、`script(CLOAKED)` 的狀態有讀進來，但沒有用上，所以這些 NPC 一開始就站在那裡，也點得到 | `f5b1ace06` |
| **`cloakoffnpcself` 叫出來的 NPC 走近看不到**（同日）：只在下指令的當下送給玩家，之後才走進視野的人收到的還是隱形的樣子（`clif.cpp:1112-1127`） | `622166a17` |
| **換地圖後對話沒有結束**（同日）：NPC 在玩家腳下打開傳送點時（例如 `HazyForest.txt` 的 `F_Mora_Mist`），玩家被送走，客戶端關掉對話視窗，伺服器卻還在等回答，之後不能走路也不能放技能。現在照 `clif.cpp:11002-11011`，登入以外的每次進地圖都結束等回答的對話。**刻意不同**：rAthena 連 `sleep` 中的腳本也一起丟掉，ro_server 讓它跑完 | `82b17b2ee` |
| **腳本叫 NPC 走路時看不到它走**（同日）：站在旁邊的人只看到它留在原地，要離開視野再回來才更新。現在照其他單位送走路的封包（`clif.cpp:1368`） | `1044ed229` |
| **生怪那一行寫的事件沒有觸發**（同日）：怪死掉時不會執行該行最後的事件名稱，所以要打夠小怪才出現的頭目一直不出來，例如 `pay_d03_i` 的真理超魔導師。現在照 `mob.cpp:446-452`、`484-485` 交給每隻怪。單元測試通過，頭目出現還沒有實測 | `e92dbe83a` |
| **技能的武器屬性**（2026-12-29 server）：`skill_db.yml` 的 `Element: Weapon`（306 個技能）、`Endowed`、`Random` 在 rAthena 是 12、13、14（排在 `ELE_MAX` 後面，`map.hpp:390-407`），ro_server 的程式認的是 -1、-2、-3。讀進來的 12 被當成「沒有這種屬性」，每一下都隨機抽一個，所以狂擊、二連矢這類技能用屬性武器、附魔、屬性箭都沒有效果。從最早的版本（`0e33e63`）就有，現在載入時換成 -1～-3 | `Data/SkillDb.cs` 的 `Element` |
| **對全部種類的加成**（同日）：rAthena 加了 `CLASS_EVENT` 之後，`CLASS_ALL` 是 6、`CLASS_MAX` 是 7（`mob.hpp:184-193`），ro_server 還是 5 和 6。物品腳本寫的 `Class_All` 因此被當成無效參數丟掉，449 個加成沒有作用，其中 348 個是 `bAddClass,Class_All`（物理傷害 +n %）。測試現在直接拿標頭檔的數字來比 | `Data/BonusState.cs` 的 `BonusDims` |
| **關掉技能不收費**（同日）：有 `Toggleable` 旗標的 29 個技能（隱匿、偽裝、自動防禦、光之盾、聖音等），再按一次關掉時不需要也不扣 SP、AP（`skill_disable_check`，`skill.cpp:8320-8322`、`9753-9755`、`14623-14640`）。ro_server 原本照收，SP 不夠時還關不掉 | `Skills/UnitSkill.cs` 的 `SwitchesOff` |
| **Lux Anima 解除狀態、跳舞時能用的技能**（同日）：`RK_LUXANIMA` 會結束帶 `RemoveOnLuxAnima` 的 14 個狀態，原本只清掉 `bonus_script`；跳 Moonlit 或 Hermode 時只能用帶 `AllowWhenPerforming` 的技能，或 `WM_LESSON` 5 級以上的三轉歌舞（`status.cpp:2145-2163`），原本什麼都能用 | `RuneKnightSkills.LuxAnima`、`ClownSkills.Blocks` |
| **設定檔名稱對不上**（同日）：有 11 個戰鬥設定是用 rAthena 的 C++ 變數名稱去查，不是 `conf/battle/*.conf` 裡的名稱，所以改設定檔沒有作用：`item_drop_add_min`／`max`、`potion_produce_rate`、`weapon_produce_rate`、`monster_eye_range_bonus`、`allow_es_magic_player`、`sense_type`、`pc_`／`mob_status_def_rate`、`pc_`／`mob_max_status_def`。預設值只有 `sense_type` 不同：設定檔是 1（只顯示裝備防禦），ro_server 用了 3 | 各檔案的 `Battle.Get(…)` |
| **狀態自己的腳本**（同日）：`status.yml` 有 168 個狀態帶 `Script`（料理、ATK／MATK 藥水、加速藥水、鎧甲屬性等），以前從來沒跑過，喝了只有圖示。同一次補上 `SC_ITEMSCRIPT`、經驗與掉寶加成狀態、攻擊與減傷類被動 | `Status/StatusCalcPort.cs`、`Battle/WeaponAttack.cs` |
| **使用物品的規則**（同日，`pc_isUseitem`／`pc_useitem`，`pc.cpp:6300-6660`）：職業限制（覺醒、菠色克藥水）、物品自己的等待時間（天地樹果實 5 秒、伊甸園徽章 22508 要 20 分鐘）、開著倉庫或暈眩時不能用、禁止傳送的地圖不收翅膀 | `Items/ItemUsePort.cs` |
| **地圖掉落** `db/re/map_drops.yml`（同日）：18 張地圖，全圖和指定魔物兩種 | `Data/MapDropDb.cs`、`Items/MobRewards.cs` |
| **狀態旗標**（同日）：脫掉武器或鎧甲就結束的狀態、較弱的藥水可以蓋過較強的、隱藏中不能撿東西、升級祝福（跆拳系 10 分鐘，超級初心者 2 分鐘）、超級初心者的守護天使（經驗 99 % 時死亡會站起來，一級一次） | `Status/StatusChange.cs`、`Items/InventoryOps.cs`、`Status/Experience.cs`、`Battle/DeathRevive.cs` |
| **狀態的數值**（2026-12-29 server 第二批）：把 `status.cpp` 的計算函式抽出來跑，拿同一個角色、同樣的狀態值，兩邊各算兩萬多筆來比，補上這些：`SC_BATTLEORDERS`、`SC_UNIVERSESTANCE`、`SC_STOMACHACHE` 的六項能力值；`SC_BLIND` 的命中和迴避 −25 %；`SC_FREEZING` 的 DEF；`SC_BURNING`、`SC_SKA` 的 MDEF；`SC_WATKFOOD`、`SC_SUNSTANCE` 的 ATK；偽裝中的暴擊加倍；`SC_FREEZING`、`SC__LAZINESS`、`SC_HOVERING`、`SC_PARALYSE`、`SC_RUSHWINDMILL`、`SC_EMERGENCY_MOVE`、跳舞等的移動速度；`SC_INCASPDRATE`、`SC_STAR_COMFORT`、`SC_STARSTANCE` 的攻速；`SC_INCMHP`、`SC_INCMSP`、`SC_ANGELUS`、`SC_MARIONETTE`、`SC_LUNARSTANCE` 的最大 HP、SP；`BA_MUSICALLESSON`、`DC_DANCINGLESSON` 每級 1 % 的最大 SP；賢者四種屬性附魔加的同屬性魔法傷害；`SC_FORTUNE` 的暴擊傷害 | `Status/StatusChangeCalc.cs`、`Status/StatusCalcPort.cs`、`Skills/ThirdJobExtras.cs` |
| **狀態開始時的值和每次觸發**（同日）：`SC_DPOISON`（`ASC_EDP` 打中時附加）的定時器沒有啟動，以前只有圖示，現在一中就扣 10～15 % HP，之後每秒再扣；`SC_CRITICALWOUND` 不會減少治癒量；`SC_ARMORCHANGE` 沒乘等級；`SC_REGENERATION`、`SC_BURNT`、`SC_STOMACHACHE`、`SC_TEARGAS_SOB` 沒有觸發；`SC_SOULCURSE`、`SC_BURNT`、`SC_WIDEWEB` 沒有加重暗、火屬性傷害；石化、冰凍、暈眩、睡眠以前會同時存在，現在新的會蓋掉舊的（`status.cpp:10667-10675`） | `Status/StatusChange.cs`、`Skills/NpcStatusSkills.cs` |
| **技能倍率**（同日）：同樣拿 rAthena 的 `calculateSkillRatio` 來比 2,300 多種情況。`MO_COMBOFINISH`（`SC_GT_ENERGYGAIN` 時 1.5 倍）、`GC_COUNTERSLASH`（職業等級只算三轉的）、`RK_HUNDREDSPEAR`、`SC_FATALMENACE`、`SO_CLOUD_KILL`、`SO_PSYCHIC_WAVE` 的狀態加成補上；`AG_DESTRUCTIVE_HURRICANE_CLIMAX` 不再多乘一次等級；元素站在自己屬性的紋章上 +20 %、三級紋章的魔法 +25 %、`SC_PYREXIA` 的普攻 +15 %、影狼和朧集滿十顆符咒時對被剋屬性 +30 % | 各職業的 `Skills/*.cs`、`Battle/WeaponAttack.cs`、`Battle/MagicAttack.cs` |
| **技能和魔物的零散規則**（同日）：用技能時解除偽裝、`SC_CLOAKINGEXCEED`、`SC_NEWMOON`（`unit.cpp:2542-2559`），以前刺客偽裝後可以一直放技能而不現身；`SC_NEWMOON` 普攻七下後解除；阿修羅霸凰拳落空一樣耗光 SP 和氣彈（`skill.cpp:5189-5222`）；`SC_VIOLENTGALE` 時火牆多站一半時間；`SC_MAGNETICFIELD` 裡放不了 `SC_MANHOLE`、`SC_DIMENSIONDOOR`；跆拳的奇蹟和 `SC_DORAM_SVSP` 的反擊；失明的魔物只看得到隔壁一格（`mob.cpp:1894-1897`）；中了 `SC_WINKCHARM` 不會打施放者 | `Skills/UnitSkill.cs` 的 `ShowOnCast`、`Skills/MonkSkills.cs`、`Skills/SkillUnits.cs`、`Skills/SkillAttack.cs`、`Units/MobAi.cs` |
| **地圖旗標管的經驗值、掉落和死亡懲罰**（同日）：`nopenalty` 的 326 張地圖（城鎮、轉職考場、攻城城堡等）死掉不扣經驗值，寵物也不掉親密度（`pc.cpp:9841`、`10002`、`10052`），以前在轉職考場死掉照樣扣；`noexp`、`nobaseexp`、`nojobexp`、`bexp`、`jexp`、`nomobloot`、`nomvploot` 和 PvP 地圖的 `pvp_exp`（`mob.cpp:3079-3178`、`3251`、`3445`、`3468`）；偷竊對召喚出來的魔物、寶箱和 `nomobloot` 地圖一律失敗（`pc.cpp:6832-6836`） | `Status/Experience.cs`、`Items/MobRewards.cs`、`Units/PetPort.cs`、`Skills/ThiefSkills.cs` |
| **道具腳本少的八個指令**（同日）：`getitempos`（十件飾品和 Dragon_Zilant_Card 靠它分左右手，少了指令，整段腳本就停在那裡，加成也沒了）、`geteleminfo`（Elemental_Spirits、兩本 Dimension 法書）、`getitembound`、`mercenary_heal`、`mercenary_sc_start`（傭兵藥水）、`addhomintimacy`、`guildgetexp`、`cooking`（料理組）。拿 `script.cpp` 的 671 個指令跟 `scripts_main.conf` 載入的 835 個 NPC 檔、`db/re` 的道具腳本比對，現在用得到的都有。傭兵也能被治癒技能和藥水補血了，以前 `status_heal` 遇到傭兵什麼都不做 | `RoServer.Scripting/Commands/`、`Skills/NoviceSkills.cs` 的 `SkillHelpers.Heal` |
| **NPC 收道具的順序**（同日）：`delitem` 先收沒穿、沒精煉、沒插卡的那一件，不夠才輪到其他的（`script.cpp:8415-8565`）。以前從最前面的格子開始收，交任務可能把手上的武器交出去；`countitem` 也不再把租用道具算進去（`script.cpp:7147-7155`） | `Items/InventoryOps.cs` 的 `TakeOrder`、`Api/InventoryApiService.cs` |
| **枯樹枝和各種召喚盒**（同日）：`monster`、`areamonster` 的負數編號從 `mob_summon.yml` 抽一隻（`mob.cpp:691`），召出來的魔物一分鐘內會主動攻擊（`mob.cpp:720-723`）。以前 Dead Branch、Bloody Branch、Poring Box、Red Pouch 用掉就沒了，什麼都不會出現 | `Api/MonsterApiService.cs`、`Commands/Monster.cs` |
| **對植物用魔法和陷阱**（同日）：每一擊固定 1 點傷害（`is_infinite_defense`，`battle.cpp:2890-2915`、`5869`、`6656`）。以前單體魔法直接回「不能用這個技能」，範圍魔法、陷阱和獵鷹則照常打出全額傷害；rAthena 沒有這個拒絕，是 ro_server 早期自己加的 | `Battle/WeaponAttack.cs` 的 `IsInfiniteDefense`、`Battle/MagicAttack.cs`、`Battle/MiscAttack.cs`、`Skills/UnitSkill.cs` |
| **信件寄出的物品**（同日，zhclient 看到的）：寄出後要送刪除物品的封包（`mail.cpp:71-76`，PACKETVER 20150513 起），以前沒送，寄件人的背包畫面會留著那件物品到下次登入 | `Items/Mail.cs` |
| **進度條只會被攻擊打斷**（同日）：中毒、出血這類沒有攻擊者的扣血不會中斷 NPC 的進度條（`pc.cpp:9689-9698`），以前會 | `Battle/Combat.cs` 的 `StatusDamage` |
| **走路途中要求的技能和普攻**（同日，thief 看到的）：走到有人站的格子時會再走到旁邊的空格，要求要留到下一步（`unit.cpp:770-776`），以前直接丟掉，也沒有回應。被打停下來時同樣要留著（1724-1729、723-736）。被擊退就忘掉（1318-1319） | `World/MapInstance.cs` 的 `Step`、`StopWalking`，`Skills/Knockback.cs` |
| **撿東西的魔物東西被撿走**（同日）：魔物再走 0.5～1.5 格才停，並送一次縮短後的走路封包，起點精確到十六分之一格（`unit_stop_walking_soon`，`unit.cpp:1636-1687`、`mob.cpp:1642-1644`）。以前當場停下又不通知，畫面上牠會走到道具那格，玩家對著畫面上的位置出手就沒有反應 | `World/MapInstance.cs` 的 `StopWalkingSoon`，`Units/MobAi.cs` 的 `UnlockTarget` |
| **被圍攻的人數算錯**（同日，thief 量到的）：魔物追的人換地圖、用蒼蠅翅膀、死亡復活，或魔物被捕捉、隨副本消失後，人數不會減回來，要重新登入才歸零。實測 `thiac` 背著一群魔物走過 `man_fild01` 之後，352 下普攻中了約 330 下，照規則大約只該中 41 下（命中 91～96%，應該是 8～23%），換算起來至少多算了三個人；重新登入後是 0～10%。離開地圖時，自己的目標和記住的要求也一起清掉（`unit.cpp:3601-3607`） | `World/MapInstance.cs` 的 `TargetedCount`、`Remove`，`Battle/Combat.cs` 的 `SetTarget` |
| **`percentheal` 看狀態**（同日）：放完阿修羅霸凰拳不回 SP，無法回復狀態下完全不補，咬傷時不回 HP（`script.cpp:6062-6093`）；天地樹果實和治療 NPC 都走這條 | `Items/ItemUsePort.cs` `ScriptPercentHeal` |
| **`strcharinfo(1)` 會回隊伍名稱**（同日）：以前一律是空字串（`script.cpp:9200-9206`） | `Commands/Strcharinfo.cs` |
| **生命體自然回復**（同日）：HP 每 2 秒、SP 每 4 秒，走路時不回，`HAMI_SKIN` 和 `HLIF_BRAIN` 有加成（`status.cpp:5276-5355`、`15552-15607`）。以前生命體的 HP、SP 不會自己回來 | `Units/HomunculusPort.cs` 的 `NaturalHeal` |
| **處理太久的封包會記錄**（同日，ro_server 自己的）：一個封包超過 10 秒沒處理完，主控台寫出封包名稱、秒數和角色 | `RoServer.Modules.Network/SlowHandler.cs` |
| Bootstrap 拆小：網路層移到 `RoServer.Modules.Network`，`Bootstrap` 從 4,932 行降到 1,408 行，封包處理與送出順序不變（從 §7.3 移出） | `d9cd809`（handoff〈2026-12-18 boot52〉） |
| `clif.cpp` 剩下的 8 處 `pc_cant_act`／`pc_cant_act2`：交易請求、手推車放取、技能 4 處、全部卸下（連同 `CZ_REQ_TAKEOFF_EQUIP_ALL` 封包） | `28858e5`、`a49147f`（handoff〈2026-12-18 rules47a〉） |
| client 右鍵禁言 `CZ_REQ_GIVE_MANNER_POINT` | `28858e5`、`a49147f` |
| `status_disabled.txt`（依地圖禁用特定狀態） | `adc447c`；zone 位元的差異記在 §7.2 |
| 跟著施放者移動的技能組：`SC_WARM`、`SC_BANDING`、`SC_NEUTRALBARRIER_MASTER`、`SC_STEALTHFIELD_MASTER`（`SC_DANCING` 在 Renewal 只有合奏，合奏不會動） | `bc421b0`（handoff〈2026-12-18 rules47b〉） |
| `idle_no_share` 分經驗的差異：ro_server 跟 rAthena 的程式一致，差異推論來自測試用 rAthena 容器的系統時鐘。使用者 2026-12-18 決定維持現狀 | 不用改（handoff〈2026-12-18 rules47b〉） |
| Shadow Form 在 `map_moveblock` 的距離檢查：施放者或目標移動後相距超過 10 格就結束（`map.cpp:573-580`、598-603） | `5431d14`；跨地圖的差異記在 §7.2 |
| GM 權限照 `groups.yml` 的指令名稱判斷：`@loadnpc`／`@reloadnpcfile`／`@unloadnpcfile` 不再只給 GM 99（Script Manager 群組可以 `@loadnpc`，`atcommand.cpp:5354-5375`、12086-12089）；`#` 指令查 `CharCommands`；登入時沒有 `@hide` 的群組會解除隱身（`pc.cpp:2180-2182`）；有 `@trade` 的群組不受交易距離限制（`trade.cpp:79-84`、142-149，同地圖）；密語的管理員旗標看群組等級（`clif.cpp:7011-7018`）；拿掉 `Player.IsGm`（`group_id >= 10`）。聊天框的逐指令名單從 `f123f7d` 起就有 | `c10631c`（handoff〈2026-12-18 perm48〉） |
| `@blvl`、`@jlvl`、`@guildlvup` 的訊息照 rAthena 在指令中途送（`atcommand.cpp:1697`、1719、1768、1782、3191-3193），Game API 0.48 | `b422e2c` |
| 生命體、傭兵的閒置時間（`idletime_hom`／`idletime_mer`、`hom_idle_no_share`／`mer_idle_no_share`，預設關）、`checkidlehom`／`checkidlemer`，生命體單獨打死魔物時閒置主人沒有經驗（`mob.cpp:3066`、3177-3178） | `6a1a15a` |
| `dynamic_mobs`：地圖上有玩家時才有刷怪點的魔物。第一個玩家進地圖（`clif_parse_LoadEndAck`，`clif.cpp:10804-10805`）補齊每條刷怪線少的魔物；最後一個玩家離開（`unit.cpp:3716-3717`）後 `mob_remove_delay`（`conf/battle/monster.conf:260`，300 秒）移除一次性魔物、等重生、MVP 以外的魔物（`map.cpp:2990-3096`）；`@reloadnpcfile` 的新刷怪線只在有玩家的地圖馬上生（`npc.cpp:5391-5400`）。屬於遊戲規則，照 rAthena 預設值 | `685d8bc`（handoff〈2026-12-18 perf48〉） |
| 每個 tick 會走到的整張地圖掃描：魔物技能的 `battle_getenemy`、`mob_getfriendhprate` 改走範圍，`mob_countslave`、生命體召喚計數只走魔物區塊，`CleanSpotted` 改查每張地圖記著的角色編號，技能單元移動、成就分享、`npc_isnear` 改走範圍；結果和順序不變。200 bot 兩輪交錯：p95 看不出差別（0.82／0.77 對 0.92／0.73 ms），p99 3.86／3.76 → 2.38／2.71 ms；500 bot 通過（負載 p95／p99 1.78／5.82 ms） | `9e7edb3`（handoff〈2026-12-18 perf48〉） |
| 跨 actor `Ask` 的靜態清查：Architecture 測試 `CrossActorWaitRules` 找出所有會等 actor 回答、又沒先檢查能不能等的地方；腳本在別張地圖的 actor 上 `monster`、`mapannounce`／`areaannounce`／`announce` 地圖範圍、`mapwarp` 改成排到那張地圖，`GameWorld.RemoveNpc` 和外掛關對話框也一樣。其餘每一處寫了不會在別張地圖 actor 上等的理由 | `530fca3`（handoff〈2026-12-18 perf48〉） |
| 還沒上實機比的：第 204 項、opt1 的 CantAct2、收購的 NOROOM、`063e169` 換武器、技能單元觸發次數與傷害並排、`family` 雙人驗收。第 204 項、`CantAct2`、NOROOM、換武器都在實機第 47 批比過；換武器多修一處（第 214 項）。觸發次數與傷害、`family` 早在第 19、18 批比過，§7.3 那一列是舊的 | `7453164`（acceptance〈第 47 批〉） |
| 全部測試在第 46 批之後偶爾失敗：原因是測試和 bot 工具自己的時序（bot 換圖前就標成 InGame；CombatTests 選到被牆擋住或在傳點範圍內的格子），第 46 批之前的版本也會失敗，伺服器程式不用改 | `0e7f5aa`、`9b0061d`（handoff〈2026-12-18 flaky〉） |
| 技能單元被擊退或整組移動後，新格子上的角色馬上跑 `skill_unit_onplace`（`skill.cpp:12651`、12747-12748）。會移動的單元（沒有 `UF_NOKNOCKBACK` 的陷阱、Wall of Thorn、`SS_SHINKIROU`）在 `skill_unit_onplace` 的 switch 裡都沒有分支，實際有差的只有前面的共用檢查：站在 Land Protector 格上、被 Vacuum Extreme 抓住的目標馬上解除（`skill.cpp:6395-6396`）。陷阱本身照樣等下一次單位計時器才觸發，兩邊一樣 | `3939097`（handoff〈2026-12-18 unit48〉） |
| 合奏單元被擊退：不移動，但 `unit_blown` 先送的 `ZC_SKILL_DISAPPEAR`（給視野邊緣的玩家）和舊位置的 `ZC_HIGHJUMP`、`ZC_STOPMOVE` 照送，回傳格數（`unit.cpp:1325-1356`、`skill.cpp:12641-12642`）。Renewal 只有 `CG_MOONLIT` 是合奏單元，而 `battle_check_target` 不讓任何技能打到它（`battle.cpp:7988-7989`），實際玩不到（推論） | `3939097` |
| `EnterSequence.LoadEnd` 開頭不出聲的重算：rAthena 在這裡不算，只在換圖那段先算 FLEE、再 `status_calc_pc`（`clif.cpp:11049-11054`、11091）。ro_server 的狀態計算只有 FLEE 跟地圖有關（`itemdb_isNoEquip` 沒做；用 `strcharinfo(3)` 的道具 2798、15976 只加封包看不到的加成），FLEE 已照 rAthena 的位置送，所以看不出差別。加測試固定「開頭的重算只會改到 FLEE」，之後加了跟地圖有關的規則，這些測試會失敗，到時拿掉開頭的重算 | 不用改，測試 `5943c6d` |
| `@autoloot`、`@alootid`（`@autolootitem`）、`@aloottype`（`@autoloottype`）和撿取規則：`mob_item_drop` 交給拾取順位第一的人、`autoloot_adjust`、`item_auto_get`、生命體擊殺看 `homunculus_autoloot`；`@alootid` 的物品連結照 `create_item_link`（從 §7.3 移出） | `8886e5a`、`5f9cab0`（handoff〈2026-12-18 gm48〉） |
| `idle_no_autoloot`（`mob.cpp:2592-2594`） | `8886e5a` |
| `@disguise`、`@undisguise`：別人看到偽裝的外觀，自己看到隱形的本體加上負 id 的分身；`@mount` 偽裝中回 msg 212。還沒做的 `-id` 封包位置列在 `Core/Units/Disguise.cs` 檔頭（從 §7.3 移出） | `b054d10`、`6ad8333`、`5f9cab0` |
| `@refineui`、`@stylist`（從 §7.3 移出） | `6ad8333`、`5f9cab0` |
| `@reloadbarterdb`：卸下交換商店 NPC、重讀 `npc/barters.yml`、重建 NPC 並從 `barter` 表讀回庫存（從 §7.3 移出） | `6ad8333`、`5f9cab0` |
| `src/` 換成時鐘抽象：遊戲規則讀的 `time(nullptr)`／`localtime` 改讀 `GameWorld.WallClock`（`TimeProvider`），腳本讀 `IScriptHost.Clock`；Architecture 測試 `WallClockRules` 擋住清單外新的直接讀取（從 §7.3 移出） | `f2f518d`（handoff〈2026-12-18 cov49〉） |
| Commands 分支覆蓋率：59.3% → 87.8%（只算逐指令測試是 71.8%，其餘來自掃描全部指令的 `CommandSweepTests`；從 §7.3 移出）。補測試時找到兩個跟 rAthena 不同的地方，已修：`sprintf` 的 `#` 旗標在 `%.0e`、`%g` 要留小數點（C99 7.19.6.1）；`specialeffect`／`specialeffect2`／`removespecialeffect` 的 `SELF` 是 `send_target` 的 24（`clif.hpp:80-112`），原本對到 22（`DUEL`），送給整個範圍 | `423a163`、`97f1f8e`、`4951d57`、`e208b06` |
| `@monstersmall`／`@monsterbig`：清查時發現早就做好了（`SZ_MEDIUM`／`SZ_BIG`，`atcommand.cpp:2380-2387`），測試在 `GmStage2Tests`、`GmGroupCommandTests`（從 §7.3 移出） | `f123f7d`、`3e618d6` |
| 別人走進視野時的狀態圖示（`sc_display`）：玩家和 NPC 照開始的順序記下 `DisplayPc`／`DisplayNpc` 的狀態（`status.cpp:9981-10090`、13090-13107），`clif_spawn` 送給周圍（`clif.cpp:1725`、1747）、`clif_getareachar_unit` 送給看到的人（5082、5105），`ZC_EFST_SET_ENTER` 帶剩下的時間。手推車也算；`DisplayNpc` 的狀態開始時不送圖示（13183 的運算子優先順序）。`@refresh` 自己的那份（`clif.cpp:9897`）還沒做，因為沒有 `@refresh`（從 §7.3 移出） | `bdf882b`（handoff〈2026-12-18 view49〉） |
| `@mount` 的龍、座狼、魔導機甲訊息在選項改變前送給對象自己（`atcommand.cpp:5023-5067`），大嘴鳥照舊在後面；`@mount2` 的兩行在狀態開始或結束前送（10132-10138），Game API 0.50（從 §7.3 移出） | `6e5c49d` |
| 第 217 項的後續：每次 `status_calc_pc` 都重建技能樹（`status.cpp:3767-3769`），樹變了就逐一刪掉失去的技能再送整份清單（4968-4983）。騎士領主 Job 50 的 `LK_BERSERK`、Summoner Base 100 的技能跟著等級出現或消失，不用等轉職或重新登入 | `0773f32` |
| `@commands`／`@charcommands`：照 `atcommand_db` 的走訪順序（`db_istring_hash` 除以 283 的餘數分組，同組內照名稱）列出群組能用的指令，每行 70 個字元，後面接 `bindatcmd` 的指令（照綁定順序：新的接在最後、重新綁定留在原位）（`atcommand.cpp:10032-10128`，Game API 0.51 `Admin.CommandList`）（從 §7.3 移出） | `74baf77`（handoff〈2026-12-18 gm49〉） |
| GM 用 client 內建指令送的封包：右鍵 `/kick`（`CZ_DISCONNECT_CHARACTER`）對玩家跑 `@kick`、對魔物在有 `@killmonster` 時由 GM 打死、對 NPC 在有 `@unloadnpc` 時卸下，找不到對象回 `ZC_ACK_DISCONNECT_CHARACTER` 0（`clif.cpp:14775-14830`）；`/item`、`/monster`（`CZ_ITEM_CREATE`）照 `money`、物品名稱、魔物的順序轉成 `@zeny`、`@item`／`@item2`、`@monster`（14925-14998）；物品資料庫補讀 `Flags.UniqueId`（從 §7.3 移出；`/macrochecker` 留在 §7.3） | `4274382` |
| 腳本 `atcommand "@blvl ..."` 有附掛玩家時，中途的訊息也照 rAthena 送給那個玩家（`atcommand_sub` 用附掛玩家的 `sd`，`script.cpp:15739-15744`）；沒有附掛玩家時 rAthena 用 `dummy_sd`，`fd` 是 0，什麼都不送，ro_server 也一樣（從 §7.3 移出） | `6474d1d` |
| 偽裝分身的封包：詠唱、技能傷害、無傷害技能、地面技能效果、換外觀、`clif_changeoption2`、特效、擊退／滑行／`snap`、復活、`clif_fixpos`、`clif_pvpset` 跳過偽裝的人、被打時停下（`status.cpp:1674-1676`）、轉職先解除偽裝（`pc.cpp:10993-10996`），腳本 `transform` 偽裝中回 msg 729。還沒做的列在 `Core/Units/Disguise.cs` 檔頭（gm48 留下的） | `7e9112e` |
| `@hide` 改走 `clif_changeoption`（偽裝中連同分身），現身時照 `clif_insight` 把附近的單位送給自己；msg 10／11 在封包之前送（`atcommand.cpp:1127-1163`，Game API 0.51）；過時的檔頭說明一併修正（gm48 留下的） | `56e914c` |
| `@disguiseall`、`@undisguiseall`、`@disguiseguild`（騎乘中的人跳過）、`@undisguiseguild`（`atcommand.cpp:5778-5925`），腳本指令 `disguise`／`undisguise`（`script.cpp:15113-15153`），Game API 0.51 `Unit.SetDisguise`（gm48 留下的） | `74baf77` |
| 特殊物品的全服廣播（`ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN`，`Flags.DropAnnounce`）：自動撿取、MVP 物品、撿起魔物掉的物品時送，隊伍拾取設定成平分時前後兩種不送，`broadcast_hide_name` 把名字最後幾個字換成 `*`（`mob.cpp:2602-2606`、3525-3526，`pc.cpp:6260-6264`，`clif.cpp:21340-21416`）（gm48 留下的） | `66df3f1` |
| 沒有獎勵的魔物（type 3、玩家召喚的）身上偷來的物品也照拾取順位跑 `mob_item_drop`：會被自動撿取，掉在地上時照前三名設定拾取權（`mob.cpp:3233-3249`、3431-3435）；`MobSkills.DropLoot` 改成 `MobRewards.DropLooted`（gm48 留下的） | `66df3f1` |
| 腳本 `clone` 放到別張地圖時改成排到那張地圖，不再等它回答；從 `CrossActorWaitRules` 的 Reviewed 清單拿掉（perf48 留下的） | `0bb644a` |
| 巨集偵測（驗證碼）：讀 `captcha_db.yml`（`pc.cpp:15976-16131`），檢查中擋住玩家所有動作，也不會被當成敵人攻擊（`PCBLOCK_ALL \| PCBLOCK_IMMUNE`，`pc.cpp:15966`），作答次數、逾時、斷線都算失敗，失敗照 `macro_detection_punishment` 封鎖帳號、限時停權（`chrif_req_login_operation`，檢舉人收到 msg 424／425，對象收到 msg 416／423 並被踢下線）或關進監獄（`SC_JAILED`，`pc_jail`，`pc.cpp:15671-15701`），答對跑獎勵腳本；計時器跟著玩家換圖。client 的上傳、預覽、範圍選人、對玩家檢舉、`/macrochecker`（`clif.cpp:25126-25638`）、`@macrochecker`（`atcommand.cpp:11414-11483`）、腳本 `macro_detector`，Game API 0.52。順便補上走路時檢查 `PCBLOCK_MOVE`（`unit.cpp:1819`），原本 `setpcblock` 擋不住走路（從 §7.3 移出） | `dc40759`、`19b0949`、`d895350` |
| 腳本用 `charcommand "#blvl <名字> ..."` 時，中途的訊息照 rAthena 送給附掛的玩家：`is_atcommand` 呼叫 `info->func(fd, ssd, ...)`，`clif_displaymessage(fd, ...)` 的 `fd` 是執行指令的人（`script.cpp:15730-15744`）。不是 bug，跟 GM 在聊天框打 `#` 指令的行為一致（從 §7.3 移出） | `d614096` |
| 偽裝分身補上 `clif_skill_scale`（`ZC_SKILL_SCALE`，`INF2_SHOWSCALE` 技能詠唱時送）和 `clif_specialeffect_value`（`ZC_NOTIFY_EFFECT3`，`SC_DAMAGE_HEAL` 把傷害轉成治療時送）；`clif_skill_damage2` 在 rAthena 整段被註解掉，不用做（gm49 留下的） | `13699fe` |
| `@hide` 在 PvP 地圖隱身時停掉排名計時器，現身時 200 ms 後重新排名（`atcommand.cpp:1137-1159`）；`users_pvp` 本來就不算隱身的人，不用另外記（gm49 留下的） | `0da796b` |
| `pc_setoption` 的 Star Gladiator 飛行外觀：`OPTION_FLYING` 開時送 `JOB_STAR_GLADIATOR2`，關掉時送回原本職業（騎乘中送騎乘外觀），偽裝中不送（`pc.cpp:11231-11252`）（gm49 留下的） | `056be81` |
| 特殊物品廣播的 NPC 種類（`ITEMOBTAIN_TYPE_NPC`）：rAthena 沒有任何地方用這個種類呼叫，不用做（gm49 留下的） | 不用改 |
| `@trade` 群組跨地圖交易：兩邊各自在自己的地圖 actor 上做，用訊息交握；成交時對方先改、封包先扣住，發起方的 actor 決定並把兩個人寫進同一筆交易，失敗或中途離開就把對方的改動退回（`trade.cpp:79-84`、142-149、597-686，`unit.cpp:3641-3642`）；沒有指令的玩家對別張地圖的人改回 `TRADE_ACK_TOOFAR`；`@trade <名字>`（`atcommand.cpp:7755-7775`，Game API 0.53 `Admin.Trade`）（從 §7.3 移出） | `9b3fee2`、`a85f411`（handoff〈2026-12-18 trade50〉） |
| `@refresh`、`@refreshall`（`clif_refresh`，`clif.cpp:9839-9918`；`atcommand.cpp:7951-7969`）：照 rAthena 的順序重送換圖封包、物品欄、裝備切換清單、手推車、重量與能力值、自己的氣球類、生命體／傭兵／元素資訊、視野內所有單位（`clif_getareachar`，連別人的氣球）、天氣、坐下、死亡或方向、自己的狀態圖示清單（`clif.cpp:9897`），接著離開聊天室、取消交易、收掉收購攤、清掉寫到一半的信件，送 `ZC_NOTIFY_ACTORINIT` 和副本資訊，重新偽裝，最後重送開著的倉庫或公會倉庫。Game API 0.54 `Admin.Refresh`／`Admin.RefreshAll`。順便補上載入地圖時的 `clif_weather_check`（`clif.cpp:11147`），原本沒有（從 §7.3 移出） | `45ea2bb`（handoff〈2026-12-18 tail51〉） |
| 腳本 `changebase`：新增跟職業分開的外觀職業（`sd->vd.look[LOOK_BASE]`，`Player.ViewClass`），閒置與出現封包改用它；登入、轉職、解除偽裝、`@hide` 現身、飛行外觀結束時照 `status_set_viewdata` 改回職業，騎乘中換成騎乘外觀（`status.cpp:9379-9460`；`intif.cpp:3499`、`pc.cpp:3077`、10998、11241、`atcommand.cpp:1131-1135`）。魔物或 NPC 編號照抄那個編號的外觀，物件種類仍是玩家。Game API 0.54 `Unit.ChangeBase`（從 §7.3 移出） | `563633c`（handoff〈2026-12-18 tail51〉） |
| 物品群組 `Announced` 的全服廣播（`ITEMOBTAIN_TYPE_BOXITEM`，`itemdb.cpp:3106-3109`、`clif.cpp:21365-21386`）：`gen_packets.py` 支援 `layout_of`（同一個號碼的另一種欄位排法，有自己的編解碼和向量，但號碼表仍對到第一種），新增 `ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN_ITEM`（`0x07fd`，44 bytes），開箱拿到 `Announced` 的物品時送給全服（從 §7.3 移出） | `552cd2d`、`fc83a8e`（handoff〈2026-12-18 tail51〉） |
| GM 指令紀錄（`log_atcommand`，`log.cpp:341-375`）：讀 `conf/log_athena.conf` 的 `log_commands` 和 `groups.yml` 的 `LogCommands`，寫進新表 `atcommandlog`（migration `0021`）。聊天框成功的 `@`／`#` 指令、腳本 `atcommand`／`charcommand`（沒附掛玩家時用 `dummy_sd`）、右鍵 `/kick` 魔物（`clif.cpp:14809-14811`）都會寫（從 §7.3 移出） | `2e45e31`（handoff〈2026-12-18 tail51〉） |

| `@jail`、`@unjail`（`@discharge`）、`@jailfor`、`@jailtime`（`atcommand.cpp:5554-5722`）：參數、群組等級檢查（msg 81）、訊息（msg 117-121、400、402、702、1134-1142）、`solve_time`／`split_time`、「Release date is:」照 rAthena；跟巨集偵測共用 `Status/Jail.cs` 的 `pc_jail`。rAthena 沒有 `@charjailtime`，看別人的刑期用 charcommand `#jailtime <名字>`。Game API 0.56 `Admin.Jail`／`Admin.JailTime`（實機第 49 批 `mj` 的 `@unjail` 從 Unknown Command 補上） | handoff〈2026-12-19 jail55〉 |
| 裝備外觀照 rAthena 送（2026-12-19 look59，使用者回報「滿級發光、裝飾品、商城物品都沒畫出來」）：造型欄位蓋過一般頭飾和披風、一件佔兩格頭飾只畫在高的那格（`pc_set_costume_view`，`pc.cpp:15490-15563`），進圖時只送跟存檔不同的欄位（`clif.cpp:10773-10776`）；武器和盾牌送物品編號（`AliasName` 的 `view_id` 優先，`pc.cpp:623-700`、`itemdb.cpp:608-625`），不再截成 16 位元，角色存檔的 `weapon` 欄位存武器種類（`pc_calcweapontype`，`pc.cpp:1513-1560`）；`LOOK_SHOES`（`clif.cpp:4041-4054`）。腳本 `hateffect`、`has_hateffect`（`script.cpp:24753-24826`）和新封包 `ZC_EQUIPMENT_EFFECT`（`0x0a3b`），出現與進入視野時送清單（`clif.cpp:1760`、5138）。物品的 `EquipScript`／`UnEquipScript` 原本讀成不存在的 `OnEquip_Script`／`OnUnequip_Script`，從沒執行過；改正並照 `pc_equipitem`、`pc_unequipitem_sub` 和登入的 `SCO_FIRST` 執行（`pc.cpp:12253-12282`、12357-12382，`status.cpp:3918-3924`、4124-4128）。Game API 0.57 `Unit.HatEffect`／`Unit.HasHatEffect` | handoff〈2026-12-19 look59〉 |
---

## 相關文件

- [222-architecture.md](../../2-dev/22-server/222-architecture.md)
- [223-api-design.md](../../2-dev/22-server/223-api-design.md)
- [224-script-design.md](../../2-dev/22-server/224-script-design.md)
- [225-how-to-extend.md](../../2-dev/22-server/225-how-to-extend.md)
- [233-content-pipeline.md](../../2-dev/23-story/233-content-pipeline.md)
