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
    # gps-services: rathena's Renewal warps twRO's Navi_Link lacks become type 200 links.
    check('rathena warps are merged', hasattr(world, 'rathena_link_rows') and hasattr(world, 'rathena_warps'))
    if hasattr(world, 'rathena_link_rows'):
        nav = ['map\tein_fild07\t\t0\t400\t400', 'map\tein_fild10\t\t0\t400\t400', 'map\tein_fild09\t\t0\t400\t400',
               'link\tein_fild09\t7\t200\t99999\tein007a\t\t327\t346\tein_fild10\t26\t331']
        warps = [('ein_fild07', 191, 42, 'ein_fild10', 194, 370, 'ein006'),   # twRO lacks it
                 ('ein_fild09', 329, 346, 'ein_fild10', 26, 331, 'ein007a'),  # twRO has it 2 cells off
                 ('ein_fild07', 192, 43, 'ein_fild10', 194, 370, 'ein006b'),  # a copy of the first
                 ('ein_fild07', 5, 5, 'nowhere', 1, 1, 'x'),                   # unknown map
                 ('ein_fild10', 194, 372, 'ein_fild07', 191, 44, 'ein006a')]
        rows = world.rathena_link_rows(nav, warps)
        check('rathena links: only the missing ones', rows == [
            'link\tein_fild07\t1000000\t200\t99999\tein006\trathena\t191\t42\tein_fild10\t194\t370',
            'link\tein_fild10\t1000001\t200\t99999\tein006a\trathena\t194\t372\tein_fild07\t191\t44'])
        with tempfile.TemporaryDirectory() as folder:
            npc = Path(folder) / 'npc'
            (npc / 're').mkdir(parents=True)
            (npc / 'warps').mkdir()
            (npc / 're' / 'scripts_main.conf').write_text('npc: npc/warps/fields.txt\n// npc: npc/warps/off.txt\n')
            (npc / 'warps' / 'fields.txt').write_text(
                '//ein_fild07,1,1,0\twarp\tcommented\t1,1,ein_fild10,1,1\n'
                'ein_fild07,191,42,0\twarp\tein006\t1,1,ein_fild10,194,370\n'
                'ein_fild10,10,10,0\tscript\tGuide#x\t4_M_KAFRA,{\n\twarp "ein_fild07",1,1;\n}\n'
                'ein_fild10,194,372,0\twarp2\tein006a::u\t2,2,ein_fild07,191,44\n')
            (npc / 'warps' / 'off.txt').write_text('a,1,1,0\twarp\toff\t1,1,b,1,1\n')
            check('rathena warps read from the Renewal conf', world.rathena_warps(folder) == [
                ('ein_fild07', 191, 42, 'ein_fild10', 194, 370, 'ein006'),
                ('ein_fild10', 194, 372, 'ein_fild07', 191, 44, 'ein006a')])

    # gps-regions: a map split into rooms (s_atelier) gets a walkable region
    # on each link's source and arrival cell, so GPS never plans a walk
    # between two rooms only a warp joins.
    check('link regions are written', hasattr(world, 'parse_gat') and hasattr(world, 'link_region_rows'))
    if hasattr(world, 'parse_gat') and hasattr(world, 'link_region_rows'):
        # 6 x 3, a wall at x == 2 and at 3,0: two rooms, the left one starts
        # at cell 0, the right one at 4,0 (index 4, not 3,1 = 9).
        blocked = {(2, 0), (2, 1), (2, 2), (3, 0)}
        data = b'GRAT\x01\x02' + (6).to_bytes(4, 'little') + (3).to_bytes(4, 'little')
        for y in range(3):
            for x in range(6):
                data += bytes(16) + (1 if (x, y) in blocked else 0).to_bytes(4, 'little')
        gat = world.parse_gat(data)
        check('parse_gat reads the size', (gat.width, gat.height) == (6, 3))
        check('parse_gat skips a leading zero byte', world.parse_gat(b'\x00' + data).width == 6)
        check('region: the smallest cell index of the room',
              [world.region_of(gat, x, 1) for x in range(6)] == [0, 0, 0, 4, 4, 4])
        nav = ['map\troom\t\t0\t6\t3',
               'link\troom\t1\t200\t1\ta\t\t1\t1\troom\t4\t1',     # a warp from the left room to the right one
               'link\tother\t2\t200\t1\tb\t\t5\t5\troom\t2\t2',    # arrives on the wall: the nearest cell, 1,2
               'link\troom\t3\t200\t1\tc\t\t50\t50\tother\t1\t1',  # outside the map; no .gat for other
               'npc\troom\t4\t0\t0\tx\t\t1\t1']
        rows = world.link_region_rows(nav, {'room': gat}.get)
        check('link regions: source and arrival cells', rows == [
            'map\troom\t\t0\t6\t3',
            'link\troom\t1\t200\t1\ta\t\t1\t1\troom\t4\t1\t0\t4',
            'link\tother\t2\t200\t1\tb\t\t5\t5\troom\t2\t2\t-1\t0',
            'link\troom\t3\t200\t1\tc\t\t50\t50\tother\t1\t1\t-1\t-1',
            'npc\troom\t4\t0\t0\tx\t\t1\t1'])

    # server_cells.tsv: runs of cells that one side can walk on and the other cannot, with the server's type.
    cells = load('build_server_cells')
    check('server cells: runs of one type', cells.rows('m', 5, 2, bytes([1, 1, 1, 0, 1, 0, 1, 0, 0, 1]), bytes([1, 1, 5, 1, 0, 0, 3, 3, 3, 0])) ==
          ['map\tm\t5\t2', 'row\tm\t0\t0\t1\t1', 'row\tm\t0\t2\t2\t5', 'row\tm\t1\t0\t0\t0', 'row\tm\t1\t2\t3\t3'])
    check('server cells: nothing when both agree', cells.rows('m', 2, 1, bytes([1, 0]), bytes([0, 5])) == [])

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
