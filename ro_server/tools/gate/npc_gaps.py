#!/usr/bin/env python3
"""Sorts the branch outcomes an NPC coverage run (npc_coverage.py, PRD §9.4 V4) did not see.

Reads npc-coverage.json (which scripts are the six towns' NPCs) and script-coverage.json (every jump_zero of those
scripts and which way it went) from a run folder. Every outcome not seen is put in one class:

  unreachable (left out of the adjusted figure; each rule names why the outcome cannot happen on ro_server, which runs
  rAthena renewal):
    select-last-case  the "no match" side of the last case of a switch(select(...)) without a default. rAthena compiles
                      "case X:" as "if (value != X) goto next case" (script.cpp parse_syntax), select only answers 1..n,
                      and a cancel (255) ends the script (buildin_select: st->state = END)
    rand-last-case    the same for a switch(rand(...)) whose cases name every number rand can return
    loop-forever      the false side of while (1) / for (;;): the loop is left by break only
    checkre           the pre-renewal side of checkre(...) (always true on renewal, script.cpp BUILDIN(checkre)), and
                      every branch inside the block that side guards
    listed            an entry of npc_gaps.json "unreachable" (an unloaded NPC, an else if with the same condition as
                      the if before it, ...), each with its reason and source line
  the rest, by what the branch tests (npc_gaps.json "classes" may name the class of a line by hand):
    state:job, state:level, state:item, state:zeny, state:quest, state:variable, state:time, state:random,
    state:sex, state:party, dialog (input / select results), other

Writes npc-gaps.json and npc-gaps.md to the run folder and prints the totals, raw and adjusted (unreachable outcomes
taken out of the denominator). The gate (baseline.json "npcCoverage", PRD §3.2 #27) keeps the raw figure.

  python ro_server/tools/gate/npc_gaps.py --work <work>\\npc7\\full [--list]
"""
import argparse
import collections
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import npc_seeds  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
RATHENA = npc_seeds.RATHENA  # upstream/rathena, or the ro_server/rathena junction in a clone
LISTED = os.path.join(HERE, "npc_gaps.json")

SWITCH = re.compile(r"\bswitch\s*\(")
CASE = re.compile(r"\b(?:case\s+([^:]+?)|default)\s*:")
FOREVER = re.compile(r"\b(?:while\s*\(\s*\(?\s*(?:1|true)\s*\)?\s*\)|for\s*\([^;]*;\s*;[^)]*\))")
CHECKRE = re.compile(r"^\s*(!?)\s*checkre\s*\(\s*\d+\s*\)\s*$")
RAND_ARGS = re.compile(r"^\s*rand\s*\(\s*(-?\d+)\s*(?:,\s*(-?\d+)\s*)?\)\s*$")

KINDS = [  # (class, pattern on the branch's condition), first match wins
    ("state:party", re.compile(r"\b(getareausers|getpartymember|getcharid\s*\(\s*[12]|party_\w+\s*\(|guild\w*\s*\(|is_party_leader)", re.I)),
    ("state:random", re.compile(r"\brand\s*\(|\.@rand", re.I)),
    ("dialog", re.compile(r"\b(input|select|prompt|menu)\b|\.@(input|str|menu|choice|sel)", re.I)),
    ("state:sex", re.compile(r"\bSex\b")),
    ("state:time", re.compile(r"\bgettime(str)?\s*\(|gettimetick", re.I)),
    ("state:quest", re.compile(r"\b(checkquest|isbegin_quest|questprogress|questactive)\b", re.I)),
    ("state:item", re.compile(r"\b(countitem2?|checkweight2?|MaxWeight|Weight|isequipped|getequip\w*|getbrokenid|checkcart|getinventorylist)\b", re.I)),
    ("state:zeny", re.compile(r"\bZeny\b")),
    ("state:level", re.compile(r"\b(BaseLevel|JobLevel)\b")),
    ("state:job", re.compile(r"\b(Class|BaseClass|BaseJob|eaclass|Upper|Job_\w+|EAJ\w*|getskilllv|checkriding|checkfalcon|ismounting)\b")),
    ("state:variable", re.compile(r"[A-Za-z_#$]\w*\s*(==|!=|>=|<=|>|<)|\bif\s*\(\s*!?\s*#{0,2}[A-Za-z_]\w*\s*\)")),
]


class Source:
    """One NPC file: its text with comments and strings blanked, and line <-> offset."""

    def __init__(self, path):
        self.text = open(path, encoding="utf-8", errors="replace").read()
        self.clean = npc_seeds.blank(self.text)
        self.starts = [0]
        for m in re.finditer("\n", self.text):
            self.starts.append(m.end())
        self.switches = []  # (block start, block end, expression)
        for m in SWITCH.finditer(self.clean):
            expr = npc_seeds._condition(self.clean, m.end() - 1)
            k = m.end() - 1 + len(expr) + 2
            while k < len(self.clean) and self.clean[k] in " \t\r\n":
                k += 1
            if k < len(self.clean) and self.clean[k] == "{":
                self.switches.append((k, npc_seeds._block_end(self.clean, k), expr.strip(), m.start()))

    def line_of(self, off):
        lo, hi = 0, len(self.starts) - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if self.starts[mid] <= off:
                lo = mid
            else:
                hi = mid - 1
        return lo + 1

    def line(self, n):
        a = self.starts[n - 1]
        b = self.starts[n] if n < len(self.starts) else len(self.text)
        return self.text[a:b].rstrip("\r\n")

    def cline(self, n):
        a = self.starts[n - 1]
        b = self.starts[n] if n < len(self.starts) else len(self.clean)
        return self.clean[a:b], a

    def resolve(self, n):
        """The line a jump_zero recorded on line n tests: an "else if" is compiled while the line of the brace that
        closes the if before it is still the current one ("}" alone on line n, "else if (...)" on the next)."""
        text, _ = self.cline(n)
        if text.strip() == "}":
            for k in range(n + 1, min(n + 4, len(self.starts) + 1)):
                t = self.cline(k)[0].strip()
                if not t:
                    continue
                return k if re.match(r"else\s+if\b", t) else n
        return n

    def case_at(self, n):
        """(the switch around the case on line n, the case's offset) or None."""
        text, a = self.cline(n)
        m = re.search(r"\bcase\b", text)
        if not m:
            return None
        off = a + m.start()
        inner = [s for s in self.switches if s[0] < off < s[1]]
        return (max(inner, key=lambda s: s[0]), off) if inner else None

    def cases(self, sw):
        """[(offset, value or None for default)] of the cases right inside a switch block."""
        out, depth = [], 0
        k = sw[0]
        body = self.clean[sw[0]:sw[1] + 1]
        marks = {m.start() + sw[0]: m for m in CASE.finditer(body)}
        for i in range(sw[0], sw[1] + 1):
            c = self.clean[i]
            if c == "{":
                depth += 1
            elif c == "}":
                depth -= 1
            elif depth == 1 and i in marks:
                # a switch nested in a case body is deeper; a case of this switch is at depth 1
                out.append((i, marks[i].group(1).strip() if marks[i].group(1) else None))
        del k
        return out

    def selects(self, sw):
        """The switch is on select(...), directly or through a variable set from it just before."""
        expr = sw[2]
        if re.search(r"\bselect\s*\(", expr):
            return True
        var = re.escape(expr)
        before = self.clean[max(0, sw[3] - 4000):sw[3]]
        sets = list(re.finditer(r"(?:\bset\s+" + var + r"\s*,\s*|(?<![\w.@$])" + var + r"\s*=\s*)(\w+)\s*\(", before))
        return bool(sets) and sets[-1].group(1).lower() == "select"

    def if_at(self, n):
        """(condition, then-span, else-span or None) of the first if on line n."""
        text, a = self.cline(n)
        m = npc_seeds.IF.search(text)
        if not m:
            return None
        open_at = a + m.end() - 1
        cond = npc_seeds._condition(self.clean, open_at)
        k = open_at + len(cond) + 2
        while k < len(self.clean) and self.clean[k] in " \t\r\n":
            k += 1
        if k < len(self.clean) and self.clean[k] == "{":
            then = (k, npc_seeds._block_end(self.clean, k))
        else:
            semi = self.clean.find(";", k)
            then = (k, semi if semi > 0 else k)
        return cond, then, npc_seeds._else_span(self.clean, then[1] + 1)


_sources = {}


def source(rel):
    if rel not in _sources:
        up = "upstream/rathena/"
        p = os.path.join(RATHENA, rel[len(up):]) if rel.startswith(up) else os.path.join(ROOT, rel)
        _sources[rel] = Source(p) if os.path.isfile(p) else None
    return _sources[rel]


def ways(t):
    """The sides of one jump_zero not seen: 'true' (the condition held: it went on), 'false' (it jumped)."""
    return {0: ["true", "false"], 1: ["true"], 2: ["false"]}.get(t, [])


def rel_of(path):
    p = path.replace("\\", "/")
    i = p.find("npc/")
    return "upstream/rathena/" + p[i:] if i >= 0 else p


def classify(work, listed):
    cov = json.load(open(os.path.join(work, "npc-coverage.json"), encoding="utf-8"))
    dump = json.load(open(os.path.join(work, "script-coverage.json"), encoding="utf-8"))
    scripts = {(rel_of(s["file"]), s["line"]): s for s in dump["scripts"]}
    unreach = listed.get("unreachable", [])
    hand = {(c["npc"], ln): c for c in listed.get("classes", []) for ln in c["lines"]}
    rows, totals = [], {"branches": 0, "outcomes": 0}
    for npc in cov["npcs"]:
        s = scripts.get((rel_of(npc["file"]), npc["line"]))
        if s is None:
            continue
        src = source(rel_of(npc["file"]))
        totals["branches"] += s["branches"]
        totals["outcomes"] += sum((t & 1) + ((t >> 1) & 1) for t in s["taken"])
        dead = []  # (from line, to line, rule, why) blocks a structural outcome guards
        pending = []
        for bl, t in zip(s["branchLines"], s["taken"]):
            for way in ways(t):
                pending.append((bl, way))
        # first pass: the rules that look at one branch
        decided = {}
        for bl0, way in pending:
            bl = src.resolve(bl0) if src else bl0
            rule = None
            for u in unreach:
                rng = u.get("range")
                if u["npc"] == npc["name"] and (u.get("lines") == "all" or bl in u.get("lines", []) or bl0 in u.get("lines", [])
                                                or (rng and rng[0] <= bl <= rng[1])) and way in u.get("ways", ["true", "false"]):
                    rule = ("listed", u["reason"])
                    break
            if rule is None and src is not None:
                ca = src.case_at(bl) if re.search(r"\bcase\b", src.cline(bl)[0]) else None
                if ca is not None:
                    sw, off = ca
                    cs = src.cases(sw)
                    # "case X:" is "if (value != X) goto next": it went on when the value did not match
                    if way == "true" and cs and cs[-1][0] == off and all(v is not None for _, v in cs):
                        if src.selects(sw):
                            rule = ("select-last-case", f"switch on select at line {src.line_of(sw[3])}, no default")
                        elif (r := RAND_ARGS.match(sw[2])) is not None:
                            lo, hi = (0, int(r.group(1)) - 1) if r.group(2) is None else (int(r.group(1)), int(r.group(2)))
                            vals = set()
                            for _, v in cs:
                                try:
                                    vals.add(int(v))
                                except ValueError:
                                    vals.add(None)
                            if vals >= set(range(lo, hi + 1)):
                                rule = ("rand-last-case", f"switch({sw[2]}) names every number")
                elif way == "false" and FOREVER.search(src.cline(bl)[0]):
                    rule = ("loop-forever", "the loop ends by break only")
                else:
                    fi = src.if_at(bl)
                    if fi is not None and (c := CHECKRE.match(fi[0])) is not None:
                        neg = c.group(1) == "!"
                        pre = "true" if neg else "false"
                        if way == pre:
                            rule = ("checkre", "checkre is always true on renewal")
                            span = fi[1] if neg else fi[2]
                            if span is not None and span[1] > span[0]:
                                dead.append((src.line_of(span[0]), src.line_of(span[1])))
            decided[(bl0, way)] = rule
        for (bl0, way), rule in decided.items():
            bl = src.resolve(bl0) if src else bl0
            if rule is None and any(a < bl <= b for a, b in dead):
                rule = ("checkre", "inside the pre-renewal block of checkre")
            text = src.line(bl).strip() if src else ""
            cond = text
            if rule is not None:
                cls = "unreachable:" + rule[0]
                why = rule[1]
            elif (npc["name"], bl0) in hand:
                cls, why = hand[(npc["name"], bl0)]["class"], hand[(npc["name"], bl0)]["reason"]
            else:
                why = ""
                if src is not None and re.search(r"\bcase\b", src.cline(bl)[0]) and (ca := src.case_at(bl)) is not None:
                    cond = ca[0][2]  # what the switch is on
                elif src is not None and (fi := src.if_at(bl)) is not None:
                    cond = fi[0]
                cls = next((k for k, p in KINDS if p.search(cond)), "other")
            rows.append({"npc": npc["name"], "map": npc.get("map"), "file": rel_of(npc["file"]), "line": bl0, "tests": bl, "way": way,
                         "class": cls, "why": why, "text": text[:160]})
    return rows, totals


def pct(a, b):
    return round(100.0 * a / b, 1) if b else 0.0


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work", required=True)
    ap.add_argument("--list", action="store_true", help="print every outcome not seen, by NPC")
    args = ap.parse_args()
    listed = json.load(open(LISTED, encoding="utf-8")) if os.path.exists(LISTED) else {}
    rows, totals = classify(args.work, listed)
    by = collections.Counter(r["class"] for r in rows)
    unreachable = sum(n for k, n in by.items() if k.startswith("unreachable:"))
    denom = 2 * totals["branches"]
    summary = {"outcomes": totals["outcomes"], "of": denom, "pct": pct(totals["outcomes"], denom),
               "unreachable": unreachable, "adjustedOf": denom - unreachable,
               "adjustedPct": pct(totals["outcomes"], denom - unreachable), "classes": dict(by.most_common())}
    json.dump({"summary": summary, "rows": rows}, open(os.path.join(args.work, "npc-gaps.json"), "w", encoding="utf-8"),
              ensure_ascii=False, indent=1)
    with open(os.path.join(args.work, "npc-gaps.md"), "w", encoding="utf-8") as f:
        f.write(f"# Branch outcomes not seen ({len(rows)})\n\n")
        f.write(f"Seen {totals['outcomes']}/{denom} ({summary['pct']}%); without the {unreachable} unreachable ones "
                f"{totals['outcomes']}/{denom - unreachable} ({summary['adjustedPct']}%).\n\n| class | outcomes |\n| --- | ---: |\n")
        for k, n in by.most_common():
            f.write(f"| {k} | {n} |\n")
        f.write("\n| NPC | map | file:line | way wanted | class | source |\n| --- | --- | --- | --- | --- | --- |\n")
        for r in sorted(rows, key=lambda r: (r["class"].startswith("unreachable"), r["npc"], r["line"])):
            text = r["text"].replace("|", "\\|")
            f.write(f"| {r['npc']} | {r['map']} | {r['file']}:{r['line']} | {r['way']} | {r['class']} | `{text}` |\n")
    print(json.dumps(summary, ensure_ascii=False))
    if args.list:
        per = collections.defaultdict(list)
        for r in rows:
            if not r["class"].startswith("unreachable"):
                per[r["npc"]].append(r)
        for name in sorted(per, key=lambda n: -len(per[n])):
            print(f"## {name} ({per[name][0]['map']}) {per[name][0]['file']} {len(per[name])}")
            for r in sorted(per[name], key=lambda r: r["line"]):
                print(f"  {r['line']} {r['way']:5} {r['class']:15} {r['text'][:110]}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
