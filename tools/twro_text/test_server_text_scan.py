#!/usr/bin/env python3
"""Self test of server_text_scan.py (ctest ro_server_text_selftest)."""
import tempfile
import unittest
from pathlib import Path

import server_text_scan as scan


def found(code: str, rows: str = '', module: str = 'RoServer.Core/A.cs') -> list[str]:
    with tempfile.TemporaryDirectory() as folder:
        source = Path(folder, 'src', module)
        source.parent.mkdir(parents=True)
        source.write_text(code, encoding='utf-8')
        table = Path(folder, 'rows.tsv')
        table.write_text(rows, encoding='utf-8')
        return [text for _, text in scan.scan(scan.server_texts(Path(folder, 'src')), scan.Rows([table]))]


class ServerTextScan(unittest.TestCase):
    def test_a_line_to_a_player_needs_a_row(self):
        code = 'Cart.Display(p, "You are too heavy.");'
        self.assertEqual(found(code), ['You are too heavy.'])
        self.assertEqual(found(code, 'sys\tYou are too heavy.\t你太重了。\n'), [])
        self.assertEqual(found(code, 'sys\tYou are too heavy.\t\n'), ['You are too heavy.'])

    def test_what_no_player_reads(self):
        self.assertEqual(found('log("Map server started."); throw new Exception("No such map here."); // Say("Hello my friend")\n'
                               'var key = Find("the red one");'), [])

    def test_values_are_holes_and_a_choice_is_two_texts(self):
        code = 'Say(p, $"Plugin \'{name}\' {(on ? "is loaded" : "is gone")} for {Count(a, "x")} s.");'
        self.assertEqual(found(code), ["Plugin '{*}' is loaded for {*} s.", "Plugin '{*}' is gone for {*} s."])
        self.assertEqual(found(code, "sys\tPlugin '{*}' is {*} for {*} s.\t外掛\n"), [])

    def test_a_value_after_the_text(self):
        self.assertEqual(found('Display(p, "Release date is: " + date);', 'sys\tRelease date is: {*}\t日期：{*}\n'), [])

    def test_every_text_of_the_commands(self):
        self.assertEqual(found('return new(false, "Nobody is here.");', module=scan.ALL_OF + '/Gm.cs'), ['Nobody is here.'])

    def test_a_name_over_a_head_needs_a_row_of_names(self):
        code = 'var name = Encoding.Latin1.GetBytes(Messages(map).Msg(656)); // msg_txt 656: Tomb\n'
        with tempfile.TemporaryDirectory() as folder:
            source = Path(folder, 'src')
            source.mkdir()
            Path(source, 'Tomb.cs').write_text(code, encoding='utf-8')
            table = Path(folder, 'rows.tsv')
            for row, left in (('sys\tTomb\t墓碑\n', ['Tomb']), ('name\tTomb\t墓碑\n', [])):
                table.write_text(row, encoding='utf-8')
                self.assertEqual([text for _, text in scan.names_without_row(source, [table])], left)


if __name__ == '__main__':
    unittest.main()
