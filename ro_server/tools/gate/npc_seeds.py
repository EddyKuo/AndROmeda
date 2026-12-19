#!/usr/bin/env python3
"""Variants for the dialog crawler (npc_coverage.py, tools/RoServer.Diff/Crawl.cs): the state an NPC script tests,
read out of its source, turned into GM commands the crawler runs before it talks to the NPC.

For one NPC the script body (header line to its closing brace) and the bodies of the functions it calls (callfunc
"Name", Name(...) of a "function script") are read, with comments and string literals blanked. Out of that:

  jobs       every Job_* constant      -> @job <id>, @jlvl 99 (ids from enum e_job in src/common/mmo.hpp); the
             variable values below are tried both as the Novice and as the job the script names most
  variables  character / account variables (name, #name, ##name) compared with a number (==, !=, <, <=, >, >=, &),
             switched on (switch (name) ... case N:), tested alone (if (name), if (!name)) or set to a number
             (set name, N; name = N; name += N) -> @set name N, one variant per value
  items      countitem / delitem / countitem2 with an item id or name -> @item <item> <amount> (the amount compared
             with, or deleted, at least 1 and at most 200; up to 1000 in a condition's variant), after @str 99 so
             the character can carry them
  skills     getskilllv(...) -> @allskill
  levels     BaseLevel / JobLevel compared -> a variant at level 1 (@blvl -98, @jlvl -98)
  zeny       Zeny compared -> a variant without zeny (@zeny -100000000)
  quests     checkquest / isbegin_quest / questprogress / questactive with a quest id, and the quests changequest,
             erasequest and completequest change -> "quest:ID" values: 1 (@setquest, active), 2 (@completequest);
             checkquest(ID, HUNTING) == 2 and checkquest(ID, PLAYTIME) == 2 -> a quest the crawler puts in the log
             through the server MCP's quest_progress (test tooling) with full hunting counters / an expired time limit
  party      getcharid(1), getpartymember, getpartyleader, is_party_leader, party_* -> a variant that starts from the
             crawler's party snapshot ("party": the crawler leads a party of the --party more crawler characters of
             npc_coverage.py, 5 by default, Crawl.cs)
  hours      gettime(DT_HOUR) (or gettime(3)) compared, directly or through the variable it was stored in -> the
             hours the comparisons split the day at; each if-condition that tests the hour gets a variant at an hour
             that meets it
  sex        Sex compared -> variants played by the female crawler character (Crawl.Variant.Female), as the Novice
             and as the jobs the script names; an if that wants Sex == SEX_FEMALE gets it in its condition variant
  equips     isequipped(id, ...) and getequipid(...) == id -> the item given (@item) and worn ("!equip id", which the
             crawler does as a player: CZ_REQ_WEAR_EQUIP)
  high level BaseLevel compared with a level above 99 -> a variant as a Dragon Knight (a 4th job, base level up to
             275) at that level: @job 4252, @blvl
  conditions an if (...) that tests two or more of the above at once (a quest variable and the hour, two quest
             variables, a quest and a job) -> one variant with all of them, so a branch that wants them together is
             reached; up to --max-conditions of them (most facts first)
  twins      for a condition variant that counts items: the same state without the items (",noitems": the "you have
             not brought them yet" side of a quest stage; items the stage also wears stay), at most a quarter of
             --max-conditions, fewest facts first; when the script checks weight, zeny or sex, up to 3 of the
             deepest condition variants again with a full bag (",heavy"), without zeny (",nozeny") and played by the
             female character (",female")

Variants that set one variable as one job form a group with a reference variant (the same without the variable);
the crawler drops the rest of a group when two of its values showed the same first talk as the reference.

Every variant but "base" carries the items (and @allskill when the script reads skill levels), so a quest stage
that also wants items gets them. Names are matched case-insensitively against rAthena's script commands
(BUILDIN_DEF in src/map/script.cpp) and constants (src/map/script_constants.hpp), which are not variables.
Server variables ($name, also when the name goes on with a digit: $050908_minus1_yagu) compared with a number, or with a temporary server variable ($@name) some script sets to a
number (the seal quests' $God1 >= $@god_check1), are set as well; db_restore does not put the server's memory back,
so the crawler sets every $name a variant set back to 0 after the path (Crawl.cs). Temporary character variables
(@name) last until logout: @set gives them a value after the login, before the talk. NPC (.name) and script
(.@name) variables are not set.

Items a script turns the player away for (an if that only tests "countitem(A) > 0 || countitem(B) > 0 ..." and
closes; also written "if (countitem(A) > 0) || (countitem(B) > 0) {", which rAthena reads as one expression) are left out of the items the other variants carry; the "refused" variant carries them. A variable's values
are tried from both ends inwards, so two neighbouring low values that one else branch answers do not end the group.

Inference, not proof: a variable compared in a function shared by many NPCs (F_Kafra and the like) gives the same
values to every NPC that calls it, and a value can be one the script never reaches by play.
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))


def rathena_dir(root):
    """upstream/rathena, or the ro_server/rathena junction when that is the only copy (a clone of the repo)."""
    for p in (os.path.join(root, "upstream", "rathena"), os.path.join(root, "ro_server", "rathena")):
        if os.path.isdir(os.path.join(p, "npc")):
            return p
    return os.path.join(root, "upstream", "rathena")


RATHENA = rathena_dir(ROOT)

KEYWORDS = {"if", "else", "for", "while", "do", "switch", "case", "default", "break", "continue", "return", "end",
            "close", "close2", "next", "goto", "callsub", "callfunc", "function", "set", "setarray", "script"}

_names = None
_quests = None


def known_quest(qid):
    """True when the quest is in the quest database the server loads (db/re/quest_db.yml; ro_server's import has no
    quests). A script may test a quest rAthena does not define (isbegin_quest(5270..5274) in
    npc/re/quests/quests_15_1.txt:6216): @setquest fails for it on rAthena as well (msg 1505), so no variant wants it."""
    global _quests
    if _quests is None:
        _quests = set()
        for rel in (("db", "quest_db.yml"), ("db", "re", "quest_db.yml"), ("db", "import", "quest_db.yml")):
            path = os.path.join(RATHENA, *rel)
            if os.path.exists(path):
                with open(path, encoding="utf-8", errors="replace") as f:
                    _quests.update(int(m) for m in re.findall(r"^\s*-\s*Id:\s*(\d+)", f.read(), re.M))
    return qid in _quests


def _rathena_names():
    """(commands, constants, jobs): lower-case names of script commands and constants, and Job_* name -> id."""
    global _names
    if _names is not None:
        return _names
    commands, constants, jobs = set(), set(), {}
    with open(os.path.join(RATHENA, "src", "map", "script.cpp"), encoding="latin-1") as f:
        for m in re.finditer(r"BUILDIN_DEF2?\(\s*(\w+)\s*,\s*(?:\"(\w+)\")?", f.read()):
            commands.add((m.group(2) or m.group(1)).lower())
    with open(os.path.join(RATHENA, "src", "map", "script_constants.hpp"), encoding="latin-1") as f:
        text = f.read()
    aliases = {}
    for m in re.finditer(r"export_(?:constant|deprecated_constant)\(\s*(\w+)\s*\)", text):
        constants.add(m.group(1).lower())
    for m in re.finditer(r"export_(?:constant2|deprecated_constant2|parameter|constant_npc)\(\s*\"(\w+)\"\s*,\s*(\w+)", text):
        constants.add(m.group(1).lower())
        aliases[m.group(1).lower()] = m.group(2).lower()
    with open(os.path.join(RATHENA, "src", "common", "mmo.hpp"), encoding="latin-1") as f:
        body = re.search(r"enum e_job \{(.*?)\};", f.read(), re.S).group(1)
    n = -1
    for m in re.finditer(r"(JOB_\w+)\s*(?:=\s*(\d+))?\s*,", body):
        n = int(m.group(2)) if m.group(2) else n + 1
        jobs[m.group(1).lower()] = n
    for alias, target in aliases.items():
        if alias.startswith("job_") and target in jobs:
            jobs[alias] = jobs[target]
    _names = (commands, constants, jobs)
    return _names


def blank(text):
    """Comments and string literals replaced by spaces (string contents kept apart for item names)."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            j = text.find("\n", i)
            j = n if j < 0 else j
            out.append(" " * (j - i))
            i = j
        elif c == "/" and i + 1 < n and text[i + 1] == "*":
            j = text.find("*/", i + 2)
            j = n if j < 0 else j + 2
            out.append(re.sub(r"[^\n]", " ", text[i:j]))
            i = j
        elif c == '"':
            j = i + 1
            while j < n and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
            out.append('"' + re.sub(r"[^\n]", " ", text[i + 1:j]) + '"')
            i = j + 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


def body(lines, line):
    """The source of the script whose header is at or up to two lines above line (1-based): up to its closing brace."""
    start = line - 1
    for back in range(0, 3):
        i = line - 1 - back
        if 0 <= i < len(lines) and "\tscript\t" in lines[i]:
            start = i
            break
    text = "\n".join(lines[start:start + 20000])
    clean = blank(text)
    first = clean.find("{")
    if first < 0:
        return "", ""
    depth = 0
    for k in range(first, len(clean)):
        if clean[k] == "{":
            depth += 1
        elif clean[k] == "}":
            depth -= 1
            if depth == 0:
                return text[first:k + 1], clean[first:k + 1]
    return text[first:], clean[first:]


CMP = re.compile(r"(?<![\w.@$'#])(#{0,2}[A-Za-z_]\w*)\s*(==|!=|>=|<=|>|<|&)\s*(-?\d+)")
# a temporary character variable (@name, not .@name or $@name) compared with a number: @set takes it (ACMD_FUNC(set),
# atcommand.cpp:10223) and it lasts until logout, so a variant that sets it after login reaches the branch (Phelix,
# npc/cities/alberta.txt:291: @event_zelopy, set by the first talk)
TEMP_CMP = re.compile(r"(?<![\w.@$'#])@([A-Za-z_]\w*)\s*(==|!=|>=|<=|>|<)\s*(-?\d+)")
SVAR_CMP = re.compile(r"(?<![\w.@$'#])(\$[A-Za-z0-9_]\w*)\s*(==|!=|>=|<=|>|<)\s*(-?\d+|\$@\w+)")
TEMP_SET = re.compile(r"(?:\bset\s+\$@(\w+)\s*,\s*(-?\d+)|\$@(\w+)\s*=\s*(-?\d+)\s*;)", re.I)
_temps = None


def _temp_values():
    """Temporary server variable ($@name) -> the numbers the scripts under npc/ set it to, in file order."""
    global _temps
    if _temps is None:
        _temps = {}
        for folder, _, files in os.walk(os.path.join(RATHENA, "npc")):
            for f in files:
                if not f.endswith(".txt"):
                    continue
                with open(os.path.join(folder, f), encoding="latin-1") as fh:
                    text = fh.read()
                if "$@" not in text:
                    continue
                for m in TEMP_SET.finditer(text):
                    name, v = (m.group(1), m.group(2)) if m.group(1) else (m.group(3), m.group(4))
                    vals = _temps.setdefault(name.lower(), [])
                    if int(v) not in vals:
                        vals.append(int(v))
    return _temps


def server_compares(text):
    """(name, op, [numbers]) of every comparison of a server variable ($name) with a number or a $@name."""
    out = []
    for m in SVAR_CMP.finditer(text):
        rhs = m.group(3)
        nums = [int(rhs)] if not rhs.startswith("$") else _temp_values().get(rhs[2:].lower(), [])
        if nums:
            out.append((m.group(1), m.group(2), nums))
    return out
TEST = re.compile(r"\(\s*!?\s*(#{0,2}[A-Za-z_]\w*)\s*(?:\)|&&|\|\|)")
SWITCH = re.compile(r"switch\s*\(\s*(#{0,2}[A-Za-z_]\w*)\s*\)")
CASE = re.compile(r"case\s+(-?\d+)\s*:")
SET = re.compile(r"(?:\bset\s+(#{0,2}[A-Za-z_]\w*)\s*,\s*(-?\d+)|(?<![\w.@$'#])(#{0,2}[A-Za-z_]\w*)\s*(?:=|\+=)\s*(-?\d+)\s*;)")
ITEM = re.compile(r"\b(countitem2?|delitem2?|getitem)\s*\(?\s*(\d+|\"[^\"]*\")\s*(?:\)\s*(?:(==|>=|>|<|<=|!=)\s*(\d+))?|,\s*(\d+))?", re.I)
# Job_* constants, and EAJ_* ones of eaclass() tests ((eaclass()&EAJ_THIRDMASK) == EAJ_RUNE_KNIGHT) by the same name
JOB = re.compile(r"\b(?:Job|EAJ)_\w+", re.I)


def _job_key(name):
    low = name.lower()
    return "job_" + low[4:] if low.startswith("eaj_") else low
CALLFUNC = re.compile(r"callfunc\s*\(?\s*\"(\w+)\"")
LEVEL = re.compile(r"\b(BaseLevel|JobLevel)\s*(<|<=)", re.I)
ZENY = re.compile(r"\bZeny\s*(<|<=|>=|>)", re.I)
SKILL = re.compile(r"\bgetskilllv\s*\(", re.I)
QUEST = re.compile(r"\b(checkquest|isbegin_quest|questprogress|questactive)\s*\(\s*(\d+)\s*(?:,\s*(\w+)\s*)?\)"
                   r"(?:\s*(==|!=|>=|<=|>|<)\s*(-?\d+))?", re.I)
QUEST_CHANGE = re.compile(r"\b(changequest|erasequest|completequest)\s*\(?\s*(\d+)", re.I)
PARTY = re.compile(r"\bgetcharid\s*\(\s*1\b|\bgetpartymember\s*\(|\bgetpartyleader\s*\(|\bis_party_leader\s*\(|\bparty_\w+\s*\(", re.I)
SEX = re.compile(r"\bSex\b", re.I)
FEMALE = re.compile(r"\bSex\s*(?:==\s*(?:SEX_FEMALE|0)\b|!=\s*(?:SEX_MALE|1)\b)", re.I)
EQUIPPED = re.compile(r"\bisequipped\s*\(([\d\s,]+)\)", re.I)
EQUIP_ID = re.compile(r"\bgetequipid\s*\([^()]*\)\s*==\s*(\d+)", re.I)
HIGH_JOB = 4252  # Job_Dragon_Knight: a 4th job, MaxBaseLevel 275 (db/re/job_exp.yml)
HOUR = r"gettime\s*\(\s*(?:DT_HOUR|3)\s*\)"
HOUR_VAR = re.compile(r"(?:\bset\s+(\.?@?\w+)\s*,\s*" + HOUR + r"|(\.?@?\w+)\s*=\s*" + HOUR + r")", re.I)
IF = re.compile(r"\bif\s*\(")
# a mount the script tests (checkriding(), checkdragon(), ...): the character rides first (@mount, rathena ACMD_FUNC(mount_peco))
RIDE = re.compile(r"\b(checkriding|checkdragon|checkmadogear|checkwug|checkwugrider|ismounting)\s*\(", re.I)
# rand(...) in the NPC's own script: a talk without choice points rolls once, so it is played a few more times
RAND = re.compile(r"\brand\s*\(", re.I)
JOBLEVEL_CMP = re.compile(r"\bJobLevel\s*(==|>=|<=|>|<)\s*(\d+)", re.I)
NOVICE = re.compile(r"\b(?:Class|BaseJob|BaseClass)\s*(?:==|!=)\s*Job_Novice\b", re.I)
# the NPC's own "you carry too much" test (checkweight(...) == 0, MaxWeight - Weight < n): a variant loaded to the limit
WEIGHT = re.compile(r"\bcheckweight2?\s*\(|\bMaxWeight\b", re.I)
# Upper == 1 (a transcended job: Lord Knight is Knight + 4001), Upper == 2 (a baby job: Baby Knight is Knight + 4023)
UPPER = re.compile(r"\bUpper\s*==\s*([12])\b")
CHECK_TYPES = {"havequest": 0, "playtime": 1, "hunting": 2, "0": 0, "1": 1, "2": 2}


def _cmp(op, a, b):
    return {"==": a == b, "!=": a != b, ">=": a >= b, "<=": a <= b, ">": a > b, "<": a < b, "&": bool(a & b)}[op]



def _empty_facts():
    return {"vars": {}, "quests": {}, "items": {}, "job": None, "hour": None, "party": False, "level": None,
            "female": False, "equips": [], "equip_alts": {}, "upper": None}


_equip_db = None


def equip_need(item):
    """(EquipLevelMin, a job id that may wear it or None for a Novice) of an item in db/re/item_db_equip.yml: the
    crawler is a base level 99 Novice, and pc_isequip refuses an item its job or level does not allow (Viking Helm,
    Angelic Chain). (0, None) for an item not found."""
    global _equip_db
    if _equip_db is None:
        path = os.path.join(RATHENA, "db", "re", "item_db_equip.yml")
        _equip_db = open(path, encoding="utf-8", errors="replace").read() if os.path.exists(path) else ""
    i = _equip_db.find(f"\n  - Id: {item}\n")
    if i < 0:
        return 0, None
    j = _equip_db.find("\n  - Id:", i + 5)
    block = _equip_db[i:j if j > 0 else len(_equip_db)]
    lv = re.search(r"^    EquipLevelMin: (\d+)", block, re.M)
    jobs = re.search(r"^    Jobs:\n((?:      \w+: \w+\n)+)", block, re.M)
    job = None
    if jobs:
        allowed = dict(re.findall(r"(\w+): (\w+)", jobs.group(1)))
        if allowed.get("Novice") != "true" and not (allowed.get("All") == "true" and allowed.get("Novice") != "false"):
            names = _rathena_names()[2]
            if allowed.get("All") == "true":
                job = names.get("job_swordman")
            else:
                job = next((names[f"job_{k.lower()}"] for k, v in allowed.items() if v == "true" and f"job_{k.lower()}" in names), None)
    return (int(lv.group(1)) if lv else 0), job


def wearable(alts, level):
    """The first item of an isequipped(a) || isequipped(b) test that a character of that base level can wear."""
    for i in alts:
        if equip_need(i)[0] <= (level or 99):
            return i
    return alts[0]


def _merge(into, f):
    for k in ("vars", "quests", "items"):
        into[k].update(f[k])
    for k in ("job", "hour", "level", "upper"):
        if f.get(k) is not None:
            into[k] = f[k]
    into["party"] = into["party"] or f["party"]
    into["female"] = into["female"] or f["female"]
    into["equips"] = into["equips"] + [e for e in f["equips"] if e not in into["equips"]]
    into["equip_alts"] = {**into.get("equip_alts", {}), **f.get("equip_alts", {})}


def _count(f):
    # items above the 200 the "items" variant carries count twice: only a condition's own variant reaches that if
    return (len(f["vars"]) + len(f["quests"]) + bool(f["items"]) + any(n > 200 for n in f["items"].values())
            + (f["hour"] is not None) + (f["job"] is not None)
            + f["party"] + (f["level"] is not None) + f["female"] + bool(f["equips"]) + (f.get("upper") is not None))


def equipped_ids(text):
    """The item ids a script tests the character wears: isequipped(a, b, ...) (all of them) and getequipid(...) == id."""
    out = []
    for m in EQUIPPED.finditer(text):
        out += [int(x) for x in m.group(1).split(",") if x.strip().isdigit()]
    out += [int(m.group(1)) for m in EQUIP_ID.finditer(text)]
    return list(dict.fromkeys(i for i in out if i > 0))


def _block_end(text, k):
    depth = 0
    for i in range(k, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return i
    return len(text)


INPUT_STR = re.compile(r"\binput\s*\(?\s*((?:\.@|\.|@|\$@|\$|'|#{1,2})?\w+\$)", re.I)


def input_texts(raw):
    """The strings a script compares a text input with (input .@s$; if (.@s$ == "Odd")): what the crawler types into
    a text input, so a password or a game of Odd / Even gets past its first check (Moonho Ahn,
    npc/quests/quests_nameless.txt:7311-7313). At most 6, in the order they appear."""
    out = []
    for name in dict.fromkeys(m.group(1) for m in INPUT_STR.finditer(raw)):
        v = re.escape(name)
        pat = re.compile(r'(?<![\w.@$\'#])' + v + r'\s*(?:==|!=)\s*"([^"]*)"|"([^"]*)"\s*(?:==|!=)\s*' + v + r'(?![\w$])')
        for m in pat.finditer(raw):
            t = m.group(1) if m.group(1) is not None else m.group(2)
            if t and t not in out:
                out.append(t)
    return out[:6]


LEVEL_CMP = re.compile(r"\bBaseLevel\s*(==|>=|<=|>|<)\s*(\d+)", re.I)


def _facts(cond, commands, constants, jobs, hour_vars):
    """What one if-condition wants, as seedable facts (a conjunction is assumed; for "a || b" the first)."""
    facts = _empty_facts()
    facts["party"] = bool(PARTY.search(cond))
    facts["female"] = bool(FEMALE.search(cond))
    facts["equips"] = equipped_ids(cond)[:1]  # isequipped(a) || isequipped(b): one of them (often the same slot)
    if facts["equips"]:
        facts["equip_alts"] = {facts["equips"][0]: equipped_ids(cond)}  # the one worn is picked for the level (wearable)
    for it in ITEM.finditer(cond):
        if it.group(1).lower().startswith("countitem") and it.group(2).isdigit():
            amount = int(it.group(4) or 1) + (1 if it.group(3) == ">" else 0)
            if it.group(3) not in ("<", "<=", "==") or int(it.group(4) or 1) > 0:
                # up to 1000 here: a condition's variant carries only the items it counts, and headgear quests want
                # 300 to 1000 of one (Educated Traveller, npc/quests/newgears/2004_headgears.txt:2110, 2253)
                facts["items"][it.group(2)] = min(max(amount, 1), 1000)
    for c in CMP.finditer(cond):
        name, op, n = c.group(1), c.group(2), int(c.group(3))
        if not _is_variable(name, commands, constants) or op == "!=":
            continue
        v = {"==": n, "&": n, ">=": n, ">": n + 1, "<=": n, "<": n - 1}[op]
        if v != 0:
            facts["vars"].setdefault(name, v)
    for name, op, nums in server_compares(cond):
        if op == "!=":
            continue
        n = {"==": nums[0], ">=": max(nums), ">": max(nums), "<": min(nums), "<=": min(nums)}[op]
        v = {"==": n, ">=": n, ">": n + 1, "<=": n, "<": n - 1}[op]
        if v > 0:
            facts["vars"].setdefault(name, v)
    for q in QUEST.finditer(cond):
        want = quest_wants(q.group(1), q.group(3), q.group(4), q.group(5))
        if want and known_quest(int(q.group(2))):
            facts["quests"].setdefault(int(q.group(2)), want[0])
    hours = hour_tests(cond, hour_vars)
    if hours:
        facts["hour"] = an_hour(hours)
    j = [jobs[_job_key(x)] for x in JOB.findall(cond) if _job_key(x) in jobs and jobs[_job_key(x)] != 0]
    if j:
        facts["job"] = j[0]
    up = UPPER.search(cond)
    if up:
        facts["upper"] = int(up.group(1))
    lv = LEVEL_CMP.search(cond)
    if lv:
        op, n = lv.group(1), int(lv.group(2))
        target = {"==": n, ">=": n, "<=": n, ">": n + 1, "<": n - 1}[op]
        if 1 <= target < 99 or target > 99:  # the crawler is at base level 99; above it as a 4th job
            facts["level"] = min(target, 275)
    return facts

def level_points(clean):
    """Base levels below 99 that split the NPC's own BaseLevel tests into their parts (a reward table "if (BaseLevel <
    56) ... else if (BaseLevel > 55 && BaseLevel < 61) ..."), the first level of each part; [] when the tests make
    fewer than three parts below 99 (level 1 and 99 are the "level1" variant and the crawler itself)."""
    cuts = set()
    for m in LEVEL_CMP.finditer(clean):
        op, n = m.group(1), int(m.group(2))
        cuts.update((n,) if op in (">=", "<") else (n + 1,) if op in (">", "<=") else (n, n + 1))
    points = sorted(c for c in cuts if 2 <= c <= 98)
    if len(points) < 2:
        return []
    return _spread(points)[:6]


def job_level_points(clean):
    """Job levels the NPC's own JobLevel tests split at (if (JobLevel == 10), Akagi at npc/jobs/1-1e/ninja.txt:23),
    between 2 and 49 (the crawler is at job level 50; level 1 is the "level1" variant); at most 4."""
    cuts = set()
    for m in JOBLEVEL_CMP.finditer(clean):
        op, n = m.group(1), int(m.group(2))
        cuts.update((n,) if op in (">=", "<") else (n + 1,) if op in (">", "<=") else (n, n + 1))
    return _spread(sorted(c for c in cuts if 2 <= c <= 49))[:4]


NEGATE = {"<": ">=", "<=": ">", ">": "<=", ">=": "<"}


def _negated(cond, commands, constants):
    """The facts that make a single comparison false, for what runs when it is: the else after it, or the rest of
    the block after an if that only closes. A variable (or a server variable) or BaseLevel compared with a number with
    <, <=, > or >=; None for anything else (several terms, ==, !=)."""
    c = cond.strip()
    while c.startswith("(") and c.endswith(")") and _condition(c, 0) == c[1:-1]:
        c = c[1:-1].strip()
    if "&&" in c or "||" in c:
        return None
    f = _empty_facts()
    m = LEVEL_CMP.fullmatch(c)
    if m and m.group(1) in NEGATE:
        op, n = NEGATE[m.group(1)], int(m.group(2))
        v = {">=": n, ">": n + 1, "<=": n, "<": n - 1}[op]
        if 1 <= v <= 275 and not _cmp(op, 99, n):  # the crawler is at base level 99
            f["level"] = v
            return f
        return None
    m = CMP.fullmatch(c)
    if m and m.group(2) in NEGATE and _is_variable(m.group(1), commands, constants):
        op, n = NEGATE[m.group(2)], int(m.group(3))
        v = {">=": n, ">": n + 1, "<=": n, "<": n - 1}[op]
        if v == 0 or _cmp(op, 0, n):  # an unset variable (0) already meets it
            return None
        f["vars"][m.group(1)] = v
        return f
    m = SVAR_CMP.fullmatch(c)
    if m and m.group(2) in NEGATE:
        nums = server_compares(c)
        if not nums:
            return None
        op = NEGATE[m.group(2)]
        n = max(nums[0][2]) if op in (">=", ">") else min(nums[0][2])
        v = {">=": n, ">": n + 1, "<=": n, "<": n - 1}[op]
        if v <= 0 or _cmp(op, 0, n):
            return None
        f["vars"][m.group(1)] = v
        return f
    return None


EXIT_BLOCK = re.compile(r"\b(close|end)\s*;")
EXIT_BUSY = re.compile(r"\b(set|setarray|getitem2?|delitem2?|callfunc|callsub|goto|warp|select|menu|input|if|switch|for|while|return|close2)\b|=", re.I)


def _exit_only(block):
    """A block that only talks and closes: if (BaseLevel < 140) { mes "..."; close; }."""
    return bool(EXIT_BLOCK.search(block)) and not EXIT_BUSY.search(re.sub(r'"[^"]*"', '""', block))


def _rest_of_block(text, k):
    """The index of the brace that closes the block holding index k."""
    depth = 0
    for i in range(k, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth < 0:
                return i
    return len(text)


def _else_span(text, k):
    """(start, end) of the else (block or else-if chain) right after index k, or None."""
    while k < len(text) and text[k] in " \t\r\n":
        k += 1
    if not text.startswith("else", k) or (k + 4 < len(text) and (text[k + 4].isalnum() or text[k + 4] == "_")):
        return None
    start = k + 4
    j = start
    while j < len(text) and text[j] in " \t\r\n":
        j += 1
    if j < len(text) and text[j] == "{":
        return start, _block_end(text, j)
    if text.startswith("if", j) and (m := IF.match(text, j)):
        cond = _condition(text, m.end() - 1)
        b = m.end() - 1 + len(cond) + 2
        while b < len(text) and text[b] in " \t\r\n":
            b += 1
        if b < len(text) and text[b] == "{":
            end = _block_end(text, b)
            more = _else_span(text, end + 1)
            return start, more[1] if more else end
        semi = text.find(";", b)
        return start, semi if semi > 0 else len(text)
    semi = text.find(";", j)
    return start, semi if semi > 0 else len(text)


def quest_wants(fn, kind, op, n):
    """The quest states (none, 1 active, 2 complete, 'hunted', 'expired') a quest test is true for, most useful
    first; [] when it is only true without the quest."""
    fn, kind = fn.lower(), CHECK_TYPES.get((kind or "0").lower(), 0)
    if op is None:  # if (checkquest(N)): true unless 0 (-1 is true as well, so the quest is wanted)
        op, n = "!=", 0
    if fn == "isbegin_quest":
        values = {"none": 0, 1: 1, 2: 2}
    elif kind == 2:  # HUNTING: 2 every target killed, 1 time up, 0 otherwise, -1 no quest
        values = {"none": -1, 1: 0, "hunted": 2, "expired": 1}
    elif kind == 1:  # PLAYTIME: 2 time up, 1 complete, 0 otherwise
        values = {"none": -1, 1: 0, 2: 1, "expired": 2}
    else:  # HAVEQUEST
        values = {"none": -1, 1: 1, 2: 2}
    return [s for s, v in values.items() if s != "none" and _cmp(op, v, int(n))]


def _condition(text, start):
    """The text inside the parentheses of the if at start (the index of its '('). rAthena reads the whole expression
    after "if" (parse_syntax: parse_expr from the '('), so "if (A) || (B) {" tests A || B (the party relay NPCs,
    npc/quests/partyrelay.txt:1822, 2452): then the text runs from inside the first '(' to before the last ')'."""
    depth = 0
    end = min(len(text), start + 2000)
    k = start
    while k < end:
        if text[k] == "(":
            depth += 1
        elif text[k] == ")":
            depth -= 1
            if depth == 0:
                j = k + 1
                while j < end and text[j] in " \t":
                    j += 1
                if text.startswith(("||", "&&"), j):
                    k = j + 2  # the expression goes on: up to the end of the next group
                    continue
                return text[start + 1:k]
        k += 1
    return text[start + 1:start + 2000]


def hour_tests(text, hour_vars):
    """(op, n) of every comparison of the hour in text."""
    names = "|".join([HOUR] + [re.escape(v) for v in hour_vars])
    return [(m.group(1), int(m.group(2))) for m in re.finditer(r"(?:" + names + r")\s*(==|!=|>=|<=|>|<)\s*(\d+)", text, re.I)]


def hour_points(tests):
    """The hours the comparisons split the day at: one hour (the first) of every part."""
    if not tests:
        return []
    cuts = {0}
    for op, n in tests:
        cuts.update((n,) if op in (">=", "<") else (n + 1,) if op in (">", "<=") else (n, n + 1))
    return sorted(c for c in cuts if 0 <= c < 24)


def an_hour(tests):
    """An hour 0..23 that meets every (op, n), or the one that meets most."""
    return max(range(24), key=lambda h: (sum(_cmp(op, h, n) for op, n in tests), -h))


def _is_variable(name, commands, constants):
    low = name.lstrip("#").lower()
    return name.lower() not in constants and low not in commands and low not in KEYWORDS and low not in constants


def analyse(raw, clean, functions=()):
    """What one script body (with the bodies of the functions it calls) tests."""
    commands, constants, jobs = _rathena_names()
    variables = {}   # name -> set of values
    weight = {}      # name -> number of places
    for text, src in [(clean, raw)] + list(functions):
        for m in CMP.finditer(text):
            name, op, n = m.group(1), m.group(2), int(m.group(3))
            if not _is_variable(name, commands, constants):
                continue
            vals = variables.setdefault(name, set())
            weight[name] = weight.get(name, 0) + 1
            if op in ("==", "!="):
                vals.add(n)
            elif op == "&":
                vals.add(n)
            elif op in (">", "<="):
                vals.update((n, n + 1))
            else:  # <, >=
                vals.update((n - 1, n))
        for m in TEMP_CMP.finditer(text):
            name, op, n = m.group(1), m.group(2), int(m.group(3))
            if not _is_variable(name, commands, constants):
                continue
            vals = variables.setdefault("@" + name, set())
            weight["@" + name] = weight.get("@" + name, 0) + 1
            vals.update({"==": (n,), "!=": (n,), ">": (n, n + 1), "<=": (n, n + 1), "<": (n - 1, n), ">=": (n - 1, n)}[op])
            if n == 0 and op in ("==", "!="):
                vals.add(1)  # "if (@x == 0)" guards the first talk: the rest wants it set
        for name, op, nums in server_compares(text):
            vals = variables.setdefault(name, set())
            weight[name] = weight.get(name, 0) + 1
            for n in nums:
                vals.update({"==": (n,), "!=": (n,), ">": (n, n + 1), "<=": (n, n + 1), "<": (n - 1, n), ">=": (n - 1, n)}[op])
        for m in TEST.finditer(text):
            name = m.group(1)
            if _is_variable(name, commands, constants) and not text[m.end(1):m.end(1) + 1] == "(":
                variables.setdefault(name, set()).add(1)
                weight[name] = weight.get(name, 0) + 1
        for m in SWITCH.finditer(text):
            name = m.group(1)
            if not _is_variable(name, commands, constants):
                continue
            # the cases up to the end of the switch block
            depth, k, start = 0, text.find("{", m.end()), None
            start = k
            while 0 <= k < len(text):
                if text[k] == "{":
                    depth += 1
                elif text[k] == "}":
                    depth -= 1
                    if depth == 0:
                        break
                k += 1
            cases = [int(c) for c in CASE.findall(text[start:k])] if start >= 0 else []
            variables.setdefault(name, set()).update(cases)
            weight[name] = weight.get(name, 0) + len(cases) + 1
        for m in SET.finditer(text):
            name, n = (m.group(1), m.group(2)) if m.group(1) else (m.group(3), m.group(4))
            if name in variables:
                variables[name].add(int(n))
    items = {}
    for text, src in [(clean, raw)] + list(functions):
        for m in ITEM.finditer(src):
            if m.group(1).lower() == "getitem":
                continue
            item = m.group(2).strip('"')
            if not item:
                continue
            amount = int(m.group(4) or m.group(5) or 1)
            if m.group(3) in (">",):
                amount += 1
            items[item] = max(items.get(item, 1), min(max(amount, 1), 200))
    found_jobs = {}
    for text, _ in [(clean, raw)] + list(functions):
        for j in JOB.findall(text):
            if _job_key(j) in jobs and jobs[_job_key(j)] != 0:
                found_jobs[jobs[_job_key(j)]] = found_jobs.get(jobs[_job_key(j)], 0) + 1
    quests = {}  # id -> set of wanted states
    for text, _ in [(clean, raw)] + list(functions):
        for m in QUEST.finditer(text):
            if not known_quest(int(m.group(2))):
                continue
            quests.setdefault(int(m.group(2)), set()).update(quest_wants(m.group(1), m.group(3), m.group(4), m.group(5)))
            weight[f"quest:{m.group(2)}"] = weight.get(f"quest:{m.group(2)}", 0) + 1
        for m in QUEST_CHANGE.finditer(text):
            if not known_quest(int(m.group(2))):
                continue
            quests.setdefault(int(m.group(2)), set()).add(1)
    hour_vars = set()
    for text, _ in [(clean, raw)] + list(functions):
        for m in HOUR_VAR.finditer(text):
            hour_vars.add(m.group(1) or m.group(2))
    conditions = []
    for text, _ in [(clean, raw)]:  # the NPC's own ifs (a shared function's are the same for every NPC)
        own = []  # (start of the if's block, its end, facts) for the ifs that enclose later ones
        gate = _empty_facts()  # what the script's first top-level ifs, all early exits, want of everyone
        script_end = _rest_of_block(text, 1)
        prefix = True
        for m in IF.finditer(text):
            open_at = m.end() - 1
            cond = _condition(text, open_at)
            facts = _facts(cond, commands, constants, jobs, hour_vars)
            top = _rest_of_block(text, m.start()) == script_end
            # the block the if guards: an if nested in it also needs this if's facts (a quest stage tested inside
            # "if (Class == Job_Novice && BaseLevel < 15)")
            after = open_at + len(cond) + 2
            k = after
            while k < len(text) and text[k] in " \t\r\n":
                k += 1
            span = (k, _block_end(text, k)) if k < len(text) and text[k] == "{" else (after, after)
            merged = _empty_facts()
            for a0, a1, af in own:
                if a0 <= m.start() < a1:
                    _merge(merged, af)
            _merge(merged, facts)
            own.append((span[0], span[1], facts))
            # the else of a simple comparison wants the other side of it: Tialfi's quest is in the else of
            # "if ($God3 < $@god_check1)" (npc/quests/seals/mjolnir_seal.txt:32), which needs $God3 at that value
            if span[1] > span[0] and (neg := _negated(cond, commands, constants)) is not None:
                e = _else_span(text, span[1] + 1)
                if e is not None:
                    own.append((e[0], e[1], neg))
                elif _exit_only(text[span[0]:span[1] + 1]):
                    # an if that only closes: the rest of its block runs when it is false (Piled Rags#ep14bs turns
                    # away anyone below base level 140 first, npc/re/quests/quests_14_3_bis.txt:2065-2068)
                    end = _rest_of_block(text, span[1] + 1)
                    own.append((span[1] + 1, end, neg))
                    if prefix and end == script_end:
                        _merge(gate, neg)  # among the script's first tests: every variant wants it
            if top and not (span[1] > span[0] and _exit_only(text[span[0]:span[1] + 1])):
                prefix = False  # a top-level if that does more than close: the exits after it are not for everyone
            n = _count(merged)
            if n >= 2 or (merged["hour"] is not None and n >= 1):
                conditions.append(dict(merged, facts=n, line=text.count("\n", 0, m.start())))
    alltext = clean + "".join(t for t, _ in functions)
    refuse = refused_items(clean)
    high = set()
    for m in LEVEL_CMP.finditer(clean):  # the NPC's own tests (F_ functions check level for every caller alike)
        op, n = m.group(1), int(m.group(2))
        target = {"==": n, ">=": n, "<": n, ">": n + 1, "<=": n + 1}[op]  # the level on the far side of the test
        if 99 < target <= 275:
            high.add(target)
    return {
        "quests": {k: sorted(v, key=str) for k, v in quests.items() if v},
        "party": bool(PARTY.search(alltext)),
        "hours": hour_points(hour_tests(alltext, hour_vars)),
        "conditions": conditions,
        "variables": {k: sorted(v - {0}) for k, v in variables.items() if v - {0}},
        "weight": weight,
        "items": items,
        "jobs": sorted(found_jobs, key=lambda j: (-found_jobs[j], j)),  # most mentioned first
        "levels": bool(LEVEL.search(alltext)),
        "zeny": bool(ZENY.search(alltext)),
        "skills": bool(SKILL.search(alltext)),
        "calls": sorted(set(CALLFUNC.findall(raw))),
        "sex": bool(SEX.search(clean)),
        "equips": equipped_ids(clean),
        "high_levels": sorted(high),
        "texts": input_texts(raw + "".join(src for _, src in functions)),
        "refuse_items": refuse,
        "heavy": bool(WEIGHT.search(clean)),
        "ride": bool(RIDE.search(clean)),
        "rand": len(RAND.findall(clean)),
        "job_level_points": job_level_points(clean),
        "novice_test": bool(NOVICE.search(clean)),
        "gate": {"vars": gate["vars"], "level": gate["level"]},
        "level_points": level_points(clean),
        "upper": sorted(set(int(m.group(1)) for m in UPPER.finditer(clean))),
    }


REFUSE_TERM = re.compile(r"^\(*\s*countitem2?\s*\(\s*(\d+)\s*\)\s*(?:>\s*0|>=\s*1)\s*\)*$", re.I)
REFUSE_BODY = re.compile(r"\b(set|getitem2?|delitem2?|callfunc|callsub|goto|warp|select|menu|input)\b", re.I)


def refused_items(clean):
    """Items whose very presence turns the player away: an if whose condition is only "countitem(A) > 0 ||
    countitem(B) > 0 ..." (two or more) and whose block just closes, without setting or giving anything. The party
    relay NPCs do this with the other stages' tickets (npc/quests/partyrelay.txt:395-401). A variant that carries
    them stops there, so the other variants leave them out (one variant keeps them for the refusal itself)."""
    out = []
    for m in IF.finditer(clean):
        open_at = m.end() - 1
        cond = _condition(clean, open_at)
        terms = [t.strip() for t in cond.split("||")]
        if len(terms) < 2 or "&&" in cond:
            continue
        ids = [REFUSE_TERM.match(t) for t in terms]
        if not all(ids):
            continue
        k = open_at + len(cond) + 2
        while k < len(clean) and clean[k] in " \t\r\n)":
            k += 1
        if k >= len(clean) or clean[k] != "{":
            continue
        block = clean[k:_block_end(clean, k) + 1]
        if not re.search(r"\b(close|end)\s*;", block) or REFUSE_BODY.search(block):
            continue
        out += [i.group(1) for i in ids if i.group(1) not in out]
    return out


def _spread(values):
    """The values from both ends inwards (2, 31, 3, 30, ...): the crawler drops a variable's other values when its
    first two showed the same first talk as the reference, and neighbouring low values often do (a quest's early
    stages answered by one else branch, Bard#3 at npc/quests/bard_quest.txt:1367-1500)."""
    out, lo, hi = [], 0, len(values) - 1
    while lo <= hi:
        out.append(values[lo])
        if hi != lo:
            out.append(values[hi])
        lo, hi = lo + 1, hi - 1
    return out


def _quest_seed(qid, want):
    """GM commands and the quest_progress list for one wanted quest state."""
    if want == 1:
        return [f"@setquest {qid}"], []
    if want == 2:
        return [f"@completequest {qid}"], []
    return [], [{"id": qid, "state": 1, "hunted": want == "hunted", "expired": want == "expired"}]


def variants(a, max_variants=40, max_values=24, base_paths=None, paths=None, max_conditions=24, quests=True, party=True, hours=True,
             female=True, equip=True, highlevel=True):
    """The crawler's variants for one analysis: base first, then items, levels, zeny, jobs, party, hours, the
    conditions that test several things at once, and the variable and quest values one by one."""
    refuse = set(a.get("refuse_items", []))

    def carried(skip):
        cmds = [f'@item {i if i.isdigit() else chr(34) + i + chr(34)} {n}' for i, n in sorted(a["items"].items()) if i not in skip][:20]
        if cmds:
            cmds.insert(0, "@str 99")  # carrying capacity (2000 + 30 * STR): a quest's ores and the like are heavy
        if a["skills"]:
            cmds.append("@allskill")
        return cmds
    extra = carried(refuse)  # every variant but "refused" leaves out the items the script turns a player away for
    out = [{"name": "base", "commands": [], "paths": base_paths}]
    if extra:
        out.append({"name": "items", "commands": extra, "paths": paths})
    if refuse:
        out.append({"name": "refused", "commands": carried(set()), "paths": paths})
    if a["levels"]:
        out.append({"name": "level1", "commands": ["@blvl -98", "@jlvl -98"] + extra, "paths": paths})
    if a["zeny"]:
        out.append({"name": "nozeny", "commands": ["@zeny -100000000"] + extra, "paths": paths})
    for j in a["jobs"][:6]:  # the first is the main job the variable values below use as their reference
        out.append({"name": f"job{j}", "commands": [f"@job {j}", "@jlvl 99"] + extra, "paths": paths})
    main_job = a["jobs"][0] if a["jobs"] else None
    if party and a.get("party"):
        out.append({"name": "party", "commands": extra, "paths": paths, "party": True})
        if main_job is not None:
            out.append({"name": f"party,job{main_job}", "commands": [f"@job {main_job}", "@jlvl 99"] + extra, "paths": paths, "party": True})
    extras = len(out)  # the heavy, level-part and upper variants below do not take room from the variable values
    for jl in a.get("job_level_points", []):
        out.append({"name": f"jlvl{jl}", "commands": ["@jlvl -98", f"@jlvl {jl - 1}"] + extra, "paths": paths})
    if a.get("novice_test") and not a["jobs"]:
        # only "Class == Job_Novice" in the script: the answer for everyone else (Strife#pront, npc/cities/prontera.txt:112)
        out.append({"name": "job1", "commands": ["@job 1", "@jlvl 99"] + extra, "paths": paths})
    if a.get("ride"):
        for j in (a["jobs"][:2] or [7]):  # a Knight rides a Peco Peco when no job is named
            out.append({"name": f"ride,job{j}", "commands": [f"@job {j}", "@jlvl 99", "@allskill", "@mount"] + extra, "paths": paths})
    if a.get("rand"):
        # the same talk again: under RO_SCRIPT_RAND=cycle every roll returns the next number of its range
        for r in range(min(3, a["rand"] + 1)):
            out.append({"name": f"again{r + 1}", "commands": [], "paths": 1})
    for lv in a.get("level_points", []):
        out.append({"name": f"blvl{lv}", "commands": [f"@blvl {lv - 99}"] + extra, "paths": paths})
    if a.get("heavy"):
        out.append({"name": "heavy", "commands": ["!fill"], "paths": paths})
    for u in a.get("upper", []):
        j = upper_job(main_job, u)
        if j is not None:
            out.append({"name": f"upper{u},job{j}", "commands": [f"@job {j}", "@jlvl 99"] + extra, "paths": paths})
    extras = len(out) - extras
    if hours:
        for h in a.get("hours", []):
            out.append({"name": f"hour{h}", "commands": [], "paths": paths, "hour": h})
    if female and a.get("sex"):
        out.append({"name": "female", "commands": extra, "paths": paths, "female": True})
        for j in a["jobs"][:4]:
            out.append({"name": f"female,job{j}", "commands": [f"@job {j}", "@jlvl 99"] + extra, "paths": paths, "female": True})
    if equip:
        for i in a.get("equips", [])[:6]:
            job = equip_need(i)[1]
            pre = [f"@job {job}", "@jlvl 99"] if job is not None else []
            out.append({"name": f"equip{i}", "commands": pre + ["@str 99", f"@item {i} 1", f"!equip {i}"] + extra, "paths": paths})
    if highlevel:
        for lv in a.get("high_levels", [])[:3]:
            out.append({"name": f"level{lv}", "commands": [f"@job {HIGH_JOB}", f"@blvl {lv - 99}"] + extra, "paths": paths})
    # conditions that want several things at once, the most facts first
    conds, seen, twins = [], set(), []
    for c in sorted(a.get("conditions", []), key=lambda c: (-c["facts"], c["line"])):
        cmds, qp = [], []
        level = c.get("level") if highlevel or (c.get("level") or 0) < 99 else None
        if level is not None and level < 99:
            cmds.append(f"@blvl {level - 99}")
        cjob = c["job"]
        if c.get("upper") and upper_job(cjob if cjob is not None else main_job, c["upper"]) is not None:
            cjob = upper_job(cjob if cjob is not None else main_job, c["upper"])
        if cjob is not None:
            cmds += [f"@job {cjob}", "@jlvl 99"]
        elif level is not None and level > 99:
            cmds += [f"@job {HIGH_JOB}"]
        if level is not None and level > 99:
            cmds.append(f"@blvl {level - 99}")  # after the job change: base level 99 is the most a 2nd job reaches
        for k, v in sorted(c["vars"].items()):
            cmds.append(f"@set {k} {v}")
        if quests:
            for qid, want in sorted(c["quests"].items()):
                g, p = _quest_seed(qid, want)
                cmds += g
                qp += p
        hour = c["hour"] if hours else None
        use_party = c["party"] and party
        if c["items"]:  # only the items this condition counts: the script may refuse a player who carries others
            cmds += ["@str 99"] + [f"@item {i} {n}" for i, n in sorted(c["items"].items())]
        if equip and c.get("equips"):
            worn = [wearable(c.get("equip_alts", {}).get(e, [e]), level) for e in c["equips"]]
            if c["job"] is None and not any(x.startswith("@job ") for x in cmds):
                job = next((equip_need(i)[1] for i in worn if equip_need(i)[1] is not None), None)
                if job is not None:
                    cmds += [f"@job {job}", "@jlvl 99"]
            cmds += ["@str 99"] * (not c["items"]) + [x for i in worn for x in (f"@item {i} 1", f"!equip {i}")]
        if a["skills"]:
            cmds.append("@allskill")
        use_female = female and c.get("female")
        if not cmds and not qp and hour is None and not use_party and not use_female:
            continue
        key = (tuple(cmds), json_key(qp), hour, use_party, use_female)
        if key in seen:
            continue
        seen.add(key)
        v = {"name": f"if@{c['line'] + 1}", "commands": cmds, "paths": paths}
        if qp:
            v["quests"] = qp
        if hour is not None:
            v["hour"] = hour
        if use_party:
            v["party"] = True
        if use_female:
            v["female"] = True
        conds.append(v)
        if c["items"]:
            # the same state without the items the condition counts: the "you have not brought them yet" side of a
            # quest stage (Old Soldier wants a Sign quest stage and countitem(7725), npc/quests/quests_nameless.txt:10902)
            worn_ids = {x.split(" ")[1] for x in cmds if x.startswith("!equip ")}
            bare = [x for x in cmds if not x.startswith("@item ") or x.split(" ")[1] in worn_ids]
            empty = not [x for x in bare if x not in ("@str 99", "@allskill")] and not qp and hour is None and not use_party and not use_female
            if not empty:
                twins.append(("noitems", c["facts"], c["line"], (tuple(bare), json_key(qp), hour, use_party, use_female),
                              dict(v, name=v["name"] + ",noitems", commands=bare)))
            # the reward stage of a quest (it counts the items it takes) is where the script also asks for room, for
            # zeny or, now and then, for the player's sex: those answers come only with the stage's own state
            if a.get("heavy"):
                twins.append(("heavy", -c["facts"], c["line"], (tuple(cmds + ["!fill"]), json_key(qp), hour, use_party, use_female),
                              dict(v, name=v["name"] + ",heavy", commands=cmds + ["!fill"])))
            if a["zeny"]:
                twins.append(("nozeny", -c["facts"], c["line"], (tuple(["@zeny -100000000"] + cmds), json_key(qp), hour, use_party, use_female),
                              dict(v, name=v["name"] + ",nozeny", commands=["@zeny -100000000"] + cmds)))
            if female and a.get("sex") and not use_female:
                twins.append(("female", -c["facts"], c["line"], (tuple(cmds), json_key(qp), hour, use_party, True),
                              dict(v, name=v["name"] + ",female", female=True)))
        if len(conds) >= max_conditions:
            break
    # noitems: the fewest facts first (the plain quest stage without its items before the level bands of its reward);
    # heavy, nozeny, female: the most facts first (the deepest stage)
    caps = {"noitems": max(1, max_conditions // 4), "heavy": 3, "nozeny": 3, "female": 3}
    made = {k: 0 for k in caps}
    for kind, _, _, key, t in sorted(twins, key=lambda t: (t[0], t[1], t[2])):
        if made[kind] >= caps[kind] or key in seen:
            continue
        seen.add(key)
        made[kind] += 1
        conds.append(t)
    out += conds
    limit = max_variants + len(conds) + extras
    values = {k: _spread(list(v)) for k, v in a["variables"].items()}
    weight = dict(a["weight"])
    if quests:
        for qid, wants in a.get("quests", {}).items():
            values[f"quest:{qid}"] = wants
    order = sorted(values, key=lambda k: -weight.get(k, 0))
    # one value of every variable first, then the next values, so many variables share the room
    queue = [(k, v) for k in order for v in values[k][:max_values]]
    queue.sort(key=lambda kv: (values[kv[0]].index(kv[1]), order.index(kv[0])))
    # a quest stage is often tested only for one job (the job of the quest, or the Novice who wants it): every value
    # as the Novice the character is and as the job the script names most
    # group / ref: the crawler drops the rest of a group when two values showed the same first talk as the reference
    ref = "items" if extra else "base"
    for k, v in queue:
        if len(out) >= limit:
            break
        if k.startswith("quest:"):
            g, qp = _quest_seed(int(k[6:]), v)
            seed = {"commands": g + extra}
            if qp:
                seed["quests"] = qp
        else:
            seed = {"commands": [f"@set {k} {v}"] + extra}
        out.append(dict(seed, name=f"{k}={v}", paths=paths, group=f"{k}|novice", ref=ref))
        if main_job is not None and len(out) < limit:
            out.append(dict(seed, name=f"{k}={v},job{main_job}", commands=[f"@job {main_job}", "@jlvl 99"] + seed["commands"],
                            paths=paths, group=f"{k}|job{main_job}", ref=f"job{main_job}"))
    gate = a.get("gate") or {}
    if gate.get("vars") or gate.get("level"):
        # the script's top-level early exits (if (BaseLevel < 140) close;) turn every variant away that does not meet
        # them: those variants get what the exits want first
        for o in out:
            if o["name"] in ("base", "level1") or o["name"].startswith("blvl"):
                continue
            cmds = o["commands"]
            pre = [f"@set {k} {v}" for k, v in sorted(gate.get("vars", {}).items())
                   if not any(c.startswith(f"@set {k} ") for c in cmds)]
            lv = gate.get("level")
            if lv and not any(c.startswith("@blvl") for c in cmds):
                if lv > 99 and not any(c.startswith("@job ") for c in cmds):
                    pre += [f"@job {HIGH_JOB}", f"@blvl {lv - 99}"]
                elif lv < 99:
                    pre.append(f"@blvl {lv - 99}")
            o["commands"] = pre + cmds
    if female:
        # a job only a female character can have (pc_mapid2jobid turns a male Dancer into a Bard): the female crawler
        for o in out:
            if any(c.split(" ")[:2] in (["@job", str(j)] for j in _female_jobs()) for c in o["commands"]):
                o["female"] = True
    for o in out:
        if o["paths"] is None:
            del o["paths"]
    return out[:limit]


def upper_job(job, upper):
    """The transcended (Upper == 1: Lord Knight 4008 for Knight 7) or baby (Upper == 2: Baby Knight 4030) form of a
    first or second job (enum e_job: JOB_NOVICE_HIGH = 4001, JOB_BABY = 4023, both in the order of JOB_NOVICE..);
    None when it has none."""
    job = job or 0
    j = job + (4001 if upper == 1 else 4023)
    return j if 0 <= job <= 21 and j in set(_rathena_names()[2].values()) else None


def _female_jobs():
    """Job ids of the female-only classes (Dancer, Gypsy, Wanderer, Oboro, Trouvere and their baby and other forms)."""
    jobs = _rathena_names()[2]
    return {v for k, v in jobs.items() if any(w in k for w in ("dancer", "gypsy", "wanderer", "oboro", "trouvere"))}


def json_key(x):
    return repr(x)
