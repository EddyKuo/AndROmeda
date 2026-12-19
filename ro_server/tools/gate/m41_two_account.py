#!/usr/bin/env python3
"""PRD M4-1 on ro_server: the two-client trade and party checks of tools/mcp/scenarios/two_account_case.py, with two
real ro_client windows, against a ro_server this script starts and stops itself.

ro_server is started from a copy of its build output (diff_run.stage) on --port-base (default $RO_G6_PORT_BASE or
7980) with the server MCP on and its own database ro_m41, dropped and made again on every run. Two GM accounts
(m41a, m41b, group 99: the case uses @item, @delitem, @party and @heal) each get a character, made a level 99
Knight with 99 VIT so that the case's "@heal -3000" leaves it alive, as on the rAthena test characters. Then the case runs with
the PostgreSQL test backend (RO_TEST_BACKEND=postgres, RO_PG_DATABASE=ro_m41, RO_SERVER_MCP_INFO for who is online),
and its report.json is copied next to this script's summary.

  python ro_server/tools/gate/m41_two_account.py [--client dist/ro_client.exe] [--steps trade,party] [--work DIR]

Pass: report.json "passed" (every check true, no step error) and "restored_equal" (both characters read back
equal to the snapshot taken before). Exit: 0 passed, 1 failed, 3 skipped (nothing built, no client, PostgreSQL not
running, a port in use).
"""
import argparse
import datetime
import json
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

DB = "ro_m41"
PASSWORD = "tester"
USERS = [("m41a", "m41_alpha"), ("m41b", "m41_beta")]


class Fixture(dr.RoServerFixture):
    DB = DB

    def recreate(self):
        self.psql(f"select pg_terminate_backend(pid) from pg_stat_activity where datname='{DB}'", "ro")
        self.psql(f"drop database if exists {DB}", "ro")
        self.psql(f"create database {DB}", "ro")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--client", default=os.path.join(dr.ROOT, "dist", "ro_client" + dr.EXE))
    ap.add_argument("--steps", default="trade,party")
    ap.add_argument("--port-base", type=int, default=int(os.environ.get("RO_G6_PORT_BASE", "7980")))
    args = ap.parse_args()
    ports = {"login": args.port_base, "char": args.port_base + 1, "map": args.port_base + 2}
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "m41", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    if not os.path.exists(args.client):
        print(f"SKIP no ro_client at {args.client}")
        return dr.SKIP
    if not dr.port_open(5440):
        print("SKIP ro_server's PostgreSQL is not running (docker compose -f ro_server/docker/compose.yml up -d)")
        return dr.SKIP
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    for p in ports.values():
        if dr.port_open(p):
            print(f"SKIP port {p} is already in use")
            return dr.SKIP

    dr.RO_SERVER.update(ports)
    server = dr.RoServerProcess(bins["ro_server"], work)
    cfg = json.load(open(server.config, encoding="utf-8"))
    cfg.update({"LoginPort": ports["login"], "CharPort": ports["char"], "MapPort": ports["map"], "McpEnabled": True,
                "Database": re.sub(r"Database=[^;]*", f"Database={DB}", cfg["Database"])})
    json.dump(cfg, open(server.config, "w", encoding="utf-8"))
    fx = Fixture()
    fx.recreate()
    server.tool("--migrate")
    ids = []
    for user, name in USERS:
        server.tool("--add-account", user, PASSWORD, "M", "99")
        server.tool("--add-char", user, name, "prontera", "156", "191")
        ids.append(int(fx.psql(f"select c.char_id from \"char\" c join account a on a.account_id=c.account_id where a.userid='{user}'")))
        # the party step runs "@heal -3000" and expects about 3000 HP gone, as on the rAthena test characters
        # (skilltest3/4): a level 99 Knight with 99 VIT (status_calc_pc sets max HP and caps HP when it logs in)
        fx.psql(f"update \"char\" set class=7, base_level=99, job_level=50, vit=99, hp=100000, max_hp=100000 where char_id={ids[-1]}")
    out = os.path.join(work, "two_account")
    env = {**os.environ, "RO_TEST_BACKEND": "postgres", "RO_PG_DATABASE": DB, "RO_SERVER_MCP_INFO": cfg["McpInfoFile"]}
    case = os.path.join(dr.ROOT, "tools", "mcp", "scenarios", "two_account_case.py")
    cmd = [sys.executable, case, "--client", args.client, "--cwd", dr.ROOT, "--out", out, "--port", str(ports["login"]),
           "--a-user", USERS[0][0], "--a-char-id", str(ids[0]), "--b-user", USERS[1][0], "--b-char-id", str(ids[1]),
           "--password", PASSWORD, "--steps", args.steps]
    log = os.path.join(work, "two_account.log")
    try:
        server.start()
        with open(log, "w", encoding="utf-8") as f:
            done = subprocess.run(cmd, cwd=dr.ROOT, env=env, stdout=f, stderr=subprocess.STDOUT, timeout=900)
    finally:
        server.stop()
    report_path = os.path.join(out, "report.json")
    if not os.path.exists(report_path):
        print(f"FAIL two_account_case.py wrote no report (exit {done.returncode}); see {log}")
        return 1
    report = json.load(open(report_path, encoding="utf-8"))
    checks = report.get("checks", {})
    failed = [k for k, v in checks.items() if not v]
    summary = {"at": datetime.datetime.now().isoformat(timespec="seconds"), "ports": ports, "chars": ids,
               "checks": len(checks), "failed": failed, "errors": report.get("errors", []),
               "passed": report.get("passed"), "restored_equal": report.get("restored_equal"),
               "restored_matches": report.get("restored_matches"), "report": report_path}
    with open(os.path.join(work, "m41-summary.json"), "w", encoding="utf-8") as f:
        json.dump(summary, f, indent=1, ensure_ascii=False)
    line = (f"{len(checks) - len(failed)}/{len(checks)} checks, errors {len(summary['errors'])}, "
            f"restored_equal {summary['restored_equal']}; report {report_path}")
    if summary["passed"] and summary["restored_equal"]:
        print("PASS " + line)
        return 0
    print("FAIL " + line + (f"; failed: {', '.join(failed)}" if failed else "") + (f"; {summary['errors'][:2]}" if summary["errors"] else ""))
    return 1


if __name__ == "__main__":
    sys.exit(main())
