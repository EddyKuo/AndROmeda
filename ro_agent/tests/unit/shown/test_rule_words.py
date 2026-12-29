"""A rule of auto_use as a sentence of Chinese."""

from __future__ import annotations

from pathlib import Path

import pytest
from speech import faults

from ro_agent.config import rule_words
from ro_agent.config.in_force import _of_each
from ro_agent.config.models import AutoUse

#: Skills with a word or a sign that we would not write so.
NAMES = ("為您服務", "火符:炎天", "首章:信仰之力", "次章:審判者", "最終章:驅魔火焰")
PRESETS = Path(__file__).resolve().parents[3] / "presets"


def test_there_are_words_for_everything_that_can_be_written() -> None:
    assert {*rule_words.WHEN, *rule_words.DO, *rule_words.MORE} == set(AutoUse.model_fields)


@pytest.mark.parametrize(
    ("words", "told"),
    [
        ({"hp_below": "55%", "use": ["肉", "蘋果", "紅色藥草"]}, "HP 低於 55% → 用肉、蘋果或紅色藥草"),
        ({"hp_below": "55%", "use": "白色纖細藥水 #547"}, "HP 低於 55% → 用白色纖細藥水"),
        ({"hp_below": "80%", "use": "@食物", "keep_at_least": 5}, "HP 低於 80% → 用食物（每種留 5 個）"),
        (
            {"missing": "心神凝聚", "sp_above": "25%", "only_when_safe": True, "cast": "心神凝聚", "level": 3},
            "沒有「心神凝聚」的效果，SP 高於 25%，沒有怪貼身 → 放心神凝聚（第 3 級）",
        ),
        ({"sp_below": "20%", "until": "60%", "do": "坐下"}, "SP 低於 20% → 坐下（休息到 60%）"),
        ({"monsters": ["中邪的那迦", "波利"], "cast": "吸收詠唱"}, "打你的是中邪的那迦或波利 → 放吸收詠唱"),
        ({"never_use": "白色藥水"}, "不用白色藥水"),
        ({"status": ["中毒", "沉默"], "use": "綠色藥水"}, "身上有「中毒或沉默」 → 用綠色藥水"),
    ],
)
def test_a_rule_is_a_sentence(words: dict[str, object], told: str) -> None:
    assert rule_words.sentence(words) == told


def test_all_that_comes_with_the_program_is_chinese() -> None:
    jobs = sorted((PRESETS / "jobs").glob("*.yaml"))
    said = {line.said for lines in _of_each(PRESETS, jobs) for line in lines}
    assert len(said) > 100
    wrong = {text: found for text in said if (found := faults(text, NAMES))}
    assert not wrong
