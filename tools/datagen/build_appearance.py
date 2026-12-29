#!/usr/bin/env python3
"""Build a local AppearanceDb manifest from installed resource archives."""

import argparse
import ast
from collections import defaultdict
import json
from pathlib import Path
import os
import re
import struct
import subprocess
import sys
import tempfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "twro_text"))
import own_names  # noqa: E402

DATAINFO = "data/luafiles514/lua files/datainfo/"
# Views 1-4 follow roBrowserLegacy src/DB/Items/ShieldTable.js. View 6 is
# inferred: rathena db/re/item_db_equip.yml gives Mad_Bunny (2189) View 6 and
# the archives hold <job>_<sex>_매드바니.spr next to the other generic views.
GENERIC_SHIELDS = {1: "가드", 2: "버클러", 3: "쉴드", 4: "미러쉴드", 6: "매드바니"}
# rathena item_db Locations -> AppearanceDb slots. Costume_* locations draw
# like their base location.
LOCATION_SLOTS = {"Head_Top": "hat_top", "Head_Mid": "hat_middle", "Head_Low": "hat_bottom",
                  "Right_Hand": "weapon", "Both_Hand": "weapon", "Left_Hand": "shield",
                  "Garment": "robe"}
VARIANTS = (("male", "남"), ("female", "여"))
HAT_SLOTS = ("hat_bottom", "hat_middle", "hat_top")


def run(tool, *arguments):
    # Resolve the tool path first: on Windows CreateProcess does not find a
    # relative path written with forward slashes (build/tools/Release/x.exe).
    resolved = Path(tool)
    if resolved.exists():
        tool = str(resolved.resolve())
    return subprocess.check_output([tool, *arguments], encoding="utf-8")


def text(value):
    if isinstance(value, str):
        return value
    return bytes.fromhex(value["bytes_hex"]).decode("cp949")


def read_table(args, identity, names, table):
    dump = run(args.lub_tool, "--grf", args.tables, DATAINFO + identity, DATAINFO + names)
    return [(int(key), text(value)) for key, value in json.loads(dump)[table]]


SKILLINFO = "data/luafiles514/lua files/skillinfoz/"


def read_skill_tree(args):
    """Skill tree layouts from skillinfoz/skilltreeview.lub.

    SKILL_TREEVIEW_FOR_JOB[job] = {[slot] = skill}: slots on a grid seven
    wide (slot 7 starts the second row). The file needs JOBID
    (jobinheritlist.lub) and SKID (skillid.lub), and calls
    JobSkillTab.ChangeSkillTabName, a table the game provides: ro_lub_dump
    stubs it. Parents come from JOB_INHERIT_LIST / JOB_INHERIT_LIST2 (job ->
    the job whose skills it inherits); names from datainfo/pcjobname.lub.
    """
    data = json.loads(run(args.lub_tool, "--grf", args.tables, "--stub", "JobSkillTab",
                          SKILLINFO + "jobinheritlist.lub", SKILLINFO + "skillid.lub",
                          SKILLINFO + "skilltreeview.lub", DATAINFO + "pcjobname.lub"))
    names ={int(job): name for job, name in data.get("PCJobNameTable", []) if isinstance(job, (int, float))}
    # The line runs through JOB_INHERIT_LIST alone (every job, with or without
    # a tree of its own); a job without a tree takes the tree of the job
    # JOB_INHERIT_LIST2 says it counts as (a transcendent third job: its third
    # job). rustnarok-client src/lua.rs skill_trees_from / SkillTrees::lineage
    # (MIT). Before this, a parent without a tree (4063 for Cardinal 4256)
    # ended the line, so Cardinal showed its own tab only.
    parents = {}
    for job, parent in data.get("JOB_INHERIT_LIST", []):
        if isinstance(job, (int, float)) and isinstance(parent, (int, float)) and int(job) != int(parent):
            parents[int(job)] = int(parent)
    same = {int(job): int(other) for job, other in data.get("JOB_INHERIT_LIST2", [])
            if isinstance(job, (int, float)) and isinstance(other, (int, float))}
    slots_of = {}
    for job, slots in data.get("SKILL_TREEVIEW_FOR_JOB", []):
        if not isinstance(job, (int, float)):
            continue
        slots_of[int(job)] = sorted([int(slot), int(skill)] for slot, skill in slots
                                    if isinstance(slot, (int, float)) and isinstance(skill, (int, float)))
    tree = []
    for job in sorted(set(slots_of) | set(parents)):
        cells = slots_of.get(job)
        if cells is None and job in same:
            cells = slots_of.get(same[job])
        # A job with no tree at all still gets an entry (no slots) so the line
        # goes on through it; the client shows no tab for it.
        entry = dict(job=job, name=names.get(job, ""), slots=cells or [])
        if job in parents:
            entry["parent"] = parents[job]
        tree.append(entry)
    return tree


def read_job_titles(args):
    """Job ID -> name from datainfo/pcjobname.lub (PCJobNameTable; needs JOBID)."""
    data = json.loads(run(args.lub_tool, "--grf", args.tables, SKILLINFO + "jobinheritlist.lub",
                          DATAINFO + "pcjobname.lub"))
    return {int(job): text(name) for job, name in data.get("PCJobNameTable", [])
            if isinstance(job, (int, float)) and text(name)}


def read_skills(args):
    """Skill names, levels, SP and ranges from the client's skill tables.

    skillinfolist.lub needs JOBID (jobidentity.lub, jobinheritlist.lub) and
    SKID (skillid.lub) defined first. twRO 2026 stores these strings as
    CP950 (Big5), unlike the CP949 sprite tables.
    """
    def big5(value):
        if isinstance(value, str):
            return value
        if isinstance(value, dict) and "bytes_hex" in value:
            return bytes.fromhex(value["bytes_hex"]).decode("cp950", errors="replace")
        if isinstance(value, (int, float)) and not isinstance(value, bool):
            return str(int(value)) if float(value).is_integer() else str(value)
        return ""

    def index(row):
        """Lua array position of a [key, value] pair; lua_next walks a table in
        hash order, so arrays are sorted by it."""
        key = row[0] if isinstance(row, list) and row else None
        return key if isinstance(key, (int, float)) and not isinstance(key, bool) else float("inf")

    def array(rows):
        """Values of a dumped Lua array in index order ([] for a scalar)."""
        if not isinstance(rows, list):
            return []
        return [value for _, value in sorted((r for r in rows if isinstance(r, list) and len(r) == 2), key=index)]

    def per_level(rows):
        return [int(amount) for amount in array(rows) if isinstance(amount, (int, float))]

    data = json.loads(run(args.lub_tool, "--grf", args.tables, DATAINFO + "jobidentity.lub",
                          SKILLINFO + "jobinheritlist.lub", SKILLINFO + "skillid.lub",
                          SKILLINFO + "skillinfolist.lub"))
    descriptions = json.loads(run(args.lub_tool, "--grf", args.tables, SKILLINFO + "skillid.lub",
                                  SKILLINFO + "skilldescript.lub"))
    lines = {int(key): [big5(line) for line in array(value)] for key, value in descriptions.get("SKILL_DESCRIPT", [])
             if isinstance(key, (int, float))}
    def need_list(rows):
        # [[index, [[1, skill], [2, level]]], ...] -> [[skill, level], ...]
        out = []
        for _, pair in sorted(rows or [], key=lambda row: row[0]):
            fields = dict((int(k), v) for k, v in pair)
            if isinstance(fields.get(1), (int, float)):
                out.append([int(fields[1]), int(fields.get(2, 1))])
        return out

    # JOB_INHERIT_LIST2: a transcendent third job counts as its third job for
    # the per-job prerequisites (rustnarok-client src/lua.rs skill_infos).
    same = [(int(job), int(other)) for job, other in data.get("JOB_INHERIT_LIST2", [])
            if isinstance(job, (int, float)) and isinstance(other, (int, float))]
    skills = []
    for key, value in data["SKILL_INFO_LIST"]:
        fields = {name: field for name, field in value}
        skill_id = int(key)
        entry = dict(id=skill_id, aegis=fields.get(1.0, ""), name=big5(fields.get("SkillName", "")),
                     max_level=int(fields.get("MaxLv", 0)), sp=per_level(fields.get("SpAmount")),
                     range=per_level(fields.get("AttackRange")), description=lines.get(skill_id, []))
        # skill-tree lines: what a skill needs first. _NeedSkillList for
        # every job, NeedSkillList[job] where it differs by job
        # (skillinfolist.lub; rustnarok-client lua.rs needs / job_needs).
        if needs := need_list(fields.get("_NeedSkillList")):
            entry["needs"] = needs
        job_needs = {int(job): need_list(rows) for job, rows in fields.get("NeedSkillList") or []
                     if isinstance(job, (int, float))}
        for job, other in same:
            if other in job_needs and job not in job_needs:
                job_needs[job] = job_needs[other]
        if job_needs:
            entry["job_needs"] = [[job, rows] for job, rows in sorted(job_needs.items())]
        skills.append(entry)
    return sorted(skills, key=lambda skill: skill["id"])


def name_skills(skills, ours):
    """Our own Chinese (tools/twro_text/own_names.py) for the skills skillinfolist.lub has no name for: those of
    monsters, mercenaries and items. A skill that is not in it at all gets an entry with its name only."""
    known = {skill["id"] for skill in skills}
    for skill in skills:
        skill["name"] = own_names.better(skill["name"], ours.get(skill["id"], ("", ""))[1])
    skills += [dict(id=skill_id, aegis=aegis, name=name) for skill_id, (aegis, name) in ours.items()
               if skill_id not in known]
    return sorted(skills, key=lambda skill: skill["id"])


STATEICON = "data/luafiles514/lua files/stateicon/"


ENTRYQUEUE = "data/luafiles514/lua files/entryqueue/entryqueuelist.lub"


def read_battlegrounds(args):
    """The battleground queue list (EntryQueueList in entryqueuelist.lub), in
    the table's order. The fields are the ones rustnarok-client reads
    (src/lua.rs battlegrounds): BattleFieldName is what CZ_REQ_ENTRY_QUEUE_APPLY
    sends (rathena battleground_db Name), the rest is shown. twRO stores the
    shown text as CP950 (Big5)."""
    def text(value):
        if isinstance(value, str):
            return value
        if isinstance(value, dict) and "bytes_hex" in value:
            return bytes.fromhex(value["bytes_hex"]).decode("cp950", errors="replace")
        return ""

    def number(value):
        return int(value) if isinstance(value, (int, float)) and not isinstance(value, bool) else 0

    try:
        data = json.loads(run(args.lub_tool, "--grf", args.tables, ENTRYQUEUE))
    except Exception as error:  # older data has no entry queue table
        print(f"no battleground list: {error}", file=sys.stderr)
        return []
    out = []
    for index, rows in sorted(data.get("EntryQueueList", []), key=lambda row: row[0]):
        fields = {key: value for key, value in rows if isinstance(rows, list)}
        out.append(dict(
            name=text(fields.get("BattleFieldName", "")),
            display=text(fields.get("DisplayBattleFieldName", "")),
            sizes=[number(fields.get("AllianceNum")), number(fields.get("EnemyNum"))],
            applies=[number(fields.get(key)) == 1 for key in ("PrivateApply", "PartyApply", "GuildApply")],
            condition=[number(fields.get("EnterCondType")), number(fields.get("EnterCondValue1")),
                       number(fields.get("EnterCondValue2"))],
            rewards=[text(fields.get(key, "")) for key in ("RewardWin", "RewardDraw", "RewardLose")],
            goal=text(fields.get("VictoryCond", "")),
            picture=text(fields.get("MiniMapFile", ""))))
    return out


def read_statuses(args):
    """Status icon names from stateiconinfo.lub (needs efstids.lub first).

    StateIconList[EFST id] has descript lines [text, colour]; the first line
    is the title, coloured COLOR_TITLE_BUFF, _DEBUFF or _TOGGLE. Strings are
    CP950 (Big5) like the skill tables.
    """
    def big5(value):
        if isinstance(value, dict):
            return bytes.fromhex(value["bytes_hex"]).decode("cp950", errors="replace")
        return value if isinstance(value, str) else ""

    data = json.loads(run(args.lub_tool, "--grf", args.tables, STATEICON + "efstids.lub",
                          STATEICON + "stateiconinfo.lub"))
    # stateiconimginfo.lub: StateIconImgList[priority][EFST id] = image file
    # under data/texture/effect/ (roBrowserLegacy StatusInfoLoader.js,
    # StatusIcons.js). Resource names are CP949.
    images = json.loads(run(args.lub_tool, "--grf", args.tables, STATEICON + "efstids.lub",
                            STATEICON + "stateiconimginfo.lub"))
    icons = {}
    for _, group in images.get("StateIconImgList", []):
        for efst, name in group or []:
            if isinstance(name, dict):
                name = bytes.fromhex(name["bytes_hex"]).decode("cp949", errors="replace")
            if isinstance(name, str) and name:
                icons[int(efst)] = name
    # Older statuses have no entry there: the official client keeps their
    # pictures built in. roBrowserLegacy lists them in StatusInfo.js
    # (StatusInfo[SC.NAME] = { icon: '...' }, SC values in StatusConst.js),
    # used as a fallback when --status-reference is given.
    if args.status_reference:
        consts = dict((name, int(value)) for name, value in re.findall(
            r"^\s*([A-Z0-9_]+):\s*(-?\d+),", (args.status_reference / "StatusConst.js").read_text(encoding="utf-8"),
            re.M))
        info = (args.status_reference / "StatusInfo.js").read_text(encoding="latin-1")
        for name, raw in re.findall(r"StatusInfo\[SC\.([A-Z0-9_]+)\]\s*=\s*\{\s*icon:\s*'([^']*)'", info):
            if name in consts and consts[name] not in icons:
                icons[consts[name]] = raw.encode("latin-1").decode("unicode_escape").encode("latin-1").decode(
                    "cp949", errors="replace")
    def colour(name):
        return tuple(int(v) for _, v in sorted(data.get(name, []), key=lambda row: row[0]))
    debuff_colour = colour("COLOR_TITLE_DEBUFF")
    statuses = []
    for key, value in data.get("StateIconList", []):
        fields = dict(value) if isinstance(value, list) else {}
        lines = [dict(line) for _, line in sorted(fields.get("descript") or [], key=lambda row: row[0])]
        if not lines:
            continue
        title = big5(lines[0].get(1.0))
        title_colour = tuple(int(v) for _, v in sorted(lines[0].get(2.0) or [], key=lambda row: row[0]))
        if not title:
            continue
        # Later lines describe the effect; "%s" lines are the time left.
        description = []
        for line in lines[1:]:
            text = re.sub(r"\^[0-9a-fA-F]{6}", "", big5(line.get(1.0)))
            if text.strip() and "%s" not in text:
                description.append(text)
        status = dict(id=int(key), name=title, debuff=title_colour == debuff_colour,
                      timed=bool(fields.get("haveTimeLimit")), description=description)
        if int(key) in icons:
            status["icon"] = icons[int(key)]
        statuses.append(status)
    # mechanics: statuses with a picture but no stateiconinfo.lub title were
    # dropped; roBrowserLegacy UI/Components/StatusIcons/StatusIcons.js draws
    # any status whose StatusTable entry has an icon, so they are kept with
    # an empty name (the client draws the picture alone).
    named = {status["id"] for status in statuses}
    statuses += [dict(id=efst, name="", debuff=False, timed=True, description=[], icon=icon)
                 for efst, icon in icons.items() if efst not in named]
    return sorted(statuses, key=lambda status: status["id"])


def name_statuses(statuses, ours):
    """Our own Chinese for the statuses whose title is empty or only "%s". Some of ours are the first line of twRO's
    own description, which is then not said twice."""
    for status in statuses:
        status["name"] = own_names.better(status["name"], ours.get(status["id"]))
        if status["description"][:1] == [status["name"]]:
            status["description"] = status["description"][1:]
    return statuses


# Effect rows the client can play (STR and SPR only), and the fields read.
EFFECT_TYPES = ("STR", "SPR", "CYLINDER", "3D")
EFFECT_FIELDS = {"type", "file", "texturePath", "attachedEntity", "duration", "head", "yOffset", "xOffset",
                 "delayOffset", "delayStart", "repeat", "stopAtEnd", "frame", "rand",
                 # CYLINDER (roBrowserLegacy src/Renderer/Effects/Cylinder.js)
                 "textureName", "topSize", "bottomSize", "height", "animation", "fade", "rotate", "alphaMax",
                 "red", "green", "blue", "blendMode", "angleX", "angleY", "angleZ", "posX", "posY", "posZ",
                 "totalCircleSides", "circleSides", "repeatTextureX",
                 # skill-hit-items: Cylinder.js angle*Random, rotateWithSource,
                 # rotateWithCamera, fixedPerspective; EffectManager.js spamSprite
                 # direction, stackable, delayFrame; EffectManager.js zIndex,
                 # renderBeforeEntities, castLoop, repeatDelay, delayLate (kept
                 # for later, see docs/9-archive/94-client-features/skill-hit-items.md §4).
                 "angleXRandom", "angleYRandom", "angleZRandom", "rotateWithSource", "rotateWithCamera",
                 "fixedPerspective", "direction", "stackable", "delayFrame", "zIndex", "renderBeforeEntities",
                 "castLoop", "repeatDelay", "delayLate"}
SKILL_EFFECT_KEYS = ("effectId", "effectIdOnCaster", "hitEffectId", "successEffectId", "successEffectIdOnCaster",
                     "damageEffectIdOnTarget", "damageEffectIdOnCaster", "beginCastEffectId", "groundEffectId",
                     "groundEffectIdByLevel", "castAuraEffectId",
                     # skill-hit-items: EffectManager.js spamSkillHit / spamSkillBeforeHit /
                     # spamSkillRelease / spamSkillSuccess
                     "hitEffectIdOnCaster", "beforeHitEffectId", "beforeHitEffectIdOnCaster", "releaseEffectId",
                     "firstHitEffectId", "successEffectIdOnCasterByLevel", "successEffectIdOnTargetByLevel")
# Boolean SkillEffect.js keys kept as true: hideCastAura (Entity.js onEntityCastSkill),
# hideCastBar (Entity.js 1778) and hitEffectOnce (EffectManager.js spamSkillHit).
SKILL_EFFECT_FLAGS = ("hideCastAura", "hideCastBar", "hitEffectOnce")


def js_string(raw):
    """A single-quoted JS literal from a latin-1 read: \\xNN escapes are CP949 bytes."""
    data = raw.encode("latin-1").decode("unicode_escape").encode("latin-1")
    try:
        return data.decode("cp949")
    except UnicodeDecodeError:
        return data.decode("latin-1")


def strip_js_comments(text):
    """JavaScript source without // and /* */ comments, keeping strings
    (a regex that stops a // comment at its first quote left the rest of a
    comment such as "// Kagerou's ..." in the code). Line breaks are kept."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c in "'\"`":
            j = i + 1
            while j < n and text[j] != c and text[j] != "\n":
                j += 2 if text[j] == "\\" else 1
            out.append(text[i:j + 1])
            i = j + 1
        elif text.startswith("//", i):
            end = text.find("\n", i)
            i = n if end < 0 else end
        elif text.startswith("/*", i):
            end = text.find("*/", i + 2)
            i = n if end < 0 else end + 2
        else:
            out.append(c)
            i += 1
    return "".join(out)


def js_arithmetic(value):
    """A JS number written as plain arithmetic ("254 / 15", "-(1.75 / 30) * 0.5",
    "[150, 400 / 3]"), or None. PRIM and AREA_SPAWN rows use these."""
    def evaluate(text):
        if not re.fullmatch(r"[\d\s.+\-*/()]+", text) or not re.search(r"\d", text):
            return None
        try:
            tree = ast.parse(text.strip(), mode="eval")
        except SyntaxError:
            return None
        allowed = (ast.Expression, ast.BinOp, ast.UnaryOp, ast.Constant, ast.Add, ast.Sub, ast.Mult, ast.Div,
                   ast.USub, ast.UAdd)
        if not all(isinstance(node, allowed) for node in ast.walk(tree)):
            return None
        return eval(compile(tree, "<js>", "eval"), {"__builtins__": {}})

    if value.startswith("[") and value.endswith("]"):
        items = [evaluate(item) for item in value[1:-1].split(",")]
        return items if items and None not in items else None
    return evaluate(value)


# Row types kept with every field (numbers, strings, arithmetic) for
# ro_client/src/effects/prim_effects.cpp: EffectPrim.js (PRIM), Trail.js (TRAIL, with
# its spawn rows nested), AreaSpawner.js (AREA_SPAWN), WaterfallEffect.js
# (WATERFALL, one-line entries "\tID: [{ type: 'WATERFALL', ... }],") and
# RsmEffect.js (RSM / RSM2 model rows such as ef_trap_01, drawn by
# ro_client/src/effects/rsm_effects.cpp).
PRIM_TYPES = ("PRIM", "TRAIL", "AREA_SPAWN", "WATERFALL", "RSM", "RSM2")

def js_number(text):
    """A JS number literal, or "a / b" of two (0xff / 255), as a float."""
    parts = [part.strip() for part in text.split("/")]
    values = [float(int(part, 16)) if part.lower().startswith("0x") else float(part) for part in parts]
    return values[0] / values[1] if len(values) == 2 else values[0]


def short(value):
    """A float written without trailing zeros (0.5, 1, 0.054902)."""
    return ("%.6f" % value).rstrip("0").rstrip(".")


def read_func_tables(directory):
    """Tables the FUNC rows use, from roBrowserLegacy (directory = src/DB/Effects):

    - cast_area: Renderer/Effects/MagicTargetSim.js AREAS by skill ID, for
      MagicTarget (effect 513);
    - songs: Renderer/Effects/Songs.js, per exported list, its FlatColorTile
      colour ("r|g|b|a") and HoveringTexture ("texture|size|alpha");
      AbyssEffects picks one of three gem textures (kept as "a,b,c").
    """
    renderer = directory.parent.parent / "Renderer" / "Effects"
    consts = dict((name, int(value)) for name, value in re.findall(
        r"^\s*([A-Z0-9_]+):\s*(\d+),", (directory.parent / "Skills" / "SkillConst.js").read_text(encoding="utf-8"),
        re.M))
    sim = (renderer / "MagicTargetSim.js").read_text(encoding="utf-8")
    areas = re.search(r"const AREAS = \{(.*?)\n\};", sim, re.S)
    cast_area = {}
    for area, names in re.findall(r"'?(-?\d+)'?:\s*\[([^\]]*)\]", areas.group(1) if areas else ""):
        for name in re.findall(r"'([A-Z0-9_]+)'", names):
            if name in consts:
                cast_area[consts[name]] = int(area)
    songs = {}
    text = (renderer / "Songs.js").read_text(encoding="latin-1")
    for match in re.finditer(r"export (?:const (\w+) = |function (\w+)\(\) \{)", text):
        name = match.group(1) or match.group(2)
        end = text.find("\n}", match.end()) if match.group(2) else text.find("\n];", match.end())
        if end < 0:
            # No closing line: text[a:-1] would take the whole rest of
            # Songs.js, later exports included, as this entry.
            print(f"Songs.js: {name} has no closing line, skipped", file=sys.stderr)
            continue
        body = text[match.end():end]
        tile = re.search(r"FlatColorTile\('[^']*',\s*\{\s*r:\s*([^,]+),\s*g:\s*([^,]+),\s*b:\s*([^,]+),\s*a:\s*([^,}\s]+)",
                         body, re.S)
        hover = re.search(r"HoveringTexture\(\s*'([^']*)'\s*(\+[^,]*)?,\s*([\d.]+)\s*,\s*([\d.]+)", body, re.S)
        if not tile or not hover:
            continue
        texture = js_string(hover.group(1))
        if hover.group(2):
            # AbyssEffects: 'data/texture/effect/' + gems[random] + '.bmp'.
            gems = re.findall(r"^\s*'((?:[^'\\]|\\.)*)'", body.split("return")[0], re.M)
            texture = ",".join(texture + js_string(gem) + ".bmp" for gem in gems)
        songs[name] = ("|".join(short(js_number(value)) for value in tile.groups()),
                       "|".join([texture, hover.group(3), hover.group(4)]))
    # BragiSpellEffect: HoveringTexture('...spell_0' + n + '.bmp', size, alpha),
    # n = Math.round(Math.random() * k) + low (no colour tile).
    bragi = re.search(r"Math\.round\(Math\.random\(\) \* (\d+)\) \+ (\d+);.*?HoveringTexture\(\s*'([^']*)'\s*\+[^+]*\+\s*"
                      r"'([^']*)',\s*([\d.]+),\s*([\d.]+)", text, re.S)
    if bragi:
        low, high = int(bragi.group(2)), int(bragi.group(2)) + int(bragi.group(1))
        textures = ",".join(bragi.group(3) + str(n) + bragi.group(4) for n in range(low, high + 1))
        songs["getBragiSpellNote"] = (None, "|".join([textures, bragi.group(5), bragi.group(6)]))
    return cast_area, songs


def read_talk_files(directory):
    """fx-family: the tables getEffectJoke / getEffectScream draw from
    (DB/System/SystemDatabase.js JokeTable, ScreamTable), as
    DB/Bootstrap/DBLoadPlan.js loads them: {"Joke": path, "Scream": path}."""
    plan = (directory.parent / "Bootstrap" / "DBLoadPlan.js").read_text(encoding="latin-1")
    return {kind: path for path, kind in re.findall(r"loadTable\('([^']+)',\s*'\\t',\s*1,\s*set(Joke|Scream)Row", plan)}


def func_rows(body, row, cast_area, songs, renderer, key="", talk_files=None):
    """Rows for a FUNC row's function body (roBrowserLegacy EffectTable.js)
    whose renderer this project draws (ro_client/src/effects/func_effects.cpp):
    {type: "FUNC", func, arg, attachedEntity}; [] for the others.
    """
    attached = bool(row.get("attachedEntity"))

    def out(func, arg="", on_entity=attached):
        return dict(type="FUNC", func=func, arg=arg, attachedEntity=on_entity)

    found = re.search(r"getEffect(Joke|Scream)\(\)", body)
    if found and talk_files and found.group(1) in talk_files:
        # fx-family, EF_TALK_FROSTJOKE 295 / EF_TALK_SCREAM 296: the caster,
        # when it is the hero, says a line from the table out loud
        # (ChatBox.onRequestTalk, public); arg the table's file.
        return [out("Talk", talk_files[found.group(1)], True)]
    sounds = re.findall(r"SoundManager\.play\('([^']+)'\);\s*\},\s*(\d+)\)", body)
    if sounds and "Events.setTimeout" in body:
        # fx-family, maximize_power_sounds: sounds on timers, as WAV rows
        # delayed by the timer (data/wav/{wav}.wav).
        return [dict(type="WAV", wav=re.sub(r"\.wav$", "", js_string(name)), delayStart=int(delay))
                for name, delay in sounds]

    if "new Level99Bubble(" in body:
        # Level99Bubble.js (EF_LEVEL99_3): arg "texture|flag1" (flag1 1, blue,
        # unless the row or caller sets one; EffectTable.js 202 sets none).
        texture = re.search(r"new Level99Bubble\([^,]+,\s*'([^']+)'", body)
        return [out("Level99Bubble", (texture.group(1) if texture else "whitelight.tga") + "|1", True)]
    if "new WarlockSphere(" in body:
        # WarlockSphere.js: the summoned spheres (EFST_SUMMON1..5) round the owner.
        return [out("WarlockSphere", "thunder_center.bmp", True)]
    if re.search(r"animations\.add\(|_flashColor|_enableTrail|\.xSize\s*=|entity\.direction\s*=", body):
        # The caster's body: colour, halo, after-images, size and turns, one JS
        # function each, translated per effect in ro_client/src/effects/body_effects.cpp:
        # arg "effect key" ("|other" when it acts on Params.Init.otherEntity).
        return [out("Body", key + ("|other" if "Params.Init.otherEntity" in body else ""), True)]

    if "new MagicTarget(" in body:
        # EF_GROUNDSAMPLE: the square under a ground skill's target cell; arg
        # "skill=area,..." (MagicTargetSim.js AREAS; others area 0).
        return [out("MagicTarget", ",".join("%d=%d" % item for item in sorted(cast_area.items())), False)]
    found = re.search(r"new PropertyGround\([^,]+,\s*([\d.]+),\s*([\d.]+),\s*([\d.]+),\s*'([^']+)'", body)
    if found:
        # PropertyGround.js: arg "top|bottom|height|texture" (cells).
        return [out("PropertyGround", "|".join(found.groups()))]
    found = re.search(r"new MagicRing\(\s*\w+,\s*([\d.]+),\s*([\d.]+),\s*([\d.]+),\s*'([^']+)',\s*"
                      r"Params\.Inst\.startTick\s*\+\s*(\d+)", body)
    if found:
        # MagicRing.js: arg "top|bottom|height|texture|ms" (ends ms after start).
        return [out("MagicRing", "|".join(found.groups()))]
    found = re.search(r"FlatColorTile\('\w+',\s*\{\s*r:\s*([^,]+),\s*g:\s*([^,]+),\s*b:\s*([^,]+),\s*a:\s*([^,}\s]+)", body)
    if found:
        # FlatColorTile.js (effect 394): arg "r|g|b|a|half size" (cells).
        return [out("FlatColorTile", "|".join(short(js_number(v)) for v in found.groups()) + "|0.5")]
    found = re.search(r"(\w+Effects|getBragiSpellNote)(?:\.forEach|\(\))", body)
    if found and found.group(1) in songs:
        # Songs.js: a colour tile and a hovering texture on each cell.
        tile, hover = songs[found.group(1)]
        rows = [out("FlatColorTile", tile + "|0.5")] if tile else []
        return rows + [out("HoveringTexture", hover)]
    found = re.search(r"new (SpiderWeb|LPEffect)\(", body)
    if found:
        # Tiles.js FlatTexture subclasses: arg "texture|size|swing", half
        # size size + swing * sin(...) (cells).
        source = (renderer / (found.group(1) + ".js")).read_text(encoding="latin-1")
        texture = re.search(r"FlatTexture\('([^']+)'", source)
        size = re.search(r"uSize,\s*([\d.]+)\s*\+\s*([\d.]+)\s*\*\s*sizeMult", source)
        if texture and size:
            return [out("FlatTexture", "|".join([js_string(texture.group(1)), size.group(1), size.group(2)]))]
        return []
    if "startCasterStrobe(" in body:
        return [out("CasterStrobe", "", True)]
    found = re.search(r"new CasterMarks\([^,]+,[^,]+,\s*([^,]+?)\s*,\s*(\d+)\s*\)", body)
    if found:
        # CasterMarks.js: arg "effect|ticks" (ticks "cast": cast time / 16).
        ticks = found.group(1).strip()
        return [out("CasterMarks", found.group(2) + "|" + (ticks if ticks.isdigit() else "cast"), True)]
    found = re.search(r"new SwirlingAura\([^,]+,\s*'([^']+)'", body)
    if found:
        return [out("SwirlingAura", found.group(1))]
    found = re.search(r"new GroundAura\(\s*[^,]+,\s*([\d.]+)\s*,[^,]*?([\d.]+)\s*,[^']*'([^']+)'", body, re.S)
    if found:
        # GroundAura.js: arg "size|distance|texture".
        return [out("GroundAura", "|".join(found.groups()))]
    found = re.search(r"new RotateLine\([^;]*?,\s*(\d+)\s*\)", body, re.S)
    if found:
        return [out("RotateLine", found.group(1))]
    found = re.search(r"\b(Rain|Snow|Sakura|PokJuk|Cloud)Weather(?:Effect)?\.startOrRestart\(", body)
    if found:
        # Weather (ro_client/src/weather/weather.cpp): arg the class (RainWeather.js,
        # SnowWeather.js, SakuraWeatherEffect.js, PokJukWeatherEffect.js,
        # CloudWeatherEffect.js); the effect ID picks sakura or maple, and the
        # cloud look.
        return [out("Weather", found.group(1), False)]
    found = re.search(r"\b(Blind|Poison)\.setActive\(true\)", body)
    if found:
        # Shaders/Blind.js, PoisonEffect.js (ro_client/src/effects/screen_effects.cpp).
        return [out(found.group(1), "", False)]
    found = re.search(r"Camera\.setQuake\(([^)]*)\)", body)
    if found:
        # Camera.js setQuake: arg "delay|duration" (ms; duration 650 if unset).
        delay = re.search(r"startTick\s*\+\s*(\d+)", body)
        duration = re.search(r"const duration = (\d+)", body)
        has_duration = "," in found.group(1)
        return [out("Quake", (delay.group(1) if delay else "0") + "|" +
                    (duration.group(1) if duration and has_duration else "650"))]
    return []


def read_special_effects(directory):
    """fx-family: effects EffectTable.js takes from other modules, as rows
    this project reads (directory = src/DB/Effects):

    - "endureEffect" (EndureEffect.js, effect 11): FUNC Endure (arg "ring
      texture|streak texture", drawn by ro_client/src/effects/track_effects.cpp after
      Renderer/Effects/EndureSim.js) and its wav;
    - "soulStrikeEffect" (SoulStrikeEffect.js, effect 15): FUNC SoulStrike
      (arg "sprite|wav", SoulStrikeSim.js; one wav per soul);
    - "arrowShowerEffects" (ArrowShowerEffects.js): {name: 3D rows}, an arrow
      to the damaged unit and one to each of the 8 cells around it.
    """
    out = {}
    endure = (directory / "EndureEffect.js").read_text(encoding="latin-1")
    ring = re.search(r"endureRingEffect = primEffect\('([^']+)'", endure)
    streak = re.search(r"primEffect\('([^']+)',\s*ENDURE\.streak", endure)
    wav = re.search(r"wav:\s*'([^']+)'", endure)
    if ring and streak:
        rows = [dict(type="FUNC", func="Endure", arg=ring.group(1) + "|" + streak.group(1), attachedEntity=True)]
        if wav:
            rows.append(dict(type="WAV", wav=js_string(wav.group(1)), delayStart=0))
        out["endureEffect"] = rows
    soul = (directory / "SoulStrikeEffect.js").read_text(encoding="latin-1")
    sprite = re.search(r"spriteName:\s*'([^']+)'", soul)
    wav = re.search(r"wav:\s*i === 0 \? '([^']+)'", soul)
    if sprite:
        out["soulStrikeEffect"] = [dict(type="FUNC", func="SoulStrike", attachedEntity=False,
                                        arg=sprite.group(1) + "|" + (wav.group(1) if wav else ""))]
    arrows = (directory / "ArrowShowerEffects.js").read_text(encoding="latin-1")
    cells = re.search(r"NEIGHBOUR_CELLS = \[(.*?)\];", arrows, re.S)
    frame = re.search(r"const FRAME_MS = (\d+);", arrows)
    start = re.search(r"START_DELAY_MS = (\d+) \* FRAME_MS", arrows)
    flight = re.search(r"FLIGHT_MS = (\d+) \* FRAME_MS", arrows)
    body = re.search(r"function arrow\(offset\) \{\s*return \{(.*?)\n\t\};", arrows, re.S)
    named = re.search(r"(\w+): \[arrow\(\[(-?\d+), (-?\d+)\]\), \.\.\.NEIGHBOUR_CELLS\.map\(arrow\)\]", arrows)
    if cells and frame and start and flight and body and named:
        fields = {}
        for key, value in re.findall(r"^\t\t(\w+): (.*?),?$", strip_js_comments(body.group(1)), re.M):
            # A trailing "// note" used to stay in the value.
            value = value.rstrip().removesuffix(",")
            if value == "START_DELAY_MS":
                fields[key] = int(start.group(1)) * int(frame.group(1))
            elif value == "FLIGHT_MS":
                fields[key] = int(flight.group(1)) * int(frame.group(1))
            elif value.startswith("'"):
                fields[key] = js_string(value[1:-1])
            elif value in ("true", "false"):
                fields[key] = value == "true"
            elif re.fullmatch(r"-?\d+(\.\d+)?", value):
                fields[key] = float(value) if "." in value else int(value)
        offsets = [(int(named.group(2)), int(named.group(3)))]
        offsets += [(int(x), int(y)) for x, y in re.findall(r"\[(-?\d+), (-?\d+)\]", cells.group(1))]
        out["arrowShowerEffects"] = {named.group(1): [dict(fields, endCellOffset=[x, y]) for x, y in offsets]}
    return out


def read_effects(directory, keep_empty=()):
    """STR and SPR rows of roBrowserLegacy src/DB/Effects/EffectTable.js.

    fx-family: effects in keep_empty stay (with no rows) when the table
    defines them with nothing to draw ("450: [{ // Dark cross }]",
    "white_pulse: [{ attachedEntity: true }]"): played, they do nothing, as
    in roBrowserLegacy. Effects taken from other modules ("15:
    soulStrikeEffect,", "...endureEffect", "...arrowShowerEffects(),") come
    from read_special_effects.

    Effects sit at one tab ("\\tID: [", or a name such as "\\tef_x: [" that
    newer skills refer to), their rows' fields at three tabs
    ("\\t\\t\\tkey: value,"). Only one-line strings, numbers and booleans are
    read; rows of other types (FUNC, 2D, ...) are skipped. 3D rows keep every
    such field; others only EFFECT_FIELDS.
    """
    text = (directory / "EffectTable.js").read_text(encoding="latin-1")
    cast_area, songs = read_func_tables(directory)
    special = read_special_effects(directory)
    talk_files = read_talk_files(directory)
    renderer = directory.parent.parent / "Renderer" / "Effects"
    effects, current, row, raw = {}, None, None, []
    current_key = ""
    exprs, sub = {}, None  # arithmetic fields of the row; a TRAIL spawn row being read
    strings = None  # a multi-line list of strings being read (3D fileList)
    in_comment = False
    for line in text.splitlines():
        # mechanics: a row closed as "\t\t} /*, {" with the rest of the
        # effect commented out (51, the water hit sound) used to stay open;
        # the comment is skipped up to its "*/".
        if in_comment:
            if "*/" not in line:
                continue
            # Code after the "*/" on the closing line is still read, with the
            # line's own indentation (the table is parsed by tab depth).
            in_comment = False
            rest = line[line.index("*/") + 2:].lstrip()
            if not rest:
                continue
            line = re.match(r"\s*", line).group(0) + rest
        if re.match(r"^\t\t\}\s*/\*", line) and "*/" not in line:
            line, in_comment = "\t\t},", True
        if row is not None:
            raw.append(line)
        one_line = re.match(r"^\t(\d+): \[\{(.*)\}\],?\s*(//.*)?$", line)
        if one_line and "type: 'WATERFALL'" in one_line.group(2):
            entry = {}
            for key, value in re.findall(r"(\w+):\s*('[^']*'|true|false|-?\d+(?:\.\d+)?)", one_line.group(2)):
                entry[key] = (js_string(value[1:-1]) if value.startswith("'") else value == "true"
                              if value in ("true", "false") else float(value) if "." in value else int(value))
            effects.setdefault(one_line.group(1), []).append(entry)
            continue
        # fx-family: "\t15: soulStrikeEffect,", "\t\t...endureEffect" (inside
        # "\t11: ["), "\t...arrowShowerEffects(),".
        module = re.match(r"^\t(\d+): (\w+),\s*$", line)
        if module and module.group(2) in special:
            effects.setdefault(module.group(1), []).extend(special[module.group(2)])
            continue
        spread = re.match(r"^\t\t\.\.\.(\w+)\s*,?\s*$", line)
        if spread and current is not None and row is None and spread.group(1) in special:
            current.extend(special[spread.group(1)])
            continue
        spread = re.match(r"^\t\.\.\.(\w+)\(\),\s*$", line)
        if spread and isinstance(special.get(spread.group(1)), dict):
            for name, rows in special[spread.group(1)].items():
                effects.setdefault(name, []).extend(rows)
            continue
        start = re.match(r"^\t(\d+|[a-z][a-z0-9_]*|'[^']+'): \[\s*$", line)
        if start:
            current_key = start.group(1).strip("'")
            current = effects.setdefault(current_key, [])
            continue
        if current is None:
            continue
        if re.match(r"^\t\t\{\s*$", line):
            row, raw = {}, []
            exprs, sub, strings = {}, None, None
            continue
        if re.match(r"^\t\t\},?\s*$", line):
            if row and isinstance(row.get("wav"), str) and row["wav"]:
                # EffectManager.spam plays data/wav/{wav}.wav (%d from rand)
                # delayStart + delayWav ms after the effect starts, for every
                # row type: kept as a row of its own.
                sound = dict(type="WAV", wav=row["wav"],
                             delayStart=row.get("delayStart", 0) + (row.get("delayWav", 0) or 0))
                if isinstance(row.get("rand"), list):
                    sound["rand"] = row["rand"]
                current.append(sound)
            if row and row.get("type") == "FUNC":
                # FUNC rows run a function; the ones that only hand over to a
                # renderer class this project draws become {func, arg}:
                # BoltRain (Cold Bolt 'cold', Fire Bolt 'fire').
                body = "\n".join(line for line in raw if not line.strip().startswith("//"))
                bolt = re.search(r"new BoltRain\([^;]*'(cold|fire)'", body, re.S)
                spikes = "new IceSpikes(" in body and re.search(r"(planIcePath|planIceShards)", body)
                if bolt:
                    current.append(dict(type="FUNC", func="BoltRain", arg=bolt.group(1), attachedEntity=True))
                elif re.search(r"new CastCircle\(", body):
                    # CastCircle: the magic circle under the caster for the cast
                    # time; arg "texture" or "texture:mode" (tinted mode 0-2).
                    circle = re.search(r"new CastCircle\([^;]*?'([^']+\.tga)'\s*(?:,\s*(\d+)\s*)?\)", body, re.S)
                    if circle:
                        arg = circle.group(1) + (":" + circle.group(2) if circle.group(2) else "")
                        current.append(dict(type="FUNC", func="CastCircle", arg=arg, attachedEntity=True))
                elif "new CastRing(" in body:
                    # CastRing: two rings of leaning bands for the cast time; arg
                    # "texture|size-45 arg|size-25 arg|cycle".
                    ring = re.search(r"new CastRing\([^;]*?'([^']+)'\s*,\s*\[\s*(\d+)\s*,\s*(\d+)\s*\]\s*(,\s*true)?", body, re.S)
                    if ring:
                        current.append(dict(type="FUNC", func="CastRing", attachedEntity=True,
                                            arg="|".join([ring.group(1), ring.group(2), ring.group(3),
                                                          "1" if ring.group(4) else "0"])))
                elif "new CastFunnel(" in body:
                    # CastFunnel: four bands opening out; arg "texture|frames",
                    # frames a number or "cast" (cast time / 16).
                    funnel = re.search(r"new CastFunnel\([^;]*?startTick\s*,\s*([^,]+?)\s*,\s*'([^']+)'", body, re.S)
                    if funnel:
                        frames = funnel.group(1).strip()
                        current.append(dict(type="FUNC", func="CastFunnel", attachedEntity=True,
                                            arg=funnel.group(2) + "|" + (frames if frames.isdigit() else "cast")))
                elif "new CastCone(" in body:
                    # CastCone: the bubble cone; arg "pulse|variant|ground".
                    options = re.search(r"new CastCone\([^;]*?\{([^}]*)\}", body, re.S)
                    text = options.group(1) if options else ""
                    variant = re.search(r"variant:\s*(\d+)", text)
                    current.append(dict(type="FUNC", func="CastCone", attachedEntity=True,
                                        arg="|".join(["1" if re.search(r"pulse:\s*true", text) else "0",
                                                      variant.group(1) if variant else "0",
                                                      "1" if re.search(r"ground:\s*true", text) else "0"])))
                elif "new LockOnTarget(" in body:
                    # LockOnTarget: the cast target circle (effect 60).
                    current.append(dict(type="FUNC", func="LockOnTarget", attachedEntity=True))
                elif spikes:
                    # IceSpikes: Frost Diver's line of spikes to the target
                    # ('path', effect 27) or the burst at the feet ('shards', 28).
                    current.append(dict(type="FUNC", func="IceSpikes", attachedEntity=True,
                                        arg="path" if spikes.group(1) == "planIcePath" else "shards"))
                else:
                    current.extend(func_rows(body, row, cast_area, songs, renderer, current_key, talk_files))
            elif row and row.get("type") == "QuadHorn":
                # QuadHorn rows (QuadHorn.js, ice spikes) keep every field.
                if row.get("textureFile"):
                    current.append(dict(exprs, **row))
            elif row and row.get("type") == "2D":
                # 2D rows (TwoDEffect.js, e.g. the hit sparks of effect 1) keep
                # every one-line field, like 3D rows.
                if row.get("file"):
                    current.append(dict(exprs, **row))
            elif row and row.get("type") == "3D":
                # 3D rows (ThreeDEffect.js) keep every one-line field: those
                # with a texture file, or a sprite under data/sprite/이팩트/
                # (spriteName, drawn instead of the file when both are set),
                # or a sprite by its full path (absoluteSpriteName, the torch
                # of effect 47; ThreeDEffect.js loads it before spriteName).
                # Also kept: fileList (textures in turn) and shadowTexture
                # (data/sprite/shadow on the ground); arithmetic fields
                # ("170 / 255") evaluated.
                if (row.get("file") or row.get("spriteName") or row.get("absoluteSpriteName") or row.get("fileList")
                        or row.get("shadowTexture")):
                    current.append(dict(exprs, **row))
            elif row and row.get("type") in PRIM_TYPES:
                # PRIM, TRAIL, AREA_SPAWN rows keep every field, arithmetic
                # ones evaluated; a TRAIL keeps the spawn rows the client
                # plays (QuadHorn).
                kept = dict(exprs)
                kept.update(row)
                if "spawn" in kept:
                    kept["spawn"] = [s for s in kept["spawn"] if s.get("type") == "QuadHorn" and s.get("textureFile")]
                current.append(kept)
            elif row and row.get("type") in EFFECT_TYPES and (row.get("file") or row.get("textureName")):
                # Arithmetic fields too ("254 / 255"), for the CYLINDER rows.
                current.append({key: value for key, value in dict(exprs, **row).items() if key in EFFECT_FIELDS})
            row = None
            continue
        if re.match(r"^\t\],?\s*$", line):
            current = None
            continue
        if row is None:
            continue
        # Trail.js spawn: a list of rows, four tabs in, fields at five.
        target = row
        if re.match(r"^\t\t\tspawn: \[\s*$", line):
            row["spawn"] = []
            continue
        # A list of strings over several lines (3D fileList).
        if strings is not None:
            if re.match(r"^\t\t\t\],?\s*$", line):
                strings = None
            else:
                # Comments first: "// was 'x.str'" is not an entry.
                strings.extend(js_string(item)
                               for item in re.findall(r"'((?:[^'\\]|\\.)*)'", strip_js_comments(line)))
            continue
        opened = re.match(r"^\t\t\t(\w+): \[\s*$", line)
        if opened and opened.group(1) != "spawn":
            strings = row[opened.group(1)] = []
            continue
        if "spawn" in row and re.match(r"^\t\t\t\t\{\s*$", line):
            sub = {}
            continue
        if sub is not None:
            if re.match(r"^\t\t\t\t\},?\s*$", line):
                row["spawn"].append(sub)
                sub = None
                continue
            field = re.match(r"^\t\t\t\t\t(\w+): (.*?),?\s*(//.*)?$", line)
            target = sub
        else:
            field = re.match(r"^\t\t\t(\w+): (.*?),?\s*(//.*)?$", line)
        if not field:
            continue
        key, value = field.group(1), field.group(2).strip()
        if key == "rand":
            target[key] = [int(v) for v in re.findall(r"-?\d+", value)][:2]
        elif re.fullmatch(r"'([^'\\]|\\.)*'", value):
            target[key] = js_string(value[1:-1])
        elif re.fullmatch(r"-?\d+(\.\d+)?", value):
            target[key] = float(value) if "." in value else int(value)
        elif value in ("true", "false"):
            target[key] = value == "true"
        elif re.fullmatch(r"\{\s*\w+\s*:\s*-?\d+(\.\d+)?(\s*,\s*\w+\s*:\s*-?\d+(\.\d+)?)*\s*,?\s*\}", value):
            # A one-line object of numbers (TwoDEffect.js sizePulse: { amount,
            # degPerTick }): flattened to sizePulseAmount, sizePulseDegPerTick.
            for name, number in re.findall(r"(\w+)\s*:\s*(-?\d+(?:\.\d+)?)", value):
                target[key + name[0].upper() + name[1:]] = float(number) if "." in number else int(number)
        elif key == "duration" and re.match(r"Params\s*=>\s*arrowFlightBetween\(", value):
            # ef_arrow_projectile: duration from ArrowFlight.js arrowFlightBetween
            # (Params.Inst.otherPosition, Params.Inst.position), worked out per
            # instance (ro_client/src/world/three_d_motion.cpp).
            target["durationArrowFlight"] = True
        elif re.fullmatch(r"\[\s*'([^'\\]|\\.)*'(\s*,\s*'([^'\\]|\\.)*')*\s*,?\s*\]", value):
            target[key] = [js_string(item) for item in re.findall(r"'((?:[^'\\]|\\.)*)'", value)]
        elif re.fullmatch(r"\[\s*-?\d+(\.\d+)?(\s*,\s*-?\d+(\.\d+)?)*\s*\]", value):
            target[key] = [float(v) if "." in v else int(v) for v in re.findall(r"-?\d+(?:\.\d+)?", value)]
        elif target is row and js_arithmetic(value) is not None:
            # Arithmetic ("254 / 15"): kept for PRIM_TYPES, 3D, 2D, QuadHorn
            # and CYLINDER rows.
            exprs[key] = js_arithmetic(value)
    return {key: rows for key, rows in effects.items() if rows or key in keep_empty}


def read_sound_tables(directory):
    """Attack and hit sounds from roBrowserLegacy src/DB:
    Items/WeaponSoundTable.js (swing, by weapon type), Items/WeaponHitSoundTable.js
    (a hit by that weapon) and Jobs/JobHitSoundTable.js (a player of that job
    hit). Lines "Table[Const.NAME] = ['a.wav', ...];"; names under data/wav/.
    """
    def consts(path):
        return dict((name, int(value)) for name, value in re.findall(
            r"^\s*([A-Za-z0-9_]+):\s*(\d+),", path.read_text(encoding="utf-8"), re.M))

    def table(path, names):
        out = {}
        text = path.read_text(encoding="latin-1")
        for name, body in re.findall(r"^\w+\[\w+\.([A-Za-z0-9_]+)\]\s*=\s*\[([^\]]*)\];", text, re.M):
            if name in names:
                out[str(names[name])] = [js_string(value) for value in re.findall(r"'((?:[^'\\]|\\.)*)'", body)]
        return out

    weapon_types = consts(directory / "Items" / "WeaponType.js")
    jobs = consts(directory / "Jobs" / "JobConst.js")
    # WeaponTypeExpansion.js: special weapon views (31 and up) -> weapon type.
    expansion = {}
    for view, real in re.findall(r"^WeaponTypeExpansion\[WeaponType\.(\w+)\]\s*=\s*WeaponType\.(\w+);",
                                 (directory / "Items" / "WeaponTypeExpansion.js").read_text(encoding="utf-8"), re.M):
        if view in weapon_types and real in weapon_types:
            expansion[str(weapon_types[view])] = [str(weapon_types[real])]
    return {"weapon_type": expansion,
            "weapon": table(directory / "Items" / "WeaponSoundTable.js", weapon_types),
            "weapon_hit": table(directory / "Items" / "WeaponHitSoundTable.js", weapon_types),
            "job_hit": table(directory / "Jobs" / "JobHitSoundTable.js", jobs)}


def read_skill_effects(directory):
    """Effect IDs per skill from roBrowserLegacy src/DB/Skills/SkillEffect.js.

    "SkillEffect[SK.NAME] = { key: 12, other: [1, 2] };" (possibly over
    several lines) and "= SkillEffect[SK.OTHER];" copies. IDs are kept as
    strings: a number, or the name of a named effect ('ef_x'). SK values
    come from SkillConst.js.
    """
    consts = dict((name, int(value)) for name, value in re.findall(
        r"^\s*([A-Z0-9_]+):\s*(\d+),", (directory / "SkillConst.js").read_text(encoding="utf-8"), re.M))
    text = (directory / "SkillEffect.js").read_text(encoding="latin-1")
    # mechanics: forms the pattern below used to miss (docs/4-status/43-testing/
    # 422-mechanics-coverage.md §2.3): keys written as a number with the name in a
    # comment ("SkillEffect[5500 /* NW_WILD_SHOT */]", IDs SkillConst.js
    # lacks), and chains broken by comments or indented
    # ("SkillEffect[SK.SL_ALCHEMIST] = //...\n\tSkillEffect[SK.SL_MONK] = ...").
    # Comments go first (block, then line comments outside strings), then
    # each number key becomes SK.N<id>.
    text = strip_js_comments(text)
    text = re.sub(r"SkillEffect\[\s*(\d+)\s*\]", lambda m: "SkillEffect[SK.N" + m.group(1) + "]", text)
    for number in set(re.findall(r"SkillEffect\[SK\.N(\d+)\]", text)):
        consts["N" + number] = int(number)
    # "A = B = ... = { body };": every name in the chain gets the body, in
    # place (a later "SkillEffect[SK.A] = ..." still wins, as in JS).
    def split_chain(chain):
        names = re.findall(r"SkillEffect\[SK\.([A-Z0-9_]+)\]", chain.group(1))
        return "".join(f"\nSkillEffect[SK.{name}] = {chain.group(2)};" for name in names)
    text = re.sub(r"^(SkillEffect\[SK\.[A-Z0-9_]+\]\s*=(?:\s*SkillEffect\[SK\.[A-Z0-9_]+\]\s*=)+)\s*(\{[^}]*\})\s*;",
                  split_chain, text, flags=re.M)
    by_name = {}
    for name, body in re.findall(r"^\s*SkillEffect\[SK\.([A-Z0-9_]+)\]\s*=\s*(\{.*?\}|SkillEffect\[SK\.[A-Z0-9_]+\]);",
                                 text, re.M | re.S):
        alias = re.fullmatch(r"SkillEffect\[SK\.([A-Z0-9_]+)\]", body)
        if alias:
            by_name[name] = dict(by_name.get(alias.group(1), {}))
            continue
        entry = {}
        for key in SKILL_EFFECT_KEYS:
            found = re.search(r"\b" + key + r"\s*:\s*(\[[^\]]*\]|-?\d+|'[^']+')", body)
            if not found:
                continue
            ids = [value.strip("'") for value in re.findall(r"-?\d+|'[^']+'", found.group(1))]
            if ids:
                entry[key] = ids
        for flag in SKILL_EFFECT_FLAGS:
            if re.search(r"\b" + flag + r"\s*:\s*true", body):
                entry[flag] = True
        by_name[name] = entry
    return {consts[name]: entry for name, entry in by_name.items() if name in consts and entry}


# rustnarok-client src/fx/effects.txt (MIT OR Apache-2.0, see its header):
# what a skill shows by packet. Used only for skills SkillEffect.js has no
# entry for. Its line kinds map to SkillEffect.js keys:
#   used <skill> caster|target <effect>   ZC_USE_SKILL   successEffectIdOnCaster / successEffectId
#   struck <skill> caster|target <effect> damage packet  damageEffectIdOnCaster / damageEffectIdOnTarget
#     (fx-rest: rustnarok plays these as the packet comes, on every damage
#     packet; SkillEffect.js effectId waits for attackMT and skips splash
#     packets, damageEffectId* does not: Entity.js spamSkillDamage)
#   ground <skill> ground <effect>        ZC_NOTIFY_GROUNDSKILL at the cell: effectId
#   ground <skill> caster <effect>        ZC_NOTIFY_GROUNDSKILL on the caster, aimed at the cell:
#                                         groundEffectIdOnCaster (this project's key, no SkillEffect.js
#                                         one; rustnarok events.rs MapEvent::GroundSkill, Who::Caster)
#   caster <skill> <effect>               damage packet, on the caster: damageEffectIdOnCaster
#                                         (16, rustnarok's default for skills not listed, and -1 skipped)
#   hit <skill> <effect> <effect>         each hit on the target: hitEffectId (0, the plain hit, and -1, none, skipped)
#   skill <skill> <SkillEffect.js key> <effect>  already in SkillEffect.js terms
EXTRA_SKILL_KEYS = {("used", "caster"): "successEffectIdOnCaster", ("used", "target"): "successEffectId",
                    ("struck", "caster"): "damageEffectIdOnCaster", ("struck", "target"): "damageEffectIdOnTarget",
                    ("ground", "ground"): "effectId", ("ground", "caster"): "groundEffectIdOnCaster"}


# Skills SkillEffect.js lists whose "struck <skill> target" effects.txt rows
# are still taken (damageEffectIdOnTarget added to its entry): their effects
# are drawn in code (ro_client fx_proc), SkillEffect.js has nothing for them.
#   2414 WM_REVERBERATION: 1569 and 1594 (fx_prims/group_h.cpp)
STRUCK_FOR_KNOWN = {2414}

# Skills whose "cast <skill> <effect>" rows are taken as castAuraEffectId (the
# aura under the caster for the cast time; -1 = no element aura): SkillEffect.js
# has something for them that rathena never makes play.
#   2214 WL_CHAINLIGHTNING: SkillEffect.js:795 puts ef_wl_chainlightning_cast in
#   effectIdOnCaster, which plays on a damage packet of 2214; rathena sends none
#   (skills/mage/chainlightning.cpp: castendNoDamageId only queues
#   WL_CHAINLIGHTNING_ATK 2215, no clif_skill_nodamage). rustnarok effects.txt
#   lines 3919-3921 show 1635 and 1636 (the same two STRs) for the cast instead.
#   2261 NC_ARMSCANNON: SkillEffect.js:877 puts ef_nc_armscannon_cast in
#   effectIdOnCaster, which plays on a damage packet that is not a splash;
#   rathena sends every Arm Cannon hit as DMG_SPLASH (skills/merchant/
#   armcannon.cpp splashSearch sets skill_area_temp[1] = 0, so every target
#   gets SD_ANIMATION; skill.cpp skill_attack default case). rustnarok
#   effects.txt lines 3946-3950 show it for the cast: -1, 1349, 1350, 1384,
#   1385 (1384/1385 are the two STRs of ef_nc_armscannon_cast).
#   1001 KN_CHARGEATK (client batch 11): SkillEffect.js has only
#   beginCastEffectId white_pulse, whose EffectTable.js:17848 row is a
#   commented-out FUNC (see BEGIN_CAST_DROPPED); rustnarok effects.txt
#   "cast 1001 58" glows the white ring aura 58 under the caster instead.
CAST_FOR_KNOWN = {2214, 2261, 1001}

# beginCastEffectId entries dropped (client batch 11): white_pulse
# (EffectTable.js:17848) has no row that draws (its only row is a
# commented-out FUNC). rustnarok draws 58 for KN_CHARGEATK's cast
# (CAST_FOR_KNOWN) and Aura Blade's bands 367 for LK_AURABLADE (effects.txt
# "used 355 caster 367", SkillEffect.js effectId 367; fx_prims/group_e.cpp).
BEGIN_CAST_DROPPED = {1001: "white_pulse", 355: "white_pulse"}

# Cast rows left out: rustnarok picks one of four by the caster's screen
# direction ("facing 1349 1347 1353 1351", effects.txt lines 5907-5908;
# effects.rs Table::faced). The client has no facing pick yet.
CAST_NEEDS_FACING = {"1349", "1350"}

# Skills whose "used <skill> target" rows are taken as damageEffectIdOnTarget:
# rathena answers them with a damage packet only, never ZC_USE_SKILL.
#   2553 RL_MASS_SPIRAL: skills/gunslinger/massspiral.cpp is a WeaponSkillImpl
#   (skill_attack -> clif_skill_damage, action 8), so rustnarok's
#   "used 2553 target 1063" (effects.txt:5245) never plays on rathena.
USED_AS_DAMAGE = {2553}

# Skills SkillEffect.js knows whose "used <skill> ..." rows are added too:
#   434 SG_HATE: SkillEffect.js has only groundEffectId 487 (it is not a ground
#   skill); rathena answers with clif_skill_nodamage
#   (skills/taekwon/hatredofthesunmoonandstars.cpp:19), and rustnarok plays
#   543 on the target for it (effects.txt:4838).
USED_FOR_KNOWN = {434}

# Ground units whose SkillUnit.js entry is only -1 and that take rustnarok's
# "unit <type> <effect>" row instead (drawn in code, fx_prims/group_e.cpp):
#   226 UNT_NEUTRALBARRIER -> 783, 227 UNT_STEALTHFIELD -> 784
#   (effects.txt lines 5392-5393; effects.rs line 5450 keep_band).
UNITS_FROM_RUSTNAROK = {226, 227}

# Rows for effects nobody's table has (neither EffectTable.js nor rustnarok).
#   546 EF_SMA_READY (status 159, rustnarok effects.txt line 5484, which it
#   does not draw): open-midgard's ParticleTime for it lets pok1.tga sparks
#   rise round the body from tick 40 to 120, one every 4th tick (behaviour
#   only, GPL). The row is ours in roBrowserLegacy's 3D form; size and alpha
#   are an inference, the tint is not checked against the original.
#   601 EF_SIGHT2 (WZ_SIGHTBLASTER: SkillEffect.js:743 effectId; status 198
#   EFST_WZ_SIGHTBLASTER, rustnarok effects.txt line 5491; EffectTable.js:12045
#   has it commented out, rustnarok has no rows): open-midgard RagEffect.cpp
#   SpawnSight2 is ApplySight(50, false), Sight's (effect 22, SpawnSight =
#   ApplySight(150, true)) circling Sight.spr without the shadow and at a third
#   of its alpha (behaviour only, GPL). The row is effect 22's sprite row from
#   EffectTable.js with alphaMax and alphaMaxDelta times 50 / 150; no sound
#   (SpawnSight2 plays none). Played again and again while status 198 is on.
#   180 EF_HITDARK (client batch 11; the server sends it for SP_SWHOO and
#   others; no EffectTable.js row): rustnarok fx/effects.rs play_hit_dark
#   (line 5261) is EF_HIT1 with near-black (#141414, spark_tint line 1246)
#   sparks drawn blended. The row is effect 0's (EF_HIT1) EffectTable.js row
#   with that tint; blendMode left at 0 (blended).
#   1000 Swirling Petal's blue ribbons (client batch 11): rustnarok
#   fx/world_fx/ninja.rs Ribbons (lines 360-400; 1000 is the wide, blue,
#   added-on one of 986's ribbons); the client's FUNC RotateLine already
#   draws it (func_effects.cpp), as EffectTable.js 986 does for the dark one.
EXTRA_EFFECT_ROWS = {
    "180": [{"type": "3D", "duplicate": 4, "timeBetweenDupli": 0, "file": "effect/pok3.tga", "duration": 300,
             "alphaMax": 0.8, "alphaMin": 0.3, "fadeIn": True, "fadeOut": True, "poszStart": 1, "posxStart": 0,
             "posyStart": 0, "posxEndRand": 2, "posyEndRand": 2, "poszEndRand": 2, "zIndex": 1, "size": 10,
             "red": 20 / 255, "green": 20 / 255, "blue": 20 / 255, "sizeRand": 20, "sizeSmooth": True,
             "attachedEntity": False, "sparkling": True}],
    "1000": [{"type": "FUNC", "func": "RotateLine", "arg": "1000", "attachedEntity": True}],
    "601": [{"type": "3D", "spriteName": "sight", "attachedEntity": True, "blendMode": 8, "duration": 12200,
             "duplicate": 10, "timeBetweenDupli": 0, "nbOfRotation": 10, "posx": -2, "posz": 4, "playSprite": True,
             "rotateLate": 0.9, "rotateLateDelta": -0.1, "rotatePosX": 3, "rotatePosY": 3, "rotationClockwise": True,
             "size": 60, "sizeDelta": 20, "alphaMax": 0.4823529411764706 / 3, "alphaMaxDelta": 0.011764705882352941 / 3}],
    "546": [{"type": "3D", "file": "effect/pok1.tga", "attachedEntity": True, "blendMode": 2,
           "delayOffset": 640, "duration": 1280, "duplicate": 20, "timeBetweenDupli": 64,
           "alphaMax": 0.8, "fadeIn": True, "fadeOut": True, "posxRand": 1.5, "posyRand": 1.5,
           "poszStart": 0, "poszEnd": 6, "size": 30, "sizeRand": 8, "zIndex": 1}],
}


def read_rustnarok_units(path, wanted):
    """rustnarok effects.txt "unit <type> <effect>" rows for the types in wanted."""
    units = {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        fields = line.split("\t")
        if len(fields) >= 3 and fields[0] == "unit" and fields[1].isdigit() and int(fields[1]) in wanted:
            units.setdefault(int(fields[1]), []).append(fields[2])
    return units


# Skills whose SkillEffect.js entry names an effect no table draws, replaced by
# rustnarok effects.txt's rows (MIT); the effect left out is in NO_ROW_EFFECTS:
#   2052 AB_CLEARANCE: SkillEffect.js:844 effectId 753 (EF_CLEARTIME,
#   EffectTable.js:13405 commented out, no rustnarok rows). rathena answers
#   with ZC_USE_SKILL (skills/acolyte/clearance.cpp), and rustnarok plays 1557
#   and 1558 on the target for it (effects.txt:5241-5242).
#   2259 NC_FLAMELAUNCHER: SkillEffect.js:875 effectId 787 (EF_FIRETHROW,
#   EffectTable.js:14479 commented out, no rustnarok rows); rustnarok shows
#   787 and 49 (Fire Hit) on the target as the damage packet comes
#   (effects.txt:4603-4604), so 49 is what draws.
SKILL_EFFECTS_REPLACED = {2052: "effectId", 2259: "effectId"}
NO_ROW_EFFECTS = {"753", "787"}


def read_extra_skill_effects(path, known):
    """Skill effects from rustnarok-client effects.txt for skill IDs not in known
    (and the struck target rows of STRUCK_FOR_KNOWN)."""
    extra = {}
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        fields = line.split()
        if len(fields) < 3 or fields[0].startswith("#") or not fields[1].isdigit():
            continue
        kind, skill = fields[0], int(fields[1])
        if kind == "cast":
            # Only CAST_FOR_KNOWN; its own aura replaces the element one, so
            # the -1 row needs nothing (hideCastAura would hide both).
            if skill in CAST_FOR_KNOWN and fields[2].isdigit():
                if int(fields[2]) > 0 and fields[2] not in CAST_NEEDS_FACING:
                    ids = extra.setdefault(skill, {}).setdefault("castAuraEffectId", [])
                    if fields[2] not in ids:
                        ids.append(fields[2])
            continue
        if skill in known and skill not in SKILL_EFFECTS_REPLACED and not (skill in STRUCK_FOR_KNOWN and kind == "struck" and fields[2] == "target") \
                and not (skill in USED_FOR_KNOWN and kind == "used"):
            continue
        key, value = None, None
        if kind in ("used", "struck", "ground") and len(fields) >= 4:
            key, value = EXTRA_SKILL_KEYS.get((kind, fields[2])), fields[3]
            if kind == "used" and fields[2] == "target" and skill in USED_AS_DAMAGE:
                key = "damageEffectIdOnTarget"
        elif kind == "hit":
            key, value = "hitEffectId", fields[2]
        elif kind == "caster" and fields[2] != "16":
            key, value = "damageEffectIdOnCaster", fields[2]
        elif kind == "skill" and len(fields) >= 4 and fields[2] in SKILL_EFFECT_KEYS:
            key, value = fields[2], fields[3]
        if not key or not value.lstrip("-").isdigit() or int(value) <= 0 or value in NO_ROW_EFFECTS:
            continue
        ids = extra.setdefault(skill, {}).setdefault(key, [])
        if value not in ids:
            ids.append(value)
    return extra


def read_extra_effect_rows(path, world_path=None):
    """Effect rows from rustnarok-client src/fx/effects.txt and world_str.txt.

    fx-proc: rustnarok-client (MIT OR Apache-2.0) names the STR, SPR and WAV
    files of effects roBrowserLegacy EffectTable.js does not define. Read here
    as rows of this table's shape, by effect id:
      - effects.txt "str <id> <file> <folder|-> <attached> [from to] [once|hold]"
        (effects.rs Table::load "str"): an STR row, %d drawn from from..to;
      - effects.txt "spr <id> <sprite> <attached> <name=value;...|->" (effects.rs
        "spr"): an SPR row; delayFrame, repeat, yOffset, xOffset and scale kept,
        drawn=<ticks> as duration (16 ms ticks), delay=<ms> as delayStart;
      - effects.txt "wav <id> <file> <delay ms> [random from to]": a WAV row;
      - world_str.txt "<id> <file> <min> <flags> <head> <tint> <events>"
        (world_str.rs Table::load): a named file is an STR row on its unit with
        its textures in the file's folder (effects.rs launch_world), %d from 1
        to 3; its "w<tick>:<file>" events are WAV rows 16 ms a tick later.
    Returns {id: {"draw": [rows], "wav": [rows]}}.
    """
    extra = defaultdict(lambda: {"draw": [], "wav": []})

    def parameters(text):
        if text == "-":
            return {}
        return dict(pair.split("=", 1) for pair in text.split(";") if "=" in pair)

    def number(value):
        try:
            return float(value) if "." in value else int(value)
        except ValueError:
            return None

    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        fields = line.split("\t") if "\t" in line else line.split()
        if len(fields) < 3 or line.startswith("#") or not fields[1].isdigit():
            continue
        kind, key = fields[0], fields[1]
        if kind == "str" and len(fields) >= 5:
            row = dict(type="STR", file=fields[2].replace("\\", "/"),
                       texturePath="" if fields[3] == "-" else fields[3].replace("\\", "/").rstrip("/") + "/",
                       attachedEntity=fields[4] == "1")
            if len(fields) >= 7 and fields[5].isdigit() and fields[6].isdigit():
                row["rand"] = [int(fields[5]), int(fields[6])]
            extra[key]["draw"].append(row)
        elif kind == "spr" and len(fields) >= 4:
            given = parameters(fields[4]) if len(fields) >= 5 else {}
            row = dict(type="SPR", file=fields[2].replace("\\", "/"), attachedEntity=fields[3] == "1")
            for name in ("delayFrame", "yOffset", "xOffset", "scale"):
                if name in given and number(given[name]) is not None:
                    row[name] = number(given[name])
            if given.get("repeat") == "true":
                row["repeat"] = True
            if given.get("head") == "true":
                row["head"] = True
            if number(given.get("drawn", "")) is not None:
                row["duration"] = number(given["drawn"]) * 16
            if number(given.get("delay", "")) is not None:
                row["delayStart"] = number(given["delay"])
            extra[key]["draw"].append(row)
        elif kind == "wav" and len(fields) >= 4 and number(fields[3]) is not None:
            row = dict(type="WAV", wav=fields[2].replace("\\", "/"), delayStart=number(fields[3]))
            if len(fields) >= 6 and fields[4].isdigit() and fields[5].isdigit():
                row["rand"] = [int(fields[4]), int(fields[5])]
            extra[key]["wav"].append(row)
    if world_path and world_path.exists():
        for line in world_path.read_text(encoding="utf-8", errors="replace").splitlines():
            fields = line.split("\t")
            if len(fields) != 7 or line.startswith("#") or not fields[0].isdigit():
                continue
            key, file = fields[0], fields[1]
            if file in ("-", "lua") or extra[key]["draw"]:
                continue  # given by its launcher or the hat tables; an effects.txt str row comes first
            folder = file.rsplit("/", 1)[0] + "/" if "/" in file else ""
            row = dict(type="STR", file=file, texturePath=folder, attachedEntity=True)
            if "%d" in file:
                row["rand"] = [1, 3]
            extra[key]["draw"].append(row)
            if fields[6] != "-" and not extra[key]["wav"]:
                for event in fields[6].split(";"):
                    sound = re.fullmatch(r"w(\d+):(.+?)(\.wav)?", event)
                    if sound:
                        extra[key]["wav"].append(dict(type="WAV", wav=sound.group(2).replace("\\", "/"),
                                                      delayStart=int(sound.group(1)) * 16))
    return {key: value for key, value in extra.items() if value["draw"] or value["wav"]}


def add_extra_effect_rows(effects, extra):
    """fx-proc: rows of read_extra_effect_rows for effects with nothing to draw
    here (no entry, or WAV rows alone); WAV rows only for effects with no rows
    at all (EffectTable.js's own sounds stay as they are)."""
    added = 0
    for key, rows in extra.items():
        current = effects.get(key, [])
        if any(row.get("type") != "WAV" for row in current):
            continue
        new = rows["draw"] + ([] if current else rows["wav"])
        if new:
            effects[key] = current + new
            added += 1
    return added


def read_bson(data):
    """The BSON documents in data (only the types ez2streffect.bson uses)."""
    def document(offset):
        size = struct.unpack_from("<i", data, offset)[0]
        end, offset, out = offset + size - 1, offset + 4, {}
        while offset < end:
            kind = data[offset]
            name_end = data.index(0, offset + 1)
            name = data[offset + 1:name_end].decode("utf-8", "replace")
            offset = name_end + 1
            if kind == 1:
                value = struct.unpack_from("<d", data, offset)[0]
                offset += 8
            elif kind == 2:
                length = struct.unpack_from("<i", data, offset)[0]
                value = data[offset + 4:offset + 3 + length].decode("utf-8", "replace")
                offset += 4 + length
            elif kind in (3, 4):
                value, length = document(offset)
                offset += length
                if kind == 4:
                    value = [value[key] for key in sorted(value, key=int)]
            elif kind == 8:
                value = bool(data[offset])
                offset += 1
            elif kind == 10:
                value = None
            elif kind == 16:
                value = struct.unpack_from("<i", data, offset)[0]
                offset += 4
            elif kind == 18:
                value = struct.unpack_from("<q", data, offset)[0]
                offset += 8
            else:
                raise ValueError(f"BSON type {kind} not supported")
            out[name] = value
        return out, size
    documents, offset = [], 0
    while offset < len(data):
        value, size = document(offset)
        documents.append(value)
        offset += size
    return documents


def read_ez2_effects(args):
    """Named STR effects from data/contentdata/effectdata/ez2streffect.bson.

    One row per entry, as roBrowserLegacy src/DB/Effects/Ez2EffectMerge.js
    builds them: the STR file (FilePath without .str, under
    data/texture/effect/), floor effects drawn first (IsFloor), PosX/PosY as
    xOffset/yOffset, StartDelayTime before the first play, endless while
    IsInfinite, and always on the unit.
    """
    with tempfile.TemporaryDirectory() as folder:
        target = Path(folder) / "ez2streffect.bson"
        run(args.grf_tool, "extract", args.tables, "data/contentdata/effectdata/ez2streffect.bson", str(target))
        documents = read_bson(target.read_bytes())
    table = documents[0] if len(documents) == 1 else {}
    if len(table) == 1:
        table = next(iter(table.values()))
    effects = {}
    for name, entry in table.items():
        path = entry.get("FilePath") or ""
        if not path:
            continue
        file = re.sub(r"\.str$", "", path.replace("\\", "/"), flags=re.I)
        folder = path[:path.rfind("\\") + 1] if "\\" in path else ""
        effects[name] = [dict(type="STR", file=file, texturePath=folder.replace("\\", "/"), attachedEntity=True,
                              xOffset=entry.get("PosX") or 0, yOffset=entry.get("PosY") or 0,
                              delayStart=entry.get("StartDelayTime") or 0, repeat=bool(entry.get("IsInfinite")),
                              floor=bool(entry.get("IsFloor")))]
    return effects


def read_status_effects(directory):
    """Effects drawn while a status is on, from roBrowserLegacy
    src/DB/Status/StatusEffectTable.js: "[StatusConst.X]: { start: [...],
    loop: [...] }" with effect names; X values from StatusConst.js.
    """
    consts = dict((name, int(value)) for name, value in re.findall(
        r"^\s*([A-Z0-9_]+):\s*(-?\d+),", (directory / "StatusConst.js").read_text(encoding="utf-8"), re.M))
    text = (directory / "StatusEffectTable.js").read_text(encoding="utf-8")
    result = {}
    for name, body in re.findall(r"\[StatusConst\.([A-Z0-9_]+)\]:\s*\{(.*?)\}", text, re.S):
        if name not in consts:
            continue
        entry = {}
        for field in ("start", "loop"):
            found = re.search(field + r":\s*\[(.*?)\]", body, re.S)
            if found:
                entry[field] = re.findall(r"'([^']+)'", found.group(1))
        result[consts[name]] = entry
    return result


# status-fx: effects rustnarok-client game.rs (Game::status, around line
# 2440) does not play through Effects::play: actor.rs AFTERIMAGE 166,
# STRIKING 925, HALLUCINATION_WALK 792, CLOUD_POISON 2277, KAGEMUSYA 1004,
# and the fourth-job objects of fx/world_fx/status4.rs is_class (line 66).
RUSTNAROK_STATUS_SKIPPED = {166, 925, 792, 2277, 1004,
                            1800, 1839, 1912, 1913, 2109, 2272, 2355, 2460, 2461, 2467}


def read_extra_status_effects(path):
    """status-fx: "status <EFST> <effect>" rows of rustnarok-client
    src/fx/effects.txt (MIT OR Apache-2.0; effects.rs Table::load "status").

    rustnarok plays a status's effects with Target::Status on every status-on
    packet (game.rs, Effects::forget_status then play): its STR parts start
    again until the status goes (effects.rs show, "again = lasting &&
    !part.once"), except the parts marked "once", which play one time. An
    effect whose STR parts are all "once" becomes a "start" effect here
    (played on each status-on packet), any other a "loop" one (kept until the
    status ends). Returns {efst: [(effect id, once)]} in file order.
    """
    once_parts = defaultdict(list)
    rows = []
    for line in path.read_text(encoding="utf-8", errors="replace").splitlines():
        fields = line.split("\t") if "\t" in line else line.split()
        if len(fields) < 3 or line.startswith("#"):
            continue
        if fields[0] == "str" and fields[1].isdigit():
            once_parts[int(fields[1])].append(fields[-1] == "once")
        elif fields[0] == "status" and fields[1].isdigit() and fields[2].isdigit():
            rows.append((int(fields[1]), int(fields[2])))
    result = defaultdict(list)
    for efst, effect in rows:
        if effect in RUSTNAROK_STATUS_SKIPPED:
            continue
        parts = once_parts.get(effect, [])
        result[efst].append((effect, bool(parts) and all(parts)))
    return dict(result)


def add_extra_status_effects(status_effects, extra, effects):
    """status-fx: rustnarok status rows (read_extra_status_effects) for the
    statuses roBrowserLegacy StatusEffectTable.js does not list, keeping
    only effects with rows to draw in this table (not WAV alone; effects
    drawn in code go through ro_client fx_proc::status_effects instead).
    Returns the statuses added."""
    added = 0
    for efst in sorted(extra):
        if efst in status_effects:
            continue
        entry = {}
        for effect, once in extra[efst]:
            if not any(row.get("type") != "WAV" for row in effects.get(str(effect), [])):
                continue
            entry.setdefault("start" if once else "loop", []).append(str(effect))
        if entry:
            status_effects[efst] = entry
            added += 1
    return added


def read_skill_units(directory):
    """Effects of ground skill units from roBrowserLegacy src/DB/Skills/SkillUnit.js.

    "SkillUnit[SU.UNT_X] = EC.EF_Y;", a name ('ef_trap_01'), a number, or an
    array of those (possibly over several lines). UNT values come from
    SkillUnitConst.js, EF values from ../Effects/EffectConst.js.
    """
    def consts(path):
        return dict((name, int(value)) for name, value in re.findall(
            r"^\s*([A-Z0-9_]+):\s*(-?\d+),", path.read_text(encoding="utf-8"), re.M))
    units = consts(directory / "SkillUnitConst.js")
    effects = consts(directory.parent / "Effects" / "EffectConst.js")
    text = (directory / "SkillUnit.js").read_text(encoding="latin-1")
    result = {}
    for name, body in re.findall(r"^SkillUnit\[SU\.([A-Z0-9_]+)\]\s*=\s*(.*?);", text, re.M | re.S):
        ids = []
        for token in re.findall(r"EC\.([A-Z0-9_]+)|'([^']+)'|(-?\d+)", body):
            if token[0] and token[0] in effects:
                ids.append(str(effects[token[0]]))
            elif token[1]:
                ids.append(token[1])
            elif token[2]:
                ids.append(token[2])
        if name in units and ids:
            result[units[name]] = ids
    return result


def read_item_info(tool, filename):
    data = json.loads(run(tool, filename))
    table = data.get("tbl", data.get("return"))
    if table is None:
        raise ValueError("Missing itemInfo table in " + filename)

    def uint32(value):
        if isinstance(value, bool) or not isinstance(value, (int, float)):
            return None
        if not 0 <= value <= 0xFFFFFFFF or int(value) != value:
            return None
        return int(value)

    for key, fields in table:
        item_id = uint32(key)
        if not item_id or not isinstance(fields, list):
            continue
        values = dict(fields)
        view = uint32(values.get("ClassNum"))
        if view is None:
            continue
        def decode(value, legacy):
            if isinstance(value, dict):
                # twRO 2026 iteminfo_new.lub stores UTF-8; older clients use
                # Big5 for names and CP949 for resource names.
                raw = bytes.fromhex(value["bytes_hex"])
                try:
                    value = raw.decode("utf-8")
                except UnicodeDecodeError:
                    value = raw.decode(legacy, errors="replace")
            return value if isinstance(value, str) else ""

        item = {"id": item_id, "view": view, "name": decode(values.get("identifiedDisplayName", ""), "cp950")}
        # Icon and drop sprite stem: data/texture/유저인터페이스/item/<resource>.bmp
        resource = decode(values.get("identifiedResourceName", ""), "cp949")
        if resource:
            item["resource"] = resource
        yield item


# rathena SubType -> the weapon types of src/map/pc.hpp (enum weapon_type), which are the client's ClassNum.
WEAPON_VIEWS = {name: number for number, name in enumerate(
    ("Dagger", "1hSword", "2hSword", "1hSpear", "2hSpear", "1hAxe", "2hAxe", "Mace", "2hMace", "Staff", "Bow",
     "Knuckle", "Musical", "Whip", "Book", "Katar", "Revolver", "Rifle", "Gatling", "Shotgun", "Grenade", "Huuma",
     "2hStaff"), 1)}


def read_item_views(path):
    """What a rathena item_db YAML file says an item looks like: a weapon's type, else its View (headgears, garments)."""
    views, current = {}, None
    with open(path, encoding="utf-8") as source:
        for line in source:
            if match := re.match(r"  - Id: (\d+)", line):
                current = int(match[1])
            elif match := re.match(r"    SubType: (\w+)", line):
                views.setdefault(current, WEAPON_VIEWS.get(match[1], 0))
            elif match := re.match(r"    View: (\d+)", line):
                views[current] = int(match[1])
    return views


def name_items(items, ours, views):
    """Our own Chinese for the items iteminfo_new.lub has no name for. One that is not in it at all gets an entry with
    its name and, from the server's table, its look; it has no icon, because twRO has none for it."""
    for item_id, name in ours.items():
        if item_id in items:
            items[item_id]["name"] = own_names.better(items[item_id]["name"], name)
        else:
            items[item_id] = {"id": item_id, "view": views.get(item_id, 0), "name": name}
    return items


# Non-player actor folders, following roBrowserLegacy
# src/DB/Jobs/JobClassification.js (ID ranges) and ActorResourcePaths.js
# getBodyPath (folders). The first folder is roBrowserLegacy's; the others are
# tried when the archives keep the sprite elsewhere.
NPC_FOLDER, MONSTER_FOLDER, HOMUN_FOLDER = "data/sprite/npc/", "data/sprite/몬스터/", "data/sprite/homun/"
MERCENARY_FOLDER = "data/sprite/인간족/몸통/"
# 45 is the warp portal (an effect, not a sprite); 111, 139 and 2337 are
# invisible (getBodyPath returns null for them).
HIDDEN_ACTORS = {45, 111, 139, 2337}


def actor_folders(job_id):
    if 0 <= job_id < 45 or 4001 <= job_id <= 4361:
        return None  # player bodies come from the job reference
    if (45 < job_id < 130 or 401 <= job_id < 1000 or 10001 <= job_id < 19999
            or 22300 < job_id < 22313 or job_id == 32767):
        return (NPC_FOLDER, MONSTER_FOLDER)
    if 6017 <= job_id <= 6046:
        return (MERCENARY_FOLDER,)
    if 6001 <= job_id <= 6016 or 6048 <= job_id <= 6052:
        return (HOMUN_FOLDER, MONSTER_FOLDER)
    return (MONSTER_FOLDER, NPC_FOLDER)


MODEL_FOLDER = "data/model/3dmob/"


def read_actors(args, paths):
    """Job ID -> body SPR/ACT for NPCs, monsters, homunculi and mercenaries,
    and job ID -> Granny model for the jobs drawn as one.

    jobname.lub maps the IDs that npcidentity.lub names to sprite stems
    (JobNameTable); roBrowserLegacy lowercases the stem except for mercenaries,
    whose stem carries the sex folder ("여\\궁수용병"). A name ending in
    ".gr2" (Emperium, guardians, guild flag, treasure boxes) is a model in
    data/model/3dmob/ (rustnarok-client src/props.rs is_model, model_path);
    those go to the second list (docs/3-features/31-render/318-gr2.md).
    """
    dump = json.loads(run(args.lub_tool, "--grf", args.tables, DATAINFO + "npcidentity.lub",
                          DATAINFO + "jobname.lub"))
    by_lower = {path.lower(): path for path in paths}
    actors, models, missing = [], [], 0
    for key, value in dump["JobNameTable"]:
        job_id = int(key)
        folders = actor_folders(job_id)
        if folders is None or job_id in HIDDEN_ACTORS or not value:
            continue
        stem = text(value).replace("\\", "/")
        if stem.lower().endswith(".gr2"):
            model = by_lower.get((MODEL_FOLDER + stem).lower())
            if model:
                models.append(dict(id=job_id, model=model))
            else:
                missing += 1
            continue
        found = None
        for folder in folders:
            base = folder + (stem if folder == MERCENARY_FOLDER else stem.lower())
            spr, act = by_lower.get(base.lower() + ".spr"), by_lower.get(base.lower() + ".act")
            if spr and act:
                found = dict(id=job_id, spr=spr, act=act)
                break
        if found:
            actors.append(found)
        else:
            missing += 1
    actors.sort(key=lambda row: row["id"])
    models.sort(key=lambda row: row["id"])
    print(f"{len(actors)} actor sprites, {len(models)} actor models, {missing} jobname entries without a "
          f"SPR/ACT pair or model file", file=sys.stderr)
    return actors, models


def parse_job(value):
    try:
        raw_id, stem = value.split(":", 1)
        job_id = int(raw_id)
        if not 0 <= job_id <= 0xFFFFFFFF or not stem or "/" in stem or "\\" in stem:
            raise ValueError
    except ValueError as error:
        raise argparse.ArgumentTypeError("Expected JOB_ID:BODY_FILENAME_STEM") from error
    return job_id, stem.lower()


def read_job_reference(directory):
    """Read supported data declarations without executing JavaScript."""
    constants = (directory / "JobConst.js").read_text(encoding="utf-8")
    ids = {name: int(value) for name, value in re.findall(r"^\s*(\w+):\s*(\d+)\s*,?", constants, re.M)}
    names = (directory / "JobNameTable.js").read_text(encoding="utf-8")
    jobs = {}
    assignments = r"^JobNameTable\[JobId\.(\w+)\]\s*=\s*('(?:\\.|[^'])*');"
    for symbol, literal in re.findall(assignments, names, re.M):
        if symbol in ids:
            jobs[ids[symbol]] = ast.literal_eval(literal).encode("latin1").decode("cp949").lower()

    def inherit(source, origin, entries):
        for arguments in re.findall(r"^duplicateEntry\(([^)]*)\);", source, re.M):
            symbols = re.findall(r"JobId\.(\w+)", arguments)
            if not symbols or ids.get(symbols[0]) not in origin:
                continue
            stem = origin[ids[symbols[0]]]
            for symbol in symbols[1:]:
                if symbol in ids:
                    entries[ids[symbol]] = stem

    inherit(names, jobs, jobs)
    # mechanics (docs/4-status/42-coverage/422-mechanics-coverage.md §4.4): jobs
    # rathena sends (src/common/mmo.hpp enum e_job) that JobNameTable.js
    # leaves without a body. The costume bodies have their own files in the
    # archives (한복_남/여, 옥토버패스트_남/여, 여름2_남/여). 4336 is in
    # JobNameTable.js line 259 as JobId.ARCHBISHOP_2ND, a name JobConst.js
    # spells ARCH_BISHOP_2ND. The baby jobs take the grown job's body, as
    # duplicateEntry does for every other baby job (inference for these).
    extra_stems = {28: "한복", 29: "옥토버패스트", 30: "여름2"}
    extra_aliases = {4336: 4057, 4045: 23, 4191: 4190, 4222: 25, 4223: 4211, 4224: 4212, 4225: 4046, 4226: 4047,
                     4227: 4049, 4228: 24, 4229: 4215, 4238: 4048}
    # mounts (docs/3-features/31-render/319-mount-bodies.md): the all-jobs mount's
    # bodies JobNameTable.js leaves out, named as in rustnarok-client
    # src/job_sprites.txt (MIT); the files are in the twRO archives
    # (도람족/몸통/*/cart_summoner_*, 인간족/몸통/*/해태성제_*, *_riding_*).
    extra_stems.update({4219: "cart_summoner", 4221: "cart_summoner", 4245: "해태성제", 4246: "해태소울리퍼",
                        4247: "해태성제", 4248: "해태소울리퍼", 4309: "sky_emperor_riding",
                        4310: "soul_ascetic_riding", 4311: "shinkiro_riding", 4312: "shiranui_riding",
                        4313: "night_watch_riding", 4314: "hyper_novice_riding", 4315: "spirit_handler_riding",
                        # The Rune Knight's other dragon colours (OPTION_DRAGON2..5).
                        4088: "룬나이트쁘띠2", 4089: "룬나이트쁘띠2", 4090: "룬나이트쁘띠3", 4091: "룬나이트쁘띠3",
                        4092: "룬나이트쁘띠4", 4093: "룬나이트쁘띠4", 4094: "룬나이트쁘띠5", 4095: "룬나이트쁘띠5"})
    for job_id, stem in extra_stems.items():
        jobs.setdefault(job_id, stem)
    for job_id, origin in extra_aliases.items():
        if origin in jobs:
            jobs.setdefault(job_id, jobs[origin])
    weapon_table = (directory / "WeaponJobTable.js").read_text(encoding="utf-8")
    weapons = dict(jobs)
    inherit(weapon_table, jobs, weapons)
    # The other dragon colours hold the first dragon's weapons
    # (rustnarok-client src/job_sprites.txt: 페코페코_룬나이트 for 4080..4095).
    for job_id in range(4088, 4096):
        origin = 4080 if job_id % 2 == 0 else 4081
        if origin in weapons:
            weapons[job_id] = weapons[origin]
    if not jobs:
        raise ValueError("No supported job declarations in " + str(directory))

    hair_file = (directory / "HairIndexTable.js").read_text(encoding="utf-8")
    hair = [tuple(map(int, re.findall(r"\d+", row)))
            for row in re.findall(r"^\s*\[([\d, ]+)\]", hair_file, re.M)]
    if len(hair) != 4:
        raise ValueError("Expected four hair reference tables")
    symbols = {value: name for name, value in ids.items()}
    return jobs, weapons, hair, symbols


# Hercules db/re/item_db.conf Loc names -> rathena Locations names.
HERCULES_LOCATIONS = {
    "EQP_HEAD_TOP": "Head_Top", "EQP_HEAD_MID": "Head_Mid", "EQP_HEAD_LOW": "Head_Low",
    "EQP_WEAPON": "Right_Hand", "EQP_SHIELD": "Left_Hand", "EQP_ARMS": "Both_Hand",
    "EQP_GARMENT": "Garment", "EQP_COSTUME_HEAD_TOP": "Costume_Head_Top",
    "EQP_COSTUME_HEAD_MID": "Costume_Head_Mid", "EQP_COSTUME_HEAD_LOW": "Costume_Head_Low",
    "EQP_COSTUME_GARMENT": "Costume_Garment",
}
# Numeric Loc bits (Hercules src/common/mmo.h enum equip_pos).
HERCULES_LOCATION_BITS = {0x100: "Head_Top", 0x200: "Head_Mid", 0x001: "Head_Low", 0x002: "Right_Hand",
                          0x020: "Left_Hand", 0x004: "Garment", 0x400: "Costume_Head_Top",
                          0x800: "Costume_Head_Mid", 0x1000: "Costume_Head_Low", 0x2000: "Costume_Garment"}


def read_hercules_locations(path):
    """Equip locations and item types from a Hercules item_db.conf."""
    locations, types = {}, {}
    current = None
    with open(path, encoding="utf-8", errors="replace") as source:
        text = source.read()
    # libconfig allows /* */ comments anywhere (an item commented out this
    # way must not be read) and arrays over several lines.
    text = re.sub(r"/\*.*?\*/", " ", text, flags=re.S)
    lines = iter(text.splitlines())
    for line in lines:
        line = line.split("//")[0]
        if match := re.match(r"\s*Id:\s*(\d+)", line):
            current = int(match[1])
            locations[current] = []
        elif current is None:
            continue
        elif match := re.match(r'\s*Type:\s*"IT_(\w+)"', line):
            types[current] = match[1].capitalize()
        elif match := re.match(r"\s*Loc:\s*(.*)", line):
            value = match[1]
            if "[" in value:
                while "]" not in value:
                    more = next(lines, None)
                    if more is None:
                        break
                    value += " " + more.split("//")[0]
            # Decimal or hexadecimal bit mask (Loc: 0x100), or names.
            if number := re.fullmatch(r"\s*(0[xX][0-9a-fA-F]+|\d+)\s*", value):
                bits = int(number[1], 0)
                locations[current] = [name for bit, name in HERCULES_LOCATION_BITS.items() if bits & bit]
            else:
                locations[current] = [HERCULES_LOCATIONS[name] for name in re.findall(r'"(\w+)"', value)
                                      if name in HERCULES_LOCATIONS]
    # Only equipment: a card's Loc is where it can be compounded, not worn.
    worn = {item_id for item_id, kind in types.items() if kind in ("Weapon", "Armor")}
    return {item_id: value for item_id, value in locations.items() if item_id in worn}, types


def read_item_locations(path):
    """Equip locations and item types from a rathena item_db YAML file.

    A line-based reader for the fields used here, so PyYAML is not required.
    """
    locations, types = {}, {}
    current, in_locations = None, False
    with open(path, encoding="utf-8") as source:
        for line in source:
            if match := re.match(r"  - Id: (\d+)", line):
                current, in_locations = int(match[1]), False
                locations[current] = []
                continue
            if current is None:
                continue
            if match := re.match(r"    Type: (\w+)", line):
                types[current] = match[1]
            elif line.startswith("    Locations:"):
                in_locations = True
            elif in_locations and (match := re.match(r"      (\w+): true", line)):
                locations[current].append(match[1])
            elif not line.startswith("      "):
                in_locations = False
    # Only equipment has slots: a card's Locations is where it can be
    # compounded, not a slot it is worn in. Other items stay listed with no
    # slots (the database knows them; it just does not wear them).
    worn = {item_id for item_id, kind in types.items() if kind in ("Weapon", "Armor")}
    return {item_id: value if item_id in worn else [] for item_id, value in locations.items()}, types


def item_slots(locations, item_type):
    slots = []
    for location in locations:
        base = location.removeprefix("Costume_")
        slot = LOCATION_SLOTS.get(base)
        # A left-hand weapon (dual wield, Katar) is still a weapon.
        if base == "Left_Hand" and item_type == "Weapon":
            slot = "weapon"
        if slot and slot not in slots:
            slots.append(slot)
    return slots


def main():
    # Resource paths are Korean (decoded from CP949). A Windows console code
    # page such as cp950 cannot encode Hangul, so Python would print \uXXXX
    # escapes in the diagnostics; write UTF-8 instead.
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, "reconfigure"):
            stream.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--grf-tool", type=os.path.abspath, required=True)
    parser.add_argument("--lub-tool", type=os.path.abspath, required=True)
    parser.add_argument("--tables", required=True, help="Archive containing accname and spriterobename")
    parser.add_argument("--job", type=parse_job, action="append", default=[],
                        help="Known job ID and body filename stem, repeat to override or add jobs")
    parser.add_argument("--job-reference", type=Path, help="Local directory containing roBrowserLegacy job tables")
    parser.add_argument("--status-reference", type=Path,
                        help="Local directory with roBrowserLegacy StatusConst.js and StatusInfo.js (status icons)")
    parser.add_argument("--effect-reference", type=Path,
                        help="Local roBrowserLegacy src/DB directory: Effects/EffectTable.js and "
                             "Skills/SkillEffect.js, SkillConst.js (skill effects)")
    parser.add_argument("--skill-effect-extra", type=Path,
                        help="rustnarok-client src/fx/effects.txt: effects of skills SkillEffect.js does not list")
    parser.add_argument("--status-effect-extra", type=Path,
                        help="rustnarok-client src/fx/effects.txt: effects of statuses StatusEffectTable.js does "
                             "not list (its status rows)")
    parser.add_argument("--item-info", action="append", default=[],
                        help="Local twRO itemInfo LUB file. Later files override earlier item IDs.")
    parser.add_argument("--item-db", action="append", default=[],
                        help="Item database for equip slots: rathena YAML (db/re/item_db_equip.yml) or Hercules "
                             "item_db.conf. Repeatable; earlier files take priority.")
    parser.add_argument("archives", nargs="+", help="GRF paths used by the runtime VFS")
    args = parser.parse_args()
    if len(dict(args.job)) != len(args.job):
        parser.error("Duplicate job ID")

    if not args.job and not args.job_reference:
        parser.error("Supply --job or --job-reference")
    jobs, weapon_jobs, hair_reference, job_symbols = (
        read_job_reference(args.job_reference) if args.job_reference else ({}, {}, None, {}))
    jobs.update(args.job)
    weapon_jobs.update(args.job)

    paths = {path for archive in args.archives for path in run(args.grf_tool, "list", archive).splitlines()}
    hats = read_table(args, "accessoryid.lub", "accname.lub", "AccNameTable")
    robes = read_table(args, "spriterobeid.lub", "spriterobename.lub", "RobeNameTable")
    data = run(args.lub_tool, "--grf", args.tables, DATAINFO + "weapontable.lub")
    weapons = [(int(key), text(value)) for key, value in json.loads(data)["WeaponNameTable"] if value]
    by_folder = defaultdict(list)
    for path in sorted(paths):
        directory, _, name = path.rpartition("/")
        by_folder[directory].append((name, path))
    parts = {}
    palettes = {}
    collisions = []

    def add(slot, variant, resource_id, stem, context=None, act_stem=None):
        spr, act = stem + ".spr", (act_stem or stem) + ".act"
        if spr not in paths or act not in paths:
            return False
        entry = dict(slot=slot, variant=variant, id=resource_id, spr=spr, act=act)
        if context is not None:
            entry["context"] = context
        key = slot, variant, context, resource_id
        previous = parts.get(key)
        if previous is not None and previous["spr"] != spr:
            # Keep the first mapping (numeric sprite names are scanned before
            # weapontable names) and report the collision instead of overwriting.
            collisions.append(f"{slot} {variant} id={resource_id} context={context}: "
                              f"kept {previous['spr']}, ignored {spr}")
            return True
        parts[key] = entry
        return True

    def palette(slot, variant, context, resource_id, path, job=None):
        entry = dict(slot=slot, variant=variant, id=resource_id, context=context, pal=path)
        if job is not None:
            entry["job"] = job
        palettes[slot, variant, context, resource_id, job] = entry

    def hair_assets(variant, gender, species, index_table, context=None):
        folder = f"data/sprite/{species}/머리통/{gender}"
        pattern = re.compile(rf"(\d+)_{gender}\.spr$")
        styles = {int(match[1]) for name, _ in by_folder[folder]
                  if (match := pattern.fullmatch(name))}
        palette_folder = "data/palette/도람족/머리" if species == "도람족" else "data/palette/머리"
        colors = defaultdict(list)
        palette_pattern = re.compile(rf"머리(\d+)_{gender}_(\d+)\.pal$")
        for name, path in by_folder[palette_folder]:
            match = palette_pattern.fullmatch(name)
            if match:
                colors[int(match[1])].append((int(match[2]), path))
        for style_id in sorted(styles | set(range(len(index_table)))):
            number = index_table[style_id] if style_id < len(index_table) and index_table[style_id] else style_id
            if add("head", variant, style_id, f"{folder}/{number}_{gender}", context):
                for color_id, path in colors[number]:
                    palette("head", variant, style_id, color_id, path, context)

    matched_jobs = set()
    for variant, gender in VARIANTS:
        sex_index = int(variant == "male")
        hair_assets(variant, gender, "인간족", hair_reference[sex_index] if hair_reference else ())
        for view_id, name in hats:
            stem = f"data/sprite/악세사리/{gender}/{gender}{name.lower()}"
            for slot in HAT_SLOTS:
                add(slot, variant, view_id, stem)
        for job_id, reference in sorted(jobs.items()):
            species = "인간족"
            body = reference.removeprefix("costume_1/")
            costume = reference.startswith("costume_1/")
            stem = f"data/sprite/{{species}}/몸통/{gender}/{'costume_1/' if costume else ''}{body}_{gender}{'_1' if costume else ''}"
            if not add("body", variant, job_id, stem.format(species=species)):
                species = "도람족"
                if not add("body", variant, job_id, stem.format(species=species)):
                    continue
            matched_jobs.add(job_id)
            if species == "도람족":
                hair_assets(variant, gender, species, hair_reference[sex_index + 2] if hair_reference else (), job_id)

            palette_dir = "data/palette/도람족/body" if species == "도람족" else "data/palette/몸"
            if costume:
                palette_dir += "/costume_1"
            body_palette = re.compile(rf"{re.escape(body)}_{gender}_(\d+){'_1' if costume else ''}\.pal$")
            for name, path in by_folder[palette_dir]:
                if match := body_palette.fullmatch(name):
                    palette("body", variant, job_id, int(match[1]), path)

            weapon_body = weapon_jobs.get(job_id, body).removeprefix("costume_1/")
            for slot, folder in (("weapon", f"data/sprite/{species}/{weapon_body}"),
                                 ("shield", f"data/sprite/방패/{weapon_body}")):
                prefix = f"{weapon_body}_{gender}"
                numeric = re.compile(rf"{re.escape(prefix)}_(\d+)(_방패)?\.spr$")
                found = {}
                for name, path in by_folder[folder]:
                    if match := numeric.fullmatch(name):
                        # Some shields ship both <job>_<sex>_<id>.spr and
                        # <job>_<sex>_<id>_방패.spr. The client looks up the
                        # item-specific name with the _방패 suffix
                        # (roBrowserLegacy src/DB/Items/EquipmentRules.js
                        # getShieldPath), so that one wins.
                        resource_id = int(match[1])
                        if resource_id not in found or match[2]:
                            found[resource_id] = path[:-4]
                for resource_id, stem in sorted(found.items()):
                    add(slot, variant, resource_id, stem, job_id)
                if slot == "shield":
                    # Generic shield views used when an item has no sprite of
                    # its own; the item's ClassNum selects one of them
                    # (roBrowserLegacy src/DB/Items/ShieldTable.js,
                    # EquipmentRules.js getShieldViewID).
                    for view_id, suffix in GENERIC_SHIELDS.items():
                        add(slot, variant, view_id, f"{folder}/{prefix}_{suffix}", job_id)
                if slot == "weapon":
                    own = body.removeprefix("costume_1/")
                    own_folder, own_prefix = f"data/sprite/{species}/{own}", f"{own}_{gender}"
                    for view_id, suffix in weapons:
                        suffix = suffix.lower()
                        # A job that borrows another job's weapon set can still
                        # ship a newer weapon only in its own folder (twRO
                        # 2026-10-02: view 47, "_13428", exists for biolo and
                        # dragon_knight but not in their inherited folders).
                        for base, name in ((folder, prefix), (own_folder, own_prefix)):
                            if add(slot, variant, view_id, f"{base}/{name}{suffix}", job_id):
                                # The glow belongs to the weapon sprite that
                                # was kept; on a collision add() keeps the
                                # earlier one and still returns True.
                                kept = parts[slot, variant, job_id, view_id]["spr"].removesuffix(".spr")
                                add("weapon_effect", variant, view_id, f"{kept}_검광", job_id)
                                break
            for robe_id, name in robes:
                name = name.lower()
                stem = f"data/sprite/로브/{name}/{gender}/{body}_{gender}"
                if not add("robe", variant, robe_id, stem, job_id):
                    # Older garments share one SPR for every job and keep only
                    # the ACT per job and sex (roBrowserLegacy
                    # src/Renderer/Entity/EntityView.js uses getRobePathNoSex
                    # for the SPR and the job path for the ACT).
                    suffix = "_doram" if species == "도람족" else ""
                    shared = f"data/sprite/로브/{name}/{name}{suffix}"
                    if not add("robe", variant, robe_id, shared, job_id, act_stem=stem):
                        add("robe", variant, robe_id, shared, job_id)

    missing_explicit = {job_id for job_id, _ in args.job} - matched_jobs
    if missing_explicit or not matched_jobs:
        parser.error("Body SPR/ACT pair missing for " + ", ".join(map(str, sorted(missing_explicit or jobs.keys()))))
    def ordering(row):
        return row["slot"], row["variant"], row.get("context", -1), row["id"], row.get("job", -1)

    output = dict(version=1, parts=sorted(parts.values(), key=ordering),
                  palettes=sorted(palettes.values(), key=ordering))
    if args.item_info:
        items = {item["id"]: item for file in args.item_info for item in read_item_info(args.lub_tool, file)}
        locations, types = {}, {}
        # Earlier files take priority; later ones only fill in missing items
        # (rathena first, then Hercules for IDs rathena lacks).
        for file in args.item_db:
            reader = read_hercules_locations if file.endswith(".conf") else read_item_locations
            file_locations, file_types = reader(file)
            for item_id, value in file_locations.items():
                if item_id not in locations:
                    locations[item_id] = value
                    if item_id in file_types:
                        types[item_id] = file_types[item_id]
        views = {}
        for file in args.item_db:
            if not file.endswith(".conf"):
                views = {**read_item_views(file), **views}
        name_items(items, own_names.own("itemname"), views)
        for item_id, item in items.items():
            if item_id in locations:
                item["slots"] = item_slots(locations[item_id], types.get(item_id))
        output["items"] = [items[item_id] for item_id in sorted(items)]
        print(f"{len(items)} item IDs with ClassNum", file=sys.stderr)
    output["skills"] = name_skills(read_skills(args), {number: (aegis, name) for number, aegis, name
                                                     in own_names.rows("skillname")})
    print(f"{len(output['skills'])} skills", file=sys.stderr)
    output["skill_tree"] = read_skill_tree(args)
    print(f"{len(output['skill_tree'])} skill tree layouts", file=sys.stderr)
    output["battlegrounds"] = read_battlegrounds(args)
    print(f"{len(output['battlegrounds'])} battlegrounds", file=sys.stderr)
    output["statuses"] = name_statuses(read_statuses(args), own_names.own("statusname"))
    print(f"{len(output['statuses'])} status icons", file=sys.stderr)
    if args.effect_reference:
        skill_effects = read_skill_effects(args.effect_reference / "Skills")
        if args.skill_effect_extra:
            for skill, key in SKILL_EFFECTS_REPLACED.items():
                skill_effects.get(skill, {}).pop(key, None)
            for skill, effect in BEGIN_CAST_DROPPED.items():
                entry = skill_effects.get(skill, {})
                if effect in entry.get("beginCastEffectId", []):
                    entry["beginCastEffectId"] = [x for x in entry["beginCastEffectId"] if x != effect]
                    if not entry["beginCastEffectId"]:
                        entry.pop("beginCastEffectId")
            extra = read_extra_skill_effects(args.skill_effect_extra, set(skill_effects))
            for skill, entry in extra.items():
                skill_effects.setdefault(skill, {}).update(entry)
            print(f"{len(extra)} skills with effects from {args.skill_effect_extra.name}", file=sys.stderr)
        # fx-family: effects a skill refers to are kept even with no rows.
        referenced = {value for entry in skill_effects.values() for ids in entry.values() if isinstance(ids, list)
                      for value in ids}
        effects = read_effects(args.effect_reference / "Effects", referenced)
        if args.skill_effect_extra:
            # fx-proc: STR/SPR/WAV rows of the effects EffectTable.js lacks.
            extra_rows = read_extra_effect_rows(args.skill_effect_extra,
                                                args.skill_effect_extra.with_name("world_str.txt"))
            added = add_extra_effect_rows(effects, extra_rows)
            print(f"{added} effects with rows from {args.skill_effect_extra.name} and world_str.txt", file=sys.stderr)
        for key, rows in EXTRA_EFFECT_ROWS.items():
            if not any(row.get("type") != "WAV" for row in effects.get(key, [])):
                effects[key] = effects.get(key, []) + rows
        skill_units = read_skill_units(args.effect_reference / "Skills")
        if args.skill_effect_extra:
            for unit, ids in read_rustnarok_units(args.skill_effect_extra, UNITS_FROM_RUSTNAROK).items():
                if skill_units.get(unit, ["-1"]) == ["-1"]:
                    skill_units[unit] = ids
        output["skill_units"] = [dict(id=key, effects=skill_units[key]) for key in sorted(skill_units)]
        output["sound_tables"] = read_sound_tables(args.effect_reference)
        print("sound tables: " + ", ".join(f"{key} {len(value)}" for key, value in output["sound_tables"].items()),
              file=sys.stderr)
        if args.tables:
            ez2 = read_ez2_effects(args)
            added = 0
            for name, rows in ez2.items():
                if name not in effects:
                    effects[name] = rows
                    added += 1
            print(f"{added} named STR effects from ez2streffect.bson ({len(ez2)} entries)", file=sys.stderr)
        status_effects = read_status_effects(args.effect_reference / "Status")
        if args.status_effect_extra:
            added = add_extra_status_effects(status_effects, read_extra_status_effects(args.status_effect_extra),
                                             effects)
            print(f"{added} statuses with effects from {args.status_effect_extra.name}", file=sys.stderr)
        output["status_effects"] = [dict(id=key, **status_effects[key]) for key in sorted(status_effects)]
        print(f"{len(status_effects)} statuses with effects", file=sys.stderr)
        output["effects"] = [dict(id=key, rows=effects[key]) for key in sorted(effects)]
        output["skill_effects"] = [dict(id=key, **skill_effects[key]) for key in sorted(skill_effects)]
        print(f"{len(effects)} effects with STR/SPR/CYLINDER/3D rows, {len(skill_effects)} skills with effect IDs, "
              f"{len(skill_units)} skill units",
              file=sys.stderr)
    output["actors"], output["actor_models"] = read_actors(args, paths)
    # mechanics: "title" is the job's name in datainfo/pcjobname.lub
    # (PCJobNameTable, English in twRO), shown when ro_client has no Chinese
    # name for it (ro_client/src/locale/job_titles.cpp).
    titles = read_job_titles(args) if args.tables else {}
    output["jobs"] = [dict(id=job_id, name=job_symbols.get(job_id, ""), sprite=jobs[job_id],
                           **({"title": titles[job_id]} if titles.get(job_id) else {}))
                      for job_id in sorted(matched_jobs)]
    json.dump(output, sys.stdout, ensure_ascii=True)
    print()
    print(f"{len(matched_jobs)}/{len(jobs)} jobs matched, {len(parts)} part mappings and {len(palettes)} palettes",
          file=sys.stderr)
    for collision in collisions:
        print("Duplicate part mapping: " + collision, file=sys.stderr)
    for job_id in sorted(jobs.keys() - matched_jobs):
        print(f"No body SPR/ACT pair for {job_id}: {jobs[job_id]}", file=sys.stderr)


if __name__ == "__main__":
    main()
