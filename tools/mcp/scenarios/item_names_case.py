#!/usr/bin/env python3
"""Names of players on items (docs/5-research/53-server/53e-names-on-items.md): potions, forged weapons and the wedding ring
that the NPC in Prontera engraves.

A GM character of a throwaway ro_server gets, with @item2, potions of another player, of itself and of nobody, and a
weapon forged with three Star Crumbs; rests the mouse on each and opens the item window; then goes to prt_in 285,167
with a plain wedding ring and has the partner's name engraved. The names have to be read off the shots: the trace
says only what the server sent.

  python tools/mcp/scenarios/item_names_case.py --client build/ro_client/Release/ro_client.exe --cwd <repo> --out OUT \\
      --port 7930 --user USER --char-id ID --partner PARTNER_ID     (the password in RO_TEST_PASSWORD)

The character needs partner_id = PARTNER_ID in the database, an empty bag and a GM group.
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from item_use_case import wait_until  # noqa: E402  (goes on when the game thread is busy loading)
from npc_markup_case import ControlClient, click_unit, key, log_size, npc_near, seen, shot  # noqa: E402

POTION, MAIN_GAUCHE, RING = 547, 1207, (2634, 2635)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, required=True)
    parser.add_argument("--user", required=True)
    parser.add_argument("--char-id", type=int, required=True)
    parser.add_argument("--partner", type=int, required=True)
    parser.add_argument("--female", action="store_true", help="the character is a woman: the bride's ring")
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    control, log_path = os.path.join(out, "control.json"), os.path.join(out, "client.log")
    if os.path.exists(control):
        os.remove(control)
    ring = RING[args.female]
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", "--host", args.host, "--port", str(args.port),
                             "--user", args.user, "--password", os.environ["RO_TEST_PASSWORD"],
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    checks, report = {}, {}
    report["checks"] = checks

    def say(client, text, pause=0.8):
        client.input([{"kind": "say", "text": text}])
        time.sleep(pause)

    def slots(client):
        return client.state(["windows"]).get("bag", {}).get("slots", [])

    def look(client, slot, name):
        client.input([{"kind": "move", "x": slot["x"] - 6, "y": slot["y"] - 6}])
        time.sleep(0.3)
        client.input([{"kind": "move", "x": slot["x"], "y": slot["y"]}])
        time.sleep(1.2)
        shot(client, os.path.join(out, name + ".png"))

    def tab(client, share):
        """The bag's tabs under its title bar (InventoryWindow::pick), as item_tooltip_case.py picks them."""
        frame = client.state(["windows"])["window_frames"]["inventory"]
        client.input([{"kind": "click", "x": frame[0] + frame[2] * share, "y": frame[1] + 34}])
        time.sleep(0.8)

    def words(char_id):
        return f"{char_id & 0xffff} {char_id >> 16}"

    try:
        client = ControlClient(control, connect_timeout=90)
        checks["in game"] = bool(wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
            client.state(["scene"])), 120))
        time.sleep(3)
        say(client, f"@item2 {POTION} 3 1 0 0 254 0 {words(args.partner)}", 1.2)
        shot(client, os.path.join(out, "1_pickup_of_the_other.png"))
        say(client, f"@item2 {POTION} 3 1 0 0 254 0 {words(args.char_id)}", 0.5)
        shot(client, os.path.join(out, "2_pickup_of_my_own.png"))
        say(client, f"@item {POTION} 2")
        say(client, f"@item2 {MAIN_GAUCHE} 1 1 0 0 255 {3 * 1280 + 3} {words(args.partner)}")
        say(client, f"@item {ring} 1")
        client.input([{"kind": "key", "key": "E", "mods": ["alt"]}])
        time.sleep(1.2)
        potions = [s for s in slots(client) if s["item_id"] == POTION]
        checks["three stacks of the potion"] = len(potions) == 3
        for i, slot in enumerate(potions):
            look(client, slot, f"3_potion_{i}")
        if potions:
            client.input([{"kind": "click", "x": potions[0]["x"], "y": potions[0]["y"], "button": "right"}])
            time.sleep(1)
            shot(client, os.path.join(out, "4_item_window.png"))
            key(client, "Escape")
        tab(client, 0.37)
        for name, item in (("5_forged", MAIN_GAUCHE), ("6_plain_ring", ring)):
            slot = next((s for s in slots(client) if s["item_id"] == item), None)
            checks[name] = slot is not None
            if slot:
                look(client, slot, name)
        client.input([{"kind": "key", "key": "E", "mods": ["alt"]}])

        say(client, "@zeny 50000")
        say(client, "@warp prt_in 283 166")
        checks["at the engraver's"] = bool(wait_until(
            lambda: (lambda s: s.get("map") == "prt_in" and not s.get("loading"))(client.state(["scene"])), 60))
        time.sleep(3)
        npc = npc_near(client, (285, 167))
        report["npc"] = npc
        checks["the engraver stands there"] = npc is not None and npc["cell"] == [285, 167]
        if npc:
            mark = log_size(log_path)
            click_unit(client, npc)
            checks["asks"] = bool(wait_until(lambda: seen(log_path, mark, "npc next"), 8))
            shot(client, os.path.join(out, "7_asks.png"))
            key(client, "Return")
            checks["menu"] = bool(wait_until(lambda: seen(log_path, mark, "npc menu"), 8))
            shot(client, os.path.join(out, "8_menu.png"))
            mark = log_size(log_path)
            key(client, "Return")
            checks["done"] = bool(wait_until(lambda: seen(log_path, mark, "刻好了"), 8))
            shot(client, os.path.join(out, "9_done.png"))
            key(client, "Return")
        client.input([{"kind": "key", "key": "E", "mods": ["alt"]}])
        time.sleep(1)
        slot = next((s for s in slots(client) if s["item_id"] == ring), None)
        if slot is None:
            tab(client, 0.37)
            slot = next((s for s in slots(client) if s["item_id"] == ring), None)
        checks["the ring is in the bag"] = slot is not None
        if slot:
            look(client, slot, "10_engraved_ring")
    except Exception as error:
        report["error"] = repr(error)
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
    report["passed"] = "error" not in report and all(checks.values())
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps(report, indent=1, ensure_ascii=False))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
