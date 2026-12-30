"""Whether a ground is too dangerous for this character as it is now (265 §5.12): asked before the first death there.

The route says which map belongs to a level. It means a character of that level with what shops sell; one that rose
fast, lost its armour or put its points elsewhere is not that. Seen live: a thief 64/48 with 1,467 HP went where its
level belongs, and died in the first fight of four blows of 372. rules.grounds reckons it from the monsters there and
from our HP, defence and flee. What has really killed us is remembered beside this (Situation.is_too_hard).
"""

from __future__ import annotations

from dataclasses import replace

from ro_agent.behavior.once import once_a_look
from ro_agent.behavior.situation import Situation
from ro_agent.config.routes import OWN
from ro_agent.rules import grounds
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.grounds import Fighter, Yield
from ro_agent.rules.names import map_key
from ro_agent.rules.potions import KINDS

FOR_POTIONS = 1_000


@once_a_look()
def fighter(s: Situation) -> Fighter | None:
    """As it is now. None: the game has not told enough of it yet."""
    me = s.me
    if me.base_level is None or not me.max_hp or not me.stats or "bag" in s.frame.unread:
        return None
    plan = s.profile.training
    style = plan.by_job.get(me.job_id or 0, "") if plan is not None else ""
    usual = grounds.normal(style.partition(OWN)[0], me.base_level)
    if usual is None:
        # A job without a route of its own. How fast it kills changes little about how hard it is hit.
        usual = Fighter(me.base_level, me.max_hp, 10.0 * me.base_level)
    stats = {name: base + bonus for name, (base, bonus, _) in me.stats.items()}

    def stat(name: str) -> int:
        return stats.get(name, 1)

    drinks = any(item.item_id in KINDS and item.amount > 0 for item in s.frame.bag)
    pieces = [(item.item_id, item.refine or 0) for item in s.frame.bag if item.equipped and not item.damaged]
    weapon, defence = grounds.worn(GEAR, pieces, magic=usual.magic)
    shoots = not usual.magic and usual.range > grounds.SHOOTS
    attack = grounds.attack_of(me.base_level, stats, weapon, magic=usual.magic, shoots=shoots)
    return replace(
        usual,
        hp=me.max_hp,
        dps=usual.dps * grounds.better(attack, usual.attack),
        attack=attack,
        # Without a potion, and without the money for a few, nothing helps in a bad moment.
        sip=usual.sip if drinks or (me.zeny or 0) >= FOR_POTIONS else 0.0,
        defence=defence,
        soft=(me.base_level + stat("vit")) // 2 + stat("agi") // 5,
        magic_soft=stat("int") + me.base_level // 4 + (stat("dex") + stat("vit")) // 5,
        flee=100 + me.base_level + stat("agi") + stat("luk") // 5,
    )


def is_reckoned(place: str) -> bool:
    """The book has the map. It leaves out those whose ground is in pieces: of a hunt there nobody knows anything."""
    return map_key(place) in grounds.book().grounds


def deaths_an_hour(s: Situation, place: str) -> float:
    """To be expected there. Zero when nothing is known of the map or of us."""
    who = fighter(s)
    return grounds.danger(map_key(place), who) if who is not None else 0.0


def for_money(s: Situation, place: str) -> Yield | None:
    """What an hour there brings when it is for the money. None: nothing is known of the map or of us."""
    who = fighter(s)
    return grounds.for_money(map_key(place), who) if who is not None else None


def is_too_dangerous(s: Situation, place: str, *, in_use: bool = False) -> bool:
    """The ground ``in_use`` is left only when it is clearly worse than that: a ring more or less must not send us back
    and forth."""
    rule = s.config.leave_map
    most = rule.most_deaths_an_hour * (rule.in_use_times if in_use else 1.0)
    return most > 0 and deaths_an_hour(s, place) > most
