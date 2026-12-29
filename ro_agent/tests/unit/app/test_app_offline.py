"""The real parts put together by app.py: 267 §7, the acceptance of v0.1 to v0.3. No game, no network."""

from __future__ import annotations

import functools
import json
import socket
from datetime import datetime
from pathlib import Path

import pytest

from ro_agent import app
from ro_agent.cli import main
from ro_agent.config.validate import validate_profile
from ro_agent.engine.ports import Command, CommandKind
from ro_agent.engine.types import ActionKind, Mode, RunState, TicketState
from ro_agent.sources.mock import SCENARIOS
from ro_agent.telemetry.format import FrameRecord, load_recording

ALL = [name for name, _ in SCENARIOS]
WHITE = 504
# The others are refused until the player names the leader (test_presets.py).
PLANS = [name for name in app.make_loader(app.Options()).names() if name not in ("組隊補師", "組隊輸出", "組隊補助")]
# So many tests look at the steps of the training, so that they can run beside each other.
SHARES = 4


@pytest.fixture(autouse=True)
def no_network(monkeypatch: pytest.MonkeyPatch) -> None:
    def never(*_: object, **__: object) -> None:
        raise AssertionError("a socket was connected")

    # Only connecting: the Windows event loop makes a socket pair of its own.
    for name in ("create_connection", "getaddrinfo"):
        monkeypatch.setattr(socket, name, never)


def call(*args: str) -> int:
    with pytest.raises(SystemExit) as ended:
        main(list(args))
    return int(ended.value.code or 0)


async def play(run: app.Run, steps: int, *commands: tuple[int, CommandKind, str | None]) -> None:
    await run.controller.start()
    run.controller.post(Command(CommandKind.START))
    for number in range(steps):
        for at, kind, arg in commands:
            if at == number:
                run.controller.post(Command(kind, arg))
        await run.controller.step()


async def test_the_first_acceptance_scene_of_267() -> None:
    run = app.make_mock(app.Options(scenario="low-hp"))
    control = run.controller
    await control.start()
    control.post(Command(CommandKind.START))
    while (view := control.view()).self is None or view.self.hp != 420:
        await control.step()
    assert view.mode is Mode.OBSERVE and view.decision is not None and view.decision.intent is not None
    assert view.decision.intent.kind is ActionKind.USE_ITEM
    assert "42%" in view.decision.reason and view.open_tickets == ()

    control.post(Command(CommandKind.SET_MODE, "active"))
    await control.step()
    seen = [control.view()]
    while any(t.kind is ActionKind.USE_ITEM for t in seen[-1].open_tickets):
        await control.step()
        seen.append(control.view())
    # Two decisions went by without an answer, and none of them drank again.
    assert len(seen) == 3
    tickets = [ticket for v in seen for ticket in (*v.open_tickets, *v.recent_tickets)]
    drinks = {ticket.operation_id for ticket in tickets if ticket.kind is ActionKind.USE_ITEM}
    assert len(drinks) == 1
    assert seen[-1].stats.items_used == {WHITE: 1}
    await control.shutdown()


async def test_stop_before_the_answer_keeps_the_books_but_not_the_task() -> None:
    run = app.make_mock(app.Options(scenario="low-hp", execute=True))
    control = run.controller
    await control.start()
    control.post(Command(CommandKind.START))
    while not any(t.kind is ActionKind.USE_ITEM for t in control.view().open_tickets):
        await control.step()
    control.post(Command(CommandKind.STOP))
    for _ in range(5):
        await control.step()
    view = control.view()
    assert view.run_state is RunState.READY and view.open_tickets == ()
    assert [t.state for t in view.recent_tickets if t.kind is ActionKind.USE_ITEM] == [TicketState.CONFIRMED]
    assert view.stats.items_used == {WHITE: 1}
    await control.shutdown()


async def test_paused_time_and_counts_stand_still() -> None:
    run = app.make_mock(app.Options(scenario="low-hp", execute=True))
    await play(run, 80, (60, CommandKind.PAUSE, None))
    before = run.controller.view()
    for _ in range(50):
        await run.controller.step()
    after = run.controller.view()
    assert after.run_state is RunState.PAUSED
    assert after.stats == before.stats and run.clock.now_ms() > 0
    await run.controller.shutdown()


@pytest.mark.parametrize("scenario", ALL)
@pytest.mark.parametrize("how", ["--execute", "--observe"])
def test_a_recording_replays_the_same(
    scenario: str, how: str, tmp_path: Path, capsys: pytest.CaptureFixture[str]
) -> None:
    file = tmp_path / "run.jsonl"
    assert call("--mock", "--headless", "--scenario", scenario, how, "--record", str(file)) == 0
    assert "已錄製" in capsys.readouterr().out
    assert call("--replay", str(file), "--headless") == 0
    assert "決策一致" in capsys.readouterr().out


async def test_a_replay_has_the_time_of_day_of_its_recording(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    file = tmp_path / "run.jsonl"
    monkeypatch.setattr(app, "local_minute", lambda: 754)
    run = app.make_mock(app.Options(scenario="town", execute=True, record=file))
    await play(run, 30)
    await run.controller.shutdown()
    monkeypatch.setattr(app, "local_minute", lambda: 3)
    frames = [record.frame for record in load_recording(file).records if isinstance(record, FrameRecord)]
    assert {frame.local_minute for frame in frames} == {754}
    assert (await app.replay_report(app.Options(replay=file))).ok


def test_the_time_of_day_is_the_players_own() -> None:
    before = datetime.now()
    assert app.local_minute() in {(t.weekday() * 24 + t.hour) * 60 + t.minute for t in (before, datetime.now())}


async def recorded_with_changes(file: Path, config: Path) -> None:
    """Everything a person can do on the screen, in one run."""
    run = app.make_mock(app.Options(scenario="low-hp", execute=True, record=file, config_dir=config, profile="mine"))
    await play(
        run,
        300,
        (20, CommandKind.SET_MODE, "observe"),
        (25, CommandKind.SET_MODE, "active"),
        (40, CommandKind.PAUSE, None),
        (45, CommandKind.START, None),
        (60, CommandKind.RELOAD, None),
        (80, CommandKind.SELECT_PROFILE, "bow_ranged"),
        (85, CommandKind.SET_MODE, "active"),
        (90, CommandKind.SELECT_PROFILE, "no such profile"),
        (120, CommandKind.SELECT_SCENARIO, "no-arrows"),
        (121, CommandKind.START, None),
        (180, CommandKind.STOP, None),
        (190, CommandKind.SELECT_PROFILE, "弓手練功（缺箭）"),
        (191, CommandKind.SET_MODE, "active"),
        (192, CommandKind.START, None),
        (220, CommandKind.SELECT_SCENARIO, "manual-takeover"),
        (221, CommandKind.START, None),
    )
    assert run.controller.view().run_state is not RunState.FAULTED
    await run.controller.shutdown()
    assert run.result().ok, run.result().lines


async def test_a_run_with_every_command_replays_the_same_with_and_without_a_screen(tmp_path: Path) -> None:
    mine = tmp_path / "config" / "profiles" / "mine"
    mine.mkdir(parents=True)
    (mine / "config.yaml").write_text("mode: active\nincludes: [jobs/bow_ranged.yaml]\n", encoding="utf-8")
    file = tmp_path / "run.jsonl"
    await recorded_with_changes(file, tmp_path / "config")

    headless = await app.replay_report(app.Options(replay=file))
    assert headless.ok, headless.lines

    # As the screen does: play, wait a little, play on.
    run = app.make_replay(app.Options(replay=file))
    await run.controller.start()
    run.controller.post(Command(CommandKind.START))
    number = 0
    while await run.controller.step():
        number += 1
        if number == 50:
            run.controller.post(Command(CommandKind.PAUSE))
            await run.controller.step()
            run.controller.post(Command(CommandKind.START))
    assert any("決策一致" in line.text for line in run.controller.view().log)
    await run.controller.shutdown()
    assert run.result() == headless


def test_a_changed_decision_is_found(tmp_path: Path, capsys: pytest.CaptureFixture[str]) -> None:
    file = tmp_path / "run.jsonl"
    assert call("--mock", "--headless", "--execute", "--max-frames", "60", "--record", str(file)) == 0
    text = file.read_text(encoding="utf-8")
    assert '"hp":420' in text
    file.write_text(text.replace('"hp":420', '"hp":900'), encoding="utf-8")
    capsys.readouterr()
    assert call("--replay", str(file), "--headless") == 1
    assert "決策不同" in capsys.readouterr().out


def test_a_broken_recording_is_refused(tmp_path: Path, capsys: pytest.CaptureFixture[str]) -> None:
    file = tmp_path / "x.jsonl"
    file.write_text("{}\n", encoding="utf-8")
    assert call("--replay", str(file), "--headless") == app.FAILED
    assert "第 1 行" in capsys.readouterr().err


async def test_settings_change_with_a_difference_and_bad_ones_are_kept_out(tmp_path: Path) -> None:
    """v0.2: potion threshold, SP reserve and skill order show their differences; a mistake names file and line."""
    mine = tmp_path / "profiles" / "mine"
    mine.mkdir(parents=True)
    file = mine / "config.yaml"

    def write(hp: str, sp: str, skills: tuple[str, str]) -> None:
        rows = "".join(f"  - {{ skill: {s}, use_learned_max: true, min_sp_after: {sp} }}\n" for s in skills)
        head = f"mode: observe\nrecovery_items:\n  - {{ item: 白色藥水, hp_below: {hp} }}\n"
        file.write_text(f"{head}attack_skills:\n{rows}", encoding="utf-8")

    write("45%", "20%", ("二連矢", "箭雨"))
    run = app.make_mock(app.Options(config_dir=tmp_path, profile="mine"))
    await play(run, 3)
    write("60%", "30%", ("箭雨", "二連矢"))
    run.controller.post(Command(CommandKind.RELOAD))
    await run.controller.step()
    changed = run.controller.view().config_diff
    text = " ".join(f"{d.path} {d.old} {d.new}" for d in changed)
    assert "45%" in text and "60%" in text and "20%" in text and "30%" in text
    assert any("attack_skills" in d.path for d in changed)

    write("160%", "30%", ("箭雨", "二連矢"))
    run.controller.post(Command(CommandKind.RELOAD))
    await run.controller.step()
    view = run.controller.view()
    assert any("config.yaml 第 3 行" in error for error in view.config_errors), view.config_errors
    assert view.profile_name == "mine" and view.run_state is RunState.RUNNING
    await run.controller.shutdown()


def test_the_demo_settings_can_be_chosen_again() -> None:
    names = app.make_mock(app.Options()).profiles()
    assert names[0] == "弓手練功" and "bow_ranged" in names


def test_a_new_player_gets_no_warning_and_one_who_changes_a_setting_without_effect_does(tmp_path: Path) -> None:
    assert "提醒：" not in app.validate(app.Options(config_dir=tmp_path)).lines
    assert not app.make_mock(app.Options()).controller.view().config_warnings
    (tmp_path / "control").mkdir()
    (tmp_path / "control/routing.yaml").write_text("avoid_maps: { prt_maze01: 10000 }\n", encoding="utf-8")
    lines = app.validate(app.Options(config_dir=tmp_path)).lines
    assert any("control/routing.yaml 第 1 行" in row and "遊戲客戶端決定" in row for row in lines), lines


async def _begins(name: str, scenario: str) -> None:
    run = app.make_mock(app.Options(scenario=scenario, profile=name, execute=True))
    await play(run, 60)
    assert run.controller.view().run_state is not RunState.FAULTED, run.controller.view().state_reason
    await run.controller.shutdown()


@pytest.mark.parametrize("name", PLANS)
async def test_every_shipped_job_validates_and_plays(name: str) -> None:
    found = validate_profile(app.make_loader(app.Options()), name)
    assert found.ok, found.problems
    # Nothing was changed, so there is nothing to be told about, but for names the small catalog here does not have.
    told = [str(problem) for problem in found.warnings if not problem.message.startswith("待查")]
    assert not told
    for scenario in ("low-hp", "party", "town"):
        await _begins(name, scenario)


@pytest.mark.parametrize("scenario", ALL)
async def test_the_plan_for_everybody_plays_every_scenario(scenario: str) -> None:
    await _begins("全自動", scenario)


@functools.cache
def _steps() -> dict[str, list[str]]:
    """Each step of the training that a shipped plan can come to, and its settings by each plan that has it."""
    loader, found = app.make_loader(app.Options()), dict[str, list[str]]()
    for name in PLANS:
        way = loader.load(name).training
        if way is not None and way.current is None:
            for step in {step.name for job in way.by_job for step in way.of_job(job)}:
                found.setdefault(step, []).append(way.profile_of(step))
    return found


@pytest.mark.parametrize("share", range(SHARES))
def test_every_step_of_the_training_can_be_loaded(share: int) -> None:
    """Each of them with one of its plans, and with another plan each time. All with all are four times as many."""
    loader, steps = app.make_loader(app.Options()), _steps()
    assert len(steps) > 400
    for number, (_, plans) in enumerate(sorted(steps.items())):
        if number % SHARES == share:
            loader.load(plans[number // SHARES % len(plans)])


async def test_forced_observe_never_sends_and_still_replays(tmp_path: Path) -> None:
    file = tmp_path / "run.jsonl"
    run = app.make_mock(app.Options(observe=True, record=file))
    await play(run, 80, (10, CommandKind.SET_MODE, "active"))
    assert run.controller.view().mode is Mode.OBSERVE and run.controller.view().recent_tickets == ()
    await run.controller.shutdown()
    assert (await app.replay_report(app.Options(replay=file))).ok


def test_nothing_is_written_unless_asked(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.chdir(tmp_path)
    assert call("--mock", "--headless", "--no-prefs", "--max-frames", "20") == 0
    assert list(tmp_path.iterdir()) == []


def test_unknown_scenario_and_two_modes_at_once(capsys: pytest.CaptureFixture[str]) -> None:
    assert call("--mock", "--headless", "--scenario", "nope") == app.USAGE
    assert "low-hp" in capsys.readouterr().err
    assert call("--mock", "--headless", "--execute", "--observe") == app.USAGE


def test_the_recording_header_tells_the_mode_that_was_used(tmp_path: Path) -> None:
    file = tmp_path / "run.jsonl"
    assert call("--mock", "--headless", "--execute", "--max-frames", "5", "--record", str(file)) == 0
    assert json.loads(file.read_text(encoding="utf-8").splitlines()[0])["mode"] == "active"


def shared_settings(folder: Path, hp: str) -> None:
    (folder / "control").mkdir(parents=True, exist_ok=True)
    text = f"mode: active\nrecovery_items:\n  - item: 白色藥水\n    hp_below: {hp}\n    cooldown_sec: 30\n"
    (folder / "control" / "config.yaml").write_text(text, encoding="utf-8")


async def test_shared_settings_without_a_profile_can_be_reloaded(tmp_path: Path) -> None:
    shared_settings(tmp_path, "45%")
    run = app.make_mock(app.Options(config_dir=tmp_path))
    await play(run, 3)
    shared_settings(tmp_path, "60%")
    run.controller.post(Command(CommandKind.RELOAD))
    await run.controller.step()
    view = run.controller.view()
    assert view.config_errors == () and [d.new for d in view.config_diff] == ["60%"]
    assert view.profile_name in run.profiles()
    await run.controller.shutdown()


async def test_a_pause_does_not_shorten_a_potion_cooldown(tmp_path: Path) -> None:
    shared_settings(tmp_path, "99%")
    run = app.make_mock(app.Options(config_dir=tmp_path))
    # Paused between the first potion and its answer.
    await play(run, 60, (1, CommandKind.PAUSE, None), (6, CommandKind.START, None))
    assert run.controller.view().stats.items_used == {WHITE: 1}
    assert run.controller.view().item_names[WHITE] == "白色藥水"
    await run.controller.shutdown()


async def test_new_settings_that_wait_are_told_as_waiting(tmp_path: Path) -> None:
    shared_settings(tmp_path, "99%")
    run = app.make_mock(app.Options(config_dir=tmp_path))
    await play(run, 1)
    assert run.controller.view().open_tickets
    shared_settings(tmp_path, "98%")
    run.controller.post(Command(CommandKind.RELOAD))
    await run.controller.step()
    view = run.controller.view()
    assert view.config_held is not None and view.config_diff == ()
    for _ in range(3):
        await run.controller.step()
    view = run.controller.view()
    assert view.config_held is None and [d.new for d in view.config_diff] == ["98%"]
    await run.controller.shutdown()


async def test_switching_scenario_with_a_potion_on_its_way_replays_the_same(tmp_path: Path) -> None:
    file = tmp_path / "run.jsonl"
    run = app.make_mock(app.Options(execute=True, record=file))
    switch = (31, CommandKind.SELECT_SCENARIO, "low-hp")
    await play(run, 31)
    assert any(t.kind is ActionKind.USE_ITEM for t in run.controller.view().open_tickets)
    for step in range(31, 80):
        if step == switch[0]:
            run.controller.post(Command(switch[1], switch[2]))
            run.controller.post(Command(CommandKind.START))
        await run.controller.step()
    await run.controller.shutdown()
    report = await app.replay_report(app.Options(replay=file))
    assert report.ok, report.lines


async def test_commands_given_one_by_one_while_stopped_replay_the_same(tmp_path: Path) -> None:
    for name, mode in (("a", "active"), ("b", "observe")):
        folder = tmp_path / "profiles" / name
        folder.mkdir(parents=True)
        (folder / "config.yaml").write_text(f"mode: {mode}\n", encoding="utf-8")
    file = tmp_path / "run.jsonl"
    run = app.make_mock(app.Options(config_dir=tmp_path, profile="a", record=file))
    control = run.controller
    await control.start()
    for kind, arg in (
        (CommandKind.SELECT_PROFILE, "b"),
        (CommandKind.SET_MODE, "active"),
        (CommandKind.RELOAD, None),
        (CommandKind.START, None),
    ):
        control.post(Command(kind, arg))
        await control.step()
    for _ in range(40):
        await control.step()
    assert control.view().mode is Mode.ACTIVE and control.view().recent_tickets
    await control.shutdown()
    report = await app.replay_report(app.Options(replay=file))
    assert report.ok, report.lines


async def test_leaving_a_replay_early_still_tells_of_differences(tmp_path: Path) -> None:
    file = tmp_path / "run.jsonl"
    assert call_ok(file)

    async def leave_after(frames: int) -> app.Report:
        run = app.make_replay(app.Options(replay=file))
        await run.controller.start()
        run.controller.post(Command(CommandKind.START))
        for _ in range(frames):
            await run.controller.step()
        run.controller.post(Command(CommandKind.STOP))
        await run.controller.step()
        assert run.controller.view().state_reason == "重播已停止"
        await run.controller.shutdown()
        return run.result()

    assert (await leave_after(45)).ok
    file.write_text(file.read_text(encoding="utf-8").replace('"hp":420', '"hp":900'), encoding="utf-8")
    assert not (await leave_after(45)).ok
    assert (await leave_after(10)).ok


def call_ok(file: Path) -> bool:
    import subprocess
    import sys

    args = [sys.executable, "-m", "ro_agent", "--mock", "--headless", "--execute", "--max-frames", "60"]
    return subprocess.run([*args, "--record", str(file)], capture_output=True, timeout=60).returncode == 0


def test_a_number_the_offline_tables_do_not_know_only_means_that_number(tmp_path: Path) -> None:
    (tmp_path / "control").mkdir()
    rows = 'ignore_list: ["狼 #1013", "1014"]\n'
    (tmp_path / "control" / "monsters.yaml").write_text(rows, encoding="utf-8")
    names = app.make_loader(app.Options(config_dir=tmp_path)).load(None).names
    assert names.matches("monster", "狼 #1013", 1013) is True
    assert names.matches("monster", "狼 #1013", 1002) is False
    assert names.matches("monster", "1014", 1002) is False
    assert any("狼" in row for row in app.validate(app.Options(config_dir=tmp_path)).lines)


async def test_f7_twice_in_a_row_is_back_where_it_was() -> None:
    from ro_agent.ui.dashboard import AgentConsole
    from ro_agent.ui.runner import RealTime, Runner

    run = app.make_mock(app.Options())
    # No step comes in between: the view cannot show the first press yet.
    screen = AgentConsole(Runner(run.controller, RealTime(0.5)), profiles=run.profiles, scenarios=run.scenarios)
    async with screen.run_test(size=(100, 32)) as pilot:
        await pilot.pause(0.1)
        screen.action_toggle_mode()
        screen.action_toggle_mode()
        await pilot.pause(0.7)
        assert run.controller.view().mode is Mode.OBSERVE
        screen.action_toggle_mode()
        await pilot.pause(0.7)
        assert run.controller.view().mode is Mode.ACTIVE
