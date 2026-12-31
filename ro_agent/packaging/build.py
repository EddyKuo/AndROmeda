"""Builds the plugin folder ``OUT/ro-agent`` that runs without an installed Python (262 §2).

    uv run --group package python packaging/build.py --out DIR [--zip]

--zip also makes ``OUT/ro-agent-VERSION.zip``, a whole ro-agent folder (ro_agent.home) to unpack anywhere and start.
Runs on the system it is for: PyInstaller does not build for another one.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from importlib import metadata
from pathlib import Path

from release import LIST, PLUGIN_ID, ReleaseError, files_in, install, read_list, write_list

HERE = Path(__file__).resolve().parent
PROJECT = HERE.parent
REPOSITORY = PROJECT.parent
PROGRAM = "ro_agent"
STARTER = "start-agent.cmd"
# Tools of this project that a player cannot use.
LEFT_OUT = ("ro_agent.config.catalog_build", "pytest", "mypy", "ruff", "setuptools", "tkinter")
# Part of Windows 10 and later, which never loads a copy beside the program. PyInstaller takes them from whatever
# program on the PATH of this machine has them.
_WINDOWS_FILE = re.compile(r"(?i)^(api-ms-win-.*|ucrtbase)\.dll$")
_LICENSE_FILE = re.compile(r"(?i)^(licen[cs]e|copying|notice|authors)")


def version() -> str:
    text = (PROJECT / "src/ro_agent/__init__.py").read_text(encoding="utf-8")
    found = re.search(r'^__version__ = "([^"]+)"$', text, re.MULTILINE)
    if found is None:
        raise ReleaseError("找不到 __version__")
    return found[1]


def build_program(work: Path) -> Path:
    command = [sys.executable, "-m", "PyInstaller", "--noconfirm", "--clean", "--onedir", "--console", "--noupx"]
    command += ["--name", PROGRAM, "--log-level", "WARN", "--collect-data", "ro_agent"]
    # Textual and Rich load these by name.
    command += ["--collect-submodules", "textual.widgets", "--collect-submodules", "rich._unicode_data"]
    for name in LEFT_OUT:
        command += ["--exclude-module", name]
    command += ["--distpath", str(work / "dist"), "--workpath", str(work / "build"), "--specpath", str(work)]
    # This checkout, and not the one that the environment was made for.
    paths = {**os.environ, "PYTHONPATH": str(PROJECT / "src")}
    subprocess.run([*command, str(HERE / "entry.py")], check=True, cwd=work, env=paths)
    folder = work / "dist" / PROGRAM
    for path in [path for path in folder.rglob("*.dll") if _WINDOWS_FILE.match(path.name)]:
        path.unlink()
    return folder


def runtime_packages() -> list[metadata.Distribution]:
    """What ro-agent needs to run, with all that needs in turn. Not the tools we build and test with."""
    from packaging.requirements import Requirement

    found: dict[str, metadata.Distribution] = {}
    waiting = ["ro-agent"]
    while waiting:
        name = waiting.pop()
        key = re.sub(r"[-_.]+", "-", name).lower()
        if key in found:
            continue
        found[key] = metadata.distribution(name)
        for text in found[key].requires or ():
            wanted = Requirement(text)
            if wanted.marker is None or wanted.marker.evaluate({"extra": ""}):
                waiting.append(wanted.name)
    del found["ro-agent"]
    return [found[key] for key in sorted(found)]


def licence_of(package: metadata.Distribution) -> str:
    told = package.metadata
    short = told.get("License-Expression") or told.get("License") or ""
    if short and "\n" not in short and len(short) < 80:
        return short
    names = [c.split(" :: ")[-1] for c in told.get_all("Classifier") or () if c.startswith("License ::")]
    if not names:
        raise ReleaseError(f"查不到 {package.name} 的授權，不能發行")
    return "、".join(names)


def write_licences(folder: Path) -> None:
    texts = folder / "licenses"
    texts.mkdir()
    shutil.copyfile(REPOSITORY / "LICENSE", texts / "ro-agent.txt")
    rows = [
        "RO 自動遊玩助手（ro-agent）",
        f"版本 {version()}，GPL-3.0-or-later，全文見 licenses/ro-agent.txt。",
        "原始碼和 ro_client 放在一起，在 ro_agent/ 資料夾。",
        "",
        "這個資料夾還包含下列軟體，授權全文在 licenses/：",
        "",
    ]
    python = Path(sys.base_prefix)
    text = next((p for p in (python / "LICENSE.txt", *python.glob("lib/python*/LICENSE.txt")) if p.is_file()), None)
    if text is None:
        raise ReleaseError(f"找不到 Python 的授權檔（{python}）")
    shutil.copyfile(text, texts / "Python.txt")
    # Doc/license.rst of CPython 3.12.9: uv's Python brings these libraries without their licences.
    shutil.copyfile(HERE / "licenses" / "Python-libraries.txt", texts / "Python-libraries.txt")
    rows.append(
        f"Python {sys.version.split()[0]}　PSF-2.0，內含的 OpenSSL（Apache-2.0）、libffi、expat、zlib 等函式庫"
        "列在 licenses/Python-libraries.txt"
    )
    for package in runtime_packages():
        name = package.name
        files = [file for file in package.files or () if _LICENSE_FILE.match(file.name)]
        if not files:
            raise ReleaseError(f"{name} 沒有附授權檔，不能發行")
        parts = [Path(str(package.locate_file(file))).read_text(encoding="utf-8", errors="replace") for file in files]
        (texts / f"{name}.txt").write_text("\n\n".join(parts), encoding="utf-8", newline="\n")
        rows.append(f"{name} {package.version}　{licence_of(package)}")
    installer = metadata.distribution("pyinstaller")
    parts = [
        Path(str(installer.locate_file(file))).read_text(encoding="utf-8", errors="replace")
        for file in installer.files or ()
        if _LICENSE_FILE.match(file.name)
    ]
    (texts / "PyInstaller.txt").write_text("\n\n".join(parts), encoding="utf-8", newline="\n")
    rows.append(f"PyInstaller {installer.version} 的啟動程式　GPL-2.0-or-later，附允許隨任何程式散佈的例外條款")
    rows += [
        "",
        "名稱對照表（怪物、道具、技能的編號與中文名稱）取自 rAthena 的資料表和本專案的研究資料。",
        "遊戲名稱與相關內容的權利屬於 Gravity Co., Ltd.。本程式不含遊戲的圖檔或音效。",
        "",
    ]
    (folder / "NOTICE.txt").write_text("\n".join(rows), encoding="utf-8", newline="\n")


def write_manifest(folder: Path) -> None:
    manifest = json.loads((HERE / "plugin.json").read_text(encoding="utf-8"))
    manifest["version"] = version()
    text = json.dumps(manifest, ensure_ascii=False, indent=2)
    (folder / "plugin.json").write_text(text + "\n", encoding="utf-8", newline="\n")


def write_starter(folder: Path) -> None:
    """cmd.exe needs CRLF to find its labels, however the checkout was made."""
    text = (HERE / STARTER).read_text(encoding="utf-8")
    (folder / STARTER).write_text(text, encoding="utf-8", newline="\r\n")


def build(out: Path) -> Path:
    out = out.resolve()
    target = out / PLUGIN_ID
    if target.exists():
        # Only ever replace what this script made.
        read_list(target)
    out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".ro-agent-build-", dir=out) as name:
        work = Path(name)
        folder = build_program(work)
        for data in ("presets", "schemas"):
            # The README files of these folders are for who works on them, not for players.
            shutil.copytree(PROJECT / data, folder / data, ignore=shutil.ignore_patterns("README.md"))
        if sys.platform == "win32":
            write_starter(folder)
        write_licences(folder)
        write_manifest(folder)
        write_list(folder, version())
        if target.exists():
            shutil.rmtree(target)
        shutil.move(folder, target)
    return target


def zip_home(release: Path) -> Path:
    """The release as a player gets it, beside the release."""
    with tempfile.TemporaryDirectory(prefix=".ro-agent-zip-", dir=release.parent) as name:
        install(release, Path(name) / PLUGIN_ID)
        return Path(shutil.make_archive(str(release.with_name(f"{PLUGIN_ID}-{version()}")), "zip", name, PLUGIN_ID))


def main() -> int:
    parser = argparse.ArgumentParser(description="產生 ro-agent 發行資料夾")
    parser.add_argument("--out", type=Path, required=True, help="輸出資料夾，會在裡面建立 ro-agent")
    parser.add_argument("--zip", action="store_true", help="另外做出解壓縮就能玩的 ro-agent-版本.zip")
    asked = parser.parse_args()
    try:
        target = build(asked.out)
        if asked.zip:
            print(f"壓縮檔：{zip_home(target)}")
    except ReleaseError as error:
        print(error, file=sys.stderr)
        return 1
    except subprocess.CalledProcessError as error:
        print(f"PyInstaller 失敗（{error.returncode}）", file=sys.stderr)
        return 1
    files = files_in(target)
    size = sum(path.stat().st_size for path in files.values()) / 1e6
    print(f"{target}：{len(files)} 個檔案，{size:.1f} MB，清單在 {LIST}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
