#!/usr/bin/env python3
"""HD-2D GPU timing online (docs/development/ro-client-features/hd2d.md §4.6).

Online with skilltest1 (char 150008), --gpu-timing: @warp to a spot, then for
each step of --steps (chat lines separated by "|", e.g.
"/graphics hd2d off|/graphics hd2d on") the line is said ("click X,Y"
clicks there instead), and the client's
gpu-timing lines and the GPU's clocks (nvidia-smi, every 500 ms) are
collected for --seconds. Optionally a shot per step. No monster is spawned;
afterwards (offline) the character's rows are put back and compared with the
snapshot (report.json "restored_equal").

  python tools/mcp/scenarios/hd2d_timing_case.py --client <worktree>/build/ro_client/Release/ro_client.exe \\
      --out <hd-tools>/report/hd2d2/B/online --steps "/graphics hd2d off|/graphics hd2d on"
"""
import argparse
import json
import os
import re
import subprocess
import sys
import threading
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import Run, put_back, snapshot  # noqa: E402


class Clocks:
    """nvidia-smi graphics / memory clock and P-state every 500 ms."""

    def __init__(self):
        self.samples, self.stop = [], False
        self.thread = threading.Thread(target=self.run, daemon=True)
        self.thread.start()

    def run(self):
        proc = subprocess.Popen(["nvidia-smi", "--query-gpu=clocks.gr,clocks.mem,pstate,utilization.gpu",
                                 "--format=csv,noheader,nounits", "-lms", "500"], stdout=subprocess.PIPE, text=True)
        for line in proc.stdout:
            if self.stop:
                break
            parts = [p.strip() for p in line.split(",")]
            if len(parts) == 4:
                self.samples.append((time.time(), int(parts[0]), int(parts[1]), parts[2], int(parts[3])))
        proc.terminate()

    def between(self, t0, t1):
        rows = [s for s in self.samples if t0 <= s[0] <= t1]
        if not rows:
            return {}
        return {"graphics_mhz": round(sum(r[1] for r in rows) / len(rows)),
                "memory_mhz": round(sum(r[2] for r in rows) / len(rows)),
                "pstates": sorted({r[3] for r in rows}), "util_pct": round(sum(r[4] for r in rows) / len(rows))}


def timing(r, clocks, seconds):
    mark = r.mark()
    t0 = time.time()
    time.sleep(seconds)
    t1 = time.time()
    with open(r.log_path, encoding="utf-8", errors="replace") as f:
        f.seek(mark)
        lines = [l.strip() for l in f.read().splitlines() if l.startswith("gpu-timing:")][1:]
    nums = [re.findall(r"frame ([\d.]+) ms \(([\d.]+) fps\), scene gpu ([\d.]+) ms, post gpu ([\d.]+) ms", l)[0]
            for l in lines if "frame" in l]
    out = {"clocks": clocks.between(t0, t1)}
    if nums:
        avg = lambda i: round(sum(float(n[i]) for n in nums) / len(nums), 3)
        out.update({"frame_ms": avg(0), "fps": avg(1), "scene_gpu_ms": avg(2), "post_gpu_ms": avg(3),
                    "samples": len(nums)})
    return out


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", default=REPO_ROOT)
    parser.add_argument("--out", required=True)
    parser.add_argument("--steps", default="/graphics hd2d off|/graphics hd2d on")
    parser.add_argument("--graphics", default="", help="--graphics for the client at start")
    parser.add_argument("--map", default="prontera,146,84")
    parser.add_argument("--seconds", type=float, default=8)
    parser.add_argument("--shots", action="store_true")
    parser.add_argument("--extra", default="", help="more client arguments, space separated")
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
    report = {"steps": [], "errors": [], "shots": {}}
    snap = snapshot(cid, account)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log_path = os.path.join(out, "client.log")
    command = [args.client, "--online", "--user", args.user, "--password", args.password, "--char", args.char_name,
               "--no-prefs", "--no-bgm", "--mute", "--gpu-timing", "--appearance", args.appearance,
               "--control", control, "--control-mode", "input"]
    if args.graphics:
        command += ["--graphics", args.graphics]
    if args.extra:
        command += args.extra.split()
    clocks = Clocks()
    proc = subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        r = Run(client, out, log_path, report)
        name, x, y = args.map.split(",")
        r.warp(name, (int(x), int(y)))
        for i, step in enumerate(args.steps.split("|")):
            if step.strip().startswith("click "):  # "click X,Y": a left click (logical pixels)
                x, y = step.strip()[6:].split(",")
                r.click(int(x), int(y), 1.0)
            elif step.strip():
                r.say(step.strip(), 1.5)
            result = {"step": step, **timing(r, clocks, args.seconds)}
            report["steps"].append(result)
            print(json.dumps(result, ensure_ascii=False))
            if args.shots:
                r.shot(f"step{i}.png", step)
        r.warp("prontera", (146, 84))
    except Exception as error:
        report["errors"].append(f"game: {error!r}")
    finally:
        clocks.stop = True
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)
        wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
        time.sleep(3)
        put_back(cid, account, snap)
        report["restored_equal"] = snapshot(cid, account) == snap
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report[k] for k in ("errors", "restored_equal")}))
    return 0 if not report["errors"] and report["restored_equal"] else 1


if __name__ == "__main__":
    sys.exit(main())
