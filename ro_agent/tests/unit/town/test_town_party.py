"""The party that forms by itself, with an agent for each character (behavior.company)."""

from __future__ import annotations

from dataclasses import replace

import pytest
from party_fakes import ACOLYTE, ARCHER, NOVICE, PARTY, SWORDMAN, Band

from ro_agent.behavior import company
from ro_agent.behavior.company import in_range
from ro_agent.behavior.situation import Situation
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Frame, Mode
from ro_agent.rules import gates
from ro_agent.sources.mock_town import FIELD, INDOORS, JELLOPY, SPARE, TOWN, Npc, Page, Script, TownWorld, new_item
from ro_agent.sources.mock_world import Monster


def three() -> Band:
    return Band(劍客=SWORDMAN, 小華=ARCHER, 小美=ACOLYTE)


async def test_three_form_a_party_meet_in_town_and_hunt_together() -> None:
    band = await three().begin()
    await band.until(lambda: len(band.server.members) == 3)
    assert band.server.name == "小隊" and band.server.members[0] == "劍客"
    await band.until(lambda: band.server.even)
    await band.until(lambda: band.maps() == {TOWN})
    await band.until(lambda: band.company("劍客").away and band.maps() == {FIELD})
    assert [band.plan_of(name) for name in band.towns] == ["隊長・帶隊1", "隊員・單人1", "補師・單人1"]
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"})
    before = band.did("劍客", ActionKind.ATTACK)
    await band.until(lambda: band.did("劍客", ActionKind.ATTACK) > before + 2)


async def hunting(band: Band) -> Band:
    """In the field together."""
    await band.begin()
    names = set(band.towns) - {"劍客"}
    await band.until(lambda: band.company("劍客").beside == names, 9_000)
    return band


def drag_home(band: Band) -> None:
    """Long enough since they set out."""
    band.company("劍客").away_ms -= 200_000


async def test_who_is_no_first_job_yet_says_no_and_trains_alone() -> None:
    band = await Band(劍客=SWORDMAN, 小華=ARCHER, 小美=NOVICE).begin()
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 9_000)
    assert band.server.members == ["劍客", "小華"] and band.did("小美", ActionKind.PARTY_ANSWER)
    assert band.plan_of("小美") == "單人1"
    world = band["小美"].world
    world.me = replace(world.me, job_id=ACOLYTE)
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"}, 9_000)
    await band.until(lambda: band.plan_of("小美") == "補師・單人1", 9_000)


async def test_a_base_level_to_begin_at() -> None:
    band = Band({**PARTY, "start": 40}, 劍客=SWORDMAN)
    band.add("小華", ARCHER, level=39)
    band["劍客"].source.world.me = replace(band["劍客"].world.me, base_level=41)
    await band.begin()
    await band.until(lambda: band.did("小華", ActionKind.PARTY_ANSWER) > 0)
    assert band.server.members == ["劍客"]
    band["小華"].world.me = replace(band["小華"].world.me, base_level=40)
    await band.until(lambda: band.server.members == ["劍客", "小華"])


async def test_another_party_is_turned_down() -> None:
    band = Band(小華=ARCHER)
    band.server.asked["小華"] = "別人的隊"
    await band.begin()
    await band.until(lambda: "小華" in band.server.answers)
    assert band.server.answers["小華"] is False


async def test_a_name_that_is_taken_is_no_reason_to_stand_about() -> None:
    band = Band(劍客=SWORDMAN)
    band.server.taken.add("小隊")
    await band.begin()
    await band.until(lambda: band.did("劍客", ActionKind.ATTACK) > 0 and band.did("劍客", ActionKind.PARTY_CREATE) > 1)


async def test_one_with_a_heavy_bag_takes_all_of_them_home() -> None:
    band = await hunting(three())
    drag_home(band)
    world = band["小華"].world
    world.me = replace(world.me, weight=16_000)
    await band.until(lambda: band.maps() == {TOWN})
    assert not band.company("劍客").away
    world.me = replace(world.me, weight=3_000)
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"} and band.maps() == {FIELD}, 9_000)


async def test_the_leader_goes_home_and_the_others_come_too() -> None:
    band = await hunting(three())
    world = band["劍客"].world
    world.me = replace(world.me, weight=16_000)
    await band.until(lambda: band.maps() == {TOWN})
    world.me = replace(world.me, weight=3_000)
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"} and band.maps() == {FIELD}, 9_000)


async def test_a_death_brings_them_home_and_the_next_map_is_easier() -> None:
    band = Band(劍客=SWORDMAN)
    for name, job in (("小華", ARCHER), ("小美", ACOLYTE)):
        band.add(name, job, level=55)
    band["劍客"].world.me = replace(band["劍客"].world.me, base_level=60)
    await hunting(band)
    assert band.plan_of("劍客") == "隊長・帶隊2" and band.maps() == {SPARE}
    drag_home(band)
    band["劍客"].world.hurt_to(0)
    await band.until(lambda: band.maps() == {TOWN})
    await band.until(lambda: band.company("劍客").away and band.maps() == {FIELD}, 9_000)
    assert band.plan_of("劍客") == "隊長・帶隊1"


async def test_a_leader_at_the_last_level_tries_the_harder_map_again_after_its_time() -> None:
    band = Band(劍客=SWORDMAN)
    band.add("小華", ARCHER, level=55)
    band["劍客"].world.me = replace(band["劍客"].world.me, base_level=60, base_exp_next=99_999_999)
    await hunting(band)
    band["劍客"].world.hurt_to(0)
    await band.until(lambda: band.company("劍客").beside == {"小華"} and band.maps() == {FIELD}, 9_000)
    assert band.plan_of("劍客") == "隊長・帶隊1"
    for town in band.towns.values():
        town.world.now_ms += 240 * 60_000
    memory = band["劍客"].controller._planner._memory  # type: ignore[attr-defined]
    await band.until(lambda: memory.town.trip is not None)
    assert "可以換到" in memory.town.trip.reason
    await band.until(lambda: band.plan_of("劍客") == "隊長・帶隊2", 9_000)


async def test_the_weakest_decides_on_the_map() -> None:
    band = Band(劍客=SWORDMAN)
    band.add("小華", ARCHER, level=45)
    band["劍客"].world.me = replace(band["劍客"].world.me, base_level=60)
    await hunting(band)
    assert band.plan_of("劍客") == "隊長・帶隊1"


async def test_who_does_not_come_is_not_waited_for_for_ever() -> None:
    band = await hunting(Band({**PARTY, "wait_min": 1}, 劍客=SWORDMAN, 小華=ARCHER, 小美=ACOLYTE))
    # The player of this one plays by hand, somewhere else.
    idle = band.towns.pop("小美")
    idle.world.enter(SPARE, (200, 200), expected=True)
    band["劍客"].world.me = replace(band["劍客"].world.me, weight=16_000)
    await band.until(lambda: band.maps() == {TOWN})
    band["劍客"].world.me = replace(band["劍客"].world.me, weight=3_000)
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 9_000)
    assert band.company("劍客").missed == {"小美"}
    # The next time nobody waits for them.
    band["劍客"].world.me = replace(band["劍客"].world.me, weight=16_000)
    await band.until(lambda: band.maps() == {TOWN})
    band["劍客"].world.me = replace(band["劍客"].world.me, weight=3_000)
    await band.until(lambda: bool(band.company("劍客").waiting_ms))
    await band.until(lambda: band.company("劍客").away, 300)


async def test_nobody_comes_and_the_leader_trains_alone_for_a_while() -> None:
    band = Band({**PARTY, "wait_min": 1}, 劍客=SWORDMAN, 小華=ARCHER)
    await band.begin()
    await band.until(lambda: len(band.server.members) == 2)
    idle = band.towns.pop("小華")
    idle.world.enter(SPARE, (200, 200), expected=True)
    await band.until(lambda: band.company("劍客").alone_until_ms > 0, 2_000)
    await band.until(lambda: band.plan_of("劍客") == "單人1" and band.map("劍客") == FIELD)
    # Met by chance: together again.
    idle.world.enter(FIELD, (160, 180), expected=True)
    await band.until(lambda: band.company("劍客").part == "lead")


async def test_without_the_leader_each_one_trains_alone_until_they_are_back() -> None:
    band = await hunting(three())
    band.server.offline.add("劍客")
    await band.until(lambda: {band.plan_of("小華"), band.plan_of("小美")} == {"單人1"}, 1_500)
    band.server.offline.clear()
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"}, 9_000)
    # They may meet by chance on the same map before each has been to town for the settings.
    await band.until(lambda: band.plan_of("小美") == "補師・單人1", 9_000)


async def test_who_left_is_asked_again() -> None:
    band = await hunting(three())
    band.server.leave("小華")
    await band.until(lambda: "小華" in band.server.members, 1_500)


async def test_the_leader_waits_for_who_is_far_behind_but_not_for_ever() -> None:
    band = await hunting(three())
    behind, lead = band["小美"], band["劍客"]
    del band.towns["小美"]
    for world in (lead.world, band["小華"].world):
        world.monsters.clear()
        world.respawn = False
    behind.world.me = replace(behind.world.me, cell=(100, 185))
    await band.until(lambda: "小美落後太遠" in lead.last.reason, 100)
    await band.until(lambda: "小美" in band.company("劍客").excused, 600)
    assert lead.last.reason and "等隊友" not in lead.last.reason


@pytest.mark.parametrize("mishap", range(4))
async def test_hours_of_mishaps_and_nobody_is_stuck(mishap: int) -> None:
    """The same mishap to each of the three, one after the other."""
    band = await hunting(three())
    for turn in range(mishap, 12, 4):
        name = ("小華", "劍客", "小美")[turn % 3]
        world = band[name].world
        match turn % 4:
            case 0:
                world.hurt_to(0)
            case 1:
                world.me = replace(world.me, weight=16_000)
            case 2:
                world.enter(SPARE, (200, 200), expected=True)
            case 3:
                band.server.leave("小華")
        await band.run(120)
        world.me = replace(world.me, weight=3_000)
        for each in band.towns.values():
            each.world.me = replace(each.world.me, zeny=50_000, weight=3_000)
        await band.until(
            lambda: len(set(band.maps())) == 1 and band.maps() != {TOWN} and band.company("劍客").away, 9_000
        )


async def test_nobody_runs_after_the_leader_to_the_shop() -> None:
    """The acolyte left the meeting place, turned round, was told that it had arrived there once, and stood in the
    street while the leader waited five minutes at the right place."""
    band = await hunting(Band(劍客=SWORDMAN, 小華=ARCHER))
    band["劍客"].world.me = replace(band["劍客"].world.me, weight=16_000)
    band["劍客"].world.bag.append(new_item(90, JELLOPY, 200))
    await band.until(lambda: band.maps() == {TOWN})
    await band.until(lambda: band.map("劍客") == INDOORS)
    been: set[str | None] = set()

    def out_again() -> bool:
        been.add(band.map("小華") if band["小華"].last.reason.startswith("跟") else TOWN)
        return band.company("劍客").away

    before = len(band["小華"].sent(ActionKind.NAVIGATE))
    await band.until(out_again, 1_500)
    follows = [
        i for i in band["小華"].sent(ActionKind.NAVIGATE)[before:] if i.args["map"] == INDOORS and "跟" in i.reason
    ]
    assert not follows and INDOORS not in been


async def test_what_is_picked_up_goes_round() -> None:
    band = three()
    band.server.items = "each"
    await band.begin()
    await band.until(lambda: band.server.even and band.server.items == "even")


async def test_who_is_too_many_levels_off_leaves_and_comes_back_later() -> None:
    band = Band(劍客=SWORDMAN, 小華=ARCHER)
    band.add("小美", ACOLYTE, level=50)
    band.server.items = "each"
    await band.begin()
    await band.until(lambda: band.did("小美", ActionKind.PARTY_LEAVE) > 0)
    await band.until(lambda: band.server.members == ["劍客", "小華"])
    await band.until(lambda: band.company("劍客").beside == {"小華"} and band.server.even, 9_000)
    assert band.plan_of("小美") == "單人1"
    # She says no as long as she is too far ahead.
    await band.run(150)
    assert "小美" not in band.server.members and band.did("小美", ActionKind.PARTY_LEAVE) == 1
    band["小美"].world.me = replace(band["小美"].world.me, base_level=44)
    await band.until(lambda: "小美" in band.server.members and band.server.even, 9_000)
    await band.until(lambda: band.company("劍客").beside == {"小華", "小美"}, 9_000)


async def test_where_nobody_can_leave_each_trains_alone_until_the_levels_fit() -> None:
    band = Band(劍客=SWORDMAN)
    band.add("小華", ARCHER, level=50)
    await band.begin()
    await band.until(lambda: band.company("劍客").apart and band.company("小華").apart)
    await band.until(lambda: {band.plan_of("劍客"), band.plan_of("小華")} == {"單人1"})
    band["劍客"].world.me = replace(band["劍客"].world.me, base_level=40)
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 9_000)


def test_the_most_who_can_share_with_the_leader() -> None:
    levels = {"劍客": 50, "小華": 62, "小美": 66, "小明": 36}
    assert in_range(levels, "劍客") == {"劍客", "小華"}
    assert in_range(levels | {"小強": 40}, "劍客") == {"劍客", "小明", "小強"}


async def test_all_of_them_go_home_for_a_better_map() -> None:
    band = Band(劍客=SWORDMAN)
    band.add("小華", ARCHER, level=45)
    await hunting(band)
    assert band.plan_of("劍客") == "隊長・帶隊1"
    drag_home(band)
    for name in band.towns:
        band[name].world.me = replace(band[name].world.me, base_level=52)
    await band.until(lambda: band.maps() == {TOWN})
    await band.until(lambda: band.company("劍客").beside == {"小華"} and band.maps() == {SPARE}, 9_000)
    assert band.plan_of("劍客") == "隊長・帶隊2"


async def test_everybody_goes_through_the_gate_for_themselves(monkeypatch: pytest.MonkeyPatch) -> None:
    door, friend = (150, 100), (170, 100)
    monkeypatch.setitem(gates.GATES, SPARE, gates.Gate(TOWN, door, (200, 200), 1, first=((TOWN, friend),)))
    told: set[int] = set()

    def before(world: TownWorld) -> Script:
        yield Page("next", "It was three months ago")
        told.add(id(world))
        yield Page("close", "...")

    def guard(world: TownWorld) -> Script:
        yield Page("next", "...")
        if id(world) in told:
            world.enter(SPARE, (200, 200), expected=False)

    band = Band()
    for name, job in {"劍客": SWORDMAN, "小華": ARCHER}.items():
        band.add(name, job, level=60).world.npcs.extend(
            [Npc(91, "Jerrymon", TOWN, door, guard), Npc(92, "Gein", TOWN, friend, before)]
        )
    await band.begin()
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 12_000)
    assert band.maps() == {SPARE} and len(told) == 2


def test_on_the_way_in_is_not_astray() -> None:
    assert gates.maps_before("iz_d05_i") == {"iz_d04_i", "izlude", "prt_elib"}
    assert not gates.maps_before("orcsdun01")


async def test_the_leader_goes_to_meet_who_comes_back_alone() -> None:
    band = await hunting(Band(劍客=SWORDMAN, 小華=ARCHER))
    # Fell and came back, a long way off from the others.
    leader, world = band["劍客"].world, band["小華"].world
    start = leader.me.cell
    assert start is not None
    world.enter(FIELD, (start[0] + 90, start[1]), expected=False)
    us = band.company("小華")
    us.joined, us.landed_ms = False, None
    band.company("劍客").beside.clear()
    await band.until(lambda: "來接" in band["小華"].last.reason, 50)
    here = world.me.cell
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 900)
    assert here is not None and world.me.cell is not None and us.joined
    assert abs(world.me.cell[0] - here[0]) <= 25, "they waited"


async def test_who_trains_already_comes_to_a_leader_who_logs_in_later() -> None:
    band = await Band(劍客=SWORDMAN, 小華=ARCHER).begin()
    band.server.offline.add("劍客")
    await band.until(lambda: band.map("小華") == FIELD)
    band.server.offline.discard("劍客")
    await band.until(lambda: band.company("小華").part is not None, 9_000)
    await band.until(lambda: band.company("劍客").beside == {"小華"}, 9_000)


async def test_where_nothing_dies_they_do_not_stay(monkeypatch: pytest.MonkeyPatch) -> None:
    band = Band(劍客=SWORDMAN)
    band.add("小華", ARCHER, level=55)
    band["劍客"].world.me = replace(band["劍客"].world.me, base_level=60)
    await hunting(band)
    assert band.plan_of("劍客") == "隊長・帶隊2"
    monkeypatch.setattr(company, "_wins_nothing", lambda s, us: band.plan_of("劍客") == "隊長・帶隊2")
    await band.until(lambda: band.maps() == {TOWN})
    await band.until(lambda: band.company("劍客").away and band.maps() == {FIELD}, 9_000)
    assert band.plan_of("劍客") == "隊長・帶隊1"


async def in_a_mob(hp: int, **rule: int) -> Band:
    """The two of them on a ground worth a party, among thirty that bite. The leader has all the experience there is."""
    band = Band({**PARTY, **rule}, 劍客=SWORDMAN)
    band.add("小華", ARCHER, level=55)
    leader = band["劍客"].world
    leader.me = replace(leader.me, base_level=60)
    await hunting(band)
    shown, base, job = leader.frame, 99_999_999, 999_999_999

    def full(index: int) -> Frame:
        seen = shown(index)
        own = replace(seen.self, base_exp=base, base_exp_next=base, job_exp=job, job_exp_next=job)
        return replace(seen, self=own)

    leader.frame = full  # type: ignore[method-assign]
    mob(band, 30, hp)
    return band


def mob(band: Band, count: int, hp: int) -> None:
    leader = band["劍客"].world
    x, y = leader.me.cell or (0, 0)
    for n in range(count):
        leader.add(Monster(300 + n, 1002, "波利", (x - 7 + n % 15, y - 5 + n // 3), hp=hp))


async def bitten(band: Band) -> None:
    """A step of all of them in which everything bites, and none of them falls."""
    for town in band.towns.values():
        town.world.me = replace(town.world.me, hp=1_000)
        for monster in town.world.monsters:
            monster.bite, monster.angry = (1, 1), True
        assert await town.controller.step()


async def test_a_leader_whose_experience_is_full_sees_the_monsters_fall() -> None:
    """At the last level the server adds no more to 99,999,999: 109 had fallen, and six times nothing was won."""
    band = await in_a_mob(200, no_kill_sec=20)
    town = band["劍客"]
    memory, before = town.controller._planner._memory, town.controller.view().stats.kills  # type: ignore[attr-defined]
    for _ in range(900):
        await bitten(band)
        assert memory.town.trip is None, memory.town.trip.reason
    assert town.controller.view().stats.kills > before + 5


async def test_on_the_next_ground_the_clock_begins_anew() -> None:
    """It ran on through the trip to town: two seconds on the easier ground, and that was too hard as well."""
    band = await in_a_mob(10**9, no_kill_sec=20)
    town, came_ms, homes = band["劍客"], 0, []
    memory = town.controller._planner._memory  # type: ignore[attr-defined]
    for _ in range(6_000):
        await bitten(band)
        if len(homes) == 2:
            break
        trip = memory.town.trip
        if trip is not None and all(trip is not known for known in homes):
            homes.append(trip)
        if homes and not came_ms and town.world.me.map == FIELD:
            # They are at the leader from the first moment on.
            came_ms = town.world.now_ms
            mob(band, 5, 10**9)
    assert all("打不倒" in trip.reason for trip in homes), homes
    assert came_ms and town.world.now_ms - came_ms >= 20_000


async def test_nobody_goes_far_before_the_party_is_in_sight() -> None:
    """Seen live: the leader set out for a hunting quest at the other end of the world, ten seconds too early."""
    town = await Band(劍客=SWORDMAN, 小華=ARCHER)["劍客"].begin()
    memory, plan = town.controller._planner._memory, town.controller._profile  # type: ignore[attr-defined]
    frame = town.world.frame(1)

    def may(after_ms: int) -> bool:
        later = replace(frame, now_ms=memory.town.session_ms + after_ms)
        return company.may_form(Situation(PlanContext(later, plan, (), Mode.ACTIVE), memory, (), None, True))

    assert may(0) and may(company.FORMING_MS - 1) and not may(company.FORMING_MS), "not for ever"
    memory.company.apart = True
    assert not may(0), "nobody comes: too many levels off"
