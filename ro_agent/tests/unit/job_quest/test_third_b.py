"""咒術士、妖術師、大主教: what is new in their files, played in the made-up world."""

from __future__ import annotations

from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from course_world import CourseWorld, Run
from quest_world import PRESETS

from ro_agent.behavior import combat
from ro_agent.behavior.job_quest import arena, course, errand, gems, run
from ro_agent.behavior.job_quest.course import FROZEN
from ro_agent.behavior.job_quest.state import Arena, Course
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Hold
from ro_agent.behavior.town import goods
from ro_agent.config.job_quests import read
from ro_agent.config.models import JobQuests, TownService
from ro_agent.engine.types import ActionKind, BagItem, Epochs, HelperState, Intent, Priority, Quest, Unit, UnitKind
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock_town import new_item


@pytest.mark.parametrize("file", ["warlock", "sorcerer", "arch_bishop"])
async def test_from_the_second_job_to_the_third(tmp_path: Path, file: str) -> None:
    run = Run(tmp_path, file)
    await run.until(run.changed)
    assert set(run.world.ended) <= {"passed"}


async def test_the_rings_come_off_before_he_wants_to_see_them(tmp_path: Path) -> None:
    run = Run(tmp_path, "warlock")
    await run.until(lambda: any(quest.quest_id == 11107 for quest in run.world.quests))
    run.world.bag = [item for item in run.world.bag if item.item_id not in (6151, 6152)]
    # On before we hunt, and before the way there. Seen live: he waited for them among four monsters, and died of it.
    await run.until(lambda: run.world.wears(2796) and run.world.wears(2797))
    assert run.world.me.map != "spl_fild02"
    run.world.give(6151, 1)
    run.world.give(6152, 1)
    await run.until(lambda: any(quest.quest_id == 11108 for quest in run.world.quests))
    assert sum(kind is ActionKind.UNEQUIP for kind, _ in run.world.done) == 2


async def test_the_shrine_is_begun_anew_when_we_are_thrown_out(tmp_path: Path) -> None:
    def unlucky(world: CourseWorld) -> None:
        world.unlucky = 1

    run = Run(tmp_path, "arch_bishop", 0, unlucky)
    await run.until(run.changed)
    assert run.world.ended == ["unlucky", "passed"]
    # The one left over from the first time, and the first one of the second time.
    assert sum(kind is ActionKind.MERCENARY_DISMISS for kind, _ in run.world.done) == 2


async def test_holy_water_is_made_in_the_water(tmp_path: Path) -> None:
    run = Run(tmp_path, "arch_bishop")
    await run.until(lambda: any(quest.quest_id == 2188 for quest in run.world.quests))
    run.world.bag = [item for item in run.world.bag if item.item_id != 523]
    await run.until(lambda: run.world.has(523) > 0)
    assert run.world.me.map == "umbala" and run.world.me.cell == (137, 197)


class _Said(dict[str, Any]):
    """An intent, as far as these tests look."""

    label = "暗之障壁"


@pytest.mark.parametrize(
    ("ice", "burning", "at_us", "nova_ms", "ice_ms", "first"),
    [
        (0, 0, (), None, None, 87),
        (1, 2, (FROZEN,), None, None, 87),
        (3, 1, (), None, None, 18),
        (3, 2, (), None, None, 88),
        (3, 2, (), 98_000, 90_000, 83),
        (3, 0, (FROZEN,), None, None, 18),
        # The ice melts after 44 seconds: frozen first, and no long spell any more.
        (3, 0, (), None, 59_000, 88),
        (3, 2, (FROZEN,), None, 57_000, None),
    ],
)
def test_behind_the_ice(
    monkeypatch: pytest.MonkeyPatch,
    ice: int,
    burning: int,
    at_us: tuple[int, ...],
    nova_ms: int | None,
    ice_ms: int | None,
    first: int | None,
    rest_ms: int = 0,
    me: tuple[int, int] = (21, 17),
    at: tuple[int, int] = (21, 20),
    ring: int = 0,
    mine: tuple[int, ...] = (),
    many: int = 1,
    met: int = 0,
    shelter: str = "",
) -> None:
    """In the chamber of magic: who strikes over the ice is frozen or held off, then spells."""
    room = next(step for step in read(PRESETS)["咒術士"].steps if step.kind == "course").trial["rooms"][0]
    naga = SimpleNamespace(
        unit=SimpleNamespace(
            key="a", hp=9, cell=at, statuses=at_us, class_id=2047, attacking_us=True, in_sight_line=True
        ),
        distance=3,
    )
    known = (12, 87, 88, 400, 83) if shelter else (83, 87, 88, 18)
    takes_ms = {"a quick wall": 171, "a wall of 10": None, "a wall of 7": None}.get(shelter, 612)
    level = 7 if shelter == "a wall of 7" else 10
    skills = [SimpleNamespace(skill_id=number, level=level, sp_cost=9, cast_ms=takes_ms) for number in known]
    stones = 0 if shelter == "no stones" else 30
    cells = [*room["nook"]["cells"][:ice], *room["nook"]["fire"][:burning]]
    cells += [cell for wall in room["nook"]["ring"][:ring] for cell in wall["cells"]]
    s: Any = SimpleNamespace(
        now=99_000,
        me=SimpleNamespace(cell=me, casting=False, moving=False, global_ready_at_ms=None, statuses=mine),
        frame=SimpleNamespace(
            bag=[SimpleNamespace(item_id=717, amount=stones)],
            skills=skills,
            hazards=[SimpleNamespace(cell=(x, y), skill_id=87) for x, y in cells],
        ),
        memory=SimpleNamespace(suspend=lambda *_: None),
        waiting=lambda *_: None,
        intent=lambda _, args, *__: args,
        learned=lambda number: next((k for k in skills if k.skill_id == number), None),
        sheltered=shelter == "inside",
    )
    monkeypatch.setattr(course.combat, "attack_rules", lambda _, wishes: {"skill_id": wishes[0].skill})
    monkeypatch.setattr(course.combat, "try_rule", lambda _, __, rule, *___, **____: _Said(skill_id=rule.skill))
    monkeypatch.setattr(course, "replace", lambda out, **_: out)
    monkeypatch.setattr(course, "Intent", dict)
    c = Course(nova_ms=nova_ms, ice_ms=ice_ms, rest_ms=rest_ms, to=(21, 17), met={str(n) for n in range(met)})
    out: Any = course._behind_ice(s, c, room, [naga] * many, skills[1], "")  # type: ignore[list-item, arg-type]
    assert out["skill_id"] == first if first else isinstance(out, Hold)
    if first == 87 and square_distance(me, at) > course.FROST_CELLS:
        assert [out["x"], out["y"]] == room["nook"]["ring"][ring]["at"]
    elif first == 87 and ice:
        # The middle one stands: nothing comes of another one there.
        assert (out["x"], out["y"]) == (21, 18)


@pytest.mark.parametrize(
    ("statuses", "helper_hp", "skill"), [((), 5_000, None), ((), 3_000, 28), ((884,), 3_000, 34), ((), 0, None)]
)
def test_a_curse_is_taken_off_and_the_helper_healed(
    monkeypatch: pytest.MonkeyPatch, statuses: tuple[int, ...], helper_hp: int, skill: int | None
) -> None:
    """Cursed, the priest crept along, and the helper, without whom all begins anew, was beaten to death."""
    intent = Intent(ActionKind.CAST_UNIT, {}, Priority.RECOVERY, "", "", Epochs())
    tried: list[int] = []

    def attempt(_s: Any, _path: Any, rule: Any, *_: Any, **_more: Any) -> Intent:
        tried.append(rule.skill)
        return intent

    monkeypatch.setattr(errand.combat, "attempt", attempt)
    unit = Unit(key="70:1", kind=UnitKind.COMPANION, cell=(1, 1))
    helper = HelperState("70:1", "傭兵", hp=helper_hp, max_hp=5_500, alive=helper_hp > 0)
    s: Any = SimpleNamespace(
        me=SimpleNamespace(casting=False, statuses=statuses),
        waiting=lambda *_: None,
        frame=SimpleNamespace(mercenary=helper, units=(unit,)),
    )
    assert errand._look_after(s) is (intent if skill else None)
    assert tried == ([skill] if skill else [])


@pytest.mark.parametrize("trial", [errand, course])
def test_in_a_trial_she_heals_herself_as_well(monkeypatch: pytest.MonkeyPatch, trial: Any) -> None:
    """Seen live: beaten down from 92% to nothing beside a nightmare with 2% left, and 2,200 SP not used."""
    heal = Intent(ActionKind.CAST_UNIT, {}, Priority.RECOVERY, "治癒術", "", Epochs())
    monkeypatch.setattr(trial.recovery, "use_recovery_item", lambda _: None)
    monkeypatch.setattr(trial.recovery, "fill_up", lambda *_: None)
    monkeypatch.setattr(trial.recovery, "own_heal", lambda _, urgent: (heal, urgent))
    s: Any = SimpleNamespace(me=SimpleNamespace(cell=(120, 49), casting=False, sitting=False), on_us=(), now=0)
    step: Any = SimpleNamespace(trial={"start": [119, 49], "acts": []})
    q: Any = SimpleNamespace(course=Course(room=0, leg=0))
    assert trial.step(s, q, "", step) is heal
    s.me.casting = True
    assert trial.recovery.heal_in_a_trial(s) is None


@pytest.mark.parametrize(("carried", "stuck"), [(23_000, False), (27_000, True)])
def test_who_carries_too_much_gets_no_reagent(carried: int, stuck: bool) -> None:
    """Even one without any weight: the staff said eight times that we had got it, and the bag stayed as it was."""
    s: Any = SimpleNamespace(me=SimpleNamespace(weight=carried, max_weight=24_300), frame=SimpleNamespace(bag=()))
    staff = [step for step in read(PRESETS)["妖術師"].steps if step.room == (1, 0)]
    assert len(staff) == 8 and all((run._too_full(s, step) is not None) is stuck for step in staff)


def test_between_two_potions_nobody_goes_in(monkeypatch: pytest.MonkeyPatch) -> None:
    """With the bag too heavy to rest, the wizard went in with 4,144 of 5,018 HP after the first potion."""
    monkeypatch.setattr(arena.recovery, "fill_up", lambda *_: None)
    monkeypatch.setattr(arena.recovery, "sits_for_sp", lambda _: False)
    monkeypatch.setattr(arena.recovery, "why_not_rest", lambda _: ("", None))
    me = SimpleNamespace(hp=4_144, max_hp=5_018, sitting=False)
    s: Any = SimpleNamespace(now=1_000, me=me, waiting=lambda *_: None, config=SimpleNamespace(job_quests=JobQuests()))
    a = Arena()
    assert isinstance(arena._rest(s, a, ""), Hold)
    s.now += arena.DRINK_MS
    assert arena._rest(s, a, "") is None
    assert a.rested


async def test_no_money_is_earned_for_what_lies_in_the_storage(tmp_path: Path) -> None:
    """Seen live: a professor with 16 yellow stones in there logged in again, and hunted for the 150,000 Zeny that 15 of
    them cost. For the last reagent the staff in the mine will do, which takes just those."""

    def poor(world: CourseWorld) -> None:
        world.quests = [Quest(12098, "SEED")]
        world.enter("prontera", (156, 187), expected=False)
        world._take(993, world.has(993))
        world._take(991, world.has(991))
        world.bag += [new_item(60, 6277, 1), new_item(61, 6278, 1)]
        world.stored.append(new_item(40, 993, 16))
        world.me = replace(world.me, zeny=5_000)

    run = Run(tmp_path, "sorcerer", 0, poor)
    await run.until(lambda: run.world.has(993) >= 15)
    assert not any("先打怪賺錢" in reason for reason in run.reasons), run.reasons
    await run.until(lambda: run.world.me.map == "mjo_dun03")


@pytest.mark.parametrize(("ice", "waits"), [(3, True), (0, False)])
def test_nobody_walks_into_his_own_ice(monkeypatch: pytest.MonkeyPatch, ice: int, waits: bool) -> None:
    """Refused behind the ice, the way to the Hollow Stone was given up for good."""
    room = next(step for step in read(PRESETS)["咒術士"].steps if step.kind == "course").trial["rooms"][0]
    walk = Intent(ActionKind.MOVE_TO, {}, Priority.COMBAT, "", "", None)
    monkeypatch.setattr(course, "keep_in_mind", lambda *_: None)
    monkeypatch.setattr(course.recovery, "fill_up", lambda *_: None)
    monkeypatch.setattr(course, "_saves_sp", lambda *_: False)
    monkeypatch.setattr(course, "_from_afar", lambda *_: None)
    monkeypatch.setattr(course, "_wishes", lambda *_: [])
    monkeypatch.setattr(course, "_leaves", lambda *_: False)
    monkeypatch.setattr(course, "replace", lambda out, **_: out)
    monkeypatch.setattr(course.combat, "ammo", lambda _: None)
    monkeypatch.setattr(course.combat, "fight", lambda *_: walk)
    stone = SimpleNamespace(
        unit=SimpleNamespace(key="a", hp=9, cell=(31, 29), class_id=2035, statuses=(), attacking_us=False),
        distance=12,
    )
    s: Any = SimpleNamespace(
        me=SimpleNamespace(hp=9, max_hp=9, attack_target=None, cell=(27, 24), casting=False),
        monsters=[stone],
        on_us=set(),
        waiting=lambda *_: None,
        memory=SimpleNamespace(approach="four seconds on this cell"),
        learned=lambda _: None,
        sheltered=False,
        frame=SimpleNamespace(
            bag=(),
            skills=[],
            hazards=[SimpleNamespace(cell=(x, y), skill_id=87) for x, y in room["nook"]["cells"][:ice]],
        ),
    )
    out = course.fight(s, Course(), room, {"clear": "all"}, "")
    assert isinstance(out, Hold) if waits else out is walk
    # Or she would be said to have no way, a few seconds later.
    assert (s.memory.approach is None) is waits
    # With one beside us none of the long spells would come to an end.
    stone.unit.cell, stone.unit.attacking_us = (27, 25), True
    monkeypatch.setattr(course, "_freeze", lambda *_: "frozen first")
    assert course.fight(s, Course(), room, {"clear": "all"}, "") == "frozen first"
    drink = Intent(ActionKind.USE_ITEM, {}, Priority.RECOVERY, "", "", None)
    monkeypatch.setattr(course.recovery, "fill_up", lambda _, pct, __: drink if pct == course.NOOK_PCT else None)
    assert course.fight(s, Course(), room, {"clear": "all"}, "") is drink


@pytest.mark.parametrize(("ring", "first"), [(0, 87), (1, 87), (2, 87), (3, 83)])
def test_a_ring_further_out_keeps_the_nagas_from_striking(
    monkeypatch: pytest.MonkeyPatch, ring: int, first: int
) -> None:
    """They strike three cells far, and one blow in five of theirs dispels the ice."""
    test_behind_the_ice(monkeypatch, 3, 0, (), None, 98_000, first, at=(22, 21), ring=ring, many=4, met=16)


@pytest.mark.parametrize(("at", "many", "met"), [((22, 21), 4, 7), ((22, 21), 3, 16), ((29, 25), 4, 16)])
def test_no_ring_when_it_would_only_cost_time(
    monkeypatch: pytest.MonkeyPatch, at: tuple[int, int], many: int, met: int
) -> None:
    """The first wave is too fast for it, and the last ones stood still beyond our spells until the time was up."""
    first = 83 if at == (29, 25) else 18
    test_behind_the_ice(monkeypatch, 3, 0, (), None, 98_000, first, at=at, many=many, met=met)


@pytest.mark.parametrize(
    ("shelter", "frozen", "ice_ms", "first"),
    [
        # Two of them strike every 0.9 seconds: level 7 takes too long for that, level 10 does not.
        ("a slow wall", (), 98_000, 400),
        ("a slow wall", (FROZEN,), 98_000, 12),
        ("a quick wall", (), 98_000, 12),
        # Not cast yet, so nobody knows how long it takes.
        ("a wall of 7", (), 98_000, 400),
        ("a wall of 10", (), 98_000, 12),
        ("no stones", (FROZEN,), 98_000, 400),
        # Within it nothing is waited for, also when the ice is about to melt.
        ("inside", (), 56_000, 400),
        ("no stones", (), 56_000, 88),
    ],
)
def test_who_has_a_quick_spell_casts_that_and_nothing_else(
    monkeypatch: pytest.MonkeyPatch, shelter: str, frozen: tuple[int, ...], ice_ms: int, first: int
) -> None:
    """Seen live: a high wizard without Fire Wall used ten rubies up in 48 seconds, and each spell was broken off. With
    a Safety Wall under the feet first, 61 of 76 of those were broken off, and the trial was won once and lost once."""
    test_behind_the_ice(monkeypatch, 3, 0, frozen, None, ice_ms, first, many=2, shelter=shelter)


def test_frozen_she_does_not_even_try(monkeypatch: pytest.MonkeyPatch) -> None:
    """The first wall was refused, and it took two seconds until she tried again: dead in the first wave."""
    test_behind_the_ice(monkeypatch, 0, 0, (), None, None, None, mine=(FROZEN,))


def test_the_ice_waits_for_the_last_step(monkeypatch: pytest.MonkeyPatch) -> None:
    """Cast on the last step into the corner the wall stood lengthwise, and all eight came in on both sides of it."""
    test_behind_the_ice(monkeypatch, 0, 0, (), None, None, None, rest_ms=98_900)


def test_stopped_short_of_the_corner_she_freezes_them(monkeypatch: pytest.MonkeyPatch) -> None:
    """Their blows held her on (21, 18), one cell away, and three times she only set out again."""
    test_behind_the_ice(monkeypatch, 0, 0, (), None, None, 88, me=(21, 18))


@pytest.mark.parametrize(("stocked", "room"), [(False, 3_000), (True, 5_000)])
def test_before_a_trial_the_bag_takes_more_potions(monkeypatch: pytest.MonkeyPatch, stocked: bool, room: int) -> None:
    """With 499,000 Zeny she bought 7: only what a hunt leaves room for."""
    seen: list[int] = []
    monkeypatch.setattr(goods, "weight_limit", lambda _: 13_000)
    monkeypatch.setattr(goods, "written", lambda _: [])
    monkeypatch.setattr(goods, "most_pct", lambda _: 100)
    monkeypatch.setattr(goods, "budget", lambda _: 9)
    monkeypatch.setattr(goods, "_room_for_clothes", lambda _: 0)
    monkeypatch.setattr(goods, "_for_ammo", lambda _: 0)
    monkeypatch.setattr(goods.potions, "last_a_while", lambda *_: True)
    monkeypatch.setattr(goods.potions, "pick", lambda _, room, zeny: seen.append(room) or {})
    monkeypatch.setattr(goods.progress, "due", lambda _: SimpleNamespace(stock_up=stocked))
    town = TownService(return_weight_pct=60 + TownService().least_loot_pct, resume_weight_pct=60)
    s: Any = SimpleNamespace(
        me=SimpleNamespace(weight=10_000, max_weight=25_000),
        config=SimpleNamespace(town_service=town),
        memory=Memory(),
        frame=SimpleNamespace(now_ms=0),
        quest=None,
        known={},
    )
    goods.reckon(s)
    assert seen == [room]


def _chamber() -> Any:
    return next(step for step in read(PRESETS)["咒術士"].steps if step.kind == "course").trial["rooms"][0]


def _foe(key: str, class_id: int, cell: tuple[int, int], hp: int = 100, seen: bool | None = True) -> Any:
    unit = SimpleNamespace(key=key, class_id=class_id, cell=cell, hp=hp, max_hp=100, in_sight_line=seen)
    return SimpleNamespace(unit=unit, label=key)


def _with_rubies(count: int = 5, ice: int = 0, **me: Any) -> Any:
    bag = [BagItem(number, number, count, "f", "", "material") for number in (12384, 12385, 12386)]
    return SimpleNamespace(
        now=50_000,
        me=SimpleNamespace(cell=(21, 17), casting=False, **me),
        frame=SimpleNamespace(bag=bag, hazards=[SimpleNamespace(cell=(24, 21), skill_id=ice)]),
        waiting=lambda *_: None,
        use=lambda item, *_, **aim: item.args(1) | aim,
    )


@pytest.mark.parametrize(
    ("foes", "item", "aim"),
    [
        # Three together, and the wall out of its reach.
        (((2047, (21, 21)), (2048, (24, 21)), (2049, (27, 21))), 12384, {"x": 22, "y": 24}),
        (((2047, (21, 21)), (2049, (23, 21))), 12385, {"target": "0"}),
        (((2050, (21, 21)),), 12386, {"target": "0"}),
        # Only one of a kind that costs a rare ruby, or too far off.
        (((2047, (21, 21)),), None, {}),
        (((2050, (21, 28)),), None, {}),
        # The stone is alone, and it gets what is left.
        (((2035, (21, 21)),), 12385, {"target": "0"}),
    ],
)
def test_a_ruby_goes_where_it_is_worth_most(foes: Any, item: int | None, aim: dict[str, Any]) -> None:
    prey = [_foe(str(i), class_id, cell) for i, (class_id, cell) in enumerate(foes)]
    out: Any = gems.cast(_with_rubies(), Course(), _chamber(), prey, "")
    if item is None:
        assert out is None
    else:
        assert out["item_id"] == item and {key: out[key] for key in ("target", "x", "y") if key in out} == aim


def test_a_ruby_does_not_break_our_own_ice_wall() -> None:
    """The wall was gone after seven seconds, and with it all forty potions."""
    s = _with_rubies(ice=87)
    s.frame.bag = s.frame.bag[1:]
    s.frame.hazards = [SimpleNamespace(cell=(x, 18), skill_id=87) for x in (20, 21, 22)]
    golems = [_foe("0", 2049, (22, 19)), _foe("1", 2049, (22, 19))]
    assert gems.cast(s, Course(), _chamber(), golems, "") is None
    # Aimed at the one that the fire has thrown back it reaches the others as well.
    out: Any = gems.cast(s, Course(), _chamber(), [*golems, _foe("2", 2047, (24, 22))], "")
    assert out["target"] == "2"


def test_no_ruby_goes_into_a_pillar() -> None:
    """Three of them were gone, and nothing was cast. What is not known yet is no reason to wait."""
    stone = [_foe("0", 2035, (21, 21), seen=False)]
    assert gems.cast(_with_rubies(), Course(), _chamber(), stone, "") is None
    assert gems.cast(_with_rubies(), Course(), _chamber(), [_foe("0", 2035, (21, 21), seen=None)], "") is not None


@pytest.mark.parametrize(
    ("preferred", "seen", "at", "walks"),
    [
        (7, False, (29, 27), True),
        (7, True, (29, 27), False),
        (7, None, (29, 27), False),
        (7, False, (23, 28), False),
        # Who strikes with the hand goes up to it all the same, and what hits all around needs no line.
        (1, False, (29, 27), False),
    ],
)
def test_no_spell_at_a_stone_behind_a_pillar(
    monkeypatch: pytest.MonkeyPatch, preferred: int, seen: bool | None, at: tuple[int, int], walks: bool
) -> None:
    """The server drops it without a word: the last stone of the trial was cast at for nine minutes."""
    monkeypatch.setattr(combat, "step_back", lambda *_: None)
    monkeypatch.setattr(combat, "attack_rules", lambda *_: "a spell")
    monkeypatch.setattr(combat, "round_the_wall", lambda *_: "on foot")
    s: Any = SimpleNamespace(
        me=SimpleNamespace(cell=(22, 28)),
        config=SimpleNamespace(combat=SimpleNamespace(preferred_distance=preferred)),
        hand_to_hand=False,
        on_its_cell=False,
        target=_foe("0", 2035, at, seen=seen),
    )
    assert combat.fight(s) == ("on foot" if walks else "a spell")


def test_nothing_is_cast_on_the_cells_of_an_ice_wall() -> None:
    """Refused by the server each time: whoever pushes at the wall stands in it."""
    prey = [_foe(str(i), 2047, (22 + 2 * i, 21)) for i in range(3)]
    s = _with_rubies(ice=87)
    s.monsters = [SimpleNamespace(unit=foe.unit, leave_alone=None, label="") for foe in prey]
    s.stand_off, s.config = 9, SimpleNamespace(combat=SimpleNamespace(max_distance=9))
    skill: Any = SimpleNamespace(skill_id=83, splash_cells=3, range_cells=9, cast_ms=None)
    assert combat._best_cell(s, skill, prey[1])[0] in ((22, 21), (26, 21))


def test_some_rubies_are_left_for_the_second_wave_and_the_stone() -> None:
    first = [_foe(str(i), 2047, (21, 21)) for i in range(8)]
    c, s = Course(), _with_rubies(3)
    # Three of the first kind are for later, and so are three of the second.
    assert gems.cast(s, c, _chamber(), first, "") is None
    second = [_foe(f"b{i}", 2047, (21, 21)) for i in range(8)]
    out: Any = gems.cast(s, c, _chamber(), second, "")
    assert out["item_id"] == 12384


def test_the_ruby_is_left_alone_until_its_spell_begins_and_given_up_after_three() -> None:
    """A client that does not know what ``target`` is refuses it each time: then she fights as she did before."""
    prey, c, s = [_foe("a", 2050, (21, 21))], Course(), _with_rubies()
    for _ in range(gems.MAX_TRIES):
        assert not isinstance(gems.cast(s, c, _chamber(), prey, ""), Hold)
        s.now += 100
        gems.watch(s, c)
        assert isinstance(gems.cast(s, c, _chamber(), prey, ""), Hold)
        s.now += 10_000
    assert gems.cast(s, c, _chamber(), prey, "") is None
    # One that does begin counts for nothing.
    c, s.me.casting = Course(), True
    c.gem_ms, c.gem_tries = s.now, 2
    # A spell of our own, long after it.
    s.now += gems.BEGIN_MS
    gems.watch(s, c)
    assert c.gem_tries == 2
    s.now -= 1
    gems.watch(s, c)
    assert c.gem_tries == 0


def test_when_the_stone_is_broken_she_waits_to_be_taken_out() -> None:
    """She flew home and came back, a minute and a half for nothing: the script sends her to the assistant."""
    steps = read(PRESETS)["咒術士"].steps
    first = next(step for step in steps if 11111 in step.when.quests and step.when.map in ("", "job3_war02"))
    # With few potions left she flew home half a second after it broke, and nobody needs any after the trial.
    assert first.do == "wait" and first.passed
    assert all(
        step.passed and not step.light for step in steps if step.when.areas and step.when.quests in ((11111,), (11112,))
    )
    s: Any = SimpleNamespace(now=1_000, profile=SimpleNamespace(name="x"))
    q: Any = SimpleNamespace(label="", course=Course())
    assert isinstance(run._wait(s, q, first, "n"), Hold)
    s.now += run.TAKEN_ON_MS - 1
    assert isinstance(run._wait(s, q, first, "n"), Hold)


@pytest.mark.parametrize("passed", [True, False])
def test_after_the_trial_nobody_goes_home_for_potions(monkeypatch: pytest.MonkeyPatch, passed: bool) -> None:
    """Half a second after the stone broke she used a butterfly wing: 40 of 59 syrups were drunk."""
    home = Hold("home")
    monkeypatch.setattr(run.potions, "short", lambda *_, **__: "only for so many HP")
    monkeypatch.setattr(run.goods, "budget", lambda _: 9)
    monkeypatch.setattr(run.departure, "can_request", lambda *_: True)
    monkeypatch.setattr(run.departure, "start", lambda *_: home)
    monkeypatch.setattr(run, "_ours", lambda _: False)
    quest = read(PRESETS)["咒術士"]
    step = next(step for step in quest.steps if step.passed)
    q: Any = SimpleNamespace(stocked=False, tidied=True, restocked=None, index=None)
    s: Any = SimpleNamespace(safe=True, memory=SimpleNamespace(mend=None, falls=[]), me=SimpleNamespace(map="prontera"))
    assert run._restock(s, q, quest, replace(step, passed=passed), "n") is (None if passed else home)
