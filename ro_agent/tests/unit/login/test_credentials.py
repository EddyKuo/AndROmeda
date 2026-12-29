from __future__ import annotations

from pathlib import Path
from typing import Any

import pytest

from ro_agent.config.credentials import Credentials, load_credentials, without_secrets
from ro_agent.config.profile import ConfigError

SHARED = 'user: "shared"\npassword: "p1"\npin: "0012"\n'


def write(folder: Path, text: str) -> None:
    folder.mkdir(parents=True, exist_ok=True)
    (folder / "secrets.local.yaml").write_text(text, encoding="utf-8")


def test_the_profiles_file_beats_the_shared_one_and_the_environment_beats_both(tmp_path: Path) -> None:
    assert load_credentials(tmp_path, None, {}) == Credentials()
    write(tmp_path, SHARED)
    assert load_credentials(tmp_path, "弓手", {}) == Credentials("shared", "p1", "0012")
    write(tmp_path / "profiles/弓手", 'user: "own"\npassword: "p2"\n')
    # Whole: a password must not be paired with the PIN of another account.
    assert load_credentials(tmp_path, "弓手", {}) == Credentials("own", "p2")
    environment = {"RO_AGENT_PASSWORD": "p3", "RO_AGENT_PIN": "", "RO_AGENT_SERVER": "ro"}
    assert load_credentials(tmp_path, "弓手", environment) == Credentials("own", "p3", None, "ro")
    assert load_credentials(None, None, environment) == Credentials(None, "p3", None, "ro")


def test_another_account_in_the_environment_gets_nothing_that_belongs_to_the_one_in_the_file(tmp_path: Path) -> None:
    write(tmp_path, SHARED + 'server: "ro"\n')
    book_file = tmp_path / "設定.yaml"
    book_file.write_text(f"account: {{ {SHARED.strip().replace(chr(10), ', ')}, server: 'ro' }}\n", encoding="utf-8")
    for place in ({"config_dir": tmp_path}, {"config_dir": None, "book_file": book_file}):

        def load(place: dict[str, Any] = place, **given: str) -> Credentials:
            return load_credentials(**place, profile=None, environment=given)

        assert load(RO_AGENT_USER="second", RO_AGENT_PASSWORD="p2") == Credentials("second", "p2", None, "ro")
        assert load(RO_AGENT_USER="second") == Credentials("second", None, None, "ro")
        assert load(RO_AGENT_USER="second", RO_AGENT_PIN="0001") == Credentials("second", None, "0001", "ro")
        # The same one, and one that is not named.
        assert load(RO_AGENT_USER="shared") == Credentials("shared", "p1", "0012", "ro")
        assert load(RO_AGENT_PASSWORD="p2") == Credentials("shared", "p2", "0012", "ro")


def test_a_file_that_names_nobody_goes_with_the_account_in_the_environment(tmp_path: Path) -> None:
    write(tmp_path, 'password: "p1"\n')
    assert load_credentials(tmp_path, None, {"RO_AGENT_USER": "me"}) == Credentials("me", "p1")


@pytest.mark.parametrize(
    "text",
    [
        "user: x\npin: 0012\n",
        "user: x\npassword: 98765\n",
        "password: !hunter2\n",
        "password: *hunter2\n",
        "password: hunter2: x\n",
        'password: "hunter2\n',
        "password: [hunter2]\n",
        "hunter2\n",
        "passwort: hunter2\n",
    ],
)
def test_a_wrong_file_is_refused_without_quoting_it(tmp_path: Path, text: str) -> None:
    write(tmp_path, text)
    with pytest.raises(ConfigError) as error:
        load_credentials(tmp_path, None, {})
    said = str(error.value)
    assert "secrets.local.yaml 第 " in said
    for secret in ("hunter2", "98765", "0012", "12"):
        assert secret not in said


def test_programs_we_start_do_not_get_the_account() -> None:
    environment = {"PATH": "x", "ro_agent_password": "p", "RO_AGENT_USER": "u", "RO_AGENT_PIN": "1"}
    assert without_secrets(environment) == {"PATH": "x"}
