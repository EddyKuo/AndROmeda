# ro_server/tests/RoServer.Core.Tests

`RoServer.Core` 遊戲規則的單元測試。不開連接埠、不用資料庫：地圖用手動時鐘，亂數可以指定，遊戲資料直接讀 rAthena 的檔案，預期值依 rAthena 的公式和資料推算，來源寫在各檔開頭的註解。

## 內容

下面每張表列出測試檔、它驗證的功能，和對應的實作。實作路徑相對於 `ro_server/src/RoServer.Core/`。

### 地圖、執行緒與進場

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `MapActorTests` | 地圖佇列依序執行工作、計時器、`Ask`；一件工作丟例外不影響後面的工作；在佇列外碰地圖狀態會丟例外 | `World/MapActor.cs` |
| `MapInstanceTests` | 視野內的玩家互相看得到、走路時間（每格 150 ms）、走到一半改目的地、離開時的通知 | `World/MapInstance.cs` |
| `MapBlockOrderTests` | 地圖以 8x8 格為一區，範圍搜尋和進出視野時照區塊順序送出單位 | `World/MapInstance.Blocks.cs` |
| `MapCreateOnceTests` | 多個執行緒同時要同一張地圖時只建一份 | `World/GameWorld.cs` |
| `MapLoopStatsTests` | 地圖迴圈的耗時統計和百分位 | `World/MapLoopStats.cs` |
| `PathSearchTests` | 直線和斜線尋路、繞牆不切角、真實地圖的路徑、簡易路徑遇到障礙就停 | `World/PathSearchPort.cs` |
| `CellStackLimitTests` | 走到已經有人站的格子時，移到旁邊的空格 | `World/MapInstance.cs` |
| `EnterSequenceTests` | 登入和換地圖的封包順序、版本與 MOTD 訊息、聲望列表、出生時的面向、攻擊後 10 秒內不能登出 | `World/EnterSequence.cs`、`Units/PreventLogout.cs` |
| `LoadEndRecalcTests` | 換地圖完成時不重算能力值，只有進出戰場和 GvG 地圖會改 FLEE | `World/EnterSequence.cs` |
| `NoSaveMapTests` | 在不能存檔的地圖登出，下次從哪裡出現 | `Units/Player.cs`、`World/MapFlags.cs` |
| `DynamicNpcTests` | 只有主人看得到的動態 NPC，逾時和登出時移除 | `World/GameWorld.DynamicNpcs.cs` |
| `NpcTouchHiddenTests` | 隱身的玩家不觸發 `OnTouch_`、也不會被傳點傳走；NPC 啟用時檢查誰已經站在範圍裡 | `World/` |
| `CodeReview4Tests` | NPC 對單一玩家隱形的紀錄，過期後在讀取時清掉 | `Units/Npc.cs` |
| `CodeReview5Tests` | 換地圖前開始的狀態會在新地圖照時間結束，玩家收得到圖示變化 | `Status/StatusChange.cs` |
| `CodeReview5LowTests` | 移除最後一個 NPC 時同時新增的 NPC 不會漏掉；有道具權限的玩家略過開箱檢查；夥伴的狀態跟著主人換地圖；載入中再次傳送 | `Units/`、`Items/ItemUsePort.cs` |
| `Wave0ActorSafetyTests` | 技能登記表啟動後不能再改；決鬥邀請、戰場聊天和傳送能送到別張地圖的玩家 | `Skills/SkillImpl.cs`、`Battle/Duels.cs`、`Battle/Battlegrounds.cs` |
| `Wave2CoreTests` | 用角色編號找線上玩家、進出地圖的監聽者、外掛接管技能和道具的 Hook | `World/GameWorld.cs`、`Skills/SkillHooks.cs`、`Items/ItemUseHooks.cs` |
| `WallClockTests` | 限時任務、每日寄信數和閒置時間都讀世界時鐘 | `Time.cs` |
| `LiveCompare32Tests` | 接受公會邀請時徽章的送出順序；同地圖驅逐成員時先取消含綁定道具的交易；地圖 NPC 的分組順序 | `Social/`、`Items/Trade.Remote.cs`、`World/` |

### 資料載入與設定

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `DataTests` | `map_cache` 的覆蓋順序、`item_db` 匯入和裝備欄位、`import/` 覆蓋原本的資料 | `Data/MapCache.cs`、`Data/ItemDb.cs` |
| `JobDbTests` | 職業常數、HP 和 SP、能力上限、加能力點的花費 | `Data/JobDb.cs`、`Status/StatPoints.cs` |
| `MobDbTests` | 魔物數值和刷怪行的解析 | `Data/MobDb.cs`、`Data/NpcFiles.cs` |
| `MsgTableTests` | `map_msg.conf` 的訊息、格式化和指令說明 | `Data/MsgTable.cs` |
| `CharConfTests` | char 和 inter 設定：起始道具、公會倉庫擴充、信件保存天數、倉庫大小 | `Data/CharConf.cs` |
| `BattlegroundDbTests` | 每個戰場佇列的名稱都查得到 | `Data/BattlegroundDb.cs` |
| `StringFidelityTests` | 魔物和道具名稱保留檔案裡的 UTF-8 位元組 | `Data/RathenaYaml.cs` |
| `ConstantAuditTests` | 原始碼裡的狀態、技能和圖示編號逐一跟 rAthena 對照 | `Skills/SkillIds.cs`、`Status/` |
| `ClientTextTests` | client 位元組和文字互轉，截短時不切壞字元 | `Primitives/ClientText.cs` |
| `PlayerParamsTests` | 腳本參數 `BaseJob` 和 `BaseClass` | `Status/PlayerParamsPort.cs` |
| `BonusCoverageTests` | 統計 `item_db` 用到的加成有多少已經處理，結果寫到 `build/item-bonus-coverage.txt` | `Status/BonusPort.cs` |
| `SavedFieldsTests` | 道具的每個欄位都列入存檔比較 | `Items/InventoryItem.cs` |
| `WriteQueueTests` | 背景資料庫寫入依序執行、可以等待、會重試，寫不進去時回報 | `Primitives/WriteQueue.cs` |

### 能力值、狀態與裝備加成

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `StatusGoldenTests` | 用錄下的登入資料重算能力值，每一項都等於 rAthena 送出的值 | `Status/StatusCalcPort.cs` |
| `TraitStatTests` | 四轉特性能力換算出的 P.ATK、S.MATK、RES 等數值 | `Status/StatusCalcPort.cs` |
| `ApSystemTests` | AP 的上限、消耗和獲得 | `Status/ApPort.cs` |
| `NaturalHealTests` | HP、SP 自然回復的量和間隔，走路、超重、滿血時停止 | `Status/NaturalHeal.cs` |
| `SittingTests`、`SittingRestTests` | 坐下和站起、基本技能等級限制、坐著回復加倍、被迫坐下、跆拳系的休息技能 | `Units/Sitting.cs`、`Status/NaturalHeal.cs` |
| `WeightStatusTests` | 負重 70% 和 90% 的圖示，以及對回復、技能、攻擊的限制 | `Status/WeightStatus.cs` |
| `ScDataTests` | 登出時保留的狀態和剩餘時間 | `Status/ScData.cs` |
| `StatusFlagTests` | 狀態的旗標：換武器就結束、弱的藥水蓋不掉強的、不能撿或丟東西 | `Status/` |
| `StatusPassiveTests` | 加速藥水、食物、各職業的被動技能怎麼算進能力值 | `Status/StatusCalcPort.cs` |
| `StatusEffectGapTests` | 狀態對技能傷害和能力值的影響，數字由 rAthena 的公式算出 | `Status/` |
| `TargetCountTests` | 被三隻以上的怪鎖定時，迴避和防禦照隻數下降 | `World/MapInstance.cs` |
| `ScDisplayTests` | 後來才看到玩家的人，也收得到那個玩家身上的狀態外觀 | `Status/ScDisplay.cs` |
| `MannerTests` | 禁言狀態、每分鐘恢復、禁言時不能用的技能和道具 | `Status/Manner.cs` |
| `AutoBonusTests` | 裝備自動加成的觸發和持續時間，卸下裝備時移除 | `Status/AutoBonus.cs` |
| `ItemBonusTests`、`ItemBonusReadTests`、`ItemBonusRace2Tests` | 裝備和卡片加成：種族、屬性、體型、魔物族群、吸血、冷卻、掉寶率、持續扣 HP 和 SP | `Status/BonusPort.cs`、`Data/BonusState.cs`、`Battle/ItemDefense.cs` |
| `InsertCardTests` | 把卡片插進裝備：哪些部位能插，最後一張用完，穿著的、沒鑑定的、製作的裝備不能插 | `Items/InsertCard.cs` |
| `ItemUseRulesTests` | 誰能用一個道具、在哪裡能用、隔多久才能再用 | `Items/ItemUsePort.cs` |
| `StorageWarpTests` | 開著倉庫時換地圖，倉庫會關上，之後的存取封包不算 | `Items/Storage.cs` |
| `ChangeBaseTests` | 腳本 `changebase` 只換外觀職業，不換真正的職業；騎乘外觀 | `Units/ViewData.cs` |
| `NpcCloakSeenTests` | 只給一個玩家看的隱形 NPC，走遠再回來還看得到 | `Units/Npc.cs` |
| `NpcWalkShownTests` | 腳本叫 NPC 走路時，玩家看得到它在走 | `Units/Npc.cs` |
| `SpawnLineEventTests` | 出怪設定那一行寫的事件，每一隻被打倒時都會觸發 | `Units/` |
| `EquipLookTests` | 裝備外觀：服飾頭飾、武器、盾、鞋和頭飾特效 | `Units/ViewData.cs`、`Units/HatEffects.cs` |
| `LiveCompareFixTests` | 狀態圖示的欄位、裝箭和換裝的封包順序、沒帶槍或聖水時的失敗訊息 | `Items/InventoryOps.cs`、`Status/` |
| `LeftoverGapTests` | 套裝加成、寵物的自動加成、轉職時清掉舊狀態、對戰地圖的陷阱與技能目標、SP 消失效果 | `Status/ItemCombos.cs`、`Status/AutoBonus.cs` |

### 技能的共同流程

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `SkillTests` | 技能表、詠唱和延遲、傷害倍率、治癒量、狀態的開始與結束、升技能 | `Skills/UnitSkill.cs`、`Skills/SkillTree.cs`、`Data/SkillDb.cs` |
| `SkillMechanicsTests` | 武器附加屬性、隊伍的天使之障壁、偷竊、鑑定、雜項傷害、擊退、耗箭 | `Skills/SkillAttack.cs`、`Skills/Knockback.cs` |
| `SkillMenuTests` | 一次學滿和重置技能、道具施放的技能、瞬間移動和傳送之陣的選單、記憶點 | `Skills/WarpMenu.cs`、`Skills/SkillItems.cs` |
| `SkillStateCheckTests` | 需要獵鷹、狼、手推車或坐騎的技能，沒有時不能施放 | `Skills/UnitSkill.cs` |
| `SkillStepActionTests` | 走路中下技能指令，走進射程才施放 | `Skills/UnitSkill.cs` |
| `SkillCatalystTests` | 寶石、聖水瓶等觸媒在什麼時候扣掉 | `Skills/UnitSkill.cs`、`Skills/AcolyteSkills.cs` |
| `SkillUnconditionalTests` | 從 `groups.yml` 讀「技能免消耗」的權限 | `Data/PlayerGroupDb.cs` |
| `SkillTreeRecalcTests` | 重算能力值時，技能樹跟著等級更新 | `Skills/SkillTree.cs` |
| `SkillDummyTests` | 技能的後續攻擊套用主技能的加成 | `Skills/SkillDummy.cs` |
| `SkillDamageAdjustTests` | `skill_damage_db` 和地圖旗標調整的技能傷害倍率 | `Data/SkillDamageDb.cs`、`Battle/SkillDamageAdjust.cs` |
| `SkillUnitBlockOrderTests`、`SkillUnitKnockbackTests`、`SkillUnitTargetTests`、`TrapSplashBlockOrderTests` | 地面技能的顯示順序、陷阱被擊退、冰牆和陷阱可以被攻擊、塗鴉、陷阱範圍內的目標順序 | `Skills/SkillUnits.cs`、`Skills/SkillUnitBlocks.cs`、`Skills/Knockback.cs` |
| `CasterUnitsTests` | 跟著施放者移動的範圍技能 | `Skills/CasterUnits.cs` |
| `CrossCuttingSkillTests` | 換地圖會結束的狀態、火燒荊棘牆、施放中鎖住裝備、後來的人看得到氣彈、魔物復活 | `Skills/SkillUsave.cs`、`Skills/WallOfThornFire.cs`、`Skills/SpiritCounters.cs`、`Status/StatusMapChange.cs` |
| `DevotionTests` | 犧牲技能的連結、代替隊友受傷、距離太遠時中斷 | `Skills/Devotion.cs` |
| `DeathReviveAndReflectTests` | 死亡時自動復活、魔法反射 | `Battle/DeathRevive.cs`、`Battle/MagicReflect.cs` |
| `UndeadHealTests` | 治癒類技能對不死目標造成傷害 | `Skills/AcolyteSkills.cs`、`Skills/PriestSkills.cs`、`Skills/ArchBishopSkills.cs` |
| `RentalMountSkillTests` | 租賃坐騎上不能攻擊和施法，騎狼時只能用允許的技能 | `Skills/UnitSkill.cs` |
| `Rules47aSkillTests` | 開著視窗時收到技能封包怎麼處理 | `Skills/UnitSkill.cs`、`Skills/WarpMenu.cs` |
| `GospelSkillMsgTests` | 技能訊息封包、福音的隨機狀態、狂暴時不能補血 | `Skills/PaladinSkills.cs`、`Skills/EquipBreak.cs` |
| `CallConfigTests` | `/call` 設定擋下召喚自己的技能 | `World/PlayerConfiguration.cs`、`Skills/WeddingSkills.cs` |

### 各職業的技能

實作都在 `Skills/`。每檔驗證該職業技能的倍率、目標、消耗、狀態和失敗條件，表裡只另外註明職業和特別涵蓋的內容。

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `ClassicGapSkillTests` | 一轉的自動狂暴、製箭、能量外套等 | `ClassicGapSkills.cs` |
| `ThiefQuestSkillTests` | 盜賊的投擲石頭、撿石頭、後滑 | `ThiefQuestSkills.cs` |
| `SecondJobSkillTests` | 騎士和祭司，加上魔物屬性與冰凍對魔法傷害的影響 | `KnightSkills.cs`、`PriestSkills.cs` |
| `WizardSkillTests` | 巫師 | `WizardSkills.cs` |
| `SageSkillTests`、`SageGapSkillTests` | 賢者；變成魔物、階級轉換、催眠野獸 | `SageSkills.cs` |
| `HunterSkillTests` | 獵人 | `HunterSkills.cs` |
| `BardSkillTests` | 吟遊詩人和舞孃的歌舞 | `BardSkills.cs` |
| `BlacksmithAssassinSkillTests` | 鐵匠和刺客 | `BlacksmithSkills.cs`、`AssassinSkills.cs` |
| `CrusaderSkillTests` | 十字軍 | `CrusaderSkills.cs` |
| `MonkSkillTests` | 武道家 | `MonkSkills.cs` |
| `AlchemistRogueSkillTests` | 鍊金術師和流氓，含製藥與破壞裝備 | `AlchemistSkills.cs`、`RogueSkills.cs`、`ProduceMix.cs`、`EquipBreak.cs` |
| `TwilightAlchemyTests` | 有鍊金術師之魂時，一次做很多瓶藥水 | `ClassicGapSkills.cs` |
| `M6ExtraSkillTests` | 聖十字審判、騎乘、賢者和歌曲的其他效果、寶石減免 | `CrusaderSkills.cs`、`KnightSkills.cs`、`SageSkills.cs`、`BardSkills.cs` |
| `OneTwoJobWrapUpTests` | 靈魂連結的 SP 折扣、冰牆和復活的地圖規則、補血經驗、隱藏的陷阱 | 一轉和二轉的 `<職業>Skills.cs` |
| `LordKnightPaladinSkillTests` | 騎士領主和聖殿十字軍 | `LordKnightSkills.cs`、`PaladinSkills.cs` |
| `TransChampionHpHwSkillTests` | 武術宗師、神官、超魔導師 | `ChampionSkills.cs`、`HighPriestSkills.cs`、`HighWizardSkills.cs` |
| `SniperAssassinCrossStalkerSkillTests` | 神射手、十字刺客、神行太保 | `SniperSkills.cs`、`AssassinCrossSkills.cs`、`StalkerSkills.cs` |
| `ProfessorWhitesmithCreatorSkillTests` | 智者、神工匠、創造者 | `ProfessorSkills.cs`、`WhitesmithSkills.cs`、`CreatorSkills.cs` |
| `ClownThirdGapSkillTests` | 搞笑藝人和冷豔舞姬，以及一部分三轉技能 | `ClownSkills.cs`、`ThirdJobGapSkills.cs` |
| `TransGapFollowupTests`、`TransSecondWrapUpTests` | 進階二轉的其他規則：地面技能顯示給後來的人、製作品命名、礦石發現、抄襲、箭不足的訊息 | 進階二轉的 `<職業>Skills.cs` |
| `RuneKnightSkillTests` | 盧恩騎士 | `RuneKnightSkills.cs` |
| `RoyalGuardSkillTests` | 皇家禁衛隊 | `RoyalGuardSkills.cs` |
| `ArchBishopSkillTests` | 大主教 | `ArchBishopSkills.cs` |
| `SuraSkillTests` | 修羅 | `SuraSkills.cs` |
| `WarlockSkillTests`、`WarlockSpellbookTests` | 咒術士；用魔法書保存魔法再放出 | `WarlockSkills.cs`、`Data/SpellbookDb.cs` |
| `SorcererSkillTests`、`ElementalSkillTests` | 妖術師；精靈的召喚、模式和技能 | `SorcererSkills.cs`、`ElementalSkills.cs`、`Units/ElementalPort.cs` |
| `RangerSkillTests` | 遊俠 | `RangerSkills.cs` |
| `MinstrelSkillTests`、`ThirdJobSongProduceTests` | 宮廷樂師和浪姬舞者；歌曲，以及基因學者的製作選單 | `MinstrelSkills.cs`、`GeneticSkills.cs` |
| `MechanicSkillTests` | 機械工匠 | `MechanicSkills.cs` |
| `GeneticSkillTests` | 基因學者 | `GeneticSkills.cs` |
| `GuillotineCrossSkillTests` | 十字斬首者 | `GuillotineCrossSkills.cs` |
| `ShadowChaserSkillTests` | 魅影追蹤者 | `ShadowChaserSkills.cs` |
| `DragonKnightSkillTests` | 盧恩龍爵 | `DragonKnightSkills.cs` |
| `ImperialGuardSkillTests` | 帝國聖衛軍 | `ImperialGuardSkills.cs` |
| `ArchMageSkillTests` | 禁咒魔導士 | `ArchMageSkills.cs` |
| `ElementalMasterSkillTests`、`ElementalMasterSpiritTests` | 元素支配者；高階精靈 | `ElementalMasterSkills.cs`、`ElementalMasterSpirits.cs` |
| `CardinalSkillTests` | 樞機主教 | `CardinalSkills.cs` |
| `InquisitorSkillTests` | 聖裁者 | `InquisitorSkills.cs` |
| `WindhawkSkillTests` | 風鷹狩獵者 | `WindhawkSkills.cs` |
| `TroubadourSkillTests` | 天籟頌者和樂之舞靈 | `TroubadourSkills.cs` |
| `MeisterSkillTests` | 機甲神匠 | `MeisterSkills.cs` |
| `BioloSkillTests` | 生命締造者 | `BioloSkills.cs` |
| `ShadowCrossSkillTests` | 十字影武 | `ShadowCrossSkills.cs` |
| `AbyssChaserSkillTests` | 深淵追跡者 | `AbyssChaserSkills.cs` |
| `HyperNoviceSkillTests` | 終極初學者 | `HyperNoviceSkills.cs` |
| `SkyEmperorSkillTests` | 天帝 | `SkyEmperorSkills.cs` |
| `SoulAsceticSkillTests` | 契靈士 | `SoulAsceticSkills.cs` |
| `ShinkiroSkillTests` | 流浪忍者和疾風忍者 | `ShinkiroSkills.cs` |
| `NightWatchSkillTests` | 夜行使 | `NightWatchSkills.cs` |
| `SkillGapRound2Tests` | 四轉技能的影傷計時、分身、召喚機械的血條、群組技能的移動 | 四轉的 `<職業>Skills.cs` |
| `NinjaGunSkillTests`、`NinjaGunC4Tests` | 神槍手、叛亂者、忍者、日影忍者和月影忍者 | `GunslingerSkills.cs`、`RebellionSkills.cs`、`NinjaSkills.cs`、`KagerouOboroSkills.cs`、`NinjaGunHooks.cs` |
| `TaekwonFamilySkillTests`、`TaekwonFamilyPassiveTests` | 跆拳系（跆拳少年少女、拳聖、悟靈士、拳皇、獵靈士）和召喚師系（召喚師、魂靈師）的主動與被動技能 | `TaekwonSkills.cs`、`SoulLinkerSkills.cs`、`StarEmperorSkills.cs`、`SoulReaperSkills.cs`、`SummonerSkills.cs`、`SpiritHandlerSkills.cs`、`TaekwonHooks.cs`、`Status/DieCounter.cs` |
| `NpcAttackSkillTests` | 魔物專用的攻擊技能 | `NpcAttackSkills.cs`、`NpcAttackSkills2.cs` |
| `NpcStatusSkillTests` | 魔物專用的狀態技能 | `NpcStatusSkills.cs` |
| `MonsterUnitSkillTests` | 魔物的地面技能 | `MonsterUnitSkills.cs` |
| `SummonedMobSkillTests` | 召喚物的技能 | `SummonedMobSkills.cs` |
| `WeddingRingSkillTests` | 結婚戒指和裝備附帶的技能、轉職後重送裝備外觀 | `WeddingRingSkills.cs`、`SkillTree.cs` |
| `FamilyGuildHomunUnitTests` | 召喚配偶和家人、公會光環、生命體的地面技能 | `WeddingSkills.cs`、`GuildActiveSkills.cs`、`HomunSkills.cs` |
| `GuildActiveSkillTests` | 公會主動技能，含緊急召集 | `GuildActiveSkills.cs` |
| `OtherSkillTests` | 不屬於任何職業的技能，例如回到存檔點的歐丁召回 | `OtherSkills.cs` |
| `LastSkillBatchTests` | 華麗金屬旁的技能限制、狂暴時不脫裝備、昏迷加成、不能傳送的地圖 | 跨職業 |
| `OtherJobsWrapUpTests` | 隱匿和偽裝時能不能當目標、製作品掉到地上、融合狀態扣血 | 跨職業 |
| `SweepFixTests`、`Sweep3FixTests` | 沒有實作的技能不耗箭、換職業時卸裝、箭種要配合武器、選單互相擋住、性別專屬的技能樹、停止攻擊、塗鴉特效 | 跨職業 |
| `LiveCompare19Tests` | 暴風雪的冰凍、施放者暈眩時的地面技能、四轉特性點、傳送之陣帶走魔物 | 跨職業 |
| `LiveCompare21Tests` | 法術拳、死亡時的 HP 顯示、跆拳奔跑、陷阱研究 | 跨職業 |
| `LiveCompare23Tests` | 集束炸彈、離線時狀態結束、剛出現的玩家不會被選為目標、拳刃爆擊 | 跨職業 |
| `LiveBatch47Tests` | 燃燒扣血、開著傳送選單時點 NPC、轉職時失去的技能、站著開聊天室時不多送停止封包 | 跨職業 |
| `LiveBatch50Tests` | 換地圖時結束狀態的順序、完整技能清單、溫暖之風的格子 | 跨職業 |

### 魔物

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `MobSkillTests` | 魔物技能表、叫手下、補血、變身、撿道具、說話 | `Units/MobSkills.cs` |
| `LootSearchTests` | 撿道具的魔物在很多掉落物裡選的那件，和 rAthena 逐件找的結果相同 | `Units/MobSkills.cs` |
| `MobSummonTests` | 鍊金術師召喚的植物和海洋球 | `Units/MobSummons.cs` |
| `MobSizeTests` | 小型和大型魔物的能力與掉寶倍率 | `Units/Mob.cs` |
| `MobLookCloneTests` | 外觀像玩家的魔物，以及玩家的分身 | `Units/MobClones.cs`、`Data/MobAvailDb.cs` |
| `MobWarpTests` | 魔物走傳點、追著玩家換地圖、回原本的地圖重生 | `Units/MobWarp.cs` |
| `MvpTombTests` | MVP 死後的墓碑 | `Units/MvpTomb.cs` |

### 物品與經濟

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `AmmoStackTests`、`StackLimitTests` | 箭矢堆疊，以及背包、手推車、倉庫的堆疊上限 | `Items/InventoryOps.cs` |
| `OpenBoxWeightTests` | 開箱前檢查負重和背包空格 | `Items/ItemUsePort.cs` |
| `EnchantTests` | 附魔視窗和附魔等級 | `Items/ItemEnchant.cs`、`Items/EnchantGrade.cs` |
| `EconomyCommitTests` | 經濟動作寫入失敗時整筆還原 | `Items/EconomyCommit.cs` |
| `MarketTests` | 手推車、擺攤、收購商店、信件、精煉、商店搜尋 | `Items/Cart.cs`、`Items/Vending.cs`、`Items/BuyingStore.cs`、`Items/Mail.cs`、`Items/Refine.cs`、`Items/SearchStore.cs` |
| `AutotradeTests` | 離線擺攤 | `Items/Autotrade.cs` |
| `BarterTests` | 以物易物商店 | `Economy/NpcBarter.cs`、`Data/BarterDb.cs` |
| `ScriptItemRulesTests` | 腳本查詢裝備、卡片和道具資訊，設定存檔點和格子 | `Units/ScriptUnits.Items.cs` |
| `ScriptUnitsTests` | 腳本改格子、鎖住行動、進度條、改單位資料、掉道具 | `Units/ScriptUnits.cs` |
| `M5SystemsTests` | 成就、商城、銀行、氏族、結婚與收養 | `Achievements/`、`Economy/`、`Social/ClanService.cs`、`Social/Family.cs` |
| `AchievementHookTests` | 得到 zeny 或道具、加能力點、轉職、打怪（含隊伍共享）時更新成就進度 | `Achievements/AchievementHooks.cs` |
| `LiveCompare18Tests` | 用 GM 指令升級和加能力也算進成就；進地圖時周圍的人看得到武器外觀 | `Achievements/AchievementHooks.cs`、`World/EnterSequence.cs` |
| `LiveCompare20Tests` | 開聊天室和加好友算進成就 | `Achievements/AchievementHooks.cs` |

### 公會、攻城、對戰與社交

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `GuildTests` | 上繳經驗、公會升級、徽章檢查 | `Social/GuildService.cs`、`Social/GuildRequests.cs` |
| `GuildStorageTests` | 公會倉庫 | `Items/GuildStorage.cs`、`Social/GuildService.Storage.cs` |
| `GuildBoundItemTests`、`LiveCompare33Tests` | 成員離開或被驅逐時，公會綁定道具先回公會倉庫，再送通知 | `Social/GuildService.Members.cs` |
| `GuildBreakTests`、`GuildBreakAuraTests` | 解散公會的條件，以及解散時清除光環的順序 | `Social/GuildService.Members.cs` |
| `GuildLockTests` | 不能更動公會的地圖 | `Social/GuildRequests.cs`、`World/MapFlags.cs` |
| `GuildRemainingTests` | 離開公會時取消含綁定道具的交易、有公會副本時不能邀請、`@noask`、換會長 | `Social/GuildRequests.cs`、`Social/NoAsk.cs` |
| `CastleTests` | 城堡資料、攻城開始與結束、旗幟上的徽章 | `Social/GuildCastle.cs`、`Social/GuildService.Castles.cs` |
| `WoeTests` | 攻城的守護者、華麗金屬、傷害規則和城堡視窗 | `Battle/WoeBattle.cs`、`Social/GuildService.Guardians.cs`、`Social/GuildService.CastlePackets.cs` |
| `PvpTests` | PvP 排名、決鬥、戰場隊伍、NPC 等候室 | `Battle/Pvp.cs`、`Battle/Duels.cs`、`Battle/Battlegrounds.cs`、`Social/ChatRooms.cs` |
| `BattlegroundQueueTests` | 戰場報名、大廳和逃兵懲罰 | `Battle/BattlegroundQueue.cs` |
| `ClanInstanceTests` | 氏族有副本時不能加入或離開 | `Social/ClanService.cs`、`Instances/` |
| `InstanceTests` | 副本的建立、進入、計時和銷毀 | `Instances/InstanceManager.cs` |
| `FameTests` | 鍛造、製藥、跆拳的名聲點數和排行榜 | `Social/Fame.cs`、`Social/FameLists.cs` |
| `LiveCompare27Tests` | 離開地圖時拒絕還沒回覆的組隊邀請 | `Social/PartyService.cs` |

### 玩家介面、外掛偵測與 GM

| 測試檔 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `HotkeyTests` | 兩頁快捷列 | `Units/HotkeyOps.cs` |
| `PlayerEmotionTests` | 表情的使用限制 | `Units/PlayerEmotion.cs` |
| `DisguiseTests`、`DisguiseCopyTests` | 變身後的外觀，以及給自己看的分身封包 | `Units/Disguise.cs` |
| `LiveBatch48Tests` | 變身後走路的封包順序、卸下手推車 | `Units/Disguise.cs`、`Items/Cart.cs` |
| `LiveBatch49Tests` | 召喚師被動圖示的順序；撿道具的魔物走到位時不多送停止封包 | `Status/`、`Units/MobAi.cs` |
| `MacroDetectorTests` | 外掛偵測：驗證圖、作答次數、處罰和關押 | `Units/MacroDetector.cs`、`Status/Jail.cs`、`Data/CaptchaDb.cs` |
| `AtCommandListTests` | `@commands` 的順序和排版 | `Data/AtCommandList.cs` |
| `AtCommandSuggestionTests` | 打錯指令時的建議 | `Data/AtCommandSuggestions.cs` |
| `AtCommandLogTests` | GM 指令的使用記錄 | `World/AtCommandLog.cs`、`Data/LogConfig.cs` |
| `PlayerGroupCommandTests` | `groups.yml` 裡每個群組能用的指令 | `Data/PlayerGroupDb.cs` |
| `PluginAdminCommandNameTests`、`PluginCommandTableTests` | 外掛管理指令的名稱，以及外掛登記的指令 | `Data/AtCommandNames.cs`、`Data/PluginCommands.cs` |

### 子資料夾

| 資料夾 | 驗證的功能 | 實作 |
| --- | --- | --- |
| `Battle/` | 普攻傷害和屬性、體型修正 | `Battle/` |
| `Companions/` | 生命體、傭兵和它們的技能 | `Units/`、`Skills/HomunSkills.cs`、`Skills/MercenarySkills.cs` |
| `ItemUi/` | 隨機屬性、輪盤、道具改造、拉菲涅合成 | `Items/` |
| `Mobs/` | 魔物出生、AI、戰鬥、MVP 標記 | `Units/MobAi.cs`、`World/` |
| `Parties/` | 隊伍、經驗與掉寶分配、隊伍副本 | `Social/`、`Instances/` |
| `Pets/` | 寵物 | `Units/PetPort.cs` |
| `Rewards/` | 經驗、掉寶、自動撿取、地上物品 | `Items/`、`Status/Experience.cs` |

### 共用的輔助檔

- `TestData.cs` — 從 `ro_server/rathena` 讀一次遊戲資料，給所有測試共用。
- `TestWait.cs` — 等其他執行緒完成某件事，不用固定的 sleep。
- `Mobs/MobEnv.cs`、`Rewards/RewardEnv.cs` — 魔物和獎勵測試用的地圖、時鐘、亂數和玩家。
- `SkillTests.cs` 裡的 `SkillEnv`、`MarketTests.cs` 裡的 `MarketEnv`、`GuildLockTests.cs` 裡的 `GuildTestWorld` — 技能、市場和公會測試共用的環境。
- `RoServer.Core.Tests.csproj` — 專案檔。

## 從哪裡開始看

`MapActorTests.cs` 看地圖佇列和計時器怎麼在測試裡手動推進；`Mobs/MobEnv.cs` 看一個完整的測試環境怎麼搭。

## 怎麼修改

- 新技能、狀態或物品加成至少加一個測試，放進對應職業或主題的檔案；加了新檔就在上面的表補一列。
- 用手動時鐘推進時間、用指定的亂數，不要依賴真實時間或隨機結果。
- 預期值要寫出依據（rAthena 的檔案和行號，或算式）。

```powershell
dotnet test ro_server/tests/RoServer.Core.Tests
dotnet test ro_server/tests/RoServer.Core.Tests --filter "FullyQualifiedName~WizardSkillTests"
```

物品加成和地面技能的涵蓋表由 `tools/gate/bonus_coverage.py`、`unit_coverage.py` 產生，改了相關程式後重跑。

## 相關文件

- [225 擴充手冊 §6](../../../docs/2-dev/22-server/225-how-to-extend.md)：新增技能、狀態、物品加成
- [423 技能涵蓋](../../../docs/4-status/42-coverage/423-server-skills-coverage.md)
- [222 系統架構 §8](../../../docs/2-dev/22-server/222-architecture.md)
