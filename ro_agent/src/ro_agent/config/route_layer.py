"""The settings that a step of a training route stands for, or the hunt for what a job quest asks for, as one more layer
for the loader."""

from __future__ import annotations

from collections.abc import Iterable, Mapping
from typing import Any

from ro_agent.config import job_quests, maps
from ro_agent.config.maps import Ground
from ro_agent.config.models import JobQuests, RouteSupplies
from ro_agent.config.resolver import OTHERS
from ro_agent.config.routes import FIGHT, FOR_MONEY, HEAL, LEAD, NAME, Route, Step
from ro_agent.config.tree import Map, tree_of
from ro_agent.engine.types import SourceRef
from ro_agent.rules.arrow_table import BETTER
from ro_agent.rules.bag import FLY_WING
from ro_agent.rules.boost_table import SYRUP

LABEL = f"presets/{NAME}"
# So many kills are no search but a hunt like any other.
MANY = 20
# The defaults of ``job_quests``: 15 syrups are for a foe of some 200,000 HP, for a Rogue strikes 60 to 160 skill blows
# of 16 SP, and has 600 SP. From where one comes down 1.4 to 2.8 % of the floor of these maps is seen (reckoned from the
# map cache): 36 to 71 flights on the average, and 200 wings find it in 19 of 20 cases on the worst of them. 25 of those
# are for the way back to whoever sent us: seen live, the shadow was dead, 19 were left, and the rogue died on the 120
# cells to the flame.
# Arrows and silver arrows. HP potions are reckoned out in town (rules.potions).
USUAL = (1750, 1751)
# How the healers of a party fight, from the acolyte on.
HEALER_FILE = "jobs/cardinal_party.yaml"
# Each raising takes one blue gemstone.
GEMSTONE = 717
# The routes of those who fight otherwise in a party than alone: songs and dances for all of them first.
IN_A_PARTY = {"song_support": "jobs/song_support.yaml"}


def layers(
    route: Route | None,
    step: Step | None,
    *,
    follows: bool,
    ground: Ground | None = None,
    carried: RouteSupplies = RouteSupplies(),  # noqa: B008 (frozen)
) -> dict[str, Map]:
    """Section to its settings. ``ground``: the map of the step, if what drops there is to be sold. ``follows``: the
    leader chooses the map. ``carried``: ``items.route_supplies``.

    Without a step: what holds for every one, for the time until the job is seen.
    """
    # The warper too, though a plan in 設定.yaml has it already: no map of a route is reached without.
    config: dict[str, Any] = {"server_features": {"tw_warper": True}, "home": "prontera"}
    if route is None or step is None:
        return {"config": _map(config)}
    config |= {
        "includes": [file for file in (route.script, step.encounter) if file],
        "home": step.home,
        "combat": {"auto_ammo": _shot(step)},
    }
    if route.mode == "solo" and not follows:
        # By skill if there is one, else by fly wing. The last ten are for getting away, then it walks round.
        # Those of the academy cost nothing, and are for that also where money is to be saved.
        config["teleport_search"] = {
            "enabled": True,
            "use_wings": not step.on_foot,
            "free_wings": True,
            "keep_wings": 10,
        }
    if step.home != "prontera":
        # The wing is to bring us back there, not to the town where it was bought.
        config["town_service"] = {"save_map": "prontera"}
    if step.encounter:
        # Its helpers alone would make us fly off.
        config["teleport_auto"] = {"enabled": False}
    if not follows:
        # The whole of the map, also when it is the one that control/config.yaml has an area for.
        config["lock_map"] = {
            "map": step.map,
            "center": None,
            "radius": None,
            "polygon": [],
            "waypoints": [list(cell) for cell in step.waypoints],
        }
    rules = {mob: {"policy": "attack", "teleport": "none"} for mob, _ in step.hunt}
    # Not begun with, flown from when it hits us, hit back when there is no flying. Seen live: a wizard was beaten by
    # one for two minutes and a half and only drank, 160 potions.
    rules |= {mob: {"policy": "retaliate", "teleport": "on_hit"} for mob, _ in step.avoid} | _fled(step.bosses)
    monsters: dict[str, Any] = {"default_policy": "attack", "rules": rules}
    if step.hunt:
        # What is not worth it is left alone until it bites.
        monsters |= {"default_policy": "retaliate", "priority_order": [*(mob for mob, _ in step.hunt), "@others"]}
    # What control/items.yaml has everybody carry is no use here unless the step names it.
    # Without ``keep``, which then is as many as are bought: a plan that only says how many it wants would have less to
    # keep than to buy, and be refused.
    each: dict[int, Any] = {item: {"min": 0, "buy_to": 0} for item in USUAL}
    for item, _, weight in step.ammo:
        # Weights are in tenths: about a sixth of what a young character carries.
        most = min(carried.arrows if len(step.ammo) == 1 else carried.arrows_of_two, 4000 // max(1, weight))
        each[item] = {"min": min(carried.arrows_left, most // 5), "buy_to": most}
    if route.mode == "solo" and not follows:
        # Never a reason to go to town: without them it walks. More are bought when they are used up fast.
        each[FLY_WING] = {"min": 0, "buy_to": carried.fly_wings_on_foot if step.on_foot else carried.fly_wings}
    # The money for all of this comes from what is found there.
    each |= _loot(ground)
    found = {"config": _map(config), "items": _map({"each": each, "potions": {"enabled": True, "eat_found": True}})}
    # Who follows somebody fights what is on that one's map.
    return found if follows else found | {"monsters": _map(monsters)}


def _shot(step: Step) -> list[int]:
    """What the step names, and in front of it what no shop has: harder arrows of the same element, out of our own loot
    (behavior/town/arrows.py). Without any in the bag they change nothing."""
    ammo = [item for item, _, _ in step.ammo]
    return [*(BETTER.get(ammo[0], ()) if ammo else ()), *ammo]


def ground_layers(ground: Ground, *, places: bool, bosses: bool, loot: bool) -> dict[str, Map]:
    """For a plan that names its hunting map itself (``lock_map``): what is sold of what drops there, the points to
    walk round, unless it has places of its own, and the bosses to flee, unless it came for one."""
    found: dict[str, dict[str, Any]] = {"items": {"each": _loot(ground)}} if loot else {}
    if bosses and ground.bosses:
        found["monsters"] = {"rules": _fled(ground.bosses)}
    if places:
        found["config"] = {"lock_map": {"map": ground.map, "waypoints": [list(cell) for cell in ground.waypoints]}}
    return {section: tree_of(tree, SourceRef(maps.LABEL, 1)) for section, tree in found.items()}


def _loot(ground: Ground | None) -> dict[int, Any]:
    if ground is None:
        return {}
    each = {item: {"do": "sell"} for item in (*ground.loot, *(item for item, _ in ground.sell))}
    return each | {item: {"do": "store"} for item, _ in ground.keep}


def _fled(bosses: Iterable[int]) -> dict[int, dict[str, str]]:
    return {mob: {"policy": "ignore", "teleport": "on_sight"} for mob in bosses}


def aim_layers(aim: str) -> dict[str, Map]:
    """What goes over the step for who wants a single map: no errand that leads to other maps. For money all that is not
    worth keeping is sold: what is, has a group of its own in presets/player.yaml."""
    found = {"config": _map({"exp_quests": False, "eden_quests": False, "story_quests": False})}
    return found | {"items": _map({"each": {OTHERS: {"do": "sell"}}})} if aim == FOR_MONEY else found


def party_layers(part: str, leader: str, route: str = "", gemstones: int = 10) -> dict[str, Map]:
    """What goes over the step for who trains with the party of the settings (``party``)."""
    config: dict[str, Any] = {
        "home": "prontera",
        # Who flies away leaves the others, or their monsters, behind.
        "teleport_auto": {"enabled": False},
        "teleport_search": {"enabled": False},
        # The whole party goes home then, buys anew and comes back to something easier.
        "safety": {"on_death": "respawn"},
    }
    each: dict[int, Any] = {FLY_WING: {"min": 0, "buy_to": 0}}
    if part == LEAD:
        config |= {
            "lock_map": {"max_hostiles": 5},
            "sit_auto": {"hp_enter": "40%", "hp_exit": "80%", "sp_enter": "15%", "sp_exit": "50%"},
        }
    else:
        config["party_follow"] = {
            "enabled": True,
            "leader_name": leader,
            "distance_range": [2, 5] if part == HEAL else [2, 7],
            "lost_leader_wait_sec": 60,
            "assist_leader": True,
        }
    if part == HEAL:
        config |= {
            "includes": [HEALER_FILE],
            "lock_map": {"attack_mode": "retaliate", "max_chase_cells": 8, "max_hostiles": 5},
            "sit_auto": {"sp_enter": "40%", "sp_exit": "80%"},
            "loot": {"mode": "none"},
        }
        # An acolyte cannot use them yet, but they are light, and the next trip may come after the job change.
        each[GEMSTONE] = {"min": 0, "buy_to": gemstones}
    elif part == FIGHT:
        config |= {
            "lock_map": {"attack_mode": "active", "max_chase_cells": 10, "max_hostiles": 4},
            "loot": {"max_distance": 7},
        }
        if route in IN_A_PARTY:
            config["includes"] = [IN_A_PARTY[route]]
    return {"config": _map(config), "items": _map({"each": each})}


def quest_layers(
    step: job_quests.QuestStep,
    item: job_quests.Material,
    place: job_quests.HuntingPlace | None,
    ground: Ground | None = None,
    rule: JobQuests = JobQuests(),  # noqa: B008 (frozen)
) -> dict[str, Map]:
    """Section to its settings: that place, those monsters, and all of what the step asks for is to be kept. No place:
    ``item`` is bought in its shop, and nothing else is. ``ground``: the map, if what drops there is to be sold.
    ``rule``: ``job_quests``."""
    if place is None:
        return _shopping(step, item)
    hunt = _all_there(step, item, place)
    rules: dict[int, Any] = {mob: {"policy": "attack", "teleport": "none"} for mob, _ in hunt}
    data: dict[str, dict[Any, Any]] = {
        "config": {"lock_map": {"map": place.map, "waypoints": [list(cell) for cell in place.waypoints]}},
        "monsters": {
            "priority_order": [*(mob for mob, _ in hunt), "@others"],
            # Plants and cocoons are usually left alone.
            "ignore_remove": [mob for mob, _ in hunt],
            "rules": rules | _fled(place.bosses),
        },
        # Taken out of the storage if it is there. Never a reason to go to town for: it is found here.
        "items": {
            "each": {it.item: {"min": 0, "keep": it.count, "buy_to": 0} for it in step.items if not it.quest},
        },
    }
    if step.light:
        # With what the quest gave, and nothing else in the bag at the end.
        data["config"] |= {
            "town_service": {"enabled": False},
            "combat": {"auto_ammo": [*step.arms], "ammo_optional": False},
        }
        data["items"] |= {
            "pickup": {"default": "skip", "priority_categories": [], "priority_items": [i.item for i in step.items]},
        }
    if is_a_round(step, item):
        # Of a quest for experience: what does not count is left alone until it bites.
        data["monsters"]["default_policy"] = "retaliate"
        data["items"]["each"] |= _loot(ground)
        if len(place.waypoints) == 1:
            # All of them are in one corner: there we wait for the next, for a wing would carry us off.
            data["config"]["teleport_search"] = {"enabled": False}
    elif item.quest or place.fly:
        # One or a few on a whole map, that may be anywhere: only they are looked for, by flying on. The others are
        # struck back at.
        data["monsters"]["default_policy"] = "retaliate"
        # Seen live: found after minutes, and flown from half a second later, for three others stood around it.
        data["monsters"]["rules"] |= {mob: rules[mob] | {"threat_weight": 0} for mob, _ in hunt}
        data["config"]["teleport_auto"] = {"min_threat_weight": rule.search_threat}
        data["config"]["teleport_search"] = {"enabled": True, "after_sec": 2, "use_wings": True, "keep_wings": 5}
        data["items"]["each"][FLY_WING] = {"min": 0, "buy_to": rule.search_wings}
        if step.hurry:
            # Seen live: fifty yellow novus in ten minutes, and on foot from one to the next it was 24, seven times.
            data["config"]["teleport_search"]["after_sec"] = 1
            data["config"]["loot"] = {"mode": "none"}
        if item.foe is not None:
            data["items"]["each"] |= {
                SYRUP: {"min": 0, "buy_to": rule.boss_syrups},
                FLY_WING: {"min": 0, "buy_to": rule.boss_wings},
            }
            # Seen live: found after two minutes, and flown from at once with three small ones beside it.
            data["config"]["lock_map"]["max_hostiles"] = rule.boss_hostiles
            data["config"]["teleport_auto"]["single_hit_damage"] = "60%"
            data["config"]["town_service"] = {"return_weight_pct": 85, "resume_weight_pct": 65}
            data["config"]["loot"] = {"mode": "none"}
            data["config"]["teleport_search"] |= {"after_sec": 1, "keep_wings": rule.boss_keep_wings}
    return {section: tree_of(tree, SourceRef(job_quests.LABEL, 1)) for section, tree in data.items()}


def is_a_round(step: job_quests.QuestStep, item: job_quests.Material) -> bool:
    """So many kills, and time for them: a hunt like any other, on foot."""
    return bool(item.quest) and item.count >= MANY and not step.hurry


def _all_there(
    step: job_quests.QuestStep, item: job_quests.Material, place: job_quests.HuntingPlace
) -> tuple[tuple[int, str], ...]:
    """Also those of the later kills on the same map. Seen live: ten each of four kinds in nif_fild01, one kind after
    the other, past the headless knights that came next: 45 minutes for forty."""
    if not (item.quest or place.fly) or item.foe is not None:
        return place.hunt
    later = [it for it in step.items[step.items.index(item) + 1 :] if it.foe is None]
    more = [p.hunt for it in later for p in it.places[:1] if (it.quest or p.fly) and p.map == place.map]
    return tuple(dict.fromkeys((*place.hunt, *(row for hunt in more for row in hunt))))


def _shopping(step: job_quests.QuestStep, item: job_quests.Material) -> dict[str, Map]:
    each: dict[int, Any] = {other.item: {"min": 0, "keep": other.count, "buy_to": 0} for other in step.items}
    if item.shop is None:
        # The player has to find it. But it may lie in the storage.
        return {"items": tree_of({"each": each}, SourceRef(job_quests.LABEL, 1))}
    # As with the goods of a town: up to a fifth over the usual price.
    each[item.item] |= {"buy_to": item.count, "max_price": item.shop.price * 12 // 10}
    # A dealer with a menu buys nothing from us, so it can only be one of the others.
    place = item.shop.place
    shops: dict[str, Any] = (
        {"shop_npc": "", "more_shops": [place]} if item.shop.menu else {"shop_npc": place, "more_shops": []}
    )
    # A shop of which nothing is known may have everything: it was asked for magnifiers, behind a gate that is shut.
    shops["goods"] = {" ".join(place.split()): {item.item: item.shop.price}}
    data: dict[str, dict[Any, Any]] = {
        "config": {"town_service": shops},
        "items": {"each": each} | {part: {"enabled": False} for part in ("potions", "boosts", "skill_items")},
    }
    return {section: tree_of(tree, SourceRef(job_quests.LABEL, 1)) for section, tree in data.items()}


_AT = SourceRef(LABEL, 1)


def _map(data: Mapping[Any, Any]) -> Map:
    return tree_of(data, _AT)
