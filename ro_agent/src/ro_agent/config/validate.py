"""Offline checks for ``--validate``, and the difference between two loaded profiles for a reload."""

from __future__ import annotations

from collections.abc import Sequence
from dataclasses import dataclass, replace
from typing import Any

from ro_agent.config.job_quests import is_automatic
from ro_agent.config.models import GrowthPlan, Settings
from ro_agent.config.profile import ConfigError, LoadedProfile, Problem
from ro_agent.config.resolver import DOMAIN_LABELS
from ro_agent.config.values import Ref
from ro_agent.config.walk import NameUse, names_in
from ro_agent.engine.ports import ProfileLoader
from ro_agent.engine.types import SourceRef
from ro_agent.engine.view import ConfigDiff
from ro_agent.rules import job_tree
from ro_agent.rules.first_jobs import first_job


@dataclass(frozen=True, slots=True)
class PendingName:
    """A name that the tables at hand cannot tell. Not a mistake, but not checked either."""

    domain: str
    ref: Ref
    sources: tuple[SourceRef, ...]

    def __str__(self) -> str:
        return f"{DOMAIN_LABELS.get(self.domain, self.domain)}「{self.ref}」"


@dataclass(frozen=True, slots=True)
class PermissionNeed:
    """A permission of 262 §3 that an enabled feature needs."""

    name: str
    reason: str
    source: SourceRef | None = None
    # False: needed in observe mode too, for reading and looking up.
    only_active: bool = True


@dataclass(frozen=True, slots=True)
class ValidationReport:
    # No problems. Pending names do not make it False, but the profile is not ready to run then: see ``ready``.
    ok: bool
    profile_name: str | None
    profile: LoadedProfile | None = None
    problems: tuple[Problem, ...] = ()
    warnings: tuple[Problem, ...] = ()
    pending: tuple[PendingName, ...] = ()
    permissions: tuple[PermissionNeed, ...] = ()

    @property
    def ready(self) -> bool:
        return self.ok and not self.pending


def validate_profile(loader: ProfileLoader, name: str | None, *, stages: bool = False) -> ValidationReport:
    """``stages``: also every step of the training route that the character may come to. They are read one by one, so
    not before a run begins: that takes seconds."""
    try:
        profile = loader.load(name)
    except ConfigError as error:
        return ValidationReport(False, name, problems=error.problems)
    if stages and (problems := _of_the_stages(loader, profile)):
        return ValidationReport(False, profile.name, problems=problems)
    return ValidationReport(
        True,
        profile.name,
        profile,
        warnings=profile.warnings,
        pending=pending_names(profile),
        permissions=permissions_for(profile),
    )


def _of_the_stages(loader: ProfileLoader, profile: LoadedProfile) -> tuple[Problem, ...]:
    """A mistake that shows only with the settings of a later step would else stop the run in the middle."""
    plan = profile.training
    if plan is None or plan.current is not None:
        return ()
    way = [job for change in profile.settings.config.job_change if (job := job_tree.find(change.to)) is not None]
    jobs = {0, *(number for job in way for number in job.every)} if way else set(plan.by_job)
    found: dict[str, Problem] = {}
    for stage in dict.fromkeys(stage.name for job in sorted(jobs) for stage in plan.of_job(job)):
        try:
            loader.load(plan.profile_of(stage))
        except ConfigError as error:
            for problem in error.problems:
                found.setdefault(problem.message, replace(problem, message=f"練到「{stage}」時：{problem.message}"))
    return tuple(found.values())


def pending_names(profile: LoadedProfile) -> tuple[PendingName, ...]:
    found: dict[tuple[str, Ref], list[SourceRef]] = {}
    data = _plain(profile)
    for use in names_in(Settings, data):
        entry = profile.names.entries.get((use.domain, use.ref))
        if entry is not None and entry.status == "unsupported":
            places = found.setdefault((use.domain, use.ref), [])
            if (at := _place(profile, use)) and at not in places:
                places.append(at)
    return tuple(PendingName(domain, ref, tuple(places)) for (domain, ref), places in found.items())


def _place(profile: LoadedProfile, use: NameUse) -> SourceRef | None:
    return profile.where(*use.path)


def permissions_for(profile: LoadedProfile) -> tuple[PermissionNeed, ...]:
    """What the enabled features need, one entry for each permission. A feature that is off asks for nothing."""
    config, items = profile.settings.config, profile.settings.items
    needs: dict[str, PermissionNeed] = {}

    def need(wanted: bool, name: str, reason: str, *path: str | int, active: bool = True) -> None:
        if wanted and name not in needs:
            needs[name] = PermissionNeed(name, reason, profile.where(*path) if path else None, active)

    skills = next(
        (
            name
            for name in ("attack_skills", "buffs", "party_skills", "combo_skills", "status_cure_skills")
            if getattr(config, name)
        ),
        None,
    )
    fights = config.lock_map.attack_mode != "none"
    town = config.town_service
    companions = config.companions
    feeds = companions.pet.auto_feed or companions.homunculus.auto_feed
    party = config.party_follow.enabled
    forms = config.party is not None
    buys = any(supply.buy_to for supply in items.supplies.values())
    keeps = any(supply.keep for supply in items.supplies.values())

    need(True, "read.self", "讀取角色狀態", active=False)
    need(True, "read.world", "讀取周圍的怪物與地上的東西", active=False)
    need(True, "read.bag", "核對背包裡的補品與彈藥", active=False)
    need(True, "read.skills", "確認學了哪些技能", active=False)
    need(True, "query.catalog", "核對設定檔裡的名稱", active=False)
    need(True, "query.path", "尋路與射線檢查", active=False)
    need(party, "read.party", "組隊跟隨", "config", "party_follow", "enabled", active=False)
    need(forms, "read.party", "自動組隊", "config", "party", active=False)
    need(bool(config.party_skills), "read.party", "隊伍技能", "config", "party_skills", active=False)
    watches = config.encounter is not None and config.encounter.retreat_on_healer_dead
    need(watches, "read.party", "注意補師是否倒下", "config", "encounter", "retreat_on_healer_dead", active=False)

    need(True, "control.acquire", "正式操作前取得控制權")
    need(True, "act.move", "走路、坐下與撤退")
    need(fights, "act.attack", "攻擊怪物", "config", "lock_map", "attack_mode")
    need(skills is not None, "act.skill", "使用技能", "config", skills or "")
    flees = [ref for ref, rule in profile.settings.monsters.rules.items() if rule.teleport != "none"]
    escapes = config.teleport_auto.enabled or bool(flees)
    escape = ("config", "teleport_auto") if config.teleport_auto.enabled else ("monsters", "rules", *flees[:1])
    mount = config.mount_and_mech
    need(escapes, "act.skill", "瞬間移動", *escape)
    need(config.teleport_search.enabled, "act.skill", "瞬移找怪", "config", "teleport_search")
    defends = [i for i, rule in enumerate(config.danger_casts) if rule.defend_skills]
    need(bool(defends), "act.skill", "用技能防禦危險詠唱", "config", "danger_casts", *defends[:1])
    need(mount.auto_repair_below is not None, "act.skill", "修復魔導機甲", "config", "mount_and_mech")
    need(bool(config.recovery_items), "act.item", "喝水與解異常", "config", "recovery_items")
    need(escapes, "act.item", "蒼蠅翅膀", *escape)
    search = config.teleport_search
    searches = search.enabled and (search.use_wings or search.free_wings)
    need(searches, "act.item", "用蒼蠅翅膀找怪", "config", "teleport_search", "use_wings")
    need(config.loot.mode != "none", "act.pickup", "撿東西", "config", "loot", "mode")
    need(bool(config.combat.auto_ammo), "act.equip", "自動換彈藥", "config", "combat", "auto_ammo")
    need(bool(config.combat.auto_ammo), "act.item", "彈藥快用完時打開箭筒", "config", "combat", "auto_ammo")
    need(bool(config.equip_rules), "act.equip", "自動換裝", "config", "equip_rules")
    need(items.gear.enabled, "act.equip", "換上比較好的裝備", "items", "gear")
    crafts = items.craft_arrows.enabled and bool(config.combat.auto_ammo)
    need(crafts, "act.skill", "用製作箭矢", "items", "craft_arrows")
    need(crafts, "act.item", "選要做成箭的材料", "items", "craft_arrows")
    need(items.cart.enabled, "act.item", "搬動手推車的物品", "items", "cart", "enabled")
    halter = mount.dismount_cash_halter_in_combat
    need(halter, "act.item", "下商城坐騎", "config", "mount_and_mech", "dismount_cash_halter_in_combat")
    need(mount.warg_policy != "keep", "act.skill", "用騎狼術下狼", "config", "mount_and_mech", "warg_policy")
    need(party, "act.navigate", "跟隨隊長到別的地圖", "config", "party_follow", "enabled")
    need(forms, "act.party", "建立隊伍、邀請隊員、答覆邀請", "config", "party")
    need(forms, "act.navigate", "到集合的地方，跟著隊長走", "config", "party")
    need(feeds, "act.companion", "自動餵食", "config", "companions")
    need(bool(companions.fight_along), "act.companion", "指揮生命體和傭兵", "config", "companions", "fight_along")
    need(companions.homunculus.rest_hp_below is not None, "act.companion", "收回生命體", "config", "companions")
    need(config.lock_map.map is not None, "act.navigate", "前往練功地圖", "config", "lock_map", "map")
    need(bool(config.fallback_areas), "act.navigate", "換練功區", "config", "fallback_areas")
    warper = config.server_features.tw_warper
    need(warper, "act.dialog", "和免費傳送師對話", "config", "server_features", "tw_warper")

    if town.enabled:
        here = ("config", "town_service")
        need(True, "act.navigate", "回城整補", *here, "enabled")
        need(True, "act.dialog", "和城裡的 NPC 對話", *here, "enabled")
        need(town.auto_storage, "act.storage.deposit", "自動存倉", *here, "auto_storage")
        need(town.auto_storage and keeps, "act.storage.withdraw", "從倉庫領補給", *here, "auto_storage")
        need(bool(town.shop_npc) and buys, "act.shop.buy", "購買補給", "items", "supplies")
        sells = town.auto_sell_whitelist and items.sells
        need(sells, "act.shop.sell", "賣出設定裡寫著要賣的物品", *here, "auto_sell_whitelist")
        looks = items.identify.enabled
        need(looks, "act.item", "用放大鏡鑑定", "items", "identify")
        need(looks and bool(town.shop_npc), "act.shop.buy", "購買放大鏡", "items", "identify")
        need(looks and town.auto_storage, "act.storage.withdraw", "取出沒鑑定的裝備", "items", "identify")
        buys_gear = bool(town.gear_shops) and items.gear.enabled and items.gear.zeny_pct > 0
        need(buys_gear, "act.shop.buy", "購買裝備", "items", "gear")
        need(
            items.gear.enabled and town.auto_storage, "act.storage.withdraw", "拿出倉庫裡比較好的裝備", "items", "gear"
        )
        need(town.auto_repair, "act.shop.repair", "修理裝備", *here, "auto_repair")
        need(town.auto_repair, "act.equip", "修好後穿回裝備", *here, "auto_repair")
    for index, quest in enumerate(config.quest_goals):
        need(quest.auto_turn_in, "act.navigate", "前往回報任務", "config", "quest_goals", index)
        need(quest.auto_turn_in, "act.dialog", "回報任務", "config", "quest_goals", index)
    changes = any(is_automatic(change, profile.job_quests) for change in config.job_change)
    need(changes, "act.navigate", "前往轉職", "config", "job_change")
    need(changes, "act.dialog", "和轉職的 NPC 對話", "config", "job_change")
    second = [job for change in config.job_change if (job := profile.job_quests.get(change.to))]
    on_foot = [step for job in second for step in job.steps]
    here_too = ("config", "job_change")
    need(bool(second), "act.move", "走轉職的試煉場", *here_too)
    need(any(step.do == "trial" for step in on_foot), "act.attack", "打轉職的試煉", *here_too)
    need(any(step.items for step in on_foot), "act.attack", "收集轉職的材料", *here_too)
    need(any(step.items for step in on_foot), "act.pickup", "撿轉職的材料", *here_too)
    need(any(step.items for step in on_foot), "act.storage.withdraw", "從倉庫領轉職的材料", *here_too)
    need(bool(second), "act.item", "用蝴蝶翅膀來回轉職的地方", *here_too)
    need(any(job.weapon for job in second), "act.equip", "換上轉職送的武器", *here_too)
    firsts = [first_job(change.to) for change in config.job_change]
    need(any(firsts), "act.equip", "換上轉職送的武器", "config", "job_change")
    need(any(job is not None and job.boxes for job in firsts), "act.item", "打開轉職送的箭筒", "config", "job_change")
    # Every trip goes by the save point, one to hand in a quest too.
    trips = town.enabled or changes or any(quest.auto_turn_in for quest in config.quest_goals)
    home = trips and town.save_map is not None
    need(home, "act.item", "用蝴蝶翅膀回城", "config", "town_service", "save_map")
    need(home, "act.skill", "用瞬間移動回存檔點", "config", "town_service", "save_map")
    growth = config.growth_plan
    if growth.enabled:
        need(bool(growth.stat_targets), "act.allocate.stat", "自動配素質", "config", "growth_plan", "stat_targets")
        need(bool(growth.skill_targets), "act.allocate.skill", "自動學技能", "config", "growth_plan", "skill_targets")
    own = growth if growth.enabled else GrowthPlan()
    need(bool(profile.builds) and not own.stat_targets, "act.allocate.stat", "自動配素質", "config", "build")
    need(bool(profile.builds) and not own.skill_targets, "act.allocate.skill", "自動學技能", "config", "build")
    if profile.training is not None:
        # Asked once for all steps: the next one must not have to wait for the player.
        here = ("config", "route")
        need(True, "act.skill", "練功路線的打法", *here)
        need(True, "act.item", "練功路線的藥水", *here)
        need(True, "act.equip", "練功路線的彈藥", *here)
        need(True, "act.navigate", "前往練功地圖", *here)
        need(True, "act.dialog", "和免費傳送師對話", *here)
        need(town.enabled and town.auto_storage, "act.storage.withdraw", "從倉庫領補給", *here)
        need(town.enabled, "act.shop.buy", "購買練功路線的補給", *here)
    creates = config.character.create_if_missing
    need(creates, "act.char.create", "自動創角", "config", "character", "create_if_missing")
    return tuple(needs.values())


# --- difference --------------------------------------------------------------------------------

# What tells the rules of a list apart, so that a moved rule shows as moved and not as many changed fields.
IDENTITY = ("skill", "item", "name", "map", "stat", "quest", "monsters", "skills", "start")


def diff_profiles(old: LoadedProfile, new: LoadedProfile) -> tuple[ConfigDiff, ...]:
    """What changed, in the order of the settings. Values that are only defaults are compared too.

    ``source`` is where the new value is written; for a value that is gone, where the old one was.
    """
    found: list[ConfigDiff] = []
    _compare(_plain(old), _plain(new), (), (), _Pair(old, new), found)
    return tuple(found)


@dataclass(frozen=True, slots=True)
class _Pair:
    old: LoadedProfile
    new: LoadedProfile

    def add(
        self, found: list[ConfigDiff], before: Any, after: Any, was: tuple[str | int, ...], now: tuple[str | int, ...]
    ) -> None:
        source = self.new.sources.get(LoadedProfile.path_of(*now)) or self.old.sources.get(LoadedProfile.path_of(*was))
        if source is None:
            source = self.new.where(*now) or self.old.where(*was)
        path = LoadedProfile.path_of(*(now or was))
        found.append(ConfigDiff(path, text_of(before), text_of(after), source))


def _plain(profile: LoadedProfile) -> dict[str, Any]:
    # Python mode keeps number keys as numbers; the amounts still come out as they are written.
    data: dict[str, Any] = profile.settings.model_dump()
    return data


def _compare(
    before: Any,
    after: Any,
    was: tuple[str | int, ...],
    now: tuple[str | int, ...],
    pair: _Pair,
    found: list[ConfigDiff],
) -> None:
    if before == after:
        return
    if isinstance(before, dict) and isinstance(after, dict):
        for key in (*after, *(key for key in before if key not in after)):
            if key not in before:
                pair.add(found, None, after[key], (*was, key), (*now, key))
            elif key not in after:
                pair.add(found, before[key], None, (*was, key), (*now, key))
            else:
                _compare(before[key], after[key], (*was, key), (*now, key), pair, found)
    elif _are_rules(before) and _are_rules(after) and (before or after):
        _compare_rules(before, after, was, now, pair, found)
    else:
        pair.add(found, before, after, was, now)


def _are_rules(value: Any) -> bool:
    return isinstance(value, list) and all(isinstance(item, dict) for item in value)


def _compare_rules(
    before: list[dict[str, Any]],
    after: list[dict[str, Any]],
    was: tuple[str | int, ...],
    now: tuple[str | int, ...],
    pair: _Pair,
    found: list[ConfigDiff],
) -> None:
    old_ids, new_ids = _numbered(before), _numbered(after)
    kept_old = [id_ for id_ in old_ids if id_ in new_ids]
    kept_new = [id_ for id_ in new_ids if id_ in old_ids]
    if kept_old != kept_new:
        order = " → ".join(name for name, _ in old_ids), " → ".join(name for name, _ in new_ids)
        source = pair.new.where(*now)
        found.append(ConfigDiff(LoadedProfile.path_of(*now), *order, source))
    for id_, index in new_ids.items():
        if id_ in old_ids:
            place = old_ids[id_]
            _compare(before[place], after[index], (*was, place), (*now, index), pair, found)
        else:
            pair.add(found, None, _short(after[index]), (*was, index), (*now, index))
    for id_, index in old_ids.items():
        if id_ not in new_ids:
            source = pair.old.where(*was, index)
            path = LoadedProfile.path_of(*was, index)
            found.append(ConfigDiff(path, text_of(_short(before[index])), None, source))


def _numbered(rules: Sequence[dict[str, Any]]) -> dict[tuple[str, int], int]:
    """(name, how many of that name came before) to index."""
    seen: dict[str, int] = {}
    result = {}
    for index, rule in enumerate(rules):
        name = next((text_of(rule[key]) for key in IDENTITY if rule.get(key)), None) or f"第 {index + 1} 項"
        result[(name, seen.get(name, 0))] = index
        seen[name] = seen.get(name, 0) + 1
    return result


def _short(rule: dict[str, Any]) -> dict[str, Any]:
    return {key: value for key, value in rule.items() if value not in (None, [], False)}


def text_of(value: Any) -> str | None:
    if value is None:
        return None
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, list):
        return "[" + ", ".join(text_of(item) or "null" for item in value) + "]"
    if isinstance(value, dict):
        return "{ " + ", ".join(f"{key}: {text_of(item) or 'null'}" for key, item in value.items()) + " }"
    return str(value)
