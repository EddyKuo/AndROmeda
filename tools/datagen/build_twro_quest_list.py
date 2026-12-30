#!/usr/bin/env python3
"""Lists every quest of the twRO client that is not the Eden Group's.

One line for quests of the same name in the same script: their ids, twRO's name,
what kind twRO's own icon says it is, the rathena script that gives it (empty:
our server has none), the first NPC, the Base level its script asks for, the
largest experience it gives, how long until it can be taken again, what is to be
killed, and which of ro-agent's quest files does it.

  python tools/datagen/build_twro_quest_list.py --lub-tool build/tools/Release/ro_lub_dump.exe \
      --quests assets/twro/System/OngoingQuestInfoList_True.lub --rathena upstream/rathena \
      --agent ro_agent/presets --out docs/5-research/507-twro-quest-list.tsv
"""

import argparse
import collections
import json
import re
import subprocess
import sys
from pathlib import Path

import yaml

KINDS = {
    "ico_ep.bmp": "主線", "ico_dq.bmp": "每日", "ico_ev.bmp": "活動", "ico_nq.bmp": "一般", "ico_jq.bmp": "職業",
    "ico_vr.bmp": "幻想叢書", "ico_sub.bmp": "支線", "ico_gq.bmp": "教學", "ico_lq.bmp": "地區",
}  # QuestClassificationInfo.lub QuestIconTooltipTable; most of the old quests have no icon
AGENT_FILES = ("exp_quests", "eden_quests", "story_quests", "job_quests", "skill_quests")
EDEN = re.compile(r"/eden/|伊甸園")
STARTS = re.compile(r"\b(?:setquest|changequest|completequest)\b[ (]*([^;\n]*)")
ASKS = re.compile(r"\b(?:isbegin_quest|checkquest|erasequest|callsub\s+\w*(?:Quest|Hunting)\w*)\b[ (,]*([^;)\n]*)")
NPC = re.compile(r"^([a-z0-9_@]+),(\d+),(\d+),\d+\t(?:script|duplicate\([^)]*\))\t", re.MULTILINE)


def decode(value):
    if isinstance(value, dict) and "bytes_hex" in value:
        return bytes.fromhex(value["bytes_hex"]).decode("cp950", "replace")
    if isinstance(value, list):
        return [decode(one) for one in value]
    return value


def client_quests(tool: Path, lub: Path) -> dict[int, dict]:
    dump = subprocess.run([str(tool), str(lub)], capture_output=True, check=True).stdout
    return {int(key): {k: decode(v) for k, v in fields} for key, fields in json.loads(dump)["QuestInfoList"]}


def loaded(root: Path, conf: str) -> list[str]:
    files: list[str] = []
    for line in (root / conf).read_text(encoding="utf-8", errors="replace").splitlines():
        line = line.split("//")[0].strip()
        what, _, path = line.partition(":")
        path = path.strip()
        if what == "npc":
            files.append(path)
        elif what == "import" and (root / path).exists():
            files += loaded(root, path)
        elif what == "delnpc" and path in files:
            files.remove(path)
    return files


def numbers(text: str) -> list[int]:
    return [int(one) for one in re.findall(r"(?<![\w.])(\d{4,6})\b", text)]


class Place:
    """What the scripts say of one quest."""

    def __init__(self) -> None:
        self.script = ""
        self.npc = ""
        self.level = 0
        self.exp = (0, 0)


def from_scripts(root: Path, known: set[int]) -> dict[int, Place]:
    found: dict[int, Place] = {}
    for pattern in (STARTS, ASKS):  # who only asks for a quest is the second choice
        for name in loaded(root, "npc/re/scripts_main.conf"):
            path = root / name
            if not path.exists():
                continue
            text = path.read_text(encoding="utf-8", errors="replace")
            heads = list(NPC.finditer(text))
            for index, head in enumerate(heads):
                body = text[head.end() : heads[index + 1].start() if index + 1 < len(heads) else len(text)]
                ids = {one for match in pattern.finditer(body) for one in numbers(match[1])} & known
                if not ids:
                    continue
                levels = [int(x) for x in re.findall(r"BaseLevel\s*(?:>=|<)\s*(\d+)", body)]
                gives = [(int(a), int(b)) for a, b in re.findall(r"getexp\s*\(?\s*(\d+)\s*,\s*(\d+)", body)]
                for one in ids:
                    if one not in found:
                        place = found[one] = Place()
                        place.script, place.npc = name.removeprefix("npc/"), f"{head[1]},{head[2]},{head[3]}"
                        place.level = min(levels, default=0)
                    elif found[one].script != name.removeprefix("npc/"):
                        continue
                    # A block with many quests does not say which gives what.
                    if gives and len(ids) <= 6:
                        found[one].exp = max(found[one].exp, max(gives))
            # What stands in functions has no place of its own.
            for match in pattern.finditer(text):
                for one in set(numbers(match[1])) & known:
                    if one not in found:
                        found[one] = Place()
                        found[one].script = name.removeprefix("npc/")
    return found


def by_agent(folder: Path) -> dict[int, str]:
    """Which file of ro-agent does it; "eden_quests" for the boards in exp_quests.json too."""
    done: dict[int, str] = {}
    for name in AGENT_FILES:
        data = json.loads((folder / f"{name}.json").read_text(encoding="utf-8"))
        for quest in data.get("quests") or data["jobs"]:
            ids = set(quest.get("quests") or [])
            for step in quest["steps"]:
                for value in step.get("when", {}).values():
                    if isinstance(value, list):
                        ids |= {one for one in value if isinstance(one, int) and one >= 1000}
            for one in ids:
                done.setdefault(one, "eden_quests" if quest.get("family") == "eden" else name)
    return done


def wait(limit: str) -> str:
    """quest_db.yml: "4h" is until four in the morning, "+4h" is for four hours."""
    return limit[1:] if limit.startswith("+") else "到 " + ":".join(
        f"{int((re.search(rf'([0-9]+){unit}', limit) or [0, 0])[1]):02}" for unit in ("h", "mn"))


def ranges(ids: list[int]) -> str:
    parts: list[list[int]] = []
    for one in sorted(ids):
        if parts and one == parts[-1][1] + 1:
            parts[-1][1] = one
        else:
            parts.append([one, one])
    return " ".join(str(a) if a == b else f"{a}-{b}" for a, b in parts)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--lub-tool", type=Path, required=True)
    parser.add_argument("--quests", type=Path, required=True)
    parser.add_argument("--rathena", type=Path, required=True)
    parser.add_argument("--agent", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()

    quests = client_quests(args.lub_tool, args.quests)
    places = from_scripts(args.rathena, set(quests))
    agent = by_agent(args.agent)
    database = {}
    for entry in yaml.load((args.rathena / "db/re/quest_db.yml").read_text(encoding="utf-8"), Loader=yaml.CSafeLoader)["Body"]:
        database[entry["Id"]] = entry

    groups: dict[tuple[str, str], list[int]] = collections.defaultdict(list)
    for one, quest in quests.items():
        title = re.sub(r"\s+", " ", str(quest.get("Title") or "")).strip()
        # "(waiting)" is the same quest's pause.
        name = re.sub(r"^[\[(（]?(等候|等待|安息)[\])）]?\s*[:：]?\s*|\s*[-–—(（\[]*\s*(等候|等待)\s*[-)）\]]*$", "", title).strip(" -–")
        place = places.get(one)
        said = " ".join(str(line[1]) for line in quest.get("Description") or [] if isinstance(line, list))
        if one < 1000 or EDEN.search(f"/{place.script if place else ''} {title} {said}") or agent.get(one) == "eden_quests":
            continue
        if place and "/jobs/" in f"/{place.script}" and "novice" not in place.script:
            continue  # the changes of job have a document of their own
        groups[(place.script if place else "", name or title)].append(one)

    rows = []
    for (script, name), ids in groups.items():
        icons = collections.Counter(KINDS.get(str(quests[one].get("IconName")), "") for one in ids)
        kind = next((key for key, _ in icons.most_common() if key), "")
        spots = [places[one].npc for one in sorted(ids) if one in places and places[one].npc]
        if not spots:
            for one in sorted(ids):
                quest = quests[one]
                said = " ".join(str(line[1]) for line in quest.get("Description") or [] if isinstance(line, list))
                if quest.get("NpcNavi"):
                    spots.append(f"{quest['NpcNavi']},{int(quest.get('NpcPosX') or 0)},{int(quest.get('NpcPosY') or 0)}")
                elif match := re.search(r"<INFO>([a-z0-9_@]+),(\d+),(\d+)", said):
                    spots.append(",".join(match.groups()))
        level = max((places[one].level for one in ids if one in places), default=0)
        exp = max((places[one].exp for one in ids if one in places), default=(0, 0))
        pause = next((wait(str(database[one]["TimeLimit"])) for one in sorted(ids) if database.get(one, {}).get("TimeLimit")), "")
        kills = "、".join(
            f"{target.get('Mob') or '條件'}×{target.get('Count', 1)}"
            for one in sorted(ids)[:4]
            for target in database.get(one, {}).get("Targets") or []
        )
        does = next((agent[one] for one in sorted(ids) if one in agent), "")
        rows.append([script, ranges(ids), name, kind, spots[0] if spots else "", str(level or ""),
                     f"{exp[0]}/{exp[1]}" if any(exp) else "", pause, kills, does])
    rows.sort(key=lambda row: (row[0] == "", row[0], int(re.split(r"[ -]", row[1])[0])))
    head = ["腳本", "任務編號", "twRO 名稱", "類別", "第一個 NPC", "Base", "最高經驗", "冷卻", "要打的怪", "ro-agent"]
    args.out.write_text("\n".join("\t".join(row) for row in [head, *rows]) + "\n", encoding="utf-8", newline="\n")
    print(f"{len(quests)} quests of the client, {sum(map(len, groups.values()))} listed in {len(rows)} lines, "
          f"{sum(1 for row in rows if row[0])} with a script, {sum(1 for row in rows if row[9])} done by ro-agent")
    return 0


if __name__ == "__main__":
    sys.exit(main())
