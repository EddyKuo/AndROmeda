#!/usr/bin/env python3
"""Client fixes, fourth batch of 2026-12-12 (docs/9-archive/93-logs/935-client-fixes-2026-12-12.md
sections Q-T), checked live against the local rathena (PACKETVER 20260219) as
skilltest1 only. Each phase snapshots skilltest1 (test_backend.MariaDbBackend)
while it is offline and puts it back at the end, checked against the snapshot.

  python tools/mcp/scenarios/clientfix4_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <work>/clientfix/live4 --phases shop,fx

Phases (all on prt_fild01):
  shop  Whitesmith (4011): WS_WEAPONREFINE (477) with a Knife and Phracon, BS_REPAIRWEAPON
        (108) on oneself with a broken Knife, MC_VENDING (41) with a potion in the cart.
        The --trace log tells whether ZC_NOTIFY_WEAPONITEMLIST (0x0221), ZC_REPAIRITEMLIST
        (0x01fc) and ZC_OPENSTORE (0x012d) came, and the windows state whether they opened.
  fx    SP_KAUTE (2612) on oneself: the 1207 / 1208 sparks; SJ_NOVAEXPLOSING (2582) in the
        universe stance on a Red Plant: 1202; NC_STEALTHFIELD (2274) on a Madogear: unit 227
        and its 784 band. The effect events must not say no_row.
"""
import argparse
import json
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from clientfix_case import DB, Session, place, set_hotkeys, wait_until  # noqa: E402
from clientfix3_case import ACCOUNT, CID, FIELD, cast_on, cast_self, spawn_plant  # noqa: E402

PACKETS = ("0x0221", "0x01fc", "0x0b65", "0x012d", "0x0110")  # 0x0b65: ZC_REPAIRITEMLIST at 20260219  # the three lists, ZC_ACK_TOUSESKILL (failure)


def packet_lines(text):
    return [l.strip() for l in text.splitlines() if any(p in l for p in PACKETS)][:8]


def windows(s):
    return s.state(["windows"]).get("windows", [])


def try_list(s, out, name, key, shot):
    before = windows(s)
    mark = s.log_mark()
    cast_self(s, key)
    # BS_REPAIRWEAPON has a cast bar: wait for the list (or a failure) up to 10 s.
    wait_until(lambda: packet_lines(s.log_since(mark)) or "failed" in s.log_since(mark), 10, 0.5)
    time.sleep(1.5)
    after = windows(s)
    out[name] = {"packets": packet_lines(s.log_since(mark)), "opened": [w for w in after if w not in before]}
    out["shots"].append(s.shot(shot))
    out[name]["log"] = [l for l in s.log_since(mark).splitlines() if "failed" in l or "casting" in l][:4]
    s.key("Escape")
    time.sleep(1.5)


def phase_shop(args, report):
    set_hotkeys(CID, [(0, 477, 10), (1, 108, 1), (2, 41, 10)])
    place(CID, FIELD)
    # A Knife and a broken Knife (attribute 1) in the bag, Phracon to refine with,
    # and a Red Potion in the cart, while offline.
    DB.add_items(CID, ("nameid", "amount", "equip", "identify", "attribute"), [(1201, 1, 0, 1, 0), (1201, 1, 0, 1, 1), (1010, 5, 0, 1, 0)])
    DB.add_cart_items(CID, ("nameid", "amount", "identify"), [(501, 5, 1)])
    s = Session(args, "skilltest1", "shop")
    out = report.setdefault("shop", {"shots": []})
    try:
        for line in ("@jobchange 4011", "@allskill", "@cart 1", "@heal"):
            s.say(line)
        try_list(s, out, "refine", "F1", "Q1_refine.png")
        try_list(s, out, "repair", "F2", "Q2_repair.png")
        try_list(s, out, "vending", "F3", "Q3_vending.png")
        out["ok"] = all(out[k]["opened"] for k in ("refine", "repair", "vending"))
        print("shop", json.dumps({k: out[k] for k in ("refine", "repair", "vending", "ok")}, ensure_ascii=False),
              flush=True)
    finally:
        s.close()


def effects(s, seq):
    return [(str(e["data"].get("id")), e["data"].get("status")) for e in s.events(seq, ["effect"])]


def phase_fx(args, report):
    set_hotkeys(CID, [(0, 2612, 5), (1, 2582, 5), (2, 2274, 5)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "fx")
    out = report.setdefault("fx", {"shots": []})
    try:
        for line in ("@jobchange 4240", "@allskill", "@heal"):
            s.say(line)
        seq = s.seq()
        cast_self(s, "F1")
        time.sleep(0.4)
        out["shots"].append(s.shot("R1_kaute_sparks.png"))
        time.sleep(2)
        out["kaute"] = effects(s, seq)
        s.say("@jobchange 4239")
        for line in ("@allskill", "@useskill 2583 1 SkillTest1", "@heal"):
            s.say(line)
        plant = spawn_plant(s)
        if plant:
            seq = s.seq()
            cast_on(s, "F2", plant)
            time.sleep(0.35)
            out["shots"].append(s.shot("S1_nova.png"))
            time.sleep(2)
            out["nova"] = effects(s, seq)
            s.say("@killmonster2", 0.5)
        s.say("@jobchange 4058")
        for line in ("@allskill", "@mount", "@item 6146 10", "@heal"):
            s.say(line)
        seq = s.seq()
        cast_self(s, "F3")
        time.sleep(2.5)
        out["shots"].append(s.shot("T1_stealth_field.png"))
        out["stealth"] = effects(s, seq)
        out["units"] = [e["data"] for e in s.events(seq, ["skill_unit"])][:4]
        bad = [e for k in ("kaute", "nova", "stealth") for e in out.get(k, []) if e[1] == "no_row"]
        out["ok"] = not bad and any(i == "1207" for i, _ in out["kaute"]) and \
            any(i == "784" for i, _ in out["stealth"])
        print("fx", json.dumps({k: out.get(k) for k in ("kaute", "nova", "stealth", "units", "ok")}), flush=True)
    finally:
        s.close()


def phase_vend(args, report):
    set_hotkeys(CID, [(0, 41, 10)])
    place(CID, FIELD)
    DB.add_cart_items(CID, ("nameid", "amount", "identify"), [(501, 5, 1)])
    s = Session(args, "skilltest1", "vend")
    out = report.setdefault("vend", {"shots": []})
    try:
        for line in ("@jobchange 4011", "@allskill", "@cart 1", "@heal"):
            s.say(line)
        try_list(s, out, "vending", "F1", "Q3_vending.png")
        out["ok"] = bool(out["vending"]["opened"])
        print("vend", json.dumps(out["vending"], ensure_ascii=False), flush=True)
    finally:
        s.close()


def phase_palm(args, report):
    set_hotkeys(CID, [(0, 370, 5)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "palm")
    out = report.setdefault("palm", {"shots": []})
    try:
        for line in ("@jobchange 4016", "@allskill", "@spiritball 5", "@useskill 270 5 SkillTest1", "@heal"):
            s.say(line)
        plant = spawn_plant(s)
        if not plant:
            out["error"] = "no plant"
            return
        mark, seq = s.log_mark(), s.seq()
        cast_on(s, "F1", plant)
        time.sleep(5)
        out["effects"] = effects(s, seq)
        out["hits"] = [e["data"] for e in s.events(seq, ["skill_hit"])][:4]
        out["log"] = [l for l in s.log_since(mark).splitlines() if "370" in l or "猛虎" in l or "0x01de" in l][:10]
        out["ok"] = any(i == "376" for i, _ in out["effects"])
        print("palm", json.dumps({k: out.get(k) for k in ("effects", "hits", "log", "ok")}, ensure_ascii=False), flush=True)
        s.say("@killmonster2", 0.5)
    finally:
        s.close()


PHASES = {"shop": phase_shop, "vend": phase_vend, "fx": phase_fx, "palm": phase_palm}


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--phases", default=",".join(PHASES))
    parser.add_argument("--no-models", action="store_true")
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    args.out = os.path.abspath(args.out)
    os.makedirs(args.out, exist_ok=True)
    report = {"client": args.client, "started": time.strftime("%Y-%m-%d %H:%M:%S")}
    for phase in args.phases.split(","):
        if DB.online_count([CID]):
            raise SystemExit(f"{phase}: skilltest1 is online")
        snap = DB.snapshot(CID, ACCOUNT)
        try:
            PHASES[phase](args, report)
        except Exception as error:  # keep going; the report says what failed
            report.setdefault(phase, {})["error"] = repr(error)
            print(phase, "error", repr(error), flush=True)
        finally:
            wait_until(lambda: not DB.online_count([CID]), 30)
            time.sleep(1)
            DB.put_back(CID, ACCOUNT, snap)
            report.setdefault("restored", {})[phase] = DB.snapshot(CID, ACCOUNT) == snap
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
    print("restored", report.get("restored"), flush=True)


if __name__ == "__main__":
    main()
