"""Several characters, each with an agent and a game of its own, that know each other through one server."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import replace
from typing import Any

from test_town_jobs import Shelf
from town_fakes import Town

from ro_agent.behavior.memory import Company
from ro_agent.config.plan_name import MARK
from ro_agent.config.profile import LoadedProfile
from ro_agent.config.route_layer import HEALER_FILE
from ro_agent.config.routes import FIGHT, HEAL, LEAD, PARTS, Stage, Training
from ro_agent.engine.types import ActionKind, RunState
from ro_agent.sources.mock_party import PartyServer
from ro_agent.sources.mock_town import ARROW, FIELD, SPARE, WHITE_POTION, WING, TownWorld, demo_profile, new_item

SWORDMAN, MAGE, ARCHER, ACOLYTE, MERCHANT, THIEF, NOVICE = 1, 2, 3, 4, 5, 6, 0
PARTY = {"name": "小隊", "leader": "劍客", "members": ["小華", "小美"], "place": [156, 40]}
ALONE = (Stage(1, 99, "單人1", "甲地"),)
LEADING = (Stage(1, 50, "帶隊1", "甲地"), Stage(50, 99, "帶隊2", "乙地"))
ENDLESS = {"safety": {"keep_going": True, "on_death": "respawn"}}


def settings(stage: str | None, party: dict[str, Any], **config: Any) -> LoadedProfile:
    """As the loader would make them, with a small world to train in."""
    ground = SPARE if stage is not None and stage.endswith("2") else FIELD
    way = [[300, 200], [320, 200]] if ground == SPARE else [[155, 190], [175, 180]]
    values: dict[str, Any] = {
        "mode": "active",
        "lock_map": {"map": ground, "waypoints": way},
        "party": party,
        **ENDLESS,
    }
    if stage is not None and stage.startswith((PARTS[HEAL], PARTS[FIGHT])):
        values["party_follow"] = {"enabled": True, "leader_name": party["leader"], "distance_range": [2, 7]}
        values["lock_map"] = {"max_hostiles": 4}
    town = {"save_map": "prontera", **config.pop("town_service", {})}
    profile = demo_profile(town_service=town, **{**values, **config})
    jobs = dict.fromkeys(range(30), "alone")
    plan = Training("甲", stage, jobs, {"alone": ALONE, "lead": LEADING}, dict.fromkeys(range(30), "lead"))
    return replace(profile, name="甲" + (MARK + stage if stage else ""), training=plan)


def shelf(party: dict[str, Any], **config: Any) -> Shelf:
    stages = [None, "單人1", *(PARTS[LEAD] + s.name for s in LEADING), PARTS[HEAL] + "單人1", PARTS[FIGHT] + "單人1"]
    return Shelf(**{p.name: p for p in (settings(stage, party, **config) for stage in stages)})


assert HEALER_FILE


class Band:
    """All of them, a tenth of a second at a time."""

    def __init__(self, party: dict[str, Any] | None = None, **jobs: int) -> None:
        self.server = PartyServer()
        self.party = party or PARTY
        self.towns: dict[str, Town] = {}
        for name, job in jobs.items():
            self.add(name, job)

    def add(self, name: str, job: int, *, level: int = 30, **config: Any) -> Town:
        profiles = shelf(self.party, **config)

        def build(world: TownWorld) -> None:
            world.bag = [
                new_item(2, 1705, 1, equipped=True, damaged=False, identified=True),
                new_item(3, ARROW, 900, equipped=True),
                new_item(4, WHITE_POTION, 18),
                new_item(5, WING, 10),
            ]
            world.stored = [new_item(2, WHITE_POTION, 200)]
            world.me = replace(world.me, name=name, job_id=job, base_level=level, weight=3_000, max_weight=20_000)
            world.save_point = ("prontera", (156, 60))
            world.extras.append(self.server.join(name, world))

        town = self.towns[name] = Town(build, profile=profiles.load("甲"), loader=profiles)
        return town

    async def begin(self) -> Band:
        for town in self.towns.values():
            await town.begin()
        return self

    async def until(self, done: Callable[[], bool], steps: int = 6_000) -> None:
        for _ in range(steps):
            for name, town in self.towns.items():
                if name in self.server.offline:
                    continue
                assert await town.controller.step()
                assert town.state is RunState.RUNNING, f"{name}: {town.why}"
            if done():
                return
        raise AssertionError(
            "；".join(f"{name}（{t.world.me.map}）：{t.last.reason}" for name, t in self.towns.items())
        )

    async def run(self, seconds: int) -> None:
        left = [seconds * 10]

        def over() -> bool:
            left[0] -= 1
            return left[0] <= 0

        await self.until(over, seconds * 10 + 1)

    def __getitem__(self, name: str) -> Town:
        return self.towns[name]

    def company(self, name: str) -> Company:
        found: Company = self[name].controller._planner._memory.company  # type: ignore[attr-defined]
        return found

    def map(self, name: str) -> str | None:
        return self[name].world.me.map

    def maps(self) -> set[str | None]:
        return {self.map(name) for name in self.towns}

    def plan_of(self, name: str) -> str:
        return (self[name].controller.view().profile_name or "").partition(MARK)[2]

    def did(self, name: str, kind: ActionKind) -> int:
        return len(self[name].sent(kind))
