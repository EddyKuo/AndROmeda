"""Which permissions of 262 §3 a plan needs, and for what.

A new feature gets a row in ``_ROWS``. Without one the game refuses what it does, or the player is never told of it.
"""

from __future__ import annotations

from collections.abc import Callable
from dataclasses import dataclass

from ro_agent.config.job_quests import is_automatic
from ro_agent.config.models import ConfigFile
from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.types import SourceRef
from ro_agent.rules.brewing import PHARMACY
from ro_agent.rules.first_jobs import first_job

Way = tuple[str | int, ...]


@dataclass(frozen=True, slots=True)
class PermissionNeed:
    """A permission of 262 §3 that an enabled feature needs."""

    name: str
    reason: str
    source: SourceRef | None = None
    # False: needed in observe mode too, for reading and looking up.
    only_active: bool = True
    # The plan can do without this feature: ``deny`` switches it off (config/denied.py). Else it keeps the plan from
    # starting.
    optional: bool = False


class _Plan:
    """What the rows ask about."""

    def __init__(self, profile: LoadedProfile) -> None:
        config = self.config = profile.settings.config
        self.items = profile.settings.items
        town = self.town = config.town_service
        self.routed = profile.training is not None
        self.skills = next(
            (
                name
                for name in ("attack_skills", "buffs", "party_skills", "combo_skills", "status_cure_skills")
                if getattr(config, name)
            ),
            None,
        )
        flees = next((ref for ref, rule in profile.settings.monsters.rules.items() if rule.teleport != "none"), None)
        self.escape: Way | None = None if flees is None else ("monsters", "rules", flees)
        if config.teleport_auto.enabled:
            self.escape = ("config", "teleport_auto")
        self.shield = next((at for at, rule in enumerate(config.danger_casts) if rule.defend_skills), None)
        self.hand_in = next((at for at, quest in enumerate(config.quest_goals) if quest.auto_turn_in), None)
        self.crafts = self.items.craft_arrows.enabled and bool(config.combat.auto_ammo)
        self.changes = any(is_automatic(change, profile.job_quests) for change in config.job_change)
        self.firsts = [job for change in config.job_change if (job := first_job(change.to)) is not None]
        quests = profile.job_quests
        self.seconds = [quests[change.to] for change in config.job_change if change.to in quests]
        self.trials = any(step.do == "trial" for job in self.seconds for step in job.steps)
        self.collects = any(step.items for job in self.seconds for step in job.steps)
        # Somebody of the job talks only to who carries next to nothing, owns no Zeny, or has neither mount nor cart.
        self.bares = any(step.bare for job in self.seconds for step in job.steps)
        self.penniless = any(step.penniless for job in self.seconds for step in job.steps)
        self.unburdened = any(step.unburdened for job in self.seconds for step in job.steps)
        self.builds = profile.builds.values()
        # Of the list of gear: the hunts, and what somebody makes. Who follows a leader goes nowhere for them.
        listed = self.items.gear.enabled and self.items.gear.goals and not config.party_follow.enabled
        self.pieces = profile.gear_goals.pieces.values() if listed else ()
        self.forges = any(step.do == "make" for piece in self.pieces for step in piece.steps)
        # Nobody leaves a map that the player has named for a piece (job_quest.pieces).
        plan = profile.training
        stays = bool(plan.named or plan.aim) if plan is not None else config.lock_map.map is not None
        self.barters = not stays and any(step.trades for piece in self.pieces for step in piece.steps)
        learns = any(PHARMACY == skill for one in self.builds for skill, *_ in one.skills)
        self.brews = town.enabled and self.items.craft.brew and learns
        # Every trip goes by the save point, one to hand in a quest too.
        trips = town.enabled or self.changes or self.hand_in is not None
        self.goes_home = trips and town.save_map is not None
        # In town.
        supplies, gear = self.items.supplies.values(), self.items.gear
        self.stores = town.enabled and town.auto_storage
        self.keeps = any(supply.keep for supply in supplies)
        self.repairs = town.enabled and town.auto_repair
        self.looks = town.enabled and self.items.identify.enabled
        self.shops = town.enabled and bool(town.shop_npc)
        self.buys = any(supply.buy_to for supply in supplies)
        self.buys_gear = town.enabled and bool(town.gear_shops) and gear.enabled and gear.zeny_pct > 0
        self.sells = town.enabled and town.auto_sell_whitelist and bool(self.items.sells)
        self.refines = town.enabled and self.items.refine.enabled
        self.cards = town.enabled and self.items.cards.enabled


def _guards_healer(config: ConfigFile) -> bool:
    return config.encounter is not None and config.encounter.retreat_on_healer_dead


def _searches_by_wing(config: ConfigFile) -> bool:
    search = config.teleport_search
    return search.enabled and (search.use_wings or search.free_wings)


def _feeds(config: ConfigFile) -> bool:
    return config.companions.pet.auto_feed or config.companions.homunculus.auto_feed


@dataclass(frozen=True, slots=True)
class _Row:
    name: str
    reason: str
    # Where the plan says that it wants this. None: it does not.
    at: Callable[[_Plan], Way | None]
    optional: bool = False
    only_active: bool = True


def _always(plan: _Plan) -> Way:
    return ()


def _when(wanted: Callable[[_Plan], object], way: str) -> Callable[[_Plan], Way | None]:
    parts = tuple(way.split("."))
    return lambda plan: parts if wanted(plan) else None


def _config(wanted: Callable[[ConfigFile], object], way: str) -> Callable[[_Plan], Way | None]:
    return _when(lambda plan: wanted(plan.config), f"config.{way}")


def _handing_in(plan: _Plan) -> Way | None:
    return None if plan.hand_in is None else ("config", "quest_goals", plan.hand_in)


_CHANGE, _ROUTE, _GOALS = "config.job_change", "config.route", "items.gear.goals"
_SAVE_MAP, _STORAGE, _REPAIR = (f"config.town_service.{name}" for name in ("save_map", "auto_storage", "auto_repair"))
_HALTER = "mount_and_mech.dismount_cash_halter_in_combat"

# By permission. Of the rows of one that hold, the player is told the first: put what the player has written before what
# comes along with it.
_ROWS = (
    _Row("read.self", "讀取角色狀態", _always, only_active=False),
    _Row("read.world", "讀取周圍的怪物與地上的東西", _always, only_active=False),
    _Row("read.bag", "核對背包裡的補品與彈藥", _always, only_active=False),
    _Row("read.skills", "確認學了哪些技能", _always, only_active=False),
    _Row(
        "read.party",
        "組隊跟隨",
        _config(lambda c: c.party_follow.enabled, "party_follow.enabled"),
        only_active=False,
    ),
    _Row("read.party", "自動組隊", _config(lambda c: c.party is not None, "party"), only_active=False),
    _Row("read.party", "隊伍技能", _config(lambda c: c.party_skills, "party_skills"), only_active=False),
    _Row(
        "read.party", "注意補師是否倒下", _config(_guards_healer, "encounter.retreat_on_healer_dead"), only_active=False
    ),
    _Row("query.catalog", "核對設定檔裡的名稱", _always, only_active=False),
    _Row("query.path", "尋路與射線檢查", _always, only_active=False),
    _Row("control.acquire", "正式操作前取得控制權", _always),
    _Row(
        "act.char.create",
        "自動創角",
        _config(lambda c: c.character.create_if_missing, "character.create_if_missing"),
        optional=True,
    ),
    _Row("act.move", "走路、坐下與撤退", _always),
    _Row("act.attack", "攻擊怪物", _config(lambda c: c.lock_map.attack_mode != "none", "lock_map.attack_mode")),
    _Row("act.attack", "打轉職的試煉", _when(lambda p: p.trials, _CHANGE)),
    _Row("act.attack", "收集轉職的材料", _when(lambda p: p.collects, _CHANGE)),
    _Row("act.skill", "使用技能", lambda p: ("config", p.skills) if p.skills else None),
    _Row("act.skill", "瞬間移動", lambda p: p.escape),
    _Row("act.skill", "瞬移找怪", _config(lambda c: c.teleport_search.enabled, "teleport_search")),
    _Row(
        "act.skill", "用技能防禦危險詠唱", lambda p: None if p.shield is None else ("config", "danger_casts", p.shield)
    ),
    _Row(
        "act.skill", "修復魔導機甲", _config(lambda c: c.mount_and_mech.auto_repair_below is not None, "mount_and_mech")
    ),
    _Row("act.skill", "用製作箭矢", _when(lambda p: p.crafts, "items.craft_arrows")),
    _Row("act.skill", "用配藥做藥水", _when(lambda p: p.brews, "items.craft.brew"), optional=True),
    _Row(
        "act.skill",
        "用騎狼術下狼",
        _config(lambda c: c.mount_and_mech.warg_policy != "keep", "mount_and_mech.warg_policy"),
    ),
    _Row("act.skill", "用瞬間移動回存檔點", _when(lambda p: p.goes_home, _SAVE_MAP)),
    _Row("act.skill", "練功路線的打法", _when(lambda p: p.routed, _ROUTE)),
    _Row("act.item", "喝水與解異常", _config(lambda c: c.recovery_items, "recovery_items")),
    _Row("act.item", "蒼蠅翅膀", lambda p: p.escape),
    _Row("act.item", "用蒼蠅翅膀找怪", _config(_searches_by_wing, "teleport_search.use_wings")),
    _Row("act.item", "彈藥快用完時打開箭筒", _config(lambda c: c.combat.auto_ammo, "combat.auto_ammo")),
    _Row("act.item", "選要做成箭的材料", _when(lambda p: p.crafts, "items.craft_arrows")),
    _Row("act.item", "搬動手推車的物品", _when(lambda p: p.items.cart.enabled, "items.cart.enabled")),
    _Row("act.item", "下商城坐騎", _config(lambda c: c.mount_and_mech.dismount_cash_halter_in_combat, _HALTER)),
    _Row("act.item", "用放大鏡鑑定", _when(lambda p: p.looks, "items.identify")),
    _Row("act.item", "用蝴蝶翅膀來回轉職的地方", _when(lambda p: p.seconds, _CHANGE)),
    _Row("act.item", "打開轉職送的箭筒", _when(lambda p: any(job.boxes for job in p.firsts), _CHANGE)),
    _Row("act.item", "用蝴蝶翅膀回城", _when(lambda p: p.goes_home, _SAVE_MAP)),
    _Row("act.item", "練功路線的藥水", _when(lambda p: p.routed, _ROUTE)),
    _Row("act.item", "選要做的藥水", _when(lambda p: p.brews, "items.craft.brew"), optional=True),
    _Row("act.item", "用鎚子打造裝備", _when(lambda p: p.forges, "items.craft.forge"), optional=True),
    _Row("act.pickup", "撿東西", _config(lambda c: c.loot.mode != "none", "loot.mode"), optional=True),
    _Row("act.pickup", "撿轉職的材料", _when(lambda p: p.collects, _CHANGE)),
    _Row("act.pickup", "撿裝備清單要的東西", _when(lambda p: p.pieces, _GOALS), optional=True),
    _Row("act.equip", "自動換彈藥", _config(lambda c: c.combat.auto_ammo, "combat.auto_ammo")),
    _Row("act.equip", "自動換裝", _config(lambda c: c.equip_rules, "equip_rules")),
    _Row("act.equip", "換上比較好的裝備", _when(lambda p: p.items.gear.enabled, "items.gear")),
    _Row("act.equip", "修好後穿回裝備", _when(lambda p: p.repairs, _REPAIR)),
    _Row("act.equip", "精煉前脫下裝備，之後穿回去", _when(lambda p: p.refines, "items.refine")),
    _Row("act.equip", "插卡片前脫下裝備，之後穿回去", _when(lambda p: p.cards, "items.cards")),
    _Row("act.equip", "換上轉職送的武器", _when(lambda p: p.firsts or any(job.weapon for job in p.seconds), _CHANGE)),
    _Row("act.equip", "轉職前把裝備脫下", _when(lambda p: p.bares, _CHANGE)),
    _Row("act.equip", "轉職前下坐騎、放開獵鷹、卸下手推車", _when(lambda p: p.unburdened, _CHANGE)),
    _Row("act.equip", "練功路線的彈藥", _when(lambda p: p.routed, _ROUTE)),
    _Row("act.companion", "自動餵食", _config(_feeds, "companions"), optional=True),
    _Row(
        "act.companion",
        "指揮生命體和傭兵",
        _config(lambda c: c.companions.fight_along, "companions.fight_along"),
        optional=True,
    ),
    _Row(
        "act.companion",
        "收回生命體",
        _config(lambda c: c.companions.homunculus.rest_hp_below is not None, "companions"),
        optional=True,
    ),
    _Row("act.party", "建立隊伍、邀請隊員、答覆邀請", _config(lambda c: c.party is not None, "party")),
    _Row("act.navigate", "跟隨隊長到別的地圖", _config(lambda c: c.party_follow.enabled, "party_follow.enabled")),
    _Row("act.navigate", "到集合的地方，跟著隊長走", _config(lambda c: c.party is not None, "party")),
    _Row("act.navigate", "前往練功地圖", _config(lambda c: c.lock_map.map is not None, "lock_map.map")),
    _Row("act.navigate", "換練功區", _config(lambda c: c.fallback_areas, "fallback_areas")),
    _Row("act.navigate", "回城整補", _config(lambda c: c.town_service.enabled, "town_service.enabled")),
    _Row("act.navigate", "前往回報任務", _handing_in),
    _Row("act.navigate", "前往轉職", _when(lambda p: p.changes, _CHANGE)),
    _Row("act.navigate", "前往練功地圖", _when(lambda p: p.routed, _ROUTE)),
    _Row("act.navigate", "去打、去做裝備清單上的裝備", _when(lambda p: p.pieces, _GOALS), optional=True),
    _Row("act.dialog", "和免費傳送師對話", _config(lambda c: c.server_features.tw_warper, "server_features.tw_warper")),
    _Row("act.dialog", "和城裡的 NPC 對話", _config(lambda c: c.town_service.enabled, "town_service.enabled")),
    _Row("act.dialog", "回報任務", _handing_in),
    _Row("act.dialog", "和轉職的 NPC 對話", _when(lambda p: p.changes, _CHANGE)),
    _Row("act.dialog", "和免費傳送師對話", _when(lambda p: p.routed, _ROUTE)),
    _Row("act.dialog", "請 NPC 做裝備", _when(lambda p: p.pieces, _GOALS), optional=True),
    _Row("act.shop.buy", "購買補給", _when(lambda p: p.shops and p.buys, "items.supplies")),
    _Row("act.shop.buy", "購買放大鏡", _when(lambda p: p.shops and p.looks, "items.identify")),
    _Row("act.shop.buy", "購買裝備", _when(lambda p: p.buys_gear, "items.gear")),
    _Row("act.shop.buy", "購買精煉材料", _when(lambda p: p.refines, "items.refine")),
    _Row("act.shop.buy", "購買練功路線的補給", _when(lambda p: p.routed and p.town.enabled, _ROUTE)),
    # The counter where one thing is given for another is a shop as well, and is gone to without ``town_service``.
    _Row("act.shop.buy", "用材料換裝備清單上的裝備", _when(lambda p: p.barters, _GOALS), optional=True),
    _Row(
        "act.shop.sell",
        "賣出設定裡寫著要賣的物品",
        _when(lambda p: p.sells, "config.town_service.auto_sell_whitelist"),
        optional=True,
    ),
    _Row("act.shop.repair", "修理裝備", _when(lambda p: p.repairs, _REPAIR), optional=True),
    # A client from before 2026-12-29 cannot give this.
    _Row("act.refine", "精煉身上的武器和防具", _when(lambda p: p.refines, "items.refine"), optional=True),
    _Row("act.refine", "把卡片插進裝備", _when(lambda p: p.cards, "items.cards"), optional=True),
    # Not optional, and before the trips: without it nobody is reborn, and that is to be heard before the start and not
    # in front of the Valkyrie.
    _Row("act.storage.deposit", "轉職前把身上的東西存進倉庫", _when(lambda p: p.bares, _CHANGE)),
    _Row("act.storage.deposit", "轉生前把 Zeny 存進銀行", _when(lambda p: p.penniless, _CHANGE)),
    _Row("act.storage.deposit", "自動存倉", _when(lambda p: p.stores, _STORAGE), optional=True),
    # Not optional: things would go into the storage that nobody takes out again.
    _Row("act.storage.withdraw", "從倉庫領補給", _when(lambda p: p.stores and p.keeps, _STORAGE)),
    _Row("act.storage.withdraw", "取出沒鑑定的裝備", _when(lambda p: p.stores and p.looks, "items.identify")),
    _Row(
        "act.storage.withdraw",
        "拿出倉庫裡比較好的裝備",
        _when(lambda p: p.stores and p.items.gear.enabled, "items.gear"),
    ),
    _Row("act.storage.withdraw", "從倉庫領精煉材料", _when(lambda p: p.stores and p.refines, "items.refine")),
    _Row("act.storage.withdraw", "從倉庫領要插的卡片", _when(lambda p: p.stores and p.cards, "items.cards")),
    _Row("act.storage.withdraw", "從倉庫領轉職的材料", _when(lambda p: p.collects, _CHANGE)),
    _Row("act.storage.withdraw", "領回轉職前存進倉庫的東西", _when(lambda p: p.bares, _CHANGE)),
    _Row("act.storage.withdraw", "領回轉生前存進銀行的 Zeny", _when(lambda p: p.penniless, _CHANGE)),
    _Row("act.storage.withdraw", "從倉庫領補給", _when(lambda p: p.stores and p.routed, _ROUTE)),
    # What the player has written goes before the build.
    _Row(
        "act.allocate.stat",
        "自動配素質",
        _config(lambda c: c.growth_plan.enabled and c.growth_plan.stat_targets, "growth_plan.stat_targets"),
        optional=True,
    ),
    _Row(
        "act.allocate.stat",
        "自動配素質",
        _when(lambda p: any(one.stats for one in p.builds), "config.build"),
        optional=True,
    ),
    _Row(
        "act.allocate.skill",
        "自動學技能",
        _config(lambda c: c.growth_plan.enabled and c.growth_plan.skill_targets, "growth_plan.skill_targets"),
        optional=True,
    ),
    _Row(
        "act.allocate.skill",
        "自動學技能",
        _when(lambda p: any(one.skills for one in p.builds), "config.build"),
        optional=True,
    ),
)


def permissions_for(profile: LoadedProfile) -> tuple[PermissionNeed, ...]:
    """What the enabled features need, one entry for each permission. A feature that is off asks for nothing. With a
    training route it is asked once for all its steps: the next one must not have to wait for the player."""
    plan = _Plan(profile)
    needs: dict[str, PermissionNeed] = {}
    for row in _ROWS:
        if row.name not in needs and (way := row.at(plan)) is not None:
            source = profile.where(*way) if way else None
            needs[row.name] = PermissionNeed(row.name, row.reason, source, row.only_active, row.optional)
    return tuple(needs.values())
