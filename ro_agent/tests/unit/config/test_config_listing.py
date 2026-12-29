from __future__ import annotations

from dataclasses import replace

from ro_agent.app import Options, make_loader
from ro_agent.config.listing import setting_rows
from ro_agent.config.profile import Resolved
from ro_agent.sources.mock_town import demo_profile


def test_every_setting_with_its_place_and_meaning() -> None:
    profile = make_loader(Options()).load("瞬移找怪")
    rows = {row.path: row for row in setting_rows(profile)}
    chosen = rows["練功地圖（lock_map）", "地圖（map）"]
    assert chosen.value == "moc_fild01（蘇克拉特沙漠）" and chosen.about.startswith("練功地圖的代號")
    assert chosen.source is not None and chosen.source.file.endswith("瞬移找怪.yaml")
    # Rules are called by what they are about, each value with its own line.
    (path,) = (path for path in rows if "attack_skills" in path[0] and "二連矢" in path[1] and "sp_above" in path[2])
    assert rows[path].source is not None and rows[path].value == "20%"
    # Built in: no place, but there.
    assert any(row.source is None for row in rows.values())
    assert all(row.value for row in rows.values())


def test_one_value_per_setting() -> None:
    rows = setting_rows(make_loader(Options()).load("新手練功"))
    assert len({row.path for row in rows}) == len(rows)


def test_a_state_that_is_written_as_its_code_has_its_name_beside_it() -> None:
    made = demo_profile(buffs=[{"skill": "風之步", "when_status_missing": ["EFST_SKY_ENCHANT", "EFST_NO_SUCH"]}])
    names = replace(made.names, entries={("status", "EFST_SKY_ENCHANT"): Resolved("resolved", 1392, "天機合一")})
    rows = setting_rows(replace(made, names=names))
    (told,) = (row.value for row in rows if row.path[0].startswith("輔助技能") and "EFST" in row.value)
    assert told == "[天機合一（EFST_SKY_ENCHANT）, EFST_NO_SUCH]"
