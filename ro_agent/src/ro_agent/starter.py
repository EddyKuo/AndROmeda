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
from dataclasses import dataclass, replace
from pathlib import Path
from typing import IO, Any, Protocol, runtime_checkable

from ro_agent import PLUGIN_ID, connect, launch
from ro_agent.app import CHECKING, FAILED, OK, Options, Refused, RunFailed, in_tenths, make_loader, shipped
from ro_agent.config import builds, careers, gone, ladder, maps, new_options
from ro_agent.config.credentials import ENVIRONMENT
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.config.validate import validate_profile
from ro_agent.connect import ConnectError, Instance
from ro_agent.home import Home, SettingsFile, prepare, show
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
from ro_agent.store import Choices, Store
from ro_agent.ui.text import clean

# After the game has crashed: the wait before it is started anew, the last one for all that follow. A run that has gone
# on for this long counts as a sound one, and the waits begin from the first again.
AGAIN_SEC, SOUND_SEC = (15, 30, 60, 120, 300), 600
DEFAULT_SERVER = f"127.0.0.1:{launch.DEFAULT_PORT}"
# Marks the lines of a shipped profile that a player has to look at.
MARK = "# ←"
CAREERS = "照職業建立"


# To become as a novice, and what one is made as.
_FIRST = [job for job in job_tree.JOBS if job.tier == job_tree.FIRST and job.job_level]
_BORN = [job for job in job_tree.JOBS if job.tier == job_tree.FIRST and not job.job_level]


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

    def working(self, words: str) -> None:
        """Shown at once, in place of the last such words, until the next question. Raises Cancelled when the player
        does not want to wait any longer."""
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


def _filled(text: str, values: dict[str, Any]) -> str:
    """A shipped plan with the player's values in it."""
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
    return text


def _told(name: str, about: str) -> str:
    return f"{name}\n{about}" if about else name


def window_name(plan: str) -> str:
    """The plan's name as ``--instance`` takes it. One that has to be changed for that gets a mark of its own, or two
    plans could come to have one window and its settings between them."""
    try:
        return launch.check_instance(plan)
    except ConnectError:
        mark = f"-{hashlib.sha256(plan.encode()).hexdigest()[:6]}"
    # A letter that is cut in the middle is left out.
    short = _name_before(plan).encode()[: launch.NAME_BYTES - len(mark)].decode(errors="ignore")
    return short[: launch.NAME_LETTERS - len(mark)].rstrip(" .") + mark


def _name_before(plan: str) -> str:
    """What ``window_name`` was until 2026-12, without a mark: the player's settings may lie under it."""
    name = re.sub(r"[^\w .-]", "-", plan)[:40].strip(" .")
    return name if re.match(r"[\w-]", name) else f"-{name}"[:40].strip(" .")


_SAME_PLAN = (
    "這個方案只會普攻，新職業的技能點也不會用。"
    "要用新職業的技能，先建立另一個方案，再到這個方案的轉職（job_change）加上接著的方案（then）。"
)


class Starter:
    def __init__(self, options: StartOptions, talk: Talk, run: Run, program: Path) -> None:
        self._options, self._talk, self._run, self._program = options, talk, run, program
        self._root = connect.settings_root()
        own = self._root / "plugins" / PLUGIN_ID
        self._presets = shipped("presets")
        self._kept: Store
        if options.home:
            first_time = options.home.is_new
            prepare(options.home, self._presets, renew=False)
            self._kept = SettingsFile(options.home)
            if told := new_options.tell(options.home.records, self._presets, first_time=first_time):
                talk.say(f"{told}\n")
        else:
            self._kept = Choices(own / "state" / "start.json", options.config_dir or own / "config")

    # --- the menu ------------------------------------------------------------------------------

    @property
    def first_plan(self) -> str:
        """What 設定.yaml wants to be started without a question."""
        return self._kept.start

    def menu(self, first: str = "") -> int:
        """``first``: begin with this plan, and show the menu when it has ended."""
        if first:
            self._talk.say(f"「設定.yaml」寫了直接開始「{first}」（start），不顯示選單。")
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

    def _working(self, words: str) -> None:
        if isinstance(self._talk, Chooser):
            self._talk.working(words)
        else:
            self._talk.say(words)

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
        home, asked = self._kept.home, Options(config_dir=self._kept.config_dir, client=self._known_client())
        return make_loader(replace(asked, plans_dir=home.plans, book_file=home.settings) if home else asked)

    def _own_names(self) -> tuple[str, ...]:
        names: tuple[str, ...] = self._loader().own_names()
        return names

    def _shipped_names(self) -> tuple[str, ...]:
        names: tuple[str, ...] = self._loader().shipped_names()
        return names

    def _choose_plan(self) -> str:
        own, ready = self._own_names(), self._shipped_names()
        self._talk.say("\n要用哪個方案？")
        self._talk.say(f"前面是你自己的方案，選了就用；「{CAREERS}」和「從範本建立」會先問幾個問題，幫你做一個新的。\n")
        rows = [_told(name, self._about_own(name)) for name in own]
        rows.append(_told(CAREERS, "二十種四轉職業都有寫好的腳本：一路練到四轉、單地圖練功、單地圖打寶"))
        rows += [_told(f"從範本建立「{name}」", self._about(name)) for name in ready]
        at = self._choose("方案", rows)
        if at < len(own):
            return own[at]
        return self._create(self._choose_career() if at == len(own) else ready[at - len(own) - 1])

    def _choose_career(self) -> str:
        """The name of one of its plans. First where one begins, or the list would be of twenty."""
        known = careers.read(self._presets)
        begins = list(dict.fromkeys(career.way[0] for career in known))
        self._talk.say("\n從哪個職業開始？已經轉職的角色，選最早的那一個。")
        ends = [[career for career in known if career.way[0] == first] for first in begins]
        rows = [_told(first, "、".join(one.name for one in own)) for first, own in zip(begins, ends, strict=True)]
        those = ends[self._choose("職業", rows)]
        if len(those) > 1:
            self._talk.say("\n要練到哪個四轉？")
        at = 0 if len(those) == 1 else self._choose("四轉", [" → ".join(career.way) for career in those])
        career = those[at]
        self._talk.say(f"\n{career.name}要怎麼玩？")
        ways = [_told(kind or "全程", careers.ABOUT[kind]) for kind in careers.KINDS]
        return career.plans[self._choose("玩法", ways)]

    def _shipped_text(self, name: str) -> str:
        """The plan as in a file of its own."""
        if (career := careers.find(self._presets, name)) is None:
            return (self._presets / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
        kind = careers.KINDS[career.plans.index(name)]
        told = f"其他流派的地圖、配點和裝備在「範本」裡的「職業」，檔名 {career.name}.yaml"
        return f"# {name}：{careers.ABOUT[kind]}\n# {told}\n\n{careers.body(career, name)}"

    def _about(self, name: str) -> str:
        """The line at the top of a shipped profile: ``# <name>：<what it does>``."""
        text = (self._presets / "profiles" / f"{name}.yaml").read_text(encoding="utf-8")
        found = re.search(rf"^# {re.escape(name)}：(.+)$", text, re.MULTILINE)
        return found[1] if found else ""

    def _about_own(self, name: str) -> str:
        """The first words that the player's plan begins with, if it has any."""
        for row in self._kept.head_of(name):
            words = row.lstrip("# ").strip()
            if not row.startswith("#"):
                break
            if words.strip("=-") and not words.startswith("yaml-language-server"):
                return re.sub(r"^[^：]{1,20}：", "", words)
        return ""

    def _own_plan(self, name: str) -> str:
        """``name`` as it is, or a plan of the player's made from the shipped one of that name."""
        name = gone.PLANS.get(name, name) if name not in self._own_names() else name
        if name in self._own_names():
            return name
        if name not in self._shipped_names() and careers.find(self._presets, name) is None:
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
        text = self._shipped_text(template)
        values = {"name": character, "create_if_missing": makes}
        if re.search(r"^\s+leader_name:", text, re.MULTILINE):
            values["leader_name"] = self._talk.ask("隊長的角色名稱：")
            if not values["leader_name"]:
                raise Cancelled
        where = self._kept.add_plan(name, _filled(self._ask_marked(text), values), self._presets)
        self._talk.say(f"\n已建立方案「{name}」{where}")
        self._show_marked(self._kept.rows_of(name))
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
        if (style := re.search(rf"^build: (\S+)(?=.*{MARK})", text, re.MULTILINE)) is not None:
            chosen_style = self._ask_style(style[1], text)
            text = careers.only_style(text.replace(style[0], f"build: {chosen_style}", 1), chosen_style)
        if (route := re.search(rf"^route: (\w+)(?=.*{MARK})", text, re.MULTILINE)) is not None:
            text = text.replace(route[0], f"route: {self._ask_ground(ladder.aim_of(route[1]))}", 1)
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
                        "想打別的位置，在方案的練功地圖（lock_map）寫中心座標（center）、範圍格數（radius）和巡邏點（waypoints）。"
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
        ends = [career for career in careers.read(self._presets) if first.name in career.way]
        self._talk.say("\n要練到哪裡？")
        rows = [" → ".join(career.way) for career in ends]
        rows += [f"只轉{first.name}，之後一直練下去"] if first in _FIRST else []
        chosen = self._choose("路線", rows)
        return ends[chosen].name if chosen < len(ends) else first.name

    def _ask_style(self, usual: str, text: str) -> str:
        """``usual``: the first one of the career, which the shipped plan has."""
        known = builds.read(self._presets)
        ends = [career for career in careers.read(self._presets) if text.startswith(f"# {career.name}")]
        job = job_tree.find(ends[0].name) if ends else None
        styles = next((row.styles for row in known if job is not None and job.every & set(row.ids)), ())
        if len(styles) < 2:
            return usual
        self._talk.say("\n要哪個流派？素質、技能、打法和地圖都會照它配，點了不能復原。")
        return styles[self._choose("流派", [_told(style.name, style.use) for style in styles])].name

    def _ask_ground(self, aim: str) -> str:
        """``aim``: what for, with a word for "choose it for me"; empty: a map has to be named."""
        scripts = sorted(maps.read(self._presets).scripts, key=lambda ground: ground.purpose != aim and bool(aim))
        self._talk.say("\n要待在哪張地圖？自己指定的話，幾級都會待在那裡，等級是建議。別的地圖之後可以自己改代號。")
        rows = [f"{g.low}–{g.high} 級　{g.title}（{g.map}）　{g.purpose}　適合：{'、'.join(g.who)}" for g in scripts]
        if not aim:
            return scripts[self._choose("地圖", rows)].map
        at = self._choose("地圖", ["讓它自己挑，等級過了才換", *rows])
        return f"單地圖{aim}" if at == 0 else f"{{ map: {scripts[at - 1].map}, aim: {aim} }}"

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

    def _show_marked(self, rows: Sequence[tuple[int, str]]) -> None:
        self._talk.say("用記事本就能改，這幾行請看一下：")
        for number, row in rows:
            if MARK in row and not row.lstrip().startswith("#"):
                self._talk.say(f"  第 {number} 行　{row.strip()}")

    def _yes(self, prompt: str) -> bool:
        if isinstance(self._talk, Chooser):
            return self._talk.choose(prompt, ("要", "不要"), "不要") == 0
        return self._talk.ask(f"{prompt}（y＝要，Enter＝不要）").lower() in ("y", "yes", "要", "是")

    def _loaded(self, name: str, *, stages: bool = False, observe: bool = False) -> LoadedProfile:
        """Before the game is opened: a mistake in a file is found here already."""
        progress = in_tenths(self._working) if stages else None
        report = validate_profile(self._loader(), name, stages=stages, observe=observe, progress=progress)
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
        self._working(CHECKING)
        profile = self._loaded(name, stages=True)
        self._talk.say(f"\n「{name}」的設定正確。")
        for problem in profile.warnings:
            # Names are looked up again in the game, which knows all of them.
            if not problem.message.startswith("待查"):
                self._talk.say(f"  提醒：{problem}")
        character = profile.settings.config.character.name
        self._talk.say(f"  角色：{character or '還沒寫，開始時會問'}")
        self._talk.say(f"  伺服器：{self._kept.get('server', name) or '還沒設定，開始時會問'}")
        self._talk.say(f"  帳號：{self._account_place(name) or '還沒設定，開始時會問'}")
        self._wait("按 Enter 回選單")

    def _open_settings(self) -> None:
        what, place = self._kept.to_open()
        self._talk.say(f"{what}都在：{place}")
        show(place)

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
            f"伺服器\n現在：{self._kept.get('server', plan) or '還沒設定'}\n{SETTING[0]}",
            f"帳號密碼\n現在：{self._account_place(plan) or '還沒設定'}\n{SETTING[1]}",
            f"遊戲程式的位置\n現在：{self._kept.get('client', plan) or '自動尋找'}\n{SETTING[2]}",
            f"交給遊戲的其他參數\n現在：{' '.join(self._kept.get('game_args', plan) or ()) or '沒有'}\n{SETTING[3]}",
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
                self._kept.put("game_args", words, plan)
        self._talk.say("已儲存。")

    def _ask_server(self, plan: str | None) -> str:
        # Enter keeps what is there.
        usual = self._kept.get("server", plan) or DEFAULT_SERVER
        while True:
            answer = self._talk.ask(f"伺服器位址（Enter＝{usual}）：") or usual
            try:
                host, port = launch.parse_server(answer)
            except ValueError as error:
                self._talk.say(str(error))
                continue
            self._kept.put("server", f"{host}:{port}", plan)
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
            self._kept.put("client", self._kept.way_to(path), plan)
            return path

    def _known_client(self) -> Path | None:
        """Where the game is as far as it is written down, without a question."""
        try:
            return launch.find_client(self._options.client or self._kept.client(), self._program)
        except ConnectError:
            return None

    def _client(self, plan: str) -> Path:
        try:
            return launch.find_client(self._options.client or self._kept.client(plan), self._program)
        except ConnectError as error:
            self._talk.say(str(error))
        return self._ask_client(None)

    def _account_place(self, plan: str | None) -> str | None:
        """Where the account comes from, never what it is."""
        if os.environ.get(ENVIRONMENT["user"]):
            return f"環境變數 {ENVIRONMENT['user']}"
        place = self._kept.account_place(plan)
        return None if place is None else str(place)

    def _account(self, plan: str) -> None:
        """Makes sure that there is an account, or that the player wants to log in by hand."""
        given = self._kept.credentials(plan)
        if given.user is None or given.password is None:
            self._talk.say("\n這個方案還沒有帳號。")
            at = self._choose("帳號", ACCOUNT)
            if at == 2:
                return
            shared = at == 1 or plan not in self._own_names()
            self._type_account(None if shared else plan)
            return
        if not os.environ.get(ENVIRONMENT["user"]) and (told := self._kept.look_after_account(plan)):
            self._talk.say(told)

    def _type_account(self, plan: str | None) -> None:
        user = self._talk.ask("帳號：")
        password = self._talk.secret("密碼（不會顯示）：") if user else ""
        if not password:
            raise Cancelled
        pin = self._talk.secret("PIN 碼（不會顯示，伺服器沒有要求就按 Enter）：")
        server = self._talk.ask("登入後有好幾個伺服器時要選哪個？（名稱，只有一個就按 Enter）：")
        path = self._kept.put_account({"user": user, "password": password, "pin": pin, "server": server}, plan)
        self._talk.say(f"已存到 {path}，只有你的 Windows 帳號讀得到。")

    # --- starting ------------------------------------------------------------------------------

    def _play_now(self, plan: str) -> None:
        code = self.play(self._own_plan(plan), observe=False, allow=False)
        self._wait(f"{'結束了' if code == OK else '出了問題，結束了'}。按 Enter 到選單")

    def _play(self, *, observe: bool = False) -> None:
        plan = self._choose_plan()
        allow = False
        # With 設定.yaml the game is told what the player allows (policy.py), and there is nothing to choose.
        if not self._kept.home and not observe and self._window_of(plan, self._character(self._loaded(plan))) is None:
            self._talk.say("\n開始自動操作之前，遊戲會先問你准不准。")
            allow = self._choose("要怎麼確認？", CONFIRM) == 1
        code = self.play(plan, observe=observe, allow=allow)
        self._wait(f"{'結束了' if code == OK else '出了問題，結束了'}。遊戲視窗還開著的話不會關掉。按 Enter 回選單")

    def _character(self, profile: LoadedProfile) -> str:
        return self._options.character or profile.settings.config.character.name

    def play(self, plan: str, *, observe: bool, allow: bool) -> int:
        profile = self._loaded(plan, observe=observe)
        character = self._character(profile)
        if not self._kept.get("server", plan):
            self._talk.say("\n要連到哪個伺服器？")
            self._ask_server(None)
        with self._claims() as claim:
            claim(f"plan:{plan}", f"方案「{plan}」")
            window = self._window_of(plan, character)
            if window is None and not character and not observe:
                character = self._talk.ask("這個方案沒有寫角色名稱，要用哪個角色？")
                if not character:
                    raise Cancelled
                # It may play already, in the window of another plan.
                window = self._window_of(plan, character)
            playing = character or (window.character if window else None)
            if playing and not observe:
                claim(f"character:{self._kept.get('server', plan)}:{playing}", f"角色「{playing}」")
            if window is not None:
                if not observe:
                    self._ours_is_in(window, plan, profile, character)
                return self._back_to(window, plan, observe=observe)
            if not observe:
                self._account(plan)
            again = profile.settings.config.safety.login_again
            launched = self._plan_of(plan, allow, again)
            self._tell_first_question(launched, profile)
            live = LiveOptions(
                launch=launched,
                character=character or None,
                profile=plan,
                config_dir=folder if (folder := self._kept.config_dir) and folder.is_dir() else None,
                home=self._kept.home,
                observe=observe,
                record=self._options.record,
                restarts=again,
            )
            return self._through_crashes(live, plan, profile, again)

    def _through_crashes(self, live: LiveOptions, plan: str, profile: LoadedProfile, again: bool) -> int:
        """A run of hours does not end with the game's program: it is started again, for as long as it takes."""
        crashes, now, character = 0, live, live.character or ""
        while True:
            begun, why = time.monotonic(), "遊戲當掉了"
            try:
                code = self._run(now)
            except (Refused, RunFailed) as error:
                if not crashes or (isinstance(error, Refused) and error.code == BAD_SETTINGS):
                    raise
                self._talk.say(str(error))
                code, why = AGAIN, "這次沒有成功"
            if code != AGAIN:
                return code
            if not again:
                self._talk.say("設定寫了不自動重新登入（login_again），不會再啟動遊戲。")
                return FAILED
            crashes = 1 if time.monotonic() - begun >= SOUND_SEC else crashes + 1
            pause = AGAIN_SEC[min(crashes, len(AGAIN_SEC)) - 1]
            what = "重新啟動遊戲"
            if self._window_of(plan, character) is not None:
                what = "接回還開著的遊戲視窗"
            self._talk.say(f"{why}，{pause} 秒後{what}（連續第 {crashes} 次）。不想繼續就按 Ctrl+C。")
            time.sleep(pause)
            # What broke may have been ourselves. A second game beside the first would throw its character out.
            now = live
            if (window := self._window_of(plan, character)) is not None:
                if not live.observe:
                    self._ours_is_in(window, plan, profile, character)
                now = replace(self._attached(window, plan, observe=live.observe), auto_start=not live.observe)

    def _plan_of(self, plan: str, allow: bool, again: bool = True) -> launch.LaunchPlan:
        try:
            plugins = launch.plugin_folder(self._options.plugin_dir, self._program)
        except ConnectError as error:
            raise Refused(str(error)) from None
        home = self._kept.home
        launch.take_settings_along(self._root, _name_before(plan), name := window_name(plan))
        return launch.make_plan(
            self._client(plan),
            plugins,
            name,
            plan=plan,
            home=home,
            server=self._kept.get("server", plan),
            game_args=self._kept.get("game_args", plan) or (),
            again=again,
            allow_active=allow,
            work=home.work if home else None,
        )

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
    def _claims(self) -> Iterator[Callable[[str, str], None]]:
        """Gives the way to claim something, for as long as this lasts: what it is, and how the player calls it."""
        taken: list[Claim] = []

        def claim(what: str, label: str) -> None:
            wanted = Claim(self._root / "runtime" / "locks", what)
            if not wanted.take():
                raise Refused(f"{label}已經有一個 ro-agent 在跑了，不會再開第二個")
            taken.append(wanted)

        try:
            yield claim
        finally:
            for one in taken:
                one.drop()

    # --- windows that are open already ---------------------------------------------------------

    def _window_of(self, plan: str, character: str) -> Instance | None:
        """A game that an earlier start left open, or in which this character plays."""
        server = self._kept.get("server", plan)
        found = connect.find_instances(connect.instances_folder())
        playing = [one for one in found if character and (one.character, one.server) == (character, server)]
        left_open = [one for one in found if one.tag == window_name(plan)]
        return next(iter((*playing, *left_open)), None)

    def _ours_is_in(self, window: Instance, plan: str, profile: LoadedProfile, wanted: str) -> None:
        """The points that a plan spends for somebody else's character, and what it sells, are gone for good."""
        others = profile.settings.config.character.fallback_names
        if wanted and window.character and window.character not in (wanted, *others):
            raise Refused(
                f"方案「{plan}」的遊戲視窗還開著，可是裡面是「{window.character}」，方案要玩的是「{wanted}」，所以沒有開始。"
                f"請在遊戲裡換成「{wanted}」，或關掉那個視窗，再開始一次"
            )

    def _back_to(self, window: Instance, plan: str, *, observe: bool) -> int:
        self._talk.say(f"\n遊戲視窗還開著：{window.label}")
        self._talk.say(
            "會接回這個視窗，不另外開新的。" + ("" if self._kept.goes_by_itself(plan) else "接上後按 F1 開始。")
        )
        # One that lets nobody in yet is waited for: connect.wait_until_free().
        return self._run(self._attached(window, plan, observe=observe))

    def _attached(self, window: Instance, plan: str, *, observe: bool = False) -> LiveOptions:
        return LiveOptions(
            attach=True,
            pid=window.pid,
            profile=plan,
            config_dir=self._kept.config_dir,
            home=self._kept.home,
            observe=observe,
            record=self._options.record,
            auto_start=self._kept.goes_by_itself(plan),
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
