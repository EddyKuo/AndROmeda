#!/usr/bin/env python3
"""Self-test of tools/datagen/build_map_npcs.py on a small made-up rathena tree
(no game data needed): file list order with npc: / delnpc: / import:, the
import root read first, NPC and warp rows, duplicates, hidden classes and
floating NPCs left out, NPCs that hide themselves in OnInit, script warps,
boss_monster rows with the mob_db name.

  python tools/testing/test_build_map_npcs.py
"""
from __future__ import annotations

import importlib.util
import os
import sys
import tempfile
from pathlib import Path

DATAGEN = Path(__file__).resolve().parents[1] / 'datagen'
sys.dont_write_bytecode = True

failures = 0


def check(title: str, ok: bool) -> None:
    global failures
    failures += not ok
    print(f'{"ok" if ok else "FAIL"}: {title}')


def write(root: Path, rel: str, text: str) -> None:
    path = root / rel
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(text.encode('utf-8'))


NPC_HPP = """
enum e_job_types
{
	NPC_RANGE1_START = 44,
	JT_WARPNPC,
	JT_1_ETC_01,
	JT_HIDDEN_NPC = 111,
	JT_4_F_KAFRA1 = 112,
	JT_4_M_KAFRA,
	JT_HIDDEN_WARP_NPC = 139,
	JT_INVISIBLE = 32767,
	JT_FAKENPC = -1
};
"""

MAIN_CONF = """// comment
npc: npc/a.txt
npc: npc/gone.txt
import: npc/more.conf
delnpc: npc/gone.txt
"""

A_TXT = """/* a block comment
prontera,1,1,0	script	Commented	4_M_KAFRA,{ end; }
*/
prontera,150,150,4	script	Kafra Employee#k1::KafraA	4_F_KAFRA1,{
	mes "Hello";	// prontera,9,9,0	script	Inner	113,{
	close;
}
-	script	Floating#f	-1,{
	end;
}
prontera,10,20,0	duplicate(Floating#f)	Copy#c	4_M_KAFRA
prontera,11,21,0	duplicate(KafraA)	Kafra Two#k2	112
prontera,5,5,0	script	#hidden	111,{ end; }
prontera,6,6,0	script	#hiddenwarp	HIDDEN_WARP_NPC,{ end; }
prontera,30,30,0	warp	prt001	1,1,prt_fild08,170,375
prontera,31,31,0	duplicate(prt001)	prt001b	1,1
prontera,40,40,0	script	door#d	WARPNPC,1,1,{
OnTouch:
	warp "prt_in",50,60;
	end;
}
prontera,41,41,0	script	door2#d	45,1,1,{
OnTouch:
	end;
}
prontera,50,50,0	script	Later#l	4_M_KAFRA,{
	end;
OnInit:
	disablenpc strnpcinfo(0);
	end;
}
prontera,51,51,0	duplicate(Later#l)	Later copy#l2	4_M_KAFRA
prontera,52,52,0	script	Shown#s	4_M_KAFRA,{
	end;
OnInit:
	disablenpc "Someone Else";
	end;
}
prontera,60,60,0	shop	Tool Dealer#t	4_M_KAFRA,501:-1
prt_maze03,0,0	boss_monster	Baphomet	1039,1,7200000,600000,1
prt_maze03,0,0	monster	Baphomet Jr.	1101,5,0,0,0
"""

MORE_CONF = """npc: npc/b.txt
"""

B_TXT = """geffen,100,100,2	script	Guide	113,{ end; }
"""

GONE_TXT = """geffen,1,1,2	script	Gone	113,{ end; }
"""

TEST_TXT = """prontera,150,186,4	script	Input Tester	113,{ end; }
"""

MOB_DB = """Body:
  - Id: 1039
    AegisName: BAPHOMET
    Name: Baphomet
  - Id: 1101
    AegisName: BAPHOMET_
    Name: Baphomet Jr.
"""


def main() -> int:
    spec = importlib.util.spec_from_file_location('build_map_npcs', DATAGEN / 'build_map_npcs.py')
    gen = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(gen)

    with tempfile.TemporaryDirectory() as tmp:
        rathena = Path(tmp) / 'rathena'
        write(rathena, 'src/map/npc.hpp', NPC_HPP)
        write(rathena, 'npc/re/scripts_main.conf', MAIN_CONF)
        write(rathena, 'npc/a.txt', A_TXT)
        write(rathena, 'npc/b.txt', B_TXT)
        write(rathena, 'npc/gone.txt', GONE_TXT)
        write(rathena, 'npc/more.conf', MORE_CONF)
        write(rathena, 'db/re/mob_db.yml', MOB_DB)
        imp = Path(tmp) / 'import'
        write(imp, 'npc/test.conf', 'npc: ../server/test.txt\n')
        write(Path(tmp), 'server/test.txt', TEST_TXT)

        constants = gen.npc_constants(str(rathena))
        check('constants drop JT_', constants.get('4_M_KAFRA') == 113 and constants.get('WARPNPC') == 45)
        check('constants count on from the last value', constants.get('1_ETC_01') == 46)

        files = gen.npc_files(str(rathena), str(imp))
        names = [os.path.basename(f) for f in files]
        check('import root first, then scripts_main.conf; delnpc removes', names == ['test.txt', 'a.txt', 'b.txt'])

        npcs, warps, bosses = gen.collect(files, constants)
        lines = gen.rows(npcs, warps, bosses, gen.mob_names(str(rathena), {c for _, c in bosses}))
        rows = set(lines)
        check('import NPC listed', 'npc\tprontera\t150\t186\t113\tInput Tester' in rows)
        check('script NPC with a constant sprite, name without ::unique',
              'npc\tprontera\t150\t150\t112\tKafra Employee#k1' in rows)
        check('comment and script body lines are not NPCs',
              not any('Commented' in l or 'Inner' in l for l in lines))
        check('floating NPC left out', not any('Floating' in l for l in lines))
        check('duplicate of a floating script placed', 'npc\tprontera\t10\t20\t113\tCopy#c' in rows)
        check('duplicate found by unique name', 'npc\tprontera\t11\t21\t112\tKafra Two#k2' in rows)
        check('hidden classes left out', not any('#hidden' in l for l in lines))
        check('warp with destination', 'warp\tprontera\t30\t30\tprt_fild08\t170\t375\tprt001\t1\t1' in rows)
        check('duplicated warp leads where the source leads',
              'warp\tprontera\t31\t31\tprt_fild08\t170\t375\tprt001b\t1\t1' in rows)
        check('script warp takes its warp call', 'warp\tprontera\t40\t40\tprt_in\t50\t60\tdoor#d\t1\t1' in rows)
        check('script warp without a warp call has no destination', 'warp\tprontera\t41\t41\t\t0\t0\tdoor2#d\t1\t1' in rows)
        check('NPC hidden in OnInit left out with its duplicate', not any('Later' in l for l in lines))
        check('disablenpc of another NPC keeps this one', 'npc\tprontera\t52\t52\t113\tShown#s' in rows)
        check('shop listed', 'npc\tprontera\t60\t60\t113\tTool Dealer#t' in rows)
        check('file from another conf', 'npc\tgeffen\t100\t100\t113\tGuide' in rows)
        check('deleted file left out', not any('Gone' in l for l in lines))
        check('boss_monster row with mob_db name', 'boss\tprt_maze03\t1039\tBaphomet' in rows)
        check('plain monster is no boss', not any(l.startswith('boss') and '1101' in l for l in lines))
    print(f'{failures} failure(s)')
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
