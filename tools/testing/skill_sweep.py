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

Round 3 (preconditions, tools/skill_cases/cases.json, docs/4-status/43-testing/434-skill-cases.md):
  run --cases FILE [--select needed|all]   write OUT/plan.tsv from the cases
          (one plan row per case, with case_id / mob / setup / cleanup) and
          run it; the report step is case-report.
  case-report --out DIR --cases FILE       give each cast a verdict from raw.tsv
          and the MCP event record (events.jsonl): PASS, FAIL(client),
          FAIL(setup), FAIL(server); writes OUT/cases.tsv, OUT/results.tsv (for
          skill_ledger.py) and, with --markdown, a page.

Usage:
  python tools/testing/skill_sweep.py run --jobs 4,8,4057,4256,1 \
      --out assets/skill-test/skill-sweep \
      --user skilltest2 --password tester --char-id 150009
  python tools/testing/skill_sweep.py report --out DIR --markdown docs/4-status/43-testing/433-skill-sweep-results.md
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
    out = ["# 433 技能逐一實測結果\n",
           "> 由 `tools/testing/skill_sweep.py report` 產生，不要手改；用法與分類定義見 [432-skill-sweep.md](432-skill-sweep.md)。"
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
        # Another login server (ro_server, docs/4-status/43-testing/436-skill-cases-roserver.md).
        server = (["--host", args.host] if args.host else []) + (["--port", args.port] if args.port else [])
        cmd += server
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
            pcmd += server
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


# ------------------------------------------------------------------ round 3
PLAN_COLUMNS = ["job_id", "job", "skill_id", "aegis", "name", "max_level", "kind", "target", "cast_on", "inf",
                "effects", "items", "ammo", "weapons", "state", "status", "pre_skill", "pre_status", "spheres",
                "delay_ms", "cooldown_ms", "flags", "first_job_id", "first_job", "case_id", "mob", "setup", "cleanup"]


def load_cases(path):
    import json
    with open(path, encoding="utf-8") as f:
        return json.load(f)["cases"]


def previous_verdicts(out):
    """{case_id: verdict} from OUT/cases.tsv (the last case-report)."""
    path = os.path.join(out, "cases.tsv")
    return {r["case_id"]: r["verdict"] for r in read_tsv(path)} if os.path.exists(path) else {}


def select_cases(cases, select="needed", jobs="", skills="", previous=None, map_kind=""):
    """The cases to cast: round3 == needed (default), every runnable active one
    (all), or round 4's "nonpass": the cases whose last verdict (previous,
    from OUT/cases.tsv) is not PASS, without the ones already traced to a
    client cause (case client_bug), on the map kind asked for ("" a normal
    field; "pvp" / "gvg" the skill_nocast_db ones, run with --spot there).
    Round 5's "retry" is "nonpass" with the client_bug cases too (a new
    client build)."""
    wanted = set(jobs.split(",")) - {""} if jobs else None
    only = set(skills.split(",")) - {""} if skills else None
    out = []
    for c in cases:
        if select in ("nonpass", "retry"):
            before = (previous or {}).get(c["case_id"])
            if before is None and c["round3"] == "needed":
                before = "untested"  # a case round 4 added (another cast_on)
            if before in (None, "PASS") or (select == "nonpass" and c.get("client_bug")):
                continue
            if c.get("map", "") != map_kind:
                continue
        if wanted and str(c["job_id"]) not in wanted:
            continue
        if only and str(c["skill_id"]) not in only:
            continue
        if c["kind"] == "passive" or not c["runnable"]:
            continue
        if select == "needed" and c["round3"] != "needed":
            continue
        out.append(c)
    return out


def write_case_plan(cases, chosen, path):
    """OUT/plan.tsv for ro_client --skill-sweep: the chosen cases, plus the
    IsQuest rows of the same jobs (begin_job's @questskill list; not cast
    unless chosen)."""
    chosen_ids = {c["case_id"] for c in chosen}
    jobs = {c["job_id"] for c in chosen}
    rows = []
    # Window skills first in their job: the sweep closes a skill's window at
    # the next row of the same job ("cancelled a skill menu", the verdict's
    # evidence), not when the job ends.
    cases = sorted(cases, key=lambda c: c["expect"].get("extra") != "menu")
    for c in cases:
        quest = c["job_id"] in jobs and "IsQuest" in c["plan"].get("flags", "")
        if c["case_id"] not in chosen_ids and not quest:
            continue
        p = c["plan"]
        row = {"job_id": c["job_id"], "job": c["job"], "skill_id": c["skill_id"], "aegis": c["aegis"], "name": c["name"],
               **{k: p.get(k, "") for k in PLAN_COLUMNS if k in p},
               "first_job_id": c["job_id"], "first_job": c["job"], "case_id": c["case_id"],
               "mob": (c.get("mob") or {}).get("id", "") or "",
               "setup": "|".join(c["setup"]["commands"]), "cleanup": "|".join(c["setup"]["cleanup"])}
        if c["case_id"] not in chosen_ids:
            row["case_id"] = ""  # a quest row along for @questskill
        # Chance-based skills: the same row again (the sweep casts every plan
        # row of the job; case_report keeps a PASS among them).
        rows += [row] * (1 + (c.get("retries", 0) if c["case_id"] in chosen_ids else 0))
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(PLAN_COLUMNS) + "\n")
        for r in rows:
            f.write("\t".join(str(r.get(c, "")).replace("\t", " ") for c in PLAN_COLUMNS) + "\n")
    return len(rows)


def read_events(out):
    """events.jsonl (the MCP event record the sweep writes) cut at each sweep_row:
    {(job, skill, cast_on): [[events since the previous row], ...]}, one list
    per time the row was written, oldest first (a case with retries writes
    its row more than once; case_report lines them up with raw.tsv)."""
    import json
    by_row = {}
    import glob
    # The runners' own records first (skill_sweep_parallel.py), then OUT's: oldest first, the last run wins.
    for path in sorted(glob.glob(os.path.join(out, "runners", "*", "events.jsonl"))) + [os.path.join(out, "events.jsonl")]:
        if not os.path.exists(path):
            continue
        chunk = []
        # The hero's spot (--sweep-spot in the client log next to it): where
        # the hero stood when a ground cell was sent.
        spot = None
        # A skill window or list was open after the row: the next row's prep
        # closed it ("cancelled a skill menu", client_skill_sweep.cpp
        # Frame::close_menu) before the next cast went out.
        menus = set()
        log = os.path.join(os.path.dirname(path), "client.log")
        if os.path.exists(log):
            with open(log, encoding="utf-8", errors="replace") as f:
                last = None
                for line in f:
                    m = re.search(r"--sweep-spot \S+?,(\d+),(\d+)", line)
                    if m:
                        spot = [int(m.group(1)), int(m.group(2))]
                    m = re.match(r"skill-sweep: .+? (\d+) \S+ \((\w*)\) -> ", line)
                    if m:
                        last = (m.group(1), m.group(2))
                    elif line.startswith("skill-sweep: cast ") or line.startswith("skill-sweep: job "):
                        last = None
                    elif "cancelled a skill menu" in line and last:
                        menus.add(last)
        with open(path, encoding="utf-8", errors="replace") as f:
            for line in f:
                try:
                    e = json.loads(line)
                except ValueError:
                    continue
                if e.get("type") == "sweep_start":
                    chunk = []
                elif e.get("type") == "sweep_row":
                    d = e.get("data", {})
                    if spot:
                        chunk.append({"type": "_spot", "data": {"cell": spot}})
                    if (str(d.get("skill_id")), d.get("cast_on", "")) in menus:
                        chunk.append({"type": "_menu", "data": {}})
                    by_row.setdefault((d.get("job_id"), d.get("skill_id"), d.get("cast_on", "")), []).append(chunk)
                    chunk = []
                elif e.get("type") not in ("sound", "input"):
                    chunk.append(e)
    return by_row


SETUP_CHAT = ("請先裝備", "重量超過", "需要", "沒有裝備", "不足")


def case_verdict(case, raw, events, causes):
    """case_verdict_raw, with a case whose result a rathena rule decides
    (case server_rule, e.g. SP_SOULREVOLVE sends nothing on success) as
    FAIL(server) when it does not pass."""
    verdict, reason = case_verdict_raw(case, raw, events, causes)
    if case.get("server_rule") and verdict.startswith("FAIL"):
        return "FAIL(server)", "伺服器規則：" + case["server_rule"]
    return verdict, reason


# Files the effect tables name that twRO does not ship: skipped, not failures
# (project rule: what twRO lacks is not a client fault).
#   sto_glow_01.tga: the last texture of AG_STORM_CANNON's
#   stormcannon_cast_bottom.str (read from stormcannon_bottom/, client batch 12).
#   `ro_grf_tool list` of assets/twro/data.grf, data0.grf and event.grf,
#   searched for "sto_glow" ignoring case: 0 hits in each (2026-12-12).
TWRO_MISSING_ASSETS = frozenset({
    "data/texture/effect/stormcannon/stormcannon_bottom/sto_glow_01.tga",
    "data/texture/effect/stormcannon/stormcannon_cast_bottom/sto_glow_01.tga",
})

# Effect IDs no reference describes (same rule): the official client draws
# them in code, twRO's data has no table row for them, and none of the 9
# upstream clients has a row, a function or a duration (2026-12-14,
# docs/4-status/43-testing/436-skill-cases-roserver.md 2.1):
#   915 EF_SPR_PLANT9 (GN_CRAZYWEED), 919 EF_HELLSPLANT (GN_HELLS_PLANT):
#     roBrowserLegacy EffectTable.js:15849, 15853 empty; rustnarok effects.txt
#     only maps skills to them (722-723, unit 234 919 at 5400).
#   1081 EF_ESCAPE (SC_ESCAPE): rustnarok effects.txt:5044 "used 5010 caster
#     1081" and actor.rs's after-image that plays 793 EF_HALLUTIME at tick
#     110; 793 has only "length 793 100" (5661), no drawing, and
#     EffectTable.js:14485 is empty. open-midgard's tables stop below 793.
# Not 617 EF_BUNSINJYUTSU: open-midgard RagEffect.cpp ProcessMakeBlur2 has it.
TWRO_MISSING_EFFECTS = frozenset({"915", "919", "1081", "793"})


def case_verdict_raw(case, raw, events, causes):
    """(verdict, reason) for one cast. Verdicts:
      PASS          the server took it and the client showed what the case expects
      FAIL(client)  the server took it (or the client never sent it) and the
                    client did not show it: no effect, effect not drawn, file missing
      FAIL(setup)   the server refused for a reason the setup should have met
                    (weapon, ammo, item, state, target, weight...) or the tool
                    could not set it up
      FAIL(server)  refused or silent although the case's setup is complete:
                    a rule the case does not model; read the code refs"""
    if raw is None:
        return "", "未測"
    note = raw.get("note", "")
    if note == "passive":
        return "PASS", "被動"
    if not case.get("runnable", True):
        # Round 4 found the case cannot be set up with this tool (why_not).
        return "FAIL(setup)", "這個工具無法設定：" + case.get("why_not", "")
    if note.startswith("skip:") or note.startswith("gear:"):
        return "FAIL(setup)", SKIP_ZH.get(note[5:], note)
    sent = [e for e in events if e["type"] == "skill_use" and e["data"].get("skill") == int(case["skill_id"])]
    if sent and not any(e["data"].get("sent") for e in sent):
        return "FAIL(client)", "client 沒送出：" + ",".join(e["data"].get("reason", "") for e in sent)
    if case["expect"].get("extra") == "result" and any(
            e["type"] == "skill_result" and e["data"].get("skill") == int(case["skill_id"]) for e in events) \
            and "failed (cause" not in raw.get("lines", ""):
        # WL_SUMMON* / SC_FEINTBOMB: rathena answers success with ZC_USE_SKILL
        # result 0 (skills/mage/summonfireball.cpp:51, thief/feintbomb.cpp:36).
        return "PASS", "伺服器回了 ZC_USE_SKILL（這個技能成功時 result 本來就是 0）"
    plan_effects = case["plan"].get("effects", "")
    damage_only = set(case["expect"].get("damage_only_effects", []))
    answer_lines = [l.strip() for l in raw.get("lines", "").split(" | ")]
    if damage_only and any(l.startswith("used ") for l in answer_lines) and not any(" hit for " in l for l in answer_lines):
        # Client batch 12: damageEffectIdOnCaster / damageEffectIdOnTarget play
        # only as a damage packet comes (roBrowserLegacy EffectManager.js
        # spamSkillDamage, line 1246; rustnarok effects.txt line 22 "caster").
        # A cast the server answered with ZC_USE_SKILL alone (MG_SIGHT:
        # rathena skills/mage/sight.cpp clif_skill_nodamage) never shows them.
        plan_effects = ";".join(e for e in plan_effects.split(";") if e and e not in damage_only)
    cls, reason = classify(raw, causes, plan_effects)
    lines = raw.get("lines", "")
    m = re.search(r"failed \(cause (\d+)\)", lines)
    enum = causes.get(int(m.group(1)), "") if m else ""
    if cls == "rejected" and "無法在此處使用" in lines + raw.get("chat", ""):
        # rathena db/re/skill_nocast_db.txt flag 1: not on a normal map (PvP/GvG only).
        return "FAIL(server)", "地圖不允許：rathena skill_nocast_db.txt 旗標 1，一般地圖不能用"
    if cls == "rejected":
        if enum in case["expect"]["setup_fail_causes"] or any(k in reason for k in SETUP_CHAT):
            return "FAIL(setup)", reason
        if not case.get("code_modeled", True):
            return "FAIL(setup)", reason + "；rathena 程式碼另有條件，這個案例沒有建模（見 code_refs）"
        return "FAIL(server)", reason
    if cls == "noresponse" and case["cast_on"] in ("ground", "trap"):
        # rathena drops a ground cast out of range without a word
        # (unit.cpp unit_skilluse_pos2: battle_check_range); the official
        # client and roBrowserLegacy (Skill.js onUseSkillToPos) walk into
        # range first and send it on arrival.
        cells = [e["data"]["cell"] for e in sent if e["data"].get("cell")]
        spot = next((e["data"]["cell"] for e in events if e["type"] == "_spot"), None)
        rng = case["plan"].get("range")
        if cells and spot and rng not in (None, "") and int(rng) > 0 and max(abs(cells[-1][0] - spot[0]), abs(cells[-1][1] - spot[1])) > int(rng) + 1:
            return "FAIL(client)", (f"地面格 {tuple(cells[-1])} 在射程 {rng} 外（角色約在 {tuple(spot)}），"
                                    "client 沒有先走進射程就送出，伺服器直接丟掉")
    if cls == "noresponse":
        if not case.get("code_modeled", True):
            return "FAIL(setup)", "伺服器沒回應；rathena 程式碼另有條件沒有建模（多數條件不符時直接 return，不送封包）"
        return "FAIL(server)", "伺服器沒回應（client 有送出）"
    # The server took it: what did the client show?
    extra = case["expect"].get("extra")
    if extra == "menu" and any(e["type"] == "_menu" for e in events):
        return "PASS", "視窗或清單出現了（下一列施放前 sweep 關掉了它）"
    if extra in ("menu", "ok") and "used " in lines:
        # Round 4: the skill's only answer is a window, a summon, spheres or
        # a move; ZC_USE_SKILL success is the server's word that it happened.
        # A window is closed only at the next row of the same job, so the
        # last row of a job has no "cancelled" line: the screenshot shows it.
        if extra == "menu":
            return "PASS", "伺服器回成功（ZC_USE_SKILL）；這列後面沒有同職業的列，視窗要看截圖"
        return "PASS", "伺服器回成功（ZC_USE_SKILL）；這個技能只有視窗、召喚物、氣球或位移，沒有 SkillEffect.js 特效"
    if case.get("shot_checked") and raw.get("shot") and (extra == "menu" or "used " in raw.get("lines", "")):
        # The last row of its job: nothing closed the window, a person looked
        # at the screenshot (case shot_checked).
        return "PASS", "截圖確認：" + case["shot_checked"]
    if extra == "menu" and not any(e["type"] == "_menu" for e in events):
        return "FAIL(client)", "伺服器接受了，但沒看到視窗或清單（下一列前沒有可關的選單）"
    own = set(filter(None, case["plan"].get("effects", "").split(";")))
    fx = [e["data"] for e in events if e["type"] == "effect"]
    bad = [f"{d.get('id')}:{d.get('status')}" for d in fx
           if str(d.get("id")) in own and d.get("status") not in ("scheduled", "track_only", "sound_only", "procedural")
           and not (str(d.get("id")) in TWRO_MISSING_EFFECTS and d.get("status") == "no_row")]
    missing = sorted({e["data"].get("path", "") for e in events if e["type"] == "asset_missing"}
                     - TWRO_MISSING_ASSETS)
    if missing:
        return "FAIL(client)", "讀不到檔案：" + ", ".join(missing[:4])
    if bad:
        return "FAIL(client)", "效果沒畫出：" + ", ".join(bad[:6])
    undefined = sorted({str(d.get("id")) for d in fx if str(d.get("id")) in own and str(d.get("id")) in TWRO_MISSING_EFFECTS
                        and d.get("status") == "no_row"}, key=int)
    if cls == "effect":
        if undefined:
            return "PASS", "；".join(filter(None, [reason, "效果 " + "、".join(undefined) + " 沒有任何參考定義（twRO 沒有，不算 client 缺口）"]))
        return "PASS", reason
    # noeffect: accepted, a number or status, but not this skill's effect IDs.
    if not own and (raw.get("popups") or raw.get("self_status") or raw.get("target_status") or raw.get("units")):
        return "PASS", "SkillEffect.js 沒列這個技能；有數字／狀態／技能單位"
    return "FAIL(client)", reason or "伺服器接受，但沒有任何效果、數字或狀態"


VERDICT_CLASS = {"PASS": "effect", "FAIL(client)": "noeffect", "FAIL(setup)": "untestable", "FAIL(server)": "rejected"}


def case_report(args):
    cases = {c["case_id"]: c for c in load_cases(args.cases)}
    raw_rows = read_tsv(os.path.join(args.out, "raw.tsv"))
    causes = fail_causes(args.rathena)
    events = read_events(args.out)
    cast_times = read_cast_times(args.out)
    out = []
    # The rows of one key in raw.tsv are the last len(rows) writes of it in
    # the events (retries; older runs come before).
    from collections import Counter
    per_key = Counter((r["job_id"], r["skill_id"], r.get("cast_on", "")) for r in raw_rows)
    seen_key = Counter()
    for raw in raw_rows:
        cid = raw.get("case_id") or f"{raw['job_id']}-{raw['skill_id']}-{raw.get('cast_on') or 'passive'}"
        ekey = (raw["job_id"], raw["skill_id"], raw.get("cast_on", ""))
        chunks = events.get(ekey, [])
        at = len(chunks) - per_key[ekey] + seen_key[ekey]
        seen_key[ekey] += 1
        row_events = chunks[at] if 0 <= at < len(chunks) else (chunks[-1] if chunks else [])
        case = cases.get(cid)
        if case is None:
            continue
        key = raw_key(raw)
        verdict, reason = case_verdict(case, raw, row_events, causes)
        if case.get("retries"):
            reason += f"（第 {seen_key[ekey]} 次）"
        out.append({"case_id": cid, "job_id": raw["job_id"], "job": raw["job"], "skill_id": raw["skill_id"],
                    "aegis": raw["aegis"], "name": raw["name"], "cast_on": raw.get("cast_on", ""), "verdict": verdict,
                    "reason": reason, "mob": (case.get("mob") or {}).get("id", ""), "lines": raw.get("lines", ""),
                    "chat": raw.get("chat", ""), "effects": raw.get("effects", ""), "plan_effects": case["plan"]["effects"],
                    "popups": raw.get("popups", ""), "hpsp": raw.get("hpsp", ""), "shot": raw.get("shot", ""),
                    "crop": raw.get("crop", ""), "cast_at": cast_times.get(key, "")})
    latest = {}
    for r in out:
        # A redo appends: the last row wins, but a PASS among a case's
        # retries (a chance-based skill) stays.
        if (cases[r["case_id"]].get("retries") and latest.get(r["case_id"], {}).get("verdict") == "PASS"
                and r["verdict"] != "PASS"):
            continue
        latest[r["case_id"]] = r
    rows = list(latest.values())
    cols = list(rows[0].keys()) if rows else []
    with open(os.path.join(args.out, "cases.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(cols) + "\n")
        for r in rows:
            f.write("\t".join(str(r[c]).replace("\t", " ") for c in cols) + "\n")
    # results.tsv in the shape skill_ledger.py reads (class, reason, cast_at per skill).
    res_cols = ["job_id", "job", "skill_id", "aegis", "name", "target", "cast_on", "class", "result", "reason", "shot",
                "tested_at", "cast_at", "verdict"]
    with open(os.path.join(args.out, "results.tsv"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\t".join(res_cols) + "\n")
        for r in rows:
            c = VERDICT_CLASS.get(r["verdict"], "")
            vals = {**r, "target": cases[r["case_id"]]["target_type"], "class": c, "result": r["verdict"], "tested_at": ""}
            f.write("\t".join(str(vals.get(k, "")).replace("\t", " ") for k in res_cols) + "\n")
    from collections import Counter
    count = Counter(r["verdict"] for r in rows)
    print(f"{len(rows)} cases -> {os.path.join(args.out, 'cases.tsv')}: " +
          ", ".join(f"{k} {v}" for k, v in sorted(count.items())), file=sys.stderr)
    if args.markdown:
        meaning = {"PASS": "伺服器接受，畫面也有這個技能該有的效果、數字或狀態",
                   "FAIL(client)": "伺服器接受了，但 client 沒畫出來，或根本沒送出。分組結果見 [434-skill-cases.md §6～§8](434-skill-cases.md)",
                   "FAIL(setup)": "前置條件沒備齊、rathena 程式碼還有案例沒照顧到的條件，或這版工具設定不出來（原因欄寫「這個工具無法設定」）",
                   "FAIL(server)": "條件看起來都齊了，伺服器還是拒絕，或是已查明的伺服器規則（原因欄寫「伺服器規則」）"}
        lines = ["# 435 技能前置條件實測（第三到五輪）結果\n",
                 "> 由 `tools/testing/skill_sweep.py case-report` 產生，不要手改。案例怎麼定義、結果怎麼分組，見 [434-skill-cases.md](434-skill-cases.md)。\n",
                 f"共 {len(rows)} 個案例，資料在 `assets/skill-test/round3/`（第四、五輪的重跑也併在這裡，同一案例以最後一次為準）。"
                 f"第五輪用的是 2026-12-12 04:43:30 的 `dist/ro_client.exe`。\n",
                 "| 判定 | 數量 | 意思 |", "| --- | --- | --- |"]
        for k in ("PASS", "FAIL(client)", "FAIL(setup)", "FAIL(server)"):
            lines.append(f"| {k} | {count.get(k, 0)} | {meaning[k]} |")
        lines += ["", "## 逐案例", "",
                  "| 案例 | 技能 | 名稱 | 對象 | 判定 | 原因 | 播的效果 | 截圖 |", "| --- | --- | --- | --- | --- | --- | --- | --- |"]
        for r in sorted(rows, key=lambda r: (int(r["job_id"]), r["verdict"], int(r["skill_id"]))):
            lines.append(f"| {r['case_id']} | {r['aegis']} | {r['name']} | {r['cast_on']} | {r['verdict']} | "
                         f"{r['reason'].replace('|', '／')[:120]} | {r['effects']} | {os.path.basename(r['shot'])} |")
        with open(args.markdown, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines) + "\n")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="command", required=True)
    for name in ("run", "report", "case-report"):
        p = sub.add_parser(name)
        p.add_argument("--cases", default="", help="round 3: tools/skill_cases/cases.json")
        if name == "run":
            p.add_argument("--select", default="needed", choices=("needed", "all", "nonpass", "retry"),
                           help="with --cases: the cases round 3 needs (default) or every runnable active one")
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
            p.add_argument("--host", default="", help="login server host (ro_client --host; default its own)")
            p.add_argument("--port", default="", help="login server port (ro_client --port), e.g. ro_server's")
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
    if args.command == "case-report":
        case_report(args)
    elif args.command == "run":
        if args.cases:
            # Round 3: the plan is written from the cases, into the results folder.
            os.makedirs(args.out, exist_ok=True)
            cases = load_cases(args.cases)
            chosen = select_cases(cases, args.select, args.jobs, args.skills, previous_verdicts(args.out))
            args.plan = os.path.join(args.out, "plan.tsv")
            n = write_case_plan(cases, chosen, args.plan)
            print(f"{len(chosen)} cases ({n} plan rows) -> {args.plan}", file=sys.stderr)
            # Cast only the chosen skills: the quest rows are in the plan for
            # begin_job's @questskill alone (ro_client --sweep-skills).
            args.skills = ",".join(sorted({str(c["skill_id"]) for c in chosen}, key=int))
            args.markdown = ""
        run(args)
        if args.cases:
            case_report(args)
    else:
        report(args)


if __name__ == "__main__":
    main()
