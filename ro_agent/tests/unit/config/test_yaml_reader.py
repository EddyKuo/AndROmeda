from __future__ import annotations

import pytest

from ro_agent.config.profile import Problem
from ro_agent.config.tree import places, to_data
from ro_agent.config.yaml_reader import MAX_BYTES, read_bytes


def read(text: str | bytes) -> tuple[object, list[Problem]]:
    problems: list[Problem] = []
    tree = read_bytes(text.encode() if isinstance(text, str) else text, "f.yaml", problems)
    return (to_data(tree) if tree else None), problems


def refused(text: str | bytes) -> tuple[int, int, str]:
    data, problems = read(text)
    assert data is None
    assert len(problems) == 1, [str(p) for p in problems]
    source = problems[0].source
    assert source is not None
    return source.line, source.column, problems[0].message


def test_scalars_follow_yaml_1_2() -> None:
    data, problems = read(
        'a: off\nb: yes\nc: 010\nd: 0x10\ne: 12:30\nf: 1.5\ng: true\nh: ~\ni: "501"\nj: 2026-12-23\nk: 1_000\nl: 0o17\n'
    )
    assert not problems
    assert data == {
        "a": "off", "b": "yes", "c": 10, "d": 16, "e": "12:30", "f": 1.5,
        "g": True, "h": None, "i": "501", "j": "2026-12-23", "k": "1_000", "l": 15,
    }  # fmt: skip


def test_a_file_of_comments_is_empty() -> None:
    assert read("# 全部關掉\n# mode: active\n") == ({}, [])
    assert read("") == ({}, [])


def test_windows_line_ends_keep_the_line_numbers() -> None:
    assert refused("a: 1\r\nb: 2\r\na: 3\r\n")[:2] == (3, 1)


@pytest.mark.parametrize(
    ("text", "line", "column", "part"),
    [
        ("a: 1\nb:\n  c: 1\n  c: 2\n", 4, 3, "第 3 行已經寫過"),
        ("1002: 1\n'1002': 2\n", 2, 1, "重複"),
        ("a: !!python/object:os.system x\n", 1, 4, "標籤"),
        ("a: !!str 5\n", 1, 4, "標籤"),
        ("a: 1\nb:\n", 2, 1, "後面沒有值"),
        ("a:\n  - 1\n  -\n", 3, 0, "後面沒有值"),
        ("a: *nope\n", 1, 4, "找不到「&nope」"),
        ("a: &x [1, *x]\n", 1, 11, "包住它自己"),
        ("a: &x {b: 1}\nc:\n  <<: *x\n", 3, 3, "合併"),
        ("a: 1\n---\nb: 1\n", 2, 1, "一份設定"),
        ("%YAML 1.1\n---\na: 1\n", 2, 1, "請刪掉「%」開頭的那一行"),
        ("- a\n- b\n", 1, 1, "最外層"),
        ("a: [1, 2\nb: 3\n", 2, 2, "寫法有錯"),
        ("a: 1\n\tb: 2\n", 2, 1, "Tab"),
        ("a: b: c\n", 1, 5, "冒號"),
        ("true: 1\n", 1, 1, "欄位名稱"),
        ("? [a]\n: 1\n", 1, 3, "欄位名稱"),
        ("a: 99999999999999999999\n", 1, 4, "太大"),
        ("a: 甲\x07\n", 1, 5, "字元編號 7"),
        ("a: [[[[[[[[[[[[[[[[[1]]]]]]]]]]]]]]]]]\n", 1, 19, "太深"),
    ],
)
def test_refused_at_the_exact_place(text: str, line: int, column: int, part: str) -> None:
    got_line, got_column, message = refused(text)
    assert part in message
    assert got_line == line
    if column:
        assert got_column == column


def test_every_problem_in_a_file_is_told() -> None:
    _, problems = read("a: !x 1\nb: 1\nb: 2\nc:\n")
    assert [p.source.line for p in problems if p.source] == [1, 3, 4]


def test_a_byte_order_mark_and_other_encodings_are_refused() -> None:
    assert "BOM" in refused(b"\xef\xbb\xbfa: 1\n")[2]
    assert "BOM" in refused("a: 1\n".encode("utf-16"))[2]
    line, column, message = refused("# 註解\nb: ".encode() + "怪物".encode("cp950"))
    assert (line, column) == (2, 4) and "UTF-8" in message


def test_too_big_as_a_file_and_after_expanding() -> None:
    assert "太大" in refused(b"# " + b"x" * MAX_BYTES)[2]
    laughs = "a0: &a0 [1, 1, 1, 1, 1, 1, 1, 1, 1]\n"
    laughs += "".join(f"a{i}: &a{i} [{', '.join([f'*a{i - 1}'] * 9)}]\n" for i in range(1, 9))
    line, _, message = refused(laughs)
    assert "展開後太大" in message and line <= 6


def test_a_small_alias_is_fine_and_points_at_what_was_written() -> None:
    problems: list[Problem] = []
    tree = read_bytes(b"a: &x [1, 2]\nb: *x\n", "f.yaml", problems)
    assert tree and to_data(tree) == {"a": [1, 2], "b": [1, 2]}
    where = dict(places(tree))
    assert str(where["b"]) == "f.yaml:2" and str(where["b.0"]) == "f.yaml:1"


def test_a_file_read_again_is_a_tree_of_its_own_and_mistakes_are_told_again() -> None:
    raw = b"hunting:\n  targets: [1002]\n"
    first = read_bytes(raw, "plan.yaml", [])
    assert first is not None
    first.entries.clear()
    again = read_bytes(raw, "plan.yaml", [])
    assert again is not None and to_data(again) == {"hunting": {"targets": [1002]}}
    other = read_bytes(raw, "other.yaml", [])
    assert other is not None and other.at.file == "other.yaml"
    for _ in range(2):
        problems: list[Problem] = []
        assert read_bytes(b"a: 1\na: 2\n", "plan.yaml", problems) is None
        assert len(problems) == 1
