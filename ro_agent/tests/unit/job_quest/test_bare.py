"""What is put away before somebody who does not let us in with a full bag."""

from types import SimpleNamespace
from typing import Any

import pytest

from ro_agent.behavior.job_quest import bare
from ro_agent.behavior.job_quest.state import QuestMemory
from ro_agent.behavior.situation import Hold
from ro_agent.config.job_quests import Bare
from ro_agent.engine.types import BagItem, StorageState

SWORD, RUNES, HERBS = 1163, 12389, 511


def test_the_runes_that_no_storage_takes_stay_with_us() -> None:
    """Seen live at the second try of the last trial of the Rune Knights: the server says nothing at all to who wants to
    store them, and the agent asked for ever."""
    bag = [
        BagItem(1, SWORD, 1, "a", unit_weight=250, equipped=True, worn_in=2),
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


@pytest.mark.parametrize(
    "told", [Bare(bottles=0, kafra=("alberta", 113, 60)), Bare(weight=100, kafra=("alberta", 113, 60))]
)
def test_who_is_hurt_drinks_before_the_storage_is_opened(monkeypatch: pytest.MonkeyPatch, told: Bare) -> None:
    """Seen live: with the storage open the server refused every bottle, and the agent asked for ever."""
    potion, there = BagItem(1, HERBS, 20, "a", unit_weight=150), StorageState(True, "personal", 0, 600, ())
    monkeypatch.setattr(bare, "_potion", lambda s: potion)
    monkeypatch.setattr(bare, "_drink", lambda s, item, name: "drinks")
    monkeypatch.setattr(bare.goods, "to_sell", lambda s: [])
    monkeypatch.setattr(bare.goods, "name_of", lambda s, item: "藥草")
    monkeypatch.setattr(bare.travel, "to_npc", lambda *args: Hold("walks to the storage"))
    monkeypatch.setattr(bare.errands, "opened", lambda s, trip, beside: there)
    step: Any = SimpleNamespace(do="talk", bare=told, npcs=())
    settings = SimpleNamespace(config=SimpleNamespace(town_service=SimpleNamespace(auto_storage=False)))

    def does(hp: int, store: StorageState | None) -> Any:
        s: Any = SimpleNamespace(
            now=0,
            me=SimpleNamespace(hp=hp, max_hp=100, weight=3_000),
            frame=SimpleNamespace(bag=[potion], storage=store),
            memory=SimpleNamespace(town=SimpleNamespace(talk=None, undressed=[], failed=lambda kind: 0)),
            config=SimpleNamespace(town_service=SimpleNamespace(storage_npc=None)),
            profile=SimpleNamespace(denied={}, settings=settings, sources={}, path_of=lambda *parts: ".".join(parts)),
            waiting=lambda *kinds: None,
            intent=lambda *args: "stores",
        )
        return bare.strip(s, QuestMemory(), step, "遊俠")

    assert does(40, None) == "drinks" and does(40, there) == "stores"
    assert does(100, None) == Hold("walks to the storage")


def test_a_bottle_that_is_refused_again_and_again_goes_into_the_storage() -> None:
    """Seen live: 935 times in two minutes, for the server takes none beside an open window. Each refusal is waited for,
    and after a few in a row the bottle is a thing like any other."""
    potion = BagItem(1, HERBS, 20, "a", unit_weight=150)
    refused: dict[str, Any] = {"why": None, "times": 0}
    s: Any = SimpleNamespace(
        now=0,
        frame=SimpleNamespace(bag=[potion]),
        profile=SimpleNamespace(names=SimpleNamespace(id=lambda *args: HERBS)),
        config=SimpleNamespace(recovery_items=[SimpleNamespace(hp_below=1, item=str(HERBS))]),
        memory=SimpleNamespace(why_suspended=lambda what: refused["why"], refused_times=lambda what: refused["times"]),
        waiting=lambda *kinds: None,
        use=lambda *args: "drinks",
        label=lambda *args: "藥草",
    )
    assert bare._drink(s, potion, "遊俠") == "drinks" and bare.has_potion(s)
    refused.update(why="剛被拒絕（伺服器拒絕）", times=1)
    held = bare._drink(s, potion, "遊俠")
    assert isinstance(held, Hold) and "剛被拒絕" in held.reason and bare.has_potion(s)
    refused.update(times=bare.MOST_REFUSED)
    assert not bare.has_potion(s)
