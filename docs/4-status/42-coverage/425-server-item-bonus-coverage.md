# 425 ro_server 物品加成（bonus）涵蓋表

> 由 `ro_server/tools/gate/bonus_coverage.py` 產生，不要手改；改了程式就重跑一次。G-S4 閘門會讀同一份結果，`read` 數只能升不能降（`ro_server/tools/gate/baseline.json` 的 `bonusCoverage`）。

rathena 的 `pc_bonus`～`pc_bonus5`（`upstream/rathena/src/map/pc.cpp`）加上 ro_server 的 `BonusPort.cs` 共 264 種加成：read 264、partial 0、unread 0、missing 0。以使用次數算，twRO 的物品（`build/appearance_db.json`，由 `iteminfo_new.lub` 產生）的加成裡有 100.0% 是 read（25459／25459）。

判定方式：

- **read**：`BonusPort.cs` 有處理，寫入的每個欄位在 `BonusPort.cs` 以外都有地方讀。
- **partial**：只有部分欄位有人讀。
- **unread**：有解析，但寫入的欄位沒有人讀，裝備上了也沒作用。
- **missing**：rathena 有處理，`BonusPort.cs` 沒有對應的 case。

判定只看原始碼文字：欄位後面接 `=`、`+=`、`|=`、`.Add(` 之類算寫入，其他出現的地方都算讀取。讀的地方不一定是正確的公式位置，所以「read」只代表有人用，細節要對照兩邊列出的位置。`status.*` 欄位是直接改能力值（例如 `bStr`、`bDef`），不另外檢查。`Deferred` 是 autospell、addeff 類：`BonusPort.cs` 先把參數存起來，`Skills/ItemAutoEffects.cs` 再照 rathena 的 helper 整理成清單來用。只在 `PlayerParamsPort.cs`（`readparam`）讀到的欄位，如果 rathena 在 `pc_readparam` 以外也會讀，就不算 read。

「物品數」是 rathena `db/re/item_db_*.yml` 的 `Script` 與 `item_combos.yml` 中用到這個加成的物品或套裝數，只算 twRO 的物品（`build/appearance_db.json`，由 `iteminfo_new.lub` 產生）。表格依物品數排序。

`autobonus` 類指令不是 `pc_bonus`，另外列出使用數：`autobonus` 217、`autobonus2` 31、`autobonus3` 42。

| 加成 | 物品數 | 狀態 | rathena case | rathena 讀取位置 | ro_server 欄位 | ro_server 讀取位置 |
| --- | --- | --- | --- | --- | --- | --- |
| `bonus2 bSkillAtk` | 1833 | read | pc.cpp:4719 | pc.cpp:9579 | SkillAtk | ThirdJobExtras.cs:124 |
| `bonus bBaseAtk` | 1436 | read | pc.cpp:3772 | status.cpp:4349<br>pc.cpp:10269 | Eatk | PlayerParamsPort.cs:72<br>StatusCalcPort.cs:367<br>StatusNotify.cs:83 |
| `bonus bMaxHP` | 1111 | read | pc.cpp:3912 | status.cpp:3149 | Hp | HomunculusPort.cs:528<br>StatusCalcPort.cs:614 |
| `bonus bMatk` | 1028 | read | pc.cpp:4403 | status.cpp:6340,6341,6342<br>pc.cpp:10386 | Ematk | StatusCalcPort.cs:496,497<br>StatusData.cs:55 |
| `bonus bLongAtkRate` | 956 | read | pc.cpp:4296 | battle.cpp:5563<br>pc.cpp:10363 | LongAttackAtkRate | WeaponAttack.cs:282 |
| `bonus bAtkRate` | 918 | read | pc.cpp:4037 | battle.cpp:3941,3942,3943<br>pc.cpp:10311 | AtkRate | PlayerParamsPort.cs:101<br>WeaponAttack.cs:702,704,705 |
| `bonus bMatkRate` | 789 | read | pc.cpp:4012 | status.cpp:4408,4411,4412,4413 +3<br>pc.cpp:10308 | MatkRate | PlayerParamsPort.cs:100<br>StatusCalcPort.cs:434,500 |
| `bonus2 bMagicAtkEle` | 789 | read | pc.cpp:4592 | battle.cpp:843 | MagicAtkEle | MagicAttack.cs:24 |
| `bonus bVariableCastrate` | 772 | read | pc.cpp:4424 | skill.cpp:10278,10279<br>pc.cpp:10394 | VarCastRate | SkillItemBonus.cs:30 |
| `bonus bAspdRate` | 679 | read | pc.cpp:3976 | — | AspdRate2 | PlayerParamsPort.cs:92<br>StatusCalcPort.cs:517 |
| `bonus bMdef` | 667 | read | pc.cpp:3798 | — | status.Mdef, ShieldMdef（rathena 也沒讀） | — |
| `bonus bMaxHPrate` | 632 | read | pc.cpp:3927 | status.cpp:3270<br>pc.cpp:10288 | HpRate | PlayerParamsPort.cs:87<br>StatusCalcPort.cs:615 |
| `bonus bShortAtkRate` | 547 | read | pc.cpp:4292 | battle.cpp:5561<br>pc.cpp:10362 | ShortAttackAtkRate | WeaponAttack.cs:281 |
| `bonus bDelayrate` | 529 | read | pc.cpp:4316 | skill.cpp:10474,10475<br>pc.cpp:10368 | DelayRate | SkillItemBonus.cs:46 |
| `bonus2 bAddRace` | 520 | read | pc.cpp:4512 | battle.cpp:944,945,977,998 +2 | Weapon.AddRace, ArrowAddRace | WeaponAttack.cs:1478,1495,1509,1531<br>WeaponAttack.cs:1478 |
| `bonus2 bAddSize` | 473 | read | pc.cpp:4530 | battle.cpp:961,962,992,1013 +2 | Weapon.AddSize, ArrowAddSize | WeaponAttack.cs:1486,1503,1517,1532<br>WeaponAttack.cs:1486 |
| `bonus bInt` | 461 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bUnbreakableWeapon` | 443 | read | pc.cpp:4260 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus bCritical` | 437 | read | pc.cpp:3836 | battle.cpp:3051 | status.Cri, ArrowCri | WeaponAttack.cs:474 |
| `bonus bDef` | 404 | read | pc.cpp:3782 | — | status.Def | — |
| `bonus bCritAtkRate` | 401 | read | pc.cpp:4320 | battle.cpp:5546,5548,5551,5553<br>pc.cpp:10369 | CritAtkRate | WeaponAttack.cs:277,278 |
| `bonus bMaxSPrate` | 397 | read | pc.cpp:3931 | status.cpp:3397<br>pc.cpp:10289 | SpRate | PlayerParamsPort.cs:88<br>StatusCalcPort.cs:630 |
| `bonus bMaxSP` | 363 | read | pc.cpp:3917 | status.cpp:3309 | Sp | HomunculusPort.cs:528<br>StatusCalcPort.cs:629 |
| `bonus2 bSubEle` | 354 | read | pc.cpp:4539 | battle.cpp:876,1091,1105,1167 | SubEleScript | MagicCardFix.cs:98,148<br>WeaponAttack.cs:1552,1559 |
| `bonus2 bSubRace` | 346 | read | pc.cpp:4544 | battle.cpp:904,1129,1182 | SubRace | MagicCardFix.cs:110,156<br>WeaponAttack.cs:1575 |
| `bonus bDex` | 344 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus2 bSkillCooldown` | 310 | read | pc.cpp:4983 | pc.cpp:7312 | SkillCooldown | SkillItemBonus.cs:51 |
| `bonus2 bMagicAddRace` | 288 | read | pc.cpp:4577 | battle.cpp:845 | MagicAddRace | MagicCardFix.cs:83 |
| `bonus bFixedCast` | 275 | read | pc.cpp:4420 | skill.cpp:10284,10285<br>pc.cpp:10389 | AddFixCast | SkillItemBonus.cs:33 |
| `bonus bStr` | 274 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus2 bAddEle` | 274 | read | pc.cpp:4503 | battle.cpp:947,948,979,1000 +2 | Weapon.AddEle, ArrowAddEle | WeaponAttack.cs:1481,1498,1512,1525<br>WeaponAttack.cs:1481 |
| `bonus bPow` | 266 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bAgi` | 253 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus2 bMagicAddSize` | 248 | read | pc.cpp:4587 | battle.cpp:819 | MagicAddSize | MagicCardFix.cs:67 |
| `bonus bFlee` | 240 | read | pc.cpp:3824 | — | status.Flee | — |
| `bonus bHit` | 238 | read | pc.cpp:3817 | battle.cpp:3285 | status.Hit, ArrowHit | WeaponAttack.cs:547 |
| `bonus bAllStats` | 226 | read | pc.cpp:4219 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bVit` | 212 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bLuk` | 208 | read | pc.cpp:3734 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus3 bAutoSpell` | 196 | read | pc.cpp:5181 | skill.cpp:1498,1500 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bAtkEle` | 195 | read | pc.cpp:3879 | battle.cpp:3476,3477,3846 | status.Rhw, ArrowEle, status.Lhw | MechanicSkills.cs:569<br>MinstrelSkills.cs:497<br>ShinkiroSkills.cs:80 |
| `bonus bSpl` | 194 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bCon` | 188 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bAspd` | 169 | read | pc.cpp:3972 | status.cpp:6412 | AspdAdd | StatusCalcPort.cs:519 |
| `bonus2 bMagicAddEle` | 165 | read | pc.cpp:4572 | battle.cpp:834 | MagicAddEleScript | MagicCardFix.cs:75 |
| `bonus2 bAddClass` | 153 | read | pc.cpp:4521 | battle.cpp:969,970,995,1016 +2 | Weapon.AddClass, ArrowAddClass | WeaponAttack.cs:1490,1505,1519,1535<br>WeaponAttack.cs:1490 |
| `bonus bHealPower` | 152 | read | pc.cpp:4391 | pc.cpp:9608,10383 | AddHealRate | SkillItemBonus.cs:72 |
| `bonus bRes` | 139 | read | pc.cpp:3855 | — | status.Res | — |
| `bonus bUseSPrate` | 134 | read | pc.cpp:3939 | status.cpp:4666<br>skill.cpp:9780,9781<br>pc.cpp:10291 | DspRate | HighPriestSkills.cs:54<br>PlayerParamsPort.cs:89<br>UnitSkill.cs:322 |
| `bonus2 bResEff` | 133 | read | pc.cpp:4562 | status.cpp:9935,9962 | ResEff | StatusChange.cs:233,242 |
| `bonus2 bExpAddRace` | 132 | read | pc.cpp:4854 | pc.cpp:8373,8374,8375,8376 | ExpAddRace | Experience.cs:95,96 |
| `bonus2 bAddEff` | 126 | read | pc.cpp:4554 | skill.cpp:1269 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bUnbreakableHelm` | 99 | read | pc.cpp:4268 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus2 bIgnoreDefRaceRate` | 94 | read | pc.cpp:4943 | battle.cpp:4735 | IgnoreDefByRace | WeaponAttack.cs:1038 |
| `bonus2 bSkillUseSP` | 86 | read | pc.cpp:5052 | skill.cpp:9790 | SkillUseSp | SkillItemBonus.cs:58 |
| `bonus3 bAutoSpellWhenHit` | 86 | read | pc.cpp:5189 | skill.cpp:1796,1799 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bSPrecovRate` | 83 | read | pc.cpp:3988 | status.cpp:4672,5289,5290<br>pc.cpp:10302 | SpRecovRate | NaturalHeal.cs:95<br>PlayerParamsPort.cs:94<br>StatusCalcPort.cs:481 |
| `bonus bFlee2` | 81 | read | pc.cpp:3830 | — | status.Flee2 | — |
| `bonus bHPrecovRate` | 65 | read | pc.cpp:3984 | status.cpp:4670,5278,5279<br>pc.cpp:10301 | HpRecovRate | NaturalHeal.cs:90<br>PlayerParamsPort.cs:93<br>StatusCalcPort.cs:480 |
| `bonus2 bSubSize` | 65 | read | pc.cpp:4806 | battle.cpp:896,1124,1193 | SubSize | MagicCardFix.cs:105,161<br>WeaponAttack.cs:1570 |
| `bonus2 bSkillUseSPrate` | 60 | read | pc.cpp:4963 | skill.cpp:9783 | SkillUseSpRate | SkillItemBonus.cs:57 |
| `bonus2 bIgnoreMdefRaceRate` | 50 | read | pc.cpp:4933 | battle.cpp:6081 | IgnoreMdefByRace | MagicCardFix.cs:194 |
| `bonus bPerfectHitAddRate` | 49 | read | pc.cpp:4067 | status.cpp:4222<br>pc.cpp:10319 | PerfectHitAdd | PlayerParamsPort.cs:105<br>StatusCalcPort.cs:325 |
| `bonus2 bHPRegenRate` | 49 | read | pc.cpp:4769 | status.cpp:15485<br>pc.cpp:9898 | HpRegen | NaturalHeal.cs:334,359,362 |
| `bonus bCrt` | 46 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus5 bAutoSpell` | 45 | read | pc.cpp:5393 | skill.cpp:1498,1500 | Deferred | ItemAutoEffects.cs:79 |
| `bonus5 bAutoSpellWhenHit` | 45 | read | pc.cpp:5398 | skill.cpp:1796,1799 | Deferred | ItemAutoEffects.cs:79 |
| `bonus2 bAddMonsterDropItem` | 42 | read | pc.cpp:4869 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus2 bSPRegenRate` | 42 | read | pc.cpp:4887 | status.cpp:15485<br>pc.cpp:9900 | SpRegen | NaturalHeal.cs:334,359,363 |
| `bonus bDefEle` | 41 | read | pc.cpp:3907 | — | status.DefEle | — |
| `bonus2 bAddEffWhenHit` | 40 | read | pc.cpp:4714 | skill.cpp:1708 | Deferred | ItemAutoEffects.cs:79 |
| `bonus2 bHPDrainRate` | 40 | read | pc.cpp:4638 | battle.cpp:7011 | Weapon.HpDrainRateRate, Weapon.HpDrainRatePer | ItemDrain.cs:45<br>ItemDrain.cs:45 |
| `bonus3 bAddMonsterDropItem` | 40 | read | pc.cpp:5169 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus2 bHPLossRate` | 38 | read | pc.cpp:4759 | status.cpp:15483<br>pc.cpp:9894 | HpLoss | NaturalHeal.cs:334,348,351 |
| `bonus bSplashRange` | 37 | read | pc.cpp:4196 | battle.cpp:7401<br>skill.cpp:4229<br>pc.cpp:10346 | SplashRange | Combat.cs:713 |
| `bonus2 bSPDrainRate` | 37 | read | pc.cpp:4648 | battle.cpp:7014 | Weapon.SpDrainRateRate, Weapon.SpDrainRatePer | ItemDrain.cs:47<br>ItemDrain.cs:47 |
| `bonus bSta` | 35 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus2 bDropAddRace` | 34 | read | pc.cpp:5094 | mob.cpp:2847 | DropAddRace | MobRewards.cs:116,117 |
| `bonus bLongAtkDef` | 32 | read | pc.cpp:4000 | battle.cpp:1150,1203<br>pc.cpp:10305 | LongAttackDefRate | MagicCardFix.cs:169<br>PlayerParamsPort.cs:97<br>WeaponAttack.cs:1584 |
| `bonus bNoCastCancel` | 30 | read | pc.cpp:4152 | pc.cpp:10335<br>unit.cpp:3427 | NoCastCancel | MinstrelSkills.cs:710 |
| `bonus bSpeedRate` | 30 | read | pc.cpp:3964 | status.cpp:8137,8138,8199,8200<br>pc.cpp:10292 | SpeedRate | PlayerParamsPort.cs:90<br>StatusCalcPort.cs:533 |
| `bonus bWis` | 29 | read | pc.cpp:3743 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus2 bIgnoreMdefClassRate` | 29 | read | pc.cpp:4938 | battle.cpp:6082 | IgnoreMdefByClass | MagicCardFix.cs:194 |
| `bonus2 bSubClass` | 28 | read | pc.cpp:4549 | battle.cpp:915,1140,1198 | SubClass | MagicCardFix.cs:114,166<br>WeaponAttack.cs:1579 |
| `bonus2 bVariableCastrate` | 28 | read | pc.cpp:5014 | skill.cpp:10298 | SkillCastRate | SkillItemBonus.cs:36 |
| `bonus3 bAddEff` | 27 | read | pc.cpp:5206 | skill.cpp:1269 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bHealPower2` | 26 | read | pc.cpp:4395 | pc.cpp:9639,10384 | AddHeal2Rate | SkillItemBonus.cs:89 |
| `bonus bUnbreakableArmor` | 26 | read | pc.cpp:4264 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus4 bAutoSpellOnSkill` | 26 | read | pc.cpp:5320 | skill.cpp:1595 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bShortWeaponDamageReturn` | 25 | read | pc.cpp:4203 | battle.cpp:6825,6826<br>pc.cpp:10348 | ShortWeaponDamageReturn | StatusDamage.cs:165 |
| `bonus bFixedCastrate` | 24 | read | pc.cpp:4416 | skill.cpp:10280,10281<br>pc.cpp:10388 | FixCastRate | SkillItemBonus.cs:31 |
| `bonus2 bAddEff2` | 24 | read | pc.cpp:4558 | skill.cpp:1269 | Deferred | ItemAutoEffects.cs:79 |
| `bonus2 bCriticalAddRace` | 24 | read | pc.cpp:4709 | battle.cpp:3049 | CritAddRace | WeaponAttack.cs:473 |
| `bonus2 bMagicAddClass` | 24 | read | pc.cpp:4582 | battle.cpp:846 | MagicAddClass | MagicCardFix.cs:84 |
| `bonus4 bAutoSpellWhenHit` | 24 | read | pc.cpp:5315 | skill.cpp:1796,1799 | Deferred | ItemAutoEffects.cs:79 |
| `bonus2 bAddItemHealRate` | 23 | read | pc.cpp:4826 | pc.cpp:10712 | ItemHealRate | ItemUsePort.cs:207 |
| `bonus2 bIgnoreDefClassRate` | 20 | read | pc.cpp:4958 | battle.cpp:4736 | IgnoreDefByClass | WeaponAttack.cs:1039 |
| `bonus bIgnoreDefRace` | 19 | read | pc.cpp:4023 | battle.cpp:3366,3372 | Weapon.IgnoreDefRace | WeaponAttack.cs:1437 |
| `bonus bSPDrainValue` | 19 | read | pc.cpp:4358 | battle.cpp:7013 | Weapon.SpDrainClass | ItemDrain.cs:46 |
| `bonus bSPGainValue` | 18 | read | pc.cpp:4367 | skill.cpp:1762<br>pc.cpp:10377 | SpGainValue | ItemAutoEffects.cs:365 |
| `bonus2 bSPGainRace` | 17 | read | pc.cpp:4864 | skill.cpp:1763 | SpGainRace | ItemAutoEffects.cs:367,368 |
| `bonus2 bWeaponDamageRate` | 17 | read | pc.cpp:4705 | battle.cpp:2415,2416,2421,2422 | WeaponDamageRate | WeaponAttack.cs:892 |
| `bonus2 bSkillFixedCast` | 16 | read | pc.cpp:5004 | skill.cpp:10286 | SkillFixCast | SkillItemBonus.cs:34 |
| `bonus4 bAutoSpell` | 16 | read | pc.cpp:5310 | skill.cpp:1498,1500 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bAddItemHealRate` | 15 | read | pc.cpp:4399 | pc.cpp:10385,10708 | ItemHealRate2 | ItemUsePort.cs:205 |
| `bonus bBreakArmorRate` | 15 | read | pc.cpp:4308 | skill.cpp:1449<br>pc.cpp:10366 | BreakArmorRate | WhitesmithSkills.cs:98 |
| `bonus bHPGainValue` | 15 | read | pc.cpp:4371 | skill.cpp:1764<br>pc.cpp:10378 | HpGainValue | ItemAutoEffects.cs:369 |
| `bonus2 bSPLossRate` | 14 | read | pc.cpp:4877 | status.cpp:15483<br>pc.cpp:9896 | SpLoss | NaturalHeal.cs:334,348,356 |
| `bonus2 bAddDamageClass` | 13 | read | pc.cpp:4597 | battle.cpp:1062,1069 | Weapon.AddDmg | WeaponAttack.cs:1538,1541 |
| `bonus bNoKnockback` | 12 | read | pc.cpp:4192 | pc.cpp:10343<br>unit.cpp:1399 | NoKnockback | Knockback.cs:47 |
| `bonus bAllTraitStats` | 11 | read | pc.cpp:4229 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bIgnoreDefClass` | 10 | read | pc.cpp:4030 | battle.cpp:3367,3373 | Weapon.IgnoreDefClass | WeaponAttack.cs:1438 |
| `bonus bMagicSPGainValue` | 10 | read | pc.cpp:4383 | skill.cpp:1771<br>pc.cpp:10381 | MagicSpGainValue | ItemAutoEffects.cs:378 |
| `bonus bReduceDamageReturn` | 10 | read | pc.cpp:4215 | battle.cpp:6888,6889<br>skill.cpp:2847,2848<br>pc.cpp:10351 | ReduceDamageReturn | MagicReflect.cs:102<br>StatusDamage.cs:118,167 |
| `bonus bUnbreakableGarment` | 10 | read | pc.cpp:4276 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus2 bAddItemGroupHealRate` | 10 | read | pc.cpp:4840 | pc.cpp:10710 | ItemGroupHealRate | ItemUsePort.cs:206 |
| `bonus3 bAddEffWhenHit` | 10 | read | pc.cpp:5211 | skill.cpp:1708 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bBreakWeaponRate` | 9 | read | pc.cpp:4304 | skill.cpp:1436<br>pc.cpp:10365 | BreakWeaponRate | WhitesmithSkills.cs:95 |
| `bonus bIntravision` | 9 | read | pc.cpp:4186 | status.cpp:3804<br>pc.cpp:10342<br>clif.cpp:451 | Intravision | StatusNotify.cs:52,54,55 |
| `bonus bNearAtkDef` | 9 | read | pc.cpp:3996 | battle.cpp:1148,1201<br>pc.cpp:10304 | NearAttackDefRate | MagicCardFix.cs:168<br>PlayerParamsPort.cs:96<br>WeaponAttack.cs:1583 |
| `bonus3 bAddEffOnSkill` | 9 | read | pc.cpp:5217 | skill.cpp:1312 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bLongSPGainValue` | 8 | read | pc.cpp:4375 | skill.cpp:1767<br>pc.cpp:10379 | LongSpGainValue | ItemAutoEffects.cs:373 |
| `bonus bMagicDamageReturn` | 8 | read | pc.cpp:4211 | skill.cpp:2291<br>pc.cpp:10350 | MagicDamageReturn | MagicReflect.cs:38 |
| `bonus bNoRegen` | 8 | read | pc.cpp:4328 | pc.cpp:7017 | RegenBlock | NaturalHeal.cs:218 |
| `bonus2 bSkillVariableCast` | 8 | read | pc.cpp:4993 | skill.cpp:10292 | SkillVarCast | SkillItemBonus.cs:35 |
| `bonus bDefRate` | 7 | read | pc.cpp:4108 | status.cpp:4576,4578,4579<br>pc.cpp:10324 | DefRate | PlayerParamsPort.cs:110<br>StatusCalcPort.cs:428 |
| `bonus bNoSizeFix` | 7 | read | pc.cpp:4160 | battle.cpp:2429,2581<br>pc.cpp:10337 | NoSizeFix | WeaponAttack.cs:899,935 |
| `bonus bUnbreakableShield` | 7 | read | pc.cpp:4272 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus2 bAddDefMonster` | 7 | read | pc.cpp:4618 | battle.cpp:1141 | AddDef | WeaponAttack.cs:1581 |
| `bonus2 bAddRace2` | 7 | read | pc.cpp:4799 | battle.cpp:967,994,1015,1051 | Weapon.AddRace2 | WeaponAttack.cs:1488,1504,1518,1534 |
| `bonus bDefRatioAtkClass` | 5 | read | pc.cpp:4089 | battle.cpp:3182,3189 | Weapon.DefRatioAtkClass | WeaponAttack.cs:1416 |
| `bonus bNoWalkDelay` | 5 | read | pc.cpp:4468 | status.cpp:3807,4316,10736<br>pc.cpp:10345 | NoWalkDelay | Combat.cs:812<br>StatusCalcPort.cs:426<br>StatusChange.cs:315 |
| `bonus2 bAddMonsterDropItemGroup` | 5 | read | pc.cpp:4873 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus2 bAddSkillBlow` | 5 | read | pc.cpp:4749 | battle.cpp:2751,2754 | SkillBlown | SkillItemBonus.cs:99 |
| `bonus2 bComaRace` | 5 | read | pc.cpp:5079 | — | ComaRace（rathena 也沒讀）, BonusComa（rathena 也沒讀） | Combat.cs:927<br>Combat.cs:921 |
| `bonus2 bFixedCastrate` | 5 | read | pc.cpp:5025 | skill.cpp:10304 | SkillFixCastRate | SkillItemBonus.cs:37 |
| `bonus2 bSubDefEle` | 5 | read | pc.cpp:5070 | battle.cpp:1119,1179 | SubDefEle | MagicCardFix.cs:152<br>WeaponAttack.cs:1565 |
| `bonus5 bAutoSpellOnSkill` | 5 | read | pc.cpp:5403 | skill.cpp:1595 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bAgiVit` | 4 | read | pc.cpp:4239 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bDef2Rate` | 4 | read | pc.cpp:4112 | status.cpp:4426,4428,4429<br>pc.cpp:10325 | Def2Rate | PlayerParamsPort.cs:111<br>StatusCalcPort.cs:413 |
| `bonus bNoGemStone` | 4 | read | pc.cpp:4182 | skill.cpp:9907,9938,9941<br>pc.cpp:10341 | NoGemstone | UnitSkill.cs:375 |
| `bonus2 bSPDrainValueRace` | 4 | read | pc.cpp:4906 | battle.cpp:7027 | Weapon.SpDrainRace | ItemDrain.cs:52 |
| `bonus2 bSubSkill` | 4 | read | pc.cpp:5062 | pc.cpp:9597 | SubSkill | ThirdJobExtras.cs:133 |
| `bonus3 bAddMonsterIdDropItem` | 4 | read | pc.cpp:5173 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus bCriticalLong` | 3 | read | pc.cpp:4450 | battle.cpp:3052,3051 | CriticalRangeAtk, ArrowCri | WeaponAttack.cs:474<br>WeaponAttack.cs:474 |
| `bonus bMagicHPGainValue` | 3 | read | pc.cpp:4387 | skill.cpp:1772<br>pc.cpp:10382 | MagicHpGainValue | ItemAutoEffects.cs:379 |
| `bonus bMdefRate` | 3 | read | pc.cpp:4116 | status.cpp:4596,4598,4599<br>pc.cpp:10326 | MdefRate | PlayerParamsPort.cs:112<br>StatusCalcPort.cs:429 |
| `bonus bNoMagicDamage` | 3 | read | pc.cpp:4164 | battle.cpp:1691,1692<br>status.cpp:9298,9299<br>pc.cpp:10338 | NoMagicDamage | ItemDefense.cs:20<br>RebellionSkills.cs:89,90 |
| `bonus bUnbreakableShoes` | 3 | read | pc.cpp:4280 | skill.cpp:1964,1965<br>pc.cpp:10354,10355,10356,10357 +2 | UnbreakableEquip | EquipBreak.cs:56 |
| `bonus2 bComaClass` | 3 | read | pc.cpp:5074 | — | ComaClass（rathena 也沒讀）, BonusComa（rathena 也沒讀） | Combat.cs:926<br>Combat.cs:921 |
| `bonus2 bRegenPercentSP` | 3 | read | pc.cpp:4789 | status.cpp:15485 | PercentSpRegen | NaturalHeal.cs:335,359,365 |
| `bonus3 bSPVanishRaceRate` | 3 | read | pc.cpp:5241 | battle.cpp:6962,6963<br>status.cpp:3888 | SpVanishRace | ItemVanish.cs:93,94 |
| `bonus3 bSPVanishRate` | 3 | read | pc.cpp:5257 | battle.cpp:6730,6731 | SpVanish | ItemVanish.cs:33,40 |
| `bonus4 bSetDefRace` | 3 | read | pc.cpp:5347 | skill.cpp:1456,1457,1458 | DefSetRace | ItemAutoEffects.cs:289 |
| `bonus4 bSetMDefRace` | 3 | read | pc.cpp:5356 | status.cpp:3885<br>skill.cpp:1459,1460,1461 | MdefSetRace | ItemAutoEffects.cs:291 |
| `bonus bClassChange` | 2 | read | pc.cpp:4284 | skill.cpp:1579,1581<br>pc.cpp:10360 | ClassChange | MobSkills.cs:631<br>SageSkills.cs:654 |
| `bonus bMagicAtkDef` | 2 | read | pc.cpp:4045 | battle.cpp:930<br>pc.cpp:10316 | MagicDefRate | MagicCardFix.cs:118<br>PlayerParamsPort.cs:102 |
| `bonus bNoCastCancel2` | 2 | read | pc.cpp:4156 | pc.cpp:10336<br>unit.cpp:3426 | NoCastCancel2 | MinstrelSkills.cs:709 |
| `bonus bNoMadoFuel` | 2 | read | pc.cpp:4464 | skill.cpp:9951<br>pc.cpp:10344 | NoMadoFuel | UnitSkill.cs:383 |
| `bonus2 bExpAddClass` | 2 | read | pc.cpp:4859 | pc.cpp:8377,8378,8379,8380 | ExpAddClass | Experience.cs:97,98 |
| `bonus2 bGetZenyNum` | 2 | read | pc.cpp:4668 | mob.cpp:3315,3316 | GetZenyRate, GetZenyNum | MobRewards.cs:162<br>MobRewards.cs:162,164 |
| `bonus2 bIgnoreMResRaceRate` | 2 | read | pc.cpp:4953 | battle.cpp:6053 | IgnoreMresByRace | CardinalSkills.cs:141 |
| `bonus2 bIgnoreResRaceRate` | 2 | read | pc.cpp:4948 | battle.cpp:5591 | IgnoreResByRace | CardinalSkills.cs:132 |
| `bonus2 bRegenPercentHP` | 2 | read | pc.cpp:4779 | status.cpp:15485 | PercentHpRegen | NaturalHeal.cs:335,359,364 |
| `bonus2 bSubRace2` | 2 | read | pc.cpp:4821 | battle.cpp:902,1127,1196 | SubRace2 | MagicCardFix.cs:108,163<br>WeaponAttack.cs:1573 |
| `bonus3 bSubEle` | 2 | read | pc.cpp:5229 | battle.cpp:878,1093,1107,1169 | SubEle2 | MagicCardFix.cs:99,149<br>WeaponAttack.cs:1553,1560 |
| `bonus bAbsorbDmgMaxHP2` | 1 | read | pc.cpp:4447 | battle.cpp:1246,1247 | AbsorbDmgMaxHp2 | ItemDefense.cs:43,45 |
| `bonus bAtkRange` | 1 | read | pc.cpp:3943 | — | status.Rhw, status.Lhw | — |
| `bonus bCriticalRate` | 1 | read | pc.cpp:4071 | status.cpp:4436,4438,4439<br>pc.cpp:10320 | CriticalRate | PlayerParamsPort.cs:106<br>StatusCalcPort.cs:415 |
| `bonus bNonCritAtkRate` | 1 | read | pc.cpp:4300 | battle.cpp:5557<br>pc.cpp:10364 | NonCritAtkRate | WeaponAttack.cs:280 |
| `bonus bRestartFullRecover` | 1 | read | pc.cpp:4148 | status.cpp:1725,4384<br>pc.cpp:10334 | RestartFullRecover | AcolyteSkills.cs:153<br>DeathRevive.cs:90 |
| `bonus2 bAddItemSPHealRate` | 1 | read | pc.cpp:5108 | pc.cpp:10737 | ItemSpHealRate | ItemUsePort.cs:220 |
| `bonus2 bAddMagicDamageClass` | 1 | read | pc.cpp:4608 | battle.cpp:824 | AddMdmg | MagicCardFix.cs:71 |
| `bonus2 bMagicSubDefEle` | 1 | read | pc.cpp:5104 | battle.cpp:888 | MagicSubDefEle | MagicCardFix.cs:102 |
| `bonus2 bMagicSubSize` | 1 | read | pc.cpp:4816 | battle.cpp:897 | MagicSubSize | MagicCardFix.cs:106 |
| `bonus2 bSPVanishRate` | 1 | read | pc.cpp:4658 | battle.cpp:6730,6731 | SpVanish | ItemVanish.cs:33,40 |
| `bonus2 bSkillHeal` | 1 | read | pc.cpp:4729 | pc.cpp:9628 | SkillHeal | AlchemistSkills.cs:186<br>CreatorSkills.cs:111<br>SkillItemBonus.cs:84 |
| `bonus3 bHPVanishRaceRate` | 1 | read | pc.cpp:5249 | battle.cpp:6959,6960<br>status.cpp:3887 | HpVanishRace | ItemVanish.cs:91,92 |
| `bonus3 bStateNoRecoverRace` | 1 | read | pc.cpp:5269 | status.cpp:3886<br>skill.cpp:1462,1463,1464 | NoRecoverStateRace | ItemAutoEffects.cs:293 |
| `bonus3 bSubRace` | 1 | read | pc.cpp:5235 | battle.cpp:905,1130,1183 | SubRace3 | MagicCardFix.cs:111,157<br>WeaponAttack.cs:1576 |
| `bonus4 bAddEff` | 1 | read | pc.cpp:5330 | skill.cpp:1269 | Deferred | ItemAutoEffects.cs:79 |
| `bonus bAbsorbDmgMaxHP` | 0 | read | pc.cpp:4444 | battle.cpp:1241,1242 | AbsorbDmgMaxHp | ItemDefense.cs:38,40 |
| `bonus bAddItemSPHealRate` | 0 | read | pc.cpp:4472 | pc.cpp:10399,10733 | ItemSpHealRate2 | ItemUsePort.cs:218 |
| `bonus bAddMaxWeight` | 0 | read | pc.cpp:4440 | status.cpp:3677 | AddMaxWeight | StatusCalcPort.cs:537 |
| `bonus bAddStealRate` | 0 | read | pc.cpp:4312 | pc.cpp:6843,10367 | AddStealRate | ThiefSkills.cs:59 |
| `bonus bAgiDexStr` | 0 | read | pc.cpp:4245 | status.cpp:4093,4291,4293,4295 +13 | ParamBonus | StatusCalcPort.cs:288,331<br>StatusChange.cs:405 |
| `bonus bAtk` | 0 | read | pc.cpp:3752 | — | status.Rhw, status.Lhw | — |
| `bonus bAtk2` | 0 | read | pc.cpp:3762 | — | status.Rhw, status.Lhw | — |
| `bonus bCRateRate` | 0 | read | pc.cpp:4144 | status.cpp:4473,4475,4476<br>pc.cpp:10333 | CrateRate | StatusCalcPort.cs:422 |
| `bonus bCastrate` | 0 | read | pc.cpp:4424 | skill.cpp:10278,10279<br>pc.cpp:10394 | VarCastRate | SkillItemBonus.cs:30 |
| `bonus bCrate` | 0 | read | pc.cpp:3873 | — | status.Crate | — |
| `bonus bCritDefRate` | 0 | read | pc.cpp:4324 | battle.cpp:5654,5655<br>pc.cpp:10398 | CritDefRate | WeaponAttack.cs:321 |
| `bonus bCriticalDef` | 0 | read | pc.cpp:3992 | battle.cpp:3150,3151<br>pc.cpp:10303 | CriticalDef | PlayerParamsPort.cs:95<br>WeaponAttack.cs:507 |
| `bonus bDef2` | 0 | read | pc.cpp:3792 | — | status.Def2 | — |
| `bonus bDefRatioAtkEle` | 0 | read | pc.cpp:4075 | battle.cpp:3180,3187 | Weapon.DefRatioAtkEle | WeaponAttack.cs:1414 |
| `bonus bDefRatioAtkRace` | 0 | read | pc.cpp:4082 | battle.cpp:3181,3188 | Weapon.DefRatioAtkRace | WeaponAttack.cs:1415 |
| `bonus bDoubleAddRate` | 0 | read | pc.cpp:4008 | status.cpp:4221<br>pc.cpp:10307 | DoubleAddRate | PlayerParamsPort.cs:99<br>StatusCalcPort.cs:324 |
| `bonus bDoubleRate` | 0 | read | pc.cpp:4004 | battle.cpp:4313,4322<br>pc.cpp:10306 | DoubleRate | PlayerParamsPort.cs:98<br>WeaponAttack.cs:119 |
| `bonus bFlee2Rate` | 0 | read | pc.cpp:4104 | status.cpp:4443,4445,4446<br>pc.cpp:10323 | Flee2Rate | PlayerParamsPort.cs:109<br>StatusCalcPort.cs:416 |
| `bonus bFleeRate` | 0 | read | pc.cpp:4100 | status.cpp:4421,4423,4424<br>pc.cpp:10322 | FleeRate | PlayerParamsPort.cs:108<br>StatusCalcPort.cs:412 |
| `bonus bHPDrainValue` | 0 | read | pc.cpp:4349 | battle.cpp:7010 | Weapon.HpDrainClass | ItemDrain.cs:44 |
| `bonus bHPlusRate` | 0 | read | pc.cpp:4140 | status.cpp:4468,4470,4471<br>pc.cpp:10332 | HplusRate | StatusCalcPort.cs:421 |
| `bonus bHitRate` | 0 | read | pc.cpp:4096 | status.cpp:4416,4418,4419<br>pc.cpp:10321 | HitRate | PlayerParamsPort.cs:107<br>StatusCalcPort.cs:411 |
| `bonus bHplus` | 0 | read | pc.cpp:3867 | — | status.Hplus | — |
| `bonus bIgnoreDefEle` | 0 | read | pc.cpp:4016 | battle.cpp:3365,3371 | Weapon.IgnoreDefEle | WeaponAttack.cs:1436 |
| `bonus bIgnoreMdefEle` | 0 | read | pc.cpp:4053 | battle.cpp:6032 | IgnoreMdefEle | MagicCardFix.cs:184 |
| `bonus bIgnoreMdefRace` | 0 | read | pc.cpp:4058 | battle.cpp:6033 | IgnoreMdefRace | MagicCardFix.cs:185 |
| `bonus bLongHPGainValue` | 0 | read | pc.cpp:4379 | skill.cpp:1768<br>pc.cpp:10380 | LongHpGainValue | ItemAutoEffects.cs:374 |
| `bonus bLongWeaponDamageReturn` | 0 | read | pc.cpp:4207 | battle.cpp:6863,6864<br>pc.cpp:10349 | LongWeaponDamageReturn | StatusDamage.cs:165 |
| `bonus bMResRate` | 0 | read | pc.cpp:4136 | status.cpp:4463,4465,4466<br>pc.cpp:10331 | MresRate | StatusCalcPort.cs:420 |
| `bonus bMatk2` | 0 | read | pc.cpp:4407 | status.cpp:6346,6347,6348<br>pc.cpp:10387 | EmatkHidden | StatusCalcPort.cs:496,497 |
| `bonus bMaxAP` | 0 | read | pc.cpp:3922 | status.cpp:3437 | Ap | ApPort.cs:34 |
| `bonus bMaxAPrate` | 0 | read | pc.cpp:3935 | status.cpp:3479<br>pc.cpp:10290 | ApRate | ApPort.cs:35 |
| `bonus bMdef2` | 0 | read | pc.cpp:3811 | — | status.Mdef2 | — |
| `bonus bMdef2Rate` | 0 | read | pc.cpp:4120 | status.cpp:4431,4433,4434<br>pc.cpp:10327 | Mdef2Rate | PlayerParamsPort.cs:113<br>StatusCalcPort.cs:414 |
| `bonus bMiscAtkDef` | 0 | read | pc.cpp:4049 | battle.cpp:1199<br>pc.cpp:10317 | MiscDefRate | MagicCardFix.cs:167<br>PlayerParamsPort.cs:103 |
| `bonus bMres` | 0 | read | pc.cpp:3861 | — | status.Mres | — |
| `bonus bNoMiscDamage` | 0 | read | pc.cpp:4176 | battle.cpp:1694,1695<br>pc.cpp:10340 | NoMiscDamage | ItemDefense.cs:21 |
| `bonus bNoWeaponDamage` | 0 | read | pc.cpp:4170 | battle.cpp:1688,1689<br>pc.cpp:10339 | NoWeaponDamage | ItemDefense.cs:19 |
| `bonus bPAtkRate` | 0 | read | pc.cpp:4124 | status.cpp:4448,4450,4451<br>pc.cpp:10328 | PatkRate | StatusCalcPort.cs:417 |
| `bonus bPatk` | 0 | read | pc.cpp:3843 | — | status.Patk | — |
| `bonus bPerfectHide` | 0 | read | pc.cpp:4252 | status.cpp:2246,2248,2327,2329<br>pc.cpp:10352 | PerfectHiding | Combat.cs:219,257<br>MechanicSkills.cs:721 |
| `bonus bPerfectHitRate` | 0 | read | pc.cpp:4063 | battle.cpp:3242<br>pc.cpp:10318 | PerfectHit | PlayerParamsPort.cs:104<br>WeaponAttack.cs:518 |
| `bonus bResRate` | 0 | read | pc.cpp:4132 | status.cpp:4458,4460,4461<br>pc.cpp:10330 | ResRate | StatusCalcPort.cs:419 |
| `bonus bSMatkRate` | 0 | read | pc.cpp:4128 | status.cpp:4453,4455,4456<br>pc.cpp:10329 | SmatkRate | StatusCalcPort.cs:418 |
| `bonus bSkillRatio` | 0 | read | pc.cpp:4288 | battle.cpp:4424,5874<br>pc.cpp:10361 | SkillRatio | MagicCardFix.cs:200<br>WeaponAttack.cs:969 |
| `bonus bSmatk` | 0 | read | pc.cpp:3849 | — | status.Smatk | — |
| `bonus bSpeedAddRate` | 0 | read | pc.cpp:3968 | status.cpp:8137,8138,8199,8200<br>pc.cpp:10293 | SpeedAddRate | PlayerParamsPort.cs:91<br>StatusCalcPort.cs:533 |
| `bonus bSplashAddRange` | 0 | read | pc.cpp:4200 | status.cpp:4223<br>pc.cpp:10347 | SplashAddRange | StatusCalcPort.cs:326 |
| `bonus bUnbreakable` | 0 | read | pc.cpp:4256 | skill.cpp:1966,1967<br>pc.cpp:10353 | Unbreakable | EquipBreak.cs:57 |
| `bonus bUnstripable` | 0 | read | pc.cpp:4336 | status.cpp:10379,10401,10413,10425 +3<br>pc.cpp:10370,10373,10375,10376 | UnstripableEquip | AbyssChaserSkills.cs:349<br>EquipBreak.cs:165,178,185,192<br>ShadowChaserSkills.cs:744 |
| `bonus bUnstripableArmor` | 0 | read | pc.cpp:4336 | status.cpp:10379,10401,10413,10425 +3<br>pc.cpp:10370,10373,10375,10376 | UnstripableEquip | AbyssChaserSkills.cs:349<br>EquipBreak.cs:165,178,185,192<br>ShadowChaserSkills.cs:744 |
| `bonus bUnstripableHelm` | 0 | read | pc.cpp:4341 | status.cpp:10379,10401,10413,10425 +3<br>pc.cpp:10370,10373,10375,10376 | UnstripableEquip | AbyssChaserSkills.cs:349<br>EquipBreak.cs:165,178,185,192<br>ShadowChaserSkills.cs:744 |
| `bonus bUnstripableShield` | 0 | read | pc.cpp:4345 | status.cpp:10379,10401,10413,10425 +3<br>pc.cpp:10370,10373,10375,10376 | UnstripableEquip | AbyssChaserSkills.cs:349<br>EquipBreak.cs:165,178,185,192<br>ShadowChaserSkills.cs:744 |
| `bonus bUnstripableWeapon` | 0 | read | pc.cpp:4332 | status.cpp:10379,10401,10413,10425 +3<br>pc.cpp:10370,10373,10375,10376 | UnstripableEquip | AbyssChaserSkills.cs:349<br>EquipBreak.cs:165,178,185,192<br>ShadowChaserSkills.cs:744 |
| `bonus bVariableCast` | 0 | read | pc.cpp:4411 | skill.cpp:10282,10283<br>pc.cpp:10390 | AddVarCast | SkillItemBonus.cs:32 |
| `bonus bWeaponAtkRate` | 0 | read | pc.cpp:4456 | status.cpp:3971,3972 | WeaponAtkRate | StatusCalcPort.cs:238 |
| `bonus bWeaponMatkRate` | 0 | read | pc.cpp:4460 | status.cpp:4001,4002 | WeaponMatkRate | StatusCalcPort.cs:249 |
| `bonus2 bAddGetZenyNum` | 0 | read | pc.cpp:4674 | mob.cpp:3315,3316 | GetZenyRate, GetZenyNum | MobRewards.cs:162<br>MobRewards.cs:162,164 |
| `bonus2 bAddItemGroupSPHealRate` | 0 | read | pc.cpp:5125 | pc.cpp:10735 | ItemGroupSpHealRate | ItemUsePort.cs:219 |
| `bonus2 bAddMdefMonster` | 0 | read | pc.cpp:4628 | battle.cpp:917 | AddMdef | MagicCardFix.cs:116 |
| `bonus2 bCastrate` | 0 | read | pc.cpp:5014 | skill.cpp:10298 | SkillCastRate | SkillItemBonus.cs:36 |
| `bonus2 bDropAddClass` | 0 | read | pc.cpp:5099 | mob.cpp:2846 | DropAddClass | MobRewards.cs:114,115 |
| `bonus2 bHPDrainValueClass` | 0 | read | pc.cpp:4915 | battle.cpp:7010 | Weapon.HpDrainClass | ItemDrain.cs:44 |
| `bonus2 bHPDrainValueRace` | 0 | read | pc.cpp:4897 | battle.cpp:7026 | Weapon.HpDrainRace | ItemDrain.cs:51 |
| `bonus2 bHPVanishRate` | 0 | read | pc.cpp:4663 | battle.cpp:6717,6718 | HpVanish | ItemVanish.cs:33,35 |
| `bonus2 bIgnoreMdefRace2Rate` | 0 | read | pc.cpp:5089 | battle.cpp:6087 | IgnoreMdefByRace2 | MagicCardFix.cs:195 |
| `bonus2 bMagicAddRace2` | 0 | read | pc.cpp:5084 | battle.cpp:823 | MagicAddRace2 | MagicCardFix.cs:69 |
| `bonus2 bSPDrainValueClass` | 0 | read | pc.cpp:4924 | battle.cpp:7013 | Weapon.SpDrainClass | ItemDrain.cs:46 |
| `bonus2 bSkillDelay` | 0 | read | pc.cpp:4973 | skill.cpp:10477<br>mob.cpp:4302 | SkillDelay | SkillItemBonus.cs:47 |
| `bonus2 bSkillHeal2` | 0 | read | pc.cpp:4739 | pc.cpp:9643 | SkillHeal2 | AlchemistSkills.cs:196<br>CreatorSkills.cs:60<br>SkillItemBonus.cs:89 |
| `bonus2 bWeaponAtk` | 0 | read | pc.cpp:4701 | — | WeaponAtk（rathena 也沒讀） | — |
| `bonus2 bWeaponComaClass` | 0 | read | pc.cpp:4694 | — | WeaponComaClass（rathena 也沒讀）, BonusComa（rathena 也沒讀） | Combat.cs:930<br>Combat.cs:921 |
| `bonus2 bWeaponComaEle` | 0 | read | pc.cpp:4680 | — | WeaponComaEle（rathena 也沒讀）, BonusComa（rathena 也沒讀） | Combat.cs:933<br>Combat.cs:921 |
| `bonus2 bWeaponComaRace` | 0 | read | pc.cpp:4687 | — | WeaponComaRace（rathena 也沒讀）, BonusComa（rathena 也沒讀） | Combat.cs:934<br>Combat.cs:921 |
| `bonus2 bWeaponSubSize` | 0 | read | pc.cpp:4811 | battle.cpp:1125 | WeaponSubSize | WeaponAttack.cs:1571 |
| `bonus3 bAddClassDropItem` | 0 | read | pc.cpp:5177 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus3 bAddClassDropItemGroup` | 0 | read | pc.cpp:5201 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus3 bAddEle` | 0 | read | pc.cpp:5223 | battle.cpp:950,981,1002,1026 +1 | Weapon.AddEle2 | WeaponAttack.cs:1482,1499,1513,1526 +1 |
| `bonus3 bAddMonsterDropItemGroup` | 0 | read | pc.cpp:5197 | mob.cpp:3274 | AddDrops | MobRewards.cs:137 |
| `bonus3 bHPVanishRate` | 0 | read | pc.cpp:5263 | battle.cpp:6717,6718 | HpVanish | ItemVanish.cs:33,35 |
| `bonus4 bAddEffOnSkill` | 0 | read | pc.cpp:5341 | skill.cpp:1312 | Deferred | ItemAutoEffects.cs:79 |
| `bonus4 bAddEffWhenHit` | 0 | read | pc.cpp:5335 | skill.cpp:1708 | Deferred | ItemAutoEffects.cs:79 |
| `bonus5 bAddEffOnSkill` | 0 | read | pc.cpp:5408 | skill.cpp:1312 | Deferred | ItemAutoEffects.cs:79 |

ro_server 欄位加了程式碼格式的，表示沒有人讀。讀取位置是「檔名:行號」，同一檔超過 4 處時只列前 4 處並標出其餘數量。
