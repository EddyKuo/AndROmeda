"""設定.yaml: the one file with all that is the player's, in chapters (265 §2).

At the top stand the game, the account, what ro-agent may do and spend, and then every setting of a plan: these hold for
all plans. ``plans`` has the plans by name, each with what is different in it. Without ``plans`` the file is the plan.
"""

from __future__ import annotations

import re
from collections.abc import Mapping
from dataclasses import replace
from pathlib import Path

from pydantic import Field

from ro_agent.config.check import check
from ro_agent.config.merge import merge
from ro_agent.config.models import Count, Model, PlanFile
from ro_agent.config.plan_name import MARK, plan_of
from ro_agent.config.profile import ConfigError, Problem
from ro_agent.config.tree import Entry, Map, Seq, to_data
from ro_agent.config.yaml_reader import read_bytes
from ro_agent.engine.types import SourceRef
from ro_agent.rules.error_words import error_text

NAME = "設定.yaml"
PLANS = "plans"
ACCOUNT = "account"
_BOM = b"\xef\xbb\xbf"


class Spending(Model):
    max_per_purchase: Count = Field(default=0, description="一次最多花多少 Zeny。0＝不限制。")
    max_total: Count = Field(
        default=0,
        description="從開遊戲算起，總共最多花多少 Zeny。0＝不限制。用完就不再買東西，繼續練功。",
    )
    min_zeny_left: Count = Field(default=0, description="身上至少留多少 Zeny。")


class HomeKeys(Model):
    """What is not about playing. A plan may have its own of each."""

    client: str | None = Field(default=None, description="ro_client.exe 在哪裡。相對路徑從 設定.yaml 的資料夾算起。")
    server: str | None = Field(default=None, description="要連的伺服器，寫「位址:連接埠」。空白＝第一次開始時問你。")
    auto_reload: bool = Field(
        default=True, description="true＝這個檔案存檔後自動生效。false＝要在遊戲裡按「重載設定」。"
    )
    game_args: list[str] = Field(default=[], description='開遊戲時加上的參數，例如 ["--mute"]。')
    ask_in_game: bool = Field(
        default=False,
        description="true＝開始自動操作前，遊戲裡先跳出來問你。false＝不問，進地圖就開始。",
    )
    deny: list[str] = Field(
        default=[],
        description="不准 ro-agent 做的事，例如 [建立角色, 分配素質點數]。沒寫的都准。"
        "最外層和方案裡都有寫時，兩邊寫的都不准。",
    )
    spending: Spending = Field(default=Spending(), description="花錢的上限。買東西、修理和倉庫手續費都算。")


class Account(Model):
    user: str = Field(default="", description="帳號，加引號。")
    password: str = Field(default="", description="密碼，加引號。")
    pin: str = Field(default="", description="選角色時的 PIN 碼，加引號。伺服器沒有要求就留空白。")
    server: str = Field(default="", description="登入後有好幾個伺服器時要選哪一個。只有一個就留空白。")


class BookPlan(PlanFile, HomeKeys):
    account: Account = Field(default=Account(), description="這個方案自己的帳號。")


class Book(PlanFile, HomeKeys):
    start: str = Field(default="", description="按兩下「開始.cmd」就直接開始的方案。空白＝先出現選單。")
    account: Account = Field(default=Account(), description="登入的帳號。沒有加密，把資料夾給別人之前先清掉。")
    plans: dict[str, BookPlan] = Field(
        default={}, description="各個方案，只寫和上面不同的地方。沒有任何方案時，上面的內容就是唯一的方案。"
    )


OF_HOME = frozenset(HomeKeys.model_fields)
_NOT_OF_A_PLAN = OF_HOME | {ACCOUNT, PLANS, "start"}


def read_book(path: Path, problems: list[Problem]) -> Map | None:
    """The file as a tree. No problem shows anything of the account."""
    try:
        raw = path.read_bytes()
    except OSError as error:
        problems.append(Problem(f"檔案讀不到：{error_text(error)}", SourceRef(NAME, 1, 1)))
        return None
    return parse_book(raw, problems)


def parse_book(raw: bytes, problems: list[Problem]) -> Map | None:
    # Notepad may put the mark there.
    raw = raw.removeprefix(_BOM)
    found: list[Problem] = []
    tree = read_bytes(raw, NAME, found)
    secret = _account_lines(raw) if found else frozenset()
    for problem in found:
        # The reader's own words can quote the file.
        hide = problem.source is not None and problem.source.line in secret
        problems.append(Problem("帳號、密碼和 PIN 都要加引號", problem.source) if hide else problem)
    return tree


def _account_lines(raw: bytes) -> frozenset[int]:
    """The lines of the account chapters, found without YAML: the file may be broken."""
    found: set[int] = set()
    deep: int | None = None
    for number, line in enumerate(re.split(rb"\r\n|\r|\n", raw), 1):
        words = line.lstrip()
        indent = len(line) - len(words)
        if deep is not None and words and indent <= deep:
            deep = None
        if deep is None and re.match(rb"['\"]?account['\"]?\s*:", words):
            deep = indent
        if deep is not None or re.search(rb"\b(user|password|pin)\s*:", line):
            found.add(number)
    return frozenset(found)


def read_whole(path: Path) -> Map:
    """Empty when there is no file yet. Raises ConfigError, also for the chapters that are not settings of a plan."""
    if not path.exists():
        return Map({}, SourceRef(NAME, 1, 1))
    problems: list[Problem] = []
    tree = read_book(path, problems)
    if tree is not None:
        problems += shape_problems(tree)
    if tree is None or problems:
        raise ConfigError(problems)
    return tree


def plan_trees(tree: Map) -> dict[str, Entry]:
    """The plans by name, in the order they are written."""
    return {entry.written or str(key): entry for key, entry in _plans(tree).items()}


def plan_key(tree: Map, name: str) -> str | int | None:
    """What the plan stands under in the tree. 007 is found by 7 too: before, that was its only name."""
    return next((key for key, one in _plans(tree).items() if name in (one.written or str(key), str(key))), None)


def plan_tree(tree: Map, name: str) -> Entry | None:
    key = plan_key(tree, name)
    return None if key is None else _plans(tree)[key]


def _plans(tree: Map) -> dict[str | int, Entry]:
    plans = tree.entries.get(PLANS)
    return plans.value.entries if plans is not None and isinstance(plans.value, Map) else {}


def is_plan(tree: Map) -> bool:
    """Whether there is any setting of a plan in it, not only of the game."""
    return bool(part_of(tree, of_home=False).entries)


def shape_problems(tree: Map) -> list[Problem]:
    """What is wrong with the chapters that are not settings of a plan."""
    problems: list[Problem] = []
    plans = tree.entries.get(PLANS)
    if plans is not None and not isinstance(plans.value, Map):
        problems.append(Problem("要寫成「方案名稱:」，下一行往右縮排寫內容", plans.at, PLANS))
    for name, entry in plan_trees(tree).items():
        if name != name.strip(" .") or re.search(rf'[/\\:*?"<>|{MARK}]', name) or not name:
            text = f'方案名稱不能有 / \\ : * ? " < > | {MARK}，前後也不能是空白或點'
            problems.append(Problem(text, entry.at, PLANS))
        if not isinstance(entry.value, Map):
            problems.append(Problem("要寫成「欄位: 值」，並往右縮排", entry.at, f"{PLANS}.{name}"))
        else:
            problems += check(HomeKeys, part_of(entry.value, of_home=True))
            for word in ("start", PLANS):
                if word in entry.value.entries:
                    problems.append(Problem(f"{word} 只能寫在檔案最外層", entry.value.entries[word].at, word))
    problems += check(HomeKeys, part_of(tree, of_home=True))
    start = tree.entries.get("start")
    if start is not None and not isinstance(to_data(start.value), str):
        problems.append(Problem("要寫方案的名稱，前後加上引號", start.at, "start"))
    return problems


def part_of(tree: Map, *, of_home: bool) -> Map:
    """The keys of HomeKeys, or else the settings of a plan."""
    wanted = {
        name: entry
        for name, entry in tree.entries.items()
        if (name in OF_HOME if of_home else name not in _NOT_OF_A_PLAN)
    }
    return Map(wanted, tree.at)


def _denied_too(whole: Map, own: Map) -> Map:
    """What is denied for all plans stays so, whatever else a plan denies."""
    ours, theirs = whole.entries.get("deny"), own.entries.get("deny")
    if ours is None or theirs is None or not isinstance(ours.value, Seq) or not isinstance(theirs.value, Seq):
        return own
    both = Seq([*ours.value.items, *theirs.value.items], theirs.value.at)
    return Map({**own.entries, "deny": replace(theirs, value=both)}, own.at)


def home_keys(tree: Map, plan: str | None) -> tuple[HomeKeys, Mapping[str, SourceRef]]:
    """For this plan, or the plan of this step, and where each was written. ``tree`` has no shape_problems."""
    kept = part_of(tree, of_home=True)
    own = plan_tree(tree, plan_of(plan)) if plan is not None else None
    if own is not None and isinstance(own.value, Map):
        merged = merge(kept, _denied_too(kept, part_of(own.value, of_home=True)))
        assert isinstance(merged, Map)
        kept = merged
    places = {str(name): entry.at for name, entry in kept.entries.items()}
    if (denied := kept.entries.get("deny")) is not None and isinstance(denied.value, Seq):
        places |= {f"deny.{index}": word.at for index, word in enumerate(denied.value.items)}
    return HomeKeys.model_validate(to_data(kept)), places
