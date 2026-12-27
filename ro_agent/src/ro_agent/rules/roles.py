"""What a party member is there for, told from the job (ids: the game's job list, baby and
mounted looks included)."""

from __future__ import annotations

from typing import Final

# fmt: off
# knight, lord knight, rune knight, dragon knight, crusader, paladin, royal guard, imperial guard
_TANKS = (
    7, 13, 14, 21, 4008, 4014, 4015, 4022, 4030, 4036, 4037, 4044, 4054, 4060, 4066, 4073, 4080, 4081, 4082, 4083,
    4096, 4102, 4109, 4110, 4252, 4258, 4280, 4281, 4332, 4338,
)
# acolyte, priest, high priest, arch bishop, cardinal
_HEALERS = (
    4, 8, 4005, 4009, 4027, 4031, 4057, 4063, 4099, 4256, 4336,
)
# mage, sage, taekwon's soul linker and all that they become
_CASTERS = (
    2, 9, 16, 4003, 4010, 4017, 4025, 4032, 4039, 4049, 4055, 4061, 4067, 4074, 4097, 4103, 4227, 4240, 4242,
    4255, 4261, 4303, 4335, 4341,
)
# archer, bard, dancer, gunslinger and all that they become
_SHOOTERS = (
    3, 11, 19, 20, 24, 4004, 4012, 4020, 4021, 4026, 4034, 4042, 4043, 4056, 4062, 4068, 4069, 4075, 4076, 4084,
    4085, 4098, 4104, 4105, 4111, 4215, 4228, 4229, 4257, 4263, 4264, 4278, 4306, 4337, 4343, 4344,
)
# fmt: on

#: Acolytes heal but cannot raise anybody yet.
_ACOLYTES: Final = frozenset({4, 4005, 4027})
RAISERS: Final = frozenset(_HEALERS) - _ACOLYTES
#: Bards and dancers.
SINGERS: Final = frozenset({19, 20, 4020, 4021, 4042, 4043, 4068, 4069, 4075, 4076, 4263, 4264})
#: Whose points are better spent on the others than on hitting, once there is a party.
HELPERS: Final = frozenset(_HEALERS) | SINGERS

ROLES: Final[dict[int, str]] = {
    **dict.fromkeys(_TANKS, "tank"),
    **dict.fromkeys(_HEALERS, "healer"),
    **dict.fromkeys(_CASTERS, "magic_dps"),
    **dict.fromkeys(_SHOOTERS, "ranged_dps"),
}
#: What the settings may call them besides.
_ALIASES: Final = {
    "坦克": "tank",
    "坦": "tank",
    "補師": "healer",
    "治療": "healer",
    "魔法輸出": "magic_dps",
    "法師": "magic_dps",
    "遠程輸出": "ranged_dps",
    "遠距輸出": "ranged_dps",
    "近戰輸出": "melee_dps",
}


def role_of(job_id: int | None) -> str | None:
    """None: the job is not known. Any job not listed fights hand to hand."""
    return None if job_id is None else ROLES.get(job_id, "melee_dps")


#: As the settings and their errors name them.
KNOWN: Final = ("坦克", "補師", "魔法輸出", "遠程輸出", "近戰輸出")


def is_known(role: str) -> bool:
    return canonical(role) in set(_ALIASES.values())


def canonical(role: str) -> str:
    return _ALIASES.get(role.strip(), role.strip().casefold())
