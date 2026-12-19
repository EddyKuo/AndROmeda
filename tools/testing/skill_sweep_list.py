#!/usr/bin/env python3
"""Every job's skills, one row per skill-tree slot, for the skill sweep.

Reads the skill tree, skill names and skill effects from the appearance table
(build/appearance_db.json: skill_tree, skills, skill_effects; made by
tools/datagen/build_appearance.py) and each skill's target type and requirements from
rathena's skill database (rathena/db/re/skill_db.yml), and writes

  * a TSV that ro_client --skill-sweep reads (one row per job and skill), and
  * a Markdown table for docs/4-status/43-testing/437-skill-list.md.

A skill that more than one job lists is tested once, at the job that lists it
first (skill_tree order: Novice, first jobs, second jobs, ...); the other rows
name that job in first_job and reuse its result.

Usage:
  python tools/testing/skill_sweep_list.py --appearance build/appearance_db.json \
      --rathena upstream/rathena --tsv build/skill_list.tsv \
      --markdown docs/4-status/43-testing/437-skill-list.md
"""
import argparse
import json
import os
import re
import sys


# ---------------------------------------------------------------- YAML subset
# rathena's db/*.yml use block mappings, block sequences of mappings and plain
# scalars only; this reads that subset (no flow style, anchors or multi-line
# strings) so the tool needs no third-party module.
def _scalar(text):
    text = text.strip()
    if len(text) >= 2 and text[0] == text[-1] and text[0] in "\"'":
        return text[1:-1]
    if text in ("true", "false"):
        return text == "true"
    if re.fullmatch(r"-?\d+", text):
        return int(text)
    return text


def _strip_comment(line):
    quote = None
    for i, ch in enumerate(line):
        if quote:
            if ch == quote:
                quote = None
        elif ch in "\"'":
            quote = ch
        elif ch == "#" and (i == 0 or line[i - 1] in " \t"):
            return line[:i]
    return line


def parse_yaml(text):
    lines = []
    for raw in text.splitlines():
        line = _strip_comment(raw).rstrip()
        if line.strip():
            lines.append((len(line) - len(line.lstrip(" ")), line.strip()))
    pos = 0

    def block(indent):
        nonlocal pos
        if pos >= len(lines):
            return None
        if lines[pos][1].startswith("- ") or lines[pos][1] == "-":
            items = []
            while pos < len(lines) and lines[pos][0] == indent and lines[pos][1].startswith("-"):
                rest = lines[pos][1][1:].strip()
                if not rest:
                    pos += 1
                    items.append(block(lines[pos][0]) if pos < len(lines) and lines[pos][0] > indent else None)
                    continue
                if re.match(r"^[^\s:]+:(\s|$)", rest):
                    # "- Key: value" starts a mapping at the column after "- ".
                    lines[pos] = (indent + 2, rest)
                    items.append(block(indent + 2))
                else:
                    items.append(_scalar(rest))
                    pos += 1
            return items
        mapping = {}
        while pos < len(lines) and lines[pos][0] == indent and not lines[pos][1].startswith("- "):
            key, _, value = lines[pos][1].partition(":")
            pos += 1
            if value.strip():
                mapping[key.strip()] = _scalar(value)
            elif pos < len(lines) and lines[pos][0] > indent:
                mapping[key.strip()] = block(lines[pos][0])
            elif pos < len(lines) and lines[pos][0] == indent and lines[pos][1].startswith("- "):
                mapping[key.strip()] = block(indent)  # a sequence at the key's own column
            else:
                mapping[key.strip()] = None
        return mapping

    return block(lines[0][0]) if lines else None


# ------------------------------------------------------------------- rathena
def by_level(value, level):
    """A skill_db value that is a number or a list of {Level, ...}: the one for level."""
    if value is None:
        return 0
    if isinstance(value, list):
        best = 0
        for row in value:
            if isinstance(row, dict) and row.get("Level", 0) <= level:
                best = next((v for k, v in row.items() if k != "Level"), best)
        return best
    return value


def load_items(rathena):
    """rathena item_db AegisName -> Id, and per (Type, SubType) the items in file order."""
    names, by_type = {}, {}
    for name in ("item_db_etc.yml", "item_db_usable.yml", "item_db_equip.yml"):
        path = os.path.join(rathena, "db", "re", name)
        current = {}
        with open(path, encoding="utf-8") as f:
            for line in f:
                m = re.match(r"^  - Id: (\d+)", line)
                if m:
                    current = {"Id": int(m.group(1))}
                    continue
                m = re.match(r"^    (AegisName|Type|SubType|EquipLevelMin): (\S+)", line)
                if m and current:
                    current[m.group(1)] = m.group(2)
                    if m.group(1) == "AegisName":
                        names[m.group(2)] = current["Id"]
                    if m.group(1) == "SubType" or (m.group(1) == "Type" and m.group(2) == "Armor"):
                        by_type.setdefault((current.get("Type"), current.get("SubType", "")), []).append(current)
                m = re.match(r"^    (Locations|Jobs|Classes):", line)
                if m and current:
                    current["_block"] = m.group(1)
                    if m.group(1) == "Locations":
                        current["_loc"] = True
                    continue
                m = re.match(r"^    Gender: (\S+)", line)
                if m and current:
                    current["Gender"] = m.group(1)
                m = re.match(r"^      (\w+): (true|false)", line)
                if m and current and current.get("_block") in ("Jobs", "Classes"):
                    current.setdefault(current["_block"], {})[m.group(1)] = m.group(2) == "true"
                elif re.match(r"^    \w", line) and current:
                    current["_block"] = ""
                m = re.match(r"^      Left_Hand: true", line)
                if m and current.get("Type") == "Armor":
                    current["shield"] = True
    return names, by_type


# Job ID -> (rathena item_db Jobs key, sex): who may wear an item
# (rathena/doc/item_db.txt "Jobs", "Gender"). Third and fourth jobs wear
# their second job's items. The upper-type (Classes) is not mapped here:
# rathena's tiers have exceptions (map.hpp: MAPID_NIGHT_WATCH sits with
# the third jobs, MAPID_SPIRIT_HANDLER with the second), so for_job only
# takes items without a Classes limit.
JOB_KEY = {
    0: "Novice", 1: "Swordman", 2: "Mage", 3: "Archer", 4: "Acolyte", 5: "Merchant", 6: "Thief",
    7: "Knight", 8: "Priest", 9: "Wizard", 10: "Blacksmith", 11: "Hunter", 12: "Assassin",
    14: "Crusader", 15: "Monk", 16: "Sage", 17: "Rogue", 18: "Alchemist", 19: "BardDancer", 20: "BardDancer",
    23: "SuperNovice", 24: "Gunslinger", 25: "Ninja",
    4008: "Knight", 4009: "Priest", 4010: "Wizard", 4011: "Blacksmith", 4012: "Hunter", 4013: "Assassin",
    4015: "Crusader", 4016: "Monk", 4017: "Sage", 4018: "Rogue", 4019: "Alchemist", 4020: "BardDancer",
    4021: "BardDancer", 4046: "Taekwon", 4047: "StarGladiator", 4049: "SoulLinker",
    4054: "Knight", 4055: "Wizard", 4056: "Hunter", 4057: "Priest", 4058: "Blacksmith", 4059: "Assassin",
    4066: "Crusader", 4067: "Sage", 4068: "BardDancer", 4069: "BardDancer", 4070: "Monk", 4071: "Alchemist",
    4072: "Rogue", 4190: "SuperNovice", 4211: "KagerouOboro", 4212: "KagerouOboro", 4215: "Rebellion",
    4218: "Summoner", 4239: "StarGladiator", 4240: "SoulLinker",
    4252: "Knight", 4253: "Blacksmith", 4254: "Assassin", 4255: "Wizard", 4256: "Priest", 4257: "Hunter",
    4258: "Crusader", 4259: "Alchemist", 4260: "Rogue", 4261: "Sage", 4262: "Monk", 4263: "BardDancer",
    4264: "BardDancer", 4302: "StarGladiator", 4303: "SoulLinker", 4304: "KagerouOboro",
    4305: "KagerouOboro", 4306: "Rebellion", 4307: "SuperNovice", 4308: "Summoner",
}
BLOCKERS = {"LK_BERSERK", "PA_GOSPEL", "MO_STEELBODY", "WL_STASIS", "RA_WUGRIDER", "SC_INVISIBILITY", "KO_ZANZOU"}
# rathena skill_db: the soul link that puts a job's IsSpirit skills in its tree.
SOUL_LINK_ID = {
    "Alchemist": 445, "Monk": 447, "StarGladiator": 448, "Sage": 449, "Crusader": 450, "SuperNovice": 451,
    "Knight": 452, "Wizard": 453, "Priest": 454, "BardDancer": 455, "Rogue": 456, "Assassin": 457,
    "Blacksmith": 458, "Hunter": 460, "SoulLinker": 461,
}
# skill_db State -> the status it checks (rathena skill.cpp
# skill_check_condition_castbegin: ST_MOONSTANCE needs SC_LUNARSTANCE, ...;
# SC_UNIVERSESTANCE passes them all but is not needed).
STANCE_STATUS = {"Sunstance": "Sunstance", "Moonstance": "Lunarstance", "Starstance": "Starstance",
                 "Universestance": "Universestance"}
# Jobs only one sex can be (rathena pc_jobchange refuses the other sex).
FEMALE_JOBS = {20, 4021, 4069, 4264, 4212, 4305}
MALE_JOBS = {19, 4020, 4068, 4263, 4211, 4304}


def job_sex(job_id):
    return "Female" if job_id in FEMALE_JOBS else "Male"


def wearable(row, job_id):
    jobs = row.get("Jobs")
    if jobs:
        key = JOB_KEY.get(job_id)
        allowed = jobs.get(key) if key in jobs else jobs.get("All", False)
        if not allowed:
            return False
    classes = row.get("Classes")
    if classes and not classes.get("All"):
        return False
    return row.get("Gender", "Both") in ("Both", job_sex(job_id))


def representative(by_type, type_, sub, job_id=None):
    """A low-level item of that type the job can wear: the first in the
    file with EquipLevelMin <= 1, else the lowest level one."""
    rows = [r for r in by_type.get((type_, sub), []) if job_id is None or wearable(r, job_id)]
    rows.sort(key=lambda r: int(r.get("EquipLevelMin", "0")) > 1)
    return rows[0]["Id"] if rows else 0


TARGET_INF = {"Attack": 1, "Ground": 2, "Self": 4, "Support": 16, "Trap": 32}


def cast_on(target, flags):
    """Who the sweep casts a skill on: enemy, self, ally, both (an enemy and
    an ally, two casts), ground, trap or passive.

    rathena/src/map/skill.cpp skill_castend_id_check: an Attack skill (or a
    Self skill flagged NoTargetSelf, a combo) checks the target with
    BCT_ENEMY; NoTargetEnemy gives BCT_NOENEMY; any other skill checks
    nothing (so a Support skill may go on an enemy too, e.g. Heal on an
    undead), and PartyOnly / GuildOnly add BCT_PARTY / BCT_GUILD when the
    target is not the caster. rathena/src/map/clif.cpp
    clif_parse_UseSkillToId sends a Self skill to the caster whatever the
    client named; rathena/src/map/unit.cpp unit_skilluse_id2 refuses a
    NoTargetSelf skill on the caster.
    """
    # "trap" is both a trap placed on a cell (IsTrap Ground) and a TargetType
    # Trap skill cast on a trap (HT_REMOVETRAP, HT_SPRINGTRAP): ro_client's
    # skill_sweep_combo.cpp places a trap for the latter and casts on it.
    if target in ("Passive", "Ground", "Trap"):
        return target.lower()
    party = flags.get("PartyOnly") or flags.get("GuildOnly")
    if target == "Attack":
        return "both" if party else "enemy"  # BCT_ENEMY | BCT_PARTY: RK_PHANTOMTHRUST, AB_CLEARANCE, SA_DISPELL
    if target == "Self":
        return "enemy" if flags.get("NoTargetSelf") else "self"  # combos go on the attacked target
    if target == "Support":
        return "ally" if party or flags.get("NoTargetEnemy") else "both"
    return target.lower()


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--appearance", default="build/appearance_db.json")
    ap.add_argument("--rathena", required=True, help="rathena checkout (read only)")
    ap.add_argument("--tsv", required=True)
    ap.add_argument("--markdown")
    args = ap.parse_args()

    with open(args.appearance, encoding="utf-8") as f:
        app = json.load(f)
    skills = {s["id"]: s for s in app["skills"]}
    effects = {e["id"]: e for e in app["skill_effects"]}
    with open(os.path.join(args.rathena, "db", "re", "skill_db.yml"), encoding="utf-8") as f:
        db = parse_yaml(f.read())
    rskills = {row["Id"]: row for row in db["Body"]}
    item_ids, by_type = load_items(args.rathena)
    # Ammo item ID -> its SubType (Arrow, Bullet, ...).
    ammo_type = {it["Id"]: sub for (type_, sub), rows in by_type.items() if type_ == "Ammo" for it in rows}
    shield = next((r["Id"] for r in by_type.get(("Armor", ""), []) if r.get("shield")), 0)

    # skill_db Status (the status a skill gives) -> skills giving it, so a
    # skill whose Requires.Status is not on can have that skill cast first.
    gives = {}
    # Status name -> its EFST number: rathena db/re/status.yml Icon, then
    # roBrowserLegacy src/DB/Status/StatusConst.js (the numbers the client
    # gets), so the sweep can tell the status is already on.
    with open(os.path.join(args.rathena, "db", "re", "status.yml"), encoding="utf-8") as f:
        # Only "Status:" and its "Icon:" are needed; parse_yaml stops early on this file.
        icons = {m.group(1).lower(): m.group(2) for m in
                 re.finditer(r"^  - Status: (\w+)\s*\n(?:    (?!Icon:).*\n)*?    Icon: (\w+)", f.read(), re.M)}
    const_js = os.path.join(args.rathena, "..", "roBrowserLegacy", "src", "DB", "Status", "StatusConst.js")
    efst = {}
    if os.path.exists(const_js):
        with open(const_js, encoding="utf-8", errors="replace") as f:
            efst = {m.group(1): int(m.group(2)) for m in re.finditer(r"^\s*([A-Z0-9_]+)\s*:\s*(\d+)", f.read(), re.M)}
    for row in db["Body"]:
        if row.get("Status"):
            gives.setdefault(str(row["Status"]).lower(), []).append(row["Id"])

    first = {}  # skill id -> job that lists it first
    rows = []
    for tree in app["skill_tree"]:
        for _slot, skill_id in tree["slots"]:
            first.setdefault(skill_id, tree)
            info = skills.get(skill_id, {})
            r = rskills.get(skill_id, {})
            max_level = info.get("max_level") or r.get("MaxLevel", 1)
            target = r.get("TargetType", "Passive")
            flags = r.get("Flags") or {}
            # WM_REVERBERATION is TargetType Attack with IsTrap (rathena
            # skill_db.yml): a ground cast of it is dropped (clif.cpp
            # clif_parse_UseSkillToPos needs INF_GROUND_SKILL), so only
            # ground skills become traps.
            if target == "Trap" or (flags.get("IsTrap") and target == "Ground"):
                target_kind = "Trap"
            else:
                target_kind = target
            req = r.get("Requires") or {}
            items = []
            for cost in req.get("ItemCost") or []:
                if cost.get("Level") and cost["Level"] != max_level:
                    continue
                items.append(f"{item_ids.get(cost['Item'], 0)}:{cost.get('Amount', 1)}")
            ammo = [k for k, v in (req.get("Ammo") or {}).items() if v]
            # Ammo the job can fire (rathena pc.cpp ammo_check_weapon: arrows
            # need a bow, bullets a gun, ...): gun jobs take bullets and a
            # revolver, not the first ammo listed (GS_TRIPLEACTION lists Arrow).
            gun_job = JOB_KEY.get(tree["job"]) in ("Gunslinger", "Rebellion")
            if gun_job and "Bullet" in ammo:
                ammo = ["Bullet"] + [a for a in ammo if a != "Bullet"]
            ammo_items = [f"{a}:{representative(by_type, 'Ammo', a)}" for a in ammo]
            weapons = [k for k, v in (req.get("Weapon") or {}).items() if v]
            if gun_job and ammo and ammo[0] == "Bullet" and not weapons:
                weapons = ["Revolver"]
            # Arrows are worn only with a bow, an instrument or a whip
            # (rathena pc.cpp pc_isequip, AMMO_ARROW with
            # battle_config.ammo_check_weapon): a skill that takes arrows but
            # names no weapon (WM_REVERBERATION) gets the first of those the
            # job can hold.
            if ammo and ammo[0] == "Arrow" and not weapons:
                weapons = [next((w for w in ("Bow", "Musical", "Whip")
                                 if representative(by_type, "Weapon", w, tree["job"])), "Bow")]
            weapon_items = []
            if weapons and "Fist" not in weapons:
                for w in weapons:
                    item = representative(by_type, "Weapon", w, tree["job"])
                    if item:
                        weapon_items.append(f"{w}:{item}")
            state = req.get("State") or ""
            if state == "Shield" and shield:
                weapon_items.append(f"Shield:{shield}")
            status = ";".join(k for k, v in (req.get("Status") or {}).items() if v)
            # The skill that gives the first required status, preferring one
            # in this job's tree (skill_db Requires.Status, e.g.
            # GC_POISONSMOKE needs Poisoningweapon from GC_POISONINGWEAPON).
            pre_skill = 0
            pre_status = 0
            tree_skills = {s for _slot, s in tree["slots"]}
            for need in [k for k, v in (req.get("Status") or {}).items() if v][:1]:
                givers = gives.get(need.lower(), [])
                pre_skill = next((g for g in givers if g in tree_skills), givers[0] if givers else 0)
                pre_status = efst.get(icons.get(need.lower(), "").removeprefix("EFST_"), 0)
            # IsSpirit skills (KN_ONEHAND, AM_TWILIGHT1...) are only in the
            # tree while the job's soul link is on (rathena pc.cpp
            # pc_calc_skilltree: INF2_ISSPIRIT needs SC_SPIRIT): the sweep
            # links the hero with @useskill <link> 5 self first.
            # Star Emperor stances: State Sunstance and the like (rathena
            # skill.cpp skill_check_condition_castbegin ST_SUNSTANCE ...)
            # need that stance's status. The sweep casts the stance first
            # unless its EFST is on (the stances are toggles, skills/
            # taekwon/skill_factory_taekwon.cpp StatusSkillImpl end_if_running);
            # SJ_PROMINENCEKICK failed (USESKILL_FAIL) after SJ_LUNARSTANCE
            # had replaced the sun stance.
            if state in STANCE_STATUS and not pre_skill:
                need = STANCE_STATUS[state]
                givers = gives.get(need.lower(), [])
                pre_skill = next((g for g in givers if g in tree_skills), givers[0] if givers else 0)
                pre_status = efst.get(icons.get(need.lower(), "").removeprefix("EFST_"), 0)
            if (r.get("Flags") or {}).get("IsSpirit") and not pre_skill:
                pre_skill = SOUL_LINK_ID.get(JOB_KEY.get(tree["job"], ""), 0)
            # Requires.Equipment (e.g. NC_ACCELERATION's Accelerator): worn
            # like the shield, as Equip:<item>.
            # Any one of them will do (skill.cpp skill_check_condition_castend
            # checks pc_checkequip for each and passes on the first found),
            # so only the first is given.
            equipment = [item_ids[name] for name, need in (req.get("Equipment") or {}).items()
                         if need and item_ids.get(name)]
            # The Mado Gear parts only have to be carried (skill.cpp
            # skill_check_condition_castend: pc_search_inventory for
            # NC_ACCELERATION ... NC_STEALTHFIELD); the rest must be worn.
            carried = ("NC_ACCELERATION", "NC_SELFDESTRUCTION", "NC_SHAPESHIFT", "NC_EMERGENCYCOOL",
                       "NC_MAGNETICFIELD", "NC_NEUTRALBARRIER", "NC_STEALTHFIELD")
            # An Equipment item that is itself ammo of the skill's Ammo type
            # (RL_P_ALTER's Silver_Bullet, a Bullet) is worn as the ammo: two
            # ammo items cannot both be worn, so it replaces the representative.
            ammo_equip = next((e for e in equipment if ammo_type.get(e) in ammo), None)
            if equipment and r.get("Name") in carried:
                items.append(f"{equipment[0]}:1")
            elif ammo_equip:
                kind = ammo_type[ammo_equip]
                ammo_items = [f"{kind}:{ammo_equip}"] + [a for a in ammo_items if a.split(":")[0] != kind]
            elif equipment:
                weapon_items.append(f"Equip:{equipment[0]}")
            spheres = by_level(req.get("SpiritSphereCost"), max_level)
            eff = effects.get(skill_id, {})
            effect_ids = []
            for key, value in eff.items():
                # fx-rest: groundEffectId is never played by roBrowserLegacy's
                # skill packets nor by this client, so it is not expected.
                if key in ("id", "groundEffectId") or not isinstance(value, list):
                    continue
                for e in value:
                    if str(e) not in effect_ids:
                        effect_ids.append(str(e))
            delay = max(int(by_level(r.get("AfterCastActDelay"), max_level) or 0),
                        int(by_level(r.get("AfterCastWalkDelay"), max_level) or 0))
            cooldown = int(by_level(r.get("Cooldown"), max_level) or 0)
            special = [k for k in ("IsQuest", "IsNpc", "IsWedding", "IsGuild", "IsSpirit", "IsChorus", "PartyOnly",
                                   "GuildOnly", "NoTargetSelf", "NoTargetEnemy")
                       if flags.get(k) or (r.get("Requires") or {}).get(k)]
            rows.append({
                "job_id": tree["job"], "job": tree["name"], "skill_id": skill_id,
                "aegis": info.get("aegis") or r.get("Name", ""), "name": info.get("name", ""),
                "max_level": max_level,
                "kind": "passive" if target == "Passive" else "active", "target": target_kind,
                "cast_on": cast_on(target_kind, flags),
                "inf": TARGET_INF.get(target_kind, 0),
                "effects": ";".join(effect_ids), "items": ";".join(items), "ammo": ";".join(ammo_items),
                "weapons": ";".join(weapon_items), "state": state, "status": status, "pre_skill": pre_skill or "", "pre_status": pre_status or "",
                "spheres": spheres or "",
                "delay_ms": delay, "cooldown_ms": cooldown, "flags": ";".join(special),
                "first_job_id": first[skill_id]["job"], "first_job": first[skill_id]["name"],
            })

    # Skills whose status blocks the job's later casts go last (rathena
    # status.yml NoCast: LK_BERSERK, MO_STEELBODY, SC_INVISIBILITY; Gospel
    # on self, status.cpp; WL_STASIS hits the caster; RA_WUGRIDER refuses
    # skills without AllowOnWarg, skill.cpp; KO_ZANZOU knocks the caster
    # 7 cells back, out of range of the dummy).
    order = {tree["job"]: i for i, tree in enumerate(app["skill_tree"])}
    rows.sort(key=lambda r: (order[r["job_id"]], r["aegis"] in BLOCKERS))

    columns = list(rows[0].keys())
    with open(args.tsv, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(columns) + "\n")
        for row in rows:
            f.write("\t".join(str(row[c]) for c in columns) + "\n")
    unique = {r["skill_id"] for r in rows}
    print(f"{len(app['skill_tree'])} jobs, {len(rows)} slots, {len(unique)} skills -> {args.tsv}", file=sys.stderr)
    counts = {}
    for r in rows:
        if r["first_job_id"] == r["job_id"]:
            counts[r["cast_on"]] = counts.get(r["cast_on"], 0) + 1
    print("cast_on (each skill once): " + ", ".join(f"{k} {v}" for k, v in sorted(counts.items())), file=sys.stderr)

    if args.markdown:
        write_markdown(args.markdown, app, rows)


TARGET_ZH = {"Passive": "被動", "Attack": "敵人", "Ground": "地面", "Self": "自己", "Support": "友方／自己",
             "Trap": "地面（陷阱）"}
CAST_ON_ZH = {"passive": "被動", "enemy": "敵人", "self": "自己", "ally": "隊友", "both": "敵人＋隊友",
              "ground": "地面", "trap": "地面（陷阱）"}


def write_markdown(path, app, rows):
    out = []
    jobs = app["skill_tree"]
    actives = sum(1 for r in rows if r["kind"] == "active" and r["first_job_id"] == r["job_id"])
    passives = sum(1 for r in rows if r["kind"] == "passive" and r["first_job_id"] == r["job_id"])
    out.append("# 437 全職業技能清單（技能實測用）\n")
    out.append("> 這份檔案由 `tools/testing/skill_sweep_list.py` 產生，不要手改；要更新請重跑產生器"
               "（用法見 [432-skill-sweep.md](432-skill-sweep.md)）。\n")
    out.append("資料來源：")
    out.append("- 職業的技能樹、技能中文名稱、最大等級、技能用到的效果 ID：`build/appearance_db.json` 的 `skill_tree`、"
               "`skills`、`skill_effects`（由 `tools/datagen/build_appearance.py` 從 twRO GRF 的 `skilltreeview.lub`、`skillinfolist.lub` "
               "與 roBrowserLegacy `src/DB/Skills/SkillEffect.js` 產生）。")
    out.append("- 施放對象、需要的物品、彈藥、武器、狀態、氣彈：`rathena/db/re/skill_db.yml` 的 `TargetType`、`Requires`。"
               "沒有 `TargetType` 的技能是被動。\n")
    out.append(f"共 {len(jobs)} 個職業、{len(rows)} 格、{len({r['skill_id'] for r in rows})} 個不重複技能"
               f"（主動 {actives}、被動 {passives}）。同一技能出現在多個職業時，只在「首次出現」的職業實測，"
               "其他職業的「首次出現」欄寫出那個職業。\n")
    out.append("欄位：施放對象照 rathena `TargetType`（敵人＝Attack、地面＝Ground、自己＝Self、友方＝Support、陷阱＝Trap）；"
               "需求欄的物品寫 `物品ID×數量`，彈藥、武器、狀態、`Status`（需要先有的狀態）照 rathena 原文。\n")
    for tree in jobs:
        own = [r for r in rows if r["job_id"] == tree["job"]]
        out.append(f"## {tree['name']}（{tree['job']}）\n")
        out.append("| 技能 ID | aegis | 名稱 | 最大等級 | 施放對象 | 效果 ID | 需求 | 首次出現 |")
        out.append("|---|---|---|---|---|---|---|---|")
        for r in own:
            needs = []
            if r["items"]:
                needs.append("物品 " + ", ".join(i.replace(":", "×") for i in r["items"].split(";")))
            if r["ammo"]:
                needs.append("彈藥 " + ", ".join(a.split(":")[0] for a in r["ammo"].split(";")))
            if r["weapons"]:
                needs.append("武器 " + ", ".join(w.split(":")[0] for w in r["weapons"].split(";")))
            if r["state"]:
                needs.append("狀態 " + r["state"])
            if r["status"]:
                needs.append("Status " + r["status"].replace(";", ", "))
            if r["spheres"]:
                needs.append(f"氣彈 {r['spheres']}")
            if r["flags"]:
                needs.append(r["flags"].replace(";", ", "))
            here = "（本職業）" if r["first_job_id"] == r["job_id"] else f"{r['first_job']}（{r['first_job_id']}）"
            name = r["name"].replace("|", "\\|")
            out.append(f"| {r['skill_id']} | {r['aegis']} | {name} | {r['max_level']} | {CAST_ON_ZH.get(r['cast_on'], r['cast_on'])}（{r['target']}）"
                       f"| {r['effects'].replace(';', ', ')} | {'；'.join(needs)} | {here} |")
        out.append("")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out))


if __name__ == "__main__":
    main()
