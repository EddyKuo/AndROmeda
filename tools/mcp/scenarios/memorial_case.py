#!/usr/bin/env python3
"""Memorial Dungeon scenario (memorial, 2026-12-08): Endless Tower reserved,
entered and destroyed by a two-character party, with the memorial window
(ro_client/src/windows/memorial_window.hpp) checked through the control
state field `memorial` and screenshots.

The NPC is rathena npc/instances/EndlessTower.txt "Tower Protection Stone"
(e_tower 81,105): instance_check_party(party, 2) (two members online, no
level limit), the leader's menu "Generate dungeon" calls instance_create,
a member's "Enter the Endless Tower" calls instance_enter (and sets quests
60200 / 60201 and the char variables etower_timer / etower_partyid, which
are removed at the end).

  1_leader_npc.png     the leader's first page
  2_leader_made.png    after "Generate dungeon": the window with the time
                       limit and the enter (idle) countdown
  3_member_made.png    the member sees the same window (party packets)
  4_member_inside.png  the member inside 1@tower: "進行中", idle line gone
  5_leader_inside.png  the leader outside, the same change (notify 0)
  6_countdown.png      a few seconds later: the countdown has moved
  7_ask.png            Destroy pressed: the question (nothing sent yet)
  8_destroyed.png      確定: 0x02cf sent, 0x02ce type 3, the chat line,
                       the window gone
  9_member_out.png     the member put out of the instance
  report.json          checks, the memorial state at each step, DB before
                       and after

  python tools/mcp/scenarios/memorial_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --appearance build/appearance_db.json --out <tmp>/memorial_case

Both characters must be offline. Their position and party are put back, the
temporary party row is deleted, and the member's Endless Tower quests and
variables are removed at the end.
"""
import argparse
import base64
import json
import os
import re
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient, ControlError  # noqa: E402
from mount_case import BACKEND, wait_until  # noqa: E402

PARTY = "MemorialCase"
NPC_CELL = (81, 105)
QUESTS = (60200, 60201)  # EndlessTower.txt L_Enter setquest
VARS = ("etower_timer", "etower_partyid")


def shot(client, path):
    data = client.screenshot()
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))


def log_size(path):
    return os.path.getsize(path) if os.path.exists(path) else 0


def seen(log_path, since, pattern):
    with open(log_path, encoding="utf-8", errors="replace") as f:
        f.seek(since)
        return any(re.search(pattern, line) for line in f)


def key(client, name, pause=0.6):
    client.input([{"kind": "key", "key": name}])
    time.sleep(pause)


def memorial(client):
    return client.state(["memorial"]).get("memorial")


def dialog_open(client):
    return client.state(["windows"]).get("npc_dialog")


def loading_state(client, fields):
    """client.state(); while the first map loads the game thread may answer game_thread_timeout, which is "not yet"
    (manual_shots_case.game_state)."""
    try:
        return client.state(fields)
    except ControlError as error:
        if error.code == "game_thread_timeout":
            return {}
        raise


def start(args, user, name):
    control = os.path.join(args.out, f"control_{name}.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(args.out, f"client_{name}.log")
    server = ["--port", str(args.port)] if args.port else []
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", *server, "--user", user, "--password", args.password,
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    client = ControlClient(control, connect_timeout=60)
    ok = wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading") and s.get("hero", {}).get("id"))(
        loading_state(client, ["scene", "hero"])), 60)
    if not ok:
        raise RuntimeError(f"{name}: not in game")
    return proc, client, log_path


def click_npc(client, cell):
    best = None
    for u in client.state(["units"]).get("units", []):
        if u.get("kind") != "npc" or "cell" not in u:
            continue
        d = abs(u["cell"][0] - cell[0]) + abs(u["cell"][1] - cell[1])
        if best is None or d < best[0]:
            best = (d, u)
    if not best or best[0] > 1:
        return None
    l, t, r, b = best[1]["box"]
    client.input([{"kind": "click", "x": (l + r) / 2, "y": (t + b) / 2}])
    return best[1]


def pick(client, option):
    """Menu option (1-based): Down option-1 times, then Enter."""
    for _ in range(option - 1):
        key(client, "Down", 0.2)
    key(client, "Return", 1.0)


def click_button(client, name):
    m = memorial(client)
    at = (m or {}).get("buttons", {}).get(name)
    if not at:
        return False
    client.input([{"kind": "click", "x": at[0], "y": at[1]}])
    time.sleep(0.8)
    return True


def db_state(ids):
    out = {}
    for cid in ids:
        out[cid] = {
            "char": BACKEND.char_fields(cid, ("last_map", "last_x", "last_y", "party_id", "save_map", "save_x", "save_y"),
                                        backticks=False),
            "quest": BACKEND.quests(cid, QUESTS),
            "vars": BACKEND.char_num_vars(cid, VARS),
        }
    out["party"] = BACKEND.party_row(PARTY)
    return out


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--leader", default="skilltest3")
    parser.add_argument("--leader-id", type=int, default=150011)
    parser.add_argument("--leader-account", type=int, default=2000008)
    parser.add_argument("--member", default="skilltest4")
    parser.add_argument("--member-id", type=int, default=150012)
    parser.add_argument("--password", default="tester")
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--port", type=int, help="login server port (default: the client's, rathena 6900)")
    args = parser.parse_args()
    args.out = os.path.abspath(args.out)
    os.makedirs(args.out, exist_ok=True)
    out = args.out
    ids = (args.leader_id, args.member_id)
    if BACKEND.online_count(ids):
        print("a character is online; stop its client first")
        return 2
    report = {"checks": {}, "states": {}, "db_before": db_state(ids)}
    checks, states = report["checks"], report["states"]
    if report["db_before"]["party"]:
        print(f"party {PARTY} already exists; remove it first")
        return 2
    saved = {cid: BACKEND.char_fields(cid, ("last_map", "last_x", "last_y", "party_id"), backticks=False) for cid in ids}
    # Temporary party, both members, the leader first (rathena party table).
    party_id = BACKEND.create_party(PARTY, args.leader_account, args.leader_id)
    report["party_id"] = party_id
    # e_tower 75,108 / 77,108: EndlessTower.txt warps players to 75,108.
    BACKEND.set_position(args.leader_id, "e_tower", 75, 108, party_id=party_id)
    BACKEND.set_position(args.member_id, "e_tower", 77, 108, party_id=party_id)
    procs = []
    try:
        lp, leader, llog = start(args, args.leader, "leader")
        procs.append(lp)
        mp, member, mlog = start(args, args.member, "member")
        procs.append(mp)
        time.sleep(3)

        # Leader: page 1 -> next -> menu "Generate dungeon" -> two lines -> close.
        mark = log_size(llog)
        checks["leader: NPC in sight"] = click_npc(leader, NPC_CELL) is not None
        wait_until(lambda: dialog_open(leader), 8)
        time.sleep(1)
        shot(leader, os.path.join(out, "1_leader_npc.png"))
        key(leader, "Return", 1.0)  # next
        pick(leader, 1)             # Generate dungeon Endless Tower
        checks["0x02cb reservation (standby 1)"] = bool(wait_until(
            lambda: seen(llog, mark, r"memorial: reserved Endless Tower place 1"), 8))
        checks["0x02cd info"] = bool(wait_until(lambda: seen(llog, mark, r"memorial: info Endless Tower"), 8))
        time.sleep(1)
        key(leader, "Return", 1.0)  # close: 0x0146
        checks["leader dialog closed (0x0146)"] = bool(wait_until(lambda: seen(llog, mark, r"-> 0x0146"), 5))
        states["leader_made"] = memorial(leader)
        m = states["leader_made"] or {}
        checks["leader window: made, shown"] = m.get("phase") == "made" and m.get("visible") is True
        checks["time limit ~4 h"] = 14000 < m.get("time_left", 0) <= 14400
        checks["enter limit ~5 min"] = 0 < m.get("idle_left", 0) <= 300
        checks["Destroy button"] = "destroy" in m.get("buttons", {})
        shot(leader, os.path.join(out, "2_leader_made.png"))
        states["member_made"] = memorial(member)
        checks["member window too"] = (states["member_made"] or {}).get("phase") == "made"
        shot(member, os.path.join(out, "3_member_made.png"))

        # Member: no leader page, menu "Enter the Endless Tower" (instance_enter warps).
        mmark = log_size(mlog)
        checks["member: NPC in sight"] = click_npc(member, NPC_CELL) is not None
        wait_until(lambda: dialog_open(member), 8)
        time.sleep(1)
        pick(member, 1)
        inside = wait_until(lambda: (lambda s: s.get("map") == "1@tower" and not s.get("loading"))(member.state(["scene"])), 20)
        checks["member entered 1@tower"] = bool(inside)
        # The script ends after the warp (`end`): the server sends 0x00b6. The
        # map change has already taken the NPC window away (clientfix E,
        # online_session.cpp; roBrowserLegacy NPC.js onCloseAppear shows the
        # close button only while NpcBox is visible), so usually there is
        # nothing to close; the script is over on the server either way. If the
        # window is still up, Enter sends 0x0146.
        checks["member dialog ended by the server (0x00b6)"] = bool(wait_until(lambda: seen(mlog, mmark, r"<- 0x00b6"), 8))
        time.sleep(1)
        if dialog_open(member):
            key(member, "Return", 1.0)
            checks["member dialog closed (0x0146)"] = bool(wait_until(lambda: seen(mlog, mmark, r"-> 0x0146"), 5)) and not dialog_open(member)
        else:
            report["member_dialog_after_warp"] = "none (the map change closed it)"
            checks["member dialog gone after the warp"] = True
        wait_until(lambda: (memorial(member) or {}).get("idle_limit") == 0, 8)
        time.sleep(2)
        states["member_inside"] = memorial(member)
        mi = states["member_inside"] or {}
        checks["notify 0: idle limit cleared"] = mi.get("idle_limit") == 0 and mi.get("phase") == "made"
        checks["進行中 line"] = bool(mi.get("lines")) and "進行中" in mi["lines"][0]
        shot(member, os.path.join(out, "4_member_inside.png"))
        states["leader_inside"] = memorial(leader)
        checks["leader sees it too"] = (states["leader_inside"] or {}).get("idle_limit") == 0
        shot(leader, os.path.join(out, "5_leader_inside.png"))
        t1 = (states["leader_inside"] or {}).get("time_left", 0)
        time.sleep(4)
        states["leader_later"] = memorial(leader)
        t2 = (states["leader_later"] or {}).get("time_left", 0)
        checks["countdown moves"] = 0 < t2 < t1
        shot(leader, os.path.join(out, "6_countdown.png"))

        # Leader (outside: rathena ignores 0x02cf inside an instance map) presses Destroy.
        mark = log_size(llog)
        checks["Destroy clicked"] = click_button(leader, "destroy")
        states["leader_ask"] = memorial(leader)
        checks["question up, nothing sent"] = (states["leader_ask"] or {}).get("asking") is True and not seen(
            llog, mark, r"-> 0x02cf")
        shot(leader, os.path.join(out, "7_ask.png"))
        checks["確定 clicked"] = click_button(leader, "yes")
        checks["0x02cf sent"] = bool(wait_until(lambda: seen(llog, mark, r"-> 0x02cf"), 5))
        checks["0x02ce type 3"] = bool(wait_until(lambda: seen(llog, mark, r"memorial: notify 3"), 8))
        time.sleep(1.5)
        checks["leader window gone"] = memorial(leader) is None and "memorial" not in leader.state(["windows"])["windows"]
        chat = leader.state(["chat"]).get("chat", [])
        report["leader_chat"] = chat
        checks["chat: 記憶迷宮已刪除"] = any("記憶迷宮已刪除" in str(line) for line in chat)
        shot(leader, os.path.join(out, "8_destroyed.png"))
        out_map = wait_until(lambda: (lambda s: s.get("map") != "1@tower" and not s.get("loading") and s.get("map"))(
            member.state(["scene"])), 20)
        report["member_after"] = out_map
        checks["member put out of 1@tower"] = bool(out_map)
        checks["member window gone"] = memorial(member) is None
        time.sleep(2)
        shot(member, os.path.join(out, "9_member_out.png"))
    finally:
        for client_proc in procs:
            if client_proc.poll() is None:
                client_proc.terminate()
                client_proc.wait(timeout=20)
        wait_until(lambda: not BACKEND.online_count(ids), 20)
        time.sleep(2)
        for cid in ids:
            where = saved[cid]
            BACKEND.set_position(cid, where[0], where[1], where[2], party_id=where[3])
            BACKEND.delete_quests(cid, QUESTS)
            BACKEND.delete_char_num_vars(cid, VARS)
        BACKEND.delete_party(PARTY)
        report["db_after"] = db_state(ids)
        report["db_restored"] = report["db_after"] == report["db_before"]
        report["passed"] = bool(checks) and all(checks.values()) and report["db_restored"]
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
