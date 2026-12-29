"""Does the program still sell, store and keep the same things? The old version and this one look into the same made-up
bags, and what they would do with each thing is compared, with the reason that the console shows.

``same_decisions.py`` sees only what its worlds come across, and a wrong sale cannot be undone. So here the bags are
drawn by lot: every plan that comes with the program and some with settings of a player's own, every kind of thing in
every state, on a trip and in the field, and with the quests of a job change, of a skill and of the Eden Group going on.
README.md has the commands.

Exit code 0: the same everywhere. 1: a difference. 2: it could not be compared.
"""

from __future__ import annotations

import argparse
import json
import os
import random
import subprocess
import sys
import tempfile
import time
from collections import Counter
from dataclasses import replace
from importlib import import_module
from importlib.util import find_spec
from pathlib import Path
from typing import Any

from same_decisions import PREFIX, git, sweep, this_version, unpack

HERE = Path(__file__).resolve()
CODE = ("src", "tests/unit/town")
# What a line of the bag says, in this order.
SAID = ("賣幾個", "存幾個", "畫面")
DRAWN_FROM = "lists.json"

# --- the settings ------------------------------------------------------------------------------------------------

ENDLESS = "safety: { on_death: respawn, keep_going: true }"
# One line each: what a player may write about things, in the old way and in the new one.
OWN = {
    "全賣": 'items: { each: { "@others": sell, "@equipment": sell } }',
    "全留": 'items: { each: { "@others": keep, "@equipment": keep } }',
    "全存": 'items: { each: { "@others": store, "@equipment": store } }',
    "分類賣": 'items: { each: { "@食物": sell, "@寶石": sell, "@精煉材料": sell, "@製箭材料": sell } }',
    "分類存": 'items: { each: { "@食物": store, "@寶石": store, "@製箭材料": store, "@equipment": sell } }',
    "分類留": 'items: { each: { "@食物": keep, "@寶石": keep, "@精煉材料": keep } }',
    "缺錢賣": "items: { sell_others_below_zeny: 30000 }",
    "缺錢全賣": 'items: { sell_others_below_zeny: 30000, clear_storage: true, each: { "@equipment": sell } }',
    "清倉": 'items: { clear_storage: true, each: { "@others": sell, "@寶石": store } }',
    "舊寫法": "items: { sell_others: true, equipment: keep, default_excess: keep, sell_whitelist: [傑勒比結晶, 毛] }",
    "補給": "items: { supplies: { 紅色藥水: { min: 5, keep: 10, buy_to: 20, excess: keep }, 箭矢: { buy_to: 0 } } }",
    "一樣一行": "items: { each: { 紅色藥水: sell, 傑勒比結晶: keep, 箭矢: { buy_to: 500 }, 毛: store } }",
    "不選藥水": "items: { potions: { enabled: false }, gear: { enabled: false } }",
    "做箭": "items: { craft_arrows: { enabled: true }, sell_others_below_zeny: 5000 }",
    "不做箭": 'items: { craft_arrows: { enabled: false }, each: { "@others": sell } }',
    "鑑定": 'items: { identify: { enabled: true }, each: { "@equipment": sell } }',
    "不鑑定": 'items: { identify: { enabled: false }, each: { "@equipment": sell } }',
    "目標": 'goal: { stock: { 傑勒比結晶: 500, 鋁: 20 }, zeny: 200000 }\nitems: { each: { "@others": sell } }',
    "瞬移": 'teleport_search: { enabled: true, use_wings: true }\nitems: { each: { "@others": sell } }',
    "不存倉": "town_service: { auto_storage: false }",
    "不賣": "town_service: { auto_sell_whitelist: false }",
    "不回城": "town_service: { enabled: false }",
    "換武器": "equip_rules: [{ name: 換, target_races: [不死], right_hand: 弓, left_hand: 盾牌 }]",
}
ITEMS_OF_JOBS = {"": "", "缺錢": "items: { sell_others_below_zeny: 30000 }", "全賣": OWN["全賣"]}


def book(jobs: list[str]) -> dict[str, str]:
    base = "mode: active\nhome: 普隆德拉\nserver_features: { tw_warper: true }"
    ground = "lock_map: { map: prt_fild08, waypoints: [[155, 190], [175, 180]] }"
    plans = {name: f"{base}\n{ground}\n{ENDLESS}\n{text}" for name, text in OWN.items()}
    for job in jobs:
        for title, text in ITEMS_OF_JOBS.items():
            plans[f"轉{job}{title}"] = f"{base}\n{ground}\n{ENDLESS}\njob_change: [{{ to: {job} }}]\n{text}"
    return plans


def load_plans(tree: Path, folder: Path) -> dict[str, Any]:
    from ro_agent.config.catalog import JsonCatalog
    from ro_agent.config.job_quests import read
    from ro_agent.config.loader import FileProfileLoader
    from ro_agent.config.profile import ConfigError

    presets = tree / "presets"
    plans = book([quest.name for quest in read(presets).values()])
    settings = folder / "設定.yaml"
    lines = [
        line
        for name, text in plans.items()
        for line in (f"  {name}:", *(f"    {row}" for row in text.splitlines() if row))
    ]
    settings.write_text("plans:\n" + "\n".join(lines) + "\n", encoding="utf-8")
    loader = FileProfileLoader(presets, None, JsonCatalog.demo(), None, settings)
    found: dict[str, Any] = {}
    for name in sorted({*loader.shipped_names(), *plans}):
        try:
            found[name] = loader.load(name)
        except ConfigError as error:
            if name in plans:
                raise SystemExit(f"方案 {name} 讀不進來：{error}") from error
            # Some of those that come with the program want to be filled in first.
            (folder / "left-out.txt").open("a", encoding="utf-8").write(f"{name}：{error}\n")
    return found


# --- the bags ----------------------------------------------------------------------------------------------------


def kinds() -> dict[str, list[int]]:
    """Every thing that some rule knows, by what the game says it is."""
    from ro_agent.rules.arrow_table import ARROWS
    from ro_agent.rules.first_jobs import ACADEMY_GEAR
    from ro_agent.rules.gear_table import GEAR
    from ro_agent.rules.keep_table import GROUPS
    from ro_agent.rules.potions import KINDS
    from ro_agent.rules.quiver_table import AMMUNITION, QUIVERS
    from ro_agent.rules.unstorable_table import UNSTORABLE
    from ro_agent.rules.worth_table import PAYS

    grouped = sorted({item for members in GROUPS.values() for item in members})
    known = {*GEAR, *KINDS, *AMMUNITION, *QUIVERS}
    return {
        "equipment": sorted(GEAR),
        "academy": sorted({*ACADEMY_GEAR, *(set(UNSTORABLE) & set(GEAR))}),
        "healing": sorted(KINDS),
        "ammo": sorted({*AMMUNITION, *ARROWS}),
        "usable": [601, 602, 611, 12323, 12324, 645, 656, 12016, 14533, *sorted(QUIVERS)],
        "material": sorted({*grouped, *(item for item in PAYS if item not in known)} - known),
        "card": [4001, 4002, 4035, 4133],
    }


def _places() -> tuple[str, str]:
    """How BagItem says where a thing is worn, and where it could be: a version before that change has other names."""
    from ro_agent.engine.types import BagItem

    return ("worn_in", "fits_in") if hasattr(BagItem, "worn_in") else ("equip_slots", "wear_slots")


def lot(dice: random.Random, things: dict[str, list[int]], index: int, item_id: int | None = None) -> Any:
    """One thing in some state, usually a plain one."""
    from ro_agent.engine.types import BagItem
    from ro_agent.rules.gear_table import GEAR

    sort = dice.choices(list(things), [6, 2, 3, 3, 3, 8, 1])[0]
    if item_id is None:
        item_id = dice.choice(things[sort])
    else:
        sort = next((name for name, ids in things.items() if item_id in ids), "material")
    category: str | None = "equipment" if sort in ("equipment", "academy") else sort
    gear = GEAR.get(item_id) if category == "equipment" else None
    slots = gear.slots if gear is not None else 0
    worn_in, fits_in = _places()

    def rarely(value: Any, usual: Any, share: float = 0.04) -> Any:
        return value if dice.random() < share else usual

    on = category == "equipment" and dice.random() < 0.2
    return BagItem(
        index,
        item_id,
        1 if category == "equipment" else dice.choice([1, 2, 5, 12, 30, 80, 200, 700]),
        f"{item_id}-{index}",
        f"物品{item_id}",
        rarely(None, category, 0.02),
        dice.choice([0, 10, 50, 100, 400]),
        equipped=on or (category == "ammo" and dice.random() < 0.1),
        **{worn_in: slots if on else 0, fits_in: rarely(0, slots)},
        identified=rarely(None, category != "equipment" or dice.random() < 0.8, 0.02),
        damaged=rarely(True, rarely(None, False)) if category == "equipment" else False,
        refine=rarely(None, rarely(4, 0, 0.08), 0.02),
        cards=rarely(None, rarely((4001,), rarely((254, 0, 1), ())), 0.02),
        options=rarely(1, 0),
        bound=rarely(True, None),
        favorite=rarely(True, False),
        grade=rarely(1, 0, 0.02),
        rented=rarely(True, False, 0.02),
    )


def _quests_of(plan: Any) -> list[Any]:
    chapters = (plan.job_quests, plan.eden_quests, plan.skill_quests)
    return [quest for chapter in chapters for quest in chapter.values()]


def made_up(dice: random.Random, plan: Any, things: dict[str, list[int]], frame: Any, jobs: list[int]) -> Any:
    """A situation: who we are, what is in the bag and in the storage, how far the trip and the quests have come."""
    from ro_agent.behavior.memory import Memory
    from ro_agent.behavior.situation import Situation
    from ro_agent.behavior.town.state import Trip
    from ro_agent.engine.ports import PlanContext
    from ro_agent.engine.types import ActionKind, Mode, Quest, SkillState, SkillTarget, StorageState

    memory = Memory()
    ids: list[int] = []
    log: list[Any] = []
    job_id, wanted = dice.choice(jobs), _quests_of(plan)
    if wanted and dice.random() < 0.7:
        quest = dice.choice(wanted)
        if quest.before and dice.random() < 0.9:
            job_id = dice.choice(sorted(quest.before))
        steps = [step for step in quest.steps if step.when.quests]
        if steps and dice.random() < 0.8:
            step = dice.choice(steps)
            log = [Quest(dice.choice(sorted(step.when.quests)), complete=dice.choice([True, False, None]))]
        asked = [item.item for step in quest.steps for item in step.items if not item.quest]
        ids += [item for item in (*asked, *quest.keep, *quest.gifts) if dice.random() < 0.6][:12]
        if dice.random() < 0.7:
            memory.quest.job, memory.quest.order = quest.job, dice.choice([0, 0, 1, 2, 3])
            memory.quest.earning = dice.choice([0, 0, 0, 50_000])
    ids += [dice.choice([601, 602, 611, 1750, 501, 504, 909, 914]) for _ in range(3)]
    bag = [lot(dice, things, at + 2, item_id) for at, item_id in enumerate(ids)]
    bag += [lot(dice, things, len(bag) + at + 2) for at in range(dice.randint(5, 25))]
    stored = [lot(dice, things, at + 2) for at in range(dice.randint(0, 12))]
    zeny = dice.choice([None, 0, 90, 800, 3_000, 12_000, 45_000, 300_000, 5_000_000])
    ammo = next((item.item_id for item in bag if item.category == "ammo" and item.equipped), 0)
    held = any(item.equipped and (getattr(item, _places()[0]) or 0) & 2 for item in bag)
    me = replace(
        frame.self,
        job_id=job_id,
        base_level=dice.choice([1, 12, 45, 70, 99, 120, 200]),
        job_level=dice.choice([1, 9, 10, 40, 50, 60, 70]),
        zeny=zeny,
        weight=dice.choice([0, 2_000, 9_000, 18_000, 27_000]),
        max_weight=30_000,
        sp=dice.choice([0, 200]),
        ammo_item_id=ammo,
        weapon_broken=dice.random() < 0.05,
        attack_range=1 if not held else dice.choice([1, 5]),
        map=dice.choice(["prontera", "prt_fild08", "payon", "alberta"]),
    )
    skills = [SkillState(1, 9, SkillTarget.PASSIVE)]
    skills += [SkillState(147, 1, SkillTarget.SELF, sp_cost=10)] if dice.random() < 0.5 else []
    skills += [SkillState(40, 1, SkillTarget.SELF, sp_cost=10)] if dice.random() < 0.2 else []
    frame = replace(
        frame,
        self=me,
        bag=tuple(bag),
        skills=tuple(skills),
        quests=tuple(log),
        storage=StorageState(True, "personal", items=tuple(stored)) if dice.random() < 0.3 else None,
        unread=("quests",) if dice.random() < 0.03 else (),
        pay_once=dice.choice([None, None, None, 0, 5_000]),
    )
    town = memory.town
    town.weights = {item.item_id: item.unit_weight for item in (*bag, *stored)}
    town.stored = {item.item_id: item.amount for item in stored} if dice.random() < 0.7 else {}
    town.unsold = {item.fingerprint for item in bag if dice.random() < 0.05}
    town.broken = {item.index: item.item_id for item in bag if item.damaged is False and dice.random() < 0.03}
    town.traded = {item.item_id for item in bag if dice.random() < 0.05}
    if dice.random() < 0.6:
        trip = town.trip = Trip("bag", "包包", 0, leaving=dice.random() < 0.3)
        trip.done = {name for name in ("storage", "shop", "repair", "identify") if dice.random() < 0.3}
        trip.short, trip.poor = dice.choice([(None, False), (True, False), (False, False), (True, True)])
        trip.sells = frozenset(item.item_id for item in bag if dice.random() < 0.05)
        trip.leftover = {item.fingerprint for item in bag if dice.random() < 0.05}
        trip.cleared = {item.item_id for item in stored if dice.random() < 0.1}
        for kind in (ActionKind.SHOP_SELL, ActionKind.STORAGE_PUT, ActionKind.STORAGE_TAKE):
            trip.refused[kind] = {item.item_id: "伺服器拒絕" for item in (*bag, *stored) if dice.random() < 0.04}
    context = PlanContext(frame, plan, (), Mode.ACTIVE)
    return Situation(context, memory, (), None, True), tuple(stored)


def looked_at(s: Any, stored: tuple[Any, ...]) -> dict[str, Any]:
    """What would happen to each thing, by its place in the bag."""
    from ro_agent.behavior import survey
    from ro_agent.behavior.town import goods

    # Older versions have all of it in goods.
    name = "ro_agent.behavior.town.storing"
    storing: Any = import_module(name) if find_spec(name) is not None else goods
    sold = {move.item.index: move.amount for move in goods.to_sell(s)}
    put = {move.item.index: move.amount for move in storing.to_store(s)}
    out = storing.for_sale_in(s, stored)
    trip = s.memory.town.trip
    shown = survey.look(s.context, s.memory, True).bag or ()
    screen = {thing.index: f"{thing.fate.name} {thing.moves}：{thing.why}" for thing in shown}
    return {
        "things": [
            [i.index, i.item_id, i.category, i.amount, sold.get(i.index, 0), put.get(i.index, 0), screen.get(i.index)]
            for i in s.frame.bag
        ],
        "out": None if out is None else [out.item_id, storing.fits_to_sell(s, out)],
        "short": None if trip is None else [trip.short, trip.poor],
        # Told alike by the frame before and the one after it.
        "again": [[m.item.index, m.amount] for m in goods.to_sell(s)] == [[k, v] for k, v in sold.items()],
    }


def write_lists(tree: Path, folder: Path) -> None:
    """What both draw from. Each with the tables of its own version drew other bags as soon as one had a row more."""
    sys.path[:0] = [str(tree / "src")]
    from ro_agent.rules.gear_table import LINE_OF

    (folder / DRAWN_FROM).write_text(json.dumps([kinds(), sorted(LINE_OF)]), encoding="utf-8")


def look_here(tree: Path, out: Path, rounds: int, seed: int) -> None:
    """The child's side: every bag, with the code of one version."""
    sys.path[:0] = [str(tree / part) for part in CODE]
    import ro_agent

    assert tree in Path(ro_agent.__file__ or "").resolve().parents, f"loaded the wrong version: {ro_agent.__file__}"
    from town_fakes import Town

    things, jobs = json.loads((out.parent / DRAWN_FROM).read_text(encoding="utf-8"))
    frame = Town().world.frame(1)
    with (out / "bags.jsonl").open("w", encoding="utf-8") as file:
        for name, plan in load_plans(tree, out).items():
            for number in range(rounds):
                dice = random.Random(f"{seed}/{name}/{number}")
                s, stored = made_up(dice, plan, things, frame, jobs)
                line = {"plan": name, "number": number, "job": s.me.job_id, **looked_at(s, stored)}
                file.write(json.dumps(line, ensure_ascii=False) + "\n")


# --- the two versions side by side -------------------------------------------------------------------------------


def start(tree: Path, out: Path, rounds: int, seed: int) -> subprocess.Popen[bytes]:
    out.mkdir()
    own = {"PYTHONPATH": str(tree / "src"), "PYTHONHASHSEED": "0", "PYTHONUTF8": "1", "PYTHONDONTWRITEBYTECODE": "1"}
    command = [sys.executable, str(HERE), "--look", str(tree), "--out", str(out), "--rounds", str(rounds)]
    with (out / "errors.txt").open("w", encoding="utf-8") as errors:
        return subprocess.Popen([*command, "--seed", str(seed)], cwd=out, env={**os.environ, **own}, stderr=errors)


def compare(old: Path, new: Path, most: int) -> int:
    a, b = ((out / "bags.jsonl").read_text(encoding="utf-8").splitlines() for out in (old, new))
    things, fates, differ, words = 0, Counter[str](), 0, Counter[tuple[str, str]]()
    for x, y in zip(a, b, strict=True):
        was, now = json.loads(x), json.loads(y)
        things += len(was["things"])
        fates.update("賣" if t[4] else "存" if t[5] else "留" for t in was["things"])
        if x == y:
            continue
        where = f"{was['plan']} 第 {was['number']} 包（職業 {was['job']}）"
        for name in ("out", "short", "again"):
            if was[name] != now[name]:
                differ += 1
                if differ <= most:
                    print(f"不同　{where}：{name} 舊 {was[name]}，新 {now[name]}")
        for t, u in zip(was["things"], now["things"], strict=True):
            if t[4:6] != u[4:6] or (t[6] or "").split("：")[0] != (u[6] or "").split("：")[0]:
                differ += 1
                if differ <= most:
                    print(f"不同　{where}：物品 {t[1]}（{t[2]}）× {t[3]}")
                    for title, values in (("舊", t), ("新", u)):
                        said = "，".join(f"{w} {v}" for w, v in zip(SAID, values[4:], strict=True))
                        print(f"  {title}：{said}")
            elif t[6] != u[6]:
                words[t[6], u[6]] += 1
    counted = "、".join(f"{fate} {number:,}" for fate, number in fates.most_common())
    print(f"{len(a):,} 個背包、{things:,} 樣東西（{counted}）")
    for (was_said, is_said), number in words.most_common(most):
        print(f"只有說明不同 × {number:,}\n  舊：{was_said}\n  新：{is_said}")
    if differ:
        print(f"有 {differ:,} 處不同")
    elif words:
        print(f"去處完全相同，畫面的說明有 {sum(words.values()):,} 處不同")
    else:
        print("去處和畫面的說明都完全相同")
    return 1 if differ or words else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="比較兩個版本對同一批假背包的處理：賣、存、留和畫面上的說明")
    parser.add_argument("--against", default="HEAD", help="舊版的 commit（預設 HEAD，也就是比還沒 commit 的修改）")
    parser.add_argument("--rounds", type=int, default=20, help="每個方案幾個背包（預設 20）")
    parser.add_argument("--seed", type=int, default=1, help="換一個數字就是另一批背包")
    parser.add_argument("--most", type=int, default=10, help="最多印幾處不同（預設 10）")
    parser.add_argument("--scratch", type=Path, help="暫存資料夾放哪裡（預設環境變數 S，再來是系統的暫存資料夾）")
    parser.add_argument("--look", type=Path, help=argparse.SUPPRESS)
    parser.add_argument("--out", type=Path, help=argparse.SUPPRESS)
    asked = parser.parse_args()
    if asked.look is not None:
        look_here(asked.look, asked.out, asked.rounds, asked.seed)
        return 0
    began, new_tree = time.monotonic(), this_version()
    commit = git(new_tree, "rev-parse", "--verify", f"{asked.against}^{{commit}}").decode().strip()
    scratch = asked.scratch or Path(os.environ.get("S") or tempfile.gettempdir())
    scratch.mkdir(parents=True, exist_ok=True)
    sweep(scratch)
    with tempfile.TemporaryDirectory(prefix=PREFIX, dir=scratch, ignore_cleanup_errors=True) as made:
        folder = Path(made).resolve()
        trees = {"舊版": unpack(new_tree, commit, folder / "old"), "新版": new_tree}
        outs = {name: folder / f"out-{at}" for at, name in enumerate(trees)}
        write_lists(new_tree, folder)
        looking = {name: start(tree, outs[name], asked.rounds, asked.seed) for name, tree in trees.items()}
        try:
            for name, process in looking.items():
                if process.wait():
                    print(f"{name} 沒有跑完：\n{(outs[name] / 'errors.txt').read_text(encoding='utf-8')[-3000:]}")
                    return 2
        finally:
            for process in looking.values():
                process.kill()
                process.wait()
        code = compare(outs["舊版"], outs["新版"], asked.most)
    print(f"花了 {time.monotonic() - began:.0f} 秒")
    return code


if __name__ == "__main__":
    raise SystemExit(main())
