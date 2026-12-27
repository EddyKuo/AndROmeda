"""What is put away before somebody who does not let us in with a full bag."""

from types import SimpleNamespace
from typing import Any

from ro_agent.behavior.job_quest import bare
from ro_agent.config.job_quests import Bare
from ro_agent.engine.types import BagItem

SWORD, RUNES, HERBS = 1163, 12389, 511


def test_the_runes_that_no_storage_takes_stay_with_us() -> None:
    """Seen live at the second try of the last trial of the Rune Knights: the server says nothing at all to who wants to
    store them, and the agent asked for ever."""
    bag = [
        BagItem(1, SWORD, 1, "a", unit_weight=250, equipped=True, equip_slots=2),
        BagItem(2, RUNES, 30, "b", unit_weight=1),
        BagItem(3, HERBS, 100, "c", unit_weight=3),
    ]
    town = SimpleNamespace(undressed=[])
    s: Any = SimpleNamespace(
        frame=SimpleNamespace(bag=bag), me=SimpleNamespace(weight=580), memory=SimpleNamespace(town=town)
    )
    assert [item.item_id for item in bare._too_much(s, Bare(hands=True, weight=390), None)] == [HERBS]
    s.me.weight = 420
    assert bare._too_much(s, Bare(hands=True, weight=390), None) == []
