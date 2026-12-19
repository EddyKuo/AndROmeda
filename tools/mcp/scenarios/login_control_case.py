#!/usr/bin/env python3
"""MCP on the login and character screens, own companions in state.units,
and the achievement date (docs/9-archive/93-logs/935-client-fixes-2026-12-12.md
G, batch 2), live against the local rathena with skilltest5 only.

  python tools/mcp/scenarios/login_control_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <work>/clientfix/login

Steps: start with --char-select (stops on the character screen); read
state (stage, chars, controls) and screenshot; open the creation screen
through input {"kind": "login", "step": "click:create"} and back; pick
SkillTest5 and start; in the game read the "achievement ... completed_at"
log lines against the database; @makehomun 6001 and look for the
homunculus in state.units (kind "homunculus", owner the hero). The
character's 18 tables are put back afterwards and the homunculus made here
is deleted.
"""
import argparse
import base64
import json
import os
import re
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
sys.path.insert(0, HERE)
from ro_client_mcp import ControlClient, ControlError  # noqa: E402
from test_backend import get_backend  # noqa: E402

DB = get_backend()  # rathena's MariaDB unless RO_TEST_BACKEND says otherwise (PRD M0-6)
CID, ACCOUNT, NAME = 150013, 2000010, "SkillTest5"


def wait_until(predicate, timeout, step=0.3):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            value = predicate()
        except ControlError:
            value = None
        if value:
            return value
        time.sleep(step)
    return None


def shot(client, out, name):
    data = client.screenshot()
    with open(os.path.join(out, name), "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))
    return name


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    if DB.is_online(CID):
        raise SystemExit("SkillTest5 is online")
    snap = DB.snapshot(CID, ACCOUNT)
    homun_before = DB.homunculus_count(CID)
    report = {"steps": []}
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    log = open(log_path, "w", encoding="utf-8")
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", "--user", "skilltest5", "--password", "tester",
                             "--char-select", "--no-prefs", "--no-bgm", "--mute", "--trace", "--control", control,
                             "--control-mode", "input", "--no-models"],
                            cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
    client = ControlClient(control, connect_timeout=60)
    try:
        chars = wait_until(lambda: (lambda s: s if s.get("stage") == "chars" and s.get("chars") else None)(client.state()), 40)
        report["chars_state"] = {k: chars.get(k) for k in ("scene", "stage", "chars", "selected_slot")} if chars else None
        report["controls"] = [c["id"] for c in (chars or {}).get("controls", [])]
        report["steps"].append(shot(client, out, "G1_chars.png"))
        client.input([{"kind": "login", "step": "click:create"}])
        create = wait_until(lambda: (lambda s: s if s.get("stage") == "create" else None)(client.state()), 10)
        report["create_state"] = create.get("create") if create else None
        report["steps"].append(shot(client, out, "G2_create.png"))
        client.input([{"kind": "login", "step": "click:cancel"}])
        back = wait_until(lambda: (lambda s: s if s.get("stage") == "chars" else None)(client.state()), 10)
        report["back_to_chars"] = bool(back)
        try:
            client.input([{"kind": "say", "text": "x"}])
            report["refuses_game_input"] = False
        except ControlError as error:
            report["refuses_game_input"] = error.code
        client.input([{"kind": "login", "step": f"pick:{NAME}"}, {"kind": "login", "step": "click:start"}])
        # The login socket closes; the game's comes up on the same file.
        game = wait_until(lambda: (lambda s: s if s.get("scene") == "online" and not s.get("loading")
                                   and s.get("hero", {}).get("id") else None)(client.state(["scene", "hero"])), 60)
        report["in_game"] = bool(game)
        time.sleep(2)
        report["steps"].append(shot(client, out, "G3_game.png"))
        # Achievement times as received vs the database.
        log.flush()
        text = open(log_path, encoding="utf-8", errors="replace").read()
        got = {int(a): int(b) for a, b in re.findall(r"achievement (\d+) completed_at (\d+)", text)}
        db = DB.completed_achievements(CID)
        report["achievement_times"] = {str(k): {"received": got.get(k), "db": db[k]} for k in sorted(db)}
        # Own homunculus in state.units.
        client.input([{"kind": "say", "text": "@makehomun 6001"}])
        unit = wait_until(lambda: next((u for u in client.state(["units"]).get("units", [])
                                        if u.get("kind") == "homunculus"), None), 10)
        report["homunculus_unit"] = unit
        report["hero_id"] = game["hero"]["id"] if game else None
        report["steps"].append(shot(client, out, "G4_homunculus.png"))
    finally:
        client.close()
        proc.terminate()
        try:
            proc.wait(timeout=20)
        except subprocess.TimeoutExpired:
            proc.kill()
        log.close()
        wait_until(lambda: not DB.is_online(CID), 30)
        time.sleep(1)
        if homun_before == 0:
            DB.delete_homunculi(CID)
        DB.put_back(CID, ACCOUNT, snap)
        report["restored"] = DB.snapshot(CID, ACCOUNT) == snap and \
            DB.homunculus_count(CID) == homun_before
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps({k: report.get(k) for k in ("chars_state", "back_to_chars", "refuses_game_input", "in_game",
                                                     "homunculus_unit", "hero_id", "restored")}, ensure_ascii=False))
        print("achievement_times", json.dumps(report.get("achievement_times")))


if __name__ == "__main__":
    main()
