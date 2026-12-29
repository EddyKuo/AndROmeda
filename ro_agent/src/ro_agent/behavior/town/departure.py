"""Deciding on a trip. Any step may ask for one; ``trip`` carries it out from the next frame on."""

from __future__ import annotations

from ro_agent.behavior.situation import Hold, Situation
from ro_agent.behavior.town import quivers
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import Trip
from ro_agent.behavior.until import forget
from ro_agent.rules import far_star

# Back in the field and the same is wanting again: another trip would not help either. Not so for the weight: no trip
# ends above resume_weight_pct, so whatever is too heavy now was picked up since.
AGAIN_MS = 60_000
# As ``about``: what the program chooses against low HP.
POTIONS = "potions"


def request(s: Situation, code: str, why: str, *, urgent: bool = False, about: str = "") -> Hold | None:
    """Go to town because of ``code`` ("no_supply", "overweight", "bag_full", "weapon_broken", "armour_broken").
    ``about``: which of the supplies.

    None: a trip cannot help, so the caller has to stop the run or go on as it is.
    """
    town = s.memory.town
    if town.trip is not None:
        town.trip.urgent = town.trip.urgent or urgent
        return Hold(f"準備回城：{town.trip.reason}")
    return start(s, code, why, urgent=urgent) if s.waits is None and can_request(s, code, about) else None


def unmended_key(code: str, about: str) -> str:
    """Each of the supplies waits for itself: that nobody sells silver arrows is no reason to go without potions."""
    return f"{code}:{about}" if about else code


def can_request(s: Situation, code: str, about: str = "") -> bool:
    town = s.memory.town
    if far_star.is_there(s.me.map) and town.stranded:
        # Beyond the sea: only the ship leads home, and its fare is still to be earned.
        return False
    if town.way_out is not None and town.way_out.hunting is not None:
        # No trip gets home from here. Seen live: a Ranger without potions stood for minutes among the mummies, "on the
        # way to town".
        return False
    if not helps(s, code) or town.unmended.why_not(unmended_key(code, about), s.now):
        return False
    again = town.last_trip is not None and town.last_trip[1] == code and s.now - town.last_trip[0] < AGAIN_MS
    # What the last trip did not bring is known by name, so this supply was used up since.
    return not again or code == "overweight" or (bool(about) and s.config.safety.keep_going)


def wrap_up(s: Situation, text: str) -> Hold | None:
    """A goal has been reached: put things in order in town, then end the run."""
    if not helps(s, "goal"):
        return None
    out = start(s, "goal", f"達到停機目標：{text}")
    if s.memory.town.trip is not None:
        s.memory.town.trip.final = text
    return out


def start(s: Situation, code: str, why: str, *, urgent: bool = False, rest: bool = False) -> Hold:
    town = s.memory.town
    # After a death we stand at the save point, which is nothing to come back to.
    home = None
    if s.memory.refit_since_ms is None and s.me.map is not None and s.me.cell is not None:
        home = Place(s.me.map, s.me.cell)
    forget(town, "trip")
    town.trip = Trip(code, why, s.now, home, urgent=urgent, rest=rest)
    quivers.try_again(s)
    return Hold(f"準備回城：{why}")


def helps(s: Situation, code: str) -> bool:
    """Whether the settings let us do something about it in town. Without that nobody sets out."""
    town, items = s.config.town_service, s.profile.settings.items
    if not town.enabled:
        return False
    stores = town.auto_storage and bool(town.storage_npc)
    sells = town.auto_sell_whitelist and bool(town.shop_npc) and items.sells
    buys = bool(town.shop_npc) and any(supply.buy_to for supply in items.supplies.values())
    buys = buys or (bool(town.shop_npc) and items.potions.enabled)
    match code:
        case "overweight" | "bag_full":
            return stores or sells
        case "no_supply":
            return stores or buys
        case "weapon_broken" | "armour_broken":
            return town.auto_repair and bool(town.repair_npc)
    return bool(town.storage_npc or town.shop_npc or town.repair_npc)
