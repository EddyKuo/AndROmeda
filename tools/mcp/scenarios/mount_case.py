#!/usr/bin/env python3
"""Mount scenario (docs/ro-client-features/mount-bodies.md): two clients on
the same field cell. The rider (a GM test account) changes job and mounts,
the watcher (another test account) stands next to it, and each step saves
what both see:
  STEP_rider.png    the rider's own view around its hero (logical pixels)
  STEP_watcher.png  the watcher's view of the rider (its unit box)
Steps per job: on foot, the all-jobs mount (@mount2 -> SC_ALL_RIDING,
status 613), and, when the job has one, its class mount (@mount ->
OPTION_RIDING / DRAGON / WUGRIDER / MADOGEAR). OUT/report.json lists each
step, the rider's statuses and the files.

  python tools/mcp/scenarios/mount_case.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/mounts \
      --rider skilltest1 --rider-char-id 150008 --watcher skillally --watcher-char-id 150010 \
      --map prt_fild01 --cell 226,167 --jobs 4256,4054,7 --restore-job 4046

Both characters must be offline. The script moves them to the cell in the
database, and puts back their map, cell and the rider's job at the end.
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))  # tools/mcp/scenarios/ -> repo root
from ro_client_mcp import ControlClient, ControlError  # noqa: E402

DB = ["docker", "compose", "-f", os.path.join(REPO_ROOT, "server", "docker-compose.yml"), "exec", "-T", "db",
      "mariadb", "-uragnarok", "-pragnarok", "ragnarok", "-N", "-e"]
# Jobs whose class mount @mount gives (rathena atcommand.cpp ACMD_FUNC(mount)):
# Knight / Crusader lines (Peco), Rune Knight (dragon), Ranger (wolf),
# Mechanic (Madogear), Royal Guard (gryphon) and their 4th jobs.
CLASS_MOUNT = {7, 14, 4008, 4015, 4030, 4037, 4054, 4060, 4096, 4056, 4062, 4098, 4058, 4064, 4100,
               4066, 4073, 4102, 4252, 4253, 4257, 4258}
ALL_RIDING = 613


def sql(query):
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    return subprocess.run(DB + [query], capture_output=True, text=True, env=env, check=True).stdout.strip()


def wait_until(predicate, timeout, step=0.3):
    deadline = time.time() + timeout
    while time.time() < deadline:
        value = predicate()
        if value:
            return value
        time.sleep(step)
    return None


def start(args, user, password, name):
    control = os.path.join(args.out, f"control_{name}.json")
    if os.path.exists(control):
        os.remove(control)
    cmd = [args.client, "--online", "--user", user, "--password", password, "--no-prefs", "--no-bgm", "--mute",
           "--no-models", "--hover-at", "1279,799", "--control", control, "--control-mode", "input",
           "--event-log", os.path.join(args.out, f"events_{name}.jsonl")]
    log = open(os.path.join(args.out, f"client_{name}.log"), "a", encoding="utf-8")
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
    client = ControlClient(control, connect_timeout=60)
    ready = wait_until(lambda: (lambda s: s if s.get("scene") == "online" and not s.get("loading")
                                and s.get("hero", {}).get("id") else None)(client.state(["scene", "hero"])), 60)
    if not ready:
        raise RuntimeError(f"{name}: not in game after 60 s")
    return proc, client, ready


def stop(proc, client):
    try:
        client.close()
    finally:
        proc.terminate()
        try:
            proc.wait(timeout=20)
        except subprocess.TimeoutExpired:
            proc.kill()


def say(client, line, gap=1.5):
    client.input([{"kind": "say", "text": line}])
    time.sleep(gap)


def save(client, path, crop):
    shot = client.screenshot(crop=crop)
    with open(path, "wb") as f:
        f.write(base64.b64decode(shot.pop("png_base64")))
    return os.path.basename(path)


def shots(args, rider, watcher, rider_id, step, report):
    time.sleep(args.settle_s)
    canvas = rider.state(["canvas"]).get("canvas", {})
    w, h = canvas.get("width", 1280), canvas.get("height", 800)
    entry = {"step": step, "files": [], "rider_body": rider.state(["hero"]).get("hero", {}).get("body")}
    entry["files"].append(save(rider, os.path.join(args.out, f"{step}_rider.png"),
                               {"x": w / 2 - 110, "y": h / 2 - 170, "w": 220, "h": 230}))
    units = watcher.state(["units"]).get("units", [])
    seen = next((u for u in units if u.get("id") == rider_id), None)
    entry["watcher_sees"] = seen
    if seen:
        left, top, right, bottom = seen["box"]
        cx, cy = (left + right) / 2, bottom
        entry["files"].append(save(watcher, os.path.join(args.out, f"{step}_watcher.png"),
                                   {"x": cx - 110, "y": cy - 200, "w": 220, "h": 230}))
    report["steps"].append(entry)
    print(step, "rider draws", entry["rider_body"], "| watcher sees class", seen and seen.get("class"),
          "body", seen and seen.get("body"), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--rider", required=True)
    parser.add_argument("--rider-char-id", type=int, required=True)
    parser.add_argument("--watcher", required=True)
    parser.add_argument("--watcher-char-id", type=int, required=True)
    parser.add_argument("--password", default="tester")
    parser.add_argument("--map", default="prt_fild01")
    parser.add_argument("--cell", default="226,167")
    parser.add_argument("--jobs", default="4256,4054,7")
    parser.add_argument("--restore-job", type=int, default=4046)
    parser.add_argument("--settle-s", type=float, default=1.5)
    args = parser.parse_args()
    os.makedirs(args.out, exist_ok=True)
    args.client = os.path.abspath(args.client)
    x, y = map(int, args.cell.split(","))
    ids = (args.rider_char_id, args.watcher_char_id)
    online = sql(f"select count(*) from `char` where char_id in {ids} and online=1")
    if online != "0":
        sys.exit("a test character is online; log it out first")
    saved = {cid: sql(f"select last_map,last_x,last_y from `char` where char_id={cid}").split("\t") for cid in ids}
    sql(f"update `char` set last_map='{args.map}',last_x={x},last_y={y} where char_id={args.rider_char_id}")
    sql(f"update `char` set last_map='{args.map}',last_x={x + 2},last_y={y} where char_id={args.watcher_char_id}")
    report = {"steps": [], "saved_positions": saved}
    procs = []
    try:
        rp, rider, rstate = start(args, args.rider, args.password, "rider")
        procs.append((rp, rider))
        wp, watcher, _ = start(args, args.watcher, args.password, "watcher")
        procs.append((wp, watcher))
        rider_id = rstate["hero"]["id"]
        for job in [int(j) for j in args.jobs.split(",") if j]:
            say(rider, f"@jobchange {job}", 2.5)
            shots(args, rider, watcher, rider_id, f"{job}_foot", report)
            say(rider, "@mount2", 2.0)
            shots(args, rider, watcher, rider_id, f"{job}_all_riding", report)
            say(rider, "@mount2", 2.0)
            if job in CLASS_MOUNT:
                say(rider, "@allskill", 1.5)  # @mount needs the riding skill (KN_RIDING, RK_DRAGONTRAINING, ...)
                say(rider, "@mount", 2.0)
                shots(args, rider, watcher, rider_id, f"{job}_class_mount", report)
                say(rider, "@mount", 2.0)
        say(rider, f"@jobchange {args.restore_job}", 1.5)
    except (ControlError, RuntimeError) as error:
        report["error"] = str(error)
        print("error:", error, flush=True)
    finally:
        for proc, client in reversed(procs):
            stop(proc, client)
        time.sleep(3)
        for cid, (m, sx, sy) in saved.items():
            sql(f"update `char` set last_map='{m}',last_x={sx},last_y={sy} where char_id={cid} and online=0")
        sql(f"update `char` set class={args.restore_job} where char_id={args.rider_char_id} and online=0")
        with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
            json.dump(report, f, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
