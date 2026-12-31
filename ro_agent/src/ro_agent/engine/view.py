"""What the console and the in-game panel show. Built by the controller; the screens only read it."""

from __future__ import annotations

from collections.abc import Mapping
from dataclasses import dataclass, field

from ro_agent.config.plan_name import plan_of
from ro_agent.engine.play import Play, SettingRow
from ro_agent.engine.types import (
    ActionKind,
    Decision,
    Epochs,
    Mode,
    PartyMember,
    RunState,
    SelfState,
    SourceKind,
    SourceRef,
    Ticket,
    TicketState,
    Unit,
)


@dataclass(frozen=True, slots=True)
class Deed:
    """What a line of the log says of one action, for a screen that puts all lines about it into one."""

    label: str
    kind: ActionKind
    # Empty: not handed over (yet).
    operation: str = ""
    state: TicketState | None = None
    # Why it is done, or why it failed.
    why: str = ""
    # Observe mode: it would do this.
    advice: bool = False


@dataclass(frozen=True, slots=True)
class LogLine:
    at_ms: int
    # "狀態", "決策", "動作", "設定", "事件", "錯誤"
    category: str
    text: str
    deed: Deed | None = None


@dataclass(frozen=True, slots=True)
class RunStats:
    active_ms: int = 0
    kills: int = 0
    deaths: int = 0
    base_exp_gained: int | None = None
    job_exp_gained: int | None = None
    # None: too little data to tell.
    base_exp_per_hour: int | None = None
    zeny_spent: int = 0
    # Item id to amount, confirmed only.
    items_used: dict[int, int] = field(default_factory=dict)
    job_exp_per_hour: int | None = None


@dataclass(frozen=True, slots=True)
class ConfigDiff:
    path: str
    old: str | None
    new: str | None
    source: SourceRef | None = None
    # The path for people (config.titles).
    text: str = ""


@dataclass(frozen=True, slots=True)
class LiveStatus:
    """What only a run on a real client has to tell."""

    # Where the way from the login screen into the map stands; None: in the map.
    login: str | None = None
    # It went no further: the player has to go on by hand.
    login_stopped: bool = False
    # Permissions the settings need and the player has not given.
    missing_permissions: tuple[str, ...] = ()
    # Names that mean something else in the game than in the tables that come with the program.
    name_differences: tuple[str, ...] = ()
    # What is open or under way besides fighting, as the game shows it. DashboardView.errand knows better if set.
    errand: str | None = None
    # None: not known.
    party: tuple[PartyMember, ...] | None = None
    # Statistics or recording that cannot be kept, for people.
    keeping: str | None = None


@dataclass(frozen=True, slots=True)
class DashboardView:
    source: SourceKind
    mode: Mode
    run_state: RunState
    # Why it is in that state, for people.
    state_reason: str
    # The whole name, by which the settings are loaded; on a step of a route it is no plan of a list (``chosen``).
    profile_name: str
    scenario: str | None = None
    # What it is called for a player.
    scenario_text: str = ""
    # The same of the settings (LoadedProfile.title); empty: ``profile_name`` says it.
    profile_text: str = ""
    connected: bool = False
    # "無", "持有", "等待授權"
    lease: str = "無"
    # None: no frame yet.
    data_age_ms: int | None = None
    self: SelfState = field(default_factory=SelfState)
    # How many of the equipped ammunition are in the bag; None: not known.
    ammo_count: int | None = None
    target: Unit | None = None
    decision: Decision | None = None
    stats: RunStats = field(default_factory=RunStats)
    open_tickets: tuple[Ticket, ...] = ()
    recent_tickets: tuple[Ticket, ...] = ()
    epochs: Epochs = field(default_factory=Epochs)
    frame_index: int | None = None
    # Newest last, bounded.
    log: tuple[LogLine, ...] = ()
    # The last reload: what changed, or why it was refused (the old settings stay).
    config_diff: tuple[ConfigDiff, ...] = ()
    config_errors: tuple[str, ...] = ()
    config_warnings: tuple[str, ...] = ()
    # New settings are read and right, but wait for something; None: nothing waits.
    config_held: str | None = None
    # What only the player can do something about (Skipped.loud), as long as it holds.
    to_do: tuple[str, ...] = ()
    # Not running just now, but it will go on by itself.
    coming_back: bool = False
    # What the planner is in the middle of besides fighting, in its own words; None: nothing, or it does not run.
    errand: str | None = None
    item_names: Mapping[int, str] = field(default_factory=dict)
    # None: not a live run.
    live: LiveStatus | None = None
    # The round, at most once a second; None: nothing seen yet.
    play: Play | None = None
    # All of the settings in use; the same tuple until they change.
    settings: tuple[SettingRow, ...] = ()

    @property
    def plan(self) -> str:
        """The settings in use, for people."""
        return self.profile_text or self.profile_name

    @property
    def chosen(self) -> str:
        """The plan in use as the player calls it and finds it in the lists, whatever step of its route is on."""
        return plan_of(self.profile_name)

    @property
    def hands(self) -> str:
        """Who moves the character."""
        return {"持有": "程式", "等待授權": "你自己，等你允許"}.get(self.lease, "你自己")
