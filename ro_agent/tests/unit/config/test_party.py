"""The setting ``party``: one text for all of them, and what each one gets out of it."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.validate import validate_profile

PRESETS = Path(__file__).parents[3] / "presets"
SIX = "party: { name: 小隊, leader: 劍客, members: [小法, 小弓, 小服, 小商, 小賊] }"
SOLO, LEADING = "弓箭單人", "坦克組隊"


def loader(tmp_path: Path, text: str = SIX) -> FileProfileLoader:
    file = tmp_path / "設定.yaml"
    file.write_text(f"plans:\n  練功: {{ {text} }}\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)


def stage_of(profile: LoadedProfile, job: int, level: int, *, leads: bool) -> str:
    plan = profile.training
    assert plan is not None
    steps = plan.of_job(job, leads=leads)
    return next(step.name for step in steps if step.low <= level < step.high)


def test_the_same_text_needs_nothing_else(tmp_path: Path) -> None:
    profile = loader(tmp_path).load("練功")
    party = profile.settings.config.party
    assert party is not None and (party.start, party.wait_min, party.place) == ("first_job", 5, None)
    assert profile.training is not None and profile.training.current is None
    # Alone to the job change by the route for one, and as the leader by the route for tanks.
    assert stage_of(profile, 1, 25, leads=True) != stage_of(profile, 1, 25, leads=False)


@pytest.mark.parametrize(
    ("job", "leads", "part"),
    [(1, True, "隊長・"), (4, False, "補師・"), (3, False, "隊員・"), (2, False, "隊員・"), (5, False, "隊員・")],
)
def test_each_part_has_its_settings(tmp_path: Path, job: int, leads: bool, part: str) -> None:
    load = loader(tmp_path).load
    stage = stage_of(load("練功"), job, 30, leads=leads)
    profile = load(f"練功＠{part}{stage}")
    config = profile.settings.config
    assert profile.training is not None and profile.training.current == part + stage
    assert config.party_follow.enabled is not leads and config.party_follow.leader_name == ("" if leads else "劍客")
    assert (config.lock_map.map is not None) is leads
    # They go home by foot or by butterfly wing and on together: nobody flies about.
    assert not config.teleport_search.enabled and not config.teleport_auto.enabled
    assert config.town_service.enabled and config.town_service.save_map == "prontera"
    assert config.safety.on_death == "respawn"
    assert not [w for w in profile.warnings if "party" in str(w.message)]


def test_the_acolyte_heals_and_the_others_strike(tmp_path: Path) -> None:
    load = loader(tmp_path).load
    healer = load(f"練功＠補師・{stage_of(load('練功'), 4, 30, leads=False)}").settings
    fighter = load(f"練功＠隊員・{stage_of(load('練功'), 3, 30, leads=False)}").settings
    assert healer.config.party_skills and healer.config.lock_map.attack_mode == "retaliate"
    assert fighter.config.party_follow.assist_leader and fighter.config.lock_map.attack_mode == "active"


def test_what_the_player_writes_goes_before(tmp_path: Path) -> None:
    load = loader(tmp_path, SIX + ", lock_map: { max_hostiles: 9 }, home: 斐揚").load
    config = load(f"練功＠隊長・{stage_of(load('練功'), 1, 30, leads=True)}").settings.config
    assert config.lock_map.max_hostiles == 9 and config.town_service.save_map == "payon"


@pytest.mark.parametrize(
    ("text", "said"),
    [
        (SIX.replace("小隊", "一二三四五六七八"), "隊伍名稱太長"),
        (SIX.replace("小隊", "' '"), "不能是空白"),
        ("party: { name: 小隊, leader: 劍客, members: [] }", "至少要寫一個隊員"),
        (f"party: {{ name: 小隊, leader: 劍客, members: [{', '.join('ABCDEFGHIJKL')}] }}", "最多寫 11 個"),
        (SIX + ", party_follow: { enabled: true, leader_name: 別人 }", "不能再打開 party_follow"),
        (SIX.replace(" }", ", start: 0 }"), "Base 等級"),
    ],
)
def test_what_cannot_be_is_told(tmp_path: Path, text: str, said: str) -> None:
    with pytest.raises(ConfigError, match=said):
        loader(tmp_path, text).load("練功")


def test_a_part_without_a_party_is_no_plan(tmp_path: Path) -> None:
    with pytest.raises(ConfigError):
        loader(tmp_path, "route: 自動").load("練功＠隊長・弓箭單人1")


def test_a_character_that_is_not_in_the_list_is_told(tmp_path: Path) -> None:
    profile = loader(tmp_path, SIX + ", character: { name: 路人 }").load("練功")
    assert any("路人" in str(w) and "不會組隊" in str(w) for w in profile.warnings)


def test_the_rights_it_needs(tmp_path: Path) -> None:
    def needs(text: str) -> set[str]:
        return {need.name for need in validate_profile(loader(tmp_path, text), "練功").permissions}

    assert {"act.party", "read.party", "act.navigate"} <= needs(SIX)
    assert "act.party" not in needs("route: 自動")


SIX_PLANS = """\
party: { name: 小隊, leader: 劍客, members: [小法, 小弓, 小服, 小商, 小賊] }
mode: active
build: 自動
safety: { keep_going: true }

plans:
  劍客: { character: { name: 劍客, create_if_missing: true }, job_change: [{ to: 劍士 }] }
  小法: { character: { name: 小法, create_if_missing: true }, job_change: [{ to: 魔法師 }] }
  小弓: { character: { name: 小弓, create_if_missing: true }, job_change: [{ to: 弓箭手 }] }
  小服: { character: { name: 小服, create_if_missing: true }, job_change: [{ to: 服事 }] }
  小商: { character: { name: 小商, create_if_missing: true }, job_change: [{ to: 商人 }] }
  小賊: { character: { name: 小賊, create_if_missing: true }, job_change: [{ to: 盜賊 }] }
"""


@pytest.mark.parametrize(
    ("name", "job"), [("劍客", 1), ("小法", 2), ("小弓", 3), ("小服", 4), ("小商", 5), ("小賊", 6)]
)
def test_the_example_of_the_manual(tmp_path: Path, name: str, job: int) -> None:
    file = tmp_path / "設定.yaml"
    file.write_text(SIX_PLANS, encoding="utf-8")
    load = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load
    leads = name == "劍客"
    part = "隊長・" if leads else "補師・" if job == 4 else "隊員・"
    # Alone as a novice, alone at first after the change, then in the party.
    for stage in (
        stage_of(load(name), 0, 1, leads=False),
        stage_of(load(name), job, 12, leads=False),
        part + stage_of(load(name), job, 12, leads=leads),
        part + stage_of(load(name), job, 60, leads=leads),
    ):
        profile = load(f"{name}＠{stage}")
        assert profile.settings.config.safety.keep_going and profile.settings.config.town_service.enabled
        assert not [w for w in profile.warnings if not str(w.message).startswith(("待查", "會自動轉職"))], stage


def styles(tmp_path: Path, more: str = "") -> dict[int, str]:
    text = f"{SIX}, build: 自動{more}"
    return {job: build.style for job, build in loader(tmp_path, text).load("練功").builds.items()}


def test_in_a_party_points_go_into_helping(tmp_path: Path) -> None:
    found = styles(tmp_path)
    assert {found[job] for job in (4, 8, 4057, 4256, 19, 20, 4263)} == {"輔助"}
    assert found[9] != "輔助" and found[7] != "輔助"
    # An acolyte who is to become a monk, and who says what they want.
    assert styles(tmp_path, ", job_change: [{ to: 服事 }, { to: 武道家 }]")[4] != "輔助"
    text = f"{SIX}, build: 戰牧"
    assert loader(tmp_path, text).load("練功").builds[8].style == "戰牧"


def test_songs_for_the_party_and_gemstones_for_its_healer(tmp_path: Path) -> None:
    load = loader(tmp_path, SIX + ", build: 自動").load
    bard = load(f"練功＠隊員・{stage_of(load('練功'), 19, 80, leads=False)}").settings.config
    assert "布萊奇之詩" in str(bard.buffs) and bard.party_follow.enabled
    healer = load(f"練功＠補師・{stage_of(load('練功'), 8, 80, leads=False)}")
    assert healer.settings.items.supplies[717].buy_to == 10


OUT = "party: null, lock_map: { map: prt_fild08 }"


def shared(tmp_path: Path, plan: str) -> FileProfileLoader:
    """The party stands at the top, for all plans."""
    file = tmp_path / "設定.yaml"
    file.write_text(f"{SIX}\nplans:\n  獨行:\n    {{ {plan} }}\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)


@pytest.mark.parametrize(
    "plan", [OUT, f'{OUT}, route: ""', "party: null, party_follow: { leader_name: 朋友, enabled: true }"]
)
def test_a_plan_can_leave_the_party_that_stands_for_all(tmp_path: Path, plan: str) -> None:
    profile = shared(tmp_path, plan).load("獨行")
    assert profile.settings.config.party is None and profile.training is None


def test_the_player_is_told_how_a_plan_leaves_the_party(tmp_path: Path) -> None:
    with pytest.raises(ConfigError) as caught:
        shared(tmp_path, "lock_map: { map: prt_fild08 }").load("獨行")
    (problem,) = caught.value.problems
    # There is no ``route`` in the file: the word would only be looked for in vain.
    assert "party: null" in problem.message and "route" not in problem.message
    assert problem.source is not None and problem.source.line == 4
