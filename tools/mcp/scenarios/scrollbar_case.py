#!/usr/bin/env python3
"""Scroll bar drag (scrollbar-drag, 2026-12-08;
docs/development/ro-client-features/scrollbar.md): the list bars of the bag,
the skill window and an NPC shop take the mouse like roBrowserLegacy
src/UI/Scrollbar.js: the thumb follows a held left button (released anywhere,
even off the window), a press on the track moves one page.

  bag     54 etc items (@item 701..754, 8 rows of 7) in the bag's etc tab;
          drag the thumb down (down / move / move off the window / up), the
          first row changes and the window does not move; press the track
          under or over the thumb: one page (6 rows)
  skill   the skill list (Alt+S); the same drag and a track press; the tree
          page too when its grid scrolls
  shop    Amatsu Trader#nin (rathena npc/re/merchants/shops.txt:146,
          prontera 178,244, 18 items): Buy, drag, track press, Cancel
          (CZ_NPC_TRADE_QUIT)

Each step is a screenshot; state `scrollbars` gives the rects and rows.

  python tools/mcp/scenarios/scrollbar_case.py --client build/ro_client/Release/ro_client.exe \\
      --cwd . --out <tmp>/scrollbar

The character must be offline. Afterwards (offline) its position, inventory
and skills are put back exactly as they were and compared with the snapshot.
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
from mount_case import DB, sql, wait_until  # noqa: E402

CHAR_COLUMNS = ["last_map", "last_x", "last_y", "zeny", "class", "skill_point"]
ITEMS = range(701, 755)  # etc items (rathena db/re/item_db_etc.yml), one slot each


def table(query):
    """Rows of a select with its column names (NULL kept as None)."""
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    out = subprocess.run([a for a in DB if a != "-N"] + [query], capture_output=True, text=True, env=env,
                         check=True).stdout
    lines = out.splitlines()
    if not lines:
        return [], []
    cols = lines[0].split("\t")
    rows = [[None if v == "NULL" else v for v in line.split("\t")] for line in lines[1:]]
    return cols, rows


def put_back(name, key, cols, rows):
    sql(f"delete from `{name}` where {key}")
    for row in rows:
        values = ",".join("NULL" if v is None else "'" + v.replace("'", "''") + "'" for v in row)
        sql(f"insert into `{name}` ({','.join('`' + c + '`' for c in cols)}) values ({values})")


class Run:
    def __init__(self, client, out, log_path):
        self.c, self.out, self.log_path = client, out, log_path
        self.shots = []

    def state(self, *fields):
        return self.c.state(list(fields) if fields else None)

    def bars(self):
        return self.state("scrollbars").get("scrollbars", {})

    def frames(self):
        return self.state("windows").get("window_frames", {})

    def shot(self, name):
        data = self.c.screenshot()
        with open(os.path.join(self.out, name), "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        self.shots.append(name)

    def say(self, text, pause=0.6):
        self.c.input([{"kind": "say", "text": text}])
        time.sleep(pause)

    def key(self, name, mods=None, pause=0.8):
        action = {"kind": "key", "key": name}
        if mods:
            action["mods"] = mods
        self.c.input([action])
        time.sleep(pause)

    def click(self, x, y, pause=0.8):
        self.c.input([{"kind": "click", "x": x, "y": y}])
        time.sleep(pause)

    def mouse(self, kind, x, y, pause=0.25):
        self.c.input([{"kind": kind, "x": x, "y": y}])
        time.sleep(pause)

    def mark(self):
        return os.path.getsize(self.log_path)

    def seen(self, since, text):
        with open(self.log_path, encoding="utf-8", errors="replace") as f:
            f.seek(since)
            return any(text in line for line in f.read().splitlines())


def drag_and_page(r, layer, checks, prefix, off_window, probe=None):
    """Drag the layer's thumb down by about a third of the room, release off
    the window, then press the track once (one page)."""
    bar = r.bars().get(layer)
    checks[f"{prefix}: bar shown (more rows than fit)"] = bar is not None
    if not bar:
        return
    frame = r.frames().get(layer)
    tx, ty, tw, th = bar["thumb"]
    track = bar["track"]
    first0 = bar["first"]
    grab_x, grab_y = tx + tw / 2, ty + th / 2
    room = track[3] - th
    step = max(8, room // 3)
    r.shot(f"{prefix}_1_before.png")
    seen_before = probe() if probe else None
    r.mouse("down", grab_x, grab_y)
    held = r.bars().get(layer, {})
    checks[f"{prefix}: press on the thumb starts a drag"] = bool(held.get("dragging"))
    # Past half the room, so a list with one row to spare (max_first 1)
    # also moves: a third of the room rounds back to row 0 there.
    mid_y = grab_y + max(step, room * 3 // 5)
    r.mouse("move", grab_x, (grab_y + mid_y) / 2)
    r.mouse("move", grab_x, mid_y)
    mid = r.bars().get(layer, {})
    r.shot(f"{prefix}_2_dragging.png")
    checks[f"{prefix}: list follows the mouse"] = mid.get("first", first0) > first0
    # The thumb stays under the mouse at the grab offset (a row is
    # room / max_first px, so up to half a row off plus rounding).
    row_px = room / max(1, bar["max_first"])
    checks[f"{prefix}: thumb stays under the mouse"] = abs(mid["thumb"][1] - (ty + (mid_y - grab_y))) <= row_px / 2 + 1
    # Off the window and below the track, then released there: the drag
    # goes on to the last page.
    below = track[1] + track[3] + 40
    r.mouse("move", off_window[0], below)
    r.mouse("up", off_window[0], below, pause=0.6)
    after = r.bars().get(layer, {})
    r.shot(f"{prefix}_3_released.png")
    if probe:
        checks[f"{prefix}: first visible entry changed"] = probe() != seen_before
    checks[f"{prefix}: drag kept going off the window (last page)"] = after.get("first") == bar["max_first"]
    checks[f"{prefix}: release off the window ends the drag"] = after.get("dragging") is False
    checks[f"{prefix}: window did not move"] = r.frames().get(layer) == frame
    # A move after the release does nothing.
    r.mouse("move", grab_x, grab_y)
    checks[f"{prefix}: no drag after the release"] = r.bars().get(layer, {}).get("first") == after.get("first")
    # Track press: under the thumb when there is room, else over it.
    tx, ty, tw, th = after["thumb"]
    first1 = after["first"]
    if first1 < after["max_first"] and ty + th < track[1] + track[3] - 2:
        r.click(tx + tw / 2, ty + th + 2)
        want = min(first1 + after["shown"], after["max_first"])
    else:
        r.click(tx + tw / 2, ty - 2)
        want = max(first1 - after["shown"], 0)
    paged = r.bars().get(layer, {})
    r.shot(f"{prefix}_4_track.png")
    checks[f"{prefix}: track press moves one page ({first1} -> {want})"] = paged.get("first") == want
    checks[f"{prefix}: window did not move after the track press"] = r.frames().get(layer) == frame
    return {"before": bar, "dragging": mid, "released": after, "paged": paged}


def bag(r, checks, report):
    for item in ITEMS:
        r.say(f"@item {item} 1", 0.15)
    time.sleep(1.5)
    r.key("E", ["alt"])
    frame = r.frames().get("inventory")
    checks["bag open"] = frame is not None
    if not frame:
        return
    # The etc tab: try the tab centres for 3 and 4 tabs (shops-inv favourites).
    x, y = frame[:2]
    for tx in (205, 156, 160):
        r.click(x + tx, y + 34, 0.5)
        if r.state("windows")["bag"]["tab"] == 2:
            break
    checks["bag etc tab"] = r.state("windows")["bag"]["tab"] == 2
    top_row = lambda: sorted((s["y"], s["x"], s["item_id"]) for s in r.state("windows")["bag"]["slots"])[0][2]
    report["bag"] = drag_and_page(r, "inventory", checks, "bag", (x + frame[2] + 120, 0), top_row)
    # The wheel still scrolls.
    before = r.bars()["inventory"]["first"]
    bar = r.bars()["inventory"]
    r.c.input([{"kind": "wheel", "x": x + 100, "y": bar["track"][1] + 50, "dy": 1 if before > 0 else -1}])
    time.sleep(0.5)
    checks["bag wheel still scrolls"] = r.bars()["inventory"]["first"] != before
    r.key("E", ["alt"])


def skill(r, checks, report):
    r.key("S", ["alt"])
    if "skill" not in r.bars():
        r.say("@allskill", 1.5)  # more rows than the 9 shown
        report["allskill"] = True
    frame = r.frames().get("skill")
    checks["skill window open"] = frame is not None
    if not frame:
        return
    report["skill_list"] = drag_and_page(r, "skill", checks, "skill_list", (frame[0] + frame[2] + 120, 0))
    # The tree page (the list/tree button at the window's foot).
    r.click(frame[0] + 266, frame[1] + 293)
    r.shot("skill_tree_0.png")
    if "skill" in r.bars():
        report["skill_tree"] = drag_and_page(r, "skill", checks, "skill_tree", (frame[0] + frame[2] + 120, 0))
    else:
        report["skill_tree"] = "the tree page fits (no bar)"
    r.click(frame[0] + 266, frame[1] + 293)
    r.key("S", ["alt"])


def npc_near(r, cell, wanted):
    best = None
    for u in r.state("units").get("units", []):
        if u.get("kind") != "npc" or "cell" not in u:
            continue
        if wanted not in (u.get("name", "") + u.get("server_name", "")):
            continue
        d = abs(u["cell"][0] - cell[0]) + abs(u["cell"][1] - cell[1])
        if best is None or d < best[0]:
            best = (d, u)
    return best[1] if best else None


def shop(r, checks, report):
    for cell in ((178, 241), (177, 241), (179, 241), (178, 240)):
        r.say(f"@warp prontera {cell[0]} {cell[1]}", 1.5)
        wait_until(lambda: not r.state("scene").get("loading"), 20)
        time.sleep(1.5)
        if tuple(r.state("hero")["hero"]["cell"]) == cell:
            break
    report["shop_cell"] = r.state("hero")["hero"]["cell"]
    trader = wait_until(lambda: npc_near(r, (178, 244), "Amatsu") or npc_near(r, (178, 244), ""), 8)
    report["trader"] = trader
    checks["shop npc in sight"] = trader is not None and abs(trader["cell"][0] - 178) + abs(trader["cell"][1] - 244) <= 1
    if not trader:
        return
    l, t, rr, b = trader["box"]
    r.click((l + rr) / 2, (t + b) / 2, 1.5)
    frame = wait_until(lambda: r.frames().get("shop"), 5)
    checks["shop: buy or sell"] = frame is not None
    if not frame:
        return
    r.shot("shop_0_choose.png")
    r.click(frame[0] + 82, frame[1] + 64, 1.5)  # 購買 (ShopWindow::button_centre)
    frame = r.frames().get("shop")
    report["shop"] = drag_and_page(r, "shop", checks, "shop", (frame[0] + frame[2] + 120, 0))
    frame = r.frames().get("shop")
    since = r.mark()
    r.click(frame[0] + 307, frame[1] + frame[3] - 20, 1.0)  # 取消
    checks["shop: cancel closes it"] = "shop" not in r.frames()
    checks["shop: cancel sends CZ_NPC_TRADE_QUIT (0x09d4)"] = r.seen(since, "-> 0x09d4")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-id", type=int, default=150008)
    parser.add_argument("--appearance", default="build/appearance_db.json")
    parser.add_argument("--steps", default="bag,skill,shop")
    args = parser.parse_args()
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    saved = sql(f"select {','.join('`' + c + '`' for c in CHAR_COLUMNS)} from `char` where char_id={cid}").split("\t")
    inv_cols, inv_rows = table(f"select * from inventory where char_id={cid} order by id")
    skill_cols, skill_rows = table(f"select * from skill where char_id={cid} order by id")
    snapshot = {"char": saved, "inventory": inv_rows, "skill": skill_rows}
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snapshot, f, indent=1, ensure_ascii=False)
    sql(f"update `char` set last_map='prontera',last_x=156,last_y=191 where char_id={cid}")
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [os.path.abspath(args.client), "--online", "--user", args.user, "--password", args.password,
               "--no-prefs", "--no-bgm", "--mute", "--trace",
               "--appearance", os.path.abspath(args.appearance), "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    report = {"command": command, "checks": {}, "errors": []}
    checks = report["checks"]
    r = None
    try:
        client = ControlClient(control, connect_timeout=60)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 60):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path)
        steps = {"bag": bag, "skill": skill, "shop": shop}
        for name in args.steps.split(","):
            try:
                steps[name](r, checks, report)
            except Exception as error:  # keep going: the later steps do not depend on it
                report["errors"].append(f"{name}: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        values = ",".join(f"`{c}`='{v}'" for c, v in zip(CHAR_COLUMNS, saved))
        sql(f"update `char` set {values} where char_id={cid}")
        put_back("inventory", f"char_id={cid}", inv_cols, inv_rows)
        put_back("skill", f"char_id={cid}", skill_cols, skill_rows)
        now = {"char": sql(f"select {','.join('`' + c + '`' for c in CHAR_COLUMNS)} from `char` where char_id={cid}").split("\t"),
               "inventory": table(f"select * from inventory where char_id={cid} order by id")[1],
               "skill": table(f"select * from skill where char_id={cid} order by id")[1]}
        report["restored"] = now
        report["restored_equal"] = now == snapshot
        report["shots"] = r.shots if r else []
        report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and report["restored_equal"]
        with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, indent=1, ensure_ascii=False)
        print(json.dumps({k: report[k] for k in ("checks", "errors", "restored_equal", "passed")}, ensure_ascii=False,
                         indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
