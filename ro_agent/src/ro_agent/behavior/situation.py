"""One frame as the planning steps see it, and what a step may answer."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, field

from ro_agent.behavior.memory import WAITING, WINGS, Memory
from ro_agent.behavior.monsters import Assessed
from ro_agent.config.models import ConfigFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import (
    ActionKind,
    Cell,
    Frame,
    Intent,
    JsonValue,
    Priority,
    SelfState,
    SkillState,
    Skipped,
    SourceRef,
    Ticket,
    Unit,
)
from ro_agent.rules import job_tree
from ro_agent.rules.bow_table import ARCHERS, BOWS
from ro_agent.rules.conditions import Facts, Hits, Verdict
from ro_agent.rules.first_jobs import BASIC_SKILL, NOVICES
from ro_agent.rules.names import has_status, id_of

# The plainest bow of the shops.
BOW_ZENY = 1_000
# Seen live: with five of them a gunslinger took a hunting quest on a harder map, and they lasted a quarter of a minute.
FEW_POTIONS = 10
# A first job has what it fights with from this Job level on; before that it is worth so many Base levels and its own.
SKILLED, UNSKILLED_BASE = 20, 40
# The same for a second job that strikes by hand and has no blow of its own yet: nothing at all, or only the envenom of
# the thieves, Mammonite of the merchants or Hammer Fall, which stuns and does no damage.
UNSKILLED_SECOND, NO_BLOW = 65, frozenset({52, 42, 110})
# What reaches so far is shot or thrown: no spear does.
SHOOTS_CELLS = 4
# Spell Fist (SO_SPELLFIST) and the state it leaves (EFST_SPELLFIST): behavior.spell_fist.
FIST, FIST_ON = 2445, 432
# With less there is no trip to town for wings (town.goods.out_of_wings), so all but so many may be used up.
MONEY_FOR_WINGS, FEW_WINGS = 35_000, 5


@dataclass(frozen=True, slots=True)
class Hold:
    """Do nothing this time, and look no further."""

    reason: str
    # From here on by the settings of this profile.
    profile: str | None = None


@dataclass(frozen=True, slots=True)
class Halt:
    """The run must end or wait for the player."""

    code: str
    reason: str


# None: this step has nothing to say, ask the next one.
Outcome = Intent | Hold | Halt | None


@dataclass(slots=True)
class Situation:
    context: PlanContext
    memory: Memory
    monsters: Sequence[Assessed]
    target: Assessed | None
    safe: bool
    # Keys of the monsters that are at us, not only at our party.
    on_us: frozenset[str] = frozenset()
    skipped: list[Skipped] = field(default_factory=list)
    # Set while walking away from danger: nothing but recovery items comes in between.
    retreat: Hold | None = None
    # Recovery items for HP that are wanted but used up.
    used_up: list[str] = field(default_factory=list)
    # Cells of ground skills that hurt or may hurt us, and places a cast is about to come down on: not to be entered.
    hazards: frozenset[Cell] = frozenset()
    zones: list[tuple[Cell, int]] = field(default_factory=list)
    # Ways off the map in sight: not to be walked over by accident.
    portals: tuple[Cell, ...] = ()
    # One is wanted, in the bag and only waits for its delay.
    hp_item_soon: bool = False
    # A skill was ready but for standing on the cell of its target.
    on_its_cell: bool = False
    # A trial has us stand so far off, whatever distance the settings like for hunting.
    stand_off: int = 0
    # On a way full of monsters nothing is kept of the SP: each fight that takes long brings the next one.
    all_sp: bool = False
    # Answers of this moment that take long to find: asked for each thing that lies there, more than once.
    always_taken: dict[int, bool] = field(default_factory=dict)

    @property
    def frame(self) -> Frame:
        return self.context.frame

    @property
    def now(self) -> int:
        return self.context.frame.now_ms

    @property
    def me(self) -> SelfState:
        return self.context.frame.self

    @property
    def profile(self) -> LoadedProfile:
        return self.context.profile

    @property
    def config(self) -> ConfigFile:
        return self.context.profile.settings.config

    @property
    def foe_is_here(self) -> bool:
        """The one with 200,000 HP that a quest wants (Material.foe)."""
        foe = self.memory.quest.foe
        return foe is not None and any(m.unit.class_id == foe for m in self.monsters)

    @property
    def foe_is_hurt(self) -> bool:
        """It is in sight, and somebody has begun with it."""
        foe = self.memory.quest.foe
        seen = [m.unit for m in self.monsters if foe is not None and m.unit.class_id == foe]
        return any(unit.hp is not None and unit.max_hp and unit.hp < unit.max_hp for unit in seen)

    @property
    def can_fly_off(self) -> bool:
        """There are wings beyond those that are kept, and the settings let us use them to look elsewhere."""
        search = self.config.teleport_search
        if not (search.enabled and search.use_wings) or self.memory.no_flights():
            return False
        return sum(b.amount for b in self.frame.bag if b.item_id in WINGS) > self.wings_kept

    @property
    def wings_kept(self) -> int:
        """Those of the settings; beside the foe of a quest without the money for more, only a few."""
        kept, poor = self.config.teleport_search.keep_wings, (self.me.zeny or 0) < MONEY_FOR_WINGS
        return min(kept, FEW_WINGS) if poor and self.memory.quest.foe is not None else kept

    @property
    def attackers(self) -> list[Assessed]:
        return [m for m in self.monsters if m.unit.key in self.on_us]

    def knows_basics(self, level: int) -> bool:
        """What a novice may do goes by the level of the basic skill; the other jobs may do all of it."""
        if self.me.job_id not in NOVICES or "skills" in self.frame.unread:
            return True
        return any(k.skill_id == BASIC_SKILL and k.level >= level for k in self.frame.skills)

    def attack_skills(self) -> list[SkillState]:
        """Those of the plan that are learned."""
        asked = {id_of(self.profile.names, "skill", rule.skill) for rule in self.config.attack_skills}
        return [k for k in self.frame.skills if k.skill_id in asked and k.level > 0]

    @property
    def unskilled(self) -> bool:
        """The plan would not hit by hand, and there is no skill yet to do it with: a mage at Job 1. It hits then, or it
        never gets the first point."""
        if self.config.combat.basic_attack_fallback or not self.config.attack_skills:
            return False
        return "skills" not in self.frame.unread and not self.attack_skills()

    @property
    def no_spell_yet(self) -> bool:
        """The plan fights from afar with skills, none of them is learned, and what is in the hand does not reach."""
        combat = self.config.combat
        if combat.preferred_distance <= 1 or not self.config.attack_skills or "skills" in self.frame.unread:
            return False
        # A new archer's bow reaches 5 of the 9 cells that the plan would like. Live: at Base 56 sent to porings.
        return (self.me.attack_range or 1) < min(combat.preferred_distance, SHOOTS_CELLS) and not self.attack_skills()

    @property
    def strength(self) -> int:
        """The Base level, or less for who has a new job and none of its skills. Seen live: a novice saved up for the
        guild until Base 87, and as a gunslinger of Job 1 went where Base 87 belongs: four deaths, 535 potions, nothing
        gained. On an easier ground the first twenty Job levels take minutes."""
        base, grown = self.me.base_level or 0, self.me.job_level
        job = job_tree.of(self.me.job_id)
        read = "skills" not in self.frame.unread
        if read and grown is not None and grown < SKILLED and job is not None and job.tier == job_tree.SECOND:
            # Seen live: a rogue of Base 85 and Job 1 with double attack and envenom needed 45 seconds for each monster
            # of ra_fild08. With Backstab it is 5. A blacksmith 86/1 lost seven lives and all its money there.
            learned = {skill.skill_id for skill in self.attack_skills()}
            by_hand = self.config.combat.basic_attack_fallback and (self.me.attack_range or 1) <= 2
            return min(base, UNSKILLED_SECOND + grown) if by_hand and learned <= NO_BLOW else base
        if grown is None or job is None or job.tier != job_tree.FIRST or not job.job_level or grown >= SKILLED:
            return base
        return min(base, UNSKILLED_BASE + grown)

    @property
    def for_ammo(self) -> int:
        """Who shoots or throws, has nothing left for it and less money than this, earns some first."""
        return self.config.when_poor.below_zeny

    @property
    def for_potions(self) -> int:
        """The same without potions: half of it buys some twenty red ones."""
        return self.config.when_poor.below_zeny // 2

    @property
    def nothing_to_throw(self) -> bool:
        """The skills need something to throw, there is none left, and no money for more."""
        return (self.me.zeny or 0) < self.for_ammo and self._thrown_all()

    def _thrown_all(self) -> bool:
        combat, names = self.config.combat, self.profile.names
        if not combat.auto_ammo or not combat.ammo_optional or "bag" in self.frame.unread:
            return False
        thrown = {id_of(names, "item", ref) for ref in combat.auto_ammo}
        return not any(b.item_id in thrown and b.amount > 0 for b in self.frame.bag)

    @property
    def nothing_to_drink(self) -> bool:
        """Hardly a potion of the plan is left, and no money for more. Seen live: a gunslinger of Base 87 with 3 Zeny
        went back to the ground where one blow had killed it. A novice loses nothing by that."""
        if self.me.job_id in NOVICES or "bag" in self.frame.unread or (self.me.zeny or 0) >= self.for_potions:
            return False
        rules = [rule for rule in self.config.recovery_items if rule.hp_below is not None]
        drinks = {id_of(self.profile.names, "item", rule.item): rule.keep_at_least for rule in rules}
        left = sum(max(0, b.amount - drinks[b.item_id]) for b in self.frame.bag if b.item_id in drinks)
        return bool(drinks) and left < FEW_POTIONS

    @property
    def broke(self) -> bool:
        """The money for what the hunt takes has to be earned first, where nothing much is needed."""
        return self.nothing_to_throw or self.nothing_to_drink or (self.no_bow and (self.me.zeny or 0) < BOW_ZENY)

    @property
    def no_bow(self) -> bool:
        """An archer with a knife or bare hands and no bow in the bag. The guild gives none to who has been reborn. Seen
        live: one put its last 1,259 Zeny into arrows, could not put them on, and stood there for good."""
        if self.me.job_id not in ARCHERS or not self.config.combat.auto_ammo or "bag" in self.frame.unread:
            return False
        reach = self.me.attack_range
        return reach is not None and reach < SHOOTS_CELLS and not any(b.item_id in BOWS for b in self.frame.bag)

    @property
    def fist_is_on(self) -> bool:
        """Our plain blows do the damage of a bolt."""
        return FIST_ON in (self.me.statuses or ())

    @property
    def fights_with_fist(self) -> bool:
        """It is on, and the plan wants it."""
        names = self.profile.names
        return self.fist_is_on and any(id_of(names, "skill", r.skill) == FIST for r in self.config.attack_skills)

    @property
    def hand_to_hand(self) -> bool:
        """We can only strike from close by: to step back would be to fight no more. The plan may hit by hand when no
        skill can be cast, and the weapon does not reach as far as we would step back: a super novice at Job 1 ran
        about with a knife. A bow does reach, and what is not known changes nothing."""
        if self.unskilled or self.fights_with_fist:
            return True
        reach, sp = self.me.attack_range, self.me.sp
        if reach is None or reach >= self.config.combat.kite_when_closer_than or "skills" in self.frame.unread:
            return False
        if self.no_bow or self._thrown_all():
            # Seen live: a ninja without a shuriken stepped back from an orc zombie after each stab, until it was dead.
            return True
        return not any(k.sp_cost is None or sp is None or k.sp_cost <= sp for k in self.attack_skills())

    @property
    def by_hand(self) -> bool:
        return self.config.combat.basic_attack_fallback or self.unskilled or self.fights_with_fist or self.no_bow

    def label(self, domain: str, ref: int | str) -> str:
        names = self.profile.names
        if isinstance(ref, int) and (domain, ref) not in names.entries:
            # An id out of the frame: the settings may have a name for it.
            ref = next((name for (d, name), e in names.entries.items() if d == domain and e.id == ref), ref)
        return names.label(domain, ref)

    def on_now(self, statuses: Sequence[int | str]) -> str:
        """Those of a rule that we have."""
        names, on = self.profile.names, self.me.statuses
        return "、".join(self.label("status", ref) for ref in statuses if has_status(names, [ref], on))

    def where(self, *path: str | int) -> SourceRef | None:
        return self.profile.where("config", *path)

    def waiting(self, *kinds: ActionKind) -> Ticket | None:
        """A ticket of these kinds whose answer is still expected."""
        return next((t for t in self.context.open_tickets if t.kind in kinds and t.state in WAITING), None)

    def locked(self, *kinds: ActionKind) -> Ticket | None:
        """A ticket of these kinds whose result is not known: it may have been spent (266 §7.4)."""
        return next((t for t in self.context.open_tickets if t.kind in kinds and t.state not in WAITING), None)

    def skip(self, label: str, reason: str, source: SourceRef | None = None) -> None:
        entry = Skipped(label, reason, source)
        if entry not in self.skipped:
            self.skipped.append(entry)

    def skip_rule(self, label: str, verdict: Verdict) -> None:
        self.skip(label, verdict.reason, verdict.source)

    def facts(
        self,
        *,
        target: Unit | None = None,
        skill: SkillState | None = None,
        cost: dict[str, int | None] | None = None,
        hits: Hits | None = None,
        last_used_ms: int | None = None,
        role: str | None = None,
    ) -> Facts:
        return Facts(
            frame=self.frame,
            names=self.profile.names,
            reservations=self.memory.reservations,
            target=target,
            skill=skill,
            cost=cost or {},
            hits=hits,
            aggressives=len(self.attackers),
            fighting=self.target is not None or bool(self.attackers),
            safe=self.safe,
            last_used_ms=last_used_ms,
            role=role,
        )

    def intent(
        self,
        kind: ActionKind,
        args: dict[str, JsonValue],
        priority: Priority,
        label: str,
        reason: str,
        source: SourceRef | None,
        cost: dict[str, int] | None = None,
    ) -> Intent:
        return Intent(kind, args, priority, label, reason, self.frame.epochs, source=source, cost=cost or {})
