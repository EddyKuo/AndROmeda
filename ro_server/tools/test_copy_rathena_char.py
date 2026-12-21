#!/usr/bin/env python3
"""Offline test of copy_rathena_char.py --replace (R6-8): only the target account's characters (by copied name or
slot) are deleted, with their items and plugin values; a copied name on another account stops the copy.

Run: python ro_server/tools/test_copy_rathena_char.py
"""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import copy_rathena_char as tool  # noqa: E402

AID, OTHER = 2000001, 2000002
HERO = "測試".encode("utf-8").decode("latin-1")  # the stored form of a Chinese name


class ReplaceSql(unittest.TestCase):
    def test_only_the_target_accounts_characters_go(self):
        existing = [(150001, AID, HERO, 0), (150002, AID, "Slot1Other", 1), (150003, AID, "Kept", 2)]
        sql = "\n".join(tool.replace_sql(AID, existing, {HERO, "Second"}, {0, 1}))
        self.assertIn("delete from item where char_id in (150001,150002);", sql)
        self.assertIn(f'delete from "char" where account_id={AID} and char_id in (150001,150002);', sql)
        self.assertIn("delete from plugin_kv where scope=2 and owner_id in (150001,150002);", sql)
        self.assertNotIn("150003", sql)
        self.assertNotIn("name in", sql)  # never by name alone

    def test_a_name_on_another_account_stops_the_copy(self):
        existing = [(150010, OTHER, HERO, 0)]
        with self.assertRaises(SystemExit) as stop:
            tool.replace_sql(AID, existing, {HERO}, {0})
        self.assertIn("測試", str(stop.exception))
        self.assertIn("another account", str(stop.exception))

    def test_nothing_there_keeps_storage_and_variables_reset(self):
        sql = tool.replace_sql(AID, [], {HERO}, {0})
        self.assertEqual([f"delete from item where account_id={AID} and container=2;",
                          f"delete from account_var where account_id={AID};"], sql)


if __name__ == "__main__":
    unittest.main()
