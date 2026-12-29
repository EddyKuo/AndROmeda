from __future__ import annotations

import itertools
import json
import re
import shutil
import sys
from pathlib import Path

import build
import pytest
import release
from release import PLUGIN_ID, ReleaseError, differences, install, roll_back

from ro_agent import PLUGIN_ID as INSIDE
from ro_agent.behavior.login import ALL
from ro_agent.config import needs, reference
from ro_agent.home import README, STARTER, Home, prepare

PRESETS = Path(__file__).parents[2] / "presets"
# What install makes itself, beside the program.
OURS = {README, STARTER} if sys.platform == "win32" else {README}


def make_release(folder: Path, version: str, **files: str) -> Path:
    plugin = folder / PLUGIN_ID
    contents = {"ro_agent.exe": f"program {version}", "plugin.json": "{}", "presets/control/config.yaml": "a: 1\n"}
    contents["presets/profiles/新手.yaml"] = f"# {version}\n"
    for name, text in (contents | files).items():
        (plugin / name).parent.mkdir(parents=True, exist_ok=True)
        (plugin / name).write_text(text, encoding="utf-8")
    release.write_list(plugin, version)
    return plugin


def snapshot(folder: Path) -> dict[str, bytes]:
    return {name: path.read_bytes() for name, path in release.files_in(folder).items()}


def players(home: Home) -> dict[str, bytes]:
    """All that is not the program's to change."""
    ours = ("program/", "範本/", *OURS)
    return {name: data for name, data in snapshot(home.folder).items() if not name.startswith(ours)}


@pytest.fixture
def home(tmp_path: Path) -> Home:
    """Where the folder is to be. Nothing is there yet."""
    return Home(tmp_path / "遊戲 資料夾" / PLUGIN_ID)


@pytest.fixture
def used(tmp_path: Path, home: Home) -> Home:
    """Installed and played with. The ends of lines and the encoding are the player's too."""
    install(make_release(tmp_path / "used", "1.0.0"), home.folder)
    for name, data in {
        "設定.yaml": "client: D:\\遊戲\\ro_client.exe\nserver: 127.0.0.1:6900\r\n".encode(),
        "方案/我的 方案.yaml": "mode: active  # 我的註解\n".encode(),
        "方案/舊的/config.yaml": "mode: observe".encode("utf-8-sig"),
        "帳號/共用.yaml": b"user: tester\npassword: hunter2\n",
        "紀錄/plugins/ro-agent/state/start.json": b"{}",
        "紀錄/preferences.ini": b"Audio.BGM.play=true\r\n",
        "我的筆記.txt": b"\xff\x00",
    }.items():
        (home.folder / name).parent.mkdir(parents=True, exist_ok=True)
        (home.folder / name).write_bytes(data)
    return home


def test_clean_install(tmp_path: Path, home: Home) -> None:
    new = make_release(tmp_path / "1", "1.0.0")
    assert install(new, home.folder) == []
    there = home.plugins / PLUGIN_ID
    assert snapshot(there) == snapshot(new) and differences(there) == ([], [])
    assert [p.name for p in home.plugins.iterdir()] == [PLUGIN_ID]
    assert {p.name for p in home.folder.iterdir()} == {"program", "設定.yaml", "範本", *OURS}
    assert not home.plans.exists()
    assert {p.name for p in home.templates.iterdir()} == {"新手.yaml", reference.NAME}


def test_an_empty_folder_will_do(tmp_path: Path, home: Home) -> None:
    home.folder.mkdir(parents=True)
    install(make_release(tmp_path / "1", "1.0.0"), home.folder)
    assert home.settings.is_file()


def test_what_is_the_players_stays_as_it_is(tmp_path: Path, used: Home) -> None:
    before = players(used)
    assert len(before) == 7
    template = used.templates / "新手.yaml"
    template.write_text("改過\n", encoding="utf-8")
    (used.templates / "我抄的.yaml").write_text("a: 1\n", encoding="utf-8")
    (used.folder / README).unlink()
    install(make_release(tmp_path / "2", "2.0.0"), used.folder)
    assert players(used) == before
    assert template.read_text(encoding="utf-8") == "# 2.0.0\n" and (used.folder / README).is_file()
    # The templates go with the program that reads them.
    for version in ("1.0.0", "2.0.0"):
        roll_back(used.folder)
        assert players(used) == before
        assert template.read_text(encoding="utf-8") == f"# {version}\n"
    assert (used.templates / "我抄的.yaml").is_file()


def test_upgrade_keeps_what_the_player_put_into_the_program(tmp_path: Path, home: Home) -> None:
    install(make_release(tmp_path / "1", "1.0.0", **{"_internal/old.dll": "x"}), home.folder)
    there = home.plugins / PLUGIN_ID
    (there / "control").mkdir()
    (there / "control" / "我的 設定.yaml").write_text("mode: active\n", encoding="utf-8")
    (there / "presets/control/config.yaml").write_text("a: 2\n", encoding="utf-8")
    old = snapshot(there)
    told = install(make_release(tmp_path / "2", "2.0.0"), home.folder)
    assert (there / "ro_agent.exe").read_text(encoding="utf-8") == "program 2.0.0"
    assert (there / "control" / "我的 設定.yaml").read_text(encoding="utf-8") == "mode: active\n"
    # Nothing of the old program is left between the new files.
    assert not (there / "_internal/old.dll").exists()
    assert differences(there) == ([], ["control/我的 設定.yaml"])
    assert len(told) == 2 and "presets/control/config.yaml" in told[1]
    assert snapshot(home.plugins / ".previous" / PLUGIN_ID) == old


def test_rollback_brings_the_version_before_back(tmp_path: Path, home: Home) -> None:
    with pytest.raises(ReleaseError, match="沒有前一版"):
        roll_back(home.folder)
    assert not home.folder.exists()
    for number in ("1", "2", "3"):
        install(make_release(tmp_path / number, f"{number}.0.0"), home.folder)
    before = snapshot(home.folder)
    program = home.plugins / PLUGIN_ID / "ro_agent.exe"
    roll_back(home.folder)
    assert program.read_text(encoding="utf-8") == "program 2.0.0"
    roll_back(home.folder)
    assert snapshot(home.folder) == before
    assert sorted(p.name for p in home.plugins.iterdir()) == [".previous", PLUGIN_ID]
    # The client looks for plugin.json one folder deep, so it never takes the old version for a plugin.
    assert [p.parent.name for p in home.plugins.glob("*/plugin.json")] == [PLUGIN_ID]


def test_a_program_that_runs_is_not_half_replaced(tmp_path: Path, used: Home, monkeypatch: pytest.MonkeyPatch) -> None:
    install(make_release(tmp_path / "2", "2.0.0"), used.folder)
    before = snapshot(used.folder)
    there = used.plugins / PLUGIN_ID
    real = Path.replace

    def replace(self: Path, target: Path) -> Path:
        if self == there:
            raise PermissionError(13, "使用中")
        return real(self, target)

    newest = make_release(tmp_path / "3", "3.0.0")
    monkeypatch.setattr(Path, "replace", replace)
    with pytest.raises(ReleaseError, match="先關閉遊戲"):
        install(newest, used.folder)
    assert snapshot(used.folder) == before
    with pytest.raises(ReleaseError, match="先關閉遊戲"):
        roll_back(used.folder)
    assert snapshot(used.folder) == before


def refuses(monkeypatch: pytest.MonkeyPatch, *turns: int) -> None:
    """Windows says no to these renames, counted from 1, as when a virus scanner looks at the folder."""
    real, count = Path.replace, itertools.count(1)

    def replace(self: Path, target: Path) -> Path:
        if next(count) in turns:
            raise PermissionError(13, "存取被拒")
        return real(self, target)

    monkeypatch.setattr(Path, "replace", replace)


def versions(home: Home) -> list[str]:
    """Those that are there, wherever they lie."""
    return sorted(path.read_text(encoding="utf-8")[-5:] for path in home.plugins.rglob("ro_agent.exe"))


@pytest.mark.parametrize("turn", [1, 2, 3])
def test_a_rollback_that_is_refused_changes_nothing(
    tmp_path: Path, home: Home, monkeypatch: pytest.MonkeyPatch, turn: int
) -> None:
    for number in ("1", "2"):
        install(make_release(tmp_path / number, f"{number}.0.0"), home.folder)
    before = snapshot(home.folder)
    with monkeypatch.context() as patch:
        refuses(patch, turn)
        with pytest.raises(ReleaseError, match="先關閉遊戲"):
            roll_back(home.folder)
    assert snapshot(home.folder) == before
    roll_back(home.folder)
    assert (home.plugins / PLUGIN_ID / "ro_agent.exe").read_text(encoding="utf-8") == "program 1.0.0"


def test_the_only_version_is_never_deleted(tmp_path: Path, home: Home, monkeypatch: pytest.MonkeyPatch) -> None:
    for number in ("1", "2"):
        install(make_release(tmp_path / number, f"{number}.0.0"), home.folder)
    there = home.plugins / PLUGIN_ID
    # What is left when an install was ended in the middle.
    shutil.rmtree(there)
    with monkeypatch.context() as patch:
        refuses(patch, 1)
        with pytest.raises(ReleaseError, match="先關閉遊戲"):
            roll_back(home.folder)
    assert versions(home) == ["1.0.0"]
    roll_back(home.folder)
    assert (there / "ro_agent.exe").read_text(encoding="utf-8") == "program 1.0.0"


@pytest.mark.parametrize("turns", [(2, 3), (3, 4), (3, 5)])
def test_what_cannot_be_put_back_is_named_and_kept(
    tmp_path: Path, home: Home, monkeypatch: pytest.MonkeyPatch, turns: tuple[int, ...]
) -> None:
    for number in ("1", "2"):
        install(make_release(tmp_path / number, f"{number}.0.0"), home.folder)
    refuses(monkeypatch, *turns)
    with pytest.raises(ReleaseError, match="沒有刪掉任何東西") as caught:
        roll_back(home.folder)
    assert versions(home) == ["1.0.0", "2.0.0"]
    assert str(home.plugins / ".previous") in str(caught.value)


def test_a_first_install_that_is_refused_is_told_in_words(
    tmp_path: Path, home: Home, monkeypatch: pytest.MonkeyPatch
) -> None:
    new = make_release(tmp_path / "1", "1.0.0")
    with monkeypatch.context() as patch:
        refuses(patch, 1)
        with pytest.raises(ReleaseError, match="先關閉遊戲"):
            install(new, home.folder)
    assert install(new, home.folder) == []


def test_a_first_install_that_failed_can_be_done_again(
    tmp_path: Path, home: Home, monkeypatch: pytest.MonkeyPatch
) -> None:
    new = make_release(tmp_path / "1", "1.0.0")

    def copytree(source: Path, target: Path) -> None:
        target.mkdir(parents=True)
        raise OSError(28, "磁碟已滿")

    with monkeypatch.context() as patch:
        patch.setattr(shutil, "copytree", copytree)
        with pytest.raises(OSError, match="磁碟已滿"):
            install(new, home.folder)
    assert install(new, home.folder) == []


def test_a_template_that_cannot_be_written_is_told(tmp_path: Path, used: Home) -> None:
    (used.templates / "新手.yaml").unlink()
    (used.templates / "新手.yaml").mkdir()
    before = players(used)
    with pytest.raises(ReleaseError, match=r"程式已經換好，但寫不進 .*新手\.yaml"):
        install(make_release(tmp_path / "2", "2.0.0"), used.folder)
    assert players(used) == before
    assert (used.plugins / PLUGIN_ID / "ro_agent.exe").read_text(encoding="utf-8") == "program 2.0.0"


def test_a_broken_release_is_refused(tmp_path: Path, used: Home) -> None:
    new = make_release(tmp_path / "2", "2.0.0")
    (new / "ro_agent.exe").write_text("cut", encoding="utf-8")
    before = snapshot(used.folder)
    with pytest.raises(ReleaseError, match=r"不完整：ro_agent\.exe"):
        install(new, used.folder)
    with pytest.raises(ReleaseError, match="不是完整的"):
        install(used.folder, used.folder)
    # Neither into itself nor out of the place it goes to.
    with pytest.raises(ReleaseError, match="互相包含"):
        install(used.plugins / PLUGIN_ID, used.folder)
    whole = make_release(tmp_path / "3", "3.0.0")
    with pytest.raises(ReleaseError, match="互相包含"):
        install(whole, whole / "裡面")
    assert snapshot(used.folder) == before and differences(whole) == ([], [])


def test_somebody_elses_folder_is_refused(tmp_path: Path, home: Home) -> None:
    new = make_release(tmp_path / "1", "1.0.0")
    # The folder of the game, which older versions were installed into.
    game = home.folder.parent
    (game / "plugins" / PLUGIN_ID).mkdir(parents=True)
    (game / "ro_client.exe").write_text("client", encoding="utf-8")
    before = sorted(game.rglob("*"))
    for folder in (game, game / "ro_client.exe"):
        with pytest.raises(ReleaseError, match="不是 ro-agent 資料夾"):
            install(new, folder)
    with pytest.raises(ReleaseError, match="沒有前一版"):
        roll_back(game)
    assert sorted(game.rglob("*")) == before
    # A program folder that is not from a release of ours is somebody else's work.
    own = home.plugins / PLUGIN_ID / "plugin.json"
    own.parent.mkdir(parents=True)
    own.write_text("mine", encoding="utf-8")
    with pytest.raises(ReleaseError, match="不是完整的"):
        install(new, home.folder)
    assert snapshot(home.folder) == {"program/ro-agent/plugin.json": b"mine"}


def test_the_zip_is_a_whole_folder_to_start_from(tmp_path: Path) -> None:
    new = tmp_path / "out" / PLUGIN_ID
    shutil.copytree(PRESETS, new / "presets")
    make_release(tmp_path / "out", build.version())
    file = build.zip_home(new)
    assert file == tmp_path / "out" / f"{PLUGIN_ID}-{build.version()}.zip"
    # Nothing it worked with is left behind.
    assert sorted(p.name for p in file.parent.iterdir()) == [PLUGIN_ID, file.name]
    shutil.unpack_archive(file, tmp_path / "玩家 的")
    assert [p.name for p in (tmp_path / "玩家 的").iterdir()] == [PLUGIN_ID]
    home = Home(tmp_path / "玩家 的" / PLUGIN_ID)
    # Neither accounts nor records.
    assert {p.name for p in home.folder.iterdir()} == {"program", "設定.yaml", "範本", *OURS}
    assert snapshot(home.plugins / PLUGIN_ID) == snapshot(new) and not home.plans.exists()
    fresh = Home(tmp_path / "fresh")
    prepare(fresh, PRESETS, renew=True)
    made, wanted = snapshot(home.templates), snapshot(fresh.templates)
    # What holds when nothing is written is another thing here: make_release wrote a config.yaml of its own.
    assert made.pop(reference.NAME) and wanted.pop(reference.NAME)
    assert made.items() >= wanted.items()
    # Players update from an unpacked one as well.
    assert install(home.plugins / PLUGIN_ID, fresh.folder) == []


def test_the_manifest_asks_for_all_that_the_settings_can_need() -> None:
    manifest = json.loads((Path(release.__file__).parent / "plugin.json").read_text(encoding="utf-8"))
    assert manifest["id"] == PLUGIN_ID == INSIDE
    assert manifest["args"] == ["--host-stdin"]
    assert manifest["default_enabled"] is False and manifest["default_mode"] == "observe"
    must, may = manifest["permissions"], manifest["optional_permissions"]
    newer = manifest["newer_permissions"]
    asked = {*must, *may, *newer}
    assert len(asked) == len(must) + len(may) + len(newer)
    source = Path(needs.__file__).read_text(encoding="utf-8")
    needed = set(re.findall(r'"((?:act|read|query|control)\.[a-z_.]+)"', source))
    assert needed and needed <= asked and asked >= ALL
    # Whatever sends something is for the player to allow one by one.
    assert not [name for name in must if name.startswith(("act.", "control."))]
