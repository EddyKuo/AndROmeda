"""Self-test of what tools/package/install_server.py puts into data/import: the free costume shops come along, the
NPCs that are only for tests do not, and a file that the user has added outlives the next installation.

  python tools/testing/test_install_server.py
"""
import contextlib
import importlib.util
import io
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("install_server", ROOT / "tools/package/install_server.py")
install_server = importlib.util.module_from_spec(spec)
spec.loader.exec_module(install_server)
OURS = {"warper_tw.txt", "old_tw.txt"}  # of the source folder below
WRITTEN = {"costume_shops_tw.txt"}


class DataTest(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.source, self.to = Path(folder.name) / "source", Path(folder.name) / "import"
        for name in ("db/item_cash.yml", "npc/warper_tw.txt", "npc/old_tw.txt", "npc/ro_client_test.conf"):
            (self.source / name).parent.mkdir(parents=True, exist_ok=True)
            (self.source / name).write_text(name, encoding="utf-8")
        self.install()

    def install(self) -> str:
        with contextlib.redirect_stdout(io.StringIO()) as said:
            install_server.install_data(self.source, self.to)
        return said.getvalue()

    def files(self) -> set[str]:
        return {path.relative_to(self.to / "npc").as_posix() for path in (self.to / "npc").rglob("*") if path.is_file()}

    def test_the_shops_come_along_and_the_test_npcs_do_not(self) -> None:
        self.assertEqual(OURS | WRITTEN, self.files())
        shops = (self.to / "npc/costume_shops_tw.txt").read_text(encoding="utf-8")
        rows = [line.split("\t") for line in shops.splitlines() if not line.startswith("//")]
        self.assertEqual(14, len(rows))
        for place, kind, name, goods in rows:
            self.assertTrue(place.startswith("prontera,"), place)
            self.assertEqual("shop", kind)
            self.assertTrue(name.startswith("免費"), name)
            self.assertTrue(all(item.endswith(":0") for item in goods.split(",")[2:]), name)
        self.assertEqual([row for row in install_server.TEST_NPCS.read_text(encoding="utf-8").splitlines() if "\tshop\t" in row],
                         ["\t".join(row) for row in rows])

    def test_what_the_user_added_outlives_the_next_installation(self) -> None:
        for name in ("npc/mine.txt", "npc/more/mine.txt", "db/mine.yml"):
            (self.to / name).parent.mkdir(exist_ok=True)
            (self.to / name).write_text("mine", encoding="utf-8")
        for _ in range(2):
            self.assertEqual(3, self.install().count("kept your"))
            self.assertEqual(OURS | WRITTEN | {"mine.txt", "more/mine.txt"}, self.files())
            self.assertEqual("mine", (self.to / "db/mine.yml").read_text(encoding="utf-8"))

    def test_a_file_that_this_project_no_longer_has_goes(self) -> None:
        (self.source / "npc/old_tw.txt").unlink()
        self.assertEqual("", self.install())
        self.assertEqual({"warper_tw.txt"} | WRITTEN, self.files())

    def test_the_test_npcs_put_there_by_hand_stay_and_the_shops_are_not_there_twice(self) -> None:
        (self.to / "npc/ro_client_test.txt").write_text("mine", encoding="utf-8")
        self.install()
        self.assertEqual(OURS | {"ro_client_test.txt"}, self.files())


if __name__ == "__main__":
    unittest.main()
