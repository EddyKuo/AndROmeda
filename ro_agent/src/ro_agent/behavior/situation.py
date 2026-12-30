"""One frame as the planning steps see it, and what a step may answer."""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass, field, replace

from ro_agent.behavior.memory import WAITING, WINGS, Asked, Memory, is_flight
from ro_agent.behavior.monsters import Assessed
from ro_agent.behavior.town.state import RIGHT_HAND
from ro_agent.config.job_quests import JobQuest
from ro_agent.config.models import ConfigFile, SkillRule
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.ticket_book import lock_group
from ro_agent.engine.types import (
    ActionKind,
    BagItem,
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
from ro_agent.rules import job_tree, levels, needs
from ro_agent.rules.bag import NO_REGEN_PCT
from ro_agent.rules.bow_table import ARCHERS, BOWS
from ro_agent.rules.conditions import Facts, Hits, Verdict
from ro_agent.rules.effects import SAFETY_WALL
from ro_agent.rules.first_jobs import BASIC_SKILL, NOVICES
from ro_agent.rules.names import has_status, id_of, map_key
from ro_agent.rules.needs_table import AMMO
from ro_agent.rules.resources import item_key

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
CANNONBALL = "Cannonball"
# Spell Fist (SO_SPELLFIST) and the state it leaves (EFST_SPELLFIST): behavior.spell_fist.
FIST, FIST_ON = 2445, 432
# States in which the server drops every skill but the few that end them, without a word (rathena
# pc_cant_act2, clif_parse_skill_toid): EFST_BODYSTATE_*.
HELPLESS = {875: "石化", 876: "冰凍", 877: "昏迷", 878: "睡眠", 880: "正在石化", 882: "被囚禁"}
# In this one of them potions and wings still work (rathena pc_useitem, OPT1_STONEWAIT).
TURNING_TO_STONE = 880
# EFST_HEALTHSTATE_SILENCE: the server casts nothing and does not say why (rathena status_check_skilluse,
# sc.cant.cast). What an item casts goes through all the same, and with it a fly wing.
SILENCED = 885
# MG_SAFETYWALL.
LEFT_HAND = 32
# EFST_NOEQUIPWEAPON, SHIELD, ARMOR and HELM (rathena status.hpp): a monster has taken it off, and for a while the
# server lets nothing be put on there.
STRIPPED = {50: RIGHT_HAND, 51: LEFT_HAND, 52: 16, 53: 256}
# With less than ``boss_wings_zeny`` there is no trip to town for wings (town.why_go.out_of_wings), so all but so many
# may be used up.
FEW_WINGS = 5


@dataclass(frozen=True, slots=True)
class Hold:
    """Do nothing this time, and look no further."""

    reason: str
    # From here on by the settings of this profile.
    profile: str | None = None
    # What we wait for is not urgent, and nothing keeps us from a potion meanwhile: what is urgent has its turn first
    # (planner.URGENT), all other steps have none. Without it nobody drinks and nobody flees as long as this lasts, so
    # that is for waits in which neither can be done, or that have seen to it themselves.
    yields: bool = False


@dataclass(frozen=True, slots=True)
class Halt:
    """The run must end or wait for the player."""

    code: str
    reason: str


# None: this step has nothing to say, ask the next one.
Outcome = Intent | Hold | Halt | None


def places_of(item: BagItem) -> int:
    """Where it is worn, or can be; 0: not known."""
    return item.worn_in or item.fits_in or 0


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
    # An earlier step waits for something that is not urgent (Hold.yields). The steps in between have had no turn, and
    # one of them may know better than to go to town.
    waits: Hold | None = None
    # The wait while we get away from danger (planner): nothing but recovery items comes in between.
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
    # The first attack skill of the settings that only waits to be ready again, and is within reach from here.
    next_skill: str = ""
    # A trial has us stand so far off, whatever distance the settings like for hunting.
    stand_off: int = 0
    # On a way full of monsters nothing is kept of the SP: each fight that takes long brings the next one.
    all_sp: bool = False
    # In a private instance they stand in packs, and nobody flies off: what the settings keep of the SP is for the
    # skills that hit a whole pack.
    packs: bool = False
    # The time is short and the potions are many: a shooter shoots on, whoever is beside it.
    stands: bool = False
    # The quest that is done now (job_quest/choice.py).
    quest: JobQuest | None = None
    # Answers of this moment that take long to find: asked for each thing that lies there, more than once.
    always_taken: dict[int, bool] = field(default_factory=dict)
    # What was reckoned in this look, with what of the memory it went by (once.py). A copy with another frame has none.
    known: dict[Callable[..., object], tuple[tuple[object, ...], object]] = field(
        default_factory=dict, init=False, repr=False, compare=False
    )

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
    def here(self) -> str:
        """The map we are on, for comparing with names in tables; "" when it is not known. With a name out of the
        settings: town.places.same_map."""
        return map_key(self.context.frame.self.map)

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
        kept = self.config.teleport_search.keep_wings
        poor = (self.me.zeny or 0) < self.config.job_quests.boss_wings_zeny
        return min(kept, FEW_WINGS) if poor and self.memory.quest.foe is not None else kept

    @property
    def no_regen(self) -> bool:
        """HP and SP do not come back by themselves."""
        return bool(self.me.max_weight) and (self.me.weight or 0) * 100 >= NO_REGEN_PCT * (self.me.max_weight or 0)

    @property
    def cannot_cast(self) -> str | None:
        """Why no skill works now."""
        states = self.me.statuses or ()
        helpless = next((HELPLESS[x] for x in states if x in HELPLESS), None)
        return helpless or ("沉默" if SILENCED in states else None)

    @property
    def cannot_use(self) -> str | None:
        """Why neither a potion nor a wing works now. The server refuses them, and what was refused has to wait: a wing
        half a minute, long after we are free again."""
        states = self.me.statuses or ()
        return next((HELPLESS[x] for x in states if x in HELPLESS and x != TURNING_TO_STONE), None)

    def is_stripped(self, slots: int) -> bool:
        """Nothing can be put on in one of these places for now."""
        return any(STRIPPED.get(status, 0) & slots for status in self.me.statuses or ())

    @property
    def attackers(self) -> list[Assessed]:
        return [m for m in self.monsters if m.unit.key in self.on_us]

    @property
    def sheltered(self) -> bool:
        """A Safety Wall under our feet. It takes the blows from near, also those with a spear, so none of them breaks a
        cast off (rathena battle_status_block_damage)."""
        me = self.me.cell
        return any(h.skill_id == SAFETY_WALL and h.cell == me for h in self.frame.hazards or ())

    @property
    def heals(self) -> list[tuple[int, SkillRule]]:
        """The rules among the buffs that heal us, with their place. A Safety Wall for a low HP gives none back."""
        names = self.profile.names
        rules = enumerate(self.config.buffs)
        return [(at, r) for at, r in rules if r.hp_below is not None and id_of(names, "skill", r.skill) != SAFETY_WALL]

    @property
    def may_heal(self) -> bool:
        """The HP is low enough for one of them."""
        me = self.me
        return any(r.hp_below is not None and r.hp_below.below(me.hp, me.max_hp) for _, r in self.heals)

    def knows_basics(self, level: int) -> bool:
        """What a novice may do goes by the level of the basic skill; the other jobs may do all of it."""
        if self.me.job_id not in NOVICES or "skills" in self.frame.unread:
            return True
        return any(k.skill_id == BASIC_SKILL and k.level >= level for k in self.frame.skills)

    def learned(self, skill_id: int | None) -> SkillState | None:
        """None for one that stands in the frame at level 0 as well: that could only be learned."""
        return next((k for k in self.frame.skills if k.skill_id == skill_id and k.level > 0), None)

    def attack_skills(self) -> list[SkillState]:
        """Those of the plan that are learned."""
        asked = {id_of(self.profile.names, "skill", rule.skill) for rule in self.config.attack_skills}
        return [k for k in self.frame.skills if k.skill_id in asked and k.level > 0]

    @property
    def unskilled(self) -> bool:
        """The plan would not hit by hand, and there is no skill yet to do it with: a mage at Job 1, or one whose only
        spell takes more SP than it can ever have. It hits then, or it never gets the next level."""
        if self.config.combat.basic_attack_fallback or not self.config.attack_skills:
            return False
        return "skills" not in self.frame.unread and all(self.is_beyond(skill) for skill in self.attack_skills())

    def is_beyond(self, skill: SkillState) -> bool:
        """All the SP there is does not pay for it, so no rest helps. Of a lower level we know no other price."""
        most = self.me.max_sp
        return bool(most) and skill.sp_cost is not None and skill.sp_cost > (most or 0)

    @property
    def no_spell_yet(self) -> bool:
        """The plan fights from afar with skills, none of them is learned, and what is in the hand does not reach."""
        combat = self.config.combat
        if combat.preferred_distance <= 1 or not self.config.attack_skills or "skills" in self.frame.unread:
            return False
        # A new archer's bow reaches 5 of the 9 cells that the plan would like. Live: at Base 56 sent to porings.
        if (self.me.attack_range or 1) >= min(combat.preferred_distance, SHOOTS_CELLS) or self.attack_skills():
            return False
        return not self._kicks

    @property
    def _kicks(self) -> bool:
        """A first job whose plain hits open a blow of the plan. Seen live: a taekwon kid whose plan has the magic of
        the soul linker stayed on the ground of the novices from Base 22 to 83, though it kicked all the time. The
        second job has no use of the kicks any more."""
        job, names = job_tree.of(self.me.job_id), self.profile.names
        if job is None or job.tier != job_tree.FIRST:
            return False
        blows = ((id_of(names, "skill", ref) for ref in (r.after_skill, r.skill)) for r in self.config.combo_skills)
        return any(all(self.learned(skill) is not None for skill in blow) for blow in blows)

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

    def is_too_hard(self, step: str, level: int) -> bool:
        """This step of the route has proved too hard (behavior.routes) and is not tried again yet: some levels are to
        come first. At the last one no other will come, so there each of them is tried again after its time: one death
        took a ground away for good, and the next one the ground before it, down to that of the novices."""
        rest = self.memory.training.rests.about(step)
        return level < rest.level and (not levels.is_last(self.me.base_exp_next) or self.now < rest.until_ms)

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
        found = (id_of(names, "item", ref) for ref in combat.auto_ammo)
        thrown = {item_id for item_id in found if item_id is not None and self.fires(item_id)}
        return bool(thrown) and not any(b.item_id in thrown and b.amount > 0 for b in self.frame.bag)

    def fires(self, item_id: int) -> bool:
        """Cannonballs go with a skill only, and the plan names them by the Base level. Seen live: a merchant 99/20 paid
        its last 7,380 Zeny for them, and tried to put them on every four seconds."""
        optional = self.config.combat.ammo_optional
        if not optional or AMMO.get(item_id) != CANNONBALL or "skills" in self.frame.unread:
            return True
        return any(k.level > 0 and CANNONBALL in needs.of(k.skill_id).ammo for k in self.frame.skills)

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

    @property
    def needs_sp(self) -> bool:
        """Without SP it does next to nothing: a mage, and who has learned one of ``combat.sit_for_skills``, who still
        hits what is at it. Reckoned for a summoner of Base 100: a meteor does 460 damage for each SP, the staff 160 a
        second, and sitting down brings 3 SP a second more."""
        names, spells = self.profile.names, self.config.combat.sit_for_skills
        return not self.by_hand or any(self.learned(id_of(names, "skill", ref)) is not None for ref in spells)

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

    @property
    def flying(self) -> bool:
        """A flight has been sent and its result is not known yet: no second one, and nothing in its place."""
        return any(is_flight(ticket) and ticket.state in WAITING for ticket in self.context.open_tickets)

    @property
    def trade_in_doubt(self) -> bool:
        """What became of the last payment is not known. The client takes no other one before that is settled."""
        return any(t.state not in WAITING and lock_group(t) == "trade" for t in self.context.open_tickets)

    def skip(self, label: str, reason: str, source: SourceRef | None = None, *, loud: bool = False) -> None:
        entry = Skipped(label, reason, source, loud)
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
            safe=self.safe or self.sheltered,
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

    def use(
        self,
        stack: BagItem,
        label: str,
        reason: str,
        source: SourceRef | None,
        priority: Priority = Priority.SUPPORT,
        **aim: JsonValue,
    ) -> Intent:
        """One of it. As long as the answer is out it does not count among those that are left. ``aim``: at whom or
        where, for what asks for it (``use_item``, 266 §6)."""
        args = stack.args(1) | aim
        return self.intent(ActionKind.USE_ITEM, args, priority, label, reason, source, {item_key(stack.item_id): 1})

    def once_sent(self, out: Intent, note: Callable[[Memory], None]) -> Intent:
        """``note`` is written when the ticket of this one is seen, and never if it does not go out."""
        asked = self.memory.asked
        if asked is not None and asked.args is out.args:
            self.memory.asked = replace(asked, notes=(*asked.notes, note))
            return out
        before = frozenset(t.operation_id for t in (*self.context.open_tickets, *self.frame.tickets))
        self.memory.asked = Asked(out.kind, out.args, before, (note,))
        return out
