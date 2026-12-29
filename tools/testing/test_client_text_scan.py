"""Self-test of client_text_scan.py: what a player sees is found, what only programs read is not."""
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import client_text_scan as scan  # noqa: E402

RULES = "word\tHP\t-\ttwRO writes it\nword\tNPC\t-\ttwRO writes it\nfile\tnet/*\t*\tthe log\nall\tlocale/list.inc\t*\ta list\n"


class Scan(unittest.TestCase):
    def run_on(self, source, name='windows/one.cpp', rules=RULES):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / 'ro_client' / 'src' / name
            path.parent.mkdir(parents=True)
            path.write_text(source, encoding='utf-8')
            ok = Path(folder) / 'ok.tsv'
            ok.write_text(rules, encoding='utf-8')
            self.rules = scan.read_rules(ok)
            return [lit.text for lit in scan.scan(Path(folder), self.rules)[0]]

    def test_what_a_player_sees(self):
        for source, text in (
                ('void f() { panel.label(text, x, y, "Guild list", dim); }', 'Guild list'),
                ('void f() { panel.button(text, x, y, 60, 20, on ? "ON" : "關", toggle); }', 'ON'),
                ('void f() { chat_lines.push_back({"name too long: " + to, red}); }', 'name too long: '),
                ('std::string f() { return "item " + std::to_string(id); }', 'item '),
                ('void f() { panel.begin(text, w, h, "更換手推車", "MC_CHANGECART"); }', 'MC_CHANGECART'),
                ('constexpr const char* names[]{"關閉", "Dither（快）"};', 'Dither（快）'),
                ('void f() { reply = "Snow " "started."; }', 'Snow started.'),
                ('void f() { show(messages.get(1) + "\\n" + error.what()); }', scan.WHAT)):
            self.assertEqual(self.run_on(source), [text], source)

    def test_what_nobody_sees(self):
        for source in (
                'void f() { panel.label(text, x, y, "公會", dim); }',
                'void f() { panel.label(text, x, y, "HP 與 NPC", dim); }',
                'void f() { if (command == "guild list") g(); }',
                'void f() { std::cerr << "no such item " << id; }',
                'void f() { if (trace) std::cerr << (ok ? "it is there" : "it is gone"); }',
                'void f() { throw std::runtime_error("cannot read the file"); }',
                'void f() { files.read("data/sprite/item name.spr"); }',
                'const char* key = "Window.Inventory";',
                '// "a comment with words"\nint a;',
                '#include "ui/ui panel.hpp"\nint a;',
                'const std::regex colour("(One|Two) words");',
                'void f() { show(messages.get(1) + "\\n" + network_text::in_chinese(error.what())); }'):
            self.assertEqual(self.run_on(source), [], source)

    def test_a_file_that_is_let_through_still_shows_its_chat_lines(self):
        self.assertEqual(self.run_on('void f() { status_ = "used the thing"; }', 'net/one.cpp'), [])
        self.assertEqual(self.run_on('void f() { chat_lines.push_back({"used the thing", red}); }', 'net/one.cpp'), ['used the thing'])
        self.assertEqual(self.run_on('void f() { status_ = "用了 thing"; }', 'net/one.cpp'), ['用了 thing'], 'a Chinese line is there to be read')
        self.assertEqual(self.run_on('{"目前 Point", "目前點數"},', 'locale/list.inc'), [])

    def test_an_exception_without_use_is_found(self):
        self.run_on('void f() { g("HP") ; }')
        self.assertEqual([r.where for r in self.rules if not r.used], ['NPC', 'net/*', 'locale/list.inc'])

    def test_an_exception_needs_its_reason(self):
        with self.assertRaises(SystemExit):
            self.run_on('int a;', rules='word\tHP\t-\t\n')


if __name__ == '__main__':
    unittest.main()
