"""The tables of docs/1-guide/15-agent-routes/152: the best maps of every ten levels for each way to fight, and what a
whole career takes at x1, in hours and in Zeny. Used by build_agent_grounds.py.
"""

from __future__ import annotations

from collections.abc import Mapping, Sequence
from dataclasses import dataclass
from pathlib import Path

from ground_fighters import Normal
from ground_nature import Nature
from rank_hunting_spots import body

from ro_agent.rules import job_tree
from ro_agent.rules.grounds import DEADLY, EXP, MONEY, SAFETY, Yield, paid_for

FOLDER = "152-map-yields"
#: Number, file, title and the keys of the routes begin so.
FAMILIES = (
    ("152a", "swordman", "劍士系", ("knight_", "crusader_")),
    ("152b", "mage", "法師系", ("mage_", "sage_")),
    ("152c", "archer", "弓箭手系", ("bow", "falcon", "trap", "song")),
    ("152d", "acolyte", "服事系", ("acolyte_", "monk_")),
    ("152e", "merchant", "商人系", ("smith_", "alchemist_")),
    ("152f", "thief", "盜賊系", ("katar", "burst", "dual", "breaker", "rogue_")),
    ("152g", "expanded", "擴充職業和初心者", ()),
)
#: Way to fight of the first job, for a route that begins with the second one.
BEFORE = {
    "falcon": "bow", "trap": "bow", "song": "bow", "song_sonic": "bow_shower", "song_support": "bow",
    "burst": "katar", "dual": "katar", "breaker": "katar", "rogue_dagger": "katar", "rogue_magic": "katar",
    "knight_spear": "knight_twohand", "knight_bowling": "knight_twohand", "knight_breath": "knight_twohand",
    "crusader_spear": "knight_twohand", "crusader_cross": "knight_twohand", "crusader_shield": "knight_twohand",
    "sage_elemental": "mage_fire", "sage_fist": "mage_fire", "mage_ice": "mage_fire", "mage_soul": "mage_fire",
    "monk_combo": "acolyte_battle", "monk_asura": "acolyte_battle", "acolyte_battle": "acolyte_exorcist",
    "smith_cart": "smith_axe", "smith_mech": "smith_axe", "alchemist_cart": "smith_axe",
    "alchemist_cannon": "smith_axe", "alchemist_acid": "smith_axe", "soul_magic": "taekwon_sun",
    "soul_spirit": "taekwon_sun", "soul_support": "taekwon_sun", "ninja_throw_4th": "ninja_throw",
}  # fmt: skip
#: What the rebirth costs (docs/1-guide/11-job-change).
REBIRTH_ZENY = 1_285_000
#: The rates of a server for which the way to the fourth job is told, experience and drops alike.
RATES = (1, 10, 50, 100, 500, 1000)
CAT = "召喚師"
#: To this level a career is reckoned: from there to 275 one needs twenty times as much as for all levels before.
LAST = 250
Found = Mapping[tuple[str, int], tuple[dict[str, list[Yield]], list[Yield]]]


@dataclass
class Leg:
    """From one change of the job to the next."""

    job: str
    begins: int
    ends: int
    job_level: int
    hours: float
    zeny: float
    spent: float


class Careers:
    def __init__(self, normal: Normal, found: Found, bands: Sequence[int]) -> None:
        self.normal, self.found, self.bands = normal, found, bands
        rathena = normal.nature.rathena
        self.base: dict[str, dict[int, int]] = {}
        self.job: dict[str, dict[int, int]] = {}
        for row in body(rathena / "db/re/job_exp.yml"):
            for job in row["Jobs"]:
                if "BaseExp" in row:
                    self.base[job.lower()] = {entry["Level"]: entry["Exp"] for entry in row["BaseExp"]}
                if "JobExp" in row:
                    self.job[job.lower()] = {entry["Level"]: entry["Exp"] for entry in row["JobExp"]}

    def hour_at(self, key: str, level: int, *, for_job: bool) -> Yield | None:
        """At that level on the best maps of the route, or of the one that the first job follows. What the ground for
        experience costs more than it brings is earned on the best one for money: both together make this hour."""
        at = max(n for n, low in enumerate(self.bands) if low <= level)
        while (found := self.found.get((key, at))) is None or not found[0][EXP]:
            if (before := BEFORE.get(key, "novice" if key != "novice" else "")) == "":
                return None
            key = before
        hours, earner = found[0][EXP], next(iter(found[0][MONEY]), None)
        hour = max(hours[:5], key=lambda each: each.job_h) if for_job else hours[0]
        if hour.net_h >= 0 or earner is None or earner.net_h <= 0:
            return hour
        there = earner.net_h / (earner.net_h - hour.net_h)
        return hour._replace(
            exp_h=there * hour.exp_h + (1 - there) * earner.exp_h,
            job_h=there * hour.job_h + (1 - there) * earner.job_h,
            zeny_h=there * hour.zeny_h + (1 - there) * earner.zeny_h,
            cost_h=there * hour.cost_h + (1 - there) * earner.cost_h,
            net_h=0.0,
        )

    def leg(self, key: str, constant: str, begins: int, base: int, job_level: int) -> Leg | None:
        """Until both levels are reached. At the last Base level that is asked for it stays until the job is there."""
        need, more = self.base[constant], self.job[constant]
        level, job, hours, zeny, spent = begins, 1, 0.0, 0.0, 0.0
        base_left, job_left = float(need.get(level, 0)), float(more.get(1, 0))
        weapon, cards = 0, tuple[int, ...]()
        while level < base or job < job_level:
            held = self.normal.held(key, max(low for low in self.bands if low <= level))
            if held is not None and held.item != weapon:
                # What only a monster gives is hunted for when it is due. The experience of these hours is left out.
                weapon, cards, hours = held.item, (), hours + held.hours
            if held is not None and held.cards and held.cards != cards:
                cards, hours = held.cards, hours + held.card_hours
            hour = self.hour_at(key, level, for_job=level >= base)
            if hour is None or hour.exp_h <= 0 or hour.job_h <= 0:
                return None
            next_base = base_left / hour.exp_h if level in need and base_left else float("inf")
            next_job = job_left / hour.job_h if job < job_level else float("inf")
            took = min(next_base, next_job)
            if took == float("inf"):
                return None
            hours, zeny, spent = hours + took, zeny + took * hour.zeny_h, spent + took * hour.cost_h
            base_left, job_left = base_left - took * hour.exp_h, job_left - took * hour.job_h
            if next_base <= took:
                level += 1
                base_left = float(need.get(level, 0))
            if next_job <= took:
                job += 1
                job_left = float(more.get(job, 0))
        return Leg(constant, begins, level, job, hours, zeny, spent)

    def legs(self, key: str) -> list[Leg]:
        """From novice to the end of the fourth job, by the usual way (job_tree)."""
        route = self.normal.routes[key]
        last = next((j for name in reversed(route["jobs"]) if (j := job_tree.find(name)) is not None), None)
        if last is None or last.tier != job_tree.FOURTH:
            return []
        jobs = [job for name in job_tree.way(last.name) if (job := job_tree.find(name)) is not None]
        if last.after == (CAT,) and (cat := job_tree.find(CAT)) is not None:
            # It changes its job only once, and no novice comes before it.
            jobs.insert(0, cat)
        found: list[Leg] = []
        level, reborn = 1, False
        first = jobs[0]
        steps: list[tuple[str, int, int]] = []
        if first.name != CAT:
            steps.append(("novice", max(1, first.base_level), 10))
        for at, job in enumerate(jobs):
            after = jobs[at + 1] if at + 1 < len(jobs) else None
            if job.tier == job_tree.REBORN:
                steps.append(("novice_high", 1, 10))
                steps.append((f"{first.constant.lower()}_high", 1, 50))
                continue
            until = after.base_level if after is not None else self.last_level(job.constant.lower())
            # Everyone is Job 50 before the second job; the last one is reached for its own sake.
            most = 50 if job.tier in (job_tree.FIRST, job_tree.SECOND) else 70 if job.tier < job_tree.FOURTH else 1
            if job.name == CAT and after is not None:
                most = after.job_level
            steps.append((job.constant.lower(), until, min(most, 1 + max(self.job.get(job.constant.lower(), {1: 0})))))
        for constant, base, job_level in steps:
            if constant == "novice_high" and not reborn:
                level, reborn = 1, True
            leg = self.leg(key, constant, level, max(level, base), job_level)
            if leg is None:
                return found
            found.append(leg)
            level = leg.ends
        return found

    def last_level(self, constant: str) -> int:
        """Where the page ends: from here on a level takes longer than all before together."""
        return min(LAST, 1 + max(self.base.get(constant, {274: 0})))


def money(value: float) -> str:
    return f"{value / 1e6:,.1f} 百萬" if abs(value) >= 1e6 else f"{int(round(value, -2)):,}"


def big(value: float) -> str:
    return f"{value / 1e8:,.2f} 億" if value >= 1e8 else f"{value / 1e4:,.1f} 萬" if value >= 1e4 else f"{value:,.0f}"


def hours(value: float) -> str:
    return f"{value:.1f}" if value < 100 else f"{value:,.0f}"


def careers(docs: Path, nature: Nature, normal: Normal, found: Found, bands: Sequence[int]) -> dict[Path, str]:
    made: dict[Path, str] = {}
    left = [key for key in dict.fromkeys(key for key, _ in found)]
    all_legs = Careers(normal, found, bands)
    for number, file, title, begins in FAMILIES:
        mine = [key for key in left if key.startswith(begins)] if begins else list(left)
        left = [key for key in left if key not in mine]
        made[docs / FOLDER / f"{number}-{file}.md"] = family(number, title, mine, nature, normal, found, bands)
    made[docs / FOLDER / "152h-careers.md"] = whole(
        all_legs, normal, [key for key in dict.fromkeys(k for k, _ in found)]
    )
    made[docs / FOLDER / "152j-routes.md"] = routes_checked(nature, normal, found, bands)
    return made


HEAD = "> 這一頁由 `tools/datagen/build_agent_grounds.py` 產生，請不要手改。怎麼算的、誤差多大，見 [152](../152-map-yields.md)。\n"


#: A route is worth a look where it brings less than this of what the best map does.
SLOW = 0.4


def routes_checked(nature: Nature, normal: Normal, found: Found, bands: Sequence[int]) -> str:
    """Where the normal character of a route dies too often on the map of its route, or could have it much better."""
    lines = ["# 152j 路線的圖合不合適", "", HEAD]
    lines += [
        f"把每條路線自己的圖和同等級最好的圖比。只列兩種：標準角色在那裡一小時會死超過 {DEADLY:g} 次，"
        f"或 Base 經驗不到最好那張的 {SLOW:.0%}（打補給錢的時間算在內）。這是估算，改路線之前先看有沒有實測過。",
        "", "| 路線 | Base | 路線的圖 | 死亡 | Base 經驗 | 最好的圖 | 死亡 | Base 經驗 |",
        "| --- | --- | --- | ---: | ---: | --- | ---: | ---: |",
    ]  # fmt: skip
    seen = bad = slow = 0
    for (key, at), (best, mine) in found.items():
        if not best[EXP]:
            continue
        earns, top = max(hour.net_h for hour in best[EXP]), best[EXP][0]
        for hour in mine:
            seen += 1
            risky, behind = hour.danger > DEADLY, paid_for(hour, earns) < SLOW * paid_for(top, earns)
            bad, slow = bad + risky, slow + (behind and not risky)
            if risky or behind:
                high = bands[at + 1] - 1 if at + 1 < len(bands) else 275
                lines.append(
                    f"| {normal.routes[key]['name']} | {bands[at]}–{high} | {place(nature, hour)} | {hour.danger:.1f} | "
                    f"{big(hour.exp_h)} | {place(nature, top)} | {top.danger:.1f} | {big(top.exp_h)} |"
                )
    lines += ["", f"一共比了 {seen} 段：太危險 {bad} 段，太慢 {slow} 段。", "", "[回 152](../152-map-yields.md)"]
    return "\n".join(lines) + "\n"


def place(nature: Nature, hour: Yield | None) -> str:
    return "—" if hour is None else f"{nature.title(hour.map)}（`{hour.map}`）"


def family(
    number: str, title: str, keys: Sequence[str], nature: Nature, normal: Normal, found: Found, bands: Sequence[int]
) -> str:
    lines = [f"# {number} {title}：每張圖一小時的收入和危險", "", HEAD, "倍率 1 倍。「死亡」是預計一小時死幾次。", ""]
    for key in keys:
        lines += [f"## {normal.routes[key]['name']}", ""]
        lines += [
            "| Base 等級 | 練等最快 | Base／Job 經驗 | 淨賺 | 死亡 | 賺錢最多 | 淨賺 | 主要賣 | 死亡 | 最安全 | Base 經驗 | 死亡 |",
            "| --- | --- | --- | ---: | ---: | --- | ---: | --- | ---: | --- | ---: | ---: |",
        ]
        for at, low in enumerate(bands):
            if (key, at) not in found:
                continue
            best = found[key, at][0]
            exp, zeny, safe = (next(iter(best[aim]), None) for aim in (EXP, MONEY, SAFETY))
            high = bands[at + 1] - 1 if at + 1 < len(bands) else 275
            if exp is None or zeny is None or safe is None:
                lines.append(f"| {low}–{high} | 沒有夠安全的圖 |  |  |  |  |  |  |  |  |  |  |")
                continue
            sells = "、".join(name for _, name, _ in nature.sold_on(zeny.map)[:2])
            lines.append(
                f"| {low}–{high} | {place(nature, exp)} | {big(exp.exp_h)}／{big(exp.job_h)} | {money(exp.net_h)} | "
                f"{exp.danger:.1f} | {place(nature, zeny)} | {money(zeny.net_h)} | {sells} | {zeny.danger:.1f} | "
                f"{place(nature, safe)} | {big(safe.exp_h)} | {safe.danger:.1f} |"
            )
        lines.append("")
    lines.append("[回 152](../152-map-yields.md)")
    return "\n".join(lines) + "\n"


def whole(all_legs: Careers, normal: Normal, keys: Sequence[str]) -> str:
    lines = ["# 152h 一條路練到四轉要多久、賺多少", "", HEAD]
    lines += [
        "倍率 1 倍，一個人練，一直待在每個等級練等最快、而且夠安全的圖；那張圖虧的錢先去最賺錢的圖打回來，時間也算在內。"
        "只算打怪的經驗，不算任務、組隊和經驗加倍的道具。"
        "Base 95 以後拿[裝備清單](../../../5-research/506-gear-100-200.md)上的武器，要專程去打的那幾十小時也算進去。"
        "伺服器是 N 倍經驗，打怪的時間大約是 N 分之一。",
        "",
        "| 路線 | 一轉（Job 50） | 二轉（99／50） | 轉生後到 99／70 | 三轉到 200／70 | 四轉到 250 | 合計小時 | 賣掉的 | 補給 | 剩下 |",
        "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |",
    ]
    until: dict[str, tuple[float, str]] = {}
    for key in keys:
        legs = all_legs.legs(key)
        if not legs:
            continue
        part = {"一": 0.0, "二": 0.0, "生": 0.0, "三": 0.0, "四": 0.0}
        reborn = False
        for leg in legs:
            job = job_tree.find(leg.job)
            tier = job.tier if job is not None else 0
            reborn = reborn or leg.job == "novice_high"
            if job is not None and job.name == CAT:
                tier = job_tree.THIRD
            name = "四" if tier == job_tree.FOURTH else "三" if tier == job_tree.THIRD else "生" if reborn else ""
            part[name or ("二" if tier == job_tree.SECOND else "一")] += leg.hours
        if part["四"]:
            took = sum(part.values()) - part["四"], normal.routes[key]["name"]
            # A bard and a dancer walk the same way, as do the two kinds of ninja.
            for job in filter(None, map(job_tree.find, normal.routes[key]["jobs"])):
                if job.tier == job_tree.FOURTH:
                    until[job.name] = min(until.get(job.name, took), took)
        earned, spent = sum(leg.zeny for leg in legs), sum(leg.spent for leg in legs)
        spent += REBIRTH_ZENY if reborn else 0
        cells = [hours(part[name]) if part[name] else "—" for name in part]
        lines.append(
            f"| {normal.routes[key]['name']} | {' | '.join(cells)} | {hours(sum(part.values()))} | {money(earned)} | "
            f"{money(spent)} | {money(earned - spent)} |"
        )
    lines += ["", "召喚師中間不轉職，從 1 級到 200／60 都算在三轉那一欄。", ""]
    lines += ["只到 Base 250：250 到 275 要的經驗，大約是前面全部加起來的 20 倍。", ""]
    lines += [f"補給含轉生的 {REBIRTH_ZENY:,} Zeny，不含裝備、精煉和卡片。", ""]
    lines += by_rate(until)
    lines += ["[回 152](../152-map-yields.md)"]
    return "\n".join(lines) + "\n"


def by_rate(until: Mapping[str, tuple[float, str]]) -> list[str]:
    """How long until the fourth job where the server gives more. The time of the quests is left out: it stays."""
    lines = [
        "## 伺服器開 N 倍時，多久能四轉",
        "",
        "從 1 級練到 Base 200、三轉 Job 70（召喚師是 Job 60），每個職業取上表最快的一條路線。經驗和掉寶都開 N 倍，照 N 分之一算。"
        "轉職任務和走路的時間不會變短，沒有算進去；倍率高時這一段比打怪還久。",
        "",
        "| 四轉職業 | 最快的路線 | " + " | ".join(f"{rate:,} 倍" for rate in RATES) + " |",
        "| --- | --- |" + " ---: |" * len(RATES),
    ]
    for job, (took, name) in sorted(until.items(), key=lambda row: row[1]):
        lines.append(f"| {job} | {name} | " + " | ".join(f"{hours(took / rate)} 小時" for rate in RATES) + " |")
    return [*lines, ""]
