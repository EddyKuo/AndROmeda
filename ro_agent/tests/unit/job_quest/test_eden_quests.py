"""The quests of the Eden Group: which are on, which one comes next, when one is over, and that it is remembered."""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass, replace
from pathlib import Path

import pytest
from quest_world import PRESETS
from test_lessons import GROUND, LEARNED, LessonWorld, Run, loader, seen

from ro_agent.behavior import ground_risk
from ro_agent.behavior.job_quest import chains, choice, dialog, offers, progress, rewards, way
from ro_agent.behavior.job_quest.state import QuestMemory, QuestTalk
from ro_agent.behavior.keeping import Keeping
from ro_agent.behavior.situation import Halt, Situation
from ro_agent.behavior.town import way_out
from ro_agent.behavior.town.places import Place
from ro_agent.behavior.town.state import PACING_MS, TownMemory
from ro_agent.config import exp_quests
from ro_agent.config.job_quests import FINISHED, Answer, JobQuest, read_chains
from ro_agent.config.profile import ConfigError
from ro_agent.engine.types import ActionKind, Frame, HelperState, JsonValue, Quest, QuestObjective
from ro_agent.home import eden_list
from ro_agent.sources.mock_town import NAMES, TOWN, WEIGHTS, WING, Npc, Page, Script, TownWorld, new_item
from ro_agent.telemetry.characters import CharacterFiles

CHAINS, HUNTS = read_chains(PRESETS), exp_quests.read(PRESETS).known
DESERT, CULVERT = CHAINS["伊甸園訓練一 征服沙漠"], CHAINS["伊甸園訓練一 征服地下水道"]
for thing in (918, 1289, 1658, 1705, 1714, 1748, 18106, 18514, 2456, 2458, 2473, 2560, 2571, 5583, 6549, 15011, 15031):
    NAMES.setdefault(thing, str(thing))
    WEIGHTS.setdefault(thing, 10)
RIFT = CHAINS["高階訓練 異界"]
HONEY, TICKETS = CHAINS["運送蜂蜜"], CHAINS["好運彩券換經驗"]
ON = "    eden_quests: true\n    exp_quests: false\n"
ALL = "    eden_quests: {enabled: true, gear: false, lessons: false, boards: all}\n"


def at(folder: Path, level: int, more: str = ON, change: Callable[[LessonWorld], None] = lambda w: None) -> Situation:
    def made(world: LessonWorld) -> None:
        world.me = replace(world.me, base_level=level, base_exp_next=1_000)
        world.bag.append(new_item(89, WING, 3))
        change(world)

    s = seen(folder, made, "prt_fild08", more)
    # The frame of the mock world has no log until something is in it.
    frame = replace(s.frame, quests=s.frame.quests or ())
    # And without a route the step of it need not be loaded first.
    return replace(s, context=replace(s.context, frame=frame, profile=replace(s.profile, training=None)))


def found(s: Situation) -> JobQuest | None:
    """Which one is chosen now, if it is one of these."""
    s.quest = chains.find(s)
    return s.quest


def as_a_hunter(world: LessonWorld) -> None:
    world.me = replace(world.me, job_id=11)


def only(s: Situation, quest: JobQuest) -> Situation:
    return replace(s, context=replace(s.context, profile=replace(s.context.profile, eden_quests={quest.name: quest})))


def names(s: Situation) -> set[str]:
    return {*s.profile.eden_quests, *(n for n, q in s.profile.exp_quests.known.items() if q.family == "eden")}


@pytest.mark.parametrize(
    ("more", "gear", "lessons", "hunts"),
    [
        ("", False, False, False),
        ("    exp_quests: true\n", False, False, True),
        ("    eden_quests: true\n", True, True, True),
        ("    eden_quests: {enabled: true, gear: false}\n", False, True, True),
        ("    eden_quests: {enabled: true, lessons: false, boards: off}\n", True, False, False),
    ],
)
def test_what_is_on(tmp_path: Path, more: str, gear: bool, lessons: bool, hunts: bool) -> None:
    # The list of gear asks for courses of its own accord (below).
    profile = loader(tmp_path, more="    items: { gear: { goals: false } }\n" + more).load("小弓")
    kinds = {quest.chain.kind for quest in profile.eden_quests.values() if quest.chain}
    families = {quest.family for quest in profile.exp_quests.known.values()}
    assert ("gear" in kinds, "lesson" in kinds, "eden" in families) == (gear, lessons, hunts)
    # The enchantment is for whoever asks for it, and the other hunts are not turned on by this.
    assert "craft" not in kinds and (("society" in families) is ("exp_quests" in more))


def test_whoever_names_the_map_still_gets_the_courses(tmp_path: Path) -> None:
    near = loader(tmp_path, "prt_fild08", ON).load("小弓")
    assert near.eden_quests and not near.exp_quests.known
    assert loader(tmp_path, "prt_fild08", ALL).load("小弓").exp_quests.known


LISTED = "    eden_quests: false\n    job_change: [{to: 風鷹狩獵者}]\n"


def test_what_the_list_of_gear_wants_from_a_course_needs_no_other_switch(tmp_path: Path) -> None:
    """Seen live: two novices who waited for the ninjas reached Base 65 with the knife of the academy."""
    profile = loader(tmp_path, more=LISTED).load("小弓")
    # A course that is left out by default is not done for the list either.
    never = {*profile.settings.config.eden_quests.never}
    assert never & profile.gear_goals.courses and profile.eden_quests
    assert profile.eden_quests.keys() == profile.gear_goals.courses - never
    quest = found(at(tmp_path, 30, LISTED))
    assert quest is not None and quest.name in profile.gear_goals.courses
    without = LISTED + "    items: {gear: {enabled: true, goals: false}}\n"
    assert not loader(tmp_path, more=without).load("小弓").eden_quests


def test_one_that_is_not_wanted(tmp_path: Path) -> None:
    more = f"    eden_quests: {{enabled: true, never: [{HONEY.name}]}}\n"
    assert HONEY.name not in loader(tmp_path, more=more).load("小弓").eden_quests


def test_a_name_that_there_is_not_is_a_mistake(tmp_path: Path) -> None:
    more = "    eden_quests: {enabled: true, never: [運送牛奶]}\n"
    with pytest.raises(ConfigError, match="運送牛奶"):
        loader(tmp_path, more=more).load("小弓")


def test_the_list_beside_the_settings_has_all_the_names() -> None:
    text = eden_list(CHAINS, HUNTS)
    ours = [name for name, quest in HUNTS.items() if quest.family == "eden"]
    assert len(ours) > 100 and all(f"【{name}】" in text for name in (*CHAINS, *ours))


@pytest.mark.parametrize(("level", "name"), [(12, DESERT.name), (20, CULVERT.name), (45, "伊甸園訓練三 征服獸人村")])
def test_the_course_of_our_level(tmp_path: Path, level: int, name: str) -> None:
    quest = found(at(tmp_path, level))
    assert quest is not None and quest.name == name and quest.aside


@pytest.mark.parametrize(
    ("bow", "refine", "armour", "goes"),
    [
        (None, 0, None, True),
        # Its own bow: a later course makes that one stronger.
        (1748, 0, 15011, True),
        (18106, 0, 15011, False),
        (1705, 0, 15011, True),
        (1714, 0, 15011, True),
        (1714, 20, 15011, False),
    ],
)
def test_no_course_for_gear_that_is_no_better(
    tmp_path: Path, bow: int | None, refine: int, armour: int | None, goes: bool
) -> None:
    def dressed(world: LessonWorld) -> None:
        worn = [(bow, 34), (armour, 16), (2458, 64), (2560, 4), (5583, 256)] if bow and armour else []
        world.bag = [item for item in world.bag if not item.equipped]
        world.bag += [
            replace(new_item(60 + at, item, 1, refine=refine), equipped=True, worn_in=slots)
            for at, (item, slots) in enumerate(worn)
        ]

    s = at(tmp_path, 62, change=dressed)
    assert rewards.are_better(s, (1748, 13051, 15011, 2458, 2560, 5583)) is goes


def test_one_that_was_begun_goes_on_at_any_level(tmp_path: Path) -> None:
    log = (Quest(7130, "", True, (QuestObjective(1107, "狼", 3, 10),)),)
    quest = found(at(tmp_path, 45, change=lambda world: setattr(world, "quests", list(log))))
    assert quest == DESERT


def test_whoever_has_the_gear_has_done_the_courses_of_that_step(tmp_path: Path) -> None:
    s = at(tmp_path, 20, change=lambda world: world.bag.append(new_item(90, 2456, 1)))
    quest = found(s)
    assert {DESERT.name, CULVERT.name} <= s.memory.chains.finished
    assert quest is None or (quest.chain is not None and quest.chain.group != "gear_1")


@pytest.mark.parametrize("by", ["words", "order"])
def test_over_when_somebody_says_so(tmp_path: Path, by: str) -> None:
    s = at(tmp_path, 12)
    assert found(s) == DESERT and DESERT.chain is not None
    s.memory.quest = QuestMemory(job=DESERT.job)
    if by == "words":
        s.memory.quest.heard = f"保亞\n{DESERT.chain.finished[0]}\n"
    else:
        s.memory.quest.order = FINISHED
    assert found(s) is not DESERT and DESERT.name in s.memory.chains.finished


def test_the_last_word_counts_while_its_window_closes(tmp_path: Path) -> None:
    done = [Quest(9173, "", True, ())]
    s = at(tmp_path, 40, ON.replace("true", "{enabled: true, gear: false}", 1))
    known = {"附魔教學": CHAINS["附魔教學"]}
    s = replace(s, context=replace(s.context, profile=replace(s.profile, eden_quests=known)))
    quest = found(s)
    assert quest is not None and quest.name == "附魔教學"
    s.memory.quest = QuestMemory(job=quest.job, talk=QuestTalk("1:1", s.now, s.now, quest.steps[-1], quest.goal))
    s = replace(s, context=replace(s.context, frame=replace(s.frame, quests=done)))
    # Until the window is seen to be gone it is still ours.
    assert found(s) is quest
    assert chains.is_over(s) and quest.name in s.memory.chains.finished and not s.memory.chains.rests.of


def test_one_that_kills_us_is_left_for_later(tmp_path: Path) -> None:
    s = at(tmp_path, 12)
    assert found(s) == DESERT
    died = replace(s, context=replace(s.context, counters={"deaths": 3}))
    assert found(died) is None and s.memory.chains.rests.levels() == {DESERT.name: 15}
    assert found(died) is not DESERT


@pytest.mark.parametrize(("deaths", "died", "goes"), [(1.6, 0, True), (1.6, 1, True), (9.7, 0, False)])
def test_a_course_that_stays_open_waits_for_a_safer_way(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch, deaths: float, died: int, goes: bool
) -> None:
    """Seen live: a wanderer of Base 101 with 6,000 Zeny died five times in nine minutes on the way over man_fild01."""
    monkeypatch.setattr(ground_risk, "deaths_an_hour", lambda s, place: deaths if place == "man_fild01" else 0.0)
    s = only(at(tmp_path, 101, change=as_a_hunter), RIFT)
    s = replace(s, context=replace(s.context, counters={"deaths": died}))
    assert (found(s) == RIFT) is goes
    assert s.memory.chains.rests.levels() == ({} if goes else {RIFT.name: 104})


def test_the_first_death_on_such_a_way_ends_it_for_now(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    risk = {"man_fild01": 1.6}
    monkeypatch.setattr(ground_risk, "deaths_an_hour", lambda s, place: risk.get(place, 0.0))
    s = only(at(tmp_path, 101, change=as_a_hunter), RIFT)
    assert found(s) == RIFT
    risk["man_fild01"] = 9.7
    assert found(s) == RIFT, "in the middle of it nothing changes"
    assert found(replace(s, context=replace(s.context, counters={"deaths": 1}))) is not RIFT


def test_a_course_of_a_few_levels_is_not_put_off(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    """There is no later for it."""
    monkeypatch.setattr(ground_risk, "deaths_an_hour", lambda s, place: 9.7)
    assert found(at(tmp_path, 12)) == DESERT


def test_nor_is_it_gone_to_after_a_new_start(tmp_path: Path) -> None:
    book = CharacterFiles(tmp_path, lambda: "127.0.0.1:7900")
    before = Keeping(book)
    s = at(tmp_path, 12)
    before.recall(s.memory, s.frame)
    s.memory.chains.rests.put_off(DESERT.name, level=15)
    assert before.write(s.memory, s.frame)
    for level, goes in ((14, False), (15, True)):
        s = at(tmp_path, level)
        Keeping(book).recall(s.memory, s.frame)
        assert (found(s) == DESERT) is goes


def test_one_that_does_not_work_out_is_closed(tmp_path: Path) -> None:
    s = at(tmp_path, 12)
    assert found(s) == DESERT and "征服沙漠" in chains.give_up(s)
    assert found(s) is not DESERT


def test_the_errands_rest_for_a_day(tmp_path: Path) -> None:
    s = at(tmp_path, 26, ALL)
    c = s.memory.chains
    quest = found(s)
    assert quest is not None and quest.chain is not None and quest.chain.kind == "daily"
    # Taken, and gone from the log again.
    c.taken = True
    s.memory.quest = QuestMemory(job=quest.job)
    following = found(s)
    assert following is not quest and c.rested.why_not(quest.name, s.now)


@pytest.mark.parametrize(("amount", "goes"), [(19, False), (20, True), (45, True)])
def test_tickets_need_tickets(tmp_path: Path, amount: int, goes: bool) -> None:
    s = at(tmp_path, 105, ALL, lambda world: world.bag.append(new_item(90, 6549, amount)))
    assert (found(s) == TICKETS) is goes


def test_answers_for_a_job_or_a_thing_in_the_bag(tmp_path: Path) -> None:
    s = at(tmp_path, 60, change=lambda world: world.bag.append(new_item(90, 1289, 1)))
    job = s.me.job_id or 0
    for answer, ours in (
        (Answer("a", "a"), True),
        (Answer("a", "a", jobs=(job,)), True),
        (Answer("a", "a", jobs=(job + 1,)), False),
        (Answer("a", "a", has=1289), True),
        (Answer("a", "a", has=1290), False),
        (Answer("a", "a", plain=1289), True),
        (Answer("a", "a", plain=1290), False),
    ):
        assert dialog._is_ours(s, answer) is ours


def test_only_one_of_a_board_at_a_time(tmp_path: Path) -> None:
    ours = [quest for quest in HUNTS.values() if quest.reward and 11115 in quest.reward.shares]
    assert len(ours) == 10
    first, other = ours[0], ours[1]
    log = [Quest(next(iter(first.quests)), "", True, (QuestObjective(None, "", 0, 10),))]
    s = at(tmp_path, 20, ALL, lambda world: setattr(world, "quests", log))
    assert offers._worth(s, s.memory.offers, other) == 0


def test_what_is_only_brought_counts_by_the_bag(tmp_path: Path) -> None:
    quest = next(quest for quest in HUNTS.values() if 3256 in quest.quests)
    log = [Quest(3256, "", True, ())]
    for amount, left in ((0, 67), (15, 34), (30, 0)):

        def made(world: LessonWorld, amount: int = amount) -> None:
            world.quests = log
            if amount:
                world.bag.append(new_item(90, 918, amount))

        s = at(tmp_path, 60, ALL, made)
        assert offers._left(s, quest) == left and offers._is_done(s, quest) is (left == 0)


def test_the_settings_for_each_hunt_of_a_course_load(tmp_path: Path) -> None:
    from ro_agent.config.job_quests import gather_name

    loads = loader(tmp_path, more=ON)
    for quest in CHAINS.values():
        for step in quest.steps:
            if step.do == "gather" and step.items[0].places:
                profile = loads.load(gather_name("小弓", quest, step, step.items[0], 0))
                assert profile.settings.config.lock_map.map == step.items[0].places[0].map


def test_pacing_before_a_door_is_no_way_forward() -> None:
    world = LessonWorld(0, 1)
    world.enter(TOWN, (150, 180), expected=True)
    town = TownMemory()
    for second in range(0, 200):
        world.now_ms = second * 1_000
        world.me = replace(world.me, cell=(150 + second % 3, 180))
        town._see_place(world.frame(second))
        # Each step is new, and still nobody gets anywhere.
        assert town.stands(world.now_ms, world.now_ms) is (second >= PACING_MS // 1_000)
    world.me = replace(world.me, cell=(170, 180))
    town._see_place(world.frame(200))
    assert not town.stands(world.now_ms, world.now_ms)


def test_out_of_the_hall_on_foot_without_a_wing(tmp_path: Path) -> None:
    def in_the_hall(world: LessonWorld) -> None:
        world.enter("moc_para01", (38, 36), expected=True)
        world.bag = [item for item in world.bag if item.item_id != WING]

    s = at(tmp_path, 26, ALL, in_the_hall)
    s.memory.quest = QuestMemory()
    out = way_out.instead(s, Halt("no_route", "到不了 prt_fild08"))
    assert out is not None and s.memory.town.way_out is not None


@pytest.mark.parametrize(
    ("cell", "wings", "walks"), [((131, 221), 3, False), ((40, 60), 3, True), ((131, 221), 0, True)]
)
def test_from_the_other_end_of_a_bad_map_the_warper_is_the_shorter_way(
    tmp_path: Path, cell: tuple[int, int], wings: int, walks: bool
) -> None:
    """Seen live: 301 cells through monsters back to the examiner of the undersea tunnel, and all potions were gone. The
    stop of the floor above is 16 cells from him."""
    step = next(step for step in CHAINS["伊甸園訓練三 征服海底都市"].steps if step.far)
    s = at(tmp_path, 70)
    bag = tuple(item for item in s.frame.bag if item.item_id != WING)
    bag = (*bag, new_item(89, WING, wings)) if wings else bag
    frame = replace(s.frame, self=replace(s.me, map="iz_dun04", cell=cell), bag=bag)
    s = replace(s, context=replace(s.context, frame=frame))
    assert way._walks(s, step, "iz_dun04", Place("iz_dun04", (43, 46))) is walks


def test_what_a_course_gave_is_worn_during_the_next_one(tmp_path: Path) -> None:
    """Seen live: the bow, the uniform and the boots of the first advanced course stayed in the bag through the next,
    for a course sells none of its own gear."""

    def rewarded(world: LessonWorld) -> None:
        world.bag += [new_item(61, 15031, 1), new_item(62, 18106, 1)]
        # A hunter: these courses are for second jobs.
        world.me = replace(world.me, job_id=11)
        world.quests = [Quest(7224, "", True, (QuestObjective(1, "三葉鐵甲蟲", 1, 30),))]

    s = at(tmp_path, 86, ON + "    items: { craft_arrows: { enabled: false } }\n", rewarded)
    quest = found(s)
    assert quest is not None and quest.name == "高階訓練 艾音布羅克"
    assert {15031, 18106} <= progress.keeps(s) and not {15031, 18106} & progress.asks_for(s)


@pytest.mark.parametrize(
    ("level", "log", "kind"),
    [
        # The last step of one that was begun, and a new one for its gear: both are for the full-grown, too.
        (99, 7228, "gear"),
        (99, 0, "gear"),
        # Only experience: no.
        (30, 0, None),
    ],
)
def test_the_full_grown_still_go_for_gear(tmp_path: Path, level: int, log: int, kind: str | None) -> None:
    """Seen live: a hunter became 99/50 with the last monster of a course and went home without the reward."""

    def grown(world: LessonWorld) -> None:
        world.me = replace(world.me, job_id=11, job_level=50, job_exp_next=999_999_999)
        world.quests = [Quest(log, "", None, ())] if log else []

    gear = "" if level == 99 else ", gear: false"
    more = f"    eden_quests: {{enabled: true{gear}}}\n    items: {{ craft_arrows: {{ enabled: false }} }}\n"
    s = at(tmp_path, level, more, grown)
    me = replace(s.me, base_exp_next=99_999_999, job_exp_next=999_999_999)
    s = replace(s, context=replace(s.context, frame=replace(s.frame, self=me)))
    quest = found(s)
    assert (quest.chain.kind if quest and quest.chain else None) == kind
    assert not log or (quest is not None and log in quest.quests)


@pytest.mark.parametrize(
    ("log", "owned", "goes"),
    [
        # Two stones that a few among many stronger ones have (warlock.yaml): with what the Eden Group gives.
        (11107, False, True),
        # He has it, or stands before the next talk: on with the job.
        (11107, True, False),
        (11106, False, False),
    ],
)
def test_the_gear_is_fetched_before_the_hunt_among_stronger_monsters(
    tmp_path: Path, log: int, owned: bool, goes: bool
) -> None:
    """Seen live: a high wizard 99/70 hunted for the stones of the warlocks with the staff of Base 12 and cotton
    clothes, and died four times."""

    def grown(world: LessonWorld) -> None:
        world.me = replace(world.me, job_id=4010, job_level=70, zeny=60_000)
        world.quests = [Quest(log, "", None, ())]
        if owned:
            world.bag += [new_item(60 + i, piece, 1) for i, piece in enumerate((1658, 2473, 2571, 15031, 18514))]

    s = at(tmp_path, 99, "    job_change: [{to: 咒術士}]\n    eden_quests: {never: []}\n", grown)
    choice.choose(s)
    assert s.quest is not None
    assert (s.quest.chain is not None and s.quest.chain.kind == "gear") == goes, s.quest.name
    assert goes or s.quest.job == "Warlock"


# --- the lesson about enchanting -------------------------------------------------------------------

SCROLL, HALL = 12173, "moc_para01"
NAMES.setdefault(SCROLL, "傭兵卷軸")
WEIGHTS.setdefault(SCROLL, 10)


@dataclass
class HiringWorld(LessonWorld):
    """The scroll is gone from the bag at once, the mercenary comes when the character server has made him."""

    comes_after_ms: int = 2_000
    called_ms: int | None = None
    hired: int = 0

    def _carry_out(self, kind: ActionKind, args: dict[str, JsonValue]) -> bool:
        if kind is ActionKind.USE_ITEM and args["item_id"] == SCROLL:
            self._take(SCROLL, 1)
            self.called_ms = self.now_ms
            return True
        return super()._carry_out(kind, args)

    @property
    def helped(self) -> bool:
        return self.called_ms is not None and self.now_ms - self.called_ms >= self.comes_after_ms

    def frame(self, index: int) -> Frame:
        helper = HelperState("70", "傭兵", hp=256, max_hp=256, alive=True) if self.helped else None
        return replace(super().frame(index), mercenary=helper)


def manager(world: TownWorld) -> Script:
    assert isinstance(world, HiringWorld)
    if (yield Page("menu", "要雇用傭兵嗎？", ("雇用傭兵", "取消"))) != 0:
        return
    yield Page("menu", "哪一種？", ("1st Grade Spear Mercenary", "取消"))
    if (yield Page("menu", "7,000 Zeny，可以嗎？", ("是", "否"))) == 0:
        # He does not ask whether there is one already.
        world.me = replace(world.me, zeny=(world.me.zeny or 0) - 7_000)
        world.give(SCROLL, 1)
        world.hired += 1
        yield Page("close", "請好好使用。")


def instructor(world: TownWorld) -> Script:
    assert isinstance(world, HiringWorld)
    if not world.helped:
        yield Page("close", "你還沒雇傭兵喔。")
        return
    yield Page("menu", "看到你的傭兵了！", ("我好像沒聽清楚……", "取消"))
    world.quests = [Quest(9168, "", None, ())]
    yield Page("close", "再聽一次吧。")


@pytest.mark.parametrize("comes", [True, False])
async def test_a_mercenary_is_not_paid_for_twice(tmp_path: Path, comes: bool) -> None:
    """The scroll was used up, he was not there in the same moment, and the next one was paid for at once."""

    def begun(world: LessonWorld) -> None:
        world.enter(TOWN, (41, 330), expected=True)
        world.links |= {HALL: {TOWN: (150, 180)}}
        world.links[TOWN] |= {HALL: (34, 170)}
        world.npcs += [
            Npc(650, "傭兵公會相關人員", TOWN, (41, 337), manager),
            Npc(651, "新手教學男專家", HALL, (34, 178), instructor),
        ]
        world.quests = [Quest(9167, "", None, ())]
        world.skills.append(LEARNED)
        world.give(WING, 3)

    more = "    eden_quests: {enabled: true, gear: false, boards: off}\n    exp_quests: false\n"
    run = Run(tmp_path, begun, more=more, kind=HiringWorld)
    world = run.world
    assert isinstance(world, HiringWorld)
    if not comes:
        # Whatever went wrong with him: the training goes on without him.
        world.comes_after_ms = 10_000_000
        await run.until(lambda: any("先不做" in reason for reason in run.reasons), 1_000)
        await run.until(lambda: world.me.map == GROUND)
        assert world.hired == 1
        return
    await run.until(lambda: any(quest.quest_id == 9168 for quest in world.quests), 1_000)
    asked = [args for kind, args in world.done if kind is ActionKind.DIALOG_TALK]
    assert (world.hired, len(asked)) == (1, 2), run.reasons[-30:]


def test_the_deaths_of_the_run_before_are_not_taken_from_those_of_this_one(tmp_path: Path) -> None:
    """The run counts from zero again when the player starts anew: a course begun after two deaths was left at five."""
    s = at(tmp_path, 12)
    assert found(replace(s, context=replace(s.context, counters={"deaths": 2}))) == DESERT
    s.memory.forget("stop")
    assert found(s) == DESERT
    assert found(replace(s, context=replace(s.context, counters={"deaths": 3}))) is None
