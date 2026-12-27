"""Value types of the YAML files (265 §4, §6.2)."""

from __future__ import annotations

import re
from dataclasses import dataclass
from typing import Annotated, Any

from pydantic import Field, GetCoreSchemaHandler, GetJsonSchemaHandler
from pydantic.json_schema import JsonSchemaValue
from pydantic_core import CoreSchema, core_schema

PERCENT = r"^(100|[1-9]?[0-9])%$"


@dataclass(frozen=True, slots=True)
class Amount:
    """``55%`` of a maximum, or a fixed number. Comparisons are exact integers and give None when not known."""

    value: int
    percent: bool = False

    def __str__(self) -> str:
        return f"{self.value}%" if self.percent else str(self.value)

    @classmethod
    def parse(cls, raw: object) -> Amount:
        if isinstance(raw, Amount):
            return raw
        if isinstance(raw, int) and not isinstance(raw, bool):
            if raw < 0:
                raise ValueError("不可小於 0")
            return cls(int(raw))
        if isinstance(raw, str) and re.fullmatch(PERCENT, raw):
            return cls(int(raw[:-1]), True)
        raise ValueError("要寫成 0% 到 100% 的百分比（例如 55%），或 0 以上的整數")

    def below(self, current: int | None, maximum: int | None) -> bool | None:
        """current is strictly below this."""
        if current is None:
            return None
        if not self.percent:
            return current < self.value
        return None if not maximum else current * 100 < self.value * maximum

    def above(self, current: int | None, maximum: int | None) -> bool | None:
        """current is strictly above this."""
        if current is None:
            return None
        if not self.percent:
            return current > self.value
        return None if not maximum else current * 100 > self.value * maximum

    def reserve(self, maximum: int | None) -> int | None:
        """How much must be left, a percentage rounded up."""
        if not self.percent:
            return self.value
        return None if not maximum else -(-self.value * maximum // 100)

    @classmethod
    def __get_pydantic_core_schema__(cls, source: Any, handler: GetCoreSchemaHandler) -> CoreSchema:
        return core_schema.no_info_plain_validator_function(
            cls.parse,
            serialization=core_schema.plain_serializer_function_ser_schema(lambda a: str(a) if a.percent else a.value),
        )

    @classmethod
    def __get_pydantic_json_schema__(cls, schema: CoreSchema, handler: GetJsonSchemaHandler) -> JsonSchemaValue:
        return {
            "anyOf": [
                {"type": "integer", "minimum": 0},
                {"type": "string", "pattern": PERCENT},
            ]
        }


@dataclass(frozen=True, slots=True)
class Domain:
    """Marks a field that holds a name to look up: item, monster, skill, status or map (266 §8)."""

    name: str


# A Traditional Chinese name, an Aegis name, a number, "名稱 #2302"; monsters also "6001..6046" and "@others".
Name = Annotated[str, Field(min_length=1)]
ItemRef = Annotated[int | Name, Domain("item")]
MonsterRef = Annotated[int | Name, Domain("monster")]
SkillRef = Annotated[int | Name, Domain("skill")]
StatusRef = Annotated[int | Name, Domain("status")]
MapRef = Annotated[Name, Domain("map")]
Ref = int | str
