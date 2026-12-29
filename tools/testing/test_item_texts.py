#!/usr/bin/env python3
"""Tests of tools/twro_text/item_script.py and item_texts.py: what is made from the server's script says what it does,
in twRO's words, and says so when it does not say all."""

import re
import sys
import tempfile
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "twro_text"))
import item_script  # noqa: E402
import item_texts  # noqa: E402

SKILLS = {"SM_BASH": "狂擊", 5: "狂擊", "AL_HEAL": "治癒術", 28: "治癒術", "KN_PIERCE": "連刺攻擊"}
ITEMS = {501: "紅色藥水", 502: "赤色藥水", 9001: "波利寵物蛋"}


def tell(script):
    return item_script.tell(script, SKILLS.__getitem__, ITEMS.__getitem__, {1002: "波利"}.__getitem__, lambda box: "", {"SC_BLESSING": "天使之賜福"}.__getitem__)


class ScriptTest(unittest.TestCase):
    def says(self, script, *lines, complete=True):
        self.assertEqual(tell(script), (list(lines), complete))

    def test_plain(self):
        self.says("bonus bStr,3; bonus bMaxHPrate,-5; bonus2 bSubEle,Ele_Fire,20; bonus bUnbreakableWeapon;",
                  "STR+3、MHP-5%、對火屬性攻擊的抗性+20%、武器不會損壞。")

    def test_signs_and_units(self):
        self.says("bonus bAspdRate,10; bonus bFixedCast,-500; bonus2 bSubRace,RC_Demon,10; bonus2 bSkillCooldown,\"SM_BASH\",-1500;",
                  "攻擊後延遲-10%、固定詠唱-0.5秒、受到惡魔型敵人的傷害-10%、狂擊冷卻時間-1.5秒。")

    def test_races_together(self):
        self.says("bonus2 bAddRace,RC_Fish,5; bonus bHit,1; bonus2 bAddRace,RC_Plant,5;", "對魚貝型、植物型敵人的物理傷害+5%、HIT+1。")

    def test_players_left_out(self):
        self.says("bonus2 bIgnoreDefRaceRate,RC_All,30; bonus2 bIgnoreDefRaceRate,RC_Player_Human,-30; bonus2 bIgnoreDefRaceRate,RC_Player_Doram,-30;",
                  "無視全種族(玩家除外)敵人的物理防禦力+30%。")

    def test_refine(self):
        self.says(".@r = getrefine(); bonus bBaseAtk,10+5*(.@r/2); if (.@r>=7) { bonus bBaseAtk,30; bonus bCritical,5; } else { bonus bHit,1; }",
                  "ATK+10、HIT+1。", "精煉每+2，ATK再+5。", "精煉+7時，ATK再+30、HIT再-1、CRI+5。")

    def test_refine_up_to(self):
        self.says("bonus bMatk,min(getrefine(),10);", "精煉每+1，MATK+1(最多計算到10)。")

    def test_refine_from(self):
        self.says("if (getrefine()>5) .@v += getrefine()-5; bonus bMatk,5+.@v;", "MATK+5。", "精煉+5之後，精煉每+1，MATK再+1。")

    def test_grade_with_refine(self):
        self.says("if (getenchantgrade()>=ENCHANTGRADE_D) { bonus bPAtk,2; if (getenchantgrade()>=ENCHANTGRADE_A) bonus bPAtk,3*(getrefine()/2); }",
                  "[D階級] P.ATK+2。", "[A階級] 精煉每+2，P.ATK再+3。")

    def test_skill_with_refine(self):
        self.says('if (getrefine()>=12 && getskilllv("SM_BASH")>=5) bonus3 bAutoSpell,"SM_BASH",5,80;',
                  "精煉+12且習得狂擊 Lv.5時，攻擊時8%機率施放狂擊 Lv.5。")

    def test_last_level_of_a_skill(self):
        self.says('if (getskilllv("SM_BASH") == 10) bonus bHit,9;', "習得狂擊 Lv.10時，HIT+9。")

    def test_as_well_as_learned(self):
        self.says('bonus3 bAutoSpell,"AL_HEAL",max(1,getskilllv("AL_HEAL")),20;', "攻擊時2%機率施放治癒術(等級同已習得的等級)。")

    def test_level_and_stat(self):
        self.says("bonus bBaseAtk,BaseLevel/10; if (readparam(bStr)>=120) bonus bCritical,7;", "BaseLv每10，ATK+1。", "純粹的STR120以上時，CRI+7。")

    def test_job(self):
        self.says("if (eaclass()&EAJL_THIRD && BaseJob == Job_Knight) bonus bVit,4;", "騎士(三轉以上)裝備時，VIT+4。")
        self.says("if (BaseClass == Job_Mage) bonus bMatk,4;", "魔法師裝備時，MATK+4。")

    def test_side(self):
        self.says(".@p = getitempos(); if (.@p == EQP_ACC_L) bonus bHit,1; if (.@p == EQP_ACC_R) bonus bFlee,2;",
                  "裝備在右側飾品欄時，FLEE+2。", "裝備在左側飾品欄時，HIT+1。")

    def test_for_a_while(self):
        self.says('autobonus "{ bonus bAspdRate,100; }",50,5000,BF_WEAPON;', "攻擊時5%機率在5秒內攻擊後延遲-100%。")
        self.says("sc_start SC_BLESSING,240000,10; percentheal 10,0;", "4分鐘內獲得「天使之賜福 Lv.10」狀態、HP恢復10%。")

    def test_heal(self):
        self.says("itemheal rand(45,65),0;", "HP恢復45~65。")

    def test_unknown(self):
        self.says("bonus bHit,3; callfunc \"F_Something\";", "HIT+3。", complete=False)
        self.says("bonus bHit,strcharinfo(3) == \"prontera\" ? 1 : 2;", complete=False)
        self.says("while (1) { }", complete=False)

    def test_two_conditions_that_are_more_together(self):
        lines, complete = tell("if (readparam(bStr)>=100 && readparam(bInt)>=100) bonus bHit,3;")
        self.assertEqual((lines, complete), ([], False))


class TextTest(unittest.TestCase):
    ITEM_DB = """Body:
  - Id: 1101
    AegisName: Sword
    Name: Sword
    Type: Weapon
    SubType: 1hSword
    Weight: 500
    Attack: 25
    Slots: 3
    Jobs:
      Knight: true
      Swordman: true
    Classes:
      All: true
    Locations:
      Right_Hand: true
    WeaponLevel: 1
    EquipLevelMin: 2
    Script: |
      bonus bStr,1;
      callfunc "F_Something";
  - Id: 5001
    AegisName: C_Hat
    Name: Costume Hat
    Type: Armor
    Locations:
      Costume_Head_Top: true
      Costume_Head_Mid: true
  - Id: 9001
    AegisName: Poring_Egg
    Name: Poring Egg
    Type: PetEgg
    Weight: 0
  - Id: 12001
    AegisName: A_Box
    Name: A Box
    Type: Usable
    Weight: 10
    Script: |
      getgroupitem(IG_A_BOX);
"""
    GROUPS = """Body:
  - Group: A_Box
    SubGroups:
      - SubGroup: 0
        Algorithm: All
        List:
          - Index: 0
            Item: Red_Potion
            Amount: 5
      - SubGroup: 1
        List:
          - Index: 0
            Item: Sword
            Rate: 1
          - Index: 1
            Item: C_Hat
            Rate: 1
"""

    def setUp(self):
        with tempfile.TemporaryDirectory() as folder:
            items, boxes = Path(folder) / "items.yml", Path(folder) / "groups.yml"
            items.write_text(self.ITEM_DB, encoding="utf-8")
            boxes.write_text(self.GROUPS, encoding="utf-8")
            rows = item_texts.records(items) | {501: {"AegisName": "Red_Potion"}}
            names = {501: "紅色藥水", 1101: "長劍", 5001: "(服飾)帽子", 9001: "波利寵物蛋"}
            self.texts = item_texts.Texts(rows, names, SKILLS, {}, item_texts.groups(boxes), {})

    def said(self, item):
        return re.sub(r"\^[0-9a-f]{6}", "", self.texts.of(item)).split("\n")

    def test_weapon(self):
        self.assertEqual(self.said(1101), ["STR+1。", "另有其他效果。", "系列 : 單手劍 攻擊 : 25", "重量 : 50", "武器等級 : 1", "要求等級 : 2",
                                           "裝備 : 騎士系列、劍士系列"])
        self.assertEqual((self.texts.partly, self.texts.count), ([1101], 1))

    def test_costume(self):
        self.assertEqual(self.said(5001), ["系列 : 服飾裝備 防禦 : 0", "位置 : 頭上/中 重量 : 0", "要求等級 : 1", "裝備 : 全職業"])

    def test_enchantment(self):
        self.texts.rows[4999] = {"Type": "Card", "SubType": "Enchant"}
        self.texts.rows[4998] = {"Type": "Card", "SubType": "Enchant", "Script": "hateffect HAT_EF_Firework,true;"}
        self.assertEqual([self.said(4999), self.said(4998)], [["目前伺服器沒有設定效果。"], ["帶有外觀特效。"]])

    def test_egg(self):
        self.assertEqual(self.said(9001), ["沉睡著寵物波利的蛋，", "可用[攜帶用孵蛋器]來喚醒沉睡中的怪物。", "種類 : 寵物蛋", "重量 : 0"])

    def test_box(self):
        self.assertEqual(self.said(12001), ["內含：紅色藥水 5個", "開啟後可獲得其中一種：長劍、(服飾)帽子。", "重量 : 1"])


if __name__ == "__main__":
    unittest.main()
