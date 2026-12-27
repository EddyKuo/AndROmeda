"""On the way somewhere with something at our heels: stand and fight it, or go on."""

from __future__ import annotations

# So long do we fight on the way without one of them falling; then we go on for as long, and so in turn. Seen live: an
# arch bishop with no weapon to speak of healed what they did to him 156 times before a hole in the ice, and a cardinal
# ran circles round a trilobite for four minutes while the party fought behind the next door.
STAND_SEC = 20.0


def stand(since: int | None, now: int, last_kill_ms: int | None, sec: float = STAND_SEC) -> tuple[bool, int]:
    """Whether to fight now, and since when we are at it (to be given again; None: it has just begun). ``sec``:
    lock_map.fight_on_the_way_sec, 0 to go on in any case."""
    begun = max(now if since is None else since, last_kill_ms or 0)
    if now - begun >= 2 * sec * 1000:
        begun = now
    return now - begun < sec * 1000, begun
