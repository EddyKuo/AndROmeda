"""Who lacks only the money earns it where this character gets most, and not where all the others stand
(behavior.earning)."""

from __future__ import annotations

from collections import Counter
from collections.abc import Callable, Iterable
from dataclasses import replace
from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior import earning, ground_risk, routes
from ro_agent.behavior.memory import TrainingMemory
from ro_agent.config.models import LeaveMap, WhenPoor
from ro_agent.config.routes import EARNING, SAFE, Stage, Training
from ro_agent.engine.types import BagItem, SelfState
from ro_agent.rules import grounds
from ro_agent.rules.grounds import Yield

BOW = "弓箭單人練功"
CAVE, OTTERS = Stage(0, 0, f"{BOW}{SAFE}", "洞穴", "pay_dun00"), Stage(0, 0, f"{BOW}{EARNING}", "海獺", "cmd_fild04")
OTHERS = tuple(
    Stage(0, 0, f"{BOW}・{name}{SAFE}", name, name) for name in ("pay_fild02", "gef_fild05", "mjolnir_01", "ayo_dun01")
)
STAGES = (Stage(1, 276, f"{BOW}1", "甲", "prt_fild08"), OTTERS, CAVE, *OTHERS)
STATS = dict.fromkeys(("str", "agi", "vit", "int", "dex", "luk"), (60, 10, 2))


def someone(name: str = "甲", *, current: str | None = None, **more: Any) -> Any:
    me = SelfState(name=name, job_id=11, base_level=99, job_level=50, max_hp=6000, hp=6000, stats=STATS, zeny=50_000)
    s: Any = SimpleNamespace(
        me=replace(me, **more),
        now=10_000_000,
        known={},
        frame=SimpleNamespace(bag=(BagItem(1, 1718, 1, "1718-0", equipped=True),), unread=()),
        profile=SimpleNamespace(training=Training("全自動", current, {11: "bow"}, {"bow": STAGES})),
        config=SimpleNamespace(when_poor=WhenPoor(), leave_map=LeaveMap()),
        context=SimpleNamespace(counters={}),
        memory=SimpleNamespace(
            training=TrainingMemory(stage=current),
            town=SimpleNamespace(trip=None, stranded=False),
            company=SimpleNamespace(part=None, level=None),
        ),
        is_too_hard=lambda step, level: False,
    )
    return s


def paying(**zeny: int) -> Callable[..., Yield | None]:
    """Made-up numbers: Zeny an hour by the map."""

    def hour(s: Any, place: str) -> Yield | None:
        if place not in zeny:
            return None
        return Yield(place, 0, 0, zeny[place], 0, zeny[place], 0.0, 600, 1, 0, ())

    return hour


def choices(names: Iterable[str]) -> Counter[str]:
    found = Counter[str]()
    for name in names:
        stage = routes._earner(someone(name), STAGES, 99)
        assert stage is not None
        found[stage.map] += 1
    return found


def test_the_best_is_taken_by_numbers(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(ground_risk, "for_money", paying(pay_dun00=20_000, cmd_fild04=40_000, pay_fild02=25_000))
    assert choices("甲乙丙丁") == {"cmd_fild04": 4}


def test_of_those_that_are_as_good_each_character_has_its_own(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(ground_risk, "for_money", paying(pay_dun00=27_000, cmd_fild04=28_000, pay_fild02=26_000))
    found = choices(f"T{number}" for number in range(60))
    assert found.keys() == {"pay_dun00", "cmd_fild04", "pay_fild02"} and min(found.values()) > 10
    assert len({routes._earner(someone("甲"), STAGES, 99) for _ in range(5)}) == 1


def test_it_does_not_move_for_a_few_zeny_more(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(ground_risk, "for_money", paying(pay_dun00=25_000, cmd_fild04=30_000))
    assert routes._earner(someone(current=CAVE.name), STAGES, 99) == CAVE
    monkeypatch.setattr(ground_risk, "for_money", paying(pay_dun00=20_000, cmd_fild04=30_000))
    assert routes._earner(someone(current=CAVE.name), STAGES, 99) == OTTERS


def test_nobody_dies_for_money(monkeypatch: pytest.MonkeyPatch) -> None:
    pays = paying(pay_dun00=20_000, cmd_fild04=60_000)
    risky = {"cmd_fild04": 1.0, "pay_dun00": 0.0}

    def hour(s: Any, place: str) -> Yield | None:
        found = pays(s, place)
        return found and found._replace(danger=risky[place])

    monkeypatch.setattr(ground_risk, "for_money", hour)
    assert routes._earner(someone(), STAGES, 99) == CAVE


def test_the_cost_counts_twice_for_it_is_known_only_so_well() -> None:
    hour = Yield("a", 0, 0, 50_000, 20_000, 30_000, 0, 0, 0, 0, ())
    assert grounds.surely(hour) == 10_000


def test_without_numbers_it_goes_by_the_level() -> None:
    unknown = someone(stats=None)
    assert routes._earner(unknown, STAGES, 82) == CAVE and routes._earner(unknown, STAGES, 120) == OTTERS


def hunts(s: Any, minutes: float, kills_a_minute: float) -> None:
    for _ in range(int(minutes * 60)):
        s.now += 1000
        s.known.clear()
        s.context.counters["kills"] = s.context.counters.get("kills", 0) + kills_a_minute / 60
        earning.watch(s)


@pytest.fixture
def in_the_cave(monkeypatch: pytest.MonkeyPatch) -> Any:
    monkeypatch.setattr(ground_risk, "for_money", paying(pay_dun00=27_000, cmd_fild04=14_000, pay_fild02=20_000))
    monkeypatch.setattr(earning.areas, "on_ground", lambda _: True)
    monkeypatch.setattr(earning.areas, "ground", lambda _: SimpleNamespace(map="pay_dun00"))
    return someone(current=CAVE.name)


def test_a_ground_that_others_hunt_empty_is_left_for_the_next_best(in_the_cave: Any) -> None:
    """Seen live, 2026-12-29: eight stood in the cave at once. 600 an hour are ten a minute."""
    hunts(in_the_cave, 5, 1.5)
    assert earning.is_empty(in_the_cave, CAVE.name)
    chosen = routes._earner(in_the_cave, STAGES, 99)
    assert chosen is not None and chosen.map == "pay_fild02"
    in_the_cave.now += 30 * 60_000
    assert routes._earner(in_the_cave, STAGES, 99) == CAVE


def test_a_little_less_than_reckoned_is_no_reason_to_go(in_the_cave: Any) -> None:
    hunts(in_the_cave, 20, 5)
    assert not earning.is_empty(in_the_cave, CAVE.name)


@pytest.mark.parametrize(
    ("own", "minutes", "kills_a_minute", "left"),
    [
        # Ten a minute are reckoned. Without a word of the player: after four minutes, below three a minute.
        ({}, 3.9, 0, False),
        ({}, 4.1, 2.9, True),
        ({}, 4.1, 3.1, False),
        ({"watch_min": 1}, 1.1, 2.9, True),
        ({"watch_min": 10}, 9.5, 0, False),
        ({"few_kills_pct": 60}, 4.1, 5, True),
        # Never for the kills.
        ({"few_kills_pct": 0}, 20, 0, False),
    ],
)
def test_the_player_says_when_a_ground_is_empty(
    in_the_cave: Any, own: dict[str, int], minutes: float, kills_a_minute: float, left: bool
) -> None:
    in_the_cave.config.when_poor = WhenPoor(**own)
    hunts(in_the_cave, minutes, kills_a_minute)
    assert earning.is_empty(in_the_cave, CAVE.name) is left


def test_the_player_says_how_long_it_is_left_alone(in_the_cave: Any) -> None:
    in_the_cave.config.when_poor = WhenPoor(empty_rest_min=5)
    hunts(in_the_cave, 4, 0)
    in_the_cave.now += 4 * 60_000
    assert earning.is_empty(in_the_cave, CAVE.name)
    in_the_cave.now += 60_000
    assert not earning.is_empty(in_the_cave, CAVE.name)


def test_the_time_in_town_and_on_other_steps_does_not_count(in_the_cave: Any) -> None:
    in_the_cave.memory.town.trip = object()
    hunts(in_the_cave, 20, 0)
    in_the_cave.memory.town.trip = None
    in_the_cave.memory.training.stage = f"{BOW}1"
    hunts(in_the_cave, 20, 0)
    assert not in_the_cave.memory.training.empty


def test_when_all_are_empty_the_best_one_is_still_there(in_the_cave: Any) -> None:
    in_the_cave.memory.training.empty = {stage.name: in_the_cave.now + 1000 for stage in STAGES}
    assert routes._earner(in_the_cave, STAGES, 99) == CAVE


def on_my_map(monkeypatch: pytest.MonkeyPatch, mine: int) -> Stage:
    """Somebody with the levels for the rebirth and a map of the player's own: where to?"""
    own = Stage(1, 276, f"{BOW}1", "甲", "yuno_fild09")
    stages = (own, OTTERS, CAVE)
    monkeypatch.setattr(ground_risk, "for_money", paying(yuno_fild09=mine, pay_dun00=20_000, cmd_fild04=40_000))
    monkeypatch.setattr(routes.progress, "saving", lambda s: True)
    monkeypatch.setattr(routes, "_earns_first", lambda s, stages, best, usual, level: best)
    s = someone(current=own.name)
    s.broke = False
    return routes._of_the_named(s, stages, own, 99)


def test_the_players_own_map_stands_when_it_pays_as_well(monkeypatch: pytest.MonkeyPatch) -> None:
    """Seen live: 99/50 on its own ``yuno_fild09``, which paid well, and led to the cave after 38 seconds."""
    assert on_my_map(monkeypatch, 35_000).map == "yuno_fild09"


def test_from_a_map_that_pays_little_it_goes_and_earns(monkeypatch: pytest.MonkeyPatch) -> None:
    assert on_my_map(monkeypatch, 15_000).map == "cmd_fild04"


NINE = ("bow", "song", "knight_twohand", "crusader_spear", "katar", "rogue_dagger", "smith_axe", "mage_fire",
        "sage_elemental")  # fmt: skip


def test_the_nine_that_save_for_the_rebirth_do_not_stand_in_one_place() -> None:
    """With the numbers of the game, each as its route has it at 99."""
    every = ("pay_dun00", "cmd_fild04", "pay_fild02", "gef_fild05", "mjolnir_01", "ayo_dun01", "ayo_fild02")
    best: set[str] = set()
    for style in NINE:
        who = grounds.normal(style, 99)
        assert who is not None
        hours = {place: grounds.for_money(place, who) for place in every}
        safe = {place: grounds.surely(hour) for place, hour in hours.items() if hour is not None and hour.danger < 0.5}
        most = max(safe.values())
        assert most > 15_000, style
        good = {place for place, brings in safe.items() if brings * 100 >= WhenPoor().as_good_pct * most}
        assert good - {"pay_dun00"}, f"{style} has nothing but the small cave"
        best |= good
    # The otters pay everybody best since the ledger knows the weapons of the lists.
    assert best >= {"cmd_fild04", "pay_fild02", "pay_dun00"}
