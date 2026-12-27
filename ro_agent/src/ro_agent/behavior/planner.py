"""Picks the one next step for a frame, most urgent first (263 §5)."""

from __future__ import annotations

from collections.abc import Callable, Mapping, Sequence
from dataclasses import replace
from typing import Protocol

from ro_agent.behavior import (
    boosts,
    bows,
    cart,
    casts,
    combat,
    companions,
    company,
    encounter,
    escape,
    follow,
    gear,
    growth,
    hazards,
    hiding,
    loot,
    mounts,
    movement,
    one_blow,
    outfit,
    party,
    raising,
    recovery,
    regroup,
    respawn,
    routes,
    setbacks,
    spell_fist,
    survey,
    targets,
    voyage,
    weapons,
)
from ro_agent.behavior.job_quest import run as job_quest
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.memory import CASTS, WAITING, Memory, quiet_ms
from ro_agent.behavior.monsters import Assessed, assess, is_safe, key_order, map_key, score
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.behavior.town import (
    areas,
    departure,
    fletching,
    goals,
    identify,
    jobs,
    outfitting,
    quivers,
    rest,
    talk,
    trip,
    way_out,
    wing_shops,
)
from ro_agent.behavior.town.ledger import LOST_MS
from ro_agent.engine import events
from ro_agent.engine.play import Survey
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.ticket_book import lock_group
from ro_agent.engine.types import ActionKind, Decision, Intent, Skipped, Ticket, TicketState, UnitKind
from ro_agent.rules.conditions import percent
from ro_agent.rules.geometry import square_distance
from ro_agent.rules.wide_portals_table import WIDE_PORTALS

# A new target must be better (lock_map.switch_points) in this many frames in a row (263 §5).
SWITCH_FRAMES = 2
# Older data than this is not acted on.
MAX_AGE_MS = 2_000
# At this share of the weight limit the character can neither attack nor cast (263 §11).
OVERWEIGHT_PCT = 90
# A journey that is broken off goes on for the twelve cells the client has asked for. Whoever has not taken a step for
# so long stands.
LAST_STEPS_MS, STANDS_MS = 3_000, 500
_NO_TRIP = "；設定裡沒有能解決的回城整補，或剛整補過仍不夠"


class Purse(Protocol):
    """Where it is written down how much of a character's money lies in the bank for a quest."""

    def load(self, character: str) -> int: ...

    def save(self, character: str, zeny: int) -> None: ...


class RulePlanner:
    """A ``Planner``. Keeps a memory, but one that only the contexts feed: the same contexts give the same decisions."""

    def __init__(self, purse: Purse | None = None) -> None:
        self._memory = Memory()
        self._purse = purse
        # Whose money in the bank we know of, and how much of it stands in the purse.
        self._banked: tuple[str, int] | None = None

    def reset(self, reason: str) -> None:
        """Forget the target, the round and the rest going on. "scenario" forgets what was used as well."""
        if reason == "scenario":
            self._memory, self._banked = Memory(), None
        else:
            self._memory.forget_plans()
            self._memory.town.reset(reason)
            self._memory.training.wanted = None
            if reason == "stop":
                self._memory.quest, self._memory.put_off = QuestMemory(), {}
            self._memory.quest.reset()
            if reason == "death":
                self._memory.falls = []

    @property
    def errand(self) -> str | None:
        return trip.progress(self._memory) or self._memory.quest.label or self._memory.town.towards

    def survey(self, context: PlanContext, running: bool) -> Survey:
        return survey.look(areas.in_use(context, self._memory.town), self._memory, running)

    def see(self, tickets: Sequence[Ticket], now_ms: int) -> None:
        self._memory.see_uses(tickets, now_ms)
        self._memory.town.believe()

    def expects(self, code: str, context: PlanContext) -> bool:
        return any(expected(code, context, self._memory) for expected in EXPECTATIONS)

    def _keep_purse(self, name: str | None) -> None:
        """What lies in the bank for a quest outlives a new start (behavior.job_quest.leave)."""
        if self._purse is None or name is None:
            return
        town = self._memory.town
        if self._banked is None or self._banked[0] != name:
            # Paid in before the name was known: ours. With another character's name: not ours.
            town.banked = self._purse.load(name) + (town.banked if self._banked is None else 0)
        if self._banked != (name, town.banked):
            self._purse.save(name, town.banked)
            self._banked = name, town.banked

    def plan(self, context: PlanContext) -> Decision:
        frame, memory = context.frame, self._memory
        if not frame.complete:
            # Half a view would teach the memory wrong things too, but what was used was used.
            memory.see_uses((*context.open_tickets, *frame.tickets), frame.now_ms)
            return _nothing(context, "資料不完整，等待重新同步")
        memory.observe(context)
        self._keep_purse(frame.self.name)
        context = setbacks.steady_limit(areas.in_use(context, memory.town), memory.town)
        monsters = assess(frame, context.profile, memory.given_up())
        on_us = memory.sights.on_us(frame)
        s = Situation(
            context,
            memory,
            monsters,
            None,
            is_safe(monsters, on_us, context.profile.settings.config.lock_map.close_cells),
            on_us,
        )
        s.hazards = hazards.cells_to_avoid(frame)
        s.portals = (
            *(unit.cell for unit in frame.units if unit.kind is UnitKind.WARP),
            *sorted(memory.town.exits.get(frame.self.map or "", ())),
            *WIDE_PORTALS.get(map_key(frame.self.map), ()),
        )
        s.monsters = monsters = follow.near_the_leader(s)
        s.target = target = self._choose_target(monsters, context, targets.tiers(s))
        memory.see_prey(frame)
        explained = False
        out: Outcome = None
        for step in STEPS:
            explained = explained or step is combat.fight
            out = _not_beside_a_lost_one(s, step(s), on_trip=step in (trip.step, way_out.step, job_quest.step))
            if isinstance(out, Halt):
                other = job_quest.put_off(s, out) if step is job_quest.step else routes.elsewhere(s, out)
                out = other or way_out.instead(s, out) or setbacks.bear(s, out)
                if isinstance(out, Hold) and s.attackers:
                    # To wait is well when nothing is at us.
                    s.skip("等待重試", out.reason)
                    out = None
            if out is not None:
                break
        out = _journey_first(s, out)
        if not explained and not isinstance(out, Halt) and target is not None:
            # Something more urgent goes first; still show which attacks are out of the question and why.
            combat.attack_rules(s)
        for monster in monsters:
            if (why := monster.forbidden or monster.passed_over) is not None:
                s.skip(monster.label, why, monster.source)
        return _decision(s, out)

    def _choose_target(
        self, monsters: Sequence[Assessed], context: PlanContext, urgent: Mapping[str, int]
    ) -> Assessed | None:
        memory = self._memory
        wanted = [m for m in monsters if m.wanted]
        if not wanted:
            memory.target = memory.challenger = None
            memory.searching_ms = context.frame.now_ms if memory.searching_ms is None else memory.searching_ms
            return None
        memory.searching_ms = None
        current = next((m for m in wanted if m.unit.key == memory.target), None)
        if current is None or context.profile.settings.config.lock_map.allow_target_switch:
            # What cannot wait goes before the points, and at once.
            most = max(urgent.get(m.unit.key, 0) for m in wanted)
            wanted = [m for m in wanted if urgent.get(m.unit.key, 0) == most]
            current = current if current in wanted else None
        points = {m.unit.key: score(m, monsters, context.profile, context.counters) for m in wanted}
        # On a tie the one fought now stays, then the lower key wins.
        best = min(wanted, key=lambda m: (-points[m.unit.key], m is not current, key_order(m.unit.key)))
        if current is None:
            memory.target, memory.challenger = best.unit.key, None
            return best
        ahead = points[best.unit.key] - points[current.unit.key]
        rule = context.profile.settings.config.lock_map
        if not rule.allow_target_switch or ahead < rule.switch_points:
            memory.challenger = None
            return current
        if memory.engaged(current.unit.key) and (current.unit.attacking_us or not best.unit.attacking_us):
            # One fight at a time: what is begun is ended, unless it leaves us alone and another one does not.
            memory.challenger = None
            return current
        memory.challenger_seen = memory.challenger_seen + 1 if memory.challenger == best.unit.key else 1
        memory.challenger = best.unit.key
        if memory.challenger_seen < SWITCH_FRAMES:
            return current
        memory.target, memory.challenger = best.unit.key, None
        return best


def _not_beside_a_lost_one(s: Situation, out: Outcome, on_trip: bool) -> Outcome:
    """What would wait for good behind an operation without a result must not keep the other steps from their turn."""
    if not isinstance(out, Intent) or (group := lock_group(out)) is None:
        return out
    lost = [t for t in s.context.open_tickets if t.state not in WAITING and lock_group(t) == group]
    if not lost:
        return out
    why = "上一次同類操作的結果不明，對帳前不再做"
    s.skip(out.label, why, out.source)
    if not on_trip:
        return None
    if s.config.safety.keep_going and out.kind is ActionKind.NAVIGATE:
        # On foot, and for nothing: that is no second payment.
        return replace(out, args={**out.args, "max_zeny": 0})
    # A trip cannot leave out a part of itself. The answer may still come; after that it is for the player.
    if s.now - max(t.created_ms for t in lost) < LOST_MS:
        return Hold(f"{out.label}：等前一筆的結果")
    return Halt("unknown_result", f"{out.label}：{why}，請先核對背包與 Zeny")


def _nothing(context: PlanContext, reason: str) -> Decision:
    return Decision(context.frame.index, context.frame.now_ms, None, reason)


def _decision(s: Situation, out: Outcome) -> Decision:
    intent = out if isinstance(out, Intent) else None
    reason = "目前沒有要做的事" if out is None else out.reason
    skipped: tuple[Skipped, ...] = tuple(s.skipped)
    return Decision(
        s.frame.index,
        s.now,
        intent,
        reason,
        skipped,
        s.target.unit.key if s.target else None,
        out.code if isinstance(out, Halt) else None,
        out.profile if isinstance(out, Hold) else None,
    )


# --- the steps that are not about one kind of action ---------------------------------------------


def _can_act(s: Situation) -> Outcome:
    if not s.frame.connected:
        return Halt("disconnected", "連線中斷")
    if any(event.type == events.TAKEOVER for event in s.frame.events):
        return Halt("manual_takeover", "玩家手動操作，交回控制權")
    if s.frame.ready is False:
        return Hold("地圖載入中")
    if s.me.alive is False:
        return respawn.dead(s)
    if not job_quest.answers(s) and (dialog := talk.stranger(s)) is not None:
        return dialog
    if s.now < s.memory.player_until_ms:
        return Hold("你正在操作遊戲（聊天輸入框或數量視窗開著，或正在走路），等你結束")
    if s.me.alive is None:
        return Hold("無法確認角色是否存活")
    if (age := s.now - s.frame.observed_ms) > MAX_AGE_MS:
        return Hold(f"資料是 {age / 1000:.1f} 秒前的，等待更新")
    return None


def _fit_to_fight(s: Situation) -> Outcome:
    if s.config.lock_map.attack_mode == "none":
        return None
    out = mounts.off_the_halter(s) or gear.broken_weapon(s)
    if isinstance(out, Halt) and out.code == "weapon_broken":
        return departure.request(s, out.code, out.reason, urgent=True) or Halt(out.code, out.reason + _NO_TRIP)
    return out


def _load(s: Situation) -> Outcome:
    if s.memory.town.trip is not None or s.me.weight is None or not s.me.max_weight:
        return None
    share = percent(s.me.weight, s.me.max_weight)
    if s.me.weight * 100 >= OVERWEIGHT_PCT * s.me.max_weight:
        return Halt("overweight", f"負重 {share}，已達 {OVERWEIGHT_PCT}%，不能攻擊與施法{_NO_TRIP}")
    town = s.config.town_service
    if setbacks.goes_on(s):
        # No trip helps now (trip.step comes first): it can still fight, so it does.
        return None
    if town.enabled and s.me.weight * 100 >= town.return_weight_pct * s.me.max_weight:
        return Halt("overweight", f"負重 {share}，已達回城門檻 {town.return_weight_pct}%{_NO_TRIP}")
    return None


def _supplies(s: Situation) -> Outcome:
    if s.memory.town.trip is not None or not s.config.town_service.enabled or setbacks.goes_on(s):
        return None
    missing = trip.short_of(s)
    return None if missing is None else Halt("no_supply", f"{missing}{_NO_TRIP}")


def _goals(s: Situation) -> Outcome:
    done = goals.reached(s)
    if done is None or s.memory.town.trip is not None:
        if s.memory.town.trip is not None or jobs.due(s) is None:
            s.memory.last_points_ms = None
        return None
    text, tidy = done
    if (last := goals.last_blow(s, f"達到停機目標：{text}")) is not None:
        return last
    if tidy and s.config.goal.then and (home := departure.wrap_up(s, text)) is not None:
        # The next plan takes over in town.
        return home
    if tidy and (then := goals.go_on(s, text)) is not None:
        return then
    if tidy and (points := growth.last_points(s)) is not None:
        return points
    s.memory.last_points_ms = None
    return (departure.wrap_up(s, text) if tidy else None) or Halt("goal_reached", f"達到停機目標：{text}")


# What the host refuses while its GPS walks (check_lanes).
_NOT_ON_A_JOURNEY = frozenset(
    {
        *CASTS,
        ActionKind.MOVE_TO,
        ActionKind.ATTACK,
        ActionKind.PICK_UP,
        ActionKind.TELEPORT,
        ActionKind.DIALOG_TALK,
        ActionKind.SET_SITTING,
    }
)


def _journey_first(s: Situation, out: Outcome) -> Outcome:
    """A journey owns our movement: what is more urgent than it has to end it first."""
    if not isinstance(out, Intent) or out.kind not in _NOT_ON_A_JOURNEY:
        return out
    if s.waiting(ActionKind.NAVIGATE) is None:
        town = s.memory.town
        broken_off = town.broke_off_ms is not None and s.now - town.broke_off_ms < LAST_STEPS_MS
        if out.kind is ActionKind.DIALOG_TALK and broken_off and s.now - town.moved_ms < STANDS_MS:
            # Seen live: the last steps led through a portal with the talk open. For the server it stayed open, and it
            # let us walk no more for 36 seconds and longer.
            return Hold(f"{out.label}：先走完最後幾步")
        return out
    if s.waiting(ActionKind.CANCEL_NAVIGATION) is not None:
        return Hold(f"{out.label}：等待取消導航")
    return s.intent(ActionKind.CANCEL_NAVIGATION, {}, out.priority, "取消導航", f"先停下來{out.label}", out.source)


def _busy(s: Situation) -> Outcome:
    """One thing at a time: a walk or a new skill now would undo what is still on its way (263 §4.1)."""
    if (fist := spell_fist.into_the_bolt(s)) is not None:
        return fist
    if s.me.casting is not False:
        return Hold("詠唱中" if s.me.casting else "無法確認是否在詠唱")
    names = {
        **dict.fromkeys(CASTS, "施法"),
        ActionKind.ATTACK: "攻擊",
        ActionKind.STOP_ATTACK: "停止攻擊",
        ActionKind.PICK_UP: "撿物",
        ActionKind.SET_SITTING: "坐下或起身",
        ActionKind.EQUIP_AMMO: "換彈藥",
        ActionKind.EQUIP: "換裝",
        ActionKind.DISMOUNT: "下坐騎",
        ActionKind.TELEPORT: "瞬間移動",
    }
    if _unanswered_blow(s):  # whatever comes next takes its place
        del names[ActionKind.ATTACK]
    waiting = s.waiting(*names)
    return None if waiting is None else Hold(f"等待{names[waiting.kind]}的結果")


def _unanswered_blow(s: Situation) -> bool:
    """Sent long ago and no blow seen: the server ignored it, as it does in the delay after a skill."""
    blow = s.waiting(ActionKind.ATTACK)
    if blow is None or blow.state is not TicketState.SENT:
        return False
    target = next((m for m in s.monsters if m.unit.key == blow.args.get("target")), None)
    reach = s.me.attack_range or s.config.combat.preferred_distance
    near = target is not None and s.me.cell is not None and square_distance(s.me.cell, target.unit.cell) <= reach
    return s.now - blow.updated_ms >= quiet_ms(near)


# Asked about a death or a change of map before the frame is planned on: True, and the run goes on through it.
EXPECTATIONS: tuple[Callable[[str, PlanContext, Memory], bool], ...] = (
    respawn.expects,
    escape.expects,
    follow.expects,
    trip.expects,
    job_quest.expects,
)

STEPS: tuple[Callable[[Situation], Outcome], ...] = (
    _can_act,
    # Beside whatever is going on: it moves nobody.
    company.form,
    # With such a list open no skill works, not even the one to get away.
    identify.leftover,
    fletching.answer,
    # The window was opened on somebody else's way, and they would close it.
    wing_shops.at_the_counter,
    # No other errand can be run before.
    way_out.step,
    job_quest.bare_step,
    # Before a trip: what is not worn may be put away there.
    bows.hold_one,
    weapons.hold_one,
    outfit.put_on,
    job_quest.step,
    voyage.step,
    growth.first_of_all,
    # Before any way is taken: it may lead to another map.
    routes.step,
    outfitting.before_setting_out,
    cart.before_setting_out,
    trip.step,
    company.together,
    respawn.back_on_the_ground,
    recovery.flee,
    casts.react,
    hazards.step_out,
    encounter.healer_down,
    recovery.fly_before_drinking,
    escape.from_the_crowd_around_the_foe,
    recovery.use_recovery_item,
    recovery.low_hp,
    follow.to_the_leaders_map,
    _fit_to_fight,
    cart.look_after,
    _load,
    _supplies,
    _goals,
    combat.stop_wrong_attack,
    _busy,
    rest.in_the_field,
    follow.clear_of_the_boss,
    party.support,
    raising.stay_with_the_dead,
    mounts.repair,
    regroup.wait_to_be_met,
    follow.keep_up,
    hiding.come_out,
    escape.on_to_the_foe,
    # Before the rest: what lies there is gone in a minute.
    loot.pick_up,
    recovery.rest,
    recovery.keep_statuses,
    boosts.drink,
    combat.buffs,
    combat.cures,
    mounts.call_the_warg,
    # Before the ammunition: which kind can be put on depends on the weapon.
    gear.dress,
    quivers.open_one,
    fletching.in_the_field,
    combat.ammo,
    companions.care,
    growth.grow,
    mounts.off_the_warg,
    companions.fight_along,
    regroup.meet_who_comes_back,
    company.wait_for_them,
    one_blow.one_blow_each,
    combat.fight,
    encounter.look_for_boss,
    follow.stay,
    areas.move_on,
    # What has just come into sight may be a target in a moment: neither fly nor walk away from it.
    movement.wait_for_one,
    escape.search,
    movement.patrol,
)
