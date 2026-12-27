"""After a death: back to the save point, unless that has happened too often, or wait for a friend to raise us
(263 §7, 265 §5.1)."""

from __future__ import annotations

from ro_agent.behavior import company
from ro_agent.behavior.memory import Memory
from ro_agent.behavior.monsters import map_key, on_lock_map
from ro_agent.behavior.raising import waits_ms
from ro_agent.behavior.situation import Halt, Hold, Outcome, Situation
from ro_agent.config.models import Safety
from ro_agent.engine.ports import PlanContext
from ro_agent.engine.types import ActionKind, Priority

# Dying again this soon, or max_deaths_in_30_min times in the span below: going on makes no sense.
AGAIN_MS = 300_000
MANY_MS = 1_800_000
MAX_REFUSALS = 3
# How many falls in what span end the wait for somebody to raise us: with a boss two in a minute are nothing unusual.
MANY_FALLS, FALLS_MS = 5, 300_000


def dead(s: Situation) -> Outcome:
    how = s.config.safety.on_death
    if how == "pause":
        return Halt("death", "角色死亡")
    keeps_going = s.config.safety.keep_going
    deaths, most = s.memory.deaths, s.config.goal.max_deaths
    if 0 < most <= s.context.counters.get("deaths", 0):
        return Halt("death", f"角色死亡，已達上限 {most} 次")
    if how == "wait":
        often = sum(1 for at in s.memory.falls if s.now - at < FALLS_MS) >= MANY_FALLS
        if often and not keeps_going:
            return Halt("death", f"{FALLS_MS // 60_000} 分鐘內倒下 {MANY_FALLS} 次，這張地圖可能太危險")
        lain = s.now - deaths[-1] if deaths else 0
        longest = s.config.safety.wait_for_raise_sec
        if lain >= longest * 1000 and not keeps_going:
            return Halt("death", f"角色死亡，{longest} 秒內沒有人來復活")
        if not often and lain < longest * 1000:
            return Hold(f"倒下了，等隊友復活，已等 {lain // 1000} 秒，最多 {longest} 秒")
    if how == "respawn" and (helper := company.who_raises(s)) is not None:
        longest = waits_ms(s)
        lain = s.now - deaths[-1] if deaths else longest
        if lain < longest:
            return Hold(f"倒下了，等{helper}用復活術，已等 {lain // 1000} 秒，最多 {longest // 1000} 秒")
    many = 0 if keeps_going else s.config.safety.max_deaths_in_30_min
    if many and len(deaths) > 1 and deaths[-1] - deaths[-2] < AGAIN_MS:
        return Halt("death", f"{AGAIN_MS // 60_000} 分鐘內連續死亡，不再復活")
    if 0 < many <= sum(1 for at in deaths if s.now - at < MANY_MS):
        return Halt("death", f"{MANY_MS // 60_000} 分鐘內死亡 {many} 次，不再復活")
    if s.waiting(ActionKind.RESPAWN) is not None:
        return Hold("等待回存檔點復活")
    if s.locked(ActionKind.RESPAWN) is not None:
        return Halt("unknown_result", "復活的結果不明，交給玩家")
    if not keeps_going and s.memory.refused_times("respawn") >= MAX_REFUSALS:
        return Halt("death", f"角色死亡，復活被拒絕 {MAX_REFUSALS} 次")
    if (refused := s.memory.why_suspended("respawn")) is not None:
        return Hold(f"無法復活：{refused}")
    return s.intent(ActionKind.RESPAWN, {}, Priority.DANGER, "回存檔點復活", "角色死亡", s.where("safety", "on_death"))


def gets_up(safety: Safety) -> bool:
    """Back to the save point by itself: at once, or once no friend has come."""
    return safety.on_death == "respawn" or (safety.on_death == "wait" and safety.keep_going)


def back_on_the_ground(s: Situation) -> Outcome:
    """Standing at the save point with nothing made ready yet. Refitting and going back belong to the town service,
    whose step goes before this one and clears ``refit_since_ms``."""
    if s.memory.refit_since_ms is None:
        return None
    here = s.me.map
    if here is None:
        return Hold("目前地圖未知")
    at_home = s.config.lock_map.map is None and map_key(here) == map_key(s.memory.died_on)
    if at_home or (s.config.lock_map.map is not None and on_lock_map(here, s.profile)):
        s.memory.refit_since_ms = None
        return None
    return Halt("wrong_map", f"已在 {here} 復活；此版本不會整備後走回練功地圖")


def expects(code: str, context: PlanContext, memory: Memory) -> bool:
    how = context.profile.settings.config.safety.on_death
    if code == "death":
        return how != "pause"
    if not gets_up(context.profile.settings.config.safety):
        return False
    seen = (*context.open_tickets, *context.frame.tickets)
    return memory.down and (memory.respawning or any(t.kind is ActionKind.RESPAWN for t in seen))
