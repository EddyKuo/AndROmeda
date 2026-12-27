from __future__ import annotations

from ro_agent.app import Options, make_loader
from ro_agent.config.listing import setting_rows


def test_every_setting_with_its_place_and_meaning() -> None:
    profile = make_loader(Options()).load("瞬移找怪")
    rows = {row.path: row for row in setting_rows(profile)}
    chosen = rows["lock_map", "map"]
    assert chosen.value == "moc_fild01" and chosen.about.startswith("練功地圖的代號")
    assert chosen.source is not None and chosen.source.file.endswith("瞬移找怪.yaml")
    # Rules are called by what they are about, each value with its own line.
    (path,) = (path for path in rows if path[0] == "attack_skills" and "二連矢" in path[1] and path[2] == "sp_above")
    assert rows[path].source is not None and rows[path].value == "20%"
    # Built in: no place, but there.
    assert any(row.source is None for row in rows.values())
    assert all(row.value for row in rows.values())


def test_one_value_per_setting() -> None:
    rows = setting_rows(make_loader(Options()).load("新手練功"))
    assert len({row.path for row in rows}) == len(rows)
