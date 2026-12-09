# 全職業技能清單（技能實測用）

> 這份檔案由 `tools/testing/skill_sweep_list.py` 產生，不要手改；要更新請重跑產生器（用法見 [skill-sweep.md](skill-sweep.md)）。

資料來源：
- 職業的技能樹、技能中文名稱、最大等級、技能用到的效果 ID：`build/appearance_db.json` 的 `skill_tree`、`skills`、`skill_effects`（由 `tools/datagen/build_appearance.py` 從 twRO GRF 的 `skilltreeview.lub`、`skillinfolist.lub` 與 roBrowserLegacy `src/DB/Skills/SkillEffect.js` 產生）。
- 施放對象、需要的物品、彈藥、武器、狀態、氣彈：`upstream/rathena/db/re/skill_db.yml` 的 `TargetType`、`Requires`。沒有 `TargetType` 的技能是被動。

共 79 個職業、1356 格、1137 個不重複技能（主動 991、被動 146）。同一技能出現在多個職業時，只在「首次出現」的職業實測，其他職業的「首次出現」欄寫出那個職業。

欄位：施放對象照 rathena `TargetType`（敵人＝Attack、地面＝Ground、自己＝Self、友方＝Support、陷阱＝Trap）；需求欄的物品寫 `物品ID×數量`，彈藥、武器、狀態、`Status`（需要先有的狀態）照 rathena 原文。

## Novice（0）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 1 | NV_BASIC | 基本技能 | 9 | 被動（Passive）|  |  | （本職業） |
| 142 | NV_FIRSTAID | 緊急治療 | 1 | 自己（Self）| 309 | IsQuest | （本職業） |
| 143 | NV_TRICKDEAD | 裝死 | 1 | 自己（Self）|  | IsQuest | （本職業） |

## Swordman（1）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2 | SM_SWORD | 單手劍使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 4 | SM_RECOVERY | 快速恢復 | 10 | 被動（Passive）|  |  | （本職業） |
| 5 | SM_BASH | 狂擊 | 10 | 敵人（Attack）| 0, 1 |  | （本職業） |
| 6 | SM_PROVOKE | 挑釁 | 10 | 敵人（Attack）| 67 |  | （本職業） |
| 146 | SM_AUTOBERSERK | 狂暴狀態 | 1 | 自己（Self）|  | IsQuest | （本職業） |
| 144 | SM_MOVINGRECOVERY | 移動時恢復HP | 1 | 被動（Passive）|  | IsQuest | （本職業） |
| 3 | SM_TWOHAND | 雙手劍使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 7 | SM_MAGNUM | 怒爆 | 10 | 自己（Self）| 49, 17 |  | （本職業） |
| 8 | SM_ENDURE | 霸體 | 10 | 自己（Self）| 11 |  | （本職業） |
| 145 | SM_FATALBLOW | 攻擊弱點 | 1 | 被動（Passive）|  | IsQuest | （本職業） |

## Magician（2）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 16 | MG_STONECURSE | 石化術 | 10 | 敵人（Attack）| 23, stonecurse_sound | 物品 716×1 | （本職業） |
| 14 | MG_COLDBOLT | 冰箭術 | 10 | 敵人（Attack）| 51, 26 |  | （本職業） |
| 20 | MG_LIGHTNINGBOLT | 雷擊術 | 10 | 敵人（Attack）| 52, 29 |  | （本職業） |
| 11 | MG_NAPALMBEAT | 心靈爆破 | 10 | 敵人（Attack）| 0, 1 |  | （本職業） |
| 19 | MG_FIREBOLT | 火箭術 | 10 | 敵人（Attack）| 49, 31 |  | （本職業） |
| 10 | MG_SIGHT | 火狩 | 1 | 自己（Self）|  |  | （本職業） |
| 9 | MG_SRECOVERY | 禪心 | 10 | 被動（Passive）|  |  | （本職業） |
| 15 | MG_FROSTDIVER | 冰凍術 | 10 | 敵人（Attack）| 51, 28, 27 |  | （本職業） |
| 21 | MG_THUNDERSTORM | 雷爆術 | 10 | 地面（Ground）| 0, 30 |  | （本職業） |
| 13 | MG_SOULSTRIKE | 聖靈召喚 | 10 | 敵人（Attack）| 0, 15, 1 |  | （本職業） |
| 17 | MG_FIREBALL | 火球術 | 10 | 敵人（Attack）| 49, 1, 24 |  | （本職業） |
| 157 | MG_ENERGYCOAT | 能量外套 | 1 | 自己（Self）| 169 | IsQuest | （本職業） |
| 12 | MG_SAFETYWALL | 暗之障壁 | 10 | 地面（Ground）|  | 物品 717×1 | （本職業） |
| 18 | MG_FIREWALL | 火焰之壁 | 10 | 地面（Ground）| 49, 25 |  | （本職業） |

## Archer（3）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 46 | AC_DOUBLE | 二連矢 | 10 | 敵人（Attack）| 0, ef_arrow_projectile, 16, 1 | 彈藥 Arrow；武器 Bow | （本職業） |
| 43 | AC_OWL | 鶚梟之眼 | 10 | 被動（Passive）|  |  | （本職業） |
| 148 | AC_CHARGEARROW | 衝鋒箭 | 1 | 敵人（Attack）| 0, 16 | 彈藥 Arrow；武器 Bow；IsQuest | （本職業） |
| 47 | AC_SHOWER | 箭雨 | 10 | 地面（Ground）| 0, 1, ef_arrow_shower_target, ef_arrow_projectile | 彈藥 Arrow；武器 Bow | （本職業） |
| 44 | AC_VULTURE | 蒼鷹之眼 | 10 | 被動（Passive）|  |  | （本職業） |
| 147 | AC_MAKINGARROW | 製作箭 | 1 | 自己（Self）|  | 狀態 Recover_Weight_Rate；IsQuest | （本職業） |
| 45 | AC_CONCENTRATION | 心神凝聚 | 10 | 自己（Self）| 153 |  | （本職業） |

## Acolyte（4）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 24 | AL_RUWACH | 光獵 | 1 | 自己（Self）| 1 |  | （本職業） |
| 28 | AL_HEAL | 治癒術 | 10 | 敵人＋隊友（Support）| 312, 320 |  | （本職業） |
| 31 | AL_HOLYWATER | 天使之淚 | 1 | 自己（Self）| 39 | 狀態 Water | （本職業） |
| 22 | AL_DP | 天使之護 | 10 | 被動（Passive）|  |  | （本職業） |
| 156 | AL_HOLYLIGHT | 神聖之光 | 1 | 敵人（Attack）| 152 | IsQuest | （本職業） |
| 26 | AL_TELEPORT | 瞬間移動 | 2 | 自己（Self）|  |  | （本職業） |
| 35 | AL_CURE | 治療術 | 1 | 敵人＋隊友（Support）| 66 |  | （本職業） |
| 29 | AL_INCAGI | 加速術 | 10 | 敵人＋隊友（Support）| 37 |  | （本職業） |
| 34 | AL_BLESSING | 天使之賜福 | 10 | 敵人＋隊友（Support）| 42 |  | （本職業） |
| 23 | AL_DEMONBANE | 天使之擊 | 10 | 被動（Passive）|  |  | （本職業） |
| 33 | AL_ANGELUS | 天使之障壁 | 10 | 自己（Self）| 41 |  | （本職業） |
| 27 | AL_WARP | 傳送之陣 | 4 | 地面（Ground）|  | 物品 717×1 | （本職業） |
| 30 | AL_DECAGI | 緩速術 | 10 | 敵人（Attack）| 38 |  | （本職業） |
| 32 | AL_CRUCIS | 天使之光 | 10 | 自己（Self）| 40 |  | （本職業） |
| 25 | AL_PNEUMA | 光之障壁 | 1 | 地面（Ground）| 141 |  | （本職業） |

## Merchant（5）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 36 | MC_INCCARRY | 負重量上升 | 10 | 被動（Passive）|  |  | （本職業） |
| 42 | MC_MAMMONITE | 金錢攻擊 | 10 | 敵人（Attack）| 10 |  | （本職業） |
| 40 | MC_IDENTIFY | 物品鑑定 | 1 | 自己（Self）|  |  | （本職業） |
| 155 | MC_LOUD | 大聲吶喊 | 1 | 自己（Self）| 311 | IsQuest | （本職業） |
| 37 | MC_DISCOUNT | 低價買進 | 10 | 被動（Passive）|  |  | （本職業） |
| 39 | MC_PUSHCART | 手推車使用 | 10 | 被動（Passive）|  |  | （本職業） |
| 154 | MC_CHANGECART | 改裝手推車 | 1 | 自己（Self）|  | 狀態 Cart；IsQuest | （本職業） |
| 2544 | MC_CARTDECORATE | 改裝手推車II | 1 | 自己（Self）|  | 狀態 Cart；IsQuest | （本職業） |
| 38 | MC_OVERCHARGE | 高價賣出 | 10 | 被動（Passive）|  |  | （本職業） |
| 41 | MC_VENDING | 露天商店 | 10 | 自己（Self）|  | 狀態 Cart | （本職業） |
| 153 | MC_CARTREVOLUTION | 手推車攻擊 | 1 | 敵人（Attack）| 170 | 狀態 Cart；IsQuest | （本職業） |

## Thief（6）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 48 | TF_DOUBLE | 二刀連擊 | 10 | 被動（Passive）|  |  | （本職業） |
| 50 | TF_STEAL | 偷竊 | 10 | 敵人（Attack）| 18 |  | （本職業） |
| 52 | TF_POISON | 施毒 | 10 | 敵人（Attack）| 20 |  | （本職業） |
| 149 | TF_SPRINKLESAND | 噴砂 | 1 | 敵人（Attack）| 310 | IsQuest | （本職業） |
| 152 | TF_THROWSTONE | 投擲石頭 | 1 | 敵人（Attack）| 308 | 物品 7049×1；IsQuest | （本職業） |
| 49 | TF_MISS | 殘影 | 10 | 被動（Passive）|  |  | （本職業） |
| 51 | TF_HIDING | 隱匿 | 10 | 自己（Self）|  |  | （本職業） |
| 53 | TF_DETOXIFY | 解毒 | 1 | 敵人＋隊友（Support）| 21 |  | （本職業） |
| 150 | TF_BACKSLIDING | 後退迴避 | 1 | 自己（Self）|  | IsQuest | （本職業） |
| 151 | TF_PICKSTONE | 撿石頭 | 1 | 自己（Self）|  | 狀態 Recover_Weight_Rate；IsQuest | （本職業） |

## Knight（7）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 60 | KN_TWOHANDQUICKEN | 雙手劍攻擊速度增加 | 10 | 自己（Self）| 130 | 武器 2hSword | （本職業） |
| 61 | KN_AUTOCOUNTER | 反擊 | 5 | 自己（Self）|  |  | （本職業） |
| 63 | KN_RIDING | 騎乘術 | 1 | 被動（Passive）|  |  | （本職業） |
| 55 | KN_SPEARMASTERY | 長矛使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 1001 | KN_CHARGEATK | 衝鋒攻擊 | 1 | 敵人（Attack）| enemy_hit_normal1, white_pulse | IsQuest | （本職業） |
| 62 | KN_BOWLINGBASH | 怪物互擊 | 10 | 敵人（Attack）| 149, 1 |  | （本職業） |
| 64 | KN_CAVALIERMASTERY | 騎兵修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 56 | KN_PIERCE | 連刺攻擊 | 10 | 敵人（Attack）| 148, 147 | 武器 1hSpear, 2hSpear | （本職業） |
| 495 | KN_ONEHAND | 單手劍攻擊速度增加 | 1 | 自己（Self）| 130 | 武器 1hSword；IsSpirit | （本職業） |
| 59 | KN_SPEARBOOMERANG | 投擲長矛攻擊 | 5 | 敵人（Attack）| 151, 80, ef_spear_projectile | 武器 1hSpear, 2hSpear | （本職業） |
| 58 | KN_SPEARSTAB | 長矛刺擊 | 10 | 敵人（Attack）| 150 | 武器 1hSpear, 2hSpear | （本職業） |
| 57 | KN_BRANDISHSPEAR | 騎乘攻擊 | 10 | 敵人（Attack）| 70, 144 | 武器 1hSpear, 2hSpear；狀態 Riding | （本職業） |

## Priest（8）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 73 | PR_KYRIE | 霸邪之陣 | 10 | 敵人＋隊友（Support）| 112 |  | （本職業） |
| 74 | PR_MAGNIFICAT | 聖母之頌歌 | 5 | 自己（Self）| 76 |  | （本職業） |
| 72 | PR_STRECOVERY | 痊癒術 | 1 | 敵人＋隊友（Support）| 78 |  | （本職業） |
| 9 | MG_SRECOVERY | 禪心 | 10 | 被動（Passive）|  |  | Magician（2） |
| 76 | PR_LEXDIVINA | 沉默之術 | 10 | 敵人（Attack）| 87 |  | （本職業） |
| 66 | PR_IMPOSITIO | 神威祈福 | 5 | 自己（Self）| 84 |  | （本職業） |
| 70 | PR_SANCTUARY | 光耀之堂 | 10 | 地面（Ground）| 83, 319 | 物品 717×1 | （本職業） |
| 75 | PR_GLORIA | 幸運之頌歌 | 5 | 自己（Self）| 75 |  | （本職業） |
| 71 | PR_SLOWPOISON | 緩毒術 | 4 | 敵人＋隊友（Support）| 136 |  | （本職業） |
| 54 | ALL_RESURRECTION | 復活術 | 4 | 敵人＋隊友（Support）| 77, 140 | 物品 717×1 | （本職業） |
| 78 | PR_LEXAETERNA | 天使之怒 | 1 | 敵人（Attack）| 85 |  | （本職業） |
| 67 | PR_SUFFRAGIUM | 犧牲祈福 | 3 | 自己（Self）| 88 |  | （本職業） |
| 68 | PR_ASPERSIO | 撒水祈福 | 5 | 敵人＋隊友（Support）| 86 | 物品 523×1 | （本職業） |
| 69 | PR_BENEDICTIO | 聖之祈福 | 5 | 地面（Ground）| 91 |  | （本職業） |
| 65 | PR_MACEMASTERY | 權杖使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 77 | PR_TURNUNDEAD | 轉生術 | 10 | 敵人（Attack）| 152 |  | （本職業） |
| 12 | MG_SAFETYWALL | 暗之障壁 | 10 | 地面（Ground）|  | 物品 717×1 | Magician（2） |
| 79 | PR_MAGNUS | 十字驅魔攻擊 | 10 | 地面（Ground）| 113, 152, 318 | 物品 717×1 | （本職業） |
| 1014 | PR_REDEMPTIO | 捨身取義 | 1 | 自己（Self）|  | IsQuest | （本職業） |

## Wizard（9）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 93 | WZ_ESTIMATION | 怪物情報 | 1 | 敵人（Attack）|  |  | （本職業） |
| 87 | WZ_ICEWALL | 冰刃之牆 | 10 | 地面（Ground）| 74 |  | （本職業） |
| 84 | WZ_JUPITEL | 雷鳴術 | 10 | 敵人（Attack）| 93, 94 |  | （本職業） |
| 90 | WZ_EARTHSPIKE | 地震術 | 5 | 敵人（Attack）| 79, 147 |  | （本職業） |
| 81 | WZ_SIGHTRASHER | 火之獵殺 | 10 | 自己（Self）| 62, 49 | Status Sight | （本職業） |
| 80 | WZ_FIREPILLAR | 火柱攻擊 | 10 | 地面（Ground）| 96, 97, 138 | 物品 717×1 | （本職業） |
| 1006 | WZ_SIGHTBLASTER | 火狩芽 | 1 | 自己（Self）| 601 | IsQuest | （本職業） |
| 88 | WZ_FROSTNOVA | 霜凍之術 | 10 | 自己（Self）| 28, 51 |  | （本職業） |
| 85 | WZ_VERMILION | 怒雷強擊 | 10 | 地面（Ground）| 90, 52 |  | （本職業） |
| 91 | WZ_HEAVENDRIVE | 崩裂術 | 5 | 地面（Ground）| 142, 147 |  | （本職業） |
| 83 | WZ_METEOR | 隕石術 | 10 | 地面（Ground）| 92, 49 |  | （本職業） |
| 86 | WZ_WATERBALL | 水球術 | 5 | 敵人（Attack）| 117, 116 | 狀態 Water | （本職業） |
| 92 | WZ_QUAGMIRE | 泥沼地 | 5 | 地面（Ground）| 95 |  | （本職業） |
| 89 | WZ_STORMGUST | 暴風雪 | 10 | 地面（Ground）| 89, 51 |  | （本職業） |

## Blacksmith（10）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 94 | BS_IRON | 鐵製造 | 5 | 被動（Passive）|  |  | （本職業） |
| 105 | BS_HILTBINDING | 武器保有 | 1 | 被動（Passive）|  |  | （本職業） |
| 109 | BS_SKINTEMPER | 強化火屬性 | 5 | 被動（Passive）|  |  | （本職業） |
| 110 | BS_HAMMERFALL | 大地之擊 | 5 | 地面（Ground）| 102 | 武器 Dagger, 1hSword, 1hAxe, 2hAxe, Mace | （本職業） |
| 98 | BS_DAGGER | 短劍製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 95 | BS_STEEL | 鋼製造 | 5 | 被動（Passive）|  |  | （本職業） |
| 96 | BS_ENCHANTEDSTONE | 屬性石製造 | 5 | 被動（Passive）|  |  | （本職業） |
| 107 | BS_WEAPONRESEARCH | 武器研究 | 10 | 被動（Passive）|  |  | （本職業） |
| 111 | BS_ADRENALINE | 速度激發 | 5 | 自己（Self）| 98, 98_beforecast | 武器 1hAxe, 2hAxe, Mace | （本職業） |
| 104 | BS_SPEAR | 長矛製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 99 | BS_SWORD | 劍製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 103 | BS_KNUCKLE | 拳套製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 106 | BS_FINDINGORE | 尋找礦石 | 1 | 被動（Passive）|  |  | （本職業） |
| 97 | BS_ORIDEOCON | 神之金屬研究 | 5 | 被動（Passive）|  |  | （本職業） |
| 108 | BS_REPAIRWEAPON | 武器修理 | 1 | 敵人＋隊友（Support）| 101 |  | （本職業） |
| 112 | BS_WEAPONPERFECT | 無視體型攻擊 | 5 | 自己（Self）| 103 |  | （本職業） |
| 113 | BS_OVERTHRUST | 凶砍 | 5 | 自己（Self）| 128 | 武器 Dagger, 1hSword, 2hSword, 1hAxe, 2hAxe, Mace | （本職業） |
| 100 | BS_TWOHANDSWORD | 雙手劍製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 102 | BS_MACE | 權杖製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 114 | BS_MAXIMIZE | 武器值最大化 | 5 | 自己（Self）| 104, maximize_power_sounds |  | （本職業） |
| 101 | BS_AXE | 斧頭製作 | 3 | 被動（Passive）|  |  | （本職業） |
| 459 | BS_ADRENALINE2 | 所有速度激發 | 1 | 自己（Self）| ef_bs_adrenaline2 | IsSpirit | （本職業） |
| 1013 | BS_GREED | 貪婪 | 1 | 自己（Self）| ef_greed_sound | IsQuest | （本職業） |
| 1012 | BS_UNFAIRLYTRICK | 詭計的商術 | 1 | 被動（Passive）|  | IsQuest | （本職業） |

## Hunter（11）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 126 | HT_BEASTBANE | 動物殺手 | 10 | 被動（Passive）|  |  | （本職業） |
| 115 | HT_SKIDTRAP | 滑動陷阱 | 5 | 地面（陷阱）（Trap）| 69 | 物品 1065×1 | （本職業） |
| 116 | HT_LANDMINE | 地雷陷阱 | 5 | 地面（陷阱）（Trap）| ef_ht_landmine | 物品 1065×1 | （本職業） |
| 499 | HT_POWER | 動物猛擊 | 1 | 敵人（Attack）|  | 彈藥 Arrow；武器 Bow；IsSpirit | （本職業） |
| 127 | HT_FALCON | 馴鷹術 | 1 | 被動（Passive）|  |  | （本職業） |
| 120 | HT_FLASHER | 強光陷阱 | 5 | 地面（陷阱）（Trap）| 99 | 物品 1065×2 | （本職業） |
| 117 | HT_ANKLESNARE | 定位陷阱 | 5 | 地面（陷阱）（Trap）| ef_anklesnare | 物品 1065×1 | （本職業） |
| 124 | HT_REMOVETRAP | 陷阱移除 | 1 | 地面（陷阱）（Trap）| 100 |  | （本職業） |
| 1009 | HT_PHANTASMIC | 幻影箭 | 1 | 敵人（Attack）| 1, ef_arrow_projectile | 武器 Bow；IsQuest | （本職業） |
| 129 | HT_BLITZBEAT | 閃電衝擊 | 5 | 敵人（Attack）| 115 | 狀態 Falcon | （本職業） |
| 119 | HT_SANDMAN | 睡魔陷阱 | 5 | 地面（陷阱）（Trap）| 139 | 物品 1065×1 | （本職業） |
| 121 | HT_FREEZINGTRAP | 霜凍陷阱 | 5 | 地面（陷阱）（Trap）| 108 | 物品 1065×2 | （本職業） |
| 118 | HT_SHOCKWAVE | 魔耗陷阱 | 5 | 地面（陷阱）（Trap）| 145, 146 | 物品 1065×2 | （本職業） |
| 131 | HT_SPRINGTRAP | 爆破陷阱 | 5 | 地面（陷阱）（Trap）| 111 | 狀態 Falcon | （本職業） |
| 130 | HT_DETECTING | 獵鷹尋敵 | 4 | 地面（Ground）| 119 | 狀態 Falcon | （本職業） |
| 128 | HT_STEELCROW | 鋼製喙 | 10 | 被動（Passive）|  |  | （本職業） |
| 122 | HT_BLASTMINE | 定時爆炸陷阱 | 5 | 地面（陷阱）（Trap）| 106 | 物品 1065×2 | （本職業） |
| 125 | HT_TALKIEBOX | 陷阱探查 | 1 | 地面（陷阱）（Trap）|  | 物品 1065×1 | （本職業） |
| 123 | HT_CLAYMORETRAP | 爆散陷阱 | 5 | 地面（陷阱）（Trap）| 107 | 物品 1065×2 | （本職業） |

## Assassin（12）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 132 | AS_RIGHT | 右手修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 134 | AS_KATAR | 拳刃修練 | 10 | 被動（Passive）|  |  | （本職業） |
| 135 | AS_CLOAKING | 偽裝 | 10 | 自己（Self）| 120 |  | （本職業） |
| 138 | AS_ENCHANTPOISON | 塗毒 | 10 | 隊友（Support）| 20 | PartyOnly | （本職業） |
| 1004 | AS_VENOMKNIFE | 毒刃 | 1 | 敵人（Attack）| 600 | 彈藥 Dagger；IsQuest | （本職業） |
| 133 | AS_LEFT | 左手修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 136 | AS_SONICBLOW | 音速投擲 | 10 | 敵人（Attack）| 143, 121, 122 | 武器 Katar | （本職業） |
| 140 | AS_VENOMDUST | 病毒散撥 | 10 | 地面（Ground）| 124, 171 | 物品 716×1 | （本職業） |
| 139 | AS_POISONREACT | 毒性反彈 | 10 | 自己（Self）| 126, 127 |  | （本職業） |
| 1003 | AS_SONICACCEL | 超音速投擲 | 1 | 被動（Passive）|  | IsQuest | （本職業） |
| 137 | AS_GRIMTOOTH | 無影之牙 | 5 | 敵人（Attack）| 132, 123 | 武器 Katar；Status Hiding | （本職業） |
| 141 | AS_SPLASHER | 毒性感染 | 10 | 敵人（Attack）| 129 |  | （本職業） |

## Crusader（14）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 248 | CR_TRUST | 信任 | 10 | 被動（Passive）|  |  | （本職業） |
| 249 | CR_AUTOGUARD | 自動防禦 | 10 | 自己（Self）| 336 | 武器 Shield；狀態 Shield | （本職業） |
| 55 | KN_SPEARMASTERY | 長矛使用熟練度 | 10 | 被動（Passive）|  |  | Knight（7） |
| 63 | KN_RIDING | 騎乘術 | 1 | 被動（Passive）|  |  | Knight（7） |
| 1002 | CR_SHRINK | 退縮 | 1 | 自己（Self）| 599 | 武器 Shield；狀態 Shield；IsQuest | （本職業） |
| 35 | AL_CURE | 治療術 | 1 | 敵人＋隊友（Support）| 66 |  | Acolyte（4） |
| 253 | CR_HOLYCROSS | 聖十字攻擊 | 10 | 敵人（Attack）| 245 |  | （本職業） |
| 250 | CR_SHIELDCHARGE | 盾擊 | 5 | 敵人（Attack）| 246 | 武器 Shield；狀態 Shield | （本職業） |
| 258 | CR_SPEARQUICKEN | 長矛加速術 | 10 | 自己（Self）| 250 | 武器 1hSpear, 2hSpear | （本職業） |
| 64 | KN_CAVALIERMASTERY | 騎兵修練 | 5 | 被動（Passive）|  |  | Knight（7） |
| 22 | AL_DP | 天使之護 | 10 | 被動（Passive）|  |  | Acolyte（4） |
| 254 | CR_GRANDCROSS | 聖十字審判 | 10 | 自己（Self）| 226 |  | （本職業） |
| 251 | CR_SHIELDBOOMERANG | 迴旋盾擊 | 5 | 敵人（Attack）| 249, ef_shield_projectile | 武器 Shield；狀態 Shield | （本職業） |
| 23 | AL_DEMONBANE | 天使之擊 | 10 | 被動（Passive）|  |  | Acolyte（4） |
| 252 | CR_REFLECTSHIELD | 反射盾 | 10 | 自己（Self）| 252 | 武器 Shield；狀態 Shield | （本職業） |
| 257 | CR_DEFENDER | 光之盾 | 5 | 自己（Self）| 222 | 武器 Shield；狀態 Shield | （本職業） |
| 28 | AL_HEAL | 治癒術 | 10 | 敵人＋隊友（Support）| 312, 320 |  | Acolyte（4） |
| 255 | CR_DEVOTION | 犧牲 | 5 | 隊友（Support）| 251 | PartyOnly, NoTargetSelf | （本職業） |
| 256 | CR_PROVIDENCE | 神祐之光 | 5 | 敵人＋隊友（Support）| 248 | NoTargetSelf | （本職業） |

## Monk（15）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 259 | MO_IRONHAND | 鐵沙掌 | 10 | 被動（Passive）|  |  | （本職業） |
| 261 | MO_CALLSPIRITS | 蓄氣 | 5 | 自己（Self）|  |  | （本職業） |
| 265 | MO_DODGE | 移花接木 | 10 | 被動（Passive）|  |  | （本職業） |
| 263 | MO_TRIPLEATTACK | 六合拳 | 10 | 被動（Passive）| 329 |  | （本職業） |
| 1015 | MO_KITRANSLATION | 振氣注入 | 1 | 隊友（Support）|  | 氣彈 1；IsQuest, PartyOnly | （本職業） |
| 262 | MO_ABSORBSPIRITS | 吸氣 | 1 | 敵人＋隊友（Support）| 253 |  | （本職業） |
| 266 | MO_INVESTIGATE | 浸透勁 | 5 | 敵人（Attack）| 267 | 氣彈 1 | （本職業） |
| 269 | MO_BLADESTOP | 真劍百破道 | 5 | 自己（Self）|  | 氣彈 1 | （本職業） |
| 272 | MO_CHAINCOMBO | 連環全身掌 | 5 | 敵人（Self）| 262, 273, 263 | NoTargetSelf | （本職業） |
| 1016 | MO_BALKYOUNG | 發勁 | 1 | 敵人（Attack）| 514 | IsQuest | （本職業） |
| 270 | MO_EXPLOSIONSPIRITS | 爆氣 | 5 | 自己（Self）| 261, quake, 12 | 氣彈 5 | （本職業） |
| 267 | MO_FINGEROFFENSIVE | 彈指神通 | 5 | 敵人（Attack）| 265, 1 | 氣彈 1 | （本職業） |
| 260 | MO_SPIRITSRECOVERY | 運氣調息 | 5 | 被動（Passive）|  |  | （本職業） |
| 273 | MO_COMBOFINISH | 猛龍誇強 | 5 | 敵人（Self）| 330, quake | 氣彈 1；NoTargetSelf | （本職業） |
| 271 | MO_EXTREMITYFIST | 阿修羅霸凰拳 | 5 | 敵人（Attack）| 266, 12 | Status Explosionspirits；氣彈 5 | （本職業） |
| 268 | MO_STEELBODY | 金剛不壞 | 5 | 自己（Self）| 254, quake | 氣彈 5 | （本職業） |
| 264 | MO_BODYRELOCATION | 弓身彈影 | 1 | 地面（Ground）| 166 | 氣彈 1 | （本職業） |

## Sage（16）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 274 | SA_ADVANCEDBOOK | 進化之書 | 10 | 被動（Passive）|  |  | （本職業） |
| 93 | WZ_ESTIMATION | 怪物情報 | 1 | 敵人（Attack）|  |  | Wizard（9） |
| 1008 | SA_ELEMENTWATER | 元素更換(水) | 1 | 敵人（Attack）| 256 | 物品 12115×1；IsQuest | （本職業） |
| 1019 | SA_ELEMENTWIND | 元素更換(風) | 1 | 敵人（Attack）| 257 | 物品 12117×1；IsQuest | （本職業） |
| 1017 | SA_ELEMENTGROUND | 元素更換(地) | 1 | 敵人（Attack）| 258 | 物品 12116×1；IsQuest | （本職業） |
| 1018 | SA_ELEMENTFIRE | 元素更換(火) | 1 | 敵人（Attack）| 255 | 物品 12114×1；IsQuest | （本職業） |
| 1007 | SA_CREATECON | 元素肯貝特製作 | 1 | 自己（Self）|  | IsQuest | （本職業） |
| 284 | SA_DRAGONOLOGY | 龍知識 | 5 | 被動（Passive）|  |  | （本職業） |
| 283 | SA_SEISMICWEAPON | 地屬性附加 | 5 | 隊友（Support）| 258 | 物品 6363×1；PartyOnly, GuildOnly | （本職業） |
| 275 | SA_CASTCANCEL | 取消施法 | 5 | 自己（Self）|  |  | （本職業） |
| 276 | SA_MAGICROD | 魔法懲罰 | 5 | 自己（Self）| 244 |  | （本職業） |
| 281 | SA_FROSTWEAPON | 水屬性附加 | 5 | 隊友（Support）| 256 | 物品 6361×1；PartyOnly, GuildOnly | （本職業） |
| 282 | SA_LIGHTNINGLOADER | 風屬性附加 | 5 | 隊友（Support）| 257 | 物品 6362×1；PartyOnly, GuildOnly | （本職業） |
| 280 | SA_FLAMELAUNCHER | 火屬性附加 | 5 | 隊友（Support）| 255 | 物品 6360×1；PartyOnly, GuildOnly | （本職業） |
| 90 | WZ_EARTHSPIKE | 地震術 | 5 | 敵人（Attack）| 79, 147 |  | Wizard（9） |
| 278 | SA_FREECAST | 自由施法 | 10 | 被動（Passive）|  |  | （本職業） |
| 277 | SA_SPELLBREAKER | 念咒拆除 | 5 | 敵人（Attack）| 234 |  | （本職業） |
| 286 | SA_DELUGE | 水元素領域 | 5 | 地面（Ground）| 236, 240 | 物品 717×1 | （本職業） |
| 287 | SA_VIOLENTGALE | 風元素領域 | 5 | 地面（Ground）| 237, 241 | 物品 717×1 | （本職業） |
| 285 | SA_VOLCANO | 火元素領域 | 5 | 地面（Ground）| 225, 239 | 物品 717×1 | （本職業） |
| 91 | WZ_HEAVENDRIVE | 崩裂術 | 5 | 地面（Ground）| 142, 147 |  | Wizard（9） |
| 279 | SA_AUTOSPELL | 自動念咒 | 10 | 自己（Self）|  |  | （本職業） |
| 289 | SA_DISPELL | 魔法效果解除 | 5 | 敵人＋隊友（Attack）| 235 | 物品 715×1；PartyOnly, GuildOnly, NoTargetSelf | （本職業） |
| 288 | SA_LANDPROTECTOR | 地元素領域 | 5 | 地面（Ground）| 238, 242 | 物品 717×1, 715×1 | （本職業） |
| 290 | SA_ABRACADABRA | 隨機技能 | 10 | 自己（Self）|  | 物品 715×2 | （本職業） |

## Rogue（17）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 44 | AC_VULTURE | 蒼鷹之眼 | 10 | 被動（Passive）|  |  | Archer（3） |
| 213 | RG_TUNNELDRIVE | 潛遁 | 5 | 被動（Passive）|  |  | （本職業） |
| 210 | RG_SNATCHER | 強奪 | 10 | 被動（Passive）|  |  | （本職業） |
| 218 | RG_STRIPHELM | 卸除頭盔 | 5 | 敵人（Attack）| 272 |  | （本職業） |
| 2 | SM_SWORD | 單手劍使用熟練度 | 10 | 被動（Passive）|  |  | Swordman（1） |
| 1005 | RG_CLOSECONFINE | 緊密的約束 | 1 | 敵人（Attack）| 602, 604 | IsQuest | （本職業） |
| 46 | AC_DOUBLE | 二連矢 | 10 | 敵人（Attack）| 0, ef_arrow_projectile, 16, 1 | 彈藥 Arrow；武器 Bow | Archer（3） |
| 211 | RG_STEALCOIN | 偷錢 | 10 | 敵人（Attack）| 268, 274 |  | （本職業） |
| 216 | RG_STRIPSHIELD | 卸除盾牌 | 5 | 敵人（Attack）| 270 |  | （本職業） |
| 223 | RG_GANGSTER | 流氓天國 | 1 | 被動（Passive）|  |  | （本職業） |
| 124 | HT_REMOVETRAP | 陷阱移除 | 1 | 地面（陷阱）（Trap）| 100 |  | Hunter（11） |
| 212 | RG_BACKSTAP | 背刺 | 10 | 敵人（Attack）| 275 |  | （本職業） |
| 217 | RG_STRIPARMOR | 卸除鎧甲 | 5 | 敵人（Attack）| 271 |  | （本職業） |
| 222 | RG_CLEANER | 清洗 | 1 | 地面（Ground）|  |  | （本職業） |
| 224 | RG_COMPULSION | 強制減價 | 5 | 被動（Passive）|  |  | （本職業） |
| 214 | RG_RAID | 潛擊 | 5 | 自己（Self）| 276 | Status Hiding | （本職業） |
| 215 | RG_STRIPWEAPON | 卸除武器 | 5 | 敵人（Attack）| 269 |  | （本職業） |
| 221 | RG_FLAGGRAFFITI | 旗幟塗鴉 | 5 | 地面（Ground）|  |  | （本職業） |
| 219 | RG_INTIMIDATE | 脅持 | 5 | 敵人（Attack）| 227 |  | （本職業） |
| 220 | RG_GRAFFITI | 塗鴉 | 1 | 地面（Ground）|  | 物品 716×1 | （本職業） |
| 225 | RG_PLAGIARISM | 抄襲 | 10 | 被動（Passive）|  |  | （本職業） |

## Alchemist（18）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 227 | AM_LEARNINGPOTION | 知識藥水 | 10 | 被動（Passive）|  |  | （本職業） |
| 233 | AM_SPHEREMINE | 氣泡蟲召喚 | 5 | 地面（Ground）|  | 物品 7138×1 | （本職業） |
| 226 | AM_AXEMASTERY | 斧頭使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 237 | AM_CP_HELM | 化學頭盔保護 | 5 | 敵人＋隊友（Support）| 300 | 物品 7139×1 | （本職業） |
| 238 | AM_BIOETHICS | 生命倫理 | 1 | 被動（Passive）|  | IsQuest | （本職業） |
| 496 | AM_TWILIGHT1 | 寬廣配藥 | 1 | 自己（Self）| 497 | 物品 7134×200；IsSpirit | （本職業） |
| 228 | AM_PHARMACY | 配藥 | 10 | 自己（Self）|  | 物品 7134×1 | （本職業） |
| 231 | AM_POTIONPITCHER | 藥水投擲 | 5 | 隊友（Support）| 299 | 物品 501×1, 502×1, 503×1, 504×1, 505×1, 522×1, 526×1, 608×1, 607×1, 657×1；PartyOnly, GuildOnly | （本職業） |
| 235 | AM_CP_SHIELD | 化學盾牌保護 | 5 | 敵人＋隊友（Support）| 300 | 物品 7139×1 | （本職業） |
| 244 | AM_REST | 安息 | 1 | 自己（Self）|  |  | （本職業） |
| 446 | AM_BERSERKPITCHER | 菠色克投擲 | 1 | 隊友（Support）| 220, 541 | 物品 657×2；IsSpirit, PartyOnly, GuildOnly | （本職業） |
| 497 | AM_TWILIGHT2 | 寬廣配藥 | 1 | 自己（Self）| 498 | 物品 7134×200；IsSpirit | （本職業） |
| 229 | AM_DEMONSTRATION | 火煙瓶投擲 | 5 | 地面（Ground）| 302 | 物品 7135×1 | （本職業） |
| 236 | AM_CP_ARMOR | 化學鎧甲保護 | 5 | 敵人＋隊友（Support）| 300 | 物品 7139×1 | （本職業） |
| 243 | AM_CALLHOMUN | 生命體召喚 | 1 | 自己（Self）|  | 物品 7142×1, 7140×1 | （本職業） |
| 498 | AM_TWILIGHT3 | 寬廣配藥 | 1 | 自己（Self）| 499 | 物品 7134×200；IsSpirit | （本職業） |
| 230 | AM_ACIDTERROR | 強酸攻擊 | 5 | 敵人（Attack）| 298 | 物品 7136×1 | （本職業） |
| 234 | AM_CP_WEAPON | 化學武器保護 | 5 | 敵人＋隊友（Support）| 300 | 物品 7139×1 | （本職業） |
| 247 | AM_RESURRECTHOMUN | 復活生命體 | 5 | 自己（Self）|  |  | （本職業） |
| 232 | AM_CANNIBALIZE | 生物調撥 | 5 | 地面（Ground）|  | 物品 7137×1 | （本職業） |

## Bard（19）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 304 | BD_ADAPTATION | 臨機應變 | 1 | 自己（Self）| 848 |  | （本職業） |
| 315 | BA_MUSICALLESSON | 操控樂器 | 10 | 被動（Passive）|  |  | （本職業） |
| 317 | BA_DISSONANCE | 不諧和音 | 5 | 自己（Self）| 277_ground | 武器 Musical | （本職業） |
| 1010 | BA_PANGVOICE | 陣痛之聲 | 1 | 敵人（Attack）| 606 | IsQuest | （本職業） |
| 305 | BD_ENCORE | 安可 | 1 | 自己（Self）|  | 武器 Musical | （本職業） |
| 316 | BA_MUSICALSTRIKE | 樂器攻擊 | 5 | 敵人（Attack）| ef_arrow_projectile | 彈藥 Arrow；武器 Musical | （本職業） |
| 319 | BA_WHISTLE | 吹口哨 | 10 | 自己（Self）| 286, 286_ground | 武器 Musical | （本職業） |
| 320 | BA_ASSASSINCROSS | 刺客的黃昏 | 10 | 自己（Self）| 287, 287_ground | 武器 Musical | （本職業） |
| 321 | BA_POEMBRAGI | 布萊奇之詩 | 10 | 自己（Self）| 288, 288_ground | 武器 Musical | （本職業） |
| 322 | BA_APPLEIDUN | 伊登的蘋果 | 10 | 自己（Self）| 289, 289_ground | 武器 Musical | （本職業） |
| 318 | BA_FROSTJOKE | 冷笑話 | 5 | 自己（Self）| 295 |  | （本職業） |
| 306 | BD_LULLABY | 搖籃曲 | 1 | 自己（Self）| 278, 278_ground | 武器 Musical | （本職業） |
| 311 | BD_ROKISWEIL | 洛奇的悲鳴 | 1 | 自己（Self）| 283, 283_ground | 武器 Musical | （本職業） |
| 313 | BD_SIEGFRIED | 不死神齊格弗里德 | 5 | 自己（Self）| 285, 285_ground | 武器 Musical | （本職業） |
| 309 | BD_DRUMBATTLEFIELD | 戰鼓震天 | 5 | 自己（Self）| 281, 281_ground | 武器 Musical | （本職業） |
| 312 | BD_INTOABYSS | 觸媒之所 | 1 | 自己（Self）| 284, 284_ground | 武器 Musical | （本職業） |
| 308 | BD_ETERNALCHAOS | 永遠的混沌 | 1 | 自己（Self）| 280, 280_ground | 武器 Musical | （本職業） |
| 307 | BD_RICHMANKIM | 經驗值倍增 | 5 | 自己（Self）| 279, 279_ground | 武器 Musical | （本職業） |
| 310 | BD_RINGNIBELUNGEN | 尼貝隆根之戒指 | 5 | 自己（Self）| 282, 282_ground | 武器 Musical | （本職業） |

## Dancer（20）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 304 | BD_ADAPTATION | 臨機應變 | 1 | 自己（Self）| 848 |  | Bard（19） |
| 323 | DC_DANCINGLESSON | 練習舞蹈 | 10 | 被動（Passive）|  |  | （本職業） |
| 325 | DC_UGLYDANCE | 醜陋之舞 | 5 | 自己（Self）| 290_ground | 武器 Whip | （本職業） |
| 1011 | DC_WINKCHARM | 眨眼之誘 | 1 | 敵人（Attack）| 607 | IsQuest | （本職業） |
| 305 | BD_ENCORE | 安可 | 1 | 自己（Self）|  | 武器 Whip | Bard（19） |
| 324 | DC_THROWARROW | 纏箭投擲 | 5 | 敵人（Attack）| ef_arrow_projectile | 彈藥 Arrow；武器 Whip | （本職業） |
| 327 | DC_HUMMING | 哼唱之音 | 10 | 自己（Self）| 291, 291_ground | 武器 Whip | （本職業） |
| 328 | DC_DONTFORGETME | 勿忘我 | 10 | 自己（Self）| 292, 292_ground | 武器 Whip | （本職業） |
| 329 | DC_FORTUNEKISS | 女神之吻 | 10 | 自己（Self）| 293, 293_ground | 武器 Whip | （本職業） |
| 330 | DC_SERVICEFORYOU | 為您服務 | 10 | 自己（Self）| 294, 294_ground | 武器 Whip | （本職業） |
| 326 | DC_SCREAM | 驚聲尖叫 | 5 | 自己（Self）| 296 |  | （本職業） |
| 306 | BD_LULLABY | 搖籃曲 | 1 | 自己（Self）| 278, 278_ground | 武器 Whip | Bard（19） |
| 311 | BD_ROKISWEIL | 洛奇的悲鳴 | 1 | 自己（Self）| 283, 283_ground | 武器 Whip | Bard（19） |
| 313 | BD_SIEGFRIED | 不死神齊格弗里德 | 5 | 自己（Self）| 285, 285_ground | 武器 Whip | Bard（19） |
| 309 | BD_DRUMBATTLEFIELD | 戰鼓震天 | 5 | 自己（Self）| 281, 281_ground | 武器 Whip | Bard（19） |
| 312 | BD_INTOABYSS | 觸媒之所 | 1 | 自己（Self）| 284, 284_ground | 武器 Whip | Bard（19） |
| 308 | BD_ETERNALCHAOS | 永遠的混沌 | 1 | 自己（Self）| 280, 280_ground | 武器 Whip | Bard（19） |
| 307 | BD_RICHMANKIM | 經驗值倍增 | 5 | 自己（Self）| 279, 279_ground | 武器 Whip | Bard（19） |
| 310 | BD_RINGNIBELUNGEN | 尼貝隆根之戒指 | 5 | 自己（Self）| 282, 282_ground | 武器 Whip | Bard（19） |

## Super Novice（23）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2 | SM_SWORD | 單手劍使用熟練度 | 10 | 被動（Passive）|  |  | Swordman（1） |
| 5 | SM_BASH | 狂擊 | 10 | 敵人（Attack）| 0, 1 |  | Swordman（1） |
| 6 | SM_PROVOKE | 挑釁 | 10 | 敵人（Attack）| 67 |  | Swordman（1） |
| 48 | TF_DOUBLE | 二刀連擊 | 10 | 被動（Passive）|  |  | Thief（6） |
| 50 | TF_STEAL | 偷竊 | 10 | 敵人（Attack）| 18 |  | Thief（6） |
| 52 | TF_POISON | 施毒 | 10 | 敵人（Attack）| 20 |  | Thief（6） |
| 4 | SM_RECOVERY | 快速恢復 | 10 | 被動（Passive）|  |  | Swordman（1） |
| 7 | SM_MAGNUM | 怒爆 | 10 | 自己（Self）| 49, 17 |  | Swordman（1） |
| 8 | SM_ENDURE | 霸體 | 10 | 自己（Self）| 11 |  | Swordman（1） |
| 49 | TF_MISS | 殘影 | 10 | 被動（Passive）|  |  | Thief（6） |
| 51 | TF_HIDING | 隱匿 | 10 | 自己（Self）|  |  | Thief（6） |
| 53 | TF_DETOXIFY | 解毒 | 1 | 敵人＋隊友（Support）| 21 |  | Thief（6） |
| 9 | MG_SRECOVERY | 禪心 | 10 | 被動（Passive）|  |  | Magician（2） |
| 31 | AL_HOLYWATER | 天使之淚 | 1 | 自己（Self）| 39 | 狀態 Water | Acolyte（4） |
| 36 | MC_INCCARRY | 負重量上升 | 10 | 被動（Passive）|  |  | Merchant（5） |
| 14 | MG_COLDBOLT | 冰箭術 | 10 | 敵人（Attack）| 51, 26 |  | Magician（2） |
| 20 | MG_LIGHTNINGBOLT | 雷擊術 | 10 | 敵人（Attack）| 52, 29 |  | Magician（2） |
| 19 | MG_FIREBOLT | 火箭術 | 10 | 敵人（Attack）| 49, 31 |  | Magician（2） |
| 11 | MG_NAPALMBEAT | 心靈爆破 | 10 | 敵人（Attack）| 0, 1 |  | Magician（2） |
| 22 | AL_DP | 天使之護 | 10 | 被動（Passive）|  |  | Acolyte（4） |
| 16 | MG_STONECURSE | 石化術 | 10 | 敵人（Attack）| 23, stonecurse_sound | 物品 716×1 | Magician（2） |
| 37 | MC_DISCOUNT | 低價買進 | 10 | 被動（Passive）|  |  | Merchant（5） |
| 15 | MG_FROSTDIVER | 冰凍術 | 10 | 敵人（Attack）| 51, 28, 27 |  | Magician（2） |
| 21 | MG_THUNDERSTORM | 雷爆術 | 10 | 地面（Ground）| 0, 30 |  | Magician（2） |
| 17 | MG_FIREBALL | 火球術 | 10 | 敵人（Attack）| 49, 1, 24 |  | Magician（2） |
| 13 | MG_SOULSTRIKE | 聖靈召喚 | 10 | 敵人（Attack）| 0, 15, 1 |  | Magician（2） |
| 23 | AL_DEMONBANE | 天使之擊 | 10 | 被動（Passive）|  |  | Acolyte（4） |
| 38 | MC_OVERCHARGE | 高價賣出 | 10 | 被動（Passive）|  |  | Merchant（5） |
| 24 | AL_RUWACH | 光獵 | 1 | 自己（Self）| 1 |  | Acolyte（4） |
| 28 | AL_HEAL | 治癒術 | 10 | 敵人＋隊友（Support）| 312, 320 |  | Acolyte（4） |
| 10 | MG_SIGHT | 火狩 | 1 | 自己（Self）|  |  | Magician（2） |
| 12 | MG_SAFETYWALL | 暗之障壁 | 10 | 地面（Ground）|  | 物品 717×1 | Magician（2） |
| 32 | AL_CRUCIS | 天使之光 | 10 | 自己（Self）| 40 |  | Acolyte（4） |
| 43 | AC_OWL | 鶚梟之眼 | 10 | 被動（Passive）|  |  | Archer（3） |
| 39 | MC_PUSHCART | 手推車使用 | 10 | 被動（Passive）|  |  | Merchant（5） |
| 26 | AL_TELEPORT | 瞬間移動 | 2 | 自己（Self）|  |  | Acolyte（4） |
| 35 | AL_CURE | 治療術 | 1 | 敵人＋隊友（Support）| 66 |  | Acolyte（4） |
| 18 | MG_FIREWALL | 火焰之壁 | 10 | 地面（Ground）| 49, 25 |  | Magician（2） |
| 33 | AL_ANGELUS | 天使之障壁 | 10 | 自己（Self）| 41 |  | Acolyte（4） |
| 44 | AC_VULTURE | 蒼鷹之眼 | 10 | 被動（Passive）|  |  | Archer（3） |
| 41 | MC_VENDING | 露天商店 | 10 | 自己（Self）|  | 狀態 Cart | Merchant（5） |
| 27 | AL_WARP | 傳送之陣 | 4 | 地面（Ground）|  | 物品 717×1 | Acolyte（4） |
| 29 | AL_INCAGI | 加速術 | 10 | 敵人＋隊友（Support）| 37 |  | Acolyte（4） |
| 34 | AL_BLESSING | 天使之賜福 | 10 | 敵人＋隊友（Support）| 42 |  | Acolyte（4） |
| 45 | AC_CONCENTRATION | 心神凝聚 | 10 | 自己（Self）| 153 |  | Archer（3） |
| 42 | MC_MAMMONITE | 金錢攻擊 | 10 | 敵人（Attack）| 10 |  | Merchant（5） |
| 25 | AL_PNEUMA | 光之障壁 | 1 | 地面（Ground）| 141 |  | Acolyte（4） |
| 30 | AL_DECAGI | 緩速術 | 10 | 敵人（Attack）| 38 |  | Acolyte（4） |
| 40 | MC_IDENTIFY | 物品鑑定 | 1 | 自己（Self）|  |  | Merchant（5） |

## Gunslinger（24）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 500 | GS_GLITTERING | 裝滿硬幣 | 5 | 自己（Self）| gunslinger_coin |  | （本職業） |
| 509 | GS_SINGLEACTION | 單槍射擊 | 10 | 被動（Passive）|  |  | （本職業） |
| 508 | GS_CRACKER | 轟然巨響 | 1 | 敵人（Attack）|  | 彈藥 Arrow, Dagger, Bullet, Shell, Grenade, Shuriken, Kunai, Cannonball, Throwweapon；氣彈 1 | （本職業） |
| 507 | GS_MAGICALBULLET | 魔術彈 | 1 | 自己（Self）| 644 | 氣彈 1 | （本職業） |
| 511 | GS_CHAINACTION | 連鎖衝擊 | 10 | 被動（Passive）|  |  | （本職業） |
| 512 | GS_TRACKING | 百步穿楊 | 10 | 敵人（Attack）| 646, 647 | 彈藥 Bullet；武器 Revolver, Rifle | （本職業） |
| 518 | GS_DUST | 彈片四射 | 10 | 敵人（Attack）| 628 | 彈藥 Bullet；武器 Shotgun | （本職業） |
| 520 | GS_SPREADATTACK | 火力全開 | 10 | 敵人（Attack）| 645 | 彈藥 Bullet；武器 Shotgun, Grenade | （本職業） |
| 506 | GS_INCREASING | 命中率遞增   | 1 | 自己（Self）| 456, ef_gs_increasing, ef_gs_increasing_cast | 氣彈 4 | （本職業） |
| 501 | GS_FLING | 投擲硬幣 | 1 | 敵人（Attack）| 548 | 氣彈 5 | （本職業） |
| 515 | GS_RAPIDSHOWER | 五連擊 | 10 | 敵人（Attack）| 643 | 彈藥 Bullet；武器 Revolver | （本職業） |
| 514 | GS_PIERCINGSHOT | 霹靂彈 | 5 | 敵人（Attack）| 623 | 彈藥 Bullet；武器 Revolver, Rifle | （本職業） |
| 519 | GS_FULLBUSTER | 全面破壞 | 10 | 敵人（Attack）| 584 | 彈藥 Bullet；武器 Shotgun | （本職業） |
| 521 | GS_GROUNDDRIFT | 四面埋伏 | 10 | 地面（Ground）|  | 彈藥 Bullet；武器 Grenade | （本職業） |
| 504 | GS_MADNESSCANCEL | 瘋狂凱斯樂 | 1 | 自己（Self）| 625 | 氣彈 1 | （本職業） |
| 502 | GS_TRIPLEACTION | 三連攻擊 | 1 | 敵人（Attack）| 648 | 彈藥 Arrow, Dagger, Bullet, Shell, Grenade, Shuriken, Kunai, Cannonball, Throwweapon；氣彈 1 | （本職業） |
| 516 | GS_DESPERADO | 亡命之徒 | 10 | 自己（Self）| 637 | 彈藥 Bullet；武器 Revolver | （本職業） |
| 513 | GS_DISARM | 拋戈卸甲 | 5 | 敵人（Attack）| 627 | 彈藥 Bullet；武器 Revolver, Rifle | （本職業） |
| 505 | GS_ADJUSTMENT | 終極閃躲 | 1 | 自己（Self）| 626 | 氣彈 2 | （本職業） |
| 517 | GS_GATLINGFEVER | 格林狂熱 | 10 | 自己（Self）| 626 | 武器 Gatling | （本職業） |
| 510 | GS_SNAKEEYE | 瞄準之眼 | 10 | 被動（Passive）|  |  | （本職業） |
| 503 | GS_BULLSEYE | 公牛之眼 | 1 | 敵人（Attack）| 649 | 彈藥 Arrow, Dagger, Bullet, Shell, Grenade, Shuriken, Kunai, Cannonball, Throwweapon；氣彈 1 | （本職業） |

## Ninja（25）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 522 | NJ_TOBIDOUGU | 飛刀修練 | 10 | 被動（Passive）|  |  | （本職業） |
| 527 | NJ_TATAMIGAESHI | 榻榻米攻擊 | 5 | 自己（Self）| 631 |  | （本職業） |
| 533 | NJ_NINPOU | 忍術修練 | 10 | 被動（Passive）|  |  | （本職業） |
| 523 | NJ_SYURIKEN | 投擲飛鏢 | 10 | 敵人（Attack）| 613 | 彈藥 Shuriken | （本職業） |
| 529 | NJ_SHADOWJUMP | 影子跳躍 | 5 | 地面（Ground）|  | Status Hiding | （本職業） |
| 543 | NJ_NEN | 念 | 5 | 自己（Self）|  |  | （本職業） |
| 534 | NJ_KOUENKA | 火炎花 | 10 | 敵人（Attack）| 618 |  | （本職業） |
| 537 | NJ_HYOUSENSOU | 冰閃槍 | 10 | 敵人（Attack）| 619 |  | （本職業） |
| 540 | NJ_HUUJIN | 風刃 | 10 | 敵人（Attack）| 621 |  | （本職業） |
| 524 | NJ_KUNAI | 投擲飛刀 | 5 | 敵人（Attack）| 614 | 彈藥 Kunai | （本職業） |
| 528 | NJ_KASUMIKIRI | 霧裡砍劈 | 10 | 敵人（Attack）| 632 |  | （本職業） |
| 531 | NJ_UTSUSEMI | 金蟬脫殼 | 5 | 自己（Self）|  |  | （本職業） |
| 535 | NJ_KAENSIN | 火炎陣 | 10 | 自己（Self）| 634 | 物品 7521×1 | （本職業） |
| 538 | NJ_SUITON | 水鈍 | 10 | 地面（Ground）| 620 | 物品 7522×1 | （本職業） |
| 541 | NJ_RAIGEKISAI | 雷擊碎 | 5 | 地面（Ground）| 622 | 物品 7523×1 | （本職業） |
| 525 | NJ_HUUMA | 投擲風魔飛鏢 | 5 | 敵人（Attack）| 615 | 武器 Huuma | （本職業） |
| 530 | NJ_KIRIKAGE | 隱身攻擊 | 5 | 敵人（Attack）| 630 | Status Hiding | （本職業） |
| 536 | NJ_BAKUENRYU | 爆炎龍 | 5 | 敵人（Attack）| 635 | 物品 7521×1 | （本職業） |
| 539 | NJ_HYOUSYOURAKU | 冰晶落 | 5 | 自己（Self）| 636 | 物品 7522×1 | （本職業） |
| 542 | NJ_KAMAITACHI | 朔風 | 5 | 敵人（Attack）| 624 | 物品 7523×1 | （本職業） |
| 526 | NJ_ZENYNAGE | 投擲金錢 | 10 | 敵人（Attack）| 616 |  | （本職業） |
| 532 | NJ_BUNSINJYUTSU | 幻影分身 | 10 | 自己（Self）| 617 | 物品 7524×1 | （本職業） |
| 544 | NJ_ISSEN | 一閃擊 | 10 | 敵人（Attack）| 633 |  | （本職業） |

## Lord Knight（4008）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 359 | LK_BERSERK | 狂怒之槍 | 1 | 自己（Self）| 368, quake |  | （本職業） |
| 358 | LK_TENSIONRELAX | 極速回復 | 1 | 自己（Self）|  |  | （本職業） |
| 356 | LK_PARRYING | 雙劍挌擋 | 10 | 自己（Self）| 336 | 武器 2hSword | （本職業） |
| 355 | LK_AURABLADE | 靈氣劍 | 5 | 自己（Self）| 367, white_pulse | 武器 Dagger, 1hSword, 2hSword, 1hSpear, 2hSpear, 1hAxe, 2hAxe, Mace | （本職業） |
| 357 | LK_CONCENTRATION | 集中攻擊 | 5 | 自己（Self）| 369 |  | （本職業） |
| 398 | LK_HEADCRUSH | 傷害增壓 | 5 | 敵人（Attack）| enemy_hit_normal1, 399 |  | （本職業） |
| 397 | LK_SPIRALPIERCE | 螺旋擊刺 | 5 | 敵人（Attack）| 339, spear_hit_sound, 339_beforecast | 武器 1hSword, 2hSword, 1hSpear, 2hSpear | （本職業） |
| 399 | LK_JOINTBEAT | 巧打 | 10 | 敵人（Attack）| enemy_hit_normal1, 400 | 武器 1hSpear, 2hSpear | （本職業） |

## High Priest（4009）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 361 | HP_ASSUMPTIO | 聖母之祈福 | 5 | 敵人＋隊友（Support）| 440 |  | （本職業） |
| 362 | HP_BASILICA | 神聖殿堂 | 5 | 自己（Self）| 374 |  | （本職業） |
| 363 | HP_MEDITATIO | 冥想 | 10 | 被動（Passive）|  |  | （本職業） |
| 481 | HP_MANARECHARGE | 魔力減免 | 5 | 被動（Passive）|  |  | （本職業） |

## High Wizard（4010）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 483 | HW_GANBANTEIN | 咖般塔音 | 1 | 地面（Ground）| 223, 224 | 物品 715×1, 717×1 | （本職業） |
| 365 | HW_MAGICCRASHER | 魔擊術 | 1 | 敵人（Attack）| 380 |  | （本職業） |
| 364 | HW_SOULDRAIN | 吸魂術 | 10 | 被動（Passive）| 217 |  | （本職業） |
| 400 | HW_NAPALMVULCAN | 念力連擊 | 5 | 敵人（Attack）| 401 |  | （本職業） |
| 366 | HW_MAGICPOWER | 魔力增幅 | 10 | 自己（Self）| ef_magicpower, 16 |  | （本職業） |
| 484 | HW_GRAVITATION | 重力原野 | 5 | 地面（Ground）| 522_ground |  | （本職業） |

## White Smith（4011）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 387 | WS_CARTBOOST | 手推車加速 | 1 | 自己（Self）| 391 | 狀態 Cart | （本職業） |
| 384 | WS_MELTDOWN | 野蠻凶砍 | 10 | 自己（Self）| 390 |  | （本職業） |
| 477 | WS_WEAPONREFINE | 武器精練 | 10 | 自己（Self）|  |  | （本職業） |
| 486 | WS_OVERTHRUSTMAX | 凶砍最大值 | 5 | 自己（Self）| 128 |  | （本職業） |
| 485 | WS_CARTTERMINATION | 手推車終結技 | 10 | 敵人（Attack）| 518 | Status Cartboost | （本職業） |

## Sniper（4012）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 382 | SN_SHARPSHOOTING | 銳利射擊 | 5 | 敵人（Attack）| 388, 496_beforecast, ef_arrow_projectile | 彈藥 Arrow；武器 Bow | （本職業） |
| 383 | SN_WINDWALK | 風之步 | 10 | 自己（Self）| 389 |  | （本職業） |
| 380 | SN_SIGHT | 狙殺瞄準 | 10 | 自己（Self）| 386 |  | （本職業） |
| 381 | SN_FALCONASSAULT | 獵鷹突擊 | 5 | 敵人（Attack）| 387 | 狀態 Falcon | （本職業） |

## Assassin Cross（4013）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 376 | ASC_KATAR | 高階拳刃修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 407 | ASC_CDP | 毒液製作 | 1 | 自己（Self）|  |  | （本職業） |
| 379 | ASC_BREAKER | 心靈震波 | 10 | 敵人（Attack）| 361 |  | （本職業） |
| 378 | ASC_EDP | 致命塗毒 | 5 | 自己（Self）| 493 |  | （本職業） |
| 406 | ASC_METEORASSAULT | 黑暗瞬間 | 10 | 自己（Self）| 409 |  | （本職業） |

## Paladin（4015）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 367 | PA_PRESSURE | 神之威壓 | 5 | 敵人（Attack）| 365 |  | （本職業） |
| 480 | PA_SHIELDCHAIN | 連續盾擊 | 5 | 敵人（Attack）| ef_shield_projectile | 武器 Shield；狀態 Shield | （本職業） |
| 369 | PA_GOSPEL | 聖音 | 10 | 自己（Self）| 370, 370_ground |  | （本職業） |
| 368 | PA_SACRIFICE | 捨命攻擊 | 5 | 自己（Self）| 366 |  | （本職業） |

## Champion（4016）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 370 | CH_PALMSTRIKE | 猛虎硬爬山 | 5 | 敵人（Attack）| 376, quake | Status Explosionspirits | （本職業） |
| 401 | CH_SOULCOLLECT | 狂蓄氣 | 1 | 自己（Self）| 402, 12 |  | （本職業） |
| 371 | CH_TIGERFIST | 伏虎拳 | 5 | 敵人（Self）| 377, quake, 263 | 氣彈 1；NoTargetSelf | （本職業） |
| 372 | CH_CHAINCRUSH | 氣絕崩擊 | 10 | 敵人（Self）| 512 | 氣彈 1；NoTargetSelf | （本職業） |

## Professor（4017）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 405 | PF_SPIDERWEB | 易燃之網 | 1 | 敵人（Attack）| 404 | 物品 1025×1 | （本職業） |
| 374 | PF_SOULCHANGE | 心神互換 | 1 | 敵人＋隊友（Attack）| 384, 385 | PartyOnly, GuildOnly, NoTargetSelf | （本職業） |
| 404 | PF_FOGWALL | 薄霧牆 | 1 | 地面（Ground）| 405_ground |  | （本職業） |
| 373 | PF_HPCONVERSION | HP轉換 | 5 | 自己（Self）| 383, 378, 379 |  | （本職業） |
| 482 | PF_DOUBLECASTING | 雙倍投擲 | 5 | 自己（Self）| 521 |  | （本職業） |
| 403 | PF_MEMORIZE | 速讀術 | 1 | 自己（Self）| 505 |  | （本職業） |
| 375 | PF_SOULBURN | 精神耗弱術 | 5 | 敵人（Attack）| 406 |  | （本職業） |
| 402 | PF_MINDBREAKER | 精神撼動 | 5 | 敵人（Attack）| 403 |  | （本職業） |

## Stalker（4018）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 389 | ST_CHASEWALK | 暗影追蹤 | 5 | 自己（Self）| 501 |  | （本職業） |
| 476 | ST_FULLSTRIP | 所有卸除 | 5 | 敵人（Attack）| 495 |  | （本職業） |
| 390 | ST_REJECTSWORD | 霸王魂 | 5 | 自己（Self）| 392 |  | （本職業） |
| 475 | ST_PRESERVE | 自由保護 | 1 | 自己（Self）| 496, 496_beforecast |  | （本職業） |

## Creator（4019）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 478 | CR_SLIMPITCHER | 纖細藥水投擲 | 10 | 地面（Ground）| 497 | 物品 545×1, 545×1, 545×1, 545×1, 545×1, 546×1, 546×1, 546×1, 546×1, 547×1 | （本職業） |
| 490 | CR_ACIDDEMONSTRATION | 強酸火煙瓶投擲 | 10 | 敵人（Attack）| 537 | 物品 7135×1, 7136×1 | （本職業） |
| 479 | CR_FULLPROTECTION | 所有化學武器保護 | 5 | 敵人＋隊友（Support）| 300, 500 | 物品 7139×1 | （本職業） |

## Clown（4020）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 394 | CG_ARROWVULCAN | 奧義箭亂舞 | 10 | 敵人（Attack）| 393, ef_arrow_projectile | 彈藥 Arrow；武器 Musical | （本職業） |
| 395 | CG_MOONLIT | 落花伴著月光下的水車小屋 | 5 | 自己（Self）| 394, 394_ground | 武器 Musical | （本職業） |
| 396 | CG_MARIONETTE | 傀儡師的把戲 | 1 | 隊友（Support）| 395, 396 | PartyOnly, NoTargetSelf | （本職業） |
| 488 | CG_HERMODE | 海羅默德的手杖 | 5 | 自己（Self）| 517_music, 517 | 武器 Musical | （本職業） |
| 5068 | SKID_CG_SPECIALSINGER | 職人演奏家 | 1 | 自己（Self）| 848 |  | （本職業） |
| 489 | CG_TAROTCARD | 命運的塔羅牌 | 5 | 敵人（Attack）| 500 |  | （本職業） |

## Gypsy（4021）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 394 | CG_ARROWVULCAN | 奧義箭亂舞 | 10 | 敵人（Attack）| 393, ef_arrow_projectile | 彈藥 Arrow；武器 Whip | Clown（4020） |
| 395 | CG_MOONLIT | 落花伴著月光下的水車小屋 | 5 | 自己（Self）| 394, 394_ground | 武器 Whip | Clown（4020） |
| 396 | CG_MARIONETTE | 傀儡師的把戲 | 1 | 隊友（Support）| 395, 396 | PartyOnly, NoTargetSelf | Clown（4020） |
| 488 | CG_HERMODE | 海羅默德的手杖 | 5 | 自己（Self）| 517_music, 517 | 武器 Whip | Clown（4020） |
| 5068 | SKID_CG_SPECIALSINGER | 職人演奏家 | 1 | 自己（Self）| 848 |  | Clown（4020） |
| 489 | CG_TAROTCARD | 命運的塔羅牌 | 5 | 敵人（Attack）| 500 |  | Clown（4020） |

## Taekwon（4046）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 411 | TK_RUN | 跑步 | 10 | 自己（Self）| 443, 442 | 狀態 Move_Enable | （本職業） |
| 413 | TK_STORMKICK | 迴旋踢 | 7 | 敵人（Self）| 435 | NoTargetSelf | （本職業） |
| 415 | TK_DOWNKICK | 砸踢 | 7 | 敵人（Self）| 413 | NoTargetSelf | （本職業） |
| 417 | TK_TURNKICK | 轉身踢 | 7 | 敵人（Self）| 414 | NoTargetSelf | （本職業） |
| 419 | TK_COUNTER | 還擊踢 | 7 | 敵人（Self）| ef_tk_counter | NoTargetSelf | （本職業） |
| 421 | TK_JUMPKICK | 飛腳踢 | 7 | 敵人（Attack）| 439, 457 |  | （本職業） |
| 426 | TK_HIGHJUMP | 跳高 | 5 | 自己（Self）| 445, 411 |  | （本職業） |
| 412 | TK_READYSTORM | 迴旋準備 | 1 | 自己（Self）|  |  | （本職業） |
| 414 | TK_READYDOWN | 砸踢準備 | 1 | 自己（Self）|  |  | （本職業） |
| 416 | TK_READYTURN | 踢準備 | 1 | 自己（Self）|  |  | （本職業） |
| 418 | TK_READYCOUNTER | 還擊準備 | 1 | 自己（Self）|  |  | （本職業） |
| 420 | TK_DODGE | 落法 | 1 | 自己（Self）|  |  | （本職業） |
| 422 | TK_HPTIME | 平安的休息 | 10 | 被動（Passive）|  |  | （本職業） |
| 423 | TK_SPTIME | 快樂的休息 | 10 | 被動（Passive）|  |  | （本職業） |
| 424 | TK_POWER | 加油 | 5 | 被動（Passive）|  |  | （本職業） |
| 425 | TK_SEVENWIND | 溫暖的風 | 7 | 自己（Self）| 461 |  | （本職業） |
| 493 | TK_MISSION | 太拳任務 | 1 | 自己（Self）|  |  | （本職業） |

## Kwonsung（4047）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 427 | SG_FEEL | 太陽和月亮和星星的感覺 | 3 | 自己（Self）| 432 |  | （本職業） |
| 434 | SG_HATE | 太陽和月亮和星星的憎惡 | 3 | 敵人（Attack）| 487 |  | （本職業） |
| 441 | SG_DEVIL | 太陽和月亮和星星的惡魔 | 10 | 被動（Passive）|  |  | （本職業） |
| 443 | SG_KNOWLEDGE | 太陽和月亮和星星的知識 | 10 | 被動（Passive）|  |  | （本職業） |
| 428 | SG_SUN_WARM | 太陽的溫暖 | 3 | 自己（Self）| 488 |  | （本職業） |
| 431 | SG_SUN_COMFORT | 太陽的平安感 | 4 | 自己（Self）| 441 |  | （本職業） |
| 435 | SG_SUN_ANGER | 太陽的憤怒 | 3 | 被動（Passive）|  |  | （本職業） |
| 438 | SG_SUN_BLESS | 太陽的祝福 | 5 | 被動（Passive）|  |  | （本職業） |
| 442 | SG_FRIEND | 太陽和月亮和星星的朋友 | 3 | 被動（Passive）|  |  | （本職業） |
| 444 | SG_FUSION | 太陽和月亮和星星的融合 | 1 | 自己（Self）| 433, quake |  | （本職業） |
| 429 | SG_MOON_WARM | 月亮的溫暖 | 3 | 自己（Self）| 488 |  | （本職業） |
| 432 | SG_MOON_COMFORT | 月亮的平安感 | 4 | 自己（Self）| 441 |  | （本職業） |
| 436 | SG_MOON_ANGER | 月亮的憤怒 | 3 | 被動（Passive）|  |  | （本職業） |
| 439 | SG_MOON_BLESS | 月亮的祝福 | 5 | 被動（Passive）|  |  | （本職業） |
| 430 | SG_STAR_WARM | 星星的溫暖 | 3 | 自己（Self）| 488 |  | （本職業） |
| 433 | SG_STAR_COMFORT | 星星的平安感 | 4 | 自己（Self）| 441 |  | （本職業） |
| 437 | SG_STAR_ANGER | 星星的憤怒 | 3 | 被動（Passive）|  |  | （本職業） |
| 440 | SG_STAR_BLESS | 星星的祝福 | 5 | 被動（Passive）|  |  | （本職業） |

## Soullinker（4049）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 445 | SL_ALCHEMIST | 鍊金術師的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 448 | SL_STAR | 拳聖的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 457 | SL_ASSASIN | 刺客的靈魂 | 5 | 敵人＋隊友（Support）| ef_sl_assasin | NoTargetSelf | （本職業） |
| 450 | SL_CRUSADER | 十字軍的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 455 | SL_BARDDANCER | 吟遊詩人和舞孃的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 451 | SL_SUPERNOVICE | 超級初學者的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 458 | SL_BLACKSMITH | 鐵匠的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 461 | SL_SOULLINKER | 悟靈士的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 456 | SL_ROGUE | 流氓的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 452 | SL_KNIGHT | 騎士的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 460 | SL_HUNTER | 獵人的靈魂 | 5 | 敵人＋隊友（Support）| ef_sl_hunter | NoTargetSelf | （本職業） |
| 494 | SL_HIGH | 一轉上等職業的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 |  | （本職業） |
| 447 | SL_MONK | 武道家的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 464 | SL_KAUPE | 凱誣僕 | 3 | 敵人＋隊友（Support）| 546 |  | （本職業） |
| 471 | SL_SKE | 艾斯克 | 3 | 敵人（Attack）| 427 |  | （本職業） |
| 449 | SL_SAGE | 賢者的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 466 | SL_KAINA | 凱易娜 | 7 | 被動（Passive）|  |  | （本職業） |
| 454 | SL_PRIEST | 祭司的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 472 | SL_SKA | 艾斯卡 | 3 | 敵人（Attack）| 254, 261, quake |  | （本職業） |
| 453 | SL_WIZARD | 巫師的靈魂 | 5 | 敵人＋隊友（Support）| 424, 503 | NoTargetSelf | （本職業） |
| 465 | SL_KAITE | 凱易特 | 7 | 敵人＋隊友（Support）| 419 |  | （本職業） |
| 463 | SL_KAAHI | 凱阿希 | 7 | 敵人＋隊友（Support）| 543 |  | （本職業） |
| 462 | SL_KAIZEL | 凱易哲 | 7 | 敵人＋隊友（Support）| 590 |  | （本職業） |
| 470 | SL_SWOO | 艾斯誣 | 7 | 敵人（Attack）| 589, 420 |  | （本職業） |
| 467 | SL_STIN | 艾斯提 | 7 | 敵人（Attack）| 547 |  | （本職業） |
| 468 | SL_STUN | 艾斯敦 | 7 | 敵人（Attack）| 555, ef_sl_stun |  | （本職業） |
| 469 | SL_SMA | 艾斯麻 | 10 | 敵人（Attack）| 553, 425 |  | （本職業） |

## Rune Knight（4054）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2010 | RK_RUNEMASTERY | 盧恩精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 2020 | RK_PHANTOMTHRUST | 幻象突刺 | 5 | 敵人＋隊友（Attack）| 538 | 武器 1hSpear, 2hSpear；PartyOnly | （本職業） |
| 2007 | RK_DRAGONTRAINING | 龍駕馭 | 5 | 被動（Passive）|  |  | （本職業） |
| 2001 | RK_ENCHANTBLADE | 魔力劍 | 10 | 自己（Self）| 756 |  | （本職業） |
| 2004 | RK_HUNDREDSPEAR | 百矛穿刺 | 10 | 敵人（Attack）| 723 | 武器 1hSpear, 2hSpear | （本職業） |
| 2009 | RK_DRAGONHOWLING | 龍之咆哮 | 5 | 自己（Self）| 731 | 狀態 Ridingdragon | （本職業） |
| 2008 | RK_DRAGONBREATH | 龍之氣息 | 10 | 地面（Ground）| 587 | 狀態 Ridingdragon | （本職業） |
| 2003 | RK_DEATHBOUND | 死亡反彈 | 10 | 自己（Self）| 441 |  | （本職業） |
| 2002 | RK_SONICWAVE | 音速衝擊波 | 10 | 敵人（Attack）| 832 |  | （本職業） |
| 2005 | RK_WINDCUTTER | 風壓飛刃 | 5 | 自己（Self）| ef_rk_windcutter | 武器 Dagger, 1hSword, 2hSword, 1hSpear, 2hSpear | （本職業） |
| 5004 | RK_DRAGONBREATH_WATER | 龍之氣息-水 | 10 | 地面（Ground）| ef_dragonbreath_water | 狀態 Ridingdragon | （本職業） |
| 2006 | RK_IGNITIONBREAK | 致命爆裂 | 5 | 自己（Self）| 722 | 武器 Dagger, 1hSword, 2hSword, 1hSpear, 2hSpear | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | （本職業） |

## Warlock（4055）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2205 | WL_MARSHOFABYSS | 深淵沼地 | 5 | 敵人（Attack）| 729 |  | （本職業） |
| 2208 | WL_RADIUS | 半徑擴大 | 3 | 被動（Passive）|  |  | （本職業） |
| 2230 | WL_RELEASE | 釋放 | 2 | 敵人（Attack）| 751 |  | （本職業） |
| 2222 | WL_SUMMONFB | 召喚火焰球 | 2 | 自己（Self）|  |  | （本職業） |
| 2224 | WL_SUMMONWB | 召喚水球 | 2 | 自己（Self）|  |  | （本職業） |
| 2223 | WL_SUMMONBL | 召喚雷電球 | 2 | 自己（Self）|  |  | （本職業） |
| 2229 | WL_SUMMONSTONE | 召喚石塊 | 2 | 自己（Self）|  |  | （本職業） |
| 2232 | WL_FREEZE_SP | 魔法保存 | 10 | 被動（Passive）|  |  | （本職業） |
| 2210 | WL_DRAINLIFE | 吸星大法 | 5 | 敵人（Attack）|  |  | （本職業） |
| 2231 | WL_READING_SB | 閱讀魔法書 | 1 | 被動（Passive）|  |  | （本職業） |
| 2211 | WL_CRIMSONROCK | 碧血隕石 | 5 | 敵人（Attack）| 727 |  | （本職業） |
| 2203 | WL_FROSTMISTY | 寒冰濃霧 | 5 | 地面（Ground）| 726 |  | （本職業） |
| 2214 | WL_CHAINLIGHTNING | 連鎖電擊 | 5 | 敵人（Attack）| ef_wl_chainlightning_cast |  | （本職業） |
| 2207 | WL_SIENNAEXECRATE | 石化詛咒 | 5 | 敵人（Attack）| ef_siennaexecrate | 物品 716×2 | （本職業） |
| 2202 | WL_SOULEXPANSION | 靈魂爆炸 | 5 | 敵人（Attack）| ef_wl_soulexpansion_cast, ef_wl_soulexpansion_hit |  | （本職業） |
| 2209 | WL_STASIS | 魔力凍結 | 5 | 自己（Self）| 799 |  | （本職業） |
| 2212 | WL_HELLINFERNO | 地獄火焰 | 5 | 敵人（Attack）| ef_wl_hellinferno, ef_wl_hellinferno_cast, 728 |  | （本職業） |
| 2204 | WL_JACKFROST | 凍僵術 | 5 | 敵人（Attack）| 28, ef_jackfrost |  | （本職業） |
| 2216 | WL_EARTHSTRAIN | 地牛翻身 | 5 | 地面（Ground）| 732 |  | （本職業） |
| 2201 | WL_WHITEIMPRISON | 白色監獄 | 5 | 敵人＋隊友（Support）| 802 |  | （本職業） |
| 2213 | WL_COMET | 毀滅慧星 | 5 | 地面（Ground）| ef_wl_comet, ef_wl_comet_cast |  | （本職業） |
| 5012 | WL_TELEKINESIS_INTENSE | 終極念力 | 5 | 自己（Self）| 1048 |  | （本職業） |
| 2206 | WL_RECOGNIZEDSPELL | 魔法省悟 | 5 | 自己（Self）| 803 |  | （本職業） |
| 2217 | WL_TETRAVORTEX | 屬性漩渦 | 10 | 敵人（Attack）| 804, 805 |  | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Ranger（4056）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2236 | RA_AIMEDBOLT | 瞄準標靶 | 10 | 敵人（Attack）| 745, ef_arrow_projectile | 彈藥 Arrow；武器 Bow | （本職業） |
| 2248 | RA_RESEARCHTRAP | 陷阱研究 | 10 | 被動（Passive）|  |  | （本職業） |
| 2235 | RA_RANGERMAIN | 遊俠主意 | 10 | 被動（Passive）|  |  | （本職業） |
| 2238 | RA_ELECTRICSHOCKER | 電擊陷阱 | 5 | 地面（陷阱）（Trap）|  | 物品 7940×1 | （本職業） |
| 2240 | RA_WUGMASTERY | 召狼術 | 1 | 自己（Self）|  | 物品 6124×0 | （本職業） |
| 2233 | RA_ARROWSTORM | 箭雨風暴 | 10 | 敵人（Attack）| 746 | 彈藥 Arrow；武器 Bow | （本職業） |
| 2239 | RA_CLUSTERBOMB | 榴霰彈 | 5 | 地面（陷阱）（Trap）|  | 物品 7940×1 | （本職業） |
| 2237 | RA_DETONATOR | 雷管 | 1 | 地面（Ground）| 750 |  | （本職業） |
| 2247 | RA_CAMOUFLAGE | 偽裝戰術 | 5 | 自己（Self）| 744 |  | （本職業） |
| 2245 | RA_TOOTHOFWUG | 狼牙 | 10 | 被動（Passive）|  |  | （本職業） |
| 2241 | RA_WUGRIDER | 騎狼術 | 3 | 自己（Self）| ef_wugrider |  | （本職業） |
| 2234 | RA_FEARBREEZE | 微風恐懼 | 5 | 自己（Self）| ef_ra_fearbreeze | 武器 Bow | （本職業） |
| 2249 | RA_MAGENTATRAP | 紫紅陷阱 | 1 | 地面（陷阱）（Trap）| 739 | 物品 7940×1, 6360×1 | （本職業） |
| 2253 | RA_FIRINGTRAP | 燃燒陷阱 | 5 | 地面（陷阱）（Trap）|  | 物品 7940×1 | （本職業） |
| 2254 | RA_ICEBOUNDTRAP | 冰封陷阱 | 5 | 地面（陷阱）（Trap）|  | 物品 7940×1 | （本職業） |
| 2246 | RA_SENSITIVEKEEN | 敏銳嗅覺 | 5 | 自己（Self）|  | 狀態 Wug | （本職業） |
| 2243 | RA_WUGSTRIKE | 狼突擊 | 5 | 敵人（Attack）| ef_wugstrike |  | （本職業） |
| 2242 | RA_WUGDASH | 疾狼術 | 1 | 自己（Self）|  | 狀態 Move_Enable | （本職業） |
| 5002 | RA_UNLIMIT | 菁英狙擊 | 5 | 自己（Self）| ef_ra_unlimit |  | （本職業） |
| 2250 | RA_COBALTTRAP | 深藍陷阱 | 1 | 地面（陷阱）（Trap）| 740 | 物品 7940×1, 6361×1 | （本職業） |
| 2244 | RA_WUGBITE | 狼咬 | 5 | 敵人（Attack）| ef_wugbite | 狀態 Wug | （本職業） |
| 2251 | RA_MAIZETRAP | 淺黃陷阱 | 1 | 地面（陷阱）（Trap）| 741 | 物品 7940×1, 6363×1 | （本職業） |
| 2252 | RA_VERDURETRAP | 青翠陷阱 | 1 | 地面（陷阱）（Trap）| 742 | 物品 7940×1, 6362×1 | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Arch Bishop（4057）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2038 | AB_JUDEX | 審判 | 10 | 敵人（Attack）| 718, 152 |  | （本職業） |
| 2043 | AB_CHEAL | 燦爛聖光 | 3 | 自己（Self）| 313 |  | （本職業） |
| 2041 | AB_CLEMENTIA | 慈悲術 | 3 | 自己（Self）| 42 |  | （本職業） |
| 2045 | AB_PRAEFATIO | 感恩歌 | 10 | 自己（Self）| 112 |  | （本職業） |
| 2054 | AB_DUPLELIGHT | 二道聖光 | 10 | 自己（Self）| ef_duplelight |  | （本職業） |
| 2047 | AB_LAUDAAGNUS | 羔羊歌頌 | 4 | 自己（Self）| 66 |  | （本職業） |
| 2042 | AB_CANTO | 純白百合花 | 3 | 自己（Self）| 37 |  | （本職業） |
| 2050 | AB_RENOVATIO | 淨化 | 4 | 自己（Self）| 719 |  | （本職業） |
| 2039 | AB_ANCILLA | 安希拉 | 1 | 自己（Self）| ef_ancilla | 物品 717×0 | （本職業） |
| 2046 | AB_ORATIO | 祈禱文 | 10 | 自己（Self）| 755 |  | （本職業） |
| 2048 | AB_LAUDARAMUS | 折枝讚頌 | 4 | 自己（Self）| 66 |  | （本職業） |
| 2040 | AB_ADORAMUS | 謳歌 | 10 | 敵人（Attack）| 721 | 物品 717×1 | （本職業） |
| 2051 | AB_HIGHNESSHEAL | 高階治癒術 | 5 | 敵人＋隊友（Support）| 325, 320 |  | （本職業） |
| 5073 | AB_CONVENIO | 集結 | 1 | 自己（Self）|  |  | （本職業） |
| 2053 | AB_EXPIATIO | 贖罪 | 5 | 敵人＋隊友（Support）|  |  | （本職業） |
| 2052 | AB_CLEARANCE | 解除 | 5 | 敵人＋隊友（Attack）| 753 | PartyOnly | （本職業） |
| 5011 | AB_OFFERTORIUM | 奉獻頌 | 5 | 自己（Self）| 1047 |  | （本職業） |
| 2044 | AB_EPICLESIS | 聖靈降臨祈禱 | 5 | 地面（Ground）| 883, 754 | 物品 12333×1, 523×1 | （本職業） |
| 2057 | AB_SILENTIUM | 靜寂 | 5 | 自己（Self）| 87 |  | （本職業） |
| 5072 | AB_VITUPERATUM | 天罰 | 5 | 敵人（Attack）| 85 | 物品 717×1 | （本職業） |
| 2515 | AB_SECRAMENT | 聖典 | 5 | 敵人＋隊友（Support）| ef_ab_secrament |  | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Mechanic（4058）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2255 | NC_MADOLICENCE | 魔導機甲執照 | 5 | 被動（Passive）|  |  | （本職業） |
| 2276 | NC_TRAININGAXE | 斧頭使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 2277 | NC_RESEARCHFE | 火焰與大地的研究 | 5 | 被動（Passive）|  |  | （本職業） |
| 2275 | NC_REPAIR | 修復 | 5 | 敵人＋隊友（Support）| ef_nc_repair | 物品 12394×1, 2807×0；狀態 Mado | （本職業） |
| 2256 | NC_BOOSTKNUCKLE | 噴射飛拳 | 5 | 敵人（Attack）| 806 | 狀態 Mado | （本職業） |
| 2262 | NC_ACCELERATION | 魔導機甲加速 | 3 | 自己（Self）| 777 | 物品 6146×1；狀態 Mado | （本職業） |
| 2266 | NC_MAINFRAME | 主體改造 | 4 | 被動（Passive）|  |  | （本職業） |
| 2280 | NC_AXETORNADO | 戰斧颶風 | 5 | 自己（Self）| ef_nc_axetornado | 武器 1hAxe, 2hAxe | （本職業） |
| 2278 | NC_AXEBOOMERANG | 迴旋斧 | 5 | 敵人（Attack）| ef_nc_axeboomerang, ef_nc_axeboomerang_cast, ef_nc_axeboomerang_hit | 武器 1hAxe, 2hAxe | （本職業） |
| 2281 | NC_SILVERSNIPER | FAW銀光狙擊手 | 5 | 地面（Ground）|  | 物品 612×0, 615×0, 998×1, 999×2 | （本職業） |
| 2257 | NC_PILEBUNKER | 衝擊椎 | 3 | 敵人（Attack）|  | 狀態 Mado | （本職業） |
| 2258 | NC_VULCANARM | 火神砲 | 3 | 敵人（Attack）| ef_nc_vulcanarm | 物品 6145×1；狀態 Mado | （本職業） |
| 2263 | NC_HOVERING | 懸停 | 1 | 自己（Self）| 543, 778 | 物品 6146×1；狀態 Mado | （本職業） |
| 2268 | NC_SHAPESHIFT | 形態轉換 | 4 | 自己（Self）| 779 | 物品 6361×3, 6146×2；狀態 Mado | （本職業） |
| 2267 | NC_SELFDESTRUCTION | 自我摧毀 | 3 | 自己（Self）| 183 | 物品 6146×3；狀態 Mado | （本職業） |
| 2279 | NC_POWERSWING | 揮斧重擊 | 10 | 敵人（Attack）| 795 |  | （本職業） |
| 2282 | NC_MAGICDECOY | FAW魔法傀儡 | 5 | 地面（Ground）|  | 物品 612×0, 615×0, 998×2, 7054×1 | （本職業） |
| 2259 | NC_FLAMELAUNCHER | 火焰噴射器 | 3 | 敵人（Attack）| 787 | 物品 2139×0, 6146×1；狀態 Mado | （本職業） |
| 2260 | NC_COLDSLOWER | 液體冷卻彈 | 3 | 地面（Ground）|  | 物品 6146×1, 6147×1；狀態 Mado | （本職業） |
| 2264 | NC_F_SIDESLIDE | 大步前進 | 1 | 自己（Self）| 778 | 物品 6146×1；狀態 Mado | （本職業） |
| 2270 | NC_INFRAREDSCAN | 紅外線掃瞄 | 1 | 自己（Self）| 794 | 狀態 Mado | （本職業） |
| 2269 | NC_EMERGENCYCOOL | 緊急冷卻 | 1 | 自己（Self）| 543 | 物品 6146×1；狀態 Mado | （本職業） |
| 2283 | NC_DISJOINT | FAW解體 | 1 | 敵人（Attack）|  | 物品 6186×1 | （本職業） |
| 5006 | NC_MAGMA_ERUPTION | 岩漿噴發 | 5 | 地面（Ground）| 1050 |  | （本職業） |
| 2261 | NC_ARMSCANNON | 加農砲 | 5 | 敵人（Attack）| ef_nc_armscannon_cast | 物品 6146×1；彈藥 Cannonball；狀態 Mado | （本職業） |
| 2265 | NC_B_SIDESLIDE | 大步後退 | 1 | 自己（Self）| 778 | 物品 6146×1；狀態 Mado | （本職業） |
| 2271 | NC_ANALYZE | 解析 | 3 | 敵人（Attack）| 786 | 物品 6146×1；狀態 Mado | （本職業） |
| 2272 | NC_MAGNETICFIELD | 磁場 | 3 | 自己（Self）| 781 | 物品 6146×2；狀態 Mado | （本職業） |
| 2273 | NC_NEUTRALBARRIER | 中性防護罩 | 3 | 自己（Self）| 782 | 物品 6146×1；狀態 Mado | （本職業） |
| 2274 | NC_STEALTHFIELD | 隱形力場 | 3 | 自己（Self）| 500 | 物品 6146×2；狀態 Mado | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Glt. Cross（4059）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2022 | GC_CROSSIMPACT | 十字斬 | 5 | 敵人（Attack）| ef_gc_crossimpact | 狀態 Move_Enable | （本職業） |
| 2033 | GC_CLOAKINGEXCEED | 偽裝強化 | 5 | 自己（Self）|  |  | （本職業） |
| 2036 | GC_ROLLINGCUTTER | 迴旋刀刃 | 5 | 自己（Self）| 775 | 武器 Katar | （本職業） |
| 2028 | GC_WEAPONBLOCKING | 武器抵禦 | 5 | 自己（Self）| 768 |  | （本職業） |
| 2021 | GC_VENOMIMPRESS | 毒耐性弱化 | 5 | 敵人（Attack）| 788 |  | （本職業） |
| 2024 | GC_RESEARCHNEWPOISON | 新毒研究 | 10 | 被動（Passive）|  |  | （本職業） |
| 2023 | GC_DARKILLUSION | 黑色幻影 | 5 | 敵人（Attack）| 457, 439, 458 |  | （本職業） |
| 2037 | GC_CROSSRIPPERSLASHER | 迴旋十字斬 | 5 | 敵人（Attack）| ef_gc_crossripperslasher | 武器 Katar；Status Rollingcutter | （本職業） |
| 2030 | GC_WEAPONCRUSH | 卸除武裝 | 5 | 敵人（Self）| 770 | Status Weaponblock_On；NoTargetSelf | （本職業） |
| 2029 | GC_COUNTERSLASH | 反擊斬 | 10 | 自己（Self）| ef_gc_counterslash | Status Weaponblock_On | （本職業） |
| 2025 | GC_CREATENEWPOISON | 新毒製作 | 1 | 自己（Self）|  |  | （本職業） |
| 2026 | GC_ANTIDOTE | 解毒劑 | 1 | 敵人＋隊友（Support）| 21, 768 | 物品 6128×1 | （本職業） |
| 5001 | GC_DARKCROW | 致命爪痕 | 5 | 敵人（Attack）| 1040 |  | （本職業） |
| 2034 | GC_PHANTOMMENACE | 惡靈威脅 | 1 | 自己（Self）| 768, 773 |  | （本職業） |
| 2027 | GC_POISONINGWEAPON | 劇毒武器 | 5 | 自己（Self）| ef_gc_poisoningweapon | 武器 Dagger, Katar | （本職業） |
| 2035 | GC_HALLUCINATIONWALK | 幻影步 | 5 | 自己（Self）| ef_hallucinationwalk |  | （本職業） |
| 2031 | GC_VENOMPRESSURE | 劇毒強制賦予 | 5 | 敵人（Attack）| 768, 589 | Status Poisoningweapon | （本職業） |
| 2032 | GC_POISONSMOKE | 毒霧 | 5 | 地面（Ground）| ef_gc_poisonsmoke | Status Poisoningweapon | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Royal Guard（4066）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2320 | LG_MOONSLASHER | 半月斬 | 5 | 自己（Self）| ef_moonslasher | 武器 1hSpear, 2hSpear | （本職業） |
| 2308 | LG_BANISHINGPOINT | 放逐攻擊 | 10 | 敵人（Attack）| ef_banishingpoint, ef_lg_banishingpoint_cast | 武器 1hSpear, 2hSpear | （本職業） |
| 2313 | LG_FORCEOFVANGUARD | 先鋒部隊 | 5 | 自己（Self）| 886 |  | （本職業） |
| 2309 | LG_TRAMPLE | 摧殘 | 3 | 自己（Self）| ef_trample |  | （本職業） |
| 2322 | LG_PIETY | 虔誠 | 5 | 敵人＋隊友（Support）| ef_piety | 物品 523×2 | （本職業） |
| 2311 | LG_REFLECTDAMAGE | 聖冕加護 | 5 | 自己（Self）| ef_reflectdamage | 武器 Shield；狀態 Shield | （本職業） |
| 2310 | LG_SHIELDPRESS | 重壓盾擊 | 10 | 敵人（Attack）| 906 | 武器 Shield；狀態 Shield | （本職業） |
| 2316 | LG_EXEEDBREAK | 強化衝擊 | 5 | 自己（Self）| ef_exceedbreak |  | （本職業） |
| 2312 | LG_PINPOINTATTACK | 精準攻擊 | 5 | 敵人（Attack）| ef_pinpointattack | 武器 1hSpear, 2hSpear | （本職業） |
| 2314 | LG_RAGEBURST | 憤怒突擊 | 1 | 敵人（Attack）| ef_rageburst |  | （本職業） |
| 2318 | LG_PRESTIGE | 威信 | 5 | 自己（Self）| 908 |  | （本職業） |
| 2321 | LG_RAYOFGENESIS | 創世之光 | 10 | 自己（Self）| ef_rayofgenesis, ef_lg_rayofgenesis, ef_lg_rayofgenesis_cast, ef_lg_rayofgenesis_hit |  | （本職業） |
| 2323 | LG_EARTHDRIVE | 大地毀滅 | 5 | 自己（Self）| ef_earthdrive, ef_lg_earthdrive | 武器 Shield；狀態 Shield | （本職業） |
| 5013 | LG_KINGS_GRACE | 王的恩典 | 5 | 自己（Self）| ef_kings_grace |  | （本職業） |
| 2307 | LG_CANNONSPEAR | 加農砲攻擊 | 5 | 敵人（Attack）| ef_cannonspear, ef_lg_cannonspear | 武器 1hSpear, 2hSpear | （本職業） |
| 2317 | LG_OVERBRAND | 支配烙印 | 5 | 自己（Self）| ef_overbrand, ef_lg_overbrand_cast, ef_lg_overbrand_hit | 武器 1hSpear, 2hSpear | （本職業） |
| 2319 | LG_BANDING | 聚集 | 5 | 自己（Self）| 909 |  | （本職業） |
| 2315 | LG_SHIELDSPELL | 盾咒 | 3 | 自己（Self）| ef_shieldspell | 武器 Shield；狀態 Shield | （本職業） |
| 2324 | LG_HESPERUSLIT | 黃昏星之光 | 5 | 敵人（Attack）| ef_hesperuslit | 武器 1hSpear, 2hSpear | （本職業） |
| 2325 | LG_INSPIRATION | 靈感 | 5 | 自己（Self）| 910 |  | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Sorcerer（4067）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2453 | SO_VACUUM_EXTREME | 極限空虛 | 5 | 地面（Ground）| 921 |  | （本職業） |
| 2451 | SO_STRIKING | 打擊強化 | 5 | 敵人＋隊友（Support）| 886 |  | （本職業） |
| 2444 | SO_ELECTRICWALK | 電流步 | 5 | 自己（Self）| 926 |  | （本職業） |
| 2462 | SO_EL_ANALYSIS | 元素分析 | 2 | 自己（Self）|  |  | （本職業） |
| 2450 | SO_CLOUD_KILL | 雲殺 | 5 | 地面（Ground）|  |  | （本職業） |
| 2452 | SO_WARMER | 加熱術 | 5 | 地面（Ground）| 929 |  | （本職業） |
| 2446 | SO_EARTHGRAVE | 大地墳場 | 5 | 地面（Ground）| ef_so_earthgrave, ef_so_earthgrave_hit |  | （本職業） |
| 2445 | SO_SPELLFIST | 魔力拳 | 10 | 自己（Self）|  |  | （本職業） |
| 2447 | SO_DIAMONDDUST | 鑽石星塵 | 5 | 地面（Ground）| 928, ef_so_diamonddust, ef_so_diamonddust_cast |  | （本職業） |
| 2454 | SO_VARETYR_SPEAR | 聖槍刺擊 | 10 | 敵人（Attack）| 930 |  | （本職業） |
| 2456 | SO_EL_CONTROL | 精靈控制 | 4 | 自己（Self）|  | 狀態 Elementalspirit | （本職業） |
| 2448 | SO_POISON_BUSTER | 劇毒猛擊 | 5 | 敵人（Attack）| ef_so_poison_buster |  | （本職業） |
| 2443 | SO_FIREWALK | 火焰步 | 5 | 自己（Self）| 920 |  | （本職業） |
| 2455 | SO_ARRULLO | 搖籃曲 | 5 | 地面（Ground）| 886, 441, 931 | 物品 715×1 | （本職業） |
| 2449 | SO_PSYCHIC_WAVE | 超自然波 | 5 | 地面（Ground）| 922, ef_so_psychic_wave, ef_so_psychic_wave_cast |  | （本職業） |
| 2458 | SO_SUMMON_AQUA | 召喚水精靈阿奎亞 | 3 | 自己（Self）|  | 物品 995×1 | （本職業） |
| 2459 | SO_SUMMON_VENTUS | 召喚風精靈梵圖斯 | 3 | 自己（Self）|  | 物品 996×1 | （本職業） |
| 2463 | SO_EL_SYMPATHY | 精靈交流 | 5 | 被動（Passive）|  |  | （本職業） |
| 2461 | SO_EL_ACTION | 精靈激發 | 1 | 敵人（Attack）| 934 | 狀態 Elementalspirit | （本職業） |
| 2457 | SO_SUMMON_AGNI | 召喚火元素 | 3 | 自己（Self）|  | 物品 994×1 | （本職業） |
| 2460 | SO_SUMMON_TERA | 召喚地精靈泰拉 | 3 | 自己（Self）|  | 物品 997×1 | （本職業） |
| 2466 | SO_WATER_INSIGNIA | 水之紋章 | 3 | 地面（Ground）|  | 物品 6361×3 | （本職業） |
| 2467 | SO_WIND_INSIGNIA | 風之紋章 | 3 | 地面（Ground）|  | 物品 6362×3 | （本職業） |
| 2464 | SO_EL_CURE | 精靈治癒 | 1 | 自己（Self）| ef_so_el_cure | 狀態 Elementalspirit | （本職業） |
| 2465 | SO_FIRE_INSIGNIA | 火之紋章 | 3 | 地面（Ground）|  | 物品 6360×3 | （本職業） |
| 2468 | SO_EARTH_INSIGNIA | 地之紋章 | 3 | 地面（Ground）|  | 物品 6363×3 | （本職業） |
| 5008 | SO_ELEMENTAL_SHIELD | 精靈結界 | 5 | 自己（Self）| 1046 | 物品 717×1；狀態 Elementalspirit2 | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Minstrel（4068）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2418 | WM_SEVERE_RAINSTORM | 大暴雨 | 5 | 地面（Ground）| 857, ef_wm_severe_rainstorm, ef_wm_severe_rainstorm_cast | 彈藥 Arrow；武器 Bow, Musical | （本職業） |
| 2414 | WM_REVERBERATION | 殘響 | 5 | 地面（陷阱）（Trap）| 856 | 彈藥 Arrow | （本職業） |
| 2412 | WM_LESSON | 課程 | 10 | 被動（Passive）|  |  | （本職業） |
| 2413 | WM_METALICSOUND | 重金屬音樂 | 10 | 敵人（Attack）| ef_metalicsound, ef_wm_metalicsound, ef_wm_metalicsound_hit |  | （本職業） |
| 2423 | WM_SIRCLEOFNATURE | 循環的大自然之音 | 5 | 自己（Self）| 861 | 武器 Musical | （本職業） |
| 2422 | WM_LULLABY_DEEPSLEEP | 沉睡搖籃曲 | 5 | 敵人（Attack）| 858 | 物品 11513×2；武器 Musical | （本職業） |
| 2419 | WM_POEMOFNETHERWORLD | 絕望之歌 | 5 | 地面（陷阱）（Trap）| 860 | 物品 11513×2；武器 Musical | （本職業） |
| 5007 | WM_FRIGG_SONG | 豐年頌 | 5 | 自己（Self）| ef_frigg_song | 物品 6144×1；武器 Musical | （本職業） |
| 2426 | WM_GREAT_ECHO | 巨大共鳴 | 5 | 地面（Ground）| ef_great_echo | 物品 11513×2；IsChorus | （本職業） |
| 2421 | WM_DEADHILLHERE | 死亡峽谷 | 5 | 敵人＋隊友（Support）| ef_valley_of_death | 物品 6144×1；武器 Musical | （本職業） |
| 2420 | WM_VOICEOFSIREN | 塞壬之音 | 5 | 自己（Self）| 879 | 武器 Musical | （本職業） |
| 2424 | WM_RANDOMIZESPELL | 不確定要素的語言 | 5 | 敵人（Attack）| 862 | 武器 Musical | （本職業） |
| 2383 | MI_HARMONIZE | 和聲演奏 | 5 | 敵人＋隊友（Support）| ef_harmonize | 武器 Musical | （本職業） |
| 2381 | MI_RUSH_WINDMILL | 朝風車突擊 | 5 | 自己（Self）| ef_rush_windmill | 武器 Musical | （本職業） |
| 2382 | MI_ECHOSONG | 回音之歌 | 5 | 自己（Self）| ef_echo_song | 武器 Musical | （本職業） |
| 2425 | WM_GLOOMYDAY | 羞怯一天的憂鬱 | 5 | 敵人＋隊友（Support）| 847 | 武器 Musical | （本職業） |
| 2428 | WM_DANCE_WITH_WUG | 與狼共舞 | 5 | 自己（Self）| 867, 866 | 物品 11513×1；武器 Musical；IsChorus | （本職業） |
| 2427 | WM_SONG_OF_MANA | 魔力之歌 | 5 | 自己（Self）| 865, 868 | 物品 11513×1；武器 Musical；IsChorus | （本職業） |
| 2431 | WM_LERADS_DEW | 雷拉多露水 | 5 | 自己（Self）| 871, 872 | 物品 11513×1；武器 Musical；IsChorus | （本職業） |
| 2430 | WM_SATURDAY_NIGHT_FEVER | 狂歡週末夜 | 5 | 自己（Self）| 871, 870 | 物品 11513×5；武器 Musical；IsChorus | （本職業） |
| 2432 | WM_MELODYOFSINK | 消沈旋律 | 5 | 自己（Self）| 873, 874 | 物品 11513×2；武器 Musical；IsChorus | （本職業） |
| 2433 | WM_BEYOND_OF_WARCRY | 戰嚎的彼端 | 5 | 自己（Self）| 875, 876 | 物品 11513×2；武器 Musical；IsChorus | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |
| 2429 | WM_SOUND_OF_DESTRUCTION | 毀滅之聲 | 5 | 自己（Self）| ef_sound_of_destruction, ef_wm_sound_of_destruction_cast | 物品 11513×10；武器 Musical；IsChorus | （本職業） |
| 2434 | WM_UNLIMITED_HUMMING_VOICE | 無限哼唱聲 | 5 | 自己（Self）| ef_wm_unlimited_humming_voice, 878 | 物品 11513×5；武器 Musical；IsChorus | （本職業） |

## Wanderer（4069）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2418 | WM_SEVERE_RAINSTORM | 大暴雨 | 5 | 地面（Ground）| 857, ef_wm_severe_rainstorm, ef_wm_severe_rainstorm_cast | 彈藥 Arrow；武器 Bow, Whip | Minstrel（4068） |
| 2414 | WM_REVERBERATION | 殘響 | 5 | 地面（陷阱）（Trap）| 856 | 彈藥 Arrow | Minstrel（4068） |
| 2412 | WM_LESSON | 課程 | 10 | 被動（Passive）|  |  | Minstrel（4068） |
| 2413 | WM_METALICSOUND | 重金屬音樂 | 10 | 敵人（Attack）| ef_metalicsound, ef_wm_metalicsound, ef_wm_metalicsound_hit |  | Minstrel（4068） |
| 2423 | WM_SIRCLEOFNATURE | 循環的大自然之音 | 5 | 自己（Self）| 861 | 武器 Whip | Minstrel（4068） |
| 2422 | WM_LULLABY_DEEPSLEEP | 沉睡搖籃曲 | 5 | 敵人（Attack）| 858 | 物品 11513×2；武器 Whip | Minstrel（4068） |
| 2419 | WM_POEMOFNETHERWORLD | 絕望之歌 | 5 | 地面（陷阱）（Trap）| 860 | 物品 11513×2；武器 Whip | Minstrel（4068） |
| 5007 | WM_FRIGG_SONG | 豐年頌 | 5 | 自己（Self）| ef_frigg_song | 物品 6144×1；武器 Whip | Minstrel（4068） |
| 2426 | WM_GREAT_ECHO | 巨大共鳴 | 5 | 地面（Ground）| ef_great_echo | 物品 11513×2；IsChorus | Minstrel（4068） |
| 2421 | WM_DEADHILLHERE | 死亡峽谷 | 5 | 敵人＋隊友（Support）| ef_valley_of_death | 物品 6144×1；武器 Whip | Minstrel（4068） |
| 2420 | WM_VOICEOFSIREN | 塞壬之音 | 5 | 自己（Self）| 879 | 武器 Whip | Minstrel（4068） |
| 2424 | WM_RANDOMIZESPELL | 不確定要素的語言 | 5 | 敵人（Attack）| 862 | 武器 Whip | Minstrel（4068） |
| 2350 | WA_SWING_DANCE | 搖擺舞 | 5 | 自己（Self）| ef_swing_dance | 武器 Whip | （本職業） |
| 2351 | WA_SYMPHONY_OF_LOVER | 戀人交響樂 | 5 | 自己（Self）| ef_symphony_of_lovers | 武器 Whip | （本職業） |
| 2352 | WA_MOONLIT_SERENADE | 月光小夜曲 | 5 | 自己（Self）| ef_moonlit_serenade | 武器 Whip | （本職業） |
| 2425 | WM_GLOOMYDAY | 羞怯一天的憂鬱 | 5 | 敵人＋隊友（Support）| 847 | 武器 Whip | Minstrel（4068） |
| 2428 | WM_DANCE_WITH_WUG | 與狼共舞 | 5 | 自己（Self）| 867, 866 | 物品 11513×1；武器 Whip；IsChorus | Minstrel（4068） |
| 2427 | WM_SONG_OF_MANA | 魔力之歌 | 5 | 自己（Self）| 865, 868 | 物品 11513×1；武器 Whip；IsChorus | Minstrel（4068） |
| 2431 | WM_LERADS_DEW | 雷拉多露水 | 5 | 自己（Self）| 871, 872 | 物品 11513×1；武器 Whip；IsChorus | Minstrel（4068） |
| 2430 | WM_SATURDAY_NIGHT_FEVER | 狂歡週末夜 | 5 | 自己（Self）| 871, 870 | 物品 11513×5；武器 Whip；IsChorus | Minstrel（4068） |
| 2432 | WM_MELODYOFSINK | 消沈旋律 | 5 | 自己（Self）| 873, 874 | 物品 11513×2；武器 Whip；IsChorus | Minstrel（4068） |
| 2433 | WM_BEYOND_OF_WARCRY | 戰嚎的彼端 | 5 | 自己（Self）| 875, 876 | 物品 11513×2；武器 Whip；IsChorus | Minstrel（4068） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |
| 2429 | WM_SOUND_OF_DESTRUCTION | 毀滅之聲 | 5 | 自己（Self）| ef_sound_of_destruction, ef_wm_sound_of_destruction_cast | 物品 11513×10；武器 Whip；IsChorus | Minstrel（4068） |
| 2434 | WM_UNLIMITED_HUMMING_VOICE | 無限哼唱聲 | 5 | 自己（Self）| ef_wm_unlimited_humming_voice, 878 | 物品 11513×5；武器 Whip；IsChorus | Minstrel（4068） |

## Sura（4070）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2341 | SR_POWERVELOCITY | 全氣注入 | 1 | 敵人＋隊友（Support）| ef_powervelocity | 氣彈 5；NoTargetSelf | （本職業） |
| 2518 | SR_RIDEINLIGHTNING | 雷光彈 | 5 | 地面（Ground）| ef_rideinlightning | 氣彈 2 | （本職業） |
| 2326 | SR_DRAGONCOMBO | 雙龍腳 | 10 | 敵人（Attack）| ef_dragoncombo |  | （本職業） |
| 2327 | SR_SKYNETBLOW | 天羅地網 | 5 | 自己（Self）| ef_skynetblow |  | （本職業） |
| 2334 | SR_CURSEDCIRCLE | 咒縛陣 | 5 | 自己（Self）| ef_cursedcircle |  | （本職業） |
| 2344 | SR_GENTLETOUCH_QUIET | 點穴-默 | 5 | 敵人（Attack）| 885, 886 |  | （本職業） |
| 2340 | SR_ASSIMILATEPOWER | 吸氣攻 | 1 | 自己（Self）| 886 |  | （本職業） |
| 2338 | SR_RAISINGDRAGON | 潛龍昇天 | 10 | 自己（Self）| ef_raisingdragon |  | （本職業） |
| 2329 | SR_FALLENEMPIRE | 大纏崩墜 | 10 | 敵人（Self）| ef_fallenempire, ef_sr_fallenempire, ef_sr_fallenempire_hit | 氣彈 1；NoTargetSelf | （本職業） |
| 2328 | SR_EARTHSHAKER | 地雷震 | 5 | 自己（Self）| 888 |  | （本職業） |
| 2337 | SR_WINDMILL | 旋風腿 | 1 | 自己（Self）| ef_windmill |  | （本職業） |
| 2345 | SR_GENTLETOUCH_CURE | 點穴-快 | 5 | 敵人＋隊友（Support）| 886 | 氣彈 1 | （本職業） |
| 2517 | SR_HOWLINGOFLION | 獅子吼 | 5 | 自己（Self）| ef_howlingoflion, ef_sr_howlingoflion, ef_sr_howlingoflion_cast, ef_sr_howlingoflion_hit | 氣彈 3 | （本職業） |
| 2330 | SR_TIGERCANNON | 虎砲 | 10 | 自己（Self）| ef_tigercannon, ef_sr_tigercannon | Status Explosionspirits；氣彈 2 | （本職業） |
| 2332 | SR_RAMPAGEBLASTER | 爆氣散彈 | 5 | 自己（Self）| ef_rampageblaster, ef_sr_rampageblaster | Status Explosionspirits；氣彈 3 | （本職業） |
| 2335 | SR_LIGHTNINGWALK | 閃電步 | 5 | 自己（Self）| ef_lightningwalk, ef_sr_lightningwalk |  | （本職業） |
| 2333 | SR_CRESCENTELBOW | 破碎柱 | 5 | 自己（Self）| ef_crescentelbow | 氣彈 2 | （本職業） |
| 2346 | SR_GENTLETOUCH_ENERGYGAIN | 點穴-球 | 5 | 自己（Self）| 886 |  | （本職業） |
| 5009 | SR_FLASHCOMBO | 閃光連擊 | 5 | 敵人（Attack）| 1043 | 氣彈 3 | （本職業） |
| 2336 | SR_KNUCKLEARROW | 修羅身彈 | 10 | 敵人（Attack）| ef_knucklearrow |  | （本職業） |
| 2348 | SR_GENTLETOUCH_REVITALIZE | 點穴-活 | 5 | 自己（Self）| 886 | 氣彈 1 | （本職業） |
| 2347 | SR_GENTLETOUCH_CHANGE | 點穴-反 | 5 | 自己（Self）| 886 | 氣彈 1 | （本職業） |
| 2343 | SR_GATEOFHELL | 羅剎破凰擊 | 10 | 敵人（Attack）| ef_gateofhell, ef_sr_gateofhell_cast | 氣彈 2 | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Genetic（4071）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2494 | GN_CHANGEMATERIAL | 素材變化 | 1 | 自己（Self）| ef_gn_changematerial |  | （本職業） |
| 2474 | GN_TRAINING_SWORD | 單手劍使用熟練度 | 5 | 被動（Passive）|  |  | （本職業） |
| 2497 | GN_S_PHARMACY | 專門配藥 | 10 | 自己（Self）| 911 |  | （本職業） |
| 2475 | GN_REMODELING_CART | 手推車改良 | 5 | 被動（Passive）|  |  | （本職業） |
| 2495 | GN_MIX_COOKING | 調配料理 | 2 | 自己（Self）| 911 |  | （本職業） |
| 2479 | GN_THORNS_TRAP | 荊棘陷阱 | 5 | 地面（陷阱）（Trap）| ef_thorntrap | 物品 6210×1 | （本職業） |
| 2480 | GN_BLOOD_SUCKER | 吸血植物 | 5 | 隊友（Support）| 216 | 物品 6211×5；PartyOnly | （本職業） |
| 2481 | GN_SPORE_EXPLOSION | 爆炸孢子 | 10 | 敵人（Attack）| 901 | 物品 6212×1 | （本職業） |
| 2476 | GN_CART_TORNADO | 手推車龍捲風 | 10 | 自己（Self）| ef_gn_cart_tornado | 狀態 Cart | （本職業） |
| 2482 | GN_WALLOFTHORN | 荊棘之壁 | 5 | 地面（Ground）| ef_gn_wallofthorn_cast | 物品 6210×1 | （本職業） |
| 2490 | GN_HELLS_PLANT | 地獄植物 | 5 | 自己（Self）| 919 | 物品 7137×1 | （本職業） |
| 2485 | GN_DEMONIC_FIRE | 惡魔火焰 | 5 | 地面（Ground）| 916 | 物品 7135×1 | （本職業） |
| 2477 | GN_CARTCANNON | 手推車加農砲 | 5 | 敵人（Attack）| ef_gn_cartcannon, ef_gn_cartcannon_cast | 彈藥 Cannonball；狀態 Cart | （本職業） |
| 2483 | GN_CRAZYWEED | 瘋狂野草 | 10 | 地面（Ground）| 915 | 物品 6210×1 | （本職業） |
| 2492 | GN_MANDRAGORA | 曼陀羅魔花的尖叫 | 5 | 自己（Self）| ef_gn_mandragora, ef_gn_mandragora_cast | 物品 6217×1 | （本職業） |
| 2486 | GN_FIRE_EXPANSION | 火焰擴散 | 5 | 地面（Ground）| 917 | 物品 7136×1 | （本職業） |
| 2478 | GN_CARTBOOST | 手推車加速 | 5 | 自己（Self）| ef_gn_cartboost | 狀態 Cart | （本職業） |
| 5003 | GN_ILLUSIONDOPING | 幻覺禁藥 | 5 | 敵人（Attack）| 1049 | 物品 970×1 | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Shadow Chaser（4072）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2285 | SC_REPRODUCE | 繁殖 | 10 | 自己（Self）| ef_sc_reproduce |  | （本職業） |
| 2287 | SC_SHADOWFORM | 魅影形態 | 5 | 敵人（Attack）| 826, 819 |  | （本職業） |
| 2284 | SC_FATALMENACE | 致命威脅 | 10 | 敵人（Attack）| ef_sc_fatalmenace, ef_sc_fatalmenace_cast |  | （本職業） |
| 2289 | SC_BODYPAINT | 人體彩繪 | 5 | 自己（Self）| 811 | 物品 6122×0, 6123×1 | （本職業） |
| 2288 | SC_TRIANGLESHOT | 三角射擊 | 10 | 敵人（Attack）| ef_arrow_projectile | 彈藥 Arrow；武器 Bow | （本職業） |
| 2299 | SC_MANHOLE | 人孔 | 3 | 地面（Ground）| 823, 822 | 物品 6122×0, 6123×1 | （本職業） |
| 2298 | SC_STRIPACCESSARY | 卸除配件 | 5 | 敵人（Attack）| 820 |  | （本職業） |
| 2286 | SC_AUTOSHADOWSPELL | 自動魅影念咒 | 10 | 自己（Self）| ef_sc_autoshadowspell |  | （本職業） |
| 2292 | SC_ENERVATION | 面具:無力 | 3 | 敵人（Attack）| 813 | 物品 6120×1, 6121×0 | （本職業） |
| 2293 | SC_GROOMY | 面具-憂鬱 | 3 | 敵人（Attack）| 814 | 物品 6120×1, 6121×0 | （本職業） |
| 2294 | SC_IGNORANCE | 面具-無知 | 3 | 敵人（Attack）| 815 | 物品 6120×1, 6121×0 | （本職業） |
| 2301 | SC_CHAOSPANIC | 混沌恐慌 | 3 | 地面（Ground）| 827 | 物品 6122×0, 6123×2 | （本職業） |
| 2300 | SC_DIMENSIONDOOR | 異次元之門 | 3 | 地面（Ground）| 825 | 物品 6122×0, 6123×1 | （本職業） |
| 2291 | SC_DEADLYINFECT | 致命感染 | 5 | 自己（Self）| 812 |  | （本職業） |
| 2295 | SC_LAZINESS | 面具:懶散 | 3 | 敵人（Attack）| 816 | 物品 6120×1, 6121×0 | （本職業） |
| 2297 | SC_WEAKNESS | 面具-衰弱 | 3 | 敵人（Attack）| 818 | 物品 6120×1, 6121×0 | （本職業） |
| 5010 | SC_ESCAPE | 緊急脫身 | 5 | 自己（Self）| 1081 | 物品 7940×1 | （本職業） |
| 2304 | SC_FEINTBOMB | 虛擊炸彈 | 10 | 自己（Self）|  | 物品 6122×0, 6123×1 | （本職業） |
| 2303 | SC_BLOODYLUST | 血腥欲望 | 3 | 地面（Ground）| 829 | 物品 6122×0, 6123×2 | （本職業） |
| 2296 | SC_UNLUCKY | 面具-不幸 | 3 | 敵人（Attack）| 817 | 物品 6120×1, 6121×0 | （本職業） |
| 2290 | SC_INVISIBILITY | 透明術 | 5 | 自己（Self）|  |  | （本職業） |
| 2302 | SC_MAELSTROM | 漩渦 | 3 | 地面（Ground）| 828 | 物品 6122×0, 6123×2 | （本職業） |
| 5014 | ALL_FULL_THROTTLE | 烈火戰車 | 5 | 自己（Self）| 1042 |  | Rune Knight（4054） |

## Super Novice（4190）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 259 | MO_IRONHAND | 鐵沙掌 | 10 | 被動（Passive）|  |  | Monk（15） |
| 248 | CR_TRUST | 信任 | 10 | 被動（Passive）|  |  | Crusader（14） |
| 253 | CR_HOLYCROSS | 聖十字攻擊 | 10 | 敵人（Attack）| 245 |  | Crusader（14） |
| 66 | PR_IMPOSITIO | 神威祈福 | 5 | 自己（Self）| 84 |  | Priest（8） |
| 213 | RG_TUNNELDRIVE | 潛遁 | 5 | 被動（Passive）|  |  | Rogue（17） |
| 210 | RG_SNATCHER | 強奪 | 10 | 被動（Passive）|  |  | Rogue（17） |
| 138 | AS_ENCHANTPOISON | 塗毒 | 10 | 隊友（Support）| 20 | PartyOnly | Assassin（12） |
| 261 | MO_CALLSPIRITS | 蓄氣 | 5 | 自己（Self）|  |  | Monk（15） |
| 249 | CR_AUTOGUARD | 自動防禦 | 10 | 自己（Self）| 336 | 武器 Shield；狀態 Shield | Crusader（14） |
| 70 | PR_SANCTUARY | 光耀之堂 | 10 | 地面（Ground）| 83, 319 | 物品 717×1 | Priest（8） |
| 72 | PR_STRECOVERY | 痊癒術 | 1 | 敵人＋隊友（Support）| 78 |  | Priest（8） |
| 212 | RG_BACKSTAP | 背刺 | 10 | 敵人（Attack）| 275 |  | Rogue（17） |
| 211 | RG_STEALCOIN | 偷錢 | 10 | 敵人（Attack）| 268, 274 |  | Rogue（17） |
| 139 | AS_POISONREACT | 毒性反彈 | 10 | 自己（Self）| 126, 127 |  | Assassin（12） |
| 262 | MO_ABSORBSPIRITS | 吸氣 | 1 | 敵人＋隊友（Support）| 253 |  | Monk（15） |
| 250 | CR_SHIELDCHARGE | 盾擊 | 5 | 敵人（Attack）| 246 | 武器 Shield；狀態 Shield | Crusader（14） |
| 75 | PR_GLORIA | 幸運之頌歌 | 5 | 自己（Self）| 75 |  | Priest（8） |
| 68 | PR_ASPERSIO | 撒水祈福 | 5 | 敵人＋隊友（Support）| 86 | 物品 523×1 | Priest（8） |
| 214 | RG_RAID | 潛擊 | 5 | 自己（Self）| 276 | Status Hiding | Rogue（17） |
| 365 | HW_MAGICCRASHER | 魔擊術 | 1 | 敵人（Attack）| 380 |  | High Wizard（4010） |
| 140 | AS_VENOMDUST | 病毒散撥 | 10 | 地面（Ground）| 124, 171 | 物品 716×1 | Assassin（12） |
| 270 | MO_EXPLOSIONSPIRITS | 爆氣 | 5 | 自己（Self）| 261, quake, 12 | 氣彈 5 | Monk（15） |
| 251 | CR_SHIELDBOOMERANG | 迴旋盾擊 | 5 | 敵人（Attack）| 249, ef_shield_projectile | 武器 Shield；狀態 Shield | Crusader（14） |
| 74 | PR_MAGNIFICAT | 聖母之頌歌 | 5 | 自己（Self）| 76 |  | Priest（8） |
| 141 | AS_SPLASHER | 毒性感染 | 10 | 敵人（Attack）| 129 |  | Assassin（12） |
| 401 | CH_SOULCOLLECT | 狂蓄氣 | 1 | 自己（Self）| 402, 12 |  | Champion（4016） |
| 86 | WZ_WATERBALL | 水球術 | 5 | 敵人（Attack）| 117, 116 | 狀態 Water | Wizard（9） |
| 84 | WZ_JUPITEL | 雷鳴術 | 10 | 敵人（Attack）| 93, 94 |  | Wizard（9） |
| 90 | WZ_EARTHSPIKE | 地震術 | 5 | 敵人（Attack）| 79, 147 |  | Wizard（9） |
| 81 | WZ_SIGHTRASHER | 火之獵殺 | 10 | 自己（Self）| 62, 49 | Status Sight | Wizard（9） |
| 115 | HT_SKIDTRAP | 滑動陷阱 | 5 | 地面（陷阱）（Trap）| 69 | 物品 1065×1 | Hunter（11） |
| 226 | AM_AXEMASTERY | 斧頭使用熟練度 | 10 | 被動（Passive）|  |  | Alchemist（18） |
| 87 | WZ_ICEWALL | 冰刃之牆 | 10 | 地面（Ground）| 74 |  | Wizard（9） |
| 85 | WZ_VERMILION | 怒雷強擊 | 10 | 地面（Ground）| 90, 52 |  | Wizard（9） |
| 91 | WZ_HEAVENDRIVE | 崩裂術 | 5 | 地面（Ground）| 142, 147 |  | Wizard（9） |
| 80 | WZ_FIREPILLAR | 火柱攻擊 | 10 | 地面（Ground）| 96, 97, 138 | 物品 717×1 | Wizard（9） |
| 116 | HT_LANDMINE | 地雷陷阱 | 5 | 地面（陷阱）（Trap）| ef_ht_landmine | 物品 1065×1 | Hunter（11） |
| 105 | BS_HILTBINDING | 武器保有 | 1 | 被動（Passive）|  |  | Blacksmith（10） |
| 88 | WZ_FROSTNOVA | 霜凍之術 | 10 | 自己（Self）| 28, 51 |  | Wizard（9） |
| 89 | WZ_STORMGUST | 暴風雪 | 10 | 地面（Ground）| 89, 51 |  | Wizard（9） |
| 92 | WZ_QUAGMIRE | 泥沼地 | 5 | 地面（Ground）| 95 |  | Wizard（9） |
| 83 | WZ_METEOR | 隕石術 | 10 | 地面（Ground）| 92, 49 |  | Wizard（9） |
| 126 | HT_BEASTBANE | 動物殺手 | 10 | 被動（Passive）|  |  | Hunter（11） |
| 107 | BS_WEAPONRESEARCH | 武器研究 | 10 | 被動（Passive）|  |  | Blacksmith（10） |
| 93 | WZ_ESTIMATION | 怪物情報 | 1 | 敵人（Attack）|  |  | Wizard（9） |
| 108 | BS_REPAIRWEAPON | 武器修理 | 1 | 敵人＋隊友（Support）| 101 |  | Blacksmith（10） |
| 5075 | NV_BREAKTHROUGH | 超越極限 | 5 | 被動（Passive）|  |  | （本職業） |
| 5076 | NV_HELPANGEL | 救援天使! | 1 | 自己（Self）| ef_nv_helpangel |  | （本職業） |
| 5077 | NV_TRANSCENDENCE | 心靈超越 | 5 | 被動（Passive）|  |  | （本職業） |

## Kagerou（4211）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 3001 | KO_YAMIKUMO | 暗雲 | 1 | 自己（Self）|  |  | （本職業） |
| 3012 | KO_ZANZOU | 幻術 – 殘影 | 5 | 自己（Self）|  |  | （本職業） |
| 3021 | KO_GENWAKU | 幻術–迷惑 | 5 | 敵人＋隊友（Support）|  |  | （本職業） |
| 3013 | KO_KYOUGAKU | 幻術 – 驚恐 | 5 | 敵人（Attack）|  |  | （本職業） |
| 3014 | KO_JYUSATSU | 幻術 – 咒死 | 5 | 敵人（Attack）|  |  | （本職業） |
| 3004 | KO_JYUMONJIKIRI | 幽冥十字斬 | 10 | 敵人（Attack）| ef_ko_jyumonjikiri |  | （本職業） |
| 3023 | KG_KAGEHUMI | 踏影 | 5 | 自己（Self）| 991 |  | （本職業） |
| 3015 | KO_KAHU_ENTEN | 火符:炎天 | 1 | 自己（Self）|  | 物品 6512×1 | （本職業） |
| 3016 | KO_HYOUHU_HUBUKI | 冰符:吹雪 | 1 | 自己（Self）|  | 物品 6513×1 | （本職業） |
| 3017 | KO_KAZEHU_SEIRAN | 風符:青嵐 | 1 | 自己（Self）|  | 物品 6514×1 | （本職業） |
| 3018 | KO_DOHU_KOUKAI | 地符:剛塊 | 1 | 自己（Self）|  | 物品 6515×1 | （本職業） |
| 3005 | KO_SETSUDAN | 靈魂阻隔 | 5 | 敵人（Attack）| ef_ko_setsudan |  | （本職業） |
| 3024 | KG_KYOMU | 虛無飄妙之影 | 5 | 敵人（Attack）|  | 物品 7524×1 | （本職業） |
| 3019 | KO_KAIHOU | 法術–釋放 | 1 | 敵人（Attack）| 1008, 989 |  | （本職業） |
| 3006 | KO_BAKURETSU | 炸彈飛刀 | 5 | 敵人（Attack）| 990, 983 | 物品 13294×1 | （本職業） |
| 3025 | KG_KAGEMUSYA | 影子武士 | 5 | 敵人＋隊友（Support）|  | 物品 7524×1 | （本職業） |
| 3020 | KO_ZENKAI | 法術–施展 | 1 | 地面（Ground）|  |  | （本職業） |
| 3022 | KO_IZAYOI | 十六夜 | 5 | 自己（Self）|  |  | （本職業） |
| 3011 | KO_MEIKYOUSISUI | 明鏡止水 | 5 | 自己（Self）|  |  | （本職業） |
| 3007 | KO_HAPPOKUNAI | 八方飛刀 | 5 | 自己（Self）| 981, 986 | 彈藥 Kunai | （本職業） |
| 3010 | KO_MAKIBISHI | 投擲三角釘 | 5 | 地面（陷阱）（Trap）|  | 物品 6493×7 | （本職業） |
| 3002 | KO_RIGHT | 右手修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 3003 | KO_LEFT | 左手修練 | 5 | 被動（Passive）|  |  | （本職業） |
| 3009 | KO_HUUMARANKA | 風魔飛鏢之飛舞 | 10 | 敵人（Attack）| 984, 1000, 1002 | 武器 Huuma | （本職業） |
| 3008 | KO_MUCHANAGE | 投擲魔幣 | 10 | 地面（Ground）|  |  | （本職業） |

## Oboro（4212）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 3001 | KO_YAMIKUMO | 暗雲 | 1 | 自己（Self）|  |  | Kagerou（4211） |
| 3012 | KO_ZANZOU | 幻術 – 殘影 | 5 | 自己（Self）|  |  | Kagerou（4211） |
| 3021 | KO_GENWAKU | 幻術–迷惑 | 5 | 敵人＋隊友（Support）|  |  | Kagerou（4211） |
| 3013 | KO_KYOUGAKU | 幻術 – 驚恐 | 5 | 敵人（Attack）|  |  | Kagerou（4211） |
| 3014 | KO_JYUSATSU | 幻術 – 咒死 | 5 | 敵人（Attack）|  |  | Kagerou（4211） |
| 3004 | KO_JYUMONJIKIRI | 幽冥十字斬 | 10 | 敵人（Attack）| ef_ko_jyumonjikiri |  | Kagerou（4211） |
| 3026 | OB_ZANGETSU | 變形的上弦月 | 5 | 敵人＋隊友（Support）|  |  | （本職業） |
| 3015 | KO_KAHU_ENTEN | 火符:炎天 | 1 | 自己（Self）|  | 物品 6512×1 | Kagerou（4211） |
| 3016 | KO_HYOUHU_HUBUKI | 冰符:吹雪 | 1 | 自己（Self）|  | 物品 6513×1 | Kagerou（4211） |
| 3017 | KO_KAZEHU_SEIRAN | 風符:青嵐 | 1 | 自己（Self）|  | 物品 6514×1 | Kagerou（4211） |
| 3018 | KO_DOHU_KOUKAI | 地符:剛塊 | 1 | 自己（Self）|  | 物品 6515×1 | Kagerou（4211） |
| 3005 | KO_SETSUDAN | 靈魂阻隔 | 5 | 敵人（Attack）| ef_ko_setsudan |  | Kagerou（4211） |
| 3029 | OB_AKAITSUKI | 不祥的紅月 | 5 | 敵人（Attack）|  |  | （本職業） |
| 3019 | KO_KAIHOU | 法術–釋放 | 1 | 敵人（Attack）| 1008, 989 |  | Kagerou（4211） |
| 3006 | KO_BAKURETSU | 炸彈飛刀 | 5 | 敵人（Attack）| 990, 983 | 物品 13294×1 | Kagerou（4211） |
| 3027 | OB_OBOROGENSOU | 陰月的幻影 | 5 | 敵人＋隊友（Support）|  |  | （本職業） |
| 3020 | KO_ZENKAI | 法術–施展 | 1 | 地面（Ground）|  |  | Kagerou（4211） |
| 3022 | KO_IZAYOI | 十六夜 | 5 | 自己（Self）|  |  | Kagerou（4211） |
| 3011 | KO_MEIKYOUSISUI | 明鏡止水 | 5 | 自己（Self）|  |  | Kagerou（4211） |
| 3007 | KO_HAPPOKUNAI | 八方飛刀 | 5 | 自己（Self）| 981, 986 | 彈藥 Kunai | Kagerou（4211） |
| 3010 | KO_MAKIBISHI | 投擲三角釘 | 5 | 地面（陷阱）（Trap）|  | 物品 6493×7 | Kagerou（4211） |
| 3002 | KO_RIGHT | 右手修練 | 5 | 被動（Passive）|  |  | Kagerou（4211） |
| 3003 | KO_LEFT | 左手修練 | 5 | 被動（Passive）|  |  | Kagerou（4211） |
| 3009 | KO_HUUMARANKA | 風魔飛鏢之飛舞 | 10 | 敵人（Attack）| 984, 1000, 1002 | 武器 Huuma | Kagerou（4211） |
| 3008 | KO_MUCHANAGE | 投擲魔幣 | 10 | 地面（Ground）|  |  | Kagerou（4211） |

## Rebellion（4215）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2552 | RL_RICHS_COIN | 富翁的財貨 | 1 | 自己（Self）|  |  | （本職業） |
| 2556 | RL_FLICKER | 閃爍信號 | 1 | 自己（Self）| 153 | 氣彈 1 | （本職業） |
| 2557 | RL_S_STORM | 粉碎風暴 | 5 | 敵人（Attack）| ef_s_storm | 彈藥 Bullet；武器 Shotgun | （本職業） |
| 2553 | RL_MASS_SPIRAL | 絕對貫穿 | 5 | 敵人（Attack）| 1063 | 物品 7663×1；彈藥 Bullet；武器 Rifle | （本職業） |
| 2564 | RL_FALLEN_ANGEL | 墮落天使 | 1 | 地面（Ground）| ef_rl_fallen_angel | 武器 Revolver；氣彈 1 | （本職業） |
| 2562 | RL_H_MINE | 破壞怒吼 | 5 | 敵人（Attack）| ef_rl_h_mine | 物品 7664×1；武器 Grenade | （本職業） |
| 2567 | RL_FIRE_RAIN | 火焰暴雨 | 5 | 地面（Ground）| ef_rl_fire_rain | 彈藥 Bullet；武器 Gatling | （本職業） |
| 2563 | RL_P_ALTER | 白金祭壇 | 5 | 自己（Self）| ef_rl_p_alter | 彈藥 Bullet；氣彈 -1 | （本職業） |
| 2555 | RL_B_TRAP | 暗黑地獄 | 5 | 地面（Ground）|  | 物品 7940×1；武器 Revolver, Rifle, Gatling, Shotgun, Grenade；氣彈 1 | （本職業） |
| 2554 | RL_BANISHING_BUSTER | 強制驅逐 | 10 | 敵人（Attack）|  | 彈藥 Bullet；武器 Shotgun | （本職業） |
| 2569 | RL_AM_BLAST | 毀滅重擊 | 5 | 敵人（Attack）|  | 武器 Rifle | （本職業） |
| 2561 | RL_FIREDANCE | 殺戮暗舞 | 10 | 自己（Self）| ef_rl_firedance | 彈藥 Bullet；武器 Revolver | （本職業） |
| 2566 | RL_D_TAIL | 魔獸擺尾 | 10 | 敵人（Attack）| ef_rl_d_tail | 物品 7665×1；武器 Grenade | （本職業） |
| 2565 | RL_R_TRIP | 圓桌舞蹈 | 10 | 自己（Self）| 637 | 彈藥 Bullet；武器 Gatling | （本職業） |
| 2568 | RL_HEAT_BARREL | 加速子彈 | 5 | 自己（Self）| ef_rl_heat_barrel | 氣彈 -1 | （本職業） |
| 2570 | RL_SLUGSHOT | 根源破壞 | 5 | 敵人（Attack）| ef_rl_slugshot | 物品 25187×1；武器 Shotgun | （本職業） |
| 2571 | RL_HAMMER_OF_GOD | 天神憤怒 | 10 | 敵人（Attack）| 1062 | 武器 Rifle；氣彈 -1 | （本職業） |
| 2560 | RL_C_MARKER | 血色烙印 | 1 | 敵人（Attack）| ef_c_marker1 | 武器 Revolver, Rifle, Gatling, Shotgun, Grenade；氣彈 1 | （本職業） |
| 2559 | RL_QD_SHOT | 瞬速子彈 | 1 | 自己（Self）|  | 彈藥 Bullet, Shell, Grenade；武器 Revolver, Rifle, Gatling, Shotgun, Grenade；Status Qd_Shot_Ready | （本職業） |
| 2558 | RL_E_CHAIN | 無限連鎖 | 10 | 自己（Self）| ef_rl_e_chain | 武器 Revolver, Rifle, Gatling, Shotgun, Grenade；氣彈 1 | （本職業） |

## Summoner（4218）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5018 | SU_BASIC_SKILL | 新基本技能 | 1 | 被動（Passive）|  |  | （本職業） |
| 5019 | SU_BITE | 狠咬 | 1 | 敵人（Attack）| ef_su_bite |  | （本職業） |
| 5020 | SU_HIDE | 躲藏 | 1 | 自己（Self）|  |  | （本職業） |
| 5021 | SU_SCRATCH | 抓傷 | 3 | 敵人（Attack）| ef_su_scratch |  | （本職業） |
| 5022 | SU_STOOP | 俯身 | 1 | 自己（Self）|  |  | （本職業） |
| 5023 | SU_LOPE | 跳躍 | 3 | 地面（Ground）| 446, 411 |  | （本職業） |
| 5024 | SU_SPRITEMABLE | 靈魂魔珠 | 1 | 被動（Passive）|  |  | （本職業） |
| 5041 | SU_FRESHSHRIMP | 活蝦 | 5 | 敵人＋隊友（Support）| ef_su_freshshrimp |  | （本職業） |
| 5026 | SU_SV_STEMSPEAR | 獼猴桃梗槍 | 5 | 敵人（Attack）| ef_su_sv_stemspear |  | （本職業） |
| 5033 | SU_PICKYPECK | 小雞啄擊 | 5 | 敵人（Attack）| ef_su_pickypeck |  | （本職業） |
| 5044 | SU_SOULATTACK | 靈魂攻擊 | 1 | 被動（Passive）|  |  | （本職業） |
| 5040 | SU_BUNCHOFSHRIMP | 蝦群 | 5 | 自己（Self）| ef_su_bunchofshrimp | 物品 567×1 | （本職業） |
| 5029 | SU_SV_ROOTTWIST | 獼猴桃根莖纏繞 | 5 | 敵人（Attack）|  |  | （本職業） |
| 5035 | SU_ARCLOUSEDASH | 捲甲蟲暴衝 | 5 | 敵人＋隊友（Support）| ef_su_arclousedash |  | （本職業） |
| 5038 | SU_TUNABELLY | 鮪魚肚肉 | 5 | 敵人＋隊友（Support）| ef_su_tunabelly |  | （本職業） |
| 5028 | SU_CN_METEOR | 貓薄荷隕石 | 5 | 地面（Ground）| 1106 |  | （本職業） |
| 5032 | SU_SCAROFTAROU | 白鼠創傷 | 5 | 敵人（Attack）| ef_su_scaroftarou |  | （本職業） |
| 5039 | SU_TUNAPARTY | 鮪魚派對 | 5 | 敵人＋隊友（Support）|  |  | （本職業） |
| 5027 | SU_CN_POWDERING | 貓薄荷灑粉 | 5 | 敵人（Attack）|  | 物品 11602×1 | （本職業） |
| 5036 | SU_LUNATICCARROTBEAT | 瘋兔胡蘿蔔重擊 | 5 | 敵人（Attack）|  |  | （本職業） |
| 5037 | SU_POWEROFSEA | 海洋力量 | 1 | 被動（Passive）|  |  | （本職業） |
| 5025 | SU_POWEROFLAND | 大地力量 | 1 | 被動（Passive）|  |  | （本職業） |
| 5031 | SU_POWEROFLIFE | 生命力量 | 1 | 被動（Passive）|  |  | （本職業） |
| 5049 | SU_GROOMING | 舔毛 | 5 | 自己（Self）| ef_su_grooming |  | （本職業） |
| 5055 | SU_CHATTERING | 喵喵不休 | 5 | 自己（Self）| ef_su_chattering |  | （本職業） |
| 5047 | SU_HISS | 嘶嘶聲 | 5 | 自己（Self）| ef_su_hiss |  | （本職業） |
| 5050 | SU_PURRING | 咕嚕咕嚕 | 5 | 自己（Self）| 1123 |  | （本職業） |
| 5053 | SU_MEOWMEOW | 喵喵 | 5 | 自己（Self）|  |  | （本職業） |
| 5045 | SU_POWEROFFLOCK | 喵喵威武 | 5 | 自己（Self）| ef_su_powerofflock |  | （本職業） |
| 5051 | SU_SHRIMPARTY | 美味活蝦派對 | 5 | 自己（Self）|  |  | （本職業） |
| 5048 | SU_NYANGGRASS | 喵喵草 | 5 | 地面（Ground）| ef_su_nyanggrass |  | （本職業） |
| 5046 | SU_SVG_SPIRIT | 野豬之魂 | 5 | 敵人（Attack）| ef_su_svg_spirit |  | （本職業） |
| 5056 | SU_SPIRITOFSEA | 海洋之魂 | 1 | 被動（Passive）|  |  | （本職業） |
| 5054 | SU_SPIRITOFLAND | 大地之魂 | 1 | 被動（Passive）|  |  | （本職業） |
| 5052 | SU_SPIRITOFLIFE | 生命之魂 | 1 | 被動（Passive）|  |  | （本職業） |

## Star Emperor（4239）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2588 | SJ_DOCUMENT | 太陽和月亮和星星的紀錄 | 3 | 自己（Self）| ef_sj_document |  | （本職業） |
| 2589 | SJ_PURIFY | 太陽和月亮和星星的淨化 | 1 | 被動（Passive）|  |  | （本職業） |
| 2591 | SJ_SUNSTANCE | 太陽英姿 | 3 | 自己（Self）|  |  | （本職業） |
| 2575 | SJ_LUNARSTANCE | 月亮英姿 | 3 | 自己（Self）|  |  | （本職業） |
| 2578 | SJ_STARSTANCE | 星星英姿 | 3 | 自己（Self）|  |  | （本職業） |
| 2583 | SJ_UNIVERSESTANCE | 宇宙英姿 | 3 | 自己（Self）|  |  | （本職業） |
| 2593 | SJ_PROMINENCEKICK | 紅焰腳 | 7 | 敵人（Attack）| ef_sj_prominencekick | 狀態 Sunstance | （本職業） |
| 2579 | SJ_NEWMOONKICK | 朔月腳 | 7 | 自己（Self）| ef_sj_newmoonkick | 狀態 Moonstance | （本職業） |
| 2580 | SJ_FLASHKICK | 閃光腳 | 7 | 敵人（Attack）| ef_sj_flashkick | 狀態 Starstance | （本職業） |
| 2582 | SJ_NOVAEXPLOSING | 新星爆炸 | 5 | 敵人（Attack）| 1202 | 狀態 Universestance | （本職業） |
| 2585 | SJ_GRAVITYCONTROL | 重力調整 | 1 | 敵人（Attack）|  | 狀態 Universestance | （本職業） |
| 2592 | SJ_SOLARBURST | 太陽爆炸 | 10 | 自己（Self）| ef_sj_solarburst | 狀態 Sunstance | （本職業） |
| 2576 | SJ_FULLMOONKICK | 滿月腳 | 10 | 自己（Self）| ef_sj_fullmoonkick | 狀態 Moonstance | （本職業） |
| 2584 | SJ_FALLINGSTAR | 流星殞落 | 10 | 自己（Self）| ef_sj_fallingstar | 狀態 Starstance | （本職業） |
| 2581 | SJ_STAREMPEROR | 拳皇降臨 | 5 | 自己（Self）| 446, 1203 | 狀態 Universestance | （本職業） |
| 2590 | SJ_LIGHTOFSUN | 太陽光輝 | 5 | 自己（Self）| 1197 | 狀態 Sunstance | （本職業） |
| 2574 | SJ_LIGHTOFMOON | 月亮光輝 | 5 | 自己（Self）| 1198 | 狀態 Moonstance | （本職業） |
| 2577 | SJ_LIGHTOFSTAR | 星星光輝 | 5 | 自己（Self）| 1199 | 狀態 Starstance | （本職業） |
| 2587 | SJ_BOOKOFCREATINGSTAR | 創星之書 | 5 | 地面（Ground）|  | 狀態 Universestance | （本職業） |
| 2586 | SJ_BOOKOFDIMENSION | 次元之書 | 5 | 自己（Self）| 1231 | 狀態 Universestance | （本職業） |

## Soul Reaper（4240）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 2609 | SP_SOULCOLLECT | 靈魂蓄積 | 5 | 自己（Self）|  |  | （本職業） |
| 2607 | SP_SOULREAPER | 靈魂收割 | 5 | 自己（Self）| 1234 | 氣彈 2 | （本職業） |
| 2601 | SP_SOULCURSE | 邪惡靈魂詛咒 | 5 | 敵人（Attack）| ef_sp_soulcurse | 氣彈 3 | （本職業） |
| 2611 | SP_SOULENERGY | 靈魂能量研究 | 5 | 被動（Passive）|  |  | （本職業） |
| 2612 | SP_KAUTE | 凱渥特 | 5 | 敵人＋隊友（Support）| 1208, 1207 | 氣彈 5 | （本職業） |
| 2603 | SP_SHA | 艾斯哈 | 5 | 敵人（Attack）|  | 氣彈 1 | （本職業） |
| 2600 | SP_CURSEEXPLOSION | 邪靈爆炸 | 10 | 敵人（Attack）| 180, 1233 |  | （本職業） |
| 2605 | SP_SOULUNITY | 靈魂集結 | 7 | 自己（Self）| 1210 | 氣彈 10 | （本職業） |
| 2608 | SP_SOULREVOLVE | 靈魂循環 | 3 | 隊友（Support）| ef_sp_soulrevolve | PartyOnly | （本職業） |
| 2602 | SP_SPA | 艾斯帕 | 10 | 敵人（Attack）| 180 |  | （本職業） |
| 2597 | SP_SOULSHADOW | 影子靈魂 | 5 | 敵人＋隊友（Support）| 503, 1235, 424 | 氣彈 1 | （本職業） |
| 2599 | SP_SOULFAIRY | 精靈靈魂 | 5 | 敵人＋隊友（Support）| 503, 1236, 424 | 氣彈 1 | （本職業） |
| 2598 | SP_SOULFALCON | 隼鷹靈魂 | 5 | 敵人＋隊友（Support）| 503, 1237, 424 | 氣彈 1 | （本職業） |
| 2596 | SP_SOULGOLEM | 巨人靈魂 | 5 | 敵人＋隊友（Support）| ef_sp_soulgolem | 氣彈 1 | （本職業） |
| 2604 | SP_SWHOO | 艾斯核 | 10 | 敵人（Attack）| 425, 417, 431, 1206 | 氣彈 1 | （本職業） |
| 2606 | SP_SOULDIVISION | 靈魂分裂 | 5 | 敵人（Attack）|  | 氣彈 1 | （本職業） |
| 2610 | SP_SOULEXPLOSION | 靈魂引爆 | 5 | 敵人（Attack）| 1242 | 氣彈 10 | （本職業） |

## Dragon Knight（4252）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5201 | DK_SERVANTWEAPON | 死侍武器 | 5 | 自己（Self）| ef_dk_servantweapon, ef_dk_servantweapon_cast, ef_dk_servantweapon_hit |  | （本職業） |
| 5207 | DK_TWOHANDDEF | 雙向防禦 | 10 | 被動（Passive）|  |  | （本職業） |
| 5206 | DK_CHARGINGPIERCE | 蓄力刺擊 | 10 | 自己（Self）| ef_dk_chargingpierce_cast, ef_dk_chargingpierce_hit | 武器 2hSword, 1hSpear, 2hSpear | （本職業） |
| 5203 | DK_SERVANT_W_SIGN | 死侍武器-標記 | 5 | 敵人（Attack）| ef_dk_servant_w_sign | 氣彈 1 | （本職業） |
| 5208 | DK_HACKANDSLASHER | 橫揮斬 | 10 | 敵人（Attack）| ef_dk_hackandslasher, ef_dk_hackandslasher_hit | 武器 2hSword, 2hSpear | （本職業） |
| 6001 | DK_DRAGONIC_BREATH | 天龍氣息 | 10 | 敵人（Attack）| ef_dk_dragonic_breath, ef_dk_dragonic_breath_hit, 12 | 狀態 Ridingdragon | （本職業） |
| 5204 | DK_SERVANT_W_PHANTOM | 死侍武器-瞬幻 | 5 | 敵人（Attack）| ef_dk_servant_w_phantom | 氣彈 5 | （本職業） |
| 5213 | DK_STORMSLASH | 風暴斬擊 | 5 | 敵人（Attack）| ef_dk_stormslash_hit | 武器 2hSword, 2hAxe | （本職業） |
| 6502 | DK_DRAGONIC_PIERCE | 神龍貫刺 | 5 | 敵人（Attack）| ef_dk_dragonic_pierce, ef_dk_dragonic_pierce_cast, ef_dk_dragonic_pierce_hit | 武器 2hSpear | （本職業） |
| 5211 | DK_MADNESS_CRUSHER | 狂暴粉碎 | 5 | 敵人（Attack）| ef_dk_madness_crusher | 武器 2hSword, 2hSpear | （本職業） |
| 5205 | DK_SERVANT_W_DEMOL | 死侍武器-破滅 | 5 | 自己（Self）| ef_dk_servant_w_demol_hit | 氣彈 5 | （本職業） |
| 5212 | DK_VIGOR | 活力之源 | 10 | 自己（Self）| ef_dk_vigor, ef_dk_vigor_cast |  | （本職業） |
| 5210 | DK_DRAGONIC_AURA | 天龍光環 | 10 | 敵人（Attack）| ef_dk_dragonic_aura |  | （本職業） |

## Meister（4253）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5300 | MT_TWOAXEDEF | 雙手斧防禦 | 10 | 被動（Passive）|  |  | （本職業） |
| 5297 | MT_M_MACHINE | 製造裝置 | 5 | 自己（Self）| 101 | 物品 1000352×0 | （本職業） |
| 5295 | MT_AXE_STOMP | 戰斧踏滅 | 5 | 自己（Self）| ef_mt_axe_stomp, ef_mt_axe_stomp_hit | 武器 1hAxe, 2hAxe | （本職業） |
| 5298 | MT_A_MACHINE | 啟動攻擊裝置 | 5 | 敵人（Attack）| ef_mt_a_machine, ef_mt_a_machine_cast, ef_mt_a_machine_hit | 物品 1000289×1 | （本職業） |
| 5299 | MT_D_MACHINE | 啟動防禦裝置( | 5 | 隊友（Support）| ef_mt_d_machine, ef_mt_d_machine_cast | 物品 1000289×1；PartyOnly | （本職業） |
| 5301 | MT_ABR_M | ABR精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 6002 | MT_SPARK_BLASTER | 閃光衝擊波 | 10 | 敵人（Attack）| ef_mt_spark_blaster, 1938 | 狀態 Mado | （本職業） |
| 6004 | MT_MIGHTY_SMASH | 強力粉碎 | 10 | 自己（Self）| ef_mt_mighty_smash | 武器 1hAxe, 2hAxe | （本職業） |
| 5296 | MT_RUSH_QUAKE | 衝擊撼動 | 10 | 敵人（Attack）| ef_mt_rush_quake, ef_mt_rush_quake_hit |  | （本職業） |
| 5302 | MT_SUMMON_ABR_BATTLE_WARIOR | ABR-決戰勇士 | 4 | 自己（Self）| ef_mt_summon_abr_battle_warior | 物品 1000290×1 | （本職業） |
| 5303 | MT_SUMMON_ABR_DUAL_CANNON | ABR-雙子加農砲 | 4 | 自己（Self）| ef_mt_summon_abr_dual_cannon | 物品 1000290×1 | （本職業） |
| 6003 | MT_TRIPLE_LASER | 三連雷射 | 5 | 敵人（Attack）| ef_mt_triple_laser, 1938 | 狀態 Mado | （本職業） |
| 6506 | MT_RUSH_STRIKE | 衝鋒斬擊 | 5 | 敵人（Attack）| ef_mt_rush_strike | 武器 2hAxe | （本職業） |
| 6507 | MT_POWERFUL_SWING | 爆發橫掃 | 5 | 敵人（Attack）| ef_mt_powerful_swing, ef_mt_powerful_swing_hit | 武器 2hAxe | （本職業） |
| 5304 | MT_SUMMON_ABR_MOTHER_NET | ABR-天網聖母 | 4 | 自己（Self）| 1904 | 物品 1000290×1 | （本職業） |
| 6508 | MT_ENERGY_CANNONADE | 能量轟炸 | 5 | 敵人（Attack）| ef_mt_energy_cannonade, ef_mt_energy_cannonade_cast, ef_mt_energy_cannonade_hit | 狀態 Mado | （本職業） |
| 5305 | MT_SUMMON_ABR_INFINITY | ABR-無限戰火 | 4 | 自己（Self）| ef_mt_summon_abr_infinity, ef_mt_summon_abr_infinity_cast, ef_mt_summon_abr_infinity_hit | 物品 1000290×5 | （本職業） |

## Shadow Cross（4254）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5288 | SHC_SHADOW_SENSE | 影刃旋舞 | 10 | 被動（Passive）|  |  | （本職業） |
| 5286 | SHC_DANCING_KNIFE | 舞動血刃 | 5 | 自己（Self）| ef_shc_dancing_knife_cast | 武器 Dagger | （本職業） |
| 5287 | SHC_SAVAGE_IMPACT | 野蠻衝擊 | 10 | 敵人（Attack）| ef_shc_savage_impact, ef_shc_savage_impact_hit | 武器 Katar | （本職業） |
| 5293 | SHC_ENCHANTING_SHADOW | 迷惑魅影 | 5 | 自己（Self）| ef_shc_enchanting_shadow |  | （本職業） |
| 5289 | SHC_ETERNAL_SLASH | 永恆斬擊 | 5 | 敵人（Attack）| ef_shc_eternal_slash, ef_shc_eternal_slash_hit | Status Weaponblock_On | （本職業） |
| 6511 | SHC_CROSS_SLASH | 十字斬擊 | 5 | 敵人（Attack）| ef_shc_cross_slash |  | （本職業） |
| 5292 | SHC_IMPACT_CRATER | 神力撞擊 | 5 | 自己（Self）| ef_shc_impact_crater, ef_shc_impact_crater_hit |  | （本職業） |
| 5290 | SHC_POTENT_VENOM | 強效毒液 | 10 | 自己（Self）| ef_shc_potent_venom | Status Edp | （本職業） |
| 5291 | SHC_SHADOW_STAB | 暗影刺擊 | 5 | 敵人（Attack）| ef_shc_shadow_stab |  | （本職業） |
| 5285 | SHC_SHADOW_EXCEED | 魅影強化 | 10 | 自己（Self）| ef_shc_shadow_exceed_cast |  | （本職業） |
| 5294 | SHC_FATAL_SHADOW_CROW | 致命影爪 | 10 | 敵人（Attack）| ef_shc_fatal_shadow_crow, ef_shc_fatal_shadow_crow_hit |  | （本職業） |

## Arch Mage（4255）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5228 | AG_TWOHANDSTAFF | 雙手杖使用熟練度 | 10 | 被動（Passive）|  |  | （本職業） |
| 5229 | AG_FLORAL_FLARE_ROAD | 焰火之徑 | 5 | 地面（Ground）|  |  | （本職業） |
| 5216 | AG_RAIN_OF_CRYSTAL | 冰晶飛瀑 | 5 | 自己（Self）| ef_ag_rain_of_crystal_cast, ef_ag_rain_of_crystal_hit |  | （本職業） |
| 5227 | AG_TORNADO_STORM | 龍捲風暴 | 5 | 地面（Ground）| ef_ag_tornado_storm, ef_ag_tornado_storm_cast, ef_ag_tornado_storm_hit |  | （本職業） |
| 5221 | AG_STRANTUM_TREMOR | 地層震動 | 5 | 地面（Ground）| ef_ag_strantum_tremor, ef_ag_strantum_tremor_cast, ef_ag_strantum_tremor_hit |  | （本職業） |
| 5220 | AG_SOUL_VC_STRIKE | 靈魂連擊 | 5 | 敵人（Attack）| ef_ag_soul_vc_strike_cast, ef_ag_soul_vc_strike_hit |  | （本職業） |
| 5232 | AG_CLIMAX | 魔力巔峰 | 5 | 自己（Self）| ef_ag_climax, ef_ag_climax_cast |  | （本職業） |
| 5235 | AG_CRIMSON_ARROW | 豔紅魔矢 | 5 | 敵人（Attack）| ef_ag_crimson_arrow, ef_ag_crimson_arrow_cast, ef_ag_crimson_arrow_hit |  | （本職業） |
| 5237 | AG_FROZEN_SLASH | 冰刃斬擊 | 5 | 自己（Self）| ef_ag_frozen_slash, ef_ag_frozen_slash_cast, ef_ag_frozen_slash_hit |  | （本職業） |
| 5234 | AG_STORM_CANNON | 暴風加農砲 | 5 | 敵人（Attack）| ef_ag_storm_cannon, ef_ag_storm_cannon_cast |  | （本職業） |
| 5233 | AG_ROCK_DOWN | 巨石降臨 | 5 | 敵人（Attack）| ef_ag_rock_down, ef_ag_rock_down_cast, ef_ag_rock_down_hit |  | （本職業） |
| 5217 | AG_MYSTERY_ILLUSION | 神秘幻滅 | 5 | 地面（Ground）| ef_ag_mystery_illusion, ef_ag_mystery_illusion_cast, ef_ag_mystery_illusion_hit |  | （本職業） |
| 5214 | AG_DEADLY_PROJECTION | 致命放射 | 5 | 敵人（Attack）| ef_ag_deadly_projection_cast, ef_ag_deadly_projection_hit |  | （本職業） |
| 5222 | AG_ALL_BLOOM | 萬紫千紅 | 5 | 地面（Ground）| ef_ag_all_bloom, ef_ag_all_bloom_cast, ef_ag_all_bloom_hit |  | （本職業） |
| 5225 | AG_CRYSTAL_IMPACT | 水晶波爆 | 5 | 自己（Self）| ef_ag_crystal_impact, ef_ag_crystal_impact_cast, ef_ag_crystal_impact_hit |  | （本職業） |
| 5215 | AG_DESTRUCTIVE_HURRICANE | 毀滅颶風 | 5 | 自己（Self）| ef_ag_destructive_hurricane, ef_ag_destructive_hurricane_cast, ef_ag_destructive_hurricane_hit |  | （本職業） |
| 5218 | AG_VIOLENT_QUAKE | 震裂術 | 5 | 地面（Ground）| ef_ag_violent_quake, ef_ag_violent_quake_cast, ef_ag_violent_quake_hit |  | （本職業） |
| 5230 | AG_ASTRAL_STRIKE | 星際突襲 | 10 | 地面（Ground）| ef_ag_astral_strike, ef_ag_astral_strike_cast |  | （本職業） |
| 6516 | AG_ENERGY_CONVERSION | 能量轉化 | 5 | 自己（Self）| ef_ag_energy_conversion, ef_ag_energy_conversion_cast |  | （本職業） |

## Cardinal（4256）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5280 | CD_DILECTIO_HEAL | 博愛治癒 | 5 | 隊友（Support）| ef_cd_dilectio_heal, ef_cd_dilectio_heal_cast | PartyOnly | （本職業） |
| 5276 | CD_FIDUS_ANIMUS | 靈魂忠誠 | 10 | 被動（Passive）|  |  | （本職業） |
| 5270 | CD_MACE_BOOK_M | 鈍器&書籍精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5269 | CD_MEDIALE_VOTUM | 治癒誓言 | 5 | 隊友（Support）| ef_cd_mediale_votum, ef_cd_mediale_votum_cast | PartyOnly | （本職業） |
| 5282 | CD_BENEDICTUM | 祝福讚歌 | 5 | 敵人＋隊友（Support）| ef_cd_benedictum, ef_cd_benedictum_cast |  | （本職業） |
| 5281 | CD_RELIGIO | 全心奉獻 | 5 | 敵人＋隊友（Support）| ef_cd_religio, ef_cd_religio_cast |  | （本職業） |
| 5284 | CD_FRAMEN | 聖靈鎮魂 | 5 | 敵人（Attack）| ef_cd_framen |  | （本職業） |
| 5283 | CD_PETITIO | 聖光打擊 | 10 | 敵人（Attack）| ef_cd_petitio | 武器 Mace, Book | （本職業） |
| 5268 | CD_REPARATIO | 聖光治癒 | 5 | 敵人＋隊友（Support）| ef_cd_reparatio, ef_cd_reparatio_cast |  | （本職業） |
| 5273 | CD_ARBITRIUM | 制裁謳歌 | 10 | 敵人（Attack）| ef_cd_arbitrium, ef_cd_arbitrium_cast, ef_cd_arbitrium_hit |  | （本職業） |
| 6518 | CD_DIVINUS_FLOS | 神聖花雨 | 5 | 敵人（Attack）| ef_cd_divinus_flos, ef_cd_divinus_flos_cast, ef_cd_divinus_flos_hit |  | （本職業） |
| 5277 | CD_EFFLIGO | 破壞擊 | 10 | 敵人（Attack）| ef_cd_effligo, ef_cd_effligo_hit | 武器 Mace, Book | （本職業） |
| 5275 | CD_PRESENS_ACIES | 爆裂聖光 | 5 | 隊友（Support）| ef_cd_presens_acies, ef_cd_presens_acies_cast | PartyOnly | （本職業） |
| 5272 | CD_ARGUTUS_TELUM | 神聖防護 | 5 | 隊友（Support）| ef_cd_argutus_telum, ef_cd_argutus_telum_cast | PartyOnly | （本職業） |
| 5271 | CD_ARGUTUS_VITA | 光耀天命 | 5 | 隊友（Support）| ef_cd_argutus_vita, ef_cd_argutus_vita_cast | PartyOnly | （本職業） |
| 5279 | CD_PNEUMATICUS_PROCELLA | 驅魔風暴 | 10 | 地面（Ground）| ef_cd_pneumaticus_procella, ef_cd_pneumaticus_procella_cast |  | （本職業） |
| 5278 | CD_COMPETENTIA | 神聖權能 | 5 | 自己（Self）| ef_cd_competentia, ef_cd_competentia_cast |  | （本職業） |

## Windhawk（4257）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5334 | WH_CRESCIVE_BOLT | 漸進狙擊 | 10 | 敵人（Attack）| ef_wh_crescive_bolt, ef_wh_crescive_bolt_cast, ef_wh_crescive_bolt_hit | 彈藥 Arrow；武器 Bow | （本職業） |
| 5325 | WH_NATUREFRIENDLY | 熱愛自然 | 5 | 被動（Passive）|  |  | （本職業） |
| 5323 | WH_ADVANCED_TRAP | 高階陷阱 | 5 | 被動（Passive）|  |  | （本職業） |
| 5327 | WH_HAWK_M | 獵鷹精熟 | 1 | 自己（Self）|  | 物品 1000311×0 | （本職業） |
| 5330 | WH_GALESTORM | 毀滅風暴 | 10 | 敵人（Attack）| ef_wh_galestorm, ef_wh_galestorm_cast, ef_wh_galestorm_hit | 彈藥 Arrow；武器 Bow | （本職業） |
| 5324 | WH_WIND_SIGN | 八風標記 | 5 | 敵人（Attack）| ef_wh_wind_sign |  | （本職業） |
| 5332 | WH_SOLIDTRAP | 磐石陷阱 | 5 | 地面（Ground）| ef_wh_solidtrap, ef_wh_solidtrap_cast, ef_wh_solidtrap_hit | 物品 7940×2 | （本職業） |
| 5331 | WH_DEEPBLINDTRAP | 深盲陷阱 | 5 | 地面（Ground）| ef_wh_deepblindtrap, ef_wh_deepblindtrap_cast, ef_wh_deepblindtrap_hit | 物品 7940×2 | （本職業） |
| 5326 | WH_HAWKRUSH | 獵鷹奇襲 | 5 | 敵人（Attack）| ef_wh_hawkrush | 武器 Bow；狀態 Falcon | （本職業） |
| 5335 | WH_FLAMETRAP | 火焰陷阱 | 5 | 地面（Ground）| ef_wh_flametrap, ef_wh_flametrap_cast, ef_wh_flametrap_hit | 物品 7940×2 | （本職業） |
| 5333 | WH_SWIFTTRAP | 急速陷阱 | 5 | 地面（Ground）| ef_wh_swifttrap, ef_wh_swifttrap_cast, ef_wh_swifttrap_hit | 物品 7940×2 | （本職業） |
| 6520 | WH_WILD_WALK | 狂野疾行 | 5 | 敵人（Attack）| ef_wh_wild_walk, ef_wh_wild_walk_cast, ef_wh_wild_walk_hit | 狀態 Falcon | （本職業） |
| 5328 | WH_CALAMITYGALE | 憤怒暴風 | 1 | 自己（Self）| ef_wh_calamitygale_cast |  | （本職業） |
| 5329 | WH_HAWKBOOMERANG | 獵鷹狙擊 | 5 | 敵人（Attack）| ef_wh_hawkboomerang | 武器 Bow；狀態 Falcon | （本職業） |

## Imperial Guard（4258）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5259 | IG_SPEAR_SWORD_M | 矛&劍精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5258 | IG_SHIELD_MASTERY | 防盾精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5260 | IG_ATTACK_STANCE | 攻擊架式 | 5 | 自己（Self）| ef_ig_attack_stance, ef_ig_attack_stance_cast |  | （本職業） |
| 6505 | IG_IMPERIAL_PRESSURE | 霸權震域 | 5 | 敵人（Attack）| ef_ig_imperial_pressure, ef_ig_imperial_pressure_cast, ef_ig_imperial_pressure_hit |  | （本職業） |
| 5255 | IG_GUARD_STANCE | 防禦架式 | 5 | 自己（Self）| ef_ig_guard_stance, ef_ig_guard_stance_cast | 武器 Shield；狀態 Shield | （本職業） |
| 5267 | IG_CROSS_RAIN | 聖十字雨 | 10 | 地面（Ground）| ef_ig_cross_rain_cast |  | （本職業） |
| 5266 | IG_OVERSLASH | 瞬間斬擊 | 10 | 敵人（Attack）| ef_ig_overslash, ef_ig_overslash_cast, ef_ig_overslash_hit | Status Attack_Stance | （本職業） |
| 5265 | IG_SHIELD_SHOOTING | 盾牌投擲 | 5 | 敵人（Attack）| ef_ig_shield_shooting, ef_ig_shield_shooting_cast, ef_ig_shield_shooting_hit | 武器 Shield；狀態 Shield | （本職業） |
| 5257 | IG_REBOUND_SHIELD | 回彈神盾 | 5 | 自己（Self）| ef_ig_rebound_shield, ef_ig_rebound_shield_cast | Status Guard_Stance | （本職業） |
| 5256 | IG_GUARDIAN_SHIELD | 守護神盾 | 5 | 自己（Self）| ef_ig_guardian_shield | Status Guard_Stance | （本職業） |
| 5262 | IG_HOLY_SHIELD | 抗性聖盾 | 5 | 自己（Self）| ef_ig_holy_shield, ef_ig_holy_shield_cast | 武器 Shield；狀態 Shield | （本職業） |
| 6504 | IG_IMPERIAL_CROSS | 帝國十字斬 | 5 | 敵人（Attack）| ef_ig_imperial_cross | Status Attack_Stance | （本職業） |
| 5263 | IG_GRAND_JUDGEMENT | 末日審判 | 10 | 敵人（Attack）| ef_ig_grand_judgement, ef_ig_grand_judgement_cast | 武器 1hSpear, 2hSpear；Status Attack_Stance | （本職業） |
| 6503 | IG_RADIANT_SPEAR | 光輝刺擊 | 10 | 敵人（Attack）| ef_ig_radiant_spear_cast | 武器 1hSpear；Status Attack_Stance | （本職業） |
| 5261 | IG_ULTIMATE_SACRIFICE | 終極犧牲 | 5 | 自己（Self）| ef_ig_ultimate_sacrifice | Status Guard_Stance | （本職業） |
| 5264 | IG_JUDGEMENT_CROSS | 交錯審判 | 10 | 敵人（Attack）| ef_ig_judgement_cross, ef_ig_judgement_cross_cast, ef_ig_judgement_cross_hit |  | （本職業） |

## Biolo（4259）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5336 | BO_BIONIC_PHARMACY | 仿生配藥 | 5 | 自己（Self）| 58 |  | （本職業） |
| 5337 | BO_BIONICS_M | 仿生精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5338 | BO_THE_WHOLE_PROTECTION | 全面化學保護 | 5 | 自己（Self）| 2186 | 物品 1000280×3 | （本職業） |
| 6005 | BO_EXPLOSIVE_POWDER | 爆炸炸藥 | 5 | 自己（Self）| ef_bo_explosive_powder |  | （本職業） |
| 5341 | BO_ACIDIFIED_ZONE_GROUND | 強酸禁地(地) | 5 | 敵人（Attack）| ef_bo_acidified_zone_ground_cast, ef_bo_acidified_zone_ground_hit | 物品 1000277×2 | （本職業） |
| 5342 | BO_ACIDIFIED_ZONE_WIND | 強酸禁地(風) | 5 | 敵人（Attack）| ef_bo_acidified_zone_wind_cast, ef_bo_acidified_zone_wind_hit | 物品 1000278×2 | （本職業） |
| 5346 | BO_CREEPER | 召喚爬行者 | 5 | 自己（Self）|  | 物品 1000281×1 | （本職業） |
| 5339 | BO_ADVANCE_PROTECTION | 全影化學保護 | 4 | 敵人＋隊友（Support）| ef_bo_advance_protection | 物品 1000280×1 | （本職業） |
| 6006 | BO_MAYHEMIC_THORNS | 混亂的荊棘 | 10 | 敵人（Attack）| ef_bo_mayhemic_thorns, 2228, 2229 |  | （本職業） |
| 5343 | BO_ACIDIFIED_ZONE_FIRE | 強酸禁地(火) | 5 | 敵人（Attack）| ef_bo_acidified_zone_fire_cast, ef_bo_acidified_zone_fire_hit | 物品 1000276×2 | （本職業） |
| 5340 | BO_ACIDIFIED_ZONE_WATER | 強酸禁地(水) | 5 | 敵人（Attack）| ef_bo_acidified_zone_water_cast, ef_bo_acidified_zone_water_hit | 物品 1000279×2 | （本職業） |
| 5344 | BO_WOODENWARRIOR | 召喚神木戰士 | 5 | 自己（Self）| ef_bo_woodenwarrior_cast, ef_bo_woodenwarrior_hit | 物品 1000281×2 | （本職業） |
| 5345 | BO_WOODEN_FAIRY | 召喚神木妖精 | 5 | 自己（Self）| ef_bo_wooden_fairy_cast | 物品 1000281×2 | （本職業） |
| 6509 | BO_MYSTERY_POWDER | 神秘粉末 | 5 | 敵人（Attack）| ef_bo_mystery_powder, ef_bo_mystery_powder_hit |  | （本職業） |
| 6510 | BO_DUST_EXPLOSION | 星塵炸裂 | 5 | 敵人（Attack）| ef_bo_dust_explosion, ef_bo_dust_explosion_hit | Status Mystery_Powder | （本職業） |
| 5347 | BO_RESEARCHREPORT | 研究報告 | 1 | 自己（Self）| ef_bo_researchreport, ef_bo_researchreport_cast |  | （本職業） |
| 5348 | BO_HELLTREE | 召喚地獄樹 | 5 | 自己（Self）| ef_bo_helltree_cast | 物品 1000281×3 | （本職業） |

## Abyss Chaser（4260）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5311 | ABC_DAGGER_AND_BOW_M | 短劍&弓弩精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 6512 | ABC_HIT_AND_SLIDING | 突擊滑行 | 5 | 敵人（Attack）|  |  | （本職業） |
| 5312 | ABC_MAGIC_SWORD_M | 魔劍精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5314 | ABC_ABYSS_DAGGER | 深淵匕首 | 5 | 自己（Self）| ef_abc_abyss_dagger, ef_abc_abyss_dagger_hit | 武器 Dagger, 1hSword | （本職業） |
| 6513 | ABC_CHASING_BREAK | 追擊突斷 | 5 | 敵人（Attack）| ef_abc_chasing_break |  | （本職業） |
| 5316 | ABC_CHAIN_REACTION_SHOT | 連鎖射擊 | 5 | 敵人（Attack）| ef_abc_chain_reaction_shot, ef_abc_chain_reaction_shot_cast, ef_abc_chain_reaction_shot_hit | 彈藥 Arrow；武器 Bow | （本職業） |
| 6514 | ABC_CHASING_SHOT | 追襲射擊 | 5 | 敵人（Attack）| ef_abc_chasing_shot_cast, ef_abc_chasing_shot_hit | 武器 Bow | （本職業） |
| 5317 | ABC_FROM_THE_ABYSS | 萬丈深淵 | 5 | 自己（Self）| ef_abc_from_the_abyss_hit |  | （本職業） |
| 5313 | ABC_STRIP_SHADOW | 卸除影子 | 5 | 敵人（Attack）| 495 |  | （本職業） |
| 5315 | ABC_UNLUCKY_RUSH | 不幸衝擊 | 5 | 敵人（Attack）| ef_abc_unlucky_rush, ef_abc_unlucky_rush_cast, ef_abc_unlucky_rush_hit |  | （本職業） |
| 5320 | ABC_DEFT_STAB | 靈巧刺擊 | 10 | 敵人（Attack）| ef_abc_deft_stab |  | （本職業） |
| 5322 | ABC_FRENZY_SHOT | 狂暴射擊 | 10 | 敵人（Attack）| ef_abc_frenzy_shot, ef_abc_frenzy_shot_hit | 彈藥 Arrow；武器 Bow | （本職業） |
| 5321 | ABC_ABYSS_SQUARE | 深淵墳場 | 5 | 地面（Ground）| ef_abc_abyss_square, ef_abc_abyss_square_hit |  | （本職業） |
| 6515 | ABC_ABYSS_FLAME | 深淵之焰 | 5 | 敵人（Attack）| ef_abc_abyss_flame, ef_abc_abyss_flame_cast, ef_abc_abyss_flame_hit |  | （本職業） |
| 5318 | ABC_ABYSS_SLAYER | 深淵殺手 | 10 | 自己（Self）| ef_abc_abyss_slayer, ef_abc_abyss_slayer_cast |  | （本職業） |
| 5319 | ABC_ABYSS_STRIKE | 終結深淵攻擊 | 10 | 地面（Ground）| ef_abc_abyss_strike, ef_abc_abyss_strike_cast, ef_abc_abyss_strike_hit |  | （本職業） |

## Elemental Master（4261）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5365 | EM_MAGIC_BOOK_M | 魔法書精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5374 | EM_ELEMENTAL_SPIRIT_M | 元素鬥志精熟 | 10 | 被動（Passive）|  |  | （本職業） |
| 5369 | EM_DIAMOND_STORM | 鑽石風暴 | 5 | 地面（Ground）| ef_em_diamond_storm, ef_em_diamond_storm_cast, ef_em_diamond_storm_hit |  | （本職業） |
| 5372 | EM_CONFLAGRATION | 灼熱岩漿 | 5 | 地面（Ground）| ef_em_conflagration, ef_em_conflagration_cast, ef_em_conflagration_hit |  | （本職業） |
| 5370 | EM_LIGHTNING_LAND | 雷霆陣地 | 5 | 地面（Ground）| ef_em_lightning_land, ef_em_lightning_land_cast, ef_em_lightning_land_hit |  | （本職業） |
| 5366 | EM_SPELL_ENCHANTING | 咒力賦予 | 5 | 隊友（Support）| ef_em_spell_enchanting | PartyOnly | （本職業） |
| 5381 | EM_ELEMENTAL_VEIL | 元素天幕 | 5 | 自己（Self）|  |  | （本職業） |
| 5373 | EM_TERRA_DRIVE | 大地驅動 | 5 | 地面（Ground）| ef_em_terra_drive, ef_em_terra_drive_cast, ef_em_terra_drive_hit |  | （本職業） |
| 5371 | EM_VENOM_SWAMP | 毒液沼澤 | 5 | 地面（Ground）| ef_em_venom_swamp, ef_em_venom_swamp_cast, ef_em_venom_swamp_hit |  | （本職業） |
| 5367 | EM_ACTIVITY_BURN | 能量燃燼 | 5 | 敵人（Attack）| ef_em_activity_burn, ef_em_activity_burn_cast |  | （本職業） |
| 5376 | EM_SUMMON_ELEMENTAL_DILUVIO | 召喚元素:迪盧比奧 | 1 | 自己（Self）| ef_em_summon_elemental_diluvio_cast, ef_em_summon_elemental_diluvio_hit | 物品 1000295×1 | （本職業） |
| 5375 | EM_SUMMON_ELEMENTAL_ARDOR | 召喚元素:阿爾多雷 | 1 | 自己（Self）| ef_em_summon_elemental_ardor, ef_em_summon_elemental_ardor_cast, ef_em_summon_elemental_ardor_hit | 物品 1000293×1 | （本職業） |
| 5377 | EM_SUMMON_ELEMENTAL_PROCELLA | 召喚元素:普羅賽拉 | 1 | 自己（Self）| ef_em_summon_elemental_procella, ef_em_summon_elemental_procella_cast, ef_em_summon_elemental_procella_hit | 物品 1000291×1 | （本職業） |
| 6517 | EM_PSYCHIC_STREAM | 心靈波流 | 5 | 敵人（Attack）| ef_em_psychic_stream, ef_em_psychic_stream_cast, ef_em_psychic_stream_hit |  | （本職業） |
| 5368 | EM_INCREASING_ACTIVITY | 能量轉換 | 5 | 隊友（Support）| ef_em_increasing_activity, ef_em_increasing_activity_cast | PartyOnly, NoTargetSelf | （本職業） |
| 5379 | EM_SUMMON_ELEMENTAL_SERPENS | 召喚元素:塞爾彭斯 | 1 | 自己（Self）| ef_em_summon_elemental_serpens, ef_em_summon_elemental_serpens_cast, ef_em_summon_elemental_serpens_hit | 物品 1000294×1 | （本職業） |
| 5378 | EM_SUMMON_ELEMENTAL_TERREMOTUS | 召喚元素:泰雷莫圖斯 | 1 | 自己（Self）| ef_em_summon_elemental_terremotus, ef_em_summon_elemental_terremotus_cast, ef_em_summon_elemental_terremotus_hit | 物品 1000292×1 | （本職業） |
| 5380 | EM_ELEMENTAL_BUSTER | 元素破壞 | 10 | 自己（Self）| ef_em_elemental_buster_cast |  | （本職業） |

## Inquisitor（4262）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5240 | IQ_WILL_OF_FAITH | 信念意志 | 10 | 被動（Passive）|  |  | （本職業） |
| 5242 | IQ_SINCERE_FAITH | 真誠信念 | 5 | 自己（Self）| ef_iq_sincere_faith |  | （本職業） |
| 5239 | IQ_FIRM_FAITH | 堅定信念 | 5 | 自己（Self）| ef_iq_firm_faith |  | （本職業） |
| 5238 | IQ_POWERFUL_FAITH | 堅毅信念 | 5 | 自己（Self）| ef_iq_powerful_faith |  | （本職業） |
| 5245 | IQ_FIRST_BRAND | 第一擊:烙印 | 5 | 敵人（Attack）| ef_iq_first_brand, ef_iq_first_brand_hit |  | （本職業） |
| 5241 | IQ_OLEUM_SANCTUM | 聖油洗禮 | 5 | 自己（Self）| ef_iq_oleum_sanctum, ef_iq_oleum_sanctum_hit |  | （本職業） |
| 5246 | IQ_FIRST_FAITH_POWER | 首章:信仰之力 | 5 | 自己（Self）| ef_iq_first_faith_power, ef_iq_first_faith_power_cast |  | （本職業） |
| 5247 | IQ_JUDGE | 次章:審判者 | 5 | 自己（Self）| ef_iq_judge, ef_iq_judge_cast | Status First_Faith_Power | （本職業） |
| 5254 | IQ_THIRD_EXOR_FLAME | 最終章:驅魔火焰 | 5 | 自己（Self）| ef_iq_third_exor_flame, ef_iq_third_exor_flame_cast | Status Second_Judge | （本職業） |
| 5244 | IQ_EXPOSION_BLASTER | 爆破衝擊 | 5 | 自己（Self）| ef_iq_exposion_blaster, ef_iq_exposion_blaster_hit |  | （本職業） |
| 5249 | IQ_SECOND_FAITH | 第二擊:信念 | 5 | 敵人（Attack）| ef_iq_second_faith |  | （本職業） |
| 5250 | IQ_SECOND_JUDGEMENT | 第二擊:審判 | 5 | 敵人（Attack）| ef_iq_second_judgement |  | （本職業） |
| 5248 | IQ_SECOND_FLAME | 第二擊:火焰滅絕 | 5 | 敵人（Attack）| ef_iq_second_flame |  | （本職業） |
| 5243 | IQ_MASSIVE_F_BLASTER | 焰魔散彈 | 10 | 自己（Self）| ef_iq_massive_f_blaster, ef_iq_massive_f_blaster_hit |  | （本職業） |
| 5251 | IQ_THIRD_PUNISH | 第三擊:懲治 | 5 | 敵人（Attack）| ef_iq_third_punish |  | （本職業） |
| 5253 | IQ_THIRD_CONSECRATION | 第三擊:淨化 | 5 | 敵人（Attack）| ef_iq_third_consecration |  | （本職業） |
| 5252 | IQ_THIRD_FLAME_BOMB | 第三擊:火焰彈 | 5 | 敵人（Attack）| ef_iq_third_flame_bomb |  | （本職業） |
| 6519 | IQ_BLAZING_FLAME_BLAST | 烈焰爆彈 | 5 | 敵人（Attack）| ef_iq_blazing_flame_blast, ef_iq_blazing_flame_blast_cast, ef_iq_blazing_flame_blast_hit | Status Explosionspirits | （本職業） |

## Troubadour（4263）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5355 | TR_RHYTHMSHOOTING | 節奏射擊 | 5 | 敵人（Attack）| ef_tr_rhythmshooting_cast, ef_tr_rhythmshooting_hit | 彈藥 Arrow；武器 Bow, Musical | （本職業） |
| 5349 | TR_STAGE_MANNER | 舞台禮儀 | 5 | 被動（Passive）|  |  | （本職業） |
| 5357 | TR_SOUNDBLEND | 混聲烙印 | 5 | 敵人（Attack）| ef_tr_soundblend, ef_tr_soundblend_cast | 武器 Musical | （本職業） |
| 5350 | TR_RETROSPECTION | 美聲回顧 | 1 | 自己（Self）|  |  | （本職業） |
| 5358 | TR_GEF_NOCTURN | 葛帔尼亞夜曲 | 5 | 自己（Self）| ef_tr_gef_nocturn, ef_tr_gef_nocturn_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5360 | TR_AIN_RHAPSODY | 礦工狂想曲 | 5 | 自己（Self）| ef_tr_ain_rhapsody, ef_tr_ain_rhapsody_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5356 | TR_METALIC_FURY | 金屬狂怒 | 5 | 敵人（Attack）| ef_tr_metalic_fury | 彈藥 Arrow；武器 Musical | （本職業） |
| 5353 | TR_ROSEBLOSSOM | 玫瑰箭矢 | 5 | 敵人（Attack）| ef_tr_roseblossom_cast, ef_tr_roseblossom_hit | 彈藥 Arrow；武器 Bow, Musical | （本職業） |
| 5362 | TR_JAWAII_SERENADE | 暮色小夜曲 | 5 | 自己（Self）| ef_tr_jawaii_serenade, ef_tr_jawaii_serenade_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5361 | TR_MUSICAL_INTERLUDE | 音樂劇插曲 | 5 | 自己（Self）| ef_tr_musical_interlude, ef_tr_musical_interlude_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5364 | TR_PRON_MARCH | 普隆德拉進行曲 | 5 | 自己（Self）| ef_tr_pron_march, ef_tr_pron_march_cast | 物品 11513×1；武器 Musical | （本職業） |
| 6521 | TR_RHYTHMICAL_WAVE | 節奏戰波 | 5 | 敵人（Attack）| ef_tr_rhythmical_wave, ef_tr_rhythmical_wave_cast, ef_tr_rhythmical_wave_hit | 彈藥 Arrow；武器 Musical | （本職業） |
| 5351 | TR_MYSTIC_SYMPHONY | 神秘交響曲 | 1 | 自己（Self）| ef_tr_mystic_symphony, ef_tr_mystic_symphony_cast | 武器 Bow, Musical | （本職業） |
| 5359 | TR_ROKI_CAPRICCIO | 洛基奏鳴曲 | 5 | 自己（Self）| ef_tr_roki_capriccio, ef_tr_roki_capriccio_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5363 | TR_NIPELHEIM_REQUIEM | 亡靈鎮魂歌 | 5 | 自己（Self）| ef_tr_nipelheim_requiem, ef_tr_nipelheim_requiem_cast | 物品 11513×1；武器 Musical | （本職業） |
| 5352 | TR_KVASIR_SONATA | 克瓦希爾奏鳴曲 | 1 | 自己（Self）| ef_tr_kvasir_sonata, ef_tr_kvasir_sonata_cast | 武器 Bow, Musical | （本職業） |

## Trouvere（4264）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5355 | TR_RHYTHMSHOOTING | 節奏射擊 | 5 | 敵人（Attack）| ef_tr_rhythmshooting_cast, ef_tr_rhythmshooting_hit | 彈藥 Arrow；武器 Bow, Whip | Troubadour（4263） |
| 5349 | TR_STAGE_MANNER | 舞台禮儀 | 5 | 被動（Passive）|  |  | Troubadour（4263） |
| 5357 | TR_SOUNDBLEND | 混聲烙印 | 5 | 敵人（Attack）| ef_tr_soundblend, ef_tr_soundblend_cast | 武器 Whip | Troubadour（4263） |
| 5350 | TR_RETROSPECTION | 美聲回顧 | 1 | 自己（Self）|  |  | Troubadour（4263） |
| 5358 | TR_GEF_NOCTURN | 葛帔尼亞夜曲 | 5 | 自己（Self）| ef_tr_gef_nocturn, ef_tr_gef_nocturn_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5360 | TR_AIN_RHAPSODY | 礦工狂想曲 | 5 | 自己（Self）| ef_tr_ain_rhapsody, ef_tr_ain_rhapsody_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5356 | TR_METALIC_FURY | 金屬狂怒 | 5 | 敵人（Attack）| ef_tr_metalic_fury | 彈藥 Arrow；武器 Whip | Troubadour（4263） |
| 5353 | TR_ROSEBLOSSOM | 玫瑰箭矢 | 5 | 敵人（Attack）| ef_tr_roseblossom_cast, ef_tr_roseblossom_hit | 彈藥 Arrow；武器 Bow, Whip | Troubadour（4263） |
| 5362 | TR_JAWAII_SERENADE | 暮色小夜曲 | 5 | 自己（Self）| ef_tr_jawaii_serenade, ef_tr_jawaii_serenade_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5361 | TR_MUSICAL_INTERLUDE | 音樂劇插曲 | 5 | 自己（Self）| ef_tr_musical_interlude, ef_tr_musical_interlude_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5364 | TR_PRON_MARCH | 普隆德拉進行曲 | 5 | 自己（Self）| ef_tr_pron_march, ef_tr_pron_march_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 6521 | TR_RHYTHMICAL_WAVE | 節奏戰波 | 5 | 敵人（Attack）| ef_tr_rhythmical_wave, ef_tr_rhythmical_wave_cast, ef_tr_rhythmical_wave_hit | 彈藥 Arrow；武器 Whip | Troubadour（4263） |
| 5351 | TR_MYSTIC_SYMPHONY | 神秘交響曲 | 1 | 自己（Self）| ef_tr_mystic_symphony, ef_tr_mystic_symphony_cast | 武器 Bow, Whip | Troubadour（4263） |
| 5359 | TR_ROKI_CAPRICCIO | 洛基奏鳴曲 | 5 | 自己（Self）| ef_tr_roki_capriccio, ef_tr_roki_capriccio_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5363 | TR_NIPELHEIM_REQUIEM | 亡靈鎮魂歌 | 5 | 自己（Self）| ef_tr_nipelheim_requiem, ef_tr_nipelheim_requiem_cast | 物品 11513×1；武器 Whip | Troubadour（4263） |
| 5352 | TR_KVASIR_SONATA | 克瓦希爾奏鳴曲 | 1 | 自己（Self）| ef_tr_kvasir_sonata, ef_tr_kvasir_sonata_cast | 武器 Bow, Whip | Troubadour（4263） |

## Sky Emperor（4302）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5464 | SKE_WAR_BOOK_MASTERY | 兵法修練 | 10 | 被動（Passive）|  |  | （本職業） |
| 5463 | SKE_SKY_MASTERY | 天機修練 | 10 | 被動（Passive）|  |  | （本職業） |
| 5465 | SKE_RISING_SUN | 天地一陽 | 5 | 敵人（Attack）| ef_ske_rising_sun |  | （本職業） |
| 5468 | SKE_RISING_MOON | 天地一月 | 5 | 自己（Self）|  |  | （本職業） |
| 5471 | SKE_TWINKLING_GALAXY | 天地萬星 | 5 | 自己（Self）| ef_ske_twinkling_galaxy, 441 |  | （本職業） |
| 5466 | SKE_NOON_BLAST | 天晨一陽 | 5 | 敵人（Attack）| ef_ske_noon_blast |  | （本職業） |
| 5469 | SKE_MIDNIGHT_KICK | 天晨一月 | 5 | 自己（Self）| ef_ske_midnight_kick, 58 |  | （本職業） |
| 5472 | SKE_STAR_BURST | 天命落星 | 5 | 敵人（Attack）| ef_ske_star_burst, 441 |  | （本職業） |
| 5467 | SKE_SUNSET_BLAST | 天陽 | 5 | 敵人（Attack）| ef_ske_sunset_blast |  | （本職業） |
| 5470 | SKE_DAWN_BREAK | 天月 | 5 | 自己（Self）| ef_ske_dawn_break, 58 |  | （本職業） |
| 5473 | SKE_STAR_CANNON | 天星 | 5 | 自己（Self）| ef_ske_star_cannon, 441 |  | （本職業） |
| 5474 | SKE_ALL_IN_THE_SKY | 天羅萬象 | 10 | 敵人（Attack）| ef_ske_all_in_the_sky, 845 |  | （本職業） |
| 5475 | SKE_ENCHANTING_SKY | 天氣地神 | 10 | 自己（Self）| ef_ske_enchanting_sky, 831 |  | （本職業） |
| 5502 | SKE_SKY_SUN | 天氣神陽 | 5 | 自己（Self）| ef_ske_sky_sun, ef_ske_sky_sun_hit | Status Sky_Enchant | （本職業） |
| 5503 | SKE_SKY_MOON | 天氣神月 | 5 | 敵人（Attack）| ef_ske_sky_moon, ef_ske_sky_moon_hit, ef_ske_sky_moon_cast | Status Sky_Enchant | （本職業） |
| 5504 | SKE_STAR_LIGHT_KICK | 天星地行 | 5 | 敵人（Attack）| ef_ske_star_light_kick, ef_ske_star_light_kick_hit | Status Sky_Enchant | （本職業） |

## Soul Ascetic（4303）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5417 | SOA_SOUL_MASTERY | 引魂術研究 | 10 | 被動（Passive）|  |  | （本職業） |
| 5416 | SOA_TALISMAN_MASTERY | 符咒研究 | 10 | 被動（Passive）|  |  | （本職業） |
| 5421 | SOA_SOUL_GATHERING | 靈魂聚集 | 5 | 自己（Self）| ef_soa_soul_gathering, 454 |  | （本職業） |
| 5418 | SOA_TALISMAN_OF_PROTECTION | 護身符 | 5 | 隊友（Support）| ef_soa_talisman_of_protection, 830 | 物品 1000563×1；PartyOnly | （本職業） |
| 5419 | SOA_TALISMAN_OF_WARRIOR | 武士符 | 5 | 隊友（Support）| ef_soa_talisman_of_warrior, 830 | 物品 1000563×1；PartyOnly | （本職業） |
| 5420 | SOA_TALISMAN_OF_MAGICIAN | 法師符 | 5 | 隊友（Support）| ef_soa_talisman_of_magician, 830 | 物品 1000563×1；PartyOnly | （本職業） |
| 5425 | SOA_EXORCISM_OF_MALICIOUS_SOUL | 死靈淨化 | 5 | 自己（Self）| ef_soa_exorcism_of_malicious_soul, 2367 | 氣彈 1 | （本職業） |
| 5424 | SOA_TALISMAN_OF_SOUL_STEALING | 竊魂平安符 | 5 | 敵人（Attack）| ef_soa_talisman_of_soul_stealing, 441 | 物品 1000563×1 | （本職業） |
| 5422 | SOA_TOTEM_OF_TUTELARY | 城隍廟 | 5 | 地面（Ground）| 911 | 物品 1000563×10 | （本職業） |
| 5423 | SOA_TALISMAN_OF_FIVE_ELEMENTS | 五行符 | 5 | 隊友（Support）| ef_soa_talisman_of_five_elements, 830 | 物品 1000563×5；PartyOnly | （本職業） |
| 5426 | SOA_TALISMAN_OF_BLUE_DRAGON | 青龍符 | 5 | 敵人（Attack）| ef_soa_talisman_of_blue_dragon, 845 | 物品 1000563×1 | （本職業） |
| 5427 | SOA_TALISMAN_OF_WHITE_TIGER | 白虎符 | 5 | 自己（Self）| ef_soa_talisman_of_white_tiger, 843 | 物品 1000563×1 | （本職業） |
| 5428 | SOA_TALISMAN_OF_RED_PHOENIX | 朱雀符 | 5 | 敵人（Attack）| ef_soa_talisman_of_red_phoenix, 840 | 物品 1000563×1 | （本職業） |
| 5429 | SOA_TALISMAN_OF_BLACK_TORTOISE | 玄武符 | 5 | 地面（Ground）| ef_soa_talisman_of_black_tortoise, 2368 | 物品 1000563×1 | （本職業） |
| 5430 | SOA_TALISMAN_OF_FOUR_BEARING_GOD | 四方神符 | 5 | 敵人（Attack）| ef_soa_talisman_of_four_bearing_god, 2369 | 物品 1000563×3 | （本職業） |
| 5431 | SOA_CIRCLE_OF_DIRECTIONS_AND_ELEMENTALS | 四方五行陣 | 5 | 敵人（Attack）| ef_soa_circle_of_directions_and_elementals, 1565 |  | （本職業） |
| 5432 | SOA_SOUL_OF_HEAVEN_AND_EARTH | 天地神靈 | 10 | 自己（Self）| ef_soa_soul_of_heaven_and_earth, 1556 |  | （本職業） |

## Shinkiro（4304）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5479 | SS_SHINKIROU | 海市蜃樓 | 1 | 地面（Ground）| 1774, 2373 |  | （本職業） |
| 5488 | SS_SEKIENHOU | 火焰砲 | 10 | 敵人（Attack）| ef_ss_sekienhou, ef_cast_circle_red | 物品 1000566×1 | （本職業） |
| 5477 | SS_SHIMIRU | 滲透 | 5 | 敵人（Attack）| ef_ss_shimiru |  | （本職業） |
| 5485 | SS_KUNAIWAIKYOKU | 飛刀–扭曲 | 10 | 地面（Ground）| ef_ss_kunaiwaikyoku, 986, 454 | 彈藥 Kunai | （本職業） |
| 5480 | SS_KAGEGARI | 詭影狩獵 | 10 | 地面（Ground）| ef_ss_kagegari |  | （本職業） |
| 5499 | SS_FOUR_CHARM | 四色符 | 1 | 自己（Self）| ef_ss_four_charm |  | （本職業） |
| 5489 | SS_REIKETSUHOU | 冷焰砲 | 10 | 地面（Ground）| ef_ss_reiketsuhou, ef_cast_circle_blue | 物品 1000567×1 | （本職業） |
| 5476 | SS_TOKEDASU | 致命融化 | 5 | 地面（Ground）| ef_ss_tokedasu |  | （本職業） |
| 5486 | SS_KUNAIKAITEN | 飛刀 - 旋轉 | 5 | 自己（Self）| ef_ss_kunaikaiten | 彈藥 Kunai | （本職業） |
| 5483 | SS_FUUMASHOUAKU | 風魔飛鏢–掌握 | 10 | 地面（Ground）| ef_ss_fuumashouaku, 986, 454 | 彈藥 Kunai | （本職業） |
| 5481 | SS_KAGENOMAI | 詭影舞動 | 10 | 自己（Self）| ef_ss_kagenomai, 454 |  | （本職業） |
| 5490 | SS_RAIDENPOU | 雷電砲 | 10 | 敵人（Attack）| ef_ss_raidenpou, ef_ss_raidenpou_hit, ef_ss_raidenpou_cast | 物品 1000569×1 | （本職業） |
| 5478 | SS_AKUMUKESU | 消除惡夢 | 1 | 自己（Self）| ef_ss_akumukesu, 934 |  | （本職業） |
| 5487 | SS_KUNAIKUSSETSU | 飛刀 - 曲折 | 10 | 自己（Self）| ef_ss_kunaikussetsu, 986, 454 | 彈藥 Kunai | （本職業） |
| 5484 | SS_FUUMAKOUCHIKU | 風魔飛鏢–構築 | 10 | 地面（Ground）| ef_ss_fuumakouchiku, 986, 454 | 彈藥 Kunai | （本職業） |
| 5482 | SS_KAGEGISSEN | 詭影閃光 | 10 | 敵人（Attack）| ef_ss_kagegissen, ef_ss_kagegissen_hit, 454 |  | （本職業） |
| 5491 | SS_KINRYUUHOU | 金龍砲 | 10 | 敵人（Attack）| ef_ss_kinryuuhou, ef_ss_kinryuuhou_hit, 58 | 物品 1000568×1 | （本職業） |
| 5494 | SS_HITOUAKUMU | 飛刀 - 噩夢 | 1 | 自己（Self）| ef_ss_hitouakumu, 812 |  | （本職業） |
| 5493 | SS_KAGEAKUMU | 詭影 - 噩夢 | 1 | 自己（Self）| ef_ss_kageakumu, 812 |  | （本職業） |
| 5492 | SS_ANTENPOU | 暗戰砲 | 10 | 自己（Self）| ef_ss_antenpou, ef_cast_circle_violet | 物品 1000565×1 | （本職業） |
| 5495 | SS_ANKOKURYUUAKUMU | 暗黑龍 - 噩夢 | 1 | 自己（Self）| ef_ss_ankokuryuuakumu, 812 |  | （本職業） |

## Shiranui（4305）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5479 | SS_SHINKIROU | 海市蜃樓 | 1 | 地面（Ground）| 1774, 2373 |  | Shinkiro（4304） |
| 5488 | SS_SEKIENHOU | 火焰砲 | 10 | 敵人（Attack）| ef_ss_sekienhou, ef_cast_circle_red | 物品 1000566×1 | Shinkiro（4304） |
| 5477 | SS_SHIMIRU | 滲透 | 5 | 敵人（Attack）| ef_ss_shimiru |  | Shinkiro（4304） |
| 5485 | SS_KUNAIWAIKYOKU | 飛刀–扭曲 | 10 | 地面（Ground）| ef_ss_kunaiwaikyoku, 986, 454 | 彈藥 Kunai | Shinkiro（4304） |
| 5480 | SS_KAGEGARI | 詭影狩獵 | 10 | 地面（Ground）| ef_ss_kagegari |  | Shinkiro（4304） |
| 5499 | SS_FOUR_CHARM | 四色符 | 1 | 自己（Self）| ef_ss_four_charm |  | Shinkiro（4304） |
| 5489 | SS_REIKETSUHOU | 冷焰砲 | 10 | 地面（Ground）| ef_ss_reiketsuhou, ef_cast_circle_blue | 物品 1000567×1 | Shinkiro（4304） |
| 5476 | SS_TOKEDASU | 致命融化 | 5 | 地面（Ground）| ef_ss_tokedasu |  | Shinkiro（4304） |
| 5486 | SS_KUNAIKAITEN | 飛刀 - 旋轉 | 5 | 自己（Self）| ef_ss_kunaikaiten | 彈藥 Kunai | Shinkiro（4304） |
| 5483 | SS_FUUMASHOUAKU | 風魔飛鏢–掌握 | 10 | 地面（Ground）| ef_ss_fuumashouaku, 986, 454 | 彈藥 Kunai | Shinkiro（4304） |
| 5481 | SS_KAGENOMAI | 詭影舞動 | 10 | 自己（Self）| ef_ss_kagenomai, 454 |  | Shinkiro（4304） |
| 5490 | SS_RAIDENPOU | 雷電砲 | 10 | 敵人（Attack）| ef_ss_raidenpou, ef_ss_raidenpou_hit, ef_ss_raidenpou_cast | 物品 1000569×1 | Shinkiro（4304） |
| 5478 | SS_AKUMUKESU | 消除惡夢 | 1 | 自己（Self）| ef_ss_akumukesu, 934 |  | Shinkiro（4304） |
| 5487 | SS_KUNAIKUSSETSU | 飛刀 - 曲折 | 10 | 自己（Self）| ef_ss_kunaikussetsu, 986, 454 | 彈藥 Kunai | Shinkiro（4304） |
| 5484 | SS_FUUMAKOUCHIKU | 風魔飛鏢–構築 | 10 | 地面（Ground）| ef_ss_fuumakouchiku, 986, 454 | 彈藥 Kunai | Shinkiro（4304） |
| 5482 | SS_KAGEGISSEN | 詭影閃光 | 10 | 敵人（Attack）| ef_ss_kagegissen, ef_ss_kagegissen_hit, 454 |  | Shinkiro（4304） |
| 5491 | SS_KINRYUUHOU | 金龍砲 | 10 | 敵人（Attack）| ef_ss_kinryuuhou, ef_ss_kinryuuhou_hit, 58 | 物品 1000568×1 | Shinkiro（4304） |
| 5494 | SS_HITOUAKUMU | 飛刀 - 噩夢 | 1 | 自己（Self）| ef_ss_hitouakumu, 812 |  | Shinkiro（4304） |
| 5493 | SS_KAGEAKUMU | 詭影 - 噩夢 | 1 | 自己（Self）| ef_ss_kageakumu, 812 |  | Shinkiro（4304） |
| 5492 | SS_ANTENPOU | 暗戰砲 | 10 | 自己（Self）| ef_ss_antenpou, ef_cast_circle_violet | 物品 1000565×1 | Shinkiro（4304） |
| 5495 | SS_ANKOKURYUUAKUMU | 暗黑龍 - 噩夢 | 1 | 自己（Self）| ef_ss_ankokuryuuakumu, 812 |  | Shinkiro（4304） |

## Night Watch（4306）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5401 | NW_P_F_I | P.F.I | 10 | 被動（Passive）|  |  | （本職業） |
| 5402 | NW_GRENADE_MASTERY | 榴彈精通 | 10 | 被動（Passive）|  |  | （本職業） |
| 5403 | NW_INTENSIVE_AIM | 專注瞄準 | 1 | 自己（Self）| ef_nw_intensive_aim |  | （本職業） |
| 5414 | NW_HIDDEN_CARD | 王牌出手 | 10 | 自己（Self）| ef_nw_hidden_card, 840 |  | （本職業） |
| 5410 | NW_BASIC_GRENADE | 初階手榴彈 | 5 | 地面（Ground）| ef_nw_basic_grenade, 830 | 物品 1000564×1 | （本職業） |
| 5404 | NW_GRENADE_FRAGMENT | 榴彈碎片 | 7 | 自己（Self）| ef_nw_grenade_fragment |  | （本職業） |
| 5405 | NW_THE_VIGILANTE_AT_NIGHT | 夜裡的警惕 | 5 | 自己（Self）| ef_nw_the_vigilante_at_night, 2367 | 彈藥 Bullet；武器 Gatling, Shotgun | （本職業） |
| 5406 | NW_ONLY_ONE_BULLET | 獨一槍彈 | 5 | 敵人（Attack）| ef_nw_only_one_bullet, ef_nw_only_one_bullet_hit, 2367 | 彈藥 Bullet；武器 Revolver, Rifle | （本職業） |
| 5407 | NW_SPIRAL_SHOOTING | 螺旋射擊 | 5 | 敵人（Attack）| ef_nw_spiral_shooting, 2367 | 彈藥 Bullet；武器 Grenade, Rifle | （本職業） |
| 5408 | NW_MAGAZINE_FOR_ONE | 梅格競直擊 | 5 | 敵人（Attack）| ef_nw_magazine_for_one, 2367 | 彈藥 Bullet；武器 Revolver, Gatling | （本職業） |
| 5409 | NW_WILD_FIRE | 曠野之火 | 5 | 地面（Ground）| ef_nw_wild_fire, 2367 | 彈藥 Bullet；武器 Shotgun, Grenade | （本職業） |
| 5411 | NW_HASTY_FIRE_IN_THE_HOLE | 洞中急火 | 5 | 地面（Ground）| 830 | 物品 1000564×3 | （本職業） |
| 5500 | NW_WILD_SHOT | 狂野射擊 | 5 | 敵人（Attack）| ef_nw_wild_shot, ef_nw_wild_shot_hit, ef_nw_wild_shot_cast | 彈藥 Bullet；武器 Rifle, Revolver | （本職業） |
| 5501 | NW_MIDNIGHT_FALLEN | 午夜殞落 | 5 | 地面（Ground）| ef_nw_midnight_fallen, ef_nw_midnight_fallen_cast | 彈藥 Bullet；武器 Shotgun, Gatling, Grenade | （本職業） |
| 5412 | NW_GRENADES_DROPPING | 落空手榴彈 | 5 | 地面（Ground）| ef_nw_grenades_dropping, 830 | 物品 1000564×15 | （本職業） |
| 5413 | NW_AUTO_FIRING_LAUNCHER | 自動射擊發射器 | 5 | 自己（Self）| ef_nw_auto_firing_launcher, 830 |  | （本職業） |
| 5415 | NW_MISSION_BOMBARD | 任務轟炸機 | 10 | 地面（Ground）| ef_nw_mission_bombard_hit, 840 | 物品 1000564×15 | （本職業） |

## Hyper Novice（4307）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5449 | HN_SELFSTUDY_TATICS | 自學策略 | 10 | 被動（Passive）|  |  | （本職業） |
| 5450 | HN_SELFSTUDY_SOCERY | 自學魔法 | 10 | 被動（Passive）|  |  | （本職業） |
| 5451 | HN_DOUBLEBOWLINGBASH | 雙重怪物互擊 | 10 | 敵人（Attack）| ef_hn_doublebowlingbash, 12 |  | （本職業） |
| 5453 | HN_SHIELD_CHAIN_RUSH | 連續盾擊衝撞 | 10 | 敵人（Attack）| ef_hn_shield_chain_rush, 58 | 武器 Shield；狀態 Shield | （本職業） |
| 5455 | HN_METEOR_STORM_BUSTER | 隕石術猛擊 | 10 | 地面（Ground）| ef_hn_meteor_storm_buster, ef_cast_circle_red |  | （本職業） |
| 5456 | HN_JUPITEL_THUNDER_STORM | 雷鳴術風暴 | 10 | 敵人（Attack）| ef_hn_jupitel_thunder_storm, ef_cast_circle_yellow |  | （本職業） |
| 5457 | HN_JACK_FROST_NOVA | 新霜凍術 | 10 | 地面（Ground）| 1446, 1449 |  | （本職業） |
| 5458 | HN_HELLS_DRIVE | 地獄毀滅 | 10 | 自己（Self）| ef_hn_hells_drive, 1709 |  | （本職業） |
| 5452 | HN_MEGA_SONIC_BLOW | 巨型音速投擲 | 10 | 敵人（Attack）| ef_hn_mega_sonic_blow |  | （本職業） |
| 5454 | HN_SPIRAL_PIERCE_MAX | 螺旋擊刺Max | 10 | 敵人（Attack）| ef_hn_spiral_pierce_max, 502 |  | （本職業） |
| 5459 | HN_GROUND_GRAVITATION | 地面重力 | 10 | 自己（Self）| 9, 12 |  | （本職業） |
| 5460 | HN_NAPALM_VULCAN_STRIKE | 念力連擊攻擊 | 10 | 敵人（Attack）| ef_hn_napalm_vulcan_strike, 58 |  | （本職業） |
| 5461 | HN_BREAKINGLIMIT | 突破極限 | 1 | 自己（Self）| ef_hn_breakinglimit, 2369 |  | （本職業） |
| 5462 | HN_RULEBREAK | 突破規矩 | 1 | 自己（Self）| ef_hn_rulebreak, 2369 |  | （本職業） |
| 5505 | HN_OVERCOMING_CRISIS | 征服危機 | 5 | 自己（Self）| ef_hn_overcoming_crisis |  | （本職業） |

## Spirit Handler（4308）

| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |
|---|---|---|---|---|---|---|---|
| 5433 | SH_MYSTICAL_CREATURE_MASTERY | 靈物互動 | 10 | 被動（Passive）|  |  | （本職業） |
| 5435 | SH_CHUL_HO_SONIC_CLAW | 鐵虎空心爪 | 7 | 敵人（Attack）| ef_sh_chul_ho_sonic_claw |  | （本職業） |
| 5439 | SH_KI_SUL_WATER_SPRAYING | 神龜灑水砲 | 7 | 自己（Self）| ef_sh_ki_sul_water_spraying, 58 |  | （本職業） |
| 5444 | SH_COLORS_OF_HYUN_ROK | 玄鹿五色角 | 7 | 自己（Self）| ef_sh_colors_of_hyun_rok, 58 |  | （本職業） |
| 5506 | SH_CHUL_HO_BATTERING | 鐵虎亂舞 | 7 | 敵人（Attack）| ef_sh_chul_ho_battering, ef_sh_chul_ho_battering_hit, ef_sh_chul_ho_battering_cast |  | （本職業） |
| 5436 | SH_HOWLING_OF_CHUL_HO | 鐵虎咆哮 | 7 | 自己（Self）| ef_sh_howling_of_chul_ho, 840 |  | （本職業） |
| 5440 | SH_MARINE_FESTIVAL_OF_KI_SUL | 神龜海洋慶典 | 5 | 自己（Self）| ef_sh_marine_festival_of_ki_sul, 845 |  | （本職業） |
| 5441 | SH_SANDY_FESTIVAL_OF_KI_SUL | 神龜沙雕節 | 5 | 自己（Self）| ef_sh_sandy_festival_of_ki_sul, 842 |  | （本職業） |
| 5445 | SH_HYUN_ROKS_BREEZE | 玄鹿葉風 | 7 | 地面（Ground）| 841 |  | （本職業） |
| 5437 | SH_HOGOGONG_STRIKE | 虎高空亂打 | 7 | 自己（Self）| ef_sh_hogogong_strike, 840 |  | （本職業） |
| 5442 | SH_KI_SUL_RAMPAGE | 神龜劇烈震盪 | 7 | 自己（Self）| ef_sh_ki_sul_rampage, 831 |  | （本職業） |
| 5446 | SH_HYUN_ROK_CANNON | 玄鹿砲 | 7 | 敵人（Attack）| ef_sh_hyun_rok_cannon, 841 |  | （本職業） |
| 5507 | SH_HYUN_ROK_SPIRIT_POWER | 玄鹿靈力釋放 | 7 | 敵人（Attack）| ef_sh_hyun_rok_spirit_power, ef_sh_hyun_rok_spirit_power_hit, ef_sh_hyun_rok_spirit_power_cast |  | （本職業） |
| 5434 | SH_COMMUNE_WITH_CHUL_HO | 靈物交流: 鐵虎 | 1 | 被動（Passive）|  |  | （本職業） |
| 5438 | SH_COMMUNE_WITH_KI_SUL | 靈物交流: 神龜 | 1 | 被動（Passive）|  |  | （本職業） |
| 5443 | SH_COMMUNE_WITH_HYUN_ROK | 靈物交流: 玄鹿 | 1 | 被動（Passive）|  |  | （本職業） |
| 5447 | SH_TEMPORARY_COMMUNION | 急速交流 | 5 | 自己（Self）| ef_sh_temporary_communion, 2367 |  | （本職業） |
| 5448 | SH_BLESSING_OF_MYSTICAL_CREATURES | 靈物祝福 | 5 | 敵人＋隊友（Support）| ef_sh_blessing_of_mystical_creatures, 2367 |  | （本職業） |
