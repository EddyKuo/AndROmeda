#!/usr/bin/env python3
"""HD-2D live check (docs/development/ro-client-features/hd2d.md §4.5).

Online with skilltest1 (char 150008) through the control socket:

  1. prontera 146,86 by @warp, classic picture: GPU timing and a shot.
  2. "/graphics hd2d on" (chat line): GPU timing and a shot.
  3. Click-to-walk with the smooth camera: the camera aim is sampled while
     the hero walks (lag, then on the hero again), and the cell the hero
     stops on is compared with the cell the click should pick, worked out
     here from the drawn camera (state canvas.camera: aim, yaw, view_pitch,
     view_distance, fov) by a ray onto the ground at the aim's height. The
     same with the classic camera first.
  4. Right drag 3 times 5 pixels (2 degrees each) with the preset: shots for
     bloom flicker.
  5. Kafra Employee (prontera 146,89): the dialog close-up (state
     close_up, view_distance, view_pitch), a shot, then the script's own way
     out (next -> menu -> Cancel -> close button, as manual_shots_case.py
     kafra) and the user's distance and pitch back. A second dialog with a
     wheel notch in the middle: the lens goes back to the user.

No monster is spawned. Afterwards (offline) the character's rows are put
back and compared with the snapshot (report.json "restored_equal").

  python tools/mcp/scenarios/hd2d_case.py --client <worktree>/build/ro_client/Release/ro_client.exe \\
      --out <hd-tools>/report/hd2d/live
"""
import argparse
import json
import math
import os
import re
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import Run, click_unit, npc_near, put_back, snapshot  # noqa: E402

KAFRA = (146, 89)  # rathena npc/kafras/kafras.txt:289


def camera(r):
    return r.state("canvas")["canvas"]["camera"]


def gpu_lines(r, since):
    with open(r.log_path, encoding="utf-8", errors="replace") as f:
        f.seek(since)
        return [line.strip() for line in f.read().splitlines() if line.startswith("gpu-timing:")]


def timing(r, seconds=7):
    mark = r.mark()
    time.sleep(seconds)
    lines = gpu_lines(r, mark)[1:]  # the first may hold the frames before the switch
    nums = [re.findall(r"frame ([\d.]+) ms \(([\d.]+) fps\), scene gpu ([\d.]+) ms, post gpu ([\d.]+) ms", l)[0]
            for l in lines if "frame" in l]
    if not nums:
        return {"lines": lines}
    avg = lambda i: round(sum(float(n[i]) for n in nums) / len(nums), 3)
    return {"frame_ms": avg(0), "fps": avg(1), "scene_gpu_ms": avg(2), "post_gpu_ms": avg(3), "samples": len(nums)}


def expected_cell(cam, canvas, x, y):
    """The ground cell under logical pixel (x, y): a ray from the drawn
    camera (world.hpp Camera::update, Z mirrored) onto the plane at the aim's
    height. Flat ground assumed (推論: prontera's square is flat there)."""
    yaw, pitch = math.radians(cam["yaw"]), math.radians(cam["view_pitch"])
    ax, ay, az = cam["aim"]
    fwd = (math.sin(yaw) * math.cos(pitch), -math.sin(pitch), math.cos(yaw) * math.cos(pitch))
    d = cam["view_distance"]
    eye = (ax - fwd[0] * d, ay - fwd[1] * d, az - fwd[2] * d)
    e, t = (eye[0], eye[1], -eye[2]), (ax, ay, -az)  # mirrored space
    f = [t[i] - e[i] for i in range(3)]
    n = math.sqrt(sum(v * v for v in f))
    f = [v / n for v in f]
    s = (f[1] * 0 - f[2] * 1, f[2] * 0 - f[0] * 0, f[0] * 1 - f[1] * 0)  # cross(f, up)
    n = math.sqrt(sum(v * v for v in s))
    s = [v / n for v in s]
    u = (s[1] * f[2] - s[2] * f[1], s[2] * f[0] - s[0] * f[2], s[0] * f[1] - s[1] * f[0])
    w, h = canvas["width"], canvas["height"]
    nx, ny = 2 * x / w - 1, 1 - 2 * y / h
    th = math.tan(math.radians(cam["fov"]) / 2)
    ray = [f[i] + s[i] * nx * th * w / h + u[i] * ny * th for i in range(3)]
    k = (ay - e[1]) / ray[1]
    px, pz = e[0] + ray[0] * k, -(e[2] + ray[2] * k)
    return [int(px // 5), int(pz // 5)]


def walk(r, report, name, dx):
    """Click dx logical pixels right of the screen centre; sample the aim."""
    c = report["canvas"]
    wait_until(lambda: not r.state("hero").get("hero", {}).get("walking", False), 3)
    time.sleep(1.0)
    cam = camera(r)
    x, y = c["width"] / 2 + dx, c["height"] / 2 + 40
    want = expected_cell(cam, c, x, y)
    samples = []
    r.click(x, y, 0.0)
    start = time.time()
    while time.time() - start < 4.0:
        s = r.state("canvas", "hero")
        hw = s["hero"]["world"]
        aim = s["canvas"]["camera"]["aim"]
        samples.append({"t": round(time.time() - start, 3), "hero": [round(v, 2) for v in hw],
                        "aim": [round(aim[0], 2), round(aim[2], 2)], "cell": s["hero"]["cell"]})
        time.sleep(0.04)
    lag = max(math.hypot(p["hero"][0] - p["aim"][0], p["hero"][1] - p["aim"][1]) for p in samples)
    end = samples[-1]
    report["walks"][name] = {"click": [x, y], "expected_cell": want, "stopped_cell": end["cell"],
                             "max_lag_units": round(lag, 2),
                             "final_gap_units": round(math.hypot(end["hero"][0] - end["aim"][0],
                                                                 end["hero"][1] - end["aim"][1]), 3),
                             "samples": samples}
    return want, end["cell"], lag


def kafra_dialog(r, checks, report, tag, wheel=False):
    """manual_shots_case.py kafra, with camera checks."""
    npc = wait_until(lambda: npc_near(r, KAFRA), 8)
    checks[f"{tag}: kafra in sight"] = npc is not None and npc["cell"] == list(KAFRA)
    if not npc:
        return
    before = camera(r)
    mark = r.mark()
    click_unit(r, npc)
    checks[f"{tag}: first page"] = r.wait_seen(mark, "npc next", 8)
    time.sleep(1.2)
    during = camera(r)
    report["dialog"][tag] = {"before": before, "during": during}
    checks[f"{tag}: close-up on"] = during["close_up"] and during["view_distance"] < before["view_distance"] - 1
    r.shot(f"{tag}_dialog.png", "Kafra dialog with the close-up")
    if wheel:
        c = report["canvas"]
        r.c.input([{"kind": "wheel", "x": c["width"] * 0.85, "y": c["height"] * 0.2, "dy": -1}])
        time.sleep(1.2)
        after_wheel = camera(r)
        report["dialog"][tag]["after_wheel"] = after_wheel
        checks[f"{tag}: wheel changed the user's distance"] = abs(after_wheel["distance"] - before["distance"]) > 1
        # Hand-back: the drawn distance follows the user's (framed by the fov).
        ratio = after_wheel["view_distance"] / after_wheel["distance"]
        checks[f"{tag}: lens handed back to the user"] = abs(ratio - before["view_distance"] / before["distance"]) < 0.01
        r.shot(f"{tag}_dialog_wheel.png", "Kafra dialog after a wheel notch")
    mark = r.mark()
    r.key("Return", None, 0.3)  # next
    checks[f"{tag}: menu"] = r.wait_seen(mark, "npc menu", 6)
    time.sleep(0.8)
    mark = r.mark()
    for _ in range(5):
        r.key("Down", None, 0.15)
    r.key("Return", None, 0.3)  # Cancel (functions_kafras.txt:142)
    checks[f"{tag}: script closed (0x00b6)"] = r.wait_seen(mark, "<- 0x00b6", 6)
    time.sleep(0.8)
    mark = r.mark()
    r.key("Return", None, 0.5)  # close button
    checks[f"{tag}: close button sent (0x0146)"] = r.wait_seen(mark, "-> 0x0146", 6)
    time.sleep(1.5)
    after = camera(r)
    report["dialog"][tag]["after"] = after
    checks[f"{tag}: dialog gone"] = not r.state("windows").get("npc_dialog")
    checks[f"{tag}: close-up over"] = not after["close_up"]
    checks[f"{tag}: user's pitch and distance back"] = \
        abs(after["view_pitch"] - after["pitch"]) < 0.05 and \
        abs(after["view_distance"] / after["distance"] - before["view_distance"] / before["distance"]) < 0.001
    r.shot(f"{tag}_after.png", "after the dialog")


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
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    cid = args.char_id
    account = sql(f"select account_id from `char` where char_id={cid}")
    if sql(f"select online from `char` where char_id={cid}") != "0":
        raise SystemExit("the character must be offline")
    report = {"checks": {}, "errors": [], "shots": {}, "timing": {}, "walks": {}, "dialog": {}}
    checks = report["checks"]
    snap = snapshot(cid, account)
    with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
        json.dump(snap, f, indent=1, ensure_ascii=False)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [args.client, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
               "--no-prefs", "--no-bgm", "--mute", "--trace", "--gpu-timing", "--appearance", args.appearance,
               "--control", control, "--control-mode", "input"]
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path, report)
        report["canvas"] = r.state("canvas")["canvas"]
        r.warp("prontera", (146, 84))
        checks["classic at start"] = not r.state("canvas")["hd2d"]["preset"]
        report["timing"]["classic"] = timing(r)
        r.shot("01_classic.png", "classic")
        want, got, lag = walk(r, report, "classic", 160)
        checks["classic walk: stopped on the picked cell"] = max(abs(want[0] - got[0]), abs(want[1] - got[1])) <= 1
        r.warp("prontera", (146, 84))
        r.say("/graphics hd2d on", 1.5)
        hd = r.state("canvas")["hd2d"]
        checks["preset on (chat /graphics hd2d on)"] = hd["preset"] and hd["smooth_camera"] and hd["fov"] == 24
        report["timing"]["hd2d"] = timing(r)
        r.shot("02_hd2d.png", "HD-2D preset")
        want, got, lag = walk(r, report, "hd2d", 160)
        checks["hd2d walk: stopped on the picked cell"] = max(abs(want[0] - got[0]), abs(want[1] - got[1])) <= 1
        checks["hd2d walk: camera lags the hero"] = lag > 1.0
        checks["hd2d walk: camera back on the hero"] = report["walks"]["hd2d"]["final_gap_units"] < 0.1
        want, got, lag = walk(r, report, "hd2d_back", -160)
        checks["hd2d walk back: stopped on the picked cell"] = max(abs(want[0] - got[0]), abs(want[1] - got[1])) <= 1
        # Right drag: 5 px = 2 degrees (client_events.cpp 0.4 / px), shots for flicker.
        c = report["canvas"]
        x0, y0 = c["width"] * 0.8, c["height"] * 0.25
        yaw0 = camera(r)["yaw"]
        for i in range(3):
            r.c.input([{"kind": "down", "x": x0, "y": y0, "button": "right"},
                       {"kind": "move", "x": x0 + 5, "y": y0},
                       {"kind": "up", "x": x0 + 5, "y": y0, "button": "right"}])
            time.sleep(0.8)
            r.shot(f"03_rotate_{i}.png", f"rotated {2 * (i + 1)} degrees")
        checks["right drag turned the camera"] = abs(camera(r)["yaw"] - yaw0 - 6) < 0.5
        r.warp("prontera", (146, 84))
        kafra_dialog(r, checks, report, "04_kafra")
        kafra_dialog(r, checks, report, "05_kafra_wheel", wheel=True)
        r.say("/graphics hd2d off", 1.5)
        checks["preset off"] = not r.state("canvas")["hd2d"]["preset"] and camera(r)["fov"] == 15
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
    print(json.dumps({k: report.get(k) for k in ("checks", "errors", "timing", "restored_equal", "passed")},
                     ensure_ascii=False, indent=1))
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
