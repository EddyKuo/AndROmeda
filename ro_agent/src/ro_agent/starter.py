"""The start menu behind ``--start`` and start-agent.cmd: from a double click to a character that plays.

It asks for what is missing, writes the player's own files once, and then starts the same run as ``--launch`` and
``--attach``. It gives no permission: the client asks for that, unless the player chooses otherwise for this one start.
"""

from __future__ import annotations

import contextlib
import getpass
import hashlib
import json
import os
import re
import sys
import time
from collections.abc import Callable, Iterator, Sequence
from dataclasses import dataclass, field
from pathlib import Path
from typing import IO, Any, Protocol, runtime_checkable

from ro_agent import connect, launch, policy
from ro_agent.app import FAILED, OK, Options, Refused, RunFailed, make_loader, shipped
from ro_agent.config import maps
from ro_agent.config.credentials import (
    ENVIRONMENT,
    FILE_NAME,
    Credentials,
    load_credentials,
    save_credentials,
)
from ro_agent.config.private_file import is_private
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.validate import ValidationReport, validate_profile
from ro_agent.connect import ConnectError, Instance
from ro_agent.home import Home, SettingsFile, prepare, show, whole
from ro_agent.live import AGAIN, BAD_SETTINGS, LiveOptions
from ro_agent.rules import job_tree
from ro_agent.starter_help import (
    ACCOUNT,
    CONFIRM,
    FIRST_QUESTION,
    MENU,
    RISKY,
    SETTING,
    SPENDING,
    SPENDING_LIMIT,
    advice_for,
    everything,
)
from ro_agent.ui.text import clean

# After the game has crashed: the wait before it is started anew, the last one for all that follow. A run that has gone
# on for this long counts as a sound one, and the waits begin from the first again.
AGAIN_SEC, SOUND_SEC = (15, 30, 60, 120, 300), 600
DEFAULT_SERVER = "127.0.0.1:6900"
# Marks the lines of a shipped profile that a player has to look at.
MARK = "# ←"


# To become as a novice, and what one is made as.
_FIRST = [job for job in job_tree.JOBS if job.tier == job_tree.FIRST and job.job_level]
_BORN = [job for job in job_tree.JOBS if job.tier == job_tree.FIRST and not job.job_level]


def _all_the_way(job: job_tree.Job) -> tuple[str, ...]:
    way = job_tree.way(job.name)
    return way if way[0] != job.name and job_tree.before(way[0]) & job_tree.YOUNG else (job.after[0], *way)


class Cancelled(Exception):
    """The player went back. Nothing is wrong."""


class Talk(Protocol):
    def say(self, text: str = "") -> None: ...

    def ask(self, prompt: str) -> str:
        """Raises Cancelled when there is nobody to answer any more."""
        ...

    def secret(self, prompt: str) -> str:
        """The same, without showing what is typed."""
        ...


@runtime_checkable
class Chooser(Talk, Protocol):
    """A talk with a screen, which can do better than numbers to type."""

    def choose(self, prompt: str, rows: Sequence[str], back: str) -> int | None:
        """The place of the row, counted from 0; None for none of them, which ``back`` tells in words."""
        ...

    def wait(self, words: str) -> None:
        """Until the player has read what was said."""
        ...


class Terminal:
    """``there``: somebody sits at a terminal. Without that every question ends the start with what to do instead."""

    def __init__(self, there: bool) -> None:
        self._there = there

    def say(self, text: str = "") -> None:
        for row in text.splitlines() or [""]:
            words = row.lstrip()
            # A path or a list of names may be long; nothing of it may be cut off.
            print(row[: len(row) - len(words)] + clean(words, 4000), flush=True)

    def ask(self, prompt: str) -> str:
        return self._answer(input, prompt)

    def secret(self, prompt: str) -> str:
        return self._answer(getpass.getpass, prompt)

    def _answer(self, read: Callable[[str], str], prompt: str) -> str:
        if not self._there:
            raise Refused(f"這裡沒有終端機，不能問「{prompt.strip(' ：')}」。請先開「開始.cmd」設定好這個方案")
        try:
            return read(prompt).strip()
        except EOFError:
            raise Cancelled from None


@dataclass(frozen=True, slots=True)
class StartOptions:
    """What was typed after ``--start``."""

    # None: show the menu.
    plan: str | None = None
    character: str | None = None
    observe: bool = False
    allow_active: bool = False
    record: bool = False
    config_dir: Path | None = None
    # The folder with all that is the player's. None: the program lies somewhere else.
    home: Home | None = None
    client: Path | None = None
    plugin_dir: Path | None = None


Run = Callable[[LiveOptions], int]


@dataclass(slots=True)
class Choices:
    """What the menu remembers in the plugin's state folder. No account, and never a permission."""

    path: Path
    data: dict[str, Any] = field(default_factory=dict)

    @classmethod
    def read(cls, path: Path) -> Choices:
        try:
            data = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            data = {}
        return cls(path, data if isinstance(data, dict) else {})

    def get(self, name: str, plan: str | None = None) -> Any:
        """The plan's own choice, or else the one for all."""
        plans = self.data.get("plans")
        own = plans.get(plan) if isinstance(plans, dict) and plan is not None else None
        return own[name] if isinstance(own, dict) and name in own else self.data.get(name)

    def put(self, name: str, value: Any, plan: str | None = None) -> None:
        place = self.data if plan is None else self.data.setdefault("plans", {}).setdefault(plan, {})
        place[name] = value
        self.path.parent.mkdir(parents=True, exist_ok=True)
        new = self.path.with_suffix(f".{os.getpid()}.tmp")
        new.write_text(json.dumps(self.data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8", newline="\n")
        new.replace(self.path)


class Claim:
    """One run for one plan or character. The system lets go of it when the process ends, however it ends."""

    def __init__(self, folder: Path, what: str) -> None:
        # Names can hold what a file name cannot.
        self._path = folder / f"{hashlib.sha256(what.encode()).hexdigest()[:24]}.lock"
        self._file: IO[bytes] | None = None

    def take(self) -> bool:
        self._path.parent.mkdir(parents=True, exist_ok=True)
        file = self._path.open("ab")
        try:
            _lock(file)
        except OSError:
            file.close()
            return False
        self._file = file
        return True

    def drop(self) -> None:
        if self._file is not None:
            self._file.close()
            self._file = None


def _lock(file: IO[bytes]) -> None:
    if sys.platform == "win32":
        import msvcrt

        file.seek(0)
        msvcrt.locking(file.fileno(), msvcrt.LK_NBLCK, 1)
    else:
        import fcntl

        fcntl.flock(file.fileno(), fcntl.LOCK_EX | fcntl.LOCK_NB)


def parse_server(text: str) -> tuple[str, int]:
    """``host`` or ``host:port``. Raises ValueError with what to tell the player."""
    host, colon, number = text.strip().rpartition(":")
    if not colon:
        host, number = number, DEFAULT_SERVER.rpartition(":")[2]
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9.-]*", host):
        raise ValueError("位址只能有英文、數字、點和減號，例如 127.0.0.1:6900")
    if not number.isdecimal() or not 0 < int(number) < 65536:
        raise ValueError("冒號後面的連接埠要是 1 到 65535 的數字，例如 127.0.0.1:6900")
    return host, int(number)


def split_words(text: str) -> list[str]:
    """Like a command line, but a backslash is only a backslash."""
    return [quoted or plain for quoted, plain in re.findall(r'"([^"]*)"|(\S+)', text)]


def _elsewhere(text: str, old: str, new: str) -> str:
    """Another hunting map: the cells written for the old one mean nothing there. Without any it looks around by
    itself."""
    out, dropping = [], False
    for row in text.replace(f"  map: {old}", f"  map: {json.dumps(new)}", 1).splitlines(keepends=True):
        if re.match(r"  (center|radius|waypoints|retreat_point):", row):
            dropping = True
        elif dropping and not re.match(r"    |  \]", row):
            dropping = False
        if not dropping:
            out.append(row)
    return "".join(out)


def _told(name: str, about: str) -> str:
    return f"{name}\n{about}" if about else name


def window_name(plan: str) -> str:
    """The plan's name as ``--instance`` takes it."""
    name = re.sub(r"[^\w .-]", "-", plan)[:40].strip(" .")
    return name if re.match(r"[\w-]", name) else f"-{name}"[:40].strip(" .")


_SAME_PLAN = (
    "這個方案只會普攻，新職業的技能點也不會用。"
    "要用新職業的技能，先建立另一個方案，再到這個方案的 job_change 加上 then。"
)


class Starter:
    def __init__(self, options: StartOptions, talk: Talk, run: Run, program: Path) -> None:
        self._options, self._talk, self._run, self._program = options, talk, run, program
        self._root = connect.settings_root()
        own = self._root / "plugins" / launch.PLUGIN_ID
        self._presets = shipped("presets")
        self._home = home = options.home
        # One or the other: the settings folder, or our own with everything in it.
        config = options.config_dir or own / "config"
        self._config = None if home else config
        self._plans = home.plans if home else config / "profiles"
        self._choices: Choices | SettingsFile
        # 設定.yaml, where there is a home.
        self._book: SettingsFile | None = None
        if home:
            prepare(home, self._presets, renew=False)
            self._choices = self._book = SettingsFile(home)
        else:
            self._choices = Choices.read(own / "state" / "start.json")

    # --- the menu ------------------------------------------------------------------------------

    @property
    def first_plan(self) -> str:
        """What 設定.yaml wants to be started without a question."""
        return self._book.start if self._book else ""

    def menu(self, first: str = "") -> int:
        """``first``: begin with this plan, and show the menu when it has ended."""
        if first:
            self._talk.say(f"設定.yaml 的 start 寫的是「{first}」，直接開始。")
            with contextlib.suppress(Cancelled):
                self._tell_problems(lambda: self._play_now(first))
        entries: tuple[tuple[str, Callable[[], object]], ...] = (
            (MENU[0], self._play),
            (MENU[1], self._attach_any),
            (MENU[2], lambda: self._play(observe=True)),
            (MENU[3], self._check),
            (MENU[4], self._settings),
            (MENU[5], self._open_settings),
            (MENU[6], lambda: self._talk.say(everything())),
        )
        while True:
            try:
                chosen = self._choose_entry([text for text, _ in entries])
            except Cancelled:
                return OK
            with contextlib.suppress(Cancelled):
                self._tell_problems(entries[chosen][1])

    def _choose_entry(self, rows: Sequence[str]) -> int:
        if isinstance(self._talk, Chooser):
            return self._choose("要做什麼？", rows, back="離開")
        self._talk.say("\nRO 自動遊玩助手\n")
        self._list(rows)
        self._talk.say("  0. 離開\n")
        return self._number("要做什麼？", len(rows)) - 1

    def direct(self, plan: str) -> int:
        """For ``start-agent.cmd PLAN``: no menu, and problems are the caller's to tell."""
        return self.play(self._own_plan(plan), observe=self._options.observe, allow=self._options.allow_active)

    def _tell_problems(self, work: Callable[[], object]) -> None:
        try:
            work()
            return
        except ConfigError as error:
            text = f"設定有誤：\n{error}"
        except (Refused, ConnectError, RunFailed, OSError) as error:
            text = str(error)
        self._talk.say(f"\n{text}")
        for advice in advice_for(text):
            self._talk.say(f"→ {advice}")
        self._wait("按 Enter 回選單")

    def _number(self, prompt: str, highest: int) -> int:
        """1 to ``highest``. 0, or nothing, goes back."""
        while True:
            answer = self._talk.ask(f"{prompt}（輸入數字，0 或 Enter 返回）")
            if answer in ("", "0"):
                raise Cancelled
            if answer.isdecimal() and 1 <= int(answer) <= highest:
                return int(answer)
            self._talk.say(f"請輸入 0 到 {highest} 的數字。")

    def _list(self, rows: Sequence[str]) -> None:
        """The first line of a row is its name; the others tell what it does."""
        for number, row in enumerate(rows, 1):
            name, *about = row.splitlines()
            self._talk.say(f"  {number}. {name}")
            for line in about:
                self._talk.say(f"       {line}")

    def _wait(self, words: str) -> None:
        if isinstance(self._talk, Chooser):
            self._talk.wait(words)
        else:
            self._talk.ask(f"\n{words}")

    def _choose(self, prompt: str, rows: Sequence[str], back: str = "返回") -> int:
        if isinstance(self._talk, Chooser):
            if (at := self._talk.choose(prompt, rows, back)) is None:
                raise Cancelled
            return at
        self._list(rows)
        return self._number(prompt, len(rows)) - 1

    def _pick(self, prompt: str, rows: Sequence[str], nothing: str) -> int | None:
        """Like ``_choose``, but nothing is an answer too: ``nothing`` tells what it means."""
        if isinstance(self._talk, Chooser):
            # It must be seen that this is a choice, too.
            at = self._talk.choose(prompt, (*rows, nothing), nothing)
            return None if at == len(rows) else at
        self._list(rows)
        while answer := self._talk.ask(f"{prompt}（輸入數字，Enter＝{nothing}）"):
            if answer.isdecimal() and 1 <= int(answer) <= len(rows):
                return int(answer) - 1
            self._talk.say(f"請輸入 1 到 {len(rows)} 的數字，或直接按 Enter。")
        return None

    # --- plans ---------------------------------------------------------------------------------

    def _loader(self) -> Any:
        if self._home:
            home, client = self._home, self._known_client()
            return make_loader(Options(plans_dir=home.plans, book_file=home.settings, client=client))
        return make_loader(Options(config_dir=self._config, client=self._known_client()))

    def _own_names(self) -> tuple[str, ...]:
        names: tuple[str, ...] = self._loader().own_names()
        return names

    def _shipped_names(self) -> tuple[str, ...]:
        names: tuple[str, ...] = self._loader().shipped_names()
        return names

    def _choose_plan(self) -> str:
        own, ready = self._own_names(), self._shipped_names()
        self._talk.say("\n要用哪個方案？")
        self._talk.say("前面是你自己的方案，選了就用；「從範本建立」會先問幾個問題，幫你做一個新的。\n")
        rows = [_told(name, self._about_own(name)) for name in own]
        rows += [_told(f"從範本建立「{name}」", self._about(name)) for name in ready]
        at = self._choose("方案", rows)
        return own[at] if at < len(own) else self._create(ready[at - len(own)])

    def _about(self, name: str) -> str:
        """The line at the top of a shipped profile: ``# <name>：<what it does>``."""
        text = (self._presets / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
        found = re.search(rf"^# {re.escape(name)}：(.+)$", text, re.MULTILINE)
        return found[1] if found else ""

    def _about_own(self, name: str) -> str:
        """The first words that the player's plan begins with, if it has any."""
        file = self._plans / f"{name}.yaml"
        with contextlib.suppress(OSError, UnicodeDecodeError):
            rows = [row.strip() for _, row in self._book.rows_of(name)[1:]] if self._book else []
            for row in rows or file.read_text(encoding="utf-8-sig").splitlines():
                words = row.lstrip("# ").strip()
                if not row.startswith("#"):
                    break
                if words.strip("=-") and not words.startswith("yaml-language-server"):
                    return re.sub(r"^[^：]{1,20}：", "", words)
        return ""

    def _own_plan(self, name: str) -> str:
        """``name`` as it is, or a plan of the player's made from the shipped one of that name."""
        if name in self._own_names() or name not in self._shipped_names():
            return name
        self._talk.say(f"第一次用「{name}」，先建立你自己的一份。")
        return self._create(name, ask_name=False)

    def _create(self, template: str, *, ask_name: bool = True) -> str:
        name = template
        while ask_name or name in self._own_names():
            name = self._talk.ask(f"方案要叫什麼？（Enter＝{template}）") or template
            if name in self._own_names():
                self._talk.say(f"已經有「{name}」了，請換一個名稱。")
            elif name.strip(" .") != name or re.search(r'[/\\:*?"<>|]', name):
                self._talk.say('名稱不能有 / \\ : * ? " < > |，前後也不能是空白或點。')
            else:
                break
        character = self._options.character or self._talk.ask("角色名稱：")
        if not character:
            raise Cancelled
        makes = self._yes(f"帳號裡沒有「{character}」的話，要幫你建立這個角色嗎？")
        text = (self._presets / "profiles" / f"{template}.yaml").read_text(encoding="utf-8")
        values = {"name": character, "create_if_missing": makes}
        if re.search(r"^\s+leader_name:", text, re.MULTILINE):
            values["leader_name"] = self._talk.ask("隊長的角色名稱：")
            if not values["leader_name"]:
                raise Cancelled
        text = self._ask_marked(text)
        if self._book:
            self._book.add_plan(name, self._chapter(text, values))
            self._talk.say(f"\n已建立方案「{name}」，寫在 {self._book.path} 的 plans 下面。")
            self._show_marked(self._book.rows_of(name))
            return name
        file = self._plans / f"{name}.yaml"
        self._plans.mkdir(parents=True, exist_ok=True)
        # Made aside, so that a plan is there whole or not at all. The dot keeps it out of the list.
        made = file.with_name(f".new-{os.getpid()}.yaml")
        try:
            made.write_text(self._personal(text, values), encoding="utf-8", newline="\n")
            made.replace(file)
        finally:
            made.unlink(missing_ok=True)
        self._talk.say(f"\n已建立方案「{name}」：{file}")
        self._show_marked(list(enumerate(file.read_text(encoding="utf-8").splitlines(), 1)))
        return name

    def _ask_marked(self, text: str) -> str:
        """The marked lines that are not only a name: the job and where to hunt."""
        if (job := re.search(rf"^includes: \[jobs/(\w+)\.yaml\](?=.*{MARK})", text, re.MULTILINE)) is not None:
            heals = "party_follow:" in text
            jobs = [(path, body) for path, body in self._jobs() if not heals or "\nparty_skills:" in body]
            self._talk.say("\n角色是什麼職業？名稱是這一系的轉職順序，選包含你目前職業的那一行。")
            chosen = jobs[self._choose("職業", [body.splitlines()[2].lstrip("# ") for _, body in jobs])][0]
            text = text.replace(f"jobs/{job[1]}.yaml", f"jobs/{chosen.name}", 1)
        if (line := re.search(rf"^job_change: \[\](?=.*{MARK})", text, re.MULTILINE)) is not None:
            names = [job.name for job in _FIRST]
            self._talk.say(
                "\nJob 練到 10 級後（跆拳還要 Base 20，槍手 30，超級初學者 45），要自動去轉職嗎？轉了不能復原。"
            )
            if (at := self._pick("轉成哪個？", names, "不轉，練到 10 級就停")) is not None:
                change = {"to": names[at], **self._then()}
                # Without the warper there the way is walked all the same.
                new = f"job_change: [{json.dumps(change, ensure_ascii=False)}]\nserver_features: {{ tw_warper: true }}"
                text = text.replace(line[0], new, 1)
        if (line := re.search(rf'^job_change: ""(?=.*{MARK})', text, re.MULTILINE)) is not None:
            text = text.replace(line[0], f"job_change: {self._ask_last_job() or json.dumps('')}", 1)
        if (route := re.search(rf"^route: (\w+)(?=.*{MARK})", text, re.MULTILINE)) is not None:
            text = text.replace(route[0], f"route: {self._ask_ground()}", 1)
        if (area := re.search(rf"^  map: (\S+)(?=.*{MARK})", text, re.MULTILINE)) is not None:
            while True:
                answer = self._talk.ask(f"要在哪張地圖練功？（地圖代號，遊戲裡打 /where 看得到，Enter＝{area[1]}）")
                if not answer or re.fullmatch(r"(?=.*[a-z])[a-z0-9_@-]+", answer):
                    break
                self._talk.say("地圖代號只有小寫英文、數字和底線，不能只有數字，例如 moc_fild01。")
            if answer and answer != area[1]:
                text = _elsewhere(text, area[1], answer)
                if (ground := maps.read(self._presets).known.get(answer)) is not None:
                    text = re.sub(r"^home: \w+", f"home: {ground.home}", text, count=1, flags=re.MULTILINE)
                    self._talk.say("範本的路線是舊地圖的，已經換成走遍新地圖。")
                elif "teleport_search:" not in text:
                    self._talk.say(
                        "範本的路線是舊地圖的，已經拿掉，會在走進地圖的地方附近打怪。"
                        "想打別的位置，在方案的 lock_map 寫 center、radius 和 waypoints。"
                    )
        return text

    def _ask_last_job(self) -> str:
        """The end of the way; empty: no change of job."""
        self._talk.say("\n要當什麼職業？中途的每一次轉職和轉生都會自己去做。轉了不能復原。")
        begins = [*_FIRST, *_BORN]
        at = self._pick("從哪個職業開始？", [job.name for job in begins], "不轉職")
        if at is None:
            return ""
        first = begins[at]
        ends = [job for job in job_tree.JOBS if job.tier == job_tree.FOURTH and first.name in _all_the_way(job)]
        self._talk.say("\n要練到哪裡？")
        rows = [" → ".join(_all_the_way(job)) for job in ends]
        rows += [f"只轉{first.name}，之後一直練下去"] if first in _FIRST else []
        chosen = self._choose("路線", rows)
        return ends[chosen].name if chosen < len(ends) else first.name

    def _ask_ground(self) -> str:
        scripts = maps.read(self._presets).scripts
        self._talk.say("\n要待在哪張地圖？等級是建議，寫了就會一直待在那裡。別的地圖之後可以自己改代號。")
        rows = [f"{g.low}–{g.high} 級　{g.title}（{g.map}）　{g.purpose}　適合：{'、'.join(g.who)}" for g in scripts]
        return scripts[self._choose("地圖", rows)].map

    def _then(self) -> dict[str, str]:
        own = self._own_names()
        if not own:
            self._talk.say(f"轉職後會繼續用這個方案。{_SAME_PLAN}")
            return {}
        self._talk.say("\n轉職後要改用哪個方案？")
        at = self._pick("改用哪個？", own, "繼續用這一個")
        if at is None:
            self._talk.say(_SAME_PLAN)
            return {}
        return {"then": own[at]}

    def _jobs(self) -> list[tuple[Path, str]]:
        """By their titles, so that the ways on from one first job stand together."""
        read = [(path, path.read_text(encoding="utf-8")) for path in (self._presets / "jobs").glob("*.yaml")]
        return sorted(read, key=lambda job: job[1].splitlines()[2])

    def _personal(self, text: str, values: dict[str, Any]) -> str:
        for key, value in values.items():
            new = json.dumps(value, ensure_ascii=False)
            text, count = re.subn(
                rf"^(\s+{key}: )(\"\"|false)( *)(?=#|$)",
                lambda found, new=new: f"{found[1]}{new}  ",  # type: ignore[misc]
                text,
                count=1,
                flags=re.MULTILINE,
            )
            assert count == 1, f"the shipped profile has no line for {key}"
        # The editor finds the schema from the player's folder too.
        schemas = (self._presets.parent / "schemas").as_uri()
        return re.sub(r"\$schema=\S*/schemas/", lambda _: f"$schema={schemas}/", text, count=1)

    def _chapter(self, text: str, values: dict[str, Any]) -> str:
        # The one file names its own schema.
        return whole(self._personal(text, values), self._presets).partition("\n")[2]

    def _show_marked(self, rows: Sequence[tuple[int, str]]) -> None:
        self._talk.say("用記事本就能改，這幾行請看一下：")
        for number, row in rows:
            if MARK in row and not row.lstrip().startswith("#"):
                self._talk.say(f"  第 {number} 行　{row.strip()}")

    def _yes(self, prompt: str) -> bool:
        if isinstance(self._talk, Chooser):
            return self._talk.choose(prompt, ("要", "不要"), "不要") == 0
        return self._talk.ask(f"{prompt}（y＝要，Enter＝不要）").lower() in ("y", "yes", "要", "是")

    def _report(self, name: str, *, stages: bool = False) -> ValidationReport:
        return validate_profile(self._loader(), name, stages=stages)

    def _loaded(self, name: str, *, stages: bool = False) -> LoadedProfile:
        """Before the game is opened: a mistake in a file is found here already."""
        report = self._report(name, stages=stages)
        if report.profile is None:
            raise ConfigError(report.problems)
        return report.profile

    def _check(self) -> None:
        own = self._own_names()
        if not own:
            self._talk.say("你還沒有方案。先選「開始玩」建立一個。")
            return
        self._talk.say("\n要檢查哪個方案？")
        name = own[self._choose("方案", own)]
        profile = self._loaded(name, stages=True)
        self._talk.say(f"\n「{name}」的設定正確。")
        for problem in profile.warnings:
            # Names are looked up again in the game, which knows all of them.
            if not problem.message.startswith("待查"):
                self._talk.say(f"  提醒：{problem}")
        character = profile.settings.config.character.name
        self._talk.say(f"  角色：{character or '還沒寫，開始時會問'}")
        self._talk.say(f"  伺服器：{self._choices.get('server', name) or '還沒設定，開始時會問'}")
        self._talk.say(f"  帳號：{self._account_place(name) or '還沒設定，開始時會問'}")
        self._wait("按 Enter 回選單")

    def _open_settings(self) -> None:
        if self._book:
            self._talk.say(f"設定都在：{self._book.path}")
            show(self._book.path)
            return
        self._plans.mkdir(parents=True, exist_ok=True)
        self._talk.say(f"方案都在：{self._plans}")
        show(self._plans)

    # --- server, account, game -----------------------------------------------------------------

    def _settings(self) -> None:
        own = self._own_names()
        self._talk.say("\n要改哪個方案的？")
        shared = "全部方案共用\n每個方案都用這裡的值。只有一個帳號、一個伺服器時選這個就好"
        at = self._choose("方案", (shared, *(f"{name}\n只改這一個方案，會蓋過共用的值" for name in own)))
        plan = None if at == 0 else own[at - 1]
        # Until the player goes back: a new plan needs more than one of these.
        while True:
            self._change_one(plan)

    def _change_one(self, plan: str | None) -> None:
        self._talk.say()
        rows = (
            f"伺服器\n現在：{self._choices.get('server', plan) or '還沒設定'}\n{SETTING[0]}",
            f"帳號密碼\n現在：{self._account_place(plan) or '還沒設定'}\n{SETTING[1]}",
            f"遊戲程式的位置\n現在：{self._choices.get('client', plan) or '自動尋找'}\n{SETTING[2]}",
            f"交給遊戲的其他參數\n現在：{' '.join(self._choices.get('game_args', plan) or ()) or '沒有'}\n{SETTING[3]}",
        )
        match self._choose("要改哪一項？", rows):
            case 0:
                self._ask_server(plan)
            case 1:
                self._type_account(plan)
            case 2:
                self._ask_client(plan)
            case _:
                words = split_words(self._talk.ask("參數（例如 --mute，直接按 Enter 清空）："))
                launch.check_extra(words)
                self._choices.put("game_args", words, plan)
        self._talk.say("已儲存。")

    def _ask_server(self, plan: str | None) -> str:
        # Enter keeps what is there.
        usual = self._choices.get("server", plan) or DEFAULT_SERVER
        while True:
            answer = self._talk.ask(f"伺服器位址（Enter＝{usual}）：") or usual
            try:
                host, port = parse_server(answer)
            except ValueError as error:
                self._talk.say(str(error))
                continue
            self._choices.put("server", f"{host}:{port}", plan)
            return f"{host}:{port}"

    def _ask_client(self, plan: str | None) -> Path:
        while True:
            answer = self._talk.ask(f"{launch.CLIENT} 在哪裡？（貼上完整路徑）：").strip('"')
            if not answer:
                raise Cancelled
            try:
                path = launch.find_client(Path(answer), self._program)
            except ConnectError as error:
                self._talk.say(str(error))
                continue
            kept = self._book.way_to(path) if self._book else str(path)
            self._choices.put("client", kept, plan)
            return path

    def _known_client(self) -> Path | None:
        """Where the game is as far as it is written down, without a question."""
        kept = self._choices.get("client")
        written = self._book.client() if self._book else Path(kept) if kept else None
        try:
            return launch.find_client(self._options.client or written, self._program)
        except ConnectError:
            return None

    def _client(self, plan: str) -> Path:
        chosen = self._options.client
        if chosen is None and self._book:
            chosen = self._book.client(plan)
        elif chosen is None and (kept := self._choices.get("client", plan)):
            chosen = Path(kept)
        try:
            return launch.find_client(chosen, self._program)
        except ConnectError as error:
            self._talk.say(str(error))
        return self._ask_client(None)

    def _secrets(self, plan: str | None) -> Path:
        return self._plans.parent / FILE_NAME if plan is None else self._plans / plan / FILE_NAME

    def _account_place(self, plan: str | None) -> str | None:
        """Where the account comes from, never what it is."""
        if os.environ.get(ENVIRONMENT["user"]):
            return f"環境變數 {ENVIRONMENT['user']}"
        if self._book:
            if self._book.has_account(plan):
                return str(self._book.path)
            return str(self._home.accounts) if self._home and self._given(plan).user else None
        for path in (self._secrets(plan), self._secrets(None)):
            if path.is_file():
                return str(path)
        return None

    def _given(self, plan: str | None) -> Credentials:
        if self._home:
            return load_credentials(None, plan, accounts=self._home.accounts, book_file=self._home.settings)
        return load_credentials(self._config, plan)

    def _account(self, plan: str) -> None:
        """Makes sure that there is an account, or that the player wants to log in by hand."""
        given = self._given(plan)
        if given.user is None or given.password is None:
            self._talk.say("\n這個方案還沒有帳號。")
            at = self._choose("帳號", ACCOUNT)
            if at == 2:
                return
            shared = at == 1 or plan not in self._own_names()
            self._type_account(None if shared else plan)
            return
        self._warn_about(plan)

    def _warn_about(self, plan: str) -> None:
        if os.environ.get(ENVIRONMENT["user"]):
            return
        if self._book:
            if self._book.has_account(plan) and self._book.make_private():
                self._talk.say(f"{self._book.path.name} 裡有帳號密碼，已改成只有你的 Windows 帳號讀得到。")
            return
        for path in (self._secrets(plan), self._secrets(None)):
            if path.is_file():
                with contextlib.suppress(OSError):
                    if not is_private(path):
                        self._talk.say(
                            f"提醒：這台電腦的其他使用者也讀得到 {path}。重新輸入一次帳號就會改成只有你能讀。"
                        )
                return

    def _type_account(self, plan: str | None) -> None:
        user = self._talk.ask("帳號：")
        password = self._talk.secret("密碼（不會顯示）：") if user else ""
        if not password:
            raise Cancelled
        pin = self._talk.secret("PIN 碼（不會顯示，伺服器沒有要求就按 Enter）：")
        server = self._talk.ask("登入後有好幾個伺服器時要選哪個？（名稱，只有一個就按 Enter）：")
        if self._book:
            path = self._book.path
            self._book.put_account({"user": user, "password": password, "pin": pin, "server": server}, plan)
        else:
            path = self._secrets(plan)
            save_credentials(path, Credentials(user, password, pin or None, server or None))
        self._talk.say(f"已存到 {path}，只有你的 Windows 帳號讀得到。")

    # --- starting ------------------------------------------------------------------------------

    def _play_now(self, plan: str) -> None:
        code = self.play(self._own_plan(plan), observe=False, allow=False)
        self._wait(f"{'結束了' if code == OK else '出了問題，結束了'}。按 Enter 到選單")

    def _play(self, *, observe: bool = False) -> None:
        plan = self._choose_plan()
        allow = False
        if not self._book and not observe and self._window_of(plan, self._loaded(plan)) is None:
            self._talk.say("\n開始自動操作之前，遊戲會先問你准不准。")
            allow = self._choose("要怎麼確認？", CONFIRM) == 1
        code = self.play(plan, observe=observe, allow=allow)
        self._wait(f"{'結束了' if code == OK else '出了問題，結束了'}。遊戲視窗還開著的話不會關掉。按 Enter 回選單")

    def play(self, plan: str, *, observe: bool, allow: bool) -> int:
        profile = self._loaded(plan)
        character = self._options.character or profile.settings.config.character.name
        if not self._choices.get("server", plan):
            self._talk.say("\n要連到哪個伺服器？")
            self._ask_server(None)
        with self._claims(plan, "" if observe else character):
            if (window := self._window_of(plan, profile)) is not None:
                return self._back_to(window, plan)
            if not observe:
                if not character:
                    character = self._talk.ask("這個方案沒有寫角色名稱，要用哪個角色？")
                    if not character:
                        raise Cancelled
                self._account(plan)
            again = profile.settings.config.safety.login_again
            launched = self._plan_of(plan, allow, again)
            self._tell_first_question(launched, profile)
            live = LiveOptions(
                launch=launched,
                character=character or None,
                profile=plan,
                config_dir=self._config if self._config and self._config.is_dir() else None,
                home=self._home,
                observe=observe,
                record=self._options.record,
            )
            return self._through_crashes(live, again)

    def _through_crashes(self, live: LiveOptions, again: bool) -> int:
        """A run of hours does not end with the game's program: it is started again, for as long as it takes."""
        crashes = 0
        while True:
            begun = time.monotonic()
            try:
                code = self._run(live)
            except (Refused, RunFailed) as error:
                if not crashes or (isinstance(error, Refused) and error.code == BAD_SETTINGS):
                    raise
                self._talk.say(str(error))
                code = AGAIN
            if code != AGAIN:
                return code
            if not again:
                self._talk.say("設定的 login_again 是 false，不會再啟動遊戲。")
                return FAILED
            crashes = 1 if time.monotonic() - begun >= SOUND_SEC else crashes + 1
            pause = AGAIN_SEC[min(crashes, len(AGAIN_SEC)) - 1]
            self._talk.say(f"遊戲當掉了，{pause} 秒後重新啟動（連續第 {crashes} 次）。不想繼續就按 Ctrl+C。")
            time.sleep(pause)

    def _plan_of(self, plan: str, allow: bool, again: bool = True) -> launch.LaunchPlan:
        plugins = (self._options.plugin_dir or self._program.parent).resolve()
        if not (plugins / launch.PLUGIN_ID / "plugin.json").is_file():
            raise Refused(f"{plugins} 裡沒有 {launch.PLUGIN_ID}/plugin.json，請重新安裝整個 ro-agent 資料夾")
        client = self._client(plan)
        host, port = parse_server(self._choices.get("server", plan))
        extra = launch.check_extra(["--host", host, "--port", str(port), *(self._choices.get("game_args", plan) or ())])
        if not again:
            # The game itself logs in again after a lost connection.
            extra = (*extra, "--no-reconnect")
        name = launch.check_instance(window_name(plan))
        work = self._home.work if self._home else None
        told = None
        if self._home:
            told = launch.policy_file(self._root, name)
            policy.write(told, self._home.settings, plan)
        prefs = launch.prepare_prefs(self._root, name)
        return launch.LaunchPlan(client, plugins, name, prefs, allow, extra, work, told)

    def _tell_first_question(self, launched: launch.LaunchPlan, profile: LoadedProfile) -> None:
        """The client keeps the answer next to the window's preferences."""
        if (
            launched.policy is not None
            or launched.prefs is None
            or launched.prefs.with_suffix(".plugins.json").exists()
        ):
            return
        report = validate_profile(self._loader(), profile.name)
        asked = [RISKY[need.name] for need in report.permissions if need.name in RISKY]
        self._talk.say(FIRST_QUESTION)
        if asked:
            self._talk.say(f"這個方案還會用到「{'」「'.join(asked)}」，預設沒有勾，要用就自己勾起來。")
        if any(need.name in SPENDING for need in report.permissions):
            self._talk.say(SPENDING_LIMIT)

    @contextlib.contextmanager
    def _claims(self, plan: str, character: str) -> Iterator[None]:
        folder = self._root / "runtime" / "locks"
        wanted = [(f"plan:{plan}", f"方案「{plan}」")]
        if character:
            wanted.append((f"character:{self._choices.get('server', plan)}:{character}", f"角色「{character}」"))
        taken: list[Claim] = []
        try:
            for what, label in wanted:
                claim = Claim(folder, what)
                if not claim.take():
                    raise Refused(f"{label}已經有一個 ro-agent 在跑了，不會再開第二個")
                taken.append(claim)
            yield
        finally:
            for claim in taken:
                claim.drop()

    # --- windows that are open already ---------------------------------------------------------

    def _window_of(self, plan: str, profile: LoadedProfile) -> Instance | None:
        """A game that an earlier start left open, or in which this character plays."""
        character = self._options.character or profile.settings.config.character.name
        server = self._choices.get("server", plan)
        for found in connect.find_instances(connect.instances_folder()):
            if found.tag == window_name(plan) or (character and (found.character, found.server) == (character, server)):
                return found
        return None

    def _back_to(self, window: Instance, plan: str) -> int:
        self._talk.say(f"\n遊戲視窗還開著：{window.label}")
        self._talk.say("會接回這個視窗，不另外開新的。" + ("" if self._goes_by_itself(plan) else "接上後按 F1 開始。"))
        # One that lets nobody in yet is waited for: connect.wait_until_free().
        return self._run(self._attached(window, plan))

    def _goes_by_itself(self, plan: str) -> bool:
        return self._book is not None and not self._book.get("ask_in_game", plan)

    def _attached(self, window: Instance, plan: str) -> LiveOptions:
        return LiveOptions(
            attach=True,
            pid=window.pid,
            profile=plan,
            config_dir=self._config,
            home=self._home,
            record=self._options.record,
            auto_start=self._goes_by_itself(plan),
        )

    def _attach_any(self) -> None:
        found = connect.find_instances(connect.instances_folder())
        # Its words say what to do when there is none.
        free = [window for window in found if window.free] or [connect.choose_instance(found)]
        self._talk.say("\n要連接哪個遊戲？")
        window = free[self._choose("視窗", [i.label for i in free])]
        plan = self._choose_plan()
        code = self._run(self._attached(window, plan))
        self._wait(f"{'結束了' if code == OK else '出了問題，結束了'}。按 Enter 回選單")


def start(options: StartOptions, run: Run, program: Path, *, terminal: bool, talk: Talk | None = None) -> int:
    plain = talk or Terminal(terminal)
    if options.plan is None:
        if not terminal:
            raise Refused("這裡沒有終端機，不能顯示選單。請在後面加上方案名稱，例如 開始.cmd 新手練功")
        if talk is None:
            return _start_on_screen(options, run, program, plain)
        return _menu(options, run, program, plain)
    try:
        return Starter(options, plain, run, program).direct(options.plan)
    except Cancelled:
        plain.say("已取消，沒有開始。")
        return OK


def _menu(options: StartOptions, run: Run, program: Path, talk: Talk) -> int:
    starter = Starter(options, talk, run, program)
    return starter.menu(starter.first_plan)


def _start_on_screen(options: StartOptions, run: Run, program: Path, plain: Talk) -> int:
    from ro_agent.ui import look
    from ro_agent.ui import start as screen

    kept = look.Look(options.home.records / look.FILE) if options.home else None
    return screen.start(lambda talk, run: _menu(options, run, program, talk), run, plain, kept)
