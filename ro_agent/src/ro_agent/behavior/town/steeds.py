"""Birds and beasts for hire: the Peco Peco, its successors of the third jobs, and the falcon. No skill or item gives
one: the breeder does, for money, and after a rebirth or a talk that wants us on foot we need another one.

Who takes whom, and for how much: rathena npc/merchants/renters.txt and npc/re/merchants/renters.txt,
commit 1c33058."""

from __future__ import annotations

from dataclasses import dataclass

from ro_agent.behavior import mounts
from ro_agent.behavior.situation import Outcome, Situation
from ro_agent.behavior.town import goods, rental, talk, travel, warper
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip, wings_home
from ro_agent.engine.types import Unit
from ro_agent.rules import job_tree
from ro_agent.rules.names import id_of

ERRAND = "steed"
RIDING, CAVALIER, FALCONRY, DRAGON_TRAINING, MADO_LICENCE = 63, 64, 127, 2007, 2255
#: From this level on nobody strikes slower on it than on foot.
NO_SLOWER = 5
MOUNTED, CASH, WARG, MADO = "騎乘", "商城坐騎", "騎狼", "魔導機甲"
# "State" in db/re/skill_db.yml.
SPEAR = frozenset({57})
BREATH = frozenset({2008, 2009, 5004, 6001})
MACHINE = frozenset({*range(2256, 2266), *range(2267, 2276), 6002, 6003, 6508})


@dataclass(frozen=True, slots=True)
class Steed:
    rental: rental.Rental
    place: Place
    # The town the free warper knows, when the breeder is indoors.
    town: str
    jobs: frozenset[str]
    # What the breeder asks for.
    learned: int
    # Worth it with this one at NO_SLOWER, or with one of these in the plan.
    training: int = 0
    skills: frozenset[int] = frozenset()


YES = ("是", "是。", "Yes", "Yes.")
_MASTER = Place("prontera", (130, 213))


def _steed(thing: str, fee: int, options: tuple[str, ...], place: Place, *more: object, **also: object) -> Steed:
    return Steed(rental.Rental(ERRAND, thing, fee, options), place, *more, **also)  # type: ignore[arg-type]


FALCON = _steed(
    "獵鷹",
    2_500,
    ("租獵鷹", "Rent Falcon"),
    Place("hu_in01", (381, 304)),
    "hugel",
    frozenset({"Hunter", "Sniper", "Ranger", "Windhawk"}),
    FALCONRY,
)
STEEDS = (
    _steed(
        "大嘴鳥",
        2_500,
        ("租大嘴鳥", "Rent Peco Peco"),
        Place("prontera", (55, 350)),
        "prontera",
        frozenset({"Knight", "Lord_Knight"}),
        RIDING,
        CAVALIER,
        SPEAR,
    ),
    _steed(
        "大嘴鳥",
        3_500,
        ("租大嘴鳥", "Rent a PecoPeco"),
        Place("prontera", (232, 318)),
        "prontera",
        frozenset({"Crusader", "Paladin"}),
        RIDING,
        CAVALIER,
    ),
    _steed(
        "飛龍",
        0,
        YES,
        _MASTER,
        "prontera",
        frozenset({"Rune_Knight", "Dragon_Knight"}),
        RIDING,
        DRAGON_TRAINING,
        BREATH,
    ),
    _steed("獅鷲獸", 0, YES, _MASTER, "prontera", frozenset({"Royal_Guard", "Imperial_Guard"}), RIDING, CAVALIER),
    _steed(
        "魔導戰甲",
        0,
        ("騎乘魔導戰甲", "Ride a Mado Gear"),
        Place("prontera", (163, 178)),
        "prontera",
        frozenset({"Mechanic", "Meister"}),
        MADO_LICENCE,
        skills=MACHINE,
    ),
    FALCON,
)


def lacks(s: Situation) -> Steed | None:
    """The one that our plan is made for and that we do not have."""
    job, on = job_tree.of(s.me.job_id), s.me.mounts
    if not s.config.town_service.rent_mount:
        return None
    if job is None or on is None or s.memory.town.job is not None:
        return None
    if s.memory.quest.job and not s.profile.is_aside(s.memory.quest.job_name):
        # On the way to another job somebody may want us on foot. Those who only want something hunted do not mind.
        return None
    steed = next((steed for steed in STEEDS if job.constant in steed.jobs), None)
    if steed is None or _has(s, steed) or rental.put_off(s, steed.rental):
        return None
    if CASH in on and steed is not FALCON:
        # A bird flies beside whatever one rides.
        return None
    levels = {skill.skill_id: skill.level for skill in s.frame.skills if skill.level > 0}
    if steed is FALCON:
        # Whoever can keep one has one (owner, 2026-12-28): Blitz Beat is learned right after Falconry.
        if s.me.falcon is not False or WARG in on or mounts.keeps_no_falcon(s):
            return None
        if steed.learned not in levels:
            s.skip(f"租{steed.rental.thing}", "還沒學馴鷹術，管理員不租", None)
            return None
        return steed
    if steed.learned not in levels:
        return None
    rules = (*s.config.attack_skills, *s.config.buffs)
    planned = {id_of(s.profile.names, "skill", rule.skill) for rule in rules if rule.skill is not None}
    trained = levels.get(steed.training, 0) >= NO_SLOWER
    return steed if trained or steed.skills & levels.keys() & planned else None


def wanted(s: Situation) -> Steed | None:
    """With as much left for potions."""
    steed = lacks(s)
    if steed is None:
        return None
    if (budget := goods.budget(s)) < (least := 2 * steed.rental.fee):
        s.skip(f"租{steed.rental.thing}", f"可以花的錢有 {budget:,}，要有 {least:,} 才去", None)
        return None
    return steed


def due(s: Situation) -> bool:
    town, steed = s.memory.town, wanted(s)
    town.far_errand = steed is not None and _is_far(steed) and s.config.town_service.save_map is not None
    if town.talk is not None and town.talk.about == ERRAND:
        return True
    if steed is None or not town.far_errand or _is_there(s, steed) or wings_home(s.frame.bag) > 0:
        return steed is not None
    # Seen live: a hunter without a wing walked home from Hugel for minutes. The shop comes first (goods).
    s.skip(f"租{steed.rental.thing}", "還沒有蝴蝶翅膀，從那裡走回來太遠", None)
    return False


def _is_far(steed: Steed) -> bool:
    return steed.town not in warper.NEAR


def _is_there(s: Situation, steed: Steed) -> bool:
    return s.here in (steed.place.map, steed.town)


def fetch(s: Situation, trip: Trip) -> Outcome:
    job = job_tree.of(s.me.job_id)
    steed = next((steed for steed in STEEDS if job is not None and job.constant in steed.jobs), None)
    if steed is None:
        return None
    if (closing := talk.close_windows(s)) is not None:
        return closing
    label = f"租{steed.rental.thing}"
    if s.memory.town.talk is None or s.memory.town.talk.about != ERRAND:
        if not _is_there(s, steed) and (out := travel.by_warper(s, steed.town)) is not None:
            return out
    npc = travel.to_npc(s, steed.place, label, None)
    return rental.hire(s, trip, npc, steed.rental, lambda: _has(s, steed)) if isinstance(npc, Unit) else npc


def _has(s: Situation, steed: Steed) -> bool:
    if steed is FALCON:
        return s.me.falcon is True
    return (MADO if steed.learned == MADO_LICENCE else MOUNTED) in (s.me.mounts or ())
