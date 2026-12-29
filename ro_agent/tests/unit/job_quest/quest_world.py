"""The hunter's quest in the made-up world: the guild, the fields with the materials, and the arena with its traps,
after npc/jobs/2-1/hunter.txt. What the agent has to know it reads from presets/job_quests.json, as in the game."""

from __future__ import annotations

from collections.abc import Iterator
from dataclasses import dataclass, field, replace
from pathlib import Path

from ro_agent.behavior.job_quest.floor import Floor
from ro_agent.behavior.job_quest.progress import within
from ro_agent.behavior.town.warper_table import REGIONS
from ro_agent.config.job_quests import JobQuest, QuestStep, read
from ro_agent.engine import events
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    ChatRoom,
    Frame,
    Intent,
    JsonValue,
    Quest,
    SkillState,
    SkillTarget,
    TicketState,
)
from ro_agent.sources.mock_town import (
    ARROW,
    CATEGORIES,
    DEALER,
    FIELD,
    INDOORS,
    KAFRA,
    NAMES,
    RED_POTION,
    TOWN,
    WARPER,
    WEIGHTS,
    WING,
    Npc,
    Page,
    Script,
    TownWorld,
    kafra,
)
from ro_agent.sources.mock_town import standard as town_with_fields
from ro_agent.sources.mock_world import Monster

PRESETS = Path(__file__).parents[3] / "presets"
HUNTER = read(PRESETS)["獵人"]
FIRST, EXAM, SETS = 4001, 4000, tuple(range(4002, 4009))
ARENA = "job_hunte"
NECKLACE, SILVER_ARROW, HUNTER_BOW = 1007, 1751, 1718
WAITING_CELL, START_CELL = (176, 22), (90, 67)
# Where the guild saves whoever leaves the arena.
PAYON = ("payon", (104, 99))
NAMED, DECOY = "轉職用魔物", "獵人轉職用魔物"
GUIDE, SWITCH, EXIT = (173, 30, 183, 34), (92, 100, 94, 102), (87, 137, 91, 141)
ARCHER, HUNTER_ID = 3, 11

MATERIALS = {item.item: item for step in HUNTER.steps for item in step.items}
NAMES |= {number: item.name for number, item in MATERIALS.items() if number not in NAMES}
NAMES |= {NECKLACE: "慧眼", SILVER_ARROW: "銀箭矢", HUNTER_BOW: "獵弓"}
WEIGHTS |= {number: 10 for number in (*MATERIALS, NECKLACE, SILVER_ARROW) if number not in WEIGHTS}
WEIGHTS |= {HUNTER_BOW: 1500}
CATEGORIES |= {SILVER_ARROW: "ammo", HUNTER_BOW: "equipment"}


def step_of(quest: JobQuest, do: str, number: int) -> QuestStep:
    return next(step for step in quest.steps if step.do == do and number in step.when.quests)


ROOM_STEP = step_of(HUNTER, "trial", 4011)
GO_ON = ROOM_STEP.answers[0]


@dataclass
class HunterWorld(TownWorld):
    # Which list of materials the guild asks for.
    wanted: int = 4002
    room_users: int = 0
    in_room: bool = False
    # Runs of the arena: how many began, and how each ended.
    entered: int = 0
    ended: list[str] = field(default_factory=list)
    # So many times the arena throws us out without a reason of ours.
    unlucky: int = 0
    skill_points: int = 0
    failed_interview: bool = False
    # The menus come in the language of the server.
    english: bool = False

    def __post_init__(self) -> None:
        super().__post_init__()
        self.floor = Floor.of(ROOM_STEP.trial["arena"]["floor"])
        self.told_of: set[str] = set()
        self.fallen = 0
        self.began_ms = 0
        self.touching: str | None = None
        self.switched = False

    # --- the quest log ---

    def has_quest(self, number: int) -> bool:
        return any(quest.quest_id == number for quest in self.quests)

    def go_to(self, number: int) -> None:
        self.quests = [Quest(number, "轉職為獵人")]

    # --- fields: what lives there drops what is wanted ---

    def enter(self, name: str, cell: Cell, *, expected: bool) -> None:
        super().enter(name, cell, expected=expected)
        self.in_room, self.touching = False, None
        classes = {
            mob: item.item for item in MATERIALS.values() for p in item.places if p.map == name for mob, _ in p.hunt
        }
        for at, mob in enumerate(sorted(classes)):
            for n in range(3):
                self.add(Monster(700 + 10 * at + n, mob, f"怪{mob}", (cell[0] + 3 + n, cell[1] + 4 + at)))

    def _hit(self, monster: Monster, damage: int) -> None:
        super()._hit(monster, damage)
        if monster.hp > 0:
            return
        for item in MATERIALS.values():
            if any(p.map == self.me.map and monster.class_id in dict(p.hunt) for p in item.places):
                drop = self.ground[-1]
                self._item_seq += 1
                more = replace(drop, key=f"drop:{self._item_seq}", item_id=item.item, name=item.name)
                self.ground.append(more)
        if self.me.map == ARENA:
            if monster.name != NAMED:
                self.back("wrong")
                return
            self.fallen += 1
            if self.fallen == ROOM_STEP.trial["arena"]["count"]:
                self.monsters = []

    # --- the arena ---

    def back(self, why: str) -> None:
        self.ended.append(why)
        self.enter(ARENA, WAITING_CELL, expected=False)

    def begin_trial(self) -> None:
        self.entered += 1
        self.fallen, self.began_ms, self.switched = 0, self.now_ms, False
        self.respawn = False
        self.enter(ARENA, START_CELL, expected=False)
        self.monsters, self._graves = [], []
        for at, (x, y) in enumerate(ROOM_STEP.trial["arena"]["seen_at"]):
            self.add(Monster(800 + at, 1015, NAMED, (x, y), hp=60, bite=(0, 0)))
            self.add(Monster(820 + at, 1015, DECOY, (x + 1, y), hp=60, bite=(1, 3)))

    def advance(self, tick_ms: int) -> None:
        before = self.me.cell
        super().advance(tick_ms)
        if self.me.map != ARENA or self.me.alive is not True or self.me.cell is None:
            return
        me = self.me.cell
        if self.in_room and self.room_users == 0:
            self.begin_trial()
            return
        if within(tuple(ROOM_STEP.trial["arena"]["box"]), me):  # type: ignore[arg-type]
            if self.unlucky and self.now_ms - self.began_ms > 2_000:
                self.unlucky -= 1
                self.back("unlucky")
            elif self.now_ms - self.began_ms > ROOM_STEP.trial["arena"]["limit_ms"]:
                self.back("time")
            elif me != before and self.floor.kind(me) == "x":
                self.back("trap")
        self._touch(me)

    def _touch(self, me: Cell) -> None:
        there = {"guide": GUIDE}
        if self.fallen >= ROOM_STEP.trial["arena"]["count"]:
            there |= {"switch": SWITCH} | ({"exit": EXIT} if self.switched else {})
        now = next((name for name, area in there.items() if within(area, me)), None)
        if now is None or now == self.touching or self._page is not None:
            self.touching = now
            return
        self.touching = now
        self._stand_still("NoPath: the server does not walk there", state=TicketState.REJECTED)
        if now == "exit":
            self.ended.append("passed")
            self.go_to(4012)
            self.save_point = PAYON
            self.enter("payon_in03", (128, 7), expected=False)
        elif now == "guide":
            self.talk_to(Npc(900, "解說員", ARENA, (178, 32), guide))
        else:
            self.talk_to(Npc(901, "開關", ARENA, (93, 101), switch))

    def die(self) -> None:
        self.in_room = False
        self._stand_still("Dead", state=TicketState.REJECTED)
        self.me = replace(self.me, alive=False, hp=0)
        self.tell(events.DEATH)

    # --- orders ---

    def _why_refused(self, intent: Intent) -> str | None:
        if refused := super()._why_refused(intent):
            return refused
        if intent.kind is ActionKind.ROOM_ENTER and (self.me.map != ARENA or self.in_room):
            return "TargetLost: no NPC in sight keeps this room"
        if self.in_room and intent.kind in (ActionKind.MOVE_TO, ActionKind.ATTACK):
            return "Busy: in a chat room"
        return None

    def _carry_out(self, kind: ActionKind, args: dict[str, JsonValue]) -> bool:
        if kind is not ActionKind.ROOM_ENTER:
            return super()._carry_out(kind, args)
        self.in_room = True
        self.done.append((kind, dict(args)))
        return True

    def frame(self, index: int) -> Frame:
        seen = super().frame(index)
        rooms = (ChatRoom(77, "等候室", self.room_users, 10),) if self.me.map == ARENA else ()
        me = replace(seen.self, attack_target=self._attacking, attack_range=10, skill_points=self.skill_points)
        return replace(seen, rooms=rooms, in_room=self.in_room, self=me)

    def login_again(self) -> None:
        self.break_connection()
        self.reconnect()
        for kind in ActionKind:
            self.reconcile(kind, TicketState.CANCELLED)


# --- the people -----------------------------------------------------------------------------------


def _answers(world: HunterWorld, step: QuestStep) -> Iterator[tuple[str, ...]]:
    """One menu for each question, the right answer second."""
    for answer in step.answers:
        yield ("再見", answer.en if world.english else answer.zh, "不知道")


def guildsman(world: TownWorld) -> Script:
    assert isinstance(world, HunterWorld)
    if world.has_quest(4013) and world.has(NECKLACE):
        yield Page("next", "[獵人 公會員]\n恭喜！")
        if world.skill_points:
            yield Page("close", "請先把技能點用完。")
            return
        world.quests = []
        stack = next(item for item in world.bag if item.item_id == NECKLACE)
        world._remove(world.bag, stack.index, 1)
        world.me = replace(world.me, job_id=HUNTER_ID, job_level=1, job_name="獵人")
        world.give(HUNTER_BOW, 1)
        yield Page("next", "這是給你的弓。")
        yield Page("close", "好好打獵吧。")
        return
    if world.has_quest(EXAM) or not world.quests:
        # hunter.txt:196-264: the log says 4000 from the start on, but only who failed is spared the first questions.
        at = 1 if world.failed_interview else 0
        world.go_to(EXAM)
        for options in _answers(world, HUNTER.steps[at]):
            yield Page("next", "[獵人 公會員]\n下一題。")
            if (yield Page("menu", "[獵人 公會員]\n下一題。", options)) != 1:
                world.failed_interview = True
                yield Page("close", "不及格。")
                return
        world.go_to(FIRST)
    yield Page("close", "去找報名人員。")


def registrar(world: TownWorld) -> Script:
    assert isinstance(world, HunterWorld)
    yield Page("next", "[獵人公會 考試報名人員]\n你好。")
    if world.has_quest(FIRST):
        if (yield Page("menu", "你想成為獵人吧？", ("才不是。", "是的，沒錯。"))) == 1:
            world.go_to(world.wanted)
            yield Page("close", "去收集這些東西。")
        return
    for number in SETS:
        items = step_of(HUNTER, "gather", number).items
        if world.has_quest(number) and all(world.has(item.item) >= item.count for item in items):
            for item in items:
                world._take(item.item, item.count)
            world.go_to(4009 if number < 4006 else 4010)
            yield Page("next", "都帶來了。")
            yield Page("close", "去斐揚找公會會長。")
            return
    yield Page("close", "東西還沒帶齊。")


def master(world: TownWorld) -> Script:
    assert isinstance(world, HunterWorld)
    if world.has_quest(4012):
        world.give(NECKLACE, 1)
        world.go_to(4013)
        yield Page("close", "把這個拿給公會員。")
        return
    if not any(world.has_quest(number) for number in (4009, 4010, 4011)):
        yield Page("close", "你是誰？")
        return
    if (yield Page("menu", "[獵人]\n準備好了嗎？", ("聽說明。", "開始考試。", "離開。"))) == 1:
        if not world.has_quest(4011):
            world.give(SILVER_ARROW, 200)
        world.go_to(4011)
        yield Page("next", "加油。")
        world.enter(ARENA, WAITING_CELL, expected=False)


def guide(world: TownWorld) -> Script:
    assert isinstance(world, HunterWorld)
    world.save_point = (ARENA, WAITING_CELL)
    if not world.ended:
        yield Page("next", "[解說員]\n打倒轉職用魔物。")
        yield Page("close", "進聊天室等候。")
        return
    world.me = replace(world.me, hp=world.me.max_hp)
    options = GO_ON.en if world.english else GO_ON.zh, "放棄。"
    if (yield Page("menu", "[解說員]\n再試一次嗎？", options)) == 0:
        yield Page("close", "加油。")
    else:
        world.save_point = PAYON
        world.enter("payon_in02", (21, 27), expected=False)


def switch(world: TownWorld) -> Script:
    assert isinstance(world, HunterWorld)
    if (yield Page("menu", "[開關]\n要怎麼做？", ("脫出", "重新考試"))) == 0:
        world.switched = True
        yield Page("close", "出口打開了。")
    else:
        world.back("again")


def warper(world: TownWorld) -> Script:
    kinds = tuple(REGIONS)
    while True:
        kind = yield Page("menu", "要去哪裡呢？", (*kinds, "離開"))
        assert kind is not None
        if kind == len(kinds):
            yield Page("close", "路上小心。")
            return
        regions = REGIONS[kinds[kind]]
        region = 0
        if regions[0][0]:
            picked = yield Page("menu", "要去哪裡呢？", (*(name for name, _ in regions), "回上一層"))
            assert picked is not None
            if picked == len(regions):
                continue
            region = picked
        maps = regions[region][1].split()
        picked = yield Page("menu", "要去哪裡呢？", (*(f"某地（{name}）" for name in maps), "回上一層"))
        assert picked is not None
        if picked < len(maps):
            where = getattr(world, "set_down", {}).get(maps[picked], (160, 185))
            world.enter(maps[picked], where, expected=False)
            return


def standard(world: TownWorld) -> None:
    """An archer in the field, ready to change."""
    assert isinstance(world, HunterWorld)
    town_with_fields(world)
    world.links[TOWN] |= {"payon": (100, 100)}
    world.links |= {
        "hugel": {"hu_in01": (381, 368)},
        "hu_in01": {"hugel": (208, 223)},
        "payon": {TOWN: (150, 60), "payon_in03": (149, 39), "pay_arche": (145, 160)},
        "payon_in03": {"payon": (189, 230)},
        "pay_arche": {"payon": (100, 100), "payon_in02": (64, 60)},
        "payon_in02": {"pay_arche": (145, 160)},
    }
    world.prices |= {WING: 300}
    world.npcs = [
        Npc(KAFRA, "卡普拉 職員", TOWN, (152, 326), kafra),
        Npc(KAFRA + 5_000, "卡普拉 職員", TOWN, (151, 29), kafra),
        Npc(DEALER, "道具商人", INDOORS, (126, 76), shop=True, sells=frozenset({WING, RED_POTION})),
        Npc(510, "箭商人", INDOORS, (162, 135), entry=0, sells=frozenset({ARROW})),
        Npc(WARPER, "免費傳送師", FIELD, (166, 372), warper),
        Npc(601, "獵人 公會員", "hu_in01", (386, 373), guildsman),
        Npc(602, "獵人公會 考試報名人員", "hu_in01", (382, 382), registrar),
        Npc(603, "獵人", "payon_in03", (131, 7), master),
        Npc(604, "獵人", "payon_in02", (21, 31), master),
    ]
    world.me = replace(world.me, job_id=ARCHER, job_level=50, base_level=60, job_name="弓箭手", max_weight=20_000)
    world.skills = [SkillState(1, 9, SkillTarget.PASSIVE, "基本技能", 0, 0, 0)]
