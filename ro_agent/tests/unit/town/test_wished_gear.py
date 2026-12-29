"""The list of gear of a career (265 §5.19): it goes on whatever the numbers say, is kept, bought in other towns too,
and hunted for where that is worth it."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

import pytest
from town_fakes import Town

from ro_agent.behavior import aims, ground_risk, outfit, wishes
from ro_agent.behavior.job_quest import pieces, progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import gear_goals, goods, outfitting
from ro_agent.behavior.town.state import Trip
from ro_agent.config.builds import Build
from ro_agent.config.gear_goals import Career, GearGoals, Goal, Hunt, Needs, Part, Prey, Way
from ro_agent.config.job_quests import JobQuest, Shop, from_data
from ro_agent.config.profile import LoadedProfile, Resolved
from ro_agent.engine.play import Aim
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, BagItem, Intent, Mode, RunState, SkillState, SkillTarget
from ro_agent.rules.bag import BUTTERFLY_WING
from ro_agent.rules.gear_table import GEAR
from ro_agent.rules.grounds import Fighter
from ro_agent.sources.mock_town import (
    CATEGORIES,
    FIELD,
    INDOORS,
    NAMES,
    PLACES,
    WEIGHTS,
    WHITE_POTION,
    Npc,
    TownWorld,
    demo_profile,
    new_item,
)

THIEF, ASSASSIN = 6, 12
KNIFE, MAIN_GAUCHE, DIRK, STILETTO, GLADIUS = 1201, 1207, 1210, 1216, 1219
JACKET, SUIT, COAT, GUARD = 2303, 2305, 2309, 2101
# Nobody has written down the numbers of these.
RING, CLIP, BROOCH = 2601, 2607, 2605
SOLDIER = 4086
CATALOG = {
    **{KNIFE: "短刀", MAIN_GAUCHE: "短劍", DIRK: "匕首", STILETTO: "尖銳短劍", GLADIUS: "羅馬短劍"},
    **{JACKET: "夾克", SUIT: "冒險衣", COAT: "長大衣", GUARD: "盾牌", RING: "戒指", CLIP: "髮夾", BROOCH: "胸針"},
}
BOTH_SIDES, RIGHT, LEFT = 136, 8, 128
FAR = Shop(map="alberta_in", x=188, y=21, price=3_000, town="alberta", near=("alberta_in", "alberta"))
HERE = Shop(map=INDOORS, x=172, y=130, price=3_000, town="prontera", near=("prontera",))
HUNT = Hunt(map="pay_dun00", prey=(Prey(1015, 17, 200, 40, 40, 100),), kills_h=200, most_ms=2 * gear_goals.HOUR)
PIECE = "羅馬短劍（斐揚洞穴1樓）"
ITEMS: dict[str, Any] = {
    "supplies": {"白色藥水": {"min": 5, "keep": 15, "buy_to": 20}},
    "equipment": "sell",
    "gear": {"enabled": True},
}


def places(item_id: int) -> int:
    return GEAR[item_id].slots if item_id in GEAR else BOTH_SIDES


@pytest.fixture(autouse=True)
def known(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in CATALOG.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, 100)
        monkeypatch.setitem(CATEGORIES, item_id, "equipment")
        monkeypatch.setitem(PLACES, item_id, places(item_id))


def buy(shop: Shop = HERE) -> Way:
    return Way(kind="buy", zeny=shop.price, shops=(shop,))


def goal(level: int, item: int, slot: int = 0, *ways: Way, **more: Any) -> Goal:
    slot = slot or (2 if (gear := GEAR.get(item)) and gear.kind else places(item))
    weapon = item in GEAR and bool(GEAR[item].kind)
    about = {"level": level, "slot": slot, "slots": places(item), "item": item, "name": CATALOG[item]}
    return Goal(**about | {"jobs": frozenset({THIEF, ASSASSIN}), "weapon": weapon, "ways": ways or (buy(),)} | more)


def quest(name: str = PIECE, item: int = GLADIUS) -> JobQuest:
    place = {
        "map": "pay_dun00",
        "map_name": "斐揚洞穴1樓",
        "hunt": [[1015, "殭屍"]],
        "bosses": [],
        "waypoints": [[9, 9]],
    }
    step = {"when": {"lacks": {str(item): 1}}, "do": "gather", "key": "1"}
    step["items"] = [{"item": item, "name": CATALOG[item], "count": 1, "from": [place]}]
    row = {"job": f"piece:{name}", "name": name, "ids": [], "from": [], "zeny": 0, "quests": [], "keep": []}
    return from_data(row | {"weapon": None, "piece": item, "steps": [step]})


def drop(name: str = PIECE, hunt: Hunt = HUNT, level: int = 0) -> Way:
    return Way(kind="drop", piece=name, hunt=hunt, level=level)


def listed(*goals: Goal, items: dict[str, Any] | None = None, **config: Any) -> LoadedProfile:
    town = {"save_map": "prontera", **config.pop("town_service", {})}
    found = demo_profile(ITEMS | (items or {}), **{"combat": {}, "town_service": town, **config})
    names = {("item", name): Resolved("resolved", item_id, name) for item_id, name in CATALOG.items()}
    career = Career(name="十字切割者", ids=frozenset({0, THIEF, ASSASSIN}), styles=(), goals=goals)
    lists = GearGoals({career.name: career}, {PIECE: quest()})
    entries = {**found.names.entries, **names}
    return replace(found, names=replace(found.names, entries=entries), gear_goals=lists)


def gear(index: int, item_id: int, on: int = 0, **more: Any) -> BagItem:
    """``on``: where."""
    about = {"refine": 0, "cards": (), "options": 0, "grade": 0, "identified": True, "damaged": False} | more
    made = replace(new_item(index, item_id, 1), fingerprint=f"{item_id}-{index}", fits_in=places(item_id))
    return replace(made, name=CATALOG[item_id], equipped=bool(on), worn_in=on, **about)


def world_with(*found: BagItem, shop: dict[int, int] | None = None, **me: Any) -> Callable[[TownWorld], None]:
    def change(world: TownWorld) -> None:
        world.bag = [*(item for item in world.bag if item.category != "equipment"), *found]
        about = {"job_id": THIEF, "base_level": 40, "ammo_item_id": 0, "max_weight": 60_000, "max_hp": 5_000}
        world.me = replace(world.me, **about | {"hp": 5_000} | me)
        world.pays |= dict.fromkeys(CATALOG, 100)
        if shop:
            world.prices |= shop
            for npc in world.npcs:
                npc.sells = npc.sells if not npc.shop or npc.sells else frozenset(world.prices.keys() - shop.keys())
            world.npcs.append(Npc(590, "武器商人", INDOORS, (172, 130), shop=True, sells=frozenset(shop)))

    return change


def seen(plan: LoadedProfile, *found: BagItem, **me: Any) -> Situation:
    frame = Town(world_with(*found, **me), profile=plan).world.frame(1)
    memory = Memory()
    memory.town.wardrobe = ()
    return Situation(PlanContext(frame, plan, (), Mode.ACTIVE), memory, (), None, True)


# --- what is wanted -------------------------------------------------------------------------------


def test_the_last_goal_that_has_begun_is_the_one_and_the_ones_before_do_until_then() -> None:
    plan = listed(goal(10, KNIFE), goal(30, MAIN_GAUCHE), goal(50, GLADIUS), goal(20, JACKET), goal(35, SUIT))
    found = wishes.of(seen(plan, gear(60, KNIFE, 2)))
    assert [aim.item for aim in found.aims] == [MAIN_GAUCHE, SUIT]
    assert [use.item for use in found.use] == [KNIFE]
    assert found.ahead == {MAIN_GAUCHE: 30, SUIT: 35, GLADIUS: 50}


@pytest.mark.parametrize(
    ("about", "wanted"),
    [
        ({}, True),
        ({"until": 39}, False),
        ({"until": 40}, True),
        ({"worn_until": 39}, False),
        ({"jobs": frozenset({ASSASSIN})}, False),
        ({"styles": ("雙刀",)}, False),
        ({"styles": ("拳刃", "雙刀")}, True),
    ],
)
def test_for_whom_a_goal_is(about: dict[str, Any], wanted: bool) -> None:
    plan = replace(listed(goal(30, GLADIUS, **about)), builds={THIEF: Build("拳刃", (), ())})
    assert bool(wishes.of(seen(plan)).aims) is wanted


def test_a_weapon_for_both_hands_leaves_no_room_for_a_shield() -> None:
    both = goal(30, GLADIUS, slots=34)
    assert [aim.item for aim in wishes.of(seen(listed(goal(35, GUARD), both))).aims] == [GLADIUS]


def test_one_that_is_worn_only_when_it_is_refined() -> None:
    plan = listed(goal(10, KNIFE), goal(30, MAIN_GAUCHE, refine=7, wear_at=5))
    s = seen(plan, gear(60, KNIFE, 2), gear(61, MAIN_GAUCHE, refine=4))
    assert [use.item for use in wishes.of(s).use] == [KNIFE] and not gear_goals.plans(s)
    assert goods.why_not_sold(s, s.frame.bag[-1]) == "裝備清單要的，留著穿"
    s = seen(plan, gear(60, KNIFE, 2), gear(61, MAIN_GAUCHE, refine=5))
    assert [use.item for use in wishes.of(s).use] == [MAIN_GAUCHE]


@pytest.mark.parametrize(
    ("beyond", "wear_at", "aim"),
    [("never", 7, MAIN_GAUCHE), ("never", 8, KNIFE), ("if_it_pays", 8, MAIN_GAUCHE)],
)
def test_what_may_never_be_refined_far_enough_is_not_fetched(beyond: str, wear_at: int, aim: int) -> None:
    """Crimson weapons are worth it from +7 on, two above their safe limit: three hours in the sphinx for a dagger that
    stays in the bag. This one is safe up to +7."""
    care = {"refine": {"enabled": True, "beyond_safe": beyond}}
    plan = listed(goal(10, KNIFE), goal(30, MAIN_GAUCHE, refine=9, wear_at=wear_at), items=care)
    assert [one.item for one in wishes.of(seen(plan)).aims] == [aim]
    had = [one.item for one in wishes.of(seen(plan, gear(1, MAIN_GAUCHE))).aims]
    assert had == [MAIN_GAUCHE], "the smith says why it is not worn"


@pytest.mark.parametrize(
    ("care", "home", "aim"),
    [
        ({"enabled": True}, "prontera", MAIN_GAUCHE),
        ({"enabled": False}, "prontera", KNIFE),
        ({"enabled": True, "weapon": 0}, "prontera", KNIFE),
        ({"enabled": True, "weapon": 4}, "prontera", KNIFE),
        ({"enabled": True, "weapon": 5}, "prontera", MAIN_GAUCHE),
        # No smith lives there.
        ({"enabled": True}, "geffen", KNIFE),
    ],
)
def test_nor_what_nobody_will_refine(care: dict[str, Any], home: str, aim: int) -> None:
    goals = (goal(10, KNIFE), goal(30, MAIN_GAUCHE, refine=7, wear_at=5))
    plan = listed(*goals, items={"refine": care}, town_service={"save_map": home})
    assert [one.item for one in wishes.of(seen(plan)).aims] == [aim]


def test_without_the_list() -> None:
    plan = listed(goal(30, GLADIUS), items={"gear": {"enabled": True, "goals": False}})
    assert not wishes.of(seen(plan)).aims
    assert not wishes.of(seen(listed(goal(30, GLADIUS)), job_id=7)).aims, "another career"
    s = seen(replace(listed(goal(30, GLADIUS)), gear_goals=GearGoals()))
    assert not gear_goals.plans(s) and pieces.find(s) is None


# --- wearing it -----------------------------------------------------------------------------------


def puts_on(s: Situation) -> int | None:
    out = outfit.put_on(s)
    return out.args["item_id"] if isinstance(out, Intent) and out.kind is ActionKind.EQUIP else None  # type: ignore[return-value]


def test_it_goes_on_over_a_better_one_and_stays() -> None:
    plan = listed(goal(30, MAIN_GAUCHE))
    assert puts_on(seen(plan, gear(60, DIRK, 2), gear(61, MAIN_GAUCHE, cards=(4001,)))) == MAIN_GAUCHE
    assert puts_on(seen(plan, gear(60, DIRK), gear(61, MAIN_GAUCHE, 2))) is None
    assert puts_on(seen(plan, gear(60, GLADIUS, 2), gear(61, MAIN_GAUCHE))) is None, "far stronger"


@pytest.mark.parametrize("about", [{"cards": (4001,)}, {"grade": 1}, {"options": 2}, {"rented": True}, {"cards": None}])
def test_what_the_player_has_chosen_stays(about: dict[str, Any]) -> None:
    plan = listed(goal(30, SUIT))
    s = seen(plan, gear(60, JACKET, 16, **about), gear(61, SUIT))
    assert puts_on(s) is None and not gear_goals.plans(seen(plan, gear(60, JACKET, 16, **about)))


def test_cards_that_we_have_put_in_do_not_keep_it_on() -> None:
    way = {"items": {"cards": {"enabled": True}}}
    ours, theirs = gear(60, MAIN_GAUCHE, 2, cards=(4025,)), gear(60, MAIN_GAUCHE, 2, cards=(4001,))
    assert [plan.goal.item for plan in gear_goals.plans(seen(listed(goal(30, GLADIUS), **way), ours))] == [GLADIUS]
    assert not gear_goals.plans(seen(listed(goal(30, GLADIUS), **way), theirs))


def test_what_was_wanted_before_makes_room_with_its_cards() -> None:
    plan = listed(goal(10, JACKET), goal(30, SUIT))
    assert puts_on(seen(plan, gear(60, JACKET, 16, cards=(4001,)), gear(61, SUIT))) == SUIT


def test_what_was_wanted_before_goes_by_the_numbers() -> None:
    """The coat that was bought for its place was never put on, and sold at the next counter."""
    plan = listed(goal(10, JACKET), goal(30, GLADIUS), goal(35, COAT, 0, drop()))
    s = seen(plan, gear(60, JACKET, 16), gear(61, SUIT))
    assert puts_on(s) == SUIT and goods.why_not_sold(s, s.frame.bag[-1]) is not None
    assert puts_on(seen(plan, gear(60, JACKET), gear(61, SUIT, 16))) is None, "and it stays on"
    assert puts_on(seen(plan, gear(60, JACKET))) == JACKET
    assert puts_on(seen(plan, gear(60, SUIT, 16), gear(61, JACKET, refine=10))) == JACKET, "better by now"


def test_the_better_one_of_two_alike() -> None:
    plan = listed(goal(30, SUIT))
    s = seen(plan, gear(60, SUIT, 16, refine=2), gear(61, SUIT, refine=5))
    assert puts_on(s) == SUIT
    assert goods.why_not_sold(s, s.frame.bag[-1]) is not None
    s = seen(plan, gear(60, SUIT, 16, refine=2), gear(61, SUIT, refine=1))
    assert puts_on(s) is None and wishes.why_kept(s, s.frame.bag[-1]) is None


def test_a_ring_for_each_side() -> None:
    plan = listed(goal(30, RING, RIGHT), goal(30, RING, LEFT), goal(10, CLIP, RIGHT))
    s = seen(plan, gear(60, CLIP, RIGHT), gear(61, RING))
    assert puts_on(s) == RING and [plan.goal.item for plan in gear_goals.plans(s)] == [RING]
    # The game would take off the ring on the left.
    out = outfit.put_on(seen(plan, gear(60, CLIP, RIGHT), gear(61, RING, LEFT), gear(62, RING)))
    assert isinstance(out, Intent) and out.kind is ActionKind.UNEQUIP and out.args["item_id"] == CLIP
    assert puts_on(seen(plan, gear(60, RING, RIGHT), gear(61, RING, LEFT), gear(62, RING))) is None
    # Not on the list, and nothing puts such a thing on but the player.
    assert puts_on(seen(plan, gear(60, BROOCH, RIGHT), gear(61, BROOCH, LEFT), gear(62, RING))) is None


async def test_it_is_put_on_in_the_field_and_the_other_ring_first_off() -> None:
    plan = listed(goal(30, RING, RIGHT), goal(30, RING, LEFT), goal(10, CLIP, RIGHT))
    found = (gear(60, CLIP, RIGHT), gear(61, RING, LEFT), gear(62, RING))
    town = await Town(world_with(*found), profile=plan).begin()
    await town.until(lambda: sum(item.equipped and item.item_id == RING for item in town.world.bag) == 2)


def test_what_is_for_later_is_kept() -> None:
    s = seen(
        listed(goal(60, GLADIUS), goal(30, MAIN_GAUCHE)),
        *(gear(59, KNIFE, 2), gear(60, GLADIUS), gear(61, MAIN_GAUCHE, identified=False)),
    )
    late, unknown = s.frame.bag[-2:]
    assert goods.why_not_sold(s, late) == "裝備清單要的，Base 60 起穿" and not outfit.goes_on(s, late)
    assert goods.why_not_sold(s, unknown) == "裝備清單要的，留著穿"


# --- the ways to it --------------------------------------------------------------------------------


def way_of(s: Situation) -> str:
    (plan,) = gear_goals.plans(s)
    return plan.way.kind if plan.way is not None else plan.why


@pytest.mark.parametrize(
    ("ways", "me", "rate", "taken"),
    [
        ((drop(),), {}, 1, "drop"),
        ((drop(), buy()), {}, 1, "buy"),
        # 3,000 Zeny are missing, and an hour brings about 20,000.
        ((drop(), buy()), {"zeny": 0}, 10, "drop"),
        ((buy(), drop()), {"zeny": 0}, 10, "buy"),
        ((buy(replace(HERE, price=90_000)), drop()), {"zeny": 0}, 10, "drop"),
        ((buy(replace(HERE, price=90_000)), drop()), {}, 0.1, "buy"),
        ((drop(),), {}, 0.1, "估計要打 5.0 小時，超過 2 小時"),
        ((drop(),), {"base_level": 80}, 1, "drop"),
        ((drop(level=41),), {}, 1, "Base 41 起才去拿"),
        ((drop(hunt=replace(HUNT, prey=(Prey(1015, 60, 200, 40, 40, 100),))),), {}, 1, "那裡的怪比我們高 20 級"),
        ((drop(hunt=replace(HUNT, prey=(Prey(1015, 17, 200, 900, 40, 100),))),), {}, 1, "那裡的怪一下打 900，太痛"),
        ((Way(kind="quest", quest="伊甸園訓練一"),), {}, 1, "伊甸園任務「伊甸園訓練一」現在不能做"),
        ((buy(FAR),), {}, 1, "店在別的城，現在去不了"),
    ],
)
def test_which_way_is_taken(ways: tuple[Way, ...], me: dict[str, Any], rate: float, taken: str) -> None:
    plan = listed(goal(30, GLADIUS, 0, *ways), server_features={"drop_rate": rate})
    assert way_of(seen(plan, **{"base_level": 40, **me})) == taken


@pytest.mark.parametrize(
    ("level", "prey", "rate", "taken"),
    [
        # Ten hours on average.
        (99, Prey(1015, 90, 200, 40, 40, 100), 0.05, "估計要打 10.0 小時，超過 4 小時"),
        (100, Prey(1015, 90, 200, 40, 40, 100), 0.05, "drop"),
        # What the map gives falls as often on a server with ten times the drops.
        (99, Prey(1015, 90, 200, 40, 40, 5), 10, "drop"),
        (99, Prey(1015, 90, 200, 40, 40, 5, True), 10, "估計要打 10.0 小時，超過 4 小時"),
    ],
)
def test_from_the_third_job_on_a_hunt_may_be_long(level: int, prey: Prey, rate: float, taken: str) -> None:
    hunt = replace(HUNT, prey=(prey,), most_ms=50 * gear_goals.HOUR, flat=True)
    plan = listed(goal(30, GLADIUS, 0, drop(hunt=hunt)), server_features={"drop_rate": rate})
    assert way_of(seen(plan, base_level=level)) == taken


@pytest.mark.parametrize(
    ("level", "rate", "have", "wanted"),
    [
        # A hundred hours on average, and the list gives it forty: the one before it is bought.
        (100, 1, (), STILETTO),
        # On a server with ten times the drops it takes ten: that is long too, so first the one from the shop, then it.
        (100, 10, (), STILETTO),
        (100, 10, (STILETTO,), GLADIUS),
        (100, 100, (), GLADIUS),
        # The second to last will do when the last before it cannot be had either.
        (100, 1, (STILETTO,), GLADIUS),
        # Before the third job all goes as it did: the usual rules choose what is worn until then.
        (99, 1, (), GLADIUS),
    ],
)
def test_until_a_long_hunt_is_done_the_one_before_it_will_do(
    level: int, rate: float, have: tuple[int, ...], wanted: int
) -> None:
    hunt = replace(HUNT, prey=(Prey(1015, 90, 200, 40, 40, 0.5),), most_ms=40 * gear_goals.HOUR, flat=True)
    goals = goal(30, STILETTO, 0, buy()), goal(60, GLADIUS, 0, drop(hunt=hunt))
    plan = listed(*goals, server_features={"drop_rate": rate})
    s = seen(plan, *(gear(60 + n, item) for n, item in enumerate(have)), base_level=level, zeny=500_000)
    assert [found.goal.item for found in gear_goals.plans(s)] == [wanted]


def test_the_one_before_is_kept_until_it_is_refined_enough() -> None:
    goals = goal(30, STILETTO, 0, buy()), goal(50, DIRK, 0, buy(), refine=5, wear_at=5), goal(60, GLADIUS, 0, drop())
    bare, better = gear(60, DIRK), gear(61, GLADIUS)
    s = seen(listed(*goals), bare, base_level=100)
    assert wishes.why_kept(s, bare) == "裝備清單要的，留著穿"
    assert (found := wishes.of(s).about(DIRK)) is not None and found.wear_at == 5
    s = seen(listed(*goals), bare, better, base_level=100)
    assert wishes.why_kept(s, bare) is None


@pytest.mark.parametrize(
    ("worn", "bag", "on", "hunted"),
    [
        # As far as it is refined without a risk, one hunt after the other until both holes are full.
        ({"refine": 6}, 0, True, True),
        ({"refine": 6, "cards": (SOLDIER, 0)}, 0, True, True),
        ({"refine": 6, "cards": (SOLDIER, SOLDIER)}, 0, True, False),
        # One that we have goes in first. The smith goes before the cards, and the player may have said no.
        ({"refine": 6}, 1, True, False),
        ({"refine": 5}, 0, True, False),
        ({"refine": 6}, 0, False, False),
    ],
)
def test_the_cards_of_what_is_worn_are_hunted_for(worn: dict[str, Any], bag: int, on: bool, hunted: bool) -> None:
    cards = ((SOLDIER, "邪骸戰士卡片"),) * 2
    listed_goal = goal(30, STILETTO, 0, buy(), refine=9, holes=2, cards=cards, card_ways=(drop(),))
    plan = listed(listed_goal, items={"cards": {"enabled": on}, "refine": {"enabled": True}})
    held = [replace(new_item(70, WHITE_POTION, bag), item_id=SOLDIER, category="card")] if bag else []
    s = seen(plan, gear(60, STILETTO, 2, slots=2, **worn), *held)
    found = gear_goals.plans(s)
    assert [(one.goal.item, one.way is not None and one.way.kind, one.goal.slot) for one in found] == (
        [(SOLDIER, "drop", 0)] if hunted else []
    )


@pytest.mark.parametrize(
    ("most_hours", "wanted"),
    [
        # A better one within reach comes first: cards are not put into what is soon taken off.
        (40, [GLADIUS]),
        # That one takes too long for us: so the holes of what we wear are filled.
        (2, [GLADIUS, SOLDIER]),
    ],
)
def test_no_cards_for_what_is_soon_taken_off(most_hours: int, wanted: list[int]) -> None:
    cards = ((SOLDIER, "邪骸戰士卡片"),)
    hunt = replace(HUNT, prey=(Prey(1015, 90, 200, 40, 40, 5),), most_ms=most_hours * gear_goals.HOUR, flat=True)
    worn = goal(30, STILETTO, 0, buy(), holes=1, cards=cards, card_ways=(drop(),))
    plan = listed(worn, goal(60, GLADIUS, 0, drop(hunt=hunt)), items={"cards": {"enabled": True}})
    s = seen(plan, gear(60, STILETTO, 2, slots=1), base_level=100)
    assert [found.goal.item for found in gear_goals.plans(s)] == wanted


def test_a_hunt_is_reckoned_for_us_as_we_are(monkeypatch: pytest.MonkeyPatch) -> None:
    plan = listed(goal(30, GLADIUS, 0, drop()))

    def by(who: Fighter) -> tuple[str, float]:
        monkeypatch.setattr(ground_risk, "fighter", lambda s: who)
        s = seen(plan, base_level=40)
        return way_of(s), gear_goals.plans(s)[0].hours

    strong, weak = by(Fighter(40, 5_000, 900.0)), by(Fighter(40, 5_000, 300.0))
    assert strong[0] == weak[0] == "drop" and strong[1] < weak[1]
    assert "一小時會倒下" in by(Fighter(40, 60, 300.0))[0]


def test_what_lies_in_the_storage_is_not_missing() -> None:
    s = seen(listed(goal(30, GLADIUS)))
    assert gear_goals.plans(s)
    s.memory.town.wardrobe = (gear(1, GLADIUS),)
    assert not gear_goals.plans(s)
    found = outfitting.from_storage(s, s.memory.town.wardrobe)
    assert found is not None and found.item_id == GLADIUS


def test_how_far_to_refine_it_and_with_which_cards() -> None:
    cards = ((4001, "波利卡片"), (4001, "波利卡片"), (4002, "瘋兔卡片"))
    s = seen(
        listed(goal(30, GLADIUS, refine=7, cards=cards, holes=3), goal(60, SUIT, refine=4)),
        *(gear(60, GLADIUS, 2, cards=(4001, 0, 0)), gear(61, GLADIUS), gear(62, SUIT)),
    )
    worn, spare, later = s.frame.bag[-3:]
    assert (gear_goals.wanted_refine(s, worn), gear_goals.wanted_cards(s, worn)) == (7, (4001, 4002))
    assert (gear_goals.wanted_refine(s, spare), gear_goals.wanted_cards(s, spare)) == (0, ())
    assert gear_goals.wanted_refine(s, later) == 0


# --- buying it -------------------------------------------------------------------------------------


async def test_it_is_bought_instead_of_what_the_numbers_say() -> None:
    sold = {STILETTO: 2_000, MAIN_GAUCHE: 3_000}
    shops = {"gear_shops": [HERE.place], "goods": {HERE.place: sold}}
    plan = listed(goal(30, MAIN_GAUCHE), town_service=shops)
    start = world_with(gear(60, KNIFE, 2), shop=sold, zeny=200_000)

    def dry(world: TownWorld) -> None:
        start(world)
        world.bag = [item for item in world.bag if item.category != "healing"]

    town = await Town(dry, profile=plan).begin()
    await town.until(lambda: bool(town.did(ActionKind.SHOP_BUY)) and town.world.me.map == FIELD)
    assert town.state is RunState.RUNNING, town.why
    bought = [row["item_id"] for args in town.did(ActionKind.SHOP_BUY) for row in args["items"]]
    assert MAIN_GAUCHE in bought and STILETTO not in bought
    assert {item.item_id for item in town.world.bag if item.equipped} & {*CATALOG} == {MAIN_GAUCHE}


@pytest.mark.parametrize(
    ("price", "zeny", "bought"),
    [
        (3_000, 200_000, MAIN_GAUCHE),
        # The money is kept for it, unless the other one costs next to nothing beside it.
        (90_000, 60_000, None),
        (90_000 * 4, 60_000, STILETTO),
    ],
)
def test_the_money_waits_for_what_is_on_the_list(price: int, zeny: int, bought: int | None) -> None:
    shops = {"gear_shops": [HERE.place], "goods": {HERE.place: {STILETTO: 25_000}}}
    plan = listed(goal(30, MAIN_GAUCHE, 0, buy(replace(HERE, price=price))), town_service=shops)
    s = seen(plan, gear(60, KNIFE, 2), new_item(70, WHITE_POTION, 20), zeny=zeny)
    offer = outfitting.choice(s)
    assert (offer.item_id if offer is not None else None) == bought


@pytest.mark.parametrize(("price", "bought"), [(30_000, CLIP), (60_000, None)])
def test_a_part_of_what_is_put_by_for_the_next_job_is_for_the_list(
    monkeypatch: pytest.MonkeyPatch, price: int, bought: int | None
) -> None:
    plan = listed(goal(30, CLIP, RIGHT, buy(replace(HERE, price=price))), town_service={"gear_shops": [HERE.place]})
    monkeypatch.setattr(progress, "put_by", lambda s: 1_285_000)
    s = seen(plan, gear(60, KNIFE, 2), new_item(70, WHITE_POTION, 20), zeny=200_000)
    offer = outfitting.choice(s)
    assert (offer.item_id if offer is not None else None) == bought


@pytest.mark.parametrize(("afar", "here", "taken"), [(3_000, 3_000, HERE), (3_000, 5_000, HERE), (3_000, 9_000, FAR)])
def test_the_shop_at_home_unless_the_other_one_is_worth_the_way(afar: int, here: int, taken: Shop) -> None:
    shops = replace(FAR, price=afar), replace(HERE, price=here)
    way = Way(kind="buy", zeny=10_000, shops=shops)
    s = seen(listed(goal(30, GLADIUS, 0, way), server_features={"tw_warper": True}), zeny=200_000, map="prontera")
    shop = gear_goals.shop_of(s, way)
    assert shop is not None and shop.place == taken.place


def test_the_town_of_a_shop() -> None:
    plan = listed(goal(30, GLADIUS, 0, buy(FAR)), server_features={"tw_warper": True})
    s = seen(plan, new_item(71, BUTTERFLY_WING, 2), zeny=200_000, map="prontera")
    offer = outfitting.choice(s)
    assert offer is not None and (offer.item_id, offer.place, offer.town) == (GLADIUS, "alberta_in 188 21", "alberta")
    trip = Trip("gear", "", 0)
    trip.offer = offer
    assert outfitting.is_away(s, trip)


def test_nothing_is_bought_that_would_not_go_on() -> None:
    plan = listed(goal(30, GUARD))
    assert outfitting.choice(seen(plan, zeny=200_000)) is not None
    assert outfitting.choice(seen(plan, gear(60, GUARD), zeny=200_000)) is None
    assert outfitting.choice(seen(plan, gear(60, GLADIUS, 34), zeny=200_000)) is None, "both hands are full"


# --- having it made --------------------------------------------------------------------------------

STEEL, HILT, HAMMER = 999, 7022, 614
FORGING, DAGGERS = 95, 95
STEEL_HUNT = replace(HUNT, prey=(Prey(1015, 17, 200, 40, 40, 1_000),), most_ms=0)
MATERIALS = {STEEL: "鋼鐵", HILT: "老舊劍柄", HAMMER: "黃金錘子"}


@pytest.fixture
def materials(monkeypatch: pytest.MonkeyPatch) -> None:
    for item_id, name in MATERIALS.items():
        monkeypatch.setitem(NAMES, item_id, name)
        monkeypatch.setitem(WEIGHTS, item_id, 100)
        monkeypatch.setitem(CATEGORIES, item_id, "etc")


def made(kind: str = "craft", **more: Any) -> Way:
    parts = Part(item=STEEL, count=30, hunts=(STEEL_HUNT,)), Part(item=HILT, count=1, price=5_000)
    return Way(kind=kind, piece=PIECE, needs=Needs(**{"zeny": 20_000, "parts": parts} | more))


@pytest.mark.parametrize(
    ("way", "items", "me", "taken"),
    [
        (made(), {}, {}, "craft"),
        (made(), {"craft": {"npc": False}}, {}, "設定寫了不請 NPC 做（npc）"),
        (made(), {"craft": {"forge": False}}, {}, "craft"),
        (made(), {"craft": {"max_zeny": 24_999}}, {}, "要花 25,000 Zeny，超過設定的上限（max_zeny）24,999"),
        (made(jobs=frozenset({ASSASSIN})), {}, {}, "不替我們的職業做"),
        (made("forge", skill=(FORGING, 1)), {}, {}, "還沒學會打造它"),
        (made(parts=(Part(item=STEEL, count=30),)), {}, {}, "鋼鐵：打不到"),
        (
            made(parts=(Part(item=STEEL, count=900, hunts=(STEEL_HUNT,)),)),
            {},
            {},
            "估計材料要打 45.2 小時，超過 4 小時",
        ),
    ],
)
@pytest.mark.usefixtures("materials")
def test_who_makes_it(way: Way, items: dict[str, Any], me: dict[str, Any], taken: str) -> None:
    s = seen(listed(goal(30, GLADIUS, 0, way), items=ITEMS | items), **{"zeny": 200_000} | me)
    assert way_of(s) == taken


@pytest.mark.usefixtures("materials")
def test_the_materials_are_kept_until_it_is_made() -> None:
    plan = listed(goal(30, GLADIUS, 0, made()))
    s = seen(plan, new_item(70, STEEL, 12))
    assert goods.why_not_sold(s, s.frame.bag[-1]) == "裝備清單要的東西用它做，不賣"
    assert wishes.reserve(s) == {STEEL: 30, HILT: 1}
    assert not wishes.reserve(seen(plan, new_item(70, STEEL, 12), gear(60, GLADIUS)))


def test_a_smith_who_often_fails_reckons_with_more_materials(monkeypatch: pytest.MonkeyPatch) -> None:
    # With the kills of the list, 200 an hour.
    monkeypatch.setattr(ground_risk, "fighter", lambda s: None)
    way = made("forge", skill=(DAGGERS, 1))
    skill = SkillState(DAGGERS, 1, SkillTarget.PASSIVE, "鍛造短劍", 0, 0, 0)
    me = {"zeny": 200_000, "job_level": 50, "stats": {"dex": (50, 10, 1), "luk": (20, 0, 1)}}
    s = seen(listed(goal(30, GLADIUS, 0, way), items=ITEMS | {"gear": {"enabled": True, "goal_max_hours": 10}}), **me)
    s = replace(s, context=replace(s.context, frame=replace(s.frame, skills=(skill,))))
    (plan,) = gear_goals.plans(s)
    easy = gear_goals._chance_to_forge(s, STILETTO, (DAGGERS, 1))
    hard = gear_goals._chance_to_forge(s, GLADIUS, (DAGGERS, 1))
    # 5 of the draw, 20 or 10 for the level of the weapon, 10 of Job 50, 8 of DEX 60 and LUK 20, 5 of the skill.
    assert (easy, hard) == (pytest.approx(0.48), pytest.approx(0.38))
    assert plan.hours == pytest.approx((0.2 + 30 / 20) / hard, rel=0.15)


@pytest.mark.parametrize(
    ("way", "told"),
    [
        (buy(), Aim("裝備", "買羅馬短劍", 200_000, 3_000, "Zeny")),
        (buy(FAR), Aim("裝備", "去艾爾貝塔（alberta）買羅馬短劍", 200_000, 3_000, "Zeny")),
        (drop(), Aim("裝備", "打怪拿羅馬短劍（斐揚洞穴1樓）")),
        (made(), Aim("裝備", "羅馬短劍，收集材料請人做")),
        (drop(level=60), Aim("裝備", "想要羅馬短劍，Base 60 起才去拿")),
    ],
)
@pytest.mark.usefixtures("materials")
def test_the_console_tells_what_is_wanted_next_and_how(way: Way, told: Aim) -> None:
    s = seen(listed(goal(30, GLADIUS, 0, way), server_features={"tw_warper": True}), zeny=200_000)
    assert [aim for aim in aims.ahead(s) if aim.name == "裝備"] == [told]
