#!/usr/bin/env python3
"""Skill test cases that respect each skill's preconditions (round 3).

The earlier sweep (tools/testing/skill_sweep_list.py) cast every skill with
the skill_db Requires it knew about, but not the rules that live in code or
in the target: a warg ridden rather than walked, an undead target for Heal,
a fresh cell for each trap, an ally that is itself on a Mado Gear, and so
on. This generator writes one case per (first job, skill, target) with:

  * job, skill id, aegis name, twRO name;
  * target kind (enemy / self / ally / ground / trap / passive) and, where it
    matters, the monster (race, element, boss or not, size);
  * the exact setup: weapon and ammo item (twRO items only), State setup
    (falcon, warg, riding, Mado Gear, cart), catalysts, spheres, the skill
    that gives a required status, party ally, GM commands before and after;
  * the evidence that means it worked (server answer, effect IDs, status
    icon, skill unit, number) and the fail causes that mean the setup, not
    the client, is wrong;
  * the rathena code that holds a condition (skill.cpp case lines and the
    skill's own file under src/map/skills/), and whether the case models it.

Sources (all read only): appearance_db.json (twRO skill tree, names, effect
IDs from roBrowserLegacy SkillEffect.js), rathena db/re/skill_db.yml,
db/re/item_db_*.yml, db/re/mob_db.yml, db/re/status.yml, src/map/skill.cpp,
src/map/skills/**, roBrowserLegacy src/DB/Status/StatusConst.js, the twRO
item table (build/ui_partials.tsv rows "item"), and the ledger notes
(docs/4-status/43-testing/431-skill-ledger-notes.tsv) for rules found in earlier rounds.

  python tools/skill_cases/gen_skill_cases.py            # defaults below
  python tools/skill_cases/gen_skill_cases.py --summary  # counts per job as Markdown
"""
from __future__ import annotations

import argparse
import csv
import glob
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
sys.path.insert(0, os.path.join(ROOT, "tools", "testing"))
import skill_sweep_list as sl  # noqa: E402  (parse_yaml, load_items, wearable, cast_on, JOB_KEY, ...)

# ------------------------------------------------------------------ monsters
# rathena db/re/mob_db.yml, all Ai 06 (do not move, do not attack back).
MOBS = {
    2410: "DUMMY_100 (Formless, Neutral 1, Medium, Boss: status immune)",
    2938: "MM_MAGIC_SEAL (Formless, Neutral 1, Large, not Boss)",
    2035: "NIHILITY_ZEM (Insect, Earth 1, Small, not Boss)",
    2014: "DRACO_EGG (Dragon, Earth 4, Medium, not Boss)",
    21069: "S_DUMMY_100_ANIMAL (Brute, Neutral 1, Medium, Boss)",
    21070: "S_DUMMY_100_HUMAN (Demihuman, Neutral 1, Medium, Boss)",
    21072: "S_DUMMY_100_FISH (Fish, Neutral 1, Medium, Boss)",
    21073: "S_DUMMY_100_DEMON (Demon, Neutral 1, Medium, Boss)",
    21076: "S_DUMMY_100_UNDEAD (Undead race, Neutral 1, Medium, Boss)",
    21086: "S_DUMMY_100_UNDEAD2 (Formless, Undead 1, Medium, Boss)",
    21064: "S_DUMMY_100_SMALL (Formless, Neutral 1, Small, Boss)",
    21066: "S_DUMMY_100_LARGE (Formless, Neutral 1, Large, Boss)",
}
DEFAULT_MOB = 2410
NON_BOSS_MOB = 2938
# Race named in a skill file (tstatus->race == RC_X) -> a dummy of that race.
RACE_MOB = {"RC_BRUTE": 21069, "RC_INSECT": 2035, "RC_FISH": 21072, "RC_DEMIHUMAN": 21070, "RC_DEMON": 21073,
            "RC_DRAGON": 2014, "RC_PLAYER_DORAM": 21069}

# Option bits, rathena src/map/status.hpp enum e_option (OPTION_FALCON 0x10,
# OPTION_RIDING 0x20, OPTION_WUG 0x100000, OPTION_WUGRIDER 0x200000).
OPT_FALCON, OPT_WUG, OPT_WUGRIDER = 0x10, 0x100000, 0x200000

# How the client sweep sets a skill_db State up (ro_client skill_sweep_plan.cpp
# state_setup); here only for the case text. "Mado" etc. use @mount
# (rathena atcommand.cpp ACMD_FUNC(mount_peco)).
STATE_TEXT = {
    "Cart": "@cart 1（ACMD_FUNC(cart)）",
    "Falcon": "@option 0 0 16（OPTION_FALCON 0x10）",
    "Wug": "@option 0 0 1048576（OPTION_WUG 0x100000）",
    "Riding": "@mount（騎士、十字軍騎鳥；ACMD_FUNC(mount_peco) 需要 KN_RIDING）",
    "Ridingdragon": "@mount（盧恩騎士騎龍；需要 RK_DRAGONTRAINING）",
    "Mado": "@mount（機匠騎魔導機甲；pc_setmadogear）",
    "Ridingwug": "@mount（遊俠騎狼；需要 RA_WUGRIDER）",
    "Shield": "裝備盾牌",
    "Recover_Weight_Rate": "負重低於 50%（#lightbag：@itemreset）",
    "Move_Enable": "角色可以移動（沒有被定身）",
    "Water": "站在水上或 SC_DELUGE 範圍內",
    "Elementalspirit": "先召喚精靈（SO_SUMMON_*）",
    "Elementalspirit2": "先召喚精靈並維持（SO_SUMMON_*）",
    "Sunstance": "先開太陽架式", "Moonstance": "先開月亮架式", "Starstance": "先開星星架式",
    "Universestance": "先開宇宙架式",
}

# Fail causes (rathena clif.hpp useskill_fail_cause) that say the setup was
# wrong, not the client.
SETUP_CAUSES = [
    "USESKILL_FAIL_SP_INSUFFICIENT", "USESKILL_FAIL_HP_INSUFFICIENT", "USESKILL_FAIL_STUFF_INSUFFICIENT",
    "USESKILL_FAIL_THIS_WEAPON", "USESKILL_FAIL_REDJAMSTONE", "USESKILL_FAIL_BLUEJAMSTONE",
    "USESKILL_FAIL_WEIGHTOVER", "USESKILL_FAIL_HOLYWATER", "USESKILL_FAIL_ARROW", "USESKILL_FAIL_NEED_OTHER_SKILL",
    "USESKILL_FAIL_NEED_HELPER", "USESKILL_FAIL_MADOGEAR", "USESKILL_FAIL_MADOGEAR_RIDE", "USESKILL_FAIL_NEED_ITEM",
    "USESKILL_FAIL_NEED_EQUIPMENT", "USESKILL_FAIL_COMBOSKILL", "USESKILL_FAIL_SPIRITS", "USESKILL_FAIL_EXPLOSIONSPIRITS",
    "USESKILL_FAIL_NEED_EQUIPPED_WEAPON_CLASS", "USESKILL_FAIL_NEED_WEAPON", "USESKILL_FAIL_NEED_PARTY",
    "USESKILL_FAIL_CART", "USESKILL_FAIL_AP_INSUFFICIENT", "USESKILL_FAIL_TOTARGET", "USESKILL_FAIL_POS",
    "USESKILL_FAIL_SUMMON", "USESKILL_FAIL_CONDITION", "USESKILL_FAIL_GC_WEAPONBLOCKING",
    "USESKILL_FAIL_NEED_TWINSKILL",
]

# Curated cases: rules that live in rathena code (or in the target), each
# checked in the source named in "src". Keys:
#   setup / cleanup  commands before the cast / after the row ("@..." GM
#                    command as the hero, "#cmd \"SkillAlly\" ..." as the
#                    ally, "#fresh" leave the map and come back so earlier
#                    skill units are gone, battle_config clear_skills_on_warp,
#                    pc.cpp pc_setpos; "#lightbag" @itemreset when over 50%;
#                    "#stay_dead" the --sweep-partner ally gets no @alive until
#                    the row's cleanup, told in party chat, for skills on a
#                    dead party member such as WM_DEADHILLHERE; "#pre_skill
#                    <id> mob" casts skill <id> on the row's monster before the
#                    row's own skill (IQ_*; several lines go in order, 1.5 s
#                    apart: IQ_FIRST_BRAND then IQ_SECOND_* for IQ_THIRD_*); "#pick_list <item>" answers the
#                    item or making list a cast opened with that item, before
#                    the row's cast when a "#skill" pre-cast opened it
#                    (GC_POISONINGWEAPON for GC_VENOMPRESSURE), else after)
#   mob              the monster to cast on
#   cast_on          override the target kind
#   runnable False   cannot be set up with one hero and one ally; why
#   models           the code condition this case satisfies
OVERRIDES: dict[str, dict] = {
    # ---- Hunter / Ranger / Windhawk
    "RA_WUGDASH": {"setup": ["@option 0 0 2097152"], "cleanup": ["@option 0 0 0"],
                   "models": "要騎狼（pc_isridingwug）", "src": "src/map/skill.cpp:8796 skill_check_condition_castbegin RA_WUGDASH；src/map/skills/archer/wargdash.cpp:29"},
    "RA_WUGSTRIKE": {"setup": ["@option 0 0 1048576"], "cleanup": ["@option 0 0 0"],
                     "models": "要帶狼或騎狼（pc_iswug / pc_isridingwug）", "src": "src/map/skill.cpp:8784"},
    "RA_WUGRIDER": {"setup": ["@option 0 0 1048576"], "cleanup": ["@option 0 0 0"],
                    "models": "要帶狼且沒騎、沒帶鷹（或學了 WH_HAWK_M）", "src": "src/map/skill.cpp:8790；src/map/skills/archer/wargrider.cpp:16"},
    "RA_WUGMASTERY": {"setup": ["@option 0 0 0"], "cleanup": ["@option 0 0 0"],
                      "models": "不能帶鷹（除非學了 WH_HAWK_M）、不能騎狼；施放後切換帶狼", "src": "src/map/skill.cpp:8778；src/map/skills/archer/wargmastery.cpp:16"},
    "WH_HAWK_M": {"setup": ["@option 0 0 16"], "cleanup": ["@option 0 0 0"],
                  "models": "要帶鷹（pc_isfalcon），身上要有 Hawk_Pipe", "src": "src/map/skills/archer/hawkmastery.cpp:16"},
    "HT_POWER": {"mob": 2035, "models": "AC_DOUBLE 之後的 SC_COMBO；目標要是動物、昆蟲或杜蘭族",
                 "src": "src/map/skill.cpp:8555；src/map/skills/archer/beaststrafing.cpp:14"},
    # ---- Mechanic / Meister
    "NC_REPAIR": {"cast_on": "ally",
                  # #mount needs NC_MADOLICENCE learned (pc.cpp:11346 pc_setmadogear),
                  # which the ally does not have; @option sets OPTION_MADOGEAR
                  # 0x400000 directly (pc_setoption starts SC_MADOGEAR).
                  "setup": ['#jobchange "SkillAlly" 4058', '#option "SkillAlly" 0 0 4194304'],
                  # the gear the job change took off (ALLY_GEAR below)
                  "cleanup": ['#option "SkillAlly" 0 0 0', '#jobchange "SkillAlly" 4',
                              "#ally_equip 1601 2101 2301 2220 24000"],
                  "models": "目標要是騎著魔導機甲的玩家", "src": "src/map/skills/merchant/repair.cpp:21"},
    # The list holds the IG_ELEMENT items carried (clif.cpp:19733); none -> fail cause 0 (clif.cpp:19751).
    "NC_MAGICDECOY": {"expect_extra": "menu", "setup": ["@item 6360 3"], "models": "伺服器回一個材料清單（clif_magicdecoy_list），清單出現就算成功",
                      "src": "src/map/skills/merchant/fawmagicdecoy.cpp:16"},
    # ---- Acolyte line, targets
    "AL_HEAL": {"mob": 21086, "models": "對魔物施放時目標要是不死屬性或不死種族才會造成傷害", "src": "src/map/skill.cpp:4416-4421 skill_castend_damage_id AL_HEAL（battle_check_undead 時改走傷害）"},
    "PR_TURNUNDEAD": {"mob": 21086, "models": "目標要是不死屬性或不死種族", "src": "src/map/skills/acolyte/turnundead.cpp:14"},
    "PR_BENEDICTIO": {"runnable": False, "why": "兩側要各有一名服事系隊友（skill_check_pc_partner 至少 2 人）",
                      "src": "src/map/skill.cpp:8545"},
    "ALL_RESURRECTION": {"runnable": False, "why": "目標要是死亡的玩家；隊友 client 死亡後會自動 @alive",
                         "src": "src/map/skills/acolyte/resurrection.cpp:35"},
    "SA_CASTCANCEL": {"runnable": False, "why": "要在自己詠唱中施放（ud.skilltimer）", "src": "src/map/skill.cpp:8374"},
    "SO_SPELLFIST": {"runnable": False, "why": "要在 MG_FIREBOLT/COLDBOLT/LIGHTNINGBOLT 詠唱中施放", "src": "src/map/skill.cpp:8368"},
    "SA_SPELLBREAKER": {"runnable": False, "why": "目標要正在詠唱；假人不詠唱", "src": "src/map/skills/mage/spellbreaker.cpp:29"},
    "RG_GRAFFITI": {"setup": ["#fresh"], "models": "地圖上不能已有自己的塗鴉", "src": "src/map/skill.cpp:8362"},
    "AL_HOLYWATER": {"runnable": False, "why": "要站在水上（State Water）且身上有空瓶", "src": "src/map/skill.cpp:9083"},
    "WZ_WATERBALL": {"runnable": False, "why": "要站在水上或 SC_DELUGE 範圍（State Water）", "src": "src/map/skill.cpp:9083"},
    "SM_PROVOKE": {"mob": NON_BOSS_MOB, "models": "目標不能是 Boss（狀態免疫）或不死", "src": "src/map/skills/swordman/provoke.cpp:23"},
    "AS_CLOAKING": {"models": "Lv 3 以下要貼牆；@allskill 是滿級，不受影響", "src": "src/map/skill.cpp:8380"},
}
# Soul links: the target must be a player of the linked class (rathena
# status.cpp status_change_start SC_SPIRIT, target_class per SL_*; SL_HIGH a
# transcendent first class under base level 70). The ally changes job first.
SOUL_LINK_JOB = {"SL_ALCHEMIST": 18, "SL_ASSASIN": 12, "SL_BARDDANCER": 19, "SL_BLACKSMITH": 10, "SL_CRUSADER": 14,
                 "SL_HUNTER": 11, "SL_KNIGHT": 7, "SL_MONK": 15, "SL_PRIEST": 8, "SL_ROGUE": 17, "SL_SAGE": 16,
                 "SL_SOULLINKER": 4049, "SL_STAR": 4047, "SL_SUPERNOVICE": 23, "SL_WIZARD": 9}
ALLY_JOB = 4  # SkillAlly's own job (Acolyte), put back after
# What SkillAlly wears (434-skill-cases.md round 4; 436-skill-cases-roserver.md 1.1):
# Rod, Guard, Cotton Shirt, Hat, Shadow Armor. @jobchange takes off what the
# new job cannot wear (rathena pc.cpp pc_jobchange 10985-10990), so the
# cleanup has the partner put it on again ("#ally_equip", skill_sweep.cpp
# Partner::step); round 3 lost the Rod and SOA_TALISMAN_* failed after SL_*.
ALLY_GEAR = "#ally_equip 1601 2101 2301 2220 24000"
for _aegis, _job in SOUL_LINK_JOB.items():
    OVERRIDES[_aegis] = {"cast_on": "ally", "setup": [f'#jobchange "SkillAlly" {_job}'],
                         "cleanup": [f'#jobchange "SkillAlly" {ALLY_JOB}', ALLY_GEAR],
                         "models": f"目標要是職業 {_job} 的玩家", "src": "src/map/status.cpp:10567 status_change_start SC_SPIRIT"}
OVERRIDES["SL_HIGH"] = {"cast_on": "ally", "setup": ['#jobchange "SkillAlly" 4002', '#blvl "SkillAlly" -40'],
                        "cleanup": ['#blvl "SkillAlly" 40', f'#jobchange "SkillAlly" {ALLY_JOB}', ALLY_GEAR],
                        "models": "目標要是進階一轉、Base Lv 70 以下", "src": "src/map/status.cpp:10618 SC_SPIRIT SL_HIGH"}
# Kaite: the target is the caster, a Soul Linker, the spouse or child
# (skills/taekwon/kaite.cpp:18). Kaizel, Kaahi and Kaupe have no such check
# in rathena (StatusSkillImpl), so they keep the default targets.
for _aegis in ("SL_KAITE",):
    OVERRIDES[_aegis] = {"cast_on": "ally", "setup": ['#jobchange "SkillAlly" 4049'],
                         "cleanup": [f'#jobchange "SkillAlly" {ALLY_JOB}', ALLY_GEAR],
                         "models": "目標要是自己、靈媒或配偶；這裡讓隊友轉成靈媒", "src": "src/map/skills/taekwon/kaite.cpp:18"}

# ---------------------------------------------------------------- round 4
# Skills whose only answer is a window, a summon, spheres or a move (no
# SkillEffect.js row to wait for). expect.extra tells skill_sweep.py
# case_verdict what counts: "menu" a list or window came (the sweep's
# "cancelled a skill menu" after the row, or the server's success), "ok" the
# server's success (ZC_USE_SKILL / the skill's own packet) is all there is.
UI_SKILLS = {
    # window or list
    "MC_VENDING": "menu", "MC_CHANGECART": "ok", "MC_CARTDECORATE": "menu", "AC_MAKINGARROW": "menu",
    "SA_CREATECON": "menu", "SA_AUTOSPELL": "menu", "SO_EL_ANALYSIS": "menu", "MC_IDENTIFY": "menu",
    "AM_PHARMACY": "menu", "WS_WEAPONREFINE": "menu", "BS_REPAIRWEAPON": "menu", "AL_TELEPORT": "menu",
    "TK_MISSION": "ok",
    # summon or spheres drawn as a unit, not an effect
    "SO_SUMMON_AGNI": "ok", "SO_SUMMON_AQUA": "ok", "SO_SUMMON_VENTUS": "ok", "SO_SUMMON_TERA": "ok",
    "BO_CREEPER": "ok", "MO_CALLSPIRITS": "ok",
    # a move, a random skill, a removal: the server's answer is the evidence
    "TF_BACKSLIDING": "ok", "SA_ABRACADABRA": "ok", "RG_CLEANER": "ok", "RG_FLAGGRAFFITI": "ok",
    "AL_RUWACH": "ok", "AB_EXPIATIO": "ok", "ABC_FROM_THE_ABYSS": "ok",
}
UI_WHY = {
    "MC_VENDING": "開店視窗（clif_openvendingreq，skills/merchant/skill_vending.cpp:31）",
    "MC_CARTDECORATE": "手推車造型選單（clif_SelectCart，skills/merchant/decoratecart.cpp:16）",
    "MC_CHANGECART": "client 自己的換車選擇；伺服器只回 clif_skill_nodamage（skills/merchant/changecart.cpp:11）",
    "MC_IDENTIFY": "鑑定清單（clif_item_identify_list）",
    "WS_WEAPONREFINE": "精煉清單（clif_item_refine_list，src/map/clif.cpp:7259）",
    "BS_REPAIRWEAPON": "修理清單（clif_item_repair_list，src/map/clif.cpp:7193）",
    "AM_PHARMACY": "製藥清單（clif_skill_produce_mix_list）",
}
for _aegis, _kind in UI_SKILLS.items():
    OVERRIDES.setdefault(_aegis, {})["expect_extra"] = _kind
# Items the window needs before it lists anything (twRO items).
OVERRIDES["MC_IDENTIFY"].update({
    # @item2 <id> <amount> <identify 0> ...: an unidentified Knife.
    "setup": ["@item2 1201 1 0 0 0 0 0 0 0"],
    "models": "背包要有未鑑定物品，鑑定清單才有東西", "src": "src/map/clif.cpp clif_item_identify_list"})
OVERRIDES["WS_WEAPONREFINE"].update({
    # A Knife (weapon level 1) not worn, and Phracon for level-1 weapons.
    "setup": ["@item 1201 1", "@item 1010 5"],
    "models": "背包要有沒穿的武器和對應精煉石（1 級武器用 Phracon 1010）", "src": "src/map/clif.cpp:7269-7281"})
OVERRIDES["AM_PHARMACY"].update({
    # Red Potion: Potion Creation Guide 7144 (kept), Red Herb 507, Empty Potion Bottle 1093.
    "setup": ["@item 7144 1", "@item 507 3", "@item 1093 3"],
    "models": "要有製藥手冊和材料，清單才有東西", "src": "db/re/produce_db.txt:329-330"})
OVERRIDES["BS_REPAIRWEAPON"].update({
    "cast_on": "ally",
    # A broken (attribute 1) Knife in the ally's bag; the hero's repair materials.
    "setup": ['#item2 "SkillAlly" 1201 1 1 0 1 0 0 0 0', "@item 1002 5", "@item 998 5", "@item 999 5", "@item 756 5"],
    "models": "目標玩家背包要有損壞的物品；對魔物施放什麼都不做", "src": "src/map/clif.cpp:7193-7221；skills/blacksmith"})
# Party songs and party buffs: the hero's party with the ally in it is made
# only by the runner that has the ally (skill_sweep_parallel.py split_jobs
# sends a case whose setup names the ally there).
PARTY_SKILLS = ("TR_JAWAII_SERENADE", "TR_MUSICAL_INTERLUDE", "TR_PRON_MARCH", "BO_THE_WHOLE_PROTECTION")
for _aegis in PARTY_SKILLS:
    OVERRIDES.setdefault(_aegis, {}).update({
        "setup": ['#heal "SkillAlly"'],
        "models": "隊伍裡有隊友才會對隊員送效果（獨自施放只有 sc_start，沒有 clif_skill_nodamage）",
        "src": "src/map/skills/*/jawaiiserenade.cpp:16；thewholeprotection.cpp:20-28"})
# skill_nocast_db.txt (db/re/skill_nocast_db.txt; src/map/skill.cpp:853-860):
# flag 1 not on a normal map -> a PvP map; flag 3 (normal and PvP) -> GvG.
NOCAST_MAP = {"WM_GLOOMYDAY": "pvp", "WM_SIRCLEOFNATURE": "pvp", "WM_LULLABY_DEEPSLEEP": "pvp", "SC_MANHOLE": "pvp",
              "EM_ACTIVITY_BURN": "pvp", "SO_ARRULLO": "pvp", "TR_ROKI_CAPRICCIO": "pvp",
              "TR_NIPELHEIM_REQUIEM": "pvp", "DC_UGLYDANCE": "pvp", "DC_DONTFORGETME": "pvp", "KO_KYOUGAKU": "gvg",
              # Round 4 found these too once the instrument was right (BD_ENCORE replays
              # BA_DISSONANCE, which is flag 1).
              "BA_DISSONANCE": "pvp", "BD_ENCORE": "pvp", "CG_HERMODE": "gvg"}
for _aegis, _map in NOCAST_MAP.items():
    OVERRIDES.setdefault(_aegis, {}).update({
        "map": _map, "models": f"skill_nocast_db 不准在一般地圖用，改在{'PvP' if _map == 'pvp' else 'GvG'} 地圖測",
        "src": "db/re/skill_nocast_db.txt；src/map/skill.cpp:853-860"})
# Elemental skills: the summon has a cast time (skill_db SO_SUMMON_AGNI
# FixedCastTime 2000); cast it first and wait (each setup line waits 1.2 s).
for _aegis in ("SO_EL_ACTION", "SO_EL_CURE", "SO_EL_CONTROL", "SO_ELEMENTAL_SHIELD"):
    OVERRIDES.setdefault(_aegis, {}).update({
        "summon_first": True, "models": "要先有召喚出來的精靈；召喚有 2 秒固定詠唱，等召喚結果再施放",
        "src": "src/map/skill.cpp skill_check_condition_castbegin（sd->ed）"})
OVERRIDES["SR_POWERVELOCITY"] = {"cast_on": "ally", "models": "把自己的氣球分給隊友，目標要是玩家",
                                 "src": "src/map/skills/acolyte/powervelocity.cpp"}
# The ally client gets up at once when it dies (skill_sweep.cpp Partner::step
# says @alive), so a dead player target cannot be held for the cast.
OVERRIDES["WM_DEADHILLHERE"] = {"runnable": False,
                                "why": "目標要是死亡的玩家；隊友 client 死了會立刻 @alive（ro_client skill_sweep.cpp Partner::step），撐不到施放",
                                "src": "src/map/skills/*/deadhillhere.cpp（status_isdead）"}
OVERRIDES["WL_SIENNAEXECRATE"] = {"mob": NON_BOSS_MOB, "retries": 2,
                                  "models": "目標不能狀態免疫（status_isimmune 直接 return，不回封包）；成功率 45+5×Lv+JobLv/4，失敗才回 fail",
                                  "src": "src/map/skills/mage/siennaexecrate.cpp:13-30"}
OVERRIDES["CG_SPECIALSINGER"] = {"runnable": False,
                                 "why": "只在身上有合奏後的 SC_ENSEMBLEFATIGUE 時才有反應，沒有就不回封包；合奏要兩名詩人／舞孃，這裡做不到",
                                 "src": "src/map/skills/archer/skilledspecialsinger.cpp:12-18"}
# ---- round 4: code conditions from the rathena source (paths under src/map/)
W = "@heal"  # a 1.2 s wait line in a case setup
def _ov(aegis, **kw):
    OVERRIDES.setdefault(aegis, {}).update(kw)
def _not(aegis, why, src):
    _ov(aegis, runnable=False, why=why, src=src)
# Support skills that only take players: the enemy case is dropped (cast on the ally).
for _a, _src in (("AM_CP_HELM", "skills/merchant/biochemicalhelm.cpp:17"), ("AM_CP_SHIELD", "skills/merchant"),
                 ("AM_CP_ARMOR", "skills/merchant"), ("AM_CP_WEAPON", "skills/merchant"),
                 ("CR_FULLPROTECTION", "skills/swordman/fullprotection.cpp:21"),
                 ("BO_ADVANCE_PROTECTION", "skills/merchant/advanceprotection.cpp:15"),
                 ("HP_ASSUMPTIO", "skills/acolyte/assumptio.cpp:17"), ("CD_REPARATIO", "skills/acolyte/reparatio.cpp:17"),
                 ("SO_STRIKING", "skills/mage/striking.cpp"), ("SU_FRESHSHRIMP", "status.yml:6571 BossResist"),
                 ("OB_OBOROGENSOU", "skills/ninja/moonlightfantasy.cpp"), ("PR_ASPERSIO", "skills/acolyte/aspersio.cpp"),
                 ("SH_BLESSING_OF_MYSTICAL_CREATURES", "skill.cpp:4736"), ("SP_SOULSHADOW", "status.cpp:10654")):
    _ov(_a, cast_on="ally", models="目標要是玩家（隊友穿著頭飾、盾、鎧甲、武器、影子鎧甲）", src=_src)
_ov("BO_ADVANCE_PROTECTION", setup=["@item 1000280 1"])
_ov("PR_ASPERSIO", setup=["@item 523 1"])
for _a in ("SOA_TALISMAN_OF_WARRIOR", "SOA_TALISMAN_OF_MAGICIAN", "SOA_TALISMAN_OF_FIVE_ELEMENTS"):
    _ov(_a, setup=["@item 1000563 10", "#ally_equip 1601"], models="目標玩家右手要有武器（隊友穿上 Rod）",
        src="skills/*/talismanofwarrior.cpp:21")
# Soul Linker / Soul Reaper self skills
for _a in ("SL_KAUPE", "SL_KAAHI", "SL_KAIZEL"):
    _ov(_a, cast_on="self", models="只能對自己、靈媒、配偶或小孩", src=f"skills/taekwon/{_a[3:].lower()}.cpp:18-20")
_ov("SP_KAUTE", cast_on="self", setup=["@soulball 5"], models="只能對自己或靈媒；要魂球", src="skills/taekwon/kaute.cpp:20；skill.cpp:9282")
_ov("SP_SOULREVOLVE", setup=["@soulball 5", '@useskill 2596 5 SkillAlly', W],
    models="目標身上要有靈魂狀態（先對隊友放 SP_SOULGOLEM）", src="skills/taekwon/soulrevolution.cpp:17")
for _a in ("SP_SOULFAIRY", "SP_SOULFALCON", "SP_SOULGOLEM"):
    _ov(_a, cast_on="ally", setup=["@soulball 5", "@useskill 2608 1 SkillAlly", W], cleanup=["@useskill 2608 1 SkillAlly"],
        models="只對玩家；目標已有別的靈魂就失敗，先用 SP_SOULREVOLVE 清掉", src="status.cpp:10653-10658；status.yml:7346")
_ov("SP_SOULDIVISION", cast_on="ally", setup=["@pvpon", '#killable "SkillAlly"', "@soulball 1"],
    cleanup=['#killable "SkillAlly"', "@pvpoff"], models="要 vs 地圖、目標是敵對玩家", src="skill.cpp:8946；skills/taekwon/souldivision.cpp")
_ov("SP_SOULEXPLOSION", cast_on="ally", setup=["@soulball 11", "@useskill 2597 1 SkillAlly", W, "@pvpon", '#killable "SkillAlly"'],
    cleanup=['#killable "SkillAlly"', "@pvpoff"], models="要 vs 地圖、目標有靈魂連結、10 顆魂球", src="skill.cpp:8946,9281；skills/taekwon/soulexplosion.cpp")
# Star Emperor: a vs map (skill.cpp:8946-8955)
for _a in ("SJ_NOVAEXPLOSING", "SJ_GRAVITYCONTROL", "SJ_STAREMPEROR", "SJ_BOOKOFCREATINGSTAR", "SJ_BOOKOFDIMENSION"):
    _ov(_a, setup=["@pvpon"], cleanup=["@pvpoff"], models="要在 vs 地圖（map_flag_vs）", src="src/map/skill.cpp:8946-8955")
# Targets
for _a, _mob, _n, _why, _src in (
        ("SM_PROVOKE", 2035, 0, "成功率 70+3×Lv+自身等級−目標等級；2938 是 140 級", "skills/swordman/provoke.cpp:28"),
        ("WL_WHITEIMPRISON", NON_BOSS_MOB, 0, "Boss 回 TOTARGET", "skills/mage/whiteimprison.cpp:19"),
        ("KO_GENWAKU", 2035, 3, "成功率 (45+5×Lv)−INT/10", "skills/ninja/illusionbewitch.cpp:28"),
        ("BA_PANGVOICE", NON_BOSS_MOB, 0, "Boss 回 TOTARGET", "unit.cpp:2248"),
        ("CG_TAROTCARD", NON_BOSS_MOB, 6, "Lv5 約 41% 成功", "skills/archer/tarotcardoffate.cpp"),
        ("ST_FULLSTRIP", 2035, 6, "卸裝有 BossResist；約 40%", "skill.cpp:2103"),
        ("TF_STEAL", 2014, 8, "要有掉落物、不能狀態免疫；每次約 25%", "pc.cpp:6832"),
        ("TF_POISON", 2035, 2, "2938 VIT 高、等級高，命中低", "skills/thief/envenom.cpp"),
        ("RG_STEALCOIN", 2035, 8, "不能是 Boss；約 24%", "skill.cpp:4664；skills/thief/mug.cpp"),
        ("RG_STRIPSHIELD", 2035, 4, "約 55%", "skill.cpp:2095-2100"),
        ("RG_STRIPARMOR", 2035, 4, "約 55%", "skill.cpp:2095-2100"),
        ("RG_STRIPWEAPON", 2035, 4, "約 55%", "skill.cpp:2095-2100"),
        ("SC_STRIPACCESSARY", NON_BOSS_MOB, 8, "12+2×Lv %", "skill.cpp:2124"),
        ("MG_STONECURSE", 2035, 4, "2938 MDEF 200 抵抗石化；約 58%", "status.cpp 9662-9740；skills/mage/stonecurse.cpp"),
        ("MG_FROSTDIVER", 2035, 4, "2938 MDEF 200 抵抗冰凍；約 62%", "skills/mage/frostdiver.cpp"),
        ("WL_SIENNAEXECRATE", 2035, 2, "2938 MDEF 抵抗時完全不送封包；45+5×Lv+JobLv/4", "skills/mage/siennaexecrate.cpp"),
        ("SG_HATE", NON_BOSS_MOB, 0, "Lv3 要 Large、HP 20000 以上；先 @hatereset", "pc.cpp:2329-2341"),
        ("KO_JYUMONJIKIRI", NON_BOSS_MOB, 0, "要拿武器", "skill.cpp:8910")):
    _ov(_a, mob=_mob, retries=_n, models=_why, src=_src)
_ov("MG_STONECURSE", setup=["@item 716 2"])
_ov("WL_SIENNAEXECRATE", setup=["@item 716 2"])
_ov("SG_HATE", setup=["@hatereset"])
_ov("MO_ABSORBSPIRITS", cast_on="self", setup=["@spiritball 5"], models="對自己且身上有氣彈時必中；對魔物只有 20%", src="skills/acolyte/absorbspiritsphere.cpp:31")
# Weapons the skill_db row does not ask for but the code (or the combo step) does.
_ov("HT_POWER", weapon_items=[("Bow", 1701)], ammo_items=[("Arrow", 1750)])
_ov("KO_JYUMONJIKIRI", weapon_items=[("Dagger", 1201)])
for _a in ("BA_DISSONANCE", "BD_ENCORE", "CG_HERMODE", "TR_RETROSPECTION"):
    _ov(_a, weapon_items=[("Musical", 1901)], models="樂器 1900 要 Lv160 且限男性，改用 Violin 1901", src="db/re/item_db_equip.yml:18668")
_ov("BD_ENCORE", setup=["#skill 317", W, W], models="要先演奏過歌曲（skill_id_dance）", src="unit.cpp:2241；skill.cpp:4347")
_ov("TR_RETROSPECTION", setup=['#heal "SkillAlly"', "@item 11513 3"], pre_cast=5364,
    models="重放上一首歌，要有組隊時唱過的歌（skill_id_song）", src="skills/*/pronmarch.cpp:16-22")
_ov("ASC_EDP", weapon_items=[("Katar", 1250)], setup=["@item 678 2"], models="要拿武器、要毒瓶", src="skill.cpp:8484,9481")
_ov("SHC_POTENT_VENOM", weapon_items=[("Katar", 1250)], setup=["@item 678 2", "#skill 378", W],
    models="要 SC_EDP（先放 ASC_EDP）", src="skill_db.yml:37608；skill.cpp:9481")
_ov("ASC_CDP", setup=[f"@item {i} 2" for i in (937, 952, 939, 7033, 972, 657, 713)], retries=1,
    models="毒藥瓶材料（produce_db.txt:349）", src="db/re/produce_db.txt:349；skill.cpp:12956")
# Statuses the hero must have first ("#skill N" casts N on the hero; @useskill ... self skips "learned")
_ov("CH_PALMSTRIKE", setup=["@spiritball 5", "@useskill 270 5 self", W], models="要 SC_EXPLOSIONSPIRITS", src="skill_db.yml:10054")
# A ground cast summons the monster and warps back to the spot, which ends
# the hiding; a trap cast (two cells off, no monster) keeps it.
_ov("NJ_SHADOWJUMP", cast_on="trap", setup=["@killmonster", "@useskill 51 1 self", W], models="要隱身中（Requires Status Hiding）", src="skill_db.yml:14616")
# Round 4 (ro_server): NJ_ISSEN and NJ_BUNSINJYUTSU need SC_NEN (skill.cpp:8668-8683, the NJ_ISSEN case falls
# through). ro_server passed before only because it let group 99 skip the conditions.
_ov("NJ_ISSEN", setup=["#skill 543", W], models="要 SC_NEN：先放 NJ_NEN（念）", src="skill.cpp:8668-8683")
_ov("NJ_BUNSINJYUTSU", setup=["#skill 543", W], models="要 SC_NEN：先放 NJ_NEN（念）", src="skill.cpp:8678-8683")
# SL_STAR is NoTargetSelf: the ally links the hero ({hero}: the runner's
# character, skill_sweep_parallel.py write_plan).
_ov("SG_FUSION", setup=['#useskill "SkillAlly" 448 5 {hero}', W], models="要 SL_STAR 的靈魂連結，否則只扣 SP 不回應", src="skill.cpp:8631-8641")
_ov("SOA_SOUL_GATHERING", setup=["@useskill 2609 1 self", W], models="要 SC_SOULCOLLECT", src="skill.cpp:8985")
_ov("DK_SERVANT_W_DEMOL", setup=["@useskill 5201 5 self", W], models="要 servant（DK_SERVANTWEAPON 給 5 個）", src="skill.cpp:9291；status.cpp:12794")
for _a in ("SKE_SUNSET_BLAST", "SKE_DAWN_BREAK"):
    _ov(_a, setup=["#skill 5475", W, W], models="要 SKE_ENCHANTING_SKY 的狀態", src="skill.cpp:9010,9022")
for _a in ("SKE_STAR_BURST", "SKE_STAR_CANNON"):
    _ov(_a, setup=["#skill 5471"], models="周圍要有自己的 Twinkling Galaxy（只存在 3.5 秒）", src="skill.cpp:4754-4782")
_ov("WL_RELEASE", setup=["#skill 2222", W, W], models="Lv2 要至少一顆元素球", src="skill.cpp:8747")
_ov("SS_FOUR_CHARM", setup=["@item 6512 12"] + ["@useskill 3015 1 self", W] * 10,
    models="要 10 個同屬性符咒（只有 KO_*_ENTEN 會給，@spiritball 不行）", src="skill.cpp:8934；skills/ninja/firecharm.cpp")
_ov("SR_CURSEDCIRCLE", setup=["@spiritball 5"], models="要至少一顆氣彈", src="skill.cpp:8863")
_ov("SR_ASSIMILATEPOWER", setup=["@spiritball 5"], models="吸收量 0 時回失敗", src="skills/acolyte/assimilatepower.cpp")
_ov("SR_POWERVELOCITY", setup=["@spiritball 5"], src="skills/acolyte/powervelocity.cpp")
_ov("SO_FIREWALK", setup=["@die", "@alive"], models="上一次的 Fire/Electric Walk 狀態還在就失敗", src="skill.cpp:8894")
_ov("AM_REST", setup=["@makehomun 6001", W, W], models="生命體要出場且 HP 80% 以上", src="skill.cpp:8707")
_ov("AB_CONVENIO", setup=['#heal "SkillAlly"'], models="要是隊長（跑在有隊友的 runner，英雄開隊）", src="skills/acolyte/convenio.cpp；party.cpp:969")
for _a, _need in (("AM_TWILIGHT1", ["@item 7144 1", "@item 509 200", "@item 1093 200"]),
                  ("AM_TWILIGHT2", ["@item 7133 1", "@item 504 200", "@item 1092 200", "@item 1061 200"])):
    _ov(_a, setup=["#lightbag"] + _need, models="材料夠做 200 瓶並持有對應製藥書", src="skills/merchant/twilightalchemy1.cpp:19；produce_db.txt:334,342")
for _a, _el, _item in (("EM_SUMMON_ELEMENTAL_ARDOR", 2457, "@item 994 3"), ("EM_SUMMON_ELEMENTAL_DILUVIO", 2458, "@item 995 3"),
                       ("EM_SUMMON_ELEMENTAL_PROCELLA", 2459, "@item 996 3"), ("EM_SUMMON_ELEMENTAL_TERREMOTUS", 2460, "@item 997 3"),
                       ("EM_SUMMON_ELEMENTAL_SERPENS", 2458, "@item 995 3")):
    _ov(_a, setup=[_item, f"@useskill {_el} 3 self", W, W, W], models="要先有 Lv3 的四大精靈", src=f"skills/mage/{_a[19:].lower()}.cpp:22")
for _a in ("EM_ELEMENTAL_VEIL", "EM_ELEMENTAL_BUSTER"):
    _ov(_a, setup=["@item 995 3", "@item 1000295 2", "@useskill 2458 3 self", W, W, W, "@useskill 5376 1 self", W, W, W],
        models="要 4 階精靈（先 SO_SUMMON_AQUA Lv3 再 EM_SUMMON_ELEMENTAL_DILUVIO）", src="skills/mage/elementalveil.cpp:22")
_ov("EM_ELEMENTAL_BUSTER", mob=NON_BOSS_MOB)
# NoFootSet ground skills (skill.cpp:491, 3470: no character within unit
# range + layout of the cell). The sweep puts a ground cast on the
# monster's cell; a trap cast goes two cells from the hero with no monster
# summoned, so clear the map's monsters first and cast as a trap.
for _a, _items in (("WZ_FIREPILLAR", ["@item 717 1"]), ("AL_WARP", ["@item 717 1"]),
                   ("SC_DIMENSIONDOOR", ["@item 6122 1", "@item 6123 1"]), ("AM_DEMONSTRATION", ["@item 7135 1"]),
                   ("RA_ELECTRICSHOCKER", ["@item 7940 1"])):
    _ov(_a, cast_on="trap", setup=["#fresh", "@killmonster"] + _items,
        models="NoFootSet：落點附近不能有任何角色，改放在英雄旁 2 格、先清掉魔物", src="src/map/skill.cpp:491,3470")
_ov("AL_WARP", expect_extra="menu")
_ov("KO_KYOUGAKU", cast_on="ally", retries=3, setup=['#int "SkillAlly" 120'], cleanup=['#int "SkillAlly" -120'],
    models="目標要是玩家，成功率 INT/2 %（隊友先加 INT）", src="src/map/skills/ninja/illusionshock.cpp:22")
_ov("SC_MANHOLE", cast_on="trap", setup=["#fresh", "@killmonster"],
    models="落點不能有角色（NoFootSet，範圍 0），改放在英雄旁 2 格", src="src/map/skill.cpp:3480-3482")
# Hit-by-player skills on a GvG map (gvg_noparty: the ally is an enemy there).
for _a, _src in (("KO_JYUSATSU", "skills/ninja/illusiondeath.cpp:20；skill.cpp:4786"), ("SC_SHADOWFORM", "skills/thief/shadowform.cpp:18")):
    _ov(_a, cast_on="ally", map="gvg", models="目標要是敵對玩家；GvG 地圖（gvg_noparty）上隊友也是敵人", src=_src)
for _a, _src in (("DC_WINKCHARM", "skill.cpp:4676"), ("PF_SOULBURN", "skill.cpp:4698")):
    _ov(_a, cast_on="ally", setup=['#killable "SkillAlly"'], cleanup=['#killable "SkillAlly"'],
        models="目標要是敵對玩家（#killable 讓隊友變成可攻擊）", src=_src)
# ZC_USE_SKILL result 0 is these skills' success (summonfireball.cpp:51, feintbomb.cpp:36).
for _a in ("WL_SUMMONFB", "WL_SUMMONWB", "WL_SUMMONBL", "WL_SUMMONSTONE", "SC_FEINTBOMB"):
    _ov(_a, expect_extra="result", models="成功時伺服器本來就送 result=0 的 ZC_USE_SKILL", src="skills/mage/summonfireball.cpp:51；skills/thief/feintbomb.cpp:36")
_ov("SC_FEINTBOMB", setup=["@item 6122 1", "@item 6123 1"])
# Cannot be set up with this tool (ro_client dist build of 04:43).
for _a, _why, _src in (
        ("IQ_THIRD_PUNISH", "要 SC_SECOND_BRAND：先對魔物放 IQ_FIRST_BRAND、再放一個 IQ_SECOND_*，`#pre_skill` 只能放一個；烙印只有 5 秒，接不到上一列", "skill.cpp:4730；skills/acolyte/secondfaith.cpp:22"),
        ("IQ_THIRD_CONSECRATION", "要 SC_SECOND_BRAND：先對魔物放 IQ_FIRST_BRAND、再放一個 IQ_SECOND_*，`#pre_skill` 只能放一個；烙印只有 5 秒，接不到上一列", "skill.cpp:4730"),
        ("IQ_THIRD_FLAME_BOMB", "要 SC_SECOND_BRAND：先對魔物放 IQ_FIRST_BRAND、再放一個 IQ_SECOND_*，`#pre_skill` 只能放一個；烙印只有 5 秒，接不到上一列", "skill.cpp:4730"),
        ("GC_WEAPONCRUSH", "要 Weaponblock_On：英雄要先被近戰攻擊打中，假人不攻擊", "battle.cpp:1429,6778"),
        ("GC_COUNTERSLASH", "要 Weaponblock_On：英雄要先被近戰攻擊打中，假人不攻擊", "battle.cpp:1429"),
        ("RL_QD_SHOT", "要普攻觸發 SC_QD_SHOT_READY", "battle.cpp:4332-4339"),
        ("RL_B_TRAP", "NoFootSet 範圍超過 2 格；工具的地面格只有魔物格或英雄旁 2 格", "skill.cpp:491,3470"),
        ("SC_CHAOSPANIC", "NoFootSet 範圍 3 格；工具的地面格只有魔物格或英雄旁 2 格", "skill.cpp:491,3470"),
        ("SC_AUTOSHADOWSPELL", "要先用 Reproduce 抄到技能（被特定技能打到）", "skills/thief/autoshadowspell.cpp:17"),
        ("AM_RESURRECTHOMUN", "生命體要先死掉；生命體自爆要親密度 45000 並由生命體施放", "homunculus.cpp:1304；skill.cpp:1016"),
        ("AM_TWILIGHT3", "材料十幾種各數百個，超過負重", "skills/merchant/twilightalchemy3.cpp:22-26")):
    _not(_a, _why, _src)

# ---- round 5 (dist build of 04:43: #stay_dead, #pre_skill, #pick_list, ZC_STARPLACE)
# A dead party member: "#stay_dead" keeps the ally down until the row's cleanup.
_ov("WM_DEADHILLHERE", runnable=True, cast_on="ally", retries=1, weapon_items=[("Musical", 1901)], setup=['#heal "SkillAlly"', "#stay_dead", '#kill "SkillAlly"', W, W],
    models="目標要是死亡的玩家；`#stay_dead` 讓隊友這一列不復活", src="skills/*/deadhillhere.cpp（status_isdead）")
# rathena also asks for 1% of the next level's base exp (exp_cost_redemptio);
# the sweep's @blvl leaves 0, so the flag is set to 0 for the row.
_ov("PR_REDEMPTIO", runnable=True, cast_on="self",
    setup=['#heal "SkillAlly"', "@setbattleflag exp_cost_redemptio 0", "#stay_dead", '#kill "SkillAlly"', W, W],
    cleanup=["@setbattleflag exp_cost_redemptio 1"],
    models="範圍內要有死亡的隊友（`#stay_dead` 讓隊友這一列不復活）；另要有下一級 1% 的經驗值（暫時把 exp_cost_redemptio 設 0）",
    src="skills/acolyte/redemptio.cpp；skill.cpp:8582-8590；conf/battle/exp.conf:115")
# Inquisitor: the hero's stance (self) and a brand on the monster (#pre_skill).
_iq = ["@useskill 5246 5 self", W]
_iq2 = _iq + ["@healap", "@useskill 5247 5 self", W, W]
for _a, _pre, _src in (("IQ_SECOND_FAITH", _iq, "skill.cpp:4724,8969"),
                       ("IQ_SECOND_JUDGEMENT", _iq2, "skill.cpp:4724,8974"),
                       ("IQ_SECOND_FLAME", _iq2 + ["@healap", "@useskill 5254 5 self", W, W], "skill.cpp:4724,8979")):
    _ov(_a, runnable=True, setup=_pre + ["@healap", "#pre_skill 5245 mob"],
        models="主角要有對應架式（IQ_FIRST_FAITH_POWER → IQ_JUDGE → IQ_THIRD_EXOR_FLAME），魔物要有 IQ_FIRST_BRAND 的烙印", src=_src)
# Guillotine Cross poisons: GC_POISONINGWEAPON's making list answered with Paralysis Poison.
for _a, _src in (("GC_VENOMPRESSURE", "clif.cpp:13475,19755"), ("GC_POISONSMOKE", "skills/assassin/poisonsmoke.cpp")):
    # retries: on the job's first row the Knife is put on after the pre-cast.
    _ov(_a, runnable=True, retries=1, weapon_items=[("Dagger", 1201)], setup=["@item 12717 1", "#skill 2027", "#pick_list 12717", W],
        models="要 SC_POISONINGWEAPON：先放 GC_POISONINGWEAPON，在清單選毒藥 12717", src=_src)
# Star Gladiator: SG_FEEL shows the ZC_STARPLACE confirm (the sweep cancels it
# before the next row). The WARM / COMFORT rows need the feel map, which the
# run writes into char_reg_num (PC_FEEL_*, mapindex) before login.
_ov("SG_FEEL", runnable=True, expect_extra="menu",
    models="第一次指定地圖時伺服器送 ZC_STARPLACE，client 要跳確認框", src="skills/taekwon/feelingthesunmoonandstars.cpp；clif.cpp:15678")
for _a in ("SG_SUN_WARM", "SG_MOON_WARM", "SG_STAR_WARM"):
    _ov(_a, runnable=True, cleanup=["@die", W, "@alive"],
        models="所在地圖要是 SG_FEEL 指定的地圖（巡測前在 char_reg_num 寫好 PC_FEEL_*）；SC_WARM 還在時會失敗，收尾用死亡清掉",
        src="skill.cpp:9401-9416；status.yml Warm")
for _a in ("SG_SUN_COMFORT", "SG_MOON_COMFORT", "SG_STAR_COMFORT"):
    _ov(_a, runnable=True, setup=["@setbattleflag allow_skill_without_day 1"], cleanup=["@setbattleflag allow_skill_without_day 0"],
        models="所在地圖要是 SG_FEEL 指定的地圖，另要日期條件（暫時開 allow_skill_without_day）", src="skill.cpp:8620-8630")
_ov("SG_HATE", expect_extra="ok")
# Dragon Knight: Demolition only hits a target with the caster's Servant Sign.
_ov("DK_SERVANT_W_DEMOL", setup=["@useskill 5201 5 self", W, "#pre_skill 5203 mob"],
    models="要 servant，目標身上要有施放者的 SC_SERVANT_SIGN", src="skills/swordman/servantweapondemolition.cpp")
_ov("DK_SERVANT_W_PHANTOM", setup=["@useskill 5201 5 self", W, "#pre_skill 5203 mob"],
    models="要 servant，目標身上要有施放者的 SC_SERVANT_SIGN 才有傷害", src="skills/swordman/servantweaponphantom.cpp")
# The case casts the top level, 4: rathena then only deletes the elemental
# and sends nothing (skills/mage/spiritcontrol.cpp: elemental_delete, return).
_ov("SO_EL_CONTROL", expect_extra="ok", server_rule="最高等級 4 只把精靈刪掉，rathena 不送 clif_skill_nodamage（skills/mage/spiritcontrol.cpp），client 收不到 ZC_USE_SKILL；1～3 級才會回")
# The talismans have no SkillEffect.js row; the round-5 screenshots show the
# charm next to the hero (ZC_SPIRITS_ATTRIBUTE, docs/9-archive/93-logs/935-client-fixes-2026-12-12.md J).
for _a in ("KO_KAHU_ENTEN", "KO_HYOUHU_HUBUKI", "KO_KAZEHU_SEIRAN", "KO_DOHU_KOUKAI"):
    _ov(_a, shot_checked="2026-12-12 第五輪截圖看到角色身邊的符咒球（ZC_SPIRITS_ATTRIBUTE）")
# A vending stall needs a cart with items (the run writes cart_inventory rows before login).
_ov("MC_VENDING", setup=["@cart 1", W], models="要有手推車，車裡要有東西（巡測前寫好 cart_inventory）", src="skills/merchant/skill_vending.cpp:31")
# rathena sends nothing on success (no clif_skill_nodamage): a server rule.
_ov("SP_SOULREVOLVE", server_rule="成功時 rathena 不送 clif_skill_nodamage，client 收不到 ZC_USE_SKILL，ef_sp_soulrevolve 沒有機會播（skills/taekwon/soulrevolution.cpp castendNoDamageId）")

# Window skills that end their job's rows (no next row closes the window, so
# no "cancelled a skill menu"): the round-4 screenshot was looked at.
for _a, _what in (("MC_VENDING", "開店視窗"), ("WS_WEAPONREFINE", "「選擇要精煉的武器」清單"),
                  ("BS_REPAIRWEAPON", "「選擇要修理的物品」清單")):
    _ov(_a, shot_checked=f"2026-12-12 第四輪截圖看到{_what}")
# Round-3 FAIL(client) results already traced to a client cause
# (docs/4-status/43-testing/434-skill-cases.md §6): the same exe gives the same answer, so
# round 4 does not cast them again.
CLIENT_BUG = {
    "E": ["SL_ALCHEMIST", "SL_STAR", "SL_CRUSADER", "SL_BARDDANCER", "SL_SUPERNOVICE", "SL_BLACKSMITH", "SL_SOULLINKER",
          "SL_ROGUE", "SL_KNIGHT", "SL_HIGH", "SL_MONK", "SL_SAGE", "SL_PRIEST", "SL_WIZARD", "SL_HUNTER", "SL_ASSASIN",
          "SL_KAITE", "SL_KAUPE#ally", "SP_KAUTE#ally", "SP_SOULFAIRY#ally", "NC_STEALTHFIELD"],
    "G": ["KO_KAHU_ENTEN", "KO_HYOUHU_HUBUKI", "KO_KAZEHU_SEIRAN", "KO_DOHU_KOUKAI"],
    "F": ["NC_ARMSCANNON", "RL_S_STORM"],
    "K": ["RL_MASS_SPIRAL", "WL_CHAINLIGHTNING"],
}

# Ledger notes that name a cause the case can fix (docs/4-status/43-testing/431-skill-ledger-notes.tsv).
BOSS_IMMUNE_NOTE = "Boss"

ENSEMBLE_WHY = "合奏要有學了同一招的詩人／舞孃站在相鄰格（skill_check_pc_partner，src/map/skill.cpp:8354）"
CHORUS_WHY = "合唱要隊伍裡有其他吟遊詩人／漫遊舞者（skill_check_pc_partner，src/map/skill.cpp:8348）"
TRAP_STATES = ("trap",)


def read_twro_items(path):
    """The items that twRO has. Those that only the server has are in the table too, with a name of our own, but
    without a picture (tools/datagen/build_ui_partials.py)."""
    with open(path, encoding="utf-8") as f:
        rows = [line.split("\t", 5) for line in f if line.startswith("item\t")]
    return {int(cells[1]) for cells in rows if cells[4]}


def item_names(rathena):
    names = {}
    for name in ("item_db_etc.yml", "item_db_usable.yml", "item_db_equip.yml"):
        cur = None
        with open(os.path.join(rathena, "db", "re", name), encoding="utf-8") as f:
            for line in f:
                m = re.match(r"^  - Id: (\d+)", line)
                if m:
                    cur = int(m.group(1))
                    continue
                m = re.match(r"^    Name: (.+)$", line)
                if m and cur:
                    names[cur] = m.group(1).strip().strip('"')
    return names


def twro_representative(by_type, type_, sub, job_id, twro):
    # Ammo (job_id None) is not filtered by job: bullets list Gunslinger and
    # Rebellion, kunai Ninja (item_db Jobs), and the hero is one of those.
    rows = [r for r in by_type.get((type_, sub), []) if (job_id is None or sl.wearable(r, job_id)) and r["Id"] in twro]
    # EquipLevelMin <= 1 first in file order, then the lowest level: the first Musical in the file is
    # 1900 (EquipLevelMin 160, Male), which a level 99 Bard cannot wear; 1901 Violin needs level 2.
    rows.sort(key=lambda r: (int(r.get("EquipLevelMin", "0")) > 1, max(int(r.get("EquipLevelMin", "0")), 1)))
    return rows[0]["Id"] if rows else 0


def skill_cpp_cases(rathena):
    """aegis -> [line, function] for every `case AEGIS:` inside the condition functions of skill.cpp."""
    path = os.path.join(rathena, "src", "map", "skill.cpp")
    lines = open(path, encoding="utf-8", errors="replace").read().splitlines()
    funcs = []
    for i, line in enumerate(lines, 1):
        m = re.match(r"^(?:bool|static bool|struct s_skill_condition) (skill_check_condition_castbegin|skill_check_condition_castend|skill_get_requirement)\(", line)
        if m:
            funcs.append((i, m.group(1)))
    out: dict[str, list] = {}
    for idx, (start, name) in enumerate(funcs):
        end = funcs[idx + 1][0] if idx + 1 < len(funcs) else len(lines)
        # the function ends at the first line that is exactly "}" after start
        for j in range(start, len(lines)):
            if lines[j] == "}":
                end = j + 1
                break
        for j in range(start, end):
            for aegis in re.findall(r"case ([A-Z][A-Z0-9_]+):", lines[j]):
                out.setdefault(aegis, []).append(f"src/map/skill.cpp:{j + 1} {name}")
    return out


COND_RE = re.compile(r"pc_is\w+\(|clif_skill_fail|race ==|RC_[A-Z_]+|battle_check_undead|status_has_mode|"
                     r"MD_STATUSIMMUNE|dstsd|getSCE\(SC_|skill_check_pc_partner|party_foreachsamemap|status_isdead")


def impl_files(rathena):
    """aegis -> (file, [condition lines]) from src/map/skills/**: the constructor names the skill."""
    out = {}
    base = os.path.join(rathena, "src", "map", "skills")
    for path in glob.glob(os.path.join(base, "**", "*.cpp"), recursive=True):
        text = open(path, encoding="utf-8", errors="replace").read()
        rel = os.path.relpath(path, rathena).replace("\\", "/")
        names = re.findall(r"::\w+\(\)\s*:\s*\w+\(([A-Z][A-Z0-9_]+)", text)
        if not names:
            continue
        conds = []
        for i, line in enumerate(text.splitlines(), 1):
            s = line.strip()
            if s.startswith("//"):
                continue
            if COND_RE.search(s) and ("if" in s or "return" in s or "clif_skill_fail" in s):
                conds.append(f"{rel}:{i} {s[:110]}")
        for n in names:
            out[n] = (rel, conds)
    return out


def races_in(conds):
    found = []
    for c in conds:
        for r in re.findall(r"RC_[A-Z_]+", c):
            if r in RACE_MOB and r not in found:
                found.append(r)
    return found


def ledger_notes(path):
    notes = {}
    if path and os.path.exists(path):
        with open(path, encoding="utf-8", newline="") as f:
            for row in csv.DictReader(f, delimiter="\t"):
                if row.get("skill_id"):
                    notes.setdefault(int(row["skill_id"]), []).append(row)
    return notes


# When the round-3 cases were set up; casts after it count (skill_ledger.py
# "setup" notes). Fixed, so re-running this script does not re-open them.
ROUND3_SINCE = "2026-12-12T00:00:00"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--appearance", default=os.path.join(ROOT, "build", "appearance_db.json"))
    ap.add_argument("--rathena", default=os.path.join(ROOT, "upstream", "rathena"))
    ap.add_argument("--twro-items", default=os.path.join(ROOT, "build", "ui_partials.tsv"))
    ap.add_argument("--notes", default=os.path.join(ROOT, "docs", "4-status", "43-testing", "431-skill-ledger-notes.tsv"))
    ap.add_argument("--old-plan", default=os.path.join(ROOT, "build", "skill_list.tsv"),
                    help="the round-2 plan, to mark cases whose setup changed")
    ap.add_argument("--old-results", default=os.path.join(ROOT, "assets", "skill-test", "full2", "results.tsv"))
    ap.add_argument("--out", default=os.path.join(HERE, "cases.json"))
    ap.add_argument("--summary", action="store_true", help="print counts per job as Markdown")
    args = ap.parse_args()

    app = json.load(open(args.appearance, encoding="utf-8"))
    skills = {s["id"]: s for s in app["skills"]}
    effects = {e["id"]: e for e in app["skill_effects"]}
    db = sl.parse_yaml(open(os.path.join(args.rathena, "db", "re", "skill_db.yml"), encoding="utf-8").read())
    rskills = {row["Id"]: row for row in db["Body"]}
    by_name = {row["Name"]: row for row in db["Body"]}
    item_ids, by_type = sl.load_items(args.rathena)
    inames = item_names(args.rathena)
    twro = read_twro_items(args.twro_items)
    ammo_type = {it["Id"]: sub for (type_, sub), rows in by_type.items() if type_ == "Ammo" for it in rows}
    shields = [r["Id"] for r in by_type.get(("Armor", ""), []) if r.get("shield") and r["Id"] in twro]
    cpp_cases = skill_cpp_cases(args.rathena)
    impls = impl_files(args.rathena)
    notes = ledger_notes(args.notes)
    with open(os.path.join(args.rathena, "db", "re", "status.yml"), encoding="utf-8") as f:
        icons = {m.group(1).lower(): m.group(2) for m in
                 re.finditer(r"^  - Status: (\w+)\s*\n(?:    (?!Icon:).*\n)*?    Icon: (\w+)", f.read(), re.M)}
    const_js = os.path.join(args.rathena, "..", "roBrowserLegacy", "src", "DB", "Status", "StatusConst.js")
    efst = {}
    if os.path.exists(const_js):
        efst = {m.group(1): int(m.group(2)) for m in
                re.finditer(r"^\s*([A-Z0-9_]+)\s*:\s*(\d+)", open(const_js, encoding="utf-8", errors="replace").read(), re.M)}
    gives = {}
    for row in db["Body"]:
        if row.get("Status"):
            gives.setdefault(str(row["Status"]).lower(), []).append(row["Id"])
    old_plan = {}
    if os.path.exists(args.old_plan):
        for r in csv.DictReader(open(args.old_plan, encoding="utf-8"), delimiter="\t"):
            old_plan[(r["job_id"], r["skill_id"])] = r
    old_results = {}
    if os.path.exists(args.old_results):
        for r in csv.DictReader(open(args.old_results, encoding="utf-8"), delimiter="\t", quoting=csv.QUOTE_NONE):
            if not r.get("tested_at"):
                old_results[(r["job_id"], r["skill_id"], r["cast_on"])] = r

    def item_ref(item_id, amount=None):
        d = {"item": item_id, "name": inames.get(item_id, ""), "twro": item_id in twro}
        if amount is not None:
            d["amount"] = amount
        return d

    first = {}
    jobs_of: dict[int, list[int]] = {}
    for tree in app["skill_tree"]:
        for _slot, sid in tree["slots"]:
            first.setdefault(sid, tree)
            jobs_of.setdefault(sid, []).append(tree["job"])
    tree_of = {t["job"]: t for t in app["skill_tree"]}

    cases = []
    seen = set()
    for tree in app["skill_tree"]:
        job = tree["job"]
        tree_skills = {s for _slot, s in tree["slots"]}
        for _slot, sid in tree["slots"]:
            if first[sid]["job"] != job or (job, sid) in seen:
                continue
            seen.add((job, sid))
            info = skills.get(sid, {})
            r = rskills.get(sid)
            if r is None:
                continue  # twRO tree slot rathena does not know (kRO / twRO-only): skipped
            aegis = r["Name"]
            max_level = info.get("max_level") or r.get("MaxLevel", 1)
            target = r.get("TargetType", "Passive")
            flags = r.get("Flags") or {}
            req = r.get("Requires") or {}
            target_kind = "Trap" if target == "Trap" or (flags.get("IsTrap") and target == "Ground") else target
            on = sl.cast_on(target_kind, flags)
            ov = OVERRIDES.get(aegis, {})
            on = ov.get("cast_on", on)
            gun_job = sl.JOB_KEY.get(job) in ("Gunslinger", "Rebellion")
            skip = []
            # -- weapon and ammo (twRO items only)
            weapons = [k for k, v in (req.get("Weapon") or {}).items() if v]
            ammo = [k for k, v in (req.get("Ammo") or {}).items() if v]
            if gun_job and "Bullet" in ammo:
                ammo = ["Bullet"] + [a for a in ammo if a != "Bullet"]
            if gun_job and ammo and ammo[0] == "Bullet" and not weapons:
                weapons = ["Revolver"]
            if ammo and ammo[0] == "Arrow" and not weapons:
                weapons = [next((w for w in ("Bow", "Musical", "Whip")
                                 if twro_representative(by_type, "Weapon", w, job, twro)), "Bow")]
            # Ammo must suit the weapon (pc.cpp ammo_check_weapon): bow/instrument/whip
            # take arrows, guns bullets/shells/grenades.
            weapon_items = []
            if weapons and "Fist" not in weapons:
                for w in weapons:
                    it = twro_representative(by_type, "Weapon", w, job, twro)
                    if it:
                        weapon_items.append({"type": w, **item_ref(it)})
                if not weapon_items:
                    skip.append(f"twRO 沒有 {job} 能裝的 {'/'.join(weapons)}")
            ammo_items = []
            for a in ammo:
                it = twro_representative(by_type, "Ammo", a, None, twro)
                if it:
                    ammo_items.append({"type": a, **item_ref(it, 300)})
            if ammo and not ammo_items:
                skip.append(f"twRO 沒有 {'/'.join(ammo)} 彈藥")
            if ov.get("weapon_items"):
                weapon_items = [{"type": t, **item_ref(i)} for t, i in ov["weapon_items"]]
                skip = [x for x in skip if "能裝的" not in x]
            if ov.get("ammo_items"):
                ammo_items = [{"type": t, **item_ref(i, 300)} for t, i in ov["ammo_items"]]
            gear = []
            state = req.get("State") or ""
            if state == "Shield":
                if shields:
                    gear.append({"type": "Shield", **item_ref(shields[0])})
                else:
                    skip.append("twRO 沒有盾牌")
            equipment = [item_ids[n] for n, need in (req.get("Equipment") or {}).items() if need and item_ids.get(n)]
            equipment_tw = [e for e in equipment if e in twro]
            carried = aegis in ("NC_ACCELERATION", "NC_SELFDESTRUCTION", "NC_SHAPESHIFT", "NC_EMERGENCYCOOL",
                                "NC_MAGNETICFIELD", "NC_NEUTRALBARRIER", "NC_STEALTHFIELD")
            items = []
            for cost in req.get("ItemCost") or []:
                if cost.get("Level") and cost["Level"] != max_level:
                    continue
                iid = item_ids.get(cost["Item"], 0)
                items.append(item_ref(iid, cost.get("Amount", 1)))
                if iid and iid not in twro:
                    skip.append(f"催化劑 {cost['Item']}（{iid}）不在 twRO 物品表")
            if equipment and not equipment_tw:
                skip.append("Requires.Equipment 的物品都不在 twRO 物品表")
            elif equipment_tw:
                ammo_equip = next((e for e in equipment_tw if ammo_type.get(e) in ammo), None)
                if carried:
                    items.append(item_ref(equipment_tw[0], 1))
                elif ammo_equip:
                    kind = ammo_type[ammo_equip]
                    ammo_items = [{"type": kind, **item_ref(ammo_equip, 300)}] + [a for a in ammo_items if a["type"] != kind]
                else:
                    gear.append({"type": "Equip", **item_ref(equipment_tw[0])})
            # -- required status, stances, soul link
            pre = {}
            status_need = [k for k, v in (req.get("Status") or {}).items() if v]
            for need in status_need[:1]:
                givers = gives.get(need.lower(), [])
                ps = next((g for g in givers if g in tree_skills), givers[0] if givers else 0)
                pre = {"skill": ps, "aegis": rskills.get(ps, {}).get("Name", ""), "status": need,
                       "efst": efst.get(icons.get(need.lower(), "").removeprefix("EFST_"), 0)}
            if state in sl.STANCE_STATUS and not pre:
                need = sl.STANCE_STATUS[state]
                givers = gives.get(need.lower(), [])
                ps = next((g for g in givers if g in tree_skills), givers[0] if givers else 0)
                pre = {"skill": ps, "aegis": rskills.get(ps, {}).get("Name", ""), "status": need,
                       "efst": efst.get(icons.get(need.lower(), "").removeprefix("EFST_"), 0)}
            # The pre-cast skill has its own Requires.State: IG_GUARD_STANCE (for
            # IG_ULTIMATE_SACRIFICE and the other Guard_Stance skills) needs a
            # shield (db/re/skill_db.yml:36444-36446; skill.cpp
            # skill_check_condition_castbegin ST_SHIELD). ro_server used to let
            # the GM accounts skip it (group 99 as skill_unconditional).
            pre_state = ((rskills.get(pre.get("skill"), {}).get("Requires") or {}).get("State") or "") if pre else ""
            if pre_state == "Shield" and not any(g["type"] == "Shield" for g in gear):
                if shields:
                    gear.append({"type": "Shield", **item_ref(shields[0])})
                else:
                    skip.append("twRO 沒有盾牌")
            if flags.get("IsSpirit") and not pre:
                link = sl.SOUL_LINK_ID.get(sl.JOB_KEY.get(job, ""), 0)
                pre = {"skill": link, "aegis": rskills.get(link, {}).get("Name", ""), "status": "Spirit",
                       "by": "ally"}
            if ov.get("pre_cast"):
                # cast on the hero after the weapon is worn (skill_sweep.cpp equip_needs): the song needs the instrument
                pre = {"skill": ov["pre_cast"], "aegis": rskills[ov["pre_cast"]]["Name"], "status": ""}
            setup = list(ov.get("setup", []))
            # The pre-cast skill pays its own spirit spheres (MO_EXPLOSIONSPIRITS 5). Both used to work only because
            # ro_server let the GM accounts skip the conditions, or because an earlier case had left them.
            pre_spheres = ((rskills.get(pre.get("skill"), {}).get("Requires") or {}).get("SpiritSphereCost") or 0) if pre else 0
            if isinstance(pre_spheres, int) and pre_spheres > 0 and not any(c.startswith("@spiritball") for c in setup):
                setup.append(f"@spiritball {pre_spheres}")
            cleanup = list(ov.get("cleanup", []))
            if state in ("Elementalspirit", "Elementalspirit2"):
                # SO_SUMMON_AGNI (skill_db ItemCost Scarlet_Pts) gives sd->ed.
                agni = by_name.get("SO_SUMMON_AGNI")
                if agni:
                    for cost in (agni.get("Requires") or {}).get("ItemCost") or []:
                        iid = item_ids.get(cost["Item"], 0)
                        setup.append(f"@item {iid} {max(1, cost.get('Amount', 1)) * 3}")
                    pre = {"skill": agni["Id"], "aegis": "SO_SUMMON_AGNI", "status": "Summon_Agni(elemental)"}
                    if ov.get("summon_first"):
                        # Round 4: summon in the setup ("#skill" is a cast on the hero,
                        # skill_sweep.cpp Driver::step) and wait out the cast time and
                        # the summon (four 1.2 s lines); no second pre-cast after it.
                        setup += [f"#skill {agni['Id']}", "@heal", "@heal", "@heal", "@heal"]
                        pre = {}
            if state == "Recover_Weight_Rate":
                setup.insert(0, "#lightbag")
            # -- target monster
            mob = ov.get("mob", 0)
            mob_why = ov.get("models", "") if mob else ""
            rel, conds = impls.get(aegis, ("", []))
            if not mob and on in ("enemy", "both", "ground"):
                races = races_in(conds)
                status_on_target = bool(r.get("Status")) and target in ("Attack",) or any(
                    BOSS_IMMUNE_NOTE in n.get("note", "") for n in notes.get(sid, []))
                if status_on_target:
                    mob, mob_why = NON_BOSS_MOB, "技能會給目標狀態；Boss 假人狀態免疫（mob.cpp MobDatabase::loadingFinished MD_STATUSIMMUNE）"
                elif races:
                    mob, mob_why = RACE_MOB[races[0]], f"技能檔裡有 {races[0]} 的判斷（{rel}）"
            if not mob and on in ("enemy", "both", "ground"):
                mob = DEFAULT_MOB
            # -- trap cells: a fresh map visit so earlier traps do not block the cell
            # (skill.cpp skill_pos_maxcount_check -> skill_check_unit_range, UF_NOREITERATION;
            # skill_reiteration 0 in conf/battle/skill.conf).
            unit = (r.get("Unit") or {})
            uflags = unit.get("Flag") or {}
            if on == "trap" or (target == "Ground" and (uflags.get("NoReiteration") or uflags.get("NoOverlap"))):
                if "#fresh" not in setup:
                    setup.insert(0, "#fresh")
            # -- runnable?
            runnable = ov.get("runnable", True)
            why = ov.get("why", "")
            if flags.get("IsEnsemble"):
                runnable, why = False, ENSEMBLE_WHY
            elif flags.get("IsChorus") and aegis != "WM_GREAT_ECHO":
                runnable, why = False, CHORUS_WHY
            elif flags.get("IsWedding"):
                runnable, why = False, "要結婚對象（IsWedding）"
            elif flags.get("IsGuild") or flags.get("GuildOnly"):
                runnable, why = False, "要公會（IsGuild/GuildOnly）；測試帳號沒有公會"
            if skip and runnable:
                runnable, why = False, "；".join(skip)
            # -- expected evidence
            status_name = str(r.get("Status") or "")
            expect = {
                "server": {"Attack": "ZC_NOTIFY_SKILL（skill_hit）或 ZC_USE_SKILL（skill_result ok）",
                           "Self": "ZC_USE_SKILL（skill_result ok）", "Support": "ZC_USE_SKILL（skill_result ok）",
                           "Ground": "ZC_NOTIFY_GROUNDSKILL 或 ZC_SKILL_ENTRY（skill_unit）",
                           "Trap": "ZC_SKILL_ENTRY（skill_unit）"}.get(target, ""),
                "effects": [str(e) for k, v in effects.get(sid, {}).items()
                            if k not in ("id", "groundEffectId") and isinstance(v, list) for e in v],
                "status": status_name,
                "efst": efst.get(icons.get(status_name.lower(), "").removeprefix("EFST_"), 0) if status_name else 0,
                "unit": str(unit.get("Id") or ""),
                "number": "damage" if target == "Attack" else "",
                "setup_fail_causes": SETUP_CAUSES,
            }
            # Client batch 12: the IDs that play only as a damage packet comes
            # (EffectManager.js spamSkillDamage): skill_sweep.py drops them for a
            # cast answered with ZC_USE_SKILL alone.
            own = effects.get(sid, {})
            damage_keys = ("damageEffectIdOnCaster", "damageEffectIdOnTarget")
            other_ids = {str(e) for k, v in own.items() if k not in ("id", "groundEffectId", *damage_keys)
                         and isinstance(v, list) for e in v}
            expect["damage_only_effects"] = sorted({str(e) for k in damage_keys for e in own.get(k, [])} - other_ids)
            if ov.get("expect_extra"):
                expect["extra"] = ov["expect_extra"]
            code = cpp_cases.get(aegis, [])
            code_refs = code + ([rel] if rel else [])
            cond_lines = conds
            modeled = bool(ov) or not (code or [c for c in conds if "clif_skill_fail" in c or "pc_is" in c or "RC_" in c])
            old = old_plan.get((str(job), str(sid)), {})
            casts = ["enemy", "ally"] if on == "both" else [on if target != "Passive" else "passive"]
            # The columns ro_client --skill-sweep reads (skill_sweep_plan.cpp read_plan),
            # so tools/testing/skill_sweep.py can write a plan straight from the cases.
            delay = max(int(sl.by_level(r.get("AfterCastActDelay"), max_level) or 0),
                        int(sl.by_level(r.get("AfterCastWalkDelay"), max_level) or 0))
            special = [k for k in ("IsQuest", "IsNpc", "IsWedding", "IsGuild", "IsSpirit", "IsChorus", "PartyOnly",
                                   "GuildOnly", "NoTargetSelf", "NoTargetEnemy") if flags.get(k)]
            plan_cols = {
                "max_level": max_level, "kind": "passive" if target == "Passive" else "active", "target": target_kind,
                "inf": sl.TARGET_INF.get(target_kind, 0),
                "effects": ";".join(str(e) for k, v in effects.get(sid, {}).items()
                                    if k not in ("id", "groundEffectId") and isinstance(v, list) for e in v),
                "items": ";".join(f"{i['item']}:{i['amount']}" for i in items),
                "ammo": ";".join(f"{a['type']}:{a['item']}" for a in ammo_items[:1]),
                "weapons": ";".join(f"{w['type']}:{w['item']}" for w in weapon_items + gear),
                "state": state, "status": ";".join(status_need), "pre_skill": pre.get("skill", "") if pre.get("by") != "ally" else (pre.get("skill") or ""),
                "pre_status": pre.get("efst", "") or "", "spheres": sl.by_level(req.get("SpiritSphereCost"), max_level) or "",
                "delay_ms": delay, "cooldown_ms": int(sl.by_level(r.get("Cooldown"), max_level) or 0),
                "range": sl.by_level(r.get("Range"), max_level) if r.get("Range") is not None else "",
                "flags": ";".join(special),
            }
            for cast in casts:
                cid = f"{job}-{sid}-{cast}"
                old_res = old_results.get((str(job), str(sid), cast)) or old_results.get((str(job), str(sid), ""))
                changed = []
                if old:
                    if cast in ("enemy", "ground") and mob and mob != DEFAULT_MOB:
                        changed.append(f"目標改成 {mob}")
                    if setup or cleanup:
                        changed.append("加了前置／收尾指令")
                    old_w = {w.split(":")[1] for w in (old.get("weapons") or "").split(";") if ":" in w}
                    new_w = {str(w["item"]) for w in weapon_items + gear}
                    if new_w != old_w:
                        changed.append("武器／裝備改用 twRO 物品")
                    old_a = {a.split(":")[1] for a in (old.get("ammo") or "").split(";") if ":" in a}
                    if {str(a["item"]) for a in ammo_items} != old_a:
                        changed.append("彈藥改用 twRO 物品")
                old_class = old_res.get("class", "") if old_res else ""
                # No full retest (docs/4-status/43-testing/431-skill-ledger.md): a cast that already
                # drew its effect stays done even if the case now picks another
                # monster or item; the rest (rejected, no effect, no answer,
                # untested) are cast again with the setup.
                needs = target != "Passive" and runnable and old_class not in ("effect", "passive")
                cases.append({
                    "case_id": cid, "job_id": job, "job": tree["name"], "skill_id": sid, "aegis": aegis,
                    "name": info.get("name", ""), "max_level": max_level,
                    "kind": "passive" if target == "Passive" else "active",
                    "target_type": target, "cast_on": cast,
                    "mob": {"id": mob, "why": mob_why, "desc": MOBS.get(mob, "")} if mob and cast in ("enemy", "ground") else None,
                    "setup": {
                        "weapons": weapon_items, "gear": gear, "ammo": ammo_items[:1], "items": items,
                        "state": state, "state_how": STATE_TEXT.get(state, ""),
                        "spheres": sl.by_level(req.get("SpiritSphereCost"), max_level) or 0,
                        "souls": aegis.startswith("SP_") or aegis == "SOA_EXORCISM_OF_MALICIOUS_SOUL",
                        "ap": sl.by_level(req.get("ApCost"), max_level) or 0,
                        "hp_rate": sl.by_level(req.get("HpRateCost"), max_level) or 0,
                        "zeny": sl.by_level(req.get("ZenyCost"), max_level) or 0,
                        "pre": pre, "party_ally": cast == "ally" or bool(flags.get("PartyOnly")),
                        "commands": setup, "cleanup": cleanup,
                    },
                    "flags": [k for k, v in flags.items() if v],
                    "expect": expect,
                    "code_refs": code_refs, "code_conditions": cond_lines[:12],
                    "models": ov.get("models", ""), "models_src": ov.get("src", ""),
                    "code_modeled": modeled,
                    "runnable": runnable, "why_not": why,
                    "jobs": jobs_of.get(sid, []),
                    "known_rules": [n.get("note", "") for n in notes.get(sid, []) if n.get("state") == "server"],
                    "round2": {"class": old_class, "reason": old_res.get("reason", "") if old_res else ""},
                    "plan": {**plan_cols, "cast_on": cast if cast != "passive" else "passive"},
                    "map": ov.get("map", ""), "retries": ov.get("retries", 0), "shot_checked": ov.get("shot_checked", ""), "server_rule": ov.get("server_rule", ""),
                    "client_bug": next((g for g, names in CLIENT_BUG.items()
                                        if aegis in names or f"{aegis}#{cast}" in names), ""),
                    "setup_changed": changed, "round3": "needed" if needs else ("passive" if target == "Passive" else
                                                                             "skip" if not runnable else "done"),
                })

    os.makedirs(os.path.dirname(args.out), exist_ok=True)
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"generated_by": "tools/skill_cases/gen_skill_cases.py",
                   "sources": {"rathena": "upstream/rathena (db/re, src/map)", "twro_items": os.path.relpath(args.twro_items, ROOT),
                               "appearance": os.path.relpath(args.appearance, ROOT)},
                   "mobs": MOBS, "cases": cases}, f, ensure_ascii=False, indent=1)
    # Ledger notes (tools/testing/skill_ledger.py --notes, state "setup"): a
    # skill whose case sets up something its earlier cast lacked counts as
    # untested until a cast after ROUND3_SINCE.
    notes_path = os.path.join(os.path.dirname(args.out), "ledger-setup-notes.tsv")
    seen = set()
    with open(notes_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("skill_id\tstate\tarea\tdone_at\tnote\n")
        for c in cases:
            if c["round3"] != "needed" or not c["setup_changed"] or c["skill_id"] in seen:
                continue
            seen.add(c["skill_id"])
            f.write(f"{c['skill_id']}\tsetup\tsetup\t{ROUND3_SINCE}\t第三輪補前置條件（{c['case_id']}）："
                    f"{'、'.join(c['setup_changed'])}\n")
        # Round 5: a case whose result a rathena rule decides (case server_rule).
        for c in cases:
            if c.get("server_rule"):
                # Later than the setup note, so the ledger reads this one first.
                f.write(f"{c['skill_id']}\tserver\trule\t2026-12-12T05:00:00\t{c['server_rule']}\n")
    by_job = {}
    for c in cases:
        d = by_job.setdefault((c["job_id"], c["job"]), {"cases": 0, "active": 0, "passive": 0, "skip": 0, "needed": 0,
                                                         "jobs_covered": 0})
        d["cases"] += 1
        d["passive" if c["kind"] == "passive" else "active"] += 1
        d["skip"] += c["round3"] == "skip"
        d["needed"] += c["round3"] == "needed"
    total = {k: sum(d[k] for d in by_job.values()) for k in ("cases", "active", "passive", "skip", "needed")}
    print(f"{len(cases)} cases, {len(by_job)} jobs -> {args.out}; " + ", ".join(f"{k} {v}" for k, v in total.items()),
          file=sys.stderr)
    if args.summary:
        inherit = {}
        for tree in app["skill_tree"]:
            inherit[tree["job"]] = sum(1 for _s, sid in tree["slots"] if first[sid]["job"] != tree["job"])
        print("| 職業 | ID | 案例 | 主動 | 被動 | 不能自動測 | 第三輪要測 | 沿用其他職業的技能 |")
        print("| --- | --- | --- | --- | --- | --- | --- | --- |")
        for tree in app["skill_tree"]:
            d = by_job.get((tree["job"], tree["name"]), {"cases": 0, "active": 0, "passive": 0, "skip": 0, "needed": 0})
            print(f"| {tree['name']} | {tree['job']} | {d['cases']} | {d['active']} | {d['passive']} | {d['skip']} | "
                  f"{d['needed']} | {inherit[tree['job']]} |")
        print(f"| 合計 | | {total['cases']} | {total['active']} | {total['passive']} | {total['skip']} | {total['needed']} | |")


if __name__ == "__main__":
    main()
