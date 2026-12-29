"""What the words of ``auto_use`` mean that name more than one thing (265 §5.26), and what gives back what."""

from __future__ import annotations

from ro_agent.rules.boost_table import FASTER, SPEED
from ro_agent.rules.effect_table import GIVES, HEALS
from ro_agent.rules.keep_table import GROUPS

# Both the potions, the best one first, and the statuses they give.
FAST = "加速藥水"
# The groups of loot that can be eaten or drunk.
EDIBLE = ("食物", "藥草", "回復藥水")
# These give back the very thing their rule asks about, so "HP is low" says when they are due: Heal, First Aid, Highness
# Heal, Tuna Belly; and HP Conversion for SP, and Assimilate Power, which makes SP of our own spheres.
GIVES_HP = frozenset({28, 142, 2051, 5038})
GIVES_SP = frozenset({373, 2340})


def is_group(ref: object) -> bool:
    return isinstance(ref, str) and ref.startswith("@") and ref[1:] in EDIBLE


def members(ref: object, *, hp: bool = True, sp: bool = True) -> list[int] | None:
    """The items a word stands for: those that heal least first, so that little is wasted. None: it is no such word."""
    if ref == FAST:
        return list(SPEED)
    if not isinstance(ref, str) or not is_group(ref):
        return None
    heals = {item: HEALS.get(item, (0.0, 0.0)) for item in GROUPS[ref[1:]]}
    some = [item for item, (life, spirit) in heals.items() if (hp and life > 0) or (sp and spirit > 0)]
    return sorted(some, key=lambda item: (heals[item][0 if hp else 1], item))


def statuses_of(item_id: int | None) -> tuple[int, ...]:
    """What an item puts on whoever takes it."""
    return GIVES.get(item_id, ()) if item_id is not None else ()


# Neither a status nor a healing: it stands on the ground, and is not cast again while we are in one.
SAFETY_WALL = 12


# Whoever wears one of these goes on casting under blows (rathena db/re, ``bonus bNoCastCancel`` without a condition):
# Orleans's Gown, the All In One Rings, the Eden Group's rings and a few of events; and the cards of the Phen, the
# Bloody Butterfly, the Sweet Nightmare and the Coyote.
UNSHAKEN_GEAR = frozenset(
    {2365, 2741, 2834, 2841, 2939, 5673, 5968, 15074, 18564, 19282, 28551, 32202}
    | {450191, 450417, 490122, 490124, 490126, 490128}
)
UNSHAKEN_CARDS = frozenset({4077, 4327, 27101, 27179})


def refills(skill_id: int | None, *, hp: bool, sp: bool) -> bool:
    return (hp and skill_id in GIVES_HP) or (sp and skill_id in GIVES_SP)


STATUS_WORDS = {FAST: FASTER}
