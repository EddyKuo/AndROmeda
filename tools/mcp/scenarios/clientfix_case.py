#!/usr/bin/env python3
"""Client fixes A-G of 2026-12-12 (docs/9-archive/93-logs/935-client-fixes-2026-12-12.md),
checked live against the local rathena (PACKETVER 20260219) through the
control socket. Every phase snapshots the test characters it uses
(test_backend.MariaDbBackend, 18 tables) while they are offline, and puts
them back at the end, checked against the snapshot.

  python tools/mcp/scenarios/clientfix_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <work>/clientfix/live --phases warp,ground,target,pvp,kafra

Phases (accounts: skilltest1, skilltest3, skilltest4 only):
  warp    B  skilltest3 (level 99) Hunter lays a Skid Trap on prt_fild01 next to skilltest4
             (level 99), @warp izlude and back; screenshots right after and later.
  ground  A  skilltest1 Sage SA_VOLCANO (range 2) on a cell about 6 cells away:
             the hero walks, then CZ_USE_SKILL_TOGROUND goes out and the skill lands.
  target  A  skilltest1 Knight SM_BASH on a Red Plant about 6 cells away (targeted skill).
  pvp     D  skilltest3 and skilltest4 on pvp_y_1-1: cursor over the other player,
             a plain click attacks (0x0437); on prt_fild01 a plain click does not, Shift does.
  kafra   E  skilltest1 in prontera: Kafra -> Use Teleport Service -> Izlude; after the
             warp no NPC dialog is left open.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, ".."))
sys.path.insert(0, HERE)
from ro_client_mcp import ControlClient  # noqa: E402
from test_backend import get_backend  # noqa: E402

DB = get_backend()  # rathena's MariaDB unless RO_TEST_BACKEND says otherwise (PRD M0-6)
ACCOUNTS = {  # user: (char_id, account_id)
    "skilltest1": (150008, 2000005),
    "skilltest3": (150011, 2000008),
    "skilltest4": (150012, 2000009),
}
FIELD = ("prt_fild01", 227, 167)


def wait_until(predicate, timeout, step=0.25):
    deadline = time.time() + timeout
    while time.time() < deadline:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return None


class Session:
    """One client process with its control socket, log and event file."""

    def __init__(self, args, user, name):
        self.args, self.user, self.name = args, user, name
        self.control = os.path.join(args.out, f"control_{name}.json")
        self.log_path = os.path.join(args.out, f"client_{name}.log")
        if os.path.exists(self.control):
            os.remove(self.control)
        cmd = [args.client, "--online", "--user", user, "--password", "tester", "--no-prefs", "--no-bgm", "--mute",
               "--trace", "--hover-at", "1279,799", "--control", self.control, "--control-mode", "input",
               "--event-log", os.path.join(args.out, f"events_{name}.jsonl")]
        if args.no_models:
            cmd.append("--no-models")  # as the skill sweep runs (tools/testing/skill_sweep.py)
        cmd += getattr(args, "extra", [])  # another server (bgqueue_case.py: --host / --port)
        self.log = open(self.log_path, "a", encoding="utf-8")
        self.log.write(f"\n===== {time.strftime('%Y-%m-%d %H:%M:%S')} {' '.join(cmd)}\n")
        self.log.flush()
        self.proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=self.log, stderr=subprocess.STDOUT)
        self.client = ControlClient(self.control, connect_timeout=60)

        def in_game():
            # The first map load can keep the game thread from answering
            # (game_thread_timeout) for a while; ask again.
            try:
                state = self.client.state(["scene", "hero"])
            except Exception:  # noqa: BLE001 - ControlError while loading
                return None
            return state if state.get("scene") == "online" and not state.get("loading") and \
                state.get("hero", {}).get("id") else None

        if not wait_until(in_game, 120, 1.0):
            self.close()
            raise RuntimeError(f"{name}: not in game after 120 s")

    def state(self, fields):
        return self.client.state(fields)

    def say(self, line, gap=1.2):
        self.client.input([{"kind": "say", "text": line}])
        time.sleep(gap)

    def key(self, key, mods=None):
        action = {"kind": "key", "key": key}
        if mods:
            action["mods"] = mods
        self.client.input([action])

    def click(self, x, y, mods=None):
        action = {"kind": "click", "x": x, "y": y}
        if mods:
            action["mods"] = mods
        self.client.input([action])

    def move(self, x, y, mods=None):
        action = {"kind": "move", "x": x, "y": y}
        if mods:
            action["mods"] = mods
        self.client.input([action])

    def shot(self, name):
        data = self.client.screenshot()
        path = os.path.join(self.args.out, name)
        with open(path, "wb") as f:
            f.write(base64.b64decode(data.pop("png_base64")))
        return os.path.basename(path)

    def hero(self):
        return self.state(["hero"]).get("hero", {})

    def map(self):
        return self.state(["scene"]).get("map")

    def log_mark(self):
        self.log.flush()
        return os.path.getsize(self.log_path)

    def log_since(self, mark):
        self.log.flush()
        with open(self.log_path, encoding="utf-8", errors="replace") as f:
            f.seek(mark)
            return f.read()

    def seq(self):
        return self.state(["focus"])["event_seq"]

    def events(self, after, types=None):
        return self.client.events(after, types=types, limit=500)["events"]

    def close(self):
        try:
            self.client.close()
        finally:
            self.proc.terminate()
            try:
                self.proc.wait(timeout=20)
            except subprocess.TimeoutExpired:
                self.proc.kill()
            self.log.close()


def hero_screen(s):
    """The hero's feet on the screen (its unit box)."""
    me = s.hero().get("id")
    for u in s.state(["units"]).get("units", []):
        if u.get("id") == me:
            l, t, r, b = u["box"]
            return (l + r) / 2, b - 4
    return 640, 420


def cells_per_px(s):
    """Walk 150 px right of the hero and see how many cells that was (calibration)."""
    x, y = hero_screen(s)
    before = s.hero()["cell"]
    s.click(x + 150, y)
    time.sleep(2.5)
    after = s.hero()["cell"]
    dx = after[0] - before[0]
    return (150.0 / dx) if dx else 30.0


def set_hotkeys(cid, rows):
    """rows: (hotkey, skill, level); type 1 = skill (rathena `hotkey`)."""
    DB.delete_hotkeys(cid, [r[0] for r in rows])
    DB.insert_hotkeys(cid, [(k, 1, sk, lv) for k, sk, lv in rows])


def place(cid, where):
    m, x, y = where
    DB.set_position(cid, m, x, y)


# --- phases ------------------------------------------------------------------

def phase_warp(args, report):
    # As round 3 (11_116 ... 4056_2242): a level 99 hero with a level 99
    # partner next to it (both show the Level99Bubble aura), a trap laid,
    # @warp izlude and back.
    cid, _ = ACCOUNTS["skilltest3"]
    set_hotkeys(cid, [(0, 115, 5)])
    place(cid, FIELD)
    place(ACCOUNTS["skilltest4"][0], (FIELD[0], FIELD[1] - 2, FIELD[2]))
    partner = Session(args, "skilltest4", "warp_partner")
    s = Session(args, "skilltest3", "warp")
    out = report.setdefault("warp", {"shots": []})
    try:
        for line in ("@jobchange 11", "@allskill", "@item 1065 20", "@heal"):
            s.say(line)
        x, y = hero_screen(s)
        seq = s.seq()
        s.key("F1")
        wait_until(lambda: s.state(["aim"]).get("aim"), 3)
        s.click(x + 90, y)
        unit = s.client.wait_event(seq, 6000, ["skill_unit"])
        out["trap"] = (unit.get("event") or {}).get("data")
        out["shots"].append(s.shot("B0_trap.png"))
        for cycle in range(args.warp_cycles):
            s.say("@warp izlude", 0.5)
            wait_until(lambda: s.map() == "izlude", 20)
            time.sleep(2)
            out["shots"].append(s.shot(f"B{cycle}_1_izlude.png"))
            seq = s.seq()
            s.say(f"@warp {FIELD[0]} {FIELD[1]} {FIELD[2]}", 0.1)
            wait_until(lambda: s.map() == FIELD[0] and not s.state(["scene"]).get("loading"), 20)
            for i, wait in enumerate((0.3, 1.5, 4)):
                time.sleep(wait)
                out["shots"].append(s.shot(f"B{cycle}_{2 + i}_back_{wait}s.png"))
            out.setdefault("effects_after_back", []).append(
                [e["data"] for e in s.events(seq, ["effect", "skill_unit", "asset_missing"])])
    finally:
        s.close()
        partner.close()


def phase_ground(args, report):
    cid, _ = ACCOUNTS["skilltest1"]
    set_hotkeys(cid, [(0, 285, 5)])
    place(cid, FIELD)
    s = Session(args, "skilltest1", "ground")
    out = report.setdefault("ground", {"shots": []})
    try:
        for line in ("@jobchange 16", "@allskill", "@item 715 5", "@heal"):
            s.say(line)
        px = cells_per_px(s)
        out["px_per_cell"] = px
        start = s.hero()["cell"]
        x, y = hero_screen(s)
        mark, seq = s.log_mark(), s.seq()
        s.key("F1")
        wait_until(lambda: s.state(["aim"]).get("aim"), 3)
        s.click(x + 6 * px, y)
        used = s.client.wait_event(seq, 8000, ["skill_use"], {"skill": 285})
        data = (used.get("event") or {}).get("data", {})
        out["skill_use"] = data
        result = s.client.wait_event(seq, 8000, ["skill_result"], {"skill": 285})
        out["skill_result"] = (result.get("event") or {}).get("data")
        out["shots"].append(s.shot("A1_volcano.png"))
        end = s.hero()["cell"]
        cell = data.get("cell") or [0, 0]
        out["start"], out["end"], out["target"] = start, end, cell
        out["start_distance"] = max(abs(cell[0] - start[0]), abs(cell[1] - start[1]))
        out["end_distance"] = max(abs(cell[0] - end[0]), abs(cell[1] - end[1]))
        text = s.log_since(mark)
        out["sent"] = [l for l in text.splitlines() if "-> 0x" in l][:20]
        out["ok"] = bool(data.get("sent")) and out["start_distance"] > 2 and out["end_distance"] <= 2 and bool(
            (out["skill_result"] or {}).get("ok"))
        print("ground", json.dumps({k: out[k] for k in ("start", "end", "target", "ok")}), flush=True)
    finally:
        s.close()


def phase_target(args, report):
    cid, _ = ACCOUNTS["skilltest1"]
    set_hotkeys(cid, [(1, 5, 10)])
    place(cid, FIELD)
    s = Session(args, "skilltest1", "target")
    out = report.setdefault("target", {"shots": []})
    try:
        for line in ("@jobchange 7", "@allskill", "@heal"):
            s.say(line)
        before = {u["id"] for u in s.state(["units"]).get("units", [])}
        s.say("@monster 1078 1", 2)  # Red Plant: does not move
        plant = wait_until(lambda: next((u for u in s.state(["units"]).get("units", [])
                                         if u.get("kind") == "monster" and u["id"] not in before), None), 8)
        if not plant:
            out["error"] = "no plant"
            return
        # Walk away from it.
        x, y = hero_screen(s)
        s.click(x - 200, y)
        time.sleep(3)
        plant = next(u for u in s.state(["units"]).get("units", []) if u["id"] == plant["id"])
        start = s.hero()["cell"]
        out["start_distance"] = max(abs(plant["cell"][0] - start[0]), abs(plant["cell"][1] - start[1]))
        seq = s.seq()
        s.key("F2")
        wait_until(lambda: s.state(["aim"]).get("aim"), 3)
        l, t, r, b = plant["box"]
        s.click((l + r) / 2, (t + b) / 2)
        hit = s.client.wait_event(seq, 8000, ["skill_hit"], {"skill": 5})
        out["skill_hit"] = (hit.get("event") or {}).get("data")
        out["shots"].append(s.shot("A2_bash.png"))
        out["end_distance"] = max(abs(plant["cell"][0] - s.hero()["cell"][0]), abs(plant["cell"][1] - s.hero()["cell"][1]))
        out["ok"] = out["start_distance"] > 2 and bool(out["skill_hit"])
        print("target", json.dumps({k: out.get(k) for k in ("start_distance", "end_distance", "ok")}), flush=True)
        s.say("@killmonster2", 0.5)
    finally:
        s.close()


def unit_named(s, name):
    for u in s.state(["units"]).get("units", []):
        if u.get("name") == name:
            return u
    return None


def phase_pvp(args, report):
    out = report.setdefault("pvp", {"shots": []})
    a = Session(args, "skilltest3", "pvp_a")
    b = Session(args, "skilltest4", "pvp_b")
    try:
        a.say("@jobchange 7", 1.2)  # a Knight hits bare-handed (a Hunter needs arrows: 0x013b)
        a.say("@warp pvp_y_1-1", 2)
        wait_until(lambda: a.map() == "pvp_y_1-1", 15)
        b.say("@jumpto SkillTest3", 2)
        wait_until(lambda: b.map() == "pvp_y_1-1", 15)
        time.sleep(1)
        for who in (a, b):
            who.say("@heal")
        # A steps two cells away so the boxes do not overlap.
        x, y = hero_screen(a)
        a.click(x + 70, y)
        time.sleep(2)
        other = wait_until(lambda: unit_named(a, "SkillTest4"), 5)
        if not other:
            out["error"] = "SkillTest4 not on A's screen"
            return
        l, t, r, bt = other["box"]
        cx, cy = (l + r) / 2, (t + bt) / 2
        a.move(cx, cy)
        time.sleep(0.4)
        out["cursor_pvp"] = a.state(["focus"]).get("cursor_type")
        out["shots"].append(a.shot("D1_pvp_cursor.png"))
        hp0 = b.hero().get("hp")
        mark = a.log_mark()
        a.click(cx, cy)
        time.sleep(3)
        out["b_hp"] = [hp0, b.hero().get("hp")]
        text = a.log_since(mark)
        out["pvp_sent"] = [l for l in text.splitlines() if "-> 0x0437" in l][:5]
        out["shots"].append(a.shot("D2_pvp_attack.png"))
        out["shots"].append(b.shot("D2_pvp_attacked.png"))
        # Stop: a click on the ground.
        a.click(cx - 150, cy + 60)
        time.sleep(1)
        b.say("@heal")
        # No PvP (a field, no NPC crowd): plain click does not attack, Shift does
        # (the server answers it as it likes).
        a.say(f"@warp {FIELD[0]} {FIELD[1]} {FIELD[2]}", 2)
        b.say("@jumpto SkillTest3", 2)
        wait_until(lambda: a.map() == FIELD[0] and b.map() == FIELD[0], 15)
        x, y = hero_screen(a)
        a.click(x + 70, y)
        time.sleep(2)
        other = wait_until(lambda: unit_named(a, "SkillTest4"), 5)
        l, t, r, bt = other["box"]
        cx, cy = (l + r) / 2, (t + bt) / 2
        a.move(cx, cy)
        time.sleep(0.4)
        out["cursor_town"] = a.state(["focus"]).get("cursor_type")
        a.move(cx, cy, ["shift"])
        time.sleep(0.4)
        out["cursor_town_shift"] = a.state(["focus"]).get("cursor_type")
        mark = a.log_mark()
        a.click(cx, cy)
        time.sleep(1.5)
        out["town_plain_sent"] = [l for l in a.log_since(mark).splitlines() if "-> 0x0437" in l][:5]
        # The plain click walked A toward B: find B on the screen again.
        other = unit_named(a, "SkillTest4")
        l, t, r, bt = other["box"]
        cx, cy = (l + r) / 2, (t + bt) / 2
        mark = a.log_mark()
        a.click(cx, cy, ["shift"])
        time.sleep(1.5)
        out["town_shift_sent"] = [l for l in a.log_since(mark).splitlines() if "-> 0x0437" in l][:5]
        out["shots"].append(a.shot("D3_town.png"))
        # cursor_town_shift is read after the action, when the control socket
        # has let Shift go again: not checked (game_cursor_test covers it).
        out["ok"] = (out["cursor_pvp"] == 5 and bool(out["pvp_sent"]) and out["b_hp"][1] < out["b_hp"][0] and
                     out["cursor_town"] == 0 and not out["town_plain_sent"] and bool(out["town_shift_sent"]))
        print("pvp", json.dumps({k: out.get(k) for k in ("cursor_pvp", "b_hp", "cursor_town", "cursor_town_shift",
                                                          "ok")}), flush=True)
    finally:
        a.close()
        b.close()


def npc_state(s):
    w = s.state(["windows"])
    return w.get("npc_dialog"), w.get("npc", {})


def pick(s, *texts):
    """Moves the menu selection to the first option containing one of texts, then Enter."""
    _, npc = npc_state(s)
    options = npc.get("options", [])
    index = next((i for i, o in enumerate(options) if any(t.lower() in o.lower() for t in texts)), None)
    if index is None:
        raise RuntimeError(f"no option {texts!r} in {options}")
    while npc_state(s)[1].get("selected", 0) != index + 1:
        before = npc_state(s)[1].get("selected", 0)
        s.key("Down")
        time.sleep(0.1)
        if npc_state(s)[1].get("selected", 0) == before:
            break
    s.key("Return")
    time.sleep(0.8)
    return options[index]


def phase_kafra(args, report):
    cid, _ = ACCOUNTS["skilltest1"]
    place(cid, ("prontera", 146, 92))
    s = Session(args, "skilltest1", "kafra")
    out = report.setdefault("kafra", {"shots": [], "steps": []})
    try:
        s.say("@zeny 10000", 1)
        kafra = wait_until(lambda: next((u for u in s.state(["units"]).get("units", [])
                                         if u.get("kind") == "npc" and abs(u["cell"][0] - 146) <= 1
                                         and abs(u["cell"][1] - 89) <= 1), None), 10)
        if not kafra:
            out["error"] = "no Kafra at prontera 146,89"
            return
        l, t, r, b = kafra["box"]
        s.click((l + r) / 2, (t + b) / 2)
        # Talk until the menu, then Teleport -> Izlude.
        for _ in range(8):
            shown, npc = npc_state(s)
            wait = npc.get("wait")
            out["steps"].append(wait)
            if wait == "menu":
                break
            s.key("Return")
            time.sleep(0.8)
        out["steps"].append(pick(s, "Teleport", "傳送"))
        for _ in range(6):
            _, npc = npc_state(s)
            if npc.get("wait") == "menu":
                break
            s.key("Return")
            time.sleep(0.8)
        out["shots"].append(s.shot("E1_destinations.png"))
        out["steps"].append(pick(s, "Izlude", "伊斯魯得"))
        out["warped"] = bool(wait_until(lambda: s.map() == "izlude", 15))
        time.sleep(1.5)
        shown, npc = npc_state(s)
        out["dialog_after_warp"] = shown
        out["npc_after_warp"] = npc
        out["shots"].append(s.shot("E2_izlude.png"))
        out["ok"] = out["warped"] and not shown
        print("kafra", json.dumps({k: out.get(k) for k in ("warped", "dialog_after_warp", "ok")}), flush=True)
    finally:
        s.close()


PHASES = {"warp": phase_warp, "ground": phase_ground, "target": phase_target, "pvp": phase_pvp,
          "kafra": phase_kafra}
USERS = {"warp": ["skilltest3", "skilltest4"], "ground": ["skilltest1"], "target": ["skilltest1"],
         "pvp": ["skilltest3", "skilltest4"], "kafra": ["skilltest1"]}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--phases", default="warp,ground,target,pvp,kafra")
    parser.add_argument("--no-models", action="store_true", help="start the clients with --no-models")
    parser.add_argument("--warp-cycles", type=int, default=2)
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    args.out = os.path.abspath(args.out)
    os.makedirs(args.out, exist_ok=True)
    report = {"client": args.client, "started": time.strftime("%Y-%m-%d %H:%M:%S")}
    for phase in args.phases.split(","):
        users = USERS[phase]
        ids = [ACCOUNTS[u][0] for u in users]
        if DB.online_count(ids):
            raise SystemExit(f"{phase}: a test character is online")
        snaps = {u: DB.snapshot(*ACCOUNTS[u]) for u in users}
        try:
            PHASES[phase](args, report)
        except Exception as error:  # keep going; the report says what failed
            report.setdefault(phase, {})["error"] = repr(error)
            print(phase, "error", repr(error), flush=True)
        finally:
            wait_until(lambda: not DB.online_count(ids), 30)
            time.sleep(1)
            for u in users:
                DB.put_back(*ACCOUNTS[u], snaps[u])
                report.setdefault("restored", {})[f"{phase}:{u}"] = DB.snapshot(*ACCOUNTS[u]) == snaps[u]
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
    print("restored", report.get("restored"), flush=True)


if __name__ == "__main__":
    main()
