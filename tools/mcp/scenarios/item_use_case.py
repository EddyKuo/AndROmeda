#!/usr/bin/env python3
"""Item use effects (docs/3-features/32-skills/328-item-use-effects.md): one GM test account gets potions and
a buff item, uses each from the bag (double click), and checks that the client plays the drinking
effect the item id picks (ro_client/src/effects/item_use_effects.hpp) on its hero.

Per item the report keeps the ZC_USE_ITEM_ACK the client logged, the `effect` event (id, unit,
status), HP before and after, and two screenshots around the hero (as the ack comes, 0.6 s later).

  RO_TEST_BACKEND=postgres python tools/mcp/scenarios/item_use_case.py \\
      --client build/ro_client/Release/ro_client.exe --cwd . --out <tmp>/item_use \\
      --host 127.0.0.1 --port 7980 --user skilltest1

Works against rathena (port 6900) and ro_server alike. The account must be GM (@item, @heal,
@delitem) and the character must not hold any of ITEMS before the run: the script gives them with
@item, uses one of each, takes the rest back with @delitem and heals in full at the end. It does not
touch the database.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient, ControlError  # noqa: E402

# item id -> (name, effect the client should play): rustnarok-client src/fx/effects.txt `item` lines,
# effect names from roBrowserLegacy src/DB/Effects/EffectConst.js.
ITEMS = {
    501: ("Red Potion", 204),        # EF_POTION1
    502: ("Orange Potion", 205),     # EF_POTION2
    503: ("Yellow Potion", 206),     # EF_POTION3
    504: ("White Potion", 207),      # EF_POTION4
    505: ("Blue Potion", 208),       # EF_POTION5
    656: ("Awakening Potion", 219),  # EF_POTION_ (sc_start SC_ASPDPOTION1)
    12043: ("Fried Grasshopper Legs", 593),  # STR food: sc_start SC_FOOD_STR,...; food_str.str
}


def wait_until(predicate, timeout, step=0.3):
    deadline = time.time() + timeout
    while time.time() < deadline:
        try:
            value = predicate()
        except ControlError:  # game_thread_timeout while the map loads
            value = None
        if value:
            return value
        time.sleep(step)
    return None


def events_since(path, offset):
    """Events written after offset, each as {"type", "seq", **data}."""
    if not os.path.exists(path):
        return [], offset
    with open(path, "rb") as f:
        f.seek(offset)
        text = f.read().decode("utf-8")
        offset = f.tell()
    events = []
    for line in text.splitlines():
        if line.strip():
            raw = json.loads(line)
            events.append({"type": raw.get("type"), "seq": raw.get("seq"), **raw.get("data", {})})
    return events, offset


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--host", default="127.0.0.1")
    parser.add_argument("--port", type=int, default=6900)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--blvl", type=int, default=0,
                        help="@blvl this many levels first (Awakening Potion needs base level 40; throwaway characters only)")
    parser.add_argument("--items", default=",".join(map(str, ITEMS)), help="item ids to use, from ITEMS")
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    args.out = os.path.abspath(args.out)
    os.makedirs(args.out, exist_ok=True)
    items = [int(x) for x in args.items.split(",")]
    control = os.path.join(args.out, "control.json")
    event_log = os.path.join(args.out, "events.jsonl")
    for path in (control, event_log):
        if os.path.exists(path):
            os.remove(path)
    cmd = [args.client, "--online", "--host", args.host, "--port", str(args.port), "--user", args.user,
           "--password", args.password, "--no-prefs", "--no-bgm", "--mute", "--hover-at", "1279,799", "--trace",
           "--control", control, "--control-mode", "input", "--event-log", event_log]
    log = open(os.path.join(args.out, "client.log"), "w", encoding="utf-8")
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
    report = {"command": cmd, "items": [], "ok": False}
    client = None
    given = False
    try:
        client = ControlClient(control, connect_timeout=60)
        ready = wait_until(lambda: (lambda s: s if s.get("scene") == "online" and not s.get("loading")
                                    and s.get("hero", {}).get("id") else None)(client.state(["scene", "hero"])), 90)
        if not ready:
            raise RuntimeError("not in game after 90 s")
        hero_id = ready["hero"]["id"]
        client.input([{"kind": "key", "key": "E", "mods": ["alt"]}])  # the bag (state lists its slots while shown)
        time.sleep(1)
        before = client.state(["windows"]).get("bag", {}).get("slots", [])
        held = sorted({s["item_id"] for s in before} & set(items))
        if held:
            raise SystemExit(f"the character already holds {held}: not touching its inventory")
        if args.blvl:
            client.input([{"kind": "say", "text": f"@blvl {args.blvl}"}])
            time.sleep(1.5)
        given = True
        for line in [f"@item {i} 2" for i in items]:
            client.input([{"kind": "say", "text": line}])
            time.sleep(0.8)
        hp = client.state(["hero"])["hero"]["hp"]
        client.input([{"kind": "say", "text": f"@heal -{max(hp - 1, 0)} 0"}])  # room for the potions to heal
        time.sleep(0.8)
        _, offset = events_since(event_log, 0)
        for item in items:
            name, want = ITEMS[item]
            hp_before = client.state(["hero"])["hero"]["hp"]
            slot = next((s for s in client.state(["windows"]).get("bag", {}).get("slots", []) if s["item_id"] == item),
                        None)
            entry = {"item": item, "name": name, "want_effect": want, "hp_before": hp_before}
            if slot is None:
                entry["result"] = "not in bag"
                report["items"].append(entry)
                continue
            client.input([{"kind": "click", "x": slot["x"], "y": slot["y"], "clicks": 2}])
            got = wait_until(lambda: [e for e in events_since(event_log, offset)[0]
                                      if e.get("type") == "effect" and str(e.get("id")) == str(want)
                                      and e.get("unit") == hero_id], 5, 0.1)
            hero = next(u for u in client.state(["units"])["units"] if u.get("id") == hero_id)
            box = hero["box"]
            crop = {"x": max(0, int(box[0]) - 90), "y": max(0, int(box[1]) - 110), "w": 220, "h": 230}
            for tag, delay in (("ack", 0.0), ("later", 0.6)):
                time.sleep(delay)
                shot = client.screenshot(crop=crop)
                file = f"{item}_{tag}.png"
                with open(os.path.join(args.out, file), "wb") as f:
                    f.write(base64.b64decode(shot.pop("png_base64")))
                entry[f"shot_{tag}"] = file
            new, offset = events_since(event_log, offset)
            entry["effects"] = [{k: e.get(k) for k in ("id", "unit", "status", "files", "instances")}
                                for e in new if e.get("type") == "effect"]
            entry["hp_after"] = client.state(["hero"])["hero"]["hp"]
            entry["result"] = "PASS" if got and got[0].get("status") == "scheduled" else "FAIL"
            report["items"].append(entry)
            print(item, name, entry["result"], json.dumps([(e["id"], e["status"]) for e in entry["effects"]]), flush=True)
            time.sleep(1.2)  # item_use_interval and the effect's end
        report["ok"] = all(e["result"] == "PASS" for e in report["items"])
    finally:
        if client and given:  # take back what is left of the items given
            for item in items:
                client.input([{"kind": "say", "text": f"@delitem {item} 2"}])
                time.sleep(0.6)
            client.input([{"kind": "say", "text": "@heal"}])  # HP and SP back to full (the run lowered HP)
            time.sleep(0.8)
        if client:
            client.close()
        proc.terminate()
        try:
            proc.wait(timeout=20)
        except subprocess.TimeoutExpired:
            proc.kill()
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
    print("ALL PASS" if report["ok"] else "SOME FAILED")
    return 0 if report["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
