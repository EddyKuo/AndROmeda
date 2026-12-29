"""Descriptions for the items that iteminfo_new.lub has none for, made from the server's own tables (rathena db/re).

They look like twRO's: what the item does (item_script.py), then the lines "系列", "重量", "要求等級" and "裝備". They
are ours, not twRO's: build_ui_partials.py takes them only where the game files say nothing, and a row in
tables/own_item_texts.tsv goes before them. Where a script does something that is not understood, the text says that
there is more, not what.
"""

from __future__ import annotations

import re
from collections.abc import Mapping
from pathlib import Path

import item_script
from item_script import JOB_NAMES, JOBS, joined

GREY, END = "^777777", "^000000"
MORE = "另有其他效果。"
NOTHING = "目前伺服器沒有設定效果。"
WEAPONS = {"Dagger": "短劍", "1hSword": "單手劍", "2hSword": "雙手劍", "1hSpear": "單手矛", "2hSpear": "雙手矛", "1hAxe": "單手斧",
           "2hAxe": "雙手斧", "Mace": "鈍器", "Staff": "單手杖", "2hStaff": "雙手杖", "Bow": "弓", "Knuckle": "拳套", "Musical": "樂器",
           "Whip": "鞭子", "Book": "書", "Katar": "拳刃", "Revolver": "左輪手槍", "Rifle": "來福槍", "Gatling": "格林機關槍",
           "Shotgun": "散彈槍", "Grenade": "榴彈槍", "Huuma": "風魔飛鏢"}
AMMO = {"Arrow": "箭矢", "Dagger": "投擲用短劍", "Bullet": "子彈", "Shell": "彈藥", "Grenade": "榴彈", "Shuriken": "飛鏢", "Kunai": "苦無",
        "CannonBall": "砲彈", "ThrowWeapon": "投擲用道具"}
PLACES = {"Armor": "鎧甲", "Shoes": "鞋子", "Garment": "披肩", "Left_Hand": "盾牌", "Right_Accessory": "飾品(右)", "Left_Accessory": "飾品(左)",
          "Both_Accessory": "飾品"}
HEADS = {"Head_Top": "上", "Head_Mid": "中", "Head_Low": "下"}
SHADOWS = {"Shadow_Armor": "鎧甲", "Shadow_Weapon": "手套", "Shadow_Shield": "盾牌", "Shadow_Shoes": "靴子",
           "Shadow_Right_Accessory": "耳環", "Shadow_Left_Accessory": "墜子"}
COMPOUND = {"Right_Hand": "武器", "Both_Hand": "武器", "Left_Hand": "盾牌", "Armor": "鎧甲", "Shoes": "鞋子", "Garment": "披肩",
            "Head_Top": "頭具", "Head_Mid": "頭具", "Head_Low": "頭具", "Both_Accessory": "飾品", "Right_Accessory": "飾品(右)",
            "Left_Accessory": "飾品(左)", **{place: f"影子{name}" for place, name in SHADOWS.items()}}
THIRD = {"Knight": "RuneKnight", "Crusader": "RoyalGuard", "Wizard": "Warlock", "Sage": "Sorcerer", "Hunter": "Ranger",
         "BardDancer": "MinstrelWanderer", "Priest": "ArchBishop", "Monk": "Sura", "Blacksmith": "Mechanic", "Alchemist": "Genetic",
         "Assassin": "GuillotineCross", "Rogue": "ShadowChaser", "StarGladiator": "StarEmperor", "SoulLinker": "SoulReaper"}
FOURTH = {"Knight": "DragonKnight", "Crusader": "ImperialGuard", "Wizard": "ArchMage", "Sage": "ElementalMaster", "Hunter": "WindHawk",
          "BardDancer": "TroubadourTrouvere", "Priest": "Cardinal", "Monk": "Inquisitor", "Blacksmith": "Meister", "Alchemist": "Biolo",
          "Assassin": "ShadowCross", "Rogue": "AbyssChaser", "StarGladiator": "SkyEmperor", "SoulLinker": "SoulAscetic",
          "Rebellion": "NightWatch", "Gunslinger": "NightWatch", "KagerouOboro": "ShinkiroShiranui", "Ninja": "ShinkiroShiranui",
          "Summoner": "SpiritHandler", "Spirit_Handler": "SpiritHandler", "SuperNovice": "HyperNovice"}
#: No more of a box is told than this; the rest is counted.
MOST = 12

Row = dict[str, object]


def records(path: Path) -> dict[int, Row]:
    """The rows of a rathena item_db YAML file by ID, without a YAML reader: fields, lists of flags and block texts."""
    rows: dict[int, Row] = {}
    row: Row = {}
    field = ""
    for line in path.read_text(encoding="utf-8").splitlines():
        if match := re.match(r"  - Id: (\d+)", line):
            row = rows[int(match[1])] = {}
            field = ""
        elif match := re.match(r"    (\w+): *(.*?) *$", line):
            field, value = match[1], match[2]
            row[field] = "" if value in ("|", "|-", ">", "") else re.sub(r"\s+#.*$", "", value).strip("\"'")
            if value == "":
                row[field] = {}
        elif field and isinstance(row.get(field), dict):
            if match := re.match(r"      (\w+): *(\w+)", line):
                row[field][match[1]] = match[2] == "true" if match[2] in ("true", "false") else match[2]  # type: ignore[index]
        elif field and line.startswith("      "):
            row[field] = f"{row[field]}{line.strip()}\n"
    return rows


def groups(path: Path) -> dict[str, list[tuple[bool, str, int]]]:
    """Item group -> (always given, AegisName, how many) of what is in it."""
    found: dict[str, list[tuple[bool, str, int]]] = {}
    inside: list[tuple[bool, str, int]] = []
    always = False
    for line in path.read_text(encoding="utf-8").splitlines():
        if match := re.match(r"  - Group: *(\S+)", line):
            inside = found.setdefault(match[1].lower(), [])
        elif re.match(r"      - SubGroup:", line):
            always = False
        elif match := re.match(r"        Algorithm: *(\w+)", line):
            always = match[1] == "All"
        elif match := re.match(r"            Item: *(\S+)", line):
            inside.append((always, match[1], 1))
        elif (match := re.match(r"            Amount: *(\d+)", line)) and inside:
            inside[-1] = (*inside[-1][:2], int(match[1]))
    return found


def number(value: object) -> int:
    text = str(value or 0)
    return int(text) if text.lstrip("-").isdigit() else 0


class Texts:
    """``names``: item ID -> name. ``statuses``: SC_ symbol in capitals -> name. ``skills``: skill ID or AegisName -> name. ``monsters``: class ID -> name."""

    def __init__(self, rows: Mapping[int, Row], names: Mapping[int, str], skills: Mapping[object, str], monsters: Mapping[int, str],
                 boxes: Mapping[str, list[tuple[bool, str, int]]], statuses: Mapping[str, str]) -> None:
        self.rows, self.names, self.skills, self.monsters, self.boxes = rows, names, skills, monsters, boxes
        self.statuses = statuses
        self.numbers = {str(row.get("AegisName", "")).lower(): item for item, row in rows.items()}
        #: How many were described, and the items whose script is not told in full.
        self.count = 0
        self.partly: list[int] = []

    def item(self, ref: object) -> str:
        item = ref if isinstance(ref, int) else self.numbers.get(str(ref).lower())
        return self.names[item]  # type: ignore[index]

    def skill(self, ref: object) -> str:
        return self.skills[ref]

    def monster(self, ref: object) -> str:
        return self.monsters[ref]  # type: ignore[index]

    def status(self, ref: object) -> str:
        return self.statuses[str(ref).upper()]

    def box(self, ref: object) -> str:
        inside = self.boxes[str(ref).lower().removeprefix("ig_")]

        def named(rows: list[tuple[bool, str, int]]) -> str:
            texts = list(dict.fromkeys(self.item(aegis) + (f" {amount}個" if amount > 1 else "") for _, aegis, amount in rows))
            return "、".join(texts[:MOST]) + (f"等{len(texts)}種" if len(texts) > MOST else "")

        sure, one = [row for row in inside if row[0]], [row for row in inside if not row[0]]
        return "\n".join(filter(None, (f"內含：{named(sure)}" if sure else "", f"開啟後可獲得其中一種：{named(one)}" if one else "")))

    def of(self, item: int) -> str:
        """The description of one item, its lines with a real newline between them."""
        row = self.rows[item]
        self.count += 1
        lines, complete = [], True
        kind = str(row.get("Type", "Etc")).lower()
        if kind == "petegg":
            pet = re.sub(r"寵物蛋.*$", "", self.names.get(item, ""))
            lines += [f"沉睡著寵物{pet}的蛋，", "可用[攜帶用孵蛋器]來喚醒沉睡中的怪物。"]
        for field in ("Script", "EquipScript"):
            if script := str(row.get(field) or ""):
                said, whole = item_script.tell(script, self.skill, self.item, self.monster, self.box, self.status)
                lines += [part for line in said for part in line.split("\n")]
                complete &= whole
        if not complete:
            lines.append(MORE)
            self.partly.append(item)
        # An enchantment without a script: there is one line less to tell than for any other thing.
        return "\n".join(lines + self.facts(row, kind)) or NOTHING

    def facts(self, row: Row, kind: str) -> list[str]:
        weight = f"重量 : {GREY}{number(row.get('Weight')) / 10:g}{END}"
        places = [place for place, on in (row.get("Locations") or {}).items() if on]  # type: ignore[union-attr]
        level = number(row.get("EquipLevelMin"))
        if kind == "petegg":
            return [f"種類 : {GREY}寵物蛋{END}", weight]
        if kind == "card":
            where = joined(COMPOUND[place] for place in places if place in COMPOUND)
            if row.get("SubType") == "Enchant":
                return []
            return [f"系列 : {GREY}卡片{END}", *([f"裝備 : {GREY}{where}{END}"] if where else []), weight]
        if kind == "ammo":
            attack = number(row.get("Attack"))
            return [f"系列 : {GREY}{AMMO.get(str(row.get('SubType')), '彈藥')}{END}" + (f" 攻擊 : {GREY}{attack}{END}" if attack else ""), weight]
        if kind not in ("weapon", "armor", "shadowgear"):
            return [*([f"要求等級 : {GREY}{level}{END}"] if level > 1 else []), weight]
        who = [f"要求等級 : {GREY}{max(level, 1)}{END}", f"裝備 : {GREY}{self.jobs(row)}{END}"]
        if kind == "shadowgear":
            return [f"系列 : {GREY}影子裝備{END}", f"位置 : {GREY}{joined(SHADOWS.get(p, '') for p in places)}{END} {weight}", *who]
        if kind == "weapon":
            attack, magic = number(row.get("Attack")), number(row.get("MagicAttack"))
            return [f"系列 : {GREY}{WEAPONS.get(str(row.get('SubType')), '武器')}{END} 攻擊 : {GREY}{attack}{END}"
                    + (f" 魔法攻擊 : {GREY}{magic}{END}" if magic else ""), weight,
                    f"武器等級 : {GREY}{number(row.get('WeaponLevel')) or 1}{END}", *who]
        costume = [place.removeprefix("Costume_") for place in places if place.startswith("Costume_")]
        heads = [HEADS[place] for place in HEADS if place in costume or place in places]
        head = f"頭{'/'.join(heads)}" if heads else ""
        where = joined(filter(None, [head, *(PLACES.get(place, "") for place in costume or places)]))
        defense = f"防禦 : {GREY}{number(row.get('Defense'))}{END}"
        if costume:
            return [f"系列 : {GREY}服飾裝備{END} {defense}", f"位置 : {GREY}{where}{END} {weight}", *who]
        if heads:
            first = [f"系列 : {GREY}頭具{END} {defense}", f"位置 : {GREY}{where}{END} {weight}"]
        else:
            first = [f"系列 : {GREY}{where or '防具'}{END} {defense}", weight]
        armor = number(row.get("ArmorLevel"))
        return [*first, *([f"防具等級 : {GREY}{armor}{END}"] if armor > 1 else []), *who]

    def jobs(self, row: Row) -> str:
        """Who can wear it. Without Jobs it is for everybody; a class that is named false is left out."""
        jobs: Mapping[str, object] = row.get("Jobs") or {}  # type: ignore[assignment]
        classes = {name for name, on in (row.get("Classes") or {}).items() if on}  # type: ignore[union-attr]
        sets = [name for name, on in jobs.items() if on and name != "All"]
        if not sets:
            never = [name for name, on in jobs.items() if not on]
            if never == ["Novice"]:
                return "初學者以外的全職業"
            left = "全職業" if not never else f"{joined(self.job(name, classes) for name in never)}以外的全職業"
            return "四轉職業" if classes == {"Fourth"} and not never else "三轉以上的職業" if classes and "All" not in classes and not never else left
        return joined(self.job(name, classes) for name in sets)

    @staticmethod
    def job(name: str, classes: set[str]) -> str:
        if classes == {"Fourth"} and name in FOURTH:
            return JOB_NAMES[FOURTH[name].lower()]
        if classes and classes <= {"All_Third", "Third", "Third_Upper", "Third_Baby", "Fourth", "Upper"} and name in THIRD:
            return JOB_NAMES[THIRD[name].lower()] + "系列"
        if name in ("Spirit_Handler", "BardDancer"):
            return "魂靈師" if name == "Spirit_Handler" else "詩人、舞孃系列"
        return JOBS.get(name, name) + ("" if name in ("Summoner", "Novice") else "系列")
