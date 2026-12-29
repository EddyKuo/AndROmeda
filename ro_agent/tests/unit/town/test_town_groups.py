"""Kinds of loot with one word for all: ``"@食物": sell``."""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import replace
from pathlib import Path

import pytest
from town_fakes import Town

from ro_agent.behavior import groups
from ro_agent.behavior.job_quest import progress
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.situation import Situation
from ro_agent.behavior.town import storing
from ro_agent.config.catalog import JsonCatalog
from ro_agent.config.loader import FileProfileLoader
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Mode, SkillState, SkillTarget
from ro_agent.rules.bag import BAG_SLOTS
from ro_agent.rules.keep_table import GROUPS, SELL, STORE
from ro_agent.rules.worth_table import PAYS
from ro_agent.sources.mock_town import FIELD, JELLOPY, SPARE_BOW, TownWorld, demo_profile, new_item

PRESETS = Path(__file__).parents[3] / "presets"
NAME = next(iter(GROUPS))


def load(folder: Path, each: str, more: str = "") -> LoadedProfile:
    file = folder / "設定.yaml"
    file.write_text(f"items:\n  each:\n    {each}\n{more}plans:\n  甲:\n    route: pay_fild02\n", encoding="utf-8")
    return FileProfileLoader(PRESETS, None, JsonCatalog.demo(), None, file).load("甲")


def test_a_group_is_one_row(tmp_path: Path) -> None:
    items = load(tmp_path, f'"@{NAME}": skip').settings.items
    assert items.groups[NAME] == "skip" and set(items.groups) <= set(GROUPS)


@pytest.mark.parametrize(
    ("each", "said"), [('"@沒有": sell', "這些分類"), (f'"@{NAME}": {{ keep: 5 }}', "一整類"), (f'"@{NAME}": 5', "")]
)
def test_what_is_wrong_is_told(tmp_path: Path, each: str, said: str) -> None:
    with pytest.raises(ConfigError) as caught:
        load(tmp_path, each)
    assert said in "\n".join(str(problem) for problem in caught.value.problems)


async def trip(
    monkeypatch: pytest.MonkeyPatch,
    words: Mapping[str, str],
    *,
    stored: int = 0,
    most: int = 0,
    full: bool = False,
    **items: object,
) -> Town:
    """Home once, with ten jellopies in the bag, of which nothing else is said."""
    monkeypatch.setattr(groups, "GROUPS", {"果凍": {JELLOPY: most}})
    monkeypatch.setitem(PAYS, JELLOPY, 300)  # type: ignore[arg-type]

    def begins(world: TownWorld) -> None:
        world.bag = [i for i in world.bag if i.item_id != JELLOPY]
        world.bag.append(replace(new_item(90, JELLOPY, 10), category="material"))
        world.bag.append(new_item(100, SPARE_BOW, 2))
        if stored:
            world.stored = [replace(new_item(3, JELLOPY, stored), category="material")]
        if full:
            world.storage_max = 0
        # At 76 % of what can be carried, and with room again once the bow is away.
        world.me = replace(world.me, weight=6_100, max_weight=8_000)

    asked = {"sell_whitelist": [], "default_excess": "store", "equipment": "sell", "groups": dict(words), **items}
    town = await Town(begins, profile=demo_profile(asked)).begin()
    await town.until(lambda: town.world.me.map != FIELD)
    await town.until(lambda: town.world.me.map == FIELD)
    return town


@pytest.mark.parametrize(
    ("word", "others", "in_bag", "in_storage"),
    [("sell", False, 0, 0), ("store", True, 0, 10), ("keep", True, 10, 0), ("", True, 0, 0), ("", False, 0, 10)],
)
async def test_the_word_for_the_group_goes_before_that_for_all_others(
    monkeypatch: pytest.MonkeyPatch, word: str, others: bool, in_bag: int, in_storage: int
) -> None:
    town = await trip(monkeypatch, {"果凍": word} if word else {}, sell_others=others)
    assert (town.world.has(JELLOPY), town.world.has_stored(JELLOPY)) == (in_bag, in_storage)


@pytest.mark.parametrize(
    ("stored", "most", "clears", "left"),
    [
        (50, 50, False, 50),
        (45, 50, False, 50),
        (0, 6, False, 6),
        (0, 50, False, 10),
        (90, 50, True, 50),
        (90, 50, False, 90),
    ],
)
async def test_of_some_things_a_number_is_enough(
    monkeypatch: pytest.MonkeyPatch, stored: int, most: int, clears: bool, left: int
) -> None:
    """Seen live: 11 of a thing went from the storage to the bag and back, eight times a second."""
    town = await trip(monkeypatch, {"果凍": "store"}, stored=stored, most=most, clear_storage=clears)
    assert (town.world.has(JELLOPY), town.world.has_stored(JELLOPY)) == (0, left)
    assert len(town.did(ActionKind.STORAGE_TAKE)) == clears and len(town.did(ActionKind.STORAGE_PUT)) <= 2
    sold = sum(
        row["amount"] for sale in town.did(ActionKind.SHOP_SELL) for row in sale["items"] if row["item_id"] == JELLOPY
    )
    assert sold == stored + 10 - left


@pytest.mark.parametrize(("stored", "word", "left"), [(120, "sell", 30), (0, "sell", 10), (25, "sell", 30)])
async def test_what_a_quest_will_ask_for_stays_and_the_rest_is_sold(
    monkeypatch: pytest.MonkeyPatch, stored: int, word: str, left: int
) -> None:
    """Seen live: 201 of a thing were more than the 30 for the quest and came out to be sold; then the storage had none,
    all 201 went back, and so on each trip."""
    monkeypatch.setattr(progress, "many_later", lambda s: {JELLOPY: 30})
    town = await trip(monkeypatch, {"果凍": word}, stored=stored, most=0, clear_storage=True)
    assert (town.world.has(JELLOPY), town.world.has_stored(JELLOPY)) == (0, left)
    took, put = (
        [row for row in town.did(kind) if row["item_id"] == JELLOPY]
        for kind in (ActionKind.STORAGE_TAKE, ActionKind.STORAGE_PUT)
    )
    assert len(took) == (stored > 30) and len(put) <= 1


async def test_what_the_storage_has_no_room_for_does_not_keep_the_rest_from_being_sold(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    town = await trip(monkeypatch, {"果凍": "store"}, most=6, full=True)
    assert (town.world.has(JELLOPY), town.world.has_stored(JELLOPY)) == (6, 0)


@pytest.mark.parametrize(("clears", "lot", "left"), [(True, 24, 0), (True, 2, 2), (False, 24, 24)])
async def test_what_is_to_be_sold_comes_out_of_the_storage(
    monkeypatch: pytest.MonkeyPatch, clears: bool, lot: int, left: int
) -> None:
    town = await trip(monkeypatch, {"果凍": "sell"}, stored=lot, clear_storage=clears)
    assert town.world.has_stored(JELLOPY) == left and town.did(ActionKind.SHOP_SELL)


def test_the_row_of_the_item_goes_before_its_group(tmp_path: Path) -> None:
    items = load(tmp_path, '"@others": sell').settings.items
    assert items.sell_others and items.groups.get(NAME) != "sell"
    assert storing.LOT_ZENY == 1_000 and BAG_SLOTS == 100


def test_the_defaults_name_every_group(tmp_path: Path) -> None:
    items = load(tmp_path, "傑勒比結晶: sell").settings.items
    assert items.groups == {**dict.fromkeys(STORE, "store"), **dict.fromkeys(SELL, "sell")}
    assert set(items.groups) == set(GROUPS) and items.clear_storage


def test_the_others_are_what_is_in_no_group(tmp_path: Path) -> None:
    items = load(tmp_path, '"@others": store').settings.items
    assert items.groups["食物"] == "sell" and items.default_excess == "store" and not items.sell_others


def test_the_word_of_the_player_goes_before_the_default(tmp_path: Path) -> None:
    items = load(tmp_path, '"@食物": store\n    "@精煉材料": sell').settings.items
    assert (items.groups["食物"], items.groups["精煉材料"]) == ("store", "sell")


ARCHER, HUNTER, KNIGHT = 3, 11, 7
MATCH, CRAFTING = 7035, 147


def watch(profile: LoadedProfile, job: int, *, learned: bool) -> Situation:
    world = Town().world
    world.me = replace(world.me, job_id=job)
    if learned:
        world.skills.append(SkillState(CRAFTING, 1, SkillTarget.SELF, "", 10, 0, 0, cast_ms=0, ready_at_ms=0))
    return Situation(PlanContext(world.frame(1), profile, (), Mode.ACTIVE), Memory(), (), None, True)


@pytest.mark.parametrize(
    ("job", "learned", "more", "word", "ours"),
    [
        (KNIGHT, False, "", "sell", False),
        (KNIGHT, False, '"@製箭材料": store', "store", False),
        (ARCHER, False, "", "store", False),
        (HUNTER, False, "", "store", False),
        # The plan for arrows says how much stays.
        (HUNTER, True, "", "sell", True),
        (HUNTER, True, '"@製箭材料": store', "store", False),
        (HUNTER, True, '"@製箭材料": skip', "skip", False),
    ],
)
def test_what_arrows_are_made_of_is_sold_by_who_makes_none(
    tmp_path: Path, job: int, learned: bool, more: str, word: str, ours: bool
) -> None:
    s = watch(load(tmp_path, more or "傑勒比結晶: sell"), job, learned=learned)
    assert groups.word_for(s, MATCH) == (word, "製箭材料") and groups.arrows_of_it(s, MATCH) is ours
    # What lies in the storage may be there for the archer of the same account.
    assert groups.enough(s, MATCH, of_the_account=True) == (None if word == "skip" else GROUPS["製箭材料"][MATCH])


def test_with_the_switch_off_an_archer_sells_them_too(tmp_path: Path) -> None:
    s = watch(load(tmp_path, "傑勒比結晶: sell\n  craft_arrows: { enabled: false }"), HUNTER, learned=True)
    assert groups.word_for(s, MATCH) == ("sell", "製箭材料") and not groups.arrows_of_it(s, MATCH)
