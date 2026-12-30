"""Which job comes after which, from novice to the fourth: names, numbers, and the levels to go on at (265 §5.8).

Numbers: rathena src/common/mmo.hpp (e_job), with the mounted, dressed and baby forms. Names as twRO has them
(docs/1-guide/11-job-change/111). Levels: the most a job can reach in db/re/job_exp.yml, for the skill points; the
guilds of the third jobs take one at Job 50, but nobody comes back for the points left behind. Base levels are what
the scripts ask for (npc/jobs/valkyrie.txt, npc/re/jobs).
"""

from __future__ import annotations

from collections.abc import Iterable
from dataclasses import dataclass
from functools import cache, cached_property, lru_cache
from typing import Final

from ro_agent.rules.job_forms import NORMAL, form_of
from ro_agent.rules.job_names import canonical

# To be born anew; the high novice.
REBIRTH: Final = "轉生"
HIGH_NOVICE: Final = 4001
# Novice and baby novice: with the one above first_jobs.NOVICES.
YOUNG: Final = frozenset({0, 4023})
FIRST, SECOND, REBORN, TOP_SECOND, THIRD, FOURTH = range(1, 7)


@dataclass(frozen=True, slots=True)
class Job:
    name: str
    # The constant of rathena without Job_, as ``job`` in the files of the quests.
    constant: str
    tier: int
    ids: frozenset[int]
    # Those of a first or third job after the rebirth: same name, same guild. Only these third jobs go on to a fourth.
    high: frozenset[int] = frozenset()
    # What it can be reached from, the usual way first. For a reborn second job the plain one: the rebirth and the first
    # job once more lie between.
    after: tuple[str, ...] = ()
    job_level: int = 0
    base_level: int = 0
    also: tuple[str, ...] = ()
    sex: str = ""

    @property
    def every(self) -> frozenset[int]:
        return self.ids | self.high


def _job(name: str, constant: str, tier: int, ids: Iterable[int], *after: str, **more: object) -> Job:
    return Job(name, constant, tier, frozenset(ids), after=after, **more)  # type: ignore[arg-type]


def _first(name: str, constant: str, number: int, *also: str) -> Job:
    ids, high = frozenset({number, 4023 + number}), frozenset({4001 + number})
    return Job(name, constant, FIRST, ids, high, job_level=10, also=also)


# rathena's JOB_*_T and their mounted forms.
_REBORN_THIRD: Final = frozenset({*range(4060, 4066), *range(4073, 4080), 4081, 4083, 4085, 4087})


def _line(first: str, *steps: tuple[str, str, tuple[int, ...]], sex: str = "") -> tuple[Job, ...]:
    """The usual way from a first job on: second, reborn second, third (from either), fourth."""
    (a, a_id, a_ids), (b, b_id, b_ids), (c, c_id, c_ids), (d, d_id, d_ids) = steps
    plain, high = frozenset(c_ids) - _REBORN_THIRD, _REBORN_THIRD & frozenset(c_ids)
    return (
        _job(a, a_id, SECOND, a_ids, first, job_level=50, sex=sex),
        _job(b, b_id, TOP_SECOND, b_ids, a, job_level=50, sex=sex),
        _job(c, c_id, THIRD, plain, b, a, high=high, job_level=70, base_level=99, sex=sex),
        _job(d, d_id, FOURTH, d_ids, c, job_level=70, base_level=200, sex=sex),
    )


JOBS: Final[tuple[Job, ...]] = (
    _first("劍士", "Swordman", 1),
    _first("魔法師", "Mage", 2),
    _first("弓箭手", "Archer", 3),
    _first("服事", "Acolyte", 4),
    _first("商人", "Merchant", 5),
    _first("盜賊", "Thief", 6),
    _job(REBIRTH, "Novice_High", REBORN, {HIGH_NOVICE}, job_level=50, base_level=99, also=("進階初學者", "Rebirth")),
    *_line(
        "劍士",
        ("騎士", "Knight", (7, 13, 4030, 4036)),
        ("騎士領主", "Lord_Knight", (4008, 4014)),
        ("盧恩騎士", "Rune_Knight", (4054, 4060, 4080, 4081, 4096, 4109)),
        ("盧恩龍爵", "Dragon_Knight", (4252, 4280)),
    ),
    *_line(
        "劍士",
        ("十字軍", "Crusader", (14, 21, 4037, 4044)),
        ("聖殿十字軍", "Paladin", (4015, 4022)),
        ("皇家禁衛隊", "Royal_Guard", (4066, 4073, 4082, 4083, 4102, 4110)),
        ("帝國聖衛軍", "Imperial_Guard", (4258, 4281)),
    ),
    *_line(
        "魔法師",
        ("巫師", "Wizard", (9, 4032)),
        ("超魔導師", "High_Wizard", (4010,)),
        ("咒術士", "Warlock", (4055, 4061, 4097)),
        ("禁咒魔導士", "Arch_Mage", (4255,)),
    ),
    *_line(
        "魔法師",
        ("賢者", "Sage", (16, 4039)),
        ("智者", "Professor", (4017,)),
        ("妖術師", "Sorcerer", (4067, 4074, 4103)),
        ("元素支配者", "Elemental_Master", (4261,)),
    ),
    *_line(
        "弓箭手",
        ("獵人", "Hunter", (11, 4034)),
        ("神射手", "Sniper", (4012,)),
        ("遊俠", "Ranger", (4056, 4062, 4084, 4085, 4098, 4111)),
        ("風鷹狩獵者", "Windhawk", (4257, 4278)),
    ),
    *_line(
        "弓箭手",
        ("吟遊詩人", "Bard", (19, 4042)),
        ("搞笑藝人", "Clown", (4020,)),
        ("宮廷樂師", "Minstrel", (4068, 4075, 4104)),
        ("天籟頌者", "Troubadour", (4263,)),
        sex="male",
    ),
    *_line(
        "弓箭手",
        ("舞孃", "Dancer", (20, 4043)),
        ("冷豔舞姬", "Gypsy", (4021,)),
        ("浪姬舞者", "Wanderer", (4069, 4076, 4105)),
        ("樂之舞靈", "Trouvere", (4264,)),
        sex="female",
    ),
    *_line(
        "服事",
        ("祭司", "Priest", (8, 4031)),
        ("神官", "High_Priest", (4009,)),
        ("大主教", "Arch_Bishop", (4057, 4063, 4099)),
        ("樞機主教", "Cardinal", (4256,)),
    ),
    *_line(
        "服事",
        ("武道家", "Monk", (15, 4038)),
        ("武術宗師", "Champion", (4016,)),
        ("修羅", "Sura", (4070, 4077, 4106)),
        ("聖裁者", "Inquisitor", (4262,)),
    ),
    *_line(
        "商人",
        ("鐵匠", "Blacksmith", (10, 4033)),
        ("神工匠", "Whitesmith", (4011,)),
        ("機械工匠", "Mechanic", (4058, 4064, 4086, 4087, 4100, 4112)),
        ("機甲神匠", "Meister", (4253, 4279)),
    ),
    *_line(
        "商人",
        ("鍊金術師", "Alchemist", (18, 4041)),
        ("創造者", "Creator", (4019,)),
        ("基因學者", "Genetic", (4071, 4078, 4107)),
        ("生命締造者", "Biolo", (4259,)),
    ),
    *_line(
        "盜賊",
        ("刺客", "Assassin", (12, 4035)),
        ("十字刺客", "Assassin_Cross", (4013,)),
        ("十字斬首者", "Guillotine_Cross", (4059, 4065, 4101)),
        ("十字影武", "Shadow_Cross", (4254,)),
    ),
    *_line(
        "盜賊",
        ("流氓", "Rogue", (17, 4040)),
        ("神行太保", "Stalker", (4018,)),
        ("魅影追蹤者", "Shadow_Chaser", (4072, 4079, 4108)),
        ("深淵追跡者", "Abyss_Chaser", (4260,)),
    ),
    # The others are not reborn. Their first jobs from novice on:
    _job(
        "跆拳",
        "Taekwon",
        FIRST,
        (4046, 4225),
        job_level=10,
        base_level=20,
        also=("跆拳少年少女", "跆拳少年", "跆拳少女"),
    ),
    _job("忍者", "Ninja", FIRST, (25, 4222), job_level=10),
    _job("槍手", "Gunslinger", FIRST, (24, 4228), job_level=10, also=("神槍手",)),
    _job("超級初學者", "Super_Novice", FIRST, (23, 4045), job_level=10, base_level=45, also=("SuperNovice",)),
    # Made as a new character.
    _job("召喚師", "Summoner", FIRST, (4218, 4220)),
    _job("拳聖", "Star_Gladiator", SECOND, (4047, 4048, 4226, 4238), "跆拳", job_level=50),
    _job("拳皇", "Star_Emperor", THIRD, (4239, 4241, 4243, 4244), "拳聖", job_level=50, base_level=99, also=("星帝",)),
    _job("天帝", "Sky_Emperor", FOURTH, (4302, 4316), "拳皇", job_level=70, base_level=200),
    _job("悟靈士", "Soul_Linker", SECOND, (4049, 4227), "跆拳", job_level=50),
    _job("獵靈士", "Soul_Reaper", THIRD, (4240, 4242), "悟靈士", job_level=50, base_level=99),
    _job("契靈士", "Soul_Ascetic", FOURTH, (4303,), "獵靈士", job_level=70, base_level=200),
    _job("日影忍者", "Kagerou", THIRD, (4211, 4223), "忍者", job_level=70, base_level=99, sex="male"),
    _job("流浪忍者", "Shinkiro", FOURTH, (4304,), "日影忍者", job_level=70, base_level=200, sex="male"),
    _job("月影忍者", "Oboro", THIRD, (4212, 4224), "忍者", job_level=70, base_level=99, sex="female"),
    _job("疾風忍者", "Shiranui", FOURTH, (4305,), "月影忍者", job_level=70, base_level=200, sex="female"),
    _job("叛亂者", "Rebellion", THIRD, (4215, 4229), "槍手", job_level=70, base_level=99, also=("反叛者",)),
    _job("夜行使", "Night_Watch", FOURTH, (4306,), "叛亂者", job_level=70, base_level=200),
    _job(
        "擴充型超級初學者",
        "Super_Novice_E",
        THIRD,
        (4190, 4191),
        "超級初學者",
        job_level=99,
        base_level=99,
        also=("進階超級初學者",),
    ),
    _job("終極初學者", "Hyper_Novice", FOURTH, (4307,), "擴充型超級初學者", job_level=70, base_level=200),
    _job("魂靈師", "Spirit_Handler", FOURTH, (4308,), "召喚師", job_level=60, base_level=200),
)


class _Index:
    @cached_property
    def by_word(self) -> dict[str, Job]:
        return {_plain(word): job for job in JOBS for word in (job.name, job.constant, *job.also)}

    @cached_property
    def by_id(self) -> dict[int, Job]:
        return {number: job for job in JOBS for number in job.every}


_INDEX = _Index()


def _plain(word: str) -> str:
    return word.casefold().replace("_", "").replace(" ", "").strip()


# Asked some hundred times for each decision, always for the same few names.
@lru_cache(maxsize=1024)
def find(word: str) -> Job | None:
    """By its name in the game, another name for it, or that of rathena."""
    return _INDEX.by_word.get(_plain(word)) or _INDEX.by_word.get(_plain(canonical(word)))


def of(job_id: int | None) -> Job | None:
    """The novice has none."""
    return None if job_id is None else _INDEX.by_id.get(job_id)


def line_of(job_id: int | None) -> list[Job]:
    """This job and all that it can have been before."""
    job = of(job_id)
    line, todo = ([job], list(job.after)) if job is not None else ([], [])
    while todo:
        if (earlier := find(todo.pop())) is not None and earlier not in line:
            line.append(earlier)
            todo += earlier.after
    return line


def next_of(job_id: int | None, sex: str | None = None) -> Job | None:
    """What this job goes on to on the usual way: a second one to its reborn form. None: it is the last, or a third job
    that has never been born anew. Of several the first one."""
    job = of(job_id)
    if job is None:
        return None
    fits = [other for other in JOBS if job.name in other.after and sex in (None, other.sex or sex)]
    found = min(fits, key=lambda other: other.tier, default=None)
    return None if found is None or not_reborn(found.name, job_id) else found


def official(word: str) -> str:
    """The name we use for it. One that is not known stays as it is."""
    job = find(word)
    return word.strip() if job is None else job.name


@cache
def way(name: str) -> tuple[str, ...]:
    """All that one becomes on the usual way to this job, itself last."""
    job = find(name)
    if job is None:
        return (name,)
    if not job.after:
        return (job.name,)
    # Who begins as a summoner has been one from the start.
    before = way(job.after[0]) if (last := find(job.after[0])) and last.job_level else ()
    return (*before, REBIRTH, job.name) if job.tier == TOP_SECOND else (*before, job.name)


def filled(names: Iterable[tuple[str, bool]]) -> list[tuple[str, int]]:
    """The jobs written, with those that are missing between them: (name, which of the written ones it is for).
    With each name, whether the player has said from what job it is to be reached: then nothing goes before it."""
    found: list[tuple[str, int]] = []
    for index, (name, told) in enumerate(names):
        job, done = find(name), [known for known, _ in found]
        if job is not None and not told and not (done and done[-1] in job.after and job.tier != TOP_SECOND):
            steps = way(job.name)[:-1]
            known = max((at + 1 for at, step in enumerate(steps) if step in done), default=0)
            missing = steps[known:]
            if TOP_SECOND in (job.tier, *map(_tier, missing)) and REBIRTH in done and steps[0] not in done:
                # The rebirth is written and what goes before it is not. The high novice becomes the first job again.
                missing = (steps[0], *missing)
            found += [(step, index) for step in missing]
        found.append((official(name), index))
    return found


def sex_for(names: Iterable[str]) -> str:
    """What a character has to be that is to become all of this: the first job that takes only one sex says it."""
    return next((job.sex for name in names if (job := find(name)) is not None and job.sex), "male")


def _tier(name: str) -> int:
    job = find(name)
    return 0 if job is None else job.tier


def dead_end(name: str, earlier: Iterable[str]) -> str:
    """The third job through which this fourth one is not to be reached, because the plan leaves out the rebirth.
    ``earlier``: also the jobs that the entries before it say they begin from."""
    job, done = find(name), [official(step) for step in earlier]
    third = find(job.after[0]) if job is not None and job.tier == FOURTH else None
    if third is None or not third.high or third.name not in done or REBIRTH in done:
        return ""
    reborn, plain = third.after[:2]
    return third.name if plain in done and reborn not in done else ""


def not_reborn(name: str, job_id: int | None) -> bool:
    """Whether this is the third job before that fourth one, in the form that has never been born anew."""
    job = find(name)
    third = find(job.after[0]) if job is not None and job.tier == FOURTH else None
    return third is not None and bool(third.high) and job_id in third.ids - third.high


def unreborn(name: str, earlier: Iterable[str], from_job: str = "") -> bool:
    """Whether the plan goes to this third job straight from the plain second one."""
    job, done = find(name), [step for step in (from_job, *earlier) if step]
    if job is None or job.tier != THIRD or len(job.after) < 2 or REBIRTH in done:
        return False
    reborn, plain = job.after[:2]
    known = [found.name for step in done if (found := find(step)) is not None]
    return plain in known and reborn not in known


def before(name: str, earlier: Iterable[str] = ()) -> frozenset[int]:
    """The numbers from which one goes on to this job; ``earlier``: what stands before it in the settings. A knight
    whose plan has the rebirth does not go past it to a third job."""
    return _before(name, tuple(earlier))


@lru_cache(maxsize=1024)
def _before(name: str, earlier: tuple[str, ...]) -> frozenset[int]:
    job = find(name)
    if job is None:
        return frozenset()
    if job.tier == FIRST:
        # Nobody is made a summoner later.
        return frozenset() if not job.job_level else YOUNG | ({HIGH_NOVICE} if job.high else set())
    done = [step for step in earlier if step]
    if job.tier == REBORN:
        seconds = [other for other in JOBS if other.tier == SECOND and any(o.after[:1] == (other.name,) for o in _TOPS)]
        some = [other for other in seconds if other.name in done] or seconds
        return frozenset().union(*(other.ids for other in some))
    if job.tier == TOP_SECOND:
        second = find(job.after[0])
        first = find(second.after[0]) if second is not None else None
        return first.high if first is not None else frozenset()
    last = next((step for step in reversed(done) if step in job.after), None)
    some = [other for step in ([last] if last else job.after) if (other := find(step)) is not None]
    return frozenset().union(*((other.high or other.ids) if job.tier == FOURTH else other.ids for other in some))


#: What the guilds ask for at least when the file of the quest does not say (rathena npc/jobs/2-1, 2-2: JobLevel < 40).
LEAST_JOB: Final = {FIRST: 10, SECOND: 40}
#: The most that a job before the third can reach (rathena db/re/job_exp.yml).
MOST_BASE: Final = 99

_TOPS: Final = tuple(job for job in JOBS if job.tier == TOP_SECOND)
# The novice, and the first and second jobs with a reborn form that were not born anew.
_UNBORN: Final = frozenset({0}) | {
    number for top in _TOPS for job in line_of(min(top.ids))[1:] for number in job.ids if form_of(number) == NORMAL
}


def may_be_reborn(job_id: int | None) -> bool:
    return job_id in _UNBORN
