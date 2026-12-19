# 424 ro_server 技能單元涵蓋表

> 由 `ro_server/tools/gate/unit_coverage.py` 產生，不要手改；改了程式就重跑一次。G-S4 閘門會讀同一份結果，`handled` 數只能升不能降（`ro_server/tools/gate/baseline.json` 的 `unitCoverage`）。

rathena `enum e_skill_unit_id`（`upstream/rathena/src/map/skill.hpp`）共 184 種單元（不含 `UNT_MAX`）：handled 57、placed 87、missing 40。

判定方式：

- **handled**：ro_server 有這個編號的 `Unt*` 常數，而且除了宣告之外還有地方用到（例如 `SkillUnits.OnPlace` 的 case）。
- **placed**：沒有常數，但放這個單元的技能在 ro_server 的技能程式裡有出現。單元群組會照 skill_db 建立，格子的效果可能是用技能編號處理的（例如 `SageSkills.FieldStatus` 處理 Volcano）。補之前先查一下。
- **missing**：兩者都沒有。

這是看原始碼文字的推論，用別的方式處理的單元會被歸成 placed 或 missing。「放這個單元的技能」來自 `db/re/skill_db.yml` 的 `Unit: Id` 與 `AlternateId`。

| 單元 | 編號 | 狀態 | 放這個單元的技能 | ro_server 常數 | 用到的檔案 | rathena 註解 |
| --- | --- | --- | --- | --- | --- | --- |
| `UNT_SAFETYWALL` | 0x7e | handled | `MG_SAFETYWALL`, `MH_STEINWAND` | `UntSafetyWall` | `SkillUnits.cs` |  |
| `UNT_FIREWALL` | 0x7f | handled | `MG_FIREWALL`, `GN_WALLOFTHORN` | `UntFireWall` | `GeneticSkills.cs`, `SkillUnits.cs` |  |
| `UNT_WARP_WAITING` | 0x80 | handled | `AL_WARP` | `UntWarpWaiting` | `SkillUnits.cs`, `MobWarp.cs` |  |
| `UNT_WARP_ACTIVE` | 0x81 | handled | `AL_WARP` | `UntWarpActive` | `SkillUnits.cs` |  |
| `UNT_BENEDICTIO` | 0x82 | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_SANCTUARY` | 0x83 | handled | `PR_SANCTUARY` | `UntSanctuary` | `SkillUnits.cs` |  |
| `UNT_MAGNUS` | 0x84 | handled | `PR_MAGNUS` | `UntMagnus` | `SkillUnits.cs` |  |
| `UNT_PNEUMA` | 0x85 | handled | `AL_PNEUMA` | `UntPneuma` | `SkillUnits.cs` |  |
| `UNT_DUMMYSKILL` | 0x86 | handled | `MG_THUNDERSTORM`, `WZ_METEOR`, `WZ_VERMILION`, `WZ_WATERBALL`, `WZ_STORMGUST`, `WZ_HEAVENDRIVE`, `CR_GRANDCROSS`, `NPC_GRANDDARKNESS`, `SG_SUN_WARM`, `SG_MOON_WARM`, `SG_STAR_WARM`, `GS_DESPERADO`, `NJ_BAKUENRYU`, `NJ_HYOUSYOURAKU`, `NJ_RAIGEKISAI`, `NPC_COMET`, `NPC_STORMGUST2`, `NPC_RAINOFMETEOR`, `NPC_GROUNDDRIVE`, `WL_COMET`, `SO_EARTHGRAVE`, `SO_DIAMONDDUST`, `GN_CRAZYWEED_ATK`, `KO_BAKURETSU`, `KO_MUCHANAGE`, `KO_HUUMARANKA`, `SU_CN_METEOR`, `SU_CN_METEOR2`, `AG_VIOLENT_QUAKE_ATK`, `AG_ALL_BLOOM_ATK`, `AG_ALL_BLOOM_ATK2`, `ABC_ABYSS_STRIKE`, `EM_DIAMOND_STORM`, `EM_TERRA_DRIVE`, `SOA_TALISMAN_OF_BLACK_TORTOISE`, `HN_METEOR_STORM_BUSTER`, `SS_KUNAIKUSSETSU`, `MH_XENO_SLASHER` | `UntDummySkill` | `SkillUnits.cs` | These show no effect on the client |
| `UNT_FIREPILLAR_WAITING` | 0x87 | handled | `WZ_FIREPILLAR` | `UntFirePillarWaiting` | `SkillUnits.cs` |  |
| `UNT_FIREPILLAR_ACTIVE` | 0x88 | handled | `WZ_FIREPILLAR` | `UntFirePillarActive` | `SkillUnits.cs` |  |
| `UNT_HIDDEN_TRAP` | 0x89 | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_TRAP` | 0x8a | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_HIDDEN_WARP_NPC` | 0x8b | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_USED_TRAPS` | 0x8c | handled | （skill_db 沒有） | `UntUsedTraps` | `GunslingerSkills.cs`, `HunterSkills.cs`, `MinstrelSkills.cs`, `RangerSkills.cs`, `RebellionSkills.cs`, `SkillUnitBlocks.cs`, `SkillUnits.cs`, `ThirdJobGapSkills.cs`, `WallOfThornFire.cs` |  |
| `UNT_ICEWALL` | 0x8d | handled | `WZ_ICEWALL` | `UntIceWall` | `SkillUnits.cs` |  |
| `UNT_QUAGMIRE` | 0x8e | handled | `WZ_QUAGMIRE` | `UntQuagmire` | `SkillUnits.cs` |  |
| `UNT_BLASTMINE` | 0x8f | handled | `HT_BLASTMINE` | `UntBlastMine` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_SKIDTRAP` | 0x90 | handled | `HT_SKIDTRAP`, `MA_SKIDTRAP` | `UntSkidTrap` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_ANKLESNARE` | 0x91 | handled | `HT_ANKLESNARE`, `SC_ESCAPE` | `UntAnkleSnare` | `HunterSkills.cs`, `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_VENOMDUST` | 0x92 | handled | `AS_VENOMDUST` | `UntVenomDust` | `SkillUnits.cs` |  |
| `UNT_LANDMINE` | 0x93 | handled | `HT_LANDMINE`, `MA_LANDMINE` | `UntLandMine` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_SHOCKWAVE` | 0x94 | handled | `HT_SHOCKWAVE` | `UntShockwave` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_SANDMAN` | 0x95 | handled | `HT_SANDMAN`, `MA_SANDMAN` | `UntSandman` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_FLASHER` | 0x96 | handled | `HT_FLASHER` | `UntFlasher` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_FREEZINGTRAP` | 0x97 | handled | `HT_FREEZINGTRAP`, `MA_FREEZINGTRAP` | `UntFreezingTrap` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_CLAYMORETRAP` | 0x98 | handled | `HT_CLAYMORETRAP` | `UntClaymoreTrap` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_TALKIEBOX` | 0x99 | handled | `HT_TALKIEBOX` | `UntTalkieBox` | `HunterSkills.cs`, `SkillUnits.cs` |  |
| `UNT_VOLCANO` | 0x9a | placed | `SA_VOLCANO` |  |  |  |
| `UNT_DELUGE` | 0x9b | placed | `SA_DELUGE` |  |  |  |
| `UNT_VIOLENTGALE` | 0x9c | placed | `SA_VIOLENTGALE` |  |  |  |
| `UNT_LANDPROTECTOR` | 0x9d | placed | `SA_LANDPROTECTOR` |  |  |  |
| `UNT_LULLABY` | 0x9e | missing | （skill_db 沒有） |  |  |  |
| `UNT_RICHMANKIM` | 0x9f | missing | （skill_db 沒有） |  |  |  |
| `UNT_ETERNALCHAOS` | 0xa0 | missing | （skill_db 沒有） |  |  |  |
| `UNT_DRUMBATTLEFIELD` | 0xa1 | missing | （skill_db 沒有） |  |  |  |
| `UNT_RINGNIBELUNGEN` | 0xa2 | missing | （skill_db 沒有） |  |  |  |
| `UNT_ROKISWEIL` | 0xa3 | missing | （skill_db 沒有） |  |  |  |
| `UNT_INTOABYSS` | 0xa4 | missing | （skill_db 沒有） |  |  |  |
| `UNT_SIEGFRIED` | 0xa5 | missing | （skill_db 沒有） |  |  |  |
| `UNT_DISSONANCE` | 0xa6 | missing | （skill_db 沒有） |  |  |  |
| `UNT_WHISTLE` | 0xa7 | missing | （skill_db 沒有） |  |  |  |
| `UNT_ASSASSINCROSS` | 0xa8 | missing | （skill_db 沒有） |  |  |  |
| `UNT_POEMBRAGI` | 0xa9 | missing | （skill_db 沒有） |  |  |  |
| `UNT_APPLEIDUN` | 0xaa | missing | （skill_db 沒有） |  |  |  |
| `UNT_UGLYDANCE` | 0xab | missing | （skill_db 沒有） |  |  |  |
| `UNT_HUMMING` | 0xac | missing | （skill_db 沒有） |  |  |  |
| `UNT_DONTFORGETME` | 0xad | missing | （skill_db 沒有） |  |  |  |
| `UNT_FORTUNEKISS` | 0xae | missing | （skill_db 沒有） |  |  |  |
| `UNT_SERVICEFORYOU` | 0xaf | missing | （skill_db 沒有） |  |  |  |
| `UNT_GRAFFITI` | 0xb0 | handled | `RG_GRAFFITI` | `UntGraffiti` | `RogueSkills.cs`, `SkillUnits.cs` |  |
| `UNT_DEMONSTRATION` | 0xb1 | handled | `AM_DEMONSTRATION` | `UntDemonstration` | `SkillUnits.cs` |  |
| `UNT_CALLFAMILY` | 0xb2 | handled | `WE_CALLPARTNER`, `WE_CALLPARENT`, `WE_CALLBABY` | `UntCallFamily` | `WeddingSkills.cs` |  |
| `UNT_GOSPEL` | 0xb3 | placed | `PA_GOSPEL` |  |  |  |
| `UNT_BASILICA` | 0xb4 | missing | （skill_db 沒有） |  |  |  |
| `UNT_MOONLIT` | 0xb5 | placed | `CG_MOONLIT` |  |  |  |
| `UNT_FOGWALL` | 0xb6 | placed | `PF_FOGWALL` |  |  |  |
| `UNT_SPIDERWEB` | 0xb7 | placed | `PF_SPIDERWEB` |  |  |  |
| `UNT_GRAVITATION` | 0xb8 | placed | `HW_GRAVITATION` |  |  |  |
| `UNT_HERMODE` | 0xb9 | missing | （skill_db 沒有） |  |  |  |
| `UNT_KAENSIN` | 0xba | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_SUITON` | 0xbb | placed | `NJ_SUITON` |  |  |  |
| `UNT_TATAMIGAESHI` | 0xbc | placed | `NJ_TATAMIGAESHI` |  |  |  |
| `UNT_KAEN` | 0xbd | placed | `NJ_KAENSIN` |  |  |  |
| `UNT_GROUNDDRIFT_WIND` | 0xbe | placed | `GS_GROUNDDRIFT` |  |  |  |
| `UNT_GROUNDDRIFT_DARK` | 0xbf | missing | （skill_db 沒有） |  |  |  |
| `UNT_GROUNDDRIFT_POISON` | 0xc0 | missing | （skill_db 沒有） |  |  |  |
| `UNT_GROUNDDRIFT_WATER` | 0xc1 | handled | （skill_db 沒有） | `UntGdLeadership` | `GuildActiveSkills.cs` |  |
| `UNT_GROUNDDRIFT_FIRE` | 0xc2 | handled | （skill_db 沒有） | `UntGdGlorywounds` | `GuildActiveSkills.cs` |  |
| `UNT_DEATHWAVE` | 0xc3 | handled | （skill_db 沒有） | `UntGdSoulcold` | `GuildActiveSkills.cs` | TODO |
| `UNT_WATERATTACK` | 0xc4 | handled | （skill_db 沒有） | `UntGdHawkeyes` | `GuildActiveSkills.cs` | TODO |
| `UNT_WINDATTACK` | 0xc5 | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_EARTHQUAKE` | 0xc6 | placed | `NPC_EARTHQUAKE` |  |  |  |
| `UNT_EVILLAND` | 0xc7 | handled | `NPC_EVILLAND` | `UntEvilLand` | `MonsterUnitSkills.cs` |  |
| `UNT_DARK_RUNNER` | 0xc8 | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_DARK_TRANSFER` | 0xc9 | missing | （skill_db 沒有） |  |  | TODO |
| `UNT_EPICLESIS` | 0xca | handled | `AB_EPICLESIS` | `UntEpiclesis` | `ArchBishopSkills.cs`, `SkillUnits.cs` |  |
| `UNT_EARTHSTRAIN` | 0xcb | handled | `WL_EARTHSTRAIN` | `UntEarthStrain` | `WarlockSkills.cs` |  |
| `UNT_MANHOLE` | 0xcc | placed | `SC_MANHOLE` |  |  |  |
| `UNT_DIMENSIONDOOR` | 0xcd | placed | `SC_DIMENSIONDOOR` |  |  |  |
| `UNT_CHAOSPANIC` | 0xce | placed | `SC_CHAOSPANIC` |  |  |  |
| `UNT_MAELSTROM` | 0xcf | placed | `SC_MAELSTROM` |  |  |  |
| `UNT_BLOODYLUST` | 0xd0 | placed | `SC_BLOODYLUST` |  |  |  |
| `UNT_FEINTBOMB` | 0xd1 | placed | `SC_FEINTBOMB` |  |  |  |
| `UNT_MAGENTATRAP` | 0xd2 | handled | `RA_MAGENTATRAP` | `UntMagentaTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_COBALTTRAP` | 0xd3 | handled | `RA_COBALTTRAP` | `UntCobaltTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_MAIZETRAP` | 0xd4 | handled | `RA_MAIZETRAP` | `UntMaizeTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_VERDURETRAP` | 0xd5 | handled | `RA_VERDURETRAP` | `UntVerdureTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_FIRINGTRAP` | 0xd6 | handled | `RA_FIRINGTRAP` | `UntFiringTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_ICEBOUNDTRAP` | 0xd7 | handled | `RA_ICEBOUNDTRAP` | `UntIceboundTrap` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_ELECTRICSHOCKER` | 0xd8 | handled | `RA_ELECTRICSHOCKER` | `UntElectricShocker` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_CLUSTERBOMB` | 0xd9 | handled | `RA_CLUSTERBOMB` | `UntClusterBomb` | `RangerSkills.cs`, `SkillUnits.cs` |  |
| `UNT_REVERBERATION` | 0xda | handled | `NPC_REVERBERATION` | `UntReverberation` | `MinstrelSkills.cs`, `SkillUnits.cs` |  |
| `UNT_SEVERE_RAINSTORM` | 0xdb | placed | `WM_SEVERE_RAINSTORM` |  |  |  |
| `UNT_FIREWALK` | 0xdc | placed | `NPC_FIREWALK`, `SO_FIREWALK` |  |  |  |
| `UNT_ELECTRICWALK` | 0xdd | placed | `NPC_ELECTRICWALK`, `SO_ELECTRICWALK` |  |  |  |
| `UNT_NETHERWORLD` | 0xde | handled | `WM_POEMOFNETHERWORLD` | `UntNetherworld` | `SkillUnits.cs`, `ThirdJobGapSkills.cs` |  |
| `UNT_PSYCHIC_WAVE` | 0xdf | placed | `NPC_PSYCHIC_WAVE`, `SO_PSYCHIC_WAVE` |  |  |  |
| `UNT_CLOUD_KILL` | 0xe0 | placed | `NPC_CLOUD_KILL`, `SO_CLOUD_KILL` |  |  |  |
| `UNT_POISONSMOKE` | 0xe1 | placed | `GC_POISONSMOKE` |  |  |  |
| `UNT_NEUTRALBARRIER` | 0xe2 | placed | `NC_NEUTRALBARRIER` |  |  |  |
| `UNT_STEALTHFIELD` | 0xe3 | placed | `NC_STEALTHFIELD` |  |  |  |
| `UNT_WARMER` | 0xe4 | placed | `SO_WARMER` |  |  |  |
| `UNT_THORNS_TRAP` | 0xe5 | placed | `GN_THORNS_TRAP` |  |  |  |
| `UNT_WALLOFTHORN` | 0xe6 | handled | `GN_WALLOFTHORN` | `UntWallOfThorn` | `GeneticSkills.cs`, `SkillUnits.cs`, `WallOfThornFire.cs` |  |
| `UNT_DEMONIC_FIRE` | 0xe7 | placed | `GN_DEMONIC_FIRE` |  |  |  |
| `UNT_FIRE_EXPANSION_SMOKE_POWDER` | 0xe8 | placed | `GN_FIRE_EXPANSION_SMOKE_POWDER` |  |  |  |
| `UNT_FIRE_EXPANSION_TEAR_GAS` | 0xe9 | placed | `GN_FIRE_EXPANSION_TEAR_GAS` |  |  |  |
| `UNT_HELLS_PLANT` | 0xea | missing | （skill_db 沒有） |  |  | No longer a unit skill |
| `UNT_VACUUM_EXTREME` | 0xeb | placed | `SO_VACUUM_EXTREME` |  |  |  |
| `UNT_BANDING` | 0xec | placed | `LG_BANDING` |  |  |  |
| `UNT_FIRE_MANTLE` | 0xed | placed | `EL_FIRE_MANTLE` |  |  |  |
| `UNT_WATER_BARRIER` | 0xee | placed | `EL_WATER_BARRIER` |  |  |  |
| `UNT_ZEPHYR` | 0xef | placed | `EL_ZEPHYR` |  |  |  |
| `UNT_POWER_OF_GAIA` | 0xf0 | placed | `EL_POWER_OF_GAIA` |  |  |  |
| `UNT_FIRE_INSIGNIA` | 0xf1 | placed | `SO_FIRE_INSIGNIA` |  |  |  |
| `UNT_WATER_INSIGNIA` | 0xf2 | placed | `SO_WATER_INSIGNIA` |  |  |  |
| `UNT_WIND_INSIGNIA` | 0xf3 | placed | `SO_WIND_INSIGNIA` |  |  |  |
| `UNT_EARTH_INSIGNIA` | 0xf4 | placed | `SO_EARTH_INSIGNIA` |  |  |  |
| `UNT_POISON_MIST` | 0xf5 | handled | `MH_POISON_MIST` | `UntPoisonMist` | `HomunSkills.cs` |  |
| `UNT_LAVA_SLIDE` | 0xf6 | handled | `MH_LAVA_SLIDE`, `MH_BLAST_FORGE` | `UntLavaSlide` | `HomunSkills.cs` |  |
| `UNT_VOLCANIC_ASH` | 0xf7 | handled | `MH_VOLCANIC_ASH` | `UntVolcanicAsh` | `HomunSkills.cs` |  |
| `UNT_ZENKAI_WATER` | 0xf8 | placed | `KO_ZENKAI` |  |  |  |
| `UNT_ZENKAI_LAND` | 0xf9 | missing | （skill_db 沒有） |  |  |  |
| `UNT_ZENKAI_FIRE` | 0xfa | missing | （skill_db 沒有） |  |  |  |
| `UNT_ZENKAI_WIND` | 0xfb | missing | （skill_db 沒有） |  |  |  |
| `UNT_MAKIBISHI` | 0xfc | placed | `KO_MAKIBISHI` |  |  |  |
| `UNT_VENOMFOG` | 0xfd | handled | `NPC_VENOMFOG` | `UntVenomFog` | `MonsterUnitSkills.cs` |  |
| `UNT_ICEMINE` | 0xfe | handled | `NPC_ICEMINE` | `UntIceMine` | `MonsterUnitSkills.cs` |  |
| `UNT_FLAMECROSS` | 0xff | handled | `NPC_FLAMECROSS` | `UntFlameCross` | `MonsterUnitSkills.cs` |  |
| `UNT_HELLBURNING` | 0x100 | handled | `NPC_HELLBURNING` | `UntHellBurning` | `MonsterUnitSkills.cs` |  |
| `UNT_MAGMA_ERUPTION` | 0x101 | placed | `NPC_MAGMA_ERUPTION`, `NC_MAGMA_ERUPTION` |  |  |  |
| `UNT_KINGS_GRACE` | 0x102 | placed | `LG_KINGS_GRACE` |  |  |  |
| `UNT_GLITTERING_GREED` | 0x103 | missing | （skill_db 沒有） |  |  |  |
| `UNT_B_TRAP` | 0x104 | placed | `RL_B_TRAP` |  |  |  |
| `UNT_FIRE_RAIN` | 0x105 | placed | `RL_FIRE_RAIN` |  |  |  |
| `UNT_CATNIPPOWDER` | 0x106 | placed | `SU_CN_POWDERING` |  |  |  |
| `UNT_NYANGGRASS` | 0x107 | placed | `SU_NYANGGRASS` |  |  |  |
| `UNT_GROUNDDRIFT_NEUTRAL` | 0x108 | missing | （skill_db 沒有） |  |  |  |
| `UNT_CREATINGSTAR` | 0x109 | placed | `SJ_BOOKOFCREATINGSTAR` |  |  |  |
| `UNT_RAIN_OF_CRYSTAL` | 0x10a | placed | `AG_RAIN_OF_CRYSTAL` |  |  |  |
| `UNT_MYSTERY_ILLUSION` | 0x10b | placed | `AG_MYSTERY_ILLUSION` |  |  |  |
| `UNT_SEEDTRAP` | 0x10c | missing | （skill_db 沒有） |  |  |  |
| `UNT_STRANTUM_TREMOR` | 0x10d | placed | `AG_STRANTUM_TREMOR` |  |  |  |
| `UNT_VIOLENT_QUAKE` | 0x10e | placed | `AG_VIOLENT_QUAKE` |  |  |  |
| `UNT_ALL_BLOOM` | 0x10f | placed | `AG_ALL_BLOOM` |  |  |  |
| `UNT_TORNADO_STORM` | 0x110 | placed | `AG_TORNADO_STORM` |  |  |  |
| `UNT_FLORAL_FLARE_ROAD` | 0x111 | placed | `AG_FLORAL_FLARE_ROAD` |  |  |  |
| `UNT_ASTRAL_STRIKE` | 0x112 | placed | `AG_ASTRAL_STRIKE` |  |  |  |
| `UNT_CROSS_RAIN` | 0x113 | placed | `IG_CROSS_RAIN` |  |  |  |
| `UNT_PNEUMATICUS_PROCELLA` | 0x114 | placed | `CD_PNEUMATICUS_PROCELLA` |  |  |  |
| `UNT_ABYSS_SQUARE` | 0x115 | placed | `ABC_ABYSS_SQUARE` |  |  |  |
| `UNT_ACIDIFIED_ZONE_WATER` | 0x116 | placed | `BO_ACIDIFIED_ZONE_WATER` |  |  |  |
| `UNT_ACIDIFIED_ZONE_GROUND` | 0x117 | placed | `BO_ACIDIFIED_ZONE_GROUND` |  |  |  |
| `UNT_ACIDIFIED_ZONE_WIND` | 0x118 | placed | `BO_ACIDIFIED_ZONE_WIND` |  |  |  |
| `UNT_ACIDIFIED_ZONE_FIRE` | 0x119 | placed | `BO_ACIDIFIED_ZONE_FIRE` |  |  |  |
| `UNT_LIGHTNING_LAND` | 0x11a | placed | `EM_LIGHTNING_LAND` |  |  |  |
| `UNT_VENOM_SWAMP` | 0x11b | placed | `EM_VENOM_SWAMP` |  |  |  |
| `UNT_CONFLAGRATION` | 0x11c | placed | `EM_CONFLAGRATION` |  |  |  |
| `UNT_CANE_OF_EVIL_EYE` | 0x11d | handled | `NPC_CANE_OF_EVIL_EYE` | `UntCaneOfEvilEye` | `MonsterUnitSkills.cs` |  |
| `UNT_TWINKLING_GALAXY` | 0x11e | placed | `SKE_TWINKLING_GALAXY` |  |  |  |
| `UNT_STAR_CANNON` | 0x11f | placed | `SKE_STAR_CANNON` |  |  |  |
| `UNT_GRENADES_DROPPING` | 0x120 | placed | `NW_GRENADES_DROPPING` |  |  |  |
| `UNT_UNKNOWN_2` | 0x121 | missing | （skill_db 沒有） |  |  | Shows Nothing |
| `UNT_FUUMASHOUAKU` | 0x122 | placed | `SS_FUUMASHOUAKU` |  |  | Huuma Shuriken - Grasp |
| `UNT_MISSION_BOMBARD` | 0x123 | placed | `NW_MISSION_BOMBARD` |  |  |  |
| `UNT_TOTEM_OF_TUTELARY` | 0x124 | placed | `SOA_TOTEM_OF_TUTELARY` |  |  |  |
| `UNT_HYUN_ROKS_BREEZE` | 0x125 | placed | `SH_HYUN_ROKS_BREEZE` |  |  |  |
| `UNT_SHINKIROU` | 0x126 | placed | `SS_SHINKIROU` |  |  | Mirage |
| `UNT_JACK_FROST_NOVA` | 0x127 | placed | `HN_JACK_FROST_NOVA` |  |  |  |
| `UNT_GROUND_GRAVITATION` | 0x128 | placed | `HN_GROUND_GRAVITATION` |  |  |  |
| `UNT_KUNAIKAITEN` | 0x129 | placed | `SS_KUNAIKAITEN` |  |  | Kunai - Rotation |
| `UNT_KUNAIWAIKYOKU` | 0x12a | placed | `SS_KUNAIWAIKYOKU` |  |  | Kunai - Distortion |
| `UNT_KUNAIKUSSETSU` | 0x12b | missing | （skill_db 沒有） |  |  | Kunai - Refraction |
| `UNT_SEKIENHOU` | 0x12c | missing | （skill_db 沒有） |  |  | Red Flame Cannon |
| `UNT_STAR_BURST` | 0x969 | placed | `SKE_STAR_BURST` |  |  |  |
| `UNT_DEEPBLINDTRAP` | 0x5174 | placed | `WH_DEEPBLINDTRAP` |  |  |  |
| `UNT_SOLIDTRAP` | 0x5175 | placed | `WH_SOLIDTRAP` |  |  |  |
| `UNT_SWIFTTRAP` | 0x5176 | placed | `WH_SWIFTTRAP` |  |  |  |
| `UNT_FLAMETRAP` | 0x5177 | placed | `WH_FLAMETRAP` |  |  |  |
| `UNT_GD_LEADERSHIP` | 0xc1 | handled | `GD_LEADERSHIP` | `UntGdLeadership` | `GuildActiveSkills.cs` |  |
| `UNT_GD_GLORYWOUNDS` | 0xc2 | handled | `GD_GLORYWOUNDS` | `UntGdGlorywounds` | `GuildActiveSkills.cs` |  |
| `UNT_GD_SOULCOLD` | 0xc3 | handled | `GD_SOULCOLD` | `UntGdSoulcold` | `GuildActiveSkills.cs` |  |
| `UNT_GD_HAWKEYES` | 0xc4 | handled | `GD_HAWKEYES` | `UntGdHawkeyes` | `GuildActiveSkills.cs` |  |

技能名稱加了程式碼格式的，表示 ro_server 的技能程式有用到它。
