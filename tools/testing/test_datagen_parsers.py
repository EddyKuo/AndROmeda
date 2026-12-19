#!/usr/bin/env python3
"""Self-test of the parsing helpers in tools/datagen (no game data needed).

Covers the fixes for docs/9-archive/92-reviews/921-full-review-2026-12-06.md T1,
T3 and 928-tools-server-build-review.md #24, #29, #30: non-ASCII Lua keys from
ro_lub_dump, mixed key sorting, JavaScript comments and strings.

  python tools/testing/test_datagen_parsers.py
"""
from __future__ import annotations

import importlib.util
import json
import sys
import tempfile
from pathlib import Path

DATAGEN = Path(__file__).resolve().parents[1] / 'datagen'
sys.path.insert(0, str(DATAGEN))
sys.dont_write_bytecode = True

import lub_json  # noqa: E402


def load(name: str):
    spec = importlib.util.spec_from_file_location(name, DATAGEN / f'{name}.py')
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


failures = 0


def check(title: str, ok: bool) -> None:
    global failures
    failures += not ok
    print(f'{"ok" if ok else "FAIL"}: {title}')


def raises(call, error) -> bool:
    try:
        call()
    except error:
        return True
    return False


def main() -> int:
    # 가 in CP949 is b0a1; 中 in CP950 is a4a4.
    hangul = {'bytes_hex': 'b0a1'}
    dumped = [[hangul, 1.0], ['plain', 2.0], [3.0, 'x']]
    # A dict key used to raise TypeError: unhashable type: 'dict'.
    table = lub_json.pairs(dumped, 'cp949')
    check('pairs decodes a bytes_hex key', table == {'가': 1.0, 'plain': 2.0, 3: 'x'})
    check('pairs of a non-table is empty', lub_json.pairs(5, 'cp949') == {})
    check('decode CP950 text', lub_json.decode({'bytes_hex': 'a4a4'}, 'cp950') == '中')
    mixed = sorted({'b': 1, 2: 2, 'a': 3, 1: 4}.items(), key=lub_json.sort_key)
    check('sort_key orders numbers then strings', [k for k, _ in mixed] == [1, 2, 'a', 'b'])
    check('tsv_field keeps one field', lub_json.tsv_field('a\tb\nc\r') == 'a b c ')

    hat = load('build_hat_effects')
    # GRF paths are CP949: 이팩트 must not come out as CP950 mojibake.
    check('hat effect path is CP949', hat.text({'bytes_hex': 'c0ccc6d1c6ae'}) == '이팩트')

    shop = load('build_shop_enchant_db')
    check('shop tbl decodes keys', shop.tbl([[{'bytes_hex': 'a4a4'}, 1]]) == {'中': 1})
    check('shop raw is not TSV-escaped', shop.raw('a\\b') == 'a\\b' and shop.text('a\\b') == 'a\\\\b')
    with tempfile.TemporaryDirectory() as folder:
        db = Path(folder) / 'item_db.yml'
        db.write_text('Body:\n  - Id: 501\n    AegisName: "Red_Potion" # comment\n'
                      '  - Id: 502\n    AegisName: Orange_Potion\n', encoding='utf-8')
        check('load_aegis strips quotes and comments',
              shop.load_aegis([db]) == {'Red_Potion': 501, 'Orange_Potion': 502})

    world = load('build_world_info')
    check('world table decodes keys', world.table([[{'bytes_hex': 'a4a4'}, [[1.0, 'x']]]]) == {'中': {1: 'x'}})
    # \n used to become a plain "n".
    parsed = json.loads(world.js_to_json("[{a: 'x\\ny\\'z', b: \"\\u4e2d\\t\"}]"))
    check('js_to_json reads escapes', parsed == [{'a': "x\ny'z", 'b': '中\t'}])
    # An unclosed /* used to loop forever (find() == -1, + 2 restarts at 1).
    check('js_to_json refuses an unclosed comment', raises(lambda: world.js_to_json('[1, /* open'), ValueError))
    check('js_to_json refuses an unclosed string', raises(lambda: world.js_to_json("[1, 'open"), ValueError))
    # minimap-markers: System/Towninfo.lub mapNPCInfoTable as ro_lub_dump writes it.
    towninfo = {'mapNPCInfoTable': [['prontera', [
        [1.0, [['Y', 89.0], ['X', 146.0], ['name', {'bytes_hex': 'ab4ba751aa41b0c8'}], ['TYPE', 6.0]]],
        [2.0, [['Y', 221.0], ['X', 134.0], ['name', {'bytes_hex': 'a475a8e3a9b1'}], ['TYPE', 0.0]]]]],
        ['izlude', [[1.0, [['Y', 1.0], ['X', 2.0], ['name', 'Tab\tName'], ['TYPE', 7.0]]]]]]}
    check('town rows from Towninfo.lub', world.town_rows(towninfo) == [
        'town\tizlude\t7\t2\t1\tTab\\tName',
        'town\tprontera\t6\t146\t89\t便利服務',
        'town\tprontera\t0\t134\t221\t工具店'])

    appearance = load('build_appearance')
    strip = appearance.strip_js_comments
    # The old regex stopped a // comment at its first quote.
    check('comment with a quote is removed', strip("a: 1, // Kagerou's note\nb: 2") == 'a: 1, \nb: 2')
    check('// inside a string stays', strip("url: 'http://x' // c") == "url: 'http://x' ")
    check('block comment is removed', strip('a /* x\ny */ b') == 'a  b')
    check('commented file name is not a list entry', "'b.tga'" not in strip("'a.tga'\n//,'b.tga'"))
    with tempfile.TemporaryDirectory() as folder:
        conf = Path(folder) / 'item_db.conf'
        conf.write_text('item_db: (\n{\n\tId: 1\n\tType: "IT_ARMOR"\n\tLoc: 0x100\n},\n'
                        '/*\n{\n\tId: 2\n\tType: "IT_ARMOR"\n\tLoc: 256\n},\n*/\n'
                        '{\n\tId: 3\n\tType: "IT_ARMOR"\n\tLoc: [\n\t\t"EQP_HEAD_TOP",\n\t\t"EQP_HEAD_MID"\n\t]\n},\n)\n',
                        encoding='utf-8')
        locations, _ = appearance.read_hercules_locations(conf)
        check('Hercules hex Loc', locations.get(1) == ['Head_Top'])
        check('Hercules item in a block comment is skipped', 2 not in locations)
        check('Hercules multi-line Loc', sorted(locations.get(3, [])) == ['Head_Mid', 'Head_Top'])
        yml = Path(folder) / 'item_db.yml'
        yml.write_text('Body:\n  - Id: 4001\n    Type: Card\n    Locations:\n      Head_Top: true\n'
                       '  - Id: 2220\n    Type: Armor\n    Locations:\n      Head_Top: true\n', encoding='utf-8')
        locations, types = appearance.read_item_locations(yml)
        check('rathena card is not worn', locations.get(4001) == [] and types.get(4001) == 'Card')
        check('rathena armor keeps its slot', locations.get(2220) == ['Head_Top'])

    gen = load('gen_skill_action')
    check('braced ignores braces in strings', gen.braced("{a: '}', b: {c: 1}} tail", 0) == "{a: '}', b: {c: 1}}")
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
