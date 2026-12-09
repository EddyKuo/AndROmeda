#!/usr/bin/env python3
"""The weather switch of the settings window (Weather::set_enabled,
docs/development/ro-client-features/weather-switch.md).

xmas (Lutie) has its own snow (weather.cpp Weather::enter_map, after
roBrowserLegacy WeatherEffect.js Weather.effects), so the map shows weather
without any server command.

offline: ro_client --map xmas --no-prefs [--no-weather]; switched with the
         control command {"cmd":"settings","weather":...} (the settings
         window is online only).
online:  skilltest2 / SkillTest2 (char_id 150009) with --no-prefs, @warp xmas
         (a town, nothing is spawned), Alt+O and a click on the settings
         window's 「天氣」 row. The character's rows are saved first and put
         back and compared at the end (report.json "restored_equal").

Online also types /weather rain while the switch is off (held, the reply
names the switch) and checks rain and snow after it is on again.

Each step: state weather ({enabled, active}) and a screenshot
(OUT/{mode}/{n}_{label}.png; Gravity's art, not for git).

  python tools/mcp/scenarios/weather_switch_case.py --mode offline --out OUT
  python tools/mcp/scenarios/weather_switch_case.py --mode online --out OUT
"""
import argparse
import base64
import json
import os
import subprocess
import sys
import time

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
from ro_client_mcp import ControlClient  # noqa: E402
from mount_case import sql, wait_until  # noqa: E402
from manual_shots_case import put_back, snapshot  # noqa: E402

MAP, CELL = "xmas", (147, 134)
# settings_window.cpp: rows 26 px from title_h (24) + 8; 「天氣」 is row 8
# (2 headings and 6 rows above it), its button at x 172..280, 20 high.
WEATHER_BUTTON = (172 + 54, 24 + 8 + 8 * 26 + 10)
SETTLE_S = 2  # a few frames after the switch (off drops the weather at once)


class Run:
    def __init__(self, client, out, window=None):
        self.c, self.out, self.window, self.n = client, out, window, 0

    def weather(self):
        return self.c.state(["weather"])["weather"]

    def shot(self, label):
        self.n += 1
        canvas = self.c.state(["canvas"])["canvas"]
        self.c.input([{"kind": "move", "x": canvas["width"] - 5, "y": canvas["height"] * 0.5}])
        time.sleep(0.5)
        data = self.c.screenshot(native=True)
        path = os.path.join(self.out, f"{self.n}_{label}.png")
        with open(path, "wb") as f:
            f.write(base64.b64decode(data["png_base64"]))
        return path

    def switch(self, on):
        if self.window:
            x, y = self.window[0] + WEATHER_BUTTON[0], self.window[1] + WEATHER_BUTTON[1]
            self.c.input([{"kind": "click", "x": x, "y": y}])
        else:
            self.c.call({"cmd": "settings", "weather": on})
        return wait_until(lambda: self.weather()["enabled"] == on, 10)


def snowing(w):
    return " snow " in f"{w['active']} "


def steps(run, checks, prefix, starts_on):
    """Start state, then off (if on) / on / off / on; snow must follow."""
    time.sleep(SETTLE_S)
    w = run.weather()
    checks[f"{prefix} start enabled={starts_on}"] = w["enabled"] == starts_on
    checks[f"{prefix} start snow={starts_on}"] = snowing(w) == starts_on
    trail = [{"step": "start", "weather": w, "shot": run.shot("start_" + ("on" if starts_on else "off"))}]
    order = [False, True, False, True] if starts_on else [True, False, True]
    for on in order:
        label = "on" if on else "off"
        checks[f"{prefix} switched {label} #{len(trail)}"] = run.switch(on)
        time.sleep(SETTLE_S)
        w = run.weather()
        checks[f"{prefix} snow={on} #{len(trail)}"] = snowing(w) == on
        trail.append({"step": label, "weather": w, "shot": run.shot(label)})
    return trail


def start(args, out, control, log_path, extra):
    command = [args.client, "--no-prefs", "--no-bgm", "--mute", "--control", control, "--control-mode", "input"]
    command += extra
    if args.mode == "offline":
        command += ["--map", MAP]
    else:
        command = command[:1] + ["--online", "--user", args.user, "--password", args.password, "--char",
                                 args.char_name] + command[1:]
    return subprocess.Popen(command, cwd=args.cwd, stdout=open(log_path, "w", encoding="utf-8"),
                            stderr=subprocess.STDOUT)


def run_offline(args, out, report):
    checks = report["checks"]
    for name, extra, starts_on in (("default", [], True), ("no-weather", ["--no-weather"], False)):
        sub = os.path.join(out, name)
        os.makedirs(sub, exist_ok=True)
        control = os.path.join(sub, "control.json")
        if os.path.exists(control):
            os.remove(control)
        proc = start(args, sub, control, os.path.join(sub, "client.log"), extra)
        try:
            client = ControlClient(control, connect_timeout=90)
            time.sleep(3)
            report[name] = steps(Run(client, sub), checks, f"offline {name}", starts_on)
        except Exception as error:
            report["errors"].append(f"offline {name}: {error!r}")
        finally:
            if proc.poll() is None:
                proc.terminate()
                proc.wait(timeout=20)


def run_online(args, out, report):
    checks = report["checks"]
    os.makedirs(out, exist_ok=True)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    proc = start(args, out, control, os.path.join(out, "client.log"), [])
    try:
        client = ControlClient(control, connect_timeout=90)
        if not wait_until(lambda: (lambda s: s.get("scene") == "online" and not s.get("loading"))(
                client.state(["scene"])), 90):
            raise RuntimeError("not in game")
        time.sleep(3)
        client.input([{"kind": "say", "text": f"@warp {MAP} {CELL[0]} {CELL[1]}"}])
        time.sleep(1.5)
        checks["online on xmas"] = wait_until(
            lambda: (lambda s: s.get("map") == MAP and not s.get("loading"))(client.state(["scene"])), 30)
        time.sleep(3)
        client.input([{"kind": "key", "key": "o", "mods": ["alt"]}])
        time.sleep(1.0)
        window = client.state(["windows"]).get("window_frames", {}).get("game_windows")
        checks["online settings window open"] = window is not None
        if window is not None:
            run = Run(client, out, window)
            report["online"] = steps(run, checks, "online", True)
            # /weather while the switch is off: held, the reply says so, and
            # it starts with the map's snow once the switch is on again.
            run.switch(False)
            time.sleep(SETTLE_S)
            client.input([{"kind": "say", "text": "/weather rain"}])
            time.sleep(2)
            w = run.weather()
            chat = client.state(["chat"]).get("chat", [])
            checks["online /weather rain held while off"] = " rain " not in f"{w['active']} "
            checks["online /weather reply names the switch"] = any("Alt+O" in str(line) for line in chat)
            run.switch(True)
            time.sleep(SETTLE_S)
            w2 = run.weather()
            checks["online rain and snow after on"] = " rain " in f"{w2['active']} " and snowing(w2)
            report["online_command"] = {"off": w, "chat": chat[-3:], "on": w2, "shot": run.shot("rain_on")}
            client.input([{"kind": "say", "text": "/weather off"}])
            time.sleep(0.5)
            client.input([{"kind": "key", "key": "o", "mods": ["alt"]}])
            time.sleep(0.6)
    except Exception as error:
        report["errors"].append(f"online: {error!r}")
    finally:
        if proc.poll() is None:
            proc.terminate()
            proc.wait(timeout=20)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--mode", choices=["offline", "online"], required=True)
    parser.add_argument("--client", default="build/ro_client/Release/ro_client.exe")
    parser.add_argument("--cwd", default=REPO_ROOT, help="the folder with assets/twro")
    parser.add_argument("--out", required=True)
    parser.add_argument("--user", default="skilltest2")
    parser.add_argument("--password", default="tester")
    parser.add_argument("--char-name", default="SkillTest2")
    parser.add_argument("--char-id", type=int, default=150009)
    args = parser.parse_args()
    args.client, args.cwd = os.path.abspath(args.client), os.path.abspath(args.cwd)
    out = os.path.abspath(args.out)
    os.makedirs(out, exist_ok=True)
    report = {"checks": {}, "errors": []}
    if args.mode == "offline":
        run_offline(args, out, report)
    else:
        cid = args.char_id
        account = sql(f"select account_id from `char` where char_id={cid}")
        if sql(f"select online from `char` where char_id={cid}") != "0":
            raise SystemExit("the character must be offline")
        snap = snapshot(cid, account)
        try:
            run_online(args, out, report)
        finally:
            wait_until(lambda: sql(f"select online from `char` where char_id={cid}") == "0", 30)
            time.sleep(3)
            put_back(cid, account, snap)
            now = snapshot(cid, account)
            report["restored_equal"] = now == snap
            if now != snap:
                report["restored_diff"] = {k: {"before": snap[k]["rows"], "after": now[k]["rows"]}
                                           for k in snap if now[k] != snap[k]}
    checks = report["checks"]
    report["passed"] = bool(checks) and all(checks.values()) and not report["errors"] and \
        report.get("restored_equal", True)
    with open(os.path.join(out, "report.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1, ensure_ascii=False)
    print(json.dumps({k: report.get(k) for k in ("errors", "restored_equal", "passed")}, ensure_ascii=False, indent=1))
    print("failed checks:", [k for k, v in checks.items() if not v])
    return 0 if report["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
