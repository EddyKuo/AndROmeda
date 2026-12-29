"""Kinds of loot that the settings have one word for: ``"@食物": sell`` in items.each (265 §5.23)."""

from __future__ import annotations

from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.situation import Situation
from ro_agent.config.job_quests import CRAFTING
from ro_agent.rules import job_tree
from ro_agent.rules.keep_table import GROUPS

FOR_ARROWS = "製箭材料"
ARCHER = 3
# A word in one of these files is not the player's own.
OURS = "presets/"


def group_of(item_id: int) -> str | None:
    return next((name for name, members in GROUPS.items() if item_id in members), None)


def word_for(s: Situation, item_id: int) -> tuple[str, str] | None:
    """What the settings say of the group this belongs to, and its name."""
    name = group_of(item_id)
    word = s.profile.settings.items.groups.get(name) if name is not None else None
    if name is None or word is None:
        return None
    if name == FOR_ARROWS and word == "store" and not (_is_the_players(s, name) or _will_make_arrows(s)):
        # Nobody else can use them, and what loot brings is money for potions.
        word = "sell"
    return word, name


def players_word(s: Situation, item_id: int) -> str | None:
    """The word for its group, when the player wrote it."""
    name = group_of(item_id)
    word = s.profile.settings.items.groups.get(name) if name is not None else None
    return word if name is not None and word is not None and _is_the_players(s, name) else None


def arrows_of_it(s: Situation, item_id: int) -> bool:
    """We make arrows of such loot. How much of it is kept says the plan (behavior/town/arrows), not the group."""
    if group_of(item_id) != FOR_ARROWS or _is_the_players(s, FOR_ARROWS):
        return False
    return s.profile.settings.items.craft_arrows.enabled and s.learned(CRAFTING) is not None


def _will_make_arrows(s: Situation) -> bool:
    """Whoever is of the archers can, or learns it."""
    archers = any(ARCHER in job.every for job in job_tree.line_of(s.me.job_id))
    return s.profile.settings.items.craft_arrows.enabled and archers and s.learned(CRAFTING) is None


def _is_the_players(s: Situation, name: str) -> bool:
    source = s.profile.where("items", "groups", name)
    return source is None or not source.file.startswith(OURS)


def enough(s: Situation, item_id: int, *, of_the_account: bool = False) -> int | None:
    """How many of a thing are worth keeping: the number of its group, and what the quests of the jobs to come may ask
    for. None: all of it, or none.
    ``of_the_account``: in the storage lies also what another character put there to make arrows of."""
    word, name = word_for(s, item_id) or ("", "")
    if of_the_account and name == FOR_ARROWS:
        word = s.profile.settings.items.groups[name]
    asked = progress.many_later(s).get(item_id, 0)
    if word == "store":
        number = GROUPS[name][item_id]
        return max(number, asked) if number else None
    return asked or None if word in ("", "sell") else None


def beyond(s: Situation, item_id: int, most: int | None = None) -> int | None:
    """How many in the bag are more than enough (or ``most``), with those in the storage as it was when it was last
    open."""
    if most is None and (most := enough(s, item_id)) is None:
        return None
    here = sum(item.amount for item in s.frame.bag if item.item_id == item_id and not item.equipped)
    return min(here, max(0, here + s.memory.town.stored.get(item_id, 0) - most))
