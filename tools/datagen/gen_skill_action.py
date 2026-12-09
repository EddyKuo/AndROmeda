"""Turn roBrowserLegacy src/DB/Skills/SkillAction.js into a C++ table.

Usage: python -I tools/datagen/gen_skill_action.py ROBROWSER_SRC_DB > ro_client/src/skills/skill_action_table.inc

SkillAction[SK.X] = ... = <right side>; gives the action a unit plays when it
hits with skill X (Entity.js onEntityUseSkillToAttack). The right side is one
of
  makeAttackSkillAction('P') / makeGenericSkillAction('P'[, 'N'])
  makeSliceAttackAction('P', frame, length[, 'N'])
  false                       (no action change)
  function (entity, tick) { return { action: entity.ACTION.P, frame, ... } }
Each output line is {skill, action, frame, length, speed, play, repeat, chain,
chain_speed, then, then_ms, slice}: action is a skill_action::Name; frame,
length and speed the first object's (0: none); play / repeat its flags; chain
the ACTION.ATTACK steps at the head of the next chain (AS_SONICBLOW 8 ...)
and chain_speed the speed of those after the first; then the action after
them (none: next false) and then_ms its next.delay (-1: tick + holdDelay, 0:
none, else tick + N); slice 1 for makeSliceAttackAction, whose frame and
length only apply when DB.getAttackSlice has a slice for the job and weapon. Names SkillConst.js does not have
(SKID_BD_ROKISWEIL is SkillAction[undefined] in JS) are left out.
"""
import os
import re
import sys
from pathlib import Path

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # sibling modules, also under python -I
from build_appearance import strip_js_comments

NAMES = ["NONE", "IDLE", "WALK", "SIT", "PICKUP", "READYFIGHT", "ATTACK", "ATTACK1", "ATTACK2", "ATTACK3",
         "SKILL", "ACTION"]


def consts(path):
    # Comments first: "NAME: 12, // note" did not match the pattern.
    return {name: int(value) for name, value in re.findall(r"^\s*(\w+):\s*(-?\d+)\s*,?\s*$",
                                                          strip_comments(path.read_text(encoding="utf-8")), re.M)}


def strip_comments(text):
    # String-aware: a regex removed "//..." inside strings and kept "/*" in them.
    return strip_js_comments(text)


def braced(text, start):
    """The text from text[start] == '{' to its matching '}'; braces inside
    strings do not count."""
    depth, i, quote = 0, start, None
    while i < len(text):
        c = text[i]
        if quote:
            if c == "\\":
                i += 1
            elif c == quote:
                quote = None
        elif c in "'\"`":
            quote = c
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
        i += 1
    raise ValueError("unbalanced braces")


def field(pattern, text, what):
    """A required regex group, with a clear error instead of None[1]."""
    found = re.search(pattern, text)
    if not found:
        raise ValueError(f"no {what} in: {text[:80]!r}")
    return found[1]


def main():
    db = Path(sys.argv[1])
    sk = consts(db / "Skills" / "SkillConst.js")
    text = strip_comments((db / "Skills" / "SkillAction.js").read_text(encoding="utf-8"))
    rows = {}
    pos = 0
    head = re.compile(r"SkillAction\[(?:SK\.)?'?(\w+)'?\]\s*=\s*")
    while True:
        # Indented too: the two inside "if (SK.SH_...) { ... }" (mechanics).
        m = re.compile(r"^[ \t]*(?=SkillAction\[)", re.M).search(text, pos)
        if not m:
            break
        pos = m.end()
        names = []
        while True:
            h = head.match(text, pos)
            if not h:
                break
            names.append(h[1])
            pos = h.end()
            pos += len(text[pos:]) - len(text[pos:].lstrip())
        rest = text[pos:]
        row = None
        call = re.match(r"make(Attack|Generic|SliceAttack)SkillAction\(([^)]*)\)|make(SliceAttack)Action\(([^)]*)\)", rest)
        if call:
            kind = call[1] or call[3]
            args = [a.strip().strip("'\"") for a in (call[2] if call[2] is not None else call[4]).split(",") if a.strip()]
            action = args[0] if args else ("SKILL" if kind == "Generic" else "ATTACK")
            frame = int(args[1]) if kind == "SliceAttack" and len(args) > 1 else 0
            length = int(args[2]) if kind == "SliceAttack" and len(args) > 2 else 0
            # play true, repeat false; then READYFIGHT (attack, slice) or the
            # second argument / IDLE (generic) at tick + holdDelay.
            if kind == "Generic":
                then = args[1] if len(args) > 1 else "IDLE"
            elif kind == "SliceAttack":
                then = args[3] if len(args) > 3 else "READYFIGHT"
            else:
                then = "READYFIGHT"
            row = (action, frame, length, 0, 1, 0, 1, 0, then, -1, 1 if kind == "SliceAttack" else 0)
            pos += call.end()
        elif rest.startswith("false"):
            row = ("NONE", 0, 0, 0, 0, 0, 0, 0, "NONE", 0, 0)
            pos += 5
        elif rest.startswith("function"):
            body = braced(rest, rest.index("{"))
            pos += rest.index("{") + len(body)
            first = braced(body, body.index("return") + body[body.index("return"):].index("{"))
            # The objects of the next chain, outermost first; each one's own
            # fields are the text before its "next:".
            objects = []
            obj = first
            while True:
                own = obj.split("next:")[0]
                objects.append(own)
                nested = re.match(r"next:\s*\{", obj[len(own):])
                if not nested:
                    break
                obj = braced(obj, len(own) + nested.end() - 1)
            own = objects[0]
            action = field(r"action:\s*entity\.ACTION\.(\w+)", own, "action")
            frame = re.search(r"frame:\s*(\d+)", own)
            length = re.search(r"length:\s*(\d+)", own)
            speed = re.search(r"speed:\s*(\d+)", own)
            play = re.search(r"play:\s*(true|false)", own)
            repeat = re.search(r"repeat:\s*(true|false)", own)
            steps = [field(r"action:\s*entity\.ACTION\.(\w+)", o, "action") for o in objects]
            chain = 1
            while action == "ATTACK" and chain < len(steps) and steps[chain] == "ATTACK":
                chain += 1
            chain_speed = 0
            if chain > 1:
                found = re.search(r"speed:\s*(\d+)", objects[1])
                chain_speed = int(found[1]) if found else 0
            then, then_ms = "NONE", 0
            if chain < len(steps):
                then = steps[chain]
                delay = re.search(r"delay:\s*([^,]+),", objects[chain])
                if delay and "holdDelay" in delay[1]:
                    then_ms = -1
                elif delay:
                    then_ms = int(re.search(r"(\d+)\s*$", delay[1].strip())[1])
            row = (action, int(frame[1]) if frame else 0, int(length[1]) if length else 0,
                   int(speed[1]) if speed else 0,
                   0 if play and play[1] == "false" else 1, 1 if repeat and repeat[1] == "true" else 0,
                   chain, chain_speed, then, then_ms, 0)
        else:
            raise ValueError("unknown right side: " + rest[:60])
        for name in names:
            if name in ("DEFAULT", "DEFAULT_MONK", "DEFAULT_DORAM"):
                rows[name] = row
            elif name in sk:
                rows[sk[name]] = row
            else:
                print(f"// skipped {name}: not in SkillConst.js", file=sys.stderr)
    print("// Generated by tools/datagen/gen_skill_action.py from roBrowserLegacy src/DB/Skills/SkillAction.js:")
    print("// {skill (-1 DEFAULT, -2 DEFAULT_MONK, -3 DEFAULT_DORAM), action, frame, length, speed, play, repeat,")
    print("//  chain, chain_speed, then, then_ms (-1 tick + holdDelay, 0 none), slice}.")
    special = {"DEFAULT": -1, "DEFAULT_MONK": -2, "DEFAULT_DORAM": -3}
    for key in sorted(rows, key=lambda k: special.get(k, k) if isinstance(k, str) else k):
        action, frame, length, speed, play, repeat, chain, chain_speed, then, then_ms, slice_ = rows[key]
        skill = special[key] if isinstance(key, str) else key
        print(f"{{{skill}, Name::{action.lower()}, {frame}, {length}, {speed}, {play}, {repeat}, {chain}, "
              f"{chain_speed}, Name::{then.lower()}, {then_ms}, {slice_}}},")


if __name__ == "__main__":
    main()
