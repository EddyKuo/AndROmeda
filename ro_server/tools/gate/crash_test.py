#!/usr/bin/env python3
"""Crash test (PRD M4-2, §3.2 #8, D5): kill ro_server hard while two characters trade, store, vend, mail and walk,
restart it and check that no item was duplicated or lost.

ro_server is started from a copy of its build output (diff_run.stage) on --port-base (default $RO_G6_PORT_BASE or 7980)
with its own database ro_crash, dropped and made again on every run. Two GM accounts (crash1, crash2, group 99, for
@storage) each get a novice at prontera --x,--y (default 156,77) and one cell east with the start items and --potions
Red Potions. Then, once per entry of --kills:

  1. start ro_server and `ro_diff economy` (tools/RoServer.Diff/Economy.cs): both become level 99 merchants with a
     cart (@job, @blvl, @allskill, @cart, @zeny); A gives B a few potions by trade, B puts some into storage and takes
     some back, A puts some into the cart, opens a vending shop (MC_VENDING) and B buys part of it, A closes the shop
     and takes the rest back, A mails B a few as an attachment and B takes every attachment in the box, A walks 3
     cells away and back; then the other way round (--steps picks the steps)
  2. kill ro_server, one way per entry of --kills:
     - "time": after the driver has finished --min-steps steps, wait a random 0..--jitter seconds and kill it from
       outside (TerminateProcess / SIGKILL: no shutdown save)
     - trade, storage, vend, mail-send, mail-take: the driver arms MCP fault_inject db_kill right before that write
       in round 0 or 1, so ro_server kills itself with the transaction written and not committed ("kill before
       commit", PRD §10 layer 7; ro_server runs with McpEnabled and McpDbTools for this)
  3. with the server dead, read the database: the potions in both inventories, carts, storages and the attachments
     of mails sent by or to them must add up to 2 x --potions, and each start item must still be there exactly once

The economy writes (trade, storage, vending, mail) are committed in the same transaction for both sides as they happen (PRD §3.2 #8,
D5), so nothing of them may be lost or doubled; only what the autosave writes (position, HP, ...) may go back to the
last save, which rAthena's autosave also allows (map_athena.conf autosave_time). Positions are reported, not checked.

One cycle per entry of --kills (default: each commit point once, then two time kills). After the cycles ro_server is
started once more, the driver runs a short round (the saved state loads and trades
again) and the totals are checked a last time. The ro_server logs must have no unhandled exception.

  python ro_server/tools/gate/crash_test.py [--kills vend,mail-send,mail-take,trade,storage,time,time] [--potions 100]
                                            [--min-steps 6] [--jitter 8] [--work DIR] [--steps trade,storage,vend,mail,walk]
                                            [--x 156 --y 77]

prontera 156,77 is on the south street, more than min_npc_vendchat_distance (3) from every NPC: MC_VENDING fails
next to one (npc_isnear, rathena skill.cpp:912, player.conf:191), and the old spot 156,191 is 3 cells from ro_server's greeter NPC at 153,188.

Writes crash-test.json and crash-test.md to the work folder. Exit: 0 passed, 1 failed, 3 skipped (not built, PostgreSQL
not running, a port in use).
"""
import argparse
import datetime
import json
import os
import random
import re
import shutil
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

DB = "ro_crash"
USERS = [("crash1", "crash_a"), ("crash2", "crash_b")]
PASSWORD = "secret"
POTION = 501  # Red Potion
START_ITEMS = (1201, 2301)  # Knife, Cotton Shirt: --add-char's start items


class CrashFixture(dr.RoServerFixture):
    DB = DB

    def recreate(self):
        self.psql(f"select pg_terminate_backend(pid) from pg_stat_activity where datname='{DB}'", "ro")
        self.psql(f"drop database if exists {DB}", "ro")
        self.psql(f"create database {DB}", "ro")


def owned(chars, accounts):
    """The item rows the two characters own: inventory and cart, the accounts' storage and the attachments (container
    4, MarketStore.MailContainer) of mails sent by or to them."""
    c, a = ",".join(map(str, chars)), ",".join(map(str, accounts))
    return (f"(i.char_id in ({c}) and i.container in (0,1)) or (i.account_id in ({a}) and i.container=2) "
            f"or (i.container=4 and i.mail_id in (select id from mail where send_id in ({c}) or dest_id in ({c})))")


def totals(fx, chars, accounts):
    """{nameid: amount} over the characters' inventory and cart, the accounts' storage and the mail attachments."""
    rows = fx.psql(f"select i.nameid, sum(i.amount), count(*) from item i where {owned(chars, accounts)} group by i.nameid")
    out = {}
    for line in rows.splitlines():
        n, a, c = (int(v) for v in line.split("|"))
        out[n] = (a, c)
    return out


def where(fx, chars):
    rows = fx.psql(f"select name, last_map, last_x, last_y from \"char\" where char_id in ({','.join(map(str, chars))}) order by name")
    return [line.split("|") for line in rows.splitlines()]


def read_steps(path):
    steps = []
    if os.path.exists(path):
        for line in open(path, encoding="utf-8", errors="replace"):
            line = line.strip()
            if line.startswith("{"):
                try:
                    steps.append(json.loads(line))
                except json.JSONDecodeError:
                    pass
    return steps


def finished(path):
    """The driver's finished steps so far (not the end line, not the db_kill arming)."""
    return [s for s in read_steps(path) if s.get("step") not in ("end", "armed")]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--kills", default="vend,mail-send,mail-take,trade,storage,time,time",
                    help="one cycle per entry: time (killed from outside) or the write to kill before (Economy.cs KillPlan)")
    ap.add_argument("--potions", type=int, default=100)
    ap.add_argument("--min-steps", type=int, default=6, help="driver steps (trade, storage, walk) before the kill")
    ap.add_argument("--jitter", type=float, default=8, help="extra random seconds before the kill")
    ap.add_argument("--seed", type=int, default=int(time.time()))
    ap.add_argument("--port-base", type=int, default=int(os.environ.get("RO_G6_PORT_BASE", "7980")))
    ap.add_argument("--steps", default="trade,storage,vend,mail,walk", help="the driver's steps (Economy.cs)")
    ap.add_argument("--x", type=int, default=156, help="where A stands on prontera; B stands one cell east")
    ap.add_argument("--y", type=int, default=77)
    args = ap.parse_args()
    kills = [k.strip() for k in args.kills.split(",") if k.strip()]
    known = {"time", "trade", "storage", "vend", "mail-send", "mail-take"}
    if any(k not in known for k in kills):
        ap.error(f"--kills: {', '.join(sorted(known))}")
    rng = random.Random(args.seed)
    ports = {"login": args.port_base, "char": args.port_base + 1, "map": args.port_base + 2}
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "crash", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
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
    cfg.update({"LoginPort": ports["login"], "CharPort": ports["char"], "MapPort": ports["map"],
                "Database": re.sub(r"Database=[^;]*", f"Database={DB}", cfg["Database"]),
                "McpEnabled": True, "McpDbTools": True})  # fault_inject db_kill
    json.dump(cfg, open(server.config, "w", encoding="utf-8"))
    fx = CrashFixture()
    problems, cycles = [], []
    print(f"crash test: kills {','.join(kills)}, seed {args.seed}, work {work}", flush=True)
    fx.recreate()
    server.tool("--migrate")
    chars, accounts = [], []
    for n, (user, name) in enumerate(USERS):
        server.tool("--add-account", user, PASSWORD, "M", "99")
        server.tool("--add-char", user, name, "prontera", str(args.x + n), str(args.y))
        aid, cid = (int(v) for v in fx.psql(f"select a.account_id, c.char_id from account a join \"char\" c on c.account_id=a.account_id where a.userid='{user}'").split("|"))
        accounts.append(aid)
        chars.append(cid)
        fx.psql(f"insert into item (container, char_id, nameid, amount, identify) values (0, {cid}, {POTION}, {args.potions}, true)")
    want = {POTION: 2 * args.potions, **{i: 2 for i in START_ITEMS}}

    def check(label):
        have = totals(fx, chars, accounts)
        bad = [f"item {n}: {have.get(n, (0, 0))[0]} in the database, want {w}" for n, w in want.items() if have.get(n, (0, 0))[0] != w]
        bad += [f"item {n}: {c} rows for {a} start items" for n, (a, c) in have.items() if n in START_ITEMS and c != a]
        bad += [f"item {n} was not there before" for n in have if n not in want]
        split = fx.psql(f"select coalesce(c.name, 'mail/storage'), i.container, sum(i.amount) from item i left join \"char\" c on c.char_id=i.char_id "
                        f"where i.nameid={POTION} and ({owned(chars, accounts)}) "
                        f"group by 1, i.container order by 1, 2")
        for b in bad:
            problems.append(f"{label}: {b}")
        return {"ok": not bad, "potions": have.get(POTION, (0, 0))[0], "split": split.replace("\n", "; "), "positions": where(fx, chars)}

    driver = bins["ro_diff"]
    lengths = os.path.join(dr.ROOT, "protocol", "packet_lengths_20260219.txt")

    def run_driver(log_path, seconds, seed, kill=None):
        out = open(log_path, "w", encoding="utf-8")
        err = open(log_path + ".err", "w", encoding="utf-8")
        cmd = [driver, "economy", "--users", ",".join(u for u, _ in USERS), "--steps", args.steps,
               "--password", PASSWORD, "--port", str(ports["login"]),
               "--item", str(POTION), "--seconds", str(seconds), "--seed", str(seed), "--lengths", lengths]
        if kill:
            cmd += ["--kill-in", kill[0], "--kill-round", str(kill[1]), "--mcp-info", cfg["McpInfoFile"]]
        return subprocess.Popen(cmd, cwd=work, stdout=out, stderr=err), out, err

    try:
        for n, how in enumerate(kills, 1):
            server.log = os.path.join(work, f"ro_server.{n}.log")
            server.start()
            log_path = os.path.join(work, f"economy.{n}.jsonl")
            plan = None if how == "time" else (how, rng.randrange(2))
            proc, out, err = run_driver(log_path, 600, rng.randrange(1 << 30), plan)
            deadline = time.time() + 240
            wait = 0.0
            if plan is None:
                while time.time() < deadline and proc.poll() is None and len(finished(log_path)) < args.min_steps:
                    time.sleep(0.2)
                wait = rng.uniform(0, args.jitter)
                time.sleep(wait)
                before = finished(log_path)
                server.proc.kill()  # TerminateProcess / SIGKILL: no shutdown save
            else:
                while time.time() < deadline and server.proc.poll() is None and proc.poll() is None:
                    time.sleep(0.2)
                time.sleep(0.5)
                before = finished(log_path)
                if server.proc.poll() is None:
                    problems.append(f"cycle {n}: db_kill before the {how} write did not end ro_server (see {log_path}.err)")
                    server.proc.kill()
            server.proc.wait(30)
            server.out.close()
            if plan is not None and "fault_inject db_kill" not in open(server.log, encoding="utf-8", errors="replace").read():
                problems.append(f"cycle {n}: ro_server did not end by db_kill (see {server.log})")
            try:
                proc.wait(60)
            except subprocess.TimeoutExpired:
                proc.kill()
            out.close()
            err.close()
            steps = read_steps(log_path)
            end = next((s for s in steps if s.get("step") == "end"), {})
            done = [s for s in steps if s.get("step") not in ("end", "armed")]
            armed = next((s for s in steps if s.get("step") == "armed"), None)
            result = check(f"cycle {n}")
            result.update({"cycle": n, "kill": how if plan is None or armed is None else f"{how} (round {armed['round']})",
                           "killedAfterSeconds": round(wait, 1), "stepsBeforeKill": len(before), "steps": len(done),
                           "trades": sum(s["step"] == "trade" for s in done), "stores": sum(s["step"] == "storage" for s in done),
                           "vends": sum(s["step"] == "vend" for s in done), "mails": sum(s["step"] == "mail" for s in done),
                           "lastStep": before[-1]["step"] if before else None,
                           "driverStop": end.get("stop")})
            if plan is None and len(before) < args.min_steps:
                problems.append(f"cycle {n}: the driver did only {len(before)} steps before the kill (see {log_path}.err)")
            if plan is not None and armed is None:
                problems.append(f"cycle {n}: the driver never armed db_kill before the {how} write ({end.get('stop')}; see {log_path}.err)")
            cycles.append(result)
            print(f"cycle {n} [{result['kill']}]: {result['steps']} steps ({result['trades']} trades, {result['stores']} storage rounds, "
                  f"{result['vends']} shops, {result['mails']} mails), killed "
                  f"{'before the ' + how + ' commit' if plan else str(result['killedAfterSeconds']) + ' s after step ' + str(args.min_steps)}; potions {result['potions']}/{want[POTION]} "
                  f"({result['split']}); {'ok' if result['ok'] else 'WRONG'}", flush=True)

        # the state left by the last kill loads and trades again
        server.log = os.path.join(work, "ro_server.final.log")
        server.start()
        log_path = os.path.join(work, "economy.final.jsonl")
        proc, out, err = run_driver(log_path, 15, args.seed)
        try:
            proc.wait(180)
        except subprocess.TimeoutExpired:
            proc.kill()
            problems.append("final round: the driver did not finish")
        out.close()
        err.close()
        server.stop()
        done = finished(log_path)
        end = next((s for s in read_steps(log_path) if s.get("step") == "end"), {})
        first = args.steps.split(",")[0]
        if not any(s["step"] == first for s in done):
            problems.append(f"final round: no {first} step after the restart ({end.get('stop')}; see {log_path}.err)")
        for step in ("vend", "mail"):
            if step in args.steps.split(",") and not any(c.get(step + "s") for c in cycles):
                problems.append(f"no {step} step finished in any cycle")
        final = check("final")
        final.update({"steps": len(done), "driverStop": end.get("stop")})
        print(f"final: {len(done)} steps after the restart; potions {final['potions']}/{want[POTION]}; {'ok' if final['ok'] else 'WRONG'}", flush=True)
    finally:
        if server.proc and server.proc.poll() is None:
            server.proc.kill()
    for log in sorted(f for f in os.listdir(work) if f.startswith("ro_server.") and f.endswith(".log")):
        text = open(os.path.join(work, log), encoding="utf-8", errors="replace").read()
        if re.search(r"Unhandled exception", text, re.I):
            problems.append(f"{log}: unhandled exception")

    report = {"seed": args.seed, "potions": args.potions, "cycles": cycles, "final": final, "problems": problems,
              "at": datetime.datetime.now().isoformat(timespec="seconds")}
    with open(os.path.join(work, "crash-test.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    md = ["# ro_server crash test", "", f"Seed {args.seed}; {args.potions} Red Potions each; {len(cycles)} kills.", "",
          "| cycle | kill | steps | trades | storage | shops | mails | killed after | potions | where | ok |",
          "| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- | --- |"]
    for c in cycles:
        md.append(f"| {c['cycle']} | {c['kill']} | {c['steps']} | {c['trades']} | {c['stores']} | {c['vends']} | {c['mails']} | {c['killedAfterSeconds']} s | "
                  f"{c['potions']} | {c['split']} | {'yes' if c['ok'] else 'no'} |")
    md += ["", f"Final round after the restart: {final['steps']} steps, potions {final['potions']}.", ""]
    md += [f"- {p}" for p in problems] or ["No problems."]
    with open(os.path.join(work, "crash-test.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(md) + "\n")
    if problems:
        print("FAIL " + "; ".join(problems[:5]))
        return 1
    print(f"PASS {len(cycles)} hard kills ({', '.join(kills)}) during {args.steps.replace(',', ', ')}: no item lost or doubled ({want[POTION]} potions, start items once each)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
