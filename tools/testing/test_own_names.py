"""Our own names (tools/twro_text/own_names.py) in the tables that the client and ro-agent read. No game data needed.

  python tools/testing/test_own_names.py
"""
import importlib.util
import sys
import tempfile
import unittest
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path[:0] = [str(TOOLS / "datagen"), str(TOOLS / "twro_text")]


def load(path):
    spec = importlib.util.spec_from_file_location(path.stem, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


import own_names  # noqa: E402

appearance = load(TOOLS / "datagen/build_appearance.py")
partials = load(TOOLS / "datagen/build_ui_partials.py")
catalog = load(TOOLS / "datagen/build_agent_catalog.py")
quests = load(TOOLS / "datagen/build_quest_db.py")
world = load(TOOLS / "datagen/build_world_info.py")


class RandomOptions(unittest.TestCase):
    """The texts of twRO's addrandomoptionnametable.lub, as ro_lub_dump prints them."""

    def test_rows(self):
        text = {"bytes_hex": "無視無型魔物的物理防禦力%d%% ".encode("cp950").hex()}
        rows = partials.option_rows([[127.0, text], [1.0, "MHP + %d"], [257.0, "END"], ["x", "y"]])
        self.assertEqual(rows, ["option\t1\tMHP + %d", "option\t127\t無視無型魔物的物理防禦力%d%%"])


class OwnNames(unittest.TestCase):
    def test_the_name_of_twro_wins(self):
        self.assertEqual(own_names.better("紅色藥水", "我們的"), "紅色藥水")
        for nothing in ("", "(null)", "noname", "%s", "Golden Armor"):
            self.assertEqual(own_names.better(nothing, "黃金鎧甲"), "黃金鎧甲")
        self.assertEqual(own_names.better("RAG203", None), "RAG203", "a model stays")
        self.assertEqual(own_names.better("(null)", None), "")

    def test_items_the_client_does_not_know_at_all_get_an_entry(self):
        items = {1: {"id": 1, "view": 7, "name": "(null)"}, 2: {"id": 2, "view": 0, "name": "官方"}}
        appearance.name_items(items, {1: "甲", 2: "乙", 3: "丙"}, {3: 11})
        self.assertEqual([items[i]["name"] for i in (1, 2, 3)], ["甲", "官方", "丙"])
        self.assertEqual((items[1]["view"], items[3]["view"]), (7, 11))

    def test_a_skill_of_a_monster_has_a_name(self):
        skills = appearance.name_skills([dict(id=5, aegis="SM_BASH", name="狂擊", max_level=10)], {700: ("NPC_X", "魔物技")})
        self.assertEqual([(s["id"], s["name"]) for s in skills], [(5, "狂擊"), (700, "魔物技")])

    def test_a_status_is_not_called_percent_s_nor_told_twice(self):
        [status] = appearance.name_statuses([dict(id=150, name="%s", description=["ATK 提升", "第二行"])], {150: "ATK 提升"})
        self.assertEqual((status["name"], status["description"]), ("ATK 提升", ["第二行"]))

    def test_the_rows_of_the_item_window(self):
        def item(number, name, text):
            return [number, [["identifiedDisplayName", name], ["identifiedDescriptionName", [[1.0, text]]], ["slotCount", 1.0]]]

        table = [item(1.0, "(null)", "STR+1"), item(2.0, "官方", "官方說明"), item(4.0, "官方二", " "), item(5.0, "官方三", "STR+1")]
        server = partials.item_texts.Texts({3: {"Slots": "2"}, 4: {"Type": "Etc", "Weight": "10"}, 5: {}}, {}, {}, {}, {}, {})
        rows = partials.item_rows(table, {1: "甲", 2: "乙", 3: "丙"}, {1: "一\\n二", 2: "不用", 3: "三\\n四"}, server)
        cells = [row.split("\t") for row in rows]
        self.assertEqual([(c[1], c[2], c[3], c[5]) for c in cells],
                         [("1", "1", "甲", "一\\n二"), ("2", "1", "官方", "官方說明"), ("4", "1", "官方二", "重量 : ^7777771^000000"),
                          ("5", "1", "官方三", "STR+1"), ("3", "2", "丙", "三\\n四")])
        self.assertEqual({len(c) for c in cells}, {9})

    def test_one_english_line_in_a_chinese_description(self):
        table = [[7.0, [["identifiedDisplayName", "假髮"], ["identifiedDescriptionName", [[1.0, "Wig。"], [2.0, "重量 : 10"]]]]]]
        [row] = partials.item_rows(table, {}, {}, None, {7: [("Wig。", "一頂假髮。")]})
        self.assertEqual(row.split("\t")[5], "一頂假髮。\\n重量 : 10")


class Quests(unittest.TestCase):
    def own(self, *rows):
        with tempfile.TemporaryDirectory() as folder:
            table = Path(folder, "own.tsv")
            table.write_text("# ours\n" + "\n".join(rows) + "\n", encoding="utf-8")
            return quests.own_texts(table)

    def test_our_texts(self):
        self.assertEqual(self.own("7\t標題\t\t一\\n二"), {7: ["標題", "", "一\\n二"]})

    def test_a_row_that_is_not_right_stops_the_build(self):
        for rows in (["7\t標題\t短"], ["x\t標題\t\t"], ["7\t\t\t說明"], ["7\t甲\t\t", "7\t乙\t\t"]):
            with self.assertRaises(SystemExit, msg=str(rows)):
                self.own(*rows)

    def test_the_table_of_the_repo(self):
        for number, texts in quests.own_texts(quests.OWN).items():
            self.assertTrue(own_names.CHINESE.search(texts[0]), number)
            self.assertNotIn("??", "".join(texts), number)


class Navigation(unittest.TestCase):
    def test_a_name_of_question_marks_is_not_shown(self):
        self.assertEqual(world.readable("npc", {2: 13943, 5: "????"})[5], "杜爾")
        self.assertIsNone(world.readable("npc", {2: 1, 5: "????"}))
        self.assertEqual(world.readable("npc", {2: 1, 5: "真的嗎?"})[5], "真的嗎?")


class Catalog(unittest.TestCase):
    def test_a_name_that_players_use_still_means_one_skill(self):
        skills = {89: "WZ_STORMGUST", 723: "NPC_STORMGUST2", 8207: "MA_DOUBLE", 46: "AC_DOUBLE", 2055: "AB_A", 2056: "AB_B"}
        titles = {89: "暴風雪", 723: "暴風雪", 8207: "二連矢", 46: "二連矢", 2055: "聖光", 2056: "聖光"}
        self.assertEqual(catalog.name_skills(skills, {89: "暴風雪", 46: "二連矢"}, titles),
                         {89: "暴風雪", 46: "二連矢", 723: "暴風雪(魔物)", 8207: "二連矢(傭兵)", 2055: "聖光", 2056: "聖光(連動)"})

    def test_a_status_is_first_called_what_its_icon_says(self):
        numbers = {"EFST_BLANK": -1, "EFST_BLOODING": 124, "EFST_OTHER": 125, "EFST_BLOOD2": 889, "EFST_NEW": 900}
        rows = catalog.status_rows(numbers, {124: "出血", 125: "官方", 889: ""}, {"EFST_BLOODING": ["強酸攻擊"], "EFST_BLOOD2": ["出血"]},
                                   {125: "不用", 900: "我們的"})
        self.assertEqual(rows, [(124, "EFST_BLOODING", "出血(2)"), (124, "EFST_BLOODING", "強酸攻擊"), (125, "EFST_OTHER", "官方"),
                                (889, "EFST_BLOOD2", "出血"), (900, "EFST_NEW", "我們的")])

    def test_titles_lose_their_english(self):
        for title, name in (("霸體(Endure)", "霸體"), ("啟動防禦裝置(", "啟動防禦裝置"), ("面具 : 懶散)", "面具 : 懶散"), ("傀儡師的把戲 (施展)", "傀儡師的把戲 (施展)")):
            self.assertEqual(catalog.plain(title), name)


class Tables(unittest.TestCase):
    """The rows as they are in git."""

    def test_nothing_is_there_twice(self):
        for kind in own_names.KINDS:
            numbers = [number for number, _, _ in own_names.rows(kind)]
            self.assertEqual(len(numbers), len(set(numbers)), kind)
        for kind in ("itemname", "skillname", "statusname"):
            names = [catalog.folded(name) for name in own_names.own(kind).values()]
            self.assertEqual(len(names), len(set(names)), kind)

    def test_every_kind_is_there(self):
        self.assertGreater(len(own_names.own("itemname")), 10000)
        for kind, least in (("mobname", 800), ("skillname", 160), ("statusname", 700)):
            self.assertGreater(len(own_names.own(kind)), least, kind)


if __name__ == "__main__":
    unittest.main()
