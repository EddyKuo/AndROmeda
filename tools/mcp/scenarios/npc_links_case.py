#!/usr/bin/env python3
"""NPC link scenario (npc-links, 2026-12-08): clicking the <NAVI> and <ITEM>
links of the NPC window, and the client's own packet length table.

  0_in_game.png    logged in, character selected, on the map, with the length
                   table beside the program (the log's "Packet lengths: ...
                   from ...packet_lengths_20260219.txt")
  1_navi_page.png  Prontera guide (prontera 154,187, guides_prontera.txt:10),
                   [ Main Facilities ] > [ Tool Shop ]: F_Navi's
                   <NAVI>[Tool Shop]<INFO>prontera,...</INFO></NAVI> line
  2_navi_clicked.png  after a click on the link: the Navigation window with a
                   route to the tool shop (NpcBox.js -> Navigation.setNaviInfo)
  3_item_page.png  Gift Supplies Clerk (pay_arche 44,121,
                   npc/re/instances/WeekendDungeon.txt:120), page 2: two
                   <ITEM>name<INFO>id</INFO></ITEM> links
  4_item_clicked.png  after a click on the first: the item information window
                   for that item (NpcBox.js -> ItemInfo.setItem)
  5_*.png          each script walked to its end its own way and closed with
                   the close button (0x00b6, then 0x0146)
  report.json      checks, the links the window reported (state npc_links)

  python tools/mcp/scenarios/npc_links_case.py --client <worktree>/ro_client.exe \
      --cwd . --appearance build/appearance_db.json --out <tmp>/npc_links

Account skilltest9 / SkillTest9 (char_id 150017) by default. The character
must be offline; its position is put back at the end. Uses @warp, no spawns.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from npc_markup_case import click_unit, dialog_open, key, log_size, npc_near, seen, shot  # noqa: E402


def links(client):
    return client.state(["windows"]).get("npc_links", [])


def windows(client):
    return client.state(["windows"]).get("windows", [])


def click(client, at):
    client.input([{"kind": "click", "x": at[0], "y": at[1]}])


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest9")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150017)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    where = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}").split("\t")
    sql(f"update `char` set last_map='prontera',last_x=154,last_y=183 where char_id={cid}")
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    proc = subprocess.Popen([os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
                             "--no-prefs", "--no-bgm", "--mute", "--trace", "--hover-at", "1279,799",
                             "--appearance", os.path.abspath(args.appearance),
                             "--control", control, "--control-mode", "input"],
                            cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    report = {"checks": {}}
    checks = report["checks"]
    try:
        client = ControlClient(control, connect_timeout=60)
        checks["in game"] = bool(wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
            client.state(["scene"])), 60))
        with open(log_path, encoding="utf-8", errors="replace") as f:
            table_line = next((l.strip() for l in f if l.startswith("Packet lengths:")), "")
        report["packet_lengths"] = table_line
        checks["own length table loaded"] = "packet_lengths_20260219.txt" in table_line and "roBrowser" not in table_line
        time.sleep(3)
        shot(client, os.path.join(out, "0_in_game.png"))

        # --- NAVI: Prontera guide, [ Main Facilities ] > [ Tool Shop ].
        guide = npc_near(client, (154, 187))
        checks["prontera guide in sight"] = guide is not None and guide["cell"] == [154, 187]
        if guide:
            mark = log_size(log_path)
            click_unit(client, guide)
            checks["guide opened"] = bool(wait_until(lambda: seen(log_path, mark, "npc next"), 8))
            for _ in range(2):  # welcome page, F_Navi's info page -> the main menu
                mark = log_size(log_path)
                key(client, "Return", 0.3)
                wait_until(lambda: seen(log_path, mark, "npc next") or seen(log_path, mark, "npc menu"), 5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # [ Main Facilities ]
            wait_until(lambda: seen(log_path, mark, "npc menu"), 5)
            time.sleep(0.5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # [ Tool Shop ]
            checks["F_Navi line sent"] = bool(wait_until(
                lambda: seen(log_path, mark, "<NAVI>[Tool Shop]<INFO>") and seen(log_path, mark, "npc next"), 5))
            time.sleep(1)
            shot(client, os.path.join(out, "1_navi_page.png"))
            found = links(client)
            report["navi_links"] = found
            navi = next((l for l in found if l["kind"] == "navi"), None)
            checks["NAVI link reported"] = navi is not None
            if navi:
                before = windows(client)
                click(client, navi["at"])
                time.sleep(1.5)
                after = windows(client)
                report["windows_before_navi"], report["windows_after_navi"] = before, after
                # The Navigation window is one of WorldInfoWindows ("world_info").
                checks["Navigation window opened"] = "world_info" in after and "world_info" not in before
                checks["NPC window still open"] = bool(dialog_open(client))
                shot(client, os.path.join(out, "2_navi_clicked.png"))
            # Back to the script: next -> facilities menu, "Previous Menu", "Cancel", close.
            mark = log_size(log_path)
            key(client, "Return", 0.3)
            wait_until(lambda: seen(log_path, mark, "npc menu"), 5)
            time.sleep(0.5)
            mark = log_size(log_path)
            for _ in range(11):
                key(client, "Down", 0.12)  # entry 12 "Previous Menu"
            key(client, "Return", 0.3)
            wait_until(lambda: seen(log_path, mark, "npc menu"), 5)
            time.sleep(0.5)
            mark = log_size(log_path)
            for _ in range(3):
                key(client, "Down", 0.12)  # entry 4 "Cancel"
            key(client, "Return", 0.3)
            checks["guide script closed (0x00b6)"] = bool(wait_until(lambda: seen(log_path, mark, "<- 0x00b6"), 5))
            time.sleep(0.5)
            shot(client, os.path.join(out, "5a_guide_close.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # the close button
            checks["guide close button sent (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
            checks["guide window gone"] = bool(wait_until(lambda: not dialog_open(client), 3))
        # Stop the route and close the Navigation window ("/navi" toggles it):
        # it covers the next NPC.
        client.input([{"kind": "say", "text": "/navi stop"}])
        time.sleep(0.5)
        if "world_info" in windows(client):
            client.input([{"kind": "say", "text": "/navi"}])
            time.sleep(0.5)
        checks["Navigation window closed again"] = "world_info" not in windows(client)

        # --- ITEM: Gift Supplies Clerk, page 2.
        client.input([{"kind": "say", "text": "@warp pay_arche 44 118"}])
        checks["warped to pay_arche"] = bool(wait_until(
            lambda: (lambda s: s.get("map") == "pay_arche" and not s.get("loading"))(client.state(["scene"])), 30))
        time.sleep(4)
        clerk = npc_near(client, (44, 121))
        report["clerk_unit"] = clerk
        checks["clerk in sight"] = clerk is not None and clerk["cell"] == [44, 121]
        if clerk:
            mark = log_size(log_path)
            click_unit(client, clerk)
            checks["clerk opened"] = bool(wait_until(lambda: seen(log_path, mark, "npc next"), 8))
            time.sleep(0.5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # page 1 -> page 2 (the ITEM line)
            checks["ITEM line sent"] = bool(wait_until(
                lambda: seen(log_path, mark, "<ITEM>") and seen(log_path, mark, "npc next"), 5))
            time.sleep(1)
            shot(client, os.path.join(out, "3_item_page.png"))
            found = links(client)
            report["item_links"] = found
            items = [l for l in found if l["kind"] == "item"]
            checks["two ITEM links reported"] = len(items) == 2
            if items:
                before = windows(client)
                click(client, items[0]["at"])
                time.sleep(1.5)
                after = windows(client)
                report["windows_before_item"], report["windows_after_item"] = before, after
                # ItemInfoWindow is one of PartialsWindows ("partials").
                checks["item window opened"] = "partials" in after and "partials" not in before
                shot(client, os.path.join(out, "4_item_clicked.png"))
                # It opens over the link, so close it with its close box (4 px in
                # from the top-right corner, window_frames) before going on.
                frame = client.state(["windows"]).get("window_frames", {}).get("partials")
                if frame:
                    click(client, (frame[0] + frame[2] - 11, frame[1] + 11))
                    time.sleep(1)
                checks["item window closed again"] = "partials" not in windows(client)
            # page 2 -> menu "Cancel" (1) -> "Come back..." close -> close button.
            mark = log_size(log_path)
            key(client, "Return", 0.3)
            checks["clerk menu"] = bool(wait_until(lambda: seen(log_path, mark, "npc menu"), 5))
            time.sleep(0.5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # entry 1 "Cancel"
            checks["clerk script closed (0x00b6)"] = bool(wait_until(lambda: seen(log_path, mark, "<- 0x00b6"), 5))
            time.sleep(0.5)
            shot(client, os.path.join(out, "5b_clerk_close.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # the close button
            checks["clerk close button sent (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
            checks["clerk window gone"] = bool(wait_until(lambda: not dialog_open(client), 3))
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(3)
        sql(f"update `char` set last_map='{where[0]}',last_x={where[1]},last_y={where[2]} where char_id={cid}")
        report["restored"] = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}")
        report["passed"] = bool(checks) and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
