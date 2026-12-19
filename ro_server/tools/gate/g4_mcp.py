#!/usr/bin/env python3
"""G4 (docs/2-dev/22-server/227-csharp-server-prd.md §9.6, §11): server MCP scenarios against a ro_server
this script starts and stops itself.

ro_server is started from a copy of its build output (diff_run.stage) with the server MCP on,
ports 7970-7972 and the database ro_diff (ro_server/tools/RoServer.Diff/diff_run.py makes it and
the account tester4 / Tester4). A headless client (ro_diff play hold) keeps Tester4 online while
the scenarios call MCP tools and check the answers:

  connect   ro_connect_test (C++, build/tools) logs in to the map and out again (when it is built)
  session   wait_event Player.Login for Tester4; list_sessions has it; get_player shows the fixture
            (base level 1, 1000 zeny, prontera 160,191, Knife and Cotton Shirt)
  items     give_item 501 x3 -> get_player inventory has 3 more Red Potions
  monsters  warp to prt_fild08 (wait_event Player.MapLoaded), spawn_monster Poring next to the
            player, get_monsters lists it, clear_monsters drops=false, get_monsters no longer does
  kick      kick (admin token) -> wait_event Player.Logout; list_sessions is empty

  python ro_server/tools/gate/g4_mcp.py [--work DIR]

Exit: 0 all passed, 1 a check failed, 3 skipped (nothing built, PostgreSQL not running).
"""
import argparse
import datetime
import json
import os
import subprocess
import sys
import threading
import time
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

PORTS = {"login": 7970, "char": 7971, "map": 7972}


class Mcp:
    """MCP over streamable HTTP, one stateless JSON-RPC tools/call per request (src/RoServer.Modules.Mcp)."""

    def __init__(self, info_file):
        info = json.load(open(info_file, encoding="utf-8"))
        self.url = info["url"]
        self.tokens = info["tokens"]
        self.n = 0

    def call(self, tool, level="control", **arguments):
        self.n += 1
        body = json.dumps({"jsonrpc": "2.0", "id": self.n, "method": "tools/call",
                           "params": {"name": tool, "arguments": arguments}}).encode()
        req = urllib.request.Request(self.url, data=body, method="POST", headers={
            "Authorization": f"Bearer {self.tokens[level]}", "Content-Type": "application/json",
            "Accept": "application/json, text/event-stream"})
        with urllib.request.urlopen(req, timeout=70) as r:
            text = r.read().decode("utf-8")
            if r.headers.get_content_type() == "text/event-stream":
                text = "".join(l[5:].strip() for l in text.splitlines() if l.startswith("data:"))
        rpc = json.loads(text)
        if "error" in rpc:
            raise RuntimeError(f"{tool}: {rpc['error']}")
        return json.loads(rpc["result"]["content"][0]["text"])


def ok(res):
    return str(res.get("code", "")).lower() == "ok"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work")
    ap.add_argument("--connect-test", default=os.path.join(dr.ROOT, "build", "tools", "Release", "ro_connect_test" + dr.EXE))
    args = ap.parse_args()
    base = os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate")
    work = args.work or os.path.join(base, "g4", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    if not dr.port_open(5440):
        print("SKIP ro_server's PostgreSQL is not running (docker compose -f ro_server/docker/compose.yml up -d)")
        return dr.SKIP
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    for p in PORTS.values():
        if dr.port_open(p):
            print(f"FAIL port {p} is already in use")
            return 1

    dr.RO_SERVER.update(PORTS)
    server = dr.RoServerProcess(bins["ro_server"], work)
    cfg = json.load(open(server.config, encoding="utf-8"))
    cfg.update({"LoginPort": PORTS["login"], "CharPort": PORTS["char"], "MapPort": PORTS["map"], "McpEnabled": True})
    json.dump(cfg, open(server.config, "w", encoding="utf-8"))
    fx = dr.RoServerFixture()
    results = []  # (name, passed, detail)

    def check(name, cond, detail):
        results.append((name, bool(cond), detail))
        dr.log(f"{'PASS' if cond else 'FAIL'} {name}: {detail}")
        return bool(cond)

    player_out = {}
    try:
        fx.ensure_database()
        server.tool("--migrate")
        if not fx.find():
            server.tool("--add-account", dr.USER, dr.PASSWORD, dr.SEX, "0")
            server.tool("--add-char", dr.USER, dr.CHAR, "prontera", "160", "191")
            fx.find()
        fx.apply("enter")  # prontera 160,191, the diff tests' novice
        server.start()
        mcp = Mcp(cfg["McpInfoFile"])
        info = mcp.call("server_info")
        check("server_info", ok(info), json.dumps(info.get("value"), ensure_ascii=False)[:200])

        if os.path.exists(args.connect_test):
            done = subprocess.run([args.connect_test, "--port", str(PORTS["login"]), "--user", dr.USER, "--password", dr.PASSWORD],
                                  capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
            check("connect", done.returncode == 0, f"ro_connect_test exit {done.returncode}: {(done.stdout + done.stderr).strip().splitlines()[-1:]}")
            time.sleep(1.5)
        else:
            results.append(("connect", None, f"ro_connect_test not built ({args.connect_test})"))

        cursor = mcp.call("event_cursor")["value"]

        def hold():
            log = open(os.path.join(work, "player.log"), "w", encoding="utf-8")
            done = subprocess.run([bins["ro_diff"], "play", "hold", "--port", str(PORTS["login"]), "--user", dr.USER, "--password", dr.PASSWORD,
                                   "--char", dr.CHAR, "--seconds", "60"], cwd=dr.ROOT, stdout=subprocess.PIPE, stderr=log, text=True, timeout=180)
            player_out["result"] = done.stdout
        t = threading.Thread(target=hold)
        t.start()

        # by char id: wait_event finds a name only among players online (McpTools.WaitEventAsync)
        ev = mcp.call("wait_event", after_seq=cursor, types=["Player.Login"], player=str(fx.cid), timeout_ms=30000)
        check("session: login event", ok(ev) and str(ev["value"].get("status", "")).lower() == "found", json.dumps(ev.get("value"), ensure_ascii=False)[:200])
        time.sleep(1)
        sessions = mcp.call("list_sessions")
        names = json.dumps(sessions.get("value"), ensure_ascii=False)
        check("session: list_sessions", dr.CHAR in names, names[:200])
        pl = mcp.call("get_player", player=dr.CHAR)
        v = pl.get("value") or {}
        pi = v.get("info") or {}
        pos = pi.get("position") or {}
        held = sorted(i.get("itemId") for i in v.get("items") or [])
        check("session: get_player fixture",
              ok(pl) and pi.get("baseLevel") == 1 and pi.get("zeny") == 1000 and (pos.get("map"), pos.get("x"), pos.get("y")) == ("prontera", 160, 191)
              and {1201, 2301} <= set(held),
              f"level {pi.get('baseLevel')}, zeny {pi.get('zeny')}, at {pos}, items {held}, weight {v.get('weight')}/{v.get('maxWeight')}")

        def potions(p):
            return sum(i.get("amount", 0) for i in (p.get("value") or {}).get("items") or [] if i.get("itemId") == 501)
        before = potions(pl)
        gi = mcp.call("give_item", player=dr.CHAR, item="501", amount=3)
        after = potions(mcp.call("get_player", player=dr.CHAR))
        w8 = mcp.call("get_player", player=dr.CHAR).get("value") or {}
        check("items: give_item 501 x3", ok(gi) and after == before + 3,
              f"{gi.get('code')}; Red Potions {before} -> {after}; weight {w8.get('weight')}/{w8.get('maxWeight')}")

        cursor = mcp.call("event_cursor")["value"]
        w = mcp.call("warp", player=dr.CHAR, map="prt_fild08", x=214, y=219)
        ev = mcp.call("wait_event", after_seq=cursor, types=["Player.MapLoaded"], player=dr.CHAR, timeout_ms=15000)
        check("monsters: warp to prt_fild08", ok(w) and str(ev["value"].get("status", "")).lower() == "found", f"{w.get('code')}; {json.dumps(ev.get('value'), ensure_ascii=False)[:150]}")
        sp = mcp.call("spawn_monster", map="prt_fild08", monster="PORING", x=-1, y=-1, player=dr.CHAR)
        mobs = json.dumps(mcp.call("get_monsters", map="prt_fild08").get("value"), ensure_ascii=False)
        spawned = json.dumps(sp.get("value"), ensure_ascii=False)
        ids = sp.get("value") or []
        listed = mcp.call("get_monsters", map="prt_fild08").get("value") or []
        check("monsters: spawn_monster + get_monsters", ok(sp) and len(ids) == 1 and any(m.get("unitId") == ids[0] and m.get("mobId") == 1002 for m in listed), f"{sp.get('code')} {spawned[:120]}; monsters listed: {mobs.replace(' ', '').count('"mobId":1002')} Porings")
        cl = mcp.call("clear_monsters", map="prt_fild08", drops=False)
        mobs2 = mcp.call("get_monsters", map="prt_fild08").get("value")
        check("monsters: clear_monsters", ok(cl) and not mobs2, f"{cl.get('code')} {json.dumps(cl.get('value'))[:80]}; left: {json.dumps(mobs2)[:120]}")

        cursor = mcp.call("event_cursor")["value"]
        k = mcp.call("kick", level="admin", player=dr.CHAR)  # Admin.Kick: MCP admin only (GameApi/Permissions.cs)
        ev = mcp.call("wait_event", after_seq=cursor, types=["Player.Logout"], player=str(fx.cid), timeout_ms=15000)
        time.sleep(0.5)
        left = json.dumps(mcp.call("list_sessions").get("value"), ensure_ascii=False)
        check("kick: logout event, no session", ok(k) and str(ev["value"].get("status", "")).lower() == "found" and dr.CHAR not in left,
              f"{k.get('code')}; {json.dumps(ev.get('value'), ensure_ascii=False)[:120]}; sessions {left[:100]}")
        t.join(120)
    except Exception as e:  # a crash is a failed gate, with the reason
        results.append(("error", False, f"{type(e).__name__}: {e}"))
        dr.log(f"FAIL error: {type(e).__name__}: {e}")
    finally:
        server.stop()
    with open(os.path.join(work, "g4.json"), "w", encoding="utf-8") as f:
        json.dump([{"check": n, "passed": p, "detail": d} for n, p, d in results], f, indent=1, ensure_ascii=False)
    failed = [n for n, p, _ in results if p is False]
    skipped = [n for n, p, _ in results if p is None]
    print(f"{'PASS' if not failed else 'FAIL'} {len(results) - len(skipped)} MCP checks, {len(failed)} failed"
          + (f" ({', '.join(failed)})" if failed else "") + (f"; not run: {', '.join(skipped)}" if skipped else "")
          + f"; ro_server log {server.log}")
    return 0 if not failed else 1


if __name__ == "__main__":
    sys.exit(main())
