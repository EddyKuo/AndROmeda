"""The settings files as types (265 §3 to §5). The JSON Schemas are made from these.

Every field has a default, so one override file on its own is valid too: files are checked one by one, merged as
plain data, and the result is checked again. Field descriptions become the editor's hints: keep them in Chinese.
"""

from __future__ import annotations

from typing import Annotated, Any, Literal

from pydantic import (
    BaseModel,
    BeforeValidator,
    ConfigDict,
    Discriminator,
    Field,
    Tag,
    ValidationError,
    ValidatorFunctionWrapHandler,
    field_validator,
    model_validator,
)

from ro_agent.config.values import Amount, ItemRef, MapRef, MonsterRef, Name, SkillRef, StatusRef

Count = Annotated[int, Field(ge=0)]
Pct = Annotated[int, Field(ge=0, le=100)]
Seconds = Annotated[float, Field(ge=0, allow_inf_nan=False)]
Weight = Annotated[float, Field(ge=0, allow_inf_nan=False)]
Point = Annotated[list[Count], Field(min_length=2, max_length=2)]
Mount = Literal["騎狼", "魔導機甲", "商城坐騎", "騎乘"]
Element = Literal["無", "水", "地", "火", "風", "毒", "聖", "暗", "念", "不死"]
Race = Literal["無形", "不死", "動物", "植物", "昆蟲", "魚貝", "惡魔", "人形", "天使", "龍族"]
Size = Literal["小型", "中型", "大型"]


class Model(BaseModel):
    model_config = ConfigDict(extra="forbid", frozen=True, strict=True)


class Rule(Model):
    """One of a list. The loader leaves out those that are off, so nothing behind it has to ask."""

    off: bool = Field(default=False, description="true＝暫時不用這一條，不必刪掉。")


# --- jobs/*.yaml -------------------------------------------------------------------------------


class Moment(Rule):
    """About the character alone, but for its statuses. All that are written must hold. One that cannot be told is not
    met."""

    hp_below: Amount | None = Field(
        default=None,
        description="HP 低於這個值才用。寫 55%（上限的比例）或 800（固定數值）。",
    )
    hp_above: Amount | None = Field(default=None, description="HP 高於這個值才用。")
    sp_below: Amount | None = Field(default=None, description="SP 低於這個值才用。")
    sp_above: Amount | None = Field(default=None, description="SP 高於這個值才用。")
    ap_above: Amount | None = Field(default=None, description="AP 高於這個值才用（四轉）。")
    spirits_at_least: Count | None = Field(default=None, description="身上至少要有幾顆氣球（或硬幣、靈魂）。")
    spirits_below: Count | None = Field(
        default=None, description="身上的氣球（或硬幣、靈魂）少於幾顆才用，常用來補滿。"
    )
    forbid_mount: list[Mount] = Field(default=[], description="騎著這些坐騎時不用，例如 [騎狼]。")
    require_mount: list[Mount] = Field(default=[], description="要騎著這些坐騎才用，例如 [魔導機甲]。")
    only_when_safe: bool = Field(default=False, description="true＝沒有怪貼身時才用。")
    only_when_fighting: bool = Field(default=False, description="true＝有要打的怪，或有怪正在打你時才用。")
    min_aggressives: Count | None = Field(default=None, description="至少有幾隻怪正在打你才用。")


class OwnConditions(Moment):
    when_status_active: list[StatusRef] = Field(
        default=[],
        description="身上有清單裡任一種狀態才用，例如 [中毒, 沉默]。",
    )
    when_status_missing: list[StatusRef] = Field(default=[], description="身上沒有這些狀態才用，常用來補輔助狀態。")


class Conditions(OwnConditions):
    """And about what is aimed at, and what it costs."""

    min_hp_after: Amount | None = Field(default=None, description="扣掉這次消耗後，HP 至少要剩這麼多。")
    min_sp_after: Amount | None = Field(default=None, description="扣掉這次消耗後，SP 至少要剩這麼多。")
    min_ap_after: Amount | None = Field(default=None, description="扣掉這次消耗後，AP 至少要剩這麼多。")
    min_safe_hits: Count | None = Field(default=None, description="至少會打中幾隻可以打的怪，而且不會波及禁打的怪。")
    monsters: list[MonsterRef] = Field(default=[], description="只對這些怪用。寫在 buffs 裡，是這些怪正在打你才用。")
    not_monsters: list[MonsterRef] = Field(default=[], description="不對這些怪用。")
    target_elements: list[Element] = Field(default=[], description="只對這些屬性的目標用。屬性未知時不用。")
    target_races: list[Race] = Field(default=[], description="只對這些種族的目標用。")
    target_sizes: list[Size] = Field(default=[], description="只對這些體型的目標用。")
    target_hp_above: Amount | None = Field(
        default=None, description="目標的 HP 高於這個值才用。怪被打過才看得到 HP，還不知道時不用。"
    )
    target_hp_below: Amount | None = Field(default=None, description="目標的 HP 低於這個值才用，例如補血用 65%。")
    target_dead: bool | None = Field(default=None, description="true＝只對倒地的隊友用（復活術）。")
    target_status_missing: list[StatusRef] = Field(
        default=[],
        description="目標身上沒有這些狀態才用，例如補天使之賜福。",
    )
    target_roles: list[str] = Field(
        default=[], description="只對這些職責的隊友用。可以寫：坦克、補師、魔法輸出、遠程輸出、近戰輸出。"
    )
    dist_range: Point | None = Field(default=None, description="與目標的距離，寫 [最近, 最遠] 格，例如 [4, 9]。")
    cooldown_sec: Seconds | None = Field(default=None, description="同一條規則至少隔幾秒才再用一次。")
    max_cast_sec: Seconds | None = Field(
        default=None, description="詠唱超過幾秒就不用。放過一次才知道要多久，所以第一次一定會放。"
    )


class SkillRule(Conditions):
    skill: SkillRef = Field(
        description="技能名稱、英文代號或編號，例如 二連矢、AC_DOUBLE、46。還沒學會就自動略過。",
    )
    level: Annotated[int, Field(ge=1)] | None = Field(
        default=None,
        description="固定用第幾級。要用學到的最高級請改寫 use_learned_max。",
    )
    use_learned_max: bool = Field(default=False, description="true＝用目前學到的最高等級。")
    learned_at_least: Annotated[int, Field(ge=1)] | None = Field(
        default=None,
        description="學到第幾級以後才用。剛學會的招常常比練滿的舊招弱，例如致命威脅 1 級時還不如背刺。",
    )
    base_level_at_least: Annotated[int, Field(ge=1)] | None = Field(
        default=None,
        description="角色 Base 等級到這裡以後才用。給傷害跟著 Base 等級長的招用，等級低時舊招比較省 SP。",
    )


class ComboRule(SkillRule):
    after_skill: SkillRef = Field(description="前一招。確認前一招成功後，才接這一招。")


class Combat(Model):
    preferred_distance: Count = Field(
        default=1,
        description="想和怪保持幾格：走近時停在這裡，後退時也退到這麼遠。近戰寫 1，弓手約 6。",
    )
    max_distance: Count = Field(
        default=9,
        description="怪在幾格內就開打。武器或技能打不到時，會先走到打得到的地方。",
    )
    kite_when_closer_than: Count = Field(
        default=0,
        description="怪比這個距離還近就先後退，退到 preferred_distance 那麼遠再打。0＝不後退。",
    )
    auto_ammo: list[ItemRef] = Field(
        default=[], description="想用哪幾種彈藥，最想用的寫最前面。身上有幾種就裝清單裡最前面的那種，用完換下一種。"
    )
    ammo_optional: bool = Field(
        default=False,
        description="true＝彈藥用完或裝不上也繼續打，只有要用彈藥的招放不出來。false＝回城補給，沒有設定回城就暫停。",
    )
    basic_attack_fallback: bool = Field(default=True, description="true＝沒有技能可用時改用普攻。")
    sit_for_skills: list[SkillRef] = Field(
        default=[],
        description="學會這裡的任何一招以後，SP 低就坐下回，不靠普攻頂著；被打時還是會普攻。給靠法術打怪的職業。",
    )
    kite_pause_sec: Annotated[float, Field(ge=0.2, le=5)] = Field(
        default=1, description="〔微調〕後退一步後，幾秒內先攻擊，不再退。"
    )
    cornered_sec: Annotated[float, Field(ge=0, le=60)] = Field(
        default=10, description="〔微調〕退到沒路時，站著打幾秒再試著退。"
    )


class EquipRule(Rule):
    name: str = Field(description="這條規則的名稱，顯示在面板上，自己看得懂就好。")
    when_weapon_broken: bool | None = Field(default=None, description="true＝武器損壞時換上。")
    target_elements: list[Element] = Field(default=[], description="目標是這些屬性時換上。")
    target_races: list[Race] = Field(default=[], description="目標是這些種族時換上。")
    for_skills: list[SkillRef] = Field(default=[], description="要用這些技能前換上。")
    right_hand: ItemRef | None = Field(default=None, description="右手裝備。")
    left_hand: ItemRef | None = Field(default=None, description="左手裝備。")


class MountAndMech(Model):
    dismount_cash_halter_in_combat: bool = Field(
        default=False,
        description="true＝騎商城坐騎不能攻擊時，允許再用一次背包裡的坐騎用韁繩（12622）下騎。",
    )
    warg_policy: Literal["keep", "dismount_for_bow_skills"] = Field(
        default="keep",
        description="騎狼時的做法。keep＝維持現狀，dismount_for_bow_skills＝為了用弓技，再放一次騎狼術下狼。",
    )
    min_fuel: Count = Field(default=0, description="魔導機甲燃料低於幾個就當成不足。0＝不檢查。")
    pause_heat_skills_when_overheated: bool = Field(
        default=False,
        description="true＝過熱時停用機甲的武器招式。機甲是挨打才會加熱，自己出招不會，所以通常不必開。",
    )
    auto_repair_below: Amount | None = Field(
        default=None,
        description="機甲 HP 低於這個值就用修復。背包要有修復工具組，以及和修復技能等級相配的補血丹。",
    )


class JobFile(Model):
    includes: list[str] = Field(
        default=[],
        description="先引入的同類檔案，例如 [jobs/我的基礎.yaml]。這個檔案寫的會蓋過它們。",
    )
    combat: Combat = Field(default=Combat(), description="走位、距離、普攻與彈藥。")
    buffs: list[SkillRule] = Field(default=[], description="自動補的輔助狀態、姿態與蓄氣，由上往下檢查。")
    status_cure_skills: list[SkillRule] = Field(default=[], description="用來解除異常狀態的技能。")
    party_skills: list[SkillRule] = Field(default=[], description="對隊友用的技能：復活、補血、輔助。")
    combo_skills: list[ComboRule] = Field(default=[], description="連段：前一招成功後要接的招。")
    attack_skills: list[SkillRule] = Field(
        default=[],
        description="攻擊技能。順序就是優先順序，由上往下選第一個符合條件的。",
    )
    equip_rules: list[EquipRule] = Field(default=[], description="自動換裝規則。")
    mount_and_mech: MountAndMech = Field(default=MountAndMech(), description="坐騎與魔導機甲。")


# --- encounters/*.yaml -------------------------------------------------------------------------


class Encounter(Model):
    boss: MonsterRef | None = Field(default=None, description="這份檔案要打的王。")
    allow_maps: list[MapRef] = Field(default=[], description="只在這些地圖套用這份檔案。空清單＝不限地圖。")
    rally_point: Point | None = Field(default=None, description="撤退後重新集合的座標 [X, Y]。")
    retreat_on_healer_dead: bool = Field(default=True, description="true＝補師倒地就撤退。")


class DangerCast(Rule):
    skills: list[SkillRef] = Field(description="王開始用這些技能時要反應。")
    response: Literal["evade", "defend", "evade_or_defend", "retreat"] = Field(
        default="evade_or_defend",
        description=("evade＝走開，defend＝用防禦技，evade_or_defend＝來得及就走開、來不及就防禦，retreat＝撤退。"),
    )
    defend_skills: list[SkillRef] = Field(default=[], description="防禦時依序嘗試的技能。")


class SummonRule(Rule):
    monsters: list[MonsterRef] = Field(description="王叫出來的小怪。")
    when_threatening_support: bool = Field(default=False, description="true＝小怪威脅到補師時才套用。")
    override_priority: Literal["highest", "normal"] = Field(
        default="normal",
        description="highest＝先打這些小怪，normal＝照原本順序。",
    )


class EncounterFile(Model):
    includes: list[str] = Field(default=[], description="先引入的同類檔案，例如 [encounters/baphomet.yaml]。")
    encounter: Encounter | None = Field(default=None, description="是哪一隻王、在哪些地圖。")
    danger_casts: list[DangerCast] = Field(default=[], description="看到王讀條或地面危險提示時的反應。")
    summon_rules: list[SummonRule] = Field(default=[], description="小怪的處理方式。")


# --- control/config.yaml -----------------------------------------------------------------------


class Character(Model):
    name: str = Field(default="", description="角色名稱。")
    fallback_names: list[str] = Field(default=[], description="創角時名稱被用掉，就依序試這些。")
    create_if_missing: bool = Field(
        default=False,
        description="true＝找不到角色時自動建立（另需授權）。絕不刪除角色。",
    )
    preferred_slot: Count = Field(default=0, description="優先使用的角色格，從 0 開始。")
    race: Literal["human", "doram"] = Field(default="human", description="human＝人類初學者，doram＝喵族召喚師。")
    sex: Literal["auto", "male", "female"] = Field(
        default="auto",
        description="auto＝看要轉的職業，只收女性的（舞孃、疾風忍者等）建女角色，其他建男角色。male＝男，female＝女。",
    )
    hair_style: Annotated[int, Field(ge=1, le=23)] = Field(
        default=1,
        description="髮型編號。人類 1 到 23，喵族 1 到 6。",
    )
    hair_color: Annotated[int, Field(ge=0, le=8)] = Field(default=0, description="髮色編號，0 到 8。")


class Goal(Model):
    then: str = Field(
        default="",
        description="達到等級、時間、擊殺、蒐集、存錢的目標後，接著用哪個方案，不停下來。空白＝停。",
    )
    base_level: Count = Field(default=0, description="練到這個 Base 等級就停。0＝不限制。")
    job_level: Count = Field(default=0, description="練到這個 Job 等級就停。0＝不限制。")
    max_minutes: Count = Field(default=0, description="最多練幾分鐘。0＝不限制。")
    max_zeny_spent: Count = Field(
        default=0,
        description="〔舊寫法〕請改用 spending。這一趟最多花多少 Zeny，用完就不再買東西、不再存倉，"
        "繼續練功。0＝不限制。和 spending 都有寫時，兩個都算，先到的先停。",
    )
    max_deaths: Count = Field(default=0, description="死亡幾次就停。0＝不限制。")
    kill_counts: dict[MonsterRef, Count] = Field(default={}, description="要打幾隻，例如 { 瘋兔: 50 }。")
    collect_items: dict[ItemRef, Count] = Field(
        default={},
        description="這一趟撿到幾個就停，例如 { 三葉幸運草: 30 }。伺服器自動撿的也算，買的和從倉庫拿的不算。",
    )
    zeny: Count = Field(
        default=0,
        description="擁有這麼多 Zeny 就停，例如 1000000。算身上的，加上已經問到的銀行存款。"
        "停之前會先回城賣東西、存倉。0＝不限制。",
    )
    stock: dict[ItemRef, Count] = Field(
        default={},
        description="手上總共有這麼多就停，例如 { 燃燒的心臟: 100 }。背包、手推車和倉庫都算，不管是哪一次拿到的。"
        "倉庫要這次開過才知道裡面有什麼。寫在這裡的東西一定撿、不賣、存倉。寫好幾樣時，全部湊齊才停。",
    )


class Break(Rule):
    start: Annotated[str, Field(pattern=r"^([01][0-9]|2[0-3]):[0-5][0-9]$")] = Field(
        description='開始休息的時間，寫成 "23:30"。',
    )
    end: Annotated[str, Field(pattern=r"^([01][0-9]|2[0-3]):[0-5][0-9]$")] = Field(
        description='結束休息的時間，寫成 "07:00"。',
    )
    days: list[Literal["一", "二", "三", "四", "五", "六", "日"]] = Field(
        default=[],
        description="只在星期幾休息，例如 [六, 日]。空白＝每天。休息到隔天早上的，算開始的那一天。",
    )


class AvoidZone(Rule):
    center: Point = Field(description="中心座標 [X, Y]。")
    radius: Count = Field(description="離中心幾格以內，直向、橫向、斜向都算。")


class LockMap(Model):
    map: MapRef | None = Field(default=None, description="練功地圖的代號，例如 prt_fild08。")
    center: Point | None = Field(default=None, description="活動範圍的中心 [X, Y]。")
    radius: Point | None = Field(default=None, description="離中心最遠幾格 [X 方向, Y 方向]。")
    polygon: list[Point] = Field(default=[], description="用多邊形畫活動範圍，至少三個座標。")
    waypoints: list[Point] = Field(default=[], description="巡邏點，依序走。")
    avoid_zones: list[AvoidZone] = Field(
        default=[], description="不准進去的區域：離中心幾格以內（方形），路上也會避開。"
    )
    retreat_point: Point | None = Field(default=None, description="撤退時要去的座標 [X, Y]。")
    attack_mode: Literal["none", "retaliate", "active"] = Field(
        default="active",
        description="none＝不打怪，retaliate＝只反擊，active＝主動找怪。",
    )
    check_line_of_sight: bool = Field(default=True, description="true＝遠距攻擊前先確認中間沒有障礙。")
    respect_other_parties: bool = Field(
        default=True, description="〔舊寫法〕請改用 kill_steal，意思相反。true＝不搶別人正在打的怪。"
    )
    allow_target_switch: bool = Field(default=True, description="true＝有高威脅的怪貼身時可以換目標。")
    max_chase_cells: Count = Field(default=14, description="追一隻怪最多走幾格。")
    give_up_after_misses: Count = Field(
        default=8,
        description="連續幾次沒打中就放棄這隻。牠貼著你打、又沒有別的怪可打時，還是會還手。",
    )
    max_hostiles: Count = Field(
        default=3,
        description="同時被超過幾隻怪打就先保命。圍著的怪每隻打一下，加起來也很輕（最大 HP 的 3%，路上 15%）時不算。",
    )
    detour_times: Annotated[float, Field(ge=1, le=5)] = Field(
        default=2, description="〔微調〕為了繞過牆或樹，最多可以走到 max_chase_cells 的幾倍。"
    )
    close_cells: Annotated[int, Field(ge=0, le=10)] = Field(
        default=2, description="〔微調〕政策是 aggressive_first 的怪進到幾格內，就先不坐下、不撿東西。"
    )
    switch_points: Annotated[int, Field(ge=0, le=100)] = Field(
        default=15,
        description="〔微調〕新目標的分數要高多少才換過去，allow_target_switch 開著才看。越小換得越勤。",
    )
    fight_on_the_way_sec: Annotated[float, Field(ge=0, le=120)] = Field(
        default=20,
        description="〔微調〕趕路時被怪纏上，停下來打幾秒，打不倒就繼續走，走同樣久再停下來打。0＝不停下來。",
    )
    search_sec: Annotated[int, Field(ge=10, le=600)] = Field(
        default=90, description="〔微調〕找幾秒還沒有怪，就在畫面上寫出已經找了多久。"
    )


class FallbackArea(Rule):
    map: MapRef = Field(description="備用的練功地圖。")
    search_timeout_sec: Count = Field(default=90, description="主要地圖幾秒找不到怪就換到這裡。")
    min_stay_sec: Count = Field(default=120, description="到了之後至少待幾秒，才會再換到下一區。")
    center: Point | None = Field(default=None, description="活動範圍的中心 [X, Y]。沒寫就以進場的位置為中心。")
    radius: Point | None = Field(default=None, description="離中心最遠幾格 [X 方向, Y 方向]。")
    waypoints: list[Point] = Field(default=[], description="巡邏點，依序走。")
    avoid_zones: list[AvoidZone] = Field(
        default=[], description="不准進去的區域：離中心幾格以內（方形），路上也會避開。"
    )
    retreat_point: Point | None = Field(default=None, description="撤退時要去的座標 [X, Y]。")


class RecoveryItem(OwnConditions):
    """At least one gate must be written; the other conditions only narrow it down."""

    item: ItemRef = Field(description="要用的道具，例如 白色藥水。寫了好幾個條件時，要全部符合才會用。")
    ap_below: Amount | None = Field(default=None, description="AP 低於這個值才用。")
    cooldown_sec: Seconds = Field(default=0.5, description="至少隔幾秒才再用一次。")
    keep_at_least: Count = Field(default=0, description="身上至少留幾個不用。")
    or_else: bool = Field(default=False, description="true＝上一條用完了才用這一條。由 auto_use 寫成，不用自己寫。")
    mine: bool = Field(default=False, description="true＝你在 auto_use 寫的，排在撿到的食物前面。不用自己寫。")
    after_skills: Count = Field(
        default=0, description="先試 buffs 最前面幾條補血技能，放不出來才用道具。由 auto_use 寫成，不用自己寫。"
    )


def listed(value: Any) -> Any:
    """``use: 紅色藥水`` is short for ``use: [紅色藥水]``."""
    return [value] if isinstance(value, str | int) and not isinstance(value, bool) else value


Items = Annotated[list[ItemRef], BeforeValidator(listed, json_schema_input_type=ItemRef | list[ItemRef])]
Skills = Annotated[list[SkillRef], BeforeValidator(listed, json_schema_input_type=SkillRef | list[SkillRef])]
Statuses = Annotated[list[StatusRef], BeforeValidator(listed, json_schema_input_type=StatusRef | list[StatusRef])]
Roles = Annotated[list[Name], BeforeValidator(listed, json_schema_input_type=Name | list[Name])]
Move = Literal["瞬移", "坐下"]
Moves = Annotated[list[Move], BeforeValidator(listed, json_schema_input_type=Move | list[Move])]


class AutoUse(Moment):
    """One line of ``auto_use``; config.auto_use writes it out into the lists that the program goes by."""

    use: Items = Field(
        default=[],
        description="用哪個道具。可以寫好幾個，用背包裡有的第一個，例如 [肉, 蘋果]。也可以寫一整類："
        '"@食物"、"@藥草"、"@回復藥水"（只挑能補你寫的 HP 或 SP 的，補得少的先吃），或 加速藥水。',
    )
    cast: Skills = Field(default=[], description="放哪個技能。可以寫好幾個，用能放的第一個。沒學的略過。")
    do: Move | None = Field(
        default=None,
        description="做什麼。瞬移：和 hp_below 或 min_aggressives 一起寫。坐下：和 hp_below 或 sp_below 一起寫，"
        "再用 until 寫休息到多少。",
    )
    never_use: Items = Field(default=[], description="內建規則會用、但你不想用的道具。自己一行，不寫條件。")
    never_cast: Skills = Field(default=[], description="內建規則會放、但你不想放的技能。自己一行，不寫條件。")
    never_do: Moves = Field(default=[], description="不要自動做的事：瞬移、坐下。自己一行，不寫條件。")
    status: Statuses = Field(default=[], description="身上有其中一種狀態才用，例如 [中毒, 沉默]。")
    missing: Statuses = Field(
        default=[],
        description="身上沒有這個狀態才用。寫狀態名稱，或會給這個狀態的道具，例如 覺醒藥水；加速藥水＝三種都算。",
    )
    ap_below: Amount | None = Field(default=None, description="AP 低於這個值才用。只能和 use 一起寫。")
    until: Amount | None = Field(default=None, description="do: 坐下 時，休息到這麼多就起來。沒寫就照原本的。")
    friend_hp_below: Amount | None = Field(default=None, description="對隊友放：隊友的 HP 低於這個值。")
    friend_dead: bool = Field(default=False, description="true＝對倒下的隊友放，例如復活術。")
    friend_missing: Statuses = Field(default=[], description="對隊友放：隊友身上沒有這個狀態。")
    friend_roles: Roles = Field(
        default=[], description="只對這些職責的隊友放。可以寫：坦克、補師、魔法輸出、遠程輸出、近戰輸出。"
    )
    cooldown_sec: Seconds | None = Field(
        default=None, description="至少隔幾秒才再用一次。道具沒寫是 0.5 秒，補狀態的道具是 10 秒。"
    )
    keep_at_least: Count = Field(default=0, description="每一種至少留幾個不用。只能和 use 一起寫。")
    level: Annotated[int, Field(ge=1)] | None = Field(
        default=None, description="技能固定放第幾級。沒寫就用學到的最高級。"
    )
    min_hp_after: Amount | None = Field(default=None, description="放完技能後，HP 至少要剩這麼多。")
    min_sp_after: Amount | None = Field(default=None, description="放完技能後，SP 至少要剩這麼多。")
    min_ap_after: Amount | None = Field(default=None, description="放完技能後，AP 至少要剩這麼多。")
    max_cast_sec: Seconds | None = Field(default=None, description="詠唱超過幾秒就不放。")
    monsters: list[MonsterRef] = Field(
        default=[], description="正在打你的是這些怪才放，例如 [中邪的那迦]。只能和 cast 一起寫。"
    )

    @model_validator(mode="after")
    def makes_sense(self) -> AutoUse:
        if wrong := auto_use_problem(self):
            raise ValueError(wrong)
        return self


ACTIONS = ("use", "cast", "do", "never_use", "never_cast", "never_do")
_GATES = ("hp_below", "sp_below", "ap_below", "status", "missing", "friend_hp_below", "friend_dead", "friend_missing")
_SKILL_ONLY = ("level", "min_hp_after", "min_sp_after", "min_ap_after", "max_cast_sec", "monsters")
_OF_FRIENDS = ("friend_hp_below", "friend_dead", "friend_missing", "friend_roles")
_OF_ITEMS = ("ap_below", "keep_at_least")


def auto_use_problem(rule: AutoUse) -> str:
    """What is wrong with the line as a whole; "" if nothing is."""
    told = [name for name in type(rule).model_fields if name != "off" and getattr(rule, name) not in (None, [], False)]
    told = [name for name in told if name != "keep_at_least" or rule.keep_at_least]
    actions = [name for name in ACTIONS if name in told]
    if len(actions) != 1:
        what = "只能寫一種動作" if actions else "少了要做什麼"
        may = "use（用道具）、cast（放技能）、do（瞬移、坐下），或 never_use、never_cast、never_do（不要用）"
        return f"{what}：{may}選一種"
    action = actions[0]
    rest = [name for name in told if name != action]
    if action.startswith("never_"):
        return f"{action} 是不要用，不能再寫條件：{'、'.join(rest)}" if rest else ""
    if action == "do":
        return _do_problem(rule, rest)
    wrong = {"use": (*_SKILL_ONLY, *_OF_FRIENDS, "until"), "cast": (*_OF_ITEMS, "until")}[action]
    if misplaced := [name for name in rest if name in wrong]:
        return f"{'、'.join(misplaced)} 不能和 {action} 一起寫"
    due = _GATES if action == "use" else (*_GATES, "spirits_below", "cooldown_sec")
    if not any(name in due for name in rest):
        some = "hp_below、sp_below、status（有這個狀態）、missing（沒有這個狀態）"
        more = "，也可以寫 cooldown_sec（隔幾秒放一次）、spirits_below（氣球不夠）" if action == "cast" else ""
        return f"沒有寫什麼時候用，請加上 {some} 其中一種{more}"
    if rule.friend_roles and not (rule.friend_hp_below or rule.friend_dead or rule.friend_missing):
        return "只寫 friend_roles 不知道什麼時候放，請加上 friend_hp_below、friend_missing 或 friend_dead"
    return ""


def _do_problem(rule: AutoUse, rest: list[str]) -> str:
    allowed = ("hp_below", "min_aggressives") if rule.do == "瞬移" else ("hp_below", "sp_below", "until")
    if extra := [name for name in rest if name not in allowed]:
        return f"do: {rule.do} 只能配 {'、'.join(allowed)}，不能寫 {'、'.join(extra)}"
    if rule.do == "瞬移":
        if len(rest) != 1:
            return "do: 瞬移 要寫 hp_below（HP 低於多少）或 min_aggressives（幾隻怪在打你）其中一種，兩種都要就寫成兩行"
        return "min_aggressives 至少要寫 2" if (rule.min_aggressives or 2) < 2 else ""
    if (rule.hp_below is None) == (rule.sp_below is None):
        return "do: 坐下 要寫 hp_below 或 sp_below 其中一種，兩種都要就寫成兩行"
    return ""


class SitAuto(Model):
    enabled: bool = Field(default=False, description="true＝安全時自動坐下休息。")
    hp_enter: Amount | None = Field(default=None, description="HP 低於這個值就坐下。")
    hp_exit: Amount | None = Field(
        default=None, description="HP 回到這個值就站起來。買不起藥水時看 when_poor 的 sit_until。"
    )
    sp_enter: Amount | None = Field(default=None, description="SP 低於這個值就坐下。")
    sp_exit: Amount | None = Field(default=None, description="SP 回到這個值就站起來。")
    only_when_needed: bool = Field(
        default=False,
        description="true＝HP 低就喝補血道具，用完就回城買，買不起才坐下。"
        "SP 低只有靠法術打怪或自己補血的職業才坐，會普攻的繼續打。",
    )
    always: list[Literal["hp", "sp"]] = Field(
        default=[],
        description="這幾項一低就坐下，不管 only_when_needed。由 auto_use 的「do: 坐下」寫成，不用自己寫。",
    )
    instead_of_items: bool = Field(
        default=False,
        description="補血道具用完時：true＝繼續打，HP 低了就坐下休息；false＝回城補給或暫停。只適合打不死人的怪。",
    )


class TeleportAuto(Model):
    enabled: bool = Field(default=False, description="true＝危險時自動瞬移。")
    prefer_skill: bool = Field(default=True, description="true＝先用瞬間移動，不能用才用蒼蠅翅膀。")
    hp_below: Amount | None = Field(default=None, description="HP 低於這個值就瞬移。")
    min_threat_weight: Weight | None = Field(
        default=None,
        description="身邊怪物的威脅權重加起來達到這個值就瞬移。權重寫在 monsters。"
        "圍著的怪每隻打一下，加起來也很輕（最大 HP 的 3%，路上 15%）時不飛。",
    )
    single_hit_damage: Amount | None = Field(
        default=None,
        description="一下受到超過這麼多傷害就瞬移。寫 30% 是最大 HP 的三成，寫 1500 是固定的傷害。"
        "初學者死了不扣經驗，身上還有補品時不照這一條。",
    )
    on_deadly_blow: bool = Field(default=False, description="true＝估計下一擊會死就瞬移。")
    critical_below: Amount = Field(
        default=Amount(25, True),
        description="HP 剩這麼少就算快死了：身邊的怪再弱也當成危險，沒有東西能補血時就逃走。",
    )
    scratch_pct: Pct = Field(
        default=3,
        description="圍著你的怪各打一下，加起來不到最大 HP 的百分之幾，就不因為怪多而逃走（min_threat_weight 和 "
        "lock_map 的 max_hostiles）。0＝一律逃走。",
    )
    scratch_pct_on_the_way: Pct = Field(default=15, description="同上，走去練功地圖的路上用這個數字。")


class TeleportSearch(Model):
    enabled: bool = Field(default=False, description="true＝附近沒有可打的怪就瞬移到別處找，整張地圖都是練功範圍。")
    after_sec: Seconds = Field(
        default=3,
        description="幾秒找不到怪就瞬移。落地後重新計時。只有買來的翅膀可用、這裡又沒有自己寫數字時，"
        "會看這一趟賺多少再決定多走幾秒，剛開始是 longest_walk_sec 的 40%。自己寫了數字就照寫的做。",
    )
    longest_walk_sec: Annotated[float, Field(ge=0, le=120)] = Field(
        default=20,
        description="用買來的翅膀找怪時，最多走幾秒就飛。越小越花錢，找怪越快。0＝和 after_sec 一樣快。",
    )
    no_saving_above: Count = Field(
        default=500000, description="身上的錢到這麼多，找怪就不省翅膀，照 after_sec 飛。0＝永遠不省。"
    )
    trip_from: Annotated[int, Field(ge=1, le=500)] = Field(
        default=30, description="〔微調〕翅膀用完時，買得起幾個以上才專程回城買。"
    )
    keep_sp: Amount | None = Field(default=None, description="SP 低於這個值就不用技能找怪，留給逃命與攻擊。")
    use_wings: bool = Field(default=False, description="true＝不能用瞬間移動時改用蒼蠅翅膀。")
    free_wings: bool = Field(
        default=False, description="true＝use_wings 是 false 時，仍用新手課送的蒼蠅翅膀找怪，買來的不用。"
    )
    keep_wings: Count = Field(
        default=10,
        description="蒼蠅翅膀至少留幾個，用來逃命。打轉職任務的怪、身上又不到 35,000 Zeny 時，最多只留 5 個。",
    )


class LeaveMap(Model):
    deaths: Annotated[int, Field(ge=0, le=20)] = Field(
        default=1, description="用路線練功時，在同一張地圖死幾次就回前一張。0＝死了也不換。"
    )
    deaths_on_my_map: Annotated[int, Field(ge=0, le=20)] = Field(
        default=3,
        description="地圖是自己在 route 指定的時候，一小時內死幾次才先去別的地方。0＝死了也不換。"
        "route 寫成 { map: 地圖, aim: 練功 } 時不會去別的地方，死這麼多次就停下來。",
    )
    most_deaths_an_hour: Annotated[float, Field(ge=0, le=20)] = Field(
        default=2.0,
        description="照角色現在的 HP、防禦和迴避，估計一小時會死超過幾次的地圖就先不去，改去前一張。"
        "自己在 route 指定的地圖不看這個。0＝不估計，死了才換。",
    )
    potions_last_min: Annotated[int, Field(ge=0, le=60)] = Field(
        default=8,
        description="藥水不到幾分鐘就喝光，連續兩次就換簡單一點的地圖。"
        "不到它的八分之三（8 分鐘就是 3 分鐘），一次就換。0＝不看。",
    )
    money_lasts_min: Annotated[int, Field(ge=0, le=1440)] = Field(
        default=180,
        description="照現在虧錢的速度，錢撐不到幾分鐘就換地圖。0＝虧錢也留著練。",
    )
    levels_before_return: Annotated[int, Field(ge=1, le=10)] = Field(
        default=3,
        description="太難而離開的地圖，要升幾級才再去。第一次 1 級，每失敗一次多 1 級，最多到這個數。"
        "因為虧錢離開的，一次就到這個數。Base 滿級後改看 try_again_min。",
    )
    try_again_min: Annotated[int, Field(ge=1, le=1440)] = Field(
        default=240,
        description="自己指定的地圖，離開幾分鐘後可以再試，不用等升級，但是錢要夠（when_poor 的 until_zeny）。"
        "每失敗一次多等一輪。Base 滿級後不會再升級，每張地圖都只等這段時間。",
    )
    stay_min: Annotated[int, Field(ge=0, le=60)] = Field(
        default=3,
        description="〔微調〕怪已經太弱時，至少再待幾分鐘才回城換地圖，免得剛到就走。",
    )


class WhenPoor(Model):
    below_zeny: Count = Field(
        default=3000,
        description="可用的錢（扣掉 min_zeny_reserve）加上要賣的東西少於這個數，就先去好賺的地方。"
        "沒有彈藥時也看這個數，沒有藥水時看它的一半。",
    )
    until_zeny: Count = Field(
        default=30000,
        description="賺到這麼多，才回原本的地圖，或回去打轉職任務的怪。不能比 below_zeny 少。",
    )
    sit_until: Amount = Field(
        default=Amount(55, True),
        description="買不起藥水時，坐到 HP 恢復這麼多就起來，不等到 sit_auto 的 hp_exit。要比 hp_enter 高才有用。",
    )
    from_level: Annotated[int, Field(ge=1, le=275)] = Field(
        default=45,
        description="〔微調〕Base 幾級起去克魔草原賺錢，還不到就去新手區。",
    )


class Loot(Model):
    mode: Literal["none", "after_kill", "after_kill_or_safe"] = Field(
        default="after_kill",
        description="none＝不撿，after_kill＝打完才撿，after_kill_or_safe＝安全時順路撿。",
    )
    max_distance: Count = Field(default=12, description="離角色幾格內的東西才撿。弓手在遠處打死怪，寫太小會漏撿。")
    min_free_slots: Count = Field(default=3, description="背包至少留幾格空位。")


class TownService(Model):
    enabled: bool = Field(default=False, description="true＝自動回城整補（另需授權）。")
    save_map: MapRef | None = Field(default=None, description="存檔點所在的地圖代號。")
    return_weight_pct: Pct = Field(
        default=65,
        description="負重到百分之幾就回城，只寫數字。70 以上不會自然回復，必須小於 90。",
    )
    resume_weight_pct: Pct = Field(default=55, description="整補到百分之幾以下才出城，要比回城門檻低。")
    min_zeny_reserve: Count = Field(
        default=0,
        description="〔舊寫法〕請改用 spending。身上至少留多少 Zeny。兩個都有寫時，留較多的。",
    )
    max_fare: Count = Field(
        default=0,
        description="一趟路最多付多少 Zeny 給城裡的卡普拉傳送。至少少走 2 張地圖才會付，"
        "而且最多花掉身上可用的一半。0＝只走免費的路。",
    )
    storage_npc: str = Field(default="", description="倉庫 NPC 的位置，寫成「地圖 X Y」。")
    shop_npc: str = Field(default="", description="商店 NPC 的位置，寫成「地圖 X Y」。")
    more_shops: list[str] = Field(
        default=[],
        description="shop_npc 沒有賣的補給，再依序去這幾家買，每家寫成「地圖 X Y」。"
        "要先選選單才開店的，後面加第幾項，例如賣箭的 prt_in 162 135 1。寫 home 時會自動填。",
    )
    goods: dict[str, dict[int, int]] = Field(
        default={},
        description="每家商店賣什麼、賣多少，用來決定要去哪幾家。寫 home 時會自動填，不用自己寫。",
    )
    gear_shops: list[str] = Field(
        default=[],
        description="買裝備的商店，每家寫成「地圖 X Y」，items.gear 開著時才會去。寫 home 時會自動填。"
        "自己寫的店，賣什麼要寫在 goods，不然不知道能買什麼。",
    )
    far_armouries: dict[str, list[str]] = Field(
        default={},
        description="別的城鎮的武器店，寫成 城鎮地圖: [「地圖 X Y」]。家裡的店沒有適合的武器時，請免費傳送師送過去買。"
        "寫 home 時會自動填。",
    )
    repair_npc: str = Field(default="", description="修裝 NPC 的位置，寫成「地圖 X Y」。")
    auto_storage: bool = Field(default=False, description="true＝自動存倉與領倉。")
    auto_sell_whitelist: bool = Field(default=False, description="true＝自動賣掉 items 裡寫著要賣的東西。")
    auto_repair: bool = Field(default=False, description="true＝裝備損壞時自動修理。")
    hunt_min: Annotated[int, Field(ge=5, le=240)] = Field(
        default=45,
        description="打算在外面打幾分鐘才回城。藥水、箭和翅膀照每分鐘用掉多少，買夠這麼久的份，負重和錢夠才買得到。",
    )
    potions_left_times: Annotated[float, Field(ge=0, le=10)] = Field(
        default=1.5,
        description="藥水補不到最大 HP 的幾倍，而且也低於 potions_left_pct，就回城買。0＝不為藥水回城。",
    )
    potions_left_pct: Annotated[int, Field(ge=0, le=90)] = Field(
        default=25,
        description="藥水剩不到出門時的百分之幾，只寫數字。和 potions_left_times 兩項都低於才回城。0＝不為藥水回城。",
    )
    room_for_loot_pct: Annotated[int, Field(ge=0, le=50)] = Field(
        default=15,
        description="補給最多買到離回城重量還差百分之幾，只寫數字。空位留給撿到的東西。",
    )
    rent_mount: bool = Field(
        default=True,
        description="true＝騎士、十字軍、機匠和獵人系的打法需要坐騎、魔導機甲或獵鷹時，自己去租。"
        "錢要有租金的兩倍才去。",
    )
    potions_worth_min: Annotated[int, Field(ge=0, le=60)] = Field(
        default=6,
        description="〔微調〕買得起的藥水撐不到幾分鐘，就不專程回城，改坐下休息。沒有寫 route 時才看。",
    )
    wing_if_walk_sec: Annotated[float, Field(ge=0, le=600)] = Field(
        default=60,
        description="〔微調〕要走超過幾秒的路，就先用蝴蝶翅膀回城，再坐免費傳送師。",
    )
    repair_zeny: Count = Field(
        default=5000,
        description="〔微調〕修一件裝備要多少錢，用來算要先留多少。自己的伺服器收得不一樣時才改。",
    )


class Pet(Model):
    auto_feed: bool = Field(default=False, description="true＝自動餵寵物。")
    feed_hunger_below: Pct = Field(default=25, description="飢餓度低於多少就餵，只寫數字。")


class Homunculus(Model):
    auto_feed: bool = Field(default=False, description="true＝自動餵生命體。")
    feed_hunger_below: Pct = Field(default=18, description="飢餓度低於多少就餵，只寫數字。")
    sync_ignore_monsters: bool = Field(
        default=True,
        description="true＝生命體正在打 monsters 的禁打怪時，叫牠改打你的目標。要指揮夥伴才有用，見 fight_along。",
    )
    rest_hp_below: Amount | None = Field(
        default=None,
        description="生命體 HP 低於這個值就用安息收回。安息要牠的 HP 還有 80% 以上才放得出來，所以要寫比 80% 高。",
    )


class Mercenary(Model):
    sync_ignore_monsters: bool = Field(
        default=True,
        description="true＝傭兵正在打 monsters 的禁打怪時，叫牠改打你的目標。要指揮夥伴才有用，見 fight_along。",
    )


class Companions(Model):
    fight_along: bool | None = Field(
        default=None,
        description="true＝指揮生命體和傭兵跟你打同一隻，false＝不指揮。"
        "沒寫＝寵物或生命體的自動餵食、rest_hp_below 有開時才指揮。",
    )
    pet: Pet = Field(default=Pet(), description="寵物。")
    homunculus: Homunculus = Field(default=Homunculus(), description="生命體。")
    mercenary: Mercenary = Field(default=Mercenary(), description="傭兵。")

    @property
    def commands(self) -> bool:
        """Whether they are told whom to hit. By itself only where something else asks for that permission anyway."""
        if self.fight_along is not None:
            return self.fight_along
        return self.pet.auto_feed or self.homunculus.auto_feed or self.homunculus.rest_hp_below is not None


class PartyFollow(Model):
    enabled: bool = Field(default=False, description="true＝跟著隊長走。")
    leader_name: str = Field(default="", description="隊長的角色名稱。")
    distance_range: Point = Field(default=[3, 6], description="和隊長保持的距離，寫 [最近, 最遠] 格。")
    lost_leader_wait_sec: Count = Field(default=15, description="隊長不見時等幾秒，再不見就暫停；隊長回來會自動繼續。")
    assist_leader: bool = Field(default=True, description="true＝打隊長正在打的怪。")
    protect_members: list[str] = Field(default=[], description="優先保護的隊友角色名稱。")
    boss_cells: Annotated[int, Field(ge=0, le=14)] = Field(
        default=6, description="〔微調〕跟著隊長時，自己不打的王要離幾格以上。0＝不特別離遠。"
    )


# The packets have room for this many bytes of a party's name, and a party for this many members (rAthena MAX_PARTY).
PARTY_NAME_BYTES, PARTY_MEMBERS = 23, 12


class Party(Model):
    """The same words for each of the characters: who one is shows in the name of the character."""

    name: str = Field(
        description="隊伍名稱，最多 7 個中文字。整個伺服器不能重複。隊員只接受這個隊伍的邀請，其他的都拒絕。"
    )
    leader: str = Field(description="隊長的角色名稱，要和遊戲裡一模一樣。由隊長建立隊伍、邀請隊員、選地圖和帶路。")
    members: list[str] = Field(
        description="其他隊員的角色名稱，例如 [小華, 小美]。最多 11 個，更多就分成兩隊，各寫各的 party。"
    )
    start: Literal["first_job"] | Annotated[int, Field(ge=1)] = Field(
        default="first_job",
        description="什麼時候開始組隊。first_job＝一轉之後，也可以寫 Base 等級，例如 20。在那之前各練各的。",
    )
    place: Point | None = Field(
        default=None,
        description="在補給的城裡集合的座標 [X, Y]。沒寫的話，普隆德拉在南門內的大街，其他城在倉庫 NPC 旁邊。",
    )
    wait_min: Annotated[int, Field(ge=1, le=60)] = Field(
        default=5, description="集合時最多等幾分鐘。時間到了就先出發，沒到的人自己跟上。"
    )
    share_items: bool = Field(
        default=True,
        description="true＝撿到的東西輪流分給同一張地圖上的隊員，補師和法師也有收入買藥。false＝誰撿到就是誰的。",
    )
    home_together: bool = Field(
        default=True,
        description="true＝有隊員回城，隊長就帶大家一起回去補給。false＝那個人自己補給完再跟上，其他人繼續練。",
    )
    wait_for_member_sec: Annotated[int, Field(ge=0, le=600)] = Field(
        default=45, description="在野外，隊長最多等一個隊員幾秒，不管是落後、坐著、受傷還是倒下。還在路上的等兩倍。"
    )
    hurt_pct: Annotated[int, Field(ge=0, le=100)] = Field(
        default=35, description="隊員 HP 低於百分之幾，隊長就停下來等他，只寫數字。0＝不等。"
    )
    behind_cells: Annotated[int, Field(ge=5, le=40)] = Field(
        default=15, description="〔微調〕隊員落後超過幾格，隊長就等他。多 5 格以內算在旁邊。"
    )
    alone_min: Annotated[int, Field(ge=1, le=240)] = Field(
        default=10, description="沒有人來集合時，自己先練幾分鐘再等。隊員等不到隊長出城，也是再等這麼久就自己練。"
    )
    wait_for_healer_sec: Annotated[int, Field(ge=0, le=120)] = Field(
        default=25, description="倒下時附近有補師，躺著等幾秒讓他用復活術，沒等到才回存檔點。"
    )
    no_kill_sec: Annotated[int, Field(ge=10, le=600)] = Field(
        default=75,
        description="〔微調〕整隊打了幾秒，沒有得到經驗，也沒有打倒怪，隊長就帶大家換簡單一點的地圖。",
    )

    @field_validator("name", "leader")
    @classmethod
    def _has_a_name(cls, value: str) -> str:
        if not value.strip():
            raise ValueError("不能是空白")
        return value

    @field_validator("start", mode="wrap")
    @classmethod
    def _is_a_beginning(cls, value: object, check: ValidatorFunctionWrapHandler) -> object:
        try:
            return check(value)
        except ValidationError:
            raise ValueError("寫 first_job（一轉之後），或 Base 等級，例如 20") from None

    @field_validator("name")
    @classmethod
    def _fits(cls, value: str) -> str:
        if len(value.encode()) > PARTY_NAME_BYTES:
            raise ValueError("隊伍名稱太長，最多 7 個中文字，或 23 個英文字母")
        return value

    @field_validator("members")
    @classmethod
    def _are_others(cls, value: list[str]) -> list[str]:
        if not value or not all(name.strip() for name in value):
            raise ValueError("至少要寫一個隊員的角色名稱")
        if len(value) >= PARTY_MEMBERS:
            raise ValueError(
                f"一隊最多 {PARTY_MEMBERS} 個人，隊長以外最多寫 {PARTY_MEMBERS - 1} 個，不會自己分組。人更多就分兩隊："
                "兩邊各寫自己的 name、leader 和 members，各要一個能帶頭的隊長和一個補師"
            )
        return value


class StatTarget(Rule):
    stat: Literal["str", "agi", "vit", "int", "dex", "luk", "pow", "sta", "wis", "spl", "con", "crt"] = Field(
        description="要點的素質，例如 dex。",
    )
    until: Annotated[int, Field(ge=1)] = Field(description="點到多少為止。")


class SkillGoal(Rule):
    skill: SkillRef = Field(description="要學的技能。")
    level: Annotated[int, Field(ge=1)] = Field(description="學到第幾級。")


class GrowthPlan(Model):
    enabled: bool = Field(default=False, description="true＝照下面的順序自動配點（另需授權）。不會自動洗點。")
    stat_targets: list[StatTarget] = Field(default=[], description="素質的配點順序。")
    skill_targets: list[SkillGoal] = Field(default=[], description="技能的學習順序。")


class ServerFeatures(Model):
    auto_loot: Literal["unknown", "off", "partial", "full"] = Field(
        default="unknown",
        description="伺服器的自動撿取。unknown＝不確定，確認是 full 才會略過地上的東西。",
    )
    tw_warper: bool = Field(default=False, description="true＝確認南門有免費傳送師。")
    drop_rate: Annotated[float, Field(gt=0, le=10000)] = Field(
        default=1,
        description="伺服器的掉寶倍率，1 是原廠。只用來估打一件裝備要多久，估太久就不去；寫錯不會影響撿東西。",
    )
    novice_academy: bool = Field(
        default=False,
        description="true＝依斯魯得的克里圖拉學院有開。一轉前的初學者先去註冊，領 300 瓶藥水和一套裝備，只領一次。",
    )


class Safety(Model):
    keep_going: bool = Field(
        default=False,
        description="true＝遇到狀況不會停在那裡：斷線重連後、被傳到別張地圖、NPC 沒反應、你碰過滑鼠鍵盤之後，"
        "都會自己接著做。只有你按暫停或停止、緊急停止、達到停機目標，才會真的停下來。"
        "false＝這些時候都先暫停，等你處理。",
    )
    resume_after_sec: Annotated[int, Field(ge=5, le=3600)] = Field(
        default=30,
        description="keep_going 開著時，你碰過鍵盤或滑鼠後，幾秒沒再動就自動繼續。5～3600 秒。",
    )
    login_again: bool = Field(
        default=True,
        description="true＝斷線、伺服器重開或遊戲當掉後，自己重新登入，再接著做。連不上就每次多等一會兒再試，"
        "最久隔 5 分鐘，不會放棄。密碼或 PIN 錯、帳號被封鎖、帳號在別的地方登入就不再登入；被 GM 踢下線就不再繼續，"
        "原因會寫在畫面上。false＝斷線後停在那裡等你。只管從 ro-agent 啟動的遊戲。",
    )
    retry_times: Count = Field(
        default=0,
        description="只在 keep_going 關著時有用；開著時會一直試，不會暫停。卡住、到不了、NPC 沒開商店、"
        "補給買不齊這類問題，自動再試幾次才暫停，每次等久一點，打倒怪物後重新計算。0＝一遇到就暫停。",
    )
    on_death: Literal["pause", "respawn", "wait"] = Field(
        default="pause",
        description="死亡時：pause＝暫停，respawn＝回存檔點，先回血、整備再出發，"
        "wait＝等隊友復活後繼續，wait_for_raise_sec 秒沒人來，或 5 分鐘內倒下 5 次就暫停。",
    )
    wait_for_raise_sec: Annotated[int, Field(ge=0, le=600)] = Field(
        default=120,
        description="on_death 是 wait 時，躺著等隊友復活幾秒。沒人來就暫停，keep_going 開著就回存檔點。",
    )
    max_deaths_in_30_min: Annotated[int, Field(ge=0, le=50)] = Field(
        default=3,
        description="keep_going 關著時，30 分鐘內死幾次就暫停。大於 0 時，5 分鐘內連死兩次也會暫停。0＝兩樣都不看。",
    )
    heal_wait_min: Annotated[int, Field(ge=0, le=30)] = Field(
        default=5,
        description="復活後沒有藥水、也不能坐下時，在城裡等幾分鐘讓 HP 自己回來。0＝不等。用路線練功時一律不等，"
        "先去輕鬆的地圖。",
    )
    on_storage_full: Literal["go_on", "pause"] = Field(
        default="go_on",
        description="倉庫沒有空格、有東西存不進去時：go_on＝帶著那些東西繼續練，pause＝開著倉庫暫停，等你清出空位。",
    )
    longest_retry_sec: Annotated[int, Field(ge=5, le=1800)] = Field(
        default=300, description="〔微調〕同一個問題一直解決不了時，最久隔幾秒再試一次。"
    )

    @property
    def gets_up(self) -> bool:
        """Back to the save point by itself: at once, or once no friend has come."""
        return self.on_death == "respawn" or (self.on_death == "wait" and self.keep_going)


class RouteMap(Model):
    """One of several maps to train on, lowest first."""

    map: Name = Field(description="地圖代號或名稱，例如 pay_fild02。")
    levels: Annotated[list[Count], Field(min_length=2, max_length=2)] | None = Field(
        default=None,
        description="Base 等級 [從幾級, 到幾級]，例如 [12, 28]。會待到下一張地圖開始的等級，最後一張不會結束。"
        "沒寫＝用這張地圖建議的等級。",
    )


class OneMap(Model):
    """A map to stay on whatever happens, and what for (config.one_map)."""

    map: Name = Field(description="地圖代號或名稱，例如 pay_dun00。遊戲裡打 /where 看得到代號。")
    aim: Literal["練功", "打寶"] = Field(
        default="練功", description="練功＝打經驗多的怪，打寶＝打掉的東西值錢的怪，撿到的能賣就賣。"
    )


def _name_or_maps(value: Any) -> str:
    if isinstance(value, dict | OneMap):
        return "one"
    return "maps" if isinstance(value, list) else "name"


def _name_or_row(value: Any) -> str:
    return "row" if isinstance(value, dict | RouteMap) else "name"


# Told apart beforehand, so that a mistake is told once and where it is.
RouteName = Annotated[
    Annotated[str, Tag("name")]
    | Annotated[
        list[Annotated[Annotated[Name, Tag("name")] | Annotated[RouteMap, Tag("row")], Discriminator(_name_or_row)]],
        Tag("maps"),
    ]
    | Annotated[OneMap, Tag("one")],
    Discriminator(_name_or_maps),
]


class QuestGoal(Rule):
    quest: int | str = Field(description="任務名稱或編號。")
    auto_turn_in: bool = Field(default=False, description="true＝完成後自動回報。獎勵要選時仍會暫停。")
    npc: str = Field(default="", description="回報任務的 NPC 位置，寫成「地圖 X Y」。沒寫就停下來等玩家回報。")
    options: list[str] = Field(
        default=[],
        description="回報時依序要選的選項，要和畫面上的文字完全相同。遇到沒寫的選單就暫停。",
    )


class JobChange(Rule):
    to: str = Field(
        min_length=1,
        description=(
            "要轉成的職業，寫遊戲裡顯示的名稱或英文名稱，一轉到四轉都可以，例如 騎士、盧恩騎士、Dragon Knight。"
            "轉生也算一步，寫 轉生。"
            "前面少寫的會自動補上：只寫 盧恩騎士，就會依序轉劍士、騎士、轉生、騎士領主、盧恩騎士。"
            "一轉到公會說話就轉，其他的會自己跑官方任務；還沒有自動任務的職業，開始時會提醒，練到那裡就繼續練功。"
            "NPC 說一次話就轉好的職業，可以自己寫 npc 和 options。"
        ),
    )
    at_job_level: int = Field(
        default=0,
        ge=0,
        le=99,
        description="Job 等級到了才去轉。0＝自動：一轉 10，二轉、轉生和進階二轉 50，三轉和四轉 70。"
        "練滿再轉，技能點才不會少。比公會要求的低，或比前一個職業的最高等級高，開始前就會說寫錯。",
    )
    at_base_level: int = Field(
        default=0, ge=0, le=275, description="Base 等級到了才去轉。0＝自動：轉生和三轉 99，四轉 200。"
    )
    from_job: str = Field(
        default="",
        description="現在是這個職業才轉。通常不用寫，會照轉職順序自己判斷。寫了就不會自動補前面的職業。",
    )
    npc: str = Field(default="", description="轉職 NPC 的位置，寫成「地圖 X Y」。內建的一轉沒寫就用內建的。")
    options: list[str] = Field(
        default=[],
        description="和 NPC 說話時依序要選的選項，要和畫面上的文字完全相同。遇到沒寫的選單就暫停。",
    )
    then: str = Field(
        default="", description="轉職後改用的方案名稱。沒寫就繼續用這一個。正式操作中換過去不會再問一次。"
    )


def _whole_way(value: Any) -> Any:
    """``job_change: 盧恩騎士`` is short for ``[{ to: 盧恩騎士 }]``; config.job_path writes out the jobs before it."""
    if isinstance(value, str):
        value = [value] if value.strip() else []
    return [{"to": row} if isinstance(row, str) else row for row in value] if isinstance(value, list) else value


JobChanges = Annotated[
    list[JobChange], BeforeValidator(_whole_way, json_schema_input_type=str | list[Name | JobChange])
]


def _kept(value: Any) -> Any:
    if isinstance(value, bool) or (isinstance(value, list) and all(kind in _DEFAULT_KINDS for kind in value)):
        return value
    raise ValueError(f"只能寫 true、false，或想留下的內建規則：[{'、'.join(_DEFAULT_KINDS)}] 裡的幾個，中間用逗號分開")


_DEFAULT_KINDS = ("道具", "技能", "坐下", "瞬移")
_Kinds = bool | list[Literal["道具", "技能", "坐下", "瞬移"]]
Kept = Annotated[_Kinds, BeforeValidator(_kept, json_schema_input_type=_Kinds)]


def _switch_or_table(schema: dict[str, Any]) -> None:
    table = dict(schema)
    schema.clear()
    schema["anyOf"] = [{"type": "boolean"}, table]


class ExpQuests(Model):
    """``exp_quests: false`` is short for ``exp_quests: {enabled: false}``. The loader writes that out file by file, so
    that a plan with the one word leaves the numbers of the player alone."""

    model_config = ConfigDict(json_schema_extra=_switch_or_table)

    enabled: bool = Field(
        default=False, description="true＝順路接。其他幾項都不改時，可以直接寫 exp_quests: true 或 false。"
    )
    from_zeny: Count = Field(
        default=30000,
        description="可用的錢加上要賣的東西有這麼多才接。這些任務只給經驗不給錢，藥水和來回的車錢要自己出。",
    )
    better_by_pct: Annotated[int, Field(ge=0, le=500)] = Field(
        default=10, description="算上來回，經驗要比自己打怪多百分之幾才接，只寫數字。0＝一樣多就接。"
    )
    max_min: Annotated[int, Field(ge=5, le=600)] = Field(
        default=90, description="還不知道自己練功多快時，超過幾分鐘打不完就放棄。"
    )
    levels_above: Annotated[int, Field(ge=0, le=100)] = Field(
        default=15, description="任務的怪比自己高幾級以內才接。剛轉職、技能還沒學的時候，只接不比自己高的。"
    )
    max_hit_pct: Annotated[int, Field(ge=1, le=100)] = Field(
        default=10,
        description="任務的怪一下打掉最大 HP 的百分之幾以內才接，只寫數字。和現在打的怪差不多痛的也接。",
    )
    potion_zeny_pct: Pct = Field(
        default=50, description="照現在喝藥水的速度，打完要花掉身上錢的百分之幾以上就放棄，只寫數字。"
    )
    try_again_hours: Annotated[float, Field(ge=0, le=168)] = Field(
        default=6, description="放棄的任務，幾小時後才再考慮。"
    )
    outgrown_levels: Annotated[int, Field(ge=1, le=250)] = Field(
        default=10, description="〔微調〕接了以後升太快，超過任務等級幾級就不打了。已經打完的還是會去領獎勵。"
    )

    @model_validator(mode="before")
    @classmethod
    def _one_word(cls, raw: Any) -> Any:
        return {"enabled": raw} if isinstance(raw, bool) else raw


class EdenQuests(Model):
    """``eden_quests: true`` is short for ``eden_quests: {enabled: true}``, as with ``exp_quests``."""

    model_config = ConfigDict(json_schema_extra=_switch_or_table)

    enabled: bool = Field(
        default=False, description="true＝自己做伊甸園的任務。其他幾項都不改時，可以直接寫 eden_quests: true 或 false。"
    )
    gear: bool = Field(default=True, description="上訓練課程，領伊甸園的制服、鞋子、披風、帽子和武器。每一階只做一次。")
    lessons: bool = Field(default=True, description="做大廳裡的教學任務，拿經驗和小獎勵。只做一次。")
    boards: Literal["worth", "all", "off"] = Field(
        default="worth",
        description="看板和每日的討伐、收集、運送。worth＝比自己打怪划算才接，門檻用 exp_quests 那幾項；"
        "all＝等級符合又打得過的都做，每個一天一次，不管划不划算；off＝不接。",
    )
    enchant: bool = Field(
        default=False,
        description="領過高階訓練的裝備以後，每天打鐵板換一次防具附魔，直到三件都附好。沒有經驗，附到什麼是隨機的。",
    )
    from_zeny: Count = Field(default=3000, description="可用的錢加上要賣的東西有這麼多才出發。藥水和車錢要自己出。")
    max_min: Annotated[int, Field(ge=10, le=600)] = Field(
        default=120, description="一個課程或教學最多連續做幾分鐘，超過就先回去練功，過 try_again_hours 再做。"
    )
    max_deaths: Annotated[int, Field(ge=1, le=20)] = Field(
        default=3, description="同一個課程倒下幾次就先放著，升 3 級以後再試。"
    )
    try_again_hours: Annotated[float, Field(ge=0, le=168)] = Field(
        default=6, description="沒做成的課程，幾小時後才再試。"
    )
    never: list[str] = Field(
        # 30 of a thing that drops at 7.5 to 22.5 %, and the course from level 100 on counts for the same (566 §3.4).
        default=["高階訓練 拉赫冰穴"],
        description="不要做的任務，寫名稱，例如 [運送蜂蜜]。有哪些看「範本」的「伊甸園任務.txt」。預設不上冰穴那一門，"
        "因為要收的冰塊很難掉，等 100 級上異界那一門就好；要上就寫 []。",
    )

    @model_validator(mode="before")
    @classmethod
    def _one_word(cls, raw: Any) -> Any:
        return {"enabled": raw} if isinstance(raw, bool) else raw


class JobQuests(Model):
    max_fails: Annotated[int, Field(ge=1, le=100)] = Field(
        default=10, description="同一個試煉連續幾次沒過，就停下來告訴你。"
    )
    rest_until_pct: Annotated[int, Field(ge=10, le=100)] = Field(
        default=95, description="進試煉前先休息到 HP 和 SP 有百分之幾，只寫數字。"
    )
    rest_min: Annotated[int, Field(ge=0, le=60)] = Field(default=5, description="進試煉前最多休息幾分鐘。0＝不休息。")
    trial_potions: Annotated[int, Field(ge=1, le=50)] = Field(
        default=10, description="進試煉前，帶的藥水至少要補得到最大 HP 的幾倍，不夠就先回城買。"
    )
    boss_potions: Annotated[int, Field(ge=1, le=100)] = Field(
        default=30, description="去打任務指定的王，藥水要買到補得到最大 HP 的幾倍。帶到它的 65% 就出發。"
    )
    boss_wings: Annotated[int, Field(ge=0, le=1000)] = Field(
        default=200, description="去找任務指定的王，要買幾個蒼蠅翅膀。王只有一隻，要一直飛才找得到。"
    )
    boss_drink_below: Annotated[int, Field(ge=0, le=95)] = Field(
        default=75,
        description="去找任務指定的王和打牠的時候，HP 低於百分之幾就喝有用的補血藥水。"
        "recovery_items 寫得比較高就照那邊的，0 是都照那邊的。",
    )
    wait_for_wing_min: Annotated[int, Field(ge=0, le=240)] = Field(
        default=30,
        description="〔微調〕買不起回程的蝴蝶翅膀時，先打怪存錢，最多存幾分鐘就出發。"
        "去轉第一次職業時只等它的六分之一。",
    )
    next_place_min: Annotated[int, Field(ge=1, le=120)] = Field(
        default=15,
        description="〔微調〕在一個地方幾分鐘都沒有收集到任務要的東西，就換下一個地方。"
        "過了三倍的時間，要打的怪一隻都沒打到，就先放下轉職任務回去練功，晚一點再試。",
    )
    learn_skills: bool = Field(
        default=True,
        description="true＝有任務才教的技能，錢和等級夠了就自己去學。目前是商人系的大聲吶喊（攻擊多一成半，"
        "珍珠要花 32,000 到 42,000 Zeny）。打算轉生、快到等級的不去，轉生後會白送。製作箭矢看 items.craft_arrows。",
    )


class ConfigFile(JobFile, EncounterFile):
    """The main file. It may also set any key of the job and encounter files it includes (265 §2, layer 5)."""

    includes: list[str] = Field(
        default=[],
        description=(
            "引入的打法檔，例如 [jobs/bow_ranged.yaml]，後面的蓋過前面的。最後一份有寫 includes 的設定檔說了算，"
            "[] 代表都不引入。"
        ),
    )
    mode: Literal["observe", "active"] = Field(
        default="observe",
        description="observe＝只預覽不操作，active＝正式操作。",
    )
    home: str = Field(
        default="",
        description="補給的城，寫地圖代號或中文名，例如 payon 或 斐揚。會自動填好存檔點、倉庫、商店和修裝 NPC，"
        "並開啟回城、存倉和賣東西。town_service 裡自己寫的優先。空白＝不用。",
    )
    character: Character = Field(default=Character(), description="要用哪個角色，以及找不到時怎麼建立。")
    goal: Goal = Field(default=Goal(), description="什麼時候停。任何一項達到就停。")
    break_schedule: list[Break] = Field(default=[], description="每天的休息時段。")
    kill_steal: bool = Field(
        default=False,
        description="要不要搶怪。true＝搶：別人正在打的怪、已經受傷的怪都打。"
        "false＝不搶：別人正在打的不打，受了傷又沒看到是誰打的也不打，除非牠先打你。同隊的人打的不算別人的。",
    )
    lock_map: LockMap = Field(default=LockMap(), description="練功地圖、巡邏路線與接戰限制。")
    fallback_areas: list[FallbackArea] = Field(default=[], description="備用練功區。")
    auto_use: list[AutoUse] = Field(
        default=[],
        description="什麼時候用什麼：喝什麼藥水、補什麼狀態、放什麼技能、瞬移、坐下，都寫在這裡，一行一條，由上往下檢查。"
        "例如 { hp_below: 55%, use: 紅色藥水 }。你寫的排在內建規則前面，同一樣東西以你寫的為準，其他的照內建。"
        "每種打法內建哪幾條，看「範本」的「自動使用清單.txt」。",
    )
    auto_use_defaults: Kept = Field(
        default=True,
        description="內建規則要不要用。true＝用；false＝只用你寫在 auto_use 的；[道具, 坐下]＝只留這幾種內建規則。"
        "攻擊技能不在這裡，寫在 attack_skills。",
    )
    recovery_items: list[RecoveryItem] = Field(
        default=[],
        description="喝水與解異常，由上往下檢查，保命的放最上面。寫了就整份換掉內建的，只改幾條請用 auto_use。",
    )
    sit_auto: SitAuto = Field(default=SitAuto(), description="坐下休息。")
    teleport_auto: TeleportAuto = Field(default=TeleportAuto(), description="緊急瞬移。")
    teleport_search: TeleportSearch = Field(default=TeleportSearch(), description="瞬移找怪。")
    leave_map: LeaveMap = Field(default=LeaveMap(), description="練不下去時，什麼時候換地圖。寫了 route 才有用。")
    loot: Loot = Field(default=Loot(), description="撿東西。要撿什麼寫在 items。")
    when_poor: WhenPoor = Field(default=WhenPoor(), description="錢不夠買補給時怎麼辦。")
    town_service: TownService = Field(default=TownService(), description="回城整補。要補什麼寫在 items。")
    companions: Companions = Field(default=Companions(), description="寵物、生命體與傭兵。")
    party_follow: PartyFollow = Field(
        default=PartyFollow(),
        description="跟著一位隊長走，例如真人朋友。每個角色都由程式操作時，改寫 party，不用寫這一段。",
    )
    party: Party | None = Field(
        default=None,
        description="自動組隊練功。每個角色的設定寫同樣的內容，例如 {name: 小隊, leader: 劍客, members: [小華, 小美]}。"
        "一轉之前各自練功，之後隊長會建立隊伍、邀請隊員，到城裡集合再一起出發，補給也一起回城。"
        "地圖、打法和職責都會自己選，沒寫 route 就是 自動。",
    )
    quest_goals: list[QuestGoal] = Field(default=[], description="要追蹤的任務。")
    job_change: JobChanges = Field(
        default=[],
        description="自動轉職。寫最後想當的職業就好，例如 盧恩龍爵，到那裡的每一次轉職（包括轉生）都會自己去做。"
        "想指定等級或轉職後的方案，就寫成清單，例如 [{ to: 騎士, at_job_level: 50 }, { to: 盧恩龍爵 }]，"
        "中間沒寫的會自動補上。空白就不轉。轉職不能復原。",
    )
    build: str = Field(
        default="",
        description="照哪個流派自動點素質和技能。自動＝目前職業最適合單人打怪的流派，也可以寫流派的名字，例如 獵鷹，"
        "各職業有哪些流派見「範本」的「職業流派.txt」。轉職後自動換成新職業的。"
        "growth_plan 裡自己寫的優先。空白＝不用。",
    )
    route: RouteName = Field(
        default="",
        description="去哪裡練。自動＝照職業、流派和等級走單人路線，升級後自己換地圖；組隊＝走組隊路線；"
        "單地圖練功＝自己挑一張現在最適合練等的地圖，等級過了才換；單地圖打寶＝自己挑一張現在最賺錢的，不轉職、不接任務；"
        "{ map: pay_dun00, aim: 打寶 }＝一直待在這張，aim 寫 練功 或 打寶，一小時內倒下太多次會停下來告訴你；"
        "路線的名字＝走那一條；一張地圖，例如 pay_fild02＝一直待在那裡打怪、回城、再去打；"
        "好幾張地圖，例如 [pay_fild02, mjolnir_08]＝由低到高，等級到了就換下一張。"
        "有哪些路線和地圖見「範本」的「練功路線.txt」。會一起選好打法、要打的怪、藥水、"
        "彈藥和補給的城，方案裡自己寫的優先。不能和 lock_map 的 map 一起寫。空白＝不用。",
    )
    exp_quests: ExpQuests = Field(
        default=ExpQuests(),
        description="順路接可以重複做的討伐任務，經驗比單純打怪多。等級符合、算上來回的路程還是划算才去接，"
        "打完自己交，隔天再接。只有一個人練的時候做；自己指定練功地圖時，只接怪就在那張地圖上的。",
    )
    eden_quests: EdenQuests = Field(
        default=EdenQuests(),
        description="伊甸園的任務：訓練課程（送裝備）、教學、看板和每日討伐。只有一個人練的時候做，沒有標誌會先加入。",
    )
    job_quests: JobQuests = Field(
        default=JobQuests(), description="打轉職任務的試煉和王。要轉什麼職業寫在 job_change。"
    )
    growth_plan: GrowthPlan = Field(default=GrowthPlan(), description="自動配點，自己寫順序。")
    server_features: ServerFeatures = Field(default=ServerFeatures(), description="這個伺服器有哪些功能。")
    safety: Safety = Field(default=Safety(), description="意外狀況的處理方式。")


# --- control/monsters.yaml, items.yaml, timeouts.yaml ------------------------------------------

Policy = Literal["ignore", "retaliate", "attack", "aggressive_first"]


class MonsterRule(Model):
    policy: Policy | None = Field(
        default=None,
        description="ignore＝永遠不打，retaliate＝被打才反擊，attack＝主動打，aggressive_first＝優先清掉。",
    )
    teleport: Literal["none", "on_sight", "on_hit"] = Field(
        default="none",
        description="none＝不瞬移，on_sight＝看到就瞬移，on_hit＝被打到就瞬移。",
    )
    threat_weight: Weight | None = Field(
        default=None,
        description="威脅權重。一般怪 1.0，弱的寫小一點，強的寫大一點。",
    )
    min_base_level: Count | None = Field(default=None, description="角色 Base 等級到這裡才主動打。")
    min_hp: Amount | None = Field(default=None, description="角色 HP 有這麼多才主動打。")
    min_sp: Amount | None = Field(default=None, description="角色 SP 有這麼多才主動打。")
    interrupt_cast: bool = Field(default=False, description="true＝牠詠唱時優先打斷。")


class MonstersFile(Model):
    default_policy: Policy = Field(default="attack", description="沒有列出的怪怎麼處理。")
    default_threat_weight: Weight = Field(default=1.0, description="沒有列出的怪的威脅權重。")
    attack_looters: bool = Field(default=False, description="true＝優先打會撿東西的怪。")
    priority_order: list[MonsterRef] = Field(
        default=[],
        description='攻擊順序，越上面越先打。"@others" 代表其他所有的怪。',
    )
    ignore_list: list[MonsterRef] = Field(
        default=[],
        description='永遠不打的怪，可寫編號範圍 "6001..6046"。各檔案的清單會加在一起，不會互相取代。',
    )
    ignore_remove: list[MonsterRef] = Field(
        default=[],
        description="從前面檔案（範本、共用設定）的禁打名單移除的怪，例如 [紅草]。",
    )
    rules: dict[MonsterRef, MonsterRule] = Field(default={}, description="個別怪物的規則，只寫要改的欄位。")


class Pickup(Model):
    default: Literal["normal", "skip"] = Field(
        default="normal",
        description="normal＝沒列出的都撿，skip＝沒列出的都不撿。",
    )
    priority_categories: list[Literal["card", "equipment", "healing", "ammo", "material"]] = Field(
        default=[],
        description="最先撿的種類，例如 [card]。",
    )
    priority_items: list[ItemRef] = Field(
        default=[], description="最先撿的物品，不看重量和價錢，也不賣。想賣其中一種，在 each 寫 名稱: sell。"
    )
    skip_items: list[ItemRef] = Field(default=[], description="〔舊寫法〕請改在 each 寫 名稱: skip。不撿的物品。")
    zeny_per_weight: Annotated[list[Annotated[int, Field(ge=1)]], Field(min_length=2, max_length=2)] = Field(
        default=[1, 100],
        description="by_worth 開著時，每 1 重量要賣得到多少 Zeny 才撿，寫 [背包空的時候, 背包快滿的時候]。"
        "中間慢慢調高。",
    )
    take_all_below_pct: Annotated[int, Field(ge=0, le=60)] = Field(
        default=30,
        description="by_worth 開著時，負重不到百分之幾就當背包是空的，超過才越撿越挑。只寫數字，最多 60。",
    )
    leave_below_zeny: Count = Field(
        default=0,
        description="by_worth 開著時，錢多了就不撿便宜的：總共賣不到身上的錢兩萬分之一的留在地上，"
        "這個門檻最多到這裡寫的數。0＝不看身上有多少錢。",
    )
    last_slot_zeny: Count = Field(
        default=2000,
        description="〔微調〕by_worth 開著時，背包格子快用完，身上還沒有的東西要賣得到多少才撿。",
    )
    by_worth: bool = Field(
        default=False,
        description="true＝看重量和商店的收購價決定撿不撿：背包越滿越挑，又重又便宜的留在地上。"
        "卡片、稀有的東西、priority_items、補給、任務要的，和自己在 each 寫了 keep 的一律撿。要開 town_service。",
    )


class Supply(Model):
    min: Count = Field(default=0, description="身上少於幾個就回城補。")
    keep: Count = Field(default=0, description="出城時要帶幾個。")
    buy_to: Count = Field(default=0, description="倉庫不夠時買到幾個。0＝不花錢買。")
    max_price: Count = Field(default=0, description="一個最多出多少 Zeny，比這貴就不買。0＝不限制。")
    excess: Literal["store", "keep"] = Field(default="store", description="多出來的：store＝存倉，keep＝留在身上。")


def _word_or_table(schema: dict[str, Any]) -> None:
    table = dict(schema)
    schema.clear()
    schema["anyOf"] = [table["properties"]["do"]["anyOf"][0], table]


class EachItem(Model):
    """What to do with one thing: ``熊掌: sell`` is short for ``熊掌: {do: sell}``. The loader makes lists of it."""

    model_config = ConfigDict(json_schema_extra=_word_or_table)

    do: Literal["sell", "store", "keep", "skip"] | None = Field(
        default=None,
        description="多的怎麼辦：sell＝賣掉，store＝存倉，keep＝留在身上，skip＝不撿。只有這一項時可寫成 熊掌: sell。",
    )
    min: Count | None = Field(default=None, description="身上少於幾個就回城補。沒寫＝不會為了它回城。")
    keep: Count | None = Field(
        default=None, description="出城時帶幾個，先從倉庫拿，多的才賣或存。沒寫＝和 buy_to 一樣。"
    )
    buy_to: Count | None = Field(default=None, description="倉庫不夠時買到幾個。沒寫＝不花錢買。")
    max_price: Count | None = Field(
        default=None,
        description="一個最多出多少 Zeny，比這貴就不買。0＝不限制。沒寫＝home 那個城的賣價，"
        "最多貴到 items 的 max_price_pct。",
    )

    @model_validator(mode="before")
    @classmethod
    def _word(cls, raw: Any) -> Any:
        return {"do": raw} if isinstance(raw, str) else raw


class CartRefill(Model):
    bag_min: Count = Field(default=0, description="身上少於幾個就從手推車拿。")
    bag_keep: Count = Field(default=0, description="拿到身上有幾個。")


class Cart(Model):
    enabled: bool = Field(default=False, description="true＝使用手推車。")
    refill_to_bag: dict[ItemRef, CartRefill] = Field(default={}, description="從手推車補到身上的物品。")
    put_loot_when_bag_weight_above: Pct = Field(default=48, description="負重超過百分之幾，就把戰利品放進手推車。")
    potions_hp_times: Point = Field(
        default=[4, 10],
        description="〔微調〕藥水自動選時，身上的補不到最大 HP 的幾倍就從手推車拿，拿到幾倍為止。寫 [最少, 補到]。",
    )


class AutoPotions(Model):
    enabled: bool = Field(
        default=False,
        description="true＝補血藥水買哪種、買幾瓶自動算：比較每瓶的回血量、重量和價錢，再看最大 HP、負重和身上的錢。"
        "要寫 home 才知道價錢。自己在 each 或 supplies 寫了補血藥水要買幾瓶時，照寫的買，不自動選。",
    )
    weight_pct: Pct = Field(
        default=35,
        description="補血藥水最多占負重上限的百分之幾，只寫數字。實際帶多少看打怪時喝多快、撿多重，剛好和背包一起用完。"
        "還不知道喝多快的第一趟看 first_trip_pct。",
    )
    zeny_pct: Pct = Field(
        default=50,
        description="一趟最多花掉可用 Zeny 的百分之幾，只寫數字。500 Zeny 以內不受這個限制；"
        "打轉職任務那隻很耐打的怪時至少用 70%，進長時間的試煉前可以全部花掉。",
    )
    first_trip_pct: Pct = Field(
        default=20,
        description="還不知道喝多快的第一趟，補血藥水最多占負重上限的百分之幾。weight_pct 比較小時照 weight_pct。",
    )
    keep_after_death: Count = Field(default=5, description="復活後先喝藥水補滿血時，每一種至少留幾瓶給路上用。")
    eat_found: bool = Field(
        default=False,
        description="true＝怪掉的食物和飲料撿到就吃，先吃完再喝買來的藥水。補太少的、賣給商店比較划算的不吃，拿去賣。"
        "靠技能打怪的職業也吃補 SP 的。自己在 each 寫了怎麼處理的，照寫的。enabled 是 false 也照樣有用。",
    )
    never_eat: list[ItemRef] = Field(
        default=[],
        description="撿到也不吃的食物，例如 [蜂膠, 草莓]。寫在這裡的不會因此賣掉，照原本的規則存倉或賣。",
    )


class Boosts(Model):
    enabled: bool = Field(
        default=False,
        description="true＝自動買、自動喝戰鬥用的藥水。會普攻的職業喝加速藥水（集中、覺醒、菠色克），"
        "買等級和職業能喝的最好一種，"
        "打怪時沒有加速效果就喝。只靠法術的職業 60 級起買藍色糖漿補 SP。要寫 home 才知道哪裡有賣。",
    )
    zeny_pct: Pct = Field(default=5, description="一趟最多花掉可用 Zeny 的百分之幾，只寫數字。買不起就買差一級的。")
    speed: list[ItemRef] = Field(
        default=[657, 656, 645],
        description="買哪幾種加速藥水，最想喝的寫前面。職業或等級不能喝的自動略過。[]＝都不買也不喝。",
    )
    carry: Annotated[int, Field(ge=0, le=100)] = Field(
        default=2, description="加速藥水帶幾瓶出門。一瓶有效半小時，死掉就沒了，所以多帶一瓶。"
    )
    syrups: Annotated[int, Field(ge=0, le=500)] = Field(
        default=10, description="只靠法術的職業，藍色糖漿最多帶幾瓶。0＝不買。"
    )
    foe_sp_below: Amount = Field(
        default=Amount(60, True), description="打轉職任務指定的怪時，SP 低於這個值就喝藍色糖漿，不必等到快用完。"
    )
    foe_syrups: Count = Field(
        default=9, description="去打任務怪的路上，藍色糖漿至少留幾瓶給那隻怪。多的才在路上喝，SP 低於 15% 時喝。"
    )


class SkillItems(Model):
    enabled: bool = Field(
        default=False,
        description="true＝自動買技能要用掉的東西：石頭、符咒、特製合金陷阱、藍色魔力礦石、燃料。只買方案裡用到、"
        "已經學會的技能要的，"
        "而且 home 那個城有賣。用完不會特地回城，那一招先跳過。自己在 each 寫了數量的照寫的。",
    )
    zeny_pct: Pct = Field(default=15, description="一趟最多花掉可用 Zeny 的百分之幾，只寫數字。")
    casts: Annotated[int, Field(ge=1, le=2000)] = Field(default=200, description="每一種帶夠放幾次技能的份量。")
    weight_pct: Annotated[int, Field(ge=1, le=30)] = Field(
        default=4, description="〔微調〕每一種最多占負重上限的百分之幾，只寫數字。"
    )


class Identify(Model):
    enabled: bool = Field(
        default=False,
        description="true＝沒鑑定的裝備先用放大鏡鑑定，再依規則賣掉或存倉；倉庫裡沒鑑定的也會分批拿出來鑑定。"
        "放大鏡一個 40 Zeny，一個鑑定一件，自動買。有學鑑定技能時用技能，不買放大鏡。要開 town_service。",
    )
    carry: Annotated[int, Field(ge=1, le=100)] = Field(default=10, description="身上備幾個放大鏡，用掉一半才補。")
    per_trip: Annotated[int, Field(ge=1, le=300)] = Field(
        default=30, description="回城一趟最多鑑定幾件，連倉庫裡的一起算。沒鑑定完的下一趟再做。"
    )
    zeny_pct: Pct = Field(default=25, description="買放大鏡最多花掉可用 Zeny 的百分之幾，只寫數字。")


class CraftArrows(Model):
    enabled: bool = Field(
        default=False,
        description="true＝用撿到的材料做箭。弓箭手系會製作箭矢這個技能才有用：回城買箭以前先做，練功時箭快用完也做。"
        "箭比材料值錢才做，不然材料照樣賣掉；之後的練功地圖用得到的先存倉庫。"
        "還沒學會時自己去解製箭任務。在 each 寫了某樣材料怎麼處理，就照寫的。",
    )


class Craft(Model):
    npc: bool = Field(
        default=True,
        description="true＝裝備清單上要找 NPC 做的，自己收齊材料再去請 NPC 做。清單由 items.gear.goals 開關。",
    )
    forge: bool = Field(
        default=True,
        description="true＝裝備清單上寫了自己打造的武器，鐵匠系就自己收材料、買鎚子來打。會失敗，失敗時材料全沒了。",
    )
    max_zeny: Annotated[int, Field(ge=0)] = Field(
        default=1_000_000, description="做一件最多花多少 Zeny，手續費和要買的材料都算在內。更貴的不做。"
    )
    brew: bool = Field(
        default=True,
        description="true＝鍊金術師系學會配藥後，撿到的藍色、白色、黃色藥草存倉庫，回城時自己做成藥水，"
        "再看喝掉還是賣掉比較划算。說明書 100,000 Zeny，等倉庫裡的藥草做出來賺得回來才買。"
        "false＝藥草照平常處理。在 each 寫了藥草或藥水怎麼處理，就照寫的。",
    )


class GearCare(Model):
    enabled: bool = Field(
        default=False,
        description="true＝自動換裝和買裝。背包裡比身上好、現在能穿的就換上，等級還沒到的先存倉庫；補給買完還有多的錢，"
        "就在 home 那個城買一件明顯比較好的來穿。身上有插卡、附加能力的不換。"
        "equip_rules 寫了哪隻手，或這裡寫了那件裝備怎麼處理，就照寫的，不自動換。要買裝得開 town_service。",
    )
    goals: bool = Field(
        default=True,
        description="true＝照職業的裝備清單準備：每個等級想要哪一件、怎麼拿，ro-agent 先寫好了，"
        "會去別的城買、去掉它的怪那裡打、上伊甸園的課程領。清單上的那一件優先於自己比較出來的，"
        "你插了卡、附了能力或在設定裡點名的裝備還是不動。職業還沒有清單，或看不出要轉哪一個四轉時，和 false 一樣。",
    )
    goal_max_hours: Annotated[float, Field(ge=0, le=100)] = Field(
        default=4,
        description="為了清單上的一件裝備，最多打幾小時，照 server_features.drop_rate 估。估起來更久的不去打，"
        "打了這麼久還沒掉就先回去練功，升 5 級再試。0＝不專程去打。",
    )
    goal_max_hours_third: Annotated[float, Field(ge=0, le=300)] = Field(
        default=80,
        description="Base 100 以後改用這個上限，意思和 goal_max_hours 一樣。三轉以後練一級要很久，"
        "一把武器會用上幾十級，多打幾十小時還是划算；那邊的怪也照樣給經驗。0＝三轉以後不專程去打。",
    )
    zeny_pct: Pct = Field(
        default=50,
        description="買裝備最多花掉多出來的錢的百分之幾，只寫數字。0＝只換撿到的，不買。"
        "多出來的錢＝身上的錢，扣掉保留金、再補一趟補給、修理和轉職任務要用的。"
        "還在存轉職的錢時，明顯比較好的武器也會買，但價錢要賺得回來。"
        "那個部位什麼都沒穿時，不先扣下一趟補給的錢；攻擊力差很多的武器，和試煉前要換的裝備，不受這個比例限制。",
    )
    per_trip: Annotated[int, Field(ge=1, le=2)] = Field(
        default=1, description="回城一趟最多換幾件更好的裝備，1 或 2。身上空著的部位不算，錢夠就一次買齊。"
    )
    better_weapon_pct: Annotated[int, Field(ge=1, le=200)] = Field(
        default=20, description="攻擊力要高百分之幾，才花錢買新武器。只寫數字，另外至少要多 10。"
    )
    better_armour_pct: Annotated[int, Field(ge=1, le=200)] = Field(
        default=30, description="防禦力要高百分之幾，才花錢買新防具。只寫數字，另外至少要多 4。"
    )
    save_for_better_pct: Annotated[int, Field(ge=0, le=300)] = Field(
        default=50,
        description="多花百分之幾以內就有更好的，先存錢等那一件。只寫數字，0＝不等，買得起的就買。",
    )
    other_towns_from_level: Annotated[int, Field(ge=0, le=275)] = Field(
        default=40,
        description="Base 幾級起可以坐免費傳送師去別的城買武器，那裡的要好很多才去。0＝只在 home 買。",
    )
    fetch_weapon_times: Annotated[float, Field(ge=0, le=10)] = Field(
        default=2,
        description="店裡買得起的武器，攻擊力是手上的幾倍，才專程從練功地圖回城買。0＝不專程回去，補給時順便買。",
    )
    card_slot_points: Annotated[int, Field(ge=0, le=50)] = Field(
        default=3, description="〔微調〕比較裝備時，一個卡片洞算幾點攻擊或防禦。"
    )
    effect_points: Annotated[int, Field(ge=0, le=200)] = Field(
        default=20, description="〔微調〕身上那件有特殊效果時多算幾點，免得被數字高一點的換掉。"
    )


class RefineCare(Model):
    enabled: bool = Field(
        default=False,
        description="true＝自動精煉身上的武器和防具。補給、存倉、買裝備都辦完，還有多的錢時才做，"
        "材料先用背包和倉庫裡的，一、二級武器用的強化武器金屬會去買，神之金屬原石和鋁原石會拿去換。"
        "home 那個城要有精煉師：普隆德拉、斐揚、艾爾貝塔、朱諾、艾音布羅克、里希塔樂鎮。"
        "你鎖定的、在 each 寫了怎麼處理的裝備不精煉。",
    )
    weapon: Literal["safe"] | Annotated[int, Field(ge=0, le=20)] = Field(
        default="safe",
        description="武器精煉到幾。safe＝到安全值：一級武器 +7、二級 +6、三級 +5、四級 +4、五級 +3，不會失敗。"
        "寫數字就是到那裡，超過安全值的部分要看 beyond_safe。0＝武器不精煉。",
    )
    armour: Literal["safe"] | Annotated[int, Field(ge=0, le=20)] = Field(
        default="safe",
        description="防具精煉到幾，盾牌、頭飾、披肩和鞋子都算。safe＝到安全值：一般是 +4，防具等級 2 的是 +3。"
        "寫數字的意思和 weapon 相同。0＝防具不精煉。",
    )
    beyond_safe: Literal["never", "no_break", "if_it_pays"] = Field(
        default="never",
        description="要不要衝過安全值。never＝不衝。no_break＝只用不會讓裝備消失的方法：鐵匠的祝福，"
        "或失敗只降級的材料，身上要有才行。if_it_pays＝先算平均要花多少錢、多久賺得回來，划算才衝，可能會爆；"
        "武器要有備用的，或店裡買得到同一把，才會去衝。",
    )
    zeny_pct: Pct = Field(
        default=50,
        description="一趟最多花掉多出來的錢的百分之幾，只寫數字。多出來的錢的算法和 gear.zeny_pct 一樣："
        "保留金、下一趟補給、修理和轉職要用的先扣掉。",
    )
    tries_per_trip: Annotated[int, Field(ge=1, le=100)] = Field(
        default=20, description="回城一趟最多精煉幾次。一次大約 3 秒。"
    )
    pays_back_hours: Annotated[float, Field(gt=0, le=1000)] = Field(
        default=10,
        description="〔微調〕beyond_safe 是 if_it_pays 時，多打的怪和省下的藥水要在幾小時內賺回花掉的錢，才去衝。",
    )


class CardCare(Model):
    enabled: bool = Field(
        default=False,
        description="true＝自動把便宜好用的卡片插進身上裝備的空洞，背包和倉庫裡有的才插，不會去買。"
        "只插 範本/卡片清單.txt 裡的普通卡片和 prefer 寫的，其他的卡片留著。插上去就拿不下來，所以貴的卡片請自己決定。"
        "你鎖定的、在 each 寫了怎麼處理的裝備和卡片都不動。",
    )
    prefer: list[ItemRef] = Field(
        default=[], description="最想插的卡片，寫前面的先插。每張只會插在它能插的部位。例如 [海葵卡片, 蟲蛹卡片]。"
    )
    never: list[ItemRef] = Field(default=[], description="就算列在好用卡片裡也不要插的卡片。")
    points: Annotated[int, Field(ge=0, le=200)] = Field(
        default=15,
        description="〔微調〕身上裝備插了這裡會插的卡片時，換裝比較時一張算幾點攻擊或防禦。"
        "新裝備要比這樣算出來的還好才換。",
    )


class ItemsFile(Model):
    each: dict[ItemRef, EachItem] = Field(
        default={},
        description="一樣東西一行，要帶幾個、買到幾個、賣掉、存倉或不撿。例如 { 箭矢: { buy_to: 1500 }, 熊掌: sell }。"
        '"@食物"、"@精煉材料" 這種是一整類，有哪些看 範本/存賣清單.txt，只能寫 sell、store、keep 或 skip。'
        '"@equipment" 是沒穿的裝備，"@others" 是其他所有的東西，這兩個只能寫 sell、store 或 keep。'
        "單一物品的那一行優先於它的分類，分類優先於這兩個。"
        "和下面的清單都寫到同一樣時，以這裡為準。",
    )
    pickup: Pickup = Field(default=Pickup(), description="撿東西的規則。")
    max_price_pct: Annotated[int, Field(ge=100, le=1000)] = Field(
        default=120,
        description="在 each 沒寫 max_price 的東西，店裡賣到平常價錢的百分之幾以上就不買。只寫數字，120 是貴兩成。",
    )
    ammo_zeny_pct: Annotated[int, Field(ge=1, le=100)] = Field(
        default=50,
        description="彈藥最多花掉可用 Zeny 的百分之幾，剩下的才買藥水，只寫數字。存轉職的錢時只用它的五分之二。",
    )
    wings_zeny_pct: Pct = Field(
        default=25, description="蒼蠅翅膀和蝴蝶翅膀，一趟各自最多花掉可用 Zeny 的百分之幾，只寫數字。"
    )
    default_excess: Literal["store", "keep"] = Field(
        default="store",
        description='〔舊寫法〕請改在 each 寫 "@others"。沒列出的戰利品：store＝存倉，keep＝留在身上。',
    )
    equipment: Literal["sell", "store", "keep"] | None = Field(
        default=None,
        description='〔舊寫法〕請改在 each 寫 "@equipment"。沒穿的裝備：sell＝賣掉，store＝存倉，keep＝留在身上。'
        "有精煉、插卡、附加能力、綁定、租用、鎖定，或 equip_rules 用到的一律不賣，"
        "照 default_excess 處理。空白＝不賣，照 default_excess 處理。",
    )
    supplies: dict[ItemRef, Supply] = Field(default={}, description="〔舊寫法〕請改在 each 寫數量。隨身補給。")
    potions: AutoPotions = Field(default=AutoPotions(), description="自動選補血藥水。")
    boosts: Boosts = Field(default=Boosts(), description="自動買和喝加速藥水、補 SP 的藥水。")
    skill_items: SkillItems = Field(default=SkillItems(), description="自動買技能要用掉的東西。")
    identify: Identify = Field(default=Identify(), description="鑑定沒鑑定的裝備。")
    craft_arrows: CraftArrows = Field(default=CraftArrows(), description="用撿到的材料做箭。")
    gear: GearCare = Field(default=GearCare(), description="自動換裝和買裝。")
    craft: Craft = Field(default=Craft(), description="請 NPC 做或自己打造裝備清單上的東西，和自己做藥水。")
    refine: RefineCare = Field(default=RefineCare(), description="自動精煉武器和防具。")
    cards: CardCare = Field(default=CardCare(), description="自動把卡片插進裝備。")
    cart: Cart = Field(default=Cart(), description="手推車。")
    sell_whitelist: list[ItemRef] = Field(
        default=[], description="〔舊寫法〕請改在 each 寫 名稱: sell。可以賣給商店的普通物品。沒列在這裡的不賣。"
    )
    sell_others: bool = Field(
        default=False,
        description='〔舊寫法〕請改在 each 寫 "@others": sell。'
        "true＝沒列出的普通物品也賣。卡片、精煉過的、綁定的、補給和正在用的東西不賣，裝備看 equipment。",
    )
    sell_others_below_zeny: Count = Field(
        default=0,
        description="回城時身上的 Zeny 少於這個數，那一趟就把沒列出的普通材料也賣掉，不存倉。0＝不這樣做。"
        '寶石也賣，倉庫裡的寶石會領出來賣；想留就在 each 寫 "@寶石": store。礦石、精煉用的金屬照樣存倉。',
    )

    groups: dict[str, Literal["sell", "store", "keep", "skip"]] = Field(
        default={},
        description="由 each 裡「@分類」那幾行寫成，不用自己寫。",
    )
    clear_storage: bool = Field(
        default=False,
        description="true＝倉庫裡依 each 可以賣、整疊值 1,000 Zeny 以上的東西，回城時領出來賣，一趟最多 10 種。"
        "倉庫裡的裝備和卡片不動。",
    )

    more_supplies_weight_pct: Annotated[list[Pct], Field(min_length=2, max_length=2)] = Field(
        default=[8, 15],
        description="〔微調〕彈藥和蒼蠅翅膀用得快、又沒有自己寫數量時會多買，最多占負重上限的百分之幾。"
        "寫 [彈藥, 蒼蠅翅膀]。",
    )

    @property
    def sells(self) -> bool:
        return (
            self.sell_others
            or "sell" in self.groups.values()
            or self.sell_others_below_zeny > 0
            or self.equipment == "sell"
            or bool(self.sell_whitelist)
        )


class TimeoutsFile(Model):
    tick_interval_sec: Annotated[float, Field(ge=0.05, le=5)] = Field(
        default=0.10,
        description="每隔幾秒判斷一次，0.05 到 5。",
    )
    move_unstuck_sec: Seconds = Field(default=1.50, description="卡住幾秒就換一條路。")
    wait_loot_after_kill_sec: Seconds = Field(
        default=0.30, description="打倒後最多等幾秒，看有沒有掉落物。東西一出現就去撿，不會等滿。"
    )
    pickup_giveup_sec: Seconds = Field(default=3.00, description="撿幾秒撿不到就放棄。")


class PlanFile(ConfigFile):
    """A plan in one file: what config.yaml has at the top, and each other file under its own name."""

    monsters: MonstersFile = Field(default=MonstersFile(), description="各種怪物怎麼對待。")
    items: ItemsFile = Field(default=ItemsFile(), description="補給、撿取與販賣。")
    timeouts: TimeoutsFile = Field(default=TimeoutsFile(), description="動作的節奏與等待時間。")


class Settings(Model):
    """All files after merging. The first key of a dotted path (LoadedProfile.where) is one of these names."""

    config: ConfigFile = ConfigFile()
    monsters: MonstersFile = MonstersFile()
    items: ItemsFile = ItemsFile()
    timeouts: TimeoutsFile = TimeoutsFile()
