"""Measures what 266 §12 asks for: round trips, snapshot cost, frame times, CPU and memory. README.md has the command.

It opens ro_client by itself, once for each case, in a folder of its own for settings. In every case the same character
stands on the same cell among the same monsters, which neither move nor hit back:

    off       --no-plugins, the character stands still
    off-fight --no-plugins, the character hits a monster
    observe   ro-agent connected, only looking
    active    ro-agent plays: it hits a monster
    observe-closed  as observe, with ro-agent's window in the game closed (not run unless asked for)

What a plugin costs is observe against off, and active against off-fight. Everything else on the computer shows in the
numbers as well, so the load is written down beside them, and with --rounds the cases take turns.
"""

from __future__ import annotations

import argparse
import asyncio
import contextlib
import csv
import json
import os
import platform
import socket
import statistics
import subprocess
import sys
import time
import urllib.request
from collections.abc import Callable, Iterable, Sequence
from pathlib import Path
from typing import Any

import psutil

HERE = Path(__file__).resolve().parent
REPOSITORY = HERE.parents[2]
sys.path.insert(0, str(REPOSITORY / "tools" / "mcp"))

from ro_client_mcp import ControlClient, ControlError  # noqa: E402

CASES = ("off", "off-fight", "observe", "active", "observe-closed")
FIGHTS = ("off-fight", "active")
WITH_AGENT = ("observe", "active", "observe-closed")
# Where a panel first opens (plugin_ui_window.cpp): its cross, in the client's own pixels.
PANEL_CROSS = (331, 162)
PLUGIN = "ro-agent"
# HP 2,000,000,000, does not move and does not hit back (rAthena mob_db: the dummies of the test room).
DUMMY = 21064
PROFILE = "measure"
CONFIG = """\
mode: active
includes: [jobs/novice_basic.yaml]
character: {{ name: "{character}" }}
goal: {{ max_minutes: 600, max_deaths: 0 }}
lock_map:
  map: {map}
  center: [{x}, {y}]
  radius: [9, 9]
  waypoints: [[{x}, {y}]]
  retreat_point: [{x}, {y}]
  max_hostiles: 0
sit_auto: {{ enabled: false }}
teleport_auto: {{ enabled: false }}
loot: {{ mode: none }}
recovery_items: []
"""
MONSTERS = "rules: {{ {monster}: {{ policy: attack }} }}\n"


class Failed(Exception):
    """For the person at the keyboard."""


# --- numbers -----------------------------------------------------------------------------------


def percentile(ordered: Sequence[float], share: float) -> float:
    """Of a sorted list: the value that ``share`` of them do not exceed."""
    return ordered[min(len(ordered) - 1, max(0, int(-(-share * len(ordered) // 1)) - 1))]


def spread(values: Iterable[float]) -> dict[str, float]:
    ordered = sorted(values)
    if not ordered:
        return {"n": 0}
    found = {f"p{share}": round(percentile(ordered, share / 100), 3) for share in (25, 50, 95, 99)}
    return {"n": len(ordered), "mean": round(statistics.fmean(ordered), 3), **found, "max": round(ordered[-1], 3)}


def shown(found: dict[str, float]) -> str:
    return " / ".join(f"{found[key]:g}" for key in ("p50", "p95", "p99")) if found.get("n") else "－"


def graphics_card() -> float | None:
    """How busy it is in percent, for all programs together. None without NVIDIA's own tool."""
    command = ["nvidia-smi", "--query-gpu=utilization.gpu", "--format=csv,noheader,nounits"]
    try:
        told = subprocess.run(command, capture_output=True, text=True, timeout=5, check=True).stdout
        return float(told.splitlines()[0])
    except (OSError, ValueError, IndexError, subprocess.SubprocessError):
        return None


# --- the test server ---------------------------------------------------------------------------


class Server:
    """The MCP tools of a ro_server that is for tests. The file holds its address and a token, which stays in here."""

    def __init__(self, file: Path) -> None:
        told = {key.lower(): value for key, value in json.loads(file.read_text(encoding="utf-8-sig")).items()}
        tokens = {key.lower(): value for key, value in (told.get("tokens") or {}).items()}
        found = tokens.get("control") or next((v for k, v in told.items() if "control" in k), None)
        if not told.get("url") or not found:
            raise Failed(f"{file} 沒有 server 的位址或 control token")
        self._url, self._token, self._session = told["url"], found, ""
        self._ask("initialize", protocolVersion="2025-03-26", capabilities={}, clientInfo={"name": "m", "version": "1"})

    def _ask(self, method: str, **params: Any) -> Any:
        head = {
            "Content-Type": "application/json",
            "Accept": "application/json, text/event-stream",
            "Authorization": f"Bearer {self._token}",
        }
        if self._session:
            head["Mcp-Session-Id"] = self._session
        body = json.dumps({"jsonrpc": "2.0", "id": 1, "method": method, "params": params}).encode()
        with urllib.request.urlopen(urllib.request.Request(self._url, body, head), timeout=20) as reply:
            self._session = reply.headers.get("Mcp-Session-Id") or self._session
            text = reply.read().decode()
        data = [line[5:] for line in text.splitlines() if line.startswith("data:")]
        return json.loads(data[-1] if data else text)["result"]

    def tool(self, name: str, **arguments: Any) -> Any:
        """Its answer, or Failed."""
        text = "".join(
            part.get("text", "") for part in self._ask("tools/call", name=name, arguments=arguments)["content"]
        )
        try:
            answer = json.loads(text)
        except ValueError:
            raise Failed(f"server 的 {name} 失敗：{text[:200]}") from None
        if answer.get("code") != "Ok":
            raise Failed(f"server 的 {name} 失敗：{answer.get('code')}")
        return answer.get("value")


# --- one case ----------------------------------------------------------------------------------


class Load:
    """CPU and memory of the two programs and of the whole computer, taken every two seconds."""

    def __init__(self, programs: dict[str, psutil.Process]) -> None:
        self._programs = programs
        self._begun = {name: self._seconds(p) for name, p in programs.items()}
        self._from = time.monotonic()
        self.memory: dict[str, list[float]] = {name: [] for name in programs}
        self.computer: list[float] = []
        self.graphics: list[float] = []
        psutil.cpu_percent()

    @staticmethod
    def _tree(program: psutil.Process) -> list[psutil.Process]:
        # uv and the starter of a packaged program are small parents of the one that does the work.
        with contextlib.suppress(psutil.Error):
            return [program, *program.children(recursive=True)]
        return []

    def _seconds(self, program: psutil.Process) -> float:
        total = 0.0
        for part in self._tree(program):
            with contextlib.suppress(psutil.Error):
                total += sum(part.cpu_times()[:2])
        return total

    def look(self) -> None:
        self.computer.append(psutil.cpu_percent())
        if (busy := graphics_card()) is not None:
            self.graphics.append(busy)
        for name, program in self._programs.items():
            total = 0
            for part in self._tree(program):
                with contextlib.suppress(psutil.Error):
                    total += part.memory_info().rss
            self.memory[name].append(total / 1e6)

    def told(self) -> dict[str, Any]:
        lasted = time.monotonic() - self._from
        cores = {name: (self._seconds(p) - self._begun[name]) / lasted for name, p in self._programs.items()}
        return {
            "computer_cpu_percent": spread(self.computer),
            "graphics_card_percent": spread(self.graphics),
            "programs": {
                name: {
                    "cpu_percent_of_one_core": round(share * 100, 1),
                    "memory_mb": round(statistics.fmean(self.memory[name]), 1),
                    "memory_mb_max": round(max(self.memory[name]), 1),
                }
                for name, share in cores.items()
            },
        }


def until(what: str, seconds: float, look: Callable[[], Any]) -> Any:
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        with contextlib.suppress(ControlError, OSError, ValueError, KeyError):
            if found := look():
                return found
        time.sleep(0.5)
    raise Failed(f"等不到：{what}")


def ended(process: subprocess.Popen[bytes]) -> bool:
    """Asked to close like a player would; by force only when that does not help."""
    if process.poll() is None:
        if sys.platform == "win32":
            subprocess.run(["taskkill", "/PID", str(process.pid)], capture_output=True, check=False)
        else:
            process.terminate()
        with contextlib.suppress(subprocess.TimeoutExpired):
            process.wait(20)
    if process.poll() is None:
        process.kill()
        process.wait(10)
        return False
    return True


class Bench:
    def __init__(self, asked: argparse.Namespace) -> None:
        self.asked, self.out = asked, asked.out.resolve()
        self.data = self.out / "client-data"
        self.config = self.out / "agent-config"
        self.server = Server(asked.server_info)
        self.host, _, self.port = asked.server.rpartition(":")
        self._write_settings()

    def _write_settings(self) -> None:
        asked, folder = self.asked, self.config / "profiles" / PROFILE
        folder.mkdir(parents=True, exist_ok=True)
        self.data.mkdir(parents=True, exist_ok=True)
        x, y = asked.cell
        text = CONFIG.format(character=asked.character, map=asked.map, x=x, y=y)
        (folder / "config.yaml").write_text(text, encoding="utf-8")
        (folder / "monsters.yaml").write_text(MONSTERS.format(monster=asked.monster), encoding="utf-8")
        manifest = json.loads((asked.client_dir / "plugins" / PLUGIN / "plugin.json").read_text(encoding="utf-8"))
        # Only for this folder, which no game of the player's reads. Nothing may be spent.
        rights = [name for name in (*manifest["permissions"], *manifest["optional_permissions"]) if "shop" not in name]
        settings = {
            "version": 1,
            "granted": {PLUGIN: rights},
            "limits": {"maxPerPurchase": 0, "maxTotal": 0, "minZenyLeft": 0},
            "spent": {},
        }
        (self.data / "preferences.plugins.json").write_text(json.dumps(settings), encoding="utf-8")

    def _open_game(self, case: str, name: str, control: Path, connect: Path) -> subprocess.Popen[bytes]:
        asked = self.asked
        command = [str(asked.client_dir / "ro_client.exe"), "--online", "--host", self.host, "--port", self.port]
        command += ["--user", asked.user, "--password", os.environ["RO_MEASURE_PASSWORD"], "--char", asked.character]
        command += ["--mute", "--control", str(control), "--frame-log", str(self.out / f"{name}-frames.csv")]
        if case in WITH_AGENT:
            command += ["--plugin-dir", str(asked.client_dir / "plugins"), "--plugin", PLUGIN]
            command += ["--plugin-attach", str(connect), "--plugin-allow-active", PLUGIN]
        else:
            command.append("--no-plugins")
        command += [str(path) for path in asked.assets]
        # The client finds its tables from the folder it runs in.
        with (self.out / f"{name}-client.log").open("wb") as log:
            environment = os.environ | {"RO_CLIENT_DATA_DIR": str(self.data)}
            return subprocess.Popen(command, cwd=asked.work_dir, env=environment, stdout=log, stderr=log)

    def _open_agent(self, case: str, name: str, connect: Path) -> subprocess.Popen[bytes]:
        command = [sys.executable, str(HERE / "measured_agent.py"), str(self.out / f"{name}-ipc.csv")]
        command += ["--connect", str(connect), "--headless", "--config-dir", str(self.config), "--profile", PROFILE]
        if case != "active":
            command.append("--observe")
        environment = os.environ | {"RO_CLIENT_DATA_DIR": str(self.data), "PYTHONUTF8": "1"}
        with (self.out / f"{name}-agent.log").open("wb") as log:
            return subprocess.Popen(command, env=environment, stdout=log, stderr=log)

    def _place(self) -> None:
        asked, (x, y) = self.asked, self.asked.cell
        self.server.tool("warp", player=asked.character, map=asked.map, x=x, y=y)
        there = {(unit["x"], unit["y"]) for unit in self.server.tool("get_monsters", map=asked.map) or []}
        # One on every second cell, from beside the character outwards, so that nobody has to walk for a fight.
        cells = [(x + dx, y + dy) for dx in range(-7, 8, 2) for dy in range(-7, 8, 2)]
        cells.sort(key=lambda cell: (max(abs(cell[0] - x), abs(cell[1] - y)), cell))
        for cell in cells[: asked.monsters]:
            if cell not in there:
                monster = str(asked.monster)
                self.server.tool("spawn_monster", map=asked.map, monster=monster, x=cell[0], y=cell[1])

    def run(self, case: str, name: str) -> dict[str, Any]:
        control, connect = self.out / f"{name}-control.json", self.out / f"{name}.connect"
        for left in (control, connect):
            left.unlink(missing_ok=True)
        game = self._open_game(case, name, control, connect)
        agent: subprocess.Popen[bytes] | None = None
        try:
            until("遊戲視窗", 90, lambda: control.exists() and control.stat().st_size > 0)
            client = ControlClient(str(control))
            until("角色進入地圖", 120, lambda: client.call({"cmd": "state"}).get("hero"))
            time.sleep(3)
            self._place()
            monsters = until("怪物出現", 60, lambda: self._units(client))
            programs = {"client": psutil.Process(game.pid)}
            if case in WITH_AGENT:
                until("連線檔", 30, connect.exists)
                agent = self._open_agent(case, name, connect)
                programs["agent"] = psutil.Process(agent.pid)
                time.sleep(8)
            if case == "active":
                self._type(client, "/agent start")
            if case == "observe-closed":
                x, y = PANEL_CROSS
                client.call({"cmd": "input", "actions": [{"kind": "click", "x": x, "y": y, "clicks": 1}]})
            print(f"{name}：{len(monsters)} 個單位在畫面上，暖機 {self.asked.warm_up} 秒", flush=True)
            self._pass(case, client, self.asked.warm_up, None)
            load, from_wall = Load(programs), time.time()
            first = self._rows(name)
            self._pass(case, client, self.asked.seconds, load)
            last, to_wall, told = self._rows(name), time.time(), load.told()
            self._picture(client, name)
            for title, process in (("遊戲", game), ("ro-agent", agent)):
                if process is not None and process.poll() is not None:
                    raise Failed(f"{name}：{title}中途結束（{process.returncode}），看 {self.out}")
            if case == "active" and not self._plays(name):
                raise Failed(f"{name}：ro-agent 沒有在操作，看 {self.out / f'{name}-agent.log'}")
        finally:
            closed = ended(game)
            if agent is not None:
                with contextlib.suppress(subprocess.TimeoutExpired):
                    agent.wait(20)
                if agent.poll() is None:
                    agent.kill()
        return {
            "case": case,
            "name": name,
            "closed_normally": closed,
            **told,
            "frames": self._frames(name, first, last),
            "ipc": self._ipc(name, from_wall, to_wall),
        }

    @staticmethod
    def _type(client: ControlClient, text: str) -> None:
        client.call({"cmd": "input", "actions": [{"kind": "say", "text": text}]})

    @staticmethod
    def _units(client: ControlClient) -> list[dict[str, Any]]:
        return [unit for unit in client.call({"cmd": "state"}).get("units", []) if unit.get("kind") == "monster"]

    def _pass(self, case: str, client: ControlClient, seconds: float, load: Load | None) -> None:
        end, look, click = time.monotonic() + seconds, 0.0, 0.0
        while (now := time.monotonic()) < end:
            if load is not None and now >= look:
                look = now + 2
                load.look()
            if case == "off-fight" and now >= click:
                click = now + 1.5
                self._hit(client)
            time.sleep(0.1)

    def _hit(self, client: ControlClient) -> None:
        def middle(unit: dict[str, Any]) -> tuple[float, float]:
            left, top, right, bottom = unit["box"]
            return (left + right) / 2, (top + bottom) / 2

        x, y = self.asked.cell
        near = sorted(self._units(client), key=lambda unit: max(abs(unit["cell"][0] - x), abs(unit["cell"][1] - y)))
        for unit in near[:1]:
            at = middle(unit)
            with contextlib.suppress(ControlError):
                client.call({"cmd": "input", "actions": [{"kind": "click", "x": at[0], "y": at[1], "clicks": 1}]})

    def _picture(self, client: ControlClient, name: str) -> None:
        import base64

        told = client.call({"cmd": "screenshot"})
        for key in ("png", "data", "png_base64"):
            if key in told:
                (self.out / f"{name}.png").write_bytes(base64.b64decode(told[key]))

    # --- reading what the two programs wrote -----------------------------------------------------

    def _rows(self, name: str) -> int:
        with (self.out / f"{name}-frames.csv").open("rb") as file:
            return sum(1 for _ in file)

    def _plays(self, name: str) -> bool:
        with (self.out / f"{name}-ipc.csv").open(encoding="utf-8") as file:
            return sum(",action.submit," in line for line in file) > 0

    def _frames(self, name: str, first: int, last: int) -> dict[str, Any]:
        with (self.out / f"{name}-frames.csv").open(encoding="utf-8", newline="") as file:
            rows = [row for number, row in enumerate(csv.DictReader(file), 2) if first < number < last]
        frame = [float(row["frame_ms"]) for row in rows]
        asked = [row for row in rows if int(row["snapshots"])]
        each = [(float(row["snapshot_ms"]), int(row["snapshot_bytes"])) for row in asked]
        return {
            "seconds": round(sum(frame) / 1000, 1),
            "fps": round(1000 * len(frame) / sum(frame), 1),
            "monsters": spread(int(row["monsters"]) for row in rows),
            "frame_ms": spread(frame),
            "work_ms": spread(float(row["work_ms"]) for row in rows),
            "plugins_ms": spread(float(row["plugins_ms"]) for row in rows),
            "frames_over_16.7_ms_percent": round(100 * sum(ms > 16.7 for ms in frame) / len(frame), 2),
            "snapshot_ms": spread(ms for ms, _ in each),
            "snapshot_bytes": spread(size for _, size in each),
            "snapshots_per_second": round(len(asked) / (sum(frame) / 1000), 1),
        }

    def _ipc(self, name: str, from_wall: float, to_wall: float) -> dict[str, Any]:
        path = self.out / f"{name}-ipc.csv"
        if not path.exists():
            return {}
        found: dict[str, list[float]] = {}
        with path.open(encoding="utf-8", newline="") as file:
            for row in csv.DictReader(file):
                if from_wall <= float(row["at"]) <= to_wall:
                    found.setdefault(row["cmd"], []).append(float(row["ms"]))
        return {cmd: spread(values) for cmd, values in sorted(found.items())}


# --- the bare round trip -----------------------------------------------------------------------


def bare(program: Path, times: int = 5000) -> dict[str, Any]:
    """Against the client's own IPC server, without a game: nothing waits for a frame."""
    from ro_agent.ipc.client import IpcClient

    echo = subprocess.Popen([str(program), "--echo"], stdin=subprocess.PIPE, stdout=subprocess.PIPE)
    assert echo.stdin is not None and echo.stdout is not None
    try:
        port = int(echo.stdout.readline())

        async def with_our_client() -> list[float]:
            client = await IpcClient.open(port)
            client._reading = asyncio.create_task(client._read())
            found = []
            for _ in range(times):
                begun = time.perf_counter()
                await client._exchange({"cmd": "profile.status", "params": {}}, 5.0)
                found.append((time.perf_counter() - begun) * 1000)
            await client.close()
            return found

        def with_a_socket() -> list[float]:
            found = []
            with socket.create_connection(("127.0.0.1", port)) as link:
                link.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                for number in range(1, times + 1):
                    line = b'{"id":%d,"cmd":"profile.status","params":{}}\n' % number
                    begun = time.perf_counter()
                    link.sendall(line)
                    while not link.recv(4096).endswith(b"\n"):
                        pass
                    found.append((time.perf_counter() - begun) * 1000)
            return found

        return {"socket": spread(with_a_socket()), "ro_agent": spread(asyncio.run(with_our_client()))}
    finally:
        echo.stdin.close()
        echo.wait(10)


# --- all of it ---------------------------------------------------------------------------------


def computer() -> dict[str, Any]:
    names = [name for p in psutil.process_iter(["name"]) if (name := p.info["name"])]
    busy = {n: names.count(n) for n in ("ro_client.exe", "ro_agent.exe", "cl.exe", "python.exe") if n in names}
    return {
        "system": platform.platform(),
        "cores": psutil.cpu_count(),
        "memory_gb": round(psutil.virtual_memory().total / 1e9),
        "cpu_percent_before": psutil.cpu_percent(3),
        "graphics_card_percent_before": graphics_card(),
        "running_before": busy,
    }


def report(found: dict[str, Any]) -> str:
    before = found["computer"]
    rows = [
        f"量測時間 {found['at']}，{before['cores']} 個執行緒，開始前整台電腦 CPU {before['cpu_percent_before']:g}%、"
        f"顯示卡 {before['graphics_card_percent_before']}%，"
        f"同時在跑：{before['running_before']}",
        "",
        "| 案例 | FPS | 影格 ms p50 / p95 / p99 | 不含等螢幕 ms | 同左 p25 | 外掛宿主 ms（平均） | 超過 16.7 ms | 怪 "
        "| 電腦 CPU／顯示卡 % |",
        "| --- | --- | --- | --- | --- | --- | --- | --- | --- |",
    ]
    for run in found["runs"]:
        f = run["frames"]
        rows.append(
            f"| {run['name']} | {f['fps']} | {shown(f['frame_ms'])} | {shown(f['work_ms'])} "
            f"| {f['work_ms']['p25']:g} | {shown(f['plugins_ms'])}（{f['plugins_ms']['mean']:g}） "
            f"| {f['frames_over_16.7_ms_percent']}% | {f['monsters']['p50']:g} "
            f"| {run['computer_cpu_percent']['mean']:g}／{run['graphics_card_percent'].get('mean', '－')} |"
        )
    rows += [
        "",
        "| 案例 | 快照 ms p50 / p95 / p99 | 位元組 | 每秒次數 | 來回 ms（probe） | 送出操作的來回 ms |",
        "| --- | --- | --- | --- | --- | --- |",
    ]
    for run in found["runs"]:
        if run["ipc"]:
            f, ipc = run["frames"], run["ipc"]
            rows.append(
                f"| {run['name']} | {shown(f['snapshot_ms'])} | {shown(f['snapshot_bytes'])} "
                f"| {f['snapshots_per_second']} | {shown(ipc.get('probe', {}))} "
                f"| {shown(ipc.get('action.submit', {}))} |"
            )
    rows += ["", "| 案例 | 程式 | CPU（單一核心的 %） | 記憶體 MB 平均／最大 |", "| --- | --- | --- | --- |"]
    for run in found["runs"]:
        for name, told in run["programs"].items():
            rows.append(
                f"| {run['name']} | {name} | {told['cpu_percent_of_one_core']} "
                f"| {told['memory_mb']}／{told['memory_mb_max']} |"
            )
    if bare_trip := found.get("bare"):
        rows += [
            "",
            f"不經過遊戲的來回（p50 / p95 / p99 ms）：純 socket {shown(bare_trip['socket'])}，"
            f"ro-agent 的連線程式 {shown(bare_trip['ro_agent'])}",
        ]
    return "\n".join(rows) + "\n"


def main() -> int:
    parser = argparse.ArgumentParser(description="量測 266 §12 的效能數字")
    parser.add_argument("--server", default="127.0.0.1:7910", help="測試 server 的位址")
    parser.add_argument("--server-info", type=Path, help="測試 server 的 mcp.json（位址和 control token）")
    parser.add_argument("--user", help="測試帳號，密碼放環境變數 RO_MEASURE_PASSWORD")
    parser.add_argument("--character", help="已經建好的角色")
    parser.add_argument("--client-dir", type=Path, default=REPOSITORY / "dist", help="有 ro_client.exe 和 plugins/")
    parser.add_argument("--work-dir", type=Path, default=REPOSITORY, help="遊戲的工作目錄（有 assets/）")
    parser.add_argument("--assets", nargs="+", default=["assets/twro/data0.grf", "assets/twro/data.grf"])
    parser.add_argument("--echo", type=Path, default=REPOSITORY / "build/ro_client/Release/ro_plugin_ipc_test.exe")
    parser.add_argument("--map", default="ordeal_1-2")
    parser.add_argument("--cell", type=int, nargs=2, default=(150, 150))
    parser.add_argument("--monster", type=int, default=DUMMY)
    parser.add_argument("--monsters", type=int, default=40)
    parser.add_argument("--cases", nargs="+", choices=CASES, default=CASES[:4])
    parser.add_argument("--seconds", type=int, default=180, help="每個案例、每一輪量幾秒")
    parser.add_argument("--warm-up", type=int, default=20)
    parser.add_argument("--rounds", type=int, default=1)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--bare-only", action="store_true", help="只量不經過遊戲的來回")
    asked = parser.parse_args()
    asked.out.mkdir(parents=True, exist_ok=True)
    found: dict[str, Any] = {"at": time.strftime("%Y-%m-%d %H:%M"), "computer": computer(), "runs": []}
    try:
        if asked.echo.is_file():
            found["bare"] = bare(asked.echo)
        if not asked.bare_only:
            if not (asked.server_info and asked.user and asked.character and "RO_MEASURE_PASSWORD" in os.environ):
                raise Failed("需要 --server-info、--user、--character 和環境變數 RO_MEASURE_PASSWORD")
            bench = Bench(asked)
            for number in range(1, asked.rounds + 1):
                for case in asked.cases:
                    found["runs"].append(bench.run(case, f"{case}-{number}"))
    except Failed as error:
        print(error, file=sys.stderr)
        return 1
    finally:
        (asked.out / "result.json").write_text(json.dumps(found, ensure_ascii=False, indent=1), encoding="utf-8")
        text = report(found)
        (asked.out / "result.md").write_text(text, encoding="utf-8")
        print(text)
    return 0


if __name__ == "__main__":
    if isinstance(sys.stdout, __import__("io").TextIOWrapper):
        sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
