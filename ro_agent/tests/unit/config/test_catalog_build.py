"""The reader of the project's tables, on small tables of the same form."""

from __future__ import annotations

from pathlib import Path

import pytest

from ro_agent.config import catalog_build
from ro_agent.config.catalog import JsonCatalog

FILES = {
    "dist/skill_list.tsv": (
        "job\tjob_name\tid\taegis\tname\tmax\tkind\ttarget\n"
        "3\tArcher\t45\tAC_CONCENTRATION\t心神凝聚\t10\tactive\tSelf\n"
        "11\tHunter\t45\tAC_CONCENTRATION\t心神凝聚\t10\tactive\tSelf\n"
    ),
    "dist/twro_text.tsv": "mob\t1002\t波利\nmob\t1725\t波利\nmob\t1063\t瘋兔\nmsg\t1\t波利\n",
    "dist/ui_partials.tsv": (
        "item\t501\t0\t紅色藥水\nitem\t9501\t0\t紅色藥水\nitem\t2301\t0\t棉襯衫\nitem\t2302\t1\t棉襯衫\n"
    ),
    "rathena/db/re/skill_db.yml": (
        "Body:\n  - Id: 45 # kept\n    Name: AC_CONCENTRATION\n    Status: Concentrate\n    Flags:\n      Id: 9\n"
    ),
    "rathena/db/re/status.yml": "Body:\n  - Status: CONCENTRATE\n    Icon: EFST_CONCENTRATION\n",
    "rathena/db/re/mob_db.yml": "Body:\n  - Id: 1002\n    AegisName: PORING\n  - Id: 1063\n    AegisName: LUNATIC\n",
    "rathena/db/re/item_db_usable.yml": "Body:\n  - Id: 501\n    AegisName: Red_Potion\n",
    "rathena/db/re/item_db_equip.yml": "Body:\n",
    "rathena/db/re/item_db_etc.yml": "Body:\n",
    "rathena/db/map_index.txt": "//index\nprt_fild08 7\nprt_maze03\n",
    "rathena/src/map/status.hpp": (
        "enum efst_type : int16{\n/// @x\n\tEFST_BLANK = -1,\n\tEFST_PROVOKE = 0, // first\n\tEFST_ENDURE,\n"
        "\tEFST_CONCENTRATION = 3,\n\tEFST_LAST,\n};\n"
    ),
    "presets/control/monsters.yaml": 'ignore_list: [瘋兔, "6001..6046"]\n',
    "presets/jobs/a.yaml": "buffs:\n  - skill: 心神凝聚\n    when_status_missing: [心神凝聚]\n",
}


@pytest.fixture
def tables(tmp_path: Path) -> Path:
    for name, text in FILES.items():
        path = tmp_path / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
    return tmp_path


def test_a_small_catalog(tables: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(catalog_build, "STATES", {})
    data, complaints = catalog_build.build(tables / "dist", tables / "rathena", tables / "presets")
    assert complaints == []
    assert [r[0] for r in data["domains"]["monster"]["rows"]] == [1063]
    # The example of 265 is always there, both items of it.
    assert [r[0] for r in data["domains"]["item"]["rows"]] == [2301, 2302]
    catalog = JsonCatalog(data)
    assert catalog.resolve("status", ["心神凝聚", "EFST_CONCENTRATION"])[0].id == 3
    assert catalog_build.skill_jobs(tables / "dist", data, tables / "presets") == {"45": ["active", [3, 11]]}


def test_enum_values_are_counted_like_a_compiler_does(tables: Path) -> None:
    assert catalog_build.status_numbers(tables / "rathena") == {
        "EFST_BLANK": -1, "EFST_PROVOKE": 0, "EFST_ENDURE": 1, "EFST_CONCENTRATION": 3, "EFST_LAST": 4,
    }  # fmt: skip


def test_an_unknown_name_in_a_preset_is_told(tables: Path, monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(catalog_build, "STATES", {})
    (tables / "presets/control/monsters.yaml").write_text("ignore_list: [波利, 噬人植物]\n", encoding="utf-8")
    _, complaints = catalog_build.build(tables / "dist", tables / "rathena", tables / "presets")
    (complaint,) = complaints  # 波利 means every monster of that name
    assert "control/monsters.yaml:1: monster 噬人植物: not_found" in complaint


def test_the_packaged_catalog_has_real_numbers(demo: JsonCatalog) -> None:
    known = {
        ("skill", "二連矢"): 46,
        ("skill", "毀滅風暴"): 5330,
        ("skill", "箭雨風暴"): 2233,
        ("item", "紅色藥水"): 501,
        ("monster", "瘋兔"): 1063,
        ("status", "加速術"): 12,
        ("status", "EFST_BLESSING"): 10,
    }
    for (domain, name), id_ in known.items():
        assert demo.resolve(domain, [name])[0].id == id_, name
    assert demo.version.startswith("demo-")


def test_an_item_that_no_server_has_makes_no_name_doubtful(tables: Path) -> None:
    rows = catalog_build.items(tables / "dist", tables / "rathena")
    assert [row.id for row in rows] == [501, 2301, 2302]
