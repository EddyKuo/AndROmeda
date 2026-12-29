"""How far off rules/grounds.py is: what it reckons against recorded characters of ro-agent (agent_stays.jsonl, made by
fit_agent_grounds.py --take) and against what was measured by hand (agent_measured.yaml). Written into
docs/1-guide/15-agent-routes/152-map-yields/152i-measured.md by build_agent_grounds.py.
"""

from __future__ import annotations

import json
import math
import statistics
from collections import defaultdict
from collections.abc import Callable, Iterable, Sequence
from dataclasses import dataclass, replace
from pathlib import Path
from typing import Any

import yaml
from ground_careers import FOLDER, HEAD, place
from ground_fighters import Normal, is_magic
from ground_nature import Nature

from ro_agent.rules import grounds, job_tree
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.grounds import Fighter, Yield, attack_of, reckon, worn

KEPT = Path(__file__).with_name("agent_stays.jsonl")
WRITTEN = Path(__file__).with_name("agent_measured.yaml")
#: A stay shorter than this, or with fewer kills, says too little about kills an hour.
SHORT_SEC, FEW_KILLS = 90, 10
#: Fewer stays than this are no row of their own.
FEW = 3
#: Two states of the test server: since 2026-12-29 03:04 a weapon skill has the element of the weapon or the arrow, not
#: one by chance, and for a while there were three times the monsters.
BEFORE, AFTER = "武器技能的屬性隨機（2026-12-29 03:00 以前）", "屬性照武器和箭（03:04 以後），怪是平常的 {:g} 倍"
#: Lost HP are compared where they are more than so much of all HP for each kill: below that nobody drinks.
SCRATCH = 0.01


def all_there(hour: Yield) -> Yield:
    share = grounds.on_the_map(hour)
    return hour._replace(
        kills_h=hour.kills_h / share, lost_h=hour.lost_h / share, zeny_h=hour.zeny_h / share, cost_h=hour.cost_h / share
    )


@dataclass
class Stay:
    row: dict[str, Any]
    key: str
    who: Fighter
    ground: grounds.Ground
    kills: int

    @property
    def hours(self) -> float:
        return float(self.row["seconds"]) / 3600

    @property
    def fresh(self) -> bool:
        """Fewer than fit_agent_grounds.CROWD monsters left behind since the login: only then the test server let it
        have all of its flee and defence."""
        return bool(self.row.get("fresh"))

    @property
    def tier(self) -> int:
        job = job_tree.of(self.row["job"])
        return job.tier if job is not None else 0

    def hour(self, book: grounds.Book) -> Yield | None:
        """Reckoned with what it did kill, for an hour that is all spent on the map."""
        most = max(self.row["kills"].values(), default=0)
        hunt = {int(m) for m, n in self.row["kills"].items() if n > most / 20}
        # The test server had several times the monsters for a while.
        many = self.row.get("mobs", 1)
        foes = tuple((mob, round(count * many), back) for mob, count, back in self.ground.foes)
        hour = reckon(book, self.ground._replace(foes=foes), self.who, hunt=hunt)
        return hour and all_there(hour)


def stays(nature: Nature, normal: Normal) -> list[Stay]:
    names = sorted(normal.by_name, key=len, reverse=True)
    found = []
    for line in KEPT.read_text(encoding="utf-8").splitlines():
        row = json.loads(line)
        key = next((normal.by_name[name]["key"] for name in names if row["plan"].startswith(name)), None)
        ground = nature.known.grounds.get(row["map"])
        if key is None or ground is None:
            continue
        found.append(Stay(row, key, dressed(normal, key, row), ground, sum(row["kills"].values())))
    return found


def dressed(normal: Normal, key: str, row: dict[str, Any]) -> Fighter:
    """The normal character of the route, with what this one really had."""
    job, level, stats = job_tree.of(row["job"]), row["level"], row["stats"]
    # Who has not changed the job yet does not hit like the next one.
    acts = min(level, 98) if job is not None and job.tier < job_tree.THIRD else level
    usual = normal.fighter(key, acts)
    magic, shoots = is_magic(normal.routes[key]), usual.range >= 5 and not usual.magic
    weapon, defence = worn(GEAR, [(item, refine) for item, refine in row["worn"]], magic=magic)
    attack = attack_of(level, stats, weapon, magic=magic, shoots=shoots)
    held, does = normal.held(key, acts), normal.rack.worn(key, level, stats, row["worn"])
    # What the script of the weapon or the arrow adds counts as well, where we know how the route is reckoned with it.
    hits = does / held.power if held is not None and does is not None else grounds.better(attack, usual.attack)

    def stat(name: str) -> int:
        return int(stats.get(name, 1))

    return replace(
        usual, level=level, hp=row["hp"], dps=usual.dps * hits, attack=attack,
        defence=defence, soft=(level + stat("vit")) // 2 + stat("agi") // 5,
        magic_soft=stat("int") + level // 4 + (stat("dex") + stat("vit")) // 5,
        flee=100 + level + stat("agi") + stat("luk") // 5,
    )  # fmt: skip


def off(pairs: Iterable[tuple[float, float]]) -> tuple[int, float, float]:
    """How many, the middle of measured / reckoned, and the factor within which half of them are."""
    logs = [math.log(seen / said) for seen, said in pairs if seen > 0 and said > 0]
    if not logs:
        return 0, 1.0, 1.0
    middle = statistics.median(logs)
    return len(logs), math.exp(middle), math.exp(statistics.median(abs(x) for x in logs))


def hunting(all_of_them: Sequence[Stay]) -> list[Stay]:
    """Those that say how quickly one kills there: long enough, and no quest that looks for a certain monster."""
    return [
        stay
        for stay in all_of_them
        if stay.row["seconds"] >= SHORT_SEC and stay.kills >= FEW_KILLS and "任務" not in stay.row["plan"]
    ]


Pairs = Sequence[tuple[Stay, Yield]]


def compared(rows: Pairs, *, all_lost: bool = False) -> str:
    """The cells of one row: how many, hours, kills an hour, and the lost HP of those that are fresh (or of all)."""
    kills = off((stay.kills / stay.hours, hour.kills_h) for stay, hour in rows)
    lost = off(
        (stay.row["lost"] / stay.kills, hour.lost_h / hour.kills_h)
        for stay, hour in rows
        if (all_lost or stay.fresh) and max(stay.row["lost"] / stay.kills, hour.lost_h / hour.kills_h) > SCRATCH * stay.row["hp"]
    )
    hurt = f"{lost[1]:.2f} | {lost[2]:.2f}" if lost[0] >= FEW else "— | —"
    return f"{len(rows)} | {sum(stay.hours for stay, _ in rows):.1f} | {kills[1]:.2f} | {kills[2]:.2f} | {lost[0]} | {hurt}"


def shares(all_of_them: Sequence[Stay], book: grounds.Book) -> list[tuple[float, Stay]]:
    found = []
    for stay in all_of_them:
        hour = stay.hour(book)
        if hour is not None:
            found.append((0.01 * (hour.danger / grounds.DEATHS_AT) ** (1 / grounds.DEATHS_RISE), stay))
    return found


def page(nature: Nature, normal: Normal, docs: Path) -> dict[Path, str]:
    """Nothing in here depends on a clock or on chance: the same recordings give the same page."""
    book, everything = nature.known, stays(nature, normal)
    rows = [(stay, hour) for stay in hunting(everything) if (hour := stay.hour(book)) is not None]
    lines = ["# 152i 算的和量到的差多少", "", HEAD]
    lines += [
        "「實測／估算」是中位數：1.00 是剛好，1.20 是實際多兩成。「誤差倍數」是一半的樣本落在這個倍數之內。",
        "",
        "## 1. 錄影檔",
        "",
        f"ro-agent 在測試機練功的錄影，同一隻角色、同一張圖、同一天、五級以內算一段。共 {len(everything)} 段、"
        f"{sum(stay.hours for stay in everything):.0f} 小時；打滿 {SHORT_SEC} 秒、{FEW_KILLS} 隻以上的 {len(rows)} 段拿來比擊殺數。"
        "每一段都用那隻角色當時的 HP、素質和裝備去算。",
        "",
        "掉血和死亡只拿「連線以後甩掉的怪不到 3 隻」的段來比（掉血段數那一欄），每次擊殺掉不到 1% HP 的也不算。"
        "2026-12-29 修好以前，測試機把換圖、用蒼蠅翅膀和死亡時甩掉的怪一直算成還在圍攻，"
        "迴避和防禦越玩越低，要重新連線才會恢復。",
        "",
    ]
    header = "段數 | 小時 | 擊殺 實測／估算 | 誤差倍數 | 掉血段數 | 掉血 實測／估算 | 誤差倍數 |"
    groups: tuple[tuple[str, Callable[[Stay], Any], Callable[[Any], str], int], ...] = (
        ("Base 等級", lambda stay: stay.who.level // 30 * 30, lambda low: f"{max(1, low)}–{low + 29}", 1),
        ("路線", lambda stay: stay.key, lambda key: str(normal.routes[key]["name"]), FEW),
        ("地圖", lambda stay: stay.row["map"], lambda name: f"{nature.title(name)}（`{name}`）", FEW),
        ("測試機", lambda stay: stay.row.get("mobs", 0), lambda many: AFTER.format(many) if many else BEFORE, 1),
    )
    for title, group, name, least in groups:
        lines += [f"| {title} | {header}", "| --- |" + " ---: |" * 7]
        found: dict[Any, list[tuple[Stay, Yield]]] = defaultdict(list)
        for stay, hour in rows:
            found[group(stay)].append((stay, hour))
        if title == "Base 等級":
            lines.append(f"| 全部 | {compared(rows)} |")
        lines += [f"| {name(what)} | {compared(mine)} |" for what, mine in sorted(found.items()) if len(mine) >= least]
        lines.append("")
    lines += [f"| 連線以後甩掉的怪 | {header}", "| --- |" + " ---: |" * 7]
    for name, fresh in (("不到 3 隻", True), ("3 隻以上，或錄影沒重讀、不知道", False)):
        lines.append(f"| {name} | {compared([pair for pair in rows if pair[0].fresh is fresh], all_lost=True)} |")
    lines += ["", *deadly(everything, book), *written(nature, normal), "[回 152](../152-map-yields.md)"]
    return {docs / FOLDER / "152i-measured.md": "\n".join(lines) + "\n"}


def deadly(all_of_them: Sequence[Stay], book: grounds.Book) -> list[str]:
    """Deaths seen, by how dangerous the ground was reckoned to be."""
    rows = [(stay, hour) for stay in all_of_them if stay.fresh and (hour := stay.hour(book)) is not None]
    lines = [
        "## 2. 死亡", "",
        "照估算的「一小時死幾次」分組，看實際死了幾次。只算連線以後甩掉的怪不到 3 隻的段，解任務的也在內。"
        "經驗倍率高的測試機升級快，危險的時間比 1 倍短。", "",
        "| 估算 | 段數 | 小時 | 死亡 | 實際一小時 | 估算的平均 |", "| --- | ---: | ---: | ---: | ---: | ---: |",
    ]  # fmt: skip
    cuts = (0.0, 0.1, 0.25, 0.5, 1.0, 2.0, 4.0, 8.0, math.inf)
    for low, high in zip(cuts, cuts[1:], strict=False):
        mine = [(stay, hour) for stay, hour in rows if low <= hour.danger < high]
        hours = sum(stay.hours for stay, _ in mine)
        if not hours:
            continue
        died = sum(stay.row["deaths"] for stay, _ in mine)
        said = sum(hour.danger * stay.hours for stay, hour in mine) / hours
        name = f"{low:g} 以上" if math.isinf(high) else f"{low:g}–{high:g}"
        lines.append(f"| {name} | {len(mine)} | {hours:.1f} | {died} | {died / hours:.2f} | {said:.2f} |")
    return [*lines, ""]


def written(nature: Nature, normal: Normal) -> list[str]:
    """What the documents of the test runs say, with the normal character of the level."""
    data = yaml.safe_load(WRITTEN.read_text(encoding="utf-8"))
    lines = [
        "## 3. 文件裡的實測", "",
        "這些是別的文件量過的，角色用那個等級的標準裝備去算（量的時候 GM 給的裝備不一定一樣）。每格是「實測／估算」。", "",
    ]  # fmt: skip

    def cell(seen: float | None, said: float, *, zeny: bool = False) -> str:
        if seen is None:
            return "—"
        return f"{seen / 1000:.0f}k／{said / 1000:.0f}k" if zeny else f"{seen:,.0f}／{said:,.0f}"

    for table in data["tables"]:
        lines += [
            f"### {table['about']}（[{table['file']}](../../../2-dev/28-agent-testing/results/{table['file']})）", "",
            "| 路線 | Base | 地圖 | 擊殺／時 | 每隻掉血 | 撿到的 Zeny／時 | 用掉的 Zeny／時 |",
            "| --- | ---: | --- | ---: | ---: | ---: | ---: |",
        ]  # fmt: skip
        errors: dict[str, list[tuple[float, float]]] = defaultdict(list)
        for key, level, name, _, kills, lost, zeny, cost in table["rows"]:
            hour = reckon(nature.known, nature.known.grounds[name], normal.fighter(key, level), grounds.EXP)
            if hour is None:
                continue
            hour = all_there(hour)
            each = hour.lost_h / hour.kills_h
            for what, seen, said in (("擊殺", kills, hour.kills_h), ("撿到的 Zeny", zeny, hour.zeny_h)):
                if seen:
                    errors[what].append((seen, said))
            lines.append(
                f"| {normal.routes[key]['name']} | {level} | {place(nature, hour)} | {cell(kills, hour.kills_h)} | "
                f"{cell(lost, each)} | {cell(zeny, hour.zeny_h, zeny=True)} | {cell(cost, hour.cost_h, zeny=True)} |"
            )
        said = [
            f"{what} {middle:.2f} 倍、誤差倍數 {spread:.2f}（{count} 筆）"
            for what, pairs in errors.items()
            for count, middle, spread in [off(pairs)]
        ]
        lines += ["", f"中位數：{'；'.join(said)}。", ""]
    return lines
