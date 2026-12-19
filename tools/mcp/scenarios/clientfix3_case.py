#!/usr/bin/env python3
"""Client fixes, third batch of 2026-12-12 (docs/9-archive/93-logs/935-client-fixes-2026-12-12.md
sections J-N), checked live against the local rathena (PACKETVER 20260219) as
skilltest1 only. Each phase snapshots skilltest1 (test_backend.MariaDbBackend)
while it is offline and puts it back at the end, checked against the snapshot.

  python tools/mcp/scenarios/clientfix3_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <work>/clientfix/live3b --phases charm,feel,kaite,chain,spiral

Phases (all on prt_fild01):
  charm   Kagerou KO_KAHU_ENTEN (3015): ZC_SPIRITS_ATTRIBUTE comes, the fire charm circles the hero.
  feel    Star Gladiator SG_FEEL (427) lv 1: ZC_STARPLACE opens the yes / no menu, "yes"
          sends CZ_AGREE_STARPLACE and the ZC_STARSKILL notice follows.
  kaite   Soul Linker SL_KAITE (465) on oneself: EFST_KAITE (153) on, the 419 body copies.
  chain   Warlock WL_CHAINLIGHTNING (2214) on a Red Plant: the cast plays 1635 / 1636.
  spiral  Rebellion with a rifle and bullets (DB, offline), RL_MASS_SPIRAL (2553) on a
          Red Plant: the damage packet plays 1063.
"""
import argparse
import json
import os
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from clientfix_case import (DB, Session, hero_screen, npc_state, pick, place, set_hotkeys,  # noqa: E402
                            wait_until)

CID, ACCOUNT = 150008, 2000005  # skilltest1
FIELD = ("prt_fild01", 190, 370)  # open ground: 227,167 is under the tree tops


def effect_ids(s, seq):
    return [str(e["data"].get("id")) for e in s.events(seq, ["effect"])]


def cast_self(s, key):
    x, y = hero_screen(s)
    s.key(key)
    if wait_until(lambda: s.state(["aim"]).get("aim"), 1.5):
        s.click(x, y - 30)


def spawn_plant(s):
    before = {u["id"] for u in s.state(["units"]).get("units", [])}
    s.say("@monster 1078 1", 2)  # Red Plant: does not move
    return wait_until(lambda: next((u for u in s.state(["units"]).get("units", [])
                                    if u.get("kind") == "monster" and u["id"] not in before), None), 8)


def cast_on(s, key, unit):
    s.key(key)
    wait_until(lambda: s.state(["aim"]).get("aim"), 3)
    l, t, r, b = unit["box"]
    s.click((l + r) / 2, (t + b) / 2)


def phase_charm(args, report):
    set_hotkeys(CID, [(0, 3015, 1)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "charm")
    out = report.setdefault("charm", {"shots": []})
    try:
        for line in ("@jobchange 4211", "@allskill", "@item 6512 10", "@heal"):
            s.say(line)
        mark = s.log_mark()
        for _ in range(3):
            s.key("F1")
            time.sleep(1.5)
        text = s.log_since(mark)
        out["charm_lines"] = [l for l in text.splitlines() if "charms " in l][:6]
        time.sleep(1.5)
        out["shots"].append(s.shot("J1_fire_charms.png"))
        out["ok"] = any(" type 3 on " in l and not l.split("charms ")[1].startswith("0 ") for l in out["charm_lines"])
        print("charm", json.dumps({k: out[k] for k in ("charm_lines", "ok")}, ensure_ascii=False), flush=True)
    finally:
        s.close()


def phase_feel(args, report):
    set_hotkeys(CID, [(0, 427, 1)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "feel")
    out = report.setdefault("feel", {"shots": []})
    try:
        for line in ("@jobchange 4047", "@allskill", "@heal"):
            s.say(line)
        mark, seq = s.log_mark(), s.seq()
        s.key("F1")
        asked = wait_until(lambda: npc_state(s)[0] and npc_state(s)[1].get("options"), 8)
        out["options"] = asked
        out["shots"].append(s.shot("M1_starplace_prompt.png"))
        if asked:
            out["picked"] = pick(s, "是")
        time.sleep(2)
        out["dialog_after"] = npc_state(s)[0]
        text = s.log_since(mark)
        out["agree_sent"] = [l for l in text.splitlines() if "0x0254" in l][:3]
        out["starskill"] = [l for l in text.splitlines() if "0x020e" in l][:3]
        out["effects"] = effect_ids(s, seq)
        out["shots"].append(s.shot("M2_starplace_saved.png"))
        regs = "\n".join("\t".join(r) for r in DB.char_num_vars_like(CID, "PC_FEEL"))
        out["feel_reg"] = regs
        out["ok"] = bool(asked) and bool(out["agree_sent"]) and bool(out["starskill"]) and not out["dialog_after"]
        print("feel", json.dumps({k: out.get(k) for k in ("options", "agree_sent", "feel_reg", "effects", "ok")},
                                 ensure_ascii=False), flush=True)
    finally:
        s.close()


def phase_kaite(args, report):
    set_hotkeys(CID, [(0, 465, 7)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "kaite")
    out = report.setdefault("kaite", {"shots": []})
    try:
        for line in ("@jobchange 4049", "@allskill", "@item 7321 5", "@heal"):
            s.say(line)
        seq = s.seq()
        cast_self(s, "F1")
        time.sleep(2.5)
        out["effects"] = effect_ids(s, seq)
        out["statuses"] = [e["data"] for e in s.events(seq, ["status"])][:6]
        out["shots"].append(s.shot("K1_kaite.png"))
        out["ok"] = "419" in out["effects"]
        print("kaite", json.dumps({k: out.get(k) for k in ("effects", "ok")}), flush=True)
    finally:
        s.close()


def phase_chain(args, report):
    set_hotkeys(CID, [(0, 2214, 5)])
    place(CID, FIELD)
    s = Session(args, "skilltest1", "chain")
    out = report.setdefault("chain", {"shots": []})
    try:
        for line in ("@jobchange 4055", "@allskill", "@heal"):
            s.say(line)
        plant = spawn_plant(s)
        if not plant:
            out["error"] = "no plant"
            return
        seq = s.seq()
        cast_on(s, "F1", plant)
        time.sleep(1.2)
        out["shots"].append(s.shot("L1_chain_cast.png"))
        time.sleep(4)
        out["effects"] = effect_ids(s, seq)
        out["ok"] = "1635" in out["effects"] and "1636" in out["effects"]
        print("chain", json.dumps({k: out.get(k) for k in ("effects", "ok")}), flush=True)
        s.say("@killmonster2", 0.5)
    finally:
        s.close()


def phase_spiral(args, report):
    set_hotkeys(CID, [(0, 2553, 5)])
    place(CID, FIELD)
    # A rifle (13150 Branch, two-handed: EQP_HAND_R | EQP_HAND_L = 34) and bullets
    # (13200, EQP_AMMO 32768) worn, as Rebellion (4215), while offline.
    DB.set_job(CID, 4215)
    DB.add_items(CID, ("nameid", "amount", "equip", "identify"), [(13150, 1, 34, 1), (13200, 200, 32768, 1)])
    s = Session(args, "skilltest1", "spiral")
    out = report.setdefault("spiral", {"shots": []})
    try:
        for line in ("@allskill", "@item 7663 10", "@heal"):  # 7663: its item cost (skill_db ItemCost)
            s.say(line)
        plant = spawn_plant(s)
        if not plant:
            out["error"] = "no plant"
            return
        seq = s.seq()
        cast_on(s, "F1", plant)
        hit = s.client.wait_event(seq, 8000, ["skill_hit"], {"skill": 2553})
        out["skill_hit"] = (hit.get("event") or {}).get("data")
        time.sleep(0.6)
        out["shots"].append(s.shot("L2_mass_spiral.png"))
        time.sleep(1.5)
        out["effects"] = effect_ids(s, seq)
        out["ok"] = "1063" in out["effects"]
        print("spiral", json.dumps({k: out.get(k) for k in ("skill_hit", "effects", "ok")}), flush=True)
        s.say("@killmonster2", 0.5)
    finally:
        s.close()


PHASES = {"charm": phase_charm, "feel": phase_feel, "kaite": phase_kaite, "chain": phase_chain,
          "spiral": phase_spiral}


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
