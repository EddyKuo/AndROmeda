#!/usr/bin/env python3
"""Self test of script_text.py, and that no table lost a letter (ctest ro_script_text_selftest)."""
import tempfile
import unittest
from pathlib import Path

import script_text

HERE = Path(__file__).resolve().parent


class ScriptText(unittest.TestCase):
    def test_every_line_in_its_own_encoding(self):
        with tempfile.TemporaryDirectory() as folder:
            script = Path(folder, 'a.txt')
            script.write_bytes(b'mes "\xa2\xba Storage 1";\r\nmes "Se\xf1orita";\n' + 'mes "倉庫";'.encode())
            self.assertEqual(script_text.read(script), 'mes "▶ Storage 1";\nmes "Señorita";\nmes "倉庫";')

    def test_the_tables_kept_every_letter(self):
        """A row with U+FFFD never meets the text of the server: 259 of them stood there, their Chinese unseen."""
        lost = [f'{table.name}:{n}' for table in sorted((HERE / 'tables').glob('*.tsv'))
                for n, line in enumerate(table.read_text(encoding='utf-8').split('\n'), 1) if '\ufffd' in line]
        self.assertEqual(lost, [])


if __name__ == '__main__':
    unittest.main()
