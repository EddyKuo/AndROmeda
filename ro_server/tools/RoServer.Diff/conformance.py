#!/usr/bin/env python3
"""V3 per-command conformance (docs/2-dev/22-server/227-csharp-server-prd.md §9.4, gate G-S3).

Every test NPC in ro_server/tests/script_conformance/*.txt is clicked on both
servers from the same character state, its menus answered as the file's header
says, and the results compared:
  - packets of the NPC part (from CZ_CONTACTNPC on) at L1, plus the dialog text
    and menus (ZC_SAY_DIALOG, ZC_MENU_LIST) at L2: these are what the commands print;
  - what the run changed in the database: zeny, exp, levels, inventory, character
    and account variables (before/after on each side, then the two changes).

rathena side: a second rathena with its own throw-away MariaDB and the test NPCs
mounted (ro_server/docker/compose.conformance.yml, ports 16900/16121/15121),
started here when it is not running and stopped again afterwards (--keep-up to
leave it). ro_server side: started from a copy of its build output with a
scratch root whose data/import/npc holds a copy of the test NPCs (ro_server
adds every .txt and reads every .conf there, NpcFileList.AddImport), ports
7960-7962, database ro_diff (shared with diff_run.py; do not run both at once).

  python ro_server/tools/RoServer.Diff/conformance.py [--only getitem,zeny] [--keep-up] [--work DIR]

Test file header (lines starting with //!):
  //! command: getitem, countitem        commands the file checks
  //! forms: ...                         argument forms covered
  //! npc: c_getitem                     the NPC's name
  //! choices: 1 | 2                     menu answers of a run, "|" between runs (empty: one run, no menu)

Exit: 0 every run the same on both servers, 1 a difference or a run that failed, 3 skipped.
"""
import argparse
import collections
import datetime
import glob
import json
import os
import shutil
import subprocess
import sys
import time

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import diff_run as dr  # noqa: E402
import test_backend  # noqa: E402  (diff_run put tools/mcp/scenarios on the path)

TESTS = os.path.join(dr.SERVER, "tests", "script_conformance")
COMPOSE = os.path.join(dr.SERVER, "docker", "compose.conformance.yml")
RATHENA = {"name": "rathena", "login": 16900, "char": 16121, "map": 15121, "proxy": 7320}
RO_SERVER = {"name": "ro_server", "login": 7960, "char": 7961, "map": 7962, "proxy": 7330}
START = ("prontera", 160, 191, 0)
DIALOG = ("ZC_SAY_DIALOG", "ZC_MENU_LIST")


def compose(*args, check=True):
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    return subprocess.run(["docker", "compose", "-f", COMPOSE, *args], capture_output=True, text=True, env=env,
                          encoding="utf-8", errors="replace", check=check)


def read_tests(only):
    runs = []
    for path in sorted(glob.glob(os.path.join(TESTS, "*.txt"))):
        head = {}
        with open(path, encoding="utf-8") as f:
            for line in f:
                if line.startswith("//!"):
                    k, _, v = line[3:].partition(":")
                    head[k.strip()] = v.strip()
        name = os.path.splitext(os.path.basename(path))[0]
        if only and name not in only:
            continue
        for i, choice in enumerate(head.get("choices", "").split("|")):
            choice = choice.strip()
            runs.append({"file": name, "command": head.get("command", name), "forms": head.get("forms", ""),
                         "npc": head["npc"], "choices": choice, "tag": f"v3-{name}-{i + 1}"})
    return runs


def ensure_rathena_tester4(db):
    """The conformance MariaDB starts from main.sql + server/sql/03-test-account.sql, which have tester..tester3
    but not the diff tests' tester4 / Tester4 (made by hand on the day-to-day rathena, docs/4-status/42-coverage/421-client-coverage.md
    §6.2). Same ids and look as there; the fixture sets the rest."""
    db.sql(f"insert ignore into login (account_id, userid, user_pass, sex, email, group_id) values "
           f"({dr.RATHENA_AID}, '{dr.USER}', '{dr.PASSWORD}', '{dr.SEX}', '{dr.USER}@localhost', 0)")
    owner = db.sql(f"select account_id from `char` where char_id={dr.RATHENA_CID}")
    if owner == str(dr.RATHENA_AID):
        return
    if owner:  # another tool's character took the id (g6_rathena.py bots on a fresh database, 2026-12-12)
        raise RuntimeError(f"conformance rathena: char_id {dr.RATHENA_CID} belongs to account {owner}; "
                           "run docker compose -f ro_server/docker/compose.conformance.yml down for a fresh database")
    db.sql(f"insert into `char` (char_id, account_id, char_num, name, class, hair, hair_color, last_map, save_map) values "
           f"({dr.RATHENA_CID}, {dr.RATHENA_AID}, 0, '{dr.CHAR}', 0, 2, 1, 'prontera', 'prontera')")


# ---------------------------------------------------------------- database state (normalised across the two schemas)

def rathena_state(db):
    cid, aid = dr.RATHENA_CID, dr.RATHENA_AID
    c = db.sql(f"select zeny, base_exp, job_exp, base_level, job_level from `char` where char_id={cid}").split("\t")
    inv = collections.Counter()
    for line in db.sql(f"select nameid, amount from inventory where char_id={cid}").splitlines():
        n, a = line.split("\t")
        inv[int(n)] += int(a)
    vars_ = {}
    for table, kind in (("char_reg_num", "char"), ("char_reg_str", "char")):
        for line in db.sql(f"select `key`, `index`, `value` from {table} where char_id={cid}").splitlines():
            k, i, v = line.split("\t")
            vars_[f"{kind}:{k}[{i}]"] = v
    for table in ("acc_reg_num", "acc_reg_str"):
        for line in db.sql(f"select `key`, `index`, `value` from {table} where account_id={aid}").splitlines():
            k, i, v = line.split("\t")
            vars_[f"account:{k}[{i}]"] = v
    return {"char": dict(zip(("zeny", "base_exp", "job_exp", "base_level", "job_level"), map(int, c))),
            "items": dict(inv), "vars": vars_}


def ro_server_state(fx):
    cid, aid = fx.cid, fx.aid
    c = fx.psql(f'select zeny, base_exp, job_exp, base_level, job_level from "char" where char_id={cid}').split("|")
    inv = collections.Counter()
    for line in fx.psql(f"select nameid, amount from item where char_id={cid} and container=0").splitlines():
        n, a = line.split("|")
        inv[int(n)] += int(a)
    vars_ = {}
    for line in fx.psql(f"select key, index, coalesce(num_value::text, convert_from(str_value, 'UTF8')) from char_var where char_id={cid}").splitlines():
        k, i, v = line.split("|", 2)
        vars_[f"char:{k}[{i}]"] = v
    for line in fx.psql(f"select key, index, coalesce(num_value::text, convert_from(str_value, 'UTF8')) from account_var "
                        f"where account_id={aid} and not global").splitlines():
        k, i, v = line.split("|", 2)
        vars_[f"account:{k}[{i}]"] = v
    return {"char": dict(zip(("zeny", "base_exp", "job_exp", "base_level", "job_level"), map(int, c))),
            "items": dict(inv), "vars": vars_}


def delta(before, after):
    d = {}
    for k, v in after["char"].items():
        if v != before["char"].get(k):
            d[f"char.{k}"] = v - before["char"].get(k, 0)
    for n in sorted(set(before["items"]) | set(after["items"])):
        x = after["items"].get(n, 0) - before["items"].get(n, 0)
        if x:
            d[f"item {n}"] = x
    for k in sorted(set(before["vars"]) | set(after["vars"])):
        if before["vars"].get(k) != after["vars"].get(k):
            d[k] = after["vars"].get(k)
    return d


# ---------------------------------------------------------------- comparison of one run

def npc_part(side):
    """The batches from the first CZ_CONTACTNPC up to (not including) the disconnect."""
    out, on = [], False
    for b in side.batches:
        if b["c2s"] == "CZ_CONTACTNPC":
            on = True
        if b["c2s"] == "CZ_REQ_DISCONNECT":
            break
        if on:
            out.append(b)
    return out


def dialog_lines(batches):
    lines = []
    for b in batches:
        for p in b["s2c"]:
            if p["name"] in DIALOG:
                f = p.get("fields") or {}
                lines.append(f"{p['name']} {dr.text(f.get('message', f.get('menu')))}")
    return lines


def compare_run(work, run, rules, results, deltas):
    ta = os.path.join(work, f"rathena-{run['tag']}.jsonl")
    tb = os.path.join(work, f"ro_server-{run['tag']}.jsonl")
    out = {"problems": []}
    for side in ("rathena", "ro_server"):
        r = results.get(side)
        if not r or not r.get("ok"):
            out["problems"].append(f"{side} run failed: {r and r.get('error')}")
    if out["problems"]:
        return out
    a = dr.Side("rathena", dr.load_trace(ta), rules, "v3")
    b = dr.Side("ro_server", dr.load_trace(tb), rules, "v3")
    a.batches, b.batches = npc_part(a), npc_part(b)
    if not b.batches:
        out["problems"].append("ro_server: the click got no NPC answer (NPC missing or disabled: dev mode places NPCs that use "
                               "commands without an adapter disabled, PRD §6.5)")
    problems, pairs = dr.l1_compare(a, b, rules, "v3")
    out["problems"] += [json.dumps({k: v for k, v in p.items() if k != "level"}, ensure_ascii=False) for p in problems]
    da, db_ = dialog_lines(a.batches), dialog_lines(b.batches)
    out["dialog"] = {"rathena": da, "ro_server": db_}
    if da != db_:
        out["problems"].append("dialog text differs: " + json.dumps({"rathena": da, "ro_server": db_}, ensure_ascii=False))
    # the dialog notes only; how the quit ended is the same for every run and is reported by diff_run.py (G5)
    notes = tuple([n for n in results[k].get("notes") or [] if not n.startswith("quit:")] for k in ("rathena", "ro_server"))
    if bool(notes[0]) != bool(notes[1]):
        out["problems"].append(f"dialog end differs: rathena {notes[0]} / ro_server {notes[1]}")
    out["db"] = {"rathena": deltas.get("rathena"), "ro_server": deltas.get("ro_server")}
    if deltas.get("rathena") != deltas.get("ro_server"):
        out["problems"].append("database change differs: " + json.dumps(out["db"], ensure_ascii=False))
    out["l2"] = [d for d in dr.l2_compare(a, b, pairs, rules) if d["packet"].split("[")[0] not in DIALOG]
    return out


# ---------------------------------------------------------------- main

def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--only", help="test files (names without .txt), comma separated")
    ap.add_argument("--keep-up", action="store_true", help="leave the conformance rathena running")
    ap.add_argument("--work")
    args = ap.parse_args()
    only = set(args.only.split(",")) if args.only else None
    runs = read_tests(only)
    if not runs:
        print(f"SKIP no test NPCs in {TESTS}")
        return dr.SKIP
    if subprocess.run(["docker", "info"], capture_output=True).returncode != 0:
        print("SKIP Docker is not running")
        return dr.SKIP
    with open(dr.RULES, encoding="utf-8") as f:
        rules = yaml.safe_load(f)

    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "conformance", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    for port in (RATHENA["proxy"], RATHENA["proxy"] + 2, RO_SERVER["proxy"], RO_SERVER["proxy"] + 2, RO_SERVER["login"], RO_SERVER["map"]):
        if dr.port_open(port):
            print(f"FAIL port {port} is already in use (another conformance run?)")
            return 1
    dr.log(f"work: {work}; {len(runs)} runs from {len({r['file'] for r in runs})} test files")

    # ro_server's scratch root: RoServer.slnx marks it (ServerConfig.FindServerRoot), data/import/npc gets the tests.
    root = os.path.join(work, "root")
    npc_dir = os.path.join(root, "data", "import", "npc", "custom", "conformance")
    shutil.copytree(TESTS, npc_dir, dirs_exist_ok=True)
    open(os.path.join(root, "RoServer.slnx"), "w").close()
    dr.RO_SERVER.update({k: RO_SERVER[k] for k in ("login", "char", "map")})  # RoServerProcess waits on these
    server = dr.RoServerProcess(bins["ro_server"], work)
    with open(server.config, "w", encoding="utf-8") as f:
        json.dump({"LoginPort": RO_SERVER["login"], "CharPort": RO_SERVER["char"], "MapPort": RO_SERVER["map"],
                   "Database": dr.test_database(),
                   "RathenaPath": os.path.join(dr.SERVER, "rathena"),   # the junction (F10)
                   "PacketLengths": os.path.join(dr.ROOT, "protocol", "packet_lengths_20260219.txt"),
                   "McpInfoFile": os.path.join(work, "ro_server_mcp.json"),
                   "MinimapBossMarks": False}, f)  # rathena has no map-wide boss marks (426-rathena-diff.md §7.2)
    dr.SERVER_CWD = root

    started = False
    up = dr.port_open(RATHENA["login"]) and dr.port_open(RATHENA["map"])
    results, report = {}, {"at": datetime.datetime.now().isoformat(timespec="seconds"), "runs": []}
    rath_db = test_backend.MariaDbBackend(cmd=["docker", "compose", "-f", COMPOSE, "exec", "-T", "db", "mariadb",
                                               "-uragnarok", "-pragnarok", "ragnarok", "-N", "-e"])
    rath = dr.RathenaFixture(rath_db)
    ros = dr.RoServerFixture()
    try:
        if not up:
            dr.log("conformance rathena: docker compose up (cold start loads the whole npc tree, a few minutes)")
            compose("up", "-d")
            started = True
            if not (dr.wait_port(RATHENA["login"], 600) and dr.wait_port(RATHENA["map"], 900)):
                print("FAIL the conformance rathena did not open its ports; see docker compose -f ro_server/docker/compose.conformance.yml logs rathena")
                return 1
        ensure_rathena_tester4(rath_db)
        ros.ensure_database()
        server.tool("--migrate")
        if not ros.find():
            server.tool("--add-account", dr.USER, dr.PASSWORD, dr.SEX, "0")
            server.tool("--add-char", dr.USER, dr.CHAR, "prontera", "160", "191")
            ros.find()
        dr.log(f"ro_server: starting ({server.log})")
        server.start()
        for run in runs:
            extra = ["--npc", run["npc"]] + (["--choices", run["choices"].replace(" ", "")] if run["choices"] else [])
            per, deltas = {}, {}
            for target, fixture, state in ((RATHENA, rath, lambda: rathena_state(rath_db)), (RO_SERVER, ros, lambda: ro_server_state(ros))):
                fixture.apply("npc", at=START)
                before = state()
                _, res = dr.record(bins, target, "npc", work, extra, run["tag"])
                if target is RATHENA:
                    rath.wait_offline()
                else:
                    time.sleep(1.5)
                per[target["name"]] = res
                deltas[target["name"]] = delta(before, state())
            out = compare_run(work, run, rules, per, deltas)
            status = "same" if not out["problems"] else "DIFFERENT"
            dr.log(f"{run['tag']:22} {status}" + (f": {out['problems'][0][:200]}" if out["problems"] else ""))
            report["runs"].append({**run, **out, "status": status, "rathena_run": per.get("rathena"), "ro_server_run": per.get("ro_server")})
    finally:
        server.stop()
        if started and not args.keep_up:
            compose("down", check=False)
    with open(os.path.join(work, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False, default=str)
    with open(os.path.join(work, "report.md"), "w", encoding="utf-8") as f:
        f.write(markdown(report))
    bad = [r for r in report["runs"] if r["status"] != "same"]
    print(f"{'PASS' if not bad else 'FAIL'} {len(report['runs'])} runs, {len(report['runs']) - len(bad)} same, {len(bad)} different"
          + (f" ({', '.join(r['tag'] for r in bad)})" if bad else "") + f"; report {os.path.join(work, 'report.md')}")
    return 0 if not bad else 1


def markdown(report):
    lines = [f"# V3 command conformance {report['at']}", "", "| command | forms | run | result | first difference |", "| --- | --- | --- | --- | --- |"]
    for r in report["runs"]:
        first = (r["problems"][0] if r["problems"] else "").replace("|", "\\|")[:300]
        lines.append(f"| {r['command']} | {r['forms']} | {r['tag']} (choices {r['choices'] or '-'}) | {r['status']} | {first} |")
    lines.append("")
    for r in report["runs"]:
        lines.append(f"## {r['tag']}")
        for p in r["problems"]:
            lines.append(f"- {p}")
        if r.get("dialog"):
            lines.append(f"- dialog rathena: {r['dialog']['rathena']}")
            lines.append(f"- dialog ro_server: {r['dialog']['ro_server']}")
        if r.get("db"):
            lines.append(f"- database change: {json.dumps(r['db'], ensure_ascii=False)}")
        for d in r.get("l2", [])[:20]:
            lines.append(f"- L2 {d['batch']} {d['packet']}.{d['field']}: rathena {json.dumps(d['rathena'], ensure_ascii=False)} / ro_server {json.dumps(d['ro_server'], ensure_ascii=False)}")
        lines.append("")
    return "\n".join(lines)


if __name__ == "__main__":
    sys.exit(main())
