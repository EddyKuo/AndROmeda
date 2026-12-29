#!/usr/bin/env python3
"""The trial of the Endless Tower (tower-trial, 2026-12-27; docs/5-research/53-server/539-tower-trial.md) as a player sees
it, against a ro_server with ro_server/data/import/npc/tower_trial_tw.txt.

  1_entry.png    試煉使者 (prt_fild08 156,372): the menu
  2_floor1.png   單人挑戰: on the first floor, no dialog left open, the statue in sight
  3_choice.png   the statue: three boons with rarity, school and effect, and their menu
  4_chosen.png   the first one taken
  5_again.png    the statue clicked once more: the boons so far
  6_fight.png    after some seconds of fighting

  RO_TEST_PASSWORD=... python tools/mcp/scenarios/tower_trial_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --out <tmp>/tower_trial --user <test account> --port 7910

The character stands near prt_fild08 156,368, at base level 50 or more, with a run left for today; it is left in the tower.
Use a test server: this case never opens the user's own.
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import wait_until  # noqa: E402
from npc_markup_case import click_unit, key, npc_near, shot  # noqa: E402
from npc_menu_scroll_case import scene_is  # noqa: E402

APPEARANCE = "dist/data/tables/appearance_db.json"


def npc(client):
    return client.state(["windows"]).get("npc") or {}


def talk(client, cell, name):
    """Clicks the NPC near the cell until its dialog shows a menu or a close button."""
    for _ in range(4):
        unit = npc_near(client, cell, name)
        if unit:
            click_unit(client, unit)
            if wait_until(lambda: npc(client).get("wait") in ("menu", "close"), 4):
                return True
        time.sleep(0.5)
    return False


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", required=True)
    parser.add_argument("--port", type=int, required=True)
    parser.add_argument("--fight", type=float, default=20)
    args = parser.parse_args()
    if args.port == 7900:
        raise SystemExit("not on the user's server")
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    command = [os.path.abspath(args.client), "--online", "--host", "127.0.0.1", "--port", str(args.port), "--user", args.user,
               "--password", os.environ["RO_TEST_PASSWORD"], "--no-prefs", "--no-bgm", "--mute", "--trace",
               "--appearance", os.path.abspath(APPEARANCE), "--control", control, "--control-mode", "input",
               "assets/twro/data0.grf", "assets/twro/event.grf", "assets/twro/data.grf"]
    env = dict(os.environ, RO_CLIENT_DATA_DIR=os.path.join(out, "data"))
    checks, report = {}, {}
    with open(os.path.join(out, "client.log"), "w", encoding="utf-8") as log:
        proc = subprocess.Popen(command, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT, env=env)
        try:
            c = ControlClient(control, connect_timeout=60)
            picture = lambda name: shot(c, os.path.join(out, name))  # noqa: E731
            checks["in game"] = bool(wait_until(lambda: scene_is(c, "prt_fild08"), 60))
            time.sleep(2)
            checks["entry menu"] = talk(c, (156, 372), "試煉使者")
            report["entry"] = npc(c)
            picture("1_entry.png")
            key(c, "Return", 1)  # 單人挑戰
            checks["in the tower"] = bool(wait_until(lambda: scene_is(c) and not scene_is(c, "prt_fild08"), 20))
            time.sleep(2)
            report["after_entry"] = npc(c)
            checks["no dialog left open"] = not c.state(["windows"]).get("npc_dialog")
            picture("2_floor1.png")
            checks["statue menu"] = talk(c, (52, 357), "女神像")
            report["choice"] = npc(c)
            checks["three boons"] = len([o for o in npc(c).get("options", []) if " Lv 1" in o]) == 3
            picture("3_choice.png")
            key(c, "Return", 1)
            checks["chosen"] = bool(wait_until(lambda: npc(c).get("wait") == "close" and "得到" in npc(c).get("text", ""), 5))
            report["chosen"] = npc(c)
            picture("4_chosen.png")
            key(c, "Return", 1)
            checks["closed"] = not c.state(["windows"]).get("npc_dialog")
            checks["one for each floor"] = talk(c, (52, 357), "女神像") and "已經得到" in npc(c).get("text", "")
            report["again"] = npc(c)
            picture("5_again.png")
            key(c, "Return", 1)
            end = time.time() + args.fight
            while time.time() < end:
                hero = c.state(["hero"]).get("hero", {}).get("cell", [0, 0])
                mobs = [u for u in c.state(["units"]).get("units", []) if u.get("kind") == "monster" and "box" in u and "cell" in u]
                if mobs:
                    click_unit(c, min(mobs, key=lambda u: abs(u["cell"][0] - hero[0]) + abs(u["cell"][1] - hero[1])))
                time.sleep(1.5)
            picture("6_fight.png")
        finally:
            proc.terminate()
            proc.wait(10)
    report["checks"] = checks
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=2)
    for name, ok in checks.items():
        print("PASS" if ok else "FAIL", name)
    return 0 if checks and all(checks.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
