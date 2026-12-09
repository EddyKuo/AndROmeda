#!/usr/bin/env python3
"""Run ro_client --skill-sweep and sort its results.

  run     start ro_client --online --skill-sweep for the chosen jobs; when the
          client stops early (crash, lost connection) start it again, so the
          sweep picks up where it stopped (raw.tsv already has those rows).
          Writes the report at the end.
  report  classify OUT/raw.tsv into OUT/results.tsv (one row per job and
          skill-tree slot; a skill listed by several jobs points at the job
          that tested it) and, with --markdown, a results page.

The plan is the TSV of tools/testing/skill_sweep_list.py. Result classes:
  effect      成功有效果: the server took it and effect IDs played
  noeffect    成功但無效果: the server took it (cast / used / hit line, number,
              status icon) but no effect ID played
  rejected    伺服器拒絕: ZC_ACK_TOUCHSKILL (cause from rathena clif.hpp
              useskill_fail_cause) or ZC_USE_SKILL with result 0
  passive     被動: not cast
  untestable  無法測: the sweep could not set it up (no target, not learned,
              job change refused)
  noresponse  無法測（沒有回應）: no line, effect, number or status at all

Usage:
  python tools/testing/skill_sweep.py run --jobs 4,8,4057,4256,1 \
      --out assets/skill-test/skill-sweep \
      --user skilltest2 --password tester --char-id 150009
  python tools/testing/skill_sweep.py report --out DIR --markdown docs/development/ro-client-features/skill-sweep-results.md
"""
import argparse
import csv
import os
import re
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))  # tools/testing/ -> repo root

CLASS_ZH = {
    "effect": "成功有效果",
    "noeffect": "成功但無效果",
    "rejected": "伺服器拒絕",
    "passive": "被動",
    "untestable": "無法測",
    "noresponse": "無法測（沒有回應）",
}
SKIP_ZH = {
    "not-learned": "@allskill 後伺服器的技能清單沒有這個技能",
    "no-target": "身邊叫不出目標魔物",
    "jobchange": "@jobchange 沒有成功（職業沒變）",
}
# Short Traditional Chinese for the causes seen most (rathena/src/map/clif.hpp
# enum useskill_fail_cause); the others keep the enum name.
CAUSE_ZH = {
    "USESKILL_FAIL_LEVEL": "條件不符",
    "USESKILL_FAIL_SP_INSUFFICIENT": "SP 不足",
    "USESKILL_FAIL_HP_INSUFFICIENT": "HP 不足",
    "USESKILL_FAIL_STUFF_INSUFFICIENT": "缺少道具",
    "USESKILL_FAIL_SKILLINTERVAL": "冷卻中",
    "USESKILL_FAIL_THIS_WEAPON": "武器不符",
    "USESKILL_FAIL_REDJAMSTONE": "缺紅色魔力礦石",
    "USESKILL_FAIL_BLUEJAMSTONE": "缺藍色魔力礦石",
    "USESKILL_FAIL": "失敗",
    "USESKILL_FAIL_TOTARGET": "目標不符",
    "USESKILL_FAIL_HOLYWATER": "缺聖水",
    "USESKILL_FAIL_NEED_OTHER_SKILL": "需要先用其他技能",
    "USESKILL_FAIL_NEED_HELPER": "需要同伴",
    "USESKILL_FAIL_SUMMON": "召喚物已滿",
    "USESKILL_FAIL_CONDITION": "條件不符（狀態）",
    "USESKILL_FAIL_POS": "位置不符",
    "USESKILL_FAIL_MADOGEAR": "需要魔導機甲",
    "USESKILL_FAIL_NEED_ITEM": "缺少道具",
    "USESKILL_FAIL_NEED_EQUIPMENT": "缺少裝備",
    "USESKILL_FAIL_COMBOSKILL": "需要連招前置",
    "USESKILL_FAIL_SPIRITS": "氣彈不足",
    "USESKILL_FAIL_NEED_EQUIPPED_WEAPON_CLASS": "武器種類不符",
    "USESKILL_FAIL_THERE_ARE_NPC_AROUND": "附近有 NPC",
    "USESKILL_FAIL_NEED_PARTY": "需要隊伍",
    "USESKILL_FAIL_NEED_WEAPON": "需要武器",
    "USESKILL_FAIL_MAP": "這張地圖不能用",
    "USESKILL_FAIL_AP_INSUFFICIENT": "AP 不足",
}
# EFST_POSTDELAY (roBrowserLegacy src/DB/Status/StatusConst.js POSTDELAY: 46):
# the after-cast delay icon that every skill refreshes; not the skill's status.
IGNORED_STATUS = {"46"}


def read_tsv(path):
    if not os.path.exists(path):
        return []
    with open(path, encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f, delimiter="\t", quoting=csv.QUOTE_NONE))


def fail_causes(rathena):
    """useskill_fail_cause values -> enum names (rathena/src/map/clif.hpp)."""
    names = {}
    path = os.path.join(rathena, "src", "map", "clif.hpp") if rathena else ""
    if not path or not os.path.exists(path):
        return names
    text = open(path, encoding="utf-8", errors="replace").read()
    body = re.search(r"enum useskill_fail_cause[^{]*\{(.*?)\};", text, re.S)
    if not body:
        return names
    value = -1
    for line in body.group(1).splitlines():
        line = line.split("//")[0].strip().rstrip(",")
        m = re.match(r"^(USESKILL_FAIL\w*)\s*(?:=\s*(\d+))?$", line)
        if not m:
            continue
        value = int(m.group(2)) if m.group(2) is not None else value + 1
        names[value] = m.group(1)
    return names


def played_ids(text):
    """'312x2,ef_a' -> {'312', 'ef_a'} (raw.tsv effect counts)."""
    return {re.sub(r"x\d+$", "", part) for part in text.split(",") if part}


def classify(raw, causes, plan_effects=""):
    """(class, reason) for one raw.tsv row. plan_effects: the skill's
    SkillEffect.js IDs (skill_list.tsv effects, ';'-separated); an effect
    that is not one of them (a heal that ticks from an earlier ground skill)
    does not count as this skill's."""
    note = raw.get("note", "")
    if note == "passive":
        return "passive", ""
    if note.startswith("skip:"):
        what = note[5:]
        return "untestable", SKIP_ZH.get(what, what)
    if note.startswith("gear:"):
        # The skill_db Weapon/Ammo item never got worn (skill_sweep.cpp
        # equip_needs): not a result of the skill itself.
        return "untestable", "必要武器／彈藥裝不上：" + note[5:]
    name = raw.get("name", "")
    lines = [l.strip() for l in raw.get("lines", "").split(" | ") if l.strip()]
    for line in lines:
        m = re.search(r"failed \(cause (\d+)\)", line)
        if m:
            cause = int(m.group(1))
            enum = causes.get(cause, "")
            zh = CAUSE_ZH.get(enum, "")
            text = f"cause {cause}" + (f" {enum}" if enum else "") + (f"（{zh}）" if zh else "")
            return "rejected", text
        if line.endswith(" failed") and (not name or line.startswith(name)):
            return "rejected", "ZC_USE_SKILL 結果為失敗"
        if line.startswith("用這武器無法使用此技能"):
            return "rejected", "USESKILL_FAIL_THIS_WEAPON（武器不符）"
        if line.startswith("基本技能等級不足") or line.startswith("附近有 NPC"):
            return "rejected", line
    accepted = any(l.startswith("casting ") or l.startswith("used ") or " hit for " in l for l in lines)
    # The chat box (skill_sweep.cpp Observed::chat): "!" marks the error
    # colour, the system messages a player reads at the bottom left
    # ("請先裝備箭矢" and the like).
    chat_errors = [c[1:] for c in (raw.get("chat") or "").split(" | ") if c.startswith("!")]
    finished = any(l.startswith("used ") or " hit for " in l for l in lines)
    if chat_errors and not finished:
        return "rejected", "系統訊息：" + "、".join(dict.fromkeys(chat_errors))
    # ZC_NOTIFY_MAPINFO (skill.cpp skill_isNotOk -> clif_skill_teleportmessage
    # NOTIFY_MAPINFO_CANT_USE_SKILL) is not in the error colour: the map does
    # not allow the skill (the WM_ songs need a PvP map: mapdata_flag_vs).
    chat = [c.lstrip("!") for c in (raw.get("chat") or "").split(" | ")]
    if not finished and any("無法在此處使用" in c for c in chat):
        return "rejected", "系統訊息：該技能無法在此處使用（地圖不允許）"
    effects = raw.get("effects", "") or raw.get("units", "")
    numbers = raw.get("popups", "")
    statuses = [s for s in (raw.get("self_status", "") + "," + raw.get("target_status", "")).split(",")
                if s and s not in IGNORED_STATUS]
    own = set(filter(None, plan_effects.split(";")))
    played = played_ids(raw.get("effects", ""))
    # fx-rest: a SkillEffect.js ID the client played while the skill was still
    # being cast (beginCastEffectId, castAuraEffectId, or a self skill whose
    # packet comes before the cast window closes) counts as the skill's.
    played |= played_ids(raw.get("cast_effects", "")) & own
    note_chat = ("系統訊息：" + "、".join(dict.fromkeys(chat_errors))) if chat_errors else ""
    if raw.get("units", ""):
        return "effect", note_chat
    if played and (not own or played & own):
        reason = "" if own else "SkillEffect.js 沒列這個技能；播的效果見「播放的效果 ID」"
        return "effect", "；".join(filter(None, [reason, note_chat]))
    if accepted or numbers or statuses or played:
        detail = []
        if own and not (played & own):
            detail.append("沒播 SkillEffect.js 列的 " + ", ".join(sorted(own)))
        elif not own:
            detail.append("SkillEffect.js 沒列這個技能")
        if numbers:
            detail.append("有數字")
        if statuses:
            detail.append("有狀態變化")
        if raw.get("cast_effects", ""):
            detail.append("只有詠唱時的效果")
        if note_chat:
            detail.append(note_chat)
        return "noeffect", "、".join(detail)
    return "noresponse", ""


CAST_ON_FROM_TARGET = {"Attack": "enemy", "Support": "ally", "Self": "self", "Ground": "ground", "Trap": "trap"}
CAST_ON_ZH = {"enemy": "敵人", "self": "自己", "ally": "隊友", "ground": "地面", "trap": "陷阱", "": "—"}


def casts_of(row):
    """The casts of a plan row, as ro_client skill_sweep_plan.cpp casts_of:
    "both" is an enemy cast and an ally cast; a passive row has one "" cast."""
    if row.get("kind") == "passive":
        return [""]
    on = row.get("cast_on") or CAST_ON_FROM_TARGET.get(row.get("target", ""), "")
    return ["enemy", "ally"] if on == "both" else [on]


def raw_key(raw):
    """(job, skill, cast_on) of a raw.tsv row; "*" for rows from before the cast_on column."""
    return raw["job_id"], raw["skill_id"], raw.get("cast_on") if raw.get("cast_on") is not None else "*"


def lookup(tested, job, skill, on):
    return tested.get((job, skill, on)) or tested.get((job, skill, "*"))


CAST_TIMES = "cast_times.tsv"


def read_cast_times(out):
    """OUT/cast_times.tsv: when each raw.tsv row (job, skill, on) was cast; skill_ledger.py compares it with fixes."""
    times = {}
    for r in read_tsv(os.path.join(out, CAST_TIMES)):
        times[(r["job_id"], r["skill_id"], r["on"])] = r["cast_at"]
    return times


def stamp_cast_times(out, before, when):
    """Give every raw.tsv row that was not there before the run (or was taken out by --redo) the run's time."""
    times = read_cast_times(out)
    for raw in read_tsv(os.path.join(out, "raw.tsv")):
        key = raw_key(raw)
        if key not in before or key not in times:
            times[key] = when
    with open(os.path.join(out, CAST_TIMES), "w", encoding="utf-8", newline="\n") as f:
        f.write("job_id\tskill_id\ton\tcast_at\n")
        for (job, skill, on), at in sorted(times.items()):
            f.write(f"{job}\t{skill}\t{on}\t{at}\n")


def report(args):
    plan = read_tsv(args.plan)
    raw_rows = read_tsv(os.path.join(args.out, "raw.tsv"))
    causes = fail_causes(args.rathena)
    tested = {}
    for raw in raw_rows:
        key = raw_key(raw)
        if raw.get("note") == "passive":
            key = (key[0], key[1], "")
        tested[key] = raw  # the last row wins (a redo appends)
    wanted = set(args.jobs.split(",")) if args.jobs else None
    cast_times = read_cast_times(args.out)
    results = []
    for row, on in ((row, on) for row in plan for on in casts_of(row)):
        if wanted and row["job_id"] not in wanted:
            continue
        own = row["first_job_id"] == row["job_id"]
        raw = lookup(tested, row["first_job_id"], row["skill_id"], on)
        out = {
            "job_id": row["job_id"], "job": row["job"], "skill_id": row["skill_id"], "aegis": row["aegis"],
            "name": row["name"], "target": row["target"], "cast_on": on, "plan_effects": row["effects"],
            "tested_at": "" if own else f"{row['first_job']}（{row['first_job_id']}）",
        }
        if raw is None:
            out.update({"class": "", "result": "未測", "reason": "", "effects": "", "popups": "", "self_status": "",
                        "target_status": "", "lines": "", "chat": "", "shot": "", "crop": "", "target_unit": ""})
        else:
            key, reason = classify(raw, causes, row["effects"])
            out.update({"class": key, "result": CLASS_ZH[key], "reason": reason, "effects": raw.get("effects", ""),
                        "popups": raw.get("popups", ""), "self_status": raw.get("self_status", ""),
                        "target_status": raw.get("target_status", ""), "lines": raw.get("lines", ""),
                        "chat": raw.get("chat") or "", "shot": raw.get("shot", ""), "crop": raw.get("crop") or "",
                        "target_unit": raw.get("target_unit") or ""})
        out["cast_at"] = cast_times.get(raw_key(raw), "") if raw is not None else ""
        results.append(out)
    columns = ["job_id", "job", "skill_id", "aegis", "name", "target", "cast_on", "class", "result", "reason",
               "plan_effects", "effects", "popups", "self_status", "target_status", "lines", "chat", "shot", "crop",
               "target_unit", "tested_at", "cast_at"]
    path = os.path.join(args.out, "results.tsv")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(columns) + "\n")
        for r in results:
            f.write("\t".join(str(r[c]).replace("\t", " ") for c in columns) + "\n")
    # Totals per job, own rows only (each skill counted once).
    jobs = []
    for r in results:
        if r["job_id"] not in [j[0] for j in jobs]:
            jobs.append((r["job_id"], r["job"]))
    totals = {}
    for r in results:
        if r["tested_at"]:
            continue
        totals.setdefault(r["job_id"], {}).setdefault(r["class"] or "untested", 0)
        totals[r["job_id"]][r["class"] or "untested"] += 1
    keys = ["effect", "noeffect", "rejected", "passive", "untestable", "noresponse", "untested"]
    print(f"{len(results)} rows -> {path}", file=sys.stderr)
    for job_id, job in jobs:
        t = totals.get(job_id, {})
        print(f"  {job} ({job_id}): " + ", ".join(f"{k} {t[k]}" for k in keys if t.get(k)), file=sys.stderr)
    if args.markdown:
        write_markdown(args.markdown, results, jobs, totals, keys, args)


def shots_dir(out):
    """The run's shots folder, from the repo root when it is under assets/."""
    norm = os.path.abspath(out).replace("\\", "/")
    at = norm.find("/assets/")
    return (norm[at + 1:] if at >= 0 else norm) + "/shots/"


def write_markdown(path, results, jobs, totals, keys, args):
    zh = dict(CLASS_ZH, untested="未測")
    out = ["# 技能逐一實測結果\n",
           "> 由 `tools/testing/skill_sweep.py report` 產生，不要手改；用法與分類定義見 [skill-sweep.md](skill-sweep.md)。"
           f"截圖在 `{shots_dir(args.out)}`（Git 忽略，不在 repo 裡）。\n",
           "## 統計（每個技能只算在首次出現的職業）\n",
           "| 職業 | " + " | ".join(zh[k] for k in keys) + " |",
           "|---|" + "---|" * len(keys)]
    for job_id, job in jobs:
        t = totals.get(job_id, {})
        out.append(f"| {job}（{job_id}） | " + " | ".join(str(t.get(k, 0)) for k in keys) + " |")
    out.append("")
    for job_id, job in jobs:
        out.append(f"## {job}（{job_id}）\n")
        out.append("| 技能 ID | aegis | 名稱 | 對象 | 結果 | 原因／細節 | 播放的效果 ID | 數字 | 截圖 |")
        out.append("|---|---|---|---|---|---|---|---|---|")
        for r in results:
            if r["job_id"] != job_id:
                continue
            result = r["result"] if not r["tested_at"] else f"{r['result']}（見 {r['tested_at']}）"
            shot = os.path.basename(r["shot"]) if r["shot"] else ""
            name = r["name"].replace("|", "\\|")
            effects = r["effects"].replace(",", ", ")
            popups = r["popups"].replace(",", ", ")
            if len(popups) > 60:
                popups = popups[:57] + "…"
            on = CAST_ON_ZH.get(r["cast_on"], r["cast_on"])
            out.append(f"| {r['skill_id']} | {r['aegis']} | {name} | {on} | {result} | {r['reason']} | "
                       f"{effects} | {popups} | {shot} |")
        out.append("")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out))
    print(f"markdown -> {path}", file=sys.stderr)


def pending(plan, out, jobs, skills=""):
    done = {raw_key(r) for r in read_tsv(os.path.join(out, "raw.tsv"))}
    wanted = set(jobs.split(",")) if jobs else None
    only = set(skills.split(",")) - {""} if skills else None
    return [(r, on) for r in plan for on in casts_of(r)
            if r["first_job_id"] == r["job_id"] and (not wanted or r["job_id"] in wanted)
            and (not only or r["skill_id"] in only)
            and (r["job_id"], r["skill_id"], on) not in done and (r["job_id"], r["skill_id"], "*") not in done
            and not (on == "" and (r["job_id"], r["skill_id"], "") in done)]


def drop_rows(args, plan):
    """--redo CLASSES / --redo-skills IDS: take those rows out of raw.tsv so the run casts them again."""
    path = os.path.join(args.out, "raw.tsv")
    rows = read_tsv(path)
    if not rows:
        return
    causes = fail_causes(args.rathena)
    effects_of = {r["skill_id"]: r["effects"] for r in plan}
    classes = set(args.redo.split(",")) if args.redo else set()
    skills = set(args.redo_skills.split(",")) if args.redo_skills else set()
    wanted = set(args.jobs.split(",")) if args.jobs else None
    keep = []
    dropped = 0
    for r in rows:
        in_jobs = not wanted or r["job_id"] in wanted
        if in_jobs and (r["skill_id"] in skills or classify(r, causes, effects_of.get(r["skill_id"], ""))[0] in classes):
            dropped += 1
            continue
        keep.append(r)
    columns = list(rows[0].keys())
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(columns) + "\n")
        for r in keep:
            f.write("\t".join(r[c] or "" for c in columns) + "\n")
    print(f"redo: {dropped} rows taken out of {path}", file=sys.stderr)


def wait_offline(args, char_id=None):
    char_id = args.char_id if char_id is None else char_id
    if not char_id:
        return
    query = f"select online from `char` where char_id={int(char_id)}"
    cmd = ["docker", "compose", "-f", args.compose, "exec", "-T", "db", "mariadb", "-uragnarok", "-pragnarok",
           "ragnarok", "-N", "-e", query]
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    for _ in range(90):
        try:
            state = subprocess.run(cmd, capture_output=True, text=True, env=env, timeout=30).stdout.strip()
        except (OSError, subprocess.TimeoutExpired):
            state = ""
        if state == "0":
            return
        time.sleep(2)
    print("warning: the character still shows online", file=sys.stderr)


def run(args):
    plan = read_tsv(args.plan)
    if not plan:
        sys.exit(f"no plan at {args.plan}: run tools/testing/skill_sweep_list.py first")
    os.makedirs(args.out, exist_ok=True)
    if args.redo or args.redo_skills:
        drop_rows(args, plan)
    before = {raw_key(r) for r in read_tsv(os.path.join(args.out, "raw.tsv"))}
    started = time.strftime("%Y-%m-%dT%H:%M:%S")
    log_path = os.path.join(args.out, "client.log")
    left = len(pending(plan, args.out, args.jobs, args.skills))
    for attempt in range(args.restarts + 1):
        if left == 0:
            break
        wait_offline(args)
        cmd = [args.client, "--online", "--user", args.user, "--password", args.password, "--no-prefs", "--mute",
               "--no-bgm", "--no-models", "--skill-sweep", os.path.abspath(args.plan), "--sweep-out", os.path.abspath(args.out)]
        if args.packet_lengths:
            cmd += ["--packet-lengths", args.packet_lengths]
        if args.jobs:
            cmd += ["--sweep-jobs", args.jobs]
        if args.skills:
            cmd += ["--sweep-skills", args.skills]
        if args.limit:
            cmd += ["--sweep-limit", str(args.limit)]
        if args.mob:
            cmd += ["--sweep-mob", str(args.mob)]
        if args.spot:
            cmd += ["--sweep-spot", args.spot]
        if args.party:
            cmd += ["--sweep-party", args.party]
        if args.mob_at:
            cmd += ["--sweep-mob-at", args.mob_at]
        partner = None
        if args.ally_user:
            # The ally: a second ro_client that idles on --ally-spot and takes
            # the hero's party invitation (ro_client --sweep-partner).
            cmd += ["--sweep-ally", args.ally_name]
            wait_offline(args, args.ally_char_id)
            pcmd = [args.client, "--online", "--user", args.ally_user, "--password", args.ally_password, "--no-prefs",
                    "--mute", "--no-bgm", "--sweep-partner", args.ally_spot]
            if args.packet_lengths:
                pcmd += ["--packet-lengths", args.packet_lengths]
            plog = open(os.path.join(args.out, "partner.log"), "a", encoding="utf-8")
            plog.write(f"\n===== {time.strftime('%Y-%m-%d %H:%M:%S')} {' '.join(pcmd)}\n")
            plog.flush()
            partner = subprocess.Popen(pcmd, stdout=plog, stderr=subprocess.STDOUT, cwd=args.cwd)
            time.sleep(8)  # logged in and on its cell before the hero invites it
        cmd += args.client_args
        print(f"run {attempt + 1}: {left} casts left", file=sys.stderr)
        try:
            with open(log_path, "a", encoding="utf-8") as log:
                log.write(f"\n===== {time.strftime('%Y-%m-%d %H:%M:%S')} {' '.join(cmd)}\n")
                log.flush()
                code = subprocess.run(cmd, stdout=log, stderr=subprocess.STDOUT, cwd=args.cwd).returncode
        finally:
            if partner:
                partner.terminate()
                try:
                    partner.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    partner.kill()
                plog.close()
        now_left = len(pending(plan, args.out, args.jobs, args.skills))
        print(f"client exit {code}, {now_left} left", file=sys.stderr)
        if args.limit or now_left == 0 or now_left == left:
            left = now_left
            break  # done, a limited run, or no progress: do not loop
        left = now_left
    stamp_cast_times(args.out, before, started)
    # The results page covers every job in OUT, not only this run's --jobs.
    report(argparse.Namespace(**{**vars(args), "jobs": ""}))


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="command", required=True)
    for name in ("run", "report"):
        p = sub.add_parser(name)
        p.add_argument("--plan", default=os.path.join(ROOT, "build", "skill_list.tsv"))
        p.add_argument("--out", default=os.path.join(ROOT, "assets", "skill-test", "skill-sweep"))
        p.add_argument("--jobs", default="", help="job IDs, e.g. 4,8,4057 (default: all)")
        p.add_argument("--rathena", default=os.path.join(ROOT, "upstream", "rathena"),
                       help="for the fail cause names (read only)")
        p.add_argument("--markdown", default="", help="write the results page here")
        if name == "run":
            p.add_argument("--client", default=os.path.join(ROOT, "build", "ro_client", "Release", "ro_client.exe"))
            p.add_argument("--cwd", default=ROOT)
            p.add_argument("--user", required=True)
            p.add_argument("--password", required=True)
            p.add_argument("--char-id", default="", help="wait until this character is offline before each start")
            p.add_argument("--compose", default=os.path.join(ROOT, "server", "docker-compose.yml"))
            p.add_argument("--packet-lengths",
                           default=os.path.join(ROOT, "protocol", "packet_lengths_20260219.txt"))
            p.add_argument("--limit", type=int, default=0, help="stop after N casts")
            p.add_argument("--mob", type=int, default=0, help="target monster ID (default 2410 DUMMY_100)")
            p.add_argument("--spot", default="", help="MAP,X,Y (default prt_fild08,170,370)")
            p.add_argument("--party", default="", help="@party NAME before the first job (party-only skills)")
            p.add_argument("--mob-at", default="", help="DX,DY: summon the target this many cells off the spot")
            p.add_argument("--ally-user", default="", help="account of the ally (a second client, --sweep-partner)")
            p.add_argument("--ally-password", default="")
            p.add_argument("--ally-name", default="", help="the ally character's name (party invitation)")
            p.add_argument("--ally-char-id", default="", help="wait until the ally is offline before each start")
            p.add_argument("--ally-spot", default="", help="MAP,X,Y where the ally stands")
            p.add_argument("--restarts", type=int, default=3)
            p.add_argument("--redo", default="", help="classes to cast again, e.g. rejected,noresponse")
            p.add_argument("--redo-skills", default="", help="skill IDs to cast again")
            p.add_argument("--skills", default="",
                           help="cast only these skill IDs; the plan's other rows still give the job's @questskill list")
            p.add_argument("client_args", nargs="*", help="more ro_client options after --")
    args = ap.parse_args()
    if args.command == "run":
        run(args)
    else:
        report(args)


if __name__ == "__main__":
    main()
