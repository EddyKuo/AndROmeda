#!/usr/bin/env python3
"""Skill test ledger: which skills were tested, what the result was, what was
fixed since, and which skills (only those) need casting again.

Inputs
  --plan      build/skill_list.tsv (tools/testing/skill_sweep_list.py); one row per job
              slot, each skill counted once under its first_job.
  --results   one or more sweep folders (OUT/results.tsv from skill_sweep.py
              report); later folders and later rows win for the same skill.
  --notes     docs/4-status/43-testing/431-skill-ledger-notes.tsv, kept by hand:
              skill_id, state, area, done_at, note
              (repeat --notes for tools/skill_cases/ledger-setup-notes.tsv)
              state: fixed  (a client change that needs one more cast)
                     setup  (round 3: the case now sets up something the
                             earlier cast lacked; an older result does not count)
                     server (server rule; never cast again)
                     ok     (checked by eye; done)
                     open   (known problem, nothing changed yet)
              done_at: ISO time of the change; a result tested after it
              replaces a "fixed" note.

Outputs
  --tsv       the whole ledger, one row per skill
  --markdown  summary and the rows that are not done
  --retest    print the skill IDs to cast again, comma separated, for
              `skill_sweep.py run --redo-skills` against the same OUT folder:
              never tested, or fixed after their last test.

Status of a skill
  done      effect or passive result, or note ok
  server    the server refused it (rathena rule, item, map, target job...)
  retest    fixed after its last test (or never tested)
  open      tested, no effect or no answer, nothing fixed yet
"""

from __future__ import annotations

import argparse
import csv
import os
import sys
from collections import Counter, defaultdict

DONE_CLASSES = {"effect", "passive"}
OPEN_CLASSES = {"noeffect", "noresponse", "untestable"}


def read_tsv(path: str) -> list[dict[str, str]]:
    with open(path, encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f, delimiter="\t"))


def load_plan(path: str) -> dict[str, dict[str, str]]:
    skills: dict[str, dict[str, str]] = {}
    for row in read_tsv(path):
        sid = row["skill_id"]
        if sid not in skills or row["job_id"] == row.get("first_job_id"):
            skills[sid] = row
    return skills


def load_results(folders: list[str]) -> dict[str, dict[str, str]]:
    latest: dict[str, dict[str, str]] = {}
    for folder in folders:
        path = os.path.join(folder, "results.tsv")
        if not os.path.exists(path):
            sys.exit(f"no results.tsv in {folder}")
        for row in read_tsv(path):
            row["_run"] = os.path.basename(os.path.normpath(folder))
            old = latest.get(row["skill_id"])
            if old is None or row.get("cast_at", "") >= old.get("cast_at", ""):
                latest[row["skill_id"]] = row
    return latest


def load_notes(paths: list[str] | str | None) -> dict[str, list[dict[str, str]]]:
    notes: dict[str, list[dict[str, str]]] = defaultdict(list)
    for path in [paths] if isinstance(paths, str) else (paths or []):
        if not os.path.exists(path):
            continue
        for row in read_tsv(path):
            if row.get("skill_id", "").strip():
                notes[row["skill_id"].strip()].append(row)
    return notes


def status_of(result: dict[str, str] | None, notes: list[dict[str, str]]) -> str:
    tested_at = result.get("cast_at", "") if result else ""
    for note in sorted(notes, key=lambda n: n.get("done_at", ""), reverse=True):
        state = note.get("state", "")
        if state == "ok":
            return "done"
        if state == "server":
            return "server"
        if state in ("fixed", "setup") and note.get("done_at", "") > tested_at:
            return "retest"
        if state in ("fixed", "setup"):
            break  # tested after the fix: the result decides
    if result is None:
        return "retest"
    cls = result.get("class", "")
    if cls in DONE_CLASSES:
        return "done"
    if cls == "rejected":
        return "server"
    return "open"


def build(args: argparse.Namespace) -> list[dict[str, str]]:
    plan = load_plan(args.plan)
    results = load_results(args.results)
    notes = load_notes(args.notes)
    rows = []
    for sid, p in sorted(plan.items(), key=lambda kv: (int(kv[1]["first_job_id"] or 0), int(kv[0]))):
        r = results.get(sid)
        n = notes.get(sid, [])
        rows.append({
            "skill_id": sid,
            "aegis": p["aegis"],
            "job": p.get("first_job") or p["job"],
            "cast_on": p.get("cast_on", ""),
            "status": status_of(r, n),
            "last_class": r.get("class", "") if r else "",
            "last_reason": (r.get("reason", "") if r else "").replace("\t", " "),
            "last_run": r.get("_run", "") if r else "",
            "cast_at": r.get("cast_at", "") if r else "",
            "shot": r.get("shot", "") if r else "",
            "notes": " / ".join(f"[{x.get('area','')}] {x.get('note','')}".strip() for x in n),
        })
    return rows


def write_tsv(rows: list[dict[str, str]], path: str) -> None:
    with open(path, "w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()), delimiter="\t", lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


LABEL = {"done": "已完成", "server": "伺服器規則", "retest": "待重測", "open": "待處理"}


def write_markdown(rows: list[dict[str, str]], path: str, tsv_name: str) -> None:
    count = Counter(r["status"] for r in rows)
    by_job: dict[str, Counter] = defaultdict(Counter)
    for r in rows:
        by_job[r["job"]][r["status"]] += 1
    out = [
        "# 431 技能測試總帳",
        "",
        "> 本頁由 `tools/testing/skill_ledger.py` 產生，不要手改；人工註記寫在 "
        "[431-skill-ledger-notes.tsv](431-skill-ledger-notes.tsv)，逐列資料在 "
        f"[{tsv_name}]({tsv_name})。",
        "",
        "每個技能只記一次（第一個學得到的職業）。狀態的意思：",
        "",
        "- **已完成**：實測有效果或是被動技能，或人工看過確認。不再重測。",
        "- **伺服器規則**：伺服器拒絕（地圖、目標職業、道具、機率等）。不再重測。",
        "- **待重測**：沒測過，或上次測完之後 client 有修正。下一輪只測這些。",
        "- **待處理**：測過但沒效果或伺服器沒回應，也還沒有修正。修好後在註記檔加一筆 `fixed`，才會排進重測。",
        "",
        "| 狀態 | 技能數 |",
        "| --- | --- |",
    ]
    for key in ("done", "server", "retest", "open"):
        out.append(f"| {LABEL[key]} | {count.get(key, 0)} |")
    out.append(f"| 合計 | {len(rows)} |")
    out += ["", "## 各職業", "", "| 職業 | 已完成 | 伺服器規則 | 待重測 | 待處理 |", "| --- | --- | --- | --- | --- |"]
    for job, c in by_job.items():
        out.append(f"| {job} | {c.get('done',0)} | {c.get('server',0)} | {c.get('retest',0)} | {c.get('open',0)} |")
    for key in ("retest", "open"):
        part = [r for r in rows if r["status"] == key]
        out += ["", f"## {LABEL[key]}（{len(part)}）", "", "| 技能 | 職業 | 對象 | 上次結果 | 原因 | 註記 |", "| --- | --- | --- | --- | --- | --- |"]
        for r in part:
            reason = r["last_reason"].replace("|", "／")[:80]
            note = r["notes"].replace("|", "／")
            out.append(f"| {r['skill_id']} {r['aegis']} | {r['job']} | {r['cast_on']} | {r['last_class']} | {reason} | {note} |")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out) + "\n")


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--plan", required=True)
    ap.add_argument("--results", action="append", required=True, help="sweep folder; repeat, later wins")
    ap.add_argument("--notes", action="append", help="notes TSV; repeat")
    ap.add_argument("--tsv")
    ap.add_argument("--markdown")
    ap.add_argument("--retest", action="store_true", help="print the skill IDs to cast again")
    args = ap.parse_args()
    rows = build(args)
    if args.tsv:
        write_tsv(rows, args.tsv)
    if args.markdown:
        write_markdown(rows, args.markdown, os.path.basename(args.tsv) if args.tsv else "431-skill-ledger.tsv")
    if args.retest:
        print(",".join(r["skill_id"] for r in rows if r["status"] == "retest"))
    else:
        c = Counter(r["status"] for r in rows)
        print(", ".join(f"{LABEL[k]} {c.get(k, 0)}" for k in ("done", "server", "retest", "open")), file=sys.stderr)


if __name__ == "__main__":
    main()
