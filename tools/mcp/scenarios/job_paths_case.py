#!/usr/bin/env python3
"""Plays the job paths with the real client and photographs every NPC on the way.

The steps are those of ro_server/tools/gate/npc_walks/job_paths.json, which ro_diff walk plays without a client
(docs/2-dev/23-story/238-job-paths.md). Here ro_client plays them: the NPC is clicked, the dialog answered with the
keyboard, and the window read back through --control. GM commands, quest progress and queued rand values go through the
server MCP. What a player does with the bag (!equip, !use, !unequip) is sent as the packet the client would send.

  python tools/mcp/scenarios/job_paths_case.py --client <dir with ro_client.exe> --work F:/tmp/jobshots \\
      [--shards 6] [--only path-cardinal,path-biolo] [--port-base 9400] [--steps N]

Each shard is a throw-away ro_server (npc_coverage.py Server) and one client at a time; each path has its own new
character. WORK/<path>/ gets NNN_<kind>.jpg and steps.jsonl (one line per dialog page: text, options, answer, picture),
WORK/results.json the outcome. Nothing is read from or written to a server that is already running.
"""
import argparse
import base64
import io
import json
import os
import queue
import struct
import subprocess
import sys
import threading
import time
import urllib.request
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, os.path.join(HERE, ".."))
sys.path.insert(0, os.path.join(ROOT, "ro_server", "tools", "gate"))
from ro_client_mcp import ControlClient, ControlError  # noqa: E402
import npc_coverage  # noqa: E402

WALKS = os.path.join(ROOT, "ro_server", "tools", "gate", "npc_walks", "job_paths.json")
PASSWORD = "tester"


class StepError(Exception):
    pass


def map_cells():
    """map -> (width, height, cell types) of rathena's map cache, as RoServer.Diff/MapCells.cs reads it."""
    maps = {}
    for name in ("map_cache.dat", os.path.join("re", "map_cache.dat")):
        with open(os.path.join(ROOT, "upstream", "rathena", "db", name), "rb") as f:
            data = f.read()
        at = 8
        for _ in range(struct.unpack_from("<H", data, 4)[0]):
            title = data[at:at + 12].split(b"\0")[0].decode()
            w, h, size = struct.unpack_from("<hhi", data, at + 12)
            at += 20
            maps[title] = (w, h, data[at:at + size])
            at += size
    return maps


class Cells:
    def __init__(self):
        self.packed, self.open = map_cells(), {}

    def free(self, name, x, y, reach):
        """The cells within reach one can stand on, nearest first."""
        if name not in self.packed:
            return []
        w, h, packed = self.packed[name]
        gat = self.open.setdefault(name, zlib.decompress(packed))
        out = []
        for cy in range(max(1, y - reach), min(h, y + reach + 1)):
            for cx in range(max(1, x - reach), min(w, x + reach + 1)):
                if gat[cx + cy * w] not in (1, 5):
                    out.append((max(abs(cx - x), abs(cy - y)), abs(cx - x) + abs(cy - y), cx, cy))
        return [(cx, cy) for _, _, cx, cy in sorted(out)]


class ServerMcp:
    """tools/call on the server MCP with the admin token (RoServer.Tooling/McpJsonRpcClient.cs)."""

    def __init__(self, info_file):
        with open(info_file, encoding="utf-8") as f:
            info = json.load(f)
        self.url, self.token, self.id = info["url"], info["tokens"]["admin"], 0

    def call(self, tool, **arguments):
        self.id += 1
        body = json.dumps({"jsonrpc": "2.0", "id": self.id, "method": "tools/call",
                           "params": {"name": tool, "arguments": arguments}}).encode()
        request = urllib.request.Request(self.url, body, {
            "Content-Type": "application/json", "Authorization": f"Bearer {self.token}",
            "Accept": "application/json, text/event-stream"})
        with urllib.request.urlopen(request, timeout=120) as answer:
            text = answer.read().decode("utf-8")
        lines = [l[5:].strip() for l in text.splitlines() if l.startswith("data:")] or [text]
        rpc = next(r for r in map(json.loads, reversed(lines)) if "result" in r or "error" in r)
        if "error" in rpc:
            raise StepError(f"{tool}: {rpc['error']}")
        return json.loads(rpc["result"]["content"][0]["text"])

    def ok(self, tool, **arguments):
        r = self.call(tool, **arguments)
        if str(r.get("code", "")).lower() != "ok":
            raise StepError(f"{tool} {arguments}: {r}")
        return r.get("value")


class Player:
    def __init__(self, client, mcp, cells, name, out):
        self.c, self.mcp, self.cells, self.name, self.out = client, mcp, cells, name, out
        self.shots = 0
        self.photographed = set()
        self.held = None  # notes kept back while a dialog of unknown owner is read
        self.log = open(os.path.join(out, "steps.jsonl"), "w", encoding="utf-8")
        self.step = 0
        self.map = None
        self.last_touch = None
        self.loaded = 0.0  # when the last map came up: its name covers the middle of the picture for a while
        self.by_packet = []  # clicks the client's window covered, sent as the packet instead

    # ---- what the client shows ----
    def state(self, *fields):
        deadline = time.time() + 90
        while True:
            try:
                return self.c.state(list(fields))
            except ControlError as error:
                if error.code not in ("game_thread_timeout", "busy") or time.time() > deadline:
                    raise
                time.sleep(0.3)

    def ready(self, timeout=60):
        """Waits until the map is loaded."""
        deadline, waited = time.time() + timeout, False
        while time.time() < deadline:
            s = self.state("scene", "hero")
            if s.get("scene") == "online" and not s.get("loading"):
                if waited or s.get("map") != self.map:
                    self.loaded, self.map = time.time(), s.get("map")
                return s
            waited = True
            time.sleep(0.1)
        raise StepError("the map did not load")

    def where(self):
        s = self.ready()
        return s["map"], tuple(s["hero"]["cell"])

    def dialog(self):
        w = self.state("windows")
        n = w.get("npc", {})
        return {"shown": bool(w.get("npc_dialog")), **n}

    def key(self, name):
        self.c.input([{"kind": "key", "key": name}])

    def shot(self, kind):
        from PIL import Image
        data = self.c.screenshot(native=True)
        self.shots += 1
        name = f"{self.shots:03d}_{kind}.jpg"
        Image.open(io.BytesIO(base64.b64decode(data["png_base64"]))).convert("RGB").save(
            os.path.join(self.out, name), quality=95, subsampling=0, optimize=True)
        return name

    def aside(self, dialog):
        """Drags the dialog to the right of the NPC once (it stays there), and waits until the map's name is gone."""
        x, y, w, _ = dialog.get("frame", (0, 0, 0, 0))
        if w and abs(x - 760) > 30:
            path = [(x + 60, y + 10), (x + 100, y + 20), (760 + 60, 170 + 10)]
            self.c.input([{"kind": "down", "x": path[0][0], "y": path[0][1]}])
            for px, py in path[1:]:
                time.sleep(0.05)
                self.c.input([{"kind": "move", "x": px, "y": py}])
            time.sleep(0.05)
            self.c.input([{"kind": "up", "x": path[-1][0], "y": path[-1][1]}])
        self.c.input([{"kind": "move", "x": 1270, "y": 620}])  # no tooltip under the mouse
        time.sleep(max(0.25, self.loaded + 4.5 - time.time()))

    def note(self, **row):
        if self.held is not None:
            self.held.append(row)
            return
        self.log.write(json.dumps({"step": self.step, **row}, ensure_ascii=False) + "\n")
        self.log.flush()

    # ---- what stands outside the client ----
    def detail(self):
        return self.mcp.ok("get_player", player=self.name)

    def settle(self, quiet=0.35, timeout=4.0):
        """Waits for a map change that a command or an answer may have started."""
        end = time.time() + quiet
        until = time.time() + timeout
        while time.time() < min(end, until):
            if self.state("scene").get("loading"):
                self.ready()
                time.sleep(0.3)
                return True
            time.sleep(0.08)
        return False

    def inject(self, packet):
        self.mcp.ok("inject_packet", player=self.name, hex=packet.hex())

    def command(self, text):
        if text.startswith("!"):
            verb, _, rest = text[1:].partition(" ")
            items = [{k.lower(): v for k, v in i.items()} for i in self.detail()["items"]]
            if verb == "unequip":
                for i in items:
                    if i["equip"]:
                        self.inject(struct.pack("<HH", 0x00AB, i["index"] + 2))  # client index: the server's + 2
            elif verb in ("use", "equip"):
                i = next((i for i in items if i["itemid"] == int(rest)), None)
                if not i:
                    raise StepError(f"{text}: not in the bag")
                if verb == "use":
                    self.inject(struct.pack("<HHI", 0x0439, i["index"] + 2, self.state("hero")["hero"]["id"]))
                else:
                    self.inject(struct.pack("<HHI", 0x0998, i["index"] + 2, 0x3FFFFFF))
            elif verb == "merdelete":
                self.inject(struct.pack("<HB", 0x029F, 2))
            else:
                raise StepError(f"{text}: not supported here")
            time.sleep(0.4)
            return
        r = self.mcp.call("gm_command", command=text, player=self.name)
        if text.split()[0] in ("@warp", "@go", "@job", "@jump"):
            self.settle(0.8)
        self.note(command=text, reply=r.get("message"))

    def warp(self, name, x, y):
        self.mcp.call("gm_command", command=f"@warp {name} {x} {y}", player=self.name)
        for _ in range(40):  # the move packet reaches the client first, then it loads
            s = self.state("scene", "hero")
            if s.get("loading"):
                break
            if s.get("map") == name and tuple(s["hero"]["cell"]) == (x, y):
                break
            time.sleep(0.05)
        self.ready()
        time.sleep(0.5)

    # ---- one step ----
    def approach(self, step):
        name, x, y = step["map"], step["x"], step["y"]
        here, cell = self.where()
        touch = bool(step.get("touch"))
        if touch and self.last_touch == (name, step["npc"]) and here == name:
            away = self.cells.free(name, x, y, 12)
            if away:
                self.warp(name, *away[-1])  # out of the area first, or its OnTouch does not run again
        self.last_touch = (name, step["npc"]) if touch else None
        if not touch and "area" not in step and here == name and max(abs(cell[0] - x), abs(cell[1] - y)) <= 2:
            return True
        cells = self.cells.free(name, x, y, 8)
        if "area" in step:
            xs, ys = step["area"]
            cells = [c for c in self.cells.free(name, x, y, 12) if abs(c[0] - x) > xs or abs(c[1] - y) > ys]
        elif touch:
            cells = [(x, y)] + cells
        else:
            # in front of the NPC, so that it is not hidden behind the player
            cells = sorted(cells[:30], key=lambda c: (max(abs(c[0] - x), abs(c[1] - y)) not in (2, 3), c[1] > y, abs(c[0] - x)))[:3] + cells[:6]
        for cx, cy in cells[:9]:
            self.warp(name, cx, cy)
            here, cell = self.where()
            if touch:
                return here == name or bool(self.dialog()["shown"])
            if here == name and max(abs(cell[0] - x), abs(cell[1] - y)) <= 8:
                d = self.dialog()
                if d["shown"] and "area" in step:
                    self.talk([], [], False)
                return True
        return False

    def find(self, step):
        want = step["npc"].split("#")[0].strip()
        near = []
        for u in self.state("units").get("units", []):
            if u.get("kind") in ("item", "pet", "monster", "player") or "cell" not in u:
                continue
            d = max(abs(u["cell"][0] - step["x"]), abs(u["cell"][1] - step["y"]))
            if d <= 1:
                named = want and want == (u.get("server_name") or "").split("#")[0].strip()
                near.append((d, not named, u))
        near.sort(key=lambda t: t[:2])
        return near[0][2] if near else None

    def click(self, step):
        """Clicks the NPC until it answers. The unit list names it; a click that lands elsewhere is followed by the packet."""
        unit = None
        for _ in range(20):
            unit = self.find(step)
            if unit:
                break
            time.sleep(0.25)
        if not unit:
            raise StepError("no NPC in view at its cell")
        before = self.dialog().get("prompts", 0)
        left, top, right, bottom = unit["box"]
        map_before = self.where()[0]
        for fy in (0.45, 0.7):
            x, y = (left + right) / 2, top + (bottom - top) * fy
            if not (5 < x < 1275 and 5 < y < 795):
                continue
            self.c.input([{"kind": "click", "x": x, "y": y}])
            for _ in range(16):
                time.sleep(0.12)
                s = self.state("scene", "windows")
                n = s.get("npc", {})
                if s.get("loading") or s.get("map") != map_before:
                    return True
                if s.get("npc_dialog") and n.get("id") == unit["id"]:
                    return True
                if n.get("prompts", 0) != before and n.get("id") not in (0, unit["id"]):
                    self.talk([], [], False)  # another NPC stood in front: leave it
                    break
        self.inject(struct.pack("<HIB", 0x0090, unit["id"], 1))
        self.by_packet.append([self.step, step["npc"]])
        for _ in range(16):
            time.sleep(0.12)
            s = self.state("scene", "windows")
            if s.get("loading") or s.get("map") != map_before or s.get("npc_dialog"):
                return True
        return False  # the script ended without a word

    def changed(self, prompts, where, timeout):
        """Waits for the next prompt or a map change after an answer: "prompt", "map" or None."""
        end = time.time() + timeout
        while time.time() < end:
            s = self.state("scene", "windows", "hero")
            if s.get("loading") or s.get("map") != where:
                self.ready()
                time.sleep(0.5)
                return "map"
            n = s.get("npc", {})
            if s.get("npc_dialog") and n.get("prompts", 0) != prompts and n.get("wait") != "none":
                return "prompt"
            time.sleep(0.07)
        return None

    def talk(self, answers, texts, photo, npc="", at=None):
        """Answers the open dialog to its end. Returns whether the character was moved to another map (or far away)."""
        answers, texts = list(answers), list(texts)
        warped, menus = False, 0
        start_map, start_cell = self.where()
        d = self.dialog()
        if d["shown"] and d.get("wait") == "none":
            self.changed(d.get("prompts", 0), start_map, 4)
        for turn in range(400):
            d = self.dialog()
            if not d["shown"]:
                break
            wait, where = d.get("wait"), self.where()[0]
            page = {"npc": npc, "at": at, "wait": wait, "text": d.get("text", "")}
            if wait in ("menu", "number", "text"):
                page["options"] = d.get("options", [])
            if photo and (turn == 0 or (wait == "menu" and menus < 2)):
                self.aside(d)
                page["shot"] = self.shot("menu" if wait == "menu" else "talk")
            over = False
            if wait in ("next", "close"):
                self.key("Return")
            elif wait == "menu":
                menus += 1
                real = [i + 1 for i, o in enumerate(d["options"]) if o]
                if answers:
                    pick = answers.pop(0)
                    if pick == 255 or pick > len(real):
                        page["answer"] = "cancel"
                        self.key("Escape")
                        over = True
                    else:
                        page["answer"] = d["options"][real[pick - 1] - 1]
                        page["pick"] = pick
                        for _ in range(80):
                            at_now = self.dialog().get("selected", 0)
                            if at_now == real[pick - 1]:
                                break
                            self.key("Down" if at_now < real[pick - 1] else "Up")
                        self.key("Return")
                else:
                    page["answer"] = "cancel"
                    self.key("Escape")
                    over = True
            elif wait in ("number", "text"):
                value = str(answers.pop(0)) if wait == "number" and answers else "0" if wait == "number" else (texts.pop(0) if texts else "")
                page["answer"] = value
                if value:
                    self.c.input([{"kind": "text", "text": value}])
                    time.sleep(0.15)
                self.key("Return")
            else:
                # the script ended without a button: the window stays until the player closes it
                self.key("Escape")
                over = True
            self.note(**page)
            got = self.changed(d.get("prompts", 0), where, 0.7 if wait == "close" or over else 5.0)
            if got == "map":
                warped = True
            if got is None and (over or wait == "close"):
                break
        here, cell = self.where()
        return warped or here != start_map or max(abs(cell[0] - start_cell[0]), abs(cell[1] - start_cell[1])) > 3

    def kill(self, mob):
        """Summons one and fights it. A monster of the map's own may walk into view or out of it, so the one that stands
        nearest is taken, and only one that vanished beside the character counts as killed."""
        for _ in range(4):
            before = {u["id"] for u in self.state("units").get("units", [])}
            self.mcp.call("gm_command", command=f"@monster {mob} 1", player=self.name)
            target, seen, shown = None, None, None
            for _ in range(30):
                time.sleep(0.2)
                hero = self.state("hero")["hero"]["cell"]
                new = [u for u in self.state("units").get("units", []) if u.get("kind") == "monster"
                       and u["id"] not in before and u.get("class") == mob]
                if new:
                    target = min(new, key=lambda u: max(abs(u["cell"][0] - hero[0]), abs(u["cell"][1] - hero[1])))
                    break
            if not target:
                raise StepError(f"kill {mob}: no new monster in view")
            for i in range(120):
                now = next((u for u in self.state("units").get("units", []) if u["id"] == target["id"]), None)
                if not now or now.get("dead"):
                    break
                hero = self.state("hero")["hero"]["cell"]
                seen = max(abs(now["cell"][0] - hero[0]), abs(now["cell"][1] - hero[1]))
                if i == 2:
                    shown = self.shot("fight")
                if i % 4 == 0:
                    self.inject(struct.pack("<HIB", 0x0437, target["id"], 7))
                time.sleep(0.5)
            else:
                seen = None  # out of reach: another one
            if seen is not None and seen <= 3:
                self.note(kill=mob, shot=shown)
                time.sleep(0.6)  # the quest drop
                return
        raise StepError(f"kill {mob}: it always got away")

    def check(self, want):
        """Compares the server's state, for up to 15 s: a script may change the job after a progress bar (Royal Guard: 7 s)."""
        until = time.time() + 15
        while True:
            try:
                return self.compare(want)
            except StepError:
                if time.time() > until:
                    raise
                time.sleep(0.5)

    def compare(self, want):
        if not want:
            return
        p = {k.lower(): v for k, v in self.detail()["info"].items()}
        have = {"job": p["class"], "base": p["baselevel"], "joblv": p["joblevel"], "map": self.where()[0]}
        for k, v in want.items():
            if have[k] != v:
                raise StepError(f"{k} {have[k]}, not {v}")

    def play(self, step):
        for item, count in step.get("have", []):
            held = sum(i.get("amount", i.get("Amount", 0)) for i in self.detail()["items"] if i.get("itemId", i.get("ItemId")) == item)
            if held < count:
                raise StepError(f"the bag has {held} of item {item}, not {count}")
        for c in step.get("commands", []):
            self.command(c)
        for q in step.get("quests", []):
            self.mcp.ok("quest_progress", player=self.name, quest=q["id"], state=q.get("state", 1),
                        hunted=q.get("hunted", False), expired=q.get("expired", False))
        for mob in step.get("kill", []):
            self.kill(mob)
        if step.get("wait"):
            time.sleep(step["wait"])
        if "npc" not in step:
            self.check(step.get("expect"))
            if "stage" in step:
                self.settle(0.8)
                time.sleep(max(3.0, self.loaded + 4.5 - time.time()))  # the job change's light, the map's name
                self.note(stage=step["stage"], job=step["expect"]["job"], shot=self.shot("stage"))
            return
        if step.get("move"):
            w, h, _ = self.cells.packed[step["map"]]
            x, y = self.cells.free(step["map"], w // 2, h // 2, max(w, h) // 2)[0]
            self.mcp.call("gm_command", command=f"@npcmove {x} {y} {step['move']}", player=self.name)
            step = {**step, "x": x, "y": y}
        if step.get("rand"):
            self.mcp.ok("rand_next", player=self.name, values=step["rand"])
        before_map, before_cell = step["map"], (step["x"], step["y"])
        at = [step["map"], step["x"], step["y"]]
        near = self.approach(step)
        here, cell = self.where()
        moved = here != before_map or max(abs(cell[0] - before_cell[0]), abs(cell[1] - before_cell[1])) > 14
        if not near or (moved and not self.dialog()["shown"]):
            if step.get("touch") or (step.get("expectWarp") and moved):
                self.note(npc=step["npc"], at=at, touched=True, shot=self.shot("touch") if tuple(at) not in self.photographed else None)
                self.photographed.add(tuple(at))
                return
            raise StepError(f"not next to the NPC ({here} {cell})")
        photo = tuple(at) not in self.photographed
        self.photographed.add(tuple(at))
        open_already = self.dialog()["shown"]
        if step.get("touch") and not open_already:
            for _ in range(10):  # the area's dialog may come a moment after the map
                time.sleep(0.15)
                open_already = self.dialog()["shown"]
                if open_already:
                    break
        if open_already and not step.get("touch"):
            unit = self.find(step)
            if unit and self.dialog().get("id") not in (None, 0, unit["id"]):
                # A touch area beside the NPC spoke first (Soul Linker: Maia in job_soul): read it, then click the NPC.
                # If the NPC is gone after it, that was the step's own talk (Arch Bishop: the last Valkyrie).
                self.held = []
                moved = self.talk([], [], photo, step["npc"], at)
                pages, self.held = self.held, None
                if moved or not self.find(step):
                    for page in pages:
                        self.note(**page)
                    self.check(step.get("expect"))
                    return
                open_already = False
        if not open_already:
            if step.get("touch") and not self.find(step):
                self.check(step.get("expect"))
                return
            talked = self.click(step)
        else:
            talked = True
        warped = self.talk(step.get("answers", []), step.get("texts", []), photo, step["npc"], at) if talked else False
        if step.get("expectWarp") and not warped and self.where()[0] == step["map"]:
            raise StepError("no warp after the talk")
        self.check(step.get("expect"))


def play_path(server, walk, args, cells, account, name):
    out = os.path.join(args.work, walk["name"])
    os.makedirs(out, exist_ok=True)
    control = os.path.join(out, "control.json")
    if os.path.exists(control):
        os.remove(control)
    log = open(os.path.join(out, "client.log"), "w", encoding="utf-8")
    proc = subprocess.Popen([os.path.join(args.client, "ro_client.exe"), "--online", "--port", str(server.ports["login"]),
                             "--user", account, "--password", PASSWORD, "--char", name, "--no-prefs", "--mute", "--no-bgm",
                             "--control", control, "--ui-scale", str(args.ui_scale), "--window-opacity", "100"], cwd=ROOT, stdout=log, stderr=subprocess.STDOUT)
    started, done, error, p = time.time(), 0, None, None
    try:
        mcp = ServerMcp(server.mcp_info)
        p = Player(ControlClient(control, connect_timeout=120), mcp, cells, name, out)
        for _ in range(240):
            try:
                if p.state("scene").get("scene") == "online":
                    break
            except ControlError:
                pass
            time.sleep(0.5)
        p.ready(90)
        time.sleep(1)
        mcp.ok("rand_next", player=name, values=[], restart=True)
        for c in walk.get("start", []):
            p.command(c)
        steps = walk["steps"][:args.steps or None]
        for i, step in enumerate(steps, 1):
            p.step = i
            try:
                p.play(step)
            except StepError as e:
                raise StepError(f"step {i} {step.get('npc', step.get('stage', ''))}: {e}") from None
            done = i
    except Exception as e:  # noqa: BLE001  (one path must not end the others)
        error = f"{type(e).__name__}: {e}"
        if p:
            try:
                p.note(error=error, shot=p.shot("error"))
            except Exception:  # noqa: BLE001
                pass
    finally:
        proc.terminate()
        proc.wait(20)
        log.close()
        if p:
            p.log.close()
    return {"path": walk["name"], "steps": len(walk["steps"]), "done": done, "error": error, "shots": p.shots if p else 0,
            "by_packet": p.by_packet if p else [], "seconds": round(time.time() - started)}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--client", required=True)
    ap.add_argument("--work", required=True)
    ap.add_argument("--only", default="")
    ap.add_argument("--shards", type=int, default=6)
    ap.add_argument("--port-base", type=int, default=9400)
    ap.add_argument("--db", default="ro_jobshots")
    ap.add_argument("--config", default="Debug")
    ap.add_argument("--ui-scale", type=float, default=2, help="2: small Chinese text stays readable in the pictures")
    ap.add_argument("--steps", type=int, default=0, help="only the first N steps of each path")
    args = ap.parse_args()
    args.work = os.path.abspath(args.work)
    os.makedirs(args.work, exist_ok=True)
    walks = [w for _, w in npc_coverage.load_walks(WALKS)]
    if args.only:
        walks = [w for w in walks if w["name"] in args.only.split(",")]
    walks.sort(key=lambda w: -len(w["steps"]))
    bins, why = npc_coverage.stage(args.work, args.config)
    if not bins:
        sys.exit(why)
    cells = Cells()
    todo = queue.Queue()
    for n, w in enumerate(walks):
        todo.put((n, w))
    results, lock = [], threading.Lock()

    def work(index):
        server = npc_coverage.Server(bins["ro_server"], args.work, index, args.port_base, True, args.db, rand="cycle")
        try:
            server.prepare()
            for n, w in enumerate(walks):  # every path's own new character, the same start as the crawler's
                user, name = f"jobpath{n:02d}", f"Traveler{n:02d}"
                server.tool("--add-account", user, PASSWORD, "F" if w.get("female") else "M", "99")
                server.tool("--add-char", user, name, "prontera", "156", "191")
            npc_coverage.psql("update \"char\" set base_level=99, job_level=50, zeny=10000000 where name like 'Traveler%'", server.db)
            server.start()
            server.wait_up()
            mcp = ServerMcp(server.mcp_info)
            mcp.ok("vars_snapshot", name="base")
            while True:
                try:
                    n, w = todo.get_nowait()
                except queue.Empty:
                    return
                mcp.ok("vars_restore", name="base")
                r = play_path(server, w, args, cells, f"jobpath{n:02d}", f"Traveler{n:02d}")
                with lock:
                    results.append(r)
                    print(("OK  " if not r["error"] else "BAD ") + json.dumps(r, ensure_ascii=False), flush=True)
                    with open(os.path.join(args.work, "results.json"), "w", encoding="utf-8") as f:
                        json.dump(results, f, ensure_ascii=False, indent=1)
        finally:
            server.stop()

    threads = [threading.Thread(target=work, args=(i,)) for i in range(min(args.shards, len(walks)))]
    for t in threads:
        t.start()
    for t in threads:
        t.join()
    return 1 if any(r["error"] for r in results) or len(results) < len(walks) else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
