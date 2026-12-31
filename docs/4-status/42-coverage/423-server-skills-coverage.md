# 423 ro_server 技能移植範圍

最後更新：2026-12-15（分支 `feature/ro-server/m0`，對照 rathena `1c33058`）。

這份是按職業列的總表：哪些技能已經搬到 C# server，哪些還沒有。細節以各職業檔案開頭的註解為準，那裡有每個技能對應的 rathena 行號。

- 程式位置：`ro_server/src/RoServer.Core/Skills/<職業>Skills.cs`
- 共用機制：`UnitSkill.cs`（施放流程、需求、施放取消）、`SkillUnits.cs`（地面技能）、`SkillAttack.cs`（傷害與追加效果）、`Battle/DeathRevive.cs`（Kaizel、Ultimate Sacrifice 死亡時復活，魔物另有 SC_REBIRTH）、`Battle/MagicReflect.cs`（Kaite、Maya 卡的 bMagicDamageReturn、Magic Mirror 反射魔法，Kaite 被近戰打時傷害 4 倍）
- 測試：`ro_server/tests/RoServer.Core.Tests/`，M6 補的項目在 `M6ExtraSkillTests.cs` 和 `AlchemistRogueSkillTests.cs`，三轉在 `RangerSkillTests.cs`、`ArchBishopSkillTests.cs`、`WarlockSkillTests.cs`、`MechanicSkillTests.cs`、`RoyalGuardSkillTests.cs`、`WarlockSpellbookTests.cs`、`RuneKnightSkillTests.cs`、`GuillotineCrossSkillTests.cs`、`ShadowChaserSkillTests.cs`、`TraitStatTests.cs`、`WindhawkSkillTests.cs`、`ApSystemTests.cs`、`DragonKnightSkillTests.cs`、`ArchMageSkillTests.cs`、`SorcererSkillTests.cs`、`GeneticSkillTests.cs`、`MinstrelSkillTests.cs`、`ElementalSkillTests.cs`、`InquisitorSkillTests.cs`、`ImperialGuardSkillTests.cs`、`TroubadourSkillTests.cs`、`AbyssChaserSkillTests.cs`、`ElementalMasterSkillTests.cs`、`ElementalMasterSpiritTests.cs`（四轉精靈的 EM_EL_* 技能）、`SummonedMobSkillTests.cs`（ABR 與 Bionic 魔物技能、召喚物對主人技能的加成）、`SageGapSkillTests.cs`（變身與捕捉）、`SkillDummyTests.cs`（skill_dummy2skill_id）、`CardinalSkillTests.cs`、`MeisterSkillTests.cs`、`BioloSkillTests.cs`、`HyperNoviceSkillTests.cs`、`SkyEmperorSkillTests.cs`、`SoulAsceticSkillTests.cs`、`ShadowCrossSkillTests.cs`、`DeathReviveAndReflectTests.cs`、`CrossCuttingSkillTests.cs`（下面「跨職業的共用規則」那幾項）、`NightWatchSkillTests.cs`、`ShinkiroSkillTests.cs`、`TaekwonFamilySkillTests.cs` 和 `TaekwonFamilyPassiveTests.cs`（跆拳道一系、Doram、Spirit Handler，後者測被動、靈魂連結、死亡計數、Feel 地圖索引和 Mission）；一轉與二轉補齊的技能在 `ClassicGapSkillTests.cs`，轉生二轉在 `LordKnightPaladinSkillTests.cs`、`TransChampionHpHwSkillTests.cs`、`SniperAssassinCrossStalkerSkillTests.cs`、`ProfessorWhitesmithCreatorSkillTests.cs`、`ClownThirdGapSkillTests.cs`、`GospelSkillMsgTests.cs`、`TransGapFollowupTests.cs`；技能的狀態需求（State）在 `SkillStateCheckTests.cs`；Gunslinger、Rebellion、Ninja、Kagerou／Oboro 和符咒在 `NinjaGunSkillTests.cs` 和 `NinjaGunC4Tests.cs`，Gunslinger 走封包施放的整合測試在 `RoServer.Integration.Tests/GunslingerWireTests.cs`。

## 一轉與初心者

| 職業 | 已移植（詳見檔頭） | 還沒有 |
| --- | --- | --- |
| Novice | NV_FIRSTAID、NV_TRICKDEAD、NV_HELPANGEL（範圍內的隊友每秒回 1000 HP） | — |
| Swordman | 已移植的技能列在檔頭；SM_AUTOBERSERK（開關式，HP 25% 以下掛 10 級 Provoke，回到 25% 以上就解除） | —（Provoke 的 Coma 判定在 2026-12-15 補上，見〈技能最後一批〉） |
| Mage | 箭系、Safety Wall、Stone Curse 等；MG_ENERGYCOAT（武器和魔法傷害依剩餘 SP 減免，每下扣 SP，被反彈回來的魔法也會減） | —（Spell Fist、Petrology 加成、Safety Wall 的格子重疊在 2026-12-15 補上，見〈一二轉收尾〉） |
| Archer | 已移植的技能列在檔頭；AC_MAKINGARROW（ZC_MAKINGARROW_LIST 列出身上能拆的材料，CZ_REQ_MAKINGARROW 選完就做箭，對照表在 `Data/CreateArrowDb.cs`）、AC_CHARGEARROW（倍率 +50，擊退距離照 skill_db） | —（箭矢消耗早就在 `Skills/Ammo.cs`；Arrow Shower 擊退方向與解除 Camouflage 在 2026-12-15 補上，見〈一二轉收尾〉） |
| Acolyte | 已移植的技能列在檔頭；AL_HOLYLIGHT（解除 SC_P_ALTER，倍率 +25） | —（heal_exp 見〈一二轉收尾〉，地圖 noteleport 與決鬥中的 Teleport 見〈技能最後一批〉）。怪物施放 Teleport 已補上（unit_warp，`Units/MobSkills.cs`） |
| Merchant | 已移植的技能列在檔頭；MC_CARTREVOLUTION（依手推車重量算倍率，往西擊退）、MC_CHANGECART（技能本身只放特效，換外觀走 CZ_REQ_CHANGECART）、MC_LOUD（RENEWAL 版給範圍內隊友 STR +4、BATK +30）、MC_CARTDECORATE（新增 ZC_SELECTCART 0x097f／CZ_SELECTCART 0x0980，可選 10～12 號外觀，rathena 也只送這三種） | —（2026-12-16 補上，見〈轉生二轉收尾〉） |
| Thief | 已移植的技能列在檔頭 | —（TF_DOUBLE 的普攻雙擊早就在 `WeaponAttack.cs` 的 multi attack，這一格是舊的） |

## 二轉

| 職業 | M6 新增 | 還沒有 |
| --- | --- | --- |
| Knight | KN_RIDING（騎乘：移速加 25、負重加 10000、長矛對中型體型修正）、KN_CAVALIERMASTERY（騎乘 ASPD 懲罰 50 - 10 × 等級）、騎乘時 KN_SPEARMASTERY 每級 +5、Brandish Spear 施放後鎖武器 | — |
| Crusader | CR_GRANDCROSS（29 格十字、每格打 3 次、自傷減半、鎖盾與定身）、NPC_GRANDDARKNESS、devotion_rdamage（被守護者反彈的傷害轉給十字軍）與 Reflect Shield 的守護繼承檢查 | —（被打時觸發的 autospell 走共用的 bAutoSpellWhenHit，Grand Cross 打到自己算武器攻擊；兩者在〈一二轉收尾〉查過。ML_DEVOTION 在〈傭兵技能〉一節） |
| Wizard | Ice Wall 與陷阱可以當目標（`SkillUnitBlocks.cs`）：普攻、範圍技能的 splash 和 TargetTrap 技能都打得到，只有玩家能削耐久；Fire Ball 這類技能不能直接瞄準陷阱 | —（元素選項加成與 noicewall 在〈一二轉收尾〉補上） |
| Hunter | 陷阱耐久用完後變成已觸發陷阱；陷阱可以被普攻和 TargetTrap 技能打 | —（之後才走進視野的玩家也會收到已放好的技能單位，2026-12-16 補上，見〈轉生二轉收尾〉） |
| Sage | SA_CASTCANCEL（取消施放並扣回部分 SP）、SA_FREECAST（施放中可走，移速與 ASPD 修正）、SA_ABRACADABRA（讀 `db/abra_db.yml`）、可行的 Abracadabra 子效果（Coma、Grim Reaper、Gold Digger、Rejuvenation、Suicide、Leveling、Monster Chant、Gravity／Question）、SA_CREATECON（CZ_REQ_MAKINGARROW）、SA_ELEMENT* 四種屬性變更、Dispell 清除 bonus_script | —（Dispell 的歌曲範圍規則在 Renewal 不會執行，見〈轉生二轉收尾〉。SA_CLASSCHANGE、SA_MONOCELL、SA_TAMINGMONSTER 在 2026-12-15 補上） |
| Bard／Dancer | SC_NIBELUNGEN 隨機效果（HIT、FLEE、HP／SP 上限、ASPD、全屬性、ATK／MATK 倍率、SP 消耗、熟練度 ATK、Renewal 的 HP 或 SP 自然回復加倍）、SC_SIEGFRIED 屬性與狀態抗性、SC_RICHMANKIM 經驗加成、Loki's Veil 的 BCT_WOS（不影響施放者） | —（CG_ 技能見下面的「轉生二轉」Clown／Gypsy） |
| Alchemist | AM_BERSERKPITCHER（目標等級要達到藥水的裝備等級）、AM_CANNIBALIZE 和 AM_SPHEREMINE（召喚物的主人與跟班 AI、HP 公式、數量上限、經驗與掉落規則，見 `Units/MobSummons.cs`）、AM_TWILIGHT1～3（200 瓶白色藥水、200 瓶白色苗條藥水、酒精 100 加強酸瓶與火焰瓶各 50；第三招三種配方都能做、身上有 200 個空瓶才會開始；第二招隊伍裡要有上線的超級初學者，第三招要有跆拳少年） | —（Soul Link 加成見〈一二轉收尾〉；Marine Sphere 自爆走 mob_skill_db 的 `alchemist`／`skillused` 條件，`MobSkillDb.cs` 早就支援） |
| Rogue | RG_SNATCHER（普攻命中怪物時自動偷竊）、RG_TUNNELDRIVE（隱匿中可走，移速懲罰 120 - 6 × 等級）、RG_COMPULSION（NPC 商店折扣）、RG_GRAFFITI（ZC_GRAFFITI_ENTRY 顯示文字，同地圖只能有一個）、RG_CLEANER、RG_FLAGGRAFFITI（rathena 只有 skill_db 的一列：施放後只送地面效果，接著照「未知技能」結束，不送失敗訊息，skill.cpp:5420-5446，`RogueSkills.FlagGraffiti`） | —（Reproduce 的複製欄位在 Shadow Chaser 列；Plagiarism 不複製技能樹裡已經能學的技能，2026-12-16 補上） |
| Assassin | （M6 前已完成） | —（Soul Link 加成見〈一二轉收尾〉；Cloaking Exceed 是 Guillotine Cross 的技能，在三轉表；Venom Splasher 的 -1／-2 級封包在 2026-12-15 補上，見〈技能最後一批〉） |
| Monk | （M6 前已完成） | —（CH_ 連技見「轉生二轉」Champion） |
| Priest | （M6 前已完成） | —（Redemptio 與 Resurrection 的 pvp_point、GvG 規則在〈一二轉收尾〉補上；status_isimmune 在〈三轉細項收尾〉） |
| Blacksmith | （M6 前已完成）；BS_UNFAIRLYTRICK 讓 Mammonite 和 Cart Termination 的 Zeny 少扣 20%（RENEWAL） | —（2026-12-16 補上，見〈轉生二轉收尾〉） |

其他 M6 共用修改：

- 寶石需求現在也看 `bNoGemstone`。Hocus Pocus 和 HW_GANBANTEIN 只少扣一顆，最少仍要一顆（skill.cpp:9936-9949）。
- 隱匿狀態原本沒有擋移動，現在會擋；學了 RG_TUNNELDRIVE 的玩家例外（status.cpp:5628-5633）。
- 跆拳道的休息技能（TK_HPTIME、TK_SPTIME）：兩個學了休息技能的人坐在附近，就會開始坐著回 HP／SP，SL_KAINA 會再加 SP。計數和 Gangster's Paradise 共用 `skill_sit` 那段（`RogueSkills.SkillSit`）。
- 名聲排行（2026-12-14）：鐵匠、鍊金術師、跆拳道各一份前 10 名，照 rathena 的做法。程式在 `Social/FameLists.cs`（名單）、`Social/Fame.cs`（`pc_addfame` 和排行效果）、`Host/Network/FamePackets.cs`（封包）、`Host/Persistence/FameStore.cs`（讀 `char.fame`），測試在 `FameTests.cs`。
  - 點數存在 `char.fame`，0001 就有這個欄位，不用新的 migration。啟動時照 `char_read_fame_list` 讀名單；點數變動照 `chmapif_parse_updfamelist` 調整名次（點數變少時名次怎麼移，也跟 rathena 一樣）；轉職時照 `pc_jobchange` 重讀名單。ro_server 每 60 秒才批次存檔，所以重讀時會把這次執行中改過、可能還沒存的點數和職業蓋上去。
  - 點數來源：鍛造 3 級武器而且加了 3 樣材料（屬性石或星星角）得 `fame_forge`；連續做成 3、5、7、10 瓶濃縮藥水（含 Twilight Pharmacy）分別得 `fame_pharmacy_3／5／7／10`；自己鍛造的武器用 WS_WEAPONREFINE 或 `successrefitem` 精煉到 +10，依武器等級得 `fame_refine_lv1／2／3`；跆拳道 Mission 打滿 100 隻得 `fame_taekwon_mission`。點數只會因為負值的 `addfame` 變少，最低 0。rathena 沒有「擊倒排行者得名聲」的規則，也沒有「你是排行者」的訊息，所以這兩項沒有做。
  - 排行效果：排行鐵匠做的武器 ATK +10（星星角 3 顆時變 40 的規則原本就有）；排行鍊金術師做的藥水回復量 +50%，Rogue 靈魂連結時 HP 再加一倍；跆拳道排行者（Base 90 以上、技能點用完）整棵技能樹以最高等級暫時取得、不會存檔，HP／SP 上限 ×3，重置技能沒有作用，四種踢技連續踢時視窗不會關。rathena 的排行不影響鍛造和製藥的成功率。
  - 封包（PACKETVER 20260219）：`/blacksmith`、`/alchemist`、`/taekwon` 送 CZ_REQ_RANKING（0x097c），回 ZC_ACK_RANKING2（0x0af6，只有角色 ID 和點數）；client 再用 CZ_REQNAME_BYGID2（0x0369）問名字，回 ZC_ACK_REQNAME_BYGID2（0x0af7）。點數變動送 ZC_UPDATE_RANKING_POINT（0x097e）。
  - GM 指令和腳本（同一天補上）：`@addfame`（別名 `@famepoint`、`@famepoints`，訊息照 map_msg 1516～1518）在 `Host/Gm/GmCommands.Fame.cs`；腳本的 `addfame`、`getfame`、`getfamerank` 在 `Scripting/Commands/`。新增 Game API `Player.AddFame` 和 `Player.FameRank`（ApiVersion 升到 0.26），`getfame` 和 `readparam(bFame)` 都走 `Player.ReadParam` 的 SP_FAME（59）。`pc_setparam` 的 SP_FAME 沒有做：rathena 只把 SP_FAME 匯出成 `bFame` 常數，沒有匯出成參數變數，所以腳本寫不到這個值。測試：`GameApi:FameApiTests`、`Scripting:FameCommandTests`、`Integration:GmFameCommandTests`。
  - 沒做：`char_athena.conf` 的名單長度設定；`nick_db` 名字快取（不在線的角色每次都查資料庫）。
- 技能單位當目標的共用改動在 `Combat.cs`、`SkillAttack.cs`、`UnitSkill.cs`、`Knockback.cs`、`StatusChange.cs`，跟班怪物的 AI 在 `MobAi.cs`。
- skill_db 的 State 需求改由 `UnitSkill.StateFail` 統一判斷（skill_check_condition_castbegin，skill.cpp:9036-9150），失敗代碼照 rathena 送：沒帶鷹、沒帶狼、沒騎狼、沒騎乘回 USESKILL_FAIL_LEVEL（0），沒騎龍回 USESKILL_FAIL_DRAGON（25），沒推車回 USESKILL_FAIL_CART（57，原本送 0），沒召喚精靈回 USESKILL_FAIL_EL_SUMMON（79）。另外補上 RECOVER_WEIGHT_RATE、MOVE_ENABLE、WATER、PECO（只看有沒有騎 Peco，騎龍不算）和日月星宇宙四種姿態。MADO 還是留在 `MechanicSkills.CheckCastBegin`。Warg Strike 自己的檢查（要帶狼或騎狼，skill.cpp:8784-8789）也補上了。
- `pc_skillatk_bonus`／`pc_sub_skillatk_bonus` 接進三種傷害計算：物理（battle.cpp:5630-5639，加到 Status／Weapon／Equip／Mastery ATK）、魔法（6039、6118-6165，Arch Mage 的 Climax 加成也在這裡）、Misc（6644-6648）。以前道具的 bSkillAtk／bSubSkill 完全沒作用，現在會生效，同一招打出來的傷害可能跟以前不一樣。
- `battle_range_type`：GC_CROSSIMPACT 與 DK_SERVANT_W_PHANTOM 的施放距離雖然遠，傷害仍算近戰（BF_SHORT，battle.cpp:2699-2711）。Cross Impact 以前被算成遠程，現在改回近戰，近戰減傷和近戰加成也會跟著套用。
- `UnitSkill.UseId` 在 CheckCastBegin 之後多了 `SkillImpl.CheckUseTarget`（unit.cpp:2270-2320、2437-2446），目前用在 Servant Weapon 的記號檢查。

## 轉生二轉

各職業檔頭有每個技能對應的 rathena 行號。rathena `1c33058` 本身沒有實作的技能（只有 skill_db 條目）這裡也不做，表裡會註明。

| 職業 | 已移植 | 還沒有 |
| --- | --- | --- |
| Lord Knight | `LordKnightSkills.cs`：Aura Blade（每下加（3 + 等級）× 基本等級）、Parrying（20 + 3 × 等級 % 擋武器攻擊）、Concentration（ATK、HIT 提高，DEF 降低）、Tension Relax（坐下，HP 沒滿時自然回復 3 倍）、Berserk（補滿 HP、SP 歸零，Max HP +200%、倍率 +200，沒有 DEF／MDEF，FLEE 減半，ASPD 固定 15；結束時 HP 剩 100，之後一段時間不能自然回復）、Spiral Pierce（RENEWAL 依武器重量和體型算基礎傷害，附加 Ankle Snare）、Head Crush（對 BOSS 失敗，非惡魔、不死有 50% 出血）、Joint Beat（隨機部位破壞，打中脖子傷害加倍並出血）。Berserk 期間不帶旗標 1 的治療一律無效（status.cpp:1827-1832），道具、自然回復和百分比回復不受影響。ML_SPIRALPIERCE 的倍率和基礎傷害跟 LK 共用。LK_FURY 在 rathena 沒有實作 | —（Berserk 的換裝、聊天限制在 2026-12-15 補上，用道具的限制原本就有，見〈技能最後一批〉） |
| Paladin | `PaladinSkills.cs`：Gloria Domini（RENEWAL 魔法攻擊，解除 Kyrie）、Martyr's Reckoning（接下來 5 次普攻改打 9% Max HP，也扣自己 9%）、Gospel（33 格單位，施放者不能動也不能用其他技能，每 10 秒扣 HP／SP，對隊友 13 種、對敵人 10 種隨機效果，再放一次就關掉）、Shield Chain（RENEWAL 依盾牌重量和精煉算）。Gospel 給隊友的效果會送 ZC_SKILLMSG（0x0215）說明是哪一種；Max SP +100%（SC_INCMSPRATE）和全狀態免疫（SC_SCRESIST，抗性 10000）也有效果了 | —（2026-12-16 補上，見〈轉生二轉收尾〉） |
| High Wizard | `HighWizardSkills.cs`：Soul Drain（單體魔法打死目標時回 SP）、Magic Crasher（武器技能加一次 MATK、無屬性）、Mystical Amplification（RENEWAL 整段時間 MATK +5% × 等級）、Napalm Vulcan、Ganbantein（80% 清掉格子上的技能單位，失敗不扣寶石；位置特效只在成功時送）、Gravitation Field（RENEWAL 地面單位，傷害算施放者的魔法） | —（Soul Drain 讓坐著的施放者站起來在 2026-12-15 補上） |
| High Priest | `HighPriestSkills.cs`：Assumptio（玩家對魔物施放會失敗；DEF +50 × 等級、受到治療 +2% × 等級）、Basilica（RENEWAL 是自身狀態）、Meditatio（治療加成、Max SP +1% × 等級，SP 回復在 `Status/NaturalHeal.cs`）、Mana Recharge | — |
| Whitesmith | `WhitesmithSkills.cs`：Meltdown（每級 1% 打壞武器、0.7% 打壞防具，魔物也算）、Cart Boost（移速）、Weapon Refine（精煉清單與 Phracon／Emveretarcon／Oridecon 精煉，封包 0x0221～0x0223）、Cart Termination（依手推車重量算倍率，每級 5% 暈眩，有 Unfair Trick 時少扣 20% Zeny）、Maximum Power Thrust。順便補上通用的 bBreakWeaponRate／bBreakArmorRate。WS_CREATECOIN、WS_CREATENUGGET、WS_SYSTEMCREATE 在 rathena 沒有實作 | 道具紀錄（已接受的差異：沒有 log 資料表）。SC_WEAPONBREAKER 早就有；召喚物繼承破壞率在 rathena 不存在 |
| Sniper | `SniperSkills.cs`：True Sight（全能力 +5，CRI、HIT、ATK 提高）、Falcon Assault、Sharp Shooting（RENEWAL 打目標周圍，倍率 300 + 300 × 等級，CRI +300）、Wind Walk（範圍內隊友加 FLEE 與移速） | —（2026-12-16 補上，見〈轉生二轉收尾〉） |
| Assassin Cross | `AssassinCrossSkills.cs`：Advanced Katar Mastery、Enchant Deadly Poison（武器與裝備 ATK 依等級放大，普攻機率上致命毒，消耗一瓶毒藥瓶）、Soul Breaker（RENEWAL）、Meteor Assault（自身周圍，致盲／暈眩／出血）、Create Deadly Poison（成功率看 DEX、LUK，失敗扣 25% HP） | 道具在施放開始時檢查、結束時扣（已接受的差異：EDP 沒有詠唱，結果一樣）。ASC_CDP 的 0x10 已經有 |
| Stalker | `StalkerSkills.cs`：Chase Walk（開關式，隱身移動，每段時間扣 SP；有 Rogue 靈魂連結時移速再快 40，SC_CHASEWALK2 時間變 10 倍）、Reject Sword（擋短劍和劍類攻擊一半並反彈，3 次）、Preserve、Full Strip（武器、盾、鎧甲、頭盔一起卸；四件都有化學保護時送 ZC_SKILLMSG 0x28） | — |
| Champion | `ChampionSkills.cs`：Palm Strike（1 秒加攻擊動作後才打）、Tiger Fist 與 Chain Crush（接在 Combo Finish 之後，Chain Crush 會開 Asura 的連技視窗）、Zen（一次補 5 顆氣彈，Raising Dragon 時更多） | —（SL_MONK 的 2 SP 連技早就在 `SoulLinkerSkills.AdjustSp`） |
| Professor | `ProfessorSkills.cs`：Indulge（10% Max HP 換等級倍的 SP，SP 滿時不能用）、Soul Exhale（RENEWAL 跟玩家平分 SP；對魔物取 3% Max SP，每隻只能一次）、Soul Siphon（吸 SP，5 級打 2 × SP 傷害）、Mind Breaker、Memorize（5 次詠唱時間減半）、Blinding Mist（單位：致盲、減傷與遠程失誤）、Fiber Lock（最多 3 個蛛網，FLEE -50%，火屬性燒掉一個）、Double Casting（Bolt 系在攻擊動作後再打一次） | —（2026-12-16 補上，見〈轉生二轉收尾〉） |
| Clown／Gypsy | `ClownSkills.cs`：Arrow Vulcan、Sheltering Bliss（擊退，施放者與搭檔進入 SC_DANCING）、Marionette Control（把施放者一半的基本能力值給目標，離太遠就解除）、Wand of Hermode（RENEWAL 歌曲：自己、隊伍、同公會與同盟公會都會得到 SC_HERMODE，其他人身上的 RemoveOnHermode 狀態被清掉）、Tarot Card of Fate（14 張全做，The Lovers 也會把魔物傳到同地圖的隨機位置）、CG_SPECIALSINGER（解除合奏疲勞） | —（2026-12-16 補上，見〈轉生二轉收尾〉） |
| Creator | `CreatorSkills.cs`：Aid Condensed Potion（依等級用對應的藥水，7×7 內的隊友與公會成員一起回）、Full Chemical Protection、Acid Demonstration（RENEWAL 倍率，打玩家減半，每級 1% 打壞武器或防具）、Plant Cultivation（50% 在空格種出蘑菇或植物，5 分鐘後消失）。CR_ALCHEMY、CR_SYNTHESISPOTION 在 rathena 沒有實作 | 魔物丟 Slim Pitcher（已接受的差異：rathena 沒有魔物會用，道具腳本也要有玩家）。CLASS_BATTLEFIELD 已補上，SZ_SMALL 不用改 |

SL_* 的靈魂連結加成記在下面 Soul Linker 那列。

## 跨職業的共用規則（2026-12-12 補）

測試都在 `CrossCuttingSkillTests.cs`，Mechanic 的傳送測試改走新的流程。

- **離開地圖時結束的狀態**（`Status/StatusMapChange.cs`）：每次 `MapInstance.Remove` 都等於 rathena 的 unit_remove_map，會結束 status.yml 標了 RemoveOnChangeMap 的狀態，順序照 sc_type。非玩家另外結束 SC_CLOAKING、SC_CLOAKINGEXCEED；自己施放中的 Gospel、無限時間的 Provoke 也會結束（unit.cpp:3612-3627）。傳送、登出、重生、魔物死亡都走這裡。登出時先結束狀態再存檔，跟 rathena 的 map_quit 順序一樣，所以這些狀態不會存進資料庫。status_disabled.txt 那種依地圖關閉的狀態在 rules47a 補上（`Status/StatusDisabled.cs`）：換圖後 LoadEnd 結束新地圖不允許的狀態，這些狀態在該地圖也開不起來（status.cpp:10176-10177、15719-15741，clif.cpp:11089）。
- **skill_usave**（`Skills/SkillUsave.cs`）：從 Mechanic 搬出來改成共用。玩家在同一張地圖內傳送、而且還活著時，地面技能被上一條拆掉的那一刻會記下來，載入完成後在新位置放回去（skill.cpp:11952-11968、14079-14092）。名單照 rathena：十首 BA_／DC_ 歌曲加 NC_NEUTRALBARRIER、NC_STEALTHFIELD。不過 Renewal 的歌曲沒有地面單位（db/re/skill_db.yml 只有 IsSong、沒有 Unit，走 skill_castend_song），所以實際上只有 Mechanic 那兩種會被放回去。合奏與 CG_MOONLIT 靠 SC_DANCING（RemoveOnChangeMap）結束，不在名單裡，傳送後就沒了。死掉的玩家載入時不觸發，記錄留到下一次。
- **火屬性單位碰到荊棘牆**（`Skills/WallOfThornFire.cs`，skill.cpp:6774-6785）：Unit Flag 有 Skill 的地面單位每次計時都會找範圍內的技能單位，碰到 Wall of Thorn 時在牆的位置放 3 秒的 Fire Wall，牆和火都改成 UNT_USED_TRAPS、下一輪就消失。db/re 裡有 Skill 旗標的只有 GN_CRAZYWEED_ATK、GN_DEMONIC_FIRE、RL_FIRE_RAIN，其中只有 Demonic Fire 是火屬性。Fire Rain 是 Weapon 屬性（ELE_WEAPON），rathena 也不會讓它燒牆。這類單位對技能單位的傷害還沒做。
- **換裝限制 canequip_tick**：GS_DESPERADO、RL_FIREDANCE 施放後在技能時間內不能換裝（skill.cpp:5113-5116，`UnitSkill.SelfLock`）；CG_ARROWVULCAN 詠唱期間不能換裝，詠唱被打斷就解除（unit.cpp:2522-2527、3451-3456）。都用 `MinstrelSkills.SetCanEquipTick`，`InventoryOps.Equip` 原本就會檢查。
- **後來才看到的人也看得到氣彈類計數**（`Skills/SpiritCounters.cs`）：照 clif_spawn（clif.cpp:1706-1723）和 clif_getareachar_pc（4998-5009），進入地圖、別人進入地圖、走進視野這三種情況，都會補送 Millennium Shield、符咒、靈魂球（ZC_SOULENERGY）、Servant Weapon 和深淵球（後兩者跟氣彈一樣是 ZC_SPIRITS，客戶端顯示最後收到的那個，rathena 也一樣）。氣彈原本只在進入地圖時補送，現在走進視野也會送。
- **Handicap 狀態**：rathena 沒有替這些狀態寫專門的效果，CalcFlags 沒有對應的計算，實際作用只有 status.yml 的圖示、States 和 Flags。所以這裡補的是通用的 NoConsumeItem：身上有這個 State 的狀態時不能使用道具（sc.cant.consume，pc.cpp:6431；`ItemUse.CantConsume`），Frostbite、Swooning、Lightning Strike、Crystallization 都有，Hiding、Berserk、Deep Sleep、King's Grace 等也一起生效。RemoveOnDamaged 原本就會處理。NoConsumeItemCond（施放者自己的 SC_GRAVITATION、帶 MANNER_NOITEM 的 SC_NOCHAT）還沒做。
- **Elemental Veil**（`Skills/ElementalVeilHide.cs`）：精靈身上有 SC_ELEMENTAL_VEIL 時，不是 BOSS 也沒有 MD_DETECTOR 的單位看不到它（status.cpp:2336），也不能對它用技能（2271）。玩家沒有 MD_DETECTOR，所以玩家也一樣，包括主人。
- **魔物的復活**（`Battle/DeathRevive.cs`）：魔物身上有 Kaizel、Ultimate Sacrifice（GvG 地圖無效）或 SC_REBIRTH（val2 = 20 × 等級 % HP，只能一次）時，mob_dead 照樣發經驗和掉落，然後留在地圖上復活（status.cpp:1720-1757、mob.cpp:3544-3651）。任務、成就、傭兵擊殺數和 NPC 事件要等最後一次死亡才算。mob_revive 會清掉傷害紀錄，把少掉的 HP 記成魔物自己的傷害（MDLF_SELF），所以最後一次死亡時玩家只分到自己打的那一份經驗；復活過的魔物不再掉落物品（mob.cpp:3251）。Kaizel 給的 Kyrie Eleison 在魔物身上不會生效（status.cpp:10332-10336 拒絕）。復活後會觸發 MSC_SPAWN 魔物技能（mob_revive，mob.cpp:3661-3680）。
- **Energy Coat** 對魔物和夥伴也有效（battle.cpp:1879-1894），GN_HELLS_PLANT_ATK 一律算進去。ro_server 的魔物沒有 SP 池，所以魔物一直以滿 SP 計算（減傷 30%）、不會扣 SP；生命體、傭兵、精靈會扣自己的 SP，但目前不送 SP 更新封包。
- **魔法反射的例外**（`Battle/MagicReflect.cs`）：SC_KYOMU 讓 Maya 卡和 Magic Mirror 不反射，Kaite 照常（skill.cpp:2288-2296）。被 Kaite 反彈的魔法打回施放者時，施放者身上有 Wizard 的靈魂連結（SC_SPIRIT + SL_WIZARD），玩家會用掉一個 Fragment of Crystal（7321）讓這一下落空，魔物不用道具；技能和反彈者記在 val3、val4（2798-2810）。之後讀 val3 的「重放被反彈的魔法」還沒做。SL_KAIZEL／SL_KAITE 的施放者身上有 Soul Linker 的靈魂連結時，可以對任何玩家施放（kaizel.cpp:19）。
- **地面技能放單位時的 flag**：rathena 的 castendPos2 裡 `flag |= 1` 只是「不扣彈藥，等單位消失時再扣」，呼叫 skill_unitsetting 時傳的是 0。skill_unitsetting 的 flag 第 1 位元代表改用 AlternateId（skill.cpp:6160）。AG_ASTRAL_STRIKE、AG_RAIN_OF_CRYSTAL、AG_MYSTERY_ILLUSION、AG_STRANTUM_TREMOR、AG_TORNADO_STORM、AG_FLORAL_FLARE_ROAD、CD_PNEUMATICUS_PROCELLA、IG_CROSS_RAIN、SJ_BOOKOFCREATINGSTAR、SU_CN_POWDERING、SU_NYANGGRASS 以前把 `flag | 1` 傳給 `SkillUnits.Place`，沒有 AlternateId 的技能因此一個單位都放不出來，現在都改傳 0。`EveryGroundSkillImplPlacesItsUnit` 會逐一施放每個有 Unit 且覆寫 CastEndPos2 的技能，確認真的放出單位；本來就不會在施放當下放單位的 9 個技能列在測試的例外清單，每個都附 rathena 出處。
- **魔法的屬性加成 magic_atk_ele**：以前 BonusState 有累加 bMagicAtkEle，魔法傷害卻沒讀，所以道具、Heaven and Earth、Climax、Basilica 等給的屬性魔法加成都沒作用。現在在目標的減益修正之後套上（battle.cpp:841-844，APPLY_CARDFIX_RE 見 816，`MagicAttack.MagicAtkEleFix`），技能有 IgnoreAtkCard 或 IgnoreElement 時不套。同一段的 magic_addsize、magic_addrace、magic_addele、magic_addclass、add_mdmg，以及目標那邊的 subele、subsize、subrace、subclass、magic_def_rate，現在也照 battle.cpp:769-935 的順序套上（`Battle/MagicCardFix.cs`）。其他物品加成的現況見[物品加成涵蓋表](425-server-item-bonus-coverage.md)。
- **skill_dummy2skill_id**（`Skills/SkillDummy.cs`，skill.cpp:371-465，2026-12-15 補）：50 組後續攻擊對應回主技能，例如 TR_ROSEBLOSSOM_ATK → TR_ROSEBLOSSOM、EM_ELEMENTAL_BUSTER_* → EM_ELEMENTAL_BUSTER、WL_SUMMON_ATK_GROUND → WL_SUMMONSTONE。用在道具的 bSkillAtk、bSubSkill（pc.cpp:9577、9595）、治療加成（9612、9641）和 Plagiarism／Reproduce（skill.cpp:2547）。所以道具寫給主技能的加成，現在後續那一下也吃得到。battle_skill_damage 也會用它，但 skill_damage_db 還沒移植。
- **四轉的特殊傷害封包**（`SkillAttack.Attack`，skill.cpp:3108-3118，2026-12-15 補）：AG_STORM_CANNON、AG_CRIMSON_ARROW 用 DMG_SPLASH 並顯示技能等級；TR_ROSEBLOSSOM_ATK、ABC_FROM_THE_ABYSS_ATK 用 DMG_SPLASH、等級送 -1；DK_HACKANDSLASHER_ATK 等級送 -1。

## 三轉（進行中）

三轉狀態的開始、檢查、計時和結束，都由 `ThirdJobHooks.cs` 轉給各職業檔案處理。

| 職業 | 已移植 | 還沒有 |
| --- | --- | --- |
| Ranger | RA_AIMEDBOLT、RA_ARROWSTORM、RA_FEARBREEZE（普攻和技能多射箭矢，也會多扣箭）、RA_SENSITIVEKEEN、RA_WUGMASTERY、RA_WUGRIDER、RA_WUGBITE、RA_WUGSTRIKE（騎狼時先衝到目標旁再打）、RA_WUGDASH（直線奔跑，撞到牆或單位就停下並出手）、RA_CAMOUFLAGE（等級 1、2 要靠牆，每秒扣 SP、提高爆擊和攻擊，自己的 DEF 會降，攻擊或用技能就解除）、RA_UNLIMIT（技能編號修正為 5002，原本誤寫成 2250）、八種三轉陷阱與 RA_DETONATOR：Firing／Icebound／Cluster 傷害陷阱、Magenta／Cobalt／Maize／Verdure 改變怪物屬性、Electric Shocker 定身並每秒吸 SP；到時間沒觸發的陷阱會退回道具 | —（Camouflage 的隱形判定、奔跑的 walkdelay 與 unit_resume_running、陷阱打技能單位在 2026-12-15 補上，見〈其他職業技能收尾〉） |
| Arch Bishop | 全部 AB_ 技能（AB_EUCHARISTICA 在 kRO 已移除）：Judex、Adoramus（降 AGI 並致盲）、Ancilla、Clementia／Canto Candidus（基礎技能等級加 Job 等級 / 10，作用到隊伍）、Coluceo Heal、Epiclesis（地面單位：每 3 秒回 HP／SP、每 5 秒讓隱身現形、最大 HP 加成；範圍內倒地的隊友會被施放 Resurrection 1）、Praefatio（Kyrie 加強，加成看隊伍人數）、Oratio（目標受到的聖屬性傷害提高）、Lauda Agnus／Lauda Ramus、Renovatio（每 5 秒回血）、Highness Heal（打不死族會變成傷害）、Clearance、Expiatio（無視 DEF／MDEF）、Duple Light（近戰普攻後追加兩種攻擊）、Silentium、Sacrament（固定詠唱縮短）、Offertorium（治療加成，SP 消耗變多）、Vituperatum、Convenio | —（Convenio 的 /call 設定在 2026-12-15 補上，見〈其他職業技能收尾〉） |
| Warlock | Soul Expansion、Jack Frost（目標有 Misty Frost 時倍率較高）、Frost Misty、Crimson Rock、Hell Inferno（先打火屬性，300 ms 後再打三下暗屬性）、Drain Life、Chain Lightning（至少彈 4 次，之後要有新目標才繼續）、Sienna Execrate、White Imprison（時間到會受 400 × 等級傷害）、Marsh of Abyss（降 AGI／DEX 和移速）、Recognized Spell、Telekinesis Intense、四種召喚球（每顆每秒 1 SP）、WL_SUMMON_ATK_*、Tetra Vortex（每 200 ms 打一下，最後一下依球的屬性附加狀態）、Release 等級 2（發射召喚球）；Reading Spellbook（讀 `spellbook_db.yml`，存進 SC_SPELLBOOK1～7，沒學會的魔法會睡著）和 Release 等級 1（先放最後讀進去的那本）、WL_FREEZE_SP（每 10 秒扣 SP，扣不到就清掉魔法書）、Comet（附 Magic Poison）、Earth Strain（朝目標方向送出「等級 + 4」道直線）、WL_RADIUS（加射程、減固定詠唱）、Stasis（封魔法和歌舞）、Recognized Spell 讓玩家的最小 MATK 等於最大 MATK、White Imprison 只讓 Napalm Beat、Soul Strike、Soul Expansion（傷害加倍）和念屬性攻擊打進去並解除，其他攻擊一律擋下、Magic Poison 讓武器攻擊也 +50%（魔法部分由 Sorcerer 那邊的 cardfix_debuff 處理）。技能單位計時器照 rathena 每 100 ms 掃一次，第一次掃到時最多只算 99 ms，所以 100 ms 的 Comet／Earth Strain 單位能打到一次，不必再把時間補成 101 | 魔物的 Recognized Spell（已接受的差異：ro_server 的魔物 MATK 不重算，見〈三轉細項收尾〉；生命體與其他項目 2026-12-15 補上） |
| Mechanic | 魔導機甲：騎乘中只能用 AllowOnMado 的技能，ST_MADO 的技能要騎上才能用；移速依 NC_MADOLICENCE 決定，其他狀態不影響；負重 +15000。被打會加熱（火屬性 +3，其他 +1），超過上限（依 NC_MAINFRAME）就進入 SC_OVERHEAT，每秒扣 1% HP，最低留 1。Boost Knuckle、Pile Bunker、Vulcan Arm、Flame Launcher（直線範圍，附加燃燒）、Cold Slower（冰凍或 Freezing）、Arm Cannon（用箭矢屬性）、Axe Boomerang（加武器重量）、Power Swing、Axe Tornado、Self Destruction（下機、範圍傷害、SP 歸零）、Shape Shift、Infrared Scan、Analyze（降 DEF／MDEF）、Neutral Barrier、Stealth Field（再按一次就收掉，不扣消耗）、Magnetic Field（定身並每秒扣 SP）、Repair、Acceleration、Hovering（不受地面陷阱影響）、Front-side／Back-side Slide、Mainframe、Emergency Cool。被動技能：Research Fire／Earth（打火、地屬性時加 ATK）、Mado Licence（加 ATK）、Training Axe（拿斧頭或鈍器時加 ATK 與命中），Research Fire／Earth 被火、地屬性魔物打時另加軟 DEF（每級 +10）。Equipment 需求已讀進 SkillDb：裝置類只要帶在身上，Pile Bunker 要裝備；Shape Shift 和 Repair 會多扣最後一筆 ItemCost。Shape Shift 依等級把身體屬性改成火、地、風、水（屬性等級 1）；Stealth Field 期間不是 BOSS、也不是偵測型的魔物看不到自己，單體技能也指定不到（偵測型可以）。Silver Sniper 和 Magic Decoy 會召喚 FAW 魔物（HP、ATK、MATK 依主人計算，同時數量受 MaxCount 限制），Magic Decoy 先列出背包裡的四種屬性石，選哪顆就叫出哪個屬性的誘餌並扣掉那顆石頭；除了主人自己的單位，誰都能打牠們。Disjoint 直接打倒這些召喚物。Magma Eruption 先在範圍內打一次（90% 暈眩），兩個攻擊動作後留下熔岩單位，每 500 ms 打兩下 800 + 200 × 等級的 misc 傷害，機率燃燒。Neutral Barrier 也讓遠距的 misc 與無視迴避的攻擊落空。同地圖傳送時 Neutral Barrier／Stealth Field 會收掉，載入完成後在新位置重新放（skill_usave）；換地圖就不保留 | —（FAW 的 AI 查過不用另外做，見〈技能最後一批〉；2026-12-15 補上 ABR 狀態加成：SC_ABR_DUAL_CANNON 讓 Arm Cannon、Boost Knuckle、Vulcan Arm 變 2 下；SC_ABR_BATTLE_WARIOR 讓 Power Swing 倍率加倍、div -2） |
| Royal Guard | Cannon Spear、Banishing Point（加上 SM_BASH 等級）、Shield Press（加盾牌重量，爆擊後再加 VIT × 盾牌精煉值）、Pinpoint Attack（先衝到目標旁，必定爆擊，依等級附加出血或破壞裝備）、Force of Vanguard（再按一次就關掉；被武器打中可能得到怒氣球；DEF 和 Max HP 提高）、Rage Burst（用掉全部怒氣球）、Shield Spell 三種效果、Exceed Break（下一次普攻加成，打完就解除）、Overbrand（有 SC_OVERBRANDREADY 時倍率更高）、Prestige（可能閃掉魔法、加 DEF；Banding 中不能用，除非有 Inspiration）、Banding（範圍內敵人會得到 SC_BANDING_DEFENCE，每 5 秒重算隊友人數並扣 SP）、Moon Slasher、Ray of Genesis（Inspiration 時變無屬性，對不死與惡魔有 50% 黑暗）、Piety、Earth Drive、Hesperus Lit（Banding 5 人以上變聖屬性，6 人以上順便發動 Pinpoint Attack）、Inspiration（全能力、ATK、MATK、HIT、Max HP 提高，清除負面狀態，每 5 秒扣 HP／SP）、Trample（25% + 25% × 等級的機率移除周圍陷阱，陷阱不退還）、King's Grace（地面單位，站在裡面的自己與隊友不受傷害，每秒回 3 + 等級 % 的 Max HP，離開範圍就解除；這段期間非玩家單位不會把玩家當敵人，battle.cpp:8010）。Reflect Damage 會把近戰傷害反彈給周圍的敵人（跳過免疫技能的魔物與 Emperium），被反彈的一方若自己有 Reflect Damage 或 ReduceDamageReturn，反彈量會再降低，最少 1、最多到對方的 Max HP。Exceed Break 詠唱時可以慢慢走（移速 160 − 10 × 等級）。Trample 移除陷阱前會先引爆它；Earth Drive 會清掉周圍的地面技能（公會技能除外）；Hesperus Lit 會補怒氣球 | —（2026-12-15 補上四轉加成：SC_SPEAR_SCAR 讓 Cannon Spear +400、Banishing Point +800；SC_SHIELD_POWER 讓 Shield Press 加 15 × 等級 × IG_SHIELD_MASTERY、Earth Drive 加 37 × 等級 × IG_SHIELD_MASTERY） |
| Rune Knight | Enchant Blade（普攻加 MATK 減 MDEF）、Sonic Wave、Wind Cutter（依武器換倍率）、Ignition Break、Hundred Spear、Phantom Thrust（把目標拉到身前）、Storm Blast、Dragon Breath 火／水（依 HP 與 SP 算基礎傷害，Lux Anima、Giant Growth、Fighting Spirit 會改屬性，附燃燒／冰凍）、Dragon Howling、Death Bound（正面受擊時放大傷害，反彈 70%）、符文技能（要有 RK_RUNEMASTERY 對應等級）：Giant Growth（STR +30，普攻機率 2.5 倍）、Fighting Spirit、Stone Hard Skin（扣 20% HP 換 DEF／MDEF）、Millennium Shield（2～4 面盾，每面擋 1000 傷害，新封包 ZC_MILLENNIUMSHIELD）、Refresh、Abundance、Vitality Activation（道具回復量 1.5 倍）、Crush Strike、Lux Anima（Max HP／SP +30%，體型、爆擊、近戰與遠距 ATK 各 +30%，普攻有 15% 機率自動放 Storm Blast）；Stone Hard Skin 被打時，攻擊者若是魔物有 30% 機率卸下武器，若是玩家的武器攻擊則可能打壞武器；Phantom Thrust 也能對隊友用，把隊友拉過來但不造成傷害；騎龍的移速、負重、ASPD 和長矛修練；製作符文（`makerune` 指令經 Game API `Unit.OpenRuneList`，一次做 2～6 個） | —（反彈減半與 Stone Hard Skin 對所有攻擊 2026-12-15 補上，見〈三轉細項收尾〉）；Dragon Breath 的遠距 ATK 卡片加成在 rathena 只限舊版（`#ifndef RENEWAL`），本專案不適用 |
| Guillotine Cross | Venom Impress（毒屬性傷害加成）、Cross Impact（跳到目標旁再攻擊）、Dark Illusion（機率追加 Cross Impact）、Create New Poison（走 ProduceMix，成功率 30% + 5% × 研究等級）、Antidote、Weapon Blocking（擋下近戰並開放 Counter Slash）、Counter Slash、Venom Pressure、Phantom Menace（只打隱身目標）、Hallucination Walk（扣 10% HP，加 FLEE、機率閃魔法，結束後有後遺症）、Rolling Cutter（計數最多 10，被擊退就清掉）、Cross Ripper Slasher（要有 Rolling Cutter 計數）、Hallucination Walk 後遺症（移速和 ASPD 減半）、Weapon Crush（擋下攻擊後卸下對方武器）、Cloaking Exceed（再按一次解除，每秒扣 SP，挨打次數用完或攻擊就解除，移速提高）、Dark Claw（目標之後受到的近戰傷害提高，BOSS 減半）、Poisoning Weapon（列出背包裡 IG_POISON 的毒藥，用現有的 ZC_MAKINGARROW_LIST／CZ_REQ_MAKINGARROW 選擇；沒有毒藥時回 USESKILL_FAIL_GUILLONTINE_POISON；塗毒後近戰傷害 +10%，命中時有 2 + 2 × 等級 % 機率上毒）、八種新毒（目標身上已有就不會再上；施放者自己拿到的那一份會加 CRIT、ATK 或減後搖；Toxin、Pyrexia、Magic Mushroom、Leech End、Death Hurt、Oblivion Curse 依各自的間隔造成傷害或效果；Paralyse 降 FLEE 10%、移速慢 50%、ASPD；Venom Bleed 降 Max HP 15%；Death Hurt 讓道具回復少 20%）、Venom Pressure 命中後有 70 + 5 × 等級 % 機率上毒並用掉塗毒、Poison Smoke（沒塗毒就失敗且不扣消耗，地面單位有 50% 機率對敵人上毒） | —（2026-12-15 補上，見〈三轉細項收尾〉；自然回復阻斷、施放者不顯示圖示、Phantom Menace 解除 Shadow Form 查過早就有） |
| 三轉零散技能（`ThirdJobGapSkills.cs`） | ALL_FULL_THROTTLE（全能力 +20%、移速、補滿 HP，每秒扣 SP，結束後進入 SC_REBOUND）、SO_ELEMENTAL_SHIELD（對自己或範圍內每個隊友放 Safety Wall〔等級 + 5〕和 Pneuma，精靈會消失）、WM_POEMOFNETHERWORLD（陷阱單位：第一個踩到的敵人得到 SC_NETHERWORLD，陷阱就用掉了；單位有 1 + 等級的 HP，每下只扣 1，GvG 地圖上連隊友都會中）、WM_RANDOMIZESPELL（30 + 10 × 等級 % 解除目標身上的 Minstrel／Wanderer 歌曲）、GN_ILLUSIONDOPING（範圍攻擊，HIT -50 後接 SC_HALLUCINATION）、SC_ESCAPE（腳下放 Ankle Snare 再往後跳，沒觸發的陷阱退回道具） | —（ActiveInstance 上限、EFST_DEC_AGI 圖示在 2026-12-15 補上，見〈其他職業技能收尾〉） |
| Sorcerer | Psychic Wave（拿法杖、雙手杖或書時打兩下；身上有精靈的 *_OPTION 時改用該屬性、倍率 +20、SP ×1.5）、Diamond Dust（機率結晶化）、Earth Grave（機率出血）、Varetyr Spear（機率暈眩）、Poison Buster（目標中了 Cloud Kill 的毒時倍率更高）、Cloud Kill（再放一次會取代舊的；中毒的目標受毒屬性魔法時每級 +5%）、Striking（只能給自己或隊友，依武器等級加 WATK 與完全迴避，每秒扣 SP）、Warmer（站在上面的玩家每 3 秒回 HP，不死與惡魔除外，離開就解除）、Vacuum Extreme（定身，每 500 ms 多吸一個目標到中心）、Spell Fist（只能在詠唱 Bolt 時用，之後普攻改成那個 Bolt 的魔法傷害，每下扣 20 SP）、Arrullo（Deep Sleep，每 2 秒回 3% HP／SP；被打時傷害 ×1.5 並醒來）、Fire Walk／Electric Walk（走過的格子會留下攻擊單位，格數用完前不能重放）、四種 Insignia（依身上屬性每 5 秒回血或扣血；Lv2 加 WATK、WATK +10%、附加屬性，Earth 再加 DEF 與 Max HP +500、Wind 加 ASPD +10；Lv3 加 MATK，Earth 再加 MDEF 與 Max SP +50；被剋屬性打中時傷害 +50%）、結晶化（被火屬性打中就解除，受風屬性魔法時傷害 +50%）。精靈（`Units/ElementalPort.cs`、`Skills/ElementalSkills.cs`）：SO_SUMMON_AGNI／AQUA／VENTUS／TERA 召喚，跟著主人走，超出視野就傳回身邊，每 10 秒扣主人 SP（依大小 5／8／11），時間到或主人離開就消失；SO_EL_CONTROL 切換被動、輔助、攻擊模式（Lv4 解除），被動和輔助模式會對主人施放對應的 *_OPTION，SP 不夠就轉回被動；攻擊模式會找敵人普攻並有機率放技能；SO_EL_ACTION、SO_EL_ANALYSIS（道具視窗 ZC_ITEMLISTWIN_OPEN，用屬性石互換）、SO_EL_SYMPATHY、SO_EL_CURE。精靈自己的攻擊技能（Fire Arrow、Ice Needle、Wind Slash、Stone Hammer、Fire Bomb、Water Screw、Hurricane、Typhoon、Stone Rain、Rock Crusher、Tidal Weapon 等）與地面單位（Fire Mantle、Water Barrier、Zephyr、Power of Gaia）。主人身上的 *_OPTION：WATK、MATK、Max HP、ASPD、移速、屬性抗性、Tidal Weapon 改水屬性、Bolt 與牆類魔法加傷、普攻 25% 機率追加 Lv5 Bolt、風屬性選項讓固定詠唱少 1 秒、Water Screen 每 10 秒回 1000 HP。封包 ZC_EL_INIT、ZC_EL_PAR_CHANGE。精靈登出時存進 `elemental` 表（migration 0018），還有剩餘時間的下次登入會叫回來，數值不重骰；不在走路時每 6 秒回 HP、每 8 秒回 SP。Circle of Fire 讓近身打主人的對象挨一下火焰反擊（倍率 +200）；Water Screen 讓精靈代主人承受普攻與技能傷害 | （四轉 EM 加成見 Elemental Master 那一列） |
| Genetic | Cart Tornado（加手推車重量與改造手推車等級）、Cart Cannon、Cart Tornado／Cart Cannon 每級 Cart Remodeling 命中 +4、Cart Boost（移速加快，ATK 與熟練度各 +10 × 等級）、Blood Sucker（武器攻擊時依等級機率吸血）、Thorn Trap（抓住第一個踩到的目標，之後每秒打一次）、Spore Explosion（目標之後受到遠距離攻擊時傷害 +10%，BOSS +5%）、Crazy Weed（3 + 等級 / 2 個隨機格子，每隔 150 ms 落下一個）、Demonic Fire（燃燒加傷害）、Fire Expansion 五個等級（延長火場、引爆、煙霧、催淚瓦斯只在 PvP／GvG 地圖、強酸）、Hell's Plant（每 333 ms 攻擊周圍，機率暈眩與出血）、Mandragora Howling（只對玩家，降 INT 並扣 SP，每級固定詠唱 +0.5 秒）。三轉製作選單：Mix Cooking、Create Bomb（Lv2 一次做 10 個，依難度決定數量，Mix Cooking 失敗會拿到黑炭一類的補償）、Special Pharmacy（依等級與能力決定 1～12 個）用 ZC_MAKINGITEM_LIST／CZ_REQ_MAKINGITEM；Change Material 用道具視窗（CZ_ITEMLISTWIN_RES），照 db/skill_changematerial_db.txt 的機率給材料。製作成功、失敗、材料未鑑定、找不到配方時都會送 ZC_MSG_SKILL（clif_msg_skill）。Wall of Thorn 圍出 16 格荊棘牆，每格 HP 2000 + 2000 × 等級、可承受 20 次碰撞，踩到的目標被推開並在 100 ms 後挨打；被火屬性打到就原地變成 3 秒的 Fire Wall。Sling Item 丟裝在箭矢欄的炸彈（各自倍率與蘋果、椰子、香蕉、瓜類的附加效果），丟藥水給玩家時掛上對應狀態並回血，其他投擲道具直接在目標身上執行道具腳本 | —（背包滿時掉到地上在 2026-12-15 補上，見〈其他職業技能收尾〉；同日也補上四轉 Bionic 加成：SC_BIONIC_WOODENWARRIOR 讓 Cart Tornado 倍率加倍、Cart Cannon 變 2 下；SC_BIONIC_WOODEN_FAIRY 讓 Spore Explosion 倍率加倍）（火屬性單位燒荊棘牆見「跨職業的共用規則」） |
| Minstrel／Wanderer | Metallic Sound（目標睡著時倍率更高）、Reverberation（範圍傷害）、Great Echo（隊伍裡有其他 Minstrel／Wanderer 就倍率加倍，每多一位 SP 少 20%，隊友各付一半 SP）、Severe Rainstorm（地面單位，用 WM_SEVERE_RAINSTORM_MELEE 攻擊）、Sound of Destruction（周圍的敵方玩家受到的傷害加倍）、Dominion Impulse（引爆範圍內的 NPC_REVERBERATION 單位；這種單位被敵人踩到時也會自己引爆，用 NPC_REVERBERATION_ATK 打範圍內的敵人）。歌曲：Circle of Nature's Sound（HP 回復率）、Song of Mana（回 SP 並提高 SP 回復率）、Dance with Wug（ASPD、固定詠唱減少、遠距離武器加傷）、Lerad's Dew（Max HP）、Unlimited Humming Voice（魔法加傷），這五首是自己先唱、身上還有時才分給附近隊友；Swing Dance（移速與 ASPD，固定詠唱減少）、Symphony of Lovers（MDEF、念與聖屬性抗性）、Moonlit Serenade（MATK）、Windmill Rush（WATK）、Echo Song（DEF）分給附近整隊；Friggs Song（Max HP，每秒回 HP）；Harmonize（自己和目標全能力下降）；Voice of Siren（魅惑周圍，每 2.25 秒顯示表情）；Deep Sleep Lullaby（周圍敵人 Deep Sleep）；Gloomy Day（降 FLEE、ASPD，機率移速減半；會用槍或盾技能的玩家改成 SC_GLOOMYDAY_SK）；Saturday Night Fever（降 HIT、FLEE，不能自然回復，定時扣 1% HP／SP，結束後強制坐下）；Melody of Sink（INT、Max SP 下降）；Beyond of Warcry（STR、Max HP 下降，CRIT 上升）。Sound Blend（TR_SOUNDBLEND）打一次魔法傷害並掛上 SC_SOUNDBLEND，狀態時間到會再打一次。被 Voice of Siren 魅惑的人不會把施放者當敵人，也不會踩發施放者的陷阱。Gloomy Day 提高 SP 消耗和固定詠唱；Unlimited Humming Voice 讓詠唱不會被打斷（GvG2 與戰場地圖除外）。Deep Sleep 和 Voice of Siren 的時間會依 INT、等級、職業等級縮短。Dance with Wug 的合唱 ATK 在 RENEWAL 裡本來就是 0（battle_calc_chorusbonus）。Reverberation 也會打到冰牆、陷阱這類地面單位；Reverberation 和 Sound Blend 改用箭矢屬性。Severe Rainstorm 施放期間不能換裝，miscflag & 4 時加 20 × 等級（rathena 的單位不會帶這個旗標）。Saturday Night Fever 在 HP 剩 100 以下時結束。UNT_REVERBERATION 有 1 + 等級的 HP，被打壞或時間到都會爆炸，之後以用過的陷阱留 1 秒 | SC_GLOOMYDAY_SK 的 val2（這個版本沒有讀）。2026-12-15 補上 WM_DEADHILLHERE（Valley of Death）：把死亡目標復活，HP 等於它剩下的 SP，SP 扣掉 (60 − 10 × 等級)% |
| Inquisitor（四轉） | `Skills/InquisitorSkills.cs`：First Brand、Second Flame、Second Faith、Second Judgement（掛 SC_FIRST_BRAND／SC_SECOND_BRAND）、Third Punish（補滿 5 顆氣彈，有 Raising Dragon 時更多）、Third Flame Bomb（加 20% Max HP，每 5 顆氣彈多一下，最多 3 下）、Third Consecration（後兩者與 Third Punish 會解除 SC_SECOND_BRAND）、Oleum Sanctum（掛 SC_HOLY_OIL）、Massive Flame Blaster（對動物、惡魔加成）、Explosion Blaster（目標有 Holy Oil 時加成）、Blazing Flame Blast（自己有 SC_MASSIVE_F_BLASTER 時加成）的倍率。狀態效果：Firm Faith（Max HP +、RES +）、Powerful Faith（WATK、P.ATK）、Sincere Faith（ASPD、完全命中）、三種信仰互相取代；Holy Oil 讓遠程物理傷害每級 +3%；IQ_WILL_OF_FAITH 拿拳套時對不死、惡魔加傷並減傷。施放條件：Brand 類技能要先有對應的信仰狀態，目標也要有前一階段的烙印；Sura 氣彈需求照信仰階段調整（skill.cpp:10021-10041）。AP 消耗走 `ApPort` | 客戶端表現（狀態圖示以外）還沒逐一實測 |
| Troubadour／Trouvere（四轉） | `Skills/TroubadourSkills.cs`：Rose Blossom（時間到時對目標再打一下）、Rhythm Shooting、Metallic Fury、Rhythmical Wave（消耗箭矢）、Sound Blend、Stage Manner、Mystic Symphony 的倍率與加成；歌曲 Gef Nocturn、Ain Rhapsody、Roki 的 Confusion、Nipel 的 Curse（對敵人）和 Musical Interlude、Jawaii Serenade、Pron March（對隊友）的 P.ATK、S.MATK、RES、MRES、ASPD 加成；附近有異性的 Troubadour／Trouvere 隊友時效果加倍。Retrospection 重放上一首歌，SP 少扣 30%；Kvasir Sonata 讓合唱、合奏不需要搭檔 | —（2026-12-15 補上 skill_dummy2skill_id 與 Rose Blossom _ATK 的 DMG_SPLASH 封包；Handicap 狀態見「跨職業的共用規則」） |
| Abyss Chaser（四轉） | `Skills/AbyssChaserSkills.cs`：19 個 ABC_ 技能的倍率（Abyss Dagger、Unlucky Rush、Chain Reaction Shot 與 _ATK、Deft Stab、Frenzy Shot（每級 5% 機率打 3 下）、Hit and Sliding（後滑後攻擊，掛 SC_CHASING）、Chasing Break／Chasing Shot（衝到目標旁，有 SC_CHASING 時加成並多段）、Abyss Flame 與 _ATK、Abyss Square（施放者站在範圍內時打兩下）、Abyss Strike（對惡魔、天使加成）、From the Abyss _ATK）。From the Abyss 給 5 顆深淵球並定時補一顆，結束或死亡時清掉，用 ZC_SPIRITS 送出；普攻後 25% 機率消耗一顆放 From the Abyss _ATK，20% 機率在目標腳下放 Abyss Square。Abyss Slayer（P.ATK、S.MATK、HIT）、Strip Shadow（玩家脫下所有影子裝備且期間不能再穿，魔物 RES／MRES -25%，SC_PROTECTSHADOWEQUIP 可擋）、Dagger and Bow Mastery 與 Magic Sword Mastery 的體型加成。Unlucky Rush、Chasing Break 算近戰 | —（後來才進入視野的玩家看得到深淵球，早就由 `SpiritCounters.Seen` 處理，見〈技能最後一批〉；2026-12-15 補上 skill_dummy2skill_id 與 From the Abyss _ATK 的 DMG_SPLASH 封包） |
| Elemental Master（四轉） | `Skills/ElementalMasterSkills.cs`：Diamond Storm、Terra Drive、Lightning Land、Venom Swamp、Conflagration（身上有對應的四轉精靈狀態時倍率較高，命中時附加 Handicap 狀態；後三種是會持續打的地面單位）、Elemental Buster（依精靈屬性在 6 格內放對應的 Buster，對無形、龍族加成）、Psychic Stream（衝到目標旁再打，有 SC_ENERGYCOAT 時不能放）的倍率；Activity Burn（燒掉玩家 AP）、Increasing Activity（補 AP）、Spell Enchanting（S.MATK +4×等級）、Elemental Veil（掛在四轉精靈身上）。EM_SUMMON_ELEMENTAL_* 把 3 級精靈換成 Ardor、Diluvio、Procella、Terremotus、Serpens 並掛上對應狀態（該屬性魔法傷害 +10%）；Magic Book Mastery 拿書時加五種屬性魔法傷害；Elemental Spirit Mastery 提高四轉精靈的 HP、SP、ATK、MATK、DEF、MDEF、FLEE（`ElementalPort.Roll`） | —（Fog Wall 對 Psychic Stream 的 75% 失敗早就在 `ProfessorSkills.FogMiss`。2026-12-15 在 `ElementalMasterSpirits.cs` 補上四轉精靈的 15 個 EM_EL_* 技能：10 個狀態技能讓精靈與主人各掛一個狀態〔精靈端每 10 秒扣主人 10 SP，SP 不夠就結束〕，Flame Technic 等 *_OPTION 讓普攻 7% 機率放對應屬性的 Bolt 類技能，Flame／Crystal／Eyes of Storm／Strong Protection／Poison Shield 的 Armor 改主人的防禦屬性與屬性抗性；Flame Rock、Age of Ice、Storm Wind、Avalanche、Deadly Poison 是範圍攻擊，倍率加主人 BaseLevel。Elemental Veil 與 Handicap 狀態見「跨職業的共用規則」） |
| Sura | 氣彈：Raising Dragon 提高上限（最多 15 顆）並給 Explosion Spirits、加 Max HP／SP，HP 剩 1000 以下就解除且最多留 5 顆。連段：Triple Attack → Dragon Combo → Fallen Empire → Tiger Cannon／Gate of Hell，連段中自動鎖定目標，延遲依 AGI／DEX 計算；Fallen Empire 後的 Tiger Cannon 倍率加倍、Gate of Hell 改成瞬發且 SP 少 10%。Sky Net Blow、Earth Shaker（打出隱身目標）、Rampage Blaster、Knuckle Arrow（衝到目標旁，撞牆再打一下）、Windmill（附加坐下）、Crescent Elbow（反彈近戰並擊退）、Cursed Circle（鎖住周圍敵人，每鎖一個扣一顆氣彈，用其他技能就解除）、Lightning Walk（閃掉遠距攻擊並移到攻擊者身邊）、Power Velocity、Assimilate Power（把目標氣彈換成 SP）、Howling of Lion、Ride in Lightning、Flash Combo（依序自動放 Dragon Combo、Fallen Empire、Tiger Cannon）、Gentle Touch 五種（Silence 附加沉默、Cure 在暈眩中也能用並解負面狀態、Energy Gain 被打或普攻時機率得到氣彈、Change 加 WATK 和 ASPD 但降 MDEF、Revitalize 加 Max HP、DEF 和自然回復） | —（四項都在 2026-12-15 補上，見〈技能最後一批〉） |
| Shadow Chaser | Reproduce 與 Invisibility（開關式，每秒扣 SP；Invisibility 降 ASPD、加爆擊）、六種 Masquerade（共用的命中公式，Enervation 降 ATK 並清掉氣彈、Gloomy 降 ASPD 和命中、Ignorance 吸 SP、Laziness 拖慢詠唱、SP 加倍、降迴避、Unlucky 降爆擊和完全迴避、每次用技能多扣 Zeny、附加中毒／致盲／沉默其一、Weakness 降 Max HP 並卸下武器和盾牌）、Triangle Shot（低機率擊退）、Fatal Menace（範圍傷害，拿短劍多打一下）、Body Painting（讓周圍隱身的敵人現形，附加降 ASPD 與致盲）、Strip Accessory（卸下兩個飾品，期間不能再戴）、Shadow Form（傷害轉給指定的敵人，次數用完就解除；有 Devotion 時不轉）、Deadly Infect（攻擊和被打時把身上可傳染的狀態傳給對方，剩餘時間照搬）、Reproduce 的複製欄位（REPRODUCE_SKILL 變數，複製到的技能 SP +30%，Plagiarism 複製到同一招時清掉 Reproduce 那格）、Auto Shadow Spell（新增 ZC_SKILL_SELECT_REQUEST 0x0442／CZ_SKILL_SELECT_RESPONSE 0x0443，選完後普攻依等級機率自動施放，MATK + 等級 × 5）、地面技能 Man Hole（困住並擋傷害，只有 TargetManHole 技能能打）、Dimension Door（隨機傳送）、Chaos Panic（混亂）、Maelstrom（吸收玩家放在上面的地面技能並回 SP）、Bloody Lust（狂暴）、Feint Bomb（往後跳，時間到對周圍敵人爆炸）、Gloomy 會卸下坐騎並收回寵物與生命體、Invisibility 期間攻擊變念屬性 | Feint Bomb 讓魔物改鎖炸彈（已接受的差異：技能單元在這裡不是 Unit，魔物只解除鎖定）。SC_BERSERK、Man Hole、Dimension Door 見〈技能最後一批〉 |
| Windhawk（四轉） | 14 個 WH_ 技能全部移植（`Skills/WindhawkSkills.cs`）：Hawk Rush、Hawk Boomerang、Gale Storm、Crescive Bolt、Wild Walk 和四種陷阱（Deep Blind、Solid、Swift、Flame）的倍率照 rathena 算（含 CON、基本等級修正、Nature Friendly、Steel Crow、Advanced Trap，對野獸與魚類 +50%）；帶鷹拿弓普攻時依 CON × 10 / 3 + 1 再加 Nature Friendly 每級 20% 的機率自動 Hawk Rush；Hawk Rush、Hawk Boomerang、Wild Walk 沒帶鷹不能用；WH_HAWK_M 切換鷹；Wind Sign；Calamity Gale（同時給 5 級 Unlimit，沒有它時 Gale Storm 不會爆擊）；另外補上 SC_UNLIMIT 本體（遠程物理攻擊加成，三招座狼技能除外）；Crescive Bolt 疊層最多 3 層，每層傷害與 SP 各 +20%，被擊退或走路就清掉；Wild Walk 加 FLEE 和移速；陷阱每 500 ms 打一次，Advanced Trap 每級多 3 秒。四轉能力值 POW／STA／WIS／SPL／CON／CRT 已接進 `StatusCalcPort`，算出 P.ATK、S.MATK、RES、MRES、H.PLUS、C.RATE，連同四轉被動（Stage Manner、Self Study、P.F.I、Talisman Mastery、War Book Mastery、Two-Handed Staff、Mystical Creature Mastery、Shield Mastery） | —（`@healap` 在 M6-4 做完；`healap` 腳本指令 2026-12-15 補上，見〈第 3 段技能收尾〉） |
| AP 系統（`Status/ApPort.cs`） | Max AP 依 job_db 的 BaseAp（沒填的等級用 CalcBaseAp 補）加裝備與狀態的 AP、ApRate 計算，上限 max_ap；數值變動時用 ZC_PAR_CHANGE（SP_AP 232、SP_MAXAP 233）送出，不用新封包。施放時檢查 ApCost（含 ApRateCost），不夠就回 USESKILL_FAIL_AP_INSUFFICIENT 並在施放後扣掉；技能的 GiveAp 在成功施放後補回，含 Troubadour／Trouvere、Crescive Bolt 3 層 +2、陷阱有 Advanced Trap 3 級 +1、Hyun Rok Cannon 等加成。char 表原本就有 max_ap／ap 欄位，不用新的 migration。rathena 沒有 AP 自然回復，復活時也保留 AP，這裡照做。Windhawk 這次逐行對過 rathena，補上：Wind Sign 遠程命中回 AP、Gale Storm 打到 3 個以上回 10 AP、普攻觸發順序（Blitz Beat → Warg Strike → Hawk Rush，Blitz Beat 與 Warg Strike 原本沒有自動觸發）、帶鷹又沒有 WH_HAWK_M 時不能叫狼或騎狼 | —（`@healap` 在 M6-4 做完；腳本 `healap` 2026-12-15 補上） |
| Dragon Knight（四轉） | `Skills/DragonKnightSkills.cs`：Dragonic Aura（打完給自己 SC_DRAGONIC_AURA，對人型與天使加倍率）、Dragonic Breath（依 Max HP／SP 算，有 Dragonic Aura 時係數從 5 變 7；要騎龍，ST_RIDINGDRAGON 檢查已接進 UnitSkill）、Dragonic Pierce、Hack and Slasher（拿長矛時算遠程）、Madness Crusher（加武器重量 × 武器等級，Charging Pierce 疊滿 10 層時傷害加倍）、Storm Slash（Giant Growth 中有 60% 機率加倍）、Charging Pierce（Pierce、Spiral Pierce、Hundred Spear、Madness Crusher 命中時累積層數）、Vigor（近戰普攻加傷害，每次武器攻擊扣 HP）、Two-Handed Defending（拿雙手劍、雙手矛、雙手斧時依體型減傷）、Servant Weapon 系列：DK_SERVANTWEAPON 給 5 把 servant，之後定時補回（ZC_SPIRITS 顯示數量），普攻有 5 × 等級 % 機率用掉一把打 _ATK；_SIGN 給目標上記號（每位施放者最多 5 個，死亡或狀態結束就放掉）；_PHANTOM 只能對有自己記號的目標用，會先移到目標身後；_DEMOL 對周圍有記號的敵人爆炸，每打中一個多扣一把 servant。Rune Knight 的 Dragon Breath 學了 Dragonic Aura 後會加 POW 係數，Dragonic Aura 狀態中每級再 +10%，P.ATK 也要學了 Dragonic Aura 才算進 Dragon Breath | 無 |
| Arch Mage（四轉） | `Skills/ArchMageSkills.cs`：Deadly Projection（先給目標 SC_DEADLY_DEFEASANCE 再打）、Astral Strike（範圍內先打一次，再留下持續用 _ATK 攻擊的單位；對不死與龍族加倍率）、Crimson Arrow 與 Storm Cannon（沿直線打，Crimson Arrow 之後再用 _ATK 範圍爆一次，Climax 中打兩下）、Crystal Impact 與 Destructive Hurricane（自身範圍，依 Climax 等級改範圍、改成給隊友或自己狀態、追加 Climax 一擊、擊退 2 格）、Frozen Slash、Rock Down（Climax 中倍率更高）、Soul Vulcan Strike、Rain of Crystal、Mystery Illusion、Strantum Tremor、Tornado Storm、Floral Flare Road（地面單位，站在裡面的敵人每次間隔挨一下）、Climax、Energy Conversion（SP 滿時失敗）。SC_CLIMAX_DES_HU 加 MATK 100 與風屬性魔法 +30%；SC_CLIMAX_CRYIMP 加 DEF 300、MDEF 100、水屬性抗性與水屬性魔法各 +30% Violent Quake 與 All Bloom 會照 Duration1 / Interval 放下延遲單位，每個單位在自己的時間落下打一次（沿用 WZ_METEOR 的落下機制，落下特效等級送 -1）；Climax 1 時 Violent Quake 多一顆石頭、All Bloom 間隔減半，Climax 2 時 All Bloom 多一朵花，Climax 4 改成對範圍內敵人上狀態（SC_CLIMAX_EARTH／SC_CLIMAX_BLOOM：地／火屬性受傷 +100%），Climax 5 時 Violent Quake 範圍變 3、All Bloom 最後補一記 _ATK2。Climax 對各技能的 skillatk 加成、Climax 5 時 Crystal Impact 後續一擊的 5×5 範圍都已補上。SC_DEADLY_DEFEASANCE 期間 bNoMagicDamage 歸零，也擋掉魔法反射（`Battle/MagicReflect.cs`） | — |
| Imperial Guard（四轉） | `Skills/ImperialGuardSkills.cs`：Grand Judgement（給自己 SC_SPEAR_SCAR，對植物與昆蟲加倍率）、Judgement Cross、Shield Shooting（給自己 SC_SHIELD_POWER，加盾牌重量與精煉）、Overslash（目標周圍敵人 2 隻以上打 5 下、4 隻以上打 7 下）、Cross Rain（地面單位，SC_HOLY_S 中倍率更高）、Radiant Spear 與 Imperial Cross（SC_SPEAR_SCAR 中加倍率）、Imperial Pressure（Guard Stance 中變聖屬性）；Guard Stance／Attack Stance（開關式，互相取消，加減 DEF、ATK、P.ATK、S.MATK）、Holy Shield（暗與不死屬性受傷減少、聖屬性魔法加成）、Rebound Shield（Devotion 轉來的傷害減少）、Guardian Shield（隊伍屏障，先吸收傷害，物理攻擊只放過吸收不了的部分）、Ultimate Sacrifice（組隊時施放者 HP 變 1）；Spear and Sword Mastery 加 HIT，Grand Judgement、Judgement Cross、Overslash 依兩種精通再加 %；SC_ULTIMATE_S 死亡時以滿 HP、SP 復活（`Battle/DeathRevive.cs`） | — |
| Cardinal（四轉） | `Skills/CardinalSkills.cs`：Effligo、Petitio、Arbitrium 與 _ATK、Framen、Divinus Flos（Ancilla 中變無屬性）、Pneumaticus Procella（地面單位）的倍率；Effligo 與 Petitio 拿鈍器時算遠程；Reparatio、Mediale Votum（每 2 秒對隊伍補血）、Dilectio Heal、Competentia、Argutus Vita／Telum（無視 MRES／RES）、Presens Acies、Religio、Benedictum 的狀態與數值；Mace Book Mastery、Fidus Animus 被動；SC_DUPLELIGHT 有 20% 機率接著放 Petitio；治療公式的 Cardinal 分支 | — |
| Meister（四轉） | `Skills/MeisterSkills.cs`：Axe Stomp（給自己 SC_AXE_STOMP，雙手斧打 3 下）、Rush Quake（跳到目標身邊，自己 +5%／級近遠程傷害，目標武器傷害 +50%，對無形與昆蟲加倍率）、Rush Strike、Mighty Smash 與 Powerful Swing（SC_AXE_STOMP 中加倍率，Mighty Smash 變 7 下）、Attack Machine、Spark Blaster、Triple Laser、Energy Cannonade 的倍率；Rush Quake 與 Rush Strike 算近戰；Defense Machine 加 DEF、RES；Two-Axe Defending 拿雙手斧時減體型傷害；Manufacture Machine 開製作清單，固定成功、一次做 7 + 等級個；四種 ABR 召喚（AI_ABR，能力值依主人和 ABR Mastery 算，同種一次一隻，普通魔物會攻擊它們） | —（2026-12-15 第二輪：血條封包 ZC_SUMMON_HP_INIT／UPDATE 和 castend 的數量上限都補了，見下方〈技能缺口第二輪〉；更早補上 ABR 魔物的 5 個技能〔`SummonedMobSkills.cs`：Battle Buster、Dual Cannon Fire、Infinity Buster 的倍率，Mother Net 的 Net Repair 回主人 10% HP、Net Support 回 3% SP〕和 SC_ABR_INFINITY 讓 Attack Machine 免道具） |
| Shadow Cross（四轉） | `Skills/ShadowCrossSkills.cs`：Savage Impact（跳到目標旁，從 Cloaking Exceed 出手多打 2 下）、Eternal Slash（每用一次 SC_E_SLASH_COUNT 加 1，最多 5，就是打擊次數）、Shadow Stab（解除隱身）、Impact Crater（拿拳刃才會爆擊）、Fatal Shadow Crow（跳到目標旁，命中時上 SC_DARKCROW）、Cross Slash、Dancing Knife（每 300 ms 打一次身邊敵人）的倍率，Shadow Exceed 中倍率提高；Savage Impact 與 Fatal Shadow Crow 算近戰；Potent Venom 無視 RES；Shadow Sense 加 FLEE 與短劍、拳刃的 CRIT；Savage Impact、Eternal Slash、Cross Slash、Impact Crater 的爆擊率減半（同一條規則也補上 GC_CROSSIMPACT 和 ASC_BREAKER） | —（Shadow Scar 換地圖後的計時 2026-12-15 補上，見〈第 3 段技能收尾〉） |
| Biolo（四轉） | `Skills/BioloSkills.cs`：四種 Acidified Zone 與 _ATK 的倍率；打到玩家時在對方腳下留一個酸化區，魔物站進去會被 _ATK 打；Research Report 中倍率 +50%，打無形和植物再 +50%，酸化區少用 1 個道具；Dust Explosion、Explosive Powder（變 5 下）、Mayhemic Thorns（變 4 下）、Mystery Powder（給自己 SC_MYSTERY_POWDER）的倍率；四種 Bionic 召喚（AI_BIONIC，能力值依主人和 Bionics Mastery 算，Hell Tree 另加 HP 與 ATK，普通魔物會攻擊它們）；Bionic Pharmacy 開製作清單，固定成功、一次做 10 + 等級個；The Whole Protection 保護身上有穿的武器、盾、鎧甲、頭盔，組隊時範圍內隊友也有；Advance Protection 沒穿影子裝備就失敗、不扣消耗 | —（2026-12-15 第二輪：血條封包和 castend 的數量上限都補了；更早補上 BO_WOODEN_ATTACK、BO_WOODEN_THROWROCK，rathena 沒給它們狀態，施放後沒有效果；BO_HELL_HOWLING、BO_HELL_DUSTY、BO_FAIRY_DUSTY 在 rathena 只有 skill_db 列，沒有程式） |
| Hyper Novice（四轉） | `Skills/HyperNoviceSkills.cs`：Double Bowling Bash（目標越多打越多下，給自己 SC_HNNOWEAPON）、Mega Sonic Blow（目標 HP 低於一半時倍率加倍）、Shield Chain Rush、Spiral Pierce Max（依體型加倍率）、Jupitel Thunderstorm、Hell's Drive、Napalm Vulcan Strike 的倍率，倍率都加上 Self Study；Meteor Storm Buster 先落一次，再依 Duration2 陸續落隕石（隨機 ±4 格，遇 Land Protector 跳過）；Ground Gravitation 與 Jack Frost Nova 先打一次再留地面單位，遇 Land Protector 失敗、不扣消耗；SC_GROUNDGRAVITY 與 SC_SHIELDCHAINRUSH 讓目標多受 10% 傷害並變慢；Breaking Limit 加武器技能傷害、Rule Break 加魔法技能倍率；Overcoming Crisis 加 P.ATK、S.MATK 與 Max HP，再補滿 HP | rathena 沒有 Hyper Novice 版的 Self Destruction，所以不做；Ground Gravitation 與 Jack Frost Nova 在 rathena 的 timerskill 分支什麼都不做，這裡也沒有 |
| Sky Emperor（四轉） | `Skills/SkyEmperorSkills.cs`：Rising Sun 打完依序進入 SC_RISING_SUN、SC_NOON_SUN、SC_SUNSET_SUN；Rising Moon 依序進入 SC_RISING_MOON、SC_MIDNIGHT_MOON、SC_DAWN_MOON，再打自己周圍；Noon Blast、Sunset Blast、Midnight Kick、Dawn Break 沒有對應的日月階段或 SC_SKY_ENCHANT 就不能放（USESKILL_FAIL_CONDITION），Midnight Kick 和 Dawn Break 在月階段或 Sky Enchant 中加倍率；Noon Blast 和 Sunset Blast 只在對應的日階段或 Sky Enchant 中會爆擊；Sky Sun、Sky Moon 的倍率；All in the Sky 讓玩家目標的 AP 歸零、自己移到目標位置，對人型與惡魔打 3 下，不套等級修正；Star Light Kick 走到目標旁邊再踢，算近戰；Enchanting Sky 給 SC_SKY_ENCHANT 並結束所有日月階段。日月狀態互斥照 status.yml 的 Fail／EndOnStart。Twinkling Galaxy 在自己腳下放銀河單位，每 500 ms 在範圍內隨機一格落星；Star Burst 和 Star Cannon 要站在自己的銀河範圍內才能放（否則 USESKILL_FAIL_NEED_TWINKLING_GALAXY），放了就收掉銀河和它剩下的落星。Star Burst 給目標 SC_STAR_BURST，每 300 ms 在目標腳下放一次 Star Burst 單位；Star Cannon 把銀河換成砲擊範圍，每次落 等級 / 4 + 1 顆。War Book Mastery 拿書時每級 +3 HIT | Star Burst 找不到銀河時，rathena 設 SKILL_NOCONSUME_REQ；這個技能沒有道具消耗，這裡沒照做，結果一樣 |
| Night Watch（四轉） | `Skills/NightWatchSkills.cs`，掛鉤在 `Skills/ExpandedJobHooks.cs`：Basic Grenade、Grenades Dropping（每隔一段時間在隨機位置放短暫的地面單位）、Grenade Fragment（SC_GRENADE_FRAGMENT_1～6 決定手榴彈屬性）、Hasty Fire in the Hole（同一處炸三次，範圍一次比一次大）、Mission Bombard（先炸一次，留下單位，之後陸續隨機轟炸）、Only One Bullet、Spiral Shooting、The Vigilante at Night、Wild Fire、Wild Shot、Midnight Fallen 的倍率（依槍種不同）；Magazine for One 讓格林機槍多打 4 下並多扣彈；Intensive Aim 每 0.5 秒累積一層，最多 10 層，加 BATK、HIT、CRIT，下一發瞄準射擊用掉層數；Hidden Card 加 P.ATK 和遠距傷害；Grenade Mastery 加 CON；Auto Firing Launcher 普攻後依等級機率自動丟手榴彈；槍技共用的規則：不會爆擊、無視 DEF、算遠距 | 手榴彈的投擲動畫封包只用一般的地面技能效果 |
| Gunslinger／Rebellion | `Skills/GunslingerSkills.cs`、`Skills/RebellionSkills.cs`：GS_ 和 RL_ 的主動技能都有了。Glittering／Rich's Coin 加硬幣，Fling 用掉硬幣並降防；Triple Action、Bulls Eye（對野獸和人形 +400%，可能昏迷）、Tracking、Rapid Shower、Dust、Desperado（Fallen Angel 中加倍）、Full Buster、Spread Attack、Ground Drift 照 rathena 的倍率；Chain Action 和 E-Chain 讓普攻變多段，觸發後可以用 Quick Draw Shot。Madness Canceller 再放一次會關掉；Gatling Fever、Increasing Accuracy、Adjustment 改 ASPD、HIT、FLEE、ATK。Rebellion：Mass Spiral、Bind Trap（Flicker 可以引爆）、Shatter Storm（可能弄壞頭飾）、Crimson Marker（每人最多 3 個目標，標記結束就空出位置）、Dragon Tail（打自己標記的目標加倍）、Howling Mine（Flicker 引爆時改火屬性、會燒傷）、Fallen Angel、Round Trip、Fire Rain（從施放者往外每 80 ms 一排）、Anti-Material Blast、Slug Shot（依體型加倍率，距離超過 3 格命中下降）、Hammer of God（依用掉的硬幣加倍率）；Heat Barrel、Platinum Alter、B-Trap 的狀態數值。2026-12-12 補上：Crimson Marker 用 ZC_C_MARKERINFO（0x09c1）把目標標在施放者的小地圖上，開始時、每秒、結束時各送一次（結束時座標 -1）；Round Trip 的目標沒被推滿 3 格（撞牆或推不動）時，過一個攻擊動作再吃一次 RL_R_TRIP_PLUSATK；Fire Rain 每一排有 15 + 5 × 等級 % 的機率清掉範圍內標了 RemovedByFireRain 的地面單位；Heat Barrel 的 ATK 倍率、固定詠唱縮短和固定 ASPD；Platinum Alter 的護盾，以及裝上三種子彈其中一種就能放（沒裝送 MSI 2558）；Anti-Material Blast 讓目標受到的無屬性傷害加 10 × 等級 %。Gunslinger 一系缺硬幣時改送 USESKILL_FAIL_COINS（85），不再送 Spirits（skill.cpp:9302-9306）。實測時 GS_ 技能「server 沒回應」查過了：技能都有學到，是請求落在上一招的動作延遲裡（施放開始時 canact = amotion，unit.cpp:1962、1972），rathena 預設 display_skill_fail: 2 不顯示 SKILLINTERVAL（pc.cpp:2170-2171、clif.cpp:6011），所以本來就不回；打開 @showdelay 才會收到。Gatling Fever 的 ASPD 上限寫在 status_calc_aspd_rate（status.cpp:8441），Renewal 的玩家不走這段（status.cpp:6393-6395），所以不用移植 | —（SC_H_MINE 掉在地上的地雷在 2026-12-15 補上，見〈技能最後一批〉；多帶一發子彈和換彈藥結束 Platinum Alter 2026-12-15 補上） |
| Ninja／Kagerou／Oboro | `Skills/NinjaSkills.cs`、`Skills/KagerouOboroSkills.cs`，戰鬥與狀態的掛鉤集中在 `Skills/NinjaGunHooks.cs`。符咒（`SpiritCharms`）：最多 10 張，換屬性會清掉舊的，時間到自動消失，用 ZC_SPIRITS_ATTRIBUTE 通知；10 張同屬性時，普攻和武器屬性技能改成符咒屬性；Shinkiro 的 Four Colors Charm 也改用它。NJ_：Shuriken、Kunai、Huuma（範圍）、Throw Zeny（傷害多少就扣多少 Zeny）、Tatamigaeshi（擋遠距離武器攻擊）、Kasumikiri、Shadow Jump、Kirikage、Utsusemi／Mirror Image（擋幾次武器攻擊）、三種火、三種水、三種風忍術（符咒會加倍率）、Suiton（敵人在範圍內減速、扣 AGI，離開就解除）、Nen、Issen。KO_／KG_／OB_：Yamikumo、Cross Slash（跳到目標身後，被標記的目標多吃等級 × 基本等級）、Soul Cutter（解除靈魂連結並加倍率）、Kunai Explosion、Kunai Splash、Rapid Throw、Swirling Petal、Makibishi、Meikyousisui（每秒回 HP／SP，40% 擋攻擊）、Zanzou（分身，Shinkiro 也用這個）、Kyougaku（降全屬性）、Jyusatsu、四種符咒技能、Kaihou（符咒變魔法攻擊）、Zenkai（符咒變地面單位，依屬性給異常狀態）、Genwaku（交換位置並混亂）、Izayoi、Kagehumi（揭露周圍隱身的玩家）、Kyomu、Kagemusya（普攻機率兩下、技能倍率 +20%、每秒扣 SP）、Zangetsu、Oborogensou、Akaitsuki。2026-12-12 補上：死亡時清掉符咒（pc.cpp:9912-9913），離開 server 時也清（unit_free，unit.cpp:3985）；同一個 server 內換地圖照 rathena 保留，剩下的時間帶到新地圖重新計時；Kyomu 讓詠唱結束時有 25% 失敗，帶著它的人也不會反射傷害；Kagehumi 期間不能用 IgnoreKagehumi 的技能（Hiding、Teleport 等）；Akaitsuki 讓 Heal、Highness Heal、Coluceo Heal、Sanctuary、Epiclesis、Renovatio 的治療變成傷害；SC_GENSOU 把魔法傷害的一半轉給目標 2 格內的一個敵人；SC_ZENKAI 在武器屬性相同時 equip ATK +200；AI_ZANZOU 分身除了主人那一方，誰都能打 | —（unit_changetarget、Kyougaku 的外觀在 2026-12-15 補上；Akaitsuki 對 NPC_CHEAL 早就有，Apple of Idun 在 Renewal 沒有地面單元，見〈技能最後一批〉） |
| Shinkiro／Shiranui（四轉） | `Skills/ShinkiroSkills.cs`：Melt Away（範圍攻擊後往施放方向滑開，上 SC_SHADOW_CLOCK）、Infiltrate（跳到目標身後出手，算近戰）、Nightmare Erasion（解除周圍敵人的 SC_NIGHTMARE）、Mirage（放分身，最多 ActiveInstance 個，上 SC_SHINKIROU_CALL）；Four Colors Charm（要有 10 張同屬性符咒，給對應的 CHARM_POWER 狀態，符咒不會用掉）；分身會跟著重放 Kunai Distortion、Shadow Dance、Darkening Cannon（傷害 × 3/10）；Shadow Hunting、Shadow Dance、Shadow Flash、Huuma Shuriken Grasp（留單位）、Construct（直線攻擊，路上的 Grasp 單位會爆炸）、Kunai Distortion、Rotation、Refraction（把自己的 Distortion 單位換成 Refraction 單位）、四種砲（身上有對應屬性的 CHARM_POWER 狀態時加倍率）、Darkening Cannon、Shadow／Kunai Nightmare（目標有 SC_NIGHTMARE 時倍率 1.5 倍並解除）、Dark Dragon Nightmare（目標還有 SC_NIGHTMARE 就再打一次火屬性）；SC_SHADOW_CLOCK 加移速、受到的物理與魔法傷害減 15%；Huuma Shuriken 用彈藥屬性 | —（`MoveGroup` 的 m_flag 與進出效果 2026-12-15 補上，見〈第 3 段技能收尾〉） |
| Taekwon／Star Gladiator | `Skills/TaekwonSkills.cs`，掛鉤集中在 `Skills/TaekwonHooks.cs`：四種架式（Ready Storm／Down／Turn／Counter）在普攻時機率開出對應踢技的連技視窗，踢完就關；Jump Kick 由 Dodge 閃過遠程攻擊後觸發；Run（每步檢查前方格子，撞牆停下，有 Spurt 時加 STR 10）、High Jump（noteleport 地圖原地跳）、Seven Wind（依等級給武器屬性，含 Shadow／Ghost Weapon）、Mission（隨機指定魔物）。Star Gladiator 的日月星判斷照 rathena：一年中第偶數天是太陽、奇數天是月亮、5 的倍數是星星；Feel 用 ZC_STARPLACE 問、CZ_AGREE_STARPLACE 存（PC_FEEL_*），Hate 存在 PC_HATE_MOB_*；Warm 放地面單位，Comfort、Fusion（要有 Soul Link）照當天的地圖給狀態。Feel 存的是 db/map_index.txt 的地圖索引，跟 rathena 一樣（`Data/MapIndexDb.cs`），副本地圖沒有索引，不能 Feel。被動：TK_POWER 讓普攻和技能的基礎傷害 +20% × 等級；SG_DEVIL 在 Star Emperor 或 Job 等級滿時加 ASPD；SG_KNOWLEDGE 登入時人在 Feel 過的地圖就上狀態，負重 +10% × 等級；SG_FRIEND 讓隊伍裡的 Monk 和 Star Gladiator 互相提高 Triple Attack／Counter Kick 機率；SG_*_BLESS 打 Hate 指定的魔物（Miracle 期間任何魔物都算星星）時加經驗；Mission 的擊殺數在魔物死亡時累加，滿 100 換新魔物。死亡計數照 rathena 存在角色變數 PC_DIE_COUNTER（`Status/DieCounter.cs`）：rathena 的 char 表沒有這個欄位，所以不加 migration；Job 70 以上沒死過的 Super Novice 全能力 +10，Soul Link 有 1% 機率把計數歸零。rathena 沒有跆拳道的死亡計數規則。排行者的連踢、全技能樹和 HP／SP 見下面「名聲排行」 | SG_*_ANGER 在 RENEWAL 沒有效果：它加在 wd.damage 上（battle.cpp:4688-4705），玩家的傷害之後會從 ATK 各部分重算（5525）把它蓋掉。taekwon_mission_mobname 1 與 Fusion 的必中、無視 DEF、扣 HP 在 2026-12-15 補上，見〈其他職業技能收尾〉 |
| Soul Linker | `Skills/SoulLinkerSkills.cs`：每個職業的 Soul Link（SC_SPIRIT 的 val2 記哪一種，不合職業就失敗；SL_HIGH 只給 70 級以下的一轉進階職業並加能力值）、Kaahi（被普攻時先扣 SP 補 HP）、Kaupe（機率擋攻擊）、Estin／Estun／Esma（Esma 要在 SC_SMA 期間）、Eswoo／Eske／Eska；allow_es_magic_pc 關閉時 Es 系魔法打玩家會自己暈。SL_KAINA 加 Max SP 30 × 等級，Base 70 以上時 Es 系 SP 消耗變少。各職業連結的效果：Soul Link 期間技能樹多出該職業的連結技能（KN_ONEHAND、BS_ADRENALINE2 等，等級 1、不存檔、不能點），Bard／Dancer 連結給異性的合奏歌 10 級；Priest 連結讓 Holy Light 傷害和 SP 都變 5 倍；Monk 連結讓 Chain Combo 等連段技能只扣 2 SP、Raging Thrust 變成範圍攻擊、Fury 期間照常回 SP；Rogue 連結見 Stalker 那列，也不會被 Dispel | Kaizel 和 Kaite 原本就在 `Battle/DeathRevive.cs`、`Battle/MagicReflect.cs` |
| Star Emperor（SJ_） | `Skills/StarEmperorSkills.cs`：四種架式、日月星之光、Full Moon Kick、New Moon Kick（每秒扣 1 SP）、Flash Kick（星印記）、Solar Burst（Prominence Kick 後的連技）、Falling Star（普攻後自動施放）、Star Emperor Advent、Nova Explosion（misc 傷害）、Gravity Control（落下時依重量扣血）、Book of Creating Star（每 500 ms 打一次）、Book of Dimension（Dimension 期間擋傷害）；只能在 PvP／GvG 地圖用的技能會先檢查地圖；Prominence Kick 每一下都是火屬性（prominencekick.cpp 的 modifyElement） | — |
| Soul Reaper（SP_） | `Skills/SoulReaperSkills.cs`：靈魂球 `SoulBalls`（Add／Del／Send，最多 20 顆，用 ZC_SOULENERGY 通知，數量變動時更新 SC_SOULENERGY；GM 指令和 Soul Ascetic 也用這組）、需要靈魂球的技能在施放前檢查並扣掉、四種 Soul（Golem／Shadow／Falcon／Fairy）、Curse Explosion（目標有 Soul Curse 時倍率較高）、Soul Curse、Espa → Eswhoo 的連段、Esha、Soul Unity（隊伍最多 5 + 等級人，每 3 秒在 11 格內回血）、Soul Division、Soul Revolution、Soul Collect（每段時間加一顆靈魂）、Soul Explosion（要有 Soul Link 且 HP 10% 以上）、Kaute（HP 低於 30% 失敗）、SC_SOULREAPER 被打時機率加靈魂；四種 Soul 狀態的加成在 `TaekwonHooks.cs`：Golem 加 DEF／MDEF，Shadow 加 CRIT 和 ASPD，Falcon 加 WATK 和 HIT，Fairy 加 MATK 並縮短變動詠唱 | SC_SOULDIVISION 的 val2（延遲）在 rathena 設了但沒有地方讀，這裡也不做 |
| Soul Ascetic（SOA_，四轉） | `Skills/SoulAsceticSkills.cs`：靈魂球沿用 `SoulBalls`。Soul Gathering 要在 SC_SOULCOLLECT 中才能放，直接補滿 20 顆；Exorcism of Malicious Soul 施放前檢查靈魂球，放的時候全部用掉，倍率乘上用掉的顆數（目標有 Soul Curse 或自己有 SC_TOTEM_OF_TUTELARY 時再加）。符咒的五個階段：Blue Dragon 給 SC_T_FIRST_GOD，White Tiger、Red Phoenix、Black Tortoise 在前一階段中依序升到第二、三、四階段，Circle of Directions and Elementals 要第四或第五階段才能放，放了進入第五階段（S.MATK +5 × 等級，五個符咒攻擊另加倍率）；Four Bearing God 依階段打 2～7 下。Black Tortoise 的地面單位以施放者為傷害來源。Talisman of Protection 依 Talisman Mastery、等級、INT、CRT 算出治療量，每 3 秒補一次，施放者離線、死亡、換地圖或不同隊就停；Warrior、Magician、Five Elements 只給右手有武器的玩家（P.ATK、S.MATK、四屬性與無屬性傷害加成）。Totem of Tutelary 同一人只能有一個場地（會清掉自己的 Volcano 等元素場地），每 2 秒補站在上面的玩家 HP、SP；Soul of Heaven and Earth 補滿隊友 SP，加近遠距物理傷害 5 + 2 × 等級 %，有圖騰時另給 AP。Soul Mastery 加 SPL | SC_TOTEM_OF_TUTELARY 的 CalcFlags Regen（rathena 的 status.cpp 沒有對應的回復計算）；Heaven and Earth 加的 magic_atk_ele 由 `MagicAttack.MagicAtkEleFix` 套用 |
| Summoner（Doram，SU_） | `Skills/SummonerSkills.cs`：植物、動物、海洋三系主動技能都有了，包括 Catnip Meteor（隨機格子落下，持有道具時改用會詛咒的 METEOR2）、Silvervine Root Twist（每秒追打一次）、Lunatic Carrot Beat（持有道具時改用會暈眩的 2 號）、Tuna Party（護盾先吃傷害）、Stoop（傷害 -90%，被擊退就解除）、Bite Scar、Fresh Shrimp（定時回血）、隊伍增益（Bunch of Shrimp、Hiss、Purring、Meowmeow、Shrimp Party）；Spirit of Land／Life／Sea 對各技能的加成。被動：Power of Land 加 INT 20，植物系點滿 20 級再加 MATK 20%；Power of Life 加 CRIT 20、HIT 20、FLEE 20，動物系滿 20 級時遠距攻擊 +20%；Power of Sea 加 Max HP 1000、SP 100 和治療量 10%，海洋系滿 20 級再加 HP 3000、SP 300、治療 20%；Spritemable 加 HP 1000、SP 100；Soul Attack 加 14 格射程，普攻算遠距，遠程武器改用 STR 算。學會 Spritemable／Soul Attack 就一直掛著對應狀態，技能沒了就拿掉。SC_SHRIMP 加 ATK／MATK 比率，SC_CATNIPPOWDER 改 MATK 比率，Spirit of Sea 讓 Tuna Belly 的冷卻扣掉持續時間；SC_NYANGGRASS 讓玩家的 DEF／MDEF 變 0，其他單位減半 | —（Hyun Rok 屬性與 SC_COLORS_OF_HYUN_ROK_BUFF 的倍率早就由 `SpiritHandlerSkills.Element`／`MeteorBonus` 處理，2026-12-15 盤點時確認） |
| Spirit Handler（四轉） | `Skills/SpiritHandlerSkills.cs`，掛鉤在 `Skills/ExpandedJobHooks.cs`：Chul Ho Sonic Claw、Howling of Chul Ho（打完上 SC_HOGOGONG）、Hogogong Strike（只打身上有 SC_HOGOGONG 的敵人）、Chul Ho Battering、Hyun Rok Cannon、Hyun Rok's Breeze（地面單位）、Hyun Rok Spirit Power 的倍率；有對應的 Commune 技能或 SC_TEMPORARY_COMMUNION 時倍率與範圍再加。Colors of Hyun Rok 1～6 級決定 Hyun Rok 技能和 Catnip Meteor 的屬性，7 級全部解除；Ki Sul Water Spraying（治療量照 INT、CRT 與等級）、Marine／Sandy Festival（加特性能力值）、Ki Sul Rampage（每秒給周圍隊友 AP，被擊退就結束）、Blessing of Mystical Creatures（不能給自己和 Doram，結束後上冷卻用的減益）、Temporary Communion（沒學任何 Commune 技能就失敗）；Chul Ho Sonic Claw 要學了 Commune with Chul Ho 或身上有 SC_TEMPORARY_COMMUNION 才會爆擊（battle.cpp:3121-3125） | — |

- **第二次技能比對後的修正**（2026-12-12，測試在 `Sweep3FixTests.cs`，細節見技能案例對照 5.2（未公開））：選單只擋其他選單（clif.cpp:12951-12957）；技能樹依性別取職業、讀得到 Supernovice 樹（pc.cpp:2893-2994、script_constants.hpp:70）；CZ_CANCEL_LOCKON（0x0118）停止連續攻擊（clif.cpp:12580-12584）；隱匿中只能用 AllowWhenHidden 的技能（status.cpp:2204-2208）；`sc->lastEffect` 只在受傷解除 opt1 狀態後擋 10 ms（status.cpp:10220-10224、15670-15680）；GC_PHANTOMMENACE 先送 DMGVAL_IGNORE 的 ZC_NOTIFY_SKILL（phantommenace.cpp:29-34）。

## 傭兵技能（2026-12-14）

`Core/Skills/MercenarySkills.cs` 移植了傭兵的 41 個技能（8201～8241，rathena `skills/mercenary/*.cpp`）。rathena 的 server 端沒有傭兵 AI，技能都是 client 的 Lua AI 或傭兵技能視窗用 CZ_USE_SKILL2／CZ_USE_SKILL_TOGROUND2 送技能 ID 要求施放。

- **技能表**：`MercenaryDb` 讀 `mercenary_db.yml` 的 `Skills`（mercenary.cpp:899-933）。叫出傭兵時送 ZC_MER_SKILLINFO_LIST（0x029d）給主人。
- **施放流程**：`UnitSkill.RequestId`／`RequestPos` 收到 8201～8241 時轉給傭兵（clif.cpp:12818-12868）。流程依序是 skill_isNotOk_mercenary（冷卻，再看主人能不能用技能）、skill_check_condition_mercenary（HP／SP 從傭兵扣，道具從主人扣；MS_MAGNUM 要 HP 但不扣），最後在 castend 做 skill_blockmerc_start。MA_REMOVETRAP 的距離從主人算（unit.cpp:2359-2361）。
- **冷卻**：`Mercenary.SkillCooldowns`（md->scd）會送 ZC_SKILL_POSTDELAY。`@resetcooltime` 也會清傭兵的冷卻（skill_blockmerc_clear，atcommand.cpp:1188-1195）。存檔時把還在跑的冷卻以剩餘毫秒寫進 `skillcooldown_mercenary`（`db/migrations/0019_skillcooldown_mercenary.sql`，mercenary.cpp:234-259），重登後傭兵出現時再套回去（mercenary.cpp:416-419）。
- **個別技能**：攻擊類有 Bash、Magnum Break、Bowling Bash、Double Strafe、Arrow Shower、Arrow Repel、Focused Arrow Strike、Pierce、Brandish Spear、Spiral Pierce（跟 LK 共用倍率）、Crash；陷阱有 Skid Trap（val1 存施放者位置）、Land Mine、Sandman、Freezing Trap、Remove Trap；狀態類有 Parrying、Reflect Shield、Berserk、Defender、Auto Guard、Quicken、Auto Berserk、Sight、Magnificat、Blessing、Increase AGI、Kyrie、Decrease AGI、Provoke、Lex Divina（延遲 1 秒沉默，已沉默就解除）、Mind Breaker（MER_INVINCIBLEOFF2，解除 SC_INVINCIBLE）、Estimation；治療類有六種解狀態技能和 Scapegoat（把傭兵 HP 給主人，傭兵死亡）。MA_SHARPSHOOTING 的爆擊 +300 跟 SN_SHARPSHOOTING 一樣處理（battle.cpp:3081）。
- **ML_DEVOTION**：傭兵只能守護主人。傷害轉給傭兵；傭兵的 Endure、Reflect Shield、Auto Guard 會分給主人（status.cpp:10855-10866、10955-10966、11298-11309）。守護結束時清掉 devotion_flag（status.cpp:13578-13594）。
- **狀態計算**：傭兵身上的狀態會算進能力值。`MercenaryPort.Recalc` 套用能力值、命中、迴避、防禦、移速，攻速則照 status_calc_aspd_rate 和 status_calc_fix_aspd 全部移植（status.cpp:8376-8530）。SC_MERC_QUICKEN 開始時 val2 = 300（status.cpp:11056-11058）。
- **自然回復**：傭兵跟玩家、精靈共用地圖的回復計時器。每次 HP 回 (MaxHP × VIT / 10000 + 1) × 6、SP 回 MaxSP × (INT + 10) / 750 + 1（status.cpp:5356-5362）；間隔是 natural_healhp_interval 的 4/3（預設 8 秒）和 natural_healsp_interval 的 3/4（預設 6 秒），走路時也會回。中毒、出血、Berserk 等狀態會停掉回復，Magnificat 讓 SP 回復加倍（status.cpp:5377-5465、15444-15600）。
- **Change Undead**：目標有 SC_CHANGEUNDEAD 時，MER_BLESSING／MER_INCAGI 改成打 1 點傷害、不給狀態（skill.cpp:2889-2892，AL_BLESSING、AL_INCAGI 和 CASH_ 版本的判斷也在同一處）。
- **Provoke 的 provoke_flag**：MER_PROVOKE 和 SM_PROVOKE 會在魔物身上記下挑釁者（provoke.cpp:38-42）。monster_ai 有 0x800 時，魔物會一直打挑釁者；換目標時清掉旗標，挑釁也會讓主動攻擊的魔物改成反擊模式（mob.cpp:1231-1238、1303-1307）。
- **後備 AI**：開啟 `CompanionServerAi` 時（不是 rathena 的功能，預設關），傭兵對主人的目標使用第一個可用的攻擊技能，條件是沒在冷卻、SP 夠、不用道具、在射程內，否則照舊普攻。
- 測試：`Core:Companions/MercenarySkillTests`（68 個）、`Integration:MercenarySkillWireTests`（含重登後冷卻還在）。實機：2026-12-14 在 F: 的 ro_server 副本上雇用 MER_ARCHER01，下令放 MER_AUTOBERSERK 和 MA_DOUBLE，也看到後備 AI 自己放 MA_DOUBLE。

跟 rathena 一樣不會發生的：MER_PROVOKE 的昏迷要看施放者是玩家（battle_check_coma 讀玩家的裝備加成），所以傭兵不會造成昏迷。MS_REFLECTSHIELD 已經在 skill_additional_effect 的排除清單裡（`Skills/ItemAutoEffects.OnAttack`），但 rathena 反彈時一律帶 CR_REFLECTSHIELD，這個項目實際上用不到。

擊殺獎勵（mercenary_killbonus，mercenary.cpp:453-457）：傭兵每殺滿 50 隻，除了忠誠度 +1，還會隨機得到 SC_MERC_FLEEUP／ATKUP／HPUP／SPUP／HITUP 其中一個，等級 1～5，持續 5 分鐘。FLEE、ATK、HIT 每級 +15，Max HP／SP 每級 +5%（status.cpp:11809-11816），HPUP／SPUP 開始時會補滿 HP／SP（status.cpp:13288-13293）。這些狀態只能給傭兵；同一種重複拿到時保留較高的等級，時間重新計算（status.cpp:10456-10462、10751-10757）。

## 魔物技能（2026-12-14）

魔物照 `mob_skill_db.txt` 放技能，對應 rathena `mob.cpp` 的 mobskill_use、mobskill_event、mobskill_delay 和相關的小弟函式。

- **資料**：`Data/MobSkillDb.cs` 讀 `db/re/mob_skill_db.txt`、`db/import/mob_skill_db.txt` 和 `db/mob_chat_db.yml`（mob.cpp:6320-6632），`mob_skill_rate` 為 0 時不讀。
- **選技能**：`Units/MobSkills.cs` 的 `Use` 涵蓋全部 MSC_* 條件、MST_* 目標（含 around1～8 找空格）、狀態篩選（anytarget、any、dead）、千分率、每列延遲、可否中斷、表情和 `mob_chat_db` 喊話。`monster_ai` 的 0x100（隨機起點）、0x200（只延遲那一列）、0x1000（失敗就試下一列）也照做。
- **觸發點**：
  - AI 每秒檢查一次，狂暴狀態依攻擊間隔（`MobAi.SubHard`）。
  - 走路中每格檢查（unit_walktoxy_nextcell）。
  - 被打時依 BF_SHORT／BF_LONG 觸發 closedattacked、longrangeattacked，有傷害時觸發 damagedgt、groundattacked，被技能打到觸發 skillused。站在別人的技能單元裡、單元計時器打到時也觸發 skillused（skill.cpp:7598-7599）。
  - 被玩家施法時觸發 casttargeted，cast sensor 會鎖定施放者。
  - 追不到或打不到時觸發 rudeattacked。
  - 生成和復活時觸發 onspawn。死亡時用 1 HP 跑一次 dead 狀態的技能，順序跟 rathena 一樣在清除狀態之前（status.cpp:1694、1729）。
  - 旁邊沒有玩家時有閒置技能（`mob_nopc_idleskill_rate`）。
- **NPC 技能**（`Units/MobSkills.cs`）：
  - NPC_SUMMONSLAVE、NPC_SUMMONMONSTER、NPC_DEATHSUMMON（mob_summonslave；小弟繼承主人的移速與模式）
  - NPC_CALLSLAVE（mob_warpslave）
  - NPC_METAMORPHOSIS、NPC_TRANSFORMATION（mob_class_change；`monster_class_change_full_recover`）
  - NPC_EMOTION、NPC_EMOTION_ON（SC_MODECHANGE 改模式）
  - NPC_RANDOMMOVE、NPC_SPEEDUP（trickcasting）
  - NPC_RUN、NPC_RANDOMMOVE 設 `can_escape`：逃跑途中受傷不會停下（unit.cpp:2019-2024），走到終點才清掉（unit.cpp:643-646）
  - NPC_TALK、NPC_ALLHEAL
  - NPC_IMMUNE_PROPERTY：等級 1～10 對應一種屬性，該屬性的攻擊打不出傷害（battle.cpp:1305-1378）
  - SC_MAXPAIN：被近戰、雜項或魔法打到時記下傷害，用 NPC_MAXPAIN_ATK 回打攻擊者，傷害是記下的數值乘等級／10（battle.cpp:5350-5355、5704-5716，skill.cpp:2883-2889）
  - NPC_REBIRTH（SC_REBIRTH）
- **NPC 傷害與狀態技能**：在 `Skills/NpcAttackSkills.cs`、`Skills/NpcAttackSkills2.cs`、`Skills/NpcStatusSkills.cs`，每個技能的 rathena 位置寫在檔頭。
- **小弟**：主人死亡時小弟跟著死（mob_deleteslave）。主人傳送時小弟一起過去，魔物用 AL_TELEPORT 也走 unit_warp。
- **撿物**：MD_LOOTER 的魔物在 `loot_range` 內找地上的物品走過去撿，最多 10 個，滿了丟掉最早撿的（`monster_loot_type`、`monster_loot_search_type`）。死亡時跟掉落物一起吐出來，沒有發獎勵的死亡也會吐。
- **bClassChange**：武器打到非 BOSS 魔物時，照機率變成枯樹枝群組（MOBG_BRANCH_OF_DEAD_TREE）的魔物（skill.cpp:1578-1585）。
- **其他**：SC_INVINCIBLE 的攻速走魔物的 aspd_rate（`StatusChangeCalc.ApplyMob`，status.cpp:6418-6430）；NPC_REVENGE 設 `provoke_flag`；SD_PREAMBLE 的假封包改由 `SkillAttack.ForEachInArea` 統一送給範圍內第一個目標（skill.cpp:3341-3345），NPC_WIDE* 系列、NPC_SPLASHATTACK、MC_CARTREVOLUTION 等都會用到。
- 實機紀錄在 PRD（未公開） §14.6〈魔物技能實機紀錄〉。實機找到兩個錯：Cookie 把自己算成補血的隊友、NPC_COMBOATTACK 的詠唱封包送出屬性 12，兩個都修好了。
- 測試：`Core:MobSkillTests`（14 個：資料讀取、狀態編號、MVP 出生召小弟與小弟陪葬、低 HP 補血、滿血不補、Fabre 變 Pupa、class change 拒絕同編號、Poring 撿物與死亡吐出、補隊友不算自己、詠唱封包屬性、屬性免疫、Max Pain 回打、Invincible 攻速、逃跑不被打停），以及 `Core:NpcAttackSkillTests`、`Core:NpcStatusSkillTests`。

### 玩家外觀魔物、clone 與撿物標記（2026-12-14 第二輪）

- **mob_avail.yml**：`Data/MobAvailDb.cs` 讀 `data/import/db/mob_avail.yml`，在 mob_db 和 pet_db 之後載入（mob.cpp:5881-6204、7214）。Sprite 可以寫 JOB_*、NPC 外觀常數（有沒有 `JT_` 都可以）或魔物 AegisName。性別、髮型、髮色、衣服顏色、武器、盾、頭飾、披風只能配職業外觀；髮型和顏色超出 battle 設定的範圍時改用最小值。PetEquip 要那隻魔物在 pet_db 裡。Options 會略過手推車（NEW_CARTS），最後拿掉隱藏類的選項。repo 裡沒有這個檔，要用時自己放進去。
- **生成封包**：`Mob.Idle` 照 clif_set_unit_idle／clif_spawn_unit 送出外觀欄位。外觀是職業時 objecttype 是 0（PC_TYPE），AI_ABR 是 0xd，AI_BIONIC 是 0xe，其他還是 5（clif.cpp:350-363）。body 是 look[LOOK_BODY2]，一般魔物送 0，跟 rAthena 一樣。effectState、bodyState、healthState、virtue 也照魔物的狀態送。mob_avail 的 Options 在生成時寫進 sc.option（mob.cpp:1209-1211）。
- **玩家外觀魔物的行為**：撿東西時送 `ZC_NOTIFY_ACT` type 1，並給一個 amotion 的動作延遲（mob.cpp:2126-2131）。死亡時馬上送 VANISH type 1，3 秒後再送 type 0（mob.cpp:3627-3630）。變身（mob_class_change）時，新外觀如果是職業就不送 `ZC_NPCSPRITE_CHANGE`，並丟掉自己的外觀複本。
- **setunitdata／getunitdata**：UMOB_SCOPTION、SEX、CLASS（讀外觀）、HAIRSTYLE、HAIRCOLOR、HEADBOTTOM、HEADMIDDLE、HEADTOP、CLOTHCOLOR、SHIELD、WEAPON、ROBE、BODY2 都接上了。改外觀時魔物會先複製一份自己的外觀（mob_set_dynamic_viewdata），再送 `ZC_SPRITE_CHANGE2`；武器和盾一起送成 LOOK_WEAPON。
- **clone**：`Units/MobClones.cs` 移植 mob_clone_spawn。名字、等級、外觀、選項來自玩家。狀態取玩家的 base_status：ro_server 沒有另外存，所以把玩家的狀態異常先拿開、重算一次 status_calc_pc。ATK 改成 dex～dex+atk；模式是玩家的基本模式（0xB7FF），flag 1 拿掉撿物，指定 mode 時用指定值。技能從技能樹由高編號往低取，最多 50 個，分類和機率照 mob.cpp:4633-4765（支援技能會多出兩列一樣的「對自己用」，rAthena 也是這樣）。clone 的編號從 3999 起找空號，魔物消失時刪掉（死亡、時間到）。轉職會殺掉自己當主人的 clone（jobchange_killclone）。友善 clone（AI_ATTACK、沒有主人）只打一般魔物，不打玩家（battle.cpp:8101-8114）。另外：攻城的 guild 判斷把 clone 當玩家看（battle.cpp:2156），`maprespawnguildid` 只有開 `guild_maprespawn_clones` 才殺 clone，`getmonsterinfo` 和 `@monster` 用編號查時跳過 clone。
- **主人**：slave clone 會繼承主人的移速和模式（status_calc_mob 的 flag 8、32）。rAthena 用 map_id2bl 找主人，不限地圖，所以主人在別張地圖時，Game API 先到主人那張地圖讀它的移速和模式再生成。`slaves_inherit_mode` 的「照主人」分支現在也把玩家主人當成主動（玩家的基本模式含 MD_AGGRESSIVE）。
- **指令**：腳本 `clone`（`Commands/Clone.cs`，Game API `Monster.Clone`，0.27），GM `@clone`／`@slaveclone`／`@evilclone`（`Gm/GmCommands.Clone.cs`）。`@slaveclone` 會檢查 `atcommand_slave_clone_limit`（預設 25），數量用 Game API `Monster.CountSlaves`（mob_countslave，0.28）。`check_event` 改成跟 rAthena 一樣：空字串不警告，檢查的是 `::On`。
- **invincible.nodamage**：開啟時，有來源的傷害打到 SC_INVINCIBLE 只扣 1 HP（status.cpp:1556-1557，`Combat.StatusDamage`）。
- **撿到的物品**：死亡吐出的撿拾物品標成 `FloorItem.Looted`，一般掉落不標，測試可以分開看。rAthena 沒有這個標記。
- 測試：`Core:MobLookCloneTests`（18 個：base_status 不含狀態異常、主人在別張地圖時的繼承、mob_avail 讀取與錯誤、生成封包、死亡兩段清除、撿物封包與 Looted、clone 資料／模式／技能／生成／刪除／時間到／轉職、友善 clone 的敵我、invincible.nodamage 開關）、`Scripting:CloneCommandTests`（2 個）、`GameApi:MonsterApiTests.CloneSpawnsACopyOfTheCharacter`（含 `CountSlaves`），以及權限表一列。
- 實機紀錄在 PRD（未公開） §14.6〈玩家外觀魔物與 clone 實機紀錄〉。

還沒做的：
- 其他 NPC 技能的細節，見各檔頭。

## 技能缺口第二輪（2026-12-15）

接續上一輪四轉盤點剩下的項目。測試在 `SkillGapRound2Tests.cs`、`SkillDamageAdjustTests.cs`、`OtherSkillTests.cs`，生命體的在 `Companions/HomunSkillTests.cs` 後段。

- **skill_damage_db 與 battle_skill_damage**（`Data/SkillDamageDb.cs`、`Battle/SkillDamageAdjust.cs`）：讀 `db/skill_damage_db.txt` 和 import 檔，解析照 skill.cpp:16175-16236（數值限制在 -100～100000，同一技能後面的列蓋掉前面的）。套用點有四個：物理在吸血之前（battle.cpp:5264-5266）、魔法與雜項在 GvG 減傷之後（6273-6275、6693-6695）、反彈與 bReturn 也算（6879-6883）。地圖分一般、PvP、GvG、BG 和 `skill_damage` mapflag，限制區用 zone 位元。`skill_damage` mapflag 由 `NpcSetup.ApplyMapflags` 讀（npc.cpp:5550-5592），可以設全部技能或單一技能。rathena 附的檔案只有註解，所以預設沒有任何調整。
- **ABR／Bionic 血條**：新增 ZC_SUMMON_HP_INIT（0x0b6b）和 ZC_SUMMON_HP_UPDATE（0x0b6c）。召喚物出現時送給主人（clif.cpp:1735-1736），受傷和補血時更新（mob.cpp:2785-2788、3878-3881）。數量上限從 castbegin 移到 castend（skill.cpp:9447-9477），`SkillImpl` 因此多了 `CheckCastEnd` 掛鉤。
- **Shadow Scar**：每道傷痕各自一個計時器，最多 100 道，最後一道到期才結束狀態；每道讓受到的傷害 +3%（battle.cpp:1814-1815）。Enchanting Shadow 期間的攻擊有機率加一道，並送 ZC_TARGET_SPIRITS（0x0b68）。
- **Infiltrate**：出手前把施放者的 Shinkiro 分身移到身邊的空格（infiltrate.cpp:61-79），用新的 `SkillUnits.MoveGroup`（skill.cpp:12663-12753）。m_flag 和進出效果在〈第 3 段技能收尾〉補上。
- **Night Watch 手榴彈動畫**：查過 rathena，它也沒有專用封包，Grenades Dropping 連 poseffect 都跳過（skill.cpp:5432），ro_server 原本就一致，不用改。
- **KO_JYUSATSU**：機率公式本來就對，差在扣血。rathena 把 `hp * lv * 5` 塞進 int8 的 hp_rate，會截斷變號（illusiondeath.cpp:24、status.cpp:1905-1923），現在照做，所以有時扣當前 HP 的百分比，有時扣最大 HP 的百分比，有時不扣。
- **AM_REST、AM_CALLHOMUN**：補上 castbegin 檢查（skill.cpp:8701-8712）：休息要生命體在場且 HP 至少 80%，叫出要生命體不在場。sweep 的差異是判定方式的問題，rAthena 一樣判 FAIL(client)。
- **DK_SERVANT_W_PHANTOM**：早就照 unit.cpp:2437-2446 做好（`DragonKnightSkillTests` 有測），差異來自測試案例沒建模，伺服器不用改。
- **職業範圍外的技能**（`Skills/OtherSkills.cs`，新檔，rathena `skills/other/*.cpp`）：
  - 回城類：RETURN_TO_ELDICASTES、ALL_GUARDIAN_RECALL、ECLAGE_RECALL、ALL_NIFLHEIM_RECALL、ALL_PRONTERA_RECALL（1、2 級落點不同）、ALL_GLASTHEIM_RECALL、ALL_THANATOS_RECALL。先上冷卻用的狀態，再傳送到固定座標；目的地圖不存在就失敗且不扣道具。在 MF_NOWARP 地圖不能用（skill.cpp:863-882）。
  - ALL_ODINS_RECALL：跟 AL_TELEPORT 一樣，但 1、2 級的選單都有記錄點（skill.cpp:5502-5515），MF_NOTELEPORT 地圖不能用。
  - 只播動畫的 ALL_CATCRY、ALL_DREAM_SUMMERNIGHT、ALL_WEWISH；狀態類 ALL_ODINS_POWER（ATK、MATK +40 + 30 × 等級，DEF、MDEF -20 × 等級）、ALL_REVERSEORCISH、ALL_RAY_OF_PROTECTION、ALL_PARTYFLEE（沒有隊伍就失敗，隊友 FLEE +10 × 等級）。
  - ALL_BUYING_STORE 開收購商店視窗（5 格）；GM_SANDMAN 切換目標的 OPT1_SLEEP。
  - Eclage 的四種解狀態技能：ECL_PEONYMAMY、ECL_SADAGUI、ECL_SEQUOIADUST、ECL_SNOWFLIP。
- **生命體基本技能**（`Skills/HomunBasicSkills.cs`，新檔，rathena `skills/homunculus/*.cpp`）：HAMI_BLOODLUST、HFLI_FLEET、HFLI_SPEED、HLIF_CHANGE（RENEWAL 不補滿）、HLIF_AVOID 和 HAMI_DEFENCE（主人和生命體各上一次）、HVAN_CHAOTIC（依機率補自己、主人或打主人的敵人，先送 AL_HEAL 封包）、HFLI_SBR44（傷害基礎是親密度，打中後親密度降到 100）、HVAN_EXPLOSION（打周圍、親密度降到 100，1.5 秒後生命體死亡）。狀態數值照 status.cpp:11672-11732；SC_BLOODLUST、SC_FLEET 的 ATK 比率、SC_BLOODLUST 吸血、SC_AVOID 加速、SC_FLEET 攻速、SC_SPEED 迴避、SC_CHANGE 的 VIT／INT 和到期剩 10 HP／SP 都接上了。

還沒做的：
- ~~生命體狀態計算不套狀態異常~~、~~生命體 S 的 MH_ 技能~~、~~SBR44 的親密度下降時機~~：2026-12-15 已補，見下方〈生命體 S 技能〉。
- ~~腳本 `setmapflag` 對 MF_SKILL_DAMAGE 的參數~~、~~Shadow Scar 換地圖~~：2026-12-15 已補，見下方〈第 3 段技能收尾〉。
- client 端還沒處理 ZC_SUMMON_HP_INIT／UPDATE 和 ZC_TARGET_SPIRITS。
- 跳過 twRO 沒有的技能：ALL_EQSWITCH、ALL_EVENT_20TH_ANNIVERSARY、ALL_LIGHTHALZEN_RECALL、CASH_ASSUMPTIO／BLESSING／INCAGI、CG_LONGINGFREEDOM、ITEM_ENCHANTARMS、SM_SELFPROVOKE。TF_DOUBLE 只有 NPC 用，也沒做。

## 生命體 S 技能（2026-12-15）

程式在 `Skills/HomunSSkills.cs`（新檔），rathena 出處逐條寫在檔頭。測試在 `Companions/HomunSSkillTests.cs`（11 個）。

- **生命體的狀態計算會套狀態異常了**：`HomunculusPort.Calc` 最後呼叫 `ApplyStatusChanges`，對應 status_calc_bl_main 裡 BL_HOM 的分支。`StatusChangeCalc` 的 Derived、Batk、Watk、MaxHpRate、AspdBonus 對生命體也照算，狀態開始或結束時由 `StatusChange.Recalc` 重算，數值有變就送 ZC_PROPERTY_HOMUN。上一輪的 SC_DEFENCE、SC_CHANGE、SC_SPEED、SC_FLEET 放在生命體身上現在都會生效。主人移速改變時，設定了 HOMSET_COPY_SPEED 的生命體會跟著改。
- **33 個 MH_ 技能**全部接上 skill_factory：
  - 單體攻擊：Needle of Paralyze（附 SC_PARALYSIS）、Eraser Cutter、Sonic Claw（下數等於氣彈數）、Silvervein Rush、Midnight Frenzy、Stahl Horn（暈眩）、Twister Cutter、Needle Stinger、Glanzen Spies。
  - 範圍攻擊：Heilige Stange、Absolute Zephyr、Toxin of Mandara（降 RES）、Xeno Slasher（放單位、附流血）、Silent Breeze（MATK 下限依目標種類）、Heilige Pferd、Blazing and Furious（用掉全部氣彈）、The One Fighter Rises。
  - 給主人或自己的狀態：Pain Killer、Granitic Armor（結束時扣最大 HP 的 6% × 等級）、Pyroclastic、Tempering、Goldene Tone、Light of Regene（要親密度 Cordial 以上）、Overed Boost（FLEE 固定、ASPD 固定，結束時生命體飢餓度 -50、主人扣一半 SP）、Goldene Ferse、Angriffs Modus（每秒扣 100 HP、20 SP；兩者不能同時開）、Magma Flow。
  - Eleanor：氣彈（最多 15 顆，送 ZC_SPIRITS）、Style Change（戰鬥／格鬥兩種型態，出生、復活、突變時自動進戰鬥型態）、連技視窗（SC_COMBO，技能清單把可接的技能標成 INF 0x04）、Tinder Breaker（貼到目標身上，目標一移動就解除）、CBC、EQC（暈眩並解除 Tinder Breaker）。三個格鬥技照 battle.cpp:5695-5703 加固定傷害，不走倍率。打人或被打時依型態補氣彈。
  - Steinwand：在生命體和主人的格子各放一個 Safety Wall 型單位，給 SC_STONE_WALL（只加 DEF／MDEF，rathena 的擋傷害只看 SC_SAFETYWALL），走出牆外就解除。
  - Summon Legion：叫出 S_HORNET 等魔物，數量照等級，期限到了消失。
  - 檢查照 skill_isNotOk_hom：型態不對送 USESKILL_FAIL_STYLE_CHANGE_FIGHTER／GRAPPLER，氣彈不夠送 USESKILL_FAIL_SPIRITS，連技沒接上送 USESKILL_FAIL_COMBOSKILL，親密度不夠送 USESKILL_FAIL_RELATIONGRADE。
- **SBR44 的親密度下降**改在 skill_counter_additional_effect（`SkillImpl.ApplyCounterAdditionalEffects` 是新的掛鉤），所以要等延遲傷害真的打到才降。
- **SC_COMBO 的延遲**：skill_combo 只有 nodelay 是 0 或 2 時才多加 300 × combo_delay_rate ms（status.cpp:11537-11538），原本一律加，這次一起修正。

還沒做的：
- ~~Light of Regene 的復活~~、~~Overed Boost 對玩家 DEF 的影響~~、~~Magma Flow 的反擊延遲~~：2026-12-15 已補，見下方〈第 3 段技能收尾〉。
- 被動技能 MH_CLASSY_FLUTTER～MH_BLAZING_LAVA：rathena 加的值會被 status_calc_misc（status.cpp:5160）蓋掉，實際上沒效果，所以照樣不做。
- SC_PARALYSIS 的詠唱時間：skill_castfix_sc 只有 pre-renewal 會用，Renewal 不適用。
- 生命體 AI 不會自己使用這些技能：rathena 也沒有伺服器端的生命體 AI，技能由 client 的 AI 腳本送請求（見〈第 3 段技能收尾〉），照樣不做。
- 這次的東西都還沒用 `ro_client` 實機測過。

## 第 3 段技能收尾（2026-12-15）

接著〈技能缺口第二輪〉和〈生命體 S 技能〉剩下的伺服器項目做完。每項都有測試，測試檔頭或註解寫了 rathena 行號。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| Light of Regene 復活 | `Host/Network/MapServer.cs` 處理 CZ_STANDING_RESURRECTION（0x0292，`packets.yaml` 末尾新增一筆）。`HomunSSkills.Revive` 改成完整的 pc_revive_item：有 Token of Siegfried（IG_TOKEN_OF_SIEGFRIED）就用掉一個、HP／SP 全滿；沒有才看 SC_LIGHT_OF_REGENE，HP 回 val2%、SP 不回，狀態結束。重生計時中（PvP、戰場）和 SC_HELLPOWER 下不能用。兩種都送 ALL_RESURRECTION 4 級 | `clif.cpp:15783-15789`、`clif_packetdb.hpp:813`、`pc.cpp:10170-10200`、`itemdb.cpp:1508-1525` | `Core:HomunSSkillTests.Standing_resurrection_uses_a_token_first_then_light_of_regene`、`Integration:StandingResurrectionTests` |
| Overed Boost 對玩家 DEF | battle_calc_defense_reduction 裡，目標是玩家且有 SC_OVERED_BOOST 時，硬 DEF 乘上 val4（50）% | `battle.cpp:4776-4777` | `Core:HomunSSkillTests.Overed_boost_halves_a_players_hard_def` |
| Magma Flow 反擊 | 不再排到下一個 tick，在傷害計算裡直接呼叫 skill_castend_damage_id，跟 rathena 一樣共用 `SkillAttack.AreaTemp` | `battle.cpp:1904-1905`、`homunculus_magmaflow.cpp` | `Core:HomunSSkillTests.Magma_flow_strikes_back_inside_the_damage_calculation` |
| `SkillUnits.MoveGroup` | 照 rathena 算 m_flag：落在同組格子上的格子（1）改搬到沒有格子會落進去的位置（2），被落上的格子（2、3）不動也不重送。搬完後對所有單位跑 onout／onleft，離開格子的 Safety Wall、Pneuma、場地狀態會結束。onplace 交給下一次單位計時器，跟新放的單位一樣。Dissonance 重疊（skill_dance_overlap）沒有建模，不做 | `skill.cpp:12663-12753`、`7632-7637` | `Core:SkillGapRound2Tests.MovingAGroupReusesItsOwnCellsAndEndsPneumaOffTheCells` |
| Shadow Scar 換地圖 | 計時器掛在地圖的 actor 上，離開地圖時記下每道傷痕剩下的時間，進新地圖再重新計時；最後一道到期時在新地圖結束 SC_SHADOW_SCAR。rathena 的計時器是全域的，換地圖照樣跑，狀態也沒有 RemoveOnChangeMap | `unit.cpp:4225-4250`、`db/re/status.yml:7989-7990` | `Core:SkillGapRound2Tests.ShadowScarsKeepRunningAfterAMapChange` |
| 腳本 `setmapflag` 的 MF_SKILL_DAMAGE | 缺值或類型時指令失敗；兩個都有時，rathena 只把值放進 `rate[類型]`，`caster` 是 0，map_setmapflag_sub 報錯後不設旗標，這裡照做（記錄同一句錯誤）。`getmapflag` 帶類型時走新的 Game API `World.GetSkillDamageMapFlag`：0～3 回各目標的 "all" 倍率，5 回施放者類型，其他回旗標本身，沒帶類型時用 SKILLDMG_MAX。`removemapflag` 會一起清掉這張地圖的 `skill_damage` 倍率 | `script.cpp:13584-13681`、`map.cpp:4705-4718`、`4962-4980` | `Scripting:EventCommandTests.SkillDamageMapflagNeedsItsDataAndIsNeverSetByScript`、`GameApi:ScriptReadsApiTests.SkillDamageMapFlagReadsTheRatesAndRemovingClearsThem` |
| `healap` 腳本指令 | 新增 `Commands/Healap.cs` 和 Game API `Player.HealAp`（status_heal 的 AP 部分：正數補到上限，負數扣）。`@healap` GM 指令早就在 M6-4 做完（`GmCommands.Stage4.cs`） | `script.cpp:6024-6033`、`status.cpp:1803-1880` | `Scripting:GuildBgCommandTests.HealapPassesTheAmountToStatusHeal`、`GameApi:ScriptReadsApiTests.PlayerHealApHealsUpToTheMaximumAndTakesWithANegativeAmount` |
| Adoramus 在 Ancilla 下 | 改成無屬性，跟 Divinus Flos 共用 `CardinalSkills.Element` | `adoramus.cpp:32-37`、`divinusflos.cpp:34` | `Core:CardinalSkillTests.AncillaMakesDivinusFlosAndAdoramusNeutral` |
| SC_REBOUND 的流汗表情 | 狀態計時器每 2 秒送 ZC_EMOTION（ET_SWEAT） | `status.cpp:14958-14963` | `Core:ClownThirdGapSkillTests.FullThrottleBoostsThenRebounds` |

Game API 從 0.31 升到 0.32（新增 `IWorldApi.GetSkillDamageMapFlag`、`IPlayerApi.HealAp`），`api-surface.txt` 已重新產生。

查過、不用改的：

- **生命體 AI 用 MH_ 技能**：rathena 沒有伺服器端的生命體 AI，生命體和傭兵的 AI 在 client 的 Lua 腳本，伺服器只執行 client 送來的移動、攻擊、技能請求（`CompanionAi.cs` 檔頭、`clif.cpp:15698-15762`）。生命體技能請求已經走 `HomunSkills.RequestId`／`RequestPos`（`clif.cpp:12887-12890`、`13013-13016`）。所以算是已接受的差異，不做。
- **ro_server 技能全測剩下的 19 個差異**（ro_server 技能全測（未公開） §2）：第四次比對（同檔 §7）後只剩 KO_JYUSATSU（機率）、AM_REST（判定方式）、DK_SERVANT_W_PHANTOM（案例沒建模），伺服器都不用改；KO_JYUSATSU 的 int8 截斷已在第二輪照 rathena 改了。

還沒做的：

- `ro_client` 還沒處理 CZ_STANDING_RESURRECTION 的送出（復活視窗的按鈕），這次只做伺服器。上一輪的 ZC_SUMMON_HP_INIT／UPDATE、ZC_TARGET_SPIRITS 也一樣還沒做。
- 這次的修改都還沒用 `ro_client` 實機測過。
- 上表各職業「還沒有」欄裡其他的三轉細項，這次只做了 Adoramus 和 SC_REBOUND 兩項（後續見〈三轉細項收尾〉）。

## 三轉細項收尾（2026-12-15）

接著〈第 3 段技能收尾〉，把上表三轉各列「還沒有」欄能照 rathena 做的項目補完。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| Lauda Ramus、Ancilla | Lauda Ramus 讓爆擊傷害加 5 × 等級 %；Ancilla 加 SP 自然回復 val2 / 100（val2 是 30，實際加 0，照 rathena） | `status.cpp:4861-4862`、`5317-5319` | `Core:ArchBishopSkillTests.LaudaRamusRaisesCriticalDamageAndAncillaAddsItsSpRegen` |
| Epiclesis 現形 | 另外解除 Cloaking Exceed、New Moon；Shadow Form 以（100 − 10 × 等級）% 的機率解除。`SkillUnits.OnPlace` 的隱身檢查對 Epiclesis 放行 | `skill.cpp:7350-7359` | `Core:ArchBishopSkillTests.EpiclesisRevealsCloakingExceedNewMoonAndShadowForm` |
| 治療目標判定 | 新增 `AcolyteSkills.HealTarget`，Heal、Highness Heal、Healing Touch 共用：status_isimmune、華麗金屬、戰場職業、Kaite 反彈（對自己補血時作廢）、Berserk／Saturday Night Fever。Heal 與 Healing Touch 另外結束目標的 Bite Scar | `heal.cpp:21-40`、`highnessheal.cpp:25-41`、`homunculus_healingtouch.cpp` | `Core:ArchBishopSkillTests.KaiteBouncesHighnessHealBackToTheCaster`、`HealOnAnImmuneTargetHealsNothing` |
| 黃金蟲卡免疫 | `UnitSkill.CastEndDamageId`：目標 status_isimmune 為 100 時，魔法單體技能送 0 傷害的 Miss（Deadly Projection 例外） | `skill.cpp:4199-4206` | `Core:ArchBishopSkillTests.ImmuneTargetsShowTargetedMagicAsAMiss` |
| skill_calc_heal 的全域倍率 | 水屬性 Insignia 2 級 ×1.1、Highness Heal 乘上 2 + 0.3 ×（等級 − 1），再扣 Critical Wound、Death Hurt（+20）、No Recover（100）的治療懲罰；Recognized Spell 下 MATK 取最大值 | `skill.cpp:700-760` | `Core:ArchBishopSkillTests.CriticalWoundAndDeathHurtCutSkillHeals`、`HighnessHealUsesItsOwnFormula`、`Core:WarlockSkillTests.RecognizedSpellHealsWithTheMaximumMatk` |
| Recognized Spell、Telekinesis Intense | SP 消耗：Recognized Spell +25%、Telekinesis Intense 讓念屬性技能少 val2 %；念屬性技能變動詠唱縮短 val2 %；屬性表之後念屬性傷害加成；生命體在 Recognized Spell 下 MATK 取最大值 | `skill.cpp:9805-9810`、`10338-10339`、`battle.cpp:554-563`、`status.cpp:6259-6261` | `Core:WarlockSkillTests.RecognizedSpellAndTelekinesisIntenseChangeTheSpCost`、`TelekinesisIntenseCutsTheVariableCastTime`、`TelekinesisIntenseRaisesGhostDamageAfterTheElementTable` |
| 魔物的 Tetra Vortex 6～10 級 | 每個屬性都打一次範圍，計時器間隔 200 ms | `skills/mage/tetravortex.cpp:25-28` | `Core:WarlockSkillTests.MonsterTetraVortexAboveLevelFiveSplashesEveryElement` |
| 反彈傷害 | `StatusDamage.NoReturn`：White Imprison、Dark Crow、Kyomu 目標、Hell's Plant 不反彈；Venom Bleed 減少反彈量，Vitality Activation 在上限後減半 | `battle.cpp:6809-6819`、`6893-6895` | `Core:GuillotineCrossSkillTests.VenomBleedAndVitalityActivationCutReflectedDamage` |
| Stone Hard Skin | 從普攻移到 `StatusDamage.Reduce`，魔法和特殊攻擊也會觸發 | `battle.cpp:1907-1912` | `Core:RuneKnightSkillTests.StoneHardSkinAlsoAnswersAMonstersMagic` |
| Magic Mushroom | 新增 `Data/MagicMushroomDb.cs` 讀 `db/magicmushroom_db.yml`；中毒的玩家每次計時隨機放一個 1 級技能並送笑臉表情。施放者自己那份讓技能後延遲加 val2 | `status.cpp:14289-14330`、`skill.cpp:10466-10467` | `Core:GuillotineCrossSkillTests.MagicMushroomMakesItsTargetCastAndSmile`、`MagicMushroomOnTheCasterCutsTheAfterCastDelay` |
| Oblivion Curse | 目標身上 val3 為 1 時不能施法（`StatusChange` 的 CantCast），每 3 秒送問號表情 | `status.cpp:5683-5687`、`14584-14590` | `Core:GuillotineCrossSkillTests.OblivionCurseOnTheTargetBlocksCastingAndAsksEveryThreeSeconds` |
| Phantom Menace | 範圍搜尋包含隱身的單位 | `skill.cpp:2721-2729` | `Core:GuillotineCrossSkillTests.PhantomMenaceFindsTheCloaked` |
| Wind Insignia 3 級 | 風屬性魔法技能後延遲 +50 ms | `skill.cpp:10464-10465` | 與 Magic Mushroom 同一組測試的延遲計算 |
| vs_traps_bctall | `SkillUnitGroup.Target` 在放置時決定：PvP／GvG 等對戰地圖上，施放者類型在 `gvg_traps_target_all`（預設 BL_PC）內時，陷阱、Quagmire、Demonstration 改成打所有人（RL_B_TRAP 除外）。陷阱觸發與範圍傷害都改讀這個值 | `skill.cpp:5836-5876`、`6169` | `Core:LeftoverGapTests.TrapsTargetEveryoneOnAVersusMap` |
| 三轉負面狀態的抗性 | `StatusChange.ScDef` 補上 RENEWAL 的 Confusion 和 Marsh of Abyss、Stasis、White Imprison、Fear、Burning、Freezing、Oblivion Curse、七種新毒、Bite、Electric Shocker、Crystalize、Vacuum Extreme、Kyougaku、Paralysis、B Trap、No Recover 的 sc_def／tick_def2 | `status.cpp:9765-9857` | `Core:RangerSkillTests.ThirdJobDebuffsAreShortenedByTheTargetsStats` |
| Rebellion 子彈 | Severe Rainstorm、Fire Dance、Round Trip、Fire Rain 要多帶一發（只檢查，不多扣）；脫下彈藥時結束 Platinum Alter | `skill.cpp:9508-9524`、`pc.cpp:12491-12493` | `Core:NinjaGunC4Tests.FireRainNeedsAnExtraBulletWorn`、`TakingTheBulletsOffEndsPlatinumAlter` |

順手修正的常數：Voice of Siren 的表情從 30 改成 ET_THROB（3），Alchemist／Whitesmith 的 ET_HUK 從 1 改成 23（`clif.hpp:264-290`）。

新增抗性後，`GuillotineCrossSkillTests` 三個測試的持續時間改成 rathena 實際用的 skill_get_time2，或換成抗性較低的魔物；Venom Pressure 測試另外驗證 ORK_WARRIOR 會完全抵抗 15 秒的 Oblivion Curse。

已接受的差異：

- **魔物的 Recognized Spell**：rathena 在 status_calc_matk 讓魔物 MATK 取最大值。ro_server 的魔物 MATK 寫在 `ApplyMob` 時就固定，FAW 與守護者的數值也直接寫入，重算會蓋掉 Magic Decoy 的 MATK；`mob_skill_db` 也沒有魔物會用 WL_RECOGNIZEDSPELL。
- **Minstrel 的 SC_GLOOMYDAY_SK val2**：rathena 有設但沒有地方讀。

這段當時沒做的 Convenio、Ranger 三項、範圍搜尋的隱身判定等，後來在〈其他職業技能收尾〉處理。

## 其他職業技能收尾（2026-12-15）

接著〈三轉細項收尾〉，處理上表剩下的項目，以及兩個測試工具的問題。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| /call 設定 | 讀寫 `char` 表原有的 `disable_call` 欄位（`0001` migration 就有，之前沒用到）。CZ_CONFIG 改由 `World/PlayerConfiguration.cs` 處理 type 0～3，回 ZC_CONFIG；進地圖時送 CONFIG_CALL 的目前值。Convenio、公會的 Emergency Call 略過關掉的人；結婚與家族的呼叫技能在對方關掉或擺攤時失敗（USESKILL_FAIL_LEVEL） | `main.sql:287`、`clif.cpp:17726-17764`、`convenio.cpp:42-45`、`skill.cpp:4512`、`4924-4955` | `Core:CallConfigTests` 三個 |
| 隱身目標的判定 | 新增 `Combat.HiddenFrom`，照 status_check_skilluse 的 hide_flag：flag 0 看 Hide、Cloaking、Chase Walk，flag 1／2 只看 Hide；TargetHidden 技能、Boss 和偵測者照規則放行；Camouflage、Stealth Field、Su Hide 只在普攻或 flag 0 時算隱身。`UnitSkill.CanUse` 與 `Combat.CanTarget` 都改用它（之前 `CanTarget` 完全沒檢查，魔物鎖得到躲起來的玩家） | `status.cpp:2229-2276` | `Core:OtherJobsWrapUpTests.HidingAndCloakingFollowTheCheckFlag`、`CamouflageHidesFromPlainMonstersButNotFromBosses` |
| 視野判定 | `Combat.CheckVisibility` 改用 `HiddenFromView`：Hide／Cloaking／Chase Walk／Camouflage／Stealth Field／Su Hide、Cloaking Exceed、New Moon、Feint Bomb | `status.cpp:2319-2341` | 同上 |
| 範圍搜尋與地面單元 | `SkillAttack.ForEachInArea`／`ForEachInDir` 和 `SkillUnits.OnPlace` 只略過 OPTION_HIDE，Cloaking 的人會被打到 | `skill.cpp:2722-2730`、`6392` | `Core:OtherJobsWrapUpTests.AreaSearchesAndGroundUnitsSkipTheHiddenButNotTheCloaked` |
| 奔跑時的 walkdelay | `Combat.SetWalkDelay` 遇到 Running 或 Wug Dash 時不停下，改在可移動的時間呼叫 `RangerSkills.ResumeRunning` 繼續跑 | `unit.cpp:2049-2054`、`1846-1859` | `Core:OtherJobsWrapUpTests.AWalkDelayOnARunnerResumesTheRun` |
| 陷阱打技能單位 | Detonator 引爆 Claymore 時，把範圍內其他陷阱變成用過的陷阱（1.5 秒後消失）再造成傷害；Firing、Icebound 打旁邊沒用過的陷阱 | `skill.cpp:11157-11160`、`11418-11456` | `Core:RangerSkillTests.ADetonatedClaymoreUsesUpTheTrapsNextToIt` |
| ActiveInstance 上限 | `SkillUnits.PosMaxCountCheck`：地面技能放下前數同一施放者的單元，超過 skill_db 的 ActiveInstance 就失敗；Fire Wall 在請求時就先檢查 | `skill.cpp:477-506`、`unit.cpp:2645`、`3504-3509` | `Core:OtherJobsWrapUpTests.ActiveInstanceLimitsTheCastersUnits` |
| EFST_DEC_AGI 圖示 | Full Throttle 結束時送 EFST_DEC_AGI（13）圖示並開始 Rebound，Rebound 結束時關掉 | `status.cpp:13924-13933` | `Core:OtherJobsWrapUpTests.FullThrottleEndsWithTheDecreaseAgiIcon` |
| 製作物品放不下 | 新增 `GeneticSkills.AddProduced`，製藥、料理、Change Material 等共用：放不進背包時回失敗原因，`skill_drop_items_full` 開著就掉在腳下（預設 no） | `skill.cpp:13370-13375`、`13390-13395`、`13477-13482`、`conf/battle/skill.conf:443` | `Core:OtherJobsWrapUpTests.ProducedItemsThatDoNotFitDropOnlyWithSkillDropItemsFull` |
| taekwon_mission_mobname 1 | 任務目標和打倒的魔物都有 RC2_GOBLIN 時算數 | `mob.cpp:3559-3562` | `Core:TaekwonFamilyPassiveTests.MissionMobnameOneCountsEveryGoblin` |
| Fusion | SC_FUSION 下普攻與武器技能必中、無視 DEF；每次武器攻擊扣 HP：玩家打玩家扣 Max HP / 13（HP 剩 20% 以下時扣光），其他扣 2% | `battle.cpp:3244-3245`、`3340-3341`、`5224-5234` | `Core:OtherJobsWrapUpTests.FusionCostsHpOnEveryWeaponHit` |

測試工具：

- `ro_diff` 的 fixture：rAthena 端多清 `homunculus`、`skill_homunculus`，ro_server 端多清 `sc_data`、`homunculus`，前一段的生命體和狀態不會帶到下一段（`ro_server/tools/RoServer.Diff/diff_run.py`）。
- `GameApi:UnitApiTests.ConsumeOptionsTitleAndUnitWarp` 偶爾失敗，有兩個原因。一是 `GameWorld.AddNpc` 只把放置 NPC 的工作排進地圖 actor，測試緊接著呼叫 `Unit.SetTitle` 時 NPC 可能還沒放上地圖，回 NotFound；測試的 `AddShop`（`NpcMarketShopTests`、`QuestInfoRestrictionTests` 的同類 helper 也一起改）現在會等 actor 處理完。二是玩家的 `WarpAsync` 會讓玩家離開地圖（FakeClient 不送 LoadEndAck），之後對同一個角色的 `Unit.Warp` 就找不到人；在測試裡先強制跑完地圖 actor，確認這個失敗會穩定重現，改成先做 NPC 的傳送與 MF_NOTELEPORT 檢查，最後才傳送玩家。
- `Integration:ItemUseEffectTests` 偶爾失敗：在 Windows 上，`TestConnection.NextAsync` 逾時取消讀取時，有時丟的是 `IOException`（作業已中止），不是 `OperationCanceledException`，`DrainAsync` 收尾時就整個失敗。現在取消後的 `IOException` 也當逾時處理（`tests/RoServer.Integration.Tests/TestClient.cs`）。

已接受的差異：

- **範圍搜尋一律略過 OPTION_HIDE**：rathena 只在 skill_attack 的兩種情況（施放者不是本體，或 SD_ANIMATION 加 NK_SPLASH）和 skill_unit_onplace 檢查，其他範圍攻擊連 Hide 的人都打得到。ro_server 在所有範圍搜尋都略過 Hide（推論：實際遊戲裡差別很小，Hide 中的人本來就很少被範圍技能涵蓋到）。
- **ResumeRunning 用奔跑本身的等級**：rathena 用 `ud->skill_lv`，那是最後施放的技能等級。
- **CONFIG_DISABLE_SHOWCOSTUMES（type 5）**：角色資料沒有對應欄位，不處理。
- **ZC_COUPLENAME**：結婚呼叫時 rathena 會送配偶名字給對方（clif_callpartner），`packets.yaml` 沒有這個封包，沒送。（後來在〈技能最後一批〉補上）
- **skill_pos_maxcount_check 的 NoReiteration／NoFootSet**：只做了 ActiveInstance 上限。自動施放的地面技能也沒檢查上限。

還沒做的（原因都是要改的範圍大，這次沒排到）：

- Mechanic 的 FAW 魔物 AI 細節。
- Sura：GvG 上 Cursed Circle 對華麗金屬和守護石的限制、Earth Shaker 的 -2 級技能封包、Crescent Elbow 反彈時玩家專用的基礎傷害、施放者死亡後 Flash Combo 的計時器。
- Shadow Chaser：SC_BERSERK 本身的效果、Feint Bomb 讓魔物改鎖炸彈、Man Hole 的 RC2 判斷與 mob_warp&8。
- SC_H_MINE、Abyss Chaser 的深淵球給後來才看到的人。
- Ninja：unit_changetarget、Kyougaku 的外觀、Akaitsuki 對 Apple of Idun 和 NPC_CHEAL 的效果。

以上各項的後續見〈技能最後一批〉。

## 技能最後一批（2026-12-15）

接著〈其他職業技能收尾〉，把上表「還沒有」欄留下的三轉、四轉項目處理完，順手做了幾個一轉、二轉的小項目。測試都在 `LastSkillBatchTests.cs`。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| Cursed Circle 在 GvG 地圖 | 擴散範圍內有華麗金屬或守護石（1288、1907、1908）時失敗，送紅字的 msg 382 | `skill.cpp:8852-8861` | `CursedCircleFailsNextToAnEmperiumOnGvgMaps` |
| Earth Shaker、Venom Splasher 的封包 | Earth Shaker 由施放者送 1 下、等級 -2；Venom Splasher 中心目標送 -2，旁邊的目標送 -1 | `skill.cpp:3003-3011` | `VenomSplasherAndEarthShakerUseTheirNegativeLevelPackets` |
| Crescent Elbow 反彈的基礎傷害 | 新增 `WeaponAttack.RightHandBaseDamage`：玩家的最低值是 DEX ×（80 + 武器等級 × 20）%，上限是武器 ATK，再算體型修正、BATK、過精煉與 bWeaponDamageRate | `battle.cpp:2515-2635`、`5211` | `CrescentElbowUsesThePlayerBaseDamage` |
| 施放者死亡後的 Flash Combo | `SkillTimers.Clear` 在玩家死亡時保留 Tetra Vortex 與 SR_DRAGONCOMBO、SR_FALLENEMPIRE、SR_TIGERCANNON 的計時，魔物一律清掉 | `skill.cpp:4046-4075` | `FlashComboHitsSurviveThePlayersDeath` |
| SC_BERSERK 的狀態限制 | 新增 `StatusChange.HasState` 讀 status.yml 的 States：NoEquipItem 讓穿裝備失敗、NoUnEquipItem 讓 client 的脫裝備請求失敗（SC_PYROCLASTIC 對武器也一樣），NoChat 讓一般聊天不送出。Bloody Lust 給的 SC_BERSERK 本身的效果早就由 `LordKnightSkills` 處理 | `status.cpp:5697-5793`、`pc.cpp:12072-12079`、`12411-12417`、`clif.cpp:10558-10559` | `BerserkKeepsTheEquipmentAsItIs` |
| Kyougaku 的外觀 | 開始時送 EFST_ACTIVE_MONSTER_TRANSFORM（665，val1 1002 波利），結束時關掉它和 EFST_KYOUGAKU（651） | `status.cpp:12339-12342`、`13896-13899` | `KyougakuShowsTheMonsterLook` |
| unit_changetarget | 新增 `HomunSkills.ChangeTargetAround`：範圍內鎖定或追著施放者的單位改鎖新目標。KO_ZANZOU 讓魔物改鎖分身，KO_GENWAKU 換位後讓周圍的單位改鎖被換走的目標，坐著的目標補送坐下 | `unit.cpp:3532-3568`、`illusionshadow.cpp:28`、`illusionbewitch.cpp:40-43` | `ZanzouDrawsTheMonstersOnTheCasterToTheClone` |
| SC_H_MINE 掉地雷 | 狀態自然結束、帶著它的單位還活著、施放者在線上時，在腳下掉一個 RL_H_MINE 的 ItemCost（Shooting_Mine），擁有者是施放者 | `status.cpp:13954-13975` | `AnExpiredHowlingMineDropsTheMine` |
| Dimension Door 與 mob_warp&8 | `mob_warp` 有 8 時，踩到的魔物隨機傳送（unit_warp） | `skill.cpp:7367-7372` | `DimensionDoorWarpsMonstersOnlyWithMobWarpEight` |
| ZC_COUPLENAME | `protocol/packets.yaml` 加上 0x01e6（長度 26，`str 24` 名字），重新產生。WE_CALLPARTNER 施放時送配偶名字給周圍，配偶不在線或擺攤時送空字串 | `packets.hpp:412-416`、`clif.cpp:9452-9469`、`skill.cpp:4932` | `CallPartnerShowsThePartnersName` |
| Coma | 新增 `Combat.CheckComa`（bComaClass／Race、bWeaponComa* 的機率，GvG 與戰場魔物不算，狀態免疫的對象不算種族和屬性部分）。`Combat.BattleDamage` 命中 Coma 時把 HP、SP 設成 1；Provoke 以 BF_MISC 檢查一次 | `battle.cpp:335-336`、`6920-6942`、`status.cpp:1625-1638`、`provoke.cpp:43-45` | `ComaBonusesDropTheTargetToOneHp` |
| Soul Drain | 用魔法擊殺時，坐著的施放者先站起來 | `skill.cpp:1754` | `SoulDrainStandsTheCasterUp` |
| Teleport | 1、2 級在 MF_NOTELEPORT 地圖送 NOTIFY_MAPINFO_CANT_TP；決鬥中且 `duel_allow_teleport` 關著時送 msg 365 | `teleport.cpp:9-17` | `TeleportStopsOnNoTeleportMapsAndInDuels` |

查過、不用改的：

- **Mechanic 的 FAW AI**：rathena 裡 AI_FAW 只出現在三個地方：放置時設定（`skill.cpp:8108`、`13676`）和 battle_check_target 的敵我判斷（`battle.cpp:7933`），後者早就在 `MobSummons.cs`。其他行為來自 mob_db 的 AI 類型和一般召喚物的規則（經驗、掉落、`mob_getfriendhprate`），這些都已經有。
- **Abyss Chaser 的深淵球**：`SpiritCounters.Seen` 照 clif_getareachar_pc（`clif.cpp:4998-5009`）在走進視野時補送，測試是 `CrossCuttingSkillTests.APlayerWalkingIntoSightSeesTheAbyssBallsAndShields`。上表那一格是舊的。
- **Man Hole 的 RC2_GVG／RC2_BATTLEFIELD**：這個判斷在 status_check_skilluse 裡要有目標才會跑（`status.cpp:2085-2088`），Man Hole 是地面技能，rathena 呼叫時目標都是 nullptr（`unit.cpp:2655`、`skill.cpp:5292`），所以 rathena 也不會走到。
- **Akaitsuki**：NPC_CHEAL 早就在 `NpcStatusSkills.ColuceoHeal` 反轉治療。Apple of Idun 的 UNT_APPLEIDUN 在 Renewal 的 `db/re/skill_db.yml` 沒有 Unit，放不出來。
- **TF_DOUBLE**：普攻雙擊在 `WeaponAttack.cs` 的 multi attack（`battle.cpp:4311-4330`）早就有。

已接受的差異：

- **Feint Bomb 讓魔物改鎖炸彈**：rathena 讓追著施放者的魔物改鎖炸彈的技能單元（`feintbomb.cpp:34`）。ro_server 的技能單元不是 Unit，魔物的目標只能是單位，所以只解除鎖定。
- **unit_changetarget 跳過目標本身**：rathena 的 KO_GENWAKU 會讓原本鎖施放者的目標改鎖自己（推論：之後 AI 會放掉這個目標），ro_server 直接跳過。
- **地圖移除時的計時技能**：rathena 在 unit_remove_map 也保留玩家的 Flash Combo 計時，但之後 skill_timerskill 會因為換了地圖什麼都不做。ro_server 換地圖時全部清掉，避免舊地圖的 actor 去動已經在別張地圖的角色。
- **Coma 的傷害紀錄**：rathena 記下整個傷害、再把 HP 設成 1；ro_server 只扣到剩 1 HP，所以魔物的傷害紀錄（分經驗用）少了超過的部分。
- **NoChat 只擋一般聊天**：rathena 的 clif_process_message 也用在悄悄話、隊伍、公會聊天，這次只接上一般聊天（`MapServer.OnChat`）。

Game API、`ro_client` 都沒動；`packets.yaml` 改了，所以重跑了 `gen_packets.py` 和 cmake build、ctest。（更正：client 從 `d4dd06d` 起就會讀 ZC_COUPLENAME，2026-12-15 〈一二轉收尾〉再把名字放進 Call Partner 的頭上文字。）

還沒做的（上表一轉、二轉列的「還沒有」，範圍大或要先做別的系統）：

- Mage：Spell Fist、Petrology 等元素選項狀態、Safety Wall 的格子重疊。Archer：箭矢消耗與需求、Arrow Shower 擊退。Merchant：NPCE_IDENTIFY 事件、開露天商店前的手推車存檔。Acolyte：heal_exp。
- Crusader、Alchemist、Assassin、Champion 的 Soul Link 加成；Crusader 被物理攻擊時的 autospell；Alchemist 的 Marine Sphere 自爆；Rogue 的 Reproduce 細節；Assassin 的 Cloaking Exceed。
- Wizard 的元素選項狀態與 noicewall；Hunter 的自動 Blitz Beat、隱藏陷阱；Sage 的 Dispell 歌曲範圍；Priest 的 Redemptio pvp_point；Blacksmith 的 `produce` 腳本指令與 BS_FINDINGORE。
- 轉生二轉：Paladin 的 battle_get_atkpercent 例外、Whitesmith 的道具紀錄與 SC_WEAPONBREAKER、Sniper 的 BDMG_CRIT、Assassin Cross 的道具檢查時機、Professor 的 Deluge 與蛛網、Clown 的 EFST_MOON、Creator 的三項。
- 這次的修改都還沒用 `ro_client` 實機測過。

## 一二轉收尾（2026-12-15）

把上面一轉、二轉、轉生二轉表格「還沒有」欄能做的項目補完。測試在 `OneTwoJobWrapUpTests.cs`。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| 箭系魔法與 Spell Fist | 對應屬性的 Technic 選項讓倍率 ×5；SC_SPELLFIST 的近戰那一下倍率是 val3 × 100 + val1 × 50 - 50，只打 1 下、算武器近戰（`MageSkills.Bolt`）。Spell Fist 的普攻遇到無限防禦的目標只打 div | `coldbolt.cpp`、`firebolt.cpp`、`lightningbolt.cpp` 12-40 | `BoltsUseTheTechnicOptionAndTheSpellFistRatio` |
| 元素選項狀態 | Petrology 選項讓 Stone Curse 成功率加 val3；Earth Care 選項讓 Earth Spike 倍率多 800%；Heaven's Drive 解除 Root Twist；Upheaval、Tropic、Chilly Air、Wild Storm 選項讓 Sage 對應的附魔、地面技能有 50% 不扣材料 | `stonecurse.cpp:28-31`、`earthspike.cpp:22-23`、`skill.cpp:9707-9718` | `ElementalOptionsRaiseEarthSpike` |
| Soul Link 加成 | Hunter：Beast Bane 加 STR；Assassin：Sonic Blow 加 100%（GvG 25%）、延遲減半、暈眩率 4 × 等級 + 20；Crusader：Shield Boomerang 加 100%、必中、延遲減半；Sage：Auto Spell 的箭系魔法可以到 10 級；Alchemist：Aid Potion 加基本等級；Wizard：寶石只檢查不扣（Ganbantein 例外）；Super Novice：90 級以上任何頭盔、96 級以上部分 4 級武器都能裝 | `battle.cpp:2302-2306`、`3248-3249`、`4576-4584`、`7494-7495`、`skill.cpp:9695-9706`、`10442-10456`、`10719-10723`、`sonicblow.cpp:30-36`、`pc.cpp:1864-1880` | `LinksHalveSonicBlowAndShieldBoomerangDelay`、`WizardLinkKeepsTheGemstones` |
| noicewall | 新增 `MapFlags.NoIceWall`（15），`UnitSkill.IsNotOk` 擋 Ice Wall | `skill.cpp:943-948` | `IceWallIsRefusedOnNoIceWallMaps` |
| heal_exp | `AcolyteSkills.HealExp`：玩家用 Highness Heal 治療其他玩家時拿實際回復量 × heal_exp / 100 的職業經驗（至少 1）。exp.conf 預設 0，所以預設不會給。Heal 不給，見〈技能單元的實機比對〉 | `highnessheal.cpp:49-55` | `HealExpGivesJobExpForHealingOthers` |
| Resurrection／Redemptio | 共用 `AcolyteSkills.Revive`：GvG、戰場地圖送失敗；SC_HELLPOWER 只放動畫；PvP 地圖上 PvP 點數小於 0 的玩家不會復活；bRestartFullRecover 補滿；resurrection_exp 給施放者經驗 | `resurrection.cpp:23-75`、`redemptio.cpp:55-90` | `ResurrectionFollowsTheMapRules` |
| Grand Cross 的反擊類型 | 打到自己的那一下算武器攻擊、不算魔法，影響被攻擊時觸發的道具效果 | `grandcross.cpp:12-18` | `GrandCrossOnTheCasterCountsAsWeapon` |
| 技能單位重疊 | `SkillUnits.PosMaxCountCheck` 加上 UF_NOREITERATION（同一格已有同技能就失敗，陷阱彼此也算）和 UF_NOFOOTSET（不能放在單位腳下）。Safety Wall 的格子重疊就是這個 | `skill.cpp:477-506`、skill_check_unit_range | `NoReiterationRefusesAStackedSafetyWall` |
| 隱藏陷阱 | traps_setting 2（Renewal 預設）時 HiddenTrap 陷阱對隊伍以外的人顯示成 UNT_DUMMYSKILL；Detect、Improve Concentration、Sight、Ruwach 用 `SkillUnits.RevealTraps` 讓範圍內的陷阱對所有人顯示 | `skill.cpp:4078-4108`、`5778`、`11643-11690`、`clif.cpp:5449-5450`、`status.cpp:14212` | `HiddenTrapsShowAsDummyUntilDetected` |
| Arrow Shower | 擊退方向是從放置點往外（arrow_shower_knockback 關掉時從施放者往外），Crimson Rock 也一樣；施放時解除 Camouflage | `skill.cpp:2641-2647`、`arrowshower.cpp:19-23` | 沒有單獨測試 |

查過、不用改的：

- 自動 Blitz Beat 在 `WindhawkSkills.NormalAttackTriggers`（`skill.cpp:1350-1379`），箭矢需求與消耗在 `Skills/Ammo.cs`，SL_MONK 的 2 SP 連技在 `SoulLinkerSkills.AdjustSp`，表格那幾格是舊的。
- Marine Sphere 自爆：`db/re/mob_skill_db.txt:725-727` 的 `alchemist`、`skillused`、`myhpltmaxrate` 條件在 `MobSkillDb.cs` 都有。沒有另外寫測試（推論：條件成立時就會施放）。
- SL_WIZARD 的 val3／val4 在 rathena 只有寫入、沒有讀取，沒有行為要移植。Bard／Dancer 連結的歌曲部分是 pre-renewal 規則。

當時的已接受差異「之後才走進視野的玩家看不到技能單位」和這裡列的還沒做項目，都在 2026-12-16 處理完，見下一節〈轉生二轉收尾〉。這一節的修改還沒用 `ro_client` 實機測過。

client（`ro_client`）：ZC_COUPLENAME 早就由 `FamilyData` 處理。這次改成跳過空名字和自己的名字（被呼叫的配偶收到的是自己的名字），並把配偶名字放進自己施放 Call Partner、I Will Protect You 時的頭上文字（照 rustnarok-client `src/overhead.rs` shout_text，MIT／Apache-2.0；官方用字推論）。測試在 `ro_client/tests/fx_family_test.cpp`。

## 轉生二轉收尾（2026-12-16）

把〈一二轉收尾〉留下的項目和轉生二轉表格「還沒有」欄補完。測試大多在 `TransSecondWrapUpTests.cs`。

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| 技能單位補送 | 玩家出現在地圖上（`MapInstance.Add`）或走動時（`MoveCell`），把新進視野的技能單位送過去，離開視野的送 ZC_SKILL_DISAPPEAR。隱藏陷阱照樣只讓施放者隊伍看到真的圖示，其他人看到 UNT_DUMMYSKILL；Graffiti 送 ZC_GRAFFITI_ENTRY，Ice Wall 補送格子狀態（`SkillUnits.ShowAround`、`PlayerMoved`） | `clif.cpp:5428-5503`、`5531-5542`、`5588-5590`、`5604-5683`，`skill.cpp:11666-11681` | `SkillUnitsAreSentToPlayersWhoComeIntoView`、`HiddenTrapsStayHiddenForLaterViewers` |
| Sharp Shooting 的爆擊 | 非玩家（魔物、傭兵）施放 SN_SHARPSHOOTING、MA_SHARPSHOOTING 時，基本傷害不算爆擊 | `battle.cpp:4173-4174` | `ANonPlayerSharpShootingIsNotACriticalBase` |
| battle_get_atkpercent 的例外 | 玩家施放不疊加精通的技能時 ATK 百分比固定 100；PA_SACRIFICE 不套用；SC_SKE 加 300 | `battle.cpp:3393-3420`、`4355-4398`、`4418-4421` | `AtkPercentSkipsAPlayersNonMasterySkills` |
| 製作時的名字欄 | `ProduceMix.NameFlag` 照 produce_item_name_input 的旗標處理，補上 ASC_CDP（0x10）和原本漏掉的 AB_ANCILLA | `skill.cpp:13248-13275` | `ProduceItemNameInputCoversDeadlyPoisonAndAncilla` |
| Professor | Deluge 開始時，在濃霧裡致盲的目標解除致盲；被 Spider Web 黏住的魔物（還有 Bite、Vacuum Extreme、Thorns Trap、Man Hole）被打時當成不能移動，改打攻擊者 | `status.cpp:10723-10726`、`mob.cpp:1943-1967` | `DelugeCuresFogBlindAndWebsHoldMonsters` |
| Clown／Gypsy | Sheltering Bliss（Moonlit Water Mill）送 EFST_MOON 圖示並帶 OPT3_MOONLIT；Tarot Card 的 Emperium 判斷改成「守護者且魔物編號是 Emperium」或戰場魔物 | `status.cpp` SC_DANCING、`tarotcardoffate.cpp:38` | `ShelteringBlissShowsTheMoon` |
| Creator | Slim Pitcher 不補戰場魔物（CLASS_BATTLEFIELD） | `aidcondensedpotion.cpp:22-23` | 沒有單獨測試 |
| NPCE_IDENTIFY | Item Appraisal 成功後送 Game API 事件 `Player.IdentifiedItem`，腳本收到 `OnPCIdentifyEvent`，`@identify_idx` 是背包位置。Game API 升到 0.33 | `skill.cpp:10586`（skill_identify） | `IdentifyRunsOnPCIdentifyEventWithTheIndex` |
| 開露天商店前存檔 | 手推車裡有還沒寫進資料庫的道具時，先存檔，回來後送 ZC_CARTOFF、手推車清單，再開商店視窗；手推車都已存檔就直接開（`Vending.Prepare`、`GameWorld.SaveThen`） | `skill_vending.cpp:19-32`、`intif.cpp:3516-3523` | `VendingSavesANewCartBeforeTheWindowOpens` |
| BS_FINDINGORE | 有拾取優先權的玩家（不一定是擊殺者）會 Ore Discovery 時，從 IG_ORE 用掉落演算法抽一個加進掉落（`MobRewards.OreDiscovery`） | `mob.cpp:3357-3370` | `OreDiscoveryAddsAnOreDrop` |
| 箭矢不夠的訊息 | 箭矢數量不夠時改送 msg 381「Skill Failed. [技能] requires N x 道具.」紅字，不再送箭矢失敗封包（子彈、苦無照舊送各自的失敗） | `skill.cpp:9534-9539` | `TooFewArrowsSaysHowManyTheSkillNeeds` |
| 技能單位刪除時扣彈藥 | 單位群組記住放下時的 arrow_atk（`SkillUnitGroup.AmmoConsume`），刪除時扣；GS_DESPERADO、WM_SEVERE_RAINSTORM 施放時不扣；苦無的單位帶 UNIT_NOCONSUME_AMMO；GS_GROUNDDRIFT 不扣 | `skill.cpp:6171-6172`、`12062-12063`，`desperado.cpp:20-21`、`severerainstorm.cpp:18` | `DesperadoTakesItsBulletWhenTheUnitGoes` |
| Plagiarism 的複製條件 | 技能樹裡已經能學的技能（等級 0 也算）和道具給的技能不能複製 | `skill.cpp:794-796` | `PlagiarismSkipsASkillTheRogueCanAlreadyLearn` |
| Dispell | 解除 SC_SATURDAYNIGHTFEVER 時也把 val2 歸零，跟 Berserk 一樣 | `dispell.cpp:68-69` | 沒有單獨測試 |
| prontera Busy Boy | 見下面 | `unit.cpp:3669-3678`、`clif.cpp:11148-11153`、`npc.cpp:977-978` | `AWarpInsideTheSameOnTouchAreaDoesNotRunItAgain`（Integration） |

prontera Busy Boy：NPC 爬行比對時只有一邊跑了 OnTouch。查 `<work>\stage2\crawl3` 的資料，其實是 ro_server 重複觸發。爬行不重置資料庫，每條路徑都用 @warp 傳到 NPC 格上，玩家本來就站在範圍裡。rathena 離開地圖時保留 `sd->areanpc`（只跑 npc_touchnext_areanpc），載入完成時站在 NPC 格上才重新檢查，而已經在 areanpc 裡的 NPC 不會再跑 OnTouch。ro_server 原本每次離開地圖都清掉 AreaNpc，所以又跑一次 OnTouch，`prt_curse` 提早變成 1，後面的對話就不一樣。現在 `NpcLeaveMap` 不清，載入完成改呼叫 `MapInstance.NpcTouchOnLoad`。

查過、不用改的：

- `produce` 腳本指令早就在 `Scripting/Commands/Produce.cs`（Game API `Unit.OpenProduceList`），表格那格是舊的。
- 被物理攻擊時的 autospell 是共用的 bAutoSpellWhenHit（`ItemAutoEffects`），Grand Cross 打到自己算武器攻擊在〈一二轉收尾〉補過。
- SC_WEAPONBREAKER 早就由 `NpcStatusSkills.WeaponBreakRate` 處理。召喚物繼承主人的破壞率在 rathena 不存在：那幾行只用 `BL_CAST(BL_PC)`（`skill.cpp:1216`、`1436`、`1449`）。
- 植物的 SZ_SMALL 就是 special_state.size 0，外觀不用改（`mob.cpp:483`、`clif.cpp:1731-1734`）。
- Dispell 的歌曲範圍規則（`dispell.cpp:55-62`）在 Renewal 不會執行：八首歌在 `db/re/status.yml` 都有 NoDispell，在這之前就跳過了。
- CopyFlags 的 RemoveRequirement 在 `db/re/skill_db.yml` 沒有技能用到。

已接受的差異：

- Whitesmith 的道具紀錄：沒有 log 資料表。
- Assassin Cross 的道具在施放開始時檢查、結束時扣：EDP 沒有詠唱，結果一樣。
- 魔物丟 Slim Pitcher：`db/re/mob_skill_db.txt` 沒有魔物有這招，只有 clone 可能放，而且道具腳本要有玩家。
- MC_IDENTIFY 還沒有 pc_can_give_items 的檢查。
- 魔物的 walktoxy_fail_count 沒有記，被困住的判斷只看狀態。

順帶發現（推論，還沒改）：`NinjaSkills.SelfUnit` 系列（Desperado 等）施放時，`ItemAutoEffects.OnSkillUsage` 可能在 CastEndPos2 和 CastEndNoDamageId 各跑一次；rathena 的 skill_castend_nodamage_id 在 default 分支直接 return skill_castend_pos2，只跑一次（`skill.cpp:4442-4444`）。

client（`ro_client`）：這次沒有新封包。EFST_MOON 和 OPT3_MOONLIT 走既有的狀態封包；msg 381 走 ZC_NPC_CHAT 紅字。要實機確認的：之後走進視野時看到的技能單位（含 Graffiti、Ice Wall 格子、隱藏陷阱的假圖示）、Sheltering Bliss 的月亮圖示。

### 跟 rAthena 實機比對（2026-12-16）

這一節的四項修改在實機驗收（未公開）第 18 批跟 docker rAthena 並排比過：之後才進視野的技能單位（含隱藏陷阱的假圖示）、`EFST_MOON`、Desperado 和 Severe Rainstorm 在單位結束時扣彈藥都相同。露天商店開店前的 ZC_CARTOFF 和手推車清單 ro_server 不送：手推車每次移動就寫進資料庫，道具都有 ID，不會走先存檔那條路，列為已接受的差異。

比對時修好兩項跟技能有關的差異：

- Sheltering Bliss 的搭檔：rathena 在 `skill_unitsetting` 做格子前就開始 SC_DANCING，`skill_check_pc_partner(.., 1, 1)` 給搭檔 SC_DANCING、送來源是搭檔、目標是施放者的 `ZC_USE_SKILL`，RENEWAL 的合奏疲勞只在施放者沒在跳舞時才給（`skill.cpp:6191-6200`、`8037-8055`）。現在 `SkillUnits.Place` 多一個 `beforeShow`，`ClownSkills.ShelteringBliss` 在格子送出前開始兩人的舞蹈，不再給合奏疲勞。測試 `Core:LiveCompare18Tests.ShelteringBlissStartsThePartnersDanceBeforeTheCellsAreShown`。
- 雙手武器（例如 Six Shooter）裝備時，rathena 對右手、左手各送一次武器外觀（`pc.cpp:12172-12197`），`InventoryOps.AfterLookChange` 改成一樣。

推論待查的 `NinjaSkills.SelfUnit` 重複跑 `OnSkillUsage` 這次沒有查。

## 技能單元的實機比對（2026-12-16，第 19 批）

實機驗收（未公開）第 19 批把 17 種技能單元的觸發次數和每下傷害跟 docker rAthena 並排比過，修好後都相同。跟技能有關的修改：

| 項目 | 做法 | rathena 出處 | 測試 |
| --- | --- | --- | --- |
| 單元傷害的狀態檢查 | 單元打人前跑 `SkillAttack.AreaUseAllowed`：凍住的目標不吃 Storm Gust、Frost Nova、Hyousyouraku；施放者暈眩、躲起來等時單元沒有傷害（照 `skill_caster_check`） | `skill.cpp:2722-2725`、`status.cpp:2040-2283` | `LiveCompare19Tests.StormGustDoesNotHitAFrozenTarget` 等 |
| Catnip Meteor | 背包沒滿就是 SU_CN_METEOR2（有詛咒機率） | `catnipmeteor.cpp:30-32` | `CatnipMeteorFallsAsMeteorTwoUnlessTheBagIsFull` |
| 陷阱傷害封包 | Claymore、Blast Mine、Flasher、Freezing Trap、Ranger 三種陷阱從施放者送 DMG_SPLASH；Land Mine 從陷阱送、等級 -1 | `skill.cpp:3067-3080` | `TrapHitsAreShownFromTheCasterExceptLandMine` |
| heal_exp | 只剩 Highness Heal 會給；Heal 在 rathena 永遠不給（`dstsd` 沒設） | `heal.cpp:17`、`52`，`highnessheal.cpp:23`、`49-55` | `HealExpGivesJobExpForHealingOthers` |
| Warp Portal 與 mob_warp&2 | 魔物踩到開好的傳送門會被傳走，傳送門不消耗；只做同一張地圖 | `skill.cpp:6500-6504` | `AWarpPortalTakesMonstersOnlyWithMobWarpTwo` |

技能以外的修改（計時器時間、四轉的 HP／SP 與 trait 點數、POW／SPL 的基本攻擊、`@setbattleflag` 認得的設定）列在實機驗收第 65～74 項。

## 還沒做的項目

- SC_GRAVITATION：`db/re/status.yml` 沒有這個狀態，Renewal 下不會出現，坐下判斷裡的檢查先留著。SC_SITDOWN_FORCE 和 SC_BANANA_BOMB_SITDOWN 已經會讓玩家坐下、不能自己站起來，但目前沒有技能會給這兩個狀態。
- 三轉職業各自剩下的項目見上表。Banishing Buster 其實是 Rebellion 的 RL_BANISHING_BUSTER（rathena `skills/gunslinger/banishingbuster.cpp`），不是 Royal Guard 的 LG_ 技能；寫在 `RebellionSkills.cs`，結束時會呼叫 `BonusScripts.Clear`（BsfRemOnBanishingBuster）。目標有狀態免疫（status_isimmune：Hermode、Deadly Defeasance、bNoMagicDamage 達 gtb_sc_immunity）時不會生效。
- 狀態、技能與狀態圖示的常數由 `ConstantAuditTests.cs` 對照 rathena 的 `status.hpp`（sc_type、efst_type）和 `skill_db.yml` 檢查，數字對不上測試就會失敗。這次修正了 SC_NEWMOON（590 → 713）、SorcererSc.Akaitsuki（446 → 539）、SmFatalBlow（109 → 145）。
