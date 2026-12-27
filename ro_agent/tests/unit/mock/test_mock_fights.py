"""Whole situations on the made-up map, from the first frame to the end."""

from __future__ import annotations

import itertools
from collections.abc import Iterator
from typing import Any

import pytest
from test_mock import Game

from ro_agent.engine.types import ActionKind, Intent, Mode, RunState, TicketState
from ro_agent.rules.geometry import square_distance
from ro_agent.sources.mock_boss import Boss
from ro_agent.sources.mock_party import BLESSING, HEAL, REVIVE, Party
from ro_agent.sources.mock_world import DOUBLE_STRAFE, FLY_WING, WHITE_POTION


async def played(scenario: str, steps: int, **more: Any) -> Game:
    game = await Game(scenario, Mode.ACTIVE, **more).begin()
    await on(game, steps)
    return game


async def on(game: Game, steps: int) -> None:
    """Up to so many steps; a pause ends it, since a paused world stands still."""
    for _ in range(steps):
        await game.controller.step()
        if game.controller.view().run_state is RunState.PAUSED:
            return


def sent(game: Game, *kinds: ActionKind) -> list[Intent]:
    return [intent for _, intent, _ in game.tape.sent if intent.kind in kinds]


def casts(game: Game, skill_id: int) -> list[Intent]:
    return [i for i in sent(game, ActionKind.CAST_UNIT) if i.args["skill_id"] == skill_id]


def refused(game: Game) -> Iterator[str]:
    for _, intent, ticket in game.tape.sent:
        if ticket.state is TicketState.REJECTED:
            yield f"{intent.label}: {ticket.reason}"


def halt(game: Game) -> str | None:
    decision = game.controller.view().decision
    return decision.halt if decision else None


def party(game: Game) -> Party:
    return next(extra for extra in game.source.world.extras if isinstance(extra, Party))


async def test_surrounded_flies_with_the_skill_and_then_with_a_wing() -> None:
    game = await played("surrounded", 60)
    first = sent(game, ActionKind.TELEPORT, ActionKind.USE_ITEM)
    assert [i.kind for i in first] == [ActionKind.TELEPORT]
    # Expected: the run went through the new map epoch.
    assert game.controller.view().run_state is RunState.RUNNING
    assert game.tape.frames[-1].epochs.map == 2
    await on(game, 100)
    # 5 SP left, 10 needed.
    assert len(sent(game, ActionKind.TELEPORT)) == 1
    assert [i.args["item_id"] for i in sent(game, ActionKind.USE_ITEM)] == [FLY_WING]
    assert game.controller.view().run_state is RunState.RUNNING
    assert list(refused(game)) == []


async def test_death_and_the_way_back_to_the_save_point() -> None:
    game = await played("death", 300)
    view = game.controller.view()
    assert [i.kind for i in sent(game, ActionKind.RESPAWN)] == [ActionKind.RESPAWN]
    assert [i.args["map"] for i in sent(game, ActionKind.NAVIGATE)] == ["prt_fild08"]
    assert halt(game) is None and view.run_state is RunState.RUNNING
    assert view.stats.deaths == 1 and view.self is not None and view.self.map == "prt_fild08" and view.self.alive


async def test_friends_are_healed_blessed_protected_and_followed() -> None:
    game = await played("party", 250)
    healed = [i.args["target"] for i in casts(game, HEAL)]
    leader, healer = party(game).friends
    # The one nearest to death first.
    assert healed[0] == healer.key and leader.key in healed
    assert {i.args["target"] for i in casts(game, BLESSING)} == {leader.key, healer.key}
    assert len(casts(game, BLESSING)) == 2
    first_target = next(
        i
        for i in game.tape.sent
        if i[1].kind is ActionKind.CAST_UNIT and i[1].args["target"] not in {leader.key, healer.key}
    )[1]
    assert "瘋兔" in first_target.reason
    assert leader.hp > 0 and healer.hp > 0 and casts(game, REVIVE) == []
    # The leader walked off to the east at 12 s.
    me = game.source.world.me.cell
    assert me is not None and leader.cell == (185, 185) and square_distance(me, leader.cell) <= 6
    assert list(refused(game)) == []


async def test_a_fallen_friend_is_raised() -> None:
    game = await played("party", 40)
    leader, healer = party(game).friends
    game.source.world.monsters.clear()
    healer.hp = 0
    await on(game, 20)
    assert [i.args["target"] for i in casts(game, REVIVE)] == [healer.key]
    assert healer.hp > 0 and leader.hp > 0


async def test_after_the_leader_and_the_end_of_the_waiting() -> None:
    game = await played("leader-gone", 400)
    journeys = sent(game, ActionKind.NAVIGATE)
    assert [i.args["map"] for i in journeys] == ["prt_fild07"] and journeys[0].args["max_zeny"] == 0
    assert halt(game) == "leader_lost"
    view = game.controller.view()
    assert view.self is not None and view.self.map == "prt_fild07" and 17_000 <= game.source.clock.now_ms() <= 19_000


async def test_the_boss_casts_twice_and_hits_nobody() -> None:
    game = await played("boss", 200)
    steps = [i for i in sent(game, ActionKind.MOVE_TO) if "閃避暴風雪" in i.label]
    assert steps and "剩 4.0 秒" in steps[0].reason
    guards = casts(game, 73)
    assert len(guards) == 1
    hp = [frame.self.hp for frame in game.tape.frames]
    # Only the ground that burns after the second one costs a little.
    assert min(h for h in hp if h is not None) > 900
    small = [i for i in casts(game, DOUBLE_STRAFE) if "小巴風特" in i.reason]
    big = [i for i in casts(game, DOUBLE_STRAFE) if "小" not in i.reason]
    assert small and big
    # From its first bite at the healer until it is dead nothing else is shot at.
    order = [i in small for i in casts(game, DOUBLE_STRAFE)]
    first = order.index(True)
    assert all(order[first : first + len(small)])


async def test_the_ground_that_burns_is_left_and_not_walked_into() -> None:
    game = await played("boss", 200)
    boss = next(extra for extra in game.source.world.extras if isinstance(extra, Boss))
    assert boss.spells == []
    inside = [frame.now_ms for frame in game.tape.frames if frame.self.cell in {h.cell for h in frame.hazards or ()}]
    assert len(inside) <= 6


async def test_a_boss_that_slips_away_is_looked_for() -> None:
    game = await played("boss-vanishes", 400)
    looked = [i for i in sent(game, ActionKind.MOVE_TO) if "找王" in i.label]
    assert looked and (looked[0].args["x"], looked[0].args["y"]) == (167, 185)
    after = [i for i in casts(game, DOUBLE_STRAFE) if "巴風特" in i.reason]
    # Found again under its new key on the round.
    assert len({i.args["target"] for i in after}) == 2


async def test_the_healer_falls_twice_and_does_not_rise_the_second_time() -> None:
    game = await played("healer-down", 1_200)
    assert halt(game) == "healer_dead"
    back = [i for i in sent(game, ActionKind.MOVE_TO) if "集合點" in i.label]
    assert back and all("小補" in i.reason for i in back)
    fought = [frame.now_ms for frame in game.tape.frames if frame.self.sp is not None]
    assert fought[-1] >= 85_000
    shots = [t.created_ms for _, i, t in game.tape.sent if i.kind is ActionKind.CAST_UNIT]
    assert not [at for at in shots if 3_100 < at < 15_000] and [at for at in shots if 15_000 < at < 25_000]


async def test_a_skill_on_cooldown_or_out_of_sp_is_not_sent_in_vain() -> None:
    game = await played("skills", 200)
    times = [t.created_ms for _, i, t in game.tape.sent if i.kind is ActionKind.CAST_UNIT]
    assert len(times) == 3 and all(later - earlier >= 3_000 for earlier, later in itertools.pairwise(times))
    assert game.source.world.me.sp == 200
    # Not learned: never asked for.
    assert all(i.args["skill_id"] == DOUBLE_STRAFE for i in sent(game, ActionKind.CAST_UNIT))
    assert sent(game, ActionKind.ATTACK) and list(refused(game)) == []


async def test_upkeep_feeds_refills_and_spends() -> None:
    game = await played("upkeep", 150)
    world = game.source.world
    assert sent(game, ActionKind.PET_FEED) and sent(game, ActionKind.HOMUNCULUS_FEED)
    first = sent(game, ActionKind.CART_TAKE)
    assert [i.args["amount"] for i in first] == [18]
    assert next(b.amount for b in world.bag if b.item_id == WHITE_POTION) == 20
    assert all(b.item_id != 909 or b.amount < 300 for b in world.bag)
    stats = world.me.stats or {}
    # In the order written, until the points do not reach.
    assert stats["dex"][0] == 42 and stats["agi"][0] == 31 and world.me.status_points == 0
    assert next(k.level for k in world.skills if k.skill_id == DOUBLE_STRAFE) == 5 and world.me.skill_points == 0
    assert list(refused(game)) == []


@pytest.mark.parametrize("seed", range(4))
@pytest.mark.parametrize("scenario", ["surrounded", "party", "boss", "healer-down", "upkeep"])
async def test_other_dice_do_not_stop_a_run_early(scenario: str, seed: int) -> None:
    game = await played(scenario, 200, seed=seed)
    assert game.controller.view().run_state is RunState.RUNNING, halt(game)
