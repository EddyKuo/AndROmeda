#!/usr/bin/env python3
"""PRD §9.4 V4: which bytecode of which NPC ran, for the NPCs of the six first-job towns (§3.2 #27: prontera, izlude,
geffen, payon, morocc, alberta).

ro_server is started from a copy of its build output (--config, Debug by default) with RO_SCRIPT_COVERAGE set: its
interpreter then records which source line of every script ran and which way every jump_zero (if / while / for) went
(RoServer.Scripting/Rathena/ScriptCoverage.cs). With --shards N (6 by default), N servers run side by side on
--port-base, --port-base + 10, ... each with its own database (--db, then --db_1, --db_2, ..., made again on every
run), one GM account and the server MCP with db_snapshot / db_restore. The targets go into one queue of batches
(--batch NPCs, the biggest first) that each server's crawler takes from when it is done with the last one, and the
servers' dumps are merged (a line ran when it ran on any of them).

The scripts placed on the six towns are read from the first dump (file and line of each script's header). For each
one, npc_seeds.py reads what the script tests (jobs, quest variables, items, skill and base levels, zeny) and turns it
into variants: GM commands run before the talk (@job, @set, @item, @allskill, @blvl, @zeny). Then the dialog crawler
(`ro_diff crawl`, tools/RoServer.Diff/Crawl.cs) crawls every NPC in every variant: it answers menus and number inputs
breadth first (--depth answers, --max-paths paths for the "base" variant, --variant-paths for the others), and puts
the database back with db_restore before every path. An NPC with an OnTouch area is walked into instead of clicked.
With --walks FILE (npc_walks/*.json) the servers then play scripted quest walkthroughs side by side (`ro_diff walk`,
tools/RoServer.Diff/Walk.cs; each walk file on one server, the files spread over them): several NPCs in order with the answers the scripts want, which the crawler cannot
chain. --no-crawl plays only the walks; --merge DIR adds the dumps of an earlier run, so a walk's gain over the crawl
is one more run (docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md). After that, the last dumps are read and reported:

  statements  source lines of the script that ran / that the script has (a line holding a label or only a brace
              does not count; a line with several statements counts once)
  branches    jump_zero outcomes seen / 2 per jump_zero (both ways)

per NPC and per town, plus the shared functions those NPCs call (F_Kafra and the like, by "function" scripts). Writes
npc-coverage.json and npc-coverage.md to --work. With --baseline the totals are compared with "npcCoverage" in
tools/gate/baseline.json (may not fall more than SLACK points: the crawl is not exactly repeatable, random dialog
lines and timers differ); --update-baseline stores them. The PRD's 80% target is reported, not enforced.

Test tooling for the states a GM command cannot make (not in rAthena, docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md):
--party N gives every server N more crawler characters (one account each) that the crawler makes a party with for the
variants that want one (a second snapshot, "crawl_party"); quests with full hunting counters or an expired time
limit go in through the server MCP's quest_progress; variants with an hour move the NPC wall clock (MCP clock);
--rand cycle (the default here) starts the servers with RO_SCRIPT_RAND=cycle, so every rand(...) call site returns
min, max, min + 1, ... in turn and both arms of a branch on it are reached (--rand off: rAthena's random numbers,
--rand seed:N: one seeded generator). --no-quests, --no-hours and --party 0 leave the rest out, to measure each gain.
A female crawler character (FEMALE_USER, GM group 99) plays the variants of scripts that test Sex (--no-female leaves
them out); every server also gets CROWD (13) characters of GM group 0 that a walk step's "crowd" logs in next to the
NPC (Walk.cs, for getareausers); an NPC with an OnTouch area is also clicked from outside the area in every variant (--no-click); an NPC
placed out of reach at 1,1 with a sprite is brought near with @npcmove (Shorty#fgtg01).

Left out (PRD V4): the same crawl on rAthena and the trace comparison (§9.2); NPCs placed by duplicate() (they run
the same script as the original, which is crawled); what db_restore cannot put back (the server's memory: $
variables, NPC variables, NPCs hidden or shown by a script, timers); states the GM commands cannot make (party,
guild, marriage, other players on the map, monsters killed by the character itself).

  python ro_server/tools/gate/npc_coverage.py [--work DIR] [--towns prontera,...] [--config Release] [--shards 6]
         [--depth 5] [--max-paths 16] [--variant-paths 6] [--max-variants 40] [--no-variants] [--no-restore]
         [--batch 4] [--only NAME,...] [--walks FILE] [--no-crawl] [--merge DIR,...] [--baseline] [--update-baseline]
         [--party 5] [--rand cycle|off|seed:N] [--no-quests] [--no-hours] [--max-conditions 24]
         (--update-baseline is ignored with --only, --no-crawl or --merge)

Exit: 0 passed (or no baseline check), 1 below the baseline or the crawl failed, 3 skipped.
"""
import argparse
import datetime
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
sys.path.insert(0, HERE)
import diff_run as dr  # noqa: E402
import npc_seeds  # noqa: E402

DB = "ro_npccov"
USER, PASSWORD, CHAR = "npccov", "tester", "npccov_gm"
FEMALE_USER, FEMALE_CHAR = "npccovf", "npccovf_gm"
# sprites the client is not shown (clif_spawn sends no unit): @npcmove would not make them clickable
UNSEEN_SPRITES = {"-1", "HIDDEN_NPC", "HIDDEN_WARP_NPC", "FAKE_NPC", "111", "139", "844", "CLEAR_NPC", "WARPNPC", "45"}
TOWNS = ["prontera", "izlude", "geffen", "payon", "morocc", "alberta"]
BASELINE = os.path.join(HERE, "baseline.json")
SLACK = 2.0  # percentage points
HEADER = re.compile(r"^([a-z0-9_@]+),(\d+),(\d+)(?:,\d+)?\t(?:script|trader)\t([^\t]+)\t([^,\t{]*)(?:,(\d+),(\d+))?")
FUNCTION = re.compile(r"^function\tscript\t([^\t]+)\t")
TOUCH_LABEL = re.compile(r"^\s*OnTouch_?:", re.M)


def psql(query, database="ro"):
    fx = dr.RoServerFixture()
    return fx.psql(query, database)


SNAPSHOTS = ("crawl_base", "crawl_var", "crawl_party")


def recreate(db):
    for name in (db, *(f"{db}_snap_{n}" for n in SNAPSHOTS)):
        psql(f"select pg_terminate_backend(pid) from pg_stat_activity where datname='{name}'")
        psql(f"drop database if exists {name}")
    psql(f"create database {db}")


def drop_snapshots(db):
    for name in (f"{db}_snap_{n}" for n in SNAPSHOTS):
        psql(f"drop database if exists {name} with (force)")


def source(path):
    """The NPC file of a ScriptCode.File: as given, or under the server root or upstream/rathena (npc_seeds.RATHENA)."""
    for p in (path, os.path.join(dr.SERVER, path), os.path.join(npc_seeds.RATHENA, path), os.path.join(dr.ROOT, path)):
        if os.path.isfile(p):
            return p
    return None


def report_path(path):
    """A file as the reports name it: upstream/rathena/... even when read through the ro_server/rathena junction."""
    p = os.path.abspath(path)
    base = os.path.abspath(npc_seeds.RATHENA)
    if p.lower().startswith(base.lower() + os.sep):
        return "upstream/rathena/" + os.path.relpath(p, base).replace("\\", "/")
    return os.path.relpath(p, dr.ROOT).replace("\\", "/")


_lines = {}


def file_lines(path):
    p = source(path)
    if p is None:
        return None
    if p not in _lines:
        with open(p, encoding="latin-1") as f:
            _lines[p] = f.read().splitlines()
    return _lines[p]


def header(path, line):
    """(kind, map, x, y, name, span, sprite) of the script whose code starts at file:line (the header may be a line or two
    up); span is (xs, ys) of an OnTouch area or None."""
    text = file_lines(path)
    if text is None:
        return None
    for back in range(0, 3):
        i = line - 1 - back
        if 0 <= i < len(text):
            m = HEADER.match(text[i])
            if m:
                span = (int(m.group(6)), int(m.group(7))) if m.group(6) else None
                return ("npc", m.group(1), int(m.group(2)), int(m.group(3)), m.group(4), span, m.group(5).strip())
            m = FUNCTION.match(text[i])
            if m:
                return ("function", None, 0, 0, m.group(1), None, "")
    return None


def wait_dump(path, seconds, since=0.0):
    end = time.time() + seconds
    while time.time() < end:
        if os.path.exists(path) and os.path.getmtime(path) > since:
            try:
                return json.load(open(path, encoding="utf-8"))
            except ValueError:
                pass
        time.sleep(1)
    return None


def merge(dumps):
    """One dump out of several: a line ran, a branch way was taken, when it was on any server."""
    dumps = [d for d in dumps if d]
    if not dumps:
        return None
    out = {}
    for d in dumps:
        for s in d["scripts"]:
            key = (s["file"], s["line"])
            if key not in out:
                out[key] = dict(s, ran=list(s["ran"]), taken=list(s["taken"]))
                continue
            o = out[key]
            o["ran"] = sorted(set(o["ran"]) | set(s["ran"]))
            o["taken"] = [a | b for a, b in zip(o["taken"], s["taken"])]
    return {"scripts": list(out.values())}


def pct(a, b):
    return round(100.0 * a / b, 1) if b else 0.0


def measure(dump, towns, crawl):
    npcs, functions = [], []
    for s in dump["scripts"]:
        h = header(s["file"], s["line"])
        if h is None:
            continue
        kind, m, x, y, name = h[:5]
        taken = s["taken"]
        ran = set(s["ran"])
        row = {"name": name, "file": report_path(source(s["file"]) or s["file"]),
               "line": s["line"], "lines": s["lines"], "ran": len(s["ran"]), "branches": s["branches"],
               "outcomes": sum((t & 1) + ((t >> 1) & 1) for t in taken),
               "unrunAll": [ln for ln in s["allLines"] if ln not in ran],
               "unrun": [ln for ln in s["allLines"] if ln not in ran][:12],
               "untaken": [{"line": bl, "seen": ("jumped" if t == 1 else "went on" if t == 2 else "neither")}
                           for bl, t in zip(s["branchLines"], taken) if t != 3][:8]}
        if kind == "npc" and m in towns:
            row.update({"map": m, "x": x, "y": y, "crawl": crawl.get((m, x, y))})
            npcs.append(row)
        elif kind == "function" and s["ran"]:
            functions.append(row)
    return npcs, functions


def totals(rows):
    lines, ran = sum(r["lines"] for r in rows), sum(r["ran"] for r in rows)
    br, out = sum(r["branches"] for r in rows), sum(r["outcomes"] for r in rows)
    return {"scripts": len(rows), "lines": lines, "ran": ran, "statementPct": pct(ran, lines),
            "branches": br, "outcomes": out, "branchPct": pct(out, 2 * br)}


def stage(work, config):
    """Copies ro_server and ro_diff of the build configuration into the run folder (a rebuild meanwhile does not
    hit locked files)."""
    out = {}
    for project, exe in (("RoServer.Diff", "ro_diff"), ("RoServer.Host", "ro_server")):
        src = os.path.join(dr.BIN, project, config, "net10.0")
        if not os.path.exists(os.path.join(src, exe + dr.EXE)):
            return None, f"{project} is not built ({src})"
        dst = os.path.join(work, "bin", project)
        shutil.copytree(src, dst, dirs_exist_ok=True)
        out[exe] = os.path.join(dst, exe + dr.EXE)
    return out, None


class Server:
    """One ro_server with its own ports, database, MCP info file and coverage dump."""

    def __init__(self, exe, work, index, port_base, restore, db=DB, party=0, rand=None, female=True):
        self.exe, self.index, self.party, self.rand, self.female = exe, index, party, rand, female
        self.work = os.path.join(work, f"shard{index}")
        os.makedirs(self.work, exist_ok=True)
        self.db = db if index == 0 else f"{db}_{index}"
        self.ports = {"login": port_base + 10 * index, "char": port_base + 10 * index + 1, "map": port_base + 10 * index + 2}
        self.config = os.path.join(self.work, "ro_server.json")
        self.mcp_info = os.path.join(self.work, "ro_server_mcp.json")
        self.dump = os.path.join(self.work, "script-coverage.json")
        self.log = os.path.join(self.work, "ro_server.log")
        conn = re.sub(r"Database=[^;]*", f"Database={self.db}", dr.test_database())
        cfg = {"LoginPort": self.ports["login"], "CharPort": self.ports["char"], "MapPort": self.ports["map"],
               "Database": conn, "AutosaveSeconds": 60, "McpInfoFile": self.mcp_info}
        if restore:
            cfg.update({"McpEnabled": True, "McpDbTools": True})
        with open(self.config, "w", encoding="utf-8") as f:
            json.dump(cfg, f)
        self.proc = self.out = None

    def tool(self, *args):
        done = subprocess.run([self.exe, "--config", self.config, *args], cwd=dr.SERVER, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=300)
        if done.returncode != 0:
            raise RuntimeError(f"ro_server {' '.join(args)}: exit {done.returncode}: {(done.stdout + done.stderr).strip()[-400:]}")

    def prepare(self):
        recreate(self.db)
        self.tool("--migrate")
        self.tool("--add-account", USER, PASSWORD, "M", "99")
        self.tool("--add-char", USER, CHAR, "prontera", "156", "191")
        psql(f"update \"char\" set base_level=99, job_level=50, zeny=10000000 where name='{CHAR}'", self.db)
        for u in party_users(self.party):  # the crawler's party members (Crawl.cs "crawl_party"), one account each
            self.tool("--add-account", u, PASSWORD, "M", "0")
            self.tool("--add-char", u, f"{u}_c", "prontera", "150", "185")
            psql(f"update \"char\" set base_level=99, job_level=50 where name='{u}_c'", self.db)
        for u in crowd_users(CROWD):  # a walk step's "crowd" (Walk.cs): players next to the NPC for getareausers
            self.tool("--add-account", u, PASSWORD, "M", "0")
            self.tool("--add-char", u, f"{u}_c", "prontera", "150", "185")
        if self.female:  # Crawl.Variant.Female, a walk's "female": the Dancer's quests and the like test Sex
            self.tool("--add-account", FEMALE_USER, PASSWORD, "F", "99")
            self.tool("--add-char", FEMALE_USER, FEMALE_CHAR, "prontera", "156", "191")
            psql(f"update \"char\" set base_level=99, job_level=50, zeny=10000000 where name='{FEMALE_CHAR}'", self.db)

    def start(self):
        env = dict(os.environ, RO_SCRIPT_COVERAGE=self.dump)
        env.pop("RO_SCRIPT_RAND", None)
        if self.rand and self.rand != "off":
            env["RO_SCRIPT_RAND"] = self.rand  # test tooling: RoServer.Scripting/Rathena/ScriptRand.cs
        self.started = time.time()
        self.out = open(self.log, "w", encoding="utf-8")
        self.proc = subprocess.Popen([self.exe, "--config", self.config], cwd=dr.SERVER, stdout=self.out,
                                     stderr=subprocess.STDOUT, env=env)

    def wait_up(self):
        if not dr.wait_port(self.ports["map"], 300, self.proc):
            raise RuntimeError(f"ro_server did not open port {self.ports['map']} (exit {self.proc.poll()}); see {self.log}")

    def stop(self):
        if self.proc and self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(20)
            except subprocess.TimeoutExpired:
                self.proc.kill()
        if self.out:
            self.out.close()


WALK_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "npc_walks")


def walk_files(spec):
    out = []
    for part in spec.split(","):
        part = part.strip()
        if os.path.isdir(part):
            out += sorted(glob.glob(os.path.join(part, "*.json")))
        elif part:
            out.append(part)
    return out


def strip_comments(text):
    """JSON text without // and /* */ comments outside strings."""
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if c == '"':
            j = i + 1
            while j < n and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
            out.append(text[i:j + 1])
            i = j + 1
        elif text.startswith("//", i):
            j = text.find("\n", i)
            i = n if j < 0 else j
        elif text.startswith("/*", i):
            j = text.find("*/", i + 2)
            i = n if j < 0 else j + 2
        else:
            out.append(c)
            i += 1
    return "".join(out)


def load_walks(spec):
    """(file, walk) of every walk in the --walks files (// and /* */ comments allowed, as ro_diff walk reads them)."""
    def read(path):
        return json.loads(strip_comments(open(path, encoding="utf-8").read()))["walks"]

    out = [(path, w) for path in walk_files(spec) for w in read(path)]
    if any("use" in st for _, w in out for st in w["steps"]):
        known = {w["name"]: w for path in sorted(glob.glob(os.path.join(WALK_DIR, "*.json"))) for w in read(path)}
        known.update((w["name"], w) for _, w in out)
        for _, w in out:
            w["steps"] = expand_steps(w, known)
    return out


def expand_steps(walk, known):
    """The walk's steps with every {"use": name} replaced by the steps of that walk, so a quest is written once and a
    longer walk (job_paths.json) only strings the quests together. "from"/"to" take a slice of the steps (0-based, "to"
    exclusive), "skip" drops single ones, "patch" ({"<index>": {field: value}}) changes some. The used walk's "start" commands run first,
    without its "@job": a longer walk reaches the job by the quests."""
    out = []
    for st in walk["steps"]:
        if "use" not in st:
            out.append(st)
            continue
        src = known.get(st["use"])
        if src is None:
            raise SystemExit(f"walk {walk['name']}: no walk {st['use']!r} to use")
        if any("use" in s for s in src["steps"]):
            raise SystemExit(f"walk {walk['name']}: {st['use']!r} itself uses another walk")
        start = [c for c in src.get("start") or [] if not c.startswith("@job ")]
        if start and st.get("start", True):
            out.append({"commands": start})
        skip = set(st.get("skip", []))
        for i, s in list(enumerate(src["steps"]))[st.get("from", 0):st.get("to")]:
            if i not in skip:
                out.append({**s, **st.get("patch", {}).get(str(i), {})})
    return out


def party_users(n):
    return [f"npccovp{i}" for i in range(1, n + 1)]


CROWD = 13  # a walk step's "crowd": Lospii wants 14 players within 8 cells (npc/quests/partyrelay.txt:2467-2479)


def crowd_users(n):
    return [f"npccovc{i}" for i in range(1, n + 1)]


def plan_targets(first, towns, args):
    """Targets (map, x, y, name, variants, flags, move) from the first dump, with the variants npc_seeds reads out:
    flags "touch" (and "area=XS,YS" for the click-from-outside variants), move the unique name of an NPC at 1,1 that
    @npcmove brings near."""
    funcs = {}
    for s in first["scripts"]:
        h = header(s["file"], s["line"])
        if h and h[0] == "function":
            funcs[h[4].lower()] = (s["file"], s["line"])
    analysed = {}

    def function_bodies(calls, depth=1):
        out = []
        for name in calls:
            where = funcs.get(name.lower())
            if not where:
                continue
            raw, clean = npc_seeds.body(file_lines(where[0]), where[1])
            out.append((clean, raw))
        return out

    targets = {}
    for s in first["scripts"]:
        h = header(s["file"], s["line"])
        if not (h and h[0] == "npc" and h[1] in towns):
            continue
        _, m, x, y, name, span, sprite = h
        key = (m, x, y)
        raw, clean = npc_seeds.body(file_lines(s["file"]), s["line"])
        touch = bool(span) and bool(TOUCH_LABEL.search(raw))
        flags = "touch" if touch else ""
        if touch and not args.no_click:
            flags += f" area={span[0]},{span[1]}"
        # the unique name: after "::" when the header has one (npc_parsename)
        move = name.split("::")[-1] if x <= 1 and y <= 1 and sprite not in UNSEEN_SPRITES else ""
        if args.no_variants:
            var = [{"name": "base", "commands": [], "paths": args.max_paths}]
        else:
            a = npc_seeds.analyse(raw, clean)
            a = npc_seeds.analyse(raw, clean, function_bodies(a["calls"]))
            analysed[f"{m},{x},{y} {name}"] = {k: v for k, v in a.items() if k != "weight"}
            var = npc_seeds.variants(a, args.max_variants, base_paths=args.max_paths, paths=args.variant_paths,
                                     max_conditions=args.max_conditions, quests=not args.no_quests,
                                     party=args.party > 0, hours=not args.no_hours, female=not args.no_female,
                                     equip=not args.no_equip, highlevel=not args.no_highlevel)
        if args.no_server_vars:
            var = [dict(v, commands=[c for c in v["commands"] if not (c.startswith("@set $") and not c.startswith("@set $@"))])
                   for v in var if not v["name"].startswith("$")]
        texts = a.get("texts") if not args.no_variants else None
        if texts:
            var = [dict(v, texts=texts) for v in var]
        # the unique name: @shownpc for an NPC a script disabled at start (Crawl.Target.Unique)
        targets[key] = (m, x, y, name.split("::")[0].split("#")[0], var, flags, move, name.split("::")[-1])
    return sorted(targets.values()), analysed


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--towns", default=",".join(TOWNS))
    ap.add_argument("--config", default="Debug", help="build configuration to stage (build/ro_server/bin/<project>/<config>)")
    ap.add_argument("--shards", type=int, default=6)
    ap.add_argument("--depth", type=int, default=5)
    ap.add_argument("--max-paths", type=int, default=16)
    ap.add_argument("--variant-paths", type=int, default=6)
    ap.add_argument("--max-variants", type=int, default=40)
    ap.add_argument("--no-variants", action="store_true")
    ap.add_argument("--no-restore", action="store_true")
    ap.add_argument("--only", help="comma-separated NPC names (a test run)")
    ap.add_argument("--batch", type=int, default=4, help="NPCs a crawler takes from the shared queue at a time")
    ap.add_argument("--walks", help="files of scripted quest walkthroughs (npc_walks/*.json, comma-separated, or a folder for "
                    "all of them) played on the first server after the crawl")
    ap.add_argument("--split-walks", action="store_true", help="share the walks out one by one instead of file by file "
                    "(only for files whose walks do not count on the walk before them, as job_paths.json)")
    ap.add_argument("--no-crawl", action="store_true", help="play only --walks; the report lists only the NPCs the walks talk to")
    ap.add_argument("--merge", help="comma-separated work dirs of earlier runs whose dumps are merged into this report "
                    "(the gain of --walks over a full crawl: --no-crawl --walks F --merge FULL_RUN_DIR)")
    ap.add_argument("--seconds", type=int, default=14400, help="crawl time limit")
    ap.add_argument("--port-base", type=int, default=7995)
    ap.add_argument("--db", default=DB, help="database name of the first server (the others get _1, _2, ...)")
    ap.add_argument("--party", type=int, default=5, help="crawler characters that join the crawler's party (0: no party variants)")
    ap.add_argument("--rand", default="cycle", help="RO_SCRIPT_RAND for the servers: cycle, seed:N or off")
    ap.add_argument("--no-quests", action="store_true", help="no quest log variants")
    ap.add_argument("--no-hours", action="store_true", help="no variants that move the NPC clock")
    ap.add_argument("--max-conditions", type=int, default=24, help="variants made of one if-condition's facts, per NPC")
    ap.add_argument("--no-female", action="store_true", help="no variants played by the female crawler character")
    ap.add_argument("--no-click", action="store_true", help="no click-from-outside variants for NPCs with an OnTouch area")
    ap.add_argument("--no-equip", action="store_true", help="no variants that wear the items a script tests (isequipped)")
    ap.add_argument("--no-highlevel", action="store_true", help="no variants above base level 99 (a 4th job)")
    ap.add_argument("--no-server-vars", action="store_true", help="no variants that set server variables ($name)")
    ap.add_argument("--no-vars", action="store_true",
                    help="do not put the NPC (.name) and $@ variables back with the database between paths (vars_restore)")
    ap.add_argument("--baseline", action="store_true")
    ap.add_argument("--update-baseline", action="store_true")
    args = ap.parse_args()
    towns = args.towns.split(",")
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = os.path.abspath(args.work or os.path.join(base, "npc-coverage", datetime.datetime.now().strftime("%Y%m%d-%H%M%S")))  # the server starts in another folder
    os.makedirs(work, exist_ok=True)
    if not dr.port_open(5440):
        print("SKIP ro_server's PostgreSQL is not running")
        return dr.SKIP
    for i in range(args.shards):
        for p in range(3):
            if dr.port_open(args.port_base + 10 * i + p):
                print(f"SKIP port {args.port_base + 10 * i + p} is already in use")
                return dr.SKIP
    bins, why = stage(work, args.config)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    servers = [Server(bins["ro_server"], work, i, args.port_base, not args.no_restore, args.db, args.party, args.rand)
               for i in range(args.shards)]
    for s in servers:
        s.prepare()
    crawl, stops, dumps = {}, [], []
    try:
        for s in servers:
            s.start()
        for s in servers:
            s.wait_up()
        first = wait_dump(servers[0].dump, 180, servers[0].started)
        if first is None:
            print("FAIL the server wrote no coverage dump (RO_SCRIPT_COVERAGE)")
            return 1
        targets, analysed = plan_targets(first, towns, args)
        if args.no_crawl:
            targets = []
        if args.only:
            names = set(args.only.split(","))
            targets = [t for t in targets if t[3] in names]
        with open(os.path.join(work, "seeds.json"), "w", encoding="utf-8") as f:
            json.dump(analysed, f, indent=1, ensure_ascii=False)
        # a shared queue of small batches, the biggest NPCs first: each server's crawler takes the next batch when it
        # is done with its own (how long an NPC takes is known only after it ran)
        cost = lambda t: sum(v.get("paths", args.variant_paths) for v in t[4])  # noqa: E731
        ordered = sorted(targets, key=cost, reverse=True)
        batches = [ordered[i:i + args.batch] for i in range(0, len(ordered), args.batch)]
        lock = threading.Lock()
        print(f"crawling {len(targets)} NPCs on {len(servers)} servers in {len(batches)} batches; paths at most "
              f"{sum(map(cost, targets))}", flush=True)
        deadline = time.time() + args.seconds

        def worker(s):
            out = open(os.path.join(s.work, "crawl.jsonl"), "w", encoding="utf-8")
            err = open(os.path.join(s.work, "crawl.err"), "w", encoding="utf-8")  # timings
            n = 0
            while time.time() < deadline:
                with lock:
                    if not batches:
                        break
                    batch = batches.pop(0)
                tf = os.path.join(s.work, f"targets{n}.tsv")
                n += 1
                with open(tf, "w", encoding="utf-8") as f:
                    for m, x, y, name, var, flags, move, unique in batch:
                        f.write(f"{m}\t{x}\t{y}\t{name}\t{json.dumps(var, ensure_ascii=False)}\t{flags}\t{move}\t{unique}\n")
                cmd = [bins["ro_diff"], "crawl", "--port", str(s.ports["login"]), "--user", USER, "--password", PASSWORD,
                       "--targets", tf, "--depth", str(args.depth), "--max-paths", str(args.max_paths),
                       "--seconds", str(max(60, int(deadline - time.time())))]
                if not args.no_restore:
                    cmd += ["--mcp-info", s.mcp_info]
                    if not args.no_vars:
                        cmd += ["--vars"]
                if args.party > 0:
                    cmd += ["--party-users", ",".join(party_users(args.party))]
                cmd += ["--female-user", FEMALE_USER]
                p = subprocess.Popen(cmd, cwd=dr.ROOT, stdout=out, stderr=err)
                try:
                    p.wait(args.seconds + 600)
                except subprocess.TimeoutExpired:
                    p.kill()
                out.flush()
            out.close()
            err.close()

        threads = [threading.Thread(target=worker, args=(s,)) for s in servers]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        procs = [(None, None, s) for s in servers]
        for _, _, s in procs:
            for line in open(os.path.join(s.work, "crawl.jsonl"), encoding="utf-8", errors="replace"):
                try:
                    r = json.loads(line)
                except ValueError:
                    continue
                if "stop" in r:
                    stops.append(f"shard{s.index}: {r['stop']}")
                elif "npc" in r:
                    crawl[(r["map"], r["x"], r["y"])] = {k: r.get(k) for k in ("variants", "skipped", "paths", "menus", "inputs", "warps", "errors")}
        with open(os.path.join(work, "crawl.jsonl"), "w", encoding="utf-8") as f:
            for (m, x, y), r in sorted(crawl.items()):
                f.write(json.dumps({"map": m, "x": x, "y": y, **r}, ensure_ascii=False) + "\n")
        if args.walks:
            # the walk files split over the servers (the biggest first, each file on one server, in its own order:
            # a file's walks may count on the rand(...) turns of the ones before them) and played side by side
            files = {}
            for path, w in load_walks(args.walks):
                files.setdefault(path, []).append(w)
            load = {s.index: 0 for s in servers}
            plan = {s.index: [] for s in servers}
            if args.split_walks:
                files = {(path, i): [w] for path, ws in files.items() for i, w in enumerate(ws)}
            for path, ws in sorted(files.items(), key=lambda kv: -sum(len(w["steps"]) for w in kv[1])):
                to = min(load, key=lambda i: (load[i], i))
                plan[to] += ws
                load[to] += sum(len(w["steps"]) for w in ws)

            def play(s):
                if not plan[s.index]:
                    return
                combined = os.path.join(s.work, "walks.json")
                with open(combined, "w", encoding="utf-8") as f:
                    json.dump({"walks": plan[s.index]}, f, ensure_ascii=False, indent=1)
                cmd = [bins["ro_diff"], "walk", "--port", str(s.ports["login"]), "--user", USER, "--password", PASSWORD,
                       "--walks", combined, "--seconds", str(args.seconds)]
                if not args.no_restore:
                    cmd += ["--mcp-info", s.mcp_info]
                    if not args.no_vars:
                        cmd += ["--vars"]
                if args.split_walks:
                    cmd += ["--fresh-rand"]
                if args.party > 0:
                    cmd += ["--party-users", ",".join(party_users(args.party))]
                cmd += ["--female-user", FEMALE_USER, "--crowd-users", ",".join(crowd_users(CROWD))]
                with open(os.path.join(s.work, "walks.jsonl"), "w", encoding="utf-8") as out, \
                        open(os.path.join(s.work, "walk.err"), "w", encoding="utf-8") as err:
                    subprocess.run(cmd, cwd=dr.ROOT, stdout=out, stderr=err, timeout=args.seconds + 600)

            threads = [threading.Thread(target=play, args=(s,)) for s in servers]
            for t in threads:
                t.start()
            for t in threads:
                t.join()
            with open(os.path.join(work, "walks.json"), "w", encoding="utf-8") as f:
                json.dump({"walks": [w for _, w in load_walks(args.walks)]}, f, ensure_ascii=False, indent=1)
            with open(os.path.join(work, "walks.jsonl"), "w", encoding="utf-8") as out:
                for s in servers:
                    part = os.path.join(s.work, "walks.jsonl")
                    if os.path.exists(part):
                        for line in open(part, encoding="utf-8", errors="replace"):
                            out.write(line)
                            print(f"walk: {line.strip()}", flush=True)
        for s in servers:
            dumps.append(wait_dump(s.dump, 90, time.time()))  # the next 30 s flush after the crawl
    finally:
        for s in servers:
            s.stop()
        if not args.no_restore:
            for s in servers:
                try:
                    drop_snapshots(s.db)
                except Exception as e:  # noqa: BLE001 - best effort
                    print(f"note: snapshots of {s.db} not dropped: {e}")
    for d in (args.merge or "").split(","):
        if d:
            dumps += [json.load(open(f, encoding="utf-8")) for f in glob.glob(os.path.join(d, "shard*", "script-coverage.json"))]
    dump = merge(dumps)
    stop = "; ".join(stops) or None
    if dump is None:
        print("FAIL no coverage dump after the crawl")
        return 1
    with open(os.path.join(work, "script-coverage.json"), "w", encoding="utf-8") as f:
        json.dump(dump, f)
    npcs, functions = measure(dump, towns, crawl)
    shown = set(args.only.split(",")) if args.only else set()
    if args.no_crawl and args.walks and not shown:
        shown = {st["npc"].split("#")[0] for _, w in load_walks(args.walks) for st in w["steps"] if st.get("npc")}
    if shown:
        npcs = [r for r in npcs if r["name"].split("::")[0].split("#")[0] in shown]
    by_town = {t: totals([r for r in npcs if r["map"] == t]) for t in towns}
    total = totals(npcs)
    summary = {"at": datetime.datetime.now().isoformat(timespec="seconds"), "towns": by_town, "total": total,
               "functions": totals(functions), "targets": len(crawl), "crawlStop": stop,
               "depth": args.depth, "maxPaths": args.max_paths, "variantPaths": args.variant_paths,
               "maxVariants": 0 if args.no_variants else args.max_variants, "restore": not args.no_restore,
               "party": args.party, "rand": args.rand, "quests": not args.no_quests, "hours": not args.no_hours,
               "maxConditions": args.max_conditions,
               "shards": args.shards, "config": args.config,
               "variants": sum((c or {}).get("variants") or 0 for c in crawl.values()),
               "paths": sum((c or {}).get("paths") or 0 for c in crawl.values())}
    with open(os.path.join(work, "npc-coverage.json"), "w", encoding="utf-8") as f:
        json.dump({"summary": summary, "npcs": npcs, "functions": functions}, f, indent=1, ensure_ascii=False)
    md = [f"# NPC script coverage, PRD §9.4 V4 ({datetime.date.today().isoformat()})", "",
          f"Crawl depth {args.depth}; at most {args.max_paths} paths for the base variant and {args.variant_paths} for each"
          f" other (up to {0 if args.no_variants else args.max_variants} variants an NPC); db_restore before every path:"
          f" {'no' if args.no_restore else 'yes'}; {len(crawl)} NPCs crawled, {summary['variants']} variants,"
          f" {summary['paths']} paths"
          + (f", crawl stopped: {stop}" if stop else "") + ".", "",
          "| town | scripts | statements ran | branches seen |", "| --- | ---: | ---: | ---: |"]
    for t, s in by_town.items():
        md.append(f"| {t} | {s['scripts']} | {s['ran']}/{s['lines']} ({s['statementPct']}%) | "
                  f"{s['outcomes']}/{2 * s['branches']} ({s['branchPct']}%) |")
    md.append(f"| all | {total['scripts']} | {total['ran']}/{total['lines']} ({total['statementPct']}%) | "
              f"{total['outcomes']}/{2 * total['branches']} ({total['branchPct']}%) |")
    ft = summary["functions"]
    md += ["", f"Functions those NPCs reached: {ft['scripts']}, statements {ft['statementPct']}%, branches {ft['branchPct']}%.",
           "", "## Per NPC (least covered first)", "", "| NPC | map | file:line | statements | branches | crawl | lines not run (first) |",
           "| --- | --- | --- | ---: | ---: | --- | --- |"]
    for r in sorted(npcs, key=lambda r: (pct(r["ran"], r["lines"]), r["map"], r["name"])):
        c = r.get("crawl") or {}
        note = (f"{c.get('variants') or 0} variants, {c.get('paths') or 0} paths, {c.get('menus') or 0} menus"
                + (f"; {c['errors'][0]}" if c.get("errors") else ""))
        md.append(f"| {r['name']} | {r['map']} | {r['file']}:{r['line']} | {r['ran']}/{r['lines']} | "
                  f"{r['outcomes']}/{2 * r['branches']} | {note} | {', '.join(map(str, r['unrun'][:6]))} |")
    with open(os.path.join(work, "npc-coverage.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md) + "\n")

    line = (f"statements {total['statementPct']}%, branches {total['branchPct']}% over {total['scripts']} town NPC "
            f"scripts ({len(crawl)} crawled); see {os.path.join(work, 'npc-coverage.md')}")
    baseline = json.load(open(BASELINE, encoding="utf-8"))
    now = {"statementPct": total["statementPct"], "branchPct": total["branchPct"], "scripts": total["scripts"]}
    if args.update_baseline and not args.only and not args.no_crawl and not args.merge:
        baseline["npcCoverage"] = {"recorded": datetime.date.today().isoformat(), **now}
        with open(BASELINE, "w", encoding="utf-8", newline="\n") as f:
            json.dump(baseline, f, indent=2, ensure_ascii=False)
            f.write("\n")
        print("baseline npcCoverage updated")
    old = baseline.get("npcCoverage")
    if args.baseline and old:
        low = [k for k in ("statementPct", "branchPct") if now[k] < old[k] - SLACK]
        if low:
            print(f"FAIL {line}; below the baseline: {', '.join(f'{k} {now[k]} < {old[k]}' for k in low)}")
            return 1
    print("PASS " + line)
    return 0


if __name__ == "__main__":
    sys.exit(main())
