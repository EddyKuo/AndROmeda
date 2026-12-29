#!/usr/bin/env python3
"""twro_text_parts.py finds what a script says by a detour. CTest ro_text_parts_selftest.

The boards in front of dungeons hand 276 sentences to a function whose answer
goes into a number, and announcements in an instance have a command of their
own: neither was looked at, so both stayed English while the tool said 0.
"""

import os
import sys
import tempfile

import twro_text_parts as parts

SCRIPT = r'''
prontera,1,1,1	script	Board	100,{
	.@board = callfunc( "F_Board",
		1005, "Familiar", "A bat that bites the unaware.",
		1097, "Ant Egg", "It will hatch a giant ant." );
	set .@answer, callsub(S_Ask, "Would you like some tea?");
	if (callfunc("F_Agree", "Do you agree to the terms?") == 1) end;
	instance_announce 0, "Guards: The enemy is too strong!", bc_map, "0xFFFF00";
	instance_announce(0, "Guards: " + .@who$ + " ran away!", bc_map, "0xFFFF00");
	callsub( S_Cancel, .@quest, .@name$, "This mission is to ^4d4dffcollect "+ .@s$[2] +"^000000 at the fortress in "+ .@f$ +"." );
	switch(rand(2)) {
		case 1: .@items$ = "2 Shiny Leaflets:1 Golden Fruit"; break;
	}
	select(.@items$);
	setarray .@menu$[0],"To the east","To the west";
	.@pick = select(.@menu$[0],.@menu$[1]);
	callfunc "F_Shop","Do you need a room for tonight?",.@price;
	mes (Sex == SEX_MALE ? "What a handsome fellow!" : "What a charming lady!");
	instance_warpall "1@tower",10,10;
	donpcevent "Board Helper::OnStart";
	.@map$ = "1@tower map";
	input .@guess$;
	if (.@guess$ == "Bruspetti" || .@guess$ != "Freya's Spring") end;
	if (compare(.@guess$,"crusader") && .@map$ == "1@tower map" && .@guess$ == "4772961") end;
	setarray .@rune$[0],"Ehwaz","This red spiral is...";
	setarray .@wishes$[0],"Power","Speed";
	set .@song$,"Brrbrr";
	.@spell$ = "Mother the door won't open!";
	.@other$ = "Nobody types this";
	if (.@guess$ == .@rune$[0] || compare(.@guess$,.@wishes$[.@i]) || .@guess$ == .@song$) end;
	if (compare(.@spell$,.@guess$) || .@guess$ == strcharinfo(0)) end;
	end;
}
'''
WANTED = ["A bat that bites the unaware.", "It will hatch a giant ant.", "Ant Egg", "Would you like some tea?",
          "Do you agree to the terms?", "Guards: The enemy is too strong!", "Guards: {*} ran away!",
          "This mission is to ^4d4dffcollect {*}^000000 at the fortress in {*}.", "2 Shiny Leaflets", "1 Golden Fruit",
          "To the east", "To the west", "Do you need a room for tonight?", "What a handsome fellow!", "What a charming lady!"]
UNWANTED = ["F_Board", "F_Agree", "F_Shop", "1@tower", "0xFFFF00", "Board Helper::OnStart", "1@tower map"]


def main() -> int:
    with tempfile.TemporaryDirectory() as folder:
        path = os.path.join(folder, "board.txt")
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(SCRIPT)
        answers = parts.typed_answers(path)
        found = {text for _, text, _, _ in parts.scan(path)} | {text for _, text in parts.direct(path)}
    bad = [f"not found: {t}" for t in WANTED if t not in found] + [f"no text at all: {t}" for t in UNWANTED if t in found]
    if answers != ["Bruspetti", "Freya's Spring", "crusader", "Ehwaz", "Power", "Speed", "Brrbrr", "Mother the door won't open!"]:
        bad.append(f"typed answers: {answers}")
    print("\n".join(bad) or f"{len(WANTED)} texts found, {len(UNWANTED)} names left out: OK")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
