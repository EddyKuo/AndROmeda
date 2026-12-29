from __future__ import annotations

import json
import re
from dataclasses import replace
from pathlib import Path

import pytest
from settings_folders import PRESETS, Folders

from ro_agent.config import routes
from ro_agent.config.catalog import JsonCatalog, NoCatalog
from ro_agent.config.job_quests import read
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.config.validate import diff_profiles, validate_profile
from ro_agent.engine.view import ConfigDiff
from ro_agent.rules import job_tree
from ro_agent.rules.permissions import LABELS
from ro_agent.sources.mock_town import demo_profile

QUESTS = {"presets/job_quests.json": (PRESETS / "job_quests.json").read_text(encoding="utf-8")}
# As if the ninja's quest were still one for the player: at the moment there is no such job.
NINJA = {"name": "忍者", "npc": "庫烏佳-加伊", "place": "天津町的忍者公會", "town": "天津町", "bring": "賽依伐 10 個"}
FOUND = json.loads(QUESTS["presets/job_quests.json"])
JOBS_WITHOUT = [job for job in FOUND["jobs"] if job["name"] != NINJA["name"]]
BY_HAND = {"presets/job_quests.json": json.dumps(FOUND | {"jobs": JOBS_WITHOUT, "by_hand": [NINJA]})}


def names(folders: Folders) -> set[str]:
    report = validate_profile(folders.loader(), None)
    assert report.ok, [str(p) for p in report.problems]
    return {need.name for need in report.permissions}


def test_a_good_profile(demo: JsonCatalog) -> None:
    report = validate_profile(FileProfileLoader(PRESETS, None, demo), "bow_ranged")
    assert report.ok and report.ready and report.profile_name == "bow_ranged"
    needs = {need.name: need for need in report.permissions}
    assert {"act.move", "act.attack", "act.skill", "act.item", "act.pickup", "act.equip", "control.acquire"} <= set(
        needs
    )
    # Selling, storage and creating a character are off, so nothing is asked for them.
    assert not {n for n in needs if n.startswith(("act.shop", "act.storage", "act.char", "act.allocate"))}
    assert needs["act.pickup"].source and needs["act.pickup"].source.file == "presets/control/config.yaml"
    assert needs["read.self"].only_active is False and needs["act.move"].only_active is True


def test_a_refused_profile_reports_every_problem(folders: Folders) -> None:
    folders.write({"control/config.yaml": "mode: go\nloot: 3\n"})
    report = validate_profile(folders.loader(), None)
    assert not report.ok and not report.ready and report.profile is None
    assert [p.source.line for p in report.problems if p.source] == [1, 2]


def test_names_to_look_up(folders: Folders) -> None:
    folders.write(
        {
            "control/config.yaml": "attack_skills:\n  - skill: 二連矢\n  - skill: 二連矢\n",
            "control/monsters.yaml": "rules:\n  瘋兔: {}\n",
        }
    )
    report = validate_profile(folders.loader(NoCatalog()), None)
    assert report.ok and not report.ready
    assert [(str(p), [str(s) for s in p.sources]) for p in report.pending] == [
        ("技能「二連矢」", ["control/config.yaml:2", "control/config.yaml:3"]),
        ("怪物「瘋兔」", ["control/monsters.yaml:2"]),
    ]


def test_permissions_follow_the_switches(folders: Folders) -> None:
    folders.write({"control/config.yaml": "lock_map: { attack_mode: none }\nloot: { mode: none }\n"})
    quiet = names(folders)
    assert not quiet & {"act.attack", "act.skill", "act.item", "act.pickup", "act.equip", "read.party"}
    folders.write(
        {
            "control/config.yaml": (
                "town_service:\n  enabled: true\n  shop_npc: prt_in 126 76\n  storage_npc: prontera 151 29\n"
                "  repair_npc: prt_in 63 54\n  auto_storage: true\n  auto_sell_whitelist: true\n  auto_repair: true\n"
                "character: { name: 測試, create_if_missing: true }\n"
                "growth_plan:\n  enabled: true\n  stat_targets: [{ stat: dex, until: 60 }]\n"
                "  skill_targets: [{ skill: 二連矢, level: 3 }]\n"
                "party_follow: { enabled: true, leader_name: 隊長 }\n"
            ),
            "control/items.yaml": "sell_whitelist: [樹根]\nsupplies: { 紅色藥水: { keep: 5, buy_to: 5 } }\n",
        }
    )
    assert {
        "act.navigate", "act.dialog", "act.storage.deposit", "act.storage.withdraw", "act.shop.buy", "act.shop.sell",
        "act.shop.repair", "act.char.create", "act.allocate.stat", "act.allocate.skill", "read.party",
    } <= names(folders)  # fmt: skip


def test_permissions_for_identifying(folders: Folders) -> None:
    town = "town_service: { enabled: true, shop_npc: prt_in 126 76, storage_npc: prontera 151 29, auto_storage: true }"
    quiet = f"{town}\nlock_map: {{ attack_mode: none }}\nloot: {{ mode: none }}\n"
    wanted = {"act.item", "act.shop.buy", "act.storage.withdraw"}
    folders.write({"control/config.yaml": quiet, "control/items.yaml": "supplies: {}\n"})
    assert not wanted & names(folders)
    folders.write({"control/config.yaml": quiet, "control/items.yaml": "identify: { enabled: true }\n"})
    assert wanted <= names(folders)


def test_permissions_for_gear(folders: Folders) -> None:
    town = "enabled: true, gear_shops: [prt_in 172 130], storage_npc: prontera 151 29, auto_storage: true"
    quiet = f"town_service: {{ {town} }}\nlock_map: {{ attack_mode: none }}\nloot: {{ mode: none }}\n"
    wanted = {"act.equip", "act.shop.buy", "act.storage.withdraw"}
    folders.write({"control/config.yaml": quiet, "control/items.yaml": "supplies: {}\n"})
    assert not wanted & names(folders)
    folders.write({"control/config.yaml": quiet, "control/items.yaml": "gear: { enabled: true }\n"})
    assert wanted <= names(folders)
    folders.write({"control/config.yaml": quiet, "control/items.yaml": "gear: { enabled: true, zeny_pct: 0 }\n"})
    assert "act.shop.buy" not in names(folders) and "act.equip" in names(folders)


@pytest.mark.parametrize(
    ("file", "text", "wanted"),
    [
        ("control/config.yaml", "mount_and_mech: { dismount_cash_halter_in_combat: true }", "act.item"),
        ("control/config.yaml", "mount_and_mech: { warg_policy: dismount_for_bow_skills }", "act.skill"),
        ("control/config.yaml", "party_follow: { enabled: true, leader_name: 隊長 }", "act.navigate"),
        ("control/config.yaml", "danger_casts: [{ skills: [89], response: defend, defend_skills: [73] }]", "act.skill"),
        ("control/monsters.yaml", "rules: { 巴風特: { teleport: on_sight } }", "act.skill"),
        ("control/config.yaml", "teleport_auto: { enabled: true, prefer_skill: false }", "act.skill"),
        ("control/items.yaml", "cart: { enabled: true }", "act.item"),
        ("control/config.yaml", "combat: { auto_ammo: [箭矢] }", "act.item"),
    ],
)
def test_permissions_for_the_features_of_one_map(folders: Folders, file: str, text: str, wanted: str) -> None:
    quiet = "lock_map: { attack_mode: none }\nloot: { mode: none }\n"
    folders.write({"control/config.yaml": quiet})
    assert wanted not in names(folders)
    folders.write({"control/config.yaml": quiet, file: (quiet if file.endswith("config.yaml") else "") + text + "\n"})
    assert wanted in names(folders)


def test_going_home_to_hand_in_a_quest_may_take_the_skill_or_a_wing(folders: Folders) -> None:
    quiet = "lock_map: { attack_mode: none }\nloot: { mode: none }\n"
    quest = quiet + "quest_goals: [{ quest: 1, auto_turn_in: true, npc: prontera 151 29 }]\n"
    folders.write({"control/config.yaml": quest})
    assert not names(folders) & {"act.item", "act.skill"}
    folders.write({"control/config.yaml": quest + "town_service: { save_map: prontera }\n"})
    assert {"act.item", "act.skill", "act.navigate", "act.dialog"} <= names(folders)


def test_changing_job_asks_for_the_way_the_talk_and_the_new_weapon(folders: Folders) -> None:
    quiet = "lock_map: { attack_mode: none }\nloot: { mode: none }\n"
    folders.write({"control/config.yaml": quiet + "job_change: [{ to: 劍士 }]\n"})
    assert {"act.navigate", "act.dialog", "act.equip"} <= names(folders) and "act.item" not in names(folders)
    folders.write({"control/config.yaml": quiet + "job_change: [{ to: 弓箭手 }]\n"})
    assert "act.item" in names(folders)


def test_the_quest_of_a_second_job_asks_for_all_that_it_does(folders: Folders) -> None:
    quiet = "lock_map: { attack_mode: none }\nloot: { mode: none }\n"
    folders.write({"control/config.yaml": quiet + "job_change: [{ to: 獵人 }]\n", **QUESTS})
    wanted = {"act.navigate", "act.dialog", "act.move", "act.attack", "act.pickup", "act.item", "act.equip"}
    assert wanted | {"act.storage.withdraw"} <= names(folders)


@pytest.mark.parametrize(
    ("change", "told"),
    [
        ("{ to: 劍士, at_job_level: 9 }", "至少要 Job 10"),
        ("{ to: 劍士, at_job_level: 11 }", "Job 最高 10"),
        ("{ to: 騎士, at_job_level: 60 }", "Job 最高 50"),
        ("{ to: 騎士, at_job_level: 39 }", "至少要 Job 40"),
        ("{ to: 騎士, at_base_level: 100 }", "Base 最高 99"),
        ("{ to: 盧恩騎士, at_job_level: 80 }", "Job 最高 70"),
        ("{ to: 盧恩騎士, at_job_level: 40 }", "至少要 Job 50"),
        ("騎士, { to: 盧恩騎士, at_job_level: 60 }", "Job 最高 50"),
        ("{ to: 盧恩騎士, from_job: Knight, at_job_level: 60 }", "Job 最高 50"),
        ("{ to: 轉生, at_base_level: 80 }", "轉生至少要 Base 99"),
        ("{ to: 盧恩龍爵, at_base_level: 150 }", "至少要 Base 200"),
        ("{ to: 盧恩龍爵, at_base_level: 201 }", "Base 最高 200"),
        ("{ to: 超級初學者, at_base_level: 40 }", "至少要 Base 45"),
        ("{ to: 獵人, options: [好] }", "會自己跑官方任務，不用寫 options"),
        ("{ to: 獵人王 }", "不認得職業「獵人王」，你是不是指「獵人」"),
        ("{ to: 大俠, from_job: 獵人 }", "要寫 from_job、npc 和 options"),
        ("{ to: 召喚師, options: [好] }", "一起寫 npc"),
        ("{ to: 大俠, npc: prontera 1 1 }", "請用 from_job"),
        ("獵人, 遊俠, 風鷹狩獵者", "沒有轉生的遊俠不能轉成風鷹狩獵者"),
        ("{ to: 遊俠, from_job: 獵人 }, 風鷹狩獵者", "沒有轉生的遊俠不能轉成風鷹狩獵者"),
        ("{ to: 遊俠, from_job: Hunter }, 風鷹狩獵者", "沒有轉生的遊俠不能轉成風鷹狩獵者"),
        ("{ to: 劍士, npc: prontera }", "地圖 X Y"),
        ("{ to: 劍士 }, { to: 劍士 }", "寫了兩次"),
        ("{ to: 劍士, then: 沒有 }", "找不到方案「沒有」"),
    ],
)
def test_a_job_change_that_cannot_work_is_refused(folders: Folders, change: str, told: str) -> None:
    folders.write({"control/config.yaml": f"job_change: [{change}]\n", **QUESTS})
    problems = folders.problems()
    assert any(told in problem.message for problem in problems), problems
    assert problems[0].source is not None and problems[0].source.line == 1


def test_a_quest_for_the_player_is_told_at_the_start(folders: Folders) -> None:
    """What the agent cannot do yet stops nobody from training on."""
    name = NINJA["name"]
    quiet = "lock_map: { attack_mode: none }\nloot: { mode: none }\n"
    folders.write({"control/config.yaml": quiet + f"job_change: [{{ to: {name} }}]\n", **BY_HAND})
    told = [w.message for w in folders.loader().load(None).warnings]
    assert [text for text in told if name in text] == [text for text in told if f"不會自動轉職成{name}" in text] != []
    known = job_tree.find(name)
    assert known is not None
    level = known.job_level
    for part in (f"Job {level} 後先暫停", NINJA["npc"], NINJA["place"], NINJA["bring"]):
        assert any(part in text for text in told), part
    assert "act.dialog" not in names(folders) and not any("轉了不能復原" in text for text in told)


@pytest.mark.parametrize("name", ["忍者", "槍手", "超級初學者"])
def test_a_first_job_by_quest_is_not_called_a_second_one(folders: Folders, name: str) -> None:
    folders.write({"control/config.yaml": f"job_change: [{{ to: {name} }}]\n", **QUESTS})
    assert any(f"會自動轉職成{name}，轉了" in w.message for w in folders.loader().load(None).warnings)


def test_only_what_it_does_itself_is_called_automatic(folders: Folders) -> None:
    entries = f"job_change: [{{ to: 劍士 }}, {{ to: {NINJA['name']}, at_job_level: 10 }}]\n"
    folders.write({"control/config.yaml": entries, **BY_HAND})
    told = [w.message for w in folders.loader().load(None).warnings]
    assert any("會自動轉職成劍士，轉了" in text for text in told) and any("Job 10 後先暫停" in text for text in told)


def changes_of(folders: Folders, text: str) -> list[str]:
    folders.write({"control/config.yaml": f"job_change: {text}\n", **QUESTS})
    return [change.to for change in folders.loader().load(None).settings.config.job_change]


def test_the_last_job_alone_stands_for_the_whole_way(folders: Folders) -> None:
    archer = ["弓箭手", "獵人", "轉生", "神射手", "遊俠", "風鷹狩獵者"]
    assert changes_of(folders, "風鷹狩獵者") == archer == changes_of(folders, "[{ to: Windhawk }]")
    assert changes_of(folders, "[獵人, 風鷹狩獵者]") == archer
    assert changes_of(folders, '""') == [] == changes_of(folders, "[]")
    assert changes_of(folders, "天帝") == ["跆拳", "拳聖", "拳皇", "天帝"]
    assert changes_of(folders, "魂靈師") == ["魂靈師"]
    # Said otherwise, it is not what we would do ourselves: without the rebirth.
    assert changes_of(folders, "[弓箭手, 獵人, 遊俠]") == ["弓箭手", "獵人", "遊俠"]
    assert changes_of(folders, "[{ to: 遊俠, from_job: 獵人 }]") == ["遊俠"]


@pytest.mark.parametrize(
    ("text", "way"),
    [
        ("[轉生, 騎士領主]", ["轉生", "劍士", "騎士領主"]),
        ("[轉生, 盧恩騎士]", ["轉生", "劍士", "騎士領主", "盧恩騎士"]),
        ("[轉生, 盧恩龍爵]", ["轉生", "劍士", "騎士領主", "盧恩騎士", "盧恩龍爵"]),
        ("[{ to: 轉生, from_job: 騎士 }, 騎士領主]", ["轉生", "劍士", "騎士領主"]),
        ("[{ to: 騎士, from_job: 劍士 }, 轉生, 騎士領主]", ["騎士", "轉生", "劍士", "騎士領主"]),
        ("[騎士, 轉生, 騎士領主]", ["劍士", "騎士", "轉生", "騎士領主"]),
        ("[轉生, 劍士, 騎士領主]", ["轉生", "劍士", "騎士領主"]),
        ("[轉生, { to: 騎士領主, from_job: 劍士 }, 盧恩騎士]", ["轉生", "騎士領主", "盧恩騎士"]),
    ],
)
def test_the_first_job_comes_once_more_after_the_rebirth(folders: Folders, text: str, way: list[str]) -> None:
    """A high novice whose plan began with the rebirth stayed one for good: nothing went on from there."""
    assert changes_of(folders, text) == way
    if "劍士" in way:
        assert job_tree.HIGH_NOVICE in job_tree.before("劍士", way[: way.index("劍士")])


def test_what_the_players_own_npc_asks_for_is_not_known(folders: Folders) -> None:
    text = "[{ to: 騎士, from_job: 劍士, npc: prontera 1 1, at_job_level: 20 }]"
    assert changes_of(folders, text) == ["騎士"]


def test_a_third_job_that_is_reborn_goes_on_to_the_fourth(folders: Folders) -> None:
    for text in (
        "[{ to: 遊俠, from_job: 神射手 }, 風鷹狩獵者]",
        "[{ to: 神射手, from_job: 弓箭手 }, 遊俠, 風鷹狩獵者]",
    ):
        assert changes_of(folders, text)[-1] == "風鷹狩獵者"


def test_levels_and_plans_of_the_player_stay_with_their_job(folders: Folders) -> None:
    text = "job_change: [{ to: 神槍手, at_base_level: 25 }, { to: 夜行使, at_job_level: 70 }]\n"
    folders.write({"control/config.yaml": text, **QUESTS})
    profile = folders.loader().load(None)
    rows = [(c.to, c.at_job_level, c.at_base_level) for c in profile.settings.config.job_change]
    assert rows == [("槍手", 0, 25), ("叛亂者", 0, 0), ("夜行使", 70, 0)]
    where = profile.where("config", "job_change", 1, "to")
    assert where is not None and where.line == 1


def test_what_has_no_quest_yet_is_told_once_and_stops_nothing(folders: Folders) -> None:
    ready = read(PRESETS)
    folders.write({"control/config.yaml": "job_change: 樞機主教\n", **QUESTS})
    told = [w.message for w in folders.loader().load(None).warnings if "還不會自己跑" in w.message]
    missing = [name for name in job_tree.way("樞機主教") if name != "服事" and name not in ready]
    assert len(told) == bool(missing) and all(name in told[0] for name in missing)


def test_the_player_is_told_that_a_job_change_is_for_good(folders: Folders) -> None:
    folders.write({"control/config.yaml": "job_change: [{ to: 劍士 }]\n"})
    assert any("劍士，轉了不能復原" in w.message for w in folders.loader().load(None).warnings)


@pytest.mark.parametrize(
    ("text", "warned"),
    [
        ("job_change: 咒術士", ""),
        ("job_change: [{ to: 巫師 }, { to: 咒術士 }]", "超魔導師"),
        ("job_change: [{ to: 咒術士, from_job: 巫師 }]", "超魔導師"),
        ("job_change: [{ to: 咒術士, from_job: 超魔導師 }]", ""),
        ("job_change: [{ to: 巫師 }, { to: 轉生 }, { to: 咒術士 }]", ""),
        ("job_change: [{ to: 刺客 }, { to: 十字斬首者 }]", "十字刺客"),
        ("job_change: [{ to: 騎士 }, { to: 盧恩騎士 }]", "騎士領主"),
        # Seen to pass without it.
        ("job_change: [{ to: 十字軍 }, { to: 皇家禁衛隊 }]", ""),
    ],
)
def test_what_is_hard_without_the_rebirth_is_advised_against_but_not_refused(
    folders: Folders, text: str, warned: str
) -> None:
    folders.write({"control/config.yaml": text + "\n", **QUESTS})
    told = [w.message for w in folders.loader().load(None).warnings if "建議先轉生" in w.message]
    assert len(told) == bool(warned) and all(f"建議先轉生成{warned}再轉" in message for message in told)


def test_a_player_is_told_beforehand_of_what_takes_hours(folders: Folders) -> None:
    folders.write({"control/config.yaml": "job_change: 咒術士\n", **QUESTS})
    assert any("平均各要打 143 隻" in w.message for w in folders.loader().load(None).warnings)


PLANS = """\
plans:
  甲: {{ route: 自動, {} }}
  乙: {{ route: 自動, {} }}
  丙: {{ route: 自動, job_change: [{{ to: 獵人 }}] }}
"""


def reminded(tmp_path: Path, first: str, second: str = "") -> list[str]:
    """Of the plan 甲, without what is told of every job change."""
    (file := tmp_path / "設定.yaml").write_text(PLANS.format(first, second), encoding="utf-8")
    loader = FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file)
    return [w.message for w in loader.load("甲").warnings if not w.message.startswith(("待查", "會自動轉職"))]


THEN = "job_change: [{ to: 弓箭手, then: 乙 }, { to: 獵人 }]"


@pytest.mark.parametrize(
    ("first", "second", "told"),
    [
        # Nobody comes to the second one: by then the other plan is in use.
        (THEN, "", True),
        (THEN, "job_change: [{ to: 舞孃 }]", True),
        (THEN, "job_change: [{ to: 獵人 }]", False),
        # The whole way in both, as when it stands at the top of the file; and in the plan after the next.
        ("job_change: [{ to: 弓箭手, then: 乙 }, 風鷹狩獵者]", "job_change: 風鷹狩獵者", False),
        (THEN, "goal: { job_level: 40, then: 丙 }", False),
        # Its own name means that it goes on. And one plan for two characters: the other one is no archer.
        (THEN.replace("乙", "甲"), "", False),
        ("job_change: [{ to: 弓箭手, then: 乙 }, { to: 騎士, from_job: 劍士 }]", "", False),
    ],
)
def test_a_job_that_comes_after_the_change_of_plan_is_told(tmp_path: Path, first: str, second: str, told: bool) -> None:
    found = [text for text in reminded(tmp_path, first, second) if "獵人" in text]
    assert len(found) == told and all("「乙」的 job_change" in text for text in found)


@pytest.mark.parametrize(
    ("goal", "told"),
    [
        ("{ then: 乙 }", True),
        # These stop the run for good, whatever ``then`` says.
        ("{ then: 乙, max_deaths: 3, max_zeny_spent: 100 }", True),
        ("{ then: 乙, kill_counts: { 波利: 0 } }", True),
        ("{ then: 乙, zeny: 1000 }", False),
        ("{ then: 乙, stock: { 樹脂: 5 } }", False),
        ("{ then: 乙, max_minutes: 5 }", False),
        ("{ then: 甲 }", False),
        ("{ then: '' }", False),
    ],
)
def test_a_plan_to_go_on_with_and_no_goal(tmp_path: Path, goal: str, told: bool) -> None:
    assert len([text for text in reminded(tmp_path, f"goal: {goal}") if "goal.then" in text]) == told


@pytest.mark.parametrize(
    ("build", "job", "told"),
    [
        ("獵鷹", "盧恩騎士", "雙手劍"),
        ("雙手劍", "盧恩騎士", ""),
        ("twohand", "盧恩騎士", ""),
        ("自動", "盧恩騎士", ""),
        ("獵鷹", "遊俠", ""),
        ('""', "盧恩騎士", ""),
        # Nobody knows yet what the character is.
        ("獵鷹", "", ""),
    ],
)
def test_a_style_that_the_job_does_not_have(tmp_path: Path, build: str, job: str, told: str) -> None:
    change = f"job_change: {job}, " if job else ""
    found = [text for text in reminded(tmp_path, f"{change}build: {build}") if "流派" in text]
    assert len(found) == bool(told) and all(f"「{told}」" in text for text in found)


def test_what_follows_a_job_change_is_read_at_once(folders: Folders) -> None:
    novice = "mode: active\njob_change: [{ to: 劍士, then: 劍士練功 }]\n"
    folders.write({"profiles/新手/config.yaml": novice, "profiles/劍士練功/config.yaml": "goal: { job_level: 很高 }\n"})
    assert "「劍士練功」不能用" in folders.problems("新手")[0].message
    folders.write({"profiles/劍士練功/config.yaml": "goal: { job_level: 40 }\n"})
    warnings = [w.message for w in folders.loader().load("新手").warnings]
    assert any("換過去後只會觀察" in w for w in warnings), warnings
    folders.write({"profiles/劍士練功/config.yaml": "job_change: [{ to: 劍士, then: 新手 }]\n"})
    assert "換來換去" in folders.problems("新手")[0].message


# --- difference ---


def changes(folders: Folders, before: dict[str, str], after: dict[str, str]) -> list[ConfigDiff]:
    folders.write(before)
    old = folders.loader().load(None)
    folders.write(after)
    return list(diff_profiles(old, folders.loader().load(None)))


def test_nothing_changed(folders: Folders) -> None:
    text = "goal: { max_minutes: 60 }\n"
    assert changes(folders, {"control/config.yaml": text}, {"control/config.yaml": "# 註解\n" + text}) == []


def test_changed_added_and_removed_values(folders: Folders) -> None:
    found = changes(
        folders,
        {
            "control/config.yaml": "goal: { max_minutes: 10 }\nteleport_auto: { hp_below: 20% }\n",
            "control/monsters.yaml": "rules:\n  瘋兔: { min_hp: 5 }\n",
        },
        {
            "control/config.yaml": "goal:\n  max_minutes: 20\n",
            "control/monsters.yaml": "rules:\n  紅草: { policy: ignore }\n",
        },
    )
    by_path = {d.path: d for d in found}
    assert len(by_path) == len(found) == 4
    minutes = by_path["config.goal.max_minutes"]
    assert (minutes.old, minutes.new, str(minutes.source)) == ("10", "20", "control/config.yaml:2")
    # Gone from the file: back to the built-in value, and the place is where it used to be.
    gone = by_path["config.teleport_auto.hp_below"]
    assert (gone.old, gone.new, str(gone.source)) == ("20%", None, "control/config.yaml:2")
    assert by_path["monsters.rules.瘋兔"].new is None
    assert by_path["monsters.rules.紅草"].old is None
    assert str(by_path["monsters.rules.紅草"].source) == "control/monsters.yaml:2"


RULES = "attack_skills:\n  - { skill: 箭雨, sp_above: 30% }\n  - { skill: 二連矢, sp_above: 20% }\n"


def test_a_changed_rule_shows_one_line(folders: Folders) -> None:
    (diff,) = changes(folders, {"control/config.yaml": RULES}, {"control/config.yaml": RULES.replace("20%", "35%")})
    assert (diff.path, diff.old, diff.new) == ("config.attack_skills.1.sp_above", "20%", "35%")
    assert str(diff.source) == "control/config.yaml:3"


def test_moved_and_new_rules(folders: Folders) -> None:
    swapped = "attack_skills:\n  - { skill: 二連矢, sp_above: 20% }\n  - { skill: 箭雨, sp_above: 30% }\n"
    (moved,) = changes(folders, {"control/config.yaml": RULES}, {"control/config.yaml": swapped})
    assert (moved.path, moved.old, moved.new) == ("config.attack_skills", "箭雨 → 二連矢", "二連矢 → 箭雨")
    more = RULES + "  - { skill: 銳利射擊 }\n"
    (added,) = changes(folders, {"control/config.yaml": RULES}, {"control/config.yaml": more})
    assert added.path == "config.attack_skills.2" and added.old is None
    assert added.new is not None and "銳利射擊" in added.new
    (removed,) = changes(folders, {"control/config.yaml": more}, {"control/config.yaml": RULES})
    assert removed.new is None and str(removed.source) == "control/config.yaml:4"


@pytest.mark.parametrize("other", ["biolo", "cardinal_party"])
def test_two_real_presets(demo: JsonCatalog, other: str) -> None:
    loader = FileProfileLoader(PRESETS, None, demo)
    found = diff_profiles(loader.load("bow_ranged"), loader.load(other))
    assert found and all(d.source is not None for d in found)
    assert diff_profiles(loader.load(other), loader.load(other)) == ()


@pytest.mark.parametrize(
    ("limit", "warned"), [("20%", True), ("80%", True), ("81%", False), ("300", False), ("null", False)]
)
def test_a_rest_that_can_never_go_off(folders: Folders, limit: str, warned: bool) -> None:
    folders.write({"control/config.yaml": f"companions:\n  homunculus:\n    rest_hp_below: {limit}\n"})
    report = validate_profile(folders.loader(), None)
    assert report.ok
    assert [str(w) for w in report.warnings if "安息" in str(w)] == (
        [
            f"control/config.yaml 第 3 行第 5 欄：生命體 HP 要在 80% 以上才能安息，"
            f"設成低於 {limit} 永遠收不回來；請改高或拿掉"
        ]
        if warned
        else []
    )


def test_the_names_of_the_permissions_are_those_of_the_game() -> None:
    source = Path(__file__).parents[4] / "ro_client/src/plugins/plugin_permissions.cpp"
    if not source.is_file():
        pytest.skip("no ro_client beside ro_agent")
    shown = dict(re.findall(r'\{"([a-z._]+)", "([^"]+)"\}', source.read_text(encoding="utf-8")))
    assert shown == LABELS


def test_the_steps_that_the_plan_comes_to_are_read_too(demo: JsonCatalog) -> None:
    """Only those of the jobs on the way: a mistake there would stop the run hours later."""
    way = {
        "archer": (routes.Stage(1, 99, "弓箭1", "", "a"), routes.Stage(99, 276, "弓箭2", "", "b")),
        "mage": (routes.Stage(1, 276, "魔法1", "", "c"),),
    }
    plan = replace(
        demo_profile(town_service={"enabled": False}, job_change=[{"to": "弓箭手"}]),
        training=routes.Training("全", None, {3: "archer", 2: "mage"}, way),
    )
    asked: list[str | None] = []

    class Loader:
        def load(self, name: str | None) -> LoadedProfile:
            asked.append(name)
            if name == "全＠弓箭2":
                raise ConfigError([Problem("補貨比保留多")])
            return plan

        def names(self) -> tuple[str, ...]:
            return ()

    assert validate_profile(Loader(), "全").ok
    told: list[tuple[int, int]] = []
    report = validate_profile(Loader(), "全", stages=True, progress=lambda done, of: told.append((done, of)))
    assert [str(problem) for problem in report.problems] == ["練到「弓箭2」時：補貨比保留多"]
    assert asked == ["全", "全", "全＠弓箭1", "全＠弓箭2"]
    assert told == [(0, 2), (1, 2)]
