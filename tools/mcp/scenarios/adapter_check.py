#!/usr/bin/env python3
"""MCP-08 / MCP-09 acceptance without a server: starts ro_client offline with
--control, drives tools/mcp/ro_client_mcp.py over stdio as an MCP host would,
and checks: tools/list, state, a rejected input that sends nothing,
input + wait_event on its cursor, screenshot, a cancelled wait, observe
mode hiding input, a wrong token, and reconnecting after the adapter and
the client restart. Writes OUT/report.json and the PNGs.

  python tools/mcp/scenarios/adapter_check.py --client build/ro_client/Release/ro_client.exe \
      --cwd . --out <tmp>/mcp_check
"""
import argparse
import base64
import json
import os
import socket
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ADAPTER = os.path.join(HERE, "..", "ro_client_mcp.py")


class Host:
    """A minimal MCP host on the adapter's stdio."""

    def __init__(self, control, mode="input"):
        self.proc = subprocess.Popen([sys.executable, ADAPTER, "--control", control, "--mode", mode],
                                     stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, encoding="utf-8")
        self.next_id = 0
        self.replies = {}
        self.cond = threading.Condition()
        threading.Thread(target=self._read, daemon=True).start()

    def _read(self):
        for line in self.proc.stdout:
            message = json.loads(line)
            with self.cond:
                self.replies[message.get("id")] = message
                self.cond.notify_all()

    def send(self, method, params=None, notify=False):
        message = {"jsonrpc": "2.0", "method": method, "params": params or {}}
        if not notify:
            self.next_id += 1
            message["id"] = self.next_id
        self.proc.stdin.write(json.dumps(message) + "\n")
        self.proc.stdin.flush()
        return message.get("id")

    def wait(self, rid, timeout=30):
        deadline = time.time() + timeout
        with self.cond:
            while rid not in self.replies:
                left = deadline - time.time()
                if left <= 0:
                    return None
                self.cond.wait(left)
            return self.replies.pop(rid)

    def request(self, method, params=None, timeout=30):
        return self.wait(self.send(method, params), timeout)

    def tool(self, name, args, timeout=30):
        return self.request("tools/call", {"name": name, "arguments": args}, timeout)["result"]

    def close(self):
        self.proc.stdin.close()
        self.proc.wait(timeout=10)


def structured(result):
    return result.get("structuredContent") or {}


def start_client(args, control, mode="input"):
    if os.path.exists(control):
        os.remove(control)
    log = open(os.path.join(args.out, "client.log"), "a", encoding="utf-8")
    cmd = [args.client, "--map", args.map, "--mute", "--no-bgm", "--no-prefs", "--control", control, "--control-mode", mode,
           "--event-log", os.path.join(args.out, "events.jsonl")]
    log.write(f"\n===== {' '.join(cmd)}\n")
    log.flush()
    proc = subprocess.Popen(cmd, cwd=args.cwd, stdout=log, stderr=subprocess.STDOUT)
    for _ in range(300):
        if os.path.exists(control) and os.path.getsize(control) > 0:
            break
        time.sleep(0.1)
    time.sleep(2)  # the map is loaded before the first frame
    return proc


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--client", required=True)
    parser.add_argument("--cwd", required=True, help="the folder with assets/ (the repo root)")
    parser.add_argument("--out", required=True)
    parser.add_argument("--map", default="prontera")
    args = parser.parse_args()
    args.client = os.path.abspath(args.client)
    os.makedirs(args.out, exist_ok=True)
    control = os.path.join(args.out, "control.json")
    checks = []

    def check(name, ok, detail=""):
        checks.append({"check": name, "ok": bool(ok), "detail": detail})
        print(("ok   " if ok else "FAIL ") + name + (f"  {detail}" if detail and not ok else ""), file=sys.stderr)

    client = start_client(args, control)
    host = Host(control)
    try:
        init = host.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
                                           "clientInfo": {"name": "adapter_check", "version": "1"}})
        check("initialize", init and init["result"]["serverInfo"]["name"] == "ro-client-control")
        host.send("notifications/initialized", notify=True)
        names = [t["name"] for t in host.request("tools/list")["result"]["tools"]]
        check("tools/list has 5 tools", names == ["state", "input", "wait_event", "camera", "screenshot"], str(names))

        state = structured(host.tool("state", {}))
        canvas = state.get("canvas", {})
        check("state canvas and frame", canvas.get("width", 0) > 0 and state.get("frame_seq", 0) > 0, json.dumps(state)[:200])
        check("state fields filter", set(structured(host.tool("state", {"fields": ["hero"]}))) >= {"hero", "frame_seq"})

        # Rejected calls send nothing: the event cursor does not move.
        before = state["event_seq"]
        bad = [
            {"actions": [{"kind": "click", "x": 10}]},                      # missing y
            {"actions": [{"kind": "click", "x": 10, "y": 10, "text": "a"}]},  # field the kind does not take
            {"actions": [{"kind": "jump"}]},                                 # unknown kind
            {"actions": []},                                                 # empty
            {"actions": [{"kind": "move", "x": 5, "y": 5}], "extra": 1},     # unknown field
            {"actions": [{"kind": "key", "key": "NoSuchKey"}]},              # caught by the client
            {"actions": [{"kind": "move", "x": 5, "y": 5}, {"kind": "click", "x": 99999, "y": 5}]},  # second one bad
            {"actions": [{"kind": "down", "x": 5, "y": 5, "button": "back"}]},  # unknown button
            {"actions": [{"kind": "move", "x": 5, "y": 5, "button": "right"}]},  # move takes no button
            {"actions": [{"kind": "wheel", "x": 5, "y": 5, "mods": ["meta"]}]},  # unknown mod
        ]
        errors = [host.tool("input", b)["isError"] for b in bad]
        after = structured(host.tool("state", {"fields": ["focus"]}))["event_seq"]
        check("bad inputs rejected", all(errors), str(errors))
        check("bad inputs sent nothing", after == before, f"{before} -> {after}")
        check("wait_event bad args", host.tool("wait_event", {"after_seq": -1})["isError"])

        # input, then its event after the cursor.
        sent = structured(host.tool("input", {"actions": [{"kind": "move", "x": canvas["width"] / 2, "y": 60}]}))
        found = structured(host.tool("wait_event", {"after_seq": sent["cursor"], "types": ["input"], "timeout_ms": 3000}))
        check("input accepted + wait found", sent.get("accepted") and found.get("status") == "found", json.dumps(found)[:200])
        mouse = structured(host.tool("state", {"fields": ["focus"]})).get("mouse")
        check("mouse moved", mouse and abs(mouse[0] - canvas["width"] / 2) < 1 and abs(mouse[1] - 60) < 1, str(mouse))

        # Right drag turns the camera; a right double click turns it back
        # (client_events.cpp; control/mouse_plan.hpp gives the motion its xrel).
        cx, cy = canvas["width"] / 2, canvas["height"] / 2
        yaw0 = structured(host.tool("state", {"fields": ["canvas"]}))["canvas"].get("camera", {}).get("yaw")
        host.tool("input", {"actions": [{"kind": "down", "x": cx, "y": cy, "button": "right"},
                                        {"kind": "move", "x": cx + 112.5, "y": cy},
                                        {"kind": "up", "x": cx + 112.5, "y": cy, "button": "right"}]})
        time.sleep(0.3)
        cam = structured(host.tool("state", {"fields": ["canvas"]}))["canvas"].get("camera", {})
        check("right drag turns the camera 45 degrees", yaw0 is not None and abs(cam.get("yaw", 0) - yaw0 - 45) < 0.5,
              f"{yaw0} -> {cam}")
        host.tool("input", {"actions": [{"kind": "down", "x": cx, "y": cy, "button": "right"},
                                        {"kind": "move", "x": cx, "y": cy + 20, "mods": ["shift"]},
                                        {"kind": "up", "x": cx, "y": cy + 20, "button": "right"},
                                        {"kind": "wheel", "x": cx, "y": cy, "dy": 1, "mods": ["shift"]}]})
        time.sleep(0.3)
        tilt = structured(host.tool("state", {"fields": ["canvas"]}))["canvas"].get("camera", {})
        check("shift right drag and shift wheel tilt", abs(tilt.get("pitch", 0) - cam.get("pitch", 0) - 15) < 0.5,
              f"{cam} -> {tilt}")
        host.tool("input", {"actions": [{"kind": "click", "x": cx, "y": cy, "button": "right", "clicks": 2},
                                        {"kind": "click", "x": cx, "y": cy, "button": "right", "clicks": 2,
                                         "mods": ["shift"]}]})
        time.sleep(0.3)
        reset = structured(host.tool("state", {"fields": ["canvas"]}))["canvas"].get("camera", {})
        check("right double click resets turn and (with shift) tilt",
              abs(reset.get("yaw", 1) - yaw0) < 0.5 and abs(reset.get("pitch", 0) - 50) < 0.5, str(reset))

        shot = host.tool("screenshot", {"scale": 0.5})
        image = next((c for c in shot["content"] if c["type"] == "image"), None)
        png = base64.b64decode(image["data"]) if image else b""
        check("screenshot png", png.startswith(b"\x89PNG") and structured(shot).get("width") == int(canvas["width"] * 0.5))
        open(os.path.join(args.out, "offline.png"), "wb").write(png)
        crop = structured(host.tool("screenshot", {"crop": {"x": 0, "y": 0, "w": 200, "h": 100}}))
        check("screenshot crop", crop.get("width") == 200 and crop.get("height") == 100, json.dumps(crop)[:120])

        # A wait that times out, and one cancelled by the host.
        timeout = structured(host.tool("wait_event", {"after_seq": after, "types": ["skill_result"], "timeout_ms": 300}))
        check("wait timeout", timeout.get("status") == "timeout")
        t0 = time.time()
        rid = host.send("tools/call", {"name": "wait_event", "arguments": {"after_seq": after, "types": ["skill_result"],
                                                                          "timeout_ms": 30000}})
        time.sleep(0.5)
        host.send("notifications/cancelled", {"requestId": rid, "reason": "check"}, notify=True)
        none = host.wait(rid, timeout=2)
        again = structured(host.tool("state", {"fields": ["hero"]}))
        check("cancelled wait: no answer, socket usable", none is None and again.get("frame_seq", 0) > 0 and time.time() - t0 < 10)

        native = structured(host.tool("screenshot", {"native": True, "scale": 0.25}))
        check("screenshot native", native.get("width") == int(canvas["pixel_width"] * 0.25), json.dumps(native)[:120])
        host.close()

        # Wrong token (one connection at a time: after the adapter let go).
        info = json.load(open(control))
        with socket.create_connection(("127.0.0.1", info["port"]), timeout=10) as raw:
            raw.sendall(b"not-the-token\n")
            reply = json.loads(raw.makefile("rb").readline())
        check("wrong token refused", reply.get("error", {}).get("code") == "bad_token")

        # observe mode: the adapter hides input and refuses it.
        observe = Host(control, mode="observe")
        observe.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "x"}})
        names = [t["name"] for t in observe.request("tools/list")["result"]["tools"]]
        refused = observe.tool("input", {"actions": [{"kind": "move", "x": 5, "y": 5}]})
        check("observe mode", "input" not in names and refused["isError"], str(names))
        observe.close()

        # The client restarts (new port and token): a new adapter connects again.
        client.terminate()
        client.wait(timeout=20)
        client = start_client(args, control, mode="observe")
        host = Host(control)
        host.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "x"}})
        check("reconnect after client restart", structured(host.tool("state", {"fields": ["hero"]})).get("frame_seq", 0) > 0)
        # The client's own observe mode refuses input even when the adapter allows it.
        refused = host.tool("input", {"actions": [{"kind": "move", "x": 5, "y": 5}]})
        check("client observe mode refuses input", refused["isError"] and "not_allowed" in refused["content"][0]["text"])
        host.close()
    finally:
        client.terminate()
        try:
            client.wait(timeout=20)
        except subprocess.TimeoutExpired:
            client.kill()
    failed = [c for c in checks if not c["ok"]]
    with open(os.path.join(args.out, "report.json"), "w", encoding="utf-8") as f:
        json.dump({"checks": checks, "failed": len(failed)}, f, ensure_ascii=False, indent=1)
    print(f"{len(checks) - len(failed)}/{len(checks)} checks passed -> {args.out}", file=sys.stderr)
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
