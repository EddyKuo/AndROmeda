"""What an item script does, in Chinese lines written the way twRO writes its item descriptions.

The script of an item (rathena db/re/item_db_*.yml; the bonuses are explained in rathena's doc/item_bonus.txt) is run
over and over with another refine level, grade, base level, stat or skill level. What a bonus comes to in each run says
what the line has to say: "精煉每+2，ATK+10", "精煉+7時，再+5%". A branch or a value that is not understood is left out
and told: ``complete`` is then False and the caller says that there is more.
"""

from __future__ import annotations

import re
from collections.abc import Callable, Iterable
from dataclasses import dataclass, field

TOKEN = re.compile(r'\s+|//[^\n]*|/\*.*?\*/|("(?:\\.|[^"\\])*")|(0x[0-9a-fA-F]+|\d+)|([.@$\']*[A-Za-z_][\w]*\$?)|'
                   r'(\+=|-=|\*=|/=|<<|>>|<=|>=|==|!=|&&|\|\||\+\+|--|[-+*/%<>=!&|?:;,(){}\[\]~^])', re.S)
RACES = {"RC_Formless": "無型", "RC_Undead": "不死型", "RC_Brute": "動物型", "RC_Plant": "植物型", "RC_Insect": "昆蟲型",
         "RC_Fish": "魚貝型", "RC_Demon": "惡魔型", "RC_DemiHuman": "人類型", "RC_Angel": "天使型", "RC_Dragon": "龍族",
         "RC_Player_Human": "玩家人類型", "RC_Player_Doram": "喵族", "RC_All": "全種族",
         "monsters": "全種族(玩家除外)"}
ELEMENTS = {"Ele_Neutral": "無", "Ele_Water": "水", "Ele_Earth": "地", "Ele_Fire": "火", "Ele_Wind": "風", "Ele_Poison": "毒",
            "Ele_Holy": "聖", "Ele_Dark": "暗", "Ele_Ghost": "念", "Ele_Undead": "不死", "Ele_All": "全"}
SIZES = {"Size_Small": "小型", "Size_Medium": "中型", "Size_Large": "大型", "Size_All": "全體型"}
CLASSES = {"Class_Normal": "一般", "Class_Boss": "首領型", "Class_Guardian": "守護石", "Class_All": "全階級"}
EFFECTS = {"Eff_Stone": "石化", "Eff_Freeze": "冰凍", "Eff_Stun": "昏迷", "Eff_Sleep": "睡眠", "Eff_Poison": "中毒", "Eff_Curse": "詛咒",
           "Eff_Silence": "沉默", "Eff_Confusion": "混亂", "Eff_Blind": "黑暗", "Eff_Bleeding": "出血", "Eff_Burning": "燃燒",
           "Eff_WhiteImprison": "白色監獄", "Eff_Freezing": "急凍", "Eff_Heat": "過熱", "Eff_Crystalize": "寒冰", "Eff_DPoison": "致命劇毒",
           "Eff_Fear": "恐懼", "Eff_Deepsleep": "沉睡", "Eff_Hallucination": "幻覺", "Eff_Confuse": "混亂"}
STATS = {"bStr": "STR", "bAgi": "AGI", "bVit": "VIT", "bInt": "INT", "bDex": "DEX", "bLuk": "LUK",
         "bPow": "POW", "bSta": "STA", "bWis": "WIS", "bSpl": "SPL", "bCon": "CON", "bCrt": "CRT"}
#: Plain bonuses of one number: the name of the value, what stands behind the number, and what a unit is.
VALUES: dict[str, tuple[str, str, float]] = {
    **{name: (stat, "", 1) for name, stat in STATS.items()},
    "bAllStats": ("全能力值", "", 1), "bAllTraitStats": ("全特性能力值", "", 1), "bAgiVit": ("AGI、VIT", "", 1),
    "bAgiDexStr": ("AGI、DEX、STR", "", 1),
    "bBaseAtk": ("ATK", "", 1), "bAtk": ("ATK", "", 1), "bAtk2": ("ATK", "", 1), "bAtkRate": ("ATK", "%", 1),
    "bWeaponAtkRate": ("武器ATK", "%", 1), "bMatk": ("MATK", "", 1), "bMatkRate": ("MATK", "%", 1),
    "bWeaponMatkRate": ("武器MATK", "%", 1), "bDef": ("DEF", "", 1), "bDef2": ("DEF", "", 1), "bDefRate": ("DEF", "%", 1),
    "bDef2Rate": ("DEF", "%", 1), "bMdef": ("MDEF", "", 1), "bMdef2": ("MDEF", "", 1), "bMdefRate": ("MDEF", "%", 1),
    "bMaxHP": ("MHP", "", 1), "bMaxHPrate": ("MHP", "%", 1), "bMaxSP": ("MSP", "", 1), "bMaxSPrate": ("MSP", "%", 1),
    "bMaxAP": ("MAP", "", 1), "bHit": ("HIT", "", 1), "bHitRate": ("HIT", "%", 1), "bFlee": ("FLEE", "", 1),
    "bFleeRate": ("FLEE", "%", 1), "bFlee2": ("完全迴避", "", 1), "bCritical": ("CRI", "", 1), "bCriticalLong": ("遠距離攻擊CRI", "", 1),
    "bCriticalRate": ("CRI", "%", 1), "bAspd": ("ASPD", "", 1), "bAspdRate": ("攻擊後延遲", "%", -1),
    "bPAtk": ("P.ATK", "", 1), "bSMatk": ("S.MATK", "", 1), "bPAtkRate": ("P.ATK", "%", 1), "bSMatkRate": ("S.MATK", "%", 1),
    "bRes": ("RES", "", 1), "bMRes": ("MRES", "", 1), "bHPlus": ("H.PLUS", "", 1), "bCRate": ("C.RATE", "", 1),
    "bShortAtkRate": ("近距離物理傷害", "%", 1), "bLongAtkRate": ("遠距離物理傷害", "%", 1), "bCritAtkRate": ("暴擊傷害", "%", 1),
    "bNonCritAtkRate": ("非暴擊的物理傷害", "%", 1), "bCritDefRate": ("受到的暴擊傷害", "%", -1), "bPerfectHitRate": ("必中攻擊機率", "%", 1),
    "bPerfectHitAddRate": ("必中攻擊機率", "%", 1), "bDelayrate": ("技能後延遲", "%", 1), "bVariableCastrate": ("變動詠唱", "%", 1),
    "bCastrate": ("變動詠唱", "%", 1), "bVariableCast": ("變動詠唱", "秒", 1000), "bFixedCastrate": ("固定詠唱", "%", 1),
    "bFixedCast": ("固定詠唱", "秒", 1000), "bUseSPrate": ("使用技能時SP消耗量", "%", 1), "bHealPower": ("治癒量", "%", 1),
    "bHealPower2": ("受到的治癒量", "%", 1), "bAddItemHealRate": ("恢復道具的HP恢復量", "%", 1), "bAddItemSPHealRate": ("恢復道具的SP恢復量", "%", 1),
    "bHPrecovRate": ("HP自然恢復量", "%", 1), "bSPrecovRate": ("SP自然恢復量", "%", 1), "bSpeedRate": ("移動速度", "%", 1),
    "bSpeedAddRate": ("移動速度", "%", 1), "bLongAtkDef": ("受到的遠距離物理傷害", "%", -1), "bNearAtkDef": ("受到的近距離物理傷害", "%", -1),
    "bMagicAtkDef": ("受到的魔法傷害", "%", -1), "bMiscAtkDef": ("受到的其他傷害", "%", -1), "bDoubleRate": ("連擊機率", "%", 1),
    "bDoubleAddRate": ("連擊機率", "%", 1), "bAddMaxWeight": ("負重上限", "", 10), "bSplashRange": ("攻擊的範圍", "格", 1),
    "bSplashAddRange": ("攻擊的範圍", "格", 1), "bBreakWeaponRate": ("攻擊時破壞對方武器的機率", "%", 100),
    "bBreakArmorRate": ("攻擊時破壞對方鎧甲的機率", "%", 100), "bAtkRange": ("攻擊距離", "格", 1), "bReduceDamageReturn": ("受到的反射傷害", "%", -1),
    "bShortWeaponDamageReturn": ("反射的近距離物理傷害", "%", 1), "bLongWeaponDamageReturn": ("反射的遠距離物理傷害", "%", 1),
    "bMagicDamageReturn": ("反射魔法的機率", "%", 1), "bAbsorbDmgMaxHP": ("單次受到的傷害上限(MHP)", "%", 1),
    "bUseSPRate": ("使用技能時SP消耗量", "%", 1), "bStealRate": ("偷竊成功率", "%", 1), "bAddStealRate": ("偷竊成功率", "%", 1),
}
#: "擊殺敵人時HP+5"
GAINS = {"bHPGainValue": "以近距離物理攻擊擊殺敵人時HP", "bSPGainValue": "以近距離物理攻擊擊殺敵人時SP",
         "bLongHPGainValue": "以遠距離物理攻擊擊殺敵人時HP", "bLongSPGainValue": "以遠距離物理攻擊擊殺敵人時SP",
         "bMagicHPGainValue": "以魔法擊殺敵人時HP", "bMagicSPGainValue": "以魔法擊殺敵人時SP",
         "bSPDrainValue": "物理攻擊時SP", "bHPDrainValue": "物理攻擊時HP"}
#: Without a value, or one that says of what.
FLAGS = {"bUnbreakableWeapon": "武器不會損壞", "bUnbreakableArmor": "鎧甲不會損壞", "bUnbreakableHelm": "頭具不會損壞",
         "bUnbreakableShield": "盾牌不會損壞", "bUnbreakableGarment": "披肩不會損壞", "bUnbreakableShoes": "鞋子不會損壞",
         "bUnstripableWeapon": "武器不會被卸除", "bUnstripableArmor": "鎧甲不會被卸除", "bUnstripableHelm": "頭具不會被卸除",
         "bUnstripableShield": "盾牌不會被卸除", "bUnstripable": "裝備不會被卸除",
         "bNoKnockback": "不會被擊退", "bNoCastCancel": "詠唱不會中斷", "bNoCastCancel2": "詠唱不會中斷(攻城戰也有效)",
         "bNoSizeFix": "對全體型敵人造成100%的武器傷害", "bNoGemStone": "使用技能時不會消耗魔力礦石", "bNoMadoFuel": "魔導機甲的技能不消耗燃料",
         "bNoWalkDelay": "受到攻擊時移動不會停頓", "bRestartFullRecover": "復活時HP、SP完全恢復", "bIntravision": "可以看見隱藏的敵人",
         "bPerfectHide": "隱匿時不會被發現"}
OF_RACE = "race"
OF_ELEMENT = "element"
OF_SIZE = "size"
OF_CLASS = "class"
#: Bonuses for a race, an element, a size or a class: {0} is what they are for; the unit and the sign as in VALUES.
KINDS: dict[str, tuple[str, str, str, float]] = {
    "bAddRace": (OF_RACE, "對{0}敵人的物理傷害", "%", 1), "bMagicAddRace": (OF_RACE, "對{0}敵人的魔法傷害", "%", 1),
    "bSubRace": (OF_RACE, "受到{0}敵人的傷害", "%", -1), "bIgnoreDefRaceRate": (OF_RACE, "無視{0}敵人的物理防禦力", "%", 1),
    "bIgnoreMdefRaceRate": (OF_RACE, "無視{0}敵人的魔法防禦力", "%", 1), "bIgnoreResRaceRate": (OF_RACE, "無視{0}敵人的RES", "%", 1),
    "bIgnoreMResRaceRate": (OF_RACE, "無視{0}敵人的MRES", "%", 1), "bExpAddRace": (OF_RACE, "擊殺{0}魔物的經驗值", "%", 1),
    "bDropAddRace": (OF_RACE, "擊殺{0}魔物的掉寶率", "%", 1), "bCriticalAddRace": (OF_RACE, "對{0}敵人的CRI", "", 1),
    "bSPGainRace": (OF_RACE, "以近距離物理攻擊擊殺{0}敵人時SP", "", 1), "bHPGainRace": (OF_RACE, "以近距離物理攻擊擊殺{0}敵人時HP", "", 1),
    "bSPDrainValueRace": (OF_RACE, "物理攻擊{0}敵人時SP", "", 1), "bWeaponAddRace": (OF_RACE, "對{0}敵人的物理傷害", "%", 1),
    "bAddEle": (OF_ELEMENT, "對{0}屬性敵人的物理傷害", "%", 1), "bMagicAddEle": (OF_ELEMENT, "對{0}屬性敵人的魔法傷害", "%", 1),
    "bSubEle": (OF_ELEMENT, "對{0}屬性攻擊的抗性", "%", 1), "bMagicAtkEle": (OF_ELEMENT, "{0}屬性魔法傷害", "%", 1),
    "bSubDefEle": (OF_ELEMENT, "受到{0}屬性敵人的傷害", "%", -1), "bMagicSubDefEle": (OF_ELEMENT, "受到{0}屬性敵人的魔法傷害", "%", -1),
    "bWeaponSubSize": (OF_SIZE, "受到{0}敵人的物理傷害", "%", -1), "bMagicSubSize": (OF_SIZE, "受到{0}敵人的魔法傷害", "%", -1),
    "bAddSize": (OF_SIZE, "對{0}敵人的物理傷害", "%", 1), "bMagicAddSize": (OF_SIZE, "對{0}敵人的魔法傷害", "%", 1),
    "bSubSize": (OF_SIZE, "受到{0}敵人的傷害", "%", -1), "bAddClass": (OF_CLASS, "對{0}敵人的物理傷害", "%", 1),
    "bMagicAddClass": (OF_CLASS, "對{0}敵人的魔法傷害", "%", 1), "bSubClass": (OF_CLASS, "受到{0}敵人的傷害", "%", -1),
    "bIgnoreDefClassRate": (OF_CLASS, "無視{0}敵人的物理防禦力", "%", 1), "bIgnoreMdefClassRate": (OF_CLASS, "無視{0}敵人的魔法防禦力", "%", 1),
    "bExpAddClass": (OF_CLASS, "擊殺{0}魔物的經驗值", "%", 1), "bDropAddClass": (OF_CLASS, "擊殺{0}魔物的掉寶率", "%", 1),
}
WORDS = {OF_RACE: RACES, OF_ELEMENT: ELEMENTS, OF_SIZE: SIZES, OF_CLASS: CLASSES}
#: Bonuses for one skill.
SKILLS = {"bSkillAtk": ("{0}傷害", "%", 1), "bSkillCooldown": ("{0}冷卻時間", "秒", 1000), "bSkillUseSP": ("{0}SP消耗量", "", -1),
          "bSkillUseSPrate": ("{0}SP消耗量", "%", -1), "bSkillVariableCast": ("{0}變動詠唱", "秒", 1000), "bSkillFixedCast": ("{0}固定詠唱", "秒", 1000),
          "bVariableCastrate": ("{0}變動詠唱", "%", 1), "bCastrate": ("{0}變動詠唱", "%", 1), "bFixedCastrate": ("{0}固定詠唱", "%", 1),
          "bSkillHeal": ("{0}治癒量", "%", 1), "bSkillHeal2": ("受到{0}的治癒量", "%", 1), "bSubSkill": ("受到{0}的傷害", "%", -1),
          "bSkillDelay": ("{0}技能後延遲", "秒", 1000)}
#: So much HP or SP again and again: what, which way, unit.
EVERY = {"bHPRegenRate": ("HP", "恢復", ""), "bSPRegenRate": ("SP", "恢復", ""), "bRegenPercentHP": ("HP", "恢復", "%"),
         "bRegenPercentSP": ("SP", "恢復", "%"), "bHPLossRate": ("HP", "減少", ""), "bSPLossRate": ("SP", "減少", "")}
#: Bonuses for one item.
ITEMS = {"bAddItemHealRate": ("{0}的HP恢復量", "%", 1), "bAddItemSPHealRate": ("{0}的SP恢復量", "%", 1)}
MONSTERS = {"bAddDamageClass": ("對{0}的物理傷害", "%", 1), "bAddMagicDamageClass": ("對{0}的魔法傷害", "%", 1),
            "bAddDefMonster": ("受到{0}的物理傷害", "%", -1), "bAddMDefMonster": ("受到{0}的魔法傷害", "%", -1)}
NUMBERS = {"true": 1, "false": 0, "ENCHANTGRADE_D": 1, "ENCHANTGRADE_C": 2, "ENCHANTGRADE_B": 3, "ENCHANTGRADE_A": 4}
#: Kinds of monsters that a script names as a whole (rathena RC2_...), by where they live as twRO's map names have it.
FAMILIES = {"GOBLIN": "哥布靈族", "KOBOLD": "犬妖族", "ORC": "獸人族", "GOLEM": "魔像族", "NINJA": "忍者", "BIOLAB": "活體實驗研究所",
            "MANUK": "魔怒克", "SPLENDIDE": "史波浪壯麗", "SCARABA": "甲蟲洞穴", "CLOCKTOWER": "鐘塔", "THANATOS": "達納托斯之塔",
            "FACEWORM": "驚駭森靈巢穴", "HEARTHUNTER": "邪心獵人", "ROCKRIDGE": "洛克理奇岩嶺", "WERNER_LAB": "維爾納研究所",
            "TEMPLE_DEMON": "惡魔神殿", "ILLUSION_VAMPIRE": "幻影系列第250頁", "MALANGDO": "綿綿島", "ILLUSION_TURTLE": "幻影系列死寂良龜村",
            "RACHEL_SANCTUARY": "拉赫神殿聖域", "ILLUSION_LUANDA": "幻影系列北邊洞穴盧安達", "ILLUSION_FROZEN": "幻影系列極凍幻影",
            "ILLUSION_MOONLIGHT": "幻影系列月夜貓", "EDDA_ARUNAFELTZ": "阿盧納貝茲故事副本", "LASAGNA": "龍巢穴",
            "GLAST_HEIM_ABYSS": "克雷斯特漢姆深淵", "DESTROYED_VALKYRIE_REALM": "被破壞的巴基力領地", "ENCROACHED_GEPHENIA": "被侵蝕的葛帔尼亞",
            "EP16_DEF": "皇室宴會"}
JOBS = {"Novice": "初學者", "Swordman": "劍士", "Mage": "魔法師", "Archer": "弓箭手", "Acolyte": "服事", "Merchant": "商人", "Thief": "盜賊",
        "Knight": "騎士", "Priest": "祭司", "Wizard": "巫師", "Blacksmith": "鐵匠", "Hunter": "獵人", "Assassin": "刺客",
        "Crusader": "十字軍", "Monk": "武僧", "Sage": "賢者", "Rogue": "流氓", "Alchemist": "鍊金術師", "Bard": "詩人", "Dancer": "舞孃",
        "SuperNovice": "超級初學者", "Gunslinger": "神槍手", "Ninja": "忍者", "Taekwon": "跆拳少年", "StarGladiator": "拳聖",
        "SoulLinker": "悟靈士", "Summoner": "喵族", "KagerouOboro": "日影忍者、月影忍者", "Rebellion": "叛亂者"}


class Unknown(Exception):
    """An expression or a command that this reader does not understand."""


@dataclass(frozen=True)
class Range:
    low: int
    high: int


@dataclass
class State:
    refine: int = 0
    grade: int = 0
    level: int = 0
    job_level: int = 0
    stats: dict[str, int] = field(default_factory=dict)
    skills: dict[str, int] = field(default_factory=dict)
    job: str = ""
    #: The conditions on how far the job is: EAJL_THIRD and the like.
    advanced: bool = False
    vip: bool = False
    #: EQP_ACC_L or EQP_ACC_R, for what depends on the side it is worn on.
    place: str = ""


#: Bonuses whose last number adds up; what stands last in the others is a flag.
ADDS_UP = {"bonus3": {"bAutoSpell", "bAutoSpellWhenHit", "bAddMonsterDropItem", "bAddMonsterIdDropItem", "bAddEffOnSkill"},
           "bonus4": {"bAutoSpellOnSkill"}}
TIERS = {"EAJL_2": "二轉以上", "EAJL_UPPER": "進階二轉", "EAJL_THIRD": "三轉以上", "EAJL_FOURTH": "四轉"}


#: "bonus3 bAutoSpell,"AL_HEAL",max(1,getskilllv("AL_HEAL")),20": as well as the player can do it.
OWN_LEVEL = re.compile(r'(bAutoSpell(?:WhenHit)?,\s*"?(\w+)"?,\s*)(?:(?:max\(\s*\d+\s*,\s*)getskilllv\(\s*"?\2"?\s*\)\s*\)|getskilllv\(\s*"?\2"?\s*\))')


def tokens(text: str) -> list[str]:
    out, at = [], 0
    while at < len(text):
        match = TOKEN.match(text, at)
        if not match:
            raise Unknown(text[at:at + 20])
        at = match.end()
        if value := next((group for group in match.groups() if group is not None), None):
            out.append(value)
    return out


class Parser:
    """Script text to nested tuples: ("if", test, then, other), ("set", name, op, value), ("do", name, arguments)."""

    LEVELS = (("||",), ("&&",), ("|",), ("^",), ("&",), ("==", "!="), ("<", "<=", ">", ">="), ("<<", ">>"), ("+", "-"), ("*", "/", "%"))

    def __init__(self, text: str) -> None:
        self.tokens, self.at = tokens(text), 0

    def peek(self) -> str:
        return self.tokens[self.at] if self.at < len(self.tokens) else ""

    def take(self, wanted: str = "") -> str:
        token = self.peek()
        if not token or wanted and token != wanted:
            raise Unknown(f"{wanted} expected, not {token}")
        self.at += 1
        return token

    def program(self) -> tuple:
        out = []
        while self.peek():
            out.append(self.statement())
        return ("block", out)

    def statement(self) -> tuple:
        token = self.take()
        if token == "{":
            out = []
            while self.peek() != "}":
                out.append(self.statement())
            self.take("}")
            return ("block", out)
        if token == ";":
            return ("block", [])
        if token == "if":
            self.take("(")
            test = self.expression()
            self.take(")")
            then, other = self.statement(), ("block", [])
            if self.peek() == "else":
                self.take()
                other = self.statement()
            return ("if", test, then, other)
        if token in ("for", "while", "switch", "do", "goto", "function"):
            raise Unknown(token)
        if self.peek() in ("=", "+=", "-=", "*=", "/="):
            sign = self.take()
            value = self.expression()
            self.take(";")
            return ("set", token, sign, value)
        whole = self.peek() == "(" and self.tokens[self.closing()] == ";"
        if whole:
            self.take("(")
        end, arguments = ")" if whole else ";", []
        while self.peek() != end:
            arguments.append(self.expression())
            if self.peek() == ",":
                self.take()
        self.take(end)
        if whole:
            self.take(";")
        if token == "set" and len(arguments) == 2 and arguments[0][0] == "name":
            return ("set", arguments[0][1], "=", arguments[1])
        return ("do", token, arguments)

    def closing(self) -> int:
        depth = 0
        for at in range(self.at, len(self.tokens)):
            depth += (self.tokens[at] == "(") - (self.tokens[at] == ")")
            if not depth:
                return min(at + 1, len(self.tokens) - 1)
        raise Unknown("no )")

    def expression(self) -> tuple:
        test = self.binary(0)
        if self.peek() != "?":
            return test
        self.take()
        yes = self.expression()
        self.take(":")
        return ("?", test, yes, self.expression())

    def binary(self, level: int) -> tuple:
        if level == len(self.LEVELS):
            return self.unary()
        left = self.binary(level + 1)
        while self.peek() in self.LEVELS[level]:
            left = ("op", self.take(), left, self.binary(level + 1))
        return left

    def unary(self) -> tuple:
        token = self.take()
        if token in ("-", "!", "~"):
            return ("un", token, self.unary())
        if token == "(":
            inner = self.expression()
            self.take(")")
            return inner
        if token[0] == '"':
            return ("text", token[1:-1].replace('\\"', '"'))
        if token[0].isdigit():
            return ("number", int(token, 0))
        if not re.match(r"[.@$'A-Za-z_]", token):
            raise Unknown(token)
        if self.peek() == "(":
            self.take()
            arguments = []
            while self.peek() != ")":
                arguments.append(self.expression())
                if self.peek() == ",":
                    self.take()
            self.take(")")
            return ("call", token, arguments)
        if self.peek() == "[":
            raise Unknown("array")
        return ("name", token)


class Run:
    """One run of a script. ``found``: what it did, a number for what can be added up and 1 for what is only there."""

    def __init__(self, state: State) -> None:
        self.state, self.variables = state, {}
        #: Variables that hold what is not understood. Any other one is 0 before it is set, as on the server.
        self.lost: set[str] = set()
        self.found: dict[tuple, float] = {}
        self.complete = True

    def value(self, node: tuple):
        kind = node[0]
        if kind in ("number", "text"):
            return node[1]
        if kind == "name":
            return self.name(node[1])
        if kind == "un":
            value = self.value(node[2])
            if isinstance(value, Range) and node[1] == "-":
                return Range(-value.high, -value.low)
            if not isinstance(value, int):
                raise Unknown("not a number")
            return -value if node[1] == "-" else int(not value) if node[1] == "!" else ~value
        if kind == "?":
            return self.value(node[2] if self.true(node[1]) else node[3])
        if kind == "op":
            return self.operate(node)
        return self.call(node[1], node[2])

    def true(self, node: tuple) -> bool:
        value = self.value(node)
        if value == ("advanced",):
            return self.state.advanced
        if not isinstance(value, int):
            raise Unknown("a test of no number")
        return bool(value)

    def name(self, name: str):
        state = self.state
        if name in ("BaseLevel", "JobLevel"):
            return state.level if name == "BaseLevel" else state.job_level
        if name in ("BaseJob", "BaseClass", "Class"):
            return ("job",)
        if name[0] in ".@":
            if name in self.lost:
                raise Unknown(name)
            return self.variables.get(name, 0)
        if name in ("getrefine", "getenchantgrade"):
            return self.call(name, [])
        return NUMBERS.get(name, ("constant", name))

    def operate(self, node: tuple):
        _, sign, left, right = node
        if sign in ("&&", "||"):
            first = self.true(left)
            return int(first and self.true(right) if sign == "&&" else first or self.true(right))
        a, b = self.value(left), self.value(right)
        if isinstance(a, tuple) and isinstance(b, tuple):
            if sign == "|" and a[0] == b[0] == "constant":
                return ("constant", f"{a[1]}|{b[1]}")
            if sign == "&" and a == ("job",):
                return ("advanced",) if str(b[-1]) in TIERS else a
            if sign in ("==", "!=", "&") and str(b[-1]).startswith("EQP_"):
                return int((a == b) != (sign == "!="))
            if sign in ("==", "!=") and ("job",) in (a, b):
                other = b if a == ("job",) else a
                return int((other[1:] == (self.state.job,)) == (sign == "=="))
        if isinstance(a, Range) and isinstance(b, int) and sign in ("*", "+"):
            return Range(a.low * b, a.high * b) if sign == "*" else Range(a.low + b, a.high + b)
        if isinstance(a, str) and isinstance(b, str) and sign in ("==", "!="):
            return int((a == b) == (sign == "=="))
        if sign == "+" and (isinstance(a, str) and isinstance(b, (int, str)) or isinstance(b, str) and isinstance(a, int)):
            return f"{a}{b}"
        if not isinstance(a, int) or not isinstance(b, int):
            raise Unknown(f"{a} {sign} {b}")
        if sign in ("/", "%"):
            if not b:
                raise Unknown("by zero")
            whole = abs(a) // abs(b) * (1 if (a < 0) == (b < 0) else -1)  # as C does it
            return whole if sign == "/" else a - whole * b
        table: dict[str, Callable[[int, int], int]] = {
            "+": lambda: a + b, "-": lambda: a - b, "*": lambda: a * b, "&": lambda: a & b, "|": lambda: a | b, "^": lambda: a ^ b,
            "<<": lambda: a << b, ">>": lambda: a >> b, "==": lambda: int(a == b), "!=": lambda: int(a != b),
            "<": lambda: int(a < b), "<=": lambda: int(a <= b), ">": lambda: int(a > b), ">=": lambda: int(a >= b)}
        return table[sign]()

    def call(self, name: str, arguments: list[tuple]):
        if name == "getrefine" and not arguments:
            return self.state.refine
        if name == "getenchantgrade" and not arguments:
            return self.state.grade
        if name == "getitempos":
            return ("constant", self.state.place)
        if name == "vip_status":
            return int(self.state.vip)
        if name == "eaclass":
            return ("job",)
        values = [self.value(argument) for argument in arguments]
        if name in ("min", "max", "pow") and all(isinstance(value, int) for value in values):
            return pow(*values) if name == "pow" else (min if name == "min" else max)(values)
        if name == "rand" and all(isinstance(value, int) for value in values):
            return Range(0, values[0] - 1) if len(values) == 1 else Range(min(values), max(values))
        if name == "readparam" and values and isinstance(values[0], tuple) and values[0][-1] in STATS:
            return self.state.stats.get(values[0][-1], 0)
        if name == "getskilllv" and values:
            return self.state.skills.get(str(values[0][-1] if isinstance(values[0], tuple) else values[0]), 0)
        raise Unknown(name)

    def run(self, node: tuple) -> None:
        kind = node[0]
        if kind == "block":
            for part in node[1]:
                self.run(part)
            return
        try:
            if kind == "if":
                self.run(node[2] if self.true(node[1]) else node[3])
            elif kind == "set":
                value = self.value(node[3])
                if node[2] != "=":
                    value = self.operate(("op", node[2][0], ("name", node[1]), node[3]))
                self.variables[node[1]] = value
                self.lost.discard(node[1])
            else:
                self.do(node[1], [self.value(argument) for argument in node[2]])
        except Unknown:
            self.complete = False
            if kind == "set":
                self.lost.add(node[1])

    def do(self, name: str, values: list) -> None:
        plain = tuple(value[1] if isinstance(value, tuple) and len(value) == 2 else value for value in values)
        if plain and isinstance(plain[-1], int) and (name == "bonus2" or plain[0] in ADDS_UP.get(name, ())):
            key, amount = (name, *plain[:-1]), plain[-1]
        elif name == "bonus" and len(plain) == 2 and isinstance(plain[1], int):
            key, amount = (name, plain[0]), plain[1]
        else:
            key, amount = (name, *plain), 1
        if len(plain) > 2 and plain[0] in ("bAutoSpell", "bAutoSpellWhenHit") and plain[2] == 0:
            return  # a skill at level 0 is not cast
        if name == "bonus2" and len(plain) == 3 and plain[0] in EVERY:
            key, amount = (name, plain[0], plain[2]), plain[1]  # so much every so often: the amount is what grows
        self.found[key] = self.found.get(key, 0) + amount


def number(value: float, unit: float = 1) -> str:
    amount = abs(value) / abs(unit)
    return f"{amount:g}"


def signed(name: str, unit: str, scale: float, value: float) -> str:
    return f"{name}{'+' if (value > 0) == (scale > 0) else '-'}{number(value, scale)}{unit}"


def chance(rate: object, whole: int) -> str:
    if not isinstance(rate, int) or rate <= 0:
        return "有機率"
    return f"{number(rate, whole / 100)}%機率" if rate < whole else "必定"


@dataclass
class Words:
    """The Chinese names a line needs: by AegisName or number."""

    skill: Callable[[object], str]
    item: Callable[[object], str]
    monster: Callable[[object], str]
    box: Callable[[object], str]
    status: Callable[[object], str]
    script: Callable[[str], str]


def phrase(key: tuple, value: float, words: Words) -> str:
    """What one bonus says, "" when it says nothing to a player. Unknown when it is not known here."""
    command, *rest = key
    if command == "hateffect":
        return "帶有外觀特效"
    if command in ("specialeffect2", "specialeffect", "setfont", "sc_end", "showscript", "skilleffect", "end", "close"):
        return ""
    if command.startswith("bonus") and command != "bonus_script":
        return bonus(command, [str(part) if isinstance(part, str) else part for part in rest], value, words)
    if command == "skill":
        return f"可使用{words.skill(rest[0])} Lv.{rest[1]}"
    if command in ("autobonus", "autobonus2", "autobonus3"):
        inner = words.script(str(rest[0])).rstrip("。")
        if not inner:
            raise Unknown(command)
        when = "受到攻擊時" if command == "autobonus2" else f"使用{words.skill(rest[3])}時" if command == "autobonus3" else "攻擊時"
        if command != "autobonus3" and len(rest) > 3 and "BF_MAGIC" in str(rest[3]) and "BF_WEAPON" not in str(rest[3]):
            when = "受到魔法攻擊時" if command == "autobonus2" else "魔法攻擊時"
        return f"{when}{f'{chance(rest[1], 1000)}在' if rest[1] < 1000 else '，'}{number(rest[2], 1000)}秒內{inner}"
    if command in ("sc_start", "sc_start2", "sc_start4"):
        seconds = rest[1] if isinstance(rest[1], int) else 0
        level = f" Lv.{rest[2]}" if command == "sc_start" and isinstance(rest[2], int) and 1 < rest[2] <= 10 else ""
        return f"{f'{lasting(seconds)}內' if seconds > 0 else ''}獲得「{words.status(rest[0])}{level}」狀態"
    if command == "itemheal":
        return "、".join(f"{what}恢復{amount(part)}" for what, part in zip(("HP", "SP"), rest, strict=False) if part != 0)
    if command == "percentheal":
        return "、".join(f"{what}{'恢復' if amount_sign(part) else '減少'}{amount(part)}%" for what, part in zip(("HP", "SP"), rest, strict=False)
                         if part != 0)
    if command == "itemskill":
        return f"使用後施放{words.skill(rest[0])} Lv.{rest[1]}"
    if command in ("getitem", "getitembound"):
        return f"內含{words.item(rest[0])} {amount(rest[1])}個"
    if command in ("rentitem",):
        return f"內含{words.item(rest[0])}({number(rest[1], 86400) + '日' if rest[1] % 86400 == 0 else number(rest[1], 3600) + '小時'})"
    if command in ("getgroupitem", "getrandgroupitem"):
        return words.box(rest[0])
    if command == "laphine_synthesis":
        return "使用後開啟合成視窗"
    if command == "laphine_upgrade":
        return "使用後開啟升級視窗"
    if command == "item_reform":
        return "使用後開啟裝備改造視窗"
    if command == "item_enchant":
        return "使用後開啟附魔視窗"
    raise Unknown(command)


def at_level(level: object) -> str:
    return "(等級同已習得的等級)" if level == "own" else f" Lv.{level}"


def lasting(milliseconds: int) -> str:
    seconds = milliseconds // 1000
    if seconds >= 3600 and seconds % 1800 == 0:
        return f"{seconds / 3600:g}小時"
    return f"{seconds // 60}分鐘" if seconds >= 60 and seconds % 60 == 0 else f"{milliseconds / 1000:g}秒"


def amount(part: object) -> str:
    return f"{part.low}~{part.high}" if isinstance(part, Range) else number(part) if isinstance(part, int) else ""


def amount_sign(part: object) -> bool:
    return (part.low if isinstance(part, Range) else part) >= 0


def bonus(command: str, rest: list, value: float, words: Words) -> str:
    name = rest[0]
    if command == "bonus":
        if name in VALUES:
            title, unit, scale = VALUES[name]
            return signed(title, unit, scale, value)
        if name in GAINS:
            return signed(GAINS[name], "", 1, value)
        if name in FLAGS:
            return FLAGS[name]
        if name in ("bAtkEle", "bDefEle") and len(rest) > 1 and rest[1] in ELEMENTS:
            return f"{'武器' if name == 'bAtkEle' else '鎧甲'}賦予{ELEMENTS[rest[1]]}屬性"
        if name in ("bIgnoreDefRace", "bIgnoreMdefRace", "bIgnoreDefClass", "bIgnoreMdefClass", "bDefRatioAtkClass") and len(rest) > 1:
            who = {**RACES, **CLASSES}[rest[1]]
            if name == "bDefRatioAtkClass":
                return f"{who}敵人的物理防禦力越高，傷害越高"
            return f"無視{who}敵人的{'魔法' if 'Mdef' in name else '物理'}防禦力"
        if name == "bNoRegen":
            return f"{'HP' if value == 1 else 'SP'}不會自然恢復"
        raise Unknown(name)
    if command == "bonus2" and name in KINDS:
        kind, title, unit, scale = KINDS[name]
        if rest[1] in WORDS[kind]:
            return signed(title.format(WORDS[kind][rest[1]]), unit, scale, value)
    if command == "bonus2" and name in ITEMS:
        title, unit, scale = ITEMS[name]
        return signed(title.format(words.item(rest[1])), unit, scale, value)
    if command == "bonus2" and name in SKILLS:
        title, unit, scale = SKILLS[name]
        return signed(title.format(words.skill(rest[1])), unit, scale, value)
    if command == "bonus2" and name in MONSTERS:
        title, unit, scale = MONSTERS[name]
        return signed(title.format(words.monster(rest[1])), unit, scale, value)
    if name in ("bAddRace2", "bMagicAddRace2", "bSubRace2") and command == "bonus2":
        title = {"bAddRace2": "對{0}敵人的物理傷害", "bMagicAddRace2": "對{0}敵人的魔法傷害", "bSubRace2": "受到{0}敵人的傷害"}[name]
        return signed(title.format(FAMILIES[rest[1].upper().removeprefix("RC2_")] + "魔物").replace("魔物敵人", "魔物"), "%", -1 if name == "bSubRace2" else 1, value)
    if name in ("bSubEle", "bSubRace") and command == "bonus3":
        raise Unknown(name)  # only against some kinds of attack
    if name == "bResEff" and rest[1] in EFFECTS:
        return signed(f"{EFFECTS[rest[1]]}抗性", "%", 100, value)
    if name in ("bAddEff", "bAddEff2", "bAddEffWhenHit"):
        rate, effect = (value if command == "bonus2" else rest[2]), EFFECTS[rest[1]]
        whom = "自己" if name == "bAddEff2" else "敵人"
        return f"{'受到物理攻擊' if name == 'bAddEffWhenHit' else '攻擊'}時{chance(int(rate), 10000)}使{whom}陷入{effect}狀態"
    if name == "bAddEffOnSkill":
        return f"使用{words.skill(rest[1])}時{chance(int(value if command == 'bonus3' else rest[3]), 10000)}使敵人陷入{EFFECTS[rest[2]]}狀態"
    if name in ("bAutoSpell", "bAutoSpellWhenHit"):
        rate = value if command == "bonus3" else rest[3]
        when = "攻擊時" if name == "bAutoSpell" else "受到攻擊時"
        return f"{when}{chance(int(rate), 1000)}施放{words.skill(rest[1])}{at_level(rest[2])}"
    if name == "bAutoSpellOnSkill":
        rate = value if command == "bonus4" else rest[4]
        return f"使用{words.skill(rest[1])}時{chance(int(rate), 1000)}施放{words.skill(rest[2])}{at_level(rest[3])}"
    if name in ("bHPDrainRate", "bSPDrainRate"):
        return f"攻擊時{chance(rest[1], 1000)}將傷害的{number(value)}%吸收為{name[1:3]}"
    if name in EVERY and command == "bonus2":
        what, way, unit = EVERY[name]
        return f"每{number(rest[1], 1000)}秒{what}{way}{number(value)}{unit}"
    if name == "bAddMonsterDropItem" and command == "bonus2":
        return f"擊殺魔物時{chance(int(value), 10000)}獲得{words.item(rest[1])}"
    if name == "bAddMonsterDropItem" and command == "bonus3" and rest[2] in RACES:
        return f"擊殺{RACES[rest[2]]}魔物時{chance(int(value), 10000)}獲得{words.item(rest[1])}"
    if name == "bAddMonsterIdDropItem" and command == "bonus3":
        return f"擊殺{words.monster(rest[2])}時{chance(int(value), 10000)}獲得{words.item(rest[1])}"
    raise Unknown(name)


def shared_by(key: tuple) -> dict[str, tuple[str, str, float]] | None:
    """The table of a bonus that may be said once for several races, elements, skills or items."""
    if key[0] == "bonus2" and len(key) == 3:
        if key[1] in KINDS:
            which, title, unit, scale = KINDS[key[1]]
            return {key[1]: (title, unit, scale)} if key[2] in WORDS[which] else None
        return next((table for table in (SKILLS, ITEMS, MONSTERS) if key[1] in table), None)
    return None


def not_players(change: dict[tuple, float]) -> dict[tuple, float]:
    """A bonus for all races that is taken back for the two of players is one for all but players."""
    out = dict(change)
    for key, value in change.items():
        if len(key) == 3 and key[2] == "RC_All":
            players = [(*key[:2], race) for race in ("RC_Player_Human", "RC_Player_Doram")]
            if all(change.get(one) == -value for one in players):
                del out[key], out[players[0]], out[players[1]]
                out[(*key[:2], "monsters")] = value
    return out


def again(text: str) -> str:
    """The same bonus once more, on top of what was there: "再+5%", and for a chance "…的機率再+1%"."""
    if match := re.match(r"(.*?)([\d.]+)%機率(.*)$", text):
        return f"{match[1]}{match[3]}的機率再+{match[2]}%"
    return re.sub(r"([+-][\d.]+[^\d+-]{0,2})$", r"再\1", text)


#: No description has more lines than this for one condition; what goes beyond is only said to be there.
MOST_STEPS = 8


class Teller:
    def __init__(self, program: tuple, text: str, words: Words) -> None:
        self.program, self.text, self.words = program, text, words
        self.complete = True
        self.runs: dict[str, dict[tuple, float]] = {}

    def found(self, **state) -> dict[tuple, float]:
        which = repr(sorted((key, value) for key, value in state.items() if value))
        if which not in self.runs:
            run = Run(State(**state))
            run.run(self.program)
            self.complete &= run.complete
            self.runs[which] = run.found
        return self.runs[which]

    def say(self, change: dict[tuple, float], known: Iterable[tuple] = ()) -> str:
        """The bonuses of one condition, those of several races, elements or skills in one phrase. ``known``: those that
        were there without it."""
        out: list[str] = []
        shared: dict[tuple, list[tuple]] = {}
        known = set(known)
        change = not_players(change)
        for key, value in change.items():
            if value and shared_by(key):
                shared.setdefault((key[1], value, key in known), []).append(key)
        for key, value in change.items():
            if not value:
                continue
            try:
                if table := shared_by(key):
                    keys = shared.pop((key[1], value, key in known), None)
                    if keys is None:
                        continue
                    title, unit, scale = table[key[1]]
                    text = signed(title.format(joined(self.name(one) for one in keys)), unit, scale, value)
                else:
                    text = phrase(key, value, self.words)
                    if value < 0 and not re.search(r"[+-][\d.]+\D{0,2}$", text):
                        continue  # a stronger form has taken its place, and is told
                out.append(again(text) if key in known else text)
            except (Unknown, KeyError, IndexError, TypeError, ValueError):
                self.complete = False
        return "、".join(text for text in dict.fromkeys(out) if text)

    def name(self, key: tuple) -> str:
        _, bonus_name, of = key
        if bonus_name in KINDS:
            return WORDS[KINDS[bonus_name][0]][of]
        words = self.words
        return (words.skill if bonus_name in SKILLS else words.item if bonus_name in ITEMS else words.monster)(of)

    def steps(self, runs: list[tuple[int, dict]], each: str, at: str, known: Iterable[tuple] = ()) -> list[str]:
        """What changes from run to run: (the level, what was found). First what comes again every so many levels."""
        keys = dict.fromkeys(key for _, found in runs for key in found)
        regular: dict[tuple[int, int], dict] = {}
        single: dict[int, dict] = {}
        late: dict[tuple[int, int], dict] = {}
        before = set(known) | {key for key, value in runs[0][1].items() if value}
        last = runs[-1][0]
        for key in keys:
            series = [found.get(key, 0) for _, found in runs]
            jumps = {runs[i][0]: series[i] - series[i - 1] for i in range(1, len(runs)) if series[i] != series[i - 1]}
            if not jumps:
                continue
            step, amount, end = self.pace(jumps, last)
            if step:
                regular.setdefault((step, end), {})[key] = amount
                for level in range(step, (end or last) + 1, step):
                    jumps[level] = jumps.get(level, 0) - amount
                jumps = {level: change for level, change in jumps.items() if change}
            if len(jumps) > 6:
                # The same again and again, but only from some level on: "getrefine()-5".
                at_levels = sorted(jumps)
                step = at_levels[1] - at_levels[0]
                even = {after - before for before, after in zip(at_levels, at_levels[1:], strict=False)} == {step}
                if even and len(set(jumps.values())) == 1 and at_levels[-1] + step > last and at_levels[0] > step:
                    late.setdefault((at_levels[0] - step, step), {})[key] = jumps[at_levels[0]]
                else:
                    self.complete = False
                continue
            for level, change in jumps.items():
                single.setdefault(level, {})[key] = change
        if len(single) > MOST_STEPS:
            single, self.complete = {}, False
        lines = []
        for (step, end), change in regular.items():
            if said := self.say(change, before):
                lines.append(f"{each.format(step)}，{said}{f'(最多計算到{end})' if end else ''}。")
            before |= change.keys()
        for (start, step), change in sorted(late.items()):
            if said := self.say(change, before):
                lines.append(f"{at.format(start).removesuffix('時').removesuffix('以上')}之後，{each.format(step)}，{said}。")
            before |= change.keys()
        for level, change in sorted(single.items()):
            if said := self.say(change, before):
                lines.append(f"{at.format(level)}，{said}。")
            before |= change.keys()
        return lines

    @staticmethod
    def pace(jumps: dict[int, float], last: int) -> tuple[int, float, int]:
        """(every so many levels, how much, up to which level or 0), or zeros when nothing comes regularly."""
        for step in range(1, last // 3 + 1):
            if step not in jumps:
                continue
            levels = []
            for level in range(step, last + 1, step):
                if level not in jumps:
                    break
                levels.append(level)
            if len(levels) < 3:
                continue
            amounts = [jumps[level] for level in levels]
            usual = max(set(amounts), key=amounts.count)
            others = sum(amount != usual for amount in amounts) + sum(level % step != 0 or level > levels[-1] for level in jumps)
            if amounts.count(usual) >= 2 and others < len(levels):
                return step, usual, levels[-1] if levels[-1] + step <= last else 0
        return 0, 0, 0

    def lines(self) -> list[str]:
        base = self.found()
        out = [said + "。"] if (said := self.say(base)) else []
        text = self.text
        skills = [int(skill) if skill.isdigit() else skill for skill in dict.fromkeys(re.findall(r"getskilllv\s*\(\s*\"?(\w+)", text))]
        #: What each condition does alone, to see at the end whether they do more together.
        parts: list[tuple[dict, dict, dict]] = []
        if "getrefine" in text:
            out += self.steps([(level, self.found(refine=level)) for level in range(21)], "精煉每+{0}", "精煉+{0}時")
            parts.append(({"refine": 20}, {"refine": 9}, {"refine": 7}))
        if "getenchantgrade" in text:
            out += self.grades("getrefine" in text)
            parts.append(({"grade": 4}, {"grade": 2}, {"grade": 1}))
        for word, key, label in (("BaseLevel", "level", "BaseLv"), ("JobLevel", "job_level", "JobLv")):
            if word in text:
                out += self.steps([(level, self.found(**{key: level})) for level in range(301)], label + "每{0}", label + "{0}以上時")
                parts.append(({key: 300}, {key: 150}, {key: 99}))
        for stat in dict.fromkeys(re.findall(r"readparam\s*\(\s*(b\w+)", text)):
            if stat in STATS:
                out += self.steps([(level, self.found(stats={stat: level})) for level in range(131)],
                                  f"純粹的{STATS[stat]}每{{0}}", f"純粹的{STATS[stat]}{{0}}以上時")
                parts.append(({"stats": {stat: 130}}, {"stats": {stat: 108}}, {"stats": {stat: 90}}))
        for skill in skills:
            # "== 5" stands for the last level of the skill.
            last = min((int(level) for level in re.findall(rf'getskilllv\s*\(\s*"?{skill}"?\s*\)\s*==\s*(\d+)', text)), default=10)
            try:
                title = self.words.skill(skill)
            except KeyError:
                self.complete = False
                continue
            out += self.steps([(level, self.found(skills={str(skill): level})) for level in range(last + 1)],
                              f"{title}每習得{{0}}級", f"習得{title} Lv.{{0}}時")
        if skills and "getrefine" in text:
            out += self.skilled(skills)
        elif len(skills) > 1:
            parts += [({"skills": {str(skill): 10}}, {"skills": {str(skill): 5}}, {"skills": {str(skill): 1}}) for skill in skills]
        if "BaseLevel" in text and "getrefine" in text:
            parts = [part for part in parts if "level" not in part[0]]
            out += self.leveled()
        out += self.jobs(base)
        for at in range(3):
            self.complete &= self.adds_up(base, [part[at] for part in parts])
        return out

    def grades(self, refined: bool) -> list[str]:
        out = []
        for grade in range(1, 5):
            now, before = self.found(grade=grade), self.found(grade=grade - 1)
            label = f"[{' DCBA'[grade]}階級] "
            if said := self.say(less(now, before), before):
                out.append(f"{label}{said}。")
            if refined:
                runs = [(level, less(less(self.found(refine=level, grade=grade), self.found(refine=level, grade=grade - 1)),
                                     less(now, before))) for level in range(21)]
                out += [label + line for line in self.steps(runs, "精煉每+{0}", "精煉+{0}時", now)]
        return out

    def skilled(self, skills: list) -> list[str]:
        """What skills do only from a refine level or a grade on."""
        def gain(refine: int, grade: int, have: dict[str, int]) -> dict:
            return less(self.found(refine=refine, grade=grade, skills=have), self.found(refine=refine, grade=grade))

        every = {str(skill): 10 for skill in skills}
        grades = range(5) if "getenchantgrade" in self.text else range(1)
        told: dict = gain(0, 0, every)
        out = []
        for grade in grades:
            before = told if not grade else gain(0, grade - 1, every)
            for refine in range(21):
                now = gain(refine, grade, every)
                new = less(now, before)
                below = less(gain(refine, grade - 1, every), gain(refine - 1, grade - 1, every) if refine else {}) if grade else {}
                before = now
                if not (new := less(new, below) if refine else new) or not refine and not grade:
                    continue
                needed = {skill: level for skill in every
                          if (level := next(level for level in range(11) if gain(refine, grade, {**every, skill: level}) == now))}
                if said := self.say(new):
                    learned = "、".join(f"{self.words.skill(int(skill) if skill.isdigit() else skill)} Lv.{level}" for skill, level in needed.items())
                    out.append((f"[{' DCBA'[grade]}階級] " if grade else "") + (f"精煉+{refine}且" if refine else "") + f"習得{learned}時，{said}。")
        if len(out) > MOST_STEPS:
            self.complete = False
            return []
        return out

    def leveled(self) -> list[str]:
        """What the base level does only from a refine level on."""
        def gain(refine: int, level: int) -> dict:
            return less(less(self.found(refine=refine, level=level), self.found(refine=refine - 1, level=level)),
                        less(self.found(refine=refine), self.found(refine=refine - 1)))

        out = []
        for refine in range(1, 21):
            if not any(gain(refine, level) for level in (99, 200, 300)):
                continue
            runs = [(level, gain(refine, level)) for level in range(301)]
            out += [f"精煉+{refine}時，{line}" for line in self.steps(runs, "BaseLv每{0}", "BaseLv{0}以上時")]
        return out

    def jobs(self, base: dict) -> list[str]:
        """What it does for one job only, or for one side, or for a VIP."""
        out = []
        tiers = [tier for tier in TIERS if re.search(rf"\b{tier}\b", self.text)]
        tier = TIERS[tiers[0]] if tiers else ""
        self.complete &= len(tiers) < 2
        if tiers:
            out += self.only(f"{tier}職業裝備時", {"advanced": True}, {})
        for job in dict.fromkeys(re.findall(r"\b((?:EAJ|Job)_\w+)", self.text)):
            title = JOB_NAMES.get(re.sub(r"^(EAJ|Job)_|_", "", job).lower())
            alone = self.only(f"{title}裝備時", {"job": job}, {})
            both = self.only(f"{title}({tier})裝備時", {"job": job, "advanced": True}, {"advanced": True}) if tiers else alone
            if (alone or both) and not title:
                self.complete = False
                continue
            out += alone if [line.split("裝備時")[1] for line in alone] == [line.split("裝備時")[1] for line in both] else both
        for place, side in (("EQP_ACC_R", "右側"), ("EQP_ACC_L", "左側")):
            if re.search(rf"\b{place}\b", self.text):
                out += self.only(f"裝備在{side}飾品欄時", {"place": place}, {})
        if "vip_status" in self.text:
            out += self.only("VIP期間", {"vip": True}, {})
        return out

    def only(self, label: str, state: dict, without: dict) -> list[str]:
        """What it does in one state more than in another, also by refine level."""
        base = self.found(**without)
        change = less(self.found(**state), base)
        out = [f"{label}，{said}。"] if (said := self.say(change, base)) else []
        if "getrefine" in self.text:
            runs = [(refine, less(self.found(refine=refine, **state), self.found(refine=refine, **without))) for refine in range(21)]
            out += [f"{label}，{line}" for line in self.steps(runs, "精煉每+{0}", "精煉+{0}時", change)]
        for more in ({"grade": 4}, {"level": 300}):
            self.complete &= less(self.found(**more, **state), self.found(**more, **without)) == change
        return out

    def adds_up(self, base: dict, states: list[dict]) -> bool:
        """Whether all conditions together do what they do one by one; refine and grade are told together."""
        both = [state for state in states if "refine" in state or "grade" in state]
        states = [state for state in states if state not in both] + ([dict(pair for state in both for pair in state.items())] if both else [])
        if len(states) < 2:
            return True
        whole: dict = {}
        for state in states:
            for key, value in state.items():
                whole[key] = {**whole.get(key, {}), **value} if isinstance(value, dict) else value
        total = dict(base)
        for state in states:
            for key, value in less(self.found(**state), base).items():
                total[key] = total.get(key, 0) + value
        found = self.found(**whole)
        return all(found.get(key, 0) == total.get(key, 0) for key in {**found, **total})


def less(one: dict, other: dict) -> dict:
    return {key: value for key in {**one, **other} if (value := one.get(key, 0) - other.get(key, 0))}


JOB_NAMES = {name.lower(): chinese for name, chinese in JOBS.items()} | {
    "runeknight": "盧恩騎士", "royalguard": "皇家禁衛隊", "warlock": "咒術士", "sorcerer": "妖術師", "ranger": "遊俠", "archbishop": "大主教",
    "sura": "修羅", "mechanic": "機械工匠", "genetic": "基因學者", "guillotinecross": "十字斬首者", "shadowchaser": "魅影追蹤者",
    "minstrel": "宮廷樂師", "wanderer": "浪姬舞者", "minstrelwanderer": "宮廷樂師、浪姬舞者", "barddancer": "詩人、舞孃",
    "staremperor": "拳皇", "soulreaper": "獵靈士", "dragonknight": "盧恩龍爵", "imperialguard": "帝國聖衛軍", "archmage": "禁咒魔導士",
    "elementalmaster": "元素支配者", "windhawk": "風鷹狩獵者", "cardinal": "樞機主教", "inquisitor": "聖裁者", "meister": "機甲神匠",
    "biolo": "生命締造者", "shadowcross": "十字影武", "abysschaser": "深淵追跡者", "troubadour": "天籟頌者", "trouvere": "樂之舞靈",
    "troubadourtrouvere": "天籟頌者、樂之舞靈", "skyemperor": "天帝", "soulascetic": "契靈士", "nightwatch": "夜行使",
    "shinkiroshiranui": "疾風忍者、流浪忍者", "spirithandler": "魂靈師", "hypernovice": "終極初學者", "doram": "喵族"}


def tell(script: str, skill: Callable[[object], str], item: Callable[[object], str], monster: Callable[[object], str],
         box: Callable[[object], str], status: Callable[[object], str]) -> tuple[list[str], bool]:
    """The lines of a script, and whether they say all of it."""
    def inner(text: str) -> str:
        lines, complete = tell(text, skill, item, monster, box, status)
        if not complete:
            raise Unknown("inside")
        return "".join(lines)

    script = OWN_LEVEL.sub(r'\1"own"', script)
    try:
        program = Parser(script).program()
    except Unknown:
        return [], False
    teller = Teller(program, script, Words(skill, item, monster, box, status, inner))
    lines = teller.lines()
    return lines, teller.complete


def joined(names: Iterable[str]) -> str:
    return "、".join(dict.fromkeys(names))
