"""What the server would refuse a skill for, known before it is asked: no shield, the wrong ammunition, no gemstone, no
cart (265 §4.6). Seen live: a knight without a shield asked for Auto Guard six times, a star gladiator for a skill that
works on one map only. What nothing tells us is left to the server."""

from __future__ import annotations

from collections.abc import Iterator

from ro_agent.behavior import shafts
from ro_agent.behavior.situation import LEFT_HAND, Situation
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.engine.types import ActionKind, BagItem, Intent, Priority
from ro_agent.rules import needs
from ro_agent.rules.conditions import Check
from ro_agent.rules.gear_table import GEAR, SKILL_KINDS
from ro_agent.rules.names import id_of, is_any
from ro_agent.rules.needs_table import AMMO, ON_MADO, ON_WARG
from ro_agent.rules.resources import amount_of, item_key

MADO, WARG, RIDING = "魔導機甲", "騎狼", "騎乘"
FUEL = 6146
# The Mistress takes the gemstones off all skills, and so does this song.
MISTRESS, INTO_ABYSS = 4132, 83
# The spirits of fire, water, wind and earth, and the word that sets one to work.
SPIRITS, SPIRIT_CONTROL = (2457, 2458, 2459, 2460), 2456


def checks(s: Situation, skill_id: int, level: int) -> Iterator[Check]:
    if (why := needs.OUT_OF_REACH.get(skill_id)) is not None:
        yield Check("skill", False, why)
    dressed = any(is_any(s.profile.names, "skill", rule.for_skills, skill_id) for rule in s.config.equip_rules)
    if not dressed and "bag" not in s.frame.unread:
        # Else the rule of the player puts the right thing on first.
        yield from _weapon(s, skill_id)
        yield from _shield(s, skill_id)
    yield from _mount(s, skill_id)
    yield from _statuses(s, skill_id)
    yield from _spheres(s, skill_id, level)
    yield from _spirit(s, skill_id)
    if "bag" not in s.frame.unread:
        yield from _items(s, skill_id, level)
        yield from _ammo(s, skill_id)


def _hands(s: Situation, hand: int) -> list[BagItem]:
    return [b for b in s.frame.bag if b.equipped and (b.worn_in or 0) & hand]


def _weapon(s: Situation, skill_id: int) -> Iterator[Check]:
    wanted = SKILL_KINDS.get(skill_id)
    if not wanted:
        return
    right = _hands(s, RIGHT_HAND)
    held = [*right, *_hands(s, LEFT_HAND)]
    if any(item.item_id not in GEAR for item in held):
        return
    kinds = {GEAR[item.item_id].kind for item in held} - {""} or {"Fist"}
    if not right and not any(b.equipped and b.worn_in for b in s.frame.bag):
        # Nobody tells what is worn, or where.
        return
    names = "、".join(needs.KINDS.get(kind, kind) for kind in wanted if kind != "Fist")
    seen = "、".join(needs.KINDS.get(kind, kind) for kind in sorted(kinds))
    yield Check("skill", bool(kinds & {*wanted}), f"要拿{names}，手上是{seen}")


def has_shield(s: Situation) -> bool | None:
    """None: something in that hand is not known."""
    left = [item for item in _hands(s, LEFT_HAND) if not (item.worn_in or 0) & RIGHT_HAND]
    if any(item.item_id not in GEAR for item in left):
        return None
    return any(not GEAR[item.item_id].kind for item in left)


def wants_a_shield(s: Situation) -> bool:
    """A skill of ours works only behind a shield, and we hold none."""
    rules, learned = (*s.config.attack_skills, *s.config.buffs), {k.skill_id for k in s.frame.skills if k.level > 0}
    ids = {id_of(s.profile.names, "skill", rule.skill) for rule in rules} & learned
    return any(needs.of(skill_id or 0).state == "Shield" for skill_id in ids) and has_shield(s) is False


def _shield(s: Situation, skill_id: int) -> Iterator[Check]:
    if needs.of(skill_id).state == "Shield" and has_shield(s) is False:
        yield Check("skill", False, "要拿盾牌才能用")


def _mount(s: Situation, skill_id: int) -> Iterator[Check]:
    me, state = s.me, needs.of(skill_id).state
    on = me.mounts
    has = {
        "Cart": s.frame.has_cart,
        "Falcon": me.falcon,
        "Wug": me.warg,
        "Mado": None if on is None else MADO in on,
        "Riding": None if on is None else RIDING in on,
        "Ridingdragon": None if on is None else RIDING in on,
    }
    if has.get(state) is False:
        yield Check("skill", False, f"沒有{needs.STATES[state]}，不能用")
    if on is not None and MADO in on and skill_id not in ON_MADO:
        yield Check("skill", False, "開著魔導機甲時不能用")
    if on is not None and WARG in on and skill_id not in ON_WARG:
        yield Check("skill", False, "騎著狼時不能用")


def _statuses(s: Situation, skill_id: int) -> Iterator[Check]:
    on = s.me.statuses
    if on is None:
        return
    groups = [*needs.of(skill_id).statuses]
    if skill_id in needs.STEPS:
        groups.append(needs.STEPS[skill_id])
    for group in groups:
        names = "或".join(s.label("status", number) for number in group)
        yield Check("skill", not {*group}.isdisjoint(on), f"要先有{names}的狀態")


def _spheres(s: Situation, skill_id: int, level: int) -> Iterator[Check]:
    need, have = needs.at(level, needs.of(skill_id).spheres), s.me.spirits
    if need == 0 or have is None or skill_id in needs.FREE_SPHERES:
        return
    if not {*needs.FREED_BY.get(skill_id, ())}.isdisjoint(s.me.statuses or ()):
        return
    least = 1 if need < 0 or skill_id in needs.ANY_SPHERES else need
    yield Check("skill", have >= least, f"氣球、硬幣或靈魂能量要 {least} 個，現在 {have:,} 個")


def _spirit(s: Situation, skill_id: int) -> Iterator[Check]:
    """Nothing shows us whether a spirit is there. One word after each summoning is enough: it obeys until it leaves."""
    if skill_id != SPIRIT_CONTROL:
        return
    used = s.memory.last_used
    summoned = max(used.get(f"skill:{one}", -1) for one in SPIRITS)
    yield Check("skill", summoned > used.get(f"skill:{SPIRIT_CONTROL}", -1), "沒有剛召喚來的精靈可以吩咐")


def _items(s: Situation, skill_id: int, level: int) -> Iterator[Check]:
    need = needs.of(skill_id)
    for item_id, count in needs.items_at(skill_id, level):
        if item_id == FUEL or (item_id in needs.GEMSTONES and _needs_no_gemstones(s)):
            # mech looks after the fuel.
            continue
        have = amount_of(s.frame, item_key(item_id)) or 0
        if skill_id in needs.HUNTER_TRAPS:
            have = max(have, count * (amount_of(s.frame, item_key(needs.ALLOY_TRAP)) or 0))
        yield Check("skill", have >= count, f"要用掉{s.label('item', item_id)} {count:,} 個，背包剩 {have:,} 個")
    if need.worn:
        there = [b for b in s.frame.bag if b.item_id in need.worn and (b.equipped or skill_id not in needs.WORN)]
        names = "或".join(s.label("item", item_id) for item_id in need.worn)
        yield Check("skill", bool(there), f"要{'裝備' if skill_id in needs.WORN else '帶著'}{names}")


def _needs_no_gemstones(s: Situation) -> bool:
    return INTO_ABYSS in (s.me.statuses or ()) or any(b.equipped and MISTRESS in (b.cards or ()) for b in s.frame.bag)


def _ammo(s: Situation, skill_id: int) -> Iterator[Check]:
    wanted, on = needs.of(skill_id).ammo, s.me.ammo_item_id
    if not wanted or on is None or _fits(s, skill_id, on) is not False or _quiver(s, skill_id) is not None:
        return
    names = "或".join(needs.AMMO_KINDS.get(kind, kind) for kind in wanted)
    yield Check("skill", False, f"沒有{names}，不能用")


def _fits(s: Situation, skill_id: int, item_id: int) -> bool | None:
    need = needs.of(skill_id)
    if item_id != 0 and item_id not in AMMO:
        return None
    return AMMO.get(item_id) in need.ammo and (amount_of(s.frame, item_key(item_id)) or 0) >= max(1, need.shots)


def _quiver(s: Situation, skill_id: int) -> BagItem | None:
    """What could be put on for this skill, in the order of the settings; what they do not name is left alone."""
    for ref in shafts.refs(s):
        item_id = id_of(s.profile.names, "item", ref)
        if item_id is None or not _fits(s, skill_id, item_id) or s.memory.why_suspended(f"ammo:{item_id}") is not None:
            continue
        stack = next((b for b in s.frame.bag if b.item_id == item_id and b.amount > 0), None)
        if stack is not None:
            return stack
    return None


def load(s: Situation, skill_id: int, label: str) -> Intent | None:
    """The other ammunition that this skill takes. None: the right one is on, or it takes none."""
    if not needs.of(skill_id).ammo or s.me.ammo_item_id is None or _fits(s, skill_id, s.me.ammo_item_id) is not False:
        return None
    if (stack := _quiver(s, skill_id)) is None:
        return None
    args = stack.args()
    name, source = s.label("item", stack.item_id), s.where("combat", "auto_ammo")
    return s.intent(ActionKind.EQUIP_AMMO, args, Priority.SUPPORT, f"換上{name}", f"要用{label}", source)
