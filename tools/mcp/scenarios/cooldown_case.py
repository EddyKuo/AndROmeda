#!/usr/bin/env python3
"""Cooldown fan scenario (docs/ro-client-features/cooldown-fan.md): one GM
test account becomes a Priest, puts two skills and two items on F1-F4 (in the
database, while offline) and uses them; each step saves the whole screen and
the hero's `cooldowns` from the control socket.

  F1 AL_ANGELUS 33   Cooldown 30 s (ZC_SKILL_POSTDELAY) + the after-cast delay
  F2 AL_HEAL 28      after-cast delay only (EFST_POSTDELAY: every skill)
  F3 item 607        Yggdrasil Berry, Delay 5 s, Status Reuse_Limit_F
  F4 item 11624      Blue Syrup, Delay 10 s, no Status

  python tools/mcp/scenarios/cooldown_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/cooldown --user skilltest1 --char-id 150008

The character must be offline. At the end its job, hotkeys and the two items
are put back as they were.
"""
import argparse
import json
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mount_case import save, sql, start, stop  # noqa: E402

HOTKEYS = [(0, 1, 33, 1), (1, 1, 28, 10), (2, 0, 607, 0), (3, 0, 11624, 0)]  # hotkey, type (1 skill), id, level
ITEMS = (607, 11624)


def cooling(client):
    return client.state(["hero"]).get("hero", {}).get("cooldowns", [])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    args.out = os.path.abspath(args.out)
    os.makedirs(args.out, exist_ok=True)
    cid = args.char_id
    job = sql(f"select class from `char` where char_id={cid}")
    old_keys = sql(f"select hotkey,type,itemskill_id,skill_lvl from hotkey where char_id={cid}")
    had = {i: sql(f"select count(*) from inventory where char_id={cid} and nameid={i}") for i in ITEMS}
    if any(n != "0" for n in had.values()):
        raise SystemExit(f"the character already holds {had}: not touching its inventory")
    sql(f"delete from hotkey where char_id={cid} and hotkey<4")
    sql("insert into hotkey (char_id,hotkey,type,itemskill_id,skill_lvl) values " +
        ",".join(f"({cid},{k},{t},{i},{l})" for k, t, i, l in HOTKEYS))
    report = {"steps": []}
    proc = client = None
    try:
        proc, client, _ = start(args, args.user, args.password, "hero")
        for line in ("@jobchange 8", "@allskill", f"@item {ITEMS[0]} 5", f"@item {ITEMS[1]} 5", "@heal"):
            client.input([{"kind": "say", "text": line}])
            time.sleep(1.5)
        time.sleep(2)

        def step(name, keys=(), wait=0.4):
            for key in keys:
                client.input([{"kind": "key", "key": key}])
                time.sleep(0.15)
            time.sleep(wait)
            entry = {"step": name, "cooldowns": cooling(client)}
            entry["file"] = save(client, os.path.join(args.out, f"{name}.png"), None)
            report["steps"].append(entry)
            print(name, json.dumps(entry["cooldowns"]), flush=True)

        step("0_idle")
        step("1_heal_global", ["F2"], wait=0.15)
        time.sleep(1)
        step("2_angelus", ["F1"], wait=0.6)
        step("3_items", ["F3", "F4"], wait=0.5)
        # The skill window and the inventory show the same fans.
        client.input([{"kind": "key", "key": "S", "mods": ["alt"]}])
        time.sleep(0.3)
        client.input([{"kind": "key", "key": "E", "mods": ["alt"]}])
        step("4_windows", wait=1.5)
        step("5_later", wait=4)
        step("6_over", wait=26)
    finally:
        if client:
            stop(proc, client)
        time.sleep(2)
        sql(f"update `char` set class={job} where char_id={cid}")
        sql(f"delete from hotkey where char_id={cid} and hotkey<4")
        for row in old_keys.splitlines():
            k, t, i, l = row.split("\t")
            if int(k) < 4:
                sql(f"insert into hotkey values ({cid},{k},{t},{i},{l})")
        sql(f"delete from inventory where char_id={cid} and nameid in ({','.join(map(str, ITEMS))})")
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)


if __name__ == "__main__":
    main()
