"""A plan in one file, and the folder of plans beside the program."""

from __future__ import annotations

from pathlib import Path

import pytest
from settings_folders import PRESETS, Files, Folders

from ro_agent import home
from ro_agent.config import reference
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.models import ConfigFile, PlanFile, Settings
from ro_agent.config.profile import ConfigError, LoadedProfile

ONE = """# 我的方案
mode: active
includes: [jobs/bow_ranged.yaml]
goal: { job_level: 40 }

items:
  default_excess: keep
monsters:
  rules:
    波利: { policy: ignore }
"""


class Plans(Folders):
    def __init__(self, root: Path) -> None:
        super().__init__(root)
        self.home = home.Home(root / "game" / "ro-agent")
        self.plans = self.home.plans
        self.plans.mkdir(parents=True)

    def plan(self, name: str, text: str) -> Path:
        (path := self.plans / name).write_text(text, encoding="utf-8", newline="\n")
        return path

    def real(self) -> FileProfileLoader:
        return FileProfileLoader(PRESETS, self.own, JsonCatalog.demo(), self.plans)

    def wrong(self, name: str) -> list[str]:
        with pytest.raises(ConfigError) as caught:
            self.real().load(name)
        return [str(problem) for problem in caught.value.problems]


@pytest.fixture
def plans(tmp_path: Path) -> Plans:
    return Plans(tmp_path)


def values(profile: LoadedProfile) -> dict[str, object]:
    settings: dict[str, object] = profile.settings.model_dump(mode="json")
    return settings


def test_one_file_means_the_same_as_a_folder_of_files(plans: Plans) -> None:
    plans.plan("一個.yaml", ONE)
    top = ONE.partition("items:")[0]
    files: Files = {
        "profiles/三個/config.yaml": top,
        "profiles/三個/items.yaml": "default_excess: keep\n",
        "profiles/三個/monsters.yaml": "rules:\n  波利: { policy: ignore }\n",
    }
    plans.write(files)
    loader = plans.real()
    assert loader.own_names() == ("一個", "三個")
    one, three = loader.load("一個"), loader.load("三個")
    assert values(one) == values(three)
    assert one.settings.items.default_excess == "keep" and one.settings.config.goal.job_level == 40


def test_a_mistake_is_told_with_its_line_in_the_one_file(plans: Plans) -> None:
    plans.plan("錯.yaml", ONE.replace("default_excess: keep", "default_exces: keep").replace("40", "多"))
    wrong = plans.wrong("錯")
    assert len(wrong) == 2
    assert any("方案/錯.yaml 第 4 行" in row for row in wrong)
    assert any("方案/錯.yaml 第 7 行" in row and "default_excess" in row for row in wrong)
    plans.plan("清單.yaml", "items: [箭矢]\n")
    assert any("往右縮排" in row for row in plans.wrong("清單"))
    plans.plan("怪欄位.yaml", "config: { mode: active }\n")
    assert any("不認得的欄位" in row for row in plans.wrong("怪欄位"))


def test_the_folder_beside_the_program_comes_first(plans: Plans) -> None:
    plans.write(
        {"profiles/弓手/config.yaml": "goal: { job_level: 1 }\n", "profiles/舊的/config.yaml": "mode: active\n"}
    )
    plans.plan("弓手.yaml", "goal: { job_level: 2 }\n")
    loader = plans.real()
    assert loader.own_names() == ("弓手", "舊的")
    loaded = loader.load("弓手")
    assert loaded.settings.config.goal.job_level == 2
    assert any("有兩個「弓手」" in str(problem) for problem in loaded.warnings)
    assert loader.load("舊的").settings.config.mode == "active"


def test_a_folder_with_only_an_account_is_no_plan(plans: Plans) -> None:
    plans.write({"profiles/弓手/secrets.local.yaml": 'user: "a"\n'})
    assert plans.real().own_names() == ()
    plans.plan("弓手.yaml", "mode: active\n")
    loaded = plans.real().load("弓手")
    assert loaded.settings.config.mode == "active" and not any("有兩個" in str(p) for p in loaded.warnings)


def test_what_is_no_plan_is_not_listed(plans: Plans) -> None:
    for name in (".new-1.yaml", "secrets.local.yaml", "讀我.txt"):
        plans.plan(name, "x")
    assert plans.real().own_names() == ()


def test_a_plan_may_not_lead_out_of_its_folder(plans: Plans, tmp_path: Path) -> None:
    (outside := tmp_path / "外面.yaml").write_text("mode: active\n", encoding="utf-8")
    try:
        (plans.plans / "連結.yaml").symlink_to(outside)
    except OSError:
        pytest.skip("this user may not make links")
    assert any("設定資料夾外面" in row for row in plans.wrong("連結"))


def test_the_names_of_the_files_are_no_fields_of_the_config() -> None:
    """Or one of them would hide the other in a plan of one file."""
    assert not set(ConfigFile.model_fields) & set(Settings.model_fields)
    assert set(PlanFile.model_fields) == set(ConfigFile.model_fields) | (set(Settings.model_fields) - {"config"})


# --- the folder itself -----------------------------------------------------------------------------


def test_every_template_is_a_plan_without_mistakes(plans: Plans) -> None:
    home.prepare(plans.home, PRESETS, renew=True)
    # What there is to choose from is no plan (test_reference.py).
    options = plans.home.templates / reference.NAME
    assert "$schema=../program/ro-agent/schemas/settings." in options.read_text(encoding="utf-8").splitlines()[0]
    made = sorted(path for path in plans.home.templates.glob("*.yaml") if path.name != reference.NAME)
    assert len(made) == len(list(PRESETS.glob("jobs/*.yaml"))) + len(list(PRESETS.glob("profiles/*.yaml")))
    for path in made:
        # The one thing a healer's plan cannot do without.
        text = path.read_text(encoding="utf-8").replace('leader_name: ""', 'leader_name: "隊長"')
        plans.plan(path.name, text)
    loader = plans.real()
    assert set(loader.own_names()) == {path.stem for path in made}
    for path in made:
        assert "$schema=../program/ro-agent/schemas/plan." in path.read_text(encoding="utf-8").splitlines()[0]
        profile = loader.load(path.stem)
        config = profile.settings.config
        assert config.lock_map.map or config.party_follow.enabled, path.stem


def test_a_template_of_a_job_fights_as_the_job_does(plans: Plans) -> None:
    text = next(
        text for name, text in home.templates(PRESETS).items() if name.startswith("弓箭手-") and "保持距離" in name
    )
    plans.plan("弓.yaml", text)
    loader = plans.real()
    ours, theirs = loader.load("弓").settings.config, loader.load("bow_ranged").settings.config
    assert ours.attack_skills == theirs.attack_skills and ours.buffs == theirs.buffs


def test_only_a_new_version_renews_the_templates(plans: Plans) -> None:
    home.prepare(plans.home, PRESETS, renew=False)
    template = plans.home.templates / "新手練功.yaml"
    template.write_text("mine", encoding="utf-8")
    home.prepare(plans.home, PRESETS, renew=False)
    assert template.read_text(encoding="utf-8") == "mine"
    home.prepare(plans.home, PRESETS, renew=True)
    assert template.read_text(encoding="utf-8") != "mine"
