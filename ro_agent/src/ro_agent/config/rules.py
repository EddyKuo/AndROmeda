"""Checks between settings, on the merged result: what no single field can tell (265 §6.1, 263 §11)."""

from __future__ import annotations

import re
from collections.abc import Mapping, Sequence
from difflib import get_close_matches

from ro_agent.config.denied import keeps_out_of_storage
from ro_agent.config.job_quests import SEXES, ByHand, JobQuest, is_automatic
from ro_agent.config.models import Conditions, JobChange
from ro_agent.config.plan_name import plan_of
from ro_agent.config.profile import LoadedProfile, Problem
from ro_agent.config.values import Amount, Ref
from ro_agent.rules import job_tree
from ro_agent.rules.bag import NO_REGEN_PCT, OVERWEIGHT_PCT
from ro_agent.rules.first_jobs import first_job
from ro_agent.rules.geometry import in_polygon
from ro_agent.rules.roles import KNOWN, is_known

# Vaporize goes off only from this much HP on (rAthena skill_check_condition_castbegin, AM_REST).
REST_FROM_PCT = 80
_PLACE = re.compile(r"\S+\s+[0-9]+\s+[0-9]+")
_SHOP = re.compile(r"\S+\s+[0-9]+\s+[0-9]+(\s+[1-9])?")


def cross_check(
    profile: LoadedProfile, by_hand: Mapping[str, ByHand] | None = None
) -> tuple[list[Problem], list[Problem]]:
    """``by_hand``: the jobs whose quest is left to the player."""
    checks = _Checks(profile, by_hand or {})
    checks.run()
    return checks.problems, checks.warnings


# Where the settings come from that nobody has written.
SHIPPED = "presets/"


class _Checks:
    def __init__(self, profile: LoadedProfile, by_hand: Mapping[str, ByHand]) -> None:
        self.profile, self.by_hand = profile, by_hand
        self.problems: list[Problem] = []
        self.warnings: list[Problem] = []

    def bad(self, message: str, *path: str | int) -> None:
        self.problems.append(Problem(message, self.profile.where(*path), LoadedProfile.path_of(*path)))

    def warn(self, message: str, *path: str | int) -> None:
        self.warnings.append(Problem(message, self.profile.where(*path), LoadedProfile.path_of(*path)))

    def run(self) -> None:
        self.character()
        self.goal()
        self.fighting()
        self.recovery()
        self.town()
        self.jobs()
        self.areas()
        self.companions()
        self.supplies()
        self.ignored()

    def character(self) -> None:
        who = self.profile.settings.config.character
        if who.race == "doram" and who.hair_style > 6:
            self.bad("喵族的髮型只有 1 到 6", "config", "character", "hair_style")
        if who.create_if_missing and not who.name:
            self.bad("要自動創角，就要寫角色名稱 name", "config", "character", "create_if_missing")

    def goal(self) -> None:
        """Too many deaths and too much spent end the run for good (behavior.town.goals): nothing goes on after them."""
        goal = self.profile.settings.config.goal
        numbers = goal.base_level, goal.job_level, goal.max_minutes, goal.zeny
        things = goal.kill_counts, goal.collect_items, goal.stock
        if any(numbers) or any(any(wanted.values()) for wanted in things):
            return
        if goal.then and goal.then != plan_of(self.profile.name):
            text = (
                f"沒有寫目標，所以不會換成 goal.then 的方案「{goal.then}」。請加上 base_level、max_minutes 這類的目標"
            )
            self.warn(text, "config", "goal", "then")

    def fighting(self) -> None:
        config = self.profile.settings.config
        area = config.lock_map
        if config.teleport_search.enabled and (area.polygon or (area.center and area.radius)):
            text = "開啟瞬移找怪時，整張地圖都是練功範圍，不看活動範圍（center 與 radius，或 polygon）"
            self.warn(text, "config", "teleport_search", "enabled")
        if config.safety.on_death != "pause" and config.goal.max_deaths == 1:
            instead = "不會回存檔點" if config.safety.on_death == "respawn" else "不會等隊友復活"
            text = f"死亡 1 次就停（goal.max_deaths），所以{instead}；要繼續打就調高，0 是不限制"
            self.warn(text, "config", "safety", "on_death")
        if config.when_poor.until_zeny < config.when_poor.below_zeny:
            text = f"until_zeny 不能比 below_zeny（{config.when_poor.below_zeny}）少，不然會在兩張地圖之間來來回回"
            self.bad(text, "config", "when_poor", "until_zeny")
        combat = config.combat
        if combat.preferred_distance > combat.max_distance:
            text = f"理想距離 {combat.preferred_distance} 格比最大距離 {combat.max_distance} 格還遠"
            self.bad(text, "config", "combat", "preferred_distance")
        if combat.kite_when_closer_than > combat.preferred_distance:
            text = (
                f"後退距離 {combat.kite_when_closer_than} 格比理想距離 {combat.preferred_distance} 格還遠，會一直後退"
            )
            self.bad(text, "config", "combat", "kite_when_closer_than")
        if 0 < len(config.lock_map.polygon) < 3:
            self.bad("多邊形至少要三個座標", "config", "lock_map", "polygon")
        self.waypoints()
        self.script()
        lists: dict[str, Sequence[Conditions]] = {
            "buffs": config.buffs,
            "status_cure_skills": config.status_cure_skills,
            "party_skills": config.party_skills,
            "combo_skills": config.combo_skills,
            "attack_skills": config.attack_skills,
        }
        for name, rules in lists.items():
            for index, rule in enumerate(rules):
                self.span(rule.dist_range, "config", name, index, "dist_range")
                for place, role in enumerate(rule.target_roles):
                    if not is_known(role):
                        text = f"沒有「{role}」這個職責，可以寫：{'、'.join(KNOWN)}"
                        self.bad(text, "config", name, index, "target_roles", place)
        self.party()
        self.span(config.party_follow.distance_range, "config", "party_follow", "distance_range")
        if config.party_follow.enabled and not config.party_follow.leader_name:
            self.bad("要跟隨隊長，就要寫隊長名稱 leader_name", "config", "party_follow", "enabled")

    def party(self) -> None:
        config = self.profile.settings.config
        party, own = config.party, config.character.name
        if party is None:
            return
        if own and own not in (party.leader, *party.members):
            text = f"party 的隊長和隊員裡沒有「{own}」，這個角色不會組隊，自己練功"
            self.warn(text, "config", "party", "members")
        if party.place is None and not config.town_service.enabled:
            self.warn("回城整補關著，隊伍沒有集合的地方，補給時也不會一起回城", "config", "party")

    def script(self) -> None:
        """``route`` finds the script of the job, ``lock_map`` does not: then the one of the settings that come with the
        program is left, and that is an archer's."""
        place, script = (self.profile.where("config", *path) for path in (("lock_map", "map"), ("includes",)))
        if self.profile.training is not None or place is None or script is None:
            return
        if script.file.startswith(SHIPPED) and not place.file.startswith(SHIPPED):
            text = (
                "只寫了練功地圖（lock_map），沒有寫打法檔（includes），會用弓箭手的打法，沒有箭就停住。"
                "別的職業請寫上自己職業的打法檔，或改用練功路線（route），打法會照職業挑"
            )
            self.warn(text, "config", "lock_map", "map")

    def waypoints(self) -> None:
        config = self.profile.settings.config
        area = config.lock_map
        if config.teleport_search.enabled:
            return
        for index, (x, y) in enumerate(area.waypoints):
            in_box = not (area.center and area.radius) or all(
                abs(at - middle) <= most for at, middle, most in zip((x, y), area.center, area.radius, strict=True)
            )
            if not in_box or (len(area.polygon) >= 3 and not in_polygon((x, y), area.polygon)):
                text = f"第 {index + 1} 個巡邏點 ({x}, {y}) 在活動範圍外，會略過"
                self.warn(text, "config", "lock_map", "waypoints", index)

    def span(self, value: list[int] | None, *path: str | int) -> None:
        if value and value[0] > value[1]:
            self.bad(f"距離要寫 [最近, 最遠]，{value[0]} 比 {value[1]} 大", *path)

    def recovery(self) -> None:
        config = self.profile.settings.config
        for index, item in enumerate(config.recovery_items):
            if not (
                item.hp_below or item.sp_below or item.ap_below or item.when_status_active or item.when_status_missing
            ):
                gates = "hp_below、sp_below、ap_below、when_status_active 或 when_status_missing"
                text = f"「{item.item}」沒有寫什麼時候用，請加上 {gates}"
                self.bad(text, "config", "recovery_items", index)
        sit = config.sit_auto
        for name, enter, leave in (("hp", sit.hp_enter, sit.hp_exit), ("sp", sit.sp_enter, sit.sp_exit)):
            if _not_below(enter, leave):
                self.bad(f"坐下的門檻 {enter} 要比起身的 {leave} 低", "config", "sit_auto", f"{name}_enter")

    def town(self) -> None:
        town = self.profile.settings.config.town_service
        back, leave = town.return_weight_pct, town.resume_weight_pct
        here = ("config", "town_service")
        if back >= OVERWEIGHT_PCT:
            self.bad(f"回城門檻 {back} 要小於 {OVERWEIGHT_PCT}，到了就不能攻擊", *here, "return_weight_pct")
        elif back >= NO_REGEN_PCT:
            self.warn(f"負重 {NO_REGEN_PCT}% 以上 HP 和 SP 不會自然回復", *here, "return_weight_pct")
        if leave >= back:
            self.bad(f"出城門檻 {leave} 要比回城門檻 {back} 低，不然會來回跑", *here, "resume_weight_pct")
        if town.enabled and not (town.storage_npc or town.shop_npc or town.repair_npc):
            self.bad("要自動回城，就要寫倉庫、商店或修裝 NPC 的位置", *here, "enabled")
        for switch, npc, who in (
            ("auto_storage", "storage_npc", "倉庫"),
            ("auto_sell_whitelist", "shop_npc", "商店"),
            ("auto_repair", "repair_npc", "修裝"),
        ):
            if town.enabled and getattr(town, switch) and not getattr(town, npc):
                self.warn(f"沒有寫{who} NPC（{npc}）的位置，不會執行", *here, switch)
        for name in ("storage_npc", "shop_npc", "repair_npc"):
            self.place(getattr(town, name), *here, name)
        for index, place in enumerate(town.more_shops):
            if _SHOP.fullmatch(place.strip()) is None:
                text = f"「{place}」要寫成「地圖 X Y」，要先選選單的再加第幾項，例如 prt_in 162 135 1"
                self.bad(text, *here, "more_shops", index)
        for index, quest in enumerate(self.profile.settings.config.quest_goals):
            self.place(quest.npc, "config", "quest_goals", index, "npc")

    def jobs(self) -> None:
        changes = self.profile.settings.config.job_change
        if by_itself := [change for change in changes if is_automatic(change, self.profile.job_quests)]:
            # The game's question says so too, but there is none when the player has allowed everything beforehand.
            names = "、".join(change.to for change in by_itself)
            self.warn(f"會自動轉職成{names}，轉了不能復原", "config", "job_change")
        quests = [self.profile.job_quests.get(change.to) for change in changes]
        bare = [quest.name for quest in quests if quest is not None and any(step.bare for step in quest.steps)]
        if bare and (why := keeps_out_of_storage(self.profile)):
            # Heard only in front of the one who wants to see an empty bag, it was hours too late.
            text = f"{'、'.join(bare)}的任務要空手才能說話，但{why}，到時候會停下來，等你自己把東西脫下來存好"
            self.warn(text, "config", "town_service", "auto_storage")
        seen: set[str] = set()
        # They are told of once, and not after days: it goes as far as it can and trains on there.
        later: list[int] = []
        for index, change in enumerate(changes):
            here = ("config", "job_change", index)
            first, known = first_job(change.to), job_tree.find(change.to)
            self.place(change.npc, *here, "npc")
            if change.to in seen:
                self.bad(f"「{change.to}」寫了兩次", *here, "to")
            seen.add(change.to)
            earlier = [name for before in changes[:index] for name in (before.from_job, before.to) if name]
            if third := job_tree.dead_end(change.to, earlier):
                text = f"沒有轉生的{third}不能轉成{change.to}。只寫 job_change: {change.to}，中間的職業和轉生會自動補上"
                self.bad(text, *here, "to")
            if known is not None and known.job_level and not change.npc:
                self.levels(change, known, [before.to for before in changes[:index]], *here)
            if first is not None:
                ready = self.profile.settings.config.combat.auto_ammo or self.profile.training is not None
                if first.boxes and not change.then and not ready:
                    self.warn(f"轉職成{change.to}後要拿弓和箭，請用 then 指定接著用的方案", *here, "to")
                continue
            if change.npc:
                if index == 0 and not change.from_job and known is None:
                    self.bad(f"不認得「{change.to}」，請用 from_job 寫現在是什麼職業", *here, "to")
                continue
            quest = self.profile.job_quests.get(change.to)
            if quest is not None:
                self.quest(change, quest, *here)
                if quest.not_reborn and job_tree.unreborn(
                    change.to, [earlier.to for earlier in changes[:index]], change.from_job
                ):
                    self.warn(quest.not_reborn, *here, "to")
            elif known is None:
                self.bad(self.unknown(change.to), *here, "to")
            elif change.options:
                self.bad(f"寫了 options 就要一起寫 npc，才知道要找誰轉職成{change.to}", *here, "options")
            elif (hand := self.by_hand.get(change.to)) is not None:
                self.warn(self.told_to(hand, change.at_job_level or known.job_level), *here, "to")
            elif not known.job_level:
                self.warn(f"{change.to}要在建立角色時選，不能轉", *here, "to")
            else:
                later.append(index)
        if later:
            names = "、".join(changes[index].to for index in later)
            text = (
                f"轉職成{names}的任務還不會自己跑，練到那裡會留在原來的職業繼續練功。你自己轉好之後，它會接著往下走。"
                "伺服器有直接轉職的 NPC 時，可以寫 npc 和 options"
            )
            self.warn(text, "config", "job_change", later[0], "to")

    def levels(self, change: JobChange, job: job_tree.Job, earlier: Sequence[str], *here: str | int) -> None:
        """Too low: the guild sends us away. Too high: nobody ever gets there, and all the experience is for nothing."""
        quest = self.profile.job_quests.get(job.name)
        goal = job.name if job.name == job_tree.REBIRTH else f"轉職成{change.to}"
        begin = job_tree.find(change.from_job)
        numbers = begin.every if begin is not None else job_tree.before(change.to, earlier)
        # Who goes on without the rebirth has fewer levels to be had.
        last = [level for number, level in quest.last_levels.items() if number in numbers] if quest else []
        for name, written, least, most in (
            (
                "Job",
                change.at_job_level,
                (quest.job_level if quest else 0) or job_tree.LEAST_JOB.get(job.tier, 0),
                max(last, default=job.job_level),
            ),
            # That of the quest is only our advice, for the sake of its materials.
            ("Base", change.at_base_level, job.base_level, max(job_tree.MOST_BASE, job.base_level)),
        ):
            if written and not least <= written <= most:
                why = (
                    f"{goal}至少要 {name} {least}，{written} 級去公會不會收"
                    if written < least
                    else f"{goal}之前 {name} 最高 {most}，寫 {written} 永遠不會去轉"
                )
                self.bad(why, *here, f"at_{name.lower()}_level")

    def quest(self, change: JobChange, quest: JobQuest, *here: str | int) -> None:
        if quest.sex:
            self.sex(quest, *here, "to")
        if change.options:
            text = f"轉職成{change.to}會自己跑官方任務，不用寫 options；要照自己寫的走，請一起寫 npc"
            self.bad(text, *here, "options")
        if quest.awaits:
            things = "、".join(f"{item.name} {item.count} 個" for item in quest.awaits)
            text = f"轉職成{change.to}要先有{things}，買不到也打不到，請先放在倉庫；沒有就繼續練功，不會開始任務"
            self.warn(text, *here, "to")
        if quest.slow:
            self.warn(quest.slow, *here, "to")

    def unknown(self, name: str) -> str:
        close = get_close_matches(name, [job.name for job in job_tree.JOBS], n=1, cutoff=0.5)
        maybe = f"，你是不是指「{close[0]}」" if close else ""
        return f"不認得職業「{name}」{maybe}？伺服器自己的職業要寫 from_job、npc 和 options"

    def sex(self, quest: JobQuest, *path: str | int) -> None:
        """Before the start nobody can tell what the character is, unless we are to make it."""
        text = f"{quest.name}只收{SEXES[quest.sex]}角色，性別不合的話不會轉職，會繼續練功"
        made = self.profile.settings.config.character
        ours = self.profile.character.sex
        if not made.create_if_missing:
            self.warn(text, *path)
        elif made.sex == "auto" and ours != quest.sex:
            self.bad(f"{text}；前面的職業只收{SEXES[ours]}角色，兩種不能寫在同一個方案", *path)
        elif ours != quest.sex:
            self.bad(f"{text}；自動建立角色的 sex 也要改成 {quest.sex}，或寫 auto", *path)

    def told_to(self, job: ByHand, level: int) -> str:
        return (
            f"不會自動轉職成{job.name}：這個任務要自己做，"
            f"到了等級它照樣繼續練功。Job {level} 後先暫停，用完技能點，到{job.town}找「{job.npc}」（{job.place}）。"
            f"{job.bring}做完任務再繼續；中途繼續的話，任務的東西可能被存倉或賣掉"
        )

    def areas(self) -> None:
        for index, area in enumerate(self.profile.settings.config.fallback_areas):
            if area.center is None and not area.waypoints and area.retreat_point is None:
                text = f"備用練功區 {area.map} 沒有寫 center、waypoints 或 retreat_point，不知道要走到哪裡，會略過"
                self.warn(text, "config", "fallback_areas", index)

    def companions(self) -> None:
        limit = self.profile.settings.config.companions.homunculus.rest_hp_below
        if limit is not None and limit.percent and limit.value <= REST_FROM_PCT:
            text = f"生命體 HP 要在 {REST_FROM_PCT}% 以上才能安息，設成低於 {limit} 永遠收不回來；請改高或拿掉"
            self.warn(text, "config", "companions", "homunculus", "rest_hp_below")

    def place(self, text: str, *path: str | int) -> None:
        if text and _PLACE.fullmatch(text.strip()) is None:
            self.bad(f"「{text}」要寫成「地圖 X Y」，例如 prontera 151 29", *path)

    def supplies(self) -> None:
        items = self.profile.settings.items
        for ref, supply in items.supplies.items():
            if supply.min > supply.keep:
                text = f"「{ref}」的 min {supply.min} 比 keep {supply.keep} 多，補完又會馬上回城"
                self.bad(text, "items", "supplies", ref, "min")
        for ref, refill in items.cart.refill_to_bag.items():
            if refill.bag_min > refill.bag_keep:
                text = f"「{ref}」的 bag_min {refill.bag_min} 比 bag_keep {refill.bag_keep} 多"
                self.bad(text, "items", "cart", "refill_to_bag", ref, "bag_min")

    def ignored(self) -> None:
        monsters, config = self.profile.settings.monsters, self.profile.settings.config
        for ref, rule in monsters.rules.items():
            if rule.policy not in (None, "ignore") and self.is_ignored(ref):
                text = f"「{ref}」也在 ignore_list 裡，以禁打為準，這條 policy 沒有作用"
                self.warn(text, "monsters", "rules", ref, "policy")
        boss = config.encounter.boss if config.encounter else None
        if boss is not None and self.is_never_hit(boss):
            text = f"「{boss}」目前設成不打，要打王請在方案的 monsters 寫 policy: attack"
            self.warn(text, "config", "encounter", "boss")

    def is_ignored(self, ref: Ref) -> bool:
        """All that ``ref`` means is banned."""
        names, banned = self.profile.names, self.profile.settings.monsters.ignore_list
        ids = names.ids("monster", ref)
        return ref in banned or (
            bool(ids) and all(any(names.matches("monster", entry, id_) for entry in banned) for id_ in ids)
        )

    def is_never_hit(self, ref: Ref) -> bool:
        """None of what ``ref`` means may be hit: banned, or its rule says ignore."""
        names, rules = self.profile.names, self.profile.settings.monsters.rules
        if self.is_ignored(ref):
            return True
        ids = names.ids("monster", ref)
        if not ids:
            return ref in rules and rules[ref].policy == "ignore"
        refs = list(rules)
        for id_ in ids:
            index = names.narrowest("monster", refs, id_)
            if not self.is_ignored(id_) and (index is None or rules[refs[index]].policy != "ignore"):
                return False
        return True


def _not_below(low: Amount | None, high: Amount | None) -> bool:
    return low is not None and high is not None and low.percent == high.percent and low.value >= high.value
