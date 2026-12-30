"""Takes people out of a recording: names become aliases that stay the same within the file, chat and secrets go.

The same name always gets the same alias, so a rule that looks for a leader by name still finds them in a replay.
Identifiers (unit keys, maps, fingerprints) are never touched.
"""

from __future__ import annotations

import re
from collections.abc import Iterable, Mapping
from dataclasses import replace
from typing import Any

from ro_agent.config.profile import LoadedProfile
from ro_agent.engine.ports import Command
from ro_agent.engine.types import (
    BagItem,
    Decision,
    DialogState,
    Frame,
    GameEvent,
    GroundItem,
    HelperState,
    Intent,
    JsonValue,
    LoginState,
    PartyInfo,
    PetState,
    Quest,
    RefineMaterial,
    ShopCost,
    ShopRow,
    ShopState,
    SourceRef,
    Ticket,
    Unit,
    UnitKind,
)

SELF = "〔角色〕"
REMOVED = "〔已移除〕"
#: What a redacted text may hold where the original had something else.
ALIAS = re.compile(r"〔(?:角色|已移除|玩家[0-9]+)〕")

_GAME_NAMED = (UnitKind.MONSTER, UnitKind.NPC)
# Compared in lower case without "_" and "-".
_SECRET_KEYS = frozenset(
    "token accesstoken authtoken password passwd pass pin pincode secret credential credentials account accountid "
    "userid username login email cookie session authorization apikey".split()
)
_CHAT_KEYS = frozenset("text message msg chat whisper say speech".split())
_PERSON_KEYS = frozenset(
    "player playername character charactername charname sender from leader leadername member members membername "
    "owner ownername attackername killername partyname guildname".split()
)
# Settings in which the player names another plan or file, a style or a rule of their own.
# All others are names of the game.
_OWN_WORDS = frozenset({"then", "includes", "route", "build"})
_ID_KEYS = frozenset("map kind type state key fingerprint operationid ticketid".split())
_CHAT_EVENT = re.compile(r"chat|whisper|message|speech|talk", re.IGNORECASE)
_SECRET_TEXT = re.compile(
    r"(?i)((?:\b(?:[a-z]*token|password|passwd|pin(?:code)?|secret|api[_-]?key)\b|密碼|權杖|憑證)\s*[:=：＝]\s*)\S+"
)
_UNIT_KEY = re.compile(r"[0-9]+(?::[0-9]+)*")


class Redactor:
    def __init__(self, own_names: Iterable[str] = ()) -> None:
        self._own: set[str] = set()
        self._aliases: dict[str, str] = {}
        self._players = 0
        # Monster, item and skill names: left as they are even when a player's name is part of one.
        self._terms: set[str] = set()
        self._item_names: set[str] = set()
        # First character to (word, what to write instead), longest word first.
        self._words: dict[str, list[tuple[str, str]]] = {}
        for name in own_names:
            self._learn_own(name)

    # --- names ---------------------------------------------------------------------------------

    def _add_word(self, word: str, instead: str) -> None:
        words = [w for w in self._words.get(word[0], []) if w[0] != word]
        words.append((word, instead))
        words.sort(key=lambda w: -len(w[0]))
        self._words[word[0]] = words

    def _learn_own(self, name: str) -> None:
        if name and name not in self._own:
            self._own.add(name)
            self._aliases[name] = SELF
            self._add_word(name, SELF)

    def _learn_term(self, name: str) -> None:
        if name and name not in self._terms:
            self._terms.add(name)
            if name not in self._aliases:
                self._add_word(name, name)

    def person(self, name: str) -> str:
        if not name or ALIAS.fullmatch(name):
            return name
        if name not in self._aliases:
            self._players += 1
            self._aliases[name] = f"〔玩家{self._players}〕"
            self._add_word(name, self._aliases[name])
        return self._aliases[name]

    # --- text ----------------------------------------------------------------------------------

    def text(self, text: str) -> str:
        text = _SECRET_TEXT.sub(rf"\g<1>{REMOVED}", text)
        out: list[str] = []
        at = 0
        while at < len(text):
            for word, instead in self._words.get(text[at], ()):
                if text.startswith(word, at):
                    out.append(instead)
                    at += len(word)
                    break
            else:
                out.append(text[at])
                at += 1
        return "".join(out)

    def _maybe(self, text: str | None) -> str | None:
        return None if text is None else self.text(text)

    def _source(self, ref: SourceRef | None) -> SourceRef | None:
        return None if ref is None else replace(ref, file=self.own_only(ref.file))

    def own_only(self, text: str) -> str:
        """File and plan names are the player's own words: only their character's name can be in them."""
        for name in sorted(self._own, key=lambda n: (-len(n), n)):
            text = text.replace(name, SELF)
        return text

    def _settings(self, value: Any, key: str = "") -> Any:
        """One plan has one name everywhere, or a replay would not find the one that a setting asks for."""
        if isinstance(value, dict):
            own = key == "styles"  # each chapter is called what the player likes
            return {self.own_only(name) if own else name: self._settings(one, name) for name, one in value.items()}
        if isinstance(value, list):
            return [self._settings(one, key) for one in value]
        return self.own_only(value) if key in _OWN_WORDS and isinstance(value, str) else value

    def _data(self, data: Mapping[str, JsonValue], *, chat: bool = False) -> dict[str, JsonValue]:
        return {key: self._value(str(key), value, chat) for key, value in data.items()}

    def _value(self, key: str, value: JsonValue, chat: bool) -> JsonValue:
        plain = key.lower().replace("_", "").replace("-", "")
        if plain in _SECRET_KEYS or (plain in _CHAT_KEYS and value is not None):
            return REMOVED
        if isinstance(value, Mapping):
            return self._data(value, chat=chat)
        if isinstance(value, list | tuple):
            return [self._value(key, item, chat) for item in value]
        if not isinstance(value, str) or plain in _ID_KEYS:
            return value
        if plain in _PERSON_KEYS:
            return value if ":" in value and _UNIT_KEY.fullmatch(value) else self.person(value)
        if plain == "name" and value not in self._terms and value not in self._item_names:
            return self.person(value)
        if chat:
            return REMOVED
        return value if _UNIT_KEY.fullmatch(value) else self.text(value)

    # --- records -------------------------------------------------------------------------------

    def profile(self, profile: LoadedProfile) -> dict[str, Any]:
        character = profile.settings.config.character
        for name in (character.name, *character.fallback_names):
            self._learn_own(name)
        for (_, ref), entry in profile.names.entries.items():
            for term in (ref, entry.name):
                if isinstance(term, str):
                    self._learn_term(term)
        snapshot = profile.to_snapshot()
        follow = snapshot["settings"].get("config", {}).get("party_follow", {})
        if "leader_name" in follow:
            follow["leader_name"] = self.person(follow["leader_name"])
        if "protect_members" in follow:
            follow["protect_members"] = [self.person(name) for name in follow["protect_members"]]
        if party := snapshot["settings"].get("config", {}).get("party"):
            party |= {"name": self.person(party["name"]), "leader": self.person(party["leader"])}
            party["members"] = [self.person(name) for name in party["members"]]
        snapshot["settings"] = self._settings(snapshot["settings"])
        for rule in snapshot["settings"].get("config", {}).get("equip_rules", ()):
            rule["name"] = self.own_only(rule["name"])
        snapshot["name"] = self.own_only(snapshot["name"])
        if training := snapshot.get("training"):
            training["plan"] = self.own_only(training["plan"])
        for ref in snapshot["sources"].values():
            ref[0] = self.own_only(ref[0])
        return snapshot

    def command(self, command: Command) -> Command:
        return replace(command, arg=None if command.arg is None else self.own_only(command.arg))

    def frame(self, frame: Frame) -> Frame:
        if frame.self.name:
            self._learn_own(frame.self.name)
        for unit in frame.units:
            if unit.name and unit.kind in _GAME_NAMED:
                self._learn_term(unit.name)
        for skill in frame.skills:
            if skill.name:
                self._learn_term(skill.name)
        shop = () if frame.shop is None else (*frame.shop.rows, *frame.shop.sell_rows)
        stored = () if frame.storage is None else frame.storage.items
        self._item_names.update(i.name for i in (*frame.bag, *(frame.cart or ()), *stored) if i.name)
        self._item_names.update(i.name for i in frame.ground_items if i.name)
        self._item_names.update(row.name for row in shop if row.name)
        for member in frame.party or ():
            if member.is_self:
                self._learn_own(member.name)
        return replace(
            frame,
            self=replace(frame.self, name=SELF if frame.self.name else frame.self.name),
            units=tuple(self._unit(u) for u in frame.units),
            bag=self._items(frame.bag),
            ground_items=self._items(frame.ground_items),
            events=tuple(self._event(e) for e in frame.events),
            tickets=tuple(self.ticket(t) for t in frame.tickets),
            login=None if frame.login is None else self._login(frame.login),
            party=None if frame.party is None else tuple(replace(m, name=self.person(m.name)) for m in frame.party),
            party_info=None if frame.party_info is None else self._party_info(frame.party_info),
            pet=self._named(frame.pet),
            homunculus=self._named(frame.homunculus),
            mercenary=self._named(frame.mercenary),
            quests=None if frame.quests is None else tuple(self._quest(q) for q in frame.quests),
            nav=None if frame.nav is None else replace(frame.nav, message=self._maybe(frame.nav.message)),
            dialog=None if frame.dialog is None else self._dialog(frame.dialog),
            rooms=None
            if frame.rooms is None
            else tuple(replace(room, title=self.text(room.title)) for room in frame.rooms),
            shop=None if frame.shop is None else self._shop(frame.shop),
            refine=None
            if frame.refine is None
            else replace(frame.refine, materials=self._items(frame.refine.materials)),
            storage=None if frame.storage is None else replace(frame.storage, items=self._items(frame.storage.items)),
            cart=None if frame.cart is None else self._items(frame.cart),
        )

    def _items[T: (BagItem, GroundItem, ShopRow, ShopCost, RefineMaterial)](
        self, items: tuple[T, ...]
    ) -> tuple[T, ...]:
        # A forged item carries its maker's name.
        return tuple(replace(i, name=self._maybe(i.name)) for i in items)

    def _named[C: (PetState, HelperState)](self, companion: C | None) -> C | None:
        # These the player names. Unnamed ones are called what their kind is called.
        if companion is None or companion.name is None or companion.name in self._terms:
            return companion
        return replace(companion, name=self.person(companion.name))

    def _party_info(self, info: PartyInfo) -> PartyInfo:
        # The players give a party its name.
        return replace(
            info, name=self.person(info.name or "") or None, invitation=self.person(info.invitation or "") or None
        )

    def _login(self, login: LoginState) -> LoginState:
        # All characters of the account. A name that was refused can be in what the client says about it.
        slots = tuple(replace(slot, name=self.person(slot.name)) for slot in login.slots)
        servers = tuple((index, self.text(name)) for index, name in login.servers)
        return replace(login, slots=slots, servers=servers, error=self._maybe(login.error))

    def _dialog(self, dialog: DialogState) -> DialogState:
        """What an NPC says is from the game's own scripts, not chat, and rules look at it. Names in it still go."""
        options = tuple(self.text(option) for option in dialog.options)
        return replace(
            dialog,
            npc_name=self._maybe(dialog.npc_name),
            text=self.text(dialog.text),
            options=options,
            server_text=self.text(dialog.server_text),
            server_options=tuple(self.text(option) for option in dialog.server_options),
        )

    def _shop(self, shop: ShopState) -> ShopState:
        rows = tuple(replace(row, cost=self._items(row.cost)) for row in shop.rows)
        sell_rows = tuple(replace(row, cost=self._items(row.cost)) for row in shop.sell_rows)
        return replace(shop, rows=self._items(rows), sell_rows=self._items(sell_rows))

    def _quest(self, quest: Quest) -> Quest:
        objectives = tuple(replace(one, name=self._maybe(one.name)) for one in quest.objectives)
        return replace(quest, title=self._maybe(quest.title), objectives=objectives)

    def _unit(self, unit: Unit) -> Unit:
        if unit.name is None or unit.kind in _GAME_NAMED:
            return unit
        return replace(unit, name=self.person(unit.name))

    def _event(self, event: GameEvent) -> GameEvent:
        return replace(event, data=self._data(event.data, chat=bool(_CHAT_EVENT.search(event.type))))

    def ticket(self, ticket: Ticket) -> Ticket:
        return replace(
            ticket, args=self._data(ticket.args), reason=self._maybe(ticket.reason), result=self._data(ticket.result)
        )

    def intent(self, intent: Intent) -> Intent:
        return replace(
            intent,
            args=self._data(intent.args),
            label=self.text(intent.label),
            reason=self.text(intent.reason),
            source=self._source(intent.source),
        )

    def decision(self, decision: Decision) -> Decision:
        return replace(
            decision,
            intent=None if decision.intent is None else self.intent(decision.intent),
            reason=self.text(decision.reason),
            # As in the command that comes of it and in the settings.
            profile=None if decision.profile is None else self.own_only(decision.profile),
            skipped=tuple(
                replace(s, label=self.text(s.label), reason=self.text(s.reason), source=self._source(s.source))
                for s in decision.skipped
            ),
        )
