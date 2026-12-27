"""The built program itself, in a place it was not built in. Build it first, then:

RO_AGENT_RELEASE=OUT/ro-agent uv run pytest tests/release
"""

from __future__ import annotations

import asyncio
import json
import os
import subprocess
import sys
from pathlib import Path

import pytest
import release

from ro_agent.home import Home

RELEASE = os.environ.get("RO_AGENT_RELEASE")
PROGRAM = "ro_agent.exe" if sys.platform == "win32" else "ro_agent"

pytestmark = pytest.mark.skipif(RELEASE is None, reason="RO_AGENT_RELEASE is not set")

MINE = """\
plans:
  我的 方案:
    mode: observe  # 我的註解
"""


@pytest.fixture(scope="module")
def home(tmp_path_factory: pytest.TempPathFactory) -> Home:
    """The whole folder with the player's files in it."""
    assert RELEASE is not None
    home = Home(tmp_path_factory.mktemp("release") / "中文 路徑 with spaces")
    release.install(Path(RELEASE), home.folder)
    home.settings.write_text(MINE, encoding="utf-8")
    home.records.mkdir()
    (home.records / "preferences.ini").write_text("Audio.BGM.play=true\n", encoding="utf-8")
    return home


def run(home: Home, elsewhere: Path, *args: str, stdin: bytes = b"") -> subprocess.CompletedProcess[bytes]:
    # Nothing of the Python that runs the tests, neither on the path nor in the environment.
    kept = ("SYSTEMROOT", "TEMP", "TMP", "USERPROFILE", "HOME", "LANG")
    environment = {name: os.environ[name] for name in kept if name in os.environ} | {"APPDATA": str(elsewhere)}
    outside = elsewhere / "別的 資料夾"
    outside.mkdir(exist_ok=True)
    command = [str(home.plugins / "ro-agent" / PROGRAM), *args]
    return subprocess.run(command, input=stdin, capture_output=True, cwd=outside, env=environment, timeout=90)


def contents(*folders: Path) -> dict[Path, bytes]:
    return {path: path.read_bytes() for folder in folders for path in release.files_in(folder).values()}


def test_offline_commands_work_and_write_nothing(home: Home, tmp_path: Path) -> None:
    (tmp_path / "舊設定").mkdir()
    old = str(tmp_path / "舊設定")
    before = contents(home.folder, tmp_path)
    for code, args in (
        (0, ("--help",)),
        (0, ("--mock", "--headless", "--max-frames", "20")),
        (0, ("--mock", "--headless", "--max-frames", "5", "--profile", "我的 方案")),
        (0, ("--validate", "--profile", "bow_ranged")),
        (0, ("--validate", "--profile", "我的 方案")),
        (1, ("--validate", "--profile", "我的 方案", "--config-dir", old)),
        (1, ("--validate", "--profile", "no-such")),
        (2, ("--mock",)),
    ):
        assert run(home, tmp_path, *args).returncode == code, args
    assert contents(home.folder, tmp_path) == before
    assert release.differences(home.plugins / "ro-agent") == ([], [])


def test_records_and_replays_with_a_chinese_path(home: Home, tmp_path: Path) -> None:
    file = tmp_path / "錄製 檔.jsonl"
    made = run(home, tmp_path, "--mock", "--headless", "--max-frames", "30", "--execute", "--record", str(file))
    assert made.returncode == 0 and file.is_file()
    assert run(home, tmp_path, "--replay", str(file), "--headless").returncode == 0


@pytest.mark.parametrize("line", [b"", b"{}\n", b'{"port":1,"token":"tok-SECRET"}\n'])
def test_started_by_a_client_that_is_not_there(home: Home, tmp_path: Path, line: bytes) -> None:
    before = contents(home.folder, tmp_path)
    done = run(home, tmp_path, "--host-stdin", stdin=line)
    said = done.stdout + done.stderr
    assert done.returncode == 3
    assert b"SECRET" not in said and b"ModuleNotFound" not in said
    assert contents(home.folder, tmp_path) == before


async def test_a_whole_run_on_a_client(home: Home, tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.syspath_prepend(str(Path(__file__).parents[1] / "ipc"))
    fake_host, demo_names = pytest.importorskip("fake_host"), pytest.importorskip("demo_names")
    async with fake_host.FakeHost() as host:
        host.names = demo_names.DemoNames()
        host.hello_extra = {"configDir": str(tmp_path / "config"), "stateDir": str(home.records / "state")}
        info = host.info()
        line = json.dumps({"port": info.port, "token": info.token}).encode() + b"\n"
        work = asyncio.create_task(
            asyncio.to_thread(run, home, tmp_path, "--host-stdin", "--profile", "我的 方案", stdin=line)
        )
        async with asyncio.timeout(60):
            while not host.panels.get("main", {}).get("rows") and not work.done():  # noqa: ASYNC110 (it lies in the host)
                await asyncio.sleep(0.05)
        if not work.done():
            host.shutdown()
        done = await work
    # The client keeps what we print in its log, which is UTF-8 whatever the system speaks.
    said = (done.stdout + done.stderr).decode("utf-8")
    assert "遊戲要求外掛結束" in said
    assert done.returncode == 0, said
    assert info.token not in said
    assert home.settings.read_text(encoding="utf-8") == MINE


def test_the_folder_is_complete(home: Home) -> None:
    folder = home.plugins / "ro-agent"
    manifest = json.loads((folder / "plugin.json").read_text(encoding="utf-8"))
    assert (folder / manifest["executable"]["windows" if sys.platform == "win32" else "linux"]).is_file()
    assert manifest["version"].count(".") == 2
    assert (folder / "presets" / "control").is_dir() and any((folder / "schemas").glob("*.json"))
    notice = (folder / "NOTICE.txt").read_text(encoding="utf-8")
    for package in ("Python", "textual", "pydantic", "ruamel.yaml", "PyInstaller"):
        assert f"{package} " in notice and (folder / "licenses" / f"{package}.txt").stat().st_size > 200
    # The Python that uv installs says nothing of the libraries it brings, but these want their notice kept.
    libraries = (folder / "licenses" / "Python-libraries.txt").read_text(encoding="utf-8")
    assert "Apache License" in libraries and "OpenSSL" in libraries and "\nlibffi\n" in libraries
    assert "licenses/Python-libraries.txt" in notice


@pytest.mark.skipif(sys.platform != "win32", reason="only Windows has them")
def test_nothing_of_windows_itself_is_in_it(home: Home) -> None:
    # PyInstaller takes these from whatever program of the building machine has them in its folder.
    names = [path.name.lower() for path in (home.plugins / "ro-agent").rglob("*.dll")]
    assert "python312.dll" in names
    assert not [name for name in names if name.startswith("api-ms-win-") or name == "ucrtbase.dll"]
