from __future__ import annotations

from pathlib import Path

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
