#!/usr/bin/env python3
"""PRD M3-2: are the NPCs of a town placed the same on ro_server as on rAthena (name, sprite, cell, direction)?

For each town the same GM character (group 99 on both servers) is warped over a grid of walkable cells that covers
the whole map (--step cells apart, so the view areas of 14 cells overlap), through ro_proxy, with
`ro_diff play steps`. Every NPC the client is shown on that map (ZC_NOTIFY_STANDENTRY / ZC_NOTIFY_MOVEENTRY with
object type 6, and warp portals) is collected as (name, job, x, y, dir); the two sets are compared per town.

Uses diff_run.py's fixtures, staging and processes (rAthena: the docker container, the character saved before and
written back after; ro_server: its own copy on 7950-7952 with database ro_diff). The account is diff_run's
(tester4, or RO_DIFF_ACCOUNT); RO_DIFF_CONFIG picks the build configuration.

  python ro_server/tools/gate/npc_placement_diff.py [--towns prontera,izlude,...] [--step 26] [--work DIR]
  python ro_server/tools/gate/npc_placement_diff.py --compare-only DIR

Writes placement.json and placement.md to --work. Exit 0 when every town is the same, 1 otherwise, 3 skipped.
"""
import argparse
import collections
import datetime
import glob
import json
import os
import re
import struct
import subprocess
import sys
import time
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

TOWNS = ["prontera", "izlude", "geffen", "payon", "morocc", "alberta"]
MAP_CACHE = [os.path.join(dr.ROOT, "upstream", "rathena", "db", "map_cache.dat"),
             os.path.join(dr.ROOT, "upstream", "rathena", "db", "re", "map_cache.dat")]


def load_cells():
    """{map: (w, h, gat bytes)} from rathena's map caches (the renewal one wins), as MapCells.cs reads them."""
    maps = {}
    for path in MAP_CACHE:
        if not os.path.exists(path):
            continue
        data = open(path, "rb").read()
        count = struct.unpack_from("<H", data, 4)[0]
        off = 8
        for _ in range(count):
            name = data[off:off + 12].split(b"\0")[0].decode("ascii")
            w, h, length = struct.unpack_from("<hhi", data, off + 12)
            off += 20
            maps[name] = (w, h, zlib.decompress(data[off:off + length]))
            off += length
    return maps


def touch_areas(town):
    """(x, y, xs, ys) of every warp and OnTouch area on the town in rathena's npc folder: a @warp into one moves the
    character to another map, so the grid keeps out of them."""
    out = []
    head = re.compile(r"^" + re.escape(town) + r",(\d+),(\d+),\d+\t(warp2?|script|duplicate\([^)]*\))\t[^\t]*\t(.*)$")
    for base, _, files in os.walk(os.path.join(dr.ROOT, "upstream", "rathena", "npc")):
        if "pre-re" in base:
            continue
        for fn in files:
            if not fn.endswith(".txt"):
                continue
            with open(os.path.join(base, fn), encoding="utf-8", errors="replace") as f:
                for line in f:
                    m = head.match(line)
                    if not m:
                        continue
                    x, y, kind, rest = int(m.group(1)), int(m.group(2)), m.group(3), m.group(4)
                    parts = [v.strip() for v in rest.split("{")[0].split(",")]
                    if not kind.startswith("warp"):
                        parts = parts[1:]  # the sprite comes first
                    if len(parts) >= 2 and re.fullmatch(r"\d+", parts[0]) and re.fullmatch(r"\d+", parts[1]) \
                            and (int(parts[0]) > 0 or int(parts[1]) > 0):
                        out.append((x, y, int(parts[0]), int(parts[1])))
    return out


def grid(cells, town, step):
    """Walkable cells about `step` apart covering the map (the free cell nearest each grid point), outside warps and
    OnTouch areas."""
    w, h, gat = cells[town]
    areas = touch_areas(town)
    blocked = lambda x, y: any(abs(x - ax) <= axs + 1 and abs(y - ay) <= ays + 1 for ax, ay, axs, ays in areas)
    out = []
    for gy in range(step // 2, h, step):
        for gx in range(step // 2, w, step):
            best = None
            for r in range(0, step // 2):
                for dy in range(-r, r + 1):
                    for dx in range(-r, r + 1):
                        x, y = gx + dx, gy + dy
                        if 1 <= x < w - 1 and 1 <= y < h - 1 and gat[x + y * w] not in (1, 5) and not blocked(x, y):
                            best = (x, y)
                            break
                    if best:
                        break
                if best:
                    break
            if best and best not in out:
                out.append(best)
    return out


def record(bins, target, steps, work, tag):
    trace = os.path.join(work, f"{target['name']}-{tag}.jsonl")
    plog = os.path.join(work, f"{target['name']}-{tag}.player.log")
    listen = target["proxy"]
    proxy = subprocess.Popen([bins["ro_proxy"], "run", "--listen-login", str(listen), "--login", str(target["login"]),
                              "--char", str(target["char"]), "--map", str(target["map"]), "--out", trace],
                             cwd=dr.ROOT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        if not dr.wait_port(listen + 2, 20, proxy):
            raise RuntimeError(f"ro_proxy did not listen on {listen + 2}")
        with open(plog, "w", encoding="utf-8") as err:
            done = subprocess.run([bins["ro_diff"], "play", "steps", "--port", str(listen), "--user", dr.USER,
                                   "--password", dr.PASSWORD, "--char", dr.CHAR, "--say", ";".join(steps), "--seconds", "1"],
                                  cwd=dr.ROOT, stdout=subprocess.PIPE, stderr=err, text=True, timeout=1800)
        lines = [l for l in done.stdout.splitlines() if l.startswith("{")]
        result = json.loads(lines[-1]) if lines else {"ok": False, "error": f"ro_diff exit {done.returncode}, no result"}
        time.sleep(0.5)
    finally:
        proxy.kill()
        proxy.wait(10)
    return trace, result


def npcs(trace, town):
    """{(name, job, x, y, dir)} of the NPCs shown while the character was on `town`."""
    out = set()
    current = None
    for o in dr.load_trace(trace):
        if o.get("dir") != "s2c":
            continue
        name, f = o.get("name"), o.get("fields") or {}
        if name in ("ZC_NPCACK_MAPMOVE", "ZC_ACCEPT_ENTER") and "map_name" in f:
            current = f["map_name"].removesuffix(".gat")
        elif name in ("ZC_NOTIFY_STANDENTRY", "ZC_NOTIFY_NEWENTRY", "ZC_NOTIFY_MOVEENTRY") and f.get("objecttype") == 6:
            if current != town:
                continue
            p = f.get("pos_dir") or f.get("move_data") or {}
            x, y = p.get("x", p.get("x0")), p.get("y", p.get("y0"))
            out.add((dr.text(f.get("unit_name")) or "", f.get("job"), x, y, p.get("dir")))
    return out


def compare(work, towns):
    report = {}
    for town in towns:
        a, b = set(), set()
        for path in glob.glob(os.path.join(work, f"rathena-{town}.*.jsonl")):
            a |= npcs(path, town)
        for path in glob.glob(os.path.join(work, f"ro_server-{town}.*.jsonl")):
            b |= npcs(path, town)
        ka = collections.Counter((n, j, x, y) for n, j, x, y, _ in a)
        kb = collections.Counter((n, j, x, y) for n, j, x, y, _ in b)
        da, db = {(n, j, x, y): d for n, j, x, y, d in a}, {(n, j, x, y): d for n, j, x, y, d in b}
        dir_diff = sorted([(*k, da[k], db[k]) for k in da.keys() & db.keys() if da[k] != db[k]], key=str)
        report[town] = {
            "rathena": len(a), "ro_server": len(b),
            "rathena_only": sorted([list(k) for k in (ka - kb)], key=str),
            "ro_server_only": sorted([list(k) for k in (kb - ka)], key=str),
            "dir_differs": [list(t) for t in dir_diff],
        }
    with open(os.path.join(work, "placement.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, ensure_ascii=False, indent=1)
    lines = [f"# NPC placement, rAthena vs ro_server ({datetime.datetime.now().isoformat(timespec='seconds')})", ""]
    for town, r in report.items():
        lines.append(f"## {town}: rAthena {r['rathena']}, ro_server {r['ro_server']}, "
                     f"only rAthena {len(r['rathena_only'])}, only ro_server {len(r['ro_server_only'])}, "
                     f"direction differs {len(r['dir_differs'])}")
        for k in r["rathena_only"]:
            lines.append(f"- rAthena only: {k}")
        for k in r["ro_server_only"]:
            lines.append(f"- ro_server only: {k}")
        for k in r["dir_differs"]:
            lines.append(f"- direction: {k}")
        lines.append("")
    with open(os.path.join(work, "placement.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines))
    return report


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--towns", default=",".join(TOWNS))
    ap.add_argument("--step", type=int, default=26)
    ap.add_argument("--wait", type=int, default=350, help="ms to read after each warp")
    ap.add_argument("--chunk", type=int, default=45, help="cells per login")
    ap.add_argument("--work")
    ap.add_argument("--compare-only", metavar="DIR")
    args = ap.parse_args()
    towns = [t for t in args.towns.split(",") if t]
    if args.compare_only:
        report = compare(args.compare_only, towns)
        return summarise(report, args.compare_only)
    if not (dr.port_open(dr.RATHENA["login"]) and dr.port_open(dr.RATHENA["map"])):
        print("SKIP docker rAthena is not running")
        return dr.SKIP
    work = args.work or os.path.join(os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate"), "placement", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP
    cells = load_cells()
    rath, ros = dr.RathenaFixture(), dr.RoServerFixture()
    server = dr.RoServerProcess(bins["ro_server"], work)
    results = {}
    try:
        rath.save()
        ros.ensure_database()
        server.tool("--migrate")
        if not ros.find():
            server.tool("--add-account", dr.USER, dr.PASSWORD, dr.SEX, "0")
            server.tool("--add-char", dr.USER, dr.CHAR, "prontera", "160", "191")
            if not ros.find():
                raise RuntimeError("ro_server: could not make the test character")
        server.start()
        for town in towns:
            points = grid(cells, town, args.step)
            # ro_diff play gives up after 180 s, so a town is played in parts of --chunk cells, each a new login
            for part in range(0, len(points), args.chunk):
                cut = points[part:part + args.chunk]
                steps = [f"wait:{args.wait}"]  # the character enters on the first cell (a @warp onto the own cell gets no answer)
                for x, y in cut[1:]:
                    steps += [f"@warp {town} {x} {y}", f"wait:{args.wait}"]
                tag = f"{town}.{part // args.chunk}"
                for target, fixture in ((dr.RATHENA, rath), (dr.RO_SERVER, ros)):
                    fixture.apply("enter", at=(town, cut[0][0], cut[0][1], 99))
                    _, res = record(bins, target, steps, work, tag)
                    results[f"{target['name']}|{tag}"] = res
                    dr.log(f"{tag:12} {target['name']:9} {len(cut)} cells {'ok' if res.get('ok') else 'FAILED: ' + str(res.get('error'))}")
                    if target is dr.RATHENA:
                        rath.wait_offline()
                    else:
                        time.sleep(1.5)
    finally:
        server.stop()
        try:
            rath.restore()
            dr.log("rathena: test character put back as it was")
        except Exception as e:
            dr.log(f"WARNING rathena restore: {e}")
        with open(os.path.join(work, "runs.json"), "w", encoding="utf-8") as f:
            json.dump(results, f, indent=1)
    return summarise(compare(work, towns), work)


def summarise(report, work):
    bad = {t: len(r["rathena_only"]) + len(r["ro_server_only"]) + len(r["dir_differs"]) for t, r in report.items()}
    status = "PASS" if not any(bad.values()) else "FAIL"
    print(f"{status} " + ", ".join(f"{t} {report[t]['rathena']}/{report[t]['ro_server']} ({n} differ)" for t, n in bad.items())
          + f"; report {os.path.join(work, 'placement.md')}")
    return 0 if status == "PASS" else 1


if __name__ == "__main__":
    sys.exit(main())
