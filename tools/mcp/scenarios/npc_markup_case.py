#!/usr/bin/env python3
"""NPC markup scenario (npc-markup, 2026-12-08): the official client's tags in
NPC lines - <b>, <i>, <font color/size>, <NAVI> - shown styled, not as text.

  1_soda.png     Carbonated Water Vending Machine, prontera 170,125
                 (rathena npc/re/quests/juno_monster_society.txt:25): <i>, <b>,
                 two <font color>
  2_caution.png  its next page: <font size = 10, color = DF0101>
  2b_shop.png    the next "next" opens its shop and ends the script; Esc
                 closes the shop (CZ_NPC_MARKET_CLOSE 0x09d8)
  2c_close_button.png  the NPC window left on its close button (0x00b6);
                 Enter sends CZ_CLOSE_DIALOG 0x0146
  2d_f_navi.png  Prontera guide (prontera 154,187, guides_prontera.txt:10),
                 "[ Tool Shop ]": F_Navi's <NAVI>[Tool Shop]<INFO>...</NAVI>
                 inside a {*} line, the name in Chinese, the link kept
  3_navi.png     Rock Ridge guide (harboro1 356,211, guides_rockridge.txt:9),
                 menu "[Inn]": a <NAVI> line, translated (it was not before:
                 its tags were removed before the table lookup)
  report.json    what the NPC window held (state npc_dialog), the trace's
                 twro-missing lines, pass / fail. The Chinese comes from
                 twro_text.tsv beside --appearance (default build/appearance_db.json)

  python tools/mcp/scenarios/npc_markup_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/npc_markup

The character must be offline; its position is put back at the end.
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


def shot(client, path):
    data = client.screenshot()
    with open(path, "wb") as f:
        f.write(base64.b64decode(data["png_base64"]))


def npc_near(client, cell, wanted=None):
    """The NPC unit closest to cell (and named `wanted` if given)."""
    best = None
    for u in client.state(["units"]).get("units", []):
        if u.get("kind") != "npc" or "cell" not in u:
            continue
        if wanted and wanted not in (u.get("name", "") + u.get("server_name", "")):
            continue
        d = abs(u["cell"][0] - cell[0]) + abs(u["cell"][1] - cell[1])
        if best is None or d < best[0]:
            best = (d, u)
    return best[1] if best else None


def click_unit(client, unit):
    l, t, r, b = unit["box"]
    client.input([{"kind": "click", "x": (l + r) / 2, "y": (t + b) / 2}])


def key(client, name, pause=0.8):
    client.input([{"kind": "key", "key": name}])
    time.sleep(pause)


def log_size(path):
    return os.path.getsize(path) if os.path.exists(path) else 0


def seen(log_path, since, text):
    """A trace line after byte offset `since` containing text."""
    with open(log_path, encoding="utf-8", errors="replace") as f:
        f.seek(since)
        return any(text in line for line in f)


def said(log_path, text):
    """An "npc say:" trace line with text (the English the server sent)."""
    with open(log_path, encoding="utf-8", errors="replace") as f:
        return any(line.startswith("npc say:") and text in line for line in f)


def dialog_open(client):
    return client.state(["windows"]).get("npc_dialog")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    # twro_text.tsv is read from beside appearance_db.json (client_actions.cpp).
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    where = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}").split("\t")
    sql(f"update `char` set last_map='prontera',last_x=168,last_y=123 where char_id={cid}")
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
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        time.sleep(3)
        soda = npc_near(client, (170, 125))
        report["soda_unit"] = soda
        checks["vending machine in sight"] = soda is not None and abs(soda["cell"][0] - 170) + abs(soda["cell"][1] - 125) <= 1
        if soda:
            click_unit(client, soda)
            checks["soda dialog opened"] = bool(wait_until(lambda: said(log_path, "Carbonated"), 8))
            time.sleep(1.5)
            shot(client, os.path.join(out, "1_soda.png"))
            # The script (juno_monster_society.txt:12-23): page 1, next, page 2,
            # next, callshop "market_soda", end. Walk it to the end: Esc on a
            # next page leaves the script waiting and later NPCs do not answer.
            mark = log_size(log_path)
            key(client, "Return", 0.3)
            checks["soda page 2"] = bool(wait_until(lambda: seen(log_path, mark, "npc say: <font size = 10"), 5))
            time.sleep(1)
            shot(client, os.path.join(out, "2_caution.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)
            checks["soda shop opened (0x0b7a), dialog ended (0x00b6)"] = bool(wait_until(
                lambda: seen(log_path, mark, "<- 0x0b7a") and seen(log_path, mark, "<- 0x00b6"), 5))
            time.sleep(1)
            shot(client, os.path.join(out, "2b_shop.png"))
            mark = log_size(log_path)
            key(client, "Escape", 0.3)
            checks["soda shop closed (0x09d8)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x09d8"), 5))
            time.sleep(0.5)
            # 0x00b6 left the NPC window on its close button (under the shop);
            # press it: CZ_CLOSE_DIALOG 0x0146.
            shot(client, os.path.join(out, "2c_close_button.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)
            checks["soda close button sent (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
            checks["no NPC window left"] = bool(wait_until(lambda: not dialog_open(client), 3))

        # Prontera guide (guides_prontera.txt:10): F_Navi puts
        # <NAVI>[Tool Shop]<INFO>...</INFO></NAVI> into a {*} line; the name
        # inside must be translated and the link kept.
        missing = os.path.join(os.path.dirname(os.path.abspath(args.appearance)), "twro_text_missing.tsv")
        missing_mark = log_size(missing)
        client.input([{"kind": "say", "text": "@warp prontera 154 183"}])
        wait_until(lambda: (lambda s: s.get("hero", {}).get("cell", [0, 0])[1] == 183)(client.state(["hero"])), 15)
        time.sleep(3)
        pguide = npc_near(client, (154, 187))
        checks["prontera guide in sight"] = pguide is not None and pguide["cell"] == [154, 187]
        if pguide:
            mark = log_size(log_path)
            click_unit(client, pguide)
            checks["prontera guide opened"] = bool(wait_until(lambda: seen(log_path, mark, "npc next"), 8))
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
            shot(client, os.path.join(out, "2d_f_navi.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # next -> the facilities menu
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
            checks["prontera guide closed (0x00b6)"] = bool(wait_until(lambda: seen(log_path, mark, "<- 0x00b6"), 5))
            time.sleep(0.5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # the close button
            checks["prontera close button sent (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
            checks["prontera window gone"] = bool(wait_until(lambda: not dialog_open(client), 3))
        added = ""
        if os.path.exists(missing):
            with open(missing, encoding="utf-8", errors="replace") as f:
                f.seek(missing_mark)
                added = f.read()
        report["missing_added"] = added.splitlines()[:10]
        checks["F_Navi line translated (not in twro_text_missing.tsv)"] = "Let me mark the location" not in added

        client.input([{"kind": "say", "text": "@warp harboro1 354 209"}])
        checks["warped to harboro1"] = bool(wait_until(
            lambda: (lambda s: s.get("map") == "harboro1" and not s.get("loading"))(client.state(["scene"])), 30))
        time.sleep(4)
        guide = npc_near(client, (356, 211))
        report["guide_unit"] = guide
        checks["guide in sight"] = guide is not None
        if guide:
            click_unit(client, guide)
            checks["guide dialog opened"] = bool(wait_until(lambda: said(log_path, "Rock Ridge"), 8))
            time.sleep(1)
            # guides_rockridge.txt:9-62: two pages, then a menu in a loop; a
            # place prints its line and "anywhere else?", next, the menu again;
            # entry 7 "Cancel." says goodbye and closes.
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # page 1 -> page 2
            wait_until(lambda: seen(log_path, mark, "npc next"), 5)
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # page 2 -> the menu
            checks["guide menu"] = bool(wait_until(lambda: seen(log_path, mark, "npc menu"), 5))
            time.sleep(0.5)
            mark = log_size(log_path)
            key(client, "Down", 0.3)    # entry 2 "[Inn]"
            key(client, "Return", 0.3)
            checks["guide said the <NAVI> line"] = bool(wait_until(
                lambda: seen(log_path, mark, "<NAVI>Inn<INFO>") and seen(log_path, mark, "npc next"), 5))
            time.sleep(1)
            shot(client, os.path.join(out, "3_navi.png"))
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # next -> the menu again
            checks["guide menu again"] = bool(wait_until(lambda: seen(log_path, mark, "npc menu"), 5))
            time.sleep(0.5)
            mark = log_size(log_path)
            for _ in range(6):
                key(client, "Down", 0.15)  # entry 1 -> 7 "Cancel." (the selection wraps)
            key(client, "Return", 0.3)
            wait_until(lambda: seen(log_path, mark, "<- 0x00b6"), 5)
            time.sleep(1)
            shot(client, os.path.join(out, "4_guide_bye.png"))  # "Enjoy your stay", close button
            checks["guide script closed (0x00b6)"] = seen(log_path, mark, "<- 0x00b6")
            mark = log_size(log_path)
            key(client, "Return", 0.3)  # the close button
            checks["guide close button sent (0x0146)"] = bool(wait_until(lambda: seen(log_path, mark, "-> 0x0146"), 5))
            checks["guide window gone"] = bool(wait_until(lambda: not dialog_open(client), 3))
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        time.sleep(3)
        sql(f"update `char` set last_map='{where[0]}',last_x={where[1]},last_y={where[2]} where char_id={cid}")
        report["restored"] = sql(f"select last_map,last_x,last_y from `char` where char_id={cid}")
        with open(log_path, encoding="utf-8", errors="replace") as f:
            log = f.read().splitlines()
        report["missing"] = [l for l in log if "twro" in l.lower() and "miss" in l.lower()][:20]
        report["navi_line_sent"] = any(l.startswith("npc say:") and "<NAVI>Inn<INFO>" in l for l in log)
        checks["server sent the <NAVI> line"] = report["navi_line_sent"]
        report["passed"] = bool(checks) and all(checks.values())
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps(report, ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
