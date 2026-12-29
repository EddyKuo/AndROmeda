#!/usr/bin/env python3
"""Lists the pieces NPC scripts build their sentences from that have no Chinese yet.

extract_npc_text.py takes the literals written after `mes` and in select().
Scripts also keep text in variables, hand it to functions, return it from
them, or choose it with ( a ? "x" : "y" ), and say it later:

    .@menu$ = "Register for the Academy:Explanation about the Academy";
    mes "The smell " + ( .@w ? "gets worse" : "has changed" ) + ".";

This tool writes those pieces as `say` (or `menu`) rows with an empty Chinese
cell. ro_client looks a {*} and a lone line up in the say, menu and term rows
(TwroText::fill, TwroText::line in ro_client/src/locale/twro_text.cpp).
What a script waits for in a text box comes as an `answer` row.
A piece that any table already has, and the name of an item or a monster
(build_twro_text.py writes those), is left out.

usage: twro_text_parts.py --rathena upstream/rathena [--custom server/npc] --out parts.tsv [--context ctx.tsv]
"""

from __future__ import annotations

import argparse
import glob
import os
import re
import sys
from concurrent.futures import ProcessPoolExecutor

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import extract_npc_text as ex  # noqa: E402
import script_text  # noqa: E402
import twro_text_gaps as gaps  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
COLOR = re.compile(r"\^[0-9A-Fa-f]{6}")
WORD = re.compile(r"[A-Za-z]{3,}")
# Commands whose strings are names of maps, NPCs, files, variables... not text.
INTERNAL = set("""getmapxy donpcevent enablenpc disablenpc hideonnpc hideoffnpc cloakonnpc cloakoffnpc startnpctimer
stopnpctimer initnpctimer doevent warp mapwarp areawarp monster areamonster killmonster killmonsterall mobcount
soundeffect soundeffectall cutin playbgm playBGM playBGMall strnpcinfo setd getd getvariableofnpc specialeffect
specialeffect2 getnpctimer setnpctimer attachnpctimer addtimer deltimer addtimercount viewpoint checkre setmapflag
removemapflag getmapflag navigateto getareausers getmapusers savepoint warpparty warpguild movenpc duplicate logmes
debugmes query_sql query_logsql setcell npcspeed npcwalkto getnpcid unitwarp sscanf bg_create getcastlename compare
instance_create instance_enter instance_npcname instance_mapname instance_info instance_warpall
disablewaitingroomevent enablewaitingroomevent waitingroom2bg getwaitingroomstate kickwaitingroomall delwaitingroom
strcharinfo mapid2name getguildinfo agitcheck getitempos openshop callshop npcshopitem bindatcmd atcommand charcommand
preg_match strpos replacestr explode countstr areamobuseskill mobattached unitskilluseid skill itemskill guildskill
petskillsupport setquestinfo questinfo getmonsterinfo getiteminfo isloggedin getargcount makeitem delitem getitem
day_of_week gettimestr setnpcdisplay npcskill sc_start setunitdata flagemblem cloneplayer clone getunits getmapunits
getareaunits has_instance checkcell areapercentheal setwall delwall barter barter_open mercenary_create pow
charisalpha getcharid is_function userfunc addmonsterdrop stopnpctimer mapannounce announce areaannounce npctalk
unittalk dispbottom message showscript waitingroom unloadnpc cloakoffnpcself cloakonnpcself""".split())
SAY = re.compile(r"\b(?:mes|select|prompt|menu|npctalk|unittalk|dispbottom|mapannounce|announce|areaannounce|message|"
                 r"sprintf|return|callfunc|callsub|waitingroom)\b")
VAR = re.compile(r"[.@$#']*[A-Za-z_]\w*\$")


def top_index(e: str, char: str) -> int:
    depth, i = 0, 0
    while i < len(e):
        if e[i] == '"':
            m = ex.STRING.match(e, i)
            if m:
                i = m.end()
                continue
        if e[i] == char and depth == 0:
            return i
        if e[i] in "([":
            depth += 1
        elif e[i] in ")]":
            depth -= 1
        i += 1
    return -1


def strip_parens(e: str) -> str:
    e = e.strip()
    while e.startswith("(") and top_index(e[1:], ")") == len(e) - 2:
        e = e[1:-1].strip()
    return e


def pieces(e: str, menu: bool = False, outer: bool = True):
    """(text template, is a menu) of every string expression in `e`; without the
    expression itself when not `outer` (extract_npc_text.py has those)."""
    e = strip_parens(e)
    if '"' not in e:
        return
    args = ex.split_top(e, ",")
    if len(args) > 1:
        for a in args:
            yield from pieces(a, menu, outer)
        return
    at = top_index(e, "?")
    if at >= 0:
        rest = e[at + 1:]
        colon = top_index(rest, ":")
        # The condition only compares; its literals are not shown.
        yield from pieces(rest[:colon] if colon >= 0 else rest, menu)
        if colon >= 0:
            yield from pieces(rest[colon + 1:], menu)
        return
    if re.search(r'[=!~<>]=|&&|\|\|', ex.STRING.sub("", e)):
        return
    whole = ex.talk_template(e)
    if whole and outer:
        yield whole, menu
    for token in ex.split_top(e, "+"):
        token = token.strip()
        if ex.STRING.fullmatch(token) or '"' not in token:
            continue
        if token.startswith("("):
            if strip_parens(token) == token:
                continue  # "(int)x"-like: nothing to take apart
            yield from pieces(token, menu)
            continue
        call = re.fullmatch(r"([A-Za-z_]\w*)\s*\((.*)\)", token, re.S)
        if call:
            yield from call_args(call.group(1), call.group(2), menu)


def call_args(name: str, args: str, menu: bool = False):
    if name in INTERNAL or name.startswith(("instance_", "bg_", "get", "is")):
        return
    parts = ex.split_top(args, ",")
    if name == "callfunc":
        name, parts = parts[0].strip(' "'), parts[1:]
    if name == "F_Navi":
        return  # its places are term rows already
    if name == "sprintf":
        parts = parts[1:]  # the format itself is in the caller's template
    for p in parts:
        yield from pieces(p, menu or name in ("select", "prompt"))


def statement_pieces(stmt: str, shown: set[str]):
    s = re.sub(r"^\s*(?:(?:case\b[^:\"]*|default|[A-Za-z_]\w*)\s*:\s*)+", "", stmt, flags=re.S).strip()
    while True:  # if (...) / else / while (...) / for (...) in front
        m = re.match(r"(?:else\b|if\b|while\b|for\b|switch\b)\s*", s)
        if not m:
            break
        rest = s[m.end():]
        if rest.startswith("("):
            end = top_index(rest[1:], ")")
            head, rest = rest[1:][:end], rest[end + 2:]
            yield from calls_in(head)
        s = rest.strip()
        if not s:
            return
    if '"' not in s:
        return
    m = re.match(r"(?:set\s+([^,]+?\$(?:\[[^\]]*\])?)\s*,|setarray\s+([^,]+?\$(?:\[[^\]]*\])?)\s*,|"
                 r"([.@$#']*\w+\$(?:\[.*?\])?)\s*\+?=(?!=))(.*)$", s, re.S)
    if m:
        var = VAR.search(m.group(1) or m.group(2) or m.group(3))
        if var and var.group(0) in shown:
            yield from ((t, k or "menu" in var.group(0).lower()) for t, k in pieces(m.group(4)))
        return
    if re.search(r"\b(?:select|prompt)\s*\(", s) or re.match(r"set\s|[.@$#']*\w+(?:\[.*?\])?\s*[-+*/|&]?=(?!=)", s):
        # .@pick = select(...), .@page = callfunc("F_Board", 1005, "Familiar", "A bat ...")
        yield from calls_in(s)
        return
    m = re.match(r"(\w+)\s*(.*)$", s, re.S)
    if not m:
        return
    cmd, args = m.groups()
    if cmd in ("mes", "return", "menu"):
        yield from pieces(args, cmd == "menu", cmd != "mes")
    elif cmd in ex.TALK_ARG:
        parts = ex.split_top(strip_parens(args), ",")
        if ex.TALK_ARG[cmd] < len(parts):
            yield from pieces(parts[ex.TALK_ARG[cmd]], outer=False)
    else:
        yield from call_args(cmd, strip_parens(args))


def calls_in(text: str):
    """What the first menu, or else the first function called in `text`, is given."""
    call = re.search(r"\b(select|prompt)\s*\(", text) or re.search(r"\b(callfunc|callsub)\s*\(", text)
    if not call:
        return
    rest = text[call.end():]
    end = top_index(rest, ")")
    args = rest[:end] if end >= 0 else rest
    if call.group(1) in ("select", "prompt"):
        yield from pieces(args, True)
    else:
        yield from call_args(call.group(1), args)


def is_name(text: str) -> bool:
    """An identifier rather than words: map, event, variable, file."""
    t = COLOR.sub("", text).strip()
    if re.search(r"\w#\w|\ufffd|^\w+(\|\w+)+$", t):  # NPC#suffix, broken Korean bytes, "prt|pay"
        return True
    if re.search(r"#|::|\$|^On[A-Z]|^@|^\w+,\s*-?\d+|^\[\^|_\w", t) and " " not in t:
        return True
    return " " not in t and (bool(re.search(r"\w\d|\d\w|\\\\|/", t)) or (t.isupper() and len(t) > 4))


def scan(path: str):
    statements = [s for s in ex.statements(script_text.read(path)) if s not in ";{}"]
    shown = {v for s in statements if SAY.search(s) for v in VAR.findall(ex.STRING.sub("", s))}
    # .@a$ = .@b$ + "..." : what feeds a shown variable is shown.
    for _ in range(3):
        for s in statements:
            m = re.search(r"([.@$#']*\w+\$)(?:\[[^\]]*\])?\s*(?:\+?=(?!=)|,)(.*)$", s, re.S)
            if m and m.group(1) in shown:
                shown.update(VAR.findall(ex.STRING.sub("", m.group(2))))
    out = []
    for s in statements:
        if '"' not in s:
            continue
        for text, menu in statement_pieces(s, shown):
            for part in (text.split(":") if menu or re.search(r":(?=[^\s\"])", text) and "http" not in text else [text]):
                part = part.strip()
                if part and WORD.search(COLOR.sub("", part.replace("{*}", ""))) and not is_name(part):
                    out.append(("menu" if menu else "say", part, path, re.sub(r"\s+", " ", s)[:400]))
    return out


def typed_answers(path: str) -> list[str]:
    """What a script compares the text of an `input` with: the player types it.

    The page shows the clue in Chinese, so the client needs an `answer` row to
    send the English (TwroText::answer); {keep} marks a code or a word that is
    English on the page too.
    """
    source = script_text.read(path)
    if "input" not in source:
        return []
    statements = [s for s in ex.statements(source) if s not in ";{}"]
    typed = {m.group(1) for s in statements for m in re.finditer(r"\binput\b\s*\(?\s*([.@$#']*\w+\$)", s)}
    if not typed:
        return []
    box = "(?:" + "|".join(re.escape(v) for v in sorted(typed)) + ")"
    text = ex.STRING.pattern
    answer = re.compile(rf"(?<![\w.@$#']){box}\s*[=!]=\s*{text}|{text}\s*[=!]=\s*{box}|compare\s*\(\s*{box}\s*,\s*{text}")
    found = [next(g for g in m.groups() if g is not None) for s in statements for m in answer.finditer(s)]
    # The answer may wait in a variable or an array: every text that goes into it, or into the one place that is asked for.
    var = r"([.@$#']*\w+\$)(?:\[(\d+)?[^\]]*\])?"
    asked = re.compile(rf"(?<![\w.@$#']){box}\s*[=!]=\s*{var}|{var}\s*[=!]=\s*{box}|compare\s*\(\s*{box}\s*,\s*{var}|compare\s*\(\s*{var}\s*,\s*{box}")
    for name, place in dict.fromkeys((g[i], g[i + 1]) for s in statements for m in asked.finditer(s)
                                     for g in [m.groups()] for i in range(0, 8, 2) if g[i] and g[i] not in typed):
        given = re.compile(rf"(?:\bset\s+|^\s*){re.escape(name)}(?:\[[^\]]*\])?\s*(?:,|=)\s*({text})\s*$|\bsetarray\s+{re.escape(name)}\[(\d+)\]\s*,(.*)", re.S)
        for m in (m for s in statements for m in [given.search(s)] if m):
            texts = [m[2]] if m[1] else [t.group(1) for t in ex.STRING.finditer(m.groups()[-1])]
            found += [texts[int(place) - int(m.groups()[-2])]] if place and not m[1] and 0 <= int(place) - int(m.groups()[-2]) < len(texts) else texts
    return [a for a in dict.fromkeys(ex.unquote(f) for f in found) if ex.has_word(a)]


def known_answers() -> set[str]:
    rows = (line.split("\t") for path in glob.glob(os.path.join(HERE, "tables", "*.tsv")) for line in open(path, encoding="utf-8"))
    return {cells[1] for cells in rows if cells[0] == "answer"}


def known_text(rathena: str) -> set[str]:
    known: set[str] = set()
    for path in glob.glob(os.path.join(HERE, "tables", "*.tsv")):
        for line in open(path, encoding="utf-8"):
            cells = line.rstrip("\r\n").split("\t")
            if len(cells) >= 3 and cells[-1] and cells[0] != "answer" and not line.startswith("#"):
                known.add(cells[-2])
    for path in glob.glob(os.path.join(rathena, "db/re/item_db_*.yml")) + [os.path.join(rathena, "db/re/mob_db.yml")]:
        for line in open(path, encoding="utf-8"):
            m = re.match(r"    (?:Japanese)?Name: (.*)", line)
            if m:
                known.add(m.group(1).strip().strip("\"'"))
    return known


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--rathena", required=True)
    ap.add_argument("--custom")
    ap.add_argument("--out", required=True)
    ap.add_argument("--context", help="also write kind, text, script and statement, for the translator")
    args = ap.parse_args()
    known = known_text(args.rathena)
    scripts = gaps.loaded_scripts(args.rathena, args.custom)
    scripts = [p if os.path.exists(p) else os.path.join(args.rathena, p) for p in scripts]
    rows: dict[tuple[str, str], tuple[str, str]] = {}
    with ProcessPoolExecutor() as pool:
        for found in pool.map(scan, scripts, chunksize=8):
            for kind, text, path, stmt in found:
                bare = COLOR.sub("", re.sub(r"^\d+ ", "", text)).strip()  # "15 Novice Fly Wing": TwroText::fill
                if text not in known and bare not in known and ("say", text) not in rows:
                    rows.setdefault((kind, text), (path, stmt))
        # What the first pass takes (whole `mes` blocks, menus, talk) and a table lacks.
        for path, found in zip(scripts, pool.map(direct, scripts, chunksize=8)):
            for kind, text in found:
                if text not in known and ex.has_word(text):
                    rows.setdefault((kind, text), (path, ""))
        known = known_answers()
        for path, found in zip(scripts, pool.map(typed_answers, scripts, chunksize=8)):
            rows.update({("answer", a): (path, "typed by the player") for a in found if a not in known})
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.writelines(f"{k}\t{t}\t\n" for k, t in rows)
    if args.context:
        with open(args.context, "w", encoding="utf-8", newline="\n") as f:
            f.writelines(f"{k}\t{t}\t{os.path.basename(p)}\t{s}\n" for (k, t), (p, s) in rows.items())
    print(f"{args.out}: {len(rows)} rows to translate")


def direct(path: str):
    return ex.extract(path) + ex.extract_talk(path)


if __name__ == "__main__":
    main()
