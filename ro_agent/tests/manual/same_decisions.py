"""Does the program still decide the same? The old version and this one play the same made-up worlds, and the first
frame in which they differ is printed. For refactoring: tests say whether the result is right, this says whether
anything at all has changed. README.md has the commands.

Exit code 0: the same everywhere. 1: a difference. 2: some world could not be compared.

Nothing is kept in the repository to compare with, on purpose: it would have to be renewed with every wanted change.
"""

from __future__ import annotations

import argparse
import asyncio
import contextlib
import importlib
import io
import json
import os
import queue
import shutil
import subprocess
import sys
import tarfile
import tempfile
import threading
import time
import traceback
from collections.abc import Awaitable, Callable
from dataclasses import dataclass
from pathlib import Path
from typing import Any

HERE = Path(__file__).resolve()
# Below the folder of the program, in either version.
CODE = ("src", "tests/unit/engine", "tests/unit/mock", "tests/unit/town", "tests/unit/job_quest")
# What of this version the old one gets with --worlds-from-here: the made-up game and the helpers of the tests.
WORLDS = ("src/ro_agent/sources/mock*.py", "tests/unit/**/*.py")
# Standing still for so many steps, a run does not go on by itself any more.
STILL = 60
LEFTOVERS_AFTER_SEC = 6 * 3600.0
PREFIX = "same-decisions-"

# --- the worlds: played in a process of their own, with the code of one version ----------------------------------

Play = Callable[[int, Path], Awaitable[None]]


@dataclass(frozen=True)
class World:
    play: Play
    # Steps of 0.1 s in the made-up world: usually, and with --all. 0: only with --all.
    steps: int
    all_steps: int


async def on(controller: Any, steps: int) -> None:
    from ro_agent.engine.types import RunState

    still = 0
    for _ in range(steps):
        if not await controller.step():
            return
        view = controller.view()
        LINES.state(view.run_state.value, view.state_reason)
        if view.run_state is RunState.FAULTED:
            raise RuntimeError(view.state_reason)
        still = 0 if view.run_state is RunState.RUNNING else still + 1
        if still > STILL:
            return


async def started(controller: Any, steps: int) -> None:
    from ro_agent.engine.ports import Command, CommandKind

    await controller.start()
    controller.post(Command(CommandKind.START, None))
    await on(controller, steps)


def scenario(name: str) -> Play:
    async def play(steps: int, _folder: Path) -> None:
        from ro_agent.behavior.planner import RulePlanner
        from ro_agent.engine.controller import Controller
        from ro_agent.engine.types import Mode
        from ro_agent.sources.mock import MockSink, MockSource

        source = MockSource(name, seed=7)
        controller = Controller(
            source=source,
            sink=MockSink(source),
            planner=RulePlanner(),
            profile=source.profile,
            run_id="same",
            mode=Mode.ACTIVE,
        )
        await started(controller, steps)

    return play


async def steed(steps: int, _folder: Path) -> None:
    from test_town_steeds import CAVALIER, KNIGHT, RIDING, _peco, _rider
    from town_fakes import Town

    await started(Town(_rider(KNIGHT, {RIDING: 1, CAVALIER: 5}, _peco())).controller, steps)


async def full_bag(steps: int, _folder: Path) -> None:
    from test_town_survey import ITEMS, demo_profile
    from test_town_survey import full_bag as fill
    from town_fakes import Town

    town = await Town(profile=demo_profile(ITEMS)).begin()
    fill(town.world)
    await on(town.controller, steps)


async def band(steps: int, _folder: Path) -> None:
    from party_fakes import ACOLYTE, MAGE, SWORDMAN, Band

    together = await Band(劍客=SWORDMAN, 小華=ACOLYTE, 小美=MAGE).begin()
    for _ in range(steps):
        for town in together.towns.values():
            await on(town.controller, 1)


async def hunter(steps: int, folder: Path) -> None:
    from test_hunter_quest import Run, wants

    await started(Run(folder, wants(4002)).controller, steps)


async def task(steps: int, folder: Path) -> None:
    from test_exp_quests import Run

    await started(Run(folder).controller, steps)


async def lesson(steps: int, folder: Path) -> None:
    from test_lessons import Run

    await started(Run(folder).controller, steps)


def quest(file: str) -> Play:
    async def play(steps: int, folder: Path) -> None:
        from course_world import Run

        await started(Run(folder, file).controller, steps)

    return play


def worlds() -> dict[str, World]:
    from course_world import ready

    from ro_agent.sources.mock import BY_NAME

    fast = {"knight": 600, "assassin": 400, "priest": 400, "sage": 400}
    return {
        **{name: World(scenario(name), 400, 3_000) for name in BY_NAME},
        "steed": World(steed, 1_000, 3_000),
        "full-bag": World(full_bag, 1_500, 6_000),
        "band": World(band, 300, 3_000),
        "hunter": World(hunter, 500, 6_000),
        "exp-quest": World(task, 800, 8_000),
        "skill-quest": World(lesson, 500, 8_000),
        **{f"job-{file}": World(quest(file), fast.get(file, 0), 3_000) for file in ready()},
    }


class Lines:
    """Everything that is compared, one thing in each line."""

    def __init__(self) -> None:
        self.clear()

    def clear(self) -> None:
        self.found: list[str] = []
        self.now_ms = self.plans = 0
        self._last: dict[str, str] = {}

    def add(self, now_ms: int, what: str, **values: Any) -> None:
        self.now_ms = now_ms
        self.plans += what == "決定"
        self.found.append(json.dumps([now_ms, what, values], ensure_ascii=False, sort_keys=True, default=str))

    def once(self, what: str, value: str) -> None:
        """Only when it is another one than the last time: it is told in every frame."""
        if self._last.get(what) != value:
            self._last[what] = value
            self.add(self.now_ms, what, 內容=value)

    def state(self, state: str, reason: str) -> None:
        self.once("狀態", f"{state}：{reason}")


LINES = Lines()


def listen() -> None:
    """At the two doors that every decision goes through, whatever lies between them."""
    from ro_agent.behavior.planner import RulePlanner
    from ro_agent.sources.mock import MockSink

    plan, survey, submit = RulePlanner.plan, RulePlanner.survey, MockSink.submit

    def heard_plan(self: Any, context: Any) -> Any:
        found = plan(self, context)
        intent = found.intent
        LINES.add(
            found.now_ms,
            "決定",
            角色=context.frame.self.name,
            理由=found.reason,
            操作=intent and intent.kind.name,
            名稱=intent and intent.label,
            參數=intent and intent.args,
            先後=intent and str(intent.priority),
            期限=intent and intent.ttl_ms,
            花費=intent and intent.cost,
            略過=[f"{passed.label}：{passed.reason}" for passed in found.skipped],
            目標=found.target_key,
            停下=found.halt,
            換方案=found.profile,
            對帳=[list(pair) for pair in found.settled],
        )
        return found

    def heard_survey(self: Any, *args: Any, **more: Any) -> Any:
        found = survey(self, *args, **more)
        LINES.once("畫面", repr(found))
        return found

    async def heard_submit(self: Any, operation_id: str, intent: Any) -> Any:
        ticket = await submit(self, operation_id, intent)
        LINES.add(LINES.now_ms, "送出", 操作=intent.kind.name, 參數=intent.args, 結果=f"{ticket.state} {ticket.reason}")
        return ticket

    RulePlanner.plan = heard_plan  # type: ignore[method-assign]
    RulePlanner.survey = heard_survey  # type: ignore[method-assign]
    MockSink.submit = heard_submit  # type: ignore[method-assign]


def play_here(tree: Path, out: Path) -> None:
    """The child's side: which worlds there are, then one after the other as they are asked for on stdin."""
    asked: queue.SimpleQueue[dict[str, Any]] = queue.SimpleQueue()

    def hear() -> None:
        for line in sys.stdin:
            asked.put(json.loads(line))
        # Whoever started us is gone, however that came: so are we.
        os._exit(0)

    threading.Thread(target=hear, daemon=True).start()
    sys.path[:0] = [str(tree / part) for part in CODE]
    package = importlib.import_module("ro_agent")
    assert tree in Path(package.__file__ or "").resolve().parents, f"loaded the wrong version: {package.__file__}"
    listen()
    known = worlds()

    def tell(**what: Any) -> None:
        print(json.dumps(what, ensure_ascii=False), flush=True)

    tell(worlds={name: [world.steps, world.all_steps] for name, world in known.items()})
    while True:
        name, steps, at = (wanted := asked.get())["world"], wanted["steps"], wanted["at"]
        LINES.clear()
        began, broke = time.monotonic(), None
        folder = out / f"files-{at}"
        folder.mkdir()
        try:
            asyncio.run(known[name].play(steps, folder))
        except Exception as error:
            broke = "".join(traceback.format_exception(error)[-3:]).strip()
            LINES.add(LINES.now_ms, "中斷", 錯誤=f"{type(error).__name__}: {error}")
        file = out / f"{at}.jsonl"
        file.write_text("\n".join(LINES.found), encoding="utf-8")
        tell(world=name, file=str(file), plans=LINES.plans, sec=time.monotonic() - began, broke=broke)


# --- the two versions side by side -------------------------------------------------------------------------------


class Player:
    """A process that plays one world after the other in one version."""

    def __init__(self, tree: Path, out: Path) -> None:
        out.mkdir()
        # The same for both versions: a difference shall come from the code.
        own = {
            "PYTHONPATH": str(tree / "src"),
            "PYTHONHASHSEED": "0",
            "PYTHONUTF8": "1",
            "PYTHONDONTWRITEBYTECODE": "1",
        }
        self.errors = out / "errors.txt"
        self.worlds: dict[str, list[int]] | None = None
        self.busy = True
        self.told: queue.SimpleQueue[dict[str, Any]] = queue.SimpleQueue()
        with self.errors.open("w", encoding="utf-8") as errors:
            self.process = subprocess.Popen(
                [sys.executable, str(HERE), "--play", str(tree), "--out", str(out)],
                cwd=out,
                env={**os.environ, **own},
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=errors,
                text=True,
                encoding="utf-8",
            )
        self._reader = threading.Thread(target=self._read, daemon=True)
        self._reader.start()

    def _read(self) -> None:
        assert self.process.stdout is not None
        for line in self.process.stdout:
            self.told.put(json.loads(line))

    def play(self, world: str, steps: int, at: int) -> None:
        assert self.process.stdin is not None
        self.busy = True
        self.process.stdin.write(json.dumps({"world": world, "steps": steps, "at": at}) + "\n")
        self.process.stdin.flush()

    def end(self) -> None:
        if self.process.poll() is None:
            self.process.kill()
        self.process.wait()
        self._reader.join(10)
        for pipe in (self.process.stdin, self.process.stdout):
            if pipe is not None:
                with contextlib.suppress(OSError):
                    pipe.close()


class Version:
    """One version, at play in several processes."""

    def __init__(self, title: str, tree: Path, out: Path, players: int) -> None:
        self.title = title
        self.done: dict[str, dict[str, Any]] = {}
        self.worlds: dict[str, list[int]] | None = None
        self.players = [Player(tree, out.with_name(f"{out.name}-{n}")) for n in range(players)]
        self._waiting: list[tuple[str, int]] = []
        self._at = 0

    def wants(self, worlds: list[tuple[str, int]]) -> None:
        self._waiting = [(name, steps) for name, steps in worlds if name in (self.worlds or {})]

    def look(self) -> None:
        """Takes in what the players said, and gives them something to do."""
        for player in self.players:
            while not player.told.empty():
                told = player.told.get()
                player.busy = False
                self.worlds = self.worlds or told.get("worlds")
                if "world" in told:
                    self.done[told["world"]] = told
            if not player.busy and self._waiting:
                self._at += 1
                player.play(*self._waiting.pop(0), self._at)

    def why_dead(self) -> str | None:
        for player in self.players:
            if player.process.poll() is not None and player.told.empty():
                return f"{self.title} 沒有跑完：\n{player.errors.read_text(encoding='utf-8')[-3000:]}"
        return None

    def lines(self, world: str) -> list[str]:
        return Path(self.done[world]["file"]).read_text(encoding="utf-8").split("\n")

    def end(self) -> None:
        for player in self.players:
            player.end()


def short(line: str | None, other: str | None) -> list[str]:
    """What is in the line; of long values only those that the other line does not have."""
    if line is None:
        return ["（已經結束，沒有這一筆）"]
    now_ms, what, values = json.loads(line)
    others = json.loads(other)[2] if other is not None else {}
    said = [f"{now_ms / 1000:.1f} 秒　{what}"]
    for name, value in values.items():
        same = name in others and others[name] == value
        if same and name not in ("理由", "操作", "參數", "名稱"):
            continue
        if isinstance(value, list) and not same:
            rest = others.get(name)
            only = [each for each in value if not isinstance(rest, list) or each not in rest]
            value = only or value
        text = value if isinstance(value, str) else json.dumps(value, ensure_ascii=False)
        if len(text) > 400 and isinstance(others.get(name), str):
            # The part around the first letter that differs.
            at = next((i for i, (a, b) in enumerate(zip(text, others[name], strict=False)) if a != b), 0)
            text = f"…{text[max(0, at - 80) : at + 200]}…"
        said.append(f"{'　' if same else '≠'} {name}：{text[:600]}")
    return said


def compare(world: str, old: Version, new: Version) -> bool:
    """Prints a line about it, and the first difference."""
    a, b = old.lines(world), new.lines(world)
    plans, sec = new.done[world]["plans"], max(old.done[world]["sec"], new.done[world]["sec"])
    if a == b:
        print(f"相同　{world}（{plans} 次決定，{sec:.1f} 秒）", flush=True)
        return True
    at = next((i for i, (x, y) in enumerate(zip(a, b, strict=False)) if x != y), min(len(a), len(b)))
    x, y = (lines[at] if at < len(lines) else None for lines in (a, b))
    before = sum(json.loads(line)[1] == "決定" for line in a[:at])
    print(f"不同　{world}：前 {before} 次決定相同，之後第一個不同的是")
    for version, line, other in ((old, x, y), (new, y, x)):
        print(f"  {version.title}")
        for said in short(line, other):
            print(f"    {said}")
    sys.stdout.flush()
    return False


def side_by_side(old: Version, new: Version, asked: argparse.Namespace) -> int:
    """A world is compared as soon as both have played it, so that a difference shows early."""
    wanted: list[tuple[str, int]] | None = None
    compared: list[str] = []
    differ: list[str] = []
    failed = False
    while wanted is None or len(compared) < len(wanted):
        for version in (old, new):
            version.look()
            if why := version.why_dead():
                print(why)
                return 2
        if wanted is None:
            if old.worlds is None or new.worlds is None:
                time.sleep(0.05)
                continue
            names = asked.worlds or [n for n, (usual, _) in new.worlds.items() if usual or asked.all]
            for name in [name for name in names if name not in old.worlds or name not in new.worlds]:
                failed = True
                names.remove(name)
                print(f"沒有比 {name}：{'舊版' if name in new.worlds else '這裡'}沒有這個世界")
            steps = new.worlds
            wanted = [(name, steps[name][1] if asked.all else steps[name][0] or steps[name][1]) for name in names]
            old.wants(wanted)
            new.wants(wanted)
        for name in [name for name, _ in wanted if name in old.done and name in new.done and name not in compared]:
            compared.append(name)
            broke = [(v, v.done[name]) for v in (old, new) if v.done[name]["broke"] or not v.done[name]["plans"]]
            if not compare(name, old, new):
                differ.append(name)
            elif broke:
                failed = True
                print(f"　　　但這個世界沒有跑起來：{broke[0][1]['broke'] or '沒有做任何決定'}")
            if differ and not asked.go_on:
                print("找到差別就停了；要看完所有世界加 --go-on")
                return 1
        time.sleep(0.05)
    if differ:
        print(f"有差別：{'、'.join(differ)}")
        return 1
    if failed or not compared:
        print("沒有找到差別，但上面說的那些世界沒有比到")
        return 2
    print(f"{len(compared)} 個世界的決定完全相同")
    return 0


# --- the old version ---------------------------------------------------------------------------------------------


def git(tree: Path, *args: str) -> bytes:
    done = subprocess.run(["git", *args], cwd=tree, capture_output=True)
    if done.returncode:
        raise SystemExit(f"git {' '.join(args)}：{done.stderr.decode(errors='replace').strip()}")
    return done.stdout


def this_version() -> Path:
    """The program in whose worktree this was called, else the one this file belongs to."""
    top = subprocess.run(["git", "rev-parse", "--show-toplevel"], capture_output=True, text=True, encoding="utf-8")
    called = Path(top.stdout.strip()) / "ro_agent" if top.returncode == 0 else HERE
    return called.resolve() if (called / "src" / "ro_agent" / "behavior").is_dir() else HERE.parents[2]


def unpack(tree: Path, commit: str, into: Path) -> Path:
    """Only its files. Not ``git worktree``: that writes into the repository, which others use at the same time."""
    packed = git(tree.parent, "archive", "--format=tar", commit, "ro_agent")
    with tarfile.open(fileobj=io.BytesIO(packed)) as files:
        files.extractall(into, filter="data")
    return into / "ro_agent"


def take_worlds(new: Path, old: Path) -> None:
    for pattern in WORLDS:
        for file in new.glob(pattern):
            to = old / file.relative_to(new)
            to.parent.mkdir(parents=True, exist_ok=True)
            to.write_bytes(file.read_bytes())


def sweep(scratch: Path) -> None:
    """What an earlier call left behind that was killed before it could tidy up."""
    for left in scratch.glob(f"{PREFIX}*"):
        try:
            if time.time() - left.stat().st_mtime > LEFTOVERS_AFTER_SEC:
                shutil.rmtree(left, ignore_errors=True)
        except OSError:
            continue


def main() -> int:
    parser = argparse.ArgumentParser(description="比較兩個版本在同一批假世界裡的每一次決定")
    parser.add_argument("worlds", nargs="*", help="只比這些世界；不寫就是快的那一批")
    parser.add_argument("--against", default="HEAD", help="舊版的 commit（預設 HEAD，也就是比還沒 commit 的修改）")
    parser.add_argument("--all", action="store_true", help="所有世界，每個也跑比較久")
    parser.add_argument("--go-on", action="store_true", help="找到差別也繼續比其他世界")
    parser.add_argument("--players", type=int, default=2, help="每個版本用幾個程序同時跑（預設 2）")
    parser.add_argument("--worlds-from-here", action="store_true", help="舊版也用現在的假世界（假世界自己改過時）")
    parser.add_argument("--scratch", type=Path, help="暫存資料夾放哪裡（預設環境變數 S，再來是系統的暫存資料夾）")
    parser.add_argument("--play", type=Path, help=argparse.SUPPRESS)
    parser.add_argument("--out", type=Path, help=argparse.SUPPRESS)
    asked = parser.parse_args()
    if asked.play is not None:
        play_here(asked.play, asked.out)
        return 0
    began, new_tree = time.monotonic(), this_version()
    commit = git(new_tree, "rev-parse", "--verify", f"{asked.against}^{{commit}}").decode().strip()
    title = git(new_tree, "log", "-1", "--format=%h %s", commit).decode("utf-8").strip()
    scratch = asked.scratch or Path(os.environ.get("S") or tempfile.gettempdir())
    scratch.mkdir(parents=True, exist_ok=True)
    sweep(scratch)
    playing: list[Version] = []
    with tempfile.TemporaryDirectory(prefix=PREFIX, dir=scratch, ignore_cleanup_errors=True) as made:
        folder = Path(made).resolve()
        try:
            old_tree = unpack(new_tree, commit, folder / "old")
            if asked.worlds_from_here:
                take_worlds(new_tree, old_tree)
            print(f"舊：{title}\n新：{new_tree}", flush=True)
            for name, tree, out in (("舊版", old_tree, "old-out"), ("新版", new_tree, "new-out")):
                playing.append(Version(name, tree, folder / out, asked.players))
            code = side_by_side(playing[0], playing[1], asked)
        finally:
            for version in playing:
                version.end()
    print(f"花了 {time.monotonic() - began:.0f} 秒")
    return code


if __name__ == "__main__":
    raise SystemExit(main())
