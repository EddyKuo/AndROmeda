#!/usr/bin/env python3
"""Compares the skill-case results of two servers (rathena and ro_server).

rathena: OUT/cases.tsv of the round-3 folder (cases cast in rounds 3-5); a case
not cast there takes the skill's ledger status (docs/4-status/43-testing/431-skill-ledger.tsv:
done -> PASS, server -> FAIL(server), else FAIL). ro_server: its own sweep's
cases.tsv. Writes a TSV with both verdicts, the per-job pass rates and the
cases that pass on rathena but not on ro_server.

  python tools/testing/skill_cases_compare.py --rathena assets/skill-test/round3/cases.tsv \
      --ledger docs/4-status/43-testing/431-skill-ledger.tsv --roserver <work>/roserver-sweep/cases.tsv \
      --cases tools/skill_cases/cases.json --tsv OUT.tsv
"""
import argparse
import collections
import csv
import json
import sys


def read_tsv(path):
    with open(path, encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f, delimiter="\t"))


LEDGER = {"done": "PASS", "server": "FAIL(server)", "open": "FAIL", "retest": ""}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--rathena", required=True)
    ap.add_argument("--ledger", required=True)
    ap.add_argument("--roserver", required=True)
    ap.add_argument("--cases", required=True)
    ap.add_argument("--tsv", required=True)
    args = ap.parse_args()
    cases = json.load(open(args.cases, encoding="utf-8"))["cases"]
    ra = {r["case_id"]: r for r in read_tsv(args.rathena)}
    led = {r["skill_id"]: r for r in read_tsv(args.ledger)}
    rs = {r["case_id"]: r for r in read_tsv(args.roserver)}
    rows = []
    for c in cases:
        cid = c["case_id"]
        if cid not in rs:
            continue
        if cid in ra:
            rv, rr = ra[cid]["verdict"], ra[cid]["reason"]
        else:
            lr = led.get(str(c["skill_id"]), {})
            rv, rr = LEDGER.get(lr.get("status", ""), ""), "總帳：" + lr.get("last_reason", "")
        s = rs[cid]
        rows.append({"case_id": cid, "job_id": c["job_id"], "job": c["job"], "skill_id": c["skill_id"], "aegis": c["aegis"],
                     "cast_on": s["cast_on"], "rathena": rv, "rathena_reason": rr, "roserver": s["verdict"],
                     "roserver_reason": s["reason"], "roserver_lines": s.get("lines", ""), "roserver_chat": s.get("chat", ""),
                     "setup": " / ".join(c.get("setup", [])), "shot": s.get("shot", "")})
    with open(args.tsv, "w", encoding="utf-8", newline="\n") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0]), delimiter="\t", lineterminator="\n")
        w.writeheader()
        w.writerows(rows)
    jobs = collections.OrderedDict()
    for r in sorted(rows, key=lambda r: int(r["job_id"])):
        d = jobs.setdefault((r["job_id"], r["job"]), [0, 0, 0])
        d[0] += 1
        d[1] += r["rathena"] == "PASS"
        d[2] += r["roserver"] == "PASS"
    regress = [r for r in rows if r["rathena"] == "PASS" and r["roserver"] != "PASS"]
    print(f"{len(rows)} cases; rathena PASS {sum(d[1] for d in jobs.values())}, ro_server PASS "
          f"{sum(d[2] for d in jobs.values())}; PASS on rathena only: {len(regress)}", file=sys.stderr)


if __name__ == "__main__":
    main()
