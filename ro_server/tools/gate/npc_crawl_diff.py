#!/usr/bin/env python3
"""PRD M3-8 / §3.2 #27 "not one difference from rAthena": the dialog crawler on the same NPCs on both servers.

The six towns' NPC targets (the targets*.tsv npc_coverage.py writes per shard, or one file) are crawled with
`ro_diff crawl` (base variant only, no database restore between paths) once against docker rAthena and once against
a ro_server copy started here, with the same character state (diff_run.CHAR_STATE, level 99, 10M zeny, GM group 99,
at prontera 156,191). RO_DIFF_SIGS=2 makes the crawler print, per NPC, every path's choices and dialog signature and
the bytes it hashed (the NPC ids masked), so a difference can be read. --compare-only prints per NPC which paths
differ and the first differing dialog packets.

rAthena: the character's rows are saved (test_backend snapshot) and mapreg is copied to WORK/backup first, and the
character is written back afterwards and compared (an exception if it is not the same). rAthena writes a changed
global variable only with UPDATE (mapreg.cpp script_save_mapreg), so votes and the like a crawl makes are compared
by hand (see the 2026-12-16 notes in docs/4-status/43-testing/438-ro-server-acceptance.md).

ro_server: its own ports and database (defaults 7990-7992, ro_npcdiff); --rs-sql runs SQL on that database before
the server starts (e.g. the global variables rAthena has, which the crawl reads).

  RO_DIFF_ACCOUNT=skilltest1,tester,SkillTest1,150008,2000005,M RO_DIFF_CONFIG=Debug \\
    python ro_server/tools/gate/npc_crawl_diff.py --targets 'F:/.../full1/shard*/targets*.tsv' --work DIR
  python ro_server/tools/gate/npc_crawl_diff.py --compare-only DIR

Exit 0 when every NPC is the same, 1 otherwise, 3 skipped.
"""
import argparse
import collections
import glob
import json
import os
import struct
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "RoServer.Diff"))
import diff_run as dr  # noqa: E402

AT = ("prontera", 156, 191, 99)


def load(work, side):
    out = {}
    path = os.path.join(work, f"{side}-crawl.jsonl")
    for line in open(path, encoding="utf-8"):
        if not line.startswith("{"):
            continue
        o = json.loads(line)
        if "npc" not in o:
            continue
        talks, dumps = {}, {}
        for t in o.get("talks", []):
            _, rest = t.split(" ", 1)
            p, sig = rest.rsplit(" ", 1)
            talks[p] = sig
        for t in o.get("dumps", []):
            _, rest = t.split(" ", 1)
            p, _, d = rest.partition("] ")
            dumps[p + "]"] = d
        out[(o["map"], o["npc"], o["x"], o["y"])] = (talks, dumps, o)
    return out


def decode(dump):
    """The hashed packets of one talk as short text (<id> marks a masked NPC id)."""
    res = []
    for pk in dump.split(" "):
        if not pk:
            continue
        b = bytes.fromhex(pk.replace("<id>", "00000000"))
        pid = struct.unpack_from("<H", b)[0]
        if pid == 0x00b4:
            res.append("say:" + b[8:].split(b"\0")[0].decode("latin1"))
        elif pid == 0x00b7:
            res.append("menu:" + b[8:].split(b"\0")[0].decode("latin1"))
        elif pid == 0x00b5:
            res.append("next")
        elif pid == 0x00b6:
            res.append("close")
        else:
            res.append(f"{pid:04x}:{pk[4:60]}")
    return res


def compare(work, out=sys.stdout):
    a, b = load(work, "rathena"), load(work, "ro_server")
    stats = collections.Counter()
    for key in sorted(set(a) | set(b)):
        if key not in a or key not in b:
            stats["only one side"] += 1
            print("==", key, "only", "rathena" if key in a else "ro_server", file=out)
            continue
        ta, tb = a[key][0], b[key][0]
        diff = sorted(p for p in set(ta) & set(tb) if ta[p] != tb[p])
        if not diff and set(ta) == set(tb):
            stats["same"] += 1
            continue
        stats["differ" if diff else "same talks, different paths"] += 1
        print("==", key, "differ", diff, "only rathena", sorted(set(ta) - set(tb)), "only ro_server",
              sorted(set(tb) - set(ta)), "errors", a[key][2].get("errors"), b[key][2].get("errors"), file=out)
        for p in diff[:4]:
            da, db = decode(a[key][1].get(p, "")), decode(b[key][1].get(p, ""))
            i = 0
            while i < min(len(da), len(db)) and da[i] == db[i]:
                i += 1
            print("  path", p, "first difference at packet", i, file=out)
            print("    rathena  :", da[max(0, i - 2):i + 4], file=out)
            print("    ro_server:", db[max(0, i - 2):i + 4], file=out)
    print(dict(stats), file=out)
    return stats


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--work", required=False)
    ap.add_argument("--targets", help="target files (glob), npc_coverage.py's targets*.tsv")
    ap.add_argument("--depth", default="1")
    ap.add_argument("--max-paths", default="3")
    ap.add_argument("--only", choices=["both", "rathena", "ro_server"], default="both")
    ap.add_argument("--ports", default="7990", help="ro_server login port; char and map are the next two")
    ap.add_argument("--db", default="ro_npcdiff", help="ro_server database")
    ap.add_argument("--rs-sql", default="", help="SQL run on the ro_server database before it starts")
    ap.add_argument("--compare-only", metavar="DIR")
    args = ap.parse_args()
    if args.compare_only:
        stats = compare(args.compare_only)
        return 0 if set(stats) <= {"same"} else 1
    if not (args.work and args.targets):
        ap.error("--work and --targets are needed")
    if not (dr.port_open(dr.RATHENA["login"]) and dr.port_open(dr.RATHENA["map"])):
        print("SKIP docker rAthena is not running")
        return dr.SKIP
    base = int(args.ports)
    dr.RO_SERVER.update({"login": base, "char": base + 1, "map": base + 2})
    dr.RoServerFixture.DB = args.db
    dr.CHAR_STATE.update({"base_level": 99, "job_level": 50, "zeny": 10000000, "status_point": 0})
    work = args.work
    os.makedirs(os.path.join(work, "backup"), exist_ok=True)
    rows = []
    for f in sorted(glob.glob(args.targets)):
        for line in open(f, encoding="utf-8"):
            p = line.rstrip("\r\n").split("\t")
            if len(p) < 4:
                continue
            p += [""] * (8 - len(p))
            p[4] = ""  # base variant only
            rows.append("\t".join(p))
    rows.sort()
    targets = os.path.join(work, "targets.tsv")
    with open(targets, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(rows) + "\n")
    print(len(rows), "targets", flush=True)
    bins, why = dr.stage(work)
    if bins is None:
        print(f"SKIP {why}")
        return dr.SKIP

    def crawl(port, out):
        env = dict(os.environ, RO_DIFF_SIGS="2")
        with open(out, "w", encoding="utf-8") as o, open(out + ".err", "w", encoding="utf-8") as e:
            subprocess.run([bins["ro_diff"], "crawl", "--port", str(port), "--user", dr.USER, "--password", dr.PASSWORD,
                            "--targets", targets, "--depth", args.depth, "--max-paths", args.max_paths, "--seconds", "5400"],
                           cwd=dr.ROOT, stdout=o, stderr=e, env=env, timeout=6000)

    if args.only in ("both", "rathena"):
        rath = dr.RathenaFixture()
        rath.save()
        tag = time.strftime("%H%M%S")
        with open(os.path.join(work, "backup", f"char-{tag}.json"), "w", encoding="utf-8") as f:
            json.dump({"snap": rath.snap, "group": rath.group}, f, ensure_ascii=False)
        cols, mrows = rath.db.table("select varname, `index`, value from mapreg order by varname, `index`")
        with open(os.path.join(work, "backup", f"mapreg-{tag}.json"), "w", encoding="utf-8") as f:
            json.dump({"cols": cols, "rows": mrows}, f, ensure_ascii=False)
        try:
            rath.apply("enter", at=AT)
            t = time.time()
            crawl(dr.RATHENA["login"], os.path.join(work, "rathena-crawl.jsonl"))
            print("rathena crawl", round(time.time() - t), "s", flush=True)
        finally:
            rath.restore()  # raises when the character is not back as it was
            print("rathena: character put back, snapshot equal", flush=True)
    if args.only in ("both", "ro_server"):
        ros = dr.RoServerFixture()
        server = dr.RoServerProcess(bins["ro_server"], work)
        ros.ensure_database()
        server.tool("--migrate")
        if not ros.find():
            server.tool("--add-account", dr.USER, dr.PASSWORD, dr.SEX, "0")
            server.tool("--add-char", dr.USER, dr.CHAR, "prontera", "160", "191")
            ros.find()
        ros.apply("enter", at=AT)
        if args.rs_sql:
            ros.psql(args.rs_sql)
        server.start()
        try:
            t = time.time()
            crawl(dr.RO_SERVER["login"], os.path.join(work, "ro_server-crawl.jsonl"))
            print("ro_server crawl", round(time.time() - t), "s", flush=True)
        finally:
            server.stop()
    if args.only != "both":
        return 0
    with open(os.path.join(work, "compare.txt"), "w", encoding="utf-8") as f:
        stats = compare(work, f)
    print(dict(stats), "->", os.path.join(work, "compare.txt"))
    return 0 if set(stats) <= {"same"} else 1


if __name__ == "__main__":
    sys.exit(main())
