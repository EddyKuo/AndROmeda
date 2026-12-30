"""The stories of the episodes, piece by piece: which are on, which one comes next, and what shows that one is over."""

from __future__ import annotations

import json
from collections.abc import Callable
from dataclasses import replace
from pathlib import Path
from typing import Any

import pytest
from quest_world import PRESETS
from test_eden_quests import at
from test_lessons import loader

from ro_agent.behavior import outfit
from ro_agent.behavior.job_quest import chains, offers, progress, wear
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Halt, Situation
from ro_agent.behavior.town import potions, storing
from ro_agent.config import exp_quests, gear_goals, job_quests
from ro_agent.config.job_quests import FINISHED, JobQuest, QuestStep, When, read_stories
from ro_agent.config.profile import ConfigError, LoadedProfile
from ro_agent.engine.types import ActionKind, BagItem, Intent, Quest
from ro_agent.home import story_list
from ro_agent.sources.mock_town import JELLOPY, new_item

ON = "    story_quests: true\n    exp_quests: false\n"
RIFT, CAMP, MINE, LAST = "裂縫的調查", "前線的營地", "礦山的老人", "礦山的真相"
ERRAND = "營地的便當"
HOUR = 3_600_000


def step(quest: int, **more: Any) -> dict[str, Any]:
    when = {"quests": [quest]} if quest else {"no_quest": True}
    npc = {"npcs": [["prontera", 150, 150]], "town": "prontera", "near": ["prontera"]}
    return {"when": when, "do": "talk", **npc, "answers": [], **more}


def row(name: str, chapter: str, quests: list[int], after: tuple[str, ...] = (), **chain: Any) -> dict[str, Any]:
    level = 60 if chapter == "石溪鎮" else 20
    return {
        "job": f"story:{name}",
        "family": "story",
        "name": name,
        "ids": [],
        "from": [],
        "zeny": 0,
        "awaits": [],
        "base_level": level,
        "quests": quests,
        "keep": [],
        "weapon": None,
        "steps": [step(0), *(step(quest) for quest in quests)],
        "chain": {"kind": "chapter", "levels": [level, 275], "chapter": chapter, "after": after, **chain},
    }


# As the generator makes them: what only a later piece has shows that this one is over, and what it takes over from the
# one before is no beginning.
ROWS = [
    row(RIFT, "夢羅克", [900, 901], logged=[902], opens=["裂縫地圖"]),
    row(CAMP, "夢羅克", [901, 902], after=(RIFT,), left=[901]),
    row(MINE, "石溪鎮", [910]),
    row(LAST, "石溪鎮", [911], after=(MINE, CAMP)),
    row(ERRAND, "夢羅克", [920], after=(RIFT,), kind="daily", again=921, base=20),
]
STORIES = [RIFT, CAMP, MINE, LAST]


@pytest.fixture(autouse=True)
def stories(monkeypatch: pytest.MonkeyPatch) -> None:
    known = {quest.name: quest for quest in map(job_quests.from_data, ROWS)}
    monkeypatch.setattr(job_quests, "read_stories", lambda presets: known)


def loaded(folder: Path, more: str) -> LoadedProfile:
    return loader(folder, more=more).load("小弓")


def found(s: Situation) -> str:
    s.quest = chains.find(s)
    return s.quest.name if s.quest is not None else ""


def with_log(s: Situation, *quests: int) -> Situation:
    log = tuple(Quest(quest_id=quest) for quest in quests)
    return replace(s, context=replace(s.context, frame=replace(s.frame, quests=log)))


def with_bag(s: Situation, *items: int) -> Situation:
    bag = tuple(new_item(at, item, 1) for at, item in enumerate(items, 2))
    return replace(s, context=replace(s.context, frame=replace(s.frame, bag=bag)))


def test_what_a_story_needs_is_kept_while_the_story_waits(tmp_path: Path) -> None:
    s = at(tmp_path, 60, ON)
    kept = dict(s.profile.story_quests)
    kept[CAMP] = replace(kept[CAMP], keep=frozenset({6304}))
    s = replace(s, context=replace(s.context, profile=replace(s.profile, story_quests=kept)))
    # On a trip to the shops no quest is on.
    assert with_log(s, 902).quest is None and 6304 in progress.keeps(with_log(s, 902))
    # The quest that the piece before has left is no beginning, and without one nothing waits.
    assert 6304 not in progress.keeps(with_log(s, 901))
    assert 6304 not in progress.keeps(with_log(s, 910))


def test_the_fruits_for_the_patient_are_not_eaten(tmp_path: Path) -> None:
    fruit, s = 607, at(tmp_path, 60, ON)
    kept = dict(s.profile.story_quests)
    kept[CAMP] = replace(kept[CAMP], keep=frozenset({fruit}))
    s = replace(s, context=replace(s.context, profile=replace(s.profile, story_quests=kept)))
    assert potions.saved(with_log(s, 902), fruit)
    assert not potions.saved(with_log(s, 901), fruit) and not potions.saved(with_log(s, 910), fruit)


def test_what_a_piece_needs_is_gathered_before_it_begins(tmp_path: Path) -> None:
    s = at(tmp_path, 60, ON)
    kept = dict(s.profile.story_quests)
    chain = kept[CAMP].chain
    assert chain is not None
    kept[CAMP] = replace(kept[CAMP], chain=replace(chain, needs=((6304, 6),)))
    s = replace(s, context=replace(s.context, profile=replace(s.profile, story_quests=kept)))
    # Not before it is the next one.
    assert 6304 not in progress.keeps(s) and not progress.for_a_story(s)
    s = with_log(s)
    s.memory.chains.finished.add(RIFT)
    assert 6304 in progress.keeps(s)
    assert [(item, amount) for item, amount, _ in storing.to_take(s) if item == 6304] == [(6304, 6)]
    # Some of them are handed in on the way: nobody fetches others.
    assert not progress.for_a_story(with_log(s, 902))


# Of level 3 and of level 4, both for an archer of Base 60.
GAKKUNG, DRAGON_WING, BOTH_HANDS = 1714, 1724, 34
ORDER = "拿龍翼弓敲開裝置"


def with_bows(s: Situation, *bows: tuple[int, bool], log: tuple[int, ...] = ()) -> Situation:
    """``bows``: which, and whether it is in the hand."""
    bag = tuple(
        BagItem(at, bow, 1, f"{bow}-0", str(bow), "equipment", 100, fits_in=BOTH_HANDS)
        if not held
        else BagItem(at, bow, 1, f"{bow}-0", str(bow), "equipment", 100, equipped=True, worn_in=BOTH_HANDS)
        for at, (bow, held) in enumerate(bows, 2)
    )
    bag = tuple(replace(item, identified=True, refine=0, cards=(), options=0) for item in bag)
    return with_log(replace(s, context=replace(s.context, frame=replace(s.frame, bag=bag))), *log)


def barred(s: Situation) -> Situation:
    """The second step of the old man in the mine yields only to a weapon of level 4."""
    known = dict(s.profile.story_quests)
    first, second = known[MINE].steps
    known[MINE] = replace(known[MINE], steps=(first, replace(second, weapon_level=4)))
    return replace(s, context=replace(s.context, profile=replace(s.profile, story_quests=known)))


@pytest.mark.parametrize(
    ("bows", "log", "goes"),
    [
        (((GAKKUNG, True),), (), False),
        (((DRAGON_WING, True),), (), True),
        (((GAKKUNG, True), (DRAGON_WING, False)), (), True),
        # Begun, and the bow is gone: not before there is another one.
        (((GAKKUNG, True),), (910,), False),
    ],
)
def test_a_piece_that_asks_for_a_weapon_of_a_level_waits_for_one(
    tmp_path: Path, bows: tuple[tuple[int, bool], ...], log: tuple[int, ...], goes: bool
) -> None:
    s = barred(with_bows(at(tmp_path, 60, ON), *bows, log=log))
    s.memory.chains.finished |= {RIFT, CAMP}
    assert (found(s) == MINE) is goes


def test_that_weapon_is_taken_in_hand_beside_the_device(tmp_path: Path) -> None:
    s = barred(with_bows(at(tmp_path, 60, ON), (GAKKUNG, True), (DRAGON_WING, False), log=(910,)))
    s.quest = s.profile.story_quests[MINE]
    device = s.quest.steps[1]
    out = wear.arm(s, s.memory.quest, device, ORDER)
    assert isinstance(out, Intent) and out.kind is ActionKind.EQUIP and out.args["index"] == 3
    # The other one goes on again, but not before the device is broken.
    assert s.memory.town.undressed == [(GAKKUNG, 0, ())]
    s = barred(with_bows(s, (GAKKUNG, False), (DRAGON_WING, True), log=(910,)))
    assert wear.arm(s, s.memory.quest, device, ORDER) is None and outfit.put_on(s) is None
    over = with_log(s)
    again = outfit.put_on(over)
    assert isinstance(again, Intent) and again.kind is ActionKind.EQUIP and again.args["index"] == 2


def test_that_weapon_is_kept_until_the_device_is_behind_us(tmp_path: Path) -> None:
    """The piece begins with it in the bag, and the first way leads to a town."""
    s = barred(with_bows(at(tmp_path, 60, ON), (GAKKUNG, True), (DRAGON_WING, False)))
    s.quest = s.profile.story_quests[MINE]
    assert DRAGON_WING in progress.keeps(s) and GAKKUNG not in progress.keeps(s)
    # It may still go into the hand for being the better one.
    assert DRAGON_WING not in progress.asks_for(s)
    more = QuestStep(when=When(quests=(911,)), do="talk")
    later = replace(s.quest, quests=frozenset({910, 911}), steps=(*s.quest.steps, more))
    s = with_log(s, 911)
    s.profile.story_quests[MINE] = s.quest = later
    assert DRAGON_WING not in progress.keeps(s)


def test_one_such_weapon_is_kept_for_a_piece_that_has_not_begun(tmp_path: Path) -> None:
    """Seen live: a ranger with a better bow in the hand sold the other one on the first trip to a shop, and nobody can
    buy it back."""
    older = 1744
    s = barred(with_bows(at(tmp_path, 60, ON), (GAKKUNG, True), (DRAGON_WING, False), (older, False)))
    # The better one of the two, and no more than that.
    assert older in progress.keeps(s) and DRAGON_WING not in progress.keeps(s)
    held = barred(with_bows(at(tmp_path, 60, ON), (older, True), (DRAGON_WING, False)))
    assert DRAGON_WING not in progress.keeps(held)
    over = barred(with_bows(at(tmp_path, 60, ON), (GAKKUNG, True), (DRAGON_WING, False)))
    over.memory.chains.finished.add(MINE)
    assert DRAGON_WING not in progress.keeps(over)


def test_without_such_a_weapon_the_player_is_told(tmp_path: Path) -> None:
    s = barred(with_bows(at(tmp_path, 60, ON), (GAKKUNG, True), log=(910,)))
    out = wear.arm(s, s.memory.quest, s.profile.story_quests[MINE].steps[1], ORDER)
    assert isinstance(out, Halt) and "武器等級 4" in out.reason


@pytest.mark.parametrize(("log", "next_one"), [((), MINE), ((902,), CAMP)])
def test_a_begun_piece_goes_on_with_what_is_left_of_its_things(
    tmp_path: Path, log: tuple[int, ...], next_one: str
) -> None:
    """Without them it is not begun; but they are handed in one after the other."""
    s = at(tmp_path, 60, ON)
    kept = dict(s.profile.story_quests)
    chain = kept[CAMP].chain
    assert chain is not None
    kept[CAMP] = replace(kept[CAMP], chain=replace(chain, needs=((6304, 6),)))
    s = replace(s, context=replace(s.context, profile=replace(s.profile, story_quests=kept)))
    s.memory.chains.finished.add(RIFT)
    found = chains.find(with_log(s, *log))
    assert found is not None and found.name == next_one


def test_off_unless_asked_for(tmp_path: Path) -> None:
    assert not loaded(tmp_path, "").story_quests
    assert [*loaded(tmp_path, ON).story_quests] == [*STORIES, ERRAND]


def test_a_chapter_brings_what_has_to_be_done_before_it(tmp_path: Path) -> None:
    """Whoever names chapters wants them done: no other word is needed for it."""
    assert [*loaded(tmp_path, "    story_quests: {chapters: [夢羅克]}\n").story_quests] == [RIFT, CAMP, ERRAND]
    assert [*loaded(tmp_path, "    story_quests: {chapters: [石溪鎮]}\n").story_quests] == STORIES
    assert not loaded(tmp_path, "    story_quests: {enabled: false, chapters: [夢羅克]}\n").story_quests


@pytest.mark.parametrize(
    ("never", "left"),
    [("夢羅克", [MINE, LAST]), (CAMP, [RIFT, MINE, LAST, ERRAND])],
)
def test_what_is_not_wanted(tmp_path: Path, never: str, left: list[str]) -> None:
    assert [*loaded(tmp_path, f"    story_quests: {{enabled: true, never: [{never}]}}\n").story_quests] == left


@pytest.mark.parametrize("option", ["chapters", "never", "done"])
def test_a_name_that_there_is_not_is_a_mistake(tmp_path: Path, option: str) -> None:
    with pytest.raises(ConfigError, match="夢洛克"):
        loaded(tmp_path, f"    story_quests: {{enabled: true, {option}: [夢洛克]}}\n")


def test_what_the_player_has_done_himself(tmp_path: Path) -> None:
    """The game does not tell which quests are over. Also for the dailies when the stories are off."""
    profile = loaded(tmp_path, f"    story_quests: {{enabled: false, done: [{CAMP}]}}\n")
    assert not profile.story_quests and profile.stories_done == {RIFT, CAMP}
    assert LoadedProfile.from_snapshot(json.loads(json.dumps(profile.to_snapshot()))).stories_done == {RIFT, CAMP}
    assert found(at(tmp_path, 70, "    story_quests: {enabled: true, done: [夢羅克]}\n")) == MINE


def test_a_snapshot_has_the_pieces(tmp_path: Path) -> None:
    profile = loaded(tmp_path, ON)
    again = LoadedProfile.from_snapshot(json.loads(json.dumps(profile.to_snapshot())))
    assert again.story_quests == profile.story_quests


def rich(world: Any) -> None:
    world.me = replace(world.me, zeny=100_000)


def test_one_after_the_other(tmp_path: Path) -> None:
    s = at(tmp_path, 70, ON, rich)
    assert found(s) == RIFT
    s.memory.chains.finished.add(RIFT)
    s.memory.chains.name = ""
    assert found(s) == CAMP
    s.memory.chains.finished.add(CAMP)
    s.memory.chains.name = ""
    assert found(s) == MINE
    s.memory.chains.finished.add(MINE)
    s.memory.chains.name = ""
    assert found(s) == LAST


def until(monkeypatch: pytest.MonkeyPatch, **last: int) -> None:
    rows = [json.loads(json.dumps(one)) for one in ROWS[:2]]
    for one, name in zip(rows, ("rift", "camp"), strict=True):
        one["chain"]["levels"][1] = last[name]
    monkeypatch.setattr(
        job_quests, "read_stories", lambda presets: {q.name: q for q in map(job_quests.from_data, rows)}
    )


@pytest.mark.parametrize(("camp", "goes"), [(275, RIFT), (60, "")])
def test_a_piece_is_not_too_late_while_a_later_one_waits_for_it(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, camp: int, goes: str
) -> None:
    """The president of Lighthalzen is for Base 135 up, and what comes before him was closed from Base 131 on."""
    until(monkeypatch, rift=40, camp=camp)
    assert found(at(tmp_path, 70, ON, rich)) == goes


def test_a_piece_is_too_late_when_the_later_one_is_done(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    until(monkeypatch, rift=40, camp=275)
    s = at(tmp_path, 70, ON, rich)
    s.memory.chains.finished.add(CAMP)
    assert found(s) == ""


def test_not_before_its_level_nor_without_money(tmp_path: Path) -> None:
    assert found(at(tmp_path, 19, ON, rich)) == ""
    assert found(at(tmp_path, 20, ON, rich)) == RIFT
    assert found(at(tmp_path, 20, ON, lambda w: setattr(w, "me", replace(w.me, zeny=49_000)))) == ""


def test_a_quest_of_a_later_piece_shows_that_this_one_is_over(tmp_path: Path) -> None:
    """After a new start without the file that remembers it."""
    s = with_log(at(tmp_path, 70, ON, rich), 902)
    assert found(s) == CAMP and s.memory.chains.finished == {RIFT}


def test_half_of_a_piece_done_by_hand_is_carried_on(tmp_path: Path) -> None:
    """What comes before it may be named by nothing in the log, and nobody there has anything to say any more."""
    s = with_log(at(tmp_path, 70, "    story_quests: {chapters: [石溪鎮], never: [夢羅克]}\n", rich), 911)
    assert found(s) == LAST


def test_the_last_piece_shows_all_before_it(tmp_path: Path) -> None:
    s = with_log(at(tmp_path, 70, ON, rich), 911)
    s.quest = s.profile.story_quests[LAST]
    s.memory.chains.name = LAST
    s.memory.quest = QuestMemory(job="story:" + LAST, order=FINISHED)
    assert chains.is_over(s) and s.memory.chains.finished == {RIFT, CAMP, MINE, LAST}


def test_what_the_piece_before_left_is_no_beginning(tmp_path: Path) -> None:
    """Else it would go before all others, and be done with no money and at any level."""
    s = with_log(at(tmp_path, 70, ON, rich), 901)
    s.memory.chains.finished |= {RIFT}
    camp = s.profile.story_quests[CAMP]
    assert not chains._begun(s, camp) and progress.begun(s, camp)
    assert chains._begun(with_log(s, 902), camp)


def test_how_far_a_piece_is_outlasts_a_new_start(tmp_path: Path) -> None:
    """Between two quests nothing in the log tells it."""
    s = at(tmp_path, 70, ON, rich)
    mine = s.profile.story_quests[MINE]
    s.memory.quest = QuestMemory(job=mine.job, order=5)
    progress.keep_receipt(s, mine)
    assert s.memory.paid == {mine.job: 5}
    s.quest = mine
    s.memory.chains.name = MINE
    # Given up: whoever is asked next time is asked from the beginning.
    assert chains.give_up(s) and not s.memory.paid
    assert s.memory.chains.rests.why_not(MINE, s.now)


@pytest.mark.parametrize(
    ("errands", "level_takes", "goes"),
    [("worth", 1_000, True), ("worth", 1_001, False), ("all", 1_001, True), ("off", 1_000, False)],
)
def test_an_errand_of_every_day_comes_after_the_stories(
    tmp_path: Path, errands: str, level_takes: int, goes: bool
) -> None:
    s = at(tmp_path, 70, f"    story_quests: {{chapters: [夢羅克], never: [{CAMP}], errands: {errands}}}\n", rich)
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.me, base_exp_next=level_takes))))
    assert found(s) == RIFT
    s.memory.chains.finished.add(RIFT)
    s.memory.chains.name = ""
    assert found(s) == (ERRAND if goes else "")


@pytest.mark.parametrize(("log", "goes"), [((), True), ((920,), True), ((920, 921), True), ((921,), False)])
def test_an_errand_whose_time_to_wait_begins_when_it_is_taken(tmp_path: Path, log: tuple[int, ...], goes: bool) -> None:
    """Mora: both quests come into the log together. After a new start the work was left undone until the next day."""
    s = with_log(
        at(tmp_path, 70, f"    story_quests: {{chapters: [夢羅克], never: [{CAMP}], errands: all}}\n", rich), *log
    )
    s.memory.chains.finished.add(RIFT)
    assert found(s) == (ERRAND if goes else "")


def test_an_errand_goes_on_when_the_guard_has_taken_the_certificate(tmp_path: Path) -> None:
    certificate, s = JELLOPY, at(tmp_path, 70, "    story_quests: {chapters: [夢羅克], errands: all}\n", rich)
    known = dict(s.profile.story_quests)
    chain = known[ERRAND].chain
    assert chain is not None
    known[ERRAND] = replace(known[ERRAND], chain=replace(chain, needs=((certificate, 1),)))
    s = with_bag(replace(s, context=replace(s.context, profile=replace(s.context.profile, story_quests=known))))
    s.memory.chains.finished |= {RIFT, CAMP}
    assert found(s) == ""
    assert found(with_bag(s, certificate)) == ERRAND
    s.memory.quest.job = known[ERRAND].job
    assert found(s) == ERRAND and found(with_log(s, 920)) == ERRAND
    # Handed in.
    assert found(s) == ""


def inside(s: Situation, place: str) -> Situation:
    return replace(s, context=replace(s.context, frame=replace(s.frame, self=replace(s.frame.self, map=place))))


@pytest.mark.parametrize(("ends_in", "rests"), [(HOUR, HOUR), (None, chains.REST_MS)])
def test_a_private_instance_is_over_when_we_are_out_of_it(tmp_path: Path, ends_in: int | None, rests: int) -> None:
    """No quest of its own is in the log meanwhile, only the time to wait, which began at its door. And the next time it
    is as soon as that is over."""
    s = at(tmp_path, 70, "    story_quests: {chapters: [夢羅克], errands: all, done: [前線的營地]}\n", rich)
    known = dict(s.profile.story_quests)
    room = QuestStep(when=When(map="1@begi"), do="trial")
    known[ERRAND] = replace(known[ERRAND], steps=(room, known[ERRAND].steps[0]))
    s = replace(s, context=replace(s.context, profile=replace(s.context.profile, story_quests=known)))
    home = s.frame.self.map or ""
    assert found(s) == ERRAND
    s.memory.quest.job = known[ERRAND].job
    rest = Quest(quest_id=921, ends_at_ms=None if ends_in is None else s.now + ends_in)
    s = replace(s, context=replace(s.context, frame=replace(s.frame, quests=(rest,))))
    # Still at the door, with the time already running.
    assert found(s) == ERRAND
    assert found(inside(s, "1@begi")) == ERRAND
    # After a restart in there it is this one, whatever else could be done.
    s.memory.chains.name = ""
    assert found(inside(s, "1@begi")) == ERRAND
    assert found(inside(s, home)) == ""
    until = s.memory.chains.rested.about(ERRAND).until_ms
    assert until == s.now + rests


def only_by_the_game(quest: JobQuest) -> JobQuest:
    return replace(quest, steps=tuple(step for step in quest.steps if step.when.quests))


def test_a_piece_that_the_game_begins_waits_for_it(tmp_path: Path) -> None:
    s = at(tmp_path, 70, "    story_quests: {chapters: [石溪鎮], never: [夢羅克]}\n", rich)
    known = {name: only_by_the_game(quest) for name, quest in s.profile.story_quests.items()}
    s = replace(s, context=replace(s.context, profile=replace(s.context.profile, story_quests=known)))
    assert found(s) == ""
    assert found(with_log(s, 910)) == MINE


def test_an_errand_that_another_one_opens_waits_for_it(tmp_path: Path) -> None:
    """The report on the dig is written when the machines have been seen to on the same day (7616 before 7617)."""
    s = at(tmp_path, 70, "    story_quests: {chapters: [夢羅克], errands: all, done: [前線的營地]}\n", rich)
    known = dict(s.profile.story_quests)
    opened = replace(known[ERRAND].steps[0], when=replace(known[ERRAND].steps[0].when, no_quest=False, quests=(930,)))
    known[ERRAND] = replace(known[ERRAND], steps=(opened, *known[ERRAND].steps[1:]))
    s = replace(s, context=replace(s.context, profile=replace(s.context.profile, story_quests=known)))
    assert found(s) == ""
    assert found(with_log(s, 930)) == ERRAND


def daily(change: Callable[[LoadedProfile], LoadedProfile], s: Situation) -> Situation:
    return replace(s, context=replace(s.context, profile=change(s.context.profile)))


def test_a_daily_quest_waits_for_the_story_that_opens_it(tmp_path: Path) -> None:
    quest = next(q for q in exp_quests.read(PRESETS).known.values() if q.reward is not None and q.reward.again)
    assert quest.reward is not None
    quest = replace(quest, reward=replace(quest.reward, after=(CAMP,)))
    s = at(tmp_path, 70, ON, rich)
    assert not offers._is_open(s, quest)
    # We have it, so somebody has done the story before we came. That is written down.
    assert offers._is_open(with_log(s, min(quest.quests)), quest) and CAMP in s.memory.chains.finished
    assert offers._is_open(s, quest)
    s.memory.chains.finished.clear()
    assert offers._is_open(daily(lambda p: replace(p, stories_done=frozenset({CAMP})), s), quest)


def test_the_list_beside_the_settings() -> None:
    quest = next(q for q in exp_quests.read(PRESETS).known.values() if q.reward is not None)
    assert quest.reward is not None
    hunts = {quest.name: replace(quest, reward=replace(quest.reward, after=(RIFT,)))}
    text = story_list(job_quests.read_stories(PRESETS), hunts)
    assert all(f"【{name}】" in text for name in (RIFT, CAMP, MINE, LAST, quest.name))
    assert "════ 夢羅克 ════" in text and "做完打開：裂縫地圖" in text and f"要先做完：夢羅克的「{CAMP}」" in text


# --- what is really there ---


def test_an_errand_of_a_story_is_none_of_the_eden_group() -> None:
    assert job_quests.from_data(ROWS[-1]).goal == f"劇情任務「{ERRAND}」"


def test_no_two_quests_have_one_name() -> None:
    """The settings for a hunt are found by it (config/job_quests.find)."""
    stories, others = read_stories.__wrapped__(PRESETS), [*job_quests.read_chains(PRESETS)]
    others += [*exp_quests.read(PRESETS).known, *job_quests.read(PRESETS), *job_quests.read_for_skills(PRESETS)]
    assert not {*stories} & {*others, *gear_goals.read(PRESETS).pieces}


def test_the_settings_for_each_hunt_of_a_story_load(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(job_quests, "read_stories", read_stories)
    own = loader(tmp_path, more=ON)
    profile = own.load("小弓")
    for quest in profile.story_quests.values():
        for gathering in (one for one in quest.steps if one.do == "gather"):
            for item in gathering.items:
                for place in range(len(item.places)):
                    name = job_quests.gather_name(profile.name, quest, gathering, item, place)
                    assert own.load(name).settings.config.lock_map.map, name


def test_an_errand_whose_end_has_to_be_told_is_not_over_yet(tmp_path: Path) -> None:
    """Seen live: five bags of cookies were brought round, nothing was left in the log, and nobody went back to Jana."""
    s = at(tmp_path, 70, ON, rich)
    told = job_quests.from_data(row(ERRAND, "夢羅克", [920], kind="daily", again=921, base=20))
    last = replace(told.steps[0], when=replace(told.steps[0].when, orders=(5,)))
    s.quest = replace(told, steps=(last, *told.steps))
    s.memory.chains.name, s.memory.chains.taken = ERRAND, True
    s.memory.quest = QuestMemory(job=told.job, order=5)
    s.memory.paid[told.job] = 5
    assert not chains.is_over(s)
    s.memory.quest.order = FINISHED
    assert chains.is_over(s) and not s.memory.paid


def test_a_daily_round_that_the_story_went_through_as_well_begins_and_ends(tmp_path: Path) -> None:
    """Seen live: Fili's flowers are watered once in his story and then every day. All five quests were taken for what
    the story had left behind: the round did not count as done, and Fili was asked three times more."""
    s = at(tmp_path, 70, ON, rich)
    told = job_quests.from_data(row(ERRAND, "夢羅克", [920], kind="daily", again=921, base=20))
    assert told.chain is not None
    s.quest = replace(told, chain=replace(told.chain, left=frozenset(told.quests), after=(CAMP,)))
    c = s.memory.chains
    # While the story is not over they are its own.
    assert not chains._begun(with_log(s, 920), s.quest)
    c.finished.add(CAMP)
    assert chains._begun(with_log(s, 920), s.quest) and not chains._begun(with_log(s, 921), s.quest)
    c.name, c.taken, s.memory.quest = ERRAND, True, QuestMemory(job=told.job)
    assert chains.is_over(s) and c.rested.why_not(ERRAND, s.now)
