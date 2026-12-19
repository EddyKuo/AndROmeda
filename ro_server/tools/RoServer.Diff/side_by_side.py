#!/usr/bin/env python3
"""One ro_diff scenario with free arguments against docker rAthena and ro_server, recorded through ro_proxy.

A smaller cousin of diff_run.py for one-off comparisons (PRD §14 acceptance rows that want "the same as rAthena"):
the same fixture (diff_run.CHAR_STATE, the start cell and GM group given here), the same ro_server copy on 7950-7952,
then `ro_diff play SCENARIO ARGS...` on each side. The traces are left in --work for reading; with --names the
listed server packets are printed side by side (name and fields, in order) so counts and values can be compared.

  RO_DIFF_ACCOUNT=skilltest1,tester,SkillTest1,150008,2000005,M RO_DIFF_CONFIG=Stage2 \
  python ro_server/tools/RoServer.Diff/side_by_side.py --tag quest --at prt_fild08,214,219,99 \
      --names ZC_UPDATE_MISSION_HUNT_EX -- gm --say "@blvl 98;quiet:@setquest 4276;@monster poring 3" --attack 1002 --seconds 40

("quiet:" marks a GM command that answers with packets but no chat line, such as @setquest.)

Exit 0 when both sides finished the scenario, 1 otherwise, 3 skipped.
"""
import argparse
import datetime
import json
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import diff_run as dr  # noqa: E402


def packets(trace, names):
    out = []
    for o in dr.load_trace(trace):
        if o.get("dir") == "s2c" and o.get("name") in names:
            out.append((o["name"], json.dumps(o.get("fields"), ensure_ascii=False)))
    return out


def main():
    argv = sys.argv[1:]
    rest = []
    if "--" in argv:
        i = argv.index("--")
        argv, rest = argv[:i], argv[i + 1:]
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--tag", required=True)
    ap.add_argument("--at", required=True, help="map,x,y,group of the start (fixture)")
    ap.add_argument("--names", default="", help="server packets to print side by side")
    ap.add_argument("--work")
    ap.add_argument("--compare-only", action="store_true", help="only print the packets of the traces in --work")
    args = ap.parse_args(argv)
    names = set(n for n in args.names.split(",") if n)
    work = args.work or os.path.join(os.environ.get("RO_GATE_WORK") or os.path.join(dr.ROOT, "build", "gate"), "side", datetime.datetime.now().strftime("%Y%m%d-%H%M%S"))
    os.makedirs(work, exist_ok=True)
    results = {}
    if not args.compare_only:
        if not rest:
            ap.error("give the ro_diff play arguments after --")
        if not (dr.port_open(dr.RATHENA["login"]) and dr.port_open(dr.RATHENA["map"])):
            print("SKIP docker rAthena is not running")
            return dr.SKIP
        bins, why = dr.stage(work)
        if bins is None:
            print(f"SKIP {why}")
            return dr.SKIP
        m, x, y, g = args.at.split(",")
        at = (m, int(x), int(y), int(g))
        rath, ros = dr.RathenaFixture(), dr.RoServerFixture()
        server = dr.RoServerProcess(bins["ro_server"], work)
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
            scenario, extra = rest[0], rest[1:]
            for target, fixture in ((dr.RATHENA, rath), (dr.RO_SERVER, ros)):
                fixture.apply("enter", at=at)
                _, res = dr.record(bins, target, scenario, work, extra=extra, tag=args.tag)
                results[target["name"]] = res
                dr.log(f"{args.tag} {target['name']:9} {'ok' if res.get('ok') else 'FAILED: ' + str(res.get('error'))}")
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
            with open(os.path.join(work, f"runs-{args.tag}.json"), "w", encoding="utf-8") as f:
                json.dump(results, f, indent=1, ensure_ascii=False)
    if names:
        for side in ("rathena", "ro_server"):
            print(f"== {side}")
            for n, fields in packets(os.path.join(work, f"{side}-{args.tag}.jsonl"), names):
                print(f"  {n} {fields[:300]}")
    return 0 if args.compare_only or all(r.get("ok") for r in results.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
