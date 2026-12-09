#!/usr/bin/env python3
"""Supersampling live check (docs/development/ro-client-features/supersampling.md).

Logs in as skilltest1 / SkillTest1 (char_id 150008, must be offline) with
--no-prefs, then through the control socket:

  1. at render scale 1: the Kafra in prontera (146,89) in sight, its click
     box, a screenshot; a click on the ground from prontera 156,191 and the
     cell the hero walks to;
  2. the settings window (Alt+O): the 超取樣 button clicked to 2x, state
     render_scale shows a picture twice the real pixel size;
  3. at 2x: the same ground click from the same cell must reach the same
     cell, the Kafra's click box must be the same, screenshots with names
     and the HP bar, then the Kafra dialog opened by clicking her and closed
     with the script's own Cancel and close button (talk_to_kafra);
  4. the button on to 3x (a screenshot) and back to off: state shows no
     picture (the buffers freed).

No monster is spawned. Afterwards (offline) every row of the character's
tables the run can touch is put back and compared (report.json).

  python tools/mcp/scenarios/supersample_case.py \\
      --client build/ro_client/Release/ro_client.exe \\
      --out assets/hd-render/live
"""
import argparse
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import REPO_ROOT, Run, click_unit, npc_near, put_back, snapshot  # noqa: E402

RENDER_SCALE_ACTION = 19  # SettingsWindow::render_scale (settings_window.hpp)
KAFRA_CELL = (146, 89)
KAFRA_SPOT = (146, 86)
WALK_FROM = (156, 191)


def render_scale(r):
    return r.state("canvas")["render_scale"]


def settings_button(r):
    w = r.windows()
    for panel in w.get("window_panels", {}).get("game_windows", []):
        for h in panel["hots"]:
            if h[4] == RENDER_SCALE_ACTION:
                return h
    return None


def press_render_scale(r, times):
    """Alt+O, the 超取樣 button `times` times, a shot of the window, Alt+O."""
    r.key("O", ["alt"], 1.0)
    for _ in range(times):
        hot = settings_button(r)
        if not hot:
            raise RuntimeError("no render scale button in the settings window")
        r.click(hot[0] + hot[2] / 2, hot[1] + hot[3] / 2, 0.8)
    frame = r.frames().get("game_windows")
    if frame:
        r.shot(f"settings_{render_scale(r)['percent']}.png", "settings window", {
            "x": max(0, frame[0] - 8), "y": max(0, frame[1] - 8), "w": frame[2] + 16, "h": frame[3] + 16})
    r.key("O", ["alt"], 0.8)
    time.sleep(0.5)


def walk_click(r, checks, label):
    """From WALK_FROM, a left click right and below the hero; the cell reached."""
    r.warp("prontera", WALK_FROM)
    c = r.report["canvas"]
    x, y = c["width"] / 2 + 150, c["height"] / 2 + 90
    r.click(x, y, 0.5)
    last, still = None, 0
    for _ in range(40):
        time.sleep(0.25)
        cell = r.hero_cell()
        still = still + 1 if cell == last else 0
        last = cell
        if still >= 6 and cell != WALK_FROM:
            break
    r.report[f"walk_{label}"] = {"click": [x, y], "cell": list(last)}
    return last


def kafra_view(r, checks, label):
    r.warp("prontera", KAFRA_SPOT)
    npc = wait_until(lambda: npc_near(r, KAFRA_CELL), 8)
    checks[f"{label}: kafra in sight"] = npc is not None and npc["cell"] == list(KAFRA_CELL)
    time.sleep(1.0)
    r.shot(f"kafra_{label}.png", f"prontera {KAFRA_SPOT} at render scale {label}")
    c = r.report["canvas"]
    r.shot(f"kafra_{label}_zoom.png", "around the hero and the Kafra", {
        "x": c["width"] / 2 - 220, "y": c["height"] / 2 - 260, "w": 440, "h": 330})
    return npc["box"] if npc else None


def menu_entries(r, since):
    """The entries of the last "npc menu [a] [b] ..." trace line after `since`."""
    with open(r.log_path, encoding="utf-8", errors="replace") as f:
        f.seek(since)
        lines = [line for line in f.read().splitlines() if line.startswith("npc menu ")]
    if not lines:
        return []
    return [part.split("]")[0] for part in lines[-1][len("npc menu "):].split("[")[1:]]


def talk_to_kafra(r, checks):
    """As manual_shots_case.kafra, but only the Kafra at KAFRA_CELL is
    clicked (a Zonda Employee stands near) and Cancel is picked by its name:
    welcome page -> next -> menu -> Cancel -> close button."""
    npc = wait_until(lambda: next((u for u in r.units("npc") if u["cell"] == list(KAFRA_CELL)), None), 8)
    checks["2x: kafra to click"] = npc is not None
    if not npc:
        return
    mark = r.mark()
    click_unit(r, npc)
    checks["2x: kafra: first page (the click hit her)"] = r.wait_seen(mark, "npc next", 8)
    checks["2x: kafra: her dialog"] = r.seen(mark, "[Kafra Employee]")
    time.sleep(1.0)
    r.shot("kafra_2x_dialog.png", "Kafra dialog at 2x")
    mark = r.mark()
    r.key("Return", None, 0.3)  # next
    checks["2x: kafra: menu"] = r.wait_seen(mark, "npc menu", 6)
    entries = menu_entries(r, mark)
    r.report["kafra_menu"] = entries
    cancel = next((i for i, e in enumerate(entries) if e.startswith("Cancel")), None)
    checks["2x: kafra: Cancel in the menu"] = cancel is not None
    if cancel is None:
        r.key("Escape", None, 0.5)
        return
    for _ in range(cancel):
        r.key("Down", None, 0.15)
    mark = r.mark()
    r.key("Return", None, 0.3)  # Cancel
    checks["2x: kafra: script closed (0x00b6)"] = r.wait_seen(mark, "<- 0x00b6", 6)
    time.sleep(1.0)
    mark = r.mark()
    r.key("Return", None, 0.5)  # the close button
    checks["2x: kafra: close button sent (0x0146)"] = r.wait_seen(mark, "-> 0x0146", 6)
    time.sleep(0.5)
    checks["2x: kafra: dialog gone"] = not r.state("windows").get("npc_dialog")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    args = parser.parse_args()
    cwd = os.path.abspath(args.cwd)
    resolve = lambda p: p if os.path.isabs(p) else os.path.join(cwd, p)
    out = resolve(args.out)
    os.makedirs(out, exist_ok=True)
    report = {"checks": {}, "errors": [], "shots": {}}
    checks = report["checks"]

    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    snap = snapshot(cid, account)
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snap, f, indent=1, ensure_ascii=False)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [resolve(args.client), "--online", "--user", args.user, "--password", args.password, "--char",
               args.char_name, "--no-prefs", "--no-bgm", "--mute", "--trace", "--gpu-timing", "--appearance",
               resolve(args.appearance), "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=cwd, stdout=open(log_path, "w", encoding="utf-8"), stderr=subprocess.STDOUT)
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path, report)
        report["canvas"] = r.state("canvas")["canvas"]
        canvas = report["canvas"]
        report["scale_start"] = render_scale(r)
        checks["starts off (100, no picture)"] = report["scale_start"]["percent"] == 100 and report["scale_start"]["width"] == 0

        box_1 = kafra_view(r, checks, "1x")
        cell_1 = walk_click(r, checks, "1x")

        press_render_scale(r, 2)  # 100 -> 150 -> 200
        time.sleep(1.0)
        s2 = render_scale(r)
        report["scale_2x"] = s2
        checks["2x: picture twice the real pixels"] = s2["percent"] == 200 and s2["width"] == 2 * canvas["pixel_width"] \
            and s2["height"] == 2 * canvas["pixel_height"]

        cell_2 = walk_click(r, checks, "2x")
        checks["2x: the same ground click reaches the same cell"] = cell_1 == cell_2 and cell_1 != WALK_FROM
        box_2 = kafra_view(r, checks, "2x")
        checks["2x: the Kafra's click box unchanged"] = box_1 is not None and box_1 == box_2
        talk_to_kafra(r, checks)

        press_render_scale(r, 1)  # 200 -> 300
        time.sleep(1.0)
        report["scale_3x"] = render_scale(r)
        r.shot("kafra_3x.png", "render scale 3x")
        press_render_scale(r, 1)  # 300 -> 100
        time.sleep(1.0)
        report["scale_end"] = render_scale(r)
        checks["back to off: buffers freed"] = report["scale_end"]["percent"] == 100 and report["scale_end"]["width"] == 0
        r.shot("kafra_off_again.png", "render scale back to 1")
    except Exception as error:
        report["errors"].append(f"game: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        put_back(cid, account, snap)
        now = snapshot(cid, account)
        report["restored_equal"] = now == snap
        if now != snap:
            report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                       for k in snap if now[k] != snap[k]}
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "restored_equal", "passed")}, ensure_ascii=False,
                     indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
