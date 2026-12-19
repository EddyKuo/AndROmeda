"""Play every effect of build/appearance_db.json offline and sort them into
drawn / not drawn / missing file / unsupported (skill-fx).

ro_client --effect-sweep plays the effects one at a time on the hero's cell
and counts the pixels each one changes against a picture taken just before it
(ro_client/src/sweep/effect_sweep.hpp). This script picks the IDs, runs the client
in batches (a crash only loses one effect), reads the trace between
"sweep start ID" and "sweep end ID", and writes one TSV row per effect.

usage:
  python -I tools/testing/effect_scan.py [--client build/ro_client/Release/ro_client.exe]
      [--db build/appearance_db.json] [--out DIR] [--map prontera --cell 156,191]
      [--only skill|all] [--ids ID,ID,...] [--batch 250] [--min-pixels 40]
      [--shots 100,300,600,1000] [--retry-cell 156,188] [--retry-shots 16,40,...] [--keep]

--only skill (default all): only the effects skill_effects refers to.
--retry-cell: effects that changed too few pixels on the hero's cell are
        played again on this cell (DIR/off_hero/), where the hero does not
        cover them, with pictures at --retry-shots (more and earlier, for
        effects that last a few frames); "" turns it off.
--keep: keep DIR/sweep.tsv and DIR/trace_*.txt from an earlier run and
        only play the IDs not in it yet (resume after a stop).
Output: DIR/effect_scan.tsv (one row per effect; darker_px: the most pixels
darker in every channel than without the effect, which an effect that only
adds light should not have) and DIR/fx_<ID>.png (the
picture with the most changed pixels, the changed area halved).
"""
import argparse
import json
import os
import re
import subprocess
import sys
from collections import Counter, defaultdict
from pathlib import Path

SKILL_KEYS = ("effectId", "effectIdOnCaster", "hitEffectId", "successEffectId", "successEffectIdOnCaster",
              "damageEffectIdOnTarget", "damageEffectIdOnCaster", "beginCastEffectId", "groundEffectId",
              "groundEffectIdByLevel", "castAuraEffectId", "hitEffectIdOnCaster", "beforeHitEffectId",
              "beforeHitEffectIdOnCaster", "releaseEffectId", "firstHitEffectId",
              "successEffectIdOnCasterByLevel", "successEffectIdOnTargetByLevel")


def effect_ids(db, only):
    table = {str(e["id"]): e["rows"] for e in db["effects"]}
    used = defaultdict(set)  # effect ID -> skill IDs
    for entry in db["skill_effects"]:
        for key in SKILL_KEYS:
            for value in entry.get(key) or []:
                used[str(value)].add(entry["id"])
    ids = list(used) if only == "skill" else list(dict.fromkeys(list(table) + list(used)))
    return table, used, ids


def run_batch(args, ids, out, batch_no, extra=(), shots="100,300,600,1000"):
    """Run the client on ids; return the trace text."""
    list_path = out / f"sweep_list_{batch_no}.txt"
    list_path.write_text("\n".join(ids) + "\n", encoding="utf-8")
    # --appearance: the client would otherwise take the first appearance_db.json
    # beside it or in its parent folders.
    cmd = [args.client, "--appearance", args.db, "--map", args.map, "--cell", args.cell, "--effect-sweep", str(list_path),
           "--effect-sweep-dir", str(out), "--effect-sweep-ms", shots, "--effect-sweep-settle-ms", "1500", "--trace", "--mute", "--no-bgm",
           "--no-prefs", "--no-hud", "--no-map-effects", *extra]
    env = dict(os.environ, MSYS_NO_PATHCONV="1")
    proc = subprocess.run(cmd, cwd=args.root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env,
                          timeout=max(600, len(ids) * 15))
    text = proc.stdout.decode("utf-8", "replace")
    (out / f"trace_{batch_no}.txt").write_text(text, encoding="utf-8")
    list_path.unlink()
    return text, proc.returncode


def parse_trace(text, segments, files):
    """segments: ID -> trace lines between its start and end; files: path -> problem."""
    current = None
    last_file = None  # the file the last "effect ID: path" line named
    for line in text.splitlines():
        m = re.match(r"^effect [^:]+: (data/\S+)", line)
        if m:
            last_file = m.group(1)
        m = re.match(r"^sweep start (.+)$", line)
        if m:
            current = m.group(1)
            segments[current] = []
            continue
        if re.match(r"^sweep end ", line):
            current = None
            continue
        # Problems with a file are printed the first time it is loaded only:
        # kept by path, so later effects using it get them too.
        m = re.match(r"^effect (data/\S+?)(\.spr)? not found$", line)
        if m:
            files[m.group(1) + (m.group(2) or "")] = "not found"
        # A texture is loaded right after the file that names it: kept under
        # that file, so an effect gets it only when it uses that file.
        m = re.match(r"^texture (\S+) not found$", line)
        if m and last_file:
            files.setdefault(last_file + " textures", {})[m.group(1)] = "not found"
        m = re.match(r"^texture (\S+): (.+)$", line)
        if m and m.group(2) != "not found" and last_file:
            files.setdefault(last_file + " textures", {})[m.group(1)] = m.group(2)
        m = re.match(r"^effect (data/\S+): (.+)$", line)
        if m:
            files[m.group(1)] = m.group(2)
        if current is not None and not line.startswith("sound "):
            segments[current].append(line)


def classify(rows, measured, lines, files, min_pixels):
    types = sorted({r.get("type", "?") for r in rows})
    if not rows:
        return "empty", "效果表裡沒有可畫的列"
    if types == ["WAV"]:
        return "sound_only", "只有音效"
    if measured is None:
        return "crash", "client 在這個效果中途結束"
    changed = measured["changed"]
    # Files this effect uses (from "effect ID: path" lines) and their problems.
    paths = []
    for line in lines:
        m = re.match(r"^effect [^:]+: (data/\S+)", line)
        if m:
            paths.append(m.group(1))
    problems = []
    for used in paths:
        for path in (used, used + ".spr"):
            if isinstance(files.get(path), str):
                problems.append(f"{path}: {files[path]}")
        for path, problem in files.get(used + " textures", {}).items():
            problems.append(f"{path}: {problem}")
    unsupported = [l for l in lines if "Unsupported" in l or "unsupported" in l]
    if changed >= min_pixels:
        drawable = [r for r in rows if r.get("type") != "WAV"]
        if drawable and all(r.get("func") == "Quake" for r in drawable):
            return "drawn", "只有鏡頭震動（Quake），整個畫面都在動"
        if problems:
            return "drawn_partly", "; ".join(sorted(set(problems))[:3])
        return "drawn", ""
    if unsupported:
        return "unsupported", unsupported[0]
    if problems:
        return "missing_file", "; ".join(sorted(set(problems))[:3])
    nothing = [l for l in lines if "nothing to draw" in l]
    if nothing:
        return "empty", nothing[0]
    # Rows that act on a unit or a second unit, which an offline play has
    # not got (func_effects.cpp Body / CasterMarks / CasterStrobe, Talk says
    # a line, IceSpikes "path" runs to the target, LockOnTarget lasts the
    # cast time), and weather, which builds up over many seconds all over
    # the map (weather.cpp): not judged here.
    drawable = [r for r in rows if r.get("type") != "WAV"]
    funcs = {r.get("func") for r in drawable if r.get("type") == "FUNC"}
    if drawable and all(r.get("type") == "FUNC" for r in drawable):
        unit_funcs = {"Body", "CasterMarks", "CasterStrobe", "Talk", "LockOnTarget", "IceSpikes"}
        if funcs <= unit_funcs:
            return "needs_unit", "要有單位（或目標）才會畫：" + ",".join(sorted(funcs)) + "，離線測不到"
        if funcs == {"Weather"}:
            return "weather", "天氣效果，要好幾秒才會在整張地圖慢慢出現，離線短時間截圖量不到"
    if changed > 0:
        return "faint", f"只變了 {changed} 個像素"
    return "not_drawn", "沒有缺檔訊息，畫面沒有變化"


def sweep_pass(args, playable, out, extra, shots=None):
    """Play every ID of playable (batches, skipping one that stops the client).

    Returns (ID -> measurement, ID -> trace lines, file -> problem).
    """
    out.mkdir(parents=True, exist_ok=True)
    sweep_tsv = out / "sweep.tsv"

    def measured_ids():
        done = {}
        if sweep_tsv.exists():
            for line in sweep_tsv.read_text(encoding="utf-8").splitlines():
                parts = line.split("\t")
                if len(parts) >= 6:
                    done[parts[0]] = {"changed": int(parts[2]), "ms": parts[3], "png": parts[5],
                                      "darker": int(parts[6]) if len(parts) > 6 else 0}
        return done

    batch_no = len(list(out.glob("trace_*.txt")))
    while True:
        done = measured_ids()
        todo = [i for i in playable if i not in done]
        crashed = set((out / "crashed.txt").read_text(encoding="utf-8").split()) if (out / "crashed.txt").exists() else set()
        todo = [i for i in todo if i not in crashed]
        if not todo:
            break
        chunk = todo[:args.batch]
        print(f"batch {batch_no}: {len(chunk)} effects, {len(todo)} left", flush=True)
        text, code = run_batch(args, chunk, out, batch_no, extra, shots or args.shots)
        batch_no += 1
        after = measured_ids()
        if not any(i in after for i in chunk) or code != 0:
            # The effect it was playing when it stopped is skipped next time.
            started = re.findall(r"^sweep start (.+)$", text, re.M)
            stuck = next((i for i in reversed(started) if i not in after), chunk[0] if chunk[0] not in after else None)
            if stuck:
                print(f"client stopped (exit {code}) during {stuck}", flush=True)
                with open(out / "crashed.txt", "a", encoding="utf-8") as f:
                    f.write(stuck + "\n")
    segments, files = {}, {}
    for trace in sorted(out.glob("trace_*.txt"), key=lambda p: int(p.stem.split("_")[1])):
        parse_trace(trace.read_text(encoding="utf-8"), segments, files)
    return measured_ids(), segments, files


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    root = Path(__file__).resolve().parents[2]  # tools/testing/ -> repo root
    p.add_argument("--root", default=str(root))
    p.add_argument("--client", default=str(root / "build/ro_client/Release/ro_client.exe"))
    p.add_argument("--db", default=str(root / "build/appearance_db.json"))
    p.add_argument("--out", default=str(root / "assets/skill-test/skill-fx/scan"))
    p.add_argument("--map", default="prontera")
    p.add_argument("--cell", default="156,191")
    p.add_argument("--only", choices=("skill", "all"), default="all")
    p.add_argument("--ids", default="")
    p.add_argument("--batch", type=int, default=250)
    p.add_argument("--min-pixels", type=int, default=40)
    p.add_argument("--shots", default="100,300,600,1000")
    p.add_argument("--keep", action="store_true")
    p.add_argument("--retry-cell", default="156,188")
    p.add_argument("--retry-shots", default="16,40,70,100,200,300,600,1000,1600,2500")
    args = p.parse_args()

    db = json.loads(Path(args.db).read_text(encoding="utf-8"))
    table, used, ids = effect_ids(db, args.only)
    if args.ids:
        ids = args.ids.split(",")
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    retry_out = out / "off_hero"
    if not args.keep:
        for folder in (out, retry_out):
            olds = list(folder.glob("trace_*.txt")) + list(folder.glob("fx_*.png"))
            for old in olds + [folder / "sweep.tsv", folder / "crashed.txt"]:
                if old.exists():
                    old.unlink()

    # Effects with nothing to draw are not played.
    playable = [i for i in ids if table.get(i) and any(r.get("type") != "WAV" for r in table[i])]
    done, segments, files = sweep_pass(args, playable, out, [])
    # A small effect on the hero's cell can sit behind the hero: what changed
    # too little is played again on --retry-cell, off the hero.
    if args.retry_cell:
        again = [i for i in playable if done.get(i, {}).get("changed", 0) < args.min_pixels]
        if again:
            print(f"again off the hero ({args.retry_cell}): {len(again)} effects", flush=True)
            retry, retry_segments, retry_files = sweep_pass(args, again, retry_out, ["--effect-cell", args.retry_cell],
                                                                    args.retry_shots)
            files.update(retry_files)
            for i, m in retry.items():
                if m["changed"] > done.get(i, {}).get("changed", -1):
                    m = dict(m, png="off_hero/" + m["png"] if m["png"] != "-" else "-", off_hero=True)
                    done[i] = m
                segments.setdefault(i, []).extend(retry_segments.get(i, []))
    counts = Counter()
    by_type = defaultdict(Counter)
    with open(out / "effect_scan.tsv", "w", encoding="utf-8", newline="\n") as f:
        f.write("effect_id\ttypes\tskills\tresult\treason\tchanged_px\tbest_ms\tscreenshot\tdarker_px\n")
        for i in ids:
            rows = table.get(i)
            if rows is None:
                result, reason, m = "not_in_table", "skill_effects 引用，但 effects 表沒有這個 ID", None
                types = ""
            else:
                m = done.get(i)
                result, reason = classify(rows, m, segments.get(i, []), files, args.min_pixels)
                types = ",".join(sorted({r.get("type", "?") for r in rows}))
            counts[result] += 1
            for t in types.split(","):
                if t:
                    by_type[t][result] += 1
            skills = ",".join(str(s) for s in sorted(used.get(i, ()), key=str))
            if m and m.get("off_hero") and result.startswith("drawn"):
                reason = (reason + "; " if reason else "") + "在主角身上被擋住，換到旁邊的格子才看得到"
            f.write(f"{i}\t{types}\t{skills}\t{result}\t{reason}\t{m['changed'] if m else ''}\t"
                    f"{m['ms'] if m else ''}\t{m['png'] if m and m['png'] != '-' else ''}\t"
                    f"{m.get('darker', '') if m else ''}\n")
    print("results:", dict(counts.most_common()))
    for t, c in sorted(by_type.items()):
        print(f"  {t}: {dict(c.most_common())}")


if __name__ == "__main__":
    sys.exit(main())
