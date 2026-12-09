#!/usr/bin/env python3
"""MCP-10 skill scenario: cast a target skill through the real hotkey path
against the local rathena (PACKETVER 20260219) and record the whole chain:
input -> skill_use (action_id) -> cast -> server result / hit -> effects
(scheduled, first drawn, missing files) -> sounds (play result per stage).

Cold Bolt (MG_COLDBOLT 14) is the known-good case; add the skills users
report as silent with --skills. For each skill the script puts it on hotkey
F1 (the `hotkey` table, while the character is offline; the row is removed
again afterwards), logs in, makes the job (@jobchange, @allskill), spawns a
monster next to the hero (never in a town: rathena rules for this project),
presses F1, clicks the monster's box from `state`, waits for the events and
takes screenshots. Output in OUT/: report.json (commit, command, timeline,
stage reached per skill), events.jsonl, *.png, client.log.

  python tools/mcp/scenarios/skill_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/coldbolt --user skilltest1 --password tester \
      --char-id 150008 --packet-lengths upstream/roBrowserLegacy/src/Network/Packets/packets2025_len_main.js

Only the test accounts in .claude/skills/ro-live-test may be used. The
character must be offline (the hotkey row is read at login).
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
from ro_client_mcp import ControlClient, ControlError  # noqa: E402

DB = ["docker", "compose", "-f", os.path.join(REPO_ROOT, "server", "docker-compose.yml"), "exec", "-T", "db",
      "mariadb", "-uragnarok", "-pragnarok", "ragnarok", "-N", "-e"]
TOWNS = {"prontera", "geffen", "payon", "morocc", "alberta", "izlude", "aldebaran", "comodo", "juno", "lighthalzen"}


def sql(query):
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    return subprocess.run(DB + [query], capture_output=True, text=True, env=env, check=True).stdout.strip()


def git_head(cwd):
    try:
        return subprocess.run(["git", "rev-parse", "HEAD"], capture_output=True, text=True, cwd=cwd).stdout.strip()
    except OSError:
        return ""


def save_png(client, path, **kw):
    shot = client.screenshot(**kw)
    with open(path, "wb") as f:
        f.write(base64.b64decode(shot.pop("png_base64")))
    shot["file"] = os.path.basename(path)
    return shot


def wait_until(predicate, timeout, step=0.3):
    deadline = time.time() + timeout
    while time.time() < deadline:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return None


def say(client, line, gap=1.2):
    client.input([{"kind": "say", "text": line}])
    time.sleep(gap)


def stage(timeline, action_id):
    """The last stage this request reached (MCP-04..06 fields)."""
    mine = [e for e in timeline if e["data"].get("action_id") == action_id]
    types = {e["type"] for e in mine}
    results = [e for e in mine if e["type"] == "skill_result"]
    if not any(e["type"] == "skill_use" and e["data"].get("sent") for e in timeline):
        return "not_sent"
    if results and not results[-1]["data"].get("ok", True):
        return "rejected"
    if not types - {"skill_use"}:
        return "no_server_answer"
    if "skill_cancel" in types and not ({"skill_hit", "skill_result"} & types):
        return "cancelled"
    return "server_ok"


def run_skill(args, skill, level, out):
    report = {"skill": skill, "level": level}
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    # The hotkey row (rathena `hotkey`: type 1 = skill), read at login.
    old = sql(f"select type,itemskill_id,skill_lvl from hotkey where char_id={args.char_id} and hotkey=0")
    sql(f"replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values ({args.char_id},0,1,{skill},{level})")
    cmd = [args.client, "--online", "--user", args.user, "--password", args.password, "--no-prefs", "--no-bgm", "--no-models",
           "--control", control, "--control-mode", "input", "--event-log", os.path.join(out, "events.jsonl")]
    if args.mute:
        cmd.append("--mute")
    if args.packet_lengths:
        cmd += ["--packet-lengths", args.packet_lengths]
    report["command"] = cmd
    log = open(os.path.join(out, "client.log"), "a", encoding="utf-8")
    log.write(f"\n===== {time.strftime('%Y-%m-%d %H:%M:%S')} {' '.join(cmd)}\n")
    log.flush()
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
    client = ControlClient(control, connect_timeout=60)
    steps = []
    try:
        state = wait_until(lambda: (lambda s: s if s.get("scene") == "online" and not s.get("loading")
                                    and s.get("hero", {}).get("id") else None)(client.state(["scene", "hero"])), 60)
        if not state:
            steps.append("login: not in game after 60 s")
            return report | {"steps": steps, "stage": "not_logged_in"}
        report["map"] = state["map"]
        if state["map"] in TOWNS:
            steps.append(f"{state['map']} is a town: no monster spawned here (project rule)")
            return report | {"steps": steps, "stage": "town"}
        for line in [f"@jobchange {args.job}", "@allskill", "@heal", "@resetcooltime"]:
            say(client, line)
        start = client.state(["hero", "units"])
        before = {u["id"] for u in start.get("units", [])}
        say(client, f"@monster {args.mob} 1", 2.0)

        def monster():
            units = client.state(["units"]).get("units", [])
            fresh = [u for u in units if u.get("kind") == "monster" and u["id"] not in before]
            return fresh[0] if fresh else None
        target = wait_until(monster, 10)
        if not target:
            steps.append(f"@monster {args.mob}: no new monster on screen")
            return report | {"steps": steps, "stage": "no_target"}
        report["target"] = target
        cursor = client.state(["focus"])["event_seq"]
        client.input([{"kind": "key", "key": "F1"}])
        aim = wait_until(lambda: client.state(["aim"]).get("aim"), 3)
        steps.append(f"F1 -> aim {aim}")
        target = monster() or target  # it may have moved
        box = target["box"]
        cx, cy = (box[0] + box[2]) / 2, (box[1] + box[3]) / 2
        client.input([{"kind": "click", "x": cx, "y": cy}])
        steps.append(f"click target {target['id']} at {cx:.0f},{cy:.0f}")
        used = client.wait_event(cursor, 5000, ["skill_use"], {"skill": skill})
        action_id = (used.get("event") or {}).get("data", {}).get("action_id")
        report["action_id"] = action_id
        shots = [save_png(client, os.path.join(out, f"{skill}_cast.png"))]
        # Collect everything for a few seconds: cast, result, hit, effects, sounds.
        time.sleep(args.watch_s)
        shots.append(save_png(client, os.path.join(out, f"{skill}_after.png")))
        timeline = client.events(cursor, limit=500)["events"]
        report["shots"] = shots
        report["timeline"] = [e for e in timeline if e["type"] != "input"]
        report["stage"] = stage(timeline, action_id) if action_id else "not_sent"
        effects = [e["data"] for e in timeline if e["type"] == "effect"]
        draws = [e["data"] for e in timeline if e["type"] == "effect_draw"]
        sounds = [e["data"] for e in timeline if e["type"] == "sound"]
        report["summary"] = {
            "effects": [{"id": e["id"], "status": e.get("status"), "files": e.get("files", [])[:4]} for e in effects],
            "effects_drawn": len(draws),
            "sounds": [{"name": s["name"], "result": s["result"]} for s in sounds],
            "missing": [e["data"]["path"] for e in timeline if e["type"] == "asset_missing"],
        }
        say(client, f"@jobchange {args.restore_job}", 0.5)
    except ControlError as error:
        steps.append(f"control error {error.code}: {error.message}")
        report.setdefault("stage", "control_error")
    finally:
        client.close()
        proc.terminate()
        try:
            proc.wait(timeout=20)
        except subprocess.TimeoutExpired:
            proc.kill()
        log.close()
        # Put the hotkey row back as it was.
        if old:
            t, i, lv = old.split("\t")
            sql(f"replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values ({args.char_id},0,{t},{i},{lv})")
        else:
            sql(f"delete from hotkey where char_id={args.char_id} and hotkey=0")
    report["steps"] = steps
    return report


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", required=True)
    parser.add_argument("--password", required=True)
    parser.add_argument("--char-id", type=int, required=True)
    parser.add_argument("--packet-lengths", default="")
    parser.add_argument("--skills", default="14:10", help="SKILL:LEVEL,... (default Cold Bolt Lv 10)")
    parser.add_argument("--job", default="2", help="@jobchange before casting (2 Mage)")
    parser.add_argument("--restore-job", default="4046", help="@jobchange at the end")
    parser.add_argument("--mob", default="1002", help="@monster ID (1002 Poring)")
    parser.add_argument("--watch-s", type=float, default=4.0)
    parser.add_argument("--mute", action="store_true", help="no sound device (sounds end at no_device)")
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    os.makedirs(args.out, exist_ok=True)
    state = sql(f"select online from `char` where char_id={args.char_id}")
    if state != "0":
        sys.exit(f"char {args.char_id} is online ({state}); log it out first")
    results = []
    for item in args.skills.split(","):
        skill, _, level = item.partition(":")
        results.append(run_skill(args, int(skill), int(level or 10), args.out))
        time.sleep(3)  # the map server lets go of the account
    report = {"commit": git_head(os.path.dirname(os.path.abspath(__file__))), "packetver": 20260219,
              "time": time.strftime("%Y-%m-%dT%H:%M:%S"), "skills": results}
    with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    for r in results:
        print(f"skill {r['skill']}: {r.get('stage')}  {json.dumps(r.get('summary', {}), ensure_ascii=False)[:400]}",
              file=sys.stderr)


if __name__ == "__main__":
    main()
