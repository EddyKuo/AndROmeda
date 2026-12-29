#!/usr/bin/env python3
"""Builds the scripts of the twenty careers, ro_agent/presets/careers/<fourth job>.yaml: pieces of 設定.yaml that a
player can read, with the way of the jobs, the ways to fight, the map for each level and the gear in the comments.

  python tools/datagen/build_agent_careers.py --rathena upstream/rathena
  python tools/datagen/build_agent_careers.py --rathena upstream/rathena --check

All of it comes from what the other generators have made (builds.json, routes.json, maps.json, one_map.json,
gear_goals.json, rules/grounds_table.py) and from the tree of the jobs, so run them first; check_agent_data.py --fix
knows the order.
"""

from __future__ import annotations

import argparse
import json
import sys
import unicodedata
from collections.abc import Iterator, Sequence
from dataclasses import dataclass
from itertools import pairwise
from pathlib import Path
from typing import Any

from agent_stamps import ROOT, finish, watch

sys.path.insert(0, str(ROOT / "ro_agent" / "src"))

from ro_agent.config import builds, routes
from ro_agent.config.careers import ABOUT, FOLDER, KINDS, Career
from ro_agent.config.ladder import TOP, Ladders, ladder
from ro_agent.config.ladder import read as read_ladders
from ro_agent.config.routes import FOR_EXP, FOR_MONEY, Route
from ro_agent.rules import grounds as reckoned
from ro_agent.rules import job_tree

PRESETS = ROOT / "ro_agent" / "presets"
MAPS = PRESETS / "maps.json"
GOALS = PRESETS / "gear_goals.json"
LINE = "# " + "=" * 76
# The Base levels that a job of this tier is played at: a first job has all of its points at Base 60 to 70.
LEVELS = {
    job_tree.FIRST: (1, 70),
    job_tree.SECOND: (1, 100),
    job_tree.TOP_SECOND: (1, 100),
    job_tree.THIRD: (99, 201),
    job_tree.FOURTH: (200, TOP),
}
REBIRTH_ZENY = "1,285,000"
# How far off they are: docs/1-guide/15-agent-routes/152.
ABOUT_THE_NUMBERS = {
    FOR_EXP: "每小時的經驗是估的，照 1 倍倍率和這個等級買得到的裝備算，差個三成很正常。",
    FOR_MONEY: "每小時的 Zeny 是估的，照 1 倍倍率算，藥水和箭的錢已經扣掉，差個三成很正常。"
    "200 級以上沒有實測過，可能高估好幾倍。",
}
SEXES = {"male": "男", "female": "女"}
SLOTS = {
    "head_top": "頭上",
    "head_mid": "頭中",
    "head_low": "頭下",
    "armor": "鎧甲",
    "right_hand": "武器",
    "left_hand": "左手",
    "garment": "披肩",
    "shoes": "鞋子",
    "accessory_right": "飾品",
    "accessory_left": "飾品",
}


@dataclass(frozen=True)
class Part:
    """Some jobs of a career, one after the other, that train by the same route."""

    jobs: tuple[str, ...]
    way: Route
    low: int
    high: int


@dataclass(frozen=True)
class Source:
    jobs: tuple[builds.Job, ...]
    known: tuple[Route, ...]
    maps: dict[str, dict[str, Any]]
    goals: dict[str, dict[str, Any]]
    # What is hunted for a piece of gear, by the name of the hunt.
    prey: dict[str, list[str]]
    ladders: Ladders


def read() -> Source:
    rows = json.loads(MAPS.read_text(encoding="utf-8"))["maps"]
    goals = json.loads(GOALS.read_text(encoding="utf-8")) if GOALS.is_file() else {"careers": [], "pieces": []}
    return Source(
        builds.read(PRESETS),
        routes.read(PRESETS),
        {ground["map"]: ground for ground in rows},
        {own["career"]: own for own in goals["careers"]},
        {piece["name"]: _prey(piece) for piece in goals["pieces"]},
        read_ladders(PRESETS),
    )


def _prey(piece: dict[str, Any]) -> list[str]:
    places = [place for step in piece["steps"] for item in step.get("items", ()) for place in item["from"]]
    return [name for place in places for _, name in place["hunt"]]


def styles_of(source: Source, job: job_tree.Job) -> tuple[builds.Style, ...]:
    return next(known.styles for known in source.jobs if job.every & set(known.ids))


def parts_of(source: Source, job: job_tree.Job, style: str) -> tuple[Part, ...]:
    """The rebirth is left out: from Base 1 on it goes the same way once more."""
    chosen = builds.pick(source.jobs, style, job.every)[0]
    ways = routes.pick(source.known, builds.AUTO[0], chosen)
    found: list[Part] = []
    for name in job_tree.way(job.name):
        one = job_tree.find(name)
        assert one is not None
        if one.tier == job_tree.REBORN:
            continue
        way = ways[min(one.high or one.ids)][0]
        low, high = LEVELS[one.tier]
        if one.name == job.name and not found:
            # Who begins as a summoner has been one from the start.
            low = 1
        if found and found[-1].way is way:
            last = found[-1]
            found[-1] = Part((*last.jobs, name), way, min(last.low, low), max(last.high, high))
        else:
            found.append(Part((name,), way, low, high))
    return tuple(found)


# --- a table in the comments ---------------------------------------------------------------------


def width(text: str) -> int:
    return sum(2 if unicodedata.east_asian_width(c) in "WF" else 1 for c in text)


def table(rows: Sequence[Sequence[str]]) -> Iterator[str]:
    """Columns that stand one below the other, for a font where a Chinese character is two letters wide."""
    wide = [max(width(each[at]) for each in rows) for at in range(len(rows[0]))]
    for each in rows:
        cells = (f"{cell}{' ' * (most - width(cell))}" for cell, most in zip(each, wide, strict=True))
        yield f"#   {'  '.join(cells)}".rstrip()


def row(setting: str, words: str) -> str:
    return f"{setting}{' ' * max(1, 36 - width(setting))}# {words}"


def some(names: Sequence[str], most: int = 4) -> str:
    return "、".join(names[:most]) + (" 等" if len(names) > most else "")


def between(low: int, high: int) -> str:
    return f"{low}–{high - 1}" if high < TOP else f"{low} 以上"


def in_an_hour(part: Part, name: str, low: int, high: int, aim: str) -> str:
    """What the normal character of the route gets there in the middle of these levels. Empty: it is not known."""
    book, who = reckoned.book(), reckoned.normal(part.way.key, (low + high) // 2)
    if who is None or name not in book.grounds:
        return ""
    hour = reckoned.reckon(book, book.grounds[name], who, reckoned.EXP if aim == FOR_EXP else reckoned.MONEY)
    if hour is None:
        return ""
    value, unit = (hour.exp_h, "") if aim == FOR_EXP else (hour.net_h, " Zeny")
    return f"{plain(value)}{unit}" if value > 0 else ""


def plain(value: float) -> str:
    """Two figures, the third is not known anyway: 3.4 萬, 160 萬, 1.2 億."""
    for size, word in ((10**8, " 億"), (10**4, " 萬"), (1, "")):
        if value >= size:
            two = float(f"{value / size:.2g}")
            return f"{two:g}{word}" if two < 10 else f"{two:.0f}{word}"
    return "0"


def by_job(part: Part, alone: bool) -> list[str]:
    return [] if alone else ["#", f"#  {'、'.join(part.jobs)}："]


# --- the chapters --------------------------------------------------------------------------------


def way_of(job: job_tree.Job) -> tuple[str, ...]:
    way = Career(job.name, PRESETS).way
    return way if way[0] == job.after[0] else ("初學者", *way)


def changes(job: job_tree.Job) -> Iterator[str]:
    yield "# ---------- 轉職，都會自己去 ----------"
    rows = []
    names = way_of(job)
    for before, name in pairwise(names):
        one = job_tree.find(name)
        assert one is not None
        needs = [f"Base {one.base_level}"] if one.base_level else []
        needs.append(f"Job {one.job_level}")
        extra = f"要 {REBIRTH_ZENY} Zeny，等級從 1 重來" if one.tier == job_tree.REBORN else ""
        rows.append((f"{before} → {name}", "、".join(needs), extra))
    yield from table(rows)
    if job.tier == job_tree.FOURTH and names[0] != "初學者":
        yield f"# 要從新角色開始，在遊戲裡建立時就選{names[0]}。"
    if job.sex:
        yield f"# 只有{SEXES[job.sex]}角色能轉。"


def ways_to_fight(styles: Sequence[builds.Style]) -> Iterator[str]:
    yield "# ---------- 流派 ----------"
    yield f"# build 改成哪一個，素質、技能、打法和地圖就都跟著換。沒有改就是「{styles[0].name}」。"
    yield from table([(style.name, style.use) for style in styles])


def grounds(source: Source, parts: Sequence[Part], style: str) -> Iterator[str]:
    yield f"# ---------- 一路練到四轉：每個等級的地圖（{style}）----------"
    yield "# 等級到了就回城換下一張。倒下一次先退回前一張，升 1 級再來。"
    yield f"# {ABOUT_THE_NUMBERS[FOR_EXP]}"
    for part in parts:
        yield from by_job(part, len(parts) == 1)
        steps = [step for step in part.way.steps if step.low < part.high and step.high > part.low]
        rows = [("Base", "地圖", "每小時經驗", "打什麼")]
        young = min((step.low for step in steps), default=1)
        if part.low < young:
            rows.append((between(1, young), "普隆德拉原野（prt_fild08）", "", "新手區，波利、瘋兔這些"))
        rows += [
            (
                between(max(step.low, part.low), min(step.high, part.high)),
                f"{step.map_name}（{step.map}）",
                in_an_hour(part, step.map, max(step.low, part.low), min(step.high, part.high), FOR_EXP),
                some([name for _, name in step.hunt]),
            )
            for step in steps
        ]
        yield from table(rows)


def single(source: Source, parts: Sequence[Part], aim: str) -> Iterator[str]:
    head = "經驗多、又打得過的" if aim == FOR_EXP else "東西好賣、又打得過的"
    yield f"# 只待在一張地圖，照等級挑{head}："
    yield f"# {ABOUT_THE_NUMBERS[aim]}"
    # The same map for all of them needs to be told once.
    told: list[tuple[list[Part], list[tuple[str, ...]]]] = []
    for part in parts:
        rows = []
        for rung in ladder(part.way, aim, source.ladders):
            if rung.low >= part.high or rung.high <= part.low:
                continue
            ground = source.maps[rung.map]
            levels = between(max(rung.low, part.low), min(rung.high, part.high))
            more = [name for _, name in ground.get("sell", ())] if aim == FOR_MONEY else _hunted(part, rung.map)
            hour = in_an_hour(part, rung.map, max(rung.low, part.low), min(rung.high, part.high), aim)
            rows.append((levels, f"{ground['name']}（{rung.map}）", hour, some(more)))
        told.append(([part], rows))
    for own, rows in told:
        yield from by_job(own[0], len(told) == 1)
        yield from table([("Base", "地圖", "每小時", "賣什麼" if aim == FOR_MONEY else "打什麼"), *rows])


def _hunted(part: Part, name: str) -> list[str]:
    return next(([mob for _, mob in step.hunt] for step in part.way.steps if step.map == name), [])


def shopping(parts: Sequence[Part]) -> Iterator[str]:
    yield "# ---------- 買、存、賣、精煉 ----------"
    ammo = list(dict.fromkeys(name for part in parts for step in part.way.steps for _, name, _ in step.ammo))
    yield "#   買　補血藥水照等級和身上的錢挑，瓶數照喝的速度算。蝴蝶翅膀 3 個回城用，技能要用掉的石頭和道具也會買"
    if ammo:
        yield f"#   　　彈藥照地圖換：{some(ammo, 8)}"
    yield "#   存　卡片、精煉用的金屬、屬性石、製作和任務材料、有洞或能力好的裝備"
    yield "#   賣　寶石、高價雜物、吃不完的食物和藥草、沒穿的一般裝備"
    yield "#   精　買完裝備還有錢，就把身上的裝備精煉到安全值，這個範圍不會爆"
    yield "#   　　要衝更高就在 items 加 refine: { beyond_safe: if_it_pays }，算過划算才衝，但有可能爆掉"
    yield "#   卡　便宜又合用的卡片自己插到裝備上，其他的存倉"
    yield "#   只想留某樣東西，就在 items 的 each 加一行，例如 白寶石: store"


def gear(source: Source, job: job_tree.Job, style: str) -> Iterator[str]:
    found = source.goals.get(job.constant)
    if found is None:
        return
    names = {number: name for name, number in _slots().items()}
    rows = [("Base", "部位", "裝備", "怎麼來")]
    for goal in found["goals"]:
        if goal.get("styles") and style not in goal["styles"]:
            continue
        what = f"+{goal['refine']} {goal['name']}" if goal.get("refine") else goal["name"]
        if goal.get("cards"):
            what += f"（{some([name for _, name in goal['cards']])}）"
        rows.append((f"{goal['from']} 起", SLOTS[names[goal["slot"]]], what, _how(source, goal)))
    if len(rows) == 1:
        return
    yield f"# ---------- 裝備目標（{style}）----------"
    yield from table(rows)


def _how(source: Source, goal: dict[str, Any]) -> str:
    found = []
    for way in goal["get"]:
        if way["kind"] == "buy":
            found.append(f"買，{min(shop['price'] for shop in way['shops']):,} Zeny")
        elif way["kind"] == "drop":
            found.append(f"打{some(source.prey[way['piece']], 2)}（{way['map']}）")
        elif way["kind"] == "quest":
            found.append(f"任務「{way['quest']}」")
        else:
            found.append("自己做" if way["kind"] == "forge" else "找人製作")
    # The first two are enough to know where it comes from.
    return "，或".join(found[:2])


def _slots() -> dict[str, int]:
    return {
        "head_top": 256,
        "head_mid": 512,
        "head_low": 1,
        "armor": 16,
        "right_hand": 2,
        "left_hand": 32,
        "garment": 4,
        "shoes": 64,
        "accessory_right": 8,
        "accessory_left": 128,
    }


def career(source: Source, job: job_tree.Job) -> str:
    styles = styles_of(source, job)
    style = styles[0].name
    parts = parts_of(source, job, style)
    way = " → ".join(way_of(job))
    whole, exp, money = plans = Career(job.name, PRESETS).plans
    rows = [
        "# yaml-language-server: $schema=../../schemas/settings.schema.json",
        LINE,
        f"# {job.name}：{way}",
        "#",
        "# 這裡有三個方案，挑一個用：",
        *table([(plan, ABOUT[kind]) for plan, kind in zip(plans, KINDS, strict=True)]),
        "# 在「開始.cmd」的選單選「照職業建立」就會自動做好。",
        "# 自己抄的話，把想用的那一段貼到「設定.yaml」的 plans 下面。",
        "# 要改的只有標著「←」的那幾行。已經練到一半的角色也能用，會從現在的職業和等級接著走。",
        LINE,
        "",
        *ways_to_fight(styles),
        "#",
        *changes(job),
        "#",
        *grounds(source, parts, style),
        *(["#", *found] if (found := list(gear(source, job, style))) else []),
        "#",
        *shopping(parts),
        "",
        "plans:",
        f"  {whole}:",
        "    mode: active",
        *_character(job),
        row(f"    job_change: {job.name}", "不想練到四轉，就改成前面的職業。轉了不能復原"),
        row("    route: 自動", "照上面的表換地圖"),
        _build(style),
        row("    exp_quests: false", "true＝70 級起順路接每天能重做的討伐任務，多拿經驗但花藥水錢"),
        row("    eden_quests: true", "做伊甸園的課程和教學，拿免費裝備和經驗。不要就改成 false"),
        "    items:",
        row("      sell_others_below_zeny: 30000", "身上的錢少於這個數，普通材料也賣掉，不存倉"),
        "      each:",
        row('        "@equipment": sell', "沒穿的裝備賣掉。有精煉、插卡、附加能力的不賣，會存倉"),
        row('        "@others": store', "不在任何分類裡的東西存倉。轉職要的材料會自己留著"),
        '        "蝴蝶翅膀 #602": { min: 1, buy_to: 3 }   # 從遠方回城用',
        "",
        *(f"  {row}" for row in single(source, parts, FOR_EXP)),
        f"  {exp}:",
        "    mode: active",
        *_character(job),
        row(f"    job_change: {job.name}", "不想轉職就刪掉這一行。轉了不能復原"),
        row("    route: 單地圖練功", "← 讓它挑，或指定一張：{ map: 地圖代號, aim: 練功 }，幾級都不換"),
        _build(style),
        "",
        *(f"  {row}" for row in single(source, parts, FOR_MONEY)),
        f"  {money}:",
        "    mode: active",
        *_character(job),
        row("    route: 單地圖打寶", "← 讓它挑，或指定一張：{ map: 地圖代號, aim: 打寶 }，幾級都不換"),
        _build(style),
        "    goal:",
        row("      zeny: 0", "例：1000000，存到一百萬就回城停下。0＝一直打"),
        row('      then: ""', f"存到後改用哪個方案，例如 {whole}"),
        "    items:",
        "      each:",
        row('        "@寶石": sell', "想留著就改成 store"),
        row('        "@精煉材料": store', "想換錢就改成 sell"),
    ]
    return "\n".join(rows) + "\n"


def _character(job: job_tree.Job) -> list[str]:
    """What the one to be made has to be for this career stands there already."""
    must = []
    if job.sex:
        must.append(row(f"      sex: {job.sex}", f"只有{SEXES[job.sex]}角色能轉。建立角色時用"))
    else:
        must.append(row("      sex: male", "male＝男，female＝女。建立角色時用"))
    if way_of(job)[0] != "初學者":
        must.append(row("      race: doram", "喵族。建立角色時用，之後不能改"))
    return [
        "    character:",
        row('      name: ""', "← 你的角色名稱"),
        row("      create_if_missing: false", "true＝帳號裡沒有這個角色就幫你建立"),
        *must,
    ]


def _build(style: str) -> str:
    return row(f"    build: {style}", "← 流派，素質和技能照它點，點了不能復原")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--rathena", type=Path, required=True, help="only for the note which commit it was")
    parser.add_argument("--check", action="store_true", help="only tell whether the files are up to date")
    args = parser.parse_args()
    watch()
    source = read()
    jobs = [job for job in job_tree.JOBS if job.tier == job_tree.FOURTH]
    folder = PRESETS / FOLDER
    folder.mkdir(exist_ok=True)
    made = {folder / f"{job.name}.yaml": career(source, job) for job in jobs}
    return finish(made, args.rathena, args.check, f"{len(made)} careers")


if __name__ == "__main__":
    sys.exit(main())
