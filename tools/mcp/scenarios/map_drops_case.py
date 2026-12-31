#!/usr/bin/env python3
"""The drops on the world map (docs/3-features/33-ui/336-world-map-monsters.md section 7).

  1_card        the world map, the mouse on a field: each monster with what it drops and how often
  2_map         a right click on it: the list of the 掉落物 window
  3_item        "/drops 藍色藥草": every place, dungeons too
  4_marked      看大地圖: the maps where it drops
  5_monster     "/drops 光芒草"
  6_matches     "/drops 藥草": several items

  python tools/mcp/scenarios/map_drops_case.py --client build/ro_client/Release/ro_client.exe --cwd <repo> --out OUT \\
      --port 7930 --user USER --appearance <tables>/appearance_db.json     (the password in RO_TEST_PASSWORD)

mob_drops.tsv lies beside appearance_db.json. Any character will do; nothing on the server changes.
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from item_use_case import wait_until  # noqa: E402  (goes on when the game thread is busy loading)
from npc_markup_case import ControlClient, shot  # noqa: E402

SECTION, SHOW_MAP, ROW = 2, 9, 5  # WorldMapWindow::Action, DropWindow::Action


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, required=True)
    parser.add_argument("--user", required=True)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--map", default="prt_fild08", help="the field to look at, on the first world map")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    control, log_path = os.path.join(out, "control.json"), os.path.join(out, "client.log")
    if os.path.exists(control):
        os.remove(control)
    with open(os.path.join(os.path.dirname(args.appearance), "world_info.tsv"), encoding="utf-8") as tables:
        fields = [row.split("\t")[2] for row in tables if row.startswith("sect\tworldmap.jpg\t")]
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", "--host", args.host, "--port", str(args.port),
                             "--user", args.user, "--password", os.environ["RO_TEST_PASSWORD"],
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    checks = {}
    report = {"checks": checks}

    def panel(client, wanted):
        """The world_info panel that has these actions."""
        for p in client.state(["windows"]).get("window_panels", {}).get("world_info", []):
            if wanted(p["hots"]):
                return p
        return None

    def middle(hot):
        return {"x": hot[0] + hot[2] / 2, "y": hot[1] + hot[3] / 2}

    def say(client, text, name):
        client.input([{"kind": "say", "text": text}])
        time.sleep(1)
        shot(client, os.path.join(out, name + ".png"))

    try:
        client = ControlClient(control, connect_timeout=90)
        checks["in game"] = bool(wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
            client.state(["scene"])), 120))
        time.sleep(3)
        client.input([{"kind": "key", "key": "0", "mods": ["alt"]}])
        time.sleep(1.5)
        world = panel(client, lambda hots: sum(1 for h in hots if h[4] == SECTION) > 20)
        checks["the world map is open"] = world is not None
        field = next(h for h in world["hots"] if h[4] == SECTION and h[5] == fields.index(args.map))
        at = middle(field)
        client.input([{"kind": "move", **at}])
        time.sleep(1)
        shot(client, os.path.join(out, "1_card.png"))
        client.input([{"kind": "click", **at, "button": "right"}])
        time.sleep(1)
        shot(client, os.path.join(out, "2_map.png"))
        drops = panel(client, lambda hots: sum(1 for h in hots if h[4] == ROW) > 10 and sum(1 for h in hots if h[4] == SECTION) < 5)
        checks["the drops of the map"] = drops is not None
        say(client, "/drops 藍色藥草", "3_item")
        drops = panel(client, lambda hots: any(h[4] == SHOW_MAP for h in hots))
        checks["the places of the item"] = drops is not None and sum(1 for h in drops["hots"] if h[4] == ROW) > 5
        if drops:
            client.input([{"kind": "click", **middle(next(h for h in drops["hots"] if h[4] == SHOW_MAP))}])
            time.sleep(1)
            client.input([{"kind": "move", **at}])
            time.sleep(1)
            shot(client, os.path.join(out, "4_marked.png"))
        say(client, "/drops 光芒草", "5_monster")
        say(client, "/drops 藥草", "6_matches")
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
