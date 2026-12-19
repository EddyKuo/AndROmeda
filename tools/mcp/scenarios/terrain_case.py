#!/usr/bin/env python3
"""MCP-10 terrain scenario: the same map, cell, camera, window size and
settings every time, offline (no server), for the slope seams of
docs/9-archive/92-reviews/929-terrain-flat-shading.md and the wall edges that must
stay hard. For each case it starts ro_client with --map --cell --yaw --pitch
--distance --no-prefs (default graphics, 1280x800 logical), waits for the
map, and saves through the control socket:
  CASE_full.png        the frame (logical pixels)
  CASE_native.png      the frame in real pixels (high-DPI)
  CASE_terrain.png     the same with --no-models (ground only)
  CASE_centre.png      a 320x200 crop around the hero, native pixels
OUT/report.json has the commit, each command, frame_seq and the state.

  python tools/mcp/scenarios/terrain_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/terrain [--case NAME:MAP,X,Y,YAW,PITCH,DIST ...]

The default cases: prt_fild05 next to the river cliff (a slope and a wall in
one view) and a Payon stone wall seen at 45 degrees. The mouse stays in the
corner (--hover-at) so runs match. Compare two builds by running both into
different OUT folders and diffing the PNGs.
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

DEFAULT_CASES = [
    "river_cliff:prt_fild05,200,198,0,50,400",
    "payon_wall:payon,160,240,45,40,450",
]


def git_head(cwd):
    try:
        return subprocess.run(["git", "rev-parse", "HEAD"], capture_output=True, text=True, cwd=cwd).stdout.strip()
    except OSError:
        return ""


def shoot(args, name, spec, no_models, shots):
    map_name, x, y, yaw, pitch, dist = spec.split(",")
    out = args.out
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    cmd = [args.client, "--map", map_name, "--cell", f"{x},{y}", "--yaw", yaw, "--pitch", pitch, "--distance", dist,
           "--no-prefs", "--mute", "--no-bgm", "--hover-at", "1279,799", "--control", control, "--control-mode", "observe"]
    if no_models:
        cmd.append("--no-models")
    with open(os.path.join(out, "client.log"), "a", encoding="utf-8") as log:
        log.write(f"\n===== {' '.join(cmd)}\n")
        log.flush()
        proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
        client = ControlClient(control, connect_timeout=60)
        try:
            # Let the map settle (water, animated models, fades) before the shot.
            deadline = time.time() + 60
            while client.state(["scene"]).get("map") != map_name and time.time() < deadline:
                time.sleep(0.3)
            time.sleep(args.settle_s)
            state = client.state(["canvas", "scene", "hero"])
            entry = {"case": name, "spec": spec, "no_models": no_models, "command": cmd, "state": state, "files": []}

            def save(suffix, **kw):
                shot = client.screenshot(**kw)
                path = os.path.join(out, f"{name}_{suffix}.png")
                with open(path, "wb") as f:
                    f.write(base64.b64decode(shot.pop("png_base64")))
                entry["files"].append({"file": os.path.basename(path), **shot})

            if no_models:
                save("terrain")
            else:
                save("full")
                save("native", native=True)
                w, h = state["canvas"]["width"], state["canvas"]["height"]
                save("centre", native=True, crop={"x": w / 2 - 160, "y": h / 2 - 100, "w": 320, "h": 200})
            shots.append(entry)
        finally:
            client.close()
            proc.terminate()
            try:
                proc.wait(timeout=20)
            except subprocess.TimeoutExpired:
                proc.kill()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--case", action="append", help="NAME:MAP,X,Y,YAW,PITCH,DIST (repeatable)")
    parser.add_argument("--settle-s", type=float, default=3.0)
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    os.makedirs(args.out, exist_ok=True)
    shots = []
    for case in args.case or DEFAULT_CASES:
        name, _, spec = case.partition(":")
        for no_models in (False, True):
            shoot(args, name, spec, no_models, shots)
    report = {"commit": git_head(os.path.dirname(os.path.abspath(__file__))), "time": time.strftime("%Y-%m-%dT%H:%M:%S"),
              "cases": shots}
    with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    for entry in shots:
        print(entry["case"], "terrain only" if entry["no_models"] else "", [f["file"] for f in entry["files"]], file=sys.stderr)


if __name__ == "__main__":
    main()
