#!/usr/bin/env python3
"""G6 reference run (docs/4-status/43-testing/439-ro-server-local-gates.md "G6、G-S4"): the same RoServer.Bot load and chaos as g6_load.py, but
against the conformance rathena (ro_server/docker/compose.conformance.yml, ports 16900/16121/15121, a throw-away
MariaDB), so the client-side round trips and the connect / relog results can be put next to ro_server's.

rathena has no map loop metric (the server MCP is ro_server's), so the comparison is what the bots measure: round
trips per request kind, how many reached the map and came back after chaos, plus the container's CPU and memory
from docker stats. Accounts g6bot1..N (password secret, group 99 so @warp works) are inserted into the
conformance database; the first login of each makes a novice, as on ro_server.

  python ro_server/tools/gate/g6_rathena.py [--bots 50] [--load-seconds 120] [--chaos-seconds 90] [--work DIR] [--down]

Nothing here is a gate: it prints the numbers and writes rathena.json in the work directory. Exit 0 when the bots
ran, 3 when the conformance rathena could not be started.
"""
import argparse
import datetime
import json
import os
import shutil
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402
import conformance  # noqa: E402

COMPOSE = os.path.join(dr.SERVER, "docker", "compose.conformance.yml")
LOGIN, CHAR, MAP = 16900, 16121, 15121  # the servers announce 6121 / 5121 (inside docker): the bots use these
PREFIX = "g6bot"
FIRST_AID = 2100000  # far above main.sql's and the test accounts' ids


def compose(*args, check=True):
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    return subprocess.run(["docker", "compose", "-f", COMPOSE, *args], capture_output=True, text=True, env=env,
                          encoding="utf-8", errors="replace", check=check)


def sql(statement):
    r = compose("exec", "-T", "db", "mariadb", "-uragnarok", "-pragnarok", "ragnarok", "-N", "-e", statement)
    return r.stdout.strip()


class Db:
    """The .sql() shape conformance.ensure_rathena_tester4 expects."""
    @staticmethod
    def sql(statement):
        return sql(statement)


def container_id():
    return compose("ps", "-q", "rathena").stdout.strip()


def stats_sampler(cid, samples, stop):
    while not stop.is_set():
        r = subprocess.run(["docker", "stats", "--no-stream", "--format", "{{.CPUPerc}}|{{.MemUsage}}", cid],
                           capture_output=True, text=True)
        if r.returncode == 0 and "|" in r.stdout:
            cpu, mem = r.stdout.strip().split("|", 1)
            used = mem.split("/")[0].strip()
            mb = float(used[:-3]) * (1024 if used.endswith("GiB") else 1) if used[-3:] in ("MiB", "GiB") else None
            samples.append({"t": round(time.time(), 1), "cpu": float(cpu.rstrip("%") or 0), "mb": mb})
        stop.wait(5)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--work")
    ap.add_argument("--bots", type=int, default=50)
    ap.add_argument("--load-seconds", type=int, default=120)
    ap.add_argument("--chaos-seconds", type=int, default=90)
    ap.add_argument("--storms", type=int, default=2)
    ap.add_argument("--disconnect-pct", default="2")
    ap.add_argument("--warpkill-pct", default="2")
    ap.add_argument("--down", action="store_true", help="stop the conformance rathena afterwards")
    args = ap.parse_args()

    work = args.work or os.path.join(dr.ROOT, "build", "gate", "g6-rathena")
    os.makedirs(work, exist_ok=True)
    bot_src = os.path.join(dr.BIN, "RoServer.Bot", "Debug", "net10.0")
    if not os.path.exists(os.path.join(bot_src, "ro_bot" + dr.EXE)):
        print(f"SKIP RoServer.Bot is not built ({bot_src})")
        return 3
    shutil.copytree(bot_src, os.path.join(work, "bin", "RoServer.Bot"), dirs_exist_ok=True)  # a rebuild meanwhile is fine
    bot = os.path.join(work, "bin", "RoServer.Bot", "ro_bot" + dr.EXE)

    if not (dr.port_open(LOGIN) and dr.port_open(MAP)):
        dr.log("conformance rathena: docker compose up (cold start loads the whole npc tree, a few minutes)")
        compose("up", "-d")
        if not (dr.wait_port(LOGIN, 600) and dr.wait_port(MAP, 900)):
            print("SKIP the conformance rathena did not open its ports")
            return 3
    # Make tester4's character (char_id 150003) before the bots make theirs, or a bot takes the id and G-S3 on this
    # database cannot log in (2026-12-12); the bots' rows are removed again at the end.
    conformance.ensure_rathena_tester4(Db())
    values = ",".join(f"({FIRST_AID + i}, '{PREFIX}{i + 1}', 'secret', 'M', '{PREFIX}{i + 1}@localhost', 99)" for i in range(args.bots))
    sql(f"insert ignore into login (account_id, userid, user_pass, sex, email, group_id) values {values}")
    dr.log(f"accounts {PREFIX}1..{args.bots}: {sql(f'select count(*) from login where userid like {chr(39)}{PREFIX}%{chr(39)}')} in the conformance database")

    cid = container_id()
    samples, stop = [], threading.Event()
    sampler = threading.Thread(target=stats_sampler, args=(cid, samples, stop), daemon=True)
    sampler.start()
    report_path = os.path.join(work, "bots.json")
    cmd = [bot, "--port", str(LOGIN), "--char-port", str(CHAR), "--map-port", str(MAP), "--bots", str(args.bots), "--prefix", PREFIX, "--duration", str(args.load_seconds),
           "--chaos-seconds", str(args.chaos_seconds), "--storms", str(args.storms), "--disconnect-pct", args.disconnect_pct,
           "--warpkill-pct", args.warpkill_pct, "--mcp-info", os.path.join(work, "no-mcp.json"), "--json", report_path,
           "--lengths", os.path.join(dr.ROOT, "protocol", "packet_lengths_20260219.txt")]
    started = time.time()
    with open(os.path.join(work, "bots.log"), "w", encoding="utf-8") as out:
        done = subprocess.run(cmd, cwd=work, stdout=out, stderr=subprocess.STDOUT,
                              timeout=120 + args.load_seconds + args.chaos_seconds + 90 + 120)
    stop.set()
    sampler.join(10)
    report = json.load(open(report_path, encoding="utf-8")) if os.path.exists(report_path) else {}
    mem = [s["mb"] for s in samples if s["mb"] is not None]
    cpu = [s["cpu"] for s in samples]
    result = {
        "at": datetime.datetime.now().isoformat(timespec="seconds"), "bots": args.bots, "bot_exit": done.returncode,
        "seconds": round(time.time() - started), "in_game": report.get("in_game"), "still_in": report.get("still_in"),
        "round_trips": report.get("round_trips"), "chaos": {k: v for k, v in (report.get("chaos") or {}).items() if k != "map_loop"},
        "container_mb_max": max(mem, default=None), "container_cpu_pct_mean": round(sum(cpu) / len(cpu), 1) if cpu else None,
        "container_cpu_pct_max": max(cpu, default=None), "samples": samples,
    }
    json.dump(result, open(os.path.join(work, "rathena.json"), "w", encoding="utf-8"), indent=2)
    print(f"rathena {args.bots} bots: bot exit {done.returncode}, in game {result['in_game']}, still in {result['still_in']}, "
          f"chaos drops {result['chaos'].get('drops')}, back {result['chaos'].get('settled_in_game')}")
    for s in result["round_trips"] or []:
        print(f"  {s.get('kind', s.get('Kind')):<20} p95 {s.get('p95Ms', s.get('P95Ms'))} p99 {s.get('p99Ms', s.get('P99Ms'))} ms")
    print(f"container: memory max {result['container_mb_max']} MB, CPU mean {result['container_cpu_pct_mean']}% max {result['container_cpu_pct_max']}%")
    for table in ("`char`", "login"):
        sql(f"delete from {table} where account_id >= {FIRST_AID}")
    if args.down:
        compose("down", check=False)
    return 0


if __name__ == "__main__":
    sys.exit(main())
