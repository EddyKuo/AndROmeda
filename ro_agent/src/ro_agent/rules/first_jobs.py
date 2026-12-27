"""The first jobs that take only a talk: where their guilds are and what is said there.

Places, menus and gifts: rathena npc/re/jobs/1-1/*.txt and 1-1e/taekwon.txt, which ro_server runs too; the Chinese menus
as the client shows them: jobs_first.tsv and jobs_1_1e_01.tsv in tools/twro_text/tables. A server with other scripts
needs ``npc`` and ``options`` in the settings.
"""

from __future__ import annotations

from dataclasses import dataclass
from typing import Final

from ro_agent.rules.job_names import canonical

# NV_BASIC; F_CanChangeJob (npc/other/Global_Functions.txt) asks for more than 8.
BASIC_SKILL, BASIC_LEVEL = 1, 9
# F_CanOpenStorage in the same file.
STORAGE_LEVEL = 6
# clif_parse_ActionRequest_sub (map/clif.cpp).
SITTING_LEVEL = 3
JOB_LEVEL = 10
# From here on for a job that rules.job_tree does not know, when the settings do not say.
SECOND_JOB_LEVEL = 50
# Novice, high novice, baby novice.
NOVICES: Final = frozenset({0, 4001, 4023})

# What the academy gives beside the potions (npc/re/jobs/novice/academy.txt). Only a novice wears most of it, no shop
# takes it, and the storage takes hardly any: it weighs next to nothing and stays in the bag.
ACADEMY_GEAR: Final = frozenset({2352, 2510, 2414, 5055, 1243, 2112, 18730, 6593})


@dataclass(frozen=True, slots=True)
class Stop:
    place: tuple[str, tuple[int, int]]
    # The entry to pick in each menu, in the languages it may be shown in.
    menus: tuple[tuple[str, ...], ...]


@dataclass(frozen=True, slots=True)
class FirstJob:
    name: str
    english: str
    # The job itself, reborn, baby.
    ids: frozenset[int]
    stops: tuple[Stop, ...]
    # The town to be warped to for the guild.
    town: str
    # The weapon that comes with the job (0: none), and boxes of arrows.
    gift: int = 0
    boxes: tuple[int, ...] = ()
    # The free warper leads there, and no way that is free leads back.
    one_way: bool = False
    base_level: int = 0


def _ids(job: int) -> frozenset[int]:
    return frozenset({job, 4001 + job, 4023 + job})


_YES = ("是的，我要。", "Yes, I do.")
# He is talked to three times: to join, for his two questions, to be made one. Who comes back in the middle hears
# only the rest, so each menu may be any of these.
_PHOENIX = (
    *("好，我願意加入。", "Okay, I will join you."),
    *("正面迎擊。", "I face it head on."),
    *("接受差異，並從中學習", "Accept differences and learn from them"),
    *("是。", "Yes."),
)

FIRST_JOBS: Final = (
    FirstJob(
        "劍士",
        "Swordman",
        _ids(1),
        (Stop(("izlude_in", (74, 172)), (("我想成為劍士。", "I want to be a Swordman."), _YES)),),
        town="izlude",
        gift=13415,
    ),
    FirstJob(
        "魔法師",
        "Mage",
        _ids(2),
        (
            Stop(
                ("geffen_in", (164, 124)),
                (("我想成為魔法師", "I want to be a Mage"), ("我想成為魔法師。", "I want to be a Mage.")),
            ),
        ),
        town="geffen",
        gift=1639,
    ),
    FirstJob(
        "弓箭手",
        "Archer",
        _ids(3),
        (Stop(("payon_in02", (64, 71)), (("我想成為弓箭手。", "I want to be an Archer."),)),),
        town="payon",
        gift=1742,
        boxes=(12004, 12009, 12008),
    ),
    FirstJob(
        "服事",
        "Acolyte",
        _ids(4),
        (Stop(("prt_church", (184, 41)), (("轉職成服事。", "Change your job to acolyte."),)),),
        town="prontera",
        gift=1545,
    ),
    FirstJob(
        "商人",
        "Merchant",
        _ids(5),
        (Stop(("alberta_in", (53, 43)), (("我想成為商人。", "I want to be a merchant."),)),),
        town="alberta",
        gift=1381,
    ),
    FirstJob(
        "盜賊",
        "Thief",
        _ids(6),
        (
            # The guide takes the application, the man beside her changes the job.
            Stop(("moc_prydb1", (39, 129)), (("我想成為盜賊。", "I want to be a Thief."), ("是。", "Yes."), _YES)),
            Stop(("moc_prydb1", (42, 133)), ()),
        ),
        town="moc_ruins",
        gift=13041,
        one_way=True,
    ),
    FirstJob(
        "跆拳",
        "Taekwon",
        # The job itself, and baby.
        frozenset({4046, 4225}),
        (Stop(("payon_in01", (62, 10)), (_PHOENIX, _PHOENIX)),) * 3,
        town="payon",
        # Below that he sends one off to gain another level first.
        base_level=20,
    ),
)


def first_job(name: str) -> FirstJob | None:
    wanted = canonical(name)
    return next((job for job in FIRST_JOBS if job.name == wanted), None)
