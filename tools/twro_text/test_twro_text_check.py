#!/usr/bin/env python3
"""Self test of twro_text_check.py and twro_text_sweep.py (ctest ro_text_check_selftest)."""
import contextlib
import io
import tempfile
import unittest
from pathlib import Path

import twro_text_check
import twro_text_sweep


def problems(*rows):
    """What the check says about a table with these rows."""
    with tempfile.TemporaryDirectory() as folder:
        table = Path(folder, "a.tsv")
        table.write_text("\n".join(rows) + "\n", encoding="utf-8")
        with contextlib.redirect_stdout(io.StringIO()) as said:
            bad = twro_text_check.check(str(table), False)[0] + twro_text_check.answers_twice([str(table)])
    return bad, said.getvalue()


class Tags(unittest.TestCase):
    LINK = "<NAVI>[{}]<INFO>prontera,{},0,100,0,0</INFO></NAVI>"

    def test_the_label_is_a_text_and_the_place_is_not(self):
        english = "Go to " + self.LINK.format("Kafra", "146,89")
        self.assertEqual(problems(f"say\t{english}\t去找{self.LINK.format('卡普拉', '146,89')}")[0], 0)
        bad, said = problems(f"say\t{english}\t去找{self.LINK.format('卡普拉', '146,98')}")
        self.assertEqual(bad, 1)
        self.assertIn("tags or <INFO> differ", said)

    def test_a_tag_is_not_lost_nor_spelt_otherwise(self):
        for chinese in ("甲乙", "<B>甲</b >乙", "<Ｂ>甲</Ｂ>乙"):
            self.assertEqual(problems(f"say\t<B>one</B> two\t{chinese}")[0], 1, chinese)
        self.assertEqual(problems("say\t<B>one</B> <I>two</I>\t<I>乙</I><B>甲</B>")[0], 0, "another order is a sentence turned round")

    def test_what_a_player_is_to_fill_in_is_no_tag(self):
        self.assertEqual(problems("sys\tUsage: @item <item name> <amount>\t用法：@item <道具名稱> <數量>")[0], 0)


class Answers(unittest.TestCase):
    def test_one_chinese_answer_means_one_english(self):
        self.assertEqual(problems("answer\tBingo\t賓果", "answer\tBINGO\t賓果連線", "answer\tBingo\t賓果")[0], 0)
        bad, said = problems("answer\tCuaque Donon\t庫阿奎 多儂", "answer\tcuaque_donon\t庫阿奎_多儂")
        self.assertEqual(bad, 1, "the client leaves out spaces and marks")
        self.assertIn("already stands for Cuaque Donon", said)


class Menus(unittest.TestCase):
    SCRIPT = '''
/* select("Old:Older"); */
switch (select("Yes:No", "Say \\"hi\\"")) { // select("Never")
case 1: prompt("A" + .@x$); }
'''

    def test_menus_of_a_script(self):
        self.assertEqual(twro_text_sweep.menus(self.SCRIPT), [(3, ["Yes", "No", 'Say "hi"'])])

    def test_two_options_that_look_the_same(self):
        shown = {"Rogue": "盜賊", "Thief": "盜賊", "Mage": "魔法師"}
        self.assertEqual(twro_text_sweep.twins(["Rogue", "Thief", "Mage", "Mage"], shown), [("盜賊", ["Rogue", "Thief"])])

    def test_what_is_kept_in_a_variable_is_not_always_words(self):
        for text in ("prontera", "bonus5 bAutoSpell,14,3*.@l,{*};", "5); bonus bMatkRate,(.@l>1?12"):
            self.assertTrue(twro_text_sweep.is_code(text, {"prontera"}), text)
        for text in ("Prontera", "Go to prontera", "A bonus bag for you"):
            self.assertFalse(twro_text_sweep.is_code(text, {"prontera"}), text)

    def test_the_kinds_of_the_rows_with_chinese(self):
        with tempfile.TemporaryDirectory() as folder:
            table = Path(folder, "a.tsv")
            table.write_text("talk\tIt fell.\t淪陷了。\nsay\tZzz\tZzz\nmenu\tYes\t\n", encoding="utf-8")
            self.assertEqual(twro_text_sweep.rows_with_chinese(str(table)), {"It fell.": {"talk"}})


if __name__ == "__main__":
    unittest.main()
