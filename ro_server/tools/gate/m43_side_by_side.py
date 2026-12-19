#!/usr/bin/env python3
"""PRD M4-3: the everyday flows side by side on rAthena and ro_server, with two real ro_client windows each.

tools/mcp/scenarios/m43_flows_case.py runs login, NPC shop, Kafra (save, storage, teleport), party, trade and
vending, with screenshots and the packets each client sent and received per step. This script runs it twice:

  rathena    the docker rAthena on 6900 (server/docker-compose.yml), accounts m43a / m43b (GM 99, password tester)
             with characters M43Alpha / M43Beta, made in its MariaDB on first use; the case saves both characters
             and their account's storage before it starts and puts them back after it (report.json restored_equal).
             Nothing else in that database is touched, the container is not restarted.
  ro_server  started by this script from a copy of its build output on --port-base (7990 by default) with its own
             database ro_m43 (dropped and made again on every run), the same accounts and characters.

Both characters are level 99 Knights with 99 VIT (the party step's "@heal -3000" must leave them alive). Then the
two traces are compared per step and side: what the client sent (as a sequence) and what it received (as a
multiset), by packet name from protocol/packets.yaml, without the packets that only show the world going on
(NOISE). compare.md lists the differences; side_by_side/NAME.png puts each pair of screenshots next to each other
(rAthena left).

  python ro_server/tools/gate/m43_side_by_side.py [--client dist/ro_client.exe] [--steps ...] [--work DIR]
         [--only rathena|ro_server] [--compare-only DIR] [--port-base N] [--db NAME]

The social windows (2026-12-16): --steps guild,chat,friends,buystore,search (tools/mcp/scenarios/m43_social_case.py).

Exit: 0 both runs passed their checks and were restored, 1 otherwise, 3 skipped.
"""
import argparse
import collections
import datetime
import difflib
import json
import os
import re
import subprocess
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

sys.path.insert(0, os.path.join(dr.ROOT, "tools", "mcp", "scenarios"))

DB = "ro_m43"
PASSWORD = "tester"
USERS = [("m43a", "M43Alpha"), ("m43b", "M43Beta")]
CASE = os.path.join(dr.ROOT, "tools", "mcp", "scenarios", "m43_flows_case.py")
# The world going on around the characters, not part of a flow: units appearing, moving and leaving, the clock,
# HP/SP ticks, effects and emotions of others.
NOISE = {
    "ZC_NOTIFY_TIME", "CZ_REQUEST_TIME", "CZ_REQUEST_TIME2", "ZC_NOTIFY_MOVEENTRY11", "ZC_NOTIFY_NEWENTRY11",
    "ZC_NOTIFY_STANDENTRY11", "ZC_NOTIFY_VANISH", "ZC_NOTIFY_MOVE", "ZC_STOPMOVE", "ZC_NOTIFY_PLAYERMOVE",
    "ZC_HP_INFO", "ZC_HP_INFO_TINY", "ZC_SPRITE_CHANGE2", "ZC_EMOTION", "ZC_NOTIFY_EFFECT2",
    "ZC_NOTIFY_ACT3", "ZC_PAR_CHANGE", "ZC_LONGPAR_CHANGE", "ZC_LONGLONGPAR_CHANGE", "ZC_NOTIFY_CHAT",
    "ZC_NOTIFY_PLAYERCHAT", "ZC_BROADCAST", "ZC_BROADCAST2", "ZC_CHANGE_DIRECTION", "ZC_USE_SKILL", "ZC_NPCACK_MAPMOVE",
    "CZ_REQUEST_MOVE2", "CZ_CHANGE_DIRECTION", "ZC_NOTIFY_UNIT_RESTRICTED", "ZC_MSG_COLOR",
}


def packet_names():
    spec = yaml.safe_load(open(os.path.join(dr.ROOT, "protocol", "packets.yaml"), encoding="utf-8"))
    names = collections.defaultdict(set)
    for p in spec["packets"]:
        if isinstance(p.get("id"), int):
            names[(p["dir"], p["id"])].add(p["name"])
    return {k: "/".join(sorted(v)) for k, v in names.items()}


LINE = re.compile(r"\[(\w+)\] (->|<-) 0x([0-9a-fA-F]{4})")


def parse(lines, names):
    """[(dir, name)] of a step's trace lines, noise dropped."""
    out = []
    for line in lines:
        m = LINE.search(line)
        if not m:
            continue
        d = "c2s" if m.group(2) == "->" else "s2c"
        pid = int(m.group(3), 16)
        name = names.get((d, pid)) or names.get(("s2c" if d == "c2s" else "c2s", pid)) or f"0x{pid:04x}"
        if name in NOISE:
            continue
        out.append((d, name))
    return out


def compare(work, steps):
    names = packet_names()
    reports = {}
    for side in ("rathena", "ro_server"):
        path = os.path.join(work, side, "report.json")
        if os.path.exists(path):
            reports[side] = json.load(open(path, encoding="utf-8"))
    md = ["# M4-3 side by side: rAthena vs ro_server", "",
          f"{datetime.datetime.now().isoformat(timespec='seconds')}, work {work}", ""]
    for side, r in reports.items():
        failed = [k for k, v in r.get("checks", {}).items() if not v]
        md.append(f"- {side}: {len(r.get('checks', {})) - len(failed)}/{len(r.get('checks', {}))} checks, "
                  f"errors {r.get('errors')}, restored_equal {r.get('restored_equal')}"
                  + (f"; failed: {failed}" if failed else ""))
    md.append("")
    diffs = {}
    if len(reports) < 2:
        md.append("Only one side ran; nothing to compare.")
    else:
        ra, ro = reports["rathena"], reports["ro_server"]
        for step in steps:
            for who in ("A", "B"):
                a = parse(ra.get("trace", {}).get(step, {}).get(who, []), names)
                b = parse(ro.get("trace", {}).get(step, {}).get(who, []), names)
                sent_a = [n for d, n in a if d == "c2s"]
                sent_b = [n for d, n in b if d == "c2s"]
                got_a = collections.Counter(n for d, n in a if d == "s2c")
                got_b = collections.Counter(n for d, n in b if d == "s2c")
                only_ra = {n: c for n, c in (got_a - got_b).items()}
                only_ro = {n: c for n, c in (got_b - got_a).items()}
                sent_diff = [l for l in difflib.unified_diff(sent_a, sent_b, "rathena", "ro_server", lineterm="", n=1)]
                key = f"{step}/{who}"
                diffs[key] = {"sent_same": sent_a == sent_b, "sent_diff": sent_diff, "received_only_rathena": only_ra,
                              "received_only_ro_server": only_ro, "received_rathena": len(a) - len(sent_a),
                              "received_ro_server": len(b) - len(sent_b)}
                if not (sent_a or sent_b or got_a or got_b):
                    continue
                md.append(f"## {key}")
                md.append("")
                md.append(f"- sent: {'same' if sent_a == sent_b else 'different'} ({len(sent_a)} / {len(sent_b)})")
                md.append(f"- received: {sum(got_a.values())} / {sum(got_b.values())} packets")
                if only_ra:
                    md.append(f"- only rAthena sent: {', '.join(f'{n} x{c}' for n, c in sorted(only_ra.items()))}")
                if only_ro:
                    md.append(f"- only ro_server sent: {', '.join(f'{n} x{c}' for n, c in sorted(only_ro.items()))}")
                if sent_diff:
                    md.append("")
                    md.append("```diff")
                    md += sent_diff[2:60]
                    md.append("```")
                md.append("")
    with open(os.path.join(work, "compare.json"), "w", encoding="utf-8") as f:
        json.dump(diffs, f, indent=1, ensure_ascii=False)
    with open(os.path.join(work, "compare.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(md) + "\n")
    pair_shots(work)
    return diffs


def pair_shots(work):
    try:
        from PIL import Image
    except ImportError:
        return
    left, right = os.path.join(work, "rathena"), os.path.join(work, "ro_server")
    if not (os.path.isdir(left) and os.path.isdir(right)):
        return
    out = os.path.join(work, "side_by_side")
    os.makedirs(out, exist_ok=True)
    for name in sorted(os.listdir(left)):
        if not name.endswith(".png") or not os.path.exists(os.path.join(right, name)):
            continue
        a, b = Image.open(os.path.join(left, name)).convert("RGB"), Image.open(os.path.join(right, name)).convert("RGB")
        scale = 0.5
        a = a.resize((int(a.width * scale), int(a.height * scale)))
        b = b.resize((int(b.width * scale), int(b.height * scale)))
        both = Image.new("RGB", (a.width + b.width + 8, max(a.height, b.height)), (255, 255, 255))
        both.paste(a, (0, 0))
        both.paste(b, (a.width + 8, 0))
        both.save(os.path.join(out, name))


def run_case(args, out, env, port, ids, log):
    cmd = [sys.executable, CASE, "--client", args.client, "--cwd", dr.ROOT, "--out", out, "--port", str(port),
           "--a-user", USERS[0][0], "--a-char-id", str(ids[0]), "--b-user", USERS[1][0], "--b-char-id", str(ids[1]),
           "--password", PASSWORD, "--steps", args.steps]
    with open(log, "w", encoding="utf-8") as f:
        return subprocess.run(cmd, cwd=dr.ROOT, env=env, stdout=f, stderr=subprocess.STDOUT, timeout=1800).returncode


def rathena_side(args, work):
    import test_backend
    if not dr.port_open(dr.RATHENA["login"]):
        print("rathena: not running on 6900, skipped")
        return None
    db = test_backend.MariaDbBackend()
    ids = []
    for user, name in USERS:
        if not db.sql(f"select account_id from login where userid='{user}'"):
            db.sql(f"insert into login (userid,user_pass,sex,email,group_id) values "
                   f"('{user}','{PASSWORD}','M','{user}@localhost',99)")
        aid = int(db.sql(f"select account_id from login where userid='{user}'"))
        if not db.sql(f"select char_id from `char` where account_id={aid}"):
            db.sql("insert into `char` (account_id,char_num,name,class,base_level,job_level,str,agi,vit,`int`,dex,luk,"
                   "max_hp,hp,max_sp,sp,last_map,last_x,last_y,save_map,save_x,save_y,hair,hair_color) values "
                   f"({aid},0,'{name}',7,99,50,1,1,99,1,1,1,100000,100000,100,100,'prontera',156,191,'prontera',156,191,1,0)")
        cid = int(db.sql(f"select char_id from `char` where account_id={aid}"))
        # the starter equipment ro_server's --add-char gives (Knife, Cotton Shirt; server/sql/03-test-account.sql),
        # so both logins send the same item lists
        for nameid, equip in ((1201, 2), (2301, 16)):
            if not db.sql(f"select id from inventory where char_id={cid} and nameid={nameid} and equip={equip}"):
                db.sql(f"insert into inventory (char_id,nameid,amount,equip,identify) values ({cid},{nameid},1,{equip},1)")
        db.sql(f"update `char` set party_id=0 where char_id={cid}")  # no party left from an earlier run
        ids.append(cid)
    out = os.path.join(work, "rathena")
    env = {k: v for k, v in os.environ.items() if k not in ("RO_TEST_BACKEND", "RO_PG_DATABASE", "RO_SERVER_MCP_INFO")}
    code = run_case(args, out, env, dr.RATHENA["login"], ids, os.path.join(work, "rathena.log"))
    return code


class Fixture(dr.RoServerFixture):
    DB = DB

    def recreate(self):
        self.psql(f"select pg_terminate_backend(pid) from pg_stat_activity where datname='{self.DB}'", "ro")
        self.psql(f"drop database if exists {self.DB}", "ro")
        self.psql(f"create database {self.DB}", "ro")


def ro_server_side(args, work):
    db_name = args.db
    Fixture.DB = db_name
    ports = {"login": args.port_base, "char": args.port_base + 1, "map": args.port_base + 2}
    if not dr.port_open(5440):
        print("ro_server: PostgreSQL not running, skipped")
        return None
    for p in ports.values():
        if dr.port_open(p):
            print(f"ro_server: port {p} in use, skipped")
            return None
    bins, why = dr.stage(os.path.join(work, "stage"))
    if bins is None:
        print(f"ro_server: {why}, skipped")
        return None
    dr.RO_SERVER.update(ports)
    server = dr.RoServerProcess(bins["ro_server"], os.path.join(work, "stage"))
    cfg = json.load(open(server.config, encoding="utf-8"))
    cfg.update({"LoginPort": ports["login"], "CharPort": ports["char"], "MapPort": ports["map"], "McpEnabled": True,
                "Database": re.sub(r"Database=[^;]*", f"Database={db_name}", cfg["Database"])})
    json.dump(cfg, open(server.config, "w", encoding="utf-8"))
    fx = Fixture()
    fx.recreate()
    server.tool("--migrate")
    ids = []
    for user, name in USERS:
        server.tool("--add-account", user, PASSWORD, "M", "99")
        server.tool("--add-char", user, name, "prontera", "156", "191")
        ids.append(int(fx.psql(f"select c.char_id from \"char\" c join account a on a.account_id=c.account_id "
                               f"where a.userid='{user}'")))
        fx.psql(f"update \"char\" set class=7, base_level=99, job_level=50, vit=99, hp=100000, max_hp=100000 "
                f"where char_id={ids[-1]}")
    env = {**os.environ, "RO_TEST_BACKEND": "postgres", "RO_PG_DATABASE": db_name, "RO_SERVER_MCP_INFO": cfg["McpInfoFile"]}
    try:
        server.start()
        return run_case(args, os.path.join(work, "ro_server"), env, ports["login"], ids,
                        os.path.join(work, "ro_server.log"))
    finally:
        server.stop()


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--client", default=os.path.join(dr.ROOT, "dist", "ro_client" + dr.EXE))
    ap.add_argument("--steps", default="shop,kafra,party,trade,vending")
    ap.add_argument("--port-base", type=int, default=int(os.environ.get("RO_G6_PORT_BASE", "7990")))
    ap.add_argument("--db", default=DB, help="ro_server's database, dropped and made again (default ro_m43)")
    ap.add_argument("--only", choices=("rathena", "ro_server"))
    ap.add_argument("--compare-only")
    args = ap.parse_args()
    steps = ["login"] + args.steps.split(",")
    if args.compare_only:
        compare(args.compare_only, steps)
        print(f"compared; see {os.path.join(args.compare_only, 'compare.md')}")
        return 0
    if not os.path.exists(args.client):
        print(f"SKIP no ro_client at {args.client}")
        return dr.SKIP
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "m43", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    codes = {}
    if args.only in (None, "rathena"):
        codes["rathena"] = rathena_side(args, work)
    if args.only in (None, "ro_server"):
        codes["ro_server"] = ro_server_side(args, work)
    compare(work, steps)
    ran = {k: v for k, v in codes.items() if v is not None}
    if not ran:
        print("SKIP neither side ran")
        return dr.SKIP
    restored = all(json.load(open(os.path.join(work, k, "report.json"), encoding="utf-8")).get("restored_equal")
                   for k in ran if os.path.exists(os.path.join(work, k, "report.json")))
    line = f"{', '.join(f'{k} exit {v}' for k, v in codes.items())}; restored {restored}; see {work}\\compare.md"
    if all(v == 0 for v in ran.values()) and restored:
        print("PASS " + line)
        return 0
    print("FAIL " + line)
    return 1


if __name__ == "__main__":
    sys.exit(main())
