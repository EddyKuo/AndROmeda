#!/usr/bin/env python3
"""G6 (docs/2-dev/22-server/227-csharp-server-prd.md §9.6, §10 layers 6 and 7): load and chaos against a ro_server this
script starts and stops itself, driven by the headless bots of ro_server/tools/RoServer.Bot.

ro_server is started from a copy of its build output (diff_run.stage) with the server MCP on, ports 7980-7982 and
its own database ro_load (made here; accounts g6bot1..N with group 99 so @warp works). Then ro_bot runs:

  ramp    one bot every 50 ms until all are in game (each makes a novice on first use)
  load    --load-seconds of walking, chatting, attacking and time requests on prt_fild08
  chaos   --chaos-seconds of random disconnects, @warp with the connection dropped during the map change, and
          relog storms (every bot drops at once); then every bot must be back in game within --settle-seconds

Pass conditions (PRD §10 layer 6: map loop p95 <= 50 ms, nobody kicked, memory not growing; layer 7: the broken
connections are dropped and the others are not affected):
  - every bot reached the map, none dropped during load, all back after chaos
  - worst map loop p95 <= --p95-ms (50) and p99 <= --p99-ms (100; p99 is not in the PRD, inference) in both phases
  - live heap (MCP gc_heap collect: a full compacting GC, then the heap size) when the chaos phase ends at most
    --live-growth-pct (10) above the one when it starts: both with every bot in game, so a leak per relog shows
    here. The working set (median of the last quarter of the samples against the second quarter) is printed and
    only fails the gate (--growth-pct, 25) when the live heap could not be read: with ~500 MB of game data the GC
    lets dead gen2 objects pile up for minutes before a gen2 collection, so the working set grows by a third
    during relog storms without any leak (2026-12-12, 500 bots: live heap +1.6%, working set +37%)
  - list_sessions counts every bot once after chaos, and 0 after the bots stopped (no ghost sessions)
  - the ro_server log has no failed job or timer, no unhandled exception and no cross-actor wait
  - ro_server is still running at the end

The numbers are compared with "g6" in tools/gate/baseline.json ("g6_<bots>" for another --bots, e.g. g6_500) and
printed; --update-baseline writes them. The gate runs 50 bots; 200 and 500 are run by hand (docs/4-status/43-testing/439-ro-server-local-gates.md).

  python ro_server/tools/gate/g6_load.py [--bots 50] [--load-seconds 120] [--chaos-seconds 90] [--work DIR]

Exit: 0 passed, 1 failed, 3 skipped (nothing built, PostgreSQL not running, a port in use).
"""
import argparse
import datetime
import json
import os
import re
import shutil
import statistics
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402
from g4_mcp import Mcp, ok  # noqa: E402

PORTS = {"login": 7980, "char": 7981, "map": 7982}
DB = "ro_load"
PREFIX = "g6bot"
BASELINE = os.path.join(HERE, "baseline.json")

# Lines of the ro_server log that fail the gate (MapActor.FaultLog, cross-actor waits, crashes).
BAD_LINES = [
    ("job or timer failed", re.compile(r"^map \S+: .+ failed: ")),
    ("cross-actor wait", re.compile(r"cross-actor")),
    ("unhandled exception", re.compile(r"Unhandled exception", re.I)),
]


class LoadFixture(dr.RoServerFixture):
    DB = DB


def watch_live_heap(bot_log, info_file, proc, live):
    """Reads the live heap (gc_heap collect) in the bots' holds (--hold-seconds) before and after the chaos phase."""
    marks = (("load done:", "chaos_start"), ("chaos done:", "chaos_end"))
    try:
        mcp = None
        while proc.poll() is None and len(live) < 2:
            text = open(bot_log, encoding="utf-8", errors="replace").read() if os.path.exists(bot_log) else ""
            for line, key in marks:
                if line in text and key not in live:
                    mcp = mcp or Mcp(info_file)
                    res = mcp.call("gc_heap", level="admin", collect=True)
                    live[key] = (res.get("value") or {}).get("liveMb")
            time.sleep(0.5)
    except Exception as e:  # reported as a note; the working set check applies then
        live["error"] = f"{type(e).__name__}: {e}"


def quartile_growth(samples):
    """Median working set of the last quarter against the second quarter, in percent; None with too few samples."""
    mb = [s["mb"] for s in samples]
    if len(mb) < 8:
        return None
    q = len(mb) // 4
    second, last = statistics.median(mb[q:2 * q]), statistics.median(mb[-q:])
    return round((last - second) / second * 100, 1) if second else None


def worst(loop, key):
    return max((m.get(key, 0) for m in loop or []), default=None)


# boss55: MVP Golden Thief Bug (no slaves) and the mini-bosses of the early fields, all walking (rathena db/re/mob_db.yml)
BOSSES = ["1086", "1090", "1088", "1093", "1091", "1089"]


def spawn_bosses(mcp_info, count):
    """count one-time bosses at random cells of prt_fild08, through the server MCP (spawn_monster)."""
    deadline = time.time() + 60
    while not os.path.exists(mcp_info) and time.time() < deadline:
        time.sleep(0.5)
    mcp = Mcp(mcp_info)
    for i in range(count):
        res = mcp.call("spawn_monster", map="prt_fild08", monster=BOSSES[i % len(BOSSES)], x=0, y=0, amount=1)
        if not ok(res):
            raise RuntimeError(f"spawn_monster: {res}")
    print(f"spawned {count} bosses on prt_fild08", flush=True)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--bots", type=int, default=50)
    ap.add_argument("--load-seconds", type=int, default=120)
    ap.add_argument("--chaos-seconds", type=int, default=90)
    ap.add_argument("--storms", type=int, default=2)
    ap.add_argument("--disconnect-pct", default="2")
    ap.add_argument("--warpkill-pct", default="2")
    ap.add_argument("--p95-ms", type=float, default=50)
    ap.add_argument("--p99-ms", type=float, default=100)
    ap.add_argument("--growth-pct", type=float, default=25)
    ap.add_argument("--live-growth-pct", type=float, default=10)
    ap.add_argument("--update-baseline", action="store_true")
    ap.add_argument("--port-base", type=int, default=int(os.environ.get("RO_G6_PORT_BASE", "7980")),
                    help="login port; char and map follow (default 7980, or $RO_G6_PORT_BASE: gate.ps1 passes no arguments)")
    ap.add_argument("--db", default=DB, help=f"database (default {DB}); made on first use")
    ap.add_argument("--server-root", help="another checkout whose build (build/ro_server/bin/<project>/$RO_DIFF_CONFIG) and "
                    "ro_server/ folder run the server, to compare two commits with the same bots; ro_bot stays this tree's")
    ap.add_argument("--bosses", type=int, default=0,
                    help="spawn this many bosses (MVP Golden Thief Bug and mini-bosses, one-time) on prt_fild08 before the "
                         "bots come, so the map-wide boss marks have something to send (boss55)")
    ap.add_argument("--no-boss-marks", action="store_true",
                    help="MinimapBossMarks off (rathena's behaviour), to measure the boss marks against it")
    args = ap.parse_args()
    bot_src = os.path.join(dr.BIN, "RoServer.Bot", "Debug", "net10.0")
    LoadFixture.DB = args.db
    if args.server_root:
        dr.BIN = os.path.join(os.path.abspath(args.server_root), "build", "ro_server", "bin")
        dr.SERVER_CWD = os.path.join(os.path.abspath(args.server_root), "ro_server")
    PORTS.update({"login": args.port_base, "char": args.port_base + 1, "map": args.port_base + 2})
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "g6", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    if not dr.port_open(5440):
        print("SKIP ro_server's PostgreSQL is not running (docker compose -f ro_server/docker/compose.yml up -d)")
        return dr.SKIP
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    if not os.path.exists(os.path.join(bot_src, "ro_bot" + dr.EXE)):
        print(f"SKIP RoServer.Bot is not built ({bot_src})")
        return dr.SKIP
    shutil.copytree(bot_src, os.path.join(work, "bin", "RoServer.Bot"), dirs_exist_ok=True)
    bot = os.path.join(work, "bin", "RoServer.Bot", "ro_bot" + dr.EXE)
    for p in PORTS.values():
        if dr.port_open(p):
            print(f"SKIP port {p} is already in use (another G6 run?)")
            return dr.SKIP

    dr.RO_SERVER.update(PORTS)
    server = dr.RoServerProcess(bins["ro_server"], work)
    cfg = json.load(open(server.config, encoding="utf-8"))
    cfg.update({"LoginPort": PORTS["login"], "CharPort": PORTS["char"], "MapPort": PORTS["map"], "McpEnabled": True,
                "Database": re.sub(r"Database=[^;]*", f"Database={args.db}", cfg["Database"]),
                # the server's own default (diff_run turns it off for the rathena comparisons)
                "MinimapBossMarks": not args.no_boss_marks})
    json.dump(cfg, open(server.config, "w", encoding="utf-8"))
    problems, notes = [], []
    report, alive, sessions_after = None, False, None
    started = time.time()
    try:
        LoadFixture().ensure_database()
        server.tool("--migrate")
        print(server.tool("--add-accounts", PREFIX, str(args.bots), "secret", "99", "1000").strip(), flush=True)
        server.start()
        if args.bosses > 0:
            spawn_bosses(cfg["McpInfoFile"], args.bosses)
        report_path = os.path.join(work, "bots.json")
        bot_log = os.path.join(work, "bots.log")
        cmd = [bot, "--port", str(PORTS["login"]), "--bots", str(args.bots), "--prefix", PREFIX, "--duration", str(args.load_seconds),
               "--chaos-seconds", str(args.chaos_seconds), "--storms", str(args.storms), "--disconnect-pct", args.disconnect_pct,
               "--warpkill-pct", args.warpkill_pct, "--mcp-info", cfg["McpInfoFile"], "--json", report_path, "--hold-seconds", "10",
               "--lengths", os.path.join(dr.ROOT, "protocol", "packet_lengths_20260219.txt")]
        timeout = 120 + args.load_seconds + args.chaos_seconds + 90 + 120
        live = {}
        with open(bot_log, "w", encoding="utf-8") as out:
            proc = subprocess.Popen(cmd, cwd=work, stdout=out, stderr=subprocess.STDOUT)
            watcher = threading.Thread(target=watch_live_heap, args=(bot_log, cfg["McpInfoFile"], proc, live), daemon=True)
            watcher.start()
            try:
                proc.wait(timeout=timeout)
            except subprocess.TimeoutExpired:
                proc.kill()
                raise
            done = proc
            watcher.join(30)
        dr.log(f"ro_bot exit {done.returncode}; log {bot_log}")
        if os.path.exists(report_path):
            report = json.load(open(report_path, encoding="utf-8"))
        else:
            problems.append(f"ro_bot wrote no report (exit {done.returncode}, see {bot_log})")
        time.sleep(5)
        mcp = Mcp(cfg["McpInfoFile"])
        sessions_after = len(mcp.call("list_sessions", level="observe").get("value") or [])
        alive = server.proc.poll() is None
    except Exception as e:  # a crash is a failed gate, with the reason
        problems.append(f"{type(e).__name__}: {e}")
    finally:
        if server.proc is not None:
            alive = alive and server.proc.poll() is None
        server.stop()

    numbers = {}
    if report:
        n = report["bots"]
        numbers.update(bots=n, in_game=report["in_game"], still_in=report["still_in"])
        if report["in_game"] != n:
            problems.append(f"{n - report['in_game']} of {n} bots did not reach the map: "
                            + "; ".join(sorted({e['error'][:100] for e in report.get('errors', [])}))[:300])
        if report["still_in"] != n:
            problems.append(f"{n - report['still_in']} bots dropped out during the load phase")
        loop = report.get("map_loop")
        if loop is None:
            problems.append(f"map loop not read: {report.get('map_loop_error')}")
        numbers.update(load_p95_ms=worst(loop, "p95Ms"), load_p99_ms=worst(loop, "p99Ms"), load_max_ms=worst(loop, "maxMs"))
        chaos = report.get("chaos") or {}
        if args.chaos_seconds > 0:
            cl = chaos.get("map_loop")
            numbers.update(chaos_p95_ms=worst(cl, "p95Ms"), chaos_p99_ms=worst(cl, "p99Ms"), drops=chaos.get("drops"),
                           settled_in_game=chaos.get("settled_in_game"), settle_seconds=chaos.get("settle_seconds"), sessions=chaos.get("sessions"))
            if chaos.get("settled_in_game") != n:
                problems.append(f"after chaos {chaos.get('settled_in_game')}/{n} bots back in game within the settle time")
            if chaos.get("sessions") != n:
                problems.append(f"after chaos the server lists {chaos.get('sessions')} sessions for {n} bots")
            if not chaos.get("drops"):
                problems.append("the chaos phase dropped no connection")
        for phase in ("load", "chaos"):
            p95, p99 = numbers.get(f"{phase}_p95_ms"), numbers.get(f"{phase}_p99_ms")
            if p95 is not None and p95 > args.p95_ms:
                problems.append(f"{phase}: worst map loop p95 {p95} ms > {args.p95_ms} ms")
            if p99 is not None and p99 > args.p99_ms:
                problems.append(f"{phase}: worst map loop p99 {p99} ms > {args.p99_ms} ms")
        growth = quartile_growth(report.get("memory_mb") or [])
        mem = [s["mb"] for s in report.get("memory_mb") or []]
        numbers.update(memory_growth_pct=growth, working_set_mb_max=max(mem) if mem else None, rt=report.get("round_trips"))
        before, after = live.get("chaos_start"), live.get("chaos_end")
        live_growth = round((after - before) * 100 / before, 1) if before and after else None
        numbers.update(live_heap_mb_before=before, live_heap_mb_after=after, live_growth_pct=live_growth)
        if live.get("error"):
            notes.append(f"live heap not read: {live['error']}")
        if live_growth is not None:
            if live_growth > args.live_growth_pct:
                problems.append(f"live heap grew {live_growth}% over the chaos phase ({before} -> {after} MB) > {args.live_growth_pct}%")
            if growth is not None and growth > args.growth_pct:
                notes.append(f"working set grew {growth}% (not a failure: the live heap grew {live_growth}%)")
        elif args.chaos_seconds > 0 and growth is None:
            notes.append("too few memory samples for the growth check")
        elif growth is not None and growth > args.growth_pct:
            problems.append(f"server working set grew {growth}% (second to last quarter of the run) > {args.growth_pct}%")
    numbers["sessions_after_stop"] = sessions_after
    if sessions_after not in (0, None):
        problems.append(f"{sessions_after} sessions left 5 s after every bot stopped")
    if report and not alive:
        problems.append("ro_server was not running at the end")

    bad = {name: 0 for name, _ in BAD_LINES}
    first_bad = {}
    if os.path.exists(server.log):
        with open(server.log, encoding="utf-8", errors="replace") as f:
            for line in f:
                for name, rx in BAD_LINES:
                    if rx.search(line):
                        bad[name] += 1
                        first_bad.setdefault(name, line.strip()[:240])
    numbers["log"] = bad
    for name, count in bad.items():
        if count:
            problems.append(f"ro_server log: {count} x {name} (first: {first_bad[name]})")

    for s in (report or {}).get("round_trips") or []:
        if s.get("kind", s.get("Kind")) == "enter":
            numbers["enter_p95_ms"] = s.get("p95Ms", s.get("P95Ms"))
    baseline = json.load(open(BASELINE, encoding="utf-8"))
    key = "g6" if args.bots == 50 else f"g6_{args.bots}"  # 50 is the gate's run; 200 and 500 are kept apart
    old = baseline.get(key)
    keys = ("load_p95_ms", "load_p99_ms", "chaos_p95_ms", "chaos_p99_ms", "memory_growth_pct", "live_growth_pct",
            "working_set_mb_max", "settle_seconds", "enter_p95_ms")
    compare = []
    if old:
        for k in keys:
            if numbers.get(k) is not None and old.get(k) is not None:
                compare.append(f"{k} {numbers[k]} (baseline {old[k]})")
    if args.update_baseline and report:
        baseline[key] = {"recorded": datetime.date.today().isoformat(), "bots": args.bots, "load_seconds": args.load_seconds,
                          "chaos_seconds": args.chaos_seconds, **{k: numbers.get(k) for k in keys}}
        with open(BASELINE, "w", encoding="utf-8", newline="\n") as f:
            json.dump(baseline, f, indent=2, ensure_ascii=False)
            f.write("\n")
        notes.append(f"baseline {key} updated")

    with open(os.path.join(work, "g6.json"), "w", encoding="utf-8") as f:
        json.dump({"numbers": numbers, "problems": problems, "notes": notes, "baseline": old}, f, indent=1, ensure_ascii=False)
    took = round(time.time() - started)
    summary = (f"{numbers.get('bots', args.bots)} bots, load p95/p99 {numbers.get('load_p95_ms')}/{numbers.get('load_p99_ms')} ms, "
               f"chaos p95/p99 {numbers.get('chaos_p95_ms')}/{numbers.get('chaos_p99_ms')} ms, {numbers.get('drops')} drops, "
               f"memory {numbers.get('memory_growth_pct')}%, {took} s")
    for p in problems:
        dr.log(f"problem: {p}")
    for n_ in notes + compare:
        dr.log(n_)
    if problems:
        print(f"FAIL {summary}; {len(problems)} problem(s): {problems[0][:200]}; report {os.path.join(work, 'g6.json')}")
        return 1
    print(f"PASS {summary}; report {os.path.join(work, 'g6.json')}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
