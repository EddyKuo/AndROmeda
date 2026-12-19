#!/usr/bin/env python3
"""Minimap marks and their names under the mouse
(docs/3-features/33-ui/335-minimap-markers.md), against the local rathena.

  m1_prontera.png     prontera: NPCs in sight, twRO Navi_Npc rows and
                      portals over the whole map
  m2_hover_npc.png    the mouse on an NPC mark: its name beside the mouse
  m3_npcs_off.png     the NPC button pressed: NPC and warp marks gone
  m4_bosses.png       prt_fild09 (hidden): a Mastering (mini-boss, orange)
                      and a Golden Thief Bug (MVP, red) spawned next to the
                      hero
  m5_hover_mvp.png    the mouse on the MVP mark
  m6_boss_info.png    prt_maze03, Convex Mirror used: the boss cross
                      (ZC_BOSS_INFO) and its name under the mouse

  python tools/mcp/scenarios/minimap_marks_case.py --client <build>/ro_client/Release/ro_client.exe \\
      --cwd <repo> --out <tmp>/minimap_marks_case

Account skilltest8 / SkillTest8 (char_id 150016, prt_fild09) by default;
the character must be offline. The two spawned monsters are on prt_fild09,
never prontera, and are removed with @killmonster2; the hero is hidden
(@hide) meanwhile. Afterwards every row the run can touch is put back
(manual_shots_case.snapshot / put_back).
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402
from manual_shots_case import Run, game_state, put_back, snapshot  # noqa: E402

# MASTERING (Class: Boss; Ghostring teleports away, mob_skill_db AL_TELEPORT),
# GOLDEN_BUG (MVP), rathena db/re/mob_db.yml
MINI_BOSS, MVP = 1090, 1086
CONVEX_MIRROR = 12214        # sc_start SC_BOSSMAPINFO,600000,0 (db/re/item_db_usable.yml)


def minimap(r):
    return r.state("minimap").get("minimap", {})


def buttons(r):
    return {b["name"]: b for b in r.state("gps").get("minimap_buttons", [])}


def find(marks, text):
    return next((m for m in marks if text in m["name"]), None)


def crop_around(canvas, mark=None):
    """The minimap corner, wide enough for a tooltip left of the mouse."""
    w = canvas["width"]
    return {"x": max(0, w - 480), "y": 0, "w": 480, "h": 240}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest8")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest8")
    parser.add_argument("--char-id", type=int, default=150016)
    parser.add_argument("--field", default="prt_fild09")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = BACKEND.account_of(cid)
    if BACKEND.is_online(cid):
        raise SystemExit("the character must be offline")
    report = {"checks": {}, "errors": [], "shots": {}, "states": {}}
    checks = report["checks"]
    snap = snapshot(cid, account)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
               "--char", args.char_name, "--no-prefs", "--no-bgm", "--mute", "--trace",
               "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    spawned = False
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                game_state(client, ["scene"])), 120):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path, report)
        canvas = r.state("canvas")["canvas"]
        report["canvas"] = canvas

        # --- prontera: NPCs --------------------------------------------------
        r.warp("prontera", (156, 191))
        time.sleep(2)
        m = minimap(r)
        report["states"]["prontera"] = m
        names = [x["name"] for x in m.get("marks", [])]
        checks["prontera: NPC switch on by default"] = m.get("npcs") is True
        checks["prontera: more than 40 named marks"] = len(names) > 40
        checks["prontera: a Navi_Npc Kafra out of sight"] = any("卡普拉" in n for n in names)
        checks["prontera: a portal named after its map"] = any(n.startswith("→ ") for n in names)
        r.shot("m1_prontera.png", "prontera marks", crop_around(canvas))
        kafra = find(m.get("marks", []), "卡普拉")
        if kafra:
            r.mouse("move", kafra["x"], kafra["y"], 0.8)
            r.shot("m2_hover_npc.png", "mouse on " + kafra["name"], crop_around(canvas))
            r.mouse("move", canvas["width"] / 2, canvas["height"] / 2, 0.3)
        b = buttons(r).get("minimap_npcs")
        checks["NPC button shown and lit"] = bool(b) and b.get("lit")
        if b:
            x, y, w, h = b["rect"]
            r.click(x + w / 2, y + h / 2, 1.0)
            off = minimap(r)
            checks["NPC button off: switch off, no NPC marks"] = (off.get("npcs") is False and
                                                                  not find(off.get("marks", []), "卡普拉"))
            r.shot("m3_npcs_off.png", "NPC marks off", crop_around(canvas))
            r.click(x + w / 2, y + h / 2, 1.0)
            checks["NPC button on again"] = minimap(r).get("npcs") is True

        # --- a field: mini-boss and MVP in sight ------------------------------
        r.warp(args.field, (200, 200))
        time.sleep(1.5)
        r.say("@hide", 1.0)
        spawned = True
        r.say(f"@monster {MINI_BOSS} 1", 1.0)
        r.say(f"@monster {MVP} 1", 2.0)
        m = minimap(r)
        report["states"]["bosses"] = m
        units = r.state("units").get("units", [])
        report["boss_units"] = [{k: u.get(k) for k in ("id", "name", "class", "cell", "is_boss")} for u in units
                                if u.get("class") in (MINI_BOSS, MVP)]
        boss_names = {u.get("class"): u.get("name") for u in units if u.get("class") in (MINI_BOSS, MVP)}
        checks["field: both monsters in sight"] = len(boss_names) == 2
        checks["field: both named on the minimap"] = all(
            n and find(m.get("marks", []), n) for n in boss_names.values())
        r.shot("m4_bosses.png", "mini-boss and MVP", crop_around(canvas))
        mvp = find(m.get("marks", []), boss_names.get(MVP) or "\0")
        if mvp:
            r.mouse("move", mvp["x"], mvp["y"], 0.8)
            r.shot("m5_hover_mvp.png", "mouse on " + mvp["name"], crop_around(canvas))
            r.mouse("move", canvas["width"] / 2, canvas["height"] / 2, 0.3)
        r.say("@killmonster2", 1.0)
        spawned = False
        r.say("@hide", 1.0)

        # --- ZC_BOSS_INFO -------------------------------------------------------
        r.warp("prt_maze03", (100, 30))
        time.sleep(1.5)
        r.say(f"@item {CONVEX_MIRROR} 1", 1.0)
        r.key("e", ["alt"], 1.0)
        slot = next((s for s in r.state("windows").get("bag", {}).get("slots", []) if s["item_id"] == CONVEX_MIRROR),
                    None)
        checks["maze: Convex Mirror in the bag"] = slot is not None
        if slot:
            r.click(slot["x"], slot["y"], 1.0, clicks=2)
        r.key("e", ["alt"], 0.8)
        got = wait_until(lambda: find(minimap(r).get("marks", []), "MVP "), 8)
        m = minimap(r)
        report["states"]["boss_info"] = m
        chat = json.dumps(r.state("chat").get("chat", []), ensure_ascii=False)
        report["boss_chat"] = [line for line in r.state("chat").get("chat", [])
                               if "Boss" in json.dumps(line, ensure_ascii=False)]
        checks["maze: boss mark named after the boss"] = bool(got)
        checks["maze: msgstringtable 1225 or 1224 in chat"] = "小地圖上顯示" in chat or "後會登場" in chat
        r.shot("m6_boss_info.png", "boss info cross", crop_around(canvas))
        boss = find(m.get("marks", []), "MVP ")
        if boss:
            r.mouse("move", boss["x"], boss["y"], 0.8)
            r.shot("m7_hover_boss_info.png", "mouse on " + boss["name"], crop_around(canvas))
    except Exception as error:  # noqa: BLE001
        report["errors"].append(repr(error))
    finally:
        if spawned:
            try:
                r.say("@killmonster2", 1.0)
            except Exception:  # noqa: BLE001
                pass
        proc.terminate()
        try:
            proc.wait(15)
        except subprocess.TimeoutExpired:
            proc.kill()
        wait_until(lambda: not BACKEND.is_online(cid), 30)
        put_back(cid, account, snap)
        report["restored_equal"] = snapshot(cid, account) == snap
        report["ok"] = not report["errors"] and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, ensure_ascii=False, indent=1)
        print(json.dumps({"ok": report["ok"], "checks": checks, "errors": report["errors"],
                          "restored_equal": report["restored_equal"]}, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
