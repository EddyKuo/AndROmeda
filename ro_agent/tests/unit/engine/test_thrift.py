"""What the SP go into when there are not enough for everything (behavior/thrift.py), with the shipped fights."""

from __future__ import annotations

import functools
import itertools
from pathlib import Path
from types import SimpleNamespace
from typing import Any

import pytest
from engine_fakes import BLUE, SILVER, Plans, item, me, monster, profile, skill, ticket
from fight_fakes import args, kind, reasons

from ro_agent.behavior import combat
from ro_agent.behavior.steal import THEFTS
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import SkillRule
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import ActionKind, Decision, GameEvent, SkillState, TicketState
from ro_agent.rules.names import id_of

PRESETS = Path(__file__).parents[3] / "presets"
JOBS = sorted(path.stem for path in (PRESETS / "jobs").glob("*.yaml"))
STRAFE, CRESCIVE = 46, 5334
WIND_HAWK, TURTLE = 4257, 3800
TURTLE_HP = 508_355
HERE = (160, 185)  # inside the area of the demo settings
ARROWS = (item(SILVER, 500),)
MOST_SP = 3_842
FEW_SP = 924  # 24 %: Double Strafe may be cast from 20 % on, Crescive Bolt from 25 % on


@functools.cache
def fight(job: str) -> LoadedProfile:
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo()).load(job)


def did(plans: Plans, skill_id: int, amount: int, now_ms: int, **seen: Any) -> None:
    """One cast of ours that went off, and what it did."""
    done = ticket(
        ActionKind.CAST_UNIT, TicketState.CONFIRMED, f"t-{now_ms}", now_ms - 50, skill_id=skill_id, target="10:1"
    )
    data = {"source": "self", "target": "10:1", "amount": amount, "miss": False, "skill_id": skill_id}
    hit = GameEvent(now_ms, "DamageObserved", now_ms, None, data)
    plans.see(now_ms=now_ms, tickets=(done,), events=(hit,), **seen)


def hawk(sp: int = FEW_SP, strafe: int = 3_300, bolt: int | None = 365_000, **more: Any) -> Decision:
    """A wind hawk before a turtle. What the two skills did before: ``strafe`` and ``bolt``, None: not cast yet."""
    foe = monster(cell=(164, 185), class_id=TURTLE, attacking_us=True, hp=more.pop("hp", 141_674), max_hp=TURTLE_HP)
    ready = more.pop("ready_at_ms", 0)
    own = me(
        cell=HERE,
        ammo_item_id=SILVER,
        job_id=WIND_HAWK,
        base_level=200,
        sp=sp,
        max_sp=MOST_SP,
        attack_range=15,
        **more.pop("own", {}),
    )
    seen: dict[str, Any] = {"units": (foe,), "own": own, "bag": ARROWS}
    plans = Plans(more.pop("plan", None) or fight("bow_ranged"))
    known = (skill(STRAFE, sp_cost=12, level=10), skill(CRESCIVE, sp_cost=more.pop("cost", 65), level=10))
    did(plans, STRAFE, strafe, 1_000, skills=known, **seen)
    if bolt is not None:
        did(plans, CRESCIVE, bolt, 2_000, skills=known, **seen)
    later = (known[0], skill(CRESCIVE, sp_cost=known[1].sp_cost, level=10, ready_at_ms=ready))
    return plans.see(now_ms=5_000, skills=later, **seen)


def test_the_strong_one_goes_first_as_long_as_the_weak_one_may_be_cast() -> None:
    # Seen live: 188 Double Strafes in five minutes, three turtles.
    out = hawk()
    assert args(out)["skill_id"] == CRESCIVE and "SP 不多" in out.reason


def test_one_that_was_not_cast_yet_is_tried() -> None:
    assert args(hawk(bolt=None))["skill_id"] == CRESCIVE


@pytest.mark.parametrize(
    ("what", "more"),
    [
        ("it does less for the same SP", {"bolt": 9_000}),
        ("the weak one fells it as well, for less", {"hp": 3_000}),
        ("both do nothing much, one blow more or less", {"bolt": 18_000, "hp": 400_000}),
        ("it is not ready for a long time", {"ready_at_ms": 60_000}),
    ],
)
def test_the_weak_one_is_cast_where_that_is_better(what: str, more: dict[str, Any]) -> None:
    assert args(hawk(**more))["skill_id"] == STRAFE, what


def test_the_weak_one_does_not_take_the_sp_while_the_strong_one_cools_down() -> None:
    out = hawk(ready_at_ms=5_500)
    assert out.intent is None or kind(out) is not ActionKind.CAST_UNIT
    assert "SP 留給漸進狙擊" in reasons(out)


def test_with_plenty_of_sp_the_weak_one_fills_the_gap() -> None:
    assert args(hawk(sp=MOST_SP, ready_at_ms=5_900))["skill_id"] == STRAFE


REGEN = {"stats": {"int": (80, 11, 9)}}


@pytest.mark.parametrize(
    ("what", "more", "waits"),
    [
        ("54 SP every eight seconds", {"own": REGEN}, True),
        ("too heavy for that", {"own": {**REGEN, "weight": 9_500}}, False),
        ("it takes minutes", {"own": REGEN, "cost": 1_900}, False),
    ],
)
def test_the_sp_for_the_strong_one_are_waited_for_only_if_they_come(
    what: str, more: dict[str, Any], waits: bool
) -> None:
    out = hawk(**{"cost": FEW_SP + 40, "bolt": 600_000, "hp": TURTLE_HP, **more})
    cast = kind(out) is ActionKind.CAST_UNIT
    assert cast is not waits, what


def test_the_limits_that_the_player_wrote_stay() -> None:
    mine = profile(
        {"attack_skills": [{"skill": CRESCIVE, "sp_above": "25%"}, {"skill": STRAFE, "sp_above": "20%"}]},
    )
    assert args(hawk(plan=mine))["skill_id"] == STRAFE


# --- all the shipped fights ----------------------------------------------------------------------------------------


def limit(rule: SkillRule) -> int:
    """In percent, as the shipped ones have them."""
    return max(bound.value for bound in (rule.sp_above, rule.min_sp_after) if bound is not None)


def attacks(job: str) -> list[tuple[int, SkillRule]]:
    """The attacks with a limit, each skill once, in the order of the list."""
    plan, found = fight(job), dict[int, SkillRule]()
    for rule in plan.settings.config.attack_skills:
        skill_id = id_of(plan.names, "skill", rule.skill)
        if skill_id and skill_id not in THEFTS and (rule.sp_above or rule.min_sp_after):
            found.setdefault(skill_id, rule)
    return list(found.items())


def pairs() -> list[tuple[str, int, int]]:
    """A strong one, and one further down that may be cast with fewer SP."""
    return [
        (job, strong, weak)
        for job in JOBS
        for (strong, above), (weak, below) in itertools.combinations(attacks(job), 2)
        if limit(above) > limit(below)
    ]


def choice(job: str, strong: int, weak: int, sp_pct: int) -> int | None:
    """Only these two are learned; the first did a hundred times as much for five times the SP."""
    plans = Plans(fight(job))
    plans.planner._memory.power = {strong: (3, 1_500_000, 0), weak: (3, 15_000, 0)}
    foes = tuple(
        monster(f"1{n}:1", (164, 184 + n), TURTLE, attacking_us=True, hp=400_000, max_hp=TURTLE_HP) for n in range(3)
    )
    known = tuple(skill(which, sp_cost=cost, splash_cells=3, level=10) for which, cost in ((strong, 60), (weak, 12)))
    own = me(
        cell=HERE, ammo_item_id=SILVER, base_level=200, sp=10 * sp_pct + 9, max_sp=1_000, spirits=5, ap=200, max_ap=200
    )
    out = plans.see(now_ms=5_000, units=foes, own=own, skills=known, bag=ARROWS)
    chosen = out.intent.args.get("skill_id") if out.intent is not None else None
    return chosen if isinstance(chosen, int) else None


def test_no_shipped_fight_gives_the_sp_to_the_weak_one() -> None:
    """It says nothing of the ones that also ask for something else, a state or a mount: they are not cast here with
    all the SP there are."""
    asked, wrong = set[str](), list[str]()
    for job, strong, weak in pairs():
        if choice(job, strong, weak, 99) != strong:
            continue
        asked.add(job)
        low = dict(attacks(job))
        if choice(job, strong, weak, limit(low[weak]) + 7) == weak:
            wrong.append(f"{job}: {low[weak].skill} before {low[strong].skill}")
    assert not wrong, wrong
    assert len(asked) >= 30, sorted(asked)


def first_that_stops(job: str) -> tuple[SkillState, int] | None:
    """The attack that is cast with the fewest SP, and that limit."""
    rows = attacks(job)
    if not rows:
        return None
    which, rule = min(rows, key=lambda row: limit(row[1]))
    return skill(which, sp_cost=12, level=10), limit(rule)


def test_a_bottle_is_opened_before_the_last_attack_stops() -> None:
    """Blue potions were for less than 20 %, and Double Strafe leaves 20 %: thirty of them came home again."""
    wrong = []
    for job in JOBS:
        found = first_that_stops(job)
        if found is None or found[1] > 30:
            continue
        known, least = found
        own = me(cell=HERE, ammo_item_id=SILVER, base_level=200, sp=10 * least, max_sp=1_000)
        foe = monster(cell=(162, 185), class_id=TURTLE, attacking_us=True, hp=400_000, max_hp=TURTLE_HP)
        out = Plans(fight(job)).see(now_ms=5_000, units=(foe,), own=own, skills=(known,), bag=(*ARROWS, item(BLUE, 30)))
        if kind(out) is not ActionKind.USE_ITEM or args(out)["item_id"] != BLUE:
            wrong.append(f"{job}: {least} %, {out.reason}")
    assert not wrong, wrong


def test_no_bottle_while_the_attacks_go_on_or_for_what_is_kept_for_friends() -> None:
    foe = monster(cell=(162, 185), class_id=TURTLE, attacking_us=True, hp=400_000, max_hp=TURTLE_HP)
    for job, which, sp in (("bow_ranged", STRAFE, 240), ("song_support", 0, 450)):
        known = skill(which or attacks(job)[0][0], sp_cost=12, level=10)
        own = me(cell=HERE, ammo_item_id=SILVER, base_level=200, sp=sp, max_sp=1_000)
        out = Plans(fight(job)).see(now_ms=5_000, units=(foe,), own=own, skills=(known,), bag=(*ARROWS, item(BLUE, 30)))
        assert kind(out) is not ActionKind.USE_ITEM, job


STORM = 2233


@pytest.mark.parametrize("packs", [True, False])
@pytest.mark.parametrize("built_in", [True, False])
def test_in_a_private_instance_all_the_sp_may_go_into_a_pack(
    monkeypatch: pytest.MonkeyPatch, packs: bool, built_in: bool
) -> None:
    """Seen live: a ranger with 270 of 1,300 SP shot at ten guards one by one, for the storm asks for 25 %."""
    rules = [
        SkillRule.model_validate({"skill": STORM, "sp_above": "25%", "min_safe_hits": 3}),
        SkillRule.model_validate({"skill": STRAFE, "sp_above": "20%", "min_sp_after": "20%"}),
    ]
    asked: dict[Any, bool] = {}
    monkeypatch.setattr(
        combat, "try_rule", lambda _s, _path, rule, *_a, **_k: asked.update({rule.skill: rule.sp_above is not None})
    )
    monkeypatch.setattr(combat, "_knows", lambda *_: True)
    monkeypatch.setattr(combat, "_learned", lambda *_: None)
    monkeypatch.setattr(combat.close_up, "gap_ms", lambda _: None)
    monkeypatch.setattr(combat.close_up, "breaks_off", lambda *_: None)
    monkeypatch.setattr(combat, "id_of", lambda _names, _kind, skill: skill)
    monkeypatch.setattr(combat.thrift, "is_built_in", lambda *_: built_in)
    s: Any = SimpleNamespace(
        target=object(),
        config=SimpleNamespace(attack_skills=rules, combo_skills=[]),
        memory=SimpleNamespace(combo=None),
        profile=SimpleNamespace(names=None),
        foe_is_here=False,
        all_sp=False,
        packs=packs,
    )
    assert combat.attack_rules(s) is None
    # What is left for the single ones stays as it was, and so does what the player wrote.
    assert asked == {STORM: not (packs and built_in), STRAFE: True}
