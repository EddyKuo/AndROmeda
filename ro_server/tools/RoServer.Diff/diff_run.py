#!/usr/bin/env python3
"""Cross-server diff tests, L1 (docs/2-dev/22-server/227-csharp-server-prd.md §9.2, gate G5).

For each scenario and each server (docker rAthena, ro_server):
  1. put the test character into the same state in that server's database (fixture),
  2. start the recording proxy (ro_proxy) in front of the server,
  3. play the scenario with the headless client (ro_diff play) through the proxy,
  4. stop the proxy; the trace is in the proxy's JSONL format.
Then both traces are normalised with protocol/diff_rules.yaml and compared at L1
(client packets the same sequence; per batch, server packet names as a multiset).
L2 field differences are listed for information.

  python ro_server/tools/RoServer.Diff/diff_run.py [--scenarios enter,walk] [--work DIR]
  python ro_server/tools/RoServer.Diff/diff_run.py --compare-only DIR     # re-run the comparison on saved traces

rAthena side: account tester4 / tester (character Tester4, char_id 150003), the
documented test account (docs/4-status/42-coverage/421-client-coverage.md §6.2). Its rows are saved
with tools/mcp/scenarios/test_backend.py before the run and written back after
it, and login.group_id is put back as well.
ro_server side: a separate database ro_diff in ro_server's PostgreSQL
(ro_server/docker/compose.yml), account tester4 made on first use; ro_server is
started from a copy of its build output on ports 7950-7952 and stopped at the end.

Exit: 0 no unacceptable L1 difference, 1 differences or a scenario that did not
finish, 3 skipped (rAthena not running, or nothing built).
"""
import argparse
import collections
import datetime
import difflib
import json
import os
import re
import shutil
import socket
import subprocess
import sys
import time

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
SERVER = os.path.dirname(os.path.dirname(HERE))          # ro_server/
ROOT = os.path.dirname(SERVER)                           # repo root
BIN = os.path.join(ROOT, "build", "ro_server", "bin")
RULES = os.path.join(ROOT, "protocol", "diff_rules.yaml")
SERVER_CWD = SERVER   # ro_server finds its root (RoServer.slnx) from here; conformance.py points it at a scratch root
sys.path.insert(0, os.path.join(ROOT, "tools", "mcp", "scenarios"))
import test_backend  # noqa: E402  (rathena snapshot / put back)

EXE = ".exe" if os.name == "nt" else ""
SKIP = 3

RATHENA = {"name": "rathena", "login": 6900, "char": 6121, "map": 5121, "proxy": 7300}
RO_SERVER = {"name": "ro_server", "login": 7950, "char": 7951, "map": 7952, "proxy": 7310}

USER, PASSWORD, CHAR = "tester4", "tester", "Tester4"
RATHENA_CID, RATHENA_AID = 150003, 2000003
# Another approved test account can stand in for tester4 (its rows are saved and written back the same way):
# RO_DIFF_ACCOUNT=user,password,char,char_id,account_id,sex   e.g. skilltest1,tester,SkillTest1,150008,2000005,M
if os.environ.get("RO_DIFF_ACCOUNT"):
    _a = os.environ["RO_DIFF_ACCOUNT"].split(",")
    USER, PASSWORD, CHAR = _a[0], _a[1], _a[2]
    RATHENA_CID, RATHENA_AID = int(_a[3]), int(_a[4])
CONFIG = os.environ.get("RO_DIFF_CONFIG", "Debug")  # build configuration to stage (build/ro_server/bin/<project>/<config>)

# Where each scenario starts. Prontera 160,191 is Tester4's own spot (server/sql/03-test-account.sql);
# the Ash-Vacuum Warper stands at 161,192. prt_in 126,72 is in front of the Tool Dealer (126,76).
# prt_fild08 214,219 is an open field cell south of Prontera (monsters may be spawned there, not in town).
SCENARIOS = {
    "enter": ("prontera", 160, 191, 0),
    "walk": ("prontera", 160, 191, 0),
    "chat": ("prontera", 160, 191, 0),
    "npc_dialog": ("prontera", 160, 191, 0),
    "shop": ("prt_in", 126, 72, 0),
    "attack_poring": ("prt_fild08", 214, 219, 99),  # GM group for @monster
}

# The character every scenario starts with, on both servers: a novice with a Knife and a Cotton Shirt
# equipped (as ro_server --add-char and 03-test-account.sql's novices), 1000 zeny, nothing else.
CHAR_STATE = {
    "class": 0, "base_level": 1, "job_level": 1, "base_exp": 0, "job_exp": 0, "zeny": 1000,
    "str": 5, "agi": 5, "vit": 5, "int": 5, "dex": 5, "luk": 5,
    "max_hp": 40, "hp": 40, "max_sp": 11, "sp": 11, "status_point": 48, "skill_point": 0,
    "option": 0, "karma": 0, "manner": 0, "party_id": 0, "guild_id": 0, "pet_id": 0, "homun_id": 0, "elemental_id": 0,
    "hair": 1, "hair_color": 0, "clothes_color": 0, "body": 0, "weapon": 1, "shield": 0,
    "head_top": 0, "head_mid": 0, "head_bottom": 0, "robe": 0,
    "save_map": "prontera", "save_x": 156, "save_y": 191, "sex": "F",
    "body_direction": 4,
    # trait stats: tester4 has none, but a 4th-job test account keeps its trait points after the reset to novice
    "trait_point": 0, "pow": 0, "sta": 0, "wis": 0, "spl": 0, "con": 0, "crt": 0, "ap": 0, "max_ap": 0,
}
SEX = "F"  # tester4 is female on rathena (login.sex); the ro_server account is made the same
if os.environ.get("RO_DIFF_ACCOUNT"):
    SEX = os.environ["RO_DIFF_ACCOUNT"].split(",")[5]
    CHAR_STATE["sex"] = SEX
ITEMS = [(1201, 1, 2), (2301, 1, 16)]  # (nameid, amount, equip): Knife in the right hand, Cotton Shirt on the body


def log(msg):
    print(msg, flush=True)


def port_open(port, host="127.0.0.1", timeout=0.5):
    try:
        with socket.create_connection((host, port), timeout=timeout):
            return True
    except OSError:
        return False


def wait_port(port, seconds, proc=None):
    end = time.time() + seconds
    while time.time() < end:
        if port_open(port):
            return True
        if proc is not None and proc.poll() is not None:
            return False
        time.sleep(0.3)
    return False


# ---------------------------------------------------------------- fixtures

def sql_value(v):
    return str(v) if isinstance(v, int) else "'" + str(v).replace("'", "''") + "'"


class RathenaFixture:
    """rathena's MariaDB through test_backend (docker compose exec)."""

    def __init__(self, db=None):
        self.db = db or test_backend.MariaDbBackend()
        self.snap = None
        self.group = None

    def save(self):
        self.snap = self.db.snapshot(RATHENA_CID, RATHENA_AID)
        self.group = self.db.sql(f"select group_id from login where account_id={RATHENA_AID}")

    def restore(self):
        if self.snap is None:
            return
        self.wait_offline()
        self.db.put_back(RATHENA_CID, RATHENA_AID, self.snap)
        self.db.sql(f"update login set group_id={int(self.group)} where account_id={RATHENA_AID}")
        if self.db.snapshot(RATHENA_CID, RATHENA_AID) != self.snap:
            raise RuntimeError("rathena: Tester4 is not back to its saved state")

    def wait_offline(self, seconds=20):
        end = time.time() + seconds
        while time.time() < end:
            if self.db.sql(f"select online from `char` where char_id={RATHENA_CID}") == "0":
                return
            time.sleep(0.5)
        raise RuntimeError("rathena: Tester4 still online")

    def apply(self, scenario, at=None):
        m, x, y, group = at or SCENARIOS[scenario]
        self.wait_offline()
        cid, aid = RATHENA_CID, RATHENA_AID
        sets = ",".join(f"`{k}`={sql_value(v)}" for k, v in {**CHAR_STATE, "last_map": m, "last_x": x, "last_y": y}.items())
        q = [f"update `char` set {sets} where char_id={cid}",
             f"update login set group_id={group} where account_id={aid}"]
        for t in ("inventory", "cart_inventory", "skill", "hotkey", "char_reg_num", "char_reg_str", "sc_data", "quest",
                  "memo", "achievement", "skillcooldown"):
            q.append(f"delete from `{t}` where char_id={cid}")
        # A homunculus made in one segment (@makehomun) would come back in the next one: char.homun_id is reset
        # above, the rows go here (rathena main.sql: skill_homunculus has no foreign key, so it goes first).
        q += [f"delete from skill_homunculus where homun_id in (select homun_id from homunculus where char_id={cid})",
              f"delete from homunculus where char_id={cid}"]
        for t in ("global_acc_reg_num", "global_acc_reg_str", "acc_reg_num", "acc_reg_str", "storage"):
            q.append(f"delete from `{t}` where account_id={aid}")
        q += [f"insert into inventory (char_id, nameid, amount, equip, identify) values ({cid},{n},{a},{e},1)" for n, a, e in ITEMS]
        self.db.sql(";".join(q))


class RoServerFixture:
    """ro_server's PostgreSQL, database ro_diff (made here on first use)."""

    DB = "ro_diff"

    def __init__(self):
        self.cid = self.aid = None

    def psql(self, query, database=None):
        cmd = test_backend.postgres_cmd(database or self.DB)
        return test_backend._run_stdin(cmd, query).strip()

    def ensure_database(self):
        if not self.psql(f"select 1 from pg_database where datname='{self.DB}'", "ro"):
            self.psql(f"create database {self.DB}", "ro")

    def find(self):
        row = self.psql(f"select a.account_id, c.char_id from account a join \"char\" c on c.account_id=a.account_id "
                        f"where a.userid='{USER}' and c.name='{CHAR}'")
        if row:
            self.aid, self.cid = (int(v) for v in row.split("|"))
        return bool(row)

    def apply(self, scenario, at=None):
        m, x, y, group = at or SCENARIOS[scenario]
        cid, aid = self.cid, self.aid
        # ro_server keeps "no party/guild/pet/..." as NULL (foreign keys), rathena as 0.
        refs = {"party_id", "guild_id", "pet_id", "homun_id", "elemental_id"}
        sets = ",".join(f'"{k}"=' + ("NULL" if k in refs else sql_value(v))
                        for k, v in {**CHAR_STATE, "last_map": m, "last_x": x, "last_y": y}.items())
        have = set(self.psql("select string_agg(table_name, ' ') from information_schema.tables where table_schema='public'").split())
        q = [f'update "char" set {sets} where char_id={cid}',
             f"update account set group_id={group}, sex='{SEX}' where account_id={aid}",
             f"delete from item where (char_id={cid} and container in (0,1)) or (account_id={aid} and container=2)"]
        # sc_data and homunculus too, or the statuses and the homunculus of the last segment carry over (2026-12-15
        # handoff). The char update above clears homun_id first; skill_homunculus goes with homunculus (ON DELETE CASCADE).
        for t, key in (("skill", "char_id"), ("hotkey", "char_id"), ("char_var", "char_id"), ("quest", "char_id"),
                       ("memo", "char_id"), ("achievement", "char_id"), ("skillcooldown", "char_id"), ("account_var", "account_id"),
                       ("sc_data", "char_id"), ("homunculus", "char_id")):
            if t in have:
                q.append(f'delete from "{t}" where {key}={aid if key == "account_id" else cid}')
        q += [f"insert into item (container, char_id, nameid, amount, equip, identify) values (0,{cid},{n},{a},{e},true)" for n, a, e in ITEMS]
        self.psql(";\n".join(q) + ";")


# ---------------------------------------------------------------- processes

def stage(work):
    """Copies the built tools and server into the run folder, so a rebuild meanwhile does not hit locked files."""
    out = {}
    for project, exe in (("RoServer.Proxy", "ro_proxy"), ("RoServer.Diff", "ro_diff"), ("RoServer.Host", "ro_server")):
        src = os.path.join(BIN, project, CONFIG, "net10.0")
        if not os.path.exists(os.path.join(src, exe + EXE)):
            return None, f"{project} is not built ({src})"
        dst = os.path.join(work, "bin", project)
        shutil.copytree(src, dst, dirs_exist_ok=True)
        out[exe] = os.path.join(dst, exe + EXE)
    return out, None


def test_database():
    """ro_server's own connection string (conf/ro_server.json, the local dev database) pointed at the test database."""
    with open(os.path.join(SERVER, "conf", "ro_server.json"), encoding="utf-8") as f:
        conn = re.search(r'"Database"\s*:\s*"([^"]*)"', f.read()).group(1)  # the file has // comments
    return re.sub(r"Database=[^;]*", f"Database={RoServerFixture.DB}", conn)


class RoServerProcess:
    def __init__(self, exe, work):
        self.exe, self.work = exe, work
        self.config = os.path.join(work, "ro_server_diff.json")
        with open(self.config, "w", encoding="utf-8") as f:
            json.dump({"LoginPort": RO_SERVER["login"], "CharPort": RO_SERVER["char"], "MapPort": RO_SERVER["map"],
                       "Database": test_database(),
                       "McpInfoFile": os.path.join(work, "ro_server_mcp.json"), "AutosaveSeconds": 60,
                       # rathena has no map-wide boss marks (426-rathena-diff.md §7.2): leave them out of the comparisons
                       "MinimapBossMarks": False}, f)
        self.proc = None
        self.log = os.path.join(work, "ro_server.log")

    def tool(self, *args):
        done = subprocess.run([self.exe, "--config", self.config, *args], cwd=SERVER_CWD, capture_output=True, text=True,
                              encoding="utf-8", errors="replace", timeout=300)
        if done.returncode != 0:
            raise RuntimeError(f"ro_server {' '.join(args)}: exit {done.returncode}: {(done.stdout + done.stderr).strip()[-400:]}")
        return done.stdout

    def start(self):
        self.out = open(self.log, "w", encoding="utf-8")
        self.proc = subprocess.Popen([self.exe, "--config", self.config], cwd=SERVER_CWD, stdout=self.out, stderr=subprocess.STDOUT)
        if not wait_port(RO_SERVER["map"], 240, self.proc):
            raise RuntimeError(f"ro_server did not open port {RO_SERVER['map']} (exit {self.proc.poll()}); see {self.log}")

    def stop(self):
        if self.proc and self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(15)
            except subprocess.TimeoutExpired:
                self.proc.kill()
        if self.proc:
            self.out.close()


def record(bins, target, scenario, work, extra=(), tag=None):
    """One scenario against one server through the proxy; returns (trace path, player result).
    extra: more ro_diff play arguments; tag: the file name part (default: the scenario)."""
    tag = tag or scenario
    trace = os.path.join(work, f"{target['name']}-{tag}.jsonl")
    plog = os.path.join(work, f"{target['name']}-{tag}.player.log")
    listen = target["proxy"]
    proxy = subprocess.Popen([bins["ro_proxy"], "run", "--listen-login", str(listen), "--login", str(target["login"]),
                              "--char", str(target["char"]), "--map", str(target["map"]), "--out", trace],
                             cwd=ROOT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        if not wait_port(listen + 2, 20, proxy):
            raise RuntimeError(f"ro_proxy did not listen on {listen + 2}")
        with open(plog, "w", encoding="utf-8") as err:
            done = subprocess.run([bins["ro_diff"], "play", scenario, "--port", str(listen), "--user", USER, "--password", PASSWORD,
                                   "--char", CHAR, *extra], cwd=ROOT, stdout=subprocess.PIPE, stderr=err, text=True, timeout=240)
        lines = [l for l in done.stdout.splitlines() if l.startswith("{")]
        result = json.loads(lines[-1]) if lines else {"ok": False, "error": f"ro_diff exit {done.returncode}, no result"}
        time.sleep(0.5)  # last packets reach the trace
    finally:
        proxy.kill()
        proxy.wait(10)
    return trace, result


# ---------------------------------------------------------------- comparison

def load_trace(path):
    out = []
    with open(path, encoding="utf-8") as f:
        for line in f:
            if line.strip():
                o = json.loads(line)
                if o.get("kind") == "raw":
                    continue
                o["name"] = o.get("name") or o.get("id")
                out.append(o)
    return out


def text(v):
    """A trace text field: plain, or "hex:..." bytes shown as UTF-8 / CP950 when they decode."""
    if not isinstance(v, str) or not v.startswith("hex:"):
        return v
    raw = bytes.fromhex(v[4:])
    for enc in ("utf-8", "cp950"):
        try:
            return raw.decode(enc)
        except UnicodeDecodeError:
            pass
    return v


def scoped(rule, scenario):
    s = rule.get("scenarios")
    return s is None or scenario in s


def unit_of(p, field):
    if field == "@-":
        return None
    if field.startswith("@"):
        at = int(field[1:]) * 2
        h = p.get("hex", "")
        if len(h) < at + 8:
            return None
        return int.from_bytes(bytes.fromhex(h[at:at + 8]), "little")
    v = (p.get("fields") or {}).get(field)
    return v if isinstance(v, int) else None


class Side:
    """One trace, normalised: focus units, batches, ambient NPC set."""

    def __init__(self, name, trace, rules, scenario):
        self.name = name
        self.focus = set()
        self.npcs = set()        # (job, x, y, unit name)
        ignore = {r["packet"] for r in rules.get("ignore", []) if not r.get("only_fields")}
        ambient = rules.get("ambient", {})
        also = rules.get("ambient_also", {})
        npc_type = rules.get("aoi", {}).get("npc_objecttype", 6)
        for p in trace:
            f = p.get("fields") or {}
            n = p["name"]
            if n == "AC_ACCEPT_LOGIN":
                self.focus.add(f.get("aid"))
            elif n == "HC_NOTIFY_ZONESVR":
                self.focus.add(f.get("cid"))
            elif n == "CZ_CONTACTNPC":
                self.focus.add(f.get("npc_id"))
            elif n == "CZ_REQUEST_ACT2":
                self.focus.add(f.get("target_gid"))
        self.batches = []        # [{"c2s": name, "c2s_fields":..., "s2c": [packets]}]
        self.ambient_count = 0
        current = None
        for p in trace:
            n = p["name"]
            if n in ignore:
                continue
            if p["dir"] == "c2s":
                current = {"c2s": n, "c2s_fields": p.get("fields"), "s2c": [], "server": p["server"]}
                self.batches.append(current)
                continue
            if n in ("ZC_NOTIFY_STANDENTRY", "ZC_NOTIFY_NEWENTRY") and (p.get("fields") or {}).get("objecttype") == npc_type:
                f = p["fields"]
                pos = f.get("pos_dir") or {}
                self.npcs.add((f.get("job"), pos.get("x"), pos.get("y"), text(f.get("unit_name"))))
            if n in ambient:
                units = {unit_of(p, ambient[n])}
                if n in also:
                    units.add(unit_of(p, also[n]))
                if not (units & self.focus):
                    self.ambient_count += 1
                    continue
            if current is None:
                current = {"c2s": "(server first)", "c2s_fields": None, "s2c": [], "server": p["server"]}
                self.batches.append(current)
            current["s2c"].append(p)
        self.batches = merge_batches(self.batches, rules, scenario)


def merge_batches(batches, rules, scenario):
    """diff_rules.yaml merge: a batch whose client packet is in `packets` joins the batch before it when that one
    started with `into` (client packets sent without waiting for an answer, or repeated a random number of times)."""
    merges = [r for r in rules.get("merge", []) if scoped(r, scenario)]
    out = []
    for b in batches:
        prev = out[-1] if out else None
        rule = next((r for r in merges if b["c2s"] in r["packets"] and prev is not None and prev["c2s"] == r["into"]), None)
        if rule:
            prev["s2c"] += b["s2c"]
            prev["merged"] = prev.get("merged", 0) + 1
        else:
            out.append(b)
    return out


def l1_compare(a, b, rules, scenario):
    """Returns (problems, matched batch pairs). Problems: dicts with level, batch, what, rathena, ro_server."""
    count_free = {r["packet"] for r in rules.get("count_free", []) if scoped(r, scenario)}
    optional = {r["packet"] for r in rules.get("optional", []) if scoped(r, scenario)}
    accepted = [r for r in rules.get("accepted", []) if r.get("scenario", "*") in ("*", scenario)]
    problems = []
    ka = [x["c2s"] for x in a.batches]
    kb = [x["c2s"] for x in b.batches]
    pairs = []
    sm = difflib.SequenceMatcher(a=ka, b=kb, autojunk=False)
    for op, i1, i2, j1, j2 in sm.get_opcodes():
        if op == "equal":
            pairs += list(zip(range(i1, i2), range(j1, j2)))
            continue
        problems.append({"level": "L1", "kind": "client sequence", "batch": f"#{i1 + 1}",
                         "what": "the client sent different packets (the server's answers made it act differently)",
                         "rathena": ka[i1:i2], "ro_server": kb[j1:j2]})
    for i, j in pairs:
        ba, bb = a.batches[i], b.batches[j]
        ca = collections.Counter(p["name"] for p in ba["s2c"])
        cb = collections.Counter(p["name"] for p in bb["s2c"])
        label = f"#{i + 1} {ba['c2s']}"
        only_a, only_b, counts = [], [], []
        for n in sorted(set(ca) | set(cb)):
            x, y = ca.get(n, 0), cb.get(n, 0)
            if x == y:
                continue
            if n in optional and (x == 0 or y == 0):
                continue
            if n in count_free and x and y:
                continue
            side = "rathena" if x > y else "ro_server"
            if any(r.get("packet") == n and r.get("batch", "*") in ("*", ba["c2s"]) and r.get("side", side) == side for r in accepted):
                continue
            if x == 0:
                only_b.append(f"{n} x{y}")
            elif y == 0:
                only_a.append(f"{n} x{x}")
            else:
                counts.append(f"{n} {x} vs {y}")
        if only_a or only_b or counts:
            problems.append({"level": "L1", "kind": "batch content", "batch": label,
                             "rathena_only": only_a, "ro_server_only": only_b, "count": counts})
    return problems, pairs


def tokenise(value, ids, tokens, key=None):
    if isinstance(value, dict):
        return {k: tokenise(v, ids, tokens, k) for k, v in value.items()}
    if isinstance(value, list):
        return [tokenise(v, ids, tokens, key) for v in value]
    if key in ids and isinstance(value, int) and value:
        if value not in tokens:
            tokens[value] = f"ID{len(tokens) + 1}"
        return tokens[value]
    return value


def l2_compare(a, b, pairs, rules):
    ignore_all = set(rules.get("fields_ignore", {}).get("all", []))
    per = {k: set(v) for k, v in rules.get("fields_ignore", {}).items() if k != "all"}
    ids = set(rules.get("id_fields", []))
    ta, tb = {}, {}
    out = []

    def strip(n, f):
        drop = ignore_all | per.get(n, set())
        return {k: v for k, v in (f or {}).items() if k not in drop}

    for i, j in pairs:
        ba, bb = a.batches[i], b.batches[j]
        ga, gb = collections.defaultdict(list), collections.defaultdict(list)
        for p in ba["s2c"]:
            ga[p["name"]].append(p)
        for p in bb["s2c"]:
            gb[p["name"]].append(p)
        for n in ga:
            if n not in gb or len(ga[n]) != len(gb[n]):
                continue
            for k, (pa, pb) in enumerate(zip(ga[n], gb[n])):
                if pa.get("fields") is None or pb.get("fields") is None:
                    if pa.get("len") != pb.get("len"):
                        out.append({"batch": f"#{i + 1} {ba['c2s']}", "packet": n, "field": "(length)", "rathena": pa.get("len"), "ro_server": pb.get("len")})
                    continue
                fa = tokenise(strip(n, pa["fields"]), ids, ta)
                fb = tokenise(strip(n, pb["fields"]), ids, tb)
                for key in sorted(set(fa) | set(fb)):
                    if fa.get(key) != fb.get(key):
                        out.append({"batch": f"#{i + 1} {ba['c2s']}", "packet": n + (f"[{k}]" if len(ga[n]) > 1 else ""),
                                    "field": key, "rathena": fa.get(key), "ro_server": fb.get(key)})
    return out


def compare(work, scenarios, rules, results):
    report = {"at": datetime.datetime.now().isoformat(timespec="seconds"), "rules": RULES, "scenarios": {}}
    total = 0
    for s in scenarios:
        ta, tb = os.path.join(work, f"rathena-{s}.jsonl"), os.path.join(work, f"ro_server-{s}.jsonl")
        entry = {"rathena_run": results.get(("rathena", s)), "ro_server_run": results.get(("ro_server", s))}
        if not (os.path.exists(ta) and os.path.exists(tb)):
            entry["error"] = "trace missing"
            report["scenarios"][s] = entry
            total += 1
            continue
        a = Side("rathena", load_trace(ta), rules, s)
        b = Side("ro_server", load_trace(tb), rules, s)
        problems, pairs = l1_compare(a, b, rules, s)
        for side, r in (("rathena", entry["rathena_run"]), ("ro_server", entry["ro_server_run"])):
            if r and not r.get("ok"):
                problems.append({"level": "run", "kind": "scenario did not finish", "batch": "-", "side": side, "error": r.get("error")})
        ok_npcs = {(r["job"], r["x"], r["y"], r["side"]) for r in rules.get("aoi", {}).get("accepted", [])}
        aoi = {"rathena_only": [list(k) for k in sorted(a.npcs - b.npcs, key=str) if (*k[:3], "rathena") not in ok_npcs],
               "ro_server_only": [list(k) for k in sorted(b.npcs - a.npcs, key=str) if (*k[:3], "ro_server") not in ok_npcs],
               "rathena_npcs": len(a.npcs), "ro_server_npcs": len(b.npcs)}
        if aoi["rathena_only"] or aoi["ro_server_only"]:
            problems.append({"level": "L1", "kind": "NPCs in view (job, x, y)", "batch": "map entry",
                             "rathena_only": aoi["rathena_only"], "ro_server_only": aoi["ro_server_only"]})
        entry.update({"batches": [len(a.batches), len(b.batches)], "ambient_dropped": [a.ambient_count, b.ambient_count],
                      "problems": problems, "aoi": aoi, "l2": l2_compare(a, b, pairs, rules)})
        total += len(problems)
        report["scenarios"][s] = entry
    report["l1_problems"] = total
    with open(os.path.join(work, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False, default=str)
    with open(os.path.join(work, "report.md"), "w", encoding="utf-8") as f:
        f.write(markdown(report))
    return report


def markdown(report):
    lines = [f"# Cross-server diff {report['at']}", ""]
    for s, e in report["scenarios"].items():
        probs = e.get("problems", [])
        lines.append(f"## {s}: {len(probs)} L1 problem(s)" + (f" ({e['error']})" if e.get("error") else ""))
        if "batches" in e:
            lines.append(f"batches rathena/ro_server {e['batches'][0]}/{e['batches'][1]}; ambient packets dropped {e['ambient_dropped'][0]}/{e['ambient_dropped'][1]}; "
                         f"NPCs in view {e['aoi']['rathena_npcs']}/{e['aoi']['ro_server_npcs']}")
        for p in probs:
            lines.append(f"- {p['level']} {p['kind']} @ {p['batch']}: " + json.dumps({k: v for k, v in p.items() if k not in ('level', 'kind', 'batch')}, ensure_ascii=False))
        l2 = e.get("l2", [])
        if l2:
            lines.append(f"- L2 (report only): {len(l2)} field difference(s)")
            for d in l2[:60]:
                lines.append(f"  - {d['batch']} {d['packet']}.{d['field']}: rathena {json.dumps(d['rathena'], ensure_ascii=False)} / ro_server {json.dumps(d['ro_server'], ensure_ascii=False)}")
        lines.append("")
    return "\n".join(lines)


# ---------------------------------------------------------------- main

def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--scenarios", default=",".join(SCENARIOS))
    ap.add_argument("--work", help="output folder (default: $RO_GATE_WORK/diff/<time> or build/gate/diff/<time>)")
    ap.add_argument("--compare-only", metavar="DIR", help="compare the traces already in DIR")
    ap.add_argument("--rules", default=RULES)
    args = ap.parse_args()
    scenarios = [s for s in args.scenarios.split(",") if s]
    for s in scenarios:
        if s not in SCENARIOS:
            ap.error(f"unknown scenario {s}; known: {', '.join(SCENARIOS)}")
    with open(args.rules, encoding="utf-8") as f:
        rules = yaml.safe_load(f)

    if args.compare_only:
        results = {}
        rp = os.path.join(args.compare_only, "runs.json")
        if os.path.exists(rp):
            with open(rp, encoding="utf-8") as f:
                results = {tuple(k.split("|")): v for k, v in json.load(f).items()}
        report = compare(args.compare_only, scenarios, rules, results)
        return summarise(report, args.compare_only)

    if not (port_open(RATHENA["login"]) and port_open(RATHENA["map"])):
        print(f"SKIP docker rAthena is not running (127.0.0.1:{RATHENA['login']}/{RATHENA['map']}); start it with docker compose -f server/docker-compose.yml up -d")
        return SKIP
    base = os.environ.get("RO_GATE_WORK") or os.path.join(ROOT, "build", "gate")
    work = os.path.abspath(args.work or os.path.join(base, "diff", datetime.datetime.now().strftime("%Y%m%d-%H%M%S")))  # the server starts in another folder
    os.makedirs(work, exist_ok=True)
    bins, why = stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return SKIP
    for port in (RATHENA["proxy"], RATHENA["proxy"] + 2, RO_SERVER["proxy"], RO_SERVER["proxy"] + 2, RO_SERVER["login"], RO_SERVER["map"]):
        if port_open(port):
            print(f"FAIL port {port} is already in use (another diff run or ro_server?)")
            return 1
    log(f"work: {work}")

    rath = RathenaFixture()
    ros = RoServerFixture()
    server = RoServerProcess(bins["ro_server"], work)
    results = {}
    try:
        rath.save()
        ros.ensure_database()
        server.tool("--migrate")
        if not ros.find():
            server.tool("--add-account", USER, PASSWORD, SEX, "0")
            server.tool("--add-char", USER, CHAR, "prontera", "160", "191")
            if not ros.find():
                raise RuntimeError("ro_server: could not make tester4 / Tester4")
        log(f"ro_server: starting ({server.log})")
        server.start()
        for s in scenarios:
            for target, fixture in ((RATHENA, rath), (RO_SERVER, ros)):
                fixture.apply(s)
                trace, res = record(bins, target, s, work)
                results[(target["name"], s)] = res
                log(f"{s:14} {target['name']:9} {'ok' if res.get('ok') else 'FAILED: ' + str(res.get('error'))}")
                if target is RATHENA:
                    rath.wait_offline()
                else:
                    time.sleep(1.5)  # ro_server saves on logout
    finally:
        server.stop()
        try:
            rath.restore()
            log("rathena: Tester4 put back as it was")
        except Exception as e:  # keep the original error visible
            log(f"WARNING rathena restore: {e}")
        with open(os.path.join(work, "runs.json"), "w", encoding="utf-8") as f:
            json.dump({f"{k[0]}|{k[1]}": v for k, v in results.items()}, f, indent=1)
    report = compare(work, scenarios, rules, results)
    return summarise(report, work)


def summarise(report, work):
    bad = {s: len(e.get("problems", [])) + (1 if e.get("error") else 0) for s, e in report["scenarios"].items()}
    l2 = sum(len(e.get("l2", [])) for e in report["scenarios"].values())
    detail = ", ".join(f"{s} {n}" for s, n in bad.items())
    status = "PASS" if not any(bad.values()) else "FAIL"
    print(f"{status} {len(bad)} scenarios, {sum(bad.values())} L1 problems ({detail}); L2 {l2} field differences (report only); "
          f"report {os.path.join(work, 'report.md')}")
    return 0 if status == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
