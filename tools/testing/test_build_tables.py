"""Self-test of tools/datagen/build_tables.py in a made-up dist/, with small stand-ins for the builders."""
import contextlib
import importlib.util
import io
import shutil
import tempfile
import unittest
from pathlib import Path

SOURCE = Path(__file__).resolve().parents[1] / "datagen/build_tables.py"


class BuildTables(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.dist = Path(temporary.name).resolve() / "a folder/dist"
        self.tables = self.dist / "data/tables"
        for folder in ("tools/datagen", "tools/testing", "tools/twro_text", "data/tables"):
            (self.dist / folder).mkdir(parents=True)
        (self.dist / "ro_client.exe").write_text("")
        (self.dist / "tools/twro_text/own_names.py").write_text("")
        for name in ("mob_db.yml", "skill_db.yml", "item_db_equip.yml"):
            file = self.dist.parent / "upstream/rathena/db/re" / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text("")
        shutil.copy(SOURCE, self.dist / "tools/datagen")
        spec = importlib.util.spec_from_file_location("build_tables_here", self.dist / "tools/datagen/build_tables.py")
        self.tool = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(self.tool)
        self.old = "old\n" * 10
        for name in ("mob_element_db.tsv", "item_delay_db.tsv", "appearance_db.json", "twro_text.tsv", "ui_partials.tsv", "world_info.tsv"):
            (self.tables / name).write_text(self.old, newline="\n")

    def builder(self, path: str, code: str):
        (self.dist / "tools" / path).write_text(code, encoding="utf-8")

    def run_tool(self, *arguments):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = self.tool.main(list(arguments))
        return code, out.getvalue()

    def test_a_new_table_replaces_the_old_one(self):
        self.builder("datagen/build_mob_elements.py", "print('new\\n' * 10, end='')")
        code, text = self.run_tool("--only", "mob_element_db.tsv")
        self.assertEqual((code, (self.tables / "mob_element_db.tsv").read_text()), (0, "new\n" * 10), text)
        self.assertEqual([p.name for p in self.tables.glob("*.new")], [])

    def test_the_old_table_stays_when_the_new_one_is_bad(self):
        for code in ("import sys; print('half'); sys.exit('no such file')", "", "print('short')"):
            self.builder("datagen/build_mob_elements.py", code)
            self.builder("datagen/build_item_delays.py", "print('new\\n' * 10, end='')")
            result, text = self.run_tool("--only", "mob_element_db.tsv", "--only", "item_delay_db.tsv")
            self.assertEqual((result, (self.tables / "mob_element_db.tsv").read_text()), (1, self.old), text)
            self.assertEqual((self.tables / "item_delay_db.tsv").read_text(), "new\n" * 10, "the others go on")
        self.run_tool("--only", "mob_element_db.tsv", "--force")
        self.assertEqual((self.tables / "mob_element_db.tsv").read_text().strip(), "short")

    def test_the_step_between_is_made_but_not_kept(self):
        self.builder("testing/skill_sweep_list.py", "import sys; open(sys.argv[sys.argv.index('--tsv') + 1], 'w').write('skills')")
        self.builder("datagen/build_agent_catalog.py",
                     "import sys, pathlib; t = pathlib.Path(sys.argv[-1]); print((t / 'skill_list.tsv').read_text(), (t / 'twro_text.tsv').read_text())")
        code, text = self.run_tool("--only", "agent_catalog.tsv")
        self.assertEqual(code, 0, text)
        self.assertTrue((self.tables / "agent_catalog.tsv").read_text().startswith("skills old"))
        self.assertFalse((self.tables / "skill_list.tsv").exists())

    def test_check_names_what_is_missing_and_writes_nothing(self):
        before = {p: p.read_bytes() for p in self.dist.rglob("*") if p.is_file()}
        code, text = self.run_tool("--check")
        self.assertEqual(code, 1)
        self.assertIn("ok      mob_element_db.tsv", text)
        self.assertIn("MISSING quest_db.tsv", text)
        self.assertIn("MISSING twro_text.tsv", text)
        self.assertEqual(before, {p: p.read_bytes() for p in self.dist.rglob("*") if p.is_file()})

    def test_the_game_files_named_in_the_ini(self):
        (self.dist / "ro_client.ini").write_text("# 遊戲\ngrf = ..\\遊戲\n".replace("\\", "/"), encoding="utf-8-sig")
        self.assertIn(str(self.dist.parent / "遊戲"), self.run_tool("--check")[1])


if __name__ == "__main__":
    unittest.main()
