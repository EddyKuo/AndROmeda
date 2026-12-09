#!/usr/bin/env python3
"""Gem skills with no gemstone in the bag (the "No Gemstone" NPC in
server/npc/ro_client_test.txt, user decision 2026-12-08).

Each login: @jobchange 9 (Wizard), @allskill, @heal, press F1 (hotkey row
set to Safety Wall MG_SAFETYWALL 12, which costs one Blue Gemstone 717) and
click a ground cell next to the hero; then optionally @jobchange 16 (Sage),
@allskill and press F2 (Hocus Pocus SA_ABRACADABRA 290, two Yellow
Gemstones 715; with bNoGemStone one is still needed, skill.cpp:9941-9945).
Records the skill_use / skill_result / skill_unit events, the chat lines and
a screenshot per cast. No monster is spawned; the cast is on the ground in
prontera.

  python tools/mcp/scenarios/no_gemstone_case.py --out assets/nogem/before
  python tools/mcp/scenarios/no_gemstone_case.py --out assets/nogem/after --logins 2       --reload "@reloadnpcfile npc/custom/ro_client_test.txt"

--logins 2 logs in, casts, quits the client, waits until the server has the
character offline and does it again: the bonus must come back at login
(OnPCLoginEvent), since flag 8 drops it at logout.

Account skilltest1 / SkillTest1 (char_id 150008), which must be offline.
The bag must hold no gemstone (715, 716, 717) at the start. Afterwards,
offline, every row of the character's tables this can touch is put back
and compared with the snapshot (report.json "restored_equal"), and the
`bonus_script` table is checked to hold nothing for the character.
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
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import put_back, snapshot  # noqa: E402

GEMS = (715, 716, 717)
SAFETY_WALL, HOCUS_POCUS = 12, 290


def say(client, text, pause=1.2):
    client.input([{"kind": "say", "text": text}])
    time.sleep(pause)


def shot(client, path):
    data = client.screenshot(native=True)
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))
    return os.path.basename(path)


def chat(client):
    return client.state(["chat"]).get("chat", [])


def ground_cell(client):
    """A point 2-3 cells right of the hero's feet, in logical pixels."""
    s = client.state(["hero", "units", "canvas"])
    hero = s.get("hero", {}).get("id")
    for u in s.get("units", []):
        if u.get("id") == hero and "box" in u:
            l, t, r, b = u["box"]
            return (l + r) / 2 + 70, b - 10
    c = s["canvas"]
    return c["width"] / 2 + 70, c["height"] / 2 + 20


def cast(client, out, tag, key, skill, ground):
    """Press the hotkey (and click the ground for a ground skill); return
    what the server answered."""
    say(client, "@heal", 0.8)
    cursor = client.state(["focus"])["event_seq"]
    client.input([{"kind": "key", "key": key}])
    if ground:
        aim = wait_until(lambda: client.state(["aim"]).get("aim"), 3)
        x, y = ground_cell(client)
        client.input([{"kind": "click", "x": x, "y": y}])
    else:
        aim = None
    # Safety Wall Lv 10 has a cast time; the gem check is at cast end too.
    wait_until(lambda: client.events(cursor, ["skill_result"], {"skill": skill}, 20)["events"], 10)
    time.sleep(1.5)
    events = [e for e in client.events(cursor, limit=300)["events"] if e["type"] != "input"]
    mine = [e for e in events if e["type"] in ("skill_use", "skill_cast", "skill_result", "skill_unit")
            and (e["data"].get("skill") in (skill, None) or e["type"] == "skill_unit")]
    results = [e["data"] for e in mine if e["type"] == "skill_result"]
    units = [e["data"] for e in mine if e["type"] == "skill_unit"]
    ok = bool(results) and all(r.get("ok", True) for r in results)
    return {"skill": skill, "key": key, "aim": aim, "ok": ok, "results": results, "units": units,
            "events": mine, "chat": chat(client)[-6:], "shot": shot(client, os.path.join(out, f"{tag}.png"))}


def login(args, out, n, report):
    control = os.path.join(out, f"control{n}.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, f"client{n}.log")
    command = [args.client, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
               "--no-prefs", "--no-bgm", "--mute", "--trace", "--appearance", args.appearance,
               "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    run = {"login": n, "casts": []}
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading")
                                   and s.get("hero", {}).get("id"))(client.state(["scene", "hero"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        run["map"] = client.state(["scene"])["map"]
        if args.reload and n == 1:
            # The character is online while the NPC file is reloaded: OnInit's
            # addrid(0) must give it the bonus without a relog.
            say(client, args.reload, 4.0)
            run["reload"] = {"command": args.reload, "chat": chat(client)[-4:]}
        for line in ["@jobchange 9", "@allskill"]:
            say(client, line)
        run["casts"].append(cast(client, out, f"login{n}_safetywall", "F1", SAFETY_WALL, True))
        if args.hocus:
            for line in ["@jobchange 16", "@allskill"]:
                say(client, line)
            run["casts"].append(cast(client, out, f"login{n}_hocuspocus", "F2", HOCUS_POCUS, False))
        client.close()
    except Exception as error:
        report["errors"].append(f"login {n}: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: sql(f"select online from `char` where char_id={args.char_id}") == "0", 30)
        time.sleep(3)
        # Saved at logout: the bag after the casts.
        run["gems_after"] = sql(f"select nameid,amount from inventory where char_id={args.char_id} "
                                f"and nameid in {GEMS}")
        run["bonus_script_rows"] = sql(f"select count(*) from bonus_script where char_id={args.char_id}")
    report["logins"].append(run)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", default="dist/ro_client.exe")
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--logins", type=int, default=1)
    parser.add_argument("--reload", default="", help="GM command typed after the first login, e.g. "
                        "\"@reloadnpcfile npc/custom/ro_client_test.txt\"")
    parser.add_argument("--no-hocus", dest="hocus", action="store_false", help="skip the Hocus Pocus cast")
    args = parser.parse_args()
    args.cwd = os.path.abspath(args.cwd)
    resolve = lambda p: p if os.path.isabs(p) else os.path.join(args.cwd, p)
    out = resolve(args.out)
    os.makedirs(out, exist_ok=True)
    args.client, args.appearance = resolve(args.client), resolve(args.appearance)
    cid = args.char_id
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    gems = sql(f"select nameid,amount from inventory where char_id={cid} and nameid in {GEMS}")
    if gems:
        raise SystemExit(f"the bag holds gemstones: {gems}")
    account = sql(f"select account_id from `char` where char_id={cid}")
    report = {"time": time.strftime("%Y-%m-%dT%H:%M:%S"), "logins": [], "errors": []}
    snap = snapshot(cid, account)
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snap, f, indent=1, ensure_ascii=False)
    # Hotkeys F1 / F2 (rathena `hotkey`, type 1 = skill), read at login; put back below.
    sql(f"replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values ({cid},0,1,{SAFETY_WALL},10)")
    sql(f"replace into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values ({cid},1,1,{HOCUS_POCUS},10)")
    try:
        for n in range(1, args.logins + 1):
            login(args, out, n, report)
    finally:
        put_back(cid, account, snap)
        now = snapshot(cid, account)
        report["restored_equal"] = now == snap
        if now != snap:
            report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                       for k in snap if now[k] != snap[k]}
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    summary = [{"login": r["login"], "reload": r.get("reload"), "gems_after": r["gems_after"], "bonus_script_rows": r["bonus_script_rows"],
                "casts": [{"skill": c["skill"], "ok": c["ok"], "results": c["results"], "units": len(c["units"]),
                           "chat": c["chat"][-2:], "shot": c["shot"]} for c in r["casts"]]}
               for r in report["logins"]]
    print(json.dumps({"logins": summary, "errors": report["errors"], "restored_equal": report["restored_equal"]},
                     ensure_ascii=False, indent=1))
    return 0 if report["restored_equal"] and not report["errors"] else 1


if __name__ == "__main__":
    sys.exit(main())
