#!/usr/bin/env python3
"""Switch the HD texture pack on and off on the shown map
(docs/development/hd-texture-pack.md "設定視窗即時切換").

offline: ro_client --map MAP --no-prefs, switched with the control command
         {"cmd":"settings","hd_textures":...} (the settings window is online
         only).
online:  skilltest1 / SkillTest1 (char_id 150008) with --no-prefs, @warp to
         each map (towns, nothing is spawned), Alt+O and a click on the
         settings window's 「HD 材質」 row.

Per map: a screenshot before the first switch and after each of on, off, on
(OUT/{mode}/{map}_{n}_{on|off}.png), state hd_textures after each, the
client's own switch time (the "HD pack: MAP switched ..." line of
client.log: the frame the switch runs in stops for that long) and the
process memory (private bytes, working set) after each switch, then
--extra more switches for the leak check. The images are Gravity's art and
stay out of git.

Online, the character's rows are saved first (manual_shots_case snapshot)
and put back and compared at the end (report.json "restored_equal").

  python tools/mcp/scenarios/hd_toggle_case.py --mode offline --maps veins \\
      --client build/ro_client/Release/ro_client.exe --cwd . --out OUT
"""
import argparse
import base64
import json
import os
import re
import subprocess
import sys
import threading
import time

import psutil

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import put_back, snapshot  # noqa: E402

# Walkable town cells (camera_hd_case.py MAPS).
CELLS = {"prontera": (156, 191), "veins": (257, 219), "umbala": (130, 212)}
# settings_window.cpp: rows 26 px from title_h (24) + 8; 「HD 材質」 is row 10
# (2 headings and 8 rows above it), its button at x 172..280, 20 high.
HD_BUTTON = (172 + 54, 24 + 8 + 10 * 26 + 10)
SWITCH_LINE = re.compile(r"HD pack: (\S+) switched (on|off), (\d+) of (\d+) textures read again, (\d+) from the pack, "
                         r"(\d+) MiB, (\d+) ms")


def memory(pid):
    info = psutil.Process(pid).memory_info()
    return {"private_mb": round(info.private / 2**20, 1), "working_set_mb": round(info.rss / 2**20, 1)}


def switches(log_path):
    with open(log_path, encoding="utf-8", errors="replace") as f:
        return [m.groups() for m in SWITCH_LINE.finditer(f.read())]


class Run:
    def __init__(self, client, proc, log_path, out, report, window=None):
        self.c, self.proc, self.log, self.out, self.report = client, proc, log_path, out, report
        self.window = window  # settings window frame (online)

    def hd(self):
        return self.c.state(["hd_textures"])["hd_textures"]

    def shot(self, name):
        canvas = self.c.state(["canvas"])["canvas"]
        if self.window:  # the cursor off the scene
            self.c.input([{"kind": "move", "x": canvas["width"] - 5, "y": canvas["height"] * 0.5}])
        time.sleep(0.8)
        data = self.c.screenshot(native=True)
        path = os.path.join(self.out, name + ".png")
        with open(path, "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        return path

    def switch(self, on):
        before = len(switches(self.log))
        # The highest private bytes while the switch runs (sampled every 20 ms).
        peak, done = [0], threading.Event()

        def sample():
            process = psutil.Process(self.proc.pid)
            while not done.is_set():
                peak[0] = max(peak[0], process.memory_info().private)
                time.sleep(0.02)
        sampler = threading.Thread(target=sample)
        sampler.start()
        if self.window:
            x, y = self.window[0] + HD_BUTTON[0], self.window[1] + HD_BUTTON[1]
            self.c.input([{"kind": "click", "x": x, "y": y}])
        else:
            self.c.call({"cmd": "settings", "hd_textures": on})
        ok = wait_until(lambda: self.hd()["enabled"] == on and len(switches(self.log)) > before, 30)
        time.sleep(1.5)  # a few frames: water textures read again, driver frees settle
        done.set()
        sampler.join()
        self.peak_mb = round(peak[0] / 2**20, 1)
        line = switches(self.log)[before] if ok else None
        return ok, line


def run_map(run, name, checks, prefix, extra):
    steps = []
    hd = run.hd()
    checks[f"{prefix} starts off"] = not hd["enabled"] and hd["textures_from_pack"] == 0
    steps.append({"step": "start", "hd_textures": hd, "memory": memory(run.proc.pid),
                  "shot": run.shot(f"{name}_0_off")})
    for n, on in enumerate([True, False, True], 1):
        ok, line = run.switch(on)
        hd = run.hd()
        step = {"step": n, "on": on, "switched": ok, "log": line, "hd_textures": hd, "memory": memory(run.proc.pid),
                "peak_private_mb": run.peak_mb,
                "shot": run.shot(f"{name}_{n}_{'on' if on else 'off'}")}
        steps.append(step)
        checks[f"{prefix} {n} {'on' if on else 'off'} switched"] = ok
        checks[f"{prefix} {n} map_uses_pack"] = hd["map_uses_pack"] == on
        checks[f"{prefix} {n} textures_from_pack"] = (hd["textures_from_pack"] > 0) == on
    # Leak check: more off / on pairs, memory after each on.
    for k in range(extra):
        on = k % 2 == 1  # after on, off, on: off first
        ok, line = run.switch(on)
        steps.append({"step": f"extra{k + 1}", "on": on, "switched": ok, "log": line, "hd_textures": run.hd(),
                      "memory": memory(run.proc.pid), "peak_private_mb": run.peak_mb})
        checks[f"{prefix} extra {k + 1} switched"] = ok
    run.report[name] = steps


def start(args, mode, out, control, log_path):
    command = [args.client, "--no-prefs", "--no-bgm", "--mute", "--control", control, "--control-mode", "input"]
    command += args.client_args.split()
    if mode == "offline":
        command += ["--map", args.maps.split(",")[0]]
    else:
        command = command[:1] + ["--online", "--user", args.user, "--password", args.password, "--char",
                                 args.char_name] + command[1:]
    return subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)


def run_mode(args, mode, out, report):
    os.makedirs(out, exist_ok=True)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    checks = report["checks"]
    proc = start(args, mode, out, control, log_path)
    try:
        client = ControlClient(control, connect_timeout=90)
        if mode == "offline":
            time.sleep(3)
            run = Run(client, proc, log_path, out, report.setdefault(mode, {}))
            run_map(run, args.maps.split(",")[0], checks, f"{mode} {args.maps.split(',')[0]}", args.extra)
            return
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        for name in args.maps.split(","):
            x, y = CELLS[name]
            client.input([{"kind": "say", "text": f"@warp {name} {x} {y}"}])
            time.sleep(1.5)
            wait_until(lambda: (lambda s: s.get("map") == name and not s.get("loading"))(client.state(["scene"])), 30)
            time.sleep(3)
            client.input([{"kind": "key", "key": "o", "mods": ["alt"]}])
            time.sleep(1.0)
            window = client.state(["windows"]).get("window_frames", {}).get("game_windows")
            checks[f"{mode} {name} settings window open"] = window is not None
            if window is None:
                continue
            run = Run(client, proc, log_path, out, report.setdefault(mode, {}), window)
            run_map(run, name, checks, f"{mode} {name}", args.extra)
            # Off again before the next map (that map loads with the setting).
            if run.hd()["enabled"]:
                run.switch(False)
            client.input([{"kind": "key", "key": "o", "mods": ["alt"]}])
            time.sleep(0.6)
    except Exception as error:
        report["errors"].append(f"{mode}: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--mode", choices=["offline", "online"], required=True)
    parser.add_argument("--client", default="build/ro_client/Release/ro_client.exe")
    parser.add_argument("--cwd", default=REPO_ROOT, help="the folder with assets/twro and assets/hd")
    parser.add_argument("--out", required=True)
    parser.add_argument("--maps", default="prontera,veins")
    parser.add_argument("--extra", type=int, default=6, help="more switches after on, off, on (memory check)")
    parser.add_argument("--client-args", default="", help="more client options, e.g. --no-map-effects")
    parser.add_argument("--user", default="skilltest1")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest1")
    parser.add_argument("--char-id", type=int, default=150008)
    args = parser.parse_args()
    args.client, args.cwd = os.path.abspath(args.client), os.path.abspath(args.cwd)
    out = os.path.abspath(args.out)
    report = {"checks": {}, "errors": []}
    if args.mode == "offline":
        run_mode(args, "offline", out, report)
    else:
        cid = args.char_id
        account = sql(f"select account_id from `char` where char_id={cid}")
        if sql(f"select online from `char` where char_id={cid}") != "0":
            raise SystemExit("the character must be offline")
        snap = snapshot(cid, account)
        os.makedirs(out, exist_ok=True)
        with open(os.path.join(out, "snapshot.json"), "w", encoding="utf-8") as f:
            json.dump(snap, f, indent=1, ensure_ascii=False)
        try:
            run_mode(args, "online", out, report)
        finally:
            wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
            time.sleep(3)
            put_back(cid, account, snap)
            now = snapshot(cid, account)
            report["restored_equal"] = now == snap
            if now != snap:
                report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                           for k in snap if now[k] != snap[k]}
    checks = report["checks"]
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and \
        report.get("restored_equal", True)
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("errors", "restored_equal", "passed")}, ensure_ascii=False, indent=1))
    print("failed checks:", [k for k, v in checks.items() if not v])
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
